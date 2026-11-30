using System.Collections;
using System.Collections.Generic;
using SDD.Events;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class MenuManager : Manager<MenuManager>
{
    public const string PrefPlayerName = "POLYRAID_PLAYER_NAME";
    public const string PrefMouseSens = "POLYRAID_SENS_MULT";
    public const string PrefInvertY = "POLYRAID_INVERT_Y";
    public const string PrefMasterVol = "POLYRAID_MASTER_VOL";
    public const string PrefBotCount = "POLYRAID_BOT_COUNT";
    public const string PrefBotDiff = "POLYRAID_BOT_DIFF";

    public static readonly string[] BotDifficultyLabels =
    {
        "FACILE",
        "NORMAL",
        "DIFFICILE",
        "VÉTÉRAN"
    };

    [Header("MenuManager")]
    [SerializeField] private GameObject mainMenuGo;
    [SerializeField] private GameObject creditsMenuGo;
    [SerializeField] private GameObject pausedMenuGo;
    [SerializeField] private GameObject gameOverMenuGo;
    [SerializeField] private GameObject gameErrorMenuGo;
    [SerializeField] private GameObject hudGo;
    private List<GameObject> allPanels;

    [Header("MainMenu")]
    [SerializeField] private Button _tmpCreateButton;
    [SerializeField] private Button _tmpJoinButton;
    [SerializeField] private TMP_InputField _tmpInputMapId;
    [SerializeField] private TMP_InputField _tmpInputSessionId;

    [Header("ErrorMenu")]
    [SerializeField] private TMP_Text _tmpErrorTitle;
    [SerializeField] private TMP_Text _tmpErrorDescription;

    private GameObject _activePanel;
    private readonly List<Image> _mapPillBackgrounds = new List<Image>();
    private readonly List<Image> _botDiffPillBackgrounds = new List<Image>();
    private TMP_InputField _playerNameInput;
    private TMP_Text _botCountValueText;
    private TMP_Text _sensValueText;
    private TMP_Text _invertYButtonText;
    private TMP_Text _volValueText;
    private TMP_Text _pauseBotDiffButtonText;
    private TMP_Text _pauseSessionText;

    public string PlayerDisplayName { get; private set; } = "Agent";
    /// <summary>Degrees per raw mouse pixel (0.15f = 100% standard FPS sensitivity).</summary>
    public float MouseSensitivity => 0.15f * SensitivityMultiplier;
    public float SensitivityMultiplier { get; private set; } = 1.0f;
    public bool InvertMouseY { get; private set; } = false;
    public float MasterVolume { get; private set; } = 0.85f;
    public int BotCount { get; private set; } = 4;
    public BotDifficulty SelectedBotDifficulty { get; private set; } = BotDifficulty.Normal;

    public int GetInputMapId()
    {
        if (_tmpInputMapId != null && int.TryParse(_tmpInputMapId.text, out int parsedValue) && parsedValue >= 1 && parsedValue <= 4)
        {
            return parsedValue;
        }
        return 4;
    }

    public string GetInputSessionId()
    {
        return _tmpInputSessionId != null && _tmpInputSessionId.text != null
            ? _tmpInputSessionId.text.Trim().ToUpperInvariant()
            : string.Empty;
    }

    protected override IEnumerator InitCoroutine()
    {
        LoadUserPreferences();
        EnsureDefaultMapSelection();
        BuildMainMenuTacticalDock();
        BuildPauseTacticalDock();
        CheckInputFieldsToSetButtonsInteractable();
        yield break;
    }

    protected override void Awake()
    {
        base.Awake();
        RegisterPanels();
        LoadUserPreferences();
    }

    private void Update()
    {
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            if (GameManager.Instance != null && (GameManager.Instance.IsPlaying || GameManager.Instance.IsPaused))
            {
                EscapeButtonHasBeenClicked();
            }
        }

        if (_pauseSessionText != null && pausedMenuGo != null && pausedMenuGo.activeSelf && GameManager.Instance != null)
        {
            string code = string.IsNullOrEmpty(GameManager.Instance.CurrentJoinCode) ? "---" : GameManager.Instance.CurrentJoinCode;
            _pauseSessionText.text = $"SESSION : #{code}";
        }
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus)
        {
            ApplyCursorState(false);
        }
        else
        {
            ApplyCursorState(_activePanel == hudGo && GameManager.Instance != null && GameManager.Instance.IsPlaying);
        }
    }

    private void LoadUserPreferences()
    {
        string defaultName = $"Agent_{Random.Range(10, 99)}";
        PlayerDisplayName = PlayerPrefs.GetString(PrefPlayerName, defaultName);
        if (string.IsNullOrWhiteSpace(PlayerDisplayName)) PlayerDisplayName = defaultName;

        SensitivityMultiplier = Mathf.Clamp(PlayerPrefs.GetFloat(PrefMouseSens, 1.0f), 0.20f, 3.00f);
        InvertMouseY = PlayerPrefs.GetInt(PrefInvertY, 0) == 1;
        MasterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefMasterVol, 0.85f));
        BotCount = Mathf.Clamp(PlayerPrefs.GetInt(PrefBotCount, 4), 0, 6);
        SelectedBotDifficulty = (BotDifficulty)Mathf.Clamp(PlayerPrefs.GetInt(PrefBotDiff, (int)BotDifficulty.Normal), 0, 3);
        ApplyAudioVolume();
    }

    private void ApplyAudioVolume()
    {
        ProceduralAudio.MasterSfxVolume = MasterVolume;
        if (MusicLoopsManager.Instance != null)
        {
            MusicLoopsManager.Instance.SetMusicVolume(MasterVolume);
        }
    }

    private void EnsureDefaultMapSelection()
    {
        if (_tmpInputMapId != null)
        {
            if (!int.TryParse(_tmpInputMapId.text, out int id) || id < 1 || id > 4)
            {
                _tmpInputMapId.text = "4";
            }
        }
    }

    private void RegisterPanels()
    {
        allPanels = new List<GameObject>
        {
            mainMenuGo,
            creditsMenuGo,
            pausedMenuGo,
            gameOverMenuGo,
            gameErrorMenuGo,
            hudGo
        };
    }

    private void OpenPanel(GameObject panel)
    {
        _activePanel = panel;
        if (allPanels == null || allPanels.Count == 0) RegisterPanels();

        foreach (GameObject item in allPanels)
        {
            if (item != null)
            {
                item.SetActive(item == panel);
            }
        }

        bool shouldLockCursor = panel == hudGo;
        ApplyCursorState(shouldLockCursor);
        CheckInputFieldsToSetButtonsInteractable();
        RefreshMapPillHighlights();
        RefreshBotUi();
    }

    public static void ApplyCursorState(bool lockCursor)
    {
        if (lockCursor)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
        else
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    #region UI OnClick Events (including legacy scene bindings)
    public void MainMenuButtonHasBeenClicked() { EventManager.Instance.Raise(new MainMenuButtonClickedEvent()); }
    public void CreditsButtonHasBeenClicked() { EventManager.Instance.Raise(new CreditsButtonClickedEvent()); }
    public void CreateSessionButtonHasBeenClicked() { EventManager.Instance.Raise(new CreateSessionButtonClickedEvent { eUseLocalOffline = false }); }
    public void JoinSessionButtonHasBeenClicked() { EventManager.Instance.Raise(new JoinSessionButtonClickedEvent { eUseLocalOffline = false }); }
    public void CreateLocalSessionClicked() { EventManager.Instance.Raise(new CreateSessionButtonClickedEvent { eUseLocalOffline = true }); }
    public void JoinLocalSessionClicked() { EventManager.Instance.Raise(new JoinSessionButtonClickedEvent { eUseLocalOffline = true }); }
    public void ResumeButtonHasBeenClicked() { EventManager.Instance.Raise(new ResumeButtonClickedEvent()); }
    public void EscapeButtonHasBeenClicked() { EventManager.Instance.Raise(new EscapeButtonClickedEvent()); }
    public void QuitButtonHasBeenClicked() { EventManager.Instance.Raise(new QuitButtonClickedEvent()); }

    // Legacy Main.unity persistent OnClick bindings kept cleanly wired
    public void PlayButtonHasBeenClicked() { CreateSessionButtonHasBeenClicked(); }
    public void RespawnButtonHasBeenClicked() { ResumeButtonHasBeenClicked(); }

    public void OnMapIDValueChanged(string code)
    {
        CheckInputFieldsToSetButtonsInteractable();
        RefreshMapPillHighlights();
    }

    public void OnCodeSessionValueChanged(string code)
    {
        CheckInputFieldsToSetButtonsInteractable();
    }

    public void SelectMapPreset(int mapId1Based)
    {
        int clamped = Mathf.Clamp(mapId1Based, 1, 4);
        if (_tmpInputMapId != null)
        {
            _tmpInputMapId.text = clamped.ToString();
        }
        CheckInputFieldsToSetButtonsInteractable();
        RefreshMapPillHighlights();
    }

    private void CheckInputFieldsToSetButtonsInteractable()
    {
        int mapId = GetInputMapId();
        if (_tmpCreateButton != null)
        {
            _tmpCreateButton.interactable = mapId >= 1 && mapId <= 4;
        }

        if (_tmpJoinButton != null)
        {
            string sessionCode = GetInputSessionId();
            _tmpJoinButton.interactable = sessionCode.Length == 6;
        }
    }
    #endregion

    #region Tactical Runtime UI Docks
    private void BuildMainMenuTacticalDock()
    {
        if (mainMenuGo == null || mainMenuGo.transform.Find("TacticalDock_MainMenu") != null) return;

        TMP_FontAsset font = FindSharedFont();
        RectTransform dock = CreatePanelRect("TacticalDock_MainMenu", mainMenuGo.transform,
            new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0f, 12f), new Vector2(920f, 148f), Palette.SlateDark);

        // Top accent stripe
        CreatePanelRect("AccentLine", dock,
            new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
            Vector2.zero, new Vector2(0f, 3f), Palette.AccentCyan);

        // Row 1: Pseudo + Quick Local Mode buttons
        CreateLabel("PseudoLabel", dock, font, "PSEUDO :", 14, Palette.MutedText,
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(18f, -12f), new Vector2(85f, 32f), TextAlignmentOptions.Left);

        _playerNameInput = CreateCompactInputField("PseudoInput", dock, font, PlayerDisplayName,
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(102f, -12f), new Vector2(185f, 32f));
        _playerNameInput.characterLimit = 16;
        _playerNameInput.onValueChanged.AddListener(val =>
        {
            string trimmed = string.IsNullOrWhiteSpace(val) ? "Agent" : val.Trim();
            PlayerDisplayName = trimmed.Length > 16 ? trimmed.Substring(0, 16) : trimmed;
            PlayerPrefs.SetString(PrefPlayerName, PlayerDisplayName);
        });

        CreateLabel("ModeBadge", dock, font, "MODE : DEATHMATCH FFA (15 KILLS · 3:00)", 13, Palette.CombatAmber,
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(304f, -12f), new Vector2(300f, 32f), TextAlignmentOptions.Left);

        CreateActionButton("BtnHostLocal", dock, font, "HÉBERGER LOCAL", Palette.AccentCyan, Palette.SlateDark,
            new Vector2(1f, 1f), new Vector2(-168f, -12f), new Vector2(148f, 32f), CreateLocalSessionClicked);

        CreateActionButton("BtnJoinLocal", dock, font, "REJOINDRE LOCAL", Palette.SurfacePanel, Palette.NeutralLight,
            new Vector2(1f, 1f), new Vector2(-14f, -12f), new Vector2(146f, 32f), JoinLocalSessionClicked);

        // Row 2: AI Bots Count + 4 Difficulty Levels
        CreateLabel("BotCountTitle", dock, font, "BOTS IA :", 14, Palette.MutedText,
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(18f, -58f), new Vector2(82f, 32f), TextAlignmentOptions.Left);

        CreateActionButton("BtnBotMinus", dock, font, "-", Palette.SurfacePanel, Palette.NeutralLight,
            new Vector2(0f, 1f), new Vector2(102f, -58f), new Vector2(32f, 32f), () => AdjustBotCount(-1));

        _botCountValueText = CreateLabel("BotCountValue", dock, font, FormatBotCountLabel(BotCount), 14, Palette.AccentCyan,
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(138f, -58f), new Vector2(96f, 32f), TextAlignmentOptions.Center);

        CreateActionButton("BtnBotPlus", dock, font, "+", Palette.SurfacePanel, Palette.NeutralLight,
            new Vector2(0f, 1f), new Vector2(238f, -58f), new Vector2(32f, 32f), () => AdjustBotCount(1));

        CreateLabel("BotDiffTitle", dock, font, "NIVEAU :", 14, Palette.MutedText,
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(286f, -58f), new Vector2(78f, 32f), TextAlignmentOptions.Left);

        _botDiffPillBackgrounds.Clear();
        float diffStartX = 370f;
        float diffPillW = 128f;
        float diffGap = 8f;
        for (int d = 0; d < BotDifficultyLabels.Length; d++)
        {
            BotDifficulty capturedDiff = (BotDifficulty)d;
            Button diffBtn = CreateActionButton($"BotDiffPill_{d}", dock, font,
                BotDifficultyLabels[d], Palette.SurfacePanel, Palette.NeutralLight,
                new Vector2(0f, 1f), new Vector2(diffStartX + d * (diffPillW + diffGap), -58f), new Vector2(diffPillW, 32f),
                () => SelectBotDifficulty(capturedDiff));
            _botDiffPillBackgrounds.Add(diffBtn.GetComponent<Image>());
        }

        // Row 3: Visual Map Selector Pills (1..4)
        CreateLabel("MapSelectLabel", dock, font, "ARÈNE :", 14, Palette.MutedText,
            new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
            new Vector2(18f, 12f), new Vector2(80f, 34f), TextAlignmentOptions.Left);

        _mapPillBackgrounds.Clear();
        float startX = 102f;
        float pillW = 195f;
        float gap = 8f;
        for (int i = 0; i < LevelManager.MapDisplayNames.Length; i++)
        {
            int mapId1Based = i + 1;
            Button btn = CreateActionButton($"MapPill_{mapId1Based}", dock, font,
                LevelManager.MapDisplayNames[i], Palette.SurfacePanel, Palette.NeutralLight,
                new Vector2(0f, 0f), new Vector2(startX + i * (pillW + gap), 12f), new Vector2(pillW, 34f),
                () => SelectMapPreset(mapId1Based));
            _mapPillBackgrounds.Add(btn.GetComponent<Image>());
        }

        RefreshMapPillHighlights();
        RefreshBotUi();
    }

    private void BuildPauseTacticalDock()
    {
        if (pausedMenuGo == null || pausedMenuGo.transform.Find("TacticalDock_Pause") != null) return;

        TMP_FontAsset font = FindSharedFont();
        RectTransform dock = CreatePanelRect("TacticalDock_Pause", pausedMenuGo.transform,
            new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0f, 20f), new Vector2(1040f, 64f), Palette.SlateDark);

        CreatePanelRect("AccentLine", dock,
            new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
            Vector2.zero, new Vector2(0f, 3f), Palette.AccentCyan);

        _pauseSessionText = CreateLabel("PauseSessionCode", dock, font, "SESSION : #---", 14, Palette.AccentCyan,
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
            new Vector2(14f, 0f), new Vector2(150f, 34f), TextAlignmentOptions.Left);

        CreateActionButton("BtnCopySession", dock, font, "COPIER", Palette.SurfacePanel, Palette.NeutralLight,
            new Vector2(0f, 0.5f), new Vector2(168f, 0f), new Vector2(88f, 34f), () =>
            {
                if (GameManager.Instance != null && !string.IsNullOrEmpty(GameManager.Instance.CurrentJoinCode))
                {
                    GUIUtility.systemCopyBuffer = GameManager.Instance.CurrentJoinCode;
                }
            });

        // Sensitivity stepper (20% .. 300%)
        CreateActionButton("BtnSensMinus", dock, font, "-", Palette.SurfacePanel, Palette.NeutralLight,
            new Vector2(0f, 0.5f), new Vector2(268f, 0f), new Vector2(30f, 34f), () => AdjustSensitivity(-0.15f));

        _sensValueText = CreateLabel("SensLabel", dock, font, $"SENS : {Mathf.RoundToInt(SensitivityMultiplier * 100f)}%", 13, Palette.NeutralLight,
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
            new Vector2(300f, 0f), new Vector2(102f, 34f), TextAlignmentOptions.Center);

        CreateActionButton("BtnSensPlus", dock, font, "+", Palette.SurfacePanel, Palette.NeutralLight,
            new Vector2(0f, 0.5f), new Vector2(404f, 0f), new Vector2(30f, 34f), () => AdjustSensitivity(0.15f));

        // Y-Axis inversion toggle
        Button invertBtn = CreateActionButton("BtnInvertY", dock, font,
            InvertMouseY ? "AXE Y : INVERSÉ" : "AXE Y : NORMAL",
            Palette.SurfacePanel, InvertMouseY ? Palette.CombatAmber : Palette.AccentCyan,
            new Vector2(0f, 0.5f), new Vector2(446f, 0f), new Vector2(134f, 34f), ToggleInvertY);
        _invertYButtonText = invertBtn.GetComponentInChildren<TMP_Text>();

        // Volume stepper
        CreateActionButton("BtnVolMinus", dock, font, "-", Palette.SurfacePanel, Palette.NeutralLight,
            new Vector2(0f, 0.5f), new Vector2(592f, 0f), new Vector2(30f, 34f), () => AdjustVolume(-0.1f));

        _volValueText = CreateLabel("VolLabel", dock, font, $"VOL : {Mathf.RoundToInt(MasterVolume * 100f)}%", 13, Palette.NeutralLight,
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
            new Vector2(624f, 0f), new Vector2(96f, 34f), TextAlignmentOptions.Center);

        CreateActionButton("BtnVolPlus", dock, font, "+", Palette.SurfacePanel, Palette.NeutralLight,
            new Vector2(0f, 0.5f), new Vector2(722f, 0f), new Vector2(30f, 34f), () => AdjustVolume(0.1f));

        // Live in-match Bot count & difficulty controls
        CreateActionButton("BtnPauseBotMinus", dock, font, "-", Palette.SurfacePanel, Palette.NeutralLight,
            new Vector2(0f, 0.5f), new Vector2(766f, 0f), new Vector2(28f, 34f), () => AdjustBotCount(-1));

        Button pauseBotDiffBtn = CreateActionButton("BtnPauseBotDiff", dock, font,
            FormatPauseBotSummary(), Palette.SurfacePanel, GetDifficultyAccentColor(SelectedBotDifficulty),
            new Vector2(0f, 0.5f), new Vector2(798f, 0f), new Vector2(196f, 34f), CycleBotDifficulty);
        _pauseBotDiffButtonText = pauseBotDiffBtn.GetComponentInChildren<TMP_Text>();

        CreateActionButton("BtnPauseBotPlus", dock, font, "+", Palette.SurfacePanel, Palette.NeutralLight,
            new Vector2(0f, 0.5f), new Vector2(998f, 0f), new Vector2(28f, 34f), () => AdjustBotCount(1));

        RefreshBotUi();
    }

    public void AdjustBotCount(int delta)
    {
        BotCount = Mathf.Clamp(BotCount + delta, 0, 6);
        PlayerPrefs.SetInt(PrefBotCount, BotCount);
        RefreshBotUi();

        if (GameManager.Instance != null && (GameManager.Instance.IsPlaying || GameManager.Instance.IsPaused))
        {
            GameManager.Instance.SyncArenaBotsServer(BotCount, SelectedBotDifficulty);
        }
    }

    public void SelectBotDifficulty(BotDifficulty difficulty)
    {
        SelectedBotDifficulty = difficulty;
        PlayerPrefs.SetInt(PrefBotDiff, (int)SelectedBotDifficulty);
        RefreshBotUi();

        if (GameManager.Instance != null)
        {
            GameManager.Instance.UpdateActiveBotsDifficulty(SelectedBotDifficulty);
        }
    }

    public void CycleBotDifficulty()
    {
        int next = ((int)SelectedBotDifficulty + 1) % BotDifficultyLabels.Length;
        SelectBotDifficulty((BotDifficulty)next);
    }

    private static string FormatBotCountLabel(int count)
    {
        if (count <= 0) return "AUCUN (0)";
        return count == 1 ? "1 BOT" : $"{count} BOTS";
    }

    private string FormatPauseBotSummary()
    {
        string diffLabel = BotDifficultyLabels[Mathf.Clamp((int)SelectedBotDifficulty, 0, BotDifficultyLabels.Length - 1)];
        return BotCount <= 0 ? "BOTS : AUCUN" : $"IA : {diffLabel} ({BotCount})";
    }

    private static Color GetDifficultyAccentColor(BotDifficulty difficulty)
    {
        switch (difficulty)
        {
            case BotDifficulty.Easy: return Palette.HealthEmerald;
            case BotDifficulty.Hard: return Palette.CombatAmber;
            case BotDifficulty.Veteran: return Palette.DangerCrimson;
            default: return Palette.AccentCyan;
        }
    }

    private void RefreshBotUi()
    {
        if (_botCountValueText != null)
        {
            _botCountValueText.text = FormatBotCountLabel(BotCount);
            _botCountValueText.color = BotCount > 0 ? Palette.AccentCyan : Palette.MutedText;
        }

        Color activeColor = GetDifficultyAccentColor(SelectedBotDifficulty);
        int selectedDiffIdx = Mathf.Clamp((int)SelectedBotDifficulty, 0, BotDifficultyLabels.Length - 1);

        for (int i = 0; i < _botDiffPillBackgrounds.Count; i++)
        {
            Image bg = _botDiffPillBackgrounds[i];
            if (bg == null) continue;
            bool active = i == selectedDiffIdx && BotCount > 0;
            bg.color = active ? activeColor : Palette.SurfacePanel;
            TMP_Text label = bg.GetComponentInChildren<TMP_Text>();
            if (label != null)
            {
                if (active)
                {
                    label.color = SelectedBotDifficulty == BotDifficulty.Veteran ? Palette.NeutralLight : Palette.SlateDark;
                }
                else
                {
                    label.color = BotCount > 0 ? Palette.NeutralLight : Palette.MutedText;
                }
            }
        }

        if (_pauseBotDiffButtonText != null)
        {
            _pauseBotDiffButtonText.text = FormatPauseBotSummary();
            _pauseBotDiffButtonText.color = BotCount > 0 ? activeColor : Palette.MutedText;
        }
    }

    private void AdjustSensitivity(float delta)
    {
        SensitivityMultiplier = Mathf.Clamp(Mathf.Round((SensitivityMultiplier + delta) * 20f) / 20f, 0.20f, 3.00f);
        PlayerPrefs.SetFloat(PrefMouseSens, SensitivityMultiplier);
        if (_sensValueText != null) _sensValueText.text = $"SENS : {Mathf.RoundToInt(SensitivityMultiplier * 100f)}%";
    }

    private void ToggleInvertY()
    {
        InvertMouseY = !InvertMouseY;
        PlayerPrefs.SetInt(PrefInvertY, InvertMouseY ? 1 : 0);
        if (_invertYButtonText != null)
        {
            _invertYButtonText.text = InvertMouseY ? "AXE Y : INVERSÉ" : "AXE Y : NORMAL";
            _invertYButtonText.color = InvertMouseY ? Palette.CombatAmber : Palette.AccentCyan;
        }
    }

    private void AdjustVolume(float delta)
    {
        MasterVolume = Mathf.Clamp01(Mathf.Round((MasterVolume + delta) * 10f) / 10f);
        PlayerPrefs.SetFloat(PrefMasterVol, MasterVolume);
        ApplyAudioVolume();
        if (_volValueText != null) _volValueText.text = $"VOL : {Mathf.RoundToInt(MasterVolume * 100f)}%";
    }

    private void RefreshMapPillHighlights()
    {
        int selectedIdx = Mathf.Clamp(GetInputMapId() - 1, 0, 3);
        for (int i = 0; i < _mapPillBackgrounds.Count; i++)
        {
            Image bg = _mapPillBackgrounds[i];
            if (bg == null) continue;
            bool active = i == selectedIdx;
            bg.color = active ? Palette.AccentCyan : Palette.SurfacePanel;
            TMP_Text label = bg.GetComponentInChildren<TMP_Text>();
            if (label != null) label.color = active ? Palette.SlateDark : Palette.NeutralLight;
        }
    }

    private TMP_FontAsset FindSharedFont()
    {
        if (_tmpErrorTitle != null && _tmpErrorTitle.font != null) return _tmpErrorTitle.font;
        TMP_Text anyTmp = GetComponentInChildren<TMP_Text>(true);
        return anyTmp != null ? anyTmp.font : TMP_Settings.defaultFontAsset;
    }

    private static RectTransform CreatePanelRect(string name, Transform parent,
        Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 anchoredPos, Vector2 sizeDelta, Color bgColor)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = sizeDelta;
        Image img = go.GetComponent<Image>();
        img.color = bgColor;
        return rt;
    }

    private static TMP_Text CreateLabel(string name, Transform parent, TMP_FontAsset font, string text,
        float fontSize, Color color, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
        Vector2 anchoredPos, Vector2 sizeDelta, TextAlignmentOptions align)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = sizeDelta;

        TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color = color;
        tmp.alignment = align;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.overflowMode = TextOverflowModes.Truncate;
        tmp.raycastTarget = false;
        return tmp;
    }

    private static Button CreateActionButton(string name, Transform parent, TMP_FontAsset font, string caption,
        Color bgColor, Color textColor, Vector2 anchorAndPivot, Vector2 anchoredPos, Vector2 sizeDelta,
        UnityEngine.Events.UnityAction onClick)
    {
        RectTransform rt = CreatePanelRect(name, parent, anchorAndPivot, anchorAndPivot, anchorAndPivot, anchoredPos, sizeDelta, bgColor);
        Button btn = rt.gameObject.AddComponent<Button>();
        ColorBlock cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1f, 1f, 1f, 0.90f);
        cb.pressedColor = new Color(0.82f, 0.88f, 0.95f, 1f);
        btn.colors = cb;
        btn.targetGraphic = rt.GetComponent<Image>();
        if (onClick != null) btn.onClick.AddListener(onClick);

        CreateLabel("Text", rt, font, caption, 13f, textColor,
            Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, TextAlignmentOptions.Center);

        return btn;
    }

    private static TMP_InputField CreateCompactInputField(string name, Transform parent, TMP_FontAsset font,
        string initialValue, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 anchoredPos, Vector2 sizeDelta)
    {
        RectTransform root = CreatePanelRect(name, parent, anchorMin, anchorMax, pivot, anchoredPos, sizeDelta, Palette.SurfacePanel);

        GameObject viewportGo = new GameObject("Text Area", typeof(RectTransform), typeof(RectMask2D));
        viewportGo.transform.SetParent(root, false);
        RectTransform vpRt = viewportGo.GetComponent<RectTransform>();
        vpRt.anchorMin = Vector2.zero;
        vpRt.anchorMax = Vector2.one;
        vpRt.offsetMin = new Vector2(10f, 4f);
        vpRt.offsetMax = new Vector2(-10f, -4f);

        TMP_Text textComp = CreateLabel("Text", vpRt, font, initialValue, 14f, Palette.AccentCyan,
            Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, TextAlignmentOptions.Left);

        TMP_InputField input = root.gameObject.AddComponent<TMP_InputField>();
        input.textViewport = vpRt;
        input.textComponent = textComp;
        input.targetGraphic = root.GetComponent<Image>();
        input.text = initialValue;
        return input;
    }
    #endregion

    #region Callbacks to GameManager events
    protected override void GameMainMenu(GameMainMenuEvent e) { OpenPanel(mainMenuGo); }
    protected override void GameCredits(GameCreditsEvent e) { OpenPanel(creditsMenuGo); }
    protected override void GameCreateSession(GameCreateSessionEvent e) { OpenPanel(hudGo); }
    protected override void GameJoinSession(GameJoinSessionEvent e) { OpenPanel(hudGo); }
    protected override void GameResume(GameResumeEvent e) { OpenPanel(hudGo); }
    protected override void GamePaused(GamePausedEvent e) { OpenPanel(pausedMenuGo); }
    protected override void GameOver(GameOverEvent e) { OpenPanel(gameOverMenuGo); }
    protected override void GameError(GameErrorEvent e)
    {
        if (_tmpErrorTitle != null) _tmpErrorTitle.text = e.eErrorTitle;
        if (_tmpErrorDescription != null) _tmpErrorDescription.text = e.eErrorDescription;
        OpenPanel(gameErrorMenuGo);
    }
    #endregion
}
