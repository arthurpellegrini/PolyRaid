using System;
using System.Collections;
using SDD.Events;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

public class GameManager : Manager<GameManager>
{
    public const int TargetKills = 15;
    public const float DefaultMatchSeconds = 180f;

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

        if (NetworkManager.Singleton != null && NetworkManager.Singleton.ConnectedClientsList != null)
        {
            foreach (NetworkClient client in NetworkManager.Singleton.ConnectedClientsList)
            {
                if (client.PlayerObject == null) continue;
                PlayerNetworkHealth hp = client.PlayerObject.GetComponent<PlayerNetworkHealth>();
                if (hp == null) continue;

                if (hp.Kills.Value > bestKills || (hp.Kills.Value == bestKills && hp.Score.Value >= bestScore))
                {
                    bestKills = hp.Kills.Value;
                    bestScore = hp.Score.Value;
                    bestName = hp.DisplayName;
                }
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

        if (NetworkManager.Singleton != null && NetworkManager.Singleton.ConnectedClientsList != null)
        {
            foreach (NetworkClient client in NetworkManager.Singleton.ConnectedClientsList)
            {
                if (client.PlayerObject == null) continue;
                PlayerNetworkHealth hp = client.PlayerObject.GetComponent<PlayerNetworkHealth>();
                if (hp != null)
                {
                    hp.ResetForNewMatchServer();
                }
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
        EventManager.Instance.Raise(new GameResumeEvent());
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
