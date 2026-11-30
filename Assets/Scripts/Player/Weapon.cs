using System.Collections;
using System.Collections.Generic;
using Player;
using SDD.Events;
using Unity.Netcode;
using UnityEngine;

public class Weapon : MonoBehaviour
{
    // Preserved serialized fields from WEAPON_M4.prefab
    [SerializeField] private bool rapidFire = true;
    [SerializeField] private float range = 110f;
    [SerializeField] private int damage = 22;
    [SerializeField] private float fireRate = 10f;
    [SerializeField] private int maxAmmo = 30;
    [SerializeField] private float reloadTime = 1.85f;

    private struct WeaponSpec
    {
        public WeaponType Type;
        public string DisplayName;
        public string ShortFeedName;
        public bool AutoFire;
        public int Damage;
        public float FireRate;
        public float Range;
        public int MagSize;
        public int StartReserve;
        public float ReloadSeconds;
        public float HipSpread;
        public float AdsSpread;
        public float RecoilPitch;
        public float RecoilYaw;
    }

    private static readonly WeaponSpec M4Spec = new WeaponSpec
    {
        Type = WeaponType.M4,
        DisplayName = "1 · M4 CARBINE [AUTO]",
        ShortFeedName = "M4",
        AutoFire = true,
        Damage = 22,
        FireRate = 10.0f,
        Range = 120f,
        MagSize = 30,
        StartReserve = 120,
        ReloadSeconds = 1.85f,
        HipSpread = 0.012f,
        AdsSpread = 0.0018f,
        RecoilPitch = 0.95f,
        RecoilYaw = 0.35f
    };

    private static readonly WeaponSpec M19Spec = new WeaponSpec
    {
        Type = WeaponType.M19,
        DisplayName = "2 · M19 PISTOL [SEMI]",
        ShortFeedName = "M19",
        AutoFire = false,
        Damage = 34,
        FireRate = 6.2f,
        Range = 85f,
        MagSize = 12,
        StartReserve = 48,
        ReloadSeconds = 1.30f,
        HipSpread = 0.007f,
        AdsSpread = 0.0010f,
        RecoilPitch = 1.45f,
        RecoilYaw = 0.25f
    };

    private readonly Dictionary<WeaponType, int> _magAmmo = new Dictionary<WeaponType, int>();
    private readonly Dictionary<WeaponType, int> _reserveAmmo = new Dictionary<WeaponType, int>();

    private PlayerController _ownerController;
    private bool _isLocalOwner;
    private WeaponType _activeWeapon = WeaponType.M4;
    private WeaponSpec _currentSpec = M4Spec;
    private bool _isReloading;
    private float _nextFireTime;
    private Coroutine _reloadCoroutine;

    // 3D Weapon visuals
    private readonly List<GameObject> _m4VisualRoots = new List<GameObject>();
    private GameObject _pistolVisualRoot;
    private Transform _muzzlePoint;
    private Light _muzzleFlashLight;
    private Coroutine _muzzleFlashCoroutine;

    // Viewmodel procedural motion (owner FPS only)
    private Vector3 _recoilPosOffset;
    private Vector3 _recoilRotEuler;
    private float _bobPhase;

    public WeaponType CurrentWeapon => _activeWeapon;
    public bool IsReloading => _isReloading;
    public bool IsAutoFire => _currentSpec.AutoFire;

    private void Awake()
    {
        CacheAndBuildWeaponVisuals();
        ResetAmmoPools();
    }

    public void InitializeForPlayer(PlayerController controller, bool isLocalOwner)
    {
        _ownerController = controller;
        _isLocalOwner = isLocalOwner;
        CacheAndBuildWeaponVisuals();
        ResetLoadout();
    }

    private void CacheAndBuildWeaponVisuals()
    {
        if (_m4VisualRoots.Count == 0)
        {
            for (int i = 0; i < transform.childCount; i++)
            {
                Transform child = transform.GetChild(i);
                if (child.name == "M19_VISUAL_ROOT" || child.name == "MuzzlePoint") continue;
                _m4VisualRoots.Add(child.gameObject);
            }
        }

        if (_pistolVisualRoot == null)
        {
            Transform existing = transform.Find("M19_VISUAL_ROOT");
            if (existing != null)
            {
                _pistolVisualRoot = existing.gameObject;
            }
            else
            {
                _pistolVisualRoot = BuildSecondaryPistolVisual();
            }
        }

        if (_muzzlePoint == null)
        {
            GameObject mp = new GameObject("MuzzlePoint");
            mp.transform.SetParent(transform, false);
            mp.transform.localPosition = new Vector3(0f, 0.045f, 0.52f);
            _muzzlePoint = mp.transform;

            _muzzleFlashLight = mp.AddComponent<Light>();
            _muzzleFlashLight.type = LightType.Point;
            _muzzleFlashLight.color = Palette.CombatAmber;
            _muzzleFlashLight.range = 4.5f;
            _muzzleFlashLight.intensity = 0f;
        }
    }

    private GameObject BuildSecondaryPistolVisual()
    {
        GameObject root = new GameObject("M19_VISUAL_ROOT");
        root.transform.SetParent(transform, false);
        root.transform.localPosition = new Vector3(0f, -0.02f, 0.08f);
        root.transform.localRotation = Quaternion.identity;

        GameObject handgunPrefab = Resources.Load<GameObject>("Meshes/Weapon/SK_Handgun_02");
        Material weaponMat = Resources.Load<Material>("Materials/Weapon/M_Weapon_Basic");

        if (handgunPrefab != null)
        {
            GameObject instance = Instantiate(handgunPrefab, root.transform, false);
            instance.name = "SK_Handgun_02";
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one;

            if (weaponMat != null)
            {
                Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
                foreach (Renderer r in renderers)
                {
                    Material[] mats = r.sharedMaterials;
                    for (int m = 0; m < mats.Length; m++)
                    {
                        if (mats[m] == null) mats[m] = weaponMat;
                    }
                    r.sharedMaterials = mats;
                }
            }
        }
        else
        {
            // Fallback sleek geometric low-poly handgun silhouette
            GameObject slide = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(slide.GetComponent<Collider>());
            slide.transform.SetParent(root.transform, false);
            slide.transform.localPosition = new Vector3(0f, 0.03f, 0.10f);
            slide.transform.localScale = new Vector3(0.036f, 0.045f, 0.22f);
            if (weaponMat != null) slide.GetComponent<Renderer>().sharedMaterial = weaponMat;
        }

        root.SetActive(false);
        return root;
    }

    private void ResetAmmoPools()
    {
        _magAmmo[WeaponType.M4] = M4Spec.MagSize;
        _reserveAmmo[WeaponType.M4] = M4Spec.StartReserve;
        _magAmmo[WeaponType.M19] = M19Spec.MagSize;
        _reserveAmmo[WeaponType.M19] = M19Spec.StartReserve;
    }

    public void ResetLoadout()
    {
        if (_reloadCoroutine != null)
        {
            StopCoroutine(_reloadCoroutine);
            _reloadCoroutine = null;
        }
        _isReloading = false;
        ResetAmmoPools();
        SelectWeapon(WeaponType.M4, true);
    }

    public void ToggleWeapon()
    {
        SelectWeapon(_activeWeapon == WeaponType.M4 ? WeaponType.M19 : WeaponType.M4);
    }

    public void SelectWeapon(WeaponType type, bool silent = false)
    {
        if (type != WeaponType.M4 && type != WeaponType.M19) type = WeaponType.M4;
        if (_activeWeapon == type && !silent && !_isReloading) return;

        if (_reloadCoroutine != null)
        {
            StopCoroutine(_reloadCoroutine);
            _reloadCoroutine = null;
        }
        _isReloading = false;

        _activeWeapon = type;
        _currentSpec = type == WeaponType.M19 ? M19Spec : M4Spec;

        // Keep serialized inspector mirrors updated for debugging
        rapidFire = _currentSpec.AutoFire;
        damage = _currentSpec.Damage;
        fireRate = _currentSpec.FireRate;
        range = _currentSpec.Range;
        maxAmmo = _currentSpec.MagSize;
        reloadTime = _currentSpec.ReloadSeconds;

        ApplyExternalWeaponVisual(type);

        if (_muzzlePoint != null)
        {
            _muzzlePoint.localPosition = type == WeaponType.M19
                ? new Vector3(0f, 0.04f, 0.26f)
                : new Vector3(0f, 0.045f, 0.52f);
        }

        _recoilPosOffset = new Vector3(0f, -0.08f, -0.04f);
        _recoilRotEuler = new Vector3(14f, 0f, 0f);

        if (_isLocalOwner)
        {
            if (!silent) ProceduralAudio.Play2D(ProceduralAudio.DryFire, 0.45f, 0.08f);
            RaiseAmmoHudEvent();
        }
    }

    public void ApplyExternalWeaponVisual(WeaponType type)
    {
        CacheAndBuildWeaponVisuals();
        bool showM4 = type != WeaponType.M19;
        for (int i = 0; i < _m4VisualRoots.Count; i++)
        {
            if (_m4VisualRoots[i] != null) _m4VisualRoots[i].SetActive(showM4);
        }
        if (_pistolVisualRoot != null)
        {
            _pistolVisualRoot.SetActive(!showM4);
        }
    }

    public void UpdateFirstPersonViewmodel(float dt, Vector2 moveInput, Vector2 lookInput, bool isAiming, bool isSprinting, bool isCrouching)
    {
        if (!_isLocalOwner) return;

        Vector3 baseHipPos = _activeWeapon == WeaponType.M19
            ? new Vector3(0.20f, -0.20f, 0.38f)
            : new Vector3(0.22f, -0.22f, 0.44f);

        Vector3 baseAdsPos = _activeWeapon == WeaponType.M19
            ? new Vector3(0.0f, -0.145f, 0.32f)
            : new Vector3(0.0f, -0.155f, 0.34f);

        Vector3 targetPos = isAiming && !_isReloading ? baseAdsPos : baseHipPos;
        Vector3 targetEuler = Vector3.zero;

        if (_isReloading)
        {
            targetPos += new Vector3(-0.04f, -0.09f, -0.05f);
            targetEuler += new Vector3(26f, -18f, -22f);
        }
        else if (isSprinting && !isAiming && moveInput.sqrMagnitude > 0.1f)
        {
            targetPos += new Vector3(-0.04f, -0.04f, -0.03f);
            targetEuler += new Vector3(8f, -22f, 12f);
        }

        // Subtle walk bob
        if (moveInput.sqrMagnitude > 0.05f)
        {
            float freq = isSprinting ? 13f : (isCrouching ? 6.5f : 9.5f);
            float amp = isAiming ? 0.0025f : (isSprinting ? 0.014f : 0.007f);
            _bobPhase += dt * freq;
            targetPos.x += Mathf.Cos(_bobPhase) * amp;
            targetPos.y += Mathf.Abs(Mathf.Sin(_bobPhase)) * amp * 1.15f;
        }
        else
        {
            _bobPhase = Mathf.Lerp(_bobPhase, 0f, dt * 6f);
        }

        // Mouse sway
        float swayX = Mathf.Clamp(-lookInput.x * 0.0012f, -0.025f, 0.025f);
        float swayY = Mathf.Clamp(-lookInput.y * 0.0012f, -0.025f, 0.025f);
        targetPos += new Vector3(swayX, swayY, 0f);

        // Recover recoil smoothly
        _recoilPosOffset = Vector3.Lerp(_recoilPosOffset, Vector3.zero, dt * 16f);
        _recoilRotEuler = Vector3.Lerp(_recoilRotEuler, Vector3.zero, dt * 14f);

        transform.localPosition = Vector3.Lerp(transform.localPosition, targetPos + _recoilPosOffset, dt * 18f);
        transform.localRotation = Quaternion.Slerp(transform.localRotation, Quaternion.Euler(targetEuler + _recoilRotEuler), dt * 18f);
    }

    // Legacy entry point preserved
    public void Shoot()
    {
        Transform origin = Camera.main != null ? Camera.main.transform : transform;
        TryShoot(origin, false, out _, out _);
    }

    public bool TryShoot(Transform aimOrigin, bool isAiming, out float recoilPitch, out float recoilYaw)
    {
        recoilPitch = 0f;
        recoilYaw = 0f;

        if (_isReloading) return false;
        if (Time.time < _nextFireTime) return false;

        int curMag = _magAmmo[_activeWeapon];
        if (curMag <= 0)
        {
            _nextFireTime = Time.time + 0.22f;
            ProceduralAudio.Play2D(ProceduralAudio.DryFire, 0.55f, 0.04f);
            TryStartReload();
            return false;
        }

        _nextFireTime = Time.time + (1f / Mathf.Max(1f, _currentSpec.FireRate));
        _magAmmo[_activeWeapon] = curMag - 1;
        RaiseAmmoHudEvent();

        // Viewmodel & camera kick
        _recoilPosOffset += new Vector3(0f, 0.008f, -0.045f);
        _recoilRotEuler += new Vector3(-6.5f, Random.Range(-1.4f, 1.4f), Random.Range(-1.8f, 1.8f));
        recoilPitch = _currentSpec.RecoilPitch * (isAiming ? 0.72f : 1f);
        recoilYaw = Random.Range(-_currentSpec.RecoilYaw, _currentSpec.RecoilYaw);

        // Build ray with tight tactical spread
        float spread = isAiming ? _currentSpec.AdsSpread : _currentSpec.HipSpread;
        Vector3 shotDir = (aimOrigin.forward +
                           aimOrigin.right * Random.Range(-spread, spread) +
                           aimOrigin.up * Random.Range(-spread, spread)).normalized;

        Vector3 rayStart = aimOrigin.position;
        Vector3 tracerEnd = rayStart + shotDir * _currentSpec.Range;

        RaycastHit[] hits = Physics.RaycastAll(rayStart, shotDir, _currentSpec.Range, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        Transform myRoot = transform.root;
        for (int i = 0; i < hits.Length; i++)
        {
            RaycastHit hit = hits[i];
            if (hit.transform == null || hit.transform.root == myRoot) continue;

            tracerEnd = hit.point;
            PlayerNetworkHealth victimHealth = hit.collider.GetComponentInParent<PlayerNetworkHealth>();
            if (victimHealth != null && !victimHealth.IsPlayerDead)
            {
                PlayerController victimCtrl = victimHealth.GetComponent<PlayerController>();
                float headThreshold = victimCtrl != null && victimCtrl.IsCrouching ? 0.85f : 1.38f;
                bool isHeadshot = (hit.point.y - victimHealth.transform.position.y) >= headThreshold;
                int finalDamage = isHeadshot ? _currentSpec.Damage * 2 : _currentSpec.Damage;

                ulong attackerNetObjId = _ownerController != null ? _ownerController.NetworkObjectId : ulong.MaxValue;
                victimHealth.DealDamageRpc(finalDamage, attackerNetObjId, _currentSpec.ShortFeedName, isHeadshot);
            }
            else
            {
                SentryTurretController hitTurret = hit.collider.GetComponentInParent<SentryTurretController>();
                ulong attackerNetObjId = _ownerController != null ? _ownerController.NetworkObjectId : ulong.MaxValue;
                if (hitTurret != null && !hitTurret.IsDestroyed && hitTurret.OwnerNetObjId != attackerNetObjId)
                {
                    if (GameManager.Instance != null)
                    {
                        GameManager.Instance.DealTurretDamageRpc(hitTurret.TurretId, _currentSpec.Damage, attackerNetObjId);
                    }
                    if (_isLocalOwner && EventManager.Instance != null)
                    {
                        EventManager.Instance.Raise(new HitmarkerEvent { eIsKill = false, eIsHeadshot = false });
                    }
                }
                SpawnImpactSpark(hit.point, hit.normal);
            }
            break;
        }

        // Local crisp audio + tracer + muzzle flash
        AudioClip shotClip = _activeWeapon == WeaponType.M19 ? ProceduralAudio.PistolShot : ProceduralAudio.RifleShot;
        ProceduralAudio.Play2D(shotClip, 0.75f, 0.05f);
        TriggerLocalMuzzleAndTracer(tracerEnd);

        // Notify server so remote players see & hear the shot
        if (_ownerController != null)
        {
            _ownerController.ReportWeaponShotRpc(tracerEnd, (int)_activeWeapon);
        }

        if (_magAmmo[_activeWeapon] == 0 && _reserveAmmo[_activeWeapon] > 0)
        {
            TryStartReload();
        }

        return true;
    }

    public void TryStartReload()
    {
        if (_isReloading) return;
        if (_magAmmo[_activeWeapon] >= _currentSpec.MagSize) return;
        if (_reserveAmmo[_activeWeapon] <= 0) return;

        _reloadCoroutine = StartCoroutine(ReloadRoutine());
    }

    private IEnumerator ReloadRoutine()
    {
        _isReloading = true;
        RaiseAmmoHudEvent();
        ProceduralAudio.Play2D(ProceduralAudio.Reload, 0.70f, 0.04f);

        yield return new WaitForSeconds(_currentSpec.ReloadSeconds);

        int needed = _currentSpec.MagSize - _magAmmo[_activeWeapon];
        int available = _reserveAmmo[_activeWeapon];
        int load = Mathf.Min(needed, available);

        _magAmmo[_activeWeapon] += load;
        _reserveAmmo[_activeWeapon] -= load;
        _isReloading = false;
        _reloadCoroutine = null;

        ProceduralAudio.Play2D(ProceduralAudio.Reload, 0.55f, 0.08f);
        RaiseAmmoHudEvent();
    }

    private void RaiseAmmoHudEvent()
    {
        if (!_isLocalOwner || EventManager.Instance == null) return;
        EventManager.Instance.Raise(new PlayerMagChangedEvent
        {
            eMag = _magAmmo[_activeWeapon],
            eReserveAmmo = _reserveAmmo[_activeWeapon],
            eWeaponType = _activeWeapon,
            eWeaponName = _currentSpec.DisplayName,
            eIsReloading = _isReloading
        });
    }

    public void PlayRemoteShotEffects(Vector3 endPoint, WeaponType type)
    {
        Vector3 origin = _muzzlePoint != null ? _muzzlePoint.position : transform.position + Vector3.up * 1.3f;
        AudioClip clip = type == WeaponType.M19 ? ProceduralAudio.PistolShot : ProceduralAudio.RifleShot;
        ProceduralAudio.Play3D(clip, origin, 0.85f, 0.06f, 55f);
        TriggerMuzzleFlashLight();
        SpawnTracerLine(origin, endPoint);
    }

    private void TriggerLocalMuzzleAndTracer(Vector3 endPoint)
    {
        Vector3 origin = _muzzlePoint != null ? _muzzlePoint.position : transform.position;
        TriggerMuzzleFlashLight();
        SpawnTracerLine(origin, endPoint);
    }

    private void TriggerMuzzleFlashLight()
    {
        if (_muzzleFlashLight == null || !gameObject.activeInHierarchy) return;
        if (_muzzleFlashCoroutine != null) StopCoroutine(_muzzleFlashCoroutine);
        _muzzleFlashCoroutine = StartCoroutine(FlashLightCoroutine());
    }

    private IEnumerator FlashLightCoroutine()
    {
        _muzzleFlashLight.intensity = 3.2f;
        yield return new WaitForSeconds(0.04f);
        if (_muzzleFlashLight != null) _muzzleFlashLight.intensity = 0f;
        _muzzleFlashCoroutine = null;
    }

    private static void SpawnTracerLine(Vector3 start, Vector3 end)
    {
        GameObject go = new GameObject("BulletTracer");
        LineRenderer lr = go.AddComponent<LineRenderer>();
        Shader sh = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
        Material mat = new Material(sh);
        lr.material = mat;
        lr.positionCount = 2;
        lr.SetPosition(0, start);
        lr.SetPosition(1, end);
        lr.startWidth = 0.022f;
        lr.endWidth = 0.008f;
        lr.startColor = Palette.CombatAmber;
        lr.endColor = new Color(Palette.AccentCyan.r, Palette.AccentCyan.g, Palette.AccentCyan.b, 0.25f);
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        Destroy(mat, 0.075f);
        Destroy(go, 0.075f);
    }

    private static void SpawnImpactSpark(Vector3 point, Vector3 normal)
    {
        GameObject spark = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(spark.GetComponent<Collider>());
        spark.transform.position = point + normal * 0.02f;
        spark.transform.localScale = new Vector3(0.07f, 0.07f, 0.07f);
        Renderer r = spark.GetComponent<Renderer>();
        Shader sh = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
        Material mat = new Material(sh) { color = Palette.CombatAmber };
        if (r != null) r.material = mat;
        Destroy(mat, 0.14f);
        Destroy(spark, 0.14f);
    }
}
