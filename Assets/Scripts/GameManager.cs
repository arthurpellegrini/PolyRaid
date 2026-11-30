using System;
using System.Collections;
using System.Collections.Generic;
using SDD.Events;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

public class GameManager : Manager<GameManager>
{
    public const int TargetKills = 15;
    public const float DefaultMatchSeconds = 180f;

    private static readonly string[] BotCallsigns =
    {
        "[BOT] Viper",
        "[BOT] Spectre",
        "[BOT] Ghost",
        "[BOT] Titan",
        "[BOT] Nova",
        "[BOT] Reaper"
    };

    private GameState _gameState = GameState.Menu;
    public GameState CurrentState => _gameState;
    public bool IsPlaying => _gameState == GameState.Playing;
    public bool IsPaused => _gameState == GameState.Paused;
    public bool IsGameOver => _gameState == GameState.GameOver;

    private RelayHostData _relayHostData;
    private RelayJoinData _relayJoinData;

    [SerializeField] private float _GameOverDuration = DefaultMatchSeconds;
    private readonly NetworkVariable<float> _networkTimer = new NetworkVariable<float>(
        DefaultMatchSeconds,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);

    private float _timer = DefaultMatchSeconds;
    private bool _matchConcluded;
    private bool _isStartingSession;
    private string _currentJoinCode = string.Empty;
    public string CurrentJoinCode => _currentJoinCode;

    private readonly List<NetworkObject> _spawnedBots = new List<NetworkObject>();
    private Coroutine _botSpawnCoroutine;
    private int _nextSentryTurretId = 1;

    private int _lastFrameIndex;
    private readonly float[] _frameDeltaTimeArray = new float[30];
    private float _fpsRefreshCooldown;

    #region Manager implementation
    private static void SetTimeScale(float newTimeScale)
    {
        Time.timeScale = newTimeScale;
    }

    protected override void Awake()
    {
        base.Awake();
        if (_GameOverDuration <= 65f)
        {
            _GameOverDuration = DefaultMatchSeconds;
        }
        _timer = _GameOverDuration;
    }

    protected override IEnumerator InitCoroutine()
    {
        if (NetworkManager.Singleton != null)
        {
            NetworkManager.Singleton.OnClientDisconnectCallback += OnClientDisconnected;
        }

        GameMainMenu();
        yield break;
    }

    public override void OnDestroy()
    {
        if (NetworkManager.Singleton != null)
        {
            NetworkManager.Singleton.OnClientDisconnectCallback -= OnClientDisconnected;
        }
        base.OnDestroy();
    }

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();
        if (IsServer)
        {
            _networkTimer.Value = _GameOverDuration;
            _matchConcluded = false;
        }
        _timer = _networkTimer.Value;
    }

    protected void Update()
    {
        if (_gameState == GameState.Playing || _gameState == GameState.Paused)
        {
            SetFrameRate();
        }

        if (!IsSpawned) return;

        if (IsServer && !_matchConcluded && (_gameState == GameState.Playing || _gameState == GameState.Paused))
        {
            _networkTimer.Value = Mathf.Max(_networkTimer.Value - Time.deltaTime, 0f);
            if (_networkTimer.Value <= 0f)
            {
                ConcludeMatchByTimerServer();
            }
        }

        _timer = _networkTimer.Value;
        if (_gameState == GameState.Playing || _gameState == GameState.Paused)
        {
            EventManager.Instance.Raise(new GameTimerChangedEvent { eTimer = _timer });
        }
    }
    #endregion

    #region Events' subscription
    public override void SubscribeEvents()
    {
        base.SubscribeEvents();
        if (EventManager.Instance == null) return;
        EventManager.Instance.AddListener<MainMenuButtonClickedEvent>(MainMenuButtonClicked);
        EventManager.Instance.AddListener<CreditsButtonClickedEvent>(CreditsButtonClicked);
        EventManager.Instance.AddListener<CreateSessionButtonClickedEvent>(CreateSessionButtonClicked);
        EventManager.Instance.AddListener<JoinSessionButtonClickedEvent>(JoinSessionButtonClicked);
        EventManager.Instance.AddListener<ResumeButtonClickedEvent>(ResumeButtonClicked);
        EventManager.Instance.AddListener<EscapeButtonClickedEvent>(EscapeButtonClicked);
        EventManager.Instance.AddListener<QuitButtonClickedEvent>(QuitButtonClicked);
    }

    public override void UnsubscribeEvents()
    {
        base.UnsubscribeEvents();
        if (EventManager.Instance == null) return;
        EventManager.Instance.RemoveListener<MainMenuButtonClickedEvent>(MainMenuButtonClicked);
        EventManager.Instance.RemoveListener<CreditsButtonClickedEvent>(CreditsButtonClicked);
        EventManager.Instance.RemoveListener<CreateSessionButtonClickedEvent>(CreateSessionButtonClicked);
        EventManager.Instance.RemoveListener<JoinSessionButtonClickedEvent>(JoinSessionButtonClicked);
        EventManager.Instance.RemoveListener<ResumeButtonClickedEvent>(ResumeButtonClicked);
        EventManager.Instance.RemoveListener<EscapeButtonClickedEvent>(EscapeButtonClicked);
        EventManager.Instance.RemoveListener<QuitButtonClickedEvent>(QuitButtonClicked);
    }
    #endregion

    #region GameStatistics
    private void SetFrameRate()
    {
        _frameDeltaTimeArray[_lastFrameIndex] = Mathf.Max(0.0001f, Time.unscaledDeltaTime);
        _lastFrameIndex = (_lastFrameIndex + 1) % _frameDeltaTimeArray.Length;

        _fpsRefreshCooldown -= Time.unscaledDeltaTime;
        if (_fpsRefreshCooldown > 0f) return;
        _fpsRefreshCooldown = 0.25f;

        float total = 0f;
        for (int i = 0; i < _frameDeltaTimeArray.Length; i++) total += _frameDeltaTimeArray[i];
        if (total > 0.0001f)
        {
            EventManager.Instance.Raise(new FpsChangedEvent
            {
                eFps = Mathf.RoundToInt(_frameDeltaTimeArray.Length / total)
            });
        }
    }

    public void SetSessionInfo()
    {
        EventManager.Instance.Raise(new SessionIDChangedEvent { eSessionID = _currentJoinCode });
    }
    #endregion

    #region Match Rules & Win State
    public void CheckKillWinCondition(PlayerNetworkHealth scorer)
    {
        if (!IsServer || _matchConcluded || scorer == null) return;
        if (scorer.Kills.Value >= TargetKills)
        {
            _matchConcluded = true;
            BroadcastMatchOverRpc(scorer.DisplayName, scorer.Kills.Value, scorer.Score.Value);
        }
    }

    private void ConcludeMatchByTimerServer()
    {
        if (!IsServer || _matchConcluded) return;
        _matchConcluded = true;

        string bestName = "Aucun joueur";
        int bestKills = 0;
        int bestScore = 0;

        PlayerNetworkHealth[] participants = FindObjectsByType<PlayerNetworkHealth>();
        for (int i = 0; i < participants.Length; i++)
        {
            PlayerNetworkHealth hp = participants[i];
            if (hp == null || !hp.IsSpawned) continue;

            if (hp.Kills.Value > bestKills || (hp.Kills.Value == bestKills && hp.Score.Value >= bestScore))
            {
                bestKills = hp.Kills.Value;
                bestScore = hp.Score.Value;
                bestName = hp.DisplayName;
            }
        }

        BroadcastMatchOverRpc(bestName, bestKills, bestScore);
    }

    [Rpc(SendTo.Everyone)]
    private void BroadcastMatchOverRpc(string winnerName, int winnerKills, int winnerScore)
    {
        _gameState = GameState.GameOver;
        SetTimeScale(1f); // Keep transport alive in multiplayer
        if (SfxManager.Instance != null)
        {
            SfxManager.Instance.PlaySfx2D(Constants.GAMEOVER_SFX);
        }
        EventManager.Instance.Raise(new GameOverEvent
        {
            eWinnerName = winnerName,
            eWinnerKills = winnerKills,
            eWinnerScore = winnerScore
        });
    }

    public void RequestRematch()
    {
        if (!IsServer) return;
        _matchConcluded = false;
        _networkTimer.Value = _GameOverDuration;

        PlayerNetworkHealth[] participants = FindObjectsByType<PlayerNetworkHealth>();
        for (int i = 0; i < participants.Length; i++)
        {
            PlayerNetworkHealth hp = participants[i];
            if (hp != null && hp.IsSpawned)
            {
                hp.ResetForNewMatchServer();
            }
        }

        BroadcastRematchStartRpc();
    }

    [Rpc(SendTo.Everyone)]
    private void BroadcastRematchStartRpc()
    {
        _matchConcluded = false;
        _gameState = GameState.Playing;
        SetTimeScale(1f);
        UavDroneController.ClearAllDrones();
        SentryTurretController.ClearAllTurrets();
        EventManager.Instance.Raise(new GameResumeEvent());
    }
    #endregion

    #region Killstreak Network Orchestration (CoD Style: UAV / Sentry / AirStrike)
    public void TryActivateKillstreakServer(PlayerNetworkHealth caller, int preferredSlot, Vector3 aimOrigin, Vector3 aimForward)
    {
        if (!IsServer || _matchConcluded || caller == null || !caller.IsSpawned || caller.IsPlayerDead) return;

        KillstreakType chosen = caller.PickStreakToActivate(preferredSlot);
        if (chosen == KillstreakType.None) return;
        if (!caller.ConsumeStreakServer(chosen)) return;

        ulong ownerId = caller.NetworkObjectId;
        string ownerName = caller.DisplayName;

        if (chosen == KillstreakType.UavRecon)
        {
            SpawnUavStreakRpc(ownerId, ownerName, caller.transform.position);
        }
        else if (chosen == KillstreakType.SentryTurret)
        {
            Vector3 flatFwd = new Vector3(aimForward.x, 0f, aimForward.z);
            if (flatFwd.sqrMagnitude < 0.01f) flatFwd = caller.transform.forward;
            flatFwd.Normalize();

            Vector3 candidate = caller.transform.position + flatFwd * 1.95f;
            if (Physics.Raycast(candidate + Vector3.up * 2.2f, Vector3.down, out RaycastHit gHit, 6.0f, ~0, QueryTriggerInteraction.Ignore))
            {
                candidate = gHit.point;
            }
            float yaw = Quaternion.LookRotation(flatFwd, Vector3.up).eulerAngles.y;
            int tId = _nextSentryTurretId++;
            SpawnSentryStreakRpc(tId, ownerId, ownerName, candidate, yaw);
        }
        else if (chosen == KillstreakType.AirStrike)
        {
            Vector3 strikeTarget = ResolveAirStrikePoint(caller, aimOrigin, aimForward);
            Vector3 flatDir = new Vector3(aimForward.x, 0f, aimForward.z);
            if (flatDir.sqrMagnitude < 0.01f) flatDir = caller.transform.forward;
            LaunchAirStrikeStreakRpc(ownerId, ownerName, strikeTarget, flatDir.normalized);
        }
    }

    private Vector3 ResolveAirStrikePoint(PlayerNetworkHealth caller, Vector3 aimOrigin, Vector3 aimForward)
    {
        if (aimForward.sqrMagnitude > 0.01f)
        {
            RaycastHit[] hits = Physics.RaycastAll(aimOrigin, aimForward.normalized, 95f, ~0, QueryTriggerInteraction.Ignore);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].transform == null || hits[i].transform.root == caller.transform.root) continue;
                Vector3 pt = hits[i].point;
                if (Physics.Raycast(pt + Vector3.up * 1.5f, Vector3.down, out RaycastHit floorHit, 25f, ~0, QueryTriggerInteraction.Ignore))
                {
                    pt.y = floorHit.point.y;
                }
                return pt;
            }
        }

        // Fallback if player aimed into open sky: lock onto nearest enemy sector
        PlayerNetworkHealth[] all = FindObjectsByType<PlayerNetworkHealth>();
        PlayerNetworkHealth closestEnemy = null;
        float bestDist = float.MaxValue;
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] == null || !all[i].IsSpawned || all[i].IsPlayerDead) continue;
            if (all[i].NetworkObjectId == caller.NetworkObjectId) continue;
            float d = Vector3.Distance(caller.transform.position, all[i].transform.position);
            if (d < bestDist)
            {
                bestDist = d;
                closestEnemy = all[i];
            }
        }

        return closestEnemy != null ? closestEnemy.transform.position : caller.transform.position + caller.transform.forward * 14f;
    }

    [Rpc(SendTo.Everyone)]
    private void SpawnUavStreakRpc(ulong ownerNetObjId, string ownerName, Vector3 centerPos)
    {
        bool friendly = IsOwnedByLocalHuman(ownerNetObjId);
        UavDroneController.Spawn(ownerNetObjId, centerPos, friendly);

        if (EventManager.Instance != null)
        {
            EventManager.Instance.Raise(new KillstreakBannerEvent
            {
                eTitle = friendly ? "DRONE UAV RECON ACTIF (20S)" : $"DRONE UAV ENNEMI — {ownerName.ToUpperInvariant()}",
                eSubtitle = friendly ? "CIBLES RÉVÉLÉES SUR LE RADAR + VITESSE ACCRUE" : "VOTRE POSITION EST BALAYÉE PAR LE RADAR",
                eIsAlert = !friendly,
                eStreakType = KillstreakType.UavRecon
            });
        }
    }

    [Rpc(SendTo.Everyone)]
    private void SpawnSentryStreakRpc(int turretId, ulong ownerNetObjId, string ownerName, Vector3 groundPos, float yaw)
    {
        bool friendly = IsOwnedByLocalHuman(ownerNetObjId);
        SentryTurretController.Spawn(turretId, ownerNetObjId, ownerName, groundPos, yaw, friendly);

        if (EventManager.Instance != null)
        {
            EventManager.Instance.Raise(new KillstreakBannerEvent
            {
                eTitle = friendly ? "TOURELLE SENTINELLE DÉPLOYÉE" : $"ALERTE : TOURELLE DÉPLOYÉE PAR {ownerName.ToUpperInvariant()}",
                eSubtitle = friendly ? "COUVERTURE AUTOMATIQUE ACTIVE (30S)" : "DÉTRUISEZ-LA OU RESTEZ À COUVERT",
                eIsAlert = !friendly,
                eStreakType = KillstreakType.SentryTurret
            });
        }
    }

    [Rpc(SendTo.Everyone)]
    private void LaunchAirStrikeStreakRpc(ulong ownerNetObjId, string ownerName, Vector3 strikePoint, Vector3 approachDir)
    {
        bool friendly = IsOwnedByLocalHuman(ownerNetObjId);
        AirStrikeSequence.Launch(ownerNetObjId, strikePoint, approachDir, IsServer);

        if (EventManager.Instance != null)
        {
            EventManager.Instance.Raise(new KillstreakBannerEvent
            {
                eTitle = friendly ? "FRAPPE AÉRIENNE FURTIVE EN APPROCHE" : $"ALERTE : FRAPPE AÉRIENNE DE {ownerName.ToUpperInvariant()} !",
                eSubtitle = friendly ? "IMPACT SUR LA ZONE DÉSIGNÉE" : "METTEZ-VOUS À L'ABRI DANS UN BÂTIMENT !",
                eIsAlert = !friendly,
                eStreakType = KillstreakType.AirStrike
            });
        }
    }

    private static bool IsOwnedByLocalHuman(ulong ownerNetObjId)
    {
        PlayerNetworkHealth hp = PlayerNetworkHealth.ResolveParticipantByNetObjId(ownerNetObjId);
        return hp != null && hp.IsLocalHuman;
    }

    public void BroadcastSentryShotServer(int turretId, Vector3 targetPoint)
    {
        if (!IsServer) return;
        SyncSentryShotRpc(turretId, targetPoint);
    }

    [Rpc(SendTo.Everyone)]
    private void SyncSentryShotRpc(int turretId, Vector3 targetPoint)
    {
        SentryTurretController t = SentryTurretController.GetById(turretId);
        if (t != null) t.PlayShotVisualLocal(targetPoint);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void DealTurretDamageRpc(int turretId, int damage, ulong attackerNetObjId)
    {
        DamageSentryTurretServer(turretId, damage, attackerNetObjId);
    }

    public void DamageSentryTurretServer(int turretId, int damage, ulong attackerNetObjId)
    {
        if (!IsServer) return;
        SentryTurretController t = SentryTurretController.GetById(turretId);
        if (t == null || t.IsDestroyed) return;
        if (t.OwnerNetObjId == attackerNetObjId) return;

        bool destroyed = t.ApplyServerDamage(damage);
        if (destroyed)
        {
            PlayerNetworkHealth attacker = PlayerNetworkHealth.ResolveParticipantByNetObjId(attackerNetObjId);
            if (attacker != null)
            {
                attacker.Score.Value += 75;
            }
            DestroySentryTurretServer(turretId, true);
        }
        else
        {
            SyncSentryHpRpc(turretId, t.CurrentHp);
        }
    }

    [Rpc(SendTo.Everyone)]
    private void SyncSentryHpRpc(int turretId, int currentHp)
    {
        SentryTurretController t = SentryTurretController.GetById(turretId);
        if (t != null && !IsServer) t.ApplyHitStateLocal(currentHp);
    }

    public void DestroySentryTurretServer(int turretId, bool playExplosion)
    {
        if (!IsServer) return;
        DestroySentryRpc(turretId, playExplosion);
    }

    [Rpc(SendTo.Everyone)]
    private void DestroySentryRpc(int turretId, bool playExplosion)
    {
        SentryTurretController t = SentryTurretController.GetById(turretId);
        if (t != null) t.ExplodeAndDestroyLocal(playExplosion);
    }
    #endregion

    #region AI Bots Management (Server-Authoritative)
    private IEnumerator SpawnInitialBotsCoroutine()
    {
        // Wait 1 frame so LevelManager.OnNetworkSpawn has instantiated the arena & populated SpawnPoints
        yield return null;
        _botSpawnCoroutine = null;

        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer || !NetworkManager.Singleton.IsListening)
        {
            yield break;
        }

        int botCount = MenuManager.Instance != null ? MenuManager.Instance.BotCount : 4;
        BotDifficulty diff = MenuManager.Instance != null ? MenuManager.Instance.SelectedBotDifficulty : BotDifficulty.Normal;
        SyncArenaBotsServer(botCount, diff);
    }

    public void SyncArenaBotsServer(int desiredBotCount, BotDifficulty difficulty)
    {
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer || !NetworkManager.Singleton.IsListening)
        {
            return;
        }

        int targetCount = Mathf.Clamp(desiredBotCount, 0, 6);
        _spawnedBots.RemoveAll(b => b == null || !b.IsSpawned);

        while (_spawnedBots.Count > targetCount)
        {
            int lastIdx = _spawnedBots.Count - 1;
            NetworkObject botNo = _spawnedBots[lastIdx];
            _spawnedBots.RemoveAt(lastIdx);
            if (botNo != null && botNo.IsSpawned)
            {
                botNo.Despawn(true);
            }
            else if (botNo != null)
            {
                Destroy(botNo.gameObject);
            }
        }

        while (_spawnedBots.Count < targetCount)
        {
            SpawnSingleBotServer(_spawnedBots.Count, difficulty);
        }

        UpdateActiveBotsDifficulty(difficulty);
    }

    public void UpdateActiveBotsDifficulty(BotDifficulty difficulty)
    {
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer) return;

        for (int i = 0; i < _spawnedBots.Count; i++)
        {
            NetworkObject botNo = _spawnedBots[i];
            if (botNo == null || !botNo.IsSpawned) continue;
            BotController ai = botNo.GetComponent<BotController>();
            if (ai != null) ai.SetDifficulty(difficulty);
        }
    }

    private void SpawnSingleBotServer(int callsignIndex, BotDifficulty difficulty)
    {
        if (NetworkManager.Singleton == null || NetworkManager.Singleton.NetworkConfig == null) return;
        GameObject playerPrefab = NetworkManager.Singleton.NetworkConfig.PlayerPrefab;
        if (playerPrefab == null) return;

        Transform spawn = LevelManager.Instance != null ? LevelManager.Instance.GetBestSpawnPoint(ulong.MaxValue) : null;
        Vector3 spawnPos = spawn != null ? spawn.position : new Vector3((callsignIndex + 1) * 2.5f, 1.5f, 0f);
        Quaternion spawnRot = spawn != null
            ? Quaternion.Euler(0f, spawn.rotation.eulerAngles.y, 0f)
            : Quaternion.Euler(0f, callsignIndex * 60f, 0f);

        // Ensure bots never overlap an existing participant on maps with fewer spawn points than bots
        PlayerNetworkHealth[] existing = FindObjectsByType<PlayerNetworkHealth>();
        for (int i = 0; i < existing.Length; i++)
        {
            if (existing[i] == null || !existing[i].IsSpawned) continue;
            if ((existing[i].transform.position - spawnPos).sqrMagnitude < 1.8f)
            {
                float angleRad = (callsignIndex * 67f) * Mathf.Deg2Rad;
                spawnPos += new Vector3(Mathf.Cos(angleRad) * 1.65f, 0f, Mathf.Sin(angleRad) * 1.65f);
                break;
            }
        }

        GameObject botGo = Instantiate(playerPrefab, spawnPos, spawnRot);
        botGo.name = $"Bot_{callsignIndex + 1}";

        PlayerNetworkHealth hp = botGo.GetComponent<PlayerNetworkHealth>();
        if (hp != null)
        {
            string callsign = BotCallsigns[callsignIndex % BotCallsigns.Length];
            hp.ConfigureAsBotBeforeSpawn(callsign);
        }

        NetworkObject botNo = botGo.GetComponent<NetworkObject>();
        if (botNo == null)
        {
            Destroy(botGo);
            return;
        }

        botNo.Spawn(true);

        Player.PlayerController pc = botGo.GetComponent<Player.PlayerController>();
        if (pc != null)
        {
            pc.TeleportTo(spawnPos, spawnRot);
        }

        BotController botAi = botGo.AddComponent<BotController>();
        botAi.InitializeServer(difficulty);

        _spawnedBots.Add(botNo);
    }

    private void DespawnAllBotsServer()
    {
        if (_botSpawnCoroutine != null)
        {
            StopCoroutine(_botSpawnCoroutine);
            _botSpawnCoroutine = null;
        }

        bool isServerActive = NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer && NetworkManager.Singleton.IsListening;
        for (int i = 0; i < _spawnedBots.Count; i++)
        {
            NetworkObject botNo = _spawnedBots[i];
            if (botNo == null) continue;
            if (isServerActive && botNo.IsSpawned)
            {
                botNo.Despawn(true);
            }
            else
            {
                Destroy(botNo.gameObject);
            }
        }
        UavDroneController.ClearAllDrones();
        SentryTurretController.ClearAllTurrets();
        _spawnedBots.Clear();
    }
    #endregion

    #region Session & State Management
    private void OnClientDisconnected(ulong clientId)
    {
        if (NetworkManager.Singleton == null) return;

        // If the local client lost connection to the host while in-game, return cleanly to Error/Menu
        if (!NetworkManager.Singleton.IsServer && clientId == NetworkManager.Singleton.LocalClientId &&
            (_gameState == GameState.Playing || _gameState == GameState.Paused || _gameState == GameState.GameOver))
        {
            _gameState = GameState.Menu;
            EventManager.Instance.Raise(new GameErrorEvent
            {
                eErrorTitle = "Session Terminée",
                eErrorDescription = "L'hôte a quitté la partie ou la connexion réseau a été interrompue."
            });
        }
    }

    private void ConfigureLocalTransport()
    {
        if (NetworkManager.Singleton == null) return;
        UnityTransport transport = NetworkManager.Singleton.GetComponent<UnityTransport>();
        if (transport != null)
        {
            transport.SetConnectionData("127.0.0.1", 7777, "0.0.0.0");
        }
    }

    private void GameMainMenu()
    {
        _isStartingSession = false;
        _matchConcluded = false;

        DespawnAllBotsServer();

        if (NetworkManager.Singleton != null && (NetworkManager.Singleton.IsListening || NetworkManager.Singleton.IsClient || NetworkManager.Singleton.IsServer))
        {
            NetworkManager.Singleton.Shutdown();
        }

        if (MusicLoopsManager.Instance != null && _gameState != GameState.Menu)
        {
            MusicLoopsManager.Instance.PlayMusic(Constants.MENU_MUSIC);
        }

        _gameState = GameState.Menu;
        _currentJoinCode = string.Empty;
        SetTimeScale(1f);
        EventManager.Instance.Raise(new GameMainMenuEvent());
    }

    private void GameCredits()
    {
        _gameState = GameState.Menu;
        SetTimeScale(1f);
        EventManager.Instance.Raise(new GameCreditsEvent());
    }

    private async void GameCreateSession(bool useLocalOffline)
    {
        if (_isStartingSession) return;
        _isStartingSession = true;

        try
        {
            DespawnAllBotsServer();

            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            {
                NetworkManager.Singleton.Shutdown();
            }

            if (MusicLoopsManager.Instance != null)
            {
                MusicLoopsManager.Instance.PlayMusic(Constants.GAMEPLAY_MUSIC);
            }

            _timer = _GameOverDuration;
            _matchConcluded = false;
            SetTimeScale(1f);

            if (useLocalOffline)
            {
                ConfigureLocalTransport();
                _currentJoinCode = "LOCAL";
            }
            else
            {
                _relayHostData = await RelayManager.Instance.SetupRelay();
                _currentJoinCode = _relayHostData.JoinCode;
            }

            bool started = NetworkManager.Singleton.StartHost();
            if (!started)
            {
                throw new InvalidOperationException("Impossible de démarrer l'hôte réseau (port déjà utilisé ou transport occupé).");
            }

            _gameState = GameState.Playing;
            EventManager.Instance.Raise(new GameCreateSessionEvent());
            SetSessionInfo();

            _botSpawnCoroutine = StartCoroutine(SpawnInitialBotsCoroutine());
        }
        catch (Exception e)
        {
            _gameState = GameState.Menu;
            EventManager.Instance.Raise(new GameErrorEvent
            {
                eErrorTitle = useLocalOffline ? "Erreur Hôte Local" : "Erreur Relay (Création)",
                eErrorDescription = e.Message
            });
        }
        finally
        {
            _isStartingSession = false;
        }
    }

    private async void GameJoinSession(bool useLocalOffline)
    {
        if (_isStartingSession) return;
        _isStartingSession = true;

        try
        {
            DespawnAllBotsServer();

            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            {
                NetworkManager.Singleton.Shutdown();
            }

            if (MusicLoopsManager.Instance != null)
            {
                MusicLoopsManager.Instance.PlayMusic(Constants.GAMEPLAY_MUSIC);
            }

            _timer = _GameOverDuration;
            _matchConcluded = false;
            SetTimeScale(1f);

            if (useLocalOffline)
            {
                ConfigureLocalTransport();
                _currentJoinCode = "LOCAL";
            }
            else
            {
                string joinCode = MenuManager.Instance != null ? MenuManager.Instance.GetInputSessionId() : string.Empty;
                _relayJoinData = await RelayManager.Instance.JoinRelay(joinCode);
                _currentJoinCode = _relayJoinData.JoinCode;
            }

            bool started = NetworkManager.Singleton.StartClient();
            if (!started)
            {
                throw new InvalidOperationException("Impossible de démarrer le client réseau.");
            }

            _gameState = GameState.Playing;
            EventManager.Instance.Raise(new GameJoinSessionEvent());
            SetSessionInfo();
        }
        catch (Exception e)
        {
            _gameState = GameState.Menu;
            EventManager.Instance.Raise(new GameErrorEvent
            {
                eErrorTitle = useLocalOffline ? "Erreur Client Local" : "Erreur Relay (Connexion)",
                eErrorDescription = e.Message
            });
        }
        finally
        {
            _isStartingSession = false;
        }
    }

    private void GameResume()
    {
        _gameState = GameState.Playing;
        SetTimeScale(1f);
        EventManager.Instance.Raise(new GameResumeEvent());
    }

    private void GamePaused()
    {
        _gameState = GameState.Paused;
        SetTimeScale(1f);
        EventManager.Instance.Raise(new GamePausedEvent());
    }
    #endregion

    #region Callbacks to Events issued by MenuManager
    private void MainMenuButtonClicked(MainMenuButtonClickedEvent e) { GameMainMenu(); }
    private void CreditsButtonClicked(CreditsButtonClickedEvent e) { GameCredits(); }
    private void CreateSessionButtonClicked(CreateSessionButtonClickedEvent e) { GameCreateSession(e != null && e.eUseLocalOffline); }
    private void JoinSessionButtonClicked(JoinSessionButtonClickedEvent e) { GameJoinSession(e != null && e.eUseLocalOffline); }
    private void ResumeButtonClicked(ResumeButtonClickedEvent e) { GameResume(); }
    private void EscapeButtonClicked(EscapeButtonClickedEvent e)
    {
        if (_gameState == GameState.Playing) GamePaused();
        else if (_gameState == GameState.Paused) GameResume();
    }
    private void QuitButtonClicked(QuitButtonClickedEvent e)
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
    #endregion
}
