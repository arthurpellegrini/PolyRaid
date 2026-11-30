using System.Collections.Generic;
using InputSystem;
using SDD.Events;
using Unity.Cinemachine;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace Player
{
    [RequireComponent(typeof(CharacterController))]
    [RequireComponent(typeof(PlayerInput))]
    public class PlayerController : NetworkBehaviour
    {
        public const int MaxGrenadesPerLife = 2;
        private const float StandingHeight = 1.72f;
        private const float StandingCenterY = 0.90f;
        private const float StandingEyeHeight = 1.58f;
        private const float CrouchingHeight = 1.12f;
        private const float CrouchingCenterY = 0.58f;
        private const float CrouchingEyeHeight = 1.02f;
        private const float BaseHipFov = 78f;
        private const float AdsFov = 54f;

        [Header("Player")]
        [SerializeField] private float _moveSpeed = 5.4f;
        [SerializeField] private float _sprintSpeed = 8.0f;
#pragma warning disable CS0414
        [SerializeField] private float _rotationSpeed = 1.0f;
        [SerializeField] private float _speedChangeRate = 12.0f;
#pragma warning restore CS0414
        [SerializeField] private float _jumpHeight = 1.25f;
        [SerializeField] private float _gravity = -18.0f;
        [SerializeField] private float _jumpTimeout = 0.10f;
        [SerializeField] private float _fallTimeout = 0.15f;

        [Header("Player Grounded")]
        [SerializeField] private bool _grounded = true;
        [SerializeField] private float _groundedOffset = -0.14f;
        [SerializeField] private float _groundedRadius = 0.24f;
        [SerializeField] private LayerMask _groundLayers;

        [Header("Cinemachine")]
        [SerializeField] private GameObject _cinemachineCameraTarget;
        [SerializeField] private CinemachineVirtualCameraBase _cinemachineVirtualCamera;
        [SerializeField] private Vector2 _yClamp = new Vector2(-82f, 82f);

        [SerializeField] public GameObject CharacterRig;
        [SerializeField] private Weapon _weapon;

        public readonly NetworkVariable<int> NetworkActiveWeapon = new NetworkVariable<int>(
            (int)WeaponType.M4,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

        private Animator _animator;
        private CharacterController _controller;
        private PlayerInputController _input;
        private PlayerInput _playerInput;
        private PlayerNetworkHealth _networkHealth;

        private GameObject _mainCamera;
        private Camera _mainCameraComponent;
        private CinemachineBrain _mainCameraBrain;

        private Transform _fpsCameraPivot;
        private Transform _fpsWeaponMount;
        private float _cinemachineTargetPitch;
        private float _currentEyeHeight = StandingEyeHeight;
        private float _currentFov = BaseHipFov;

        private float _speed;
        private Vector3 _planarVelocity;
        private float _verticalVelocity;
        private const float TerminalVelocity = 53.0f;
        private float _jumpTimeoutDelta;
        private float _fallTimeoutDelta;

        private int _xVelHash;
        private int _yVelHash;

        private bool _isCrouching;
        public bool IsCrouching => _isCrouching;
        public bool IsLocalHuman => IsOwner && NetworkObject != null && NetworkObject.IsPlayerObject && (_networkHealth == null || !_networkHealth.IsBot.Value);
        public bool IsAiming => _input != null && _input.aimHeld && (_weapon == null || !_weapon.IsReloading);
        public bool IsSprinting => _input != null && _input.sprint && !_isCrouching && !IsAiming && _speed > 6.0f;
        public float PlanarSpeed => _speed;
        public static PlayerController LocalInstance { get; private set; }
        public Animator CharacterAnimator => _animator;
        public int AnimVelXHash => _xVelHash;
        public int AnimVelYHash => _yVelHash;

        private int _grenadesRemaining = MaxGrenadesPerLife;
        private float _nextGrenadeTime;
        private float _cameraShakeTimer;
        private float _cameraShakeIntensity;

        private readonly List<Renderer> _bodyRenderers = new List<Renderer>();
        private readonly List<Renderer> _weaponRenderers = new List<Renderer>();

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _input = GetComponent<PlayerInputController>();
            _playerInput = GetComponent<PlayerInput>();
            _networkHealth = GetComponent<PlayerNetworkHealth>();
            if (CharacterRig != null) _animator = CharacterRig.GetComponent<Animator>();

            // Upgrade legacy slow prefab speeds if needed
            if (_moveSpeed < 5.0f) _moveSpeed = 5.4f;
            if (_sprintSpeed < 7.5f) _sprintSpeed = 8.0f;
            if (_yClamp.y < 75f) _yClamp = new Vector2(-82f, 82f);

            _xVelHash = Animator.StringToHash("X_Velocity");
            _yVelHash = Animator.StringToHash("Y_Velocity");

            CacheCharacterRenderers();
        }

        private void CacheCharacterRenderers()
        {
            _bodyRenderers.Clear();
            _weaponRenderers.Clear();

            Renderer[] allRenderers = GetComponentsInChildren<Renderer>(true);
            Transform weaponTransform = _weapon != null ? _weapon.transform : null;

            foreach (Renderer r in allRenderers)
            {
                if (r == null) continue;
                if (r.GetComponentInParent<Canvas>() != null) continue;

                if (weaponTransform != null && r.transform.IsChildOf(weaponTransform))
                {
                    _weaponRenderers.Add(r);
                }
                else
                {
                    _bodyRenderers.Add(r);
                }
            }
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            NetworkActiveWeapon.OnValueChanged += OnNetworkWeaponChanged;

            // Disable noisy/broken legacy Cinemachine 3rdPersonFollow & Perlin on PlayerFollowCamera
            DisableLegacyCinemachineRig();

            if (!IsLocalHuman)
            {
                if (_playerInput != null) _playerInput.enabled = false;
                if (_weapon != null)
                {
                    _weapon.InitializeForPlayer(this, false);
                    _weapon.ApplyExternalWeaponVisual((WeaponType)NetworkActiveWeapon.Value);
                }
                if (_networkHealth != null && _networkHealth.IsBot.Value)
                {
                    ApplyBotSuitAccentTint();
                }
                ApplyOwnerVisibilityAndDeadState(_networkHealth != null && _networkHealth.IsPlayerDead);
                return;
            }

            // Local Owner FPS Setup (disable legacy PlayerInput SendMessages so raw 1:1 polling is never overwritten)
            LocalInstance = this;
            if (_playerInput != null) _playerInput.enabled = false;
            AcquireMainCameraForFirstPerson();
            SetupLocalFpsCameraAndViewmodel();

            if (_weapon != null)
            {
                _weapon.InitializeForPlayer(this, true);
                NetworkActiveWeapon.Value = (int)WeaponType.M4;
            }

            RefillLoadoutLocal();

            Transform initialSpawn = LevelManager.Instance != null ? LevelManager.Instance.GetRandomSpawn() : transform;
            if (initialSpawn != null)
            {
                TeleportTo(initialSpawn.position, initialSpawn.rotation);
            }

            ApplyOwnerVisibilityAndDeadState(false);
        }

        public override void OnNetworkDespawn()
        {
            NetworkActiveWeapon.OnValueChanged -= OnNetworkWeaponChanged;
            if (IsLocalHuman)
            {
                if (LocalInstance == this) LocalInstance = null;
                RestoreMainCameraBrain();
            }
            base.OnNetworkDespawn();
        }

        public override void OnDestroy()
        {
            if (IsLocalHuman)
            {
                RestoreMainCameraBrain();
            }
            base.OnDestroy();
        }

        private void OnNetworkWeaponChanged(int previousValue, int newValue)
        {
            if (IsLocalHuman || _weapon == null) return;
            _weapon.ApplyExternalWeaponVisual((WeaponType)newValue);
        }

        private void DisableLegacyCinemachineRig()
        {
            if (_cinemachineVirtualCamera != null)
            {
                _cinemachineVirtualCamera.Priority.Value = 0;
                _cinemachineVirtualCamera.enabled = false;
                MonoBehaviour[] cmBehaviours = _cinemachineVirtualCamera.GetComponentsInChildren<MonoBehaviour>(true);
                foreach (MonoBehaviour mb in cmBehaviours)
                {
                    if (mb != null) mb.enabled = false;
                }
            }
        }

        private void AcquireMainCameraForFirstPerson()
        {
            if (_mainCamera == null)
            {
                Camera cam = Camera.main;
                _mainCamera = cam != null ? cam.gameObject : GameObject.FindGameObjectWithTag("MainCamera");
            }

            if (_mainCamera != null)
            {
                _mainCameraComponent = _mainCamera.GetComponent<Camera>();
                _mainCameraBrain = _mainCamera.GetComponent<CinemachineBrain>();
                if (_mainCameraBrain != null)
                {
                    _mainCameraBrain.enabled = false; // Zero-lag direct FPS camera lock
                }
                if (_mainCameraComponent != null)
                {
                    _mainCameraComponent.nearClipPlane = 0.03f;
                    _mainCameraComponent.fieldOfView = BaseHipFov;
                }
            }
        }

        private void RestoreMainCameraBrain()
        {
            if (_mainCameraBrain != null)
            {
                _mainCameraBrain.enabled = true;
            }
            if (_mainCameraComponent != null)
            {
                _mainCameraComponent.fieldOfView = 75f;
            }
        }

        private void SetupLocalFpsCameraAndViewmodel()
        {
            if (_fpsCameraPivot == null)
            {
                GameObject pivotGo = new GameObject("FPSCameraPivot");
                pivotGo.transform.SetParent(transform, false);
                pivotGo.transform.localPosition = new Vector3(0f, StandingEyeHeight, 0.06f);
                pivotGo.transform.localRotation = Quaternion.identity;
                _fpsCameraPivot = pivotGo.transform;
            }

            if (_fpsWeaponMount == null)
            {
                GameObject mountGo = new GameObject("FPSWeaponMount");
                mountGo.transform.SetParent(_fpsCameraPivot, false);
                mountGo.transform.localPosition = Vector3.zero;
                mountGo.transform.localRotation = Quaternion.identity;
                _fpsWeaponMount = mountGo.transform;
            }

            if (_weapon != null)
            {
                _weapon.transform.SetParent(_fpsWeaponMount, false);
                _weapon.transform.localPosition = new Vector3(0.22f, -0.22f, 0.44f);
                _weapon.transform.localRotation = Quaternion.identity;
                _weapon.transform.localScale = Vector3.one;
                CacheCharacterRenderers();
            }
        }

        private void ApplyBotSuitAccentTint()
        {
            CacheCharacterRenderers();
            Material crimsonMat = Resources.Load<Material>("Materials/M_Red");
            for (int i = 0; i < _bodyRenderers.Count; i++)
            {
                Renderer r = _bodyRenderers[i];
                if (r == null) continue;
                MaterialPropertyBlock mpb = new MaterialPropertyBlock();
                r.GetPropertyBlock(mpb);
                mpb.SetColor("_BaseColor", new Color(1.0f, 0.55f, 0.55f, 1f));
                mpb.SetColor("_Color", new Color(1.0f, 0.55f, 0.55f, 1f));
                r.SetPropertyBlock(mpb);
                if (crimsonMat != null && r.sharedMaterials != null && r.sharedMaterials.Length > 1)
                {
                    Material[] mats = r.sharedMaterials;
                    mats[mats.Length - 1] = crimsonMat;
                    r.sharedMaterials = mats;
                }
            }
        }

        public void ApplyOwnerVisibilityAndDeadState(bool isDead)
        {
            CacheCharacterRenderers();

            for (int i = 0; i < _bodyRenderers.Count; i++)
            {
                Renderer r = _bodyRenderers[i];
                if (r == null) continue;
                r.enabled = !isDead;
                if (!isDead)
                {
                    r.shadowCastingMode = IsLocalHuman ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
                }
            }

            for (int i = 0; i < _weaponRenderers.Count; i++)
            {
                Renderer r = _weaponRenderers[i];
                if (r == null) continue;
                r.enabled = !isDead;
                if (!isDead && IsLocalHuman)
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                }
            }
        }

        public void TeleportTo(Vector3 position, Quaternion rotation)
        {
            bool wasEnabled = _controller != null && _controller.enabled;
            if (_controller != null) _controller.enabled = false;

            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, rotation.eulerAngles.y, 0f));
            _planarVelocity = Vector3.zero;
            _verticalVelocity = -2f;
            _cinemachineTargetPitch = 0f;
            SetCrouchState(false);

            if (_fpsCameraPivot != null)
            {
                _fpsCameraPivot.localRotation = Quaternion.identity;
                if (_mainCamera != null)
                {
                    _mainCamera.transform.SetPositionAndRotation(_fpsCameraPivot.position, _fpsCameraPivot.rotation);

            if (_cameraShakeTimer > 0f)
            {
                _cameraShakeTimer -= Time.deltaTime;
                Vector3 shakeOffset = Random.insideUnitSphere * (_cameraShakeIntensity * 0.14f);
                _mainCamera.transform.position += shakeOffset;
                _cameraShakeIntensity = Mathf.MoveTowards(_cameraShakeIntensity, 0f, Time.deltaTime * 1.6f);
            }
                }
            }

            Physics.SyncTransforms();
            if (_controller != null) _controller.enabled = wasEnabled || (_networkHealth == null || !_networkHealth.IsPlayerDead);
        }

        public void RefillLoadoutLocal()
        {
            if (!IsLocalHuman) return;
            _grenadesRemaining = MaxGrenadesPerLife;
            if (EventManager.Instance != null)
            {
                EventManager.Instance.Raise(new PlayerGrenadeChangedEvent { eGrenades = _grenadesRemaining });
            }
            if (_weapon != null)
            {
                _weapon.ResetLoadout();
                NetworkActiveWeapon.Value = (int)_weapon.CurrentWeapon;
            }
            if (_input != null)
            {
                _input.ResetTransientInputs();
            }
        }

        private void Start()
        {
            _jumpTimeoutDelta = _jumpTimeout;
            _fallTimeoutDelta = _fallTimeout;
        }

        private void Update()
        {
            if (!IsLocalHuman) return;

            bool isAlive = _networkHealth == null || !_networkHealth.IsPlayerDead;
            bool canAct = GameManager.Instance != null && GameManager.Instance.IsPlaying && isAlive;

            if (_input != null)
            {
                _input.PollCombatInputs(canAct);
            }

            if (!isAlive) return;

            if (canAct)
            {
                CameraRotation();
            }

            UpdateCrouchAndEyeHeight();
            GroundedCheck();
            JumpAndGravity();
            Move(canAct);

            if (canAct)
            {
                HandleWeaponsAndGadgets();
            }
        }

        private void LateUpdate()
        {
            if (!IsLocalHuman) return;

            bool isAlive = _networkHealth == null || !_networkHealth.IsPlayerDead;
            bool canLook = GameManager.Instance != null && GameManager.Instance.IsPlaying && isAlive;

            SyncFirstPersonCameraTransform();

            if (_weapon != null && isAlive)
            {
                bool aiming = canLook && _input != null && _input.aimHeld;
                bool sprinting = canLook && _input != null && _input.sprint && !_isCrouching && !aiming;
                Vector2 mv = _input != null ? _input.move : Vector2.zero;
                Vector2 lk = _input != null ? _input.look : Vector2.zero;
                _weapon.UpdateFirstPersonViewmodel(Time.deltaTime, mv, lk, aiming, sprinting, _isCrouching);
            }
        }

        private void UpdateCrouchAndEyeHeight()
        {
            bool wantCrouch = _input != null && _input.crouchActive && _grounded;
            if (wantCrouch != _isCrouching)
            {
                SetCrouchState(wantCrouch);
            }

            float targetEye = _isCrouching ? CrouchingEyeHeight : StandingEyeHeight;
            _currentEyeHeight = Mathf.Lerp(_currentEyeHeight, targetEye, Time.deltaTime * 14f);
            if (_fpsCameraPivot != null)
            {
                _fpsCameraPivot.localPosition = new Vector3(0f, _currentEyeHeight, 0.06f);
            }
        }

        public void SetBotCrouchServer(bool crouching)
        {
            if (!IsServer) return;
            SetCrouchState(crouching);
        }

        private void SetCrouchState(bool crouching)
        {
            _isCrouching = crouching;
            if (_controller != null)
            {
                _controller.height = crouching ? CrouchingHeight : StandingHeight;
                _controller.center = new Vector3(0f, crouching ? CrouchingCenterY : StandingCenterY, 0f);
            }

            if (IsLocalHuman && EventManager.Instance != null)
            {
                EventManager.Instance.Raise(new PlayerCrouchChangedEvent { eIsCrouching = crouching });
            }
        }

        private void HandleWeaponsAndGadgets()
        {
            if (_input == null || _weapon == null) return;

            if (_input.weaponSwitchRequest == 1)
            {
                _weapon.SelectWeapon(WeaponType.M4);
                NetworkActiveWeapon.Value = (int)WeaponType.M4;
            }
            else if (_input.weaponSwitchRequest == 2)
            {
                _weapon.SelectWeapon(WeaponType.M19);
                NetworkActiveWeapon.Value = (int)WeaponType.M19;
            }
            else if (_input.weaponSwitchRequest == -1)
            {
                _weapon.ToggleWeapon();
                NetworkActiveWeapon.Value = (int)_weapon.CurrentWeapon;
            }

            if (_input.reloadPressedThisFrame)
            {
                _weapon.TryStartReload();
            }

            bool triggerFire = _weapon.IsAutoFire ? (_input.shootHeld || _input.shootPressedThisFrame) : _input.shootPressedThisFrame;
            if (triggerFire && _fpsCameraPivot != null)
            {
                if (_weapon.TryShoot(_fpsCameraPivot, _input.aimHeld, out float recoilPitch, out float recoilYaw))
                {
                    _cinemachineTargetPitch = Mathf.Clamp(_cinemachineTargetPitch - recoilPitch, _yClamp.x, _yClamp.y);
                    transform.Rotate(Vector3.up * recoilYaw);
                }
            }

            if (_input.grenadePressedThisFrame && _grenadesRemaining > 0 && Time.time >= _nextGrenadeTime && _fpsCameraPivot != null)
            {
                _nextGrenadeTime = Time.time + 0.9f;
                _grenadesRemaining--;
                if (EventManager.Instance != null)
                {
                    EventManager.Instance.Raise(new PlayerGrenadeChangedEvent { eGrenades = _grenadesRemaining });
                }

                Vector3 throwOrigin = _fpsCameraPivot.position + _fpsCameraPivot.forward * 0.65f + Vector3.down * 0.08f;
                Vector3 throwVel = _fpsCameraPivot.forward * 16.5f + Vector3.up * 3.4f;
                ThrowGrenadeRpc(throwOrigin, throwVel);
            }

            if (_input.killstreakRequest != 0 && _fpsCameraPivot != null)
            {
                int slot = _input.killstreakRequest < 0 ? 0 : _input.killstreakRequest;
                RequestActivateKillstreakRpc(slot, _fpsCameraPivot.position, _fpsCameraPivot.forward);
            }
        }

        private void GroundedCheck()
        {
            Vector3 spherePosition = new Vector3(transform.position.x, transform.position.y - _groundedOffset, transform.position.z);
            int mask = _groundLayers.value != 0 ? _groundLayers.value : ~0;
            _grounded = Physics.CheckSphere(spherePosition, _groundedRadius, mask, QueryTriggerInteraction.Ignore)
                        || (_controller != null && _controller.isGrounded);
        }

        private void CameraRotation()
        {
            if (_input == null || _input.look.sqrMagnitude < 0.0001f) return;

            GameSettings.EnsureLoaded();
            float baseSens = GameSettings.MouseSensitivity;
            bool invertY = GameSettings.InvertMouseY;
            float adsMultiplier = _input.aimHeld ? GameSettings.AdsSensitivityMultiplier : 1.0f;
            float sens = baseSens * adsMultiplier;

            float pitchSign = invertY ? 1f : -1f;
            _cinemachineTargetPitch += _input.look.y * sens * pitchSign;
            _cinemachineTargetPitch = Mathf.Clamp(_cinemachineTargetPitch, _yClamp.x, _yClamp.y);

            float yawDelta = _input.look.x * sens;
            transform.Rotate(Vector3.up * yawDelta);

            if (_fpsCameraPivot != null)
            {
                _fpsCameraPivot.localRotation = Quaternion.Euler(_cinemachineTargetPitch, 0f, 0f);
            }
            if (_cinemachineCameraTarget != null)
            {
                _cinemachineCameraTarget.transform.localRotation = Quaternion.Euler(_cinemachineTargetPitch, 0f, 0f);
            }
        }

        private void SyncFirstPersonCameraTransform()
        {
            if (_mainCamera == null || _fpsCameraPivot == null)
            {
                AcquireMainCameraForFirstPerson();
                if (_mainCamera == null || _fpsCameraPivot == null) return;
            }

            _mainCamera.transform.SetPositionAndRotation(_fpsCameraPivot.position, _fpsCameraPivot.rotation);

            if (_cameraShakeTimer > 0f)
            {
                _cameraShakeTimer -= Time.deltaTime;
                Vector3 shakeOffset = Random.insideUnitSphere * (_cameraShakeIntensity * 0.14f);
                _mainCamera.transform.position += shakeOffset;
                _cameraShakeIntensity = Mathf.MoveTowards(_cameraShakeIntensity, 0f, Time.deltaTime * 1.6f);
            }

            if (_mainCameraComponent != null)
            {
                float hipFov = GameSettings.BaseFov;
                float adsFov = Mathf.Max(46f, hipFov - 22f);
                bool aiming = _input != null && _input.aimHeld && (_weapon == null || !_weapon.IsReloading);
                bool sprinting = _input != null && _input.sprint && !_isCrouching && !aiming && _input.move.y > 0.1f;
                float targetFov = aiming ? adsFov : (sprinting ? hipFov + 5f : hipFov);
                _currentFov = Mathf.Lerp(_currentFov, targetFov, Time.deltaTime * 14f);
                _mainCameraComponent.fieldOfView = _currentFov;
            }
        }

        private void Move(bool canAct)
        {
            if (_controller == null || !_controller.enabled) return;

            Vector2 moveVec = canAct && _input != null ? _input.move : Vector2.zero;
            bool aiming = canAct && _input != null && _input.aimHeld;
            bool sprinting = canAct && _input != null && _input.sprint && !_isCrouching && !aiming && moveVec.y > 0.1f;

            float uavBoost = UavDroneController.IsActiveForOwner(NetworkObjectId, out _) ? 1.14f : 1.0f;
            float targetSpeed = (_isCrouching ? 3.2f : (aiming ? _moveSpeed * 0.75f : (sprinting ? _sprintSpeed : _moveSpeed))) * uavBoost;
            if (moveVec == Vector2.zero) targetSpeed = 0f;

            Vector3 inputDirection = Vector3.zero;
            if (moveVec != Vector2.zero)
            {
                inputDirection = (transform.right * moveVec.x + transform.forward * moveVec.y).normalized;
            }

            Vector3 desiredPlanarVelocity = inputDirection * targetSpeed;
            float accel = _grounded ? (targetSpeed > 0.01f ? 52f : 60f) : 18f;
            _planarVelocity = Vector3.MoveTowards(_planarVelocity, desiredPlanarVelocity, accel * Time.deltaTime);
            _speed = _planarVelocity.magnitude;

            Vector3 motion = (_planarVelocity + new Vector3(0f, _verticalVelocity, 0f)) * Time.deltaTime;
            _controller.Move(motion);

            if (_animator != null)
            {
                _animator.SetFloat(_xVelHash, moveVec.x * _speed);
                _animator.SetFloat(_yVelHash, moveVec.y * _speed);
            }
        }

        private void JumpAndGravity()
        {
            if (_grounded)
            {
                _fallTimeoutDelta = _fallTimeout;
                if (_verticalVelocity < 0f) _verticalVelocity = -2f;

                if (_input != null && _input.jump && _jumpTimeoutDelta <= 0f)
                {
                    if (_isCrouching) SetCrouchState(false);
                    _verticalVelocity = Mathf.Sqrt(_jumpHeight * -2f * _gravity);
                    _input.ConsumeJump();
                }

                if (_jumpTimeoutDelta >= 0f) _jumpTimeoutDelta -= Time.deltaTime;
            }
            else
            {
                _jumpTimeoutDelta = _jumpTimeout;
                if (_fallTimeoutDelta >= 0f) _fallTimeoutDelta -= Time.deltaTime;
            }

            if (_verticalVelocity < TerminalVelocity)
            {
                _verticalVelocity += _gravity * Time.deltaTime;
            }
        }

        #region Combat VFX & Grenade Replication RPCs
        public void SetBotWeaponServer(WeaponType type)
        {
            if (!IsServer) return;
            NetworkActiveWeapon.Value = (int)type;
            if (_weapon != null) _weapon.ApplyExternalWeaponVisual(type);
        }

        public void TriggerBotShotEffectsServer(Vector3 endPoint, WeaponType type)
        {
            if (!IsServer) return;
            BroadcastWeaponShotRpc(endPoint, (int)type);
        }

        public void TriggerBotGrenadeServer(Vector3 origin, Vector3 velocity)
        {
            if (!IsServer) return;
            SpawnThrownGrenadeRpc(origin, velocity, NetworkObjectId);
        }

        [Rpc(SendTo.Server)]
        public void ReportWeaponShotRpc(Vector3 endPoint, int weaponType)
        {
            BroadcastWeaponShotRpc(endPoint, weaponType);
        }

        [Rpc(SendTo.Everyone)]
        private void BroadcastWeaponShotRpc(Vector3 endPoint, int weaponType)
        {
            if (IsLocalHuman) return;
            MinimapRadarSystem.RegisterGunfirePing(NetworkObjectId, transform.position, 2.4f);
            if (_weapon != null)
            {
                _weapon.PlayRemoteShotEffects(endPoint, (WeaponType)weaponType);
            }
        }

        public void TriggerCameraShake(float intensity, float duration)
        {
            _cameraShakeIntensity = Mathf.Max(_cameraShakeIntensity, intensity);
            _cameraShakeTimer = Mathf.Max(_cameraShakeTimer, duration);
        }

        [Rpc(SendTo.Server)]
        private void RequestActivateKillstreakRpc(int preferredSlot, Vector3 aimOrigin, Vector3 aimForward)
        {
            if (GameManager.Instance != null && _networkHealth != null)
            {
                GameManager.Instance.TryActivateKillstreakServer(_networkHealth, preferredSlot, aimOrigin, aimForward);
            }
        }

        [Rpc(SendTo.Server)]
        private void ThrowGrenadeRpc(Vector3 origin, Vector3 velocity)
        {
            if (_networkHealth != null && _networkHealth.IsPlayerDead) return;
            SpawnThrownGrenadeRpc(origin, velocity, NetworkObjectId);
        }

        [Rpc(SendTo.Everyone)]
        private void SpawnThrownGrenadeRpc(Vector3 origin, Vector3 velocity, ulong throwerNetObjId)
        {
            GrenadeProjectile.Spawn(origin, velocity, throwerNetObjId, IsServer);
        }
        #endregion

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = _grounded ? new Color(0f, 1f, 0f, 0.35f) : new Color(1f, 0f, 0f, 0.35f);
            Gizmos.DrawSphere(new Vector3(transform.position.x, transform.position.y - _groundedOffset, transform.position.z), _groundedRadius);
        }
    }
}
