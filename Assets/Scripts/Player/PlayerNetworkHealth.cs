using System.Collections;
using Player;
using SDD.Events;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

public class PlayerNetworkHealth : NetworkBehaviour
{
    public const int MaxHealth = 100;
    public const float RespawnDelaySeconds = 3.0f;

    public NetworkVariable<int> Health = new NetworkVariable<int>(
        MaxHealth, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    public NetworkVariable<int> Kills = new NetworkVariable<int>(
        0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    public NetworkVariable<int> Deaths = new NetworkVariable<int>(
        0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    public NetworkVariable<int> Score = new NetworkVariable<int>(
        0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    public NetworkVariable<bool> IsDead = new NetworkVariable<bool>(
        false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    public NetworkVariable<bool> IsBot = new NetworkVariable<bool>(
        false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    public NetworkVariable<int> CurrentStreak = new NetworkVariable<int>(
        0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    public NetworkVariable<int> AvailableStreaksMask = new NetworkVariable<int>(
        0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    public NetworkVariable<FixedString32Bytes> PlayerName = new NetworkVariable<FixedString32Bytes>(
        default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    public bool IsPlayerDead => IsDead.Value;
    public bool IsLocalHuman => IsOwner && NetworkObject != null && NetworkObject.IsPlayerObject && !IsBot.Value;
    public int GetHealthPoint() => Health.Value;
    public string DisplayName => PlayerName.Value.Length > 0 ? PlayerName.Value.ToString() : $"Agent_{OwnerClientId + 1}";

    private PlayerController _playerController;
    private BotController _botController;
    private CharacterController _characterController;
    private Coroutine _serverRespawnCoroutine;
    private Coroutine _localCountdownCoroutine;
    private float _spawnImmunityUntil;

    private void Awake()
    {
        _playerController = GetComponent<PlayerController>();
        _characterController = GetComponent<CharacterController>();
    }

    /// <summary>Called on Server right before NetworkObject.Spawn(true) for AI bots.</summary>
    public void ConfigureAsBotBeforeSpawn(string botCallsign)
    {
        IsBot.Value = true;
        string trimmed = string.IsNullOrEmpty(botCallsign) ? "[BOT] Unit" : botCallsign;
        if (trimmed.Length > 28) trimmed = trimmed.Substring(0, 28);
        PlayerName.Value = new FixedString32Bytes(trimmed);
    }

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();
        _botController = GetComponent<BotController>();

        Health.OnValueChanged += OnHealthChanged;
        Score.OnValueChanged += OnStatsChanged;
        Kills.OnValueChanged += OnStatsChanged;
        Deaths.OnValueChanged += OnStatsChanged;
        IsDead.OnValueChanged += OnDeadStateChanged;
        CurrentStreak.OnValueChanged += OnStreakStateChanged;
        AvailableStreaksMask.OnValueChanged += OnStreakStateChanged;

        if (IsServer)
        {
            Health.Value = MaxHealth;
            IsDead.Value = false;
            CurrentStreak.Value = 0;
            AvailableStreaksMask.Value = 0;
            _spawnImmunityUntil = Time.time + 1.15f;
        }

        if (IsLocalHuman)
        {
            string chosen = MenuManager.Instance != null ? MenuManager.Instance.PlayerDisplayName : $"Agent_{OwnerClientId + 1}";
            if (chosen.Length > 28) chosen = chosen.Substring(0, 28);
            SubmitPlayerNameRpc(chosen);

            RaiseOwnerHealthEvent(Health.Value, false);
            RaiseOwnerScoreEvent();
            RaiseOwnerStreakEvent();
        }

        ApplyDeadVisualState(IsDead.Value);
    }

    public override void OnNetworkDespawn()
    {
        Health.OnValueChanged -= OnHealthChanged;
        Score.OnValueChanged -= OnStatsChanged;
        Kills.OnValueChanged -= OnStatsChanged;
        Deaths.OnValueChanged -= OnStatsChanged;
        IsDead.OnValueChanged -= OnDeadStateChanged;
        CurrentStreak.OnValueChanged -= OnStreakStateChanged;
        AvailableStreaksMask.OnValueChanged -= OnStreakStateChanged;
        base.OnNetworkDespawn();
    }

    private void Update()
    {
        // Server out-of-bounds fall safety for both players and bots
        if (IsServer && IsSpawned && !IsDead.Value && transform.position.y < -18f)
        {
            ApplyDamageServer(999, ulong.MaxValue, "CHUTE", false, transform.position);
        }
    }

    [Rpc(SendTo.Server)]
    private void SubmitPlayerNameRpc(string chosenName)
    {
        if (IsBot.Value) return;
        string clean = string.IsNullOrWhiteSpace(chosenName) ? $"Agent_{OwnerClientId + 1}" : chosenName.Trim();
        if (clean.Length > 28) clean = clean.Substring(0, 28);
        PlayerName.Value = new FixedString32Bytes(clean);
    }

    private void OnHealthChanged(int previousValue, int newValue)
    {
        if (!IsLocalHuman) return;
        bool tookDamage = newValue < previousValue;
        if (tookDamage)
        {
            ProceduralAudio.Play2D(ProceduralAudio.HurtThud, 0.70f, 0.05f);
        }
        RaiseOwnerHealthEvent(newValue, tookDamage);
    }

    private void OnStatsChanged(int previousValue, int newValue)
    {
        if (!IsLocalHuman) return;
        RaiseOwnerScoreEvent();
    }

    private void OnStreakStateChanged(int previousValue, int newValue)
    {
        if (!IsLocalHuman) return;
        RaiseOwnerStreakEvent();
    }

    private void RaiseOwnerStreakEvent()
    {
        if (EventManager.Instance == null) return;
        EventManager.Instance.Raise(new PlayerKillstreakStateEvent
        {
            eCurrentStreak = CurrentStreak.Value,
            eAvailableMask = AvailableStreaksMask.Value
        });
    }

    public KillstreakType PickStreakToActivate(int preferredSlot)
    {
        int mask = AvailableStreaksMask.Value;
        if (mask == 0) return KillstreakType.None;

        if (preferredSlot >= 1 && preferredSlot <= 3)
        {
            int bit = 1 << (preferredSlot - 1);
            if ((mask & bit) != 0) return (KillstreakType)preferredSlot;
            return KillstreakType.None;
        }

        // Default [V]: deploy highest unlocked tier first (CoD style)
        if ((mask & 4) != 0) return KillstreakType.AirStrike;
        if ((mask & 2) != 0) return KillstreakType.SentryTurret;
        if ((mask & 1) != 0) return KillstreakType.UavRecon;
        return KillstreakType.None;
    }

    public bool ConsumeStreakServer(KillstreakType type)
    {
        if (!IsServer || type == KillstreakType.None) return false;
        int bit = 1 << ((int)type - 1);
        if ((AvailableStreaksMask.Value & bit) == 0) return false;
        AvailableStreaksMask.Value &= ~bit;
        return true;
    }

    private void OnDeadStateChanged(bool previousValue, bool newValue)
    {
        ApplyDeadVisualState(newValue);
    }

    private void RaiseOwnerHealthEvent(int currentHp, bool tookDamage)
    {
        if (EventManager.Instance == null) return;
        EventManager.Instance.Raise(new PlayerHealthChangedEvent
        {
            eHealth = currentHp,
            eMaxHealth = MaxHealth,
            eTookDamage = tookDamage
        });
    }

    private void RaiseOwnerScoreEvent()
    {
        if (EventManager.Instance == null) return;
        EventManager.Instance.Raise(new PlayerScoreChangedEvent
        {
            eScore = Score.Value,
            eKills = Kills.Value,
            eDeaths = Deaths.Value
        });
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void DealDamageRpc(int damage, ulong attackerNetObjId, string weaponName, bool isHeadshot)
    {
        ApplyDamageServer(damage, attackerNetObjId, weaponName, isHeadshot, transform.position + Vector3.up * 1.2f);
    }

    public void ApplyDamageServer(int damage, ulong attackerNetObjId, string weaponName, bool isHeadshot, Vector3 hitPoint)
    {
        if (!IsServer) return;
        if (damage <= 0 || IsDead.Value) return;
        if (Time.time < _spawnImmunityUntil && damage < 500) return;
        if (GameManager.Instance != null && GameManager.Instance.IsGameOver) return;

        int nextHp = Mathf.Max(0, Health.Value - damage);
        Health.Value = nextHp;
        bool killed = nextHp == 0;

        // Notify AI bot if hit so it can react/turn toward attacker
        if (!killed && IsBot.Value)
        {
            if (_botController == null) _botController = GetComponent<BotController>();
            if (_botController != null) _botController.NotifyDamagedByServer(attackerNetObjId);
        }

        if (attackerNetObjId != NetworkObjectId && attackerNetObjId != ulong.MaxValue)
        {
            BroadcastHitFeedbackRpc(attackerNetObjId, killed, isHeadshot, hitPoint);
        }

        if (killed)
        {
            HandleEliminationServer(attackerNetObjId, string.IsNullOrEmpty(weaponName) ? "M4" : weaponName, isHeadshot);
        }
    }

    private void HandleEliminationServer(ulong attackerNetObjId, string weaponName, bool isHeadshot)
    {
        IsDead.Value = true;
        Deaths.Value += 1;
        CurrentStreak.Value = 0; // Reset consecutive streak on death (already-earned killstreaks remain in inventory)

        string killerName = DisplayName;
        PlayerNetworkHealth attackerHealth = ResolveParticipantByNetObjId(attackerNetObjId);

        if (attackerHealth != null)
        {
            killerName = attackerHealth.DisplayName;
            if (attackerNetObjId != NetworkObjectId)
            {
                attackerHealth.Kills.Value += 1;
                attackerHealth.Score.Value += isHeadshot ? 150 : 100;

                // Direct weapon/grenade kills advance CoD Killstreak chain
                bool isKillstreakKill = weaponName == "TOURELLE" || weaponName == "FRAPPE AÉRIENNE";
                if (!isKillstreakKill)
                {
                    attackerHealth.AdvanceKillstreakServer();
                }
            }
        }

        BroadcastKillFeedRpc(killerName, DisplayName, weaponName, isHeadshot);

        if (attackerHealth != null && attackerNetObjId != NetworkObjectId && GameManager.Instance != null)
        {
            GameManager.Instance.CheckKillWinCondition(attackerHealth);
        }

        if (_serverRespawnCoroutine != null) StopCoroutine(_serverRespawnCoroutine);
        _serverRespawnCoroutine = StartCoroutine(RespawnAfterDelayServerCoroutine());
    }

    public static PlayerNetworkHealth ResolveParticipantByNetObjId(ulong netObjId)
    {
        if (netObjId == ulong.MaxValue || NetworkManager.Singleton == null || NetworkManager.Singleton.SpawnManager == null)
        {
            return null;
        }

        if (NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(netObjId, out NetworkObject no) && no != null)
        {
            return no.GetComponent<PlayerNetworkHealth>();
        }
        return null;
    }

    private IEnumerator RespawnAfterDelayServerCoroutine()
    {
        yield return new WaitForSeconds(RespawnDelaySeconds);

        if (!IsSpawned) yield break;
        if (GameManager.Instance != null && GameManager.Instance.IsGameOver) yield break;

        Transform spawn = LevelManager.Instance != null
            ? LevelManager.Instance.GetBestSpawnPoint(NetworkObjectId)
            : transform;

        Vector3 spawnPos = spawn != null ? spawn.position : Vector3.up;
        Quaternion spawnRot = spawn != null ? spawn.rotation : Quaternion.identity;

        Health.Value = MaxHealth;
        IsDead.Value = false;
        _spawnImmunityUntil = Time.time + 1.15f;

        ExecuteRespawnRpc(spawnPos, spawnRot);
        _serverRespawnCoroutine = null;
    }

    public void ResetForNewMatchServer()
    {
        if (!IsServer) return;
        if (_serverRespawnCoroutine != null)
        {
            StopCoroutine(_serverRespawnCoroutine);
            _serverRespawnCoroutine = null;
        }

        Kills.Value = 0;
        Deaths.Value = 0;
        Score.Value = 0;
        CurrentStreak.Value = 0;
        AvailableStreaksMask.Value = 0;
        Health.Value = MaxHealth;
        IsDead.Value = false;
        _spawnImmunityUntil = Time.time + 1.15f;

        Transform spawn = LevelManager.Instance != null
            ? LevelManager.Instance.GetBestSpawnPoint(NetworkObjectId)
            : transform;

        Vector3 spawnPos = spawn != null ? spawn.position : Vector3.up;
        Quaternion spawnRot = spawn != null ? spawn.rotation : Quaternion.identity;

        ExecuteRespawnRpc(spawnPos, spawnRot);
    }

    private void AdvanceKillstreakServer()
    {
        int next = CurrentStreak.Value + 1;
        CurrentStreak.Value = next;

        KillstreakType unlocked = KillstreakType.None;
        if (next == 3 || next == 10) unlocked = KillstreakType.UavRecon;
        else if (next == 5 || next == 12) unlocked = KillstreakType.SentryTurret;
        else if (next == 7 || next == 14) unlocked = KillstreakType.AirStrike;

        if (unlocked != KillstreakType.None)
        {
            int bit = 1 << ((int)unlocked - 1);
            AvailableStreaksMask.Value |= bit;
            Score.Value += 50; // Bonus streak points
            NotifyKillstreakUnlockedRpc((int)unlocked, next);
        }
    }

    [Rpc(SendTo.Everyone)]
    private void NotifyKillstreakUnlockedRpc(int streakTypeInt, int streakCount)
    {
        if (!IsLocalHuman) return;

        KillstreakType type = (KillstreakType)streakTypeInt;
        string name = type == KillstreakType.AirStrike
            ? "FRAPPE AÉRIENNE FURTIVE"
            : (type == KillstreakType.SentryTurret ? "TOURELLE SENTINELLE AUTO" : "DRONE UAV RECON");

        string key = GameSettings.GetKeyDisplayLabel(BindableAction.ActivateKillstreak);
        ProceduralAudio.Play2D(ProceduralAudio.StreakReadyChime, 0.85f, 0.01f);

        if (EventManager.Instance != null)
        {
            EventManager.Instance.Raise(new KillstreakBannerEvent
            {
                eTitle = $"SÉRIE DE {streakCount} KILLS — {name} PRÊT !",
                eSubtitle = $"APPUYEZ SUR [{key}] POUR DÉPLOYER",
                eIsAlert = false,
                eStreakType = type
            });
        }
    }

    [Rpc(SendTo.Everyone)]
    private void BroadcastHitFeedbackRpc(ulong attackerNetObjId, bool isKill, bool isHeadshot, Vector3 hitPoint)
    {
        PlayerNetworkHealth attacker = ResolveParticipantByNetObjId(attackerNetObjId);
        if (attacker != null && attacker.IsLocalHuman)
        {
            if (EventManager.Instance != null)
            {
                EventManager.Instance.Raise(new HitmarkerEvent
                {
                    eIsKill = isKill,
                    eIsHeadshot = isHeadshot
                });
            }
        }
        else
        {
            ProceduralAudio.Play3D(ProceduralAudio.HurtThud, hitPoint, 0.55f, 0.06f, 28f);
        }
    }

    [Rpc(SendTo.Everyone)]
    private void BroadcastKillFeedRpc(string killerName, string victimName, string weaponName, bool isHeadshot)
    {
        if (EventManager.Instance != null)
        {
            EventManager.Instance.Raise(new KillFeedEvent
            {
                eKiller = killerName,
                eVictim = victimName,
                eWeapon = weaponName,
                eIsHeadshot = isHeadshot
            });
        }

        if (IsLocalHuman)
        {
            if (_localCountdownCoroutine != null) StopCoroutine(_localCountdownCoroutine);
            _localCountdownCoroutine = StartCoroutine(LocalRespawnCountdownCoroutine(killerName));
        }
    }

    private IEnumerator LocalRespawnCountdownCoroutine(string killerName)
    {
        float remaining = RespawnDelaySeconds;
        while (remaining > 0f && IsDead.Value)
        {
            if (EventManager.Instance != null)
            {
                EventManager.Instance.Raise(new PlayerRespawnCountdownEvent
                {
                    eRemainingSeconds = remaining,
                    eKillerName = killerName
                });
            }
            yield return null;
            remaining -= Time.deltaTime;
        }

        if (EventManager.Instance != null)
        {
            EventManager.Instance.Raise(new PlayerRespawnCountdownEvent
            {
                eRemainingSeconds = 0f,
                eKillerName = string.Empty
            });
        }
        _localCountdownCoroutine = null;
    }

    [Rpc(SendTo.Everyone)]
    private void ExecuteRespawnRpc(Vector3 spawnPos, Quaternion spawnRot)
    {
        ApplyDeadVisualState(false);

        if (IsBot.Value && IsServer)
        {
            if (_botController == null) _botController = GetComponent<BotController>();
            if (_botController != null) _botController.OnServerRespawned(spawnPos, spawnRot);
            return;
        }

        if (IsLocalHuman)
        {
            if (_localCountdownCoroutine != null)
            {
                StopCoroutine(_localCountdownCoroutine);
                _localCountdownCoroutine = null;
            }

            if (EventManager.Instance != null)
            {
                EventManager.Instance.Raise(new PlayerRespawnCountdownEvent
                {
                    eRemainingSeconds = 0f,
                    eKillerName = string.Empty
                });
            }

            if (_playerController != null)
            {
                _playerController.TeleportTo(spawnPos, spawnRot);
                _playerController.RefillLoadoutLocal();
            }

            RaiseOwnerHealthEvent(MaxHealth, false);
            RaiseOwnerScoreEvent();
        }
    }

    private void ApplyDeadVisualState(bool dead)
    {
        if (_characterController != null)
        {
            _characterController.enabled = !dead;
        }

        if (_playerController != null)
        {
            _playerController.ApplyOwnerVisibilityAndDeadState(dead);
            return;
        }

        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        foreach (Renderer r in renderers)
        {
            if (r == null) continue;
            r.enabled = !dead;
        }
    }
}
