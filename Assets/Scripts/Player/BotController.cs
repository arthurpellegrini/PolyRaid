using System.Collections.Generic;
using Player;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Server-authoritative Deathmatch AI brain attached to server-spawned Bot instances of PlayerPrefab.
/// Uses zero-NavMesh multi-whisker 3D steering, spawn-graph patrol, combat strafe, and 4 difficulty profiles.
/// </summary>
public class BotController : MonoBehaviour
{
    public struct DifficultyProfile
    {
        public float MoveSpeed;
        public float StrafeSpeed;
        public float SightRange;
        public float SightFovDeg;
        public float ReactionSeconds;
        public float TurnDegPerSec;
        public float AimSpreadDeg;
        public float HeadshotChance;
        public int BurstMin;
        public int BurstMax;
        public float BurstPauseSeconds;
        public float FireIntervalM4;
        public float FireIntervalM19;
        public int DamageM4;
        public int DamageM19;
        public bool CanCrouch;
        public bool CanJumpDodge;
        public bool CanThrowGrenade;
    }

    private static readonly DifficultyProfile EasyProfile = new DifficultyProfile
    {
        MoveSpeed = 4.1f, StrafeSpeed = 2.5f, SightRange = 36f, SightFovDeg = 115f,
        ReactionSeconds = 0.65f, TurnDegPerSec = 150f, AimSpreadDeg = 5.8f, HeadshotChance = 0.02f,
        BurstMin = 2, BurstMax = 4, BurstPauseSeconds = 0.72f, FireIntervalM4 = 0.16f, FireIntervalM19 = 0.30f,
        DamageM4 = 12, DamageM19 = 18, CanCrouch = false, CanJumpDodge = false, CanThrowGrenade = false
    };

    private static readonly DifficultyProfile NormalProfile = new DifficultyProfile
    {
        MoveSpeed = 5.1f, StrafeSpeed = 3.8f, SightRange = 52f, SightFovDeg = 150f,
        ReactionSeconds = 0.36f, TurnDegPerSec = 260f, AimSpreadDeg = 3.2f, HeadshotChance = 0.06f,
        BurstMin = 4, BurstMax = 7, BurstPauseSeconds = 0.42f, FireIntervalM4 = 0.12f, FireIntervalM19 = 0.22f,
        DamageM4 = 16, DamageM19 = 24, CanCrouch = true, CanJumpDodge = false, CanThrowGrenade = false
    };

    private static readonly DifficultyProfile HardProfile = new DifficultyProfile
    {
        MoveSpeed = 5.8f, StrafeSpeed = 4.8f, SightRange = 70f, SightFovDeg = 200f,
        ReactionSeconds = 0.20f, TurnDegPerSec = 400f, AimSpreadDeg = 1.65f, HeadshotChance = 0.12f,
        BurstMin = 5, BurstMax = 9, BurstPauseSeconds = 0.25f, FireIntervalM4 = 0.10f, FireIntervalM19 = 0.18f,
        DamageM4 = 20, DamageM19 = 30, CanCrouch = true, CanJumpDodge = true, CanThrowGrenade = true
    };

    private static readonly DifficultyProfile VeteranProfile = new DifficultyProfile
    {
        MoveSpeed = 6.5f, StrafeSpeed = 5.5f, SightRange = 90f, SightFovDeg = 360f,
        ReactionSeconds = 0.10f, TurnDegPerSec = 580f, AimSpreadDeg = 0.85f, HeadshotChance = 0.20f,
        BurstMin = 6, BurstMax = 11, BurstPauseSeconds = 0.16f, FireIntervalM4 = 0.095f, FireIntervalM19 = 0.16f,
        DamageM4 = 22, DamageM19 = 34, CanCrouch = true, CanJumpDodge = true, CanThrowGrenade = true
    };

    private CharacterController _controller;
    private PlayerController _playerController;
    private PlayerNetworkHealth _health;

    private BotDifficulty _difficulty = BotDifficulty.Normal;
    private DifficultyProfile _profile = NormalProfile;
    private WeaponType _equippedWeapon = WeaponType.M4;

    // Perception & target tracking
    private PlayerNetworkHealth _currentTarget;
    private ulong _alertedAttackerNetObjId = ulong.MaxValue;
    private float _alertedUntil;
    private float _nextScanTime;
    private float _targetFirstSeenTime;
    private Vector3 _lastKnownTargetPos;
    private float _lastKnownTargetExpireTime;
    private bool _hasLineOfSight;

    // Navigation & steering
    private Vector3 _patrolGoal;
    private bool _hasPatrolGoal;
    private float _repathAtTime;
    private Vector3 _planarVelocity;
    private float _verticalVelocity;
    private float _strafeSign = 1f;
    private float _nextStrafeFlipTime;
    private float _nextStuckCheckTime;
    private Vector3 _lastStuckCheckPos;
    private float _nextJumpAllowedTime;
    private float _crouchUntilTime;
    private float _nextPostureDecisionTime;

    // Combat cadence
    private int _shotsLeftInBurst;
    private float _nextFireTime;
    private int _grenadesLeft = 2;
    private float _nextGrenadeAllowedTime;

    public BotDifficulty Difficulty => _difficulty;

    public void InitializeServer(BotDifficulty difficulty)
    {
        _controller = GetComponent<CharacterController>();
        _playerController = GetComponent<PlayerController>();
        _health = GetComponent<PlayerNetworkHealth>();

        SetDifficulty(difficulty);
        ResetCombatStateOnSpawn();
    }

    public void SetDifficulty(BotDifficulty difficulty)
    {
        _difficulty = difficulty;
        switch (difficulty)
        {
            case BotDifficulty.Easy: _profile = EasyProfile; break;
            case BotDifficulty.Hard: _profile = HardProfile; break;
            case BotDifficulty.Veteran: _profile = VeteranProfile; break;
            default: _profile = NormalProfile; break;
        }
    }

    public void NotifyDamagedByServer(ulong attackerNetObjId)
    {
        if (attackerNetObjId == ulong.MaxValue || (_health != null && attackerNetObjId == _health.NetworkObjectId)) return;
        _alertedAttackerNetObjId = attackerNetObjId;
        _alertedUntil = Time.time + 3.5f;
        _nextScanTime = 0f; // Immediate scan on hit
    }

    public void OnServerRespawned(Vector3 spawnPos, Quaternion spawnRot)
    {
        if (_playerController != null)
        {
            _playerController.TeleportTo(spawnPos, spawnRot);
        }
        else
        {
            if (_controller != null) _controller.enabled = false;
            transform.SetPositionAndRotation(spawnPos, Quaternion.Euler(0f, spawnRot.eulerAngles.y, 0f));
            Physics.SyncTransforms();
            if (_controller != null) _controller.enabled = true;
        }

        ResetCombatStateOnSpawn();
    }

    private void ResetCombatStateOnSpawn()
    {
        _currentTarget = null;
        _hasLineOfSight = false;
        _hasPatrolGoal = false;
        _planarVelocity = Vector3.zero;
        _verticalVelocity = -2f;
        _grenadesLeft = _profile.CanThrowGrenade ? 2 : 0;
        _nextGrenadeAllowedTime = Time.time + Random.Range(4f, 8f);
        _shotsLeftInBurst = Random.Range(_profile.BurstMin, _profile.BurstMax + 1);
        _nextFireTime = Time.time + 0.5f;
        _lastStuckCheckPos = transform.position;
        _nextStuckCheckTime = Time.time + 0.85f;

        // Mostly M4 Carbine, occasional M19 Pistol switch
        _equippedWeapon = Random.value < 0.80f ? WeaponType.M4 : WeaponType.M19;
        if (_playerController != null)
        {
            _playerController.SetBotWeaponServer(_equippedWeapon);
            _playerController.SetBotCrouchServer(false);
        }
    }

    private void Update()
    {
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer) return;
        if (_health == null || !_health.IsSpawned || _health.IsPlayerDead) return;
        if (_controller == null || !_controller.enabled) return;

        bool matchRunning = GameManager.Instance != null &&
                            (GameManager.Instance.IsPlaying || GameManager.Instance.IsPaused) &&
                            !GameManager.Instance.IsGameOver;

        if (!matchRunning)
        {
            ApplyGravityAndMove(Vector3.zero, 0f);
            return;
        }

        float dt = Time.deltaTime;

        if (Time.time >= _nextScanTime)
        {
            _nextScanTime = Time.time + 0.14f;
            ScanForTargets();
        }

        if (_currentTarget != null && (_currentTarget.IsPlayerDead || !_currentTarget.IsSpawned))
        {
            _currentTarget = null;
            _hasLineOfSight = false;
        }

        // Bots on Normal+ call in earned CoD Killstreaks!
        if (_difficulty >= BotDifficulty.Normal &&
            _health.AvailableStreaksMask.Value != 0 &&
            GameManager.Instance != null &&
            Random.value < dt * 0.85f)
        {
            Vector3 aimOrigin = transform.position + Vector3.up * 1.5f;
            Vector3 aimFwd = _currentTarget != null
                ? (_currentTarget.transform.position - aimOrigin).normalized
                : transform.forward;
            GameManager.Instance.TryActivateKillstreakServer(_health, 0, aimOrigin, aimFwd);
        }

        if (_currentTarget != null && _hasLineOfSight)
        {
            UpdateCombatBehaviour(dt);
        }
        else
        {
            UpdatePatrolOrPursuitBehaviour(dt);
        }
    }

    private void ScanForTargets()
    {
        PlayerNetworkHealth[] all = FindObjectsByType<PlayerNetworkHealth>();
        Vector3 eyePos = transform.position + Vector3.up * 1.50f;
        Vector3 fwd = transform.forward;

        PlayerNetworkHealth bestTarget = null;
        float bestScore = float.MaxValue;

        for (int i = 0; i < all.Length; i++)
        {
            PlayerNetworkHealth candidate = all[i];
            if (candidate == null || !candidate.IsSpawned || candidate.IsPlayerDead) continue;
            if (candidate.NetworkObjectId == _health.NetworkObjectId) continue;

            Vector3 targetChest = candidate.transform.position + Vector3.up * 1.18f;
            Vector3 toTarget = targetChest - eyePos;
            float dist = toTarget.magnitude;
            if (dist > _profile.SightRange || dist < 0.2f) continue;

            bool isAlertedAttacker = Time.time < _alertedUntil && candidate.NetworkObjectId == _alertedAttackerNetObjId;
            bool closeFootsteps = dist <= 10.5f;

            if (!isAlertedAttacker && !closeFootsteps && _profile.SightFovDeg < 359f)
            {
                Vector3 flatDir = new Vector3(toTarget.x, 0f, toTarget.z).normalized;
                float angle = Vector3.Angle(fwd, flatDir);
                if (angle > _profile.SightFovDeg * 0.5f) continue;
            }

            if (!HasClearLineOfSight(eyePos, candidate)) continue;

            // Slight preference to keep current target to avoid jittery target-Thrashing
            float priorityDist = candidate == _currentTarget ? dist * 0.80f : dist;
            if (isAlertedAttacker) priorityDist *= 0.65f;

            if (priorityDist < bestScore)
            {
                bestScore = priorityDist;
                bestTarget = candidate;
            }
        }

        if (bestTarget != null)
        {
            if (_currentTarget != bestTarget)
            {
                _currentTarget = bestTarget;
                _targetFirstSeenTime = Time.time;
                _shotsLeftInBurst = Random.Range(_profile.BurstMin, _profile.BurstMax + 1);
            }
            _hasLineOfSight = true;
            _lastKnownTargetPos = bestTarget.transform.position;
            _lastKnownTargetExpireTime = Time.time + 4.5f;
        }
        else
        {
            _hasLineOfSight = false;
            if (Time.time >= _lastKnownTargetExpireTime)
            {
                _currentTarget = null;
            }
        }
    }

    private bool HasClearLineOfSight(Vector3 eyePos, PlayerNetworkHealth target)
    {
        Vector3 chest = target.transform.position + Vector3.up * 1.22f;
        Vector3 dir = chest - eyePos;
        float dist = dir.magnitude;
        if (dist <= 0.05f) return true;

        RaycastHit[] hits = Physics.RaycastAll(eyePos, dir / dist, dist, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        Transform myRoot = transform.root;
        Transform targetRoot = target.transform.root;

        for (int i = 0; i < hits.Length; i++)
        {
            Transform h = hits[i].transform;
            if (h == null || h.root == myRoot) continue;
            return h.root == targetRoot;
        }

        return true;
    }

    private void UpdateCombatBehaviour(float dt)
    {
        Vector3 targetPos = _currentTarget.transform.position;
        Vector3 flatToTarget = targetPos - transform.position;
        flatToTarget.y = 0f;
        float dist = flatToTarget.magnitude;

        // Smooth yaw turn toward target
        if (flatToTarget.sqrMagnitude > 0.01f)
        {
            Quaternion desiredRot = Quaternion.LookRotation(flatToTarget.normalized, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, desiredRot, _profile.TurnDegPerSec * dt);
        }

        // Combat footwork: strafe + range control
        if (Time.time >= _nextStrafeFlipTime)
        {
            _strafeSign = Random.value < 0.5f ? -1f : 1f;
            _nextStrafeFlipTime = Time.time + Random.Range(0.75f, 1.85f);
        }

        // Flip strafe immediately if lateral wall is close
        Vector3 sideCheckOrigin = transform.position + Vector3.up * 0.9f;
        if (IsBlockedInDirection(sideCheckOrigin, transform.right * _strafeSign, 1.35f))
        {
            _strafeSign = -_strafeSign;
            _nextStrafeFlipTime = Time.time + 0.9f;
        }

        float forwardFactor = 0f;
        if (dist > 22f) forwardFactor = 0.85f;
        else if (dist < 7.5f) forwardFactor = -0.65f;

        Vector3 desiredMoveDir = (transform.right * _strafeSign + transform.forward * forwardFactor).normalized;
        desiredMoveDir = SteerAroundObstacles(desiredMoveDir);

        // Tactical crouch / jump-dodge on higher difficulties
        if (Time.time >= _nextPostureDecisionTime)
        {
            _nextPostureDecisionTime = Time.time + Random.Range(1.1f, 2.3f);
            if (_profile.CanCrouch && Random.value < 0.28f)
            {
                _crouchUntilTime = Time.time + Random.Range(0.55f, 1.15f);
            }
            else if (_profile.CanJumpDodge && _controller.isGrounded && Time.time >= _nextJumpAllowedTime && Random.value < 0.22f)
            {
                TriggerJump();
            }
        }

        bool crouching = _profile.CanCrouch && Time.time < _crouchUntilTime;
        if (_playerController != null && _playerController.IsCrouching != crouching)
        {
            _playerController.SetBotCrouchServer(crouching);
        }

        // Switch to pistol occasionally at close range
        WeaponType desiredWeapon = dist < 11f && _difficulty >= BotDifficulty.Normal ? WeaponType.M19 : WeaponType.M4;
        if (desiredWeapon != _equippedWeapon && Random.value < 0.02f)
        {
            _equippedWeapon = desiredWeapon;
            if (_playerController != null) _playerController.SetBotWeaponServer(_equippedWeapon);
        }

        float moveSpd = crouching ? 3.0f : _profile.StrafeSpeed;
        ApplyGravityAndMove(desiredMoveDir, moveSpd);

        // Fire once reaction delay has elapsed and bot is reasonably facing the target
        if (Time.time - _targetFirstSeenTime >= _profile.ReactionSeconds && Time.time >= _nextFireTime)
        {
            float aimAngle = flatToTarget.sqrMagnitude > 0.01f
                ? Vector3.Angle(transform.forward, flatToTarget.normalized)
                : 0f;

            if (aimAngle <= 24f)
            {
                FireBotWeaponAtTarget(_currentTarget);
            }
        }
    }

    private void UpdatePatrolOrPursuitBehaviour(float dt)
    {
        if (_playerController != null && _playerController.IsCrouching)
        {
            _playerController.SetBotCrouchServer(false);
        }

        // If an enemy just broke LOS behind cover on Hard/Veteran, consider flushing with a Frag Grenade!
        if (_profile.CanThrowGrenade &&
            _grenadesLeft > 0 &&
            Time.time < _lastKnownTargetExpireTime &&
            Time.time >= _nextGrenadeAllowedTime)
        {
            float coverDist = Vector3.Distance(transform.position, _lastKnownTargetPos);
            if (coverDist >= 8f && coverDist <= 22f)
            {
                _grenadesLeft--;
                _nextGrenadeAllowedTime = Time.time + 9f;
                Vector3 toCover = (_lastKnownTargetPos - transform.position).normalized;
                Vector3 origin = transform.position + Vector3.up * 1.45f + toCover * 0.65f;
                Vector3 vel = toCover * Mathf.Clamp(coverDist * 0.85f, 10f, 17f) + Vector3.up * 4.2f;
                if (_playerController != null) _playerController.TriggerBotGrenadeServer(origin, vel);
            }
        }

        Vector3 goal = _patrolGoal;
        if (Time.time < _lastKnownTargetExpireTime)
        {
            goal = _lastKnownTargetPos;
            _hasPatrolGoal = true;
        }
        else if (!_hasPatrolGoal || Time.time >= _repathAtTime || Vector3.Distance(transform.position, _patrolGoal) < 2.2f)
        {
            PickNextArenaWaypoint();
            goal = _patrolGoal;
        }

        Vector3 flatToGoal = goal - transform.position;
        flatToGoal.y = 0f;
        Vector3 wishDir = flatToGoal.sqrMagnitude > 0.04f ? flatToGoal.normalized : transform.forward;
        Vector3 steeredDir = SteerAroundObstacles(wishDir);

        if (steeredDir.sqrMagnitude > 0.01f)
        {
            Quaternion targetRot = Quaternion.LookRotation(steeredDir, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, 320f * dt);
        }

        // Anti-stuck check & low-curb jump
        CheckLowObstacleAndStuckState();

        ApplyGravityAndMove(steeredDir, _profile.MoveSpeed);
    }

    private void PickNextArenaWaypoint()
    {
        _repathAtTime = Time.time + Random.Range(4.0f, 7.5f);
        _hasPatrolGoal = true;

        IReadOnlyList<Transform> spawns = LevelManager.Instance != null ? LevelManager.Instance.ActiveSpawnPoints : null;
        if (spawns != null && spawns.Count > 0)
        {
            // On Normal+, bias patrol toward a live opponent's general sector to keep Deathmatch action lively
            if (_difficulty >= BotDifficulty.Normal && Random.value < 0.65f)
            {
                PlayerNetworkHealth[] all = FindObjectsByType<PlayerNetworkHealth>();
                List<PlayerNetworkHealth> enemies = new List<PlayerNetworkHealth>();
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i] != null && all[i].IsSpawned && !all[i].IsPlayerDead && all[i].NetworkObjectId != _health.NetworkObjectId)
                    {
                        enemies.Add(all[i]);
                    }
                }

                if (enemies.Count > 0)
                {
                    Vector3 enemyPos = enemies[Random.Range(0, enemies.Count)].transform.position;
                    Transform closestSpawn = null;
                    float bestD = float.MaxValue;
                    for (int s = 0; s < spawns.Count; s++)
                    {
                        if (spawns[s] == null) continue;
                        float d = (spawns[s].position - enemyPos).sqrMagnitude;
                        if (d < bestD && Vector3.Distance(transform.position, spawns[s].position) > 4f)
                        {
                            bestD = d;
                            closestSpawn = spawns[s];
                        }
                    }
                    if (closestSpawn != null)
                    {
                        _patrolGoal = closestSpawn.position + new Vector3(Random.Range(-2.5f, 2.5f), 0f, Random.Range(-2.5f, 2.5f));
                        return;
                    }
                }
            }

            Transform pick = spawns[Random.Range(0, spawns.Count)];
            if (pick != null)
            {
                _patrolGoal = pick.position + new Vector3(Random.Range(-2.5f, 2.5f), 0f, Random.Range(-2.5f, 2.5f));
                return;
            }
        }

        Vector2 rnd = Random.insideUnitCircle.normalized * Random.Range(8f, 18f);
        _patrolGoal = transform.position + new Vector3(rnd.x, 0f, rnd.y);
    }

    private Vector3 SteerAroundObstacles(Vector3 desiredDir)
    {
        if (desiredDir.sqrMagnitude < 0.001f) return Vector3.zero;
        Vector3 origin = transform.position + Vector3.up * 0.92f;

        if (!IsBlockedInDirection(origin, desiredDir, 2.1f))
        {
            return desiredDir;
        }

        float[] candidateAngles = { -35f, 35f, -70f, 70f, -110f, 110f, 165f };
        float bestClearDist = -1f;
        Vector3 bestDir = -desiredDir;

        for (int i = 0; i < candidateAngles.Length; i++)
        {
            Vector3 testDir = Quaternion.Euler(0f, candidateAngles[i], 0f) * desiredDir;
            float clearDist = MeasureClearDistance(origin, testDir, 3.4f);
            if (clearDist > bestClearDist)
            {
                bestClearDist = clearDist;
                bestDir = testDir;
            }
        }

        return bestDir.normalized;
    }

    private bool IsBlockedInDirection(Vector3 origin, Vector3 dir, float maxDist)
    {
        return MeasureClearDistance(origin, dir, maxDist) < maxDist - 0.05f;
    }

    private float MeasureClearDistance(Vector3 origin, Vector3 dir, float maxDist)
    {
        RaycastHit[] hits = Physics.RaycastAll(origin, dir.normalized, maxDist, ~0, QueryTriggerInteraction.Ignore);
        Transform myRoot = transform.root;
        float nearest = maxDist;

        for (int i = 0; i < hits.Length; i++)
        {
            if (hits[i].transform == null || hits[i].transform.root == myRoot) continue;
            if (hits[i].distance < nearest) nearest = hits[i].distance;
        }
        return nearest;
    }

    private void CheckLowObstacleAndStuckState()
    {
        // Step/hop over low obstacles if knee height is blocked while head height is clear
        if (_controller.isGrounded && Time.time >= _nextJumpAllowedTime)
        {
            Vector3 knee = transform.position + Vector3.up * 0.38f;
            Vector3 chest = transform.position + Vector3.up * 1.28f;
            if (IsBlockedInDirection(knee, transform.forward, 1.15f) && !IsBlockedInDirection(chest, transform.forward, 1.55f))
            {
                TriggerJump();
            }
        }

        if (Time.time >= _nextStuckCheckTime)
        {
            Vector3 flatDelta = transform.position - _lastStuckCheckPos;
            flatDelta.y = 0f;
            _lastStuckCheckPos = transform.position;
            _nextStuckCheckTime = Time.time + 0.85f;

            if (flatDelta.magnitude < 0.28f)
            {
                transform.Rotate(Vector3.up * Random.Range(105f, 165f) * (Random.value < 0.5f ? -1f : 1f));
                PickNextArenaWaypoint();
                if (_controller.isGrounded && Time.time >= _nextJumpAllowedTime)
                {
                    TriggerJump();
                }
            }
        }
    }

    private void TriggerJump()
    {
        _verticalVelocity = Mathf.Sqrt(1.20f * -2f * -18.0f);
        _nextJumpAllowedTime = Time.time + 1.15f;
    }

    private void ApplyGravityAndMove(Vector3 moveDir, float targetSpeed)
    {
        float dt = Time.deltaTime;
        if (_controller.isGrounded && _verticalVelocity < 0f)
        {
            _verticalVelocity = -2f;
        }
        else if (_verticalVelocity < 53f)
        {
            _verticalVelocity += -18.0f * dt;
        }

        Vector3 desiredPlanar = moveDir * targetSpeed;
        _planarVelocity = Vector3.MoveTowards(_planarVelocity, desiredPlanar, 42f * dt);

        Vector3 motion = (_planarVelocity + new Vector3(0f, _verticalVelocity, 0f)) * dt;
        _controller.Move(motion);

        if (_playerController != null && _playerController.CharacterAnimator != null)
        {
            Vector3 localVel = transform.InverseTransformDirection(_planarVelocity);
            _playerController.CharacterAnimator.SetFloat(_playerController.AnimVelXHash, localVel.x);
            _playerController.CharacterAnimator.SetFloat(_playerController.AnimVelYHash, localVel.z);
        }
    }

    private void FireBotWeaponAtTarget(PlayerNetworkHealth target)
    {
        bool wantHeadshot = Random.value < _profile.HeadshotChance;
        Vector3 aimPoint = target.transform.position + Vector3.up * (wantHeadshot ? 1.50f : 1.10f);
        Vector3 muzzleOrigin = transform.position + Vector3.up * 1.44f + transform.forward * 0.35f;

        Vector3 perfectDir = (aimPoint - muzzleOrigin).normalized;
        Quaternion spreadRot = Quaternion.Euler(
            Random.Range(-_profile.AimSpreadDeg, _profile.AimSpreadDeg),
            Random.Range(-_profile.AimSpreadDeg, _profile.AimSpreadDeg),
            0f);
        Vector3 shotDir = (spreadRot * perfectDir).normalized;

        float maxRange = 100f;
        Vector3 tracerEnd = muzzleOrigin + shotDir * maxRange;

        RaycastHit[] hits = Physics.RaycastAll(muzzleOrigin, shotDir, maxRange, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        Transform myRoot = transform.root;
        for (int i = 0; i < hits.Length; i++)
        {
            RaycastHit hit = hits[i];
            if (hit.transform == null || hit.transform.root == myRoot) continue;

            tracerEnd = hit.point;
            PlayerNetworkHealth hitHp = hit.collider.GetComponentInParent<PlayerNetworkHealth>();
            if (hitHp != null && !hitHp.IsPlayerDead)
            {
                PlayerController victimCtrl = hitHp.GetComponent<PlayerController>();
                float hsHeight = victimCtrl != null && victimCtrl.IsCrouching ? 0.85f : 1.38f;
                bool isHs = (hit.point.y - hitHp.transform.position.y) >= hsHeight;
                int baseDmg = _equippedWeapon == WeaponType.M19 ? _profile.DamageM19 : _profile.DamageM4;
                int finalDmg = isHs ? Mathf.RoundToInt(baseDmg * 1.6f) : baseDmg;
                string wName = _equippedWeapon == WeaponType.M19 ? "M19" : "M4";

                hitHp.ApplyDamageServer(finalDmg, _health.NetworkObjectId, wName, isHs, hit.point);
            }
            break;
        }

        if (_playerController != null)
        {
            _playerController.TriggerBotShotEffectsServer(tracerEnd, _equippedWeapon);
        }

        _shotsLeftInBurst--;
        if (_shotsLeftInBurst <= 0)
        {
            _shotsLeftInBurst = Random.Range(_profile.BurstMin, _profile.BurstMax + 1);
            _nextFireTime = Time.time + _profile.BurstPauseSeconds + Random.Range(0f, 0.18f);
        }
        else
        {
            float baseInterval = _equippedWeapon == WeaponType.M19 ? _profile.FireIntervalM19 : _profile.FireIntervalM4;
            _nextFireTime = Time.time + baseInterval;
        }
    }
}
