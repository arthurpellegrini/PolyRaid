using System;
using System.Collections;
using System.Collections.Generic;
using SDD.Events;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;

public class MenuManager : Manager<MenuManager>
{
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

    // Pause & Main-Menu Options Hub widgets
    private RectTransform _mainMenuOptionsModal;
    private readonly List<SettingsViewRefs> _settingsViews = new List<SettingsViewRefs>();
    private TMP_Text _pauseSessionText;
    private TMP_Text _pauseSidebarBotCountText;
    private TMP_Text _pauseSidebarBotDiffText;
    private TMP_Text _pauseSidebarLightingText;

    // Interactive key-rebinding state
    private BindableAction? _listeningAction;
    private int _listeningStartedFrame = -1;

    private class SettingsViewRefs
    {
        public GameObject TabGeneralPanel;
        public GameObject TabKeysPanel;
        public Image TabGeneralBtnBg;
        public TMP_Text TabGeneralBtnLabel;
        public Image TabKeysBtnBg;
        public TMP_Text TabKeysBtnLabel;

        public Slider SensSlider;
        public TMP_Text SensValue;
        public Slider AdsSensSlider;
        public TMP_Text AdsSensValue;
        public Slider FovSlider;
        public TMP_Text FovValue;
        public Slider VolSlider;
        public TMP_Text VolValue;

        public Image InvertYBg;
        public TMP_Text InvertYLabel;
        public Image CrouchModeBg;
        public TMP_Text CrouchModeLabel;
        public readonly List<Image> LightingPillBgs = new List<Image>();

        public readonly Dictionary<BindableAction, Image> KeyBtnBgs = new Dictionary<BindableAction, Image>();
        public readonly Dictionary<BindableAction, TMP_Text> KeyBtnLabels = new Dictionary<BindableAction, TMP_Text>();
    }

    public string PlayerDisplayName => GameSettings.PlayerDisplayName;
    public float MouseSensitivity => GameSettings.MouseSensitivity;
    public float SensitivityMultiplier => GameSettings.SensitivityMultiplier;
    public bool InvertMouseY => GameSettings.InvertMouseY;
    public float MasterVolume => GameSettings.MasterVolume;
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
        BuildMainMenuOptionsModal();
        BuildPauseHub();
        CheckInputFieldsToSetButtonsInteractable();
        RefreshAllSettingsViews();
        yield break;
    }

    protected override void Awake()
    {
        base.Awake();
        RegisterPanels();
        LoadUserPreferences();
        GameSettings.OnSettingsChanged += RefreshAllSettingsViews;
    }

    public override void OnDestroy()
    {
        GameSettings.OnSettingsChanged -= RefreshAllSettingsViews;
        base.OnDestroy();
    }

    private void Update()
    {
        Keyboard kb = Keyboard.current;

        // 1. Key-rebinding listener (captures next pressed key; Escape cancels rebinding without closing Pause!)
        if (_listeningAction.HasValue && kb != null && Time.frameCount > _listeningStartedFrame)
        {
            if (kb.escapeKey.wasPressedThisFrame)
            {
                _listeningAction = null;
                RefreshAllSettingsViews();
                return;
            }

            foreach (KeyControl keyCtrl in kb.allKeys)
            {
                if (keyCtrl == null || !keyCtrl.wasPressedThisFrame) continue;
                Key code = keyCtrl.keyCode;
                if (code == Key.None || code == Key.Escape) continue;

                BindableAction action = _listeningAction.Value;
                _listeningAction = null;
                GameSettings.SetKey(action, code);
                ProceduralAudio.Play2D(ProceduralAudio.UiClick, 0.55f, 0.04f);
                RefreshAllSettingsViews();
                return;
            }
            return;
        }

        // 2. Escape closes Main Menu Options modal OR toggles in-game Pause
        if (kb != null && kb.escapeKey.wasPressedThisFrame)
        {
            if (_mainMenuOptionsModal != null && _mainMenuOptionsModal.gameObject.activeSelf)
            {
                _mainMenuOptionsModal.gameObject.SetActive(false);
                return;
            }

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
        GameSettings.EnsureLoaded();
        BotCount = Mathf.Clamp(PlayerPrefs.GetInt(PrefBotCount, 4), 0, 6);
        SelectedBotDifficulty = (BotDifficulty)Mathf.Clamp(PlayerPrefs.GetInt(PrefBotDiff, (int)BotDifficulty.Normal), 0, 3);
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
        _listeningAction = null;
        if (_mainMenuOptionsModal != null) _mainMenuOptionsModal.gameObject.SetActive(false);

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
        RefreshAllSettingsViews();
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

    #region Main Menu Sunset-Neon Tactical Dock & Standalone Options Modal
    private void BuildMainMenuTacticalDock()
    {
        if (mainMenuGo == null || mainMenuGo.transform.Find("TacticalDock_MainMenu") != null) return;

        TMP_FontAsset displayFont = Palette.DisplayFont;
        TMP_FontAsset bodyFont = Palette.BodyFont;

        RectTransform dock = CreatePanelRect("TacticalDock_MainMenu", mainMenuGo.transform,
            new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0f, 12f), new Vector2(960f, 148f), Palette.SlateDark);

        // Sunset-Neon horizontal lens-flare bar (matching key-art streak)
        CreatePanelRect("AccentFlareBase", dock,
            new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
            Vector2.zero, new Vector2(0f, 3f), Palette.NeonOrange);
        CreatePanelRect("AccentFlareCore", dock,
            new Vector2(0.25f, 1f), new Vector2(0.75f, 1f), new Vector2(0.5f, 1f),
            Vector2.zero, new Vector2(0f, 3f), Palette.CombatAmber);

        // Row 1: Pseudo + FFA Tag + Options/Touches + Quick Local Host/Join (zero overlap!)
        CreateLabel("PseudoLabel", dock, bodyFont, "PSEUDO :", 13f, Palette.MutedText,
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(18f, -12f), new Vector2(76f, 32f), TextAlignmentOptions.Left);

        _playerNameInput = CreateCompactInputField("PseudoInput", dock, bodyFont, GameSettings.PlayerDisplayName,
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(98f, -12f), new Vector2(166f, 32f));
        _playerNameInput.characterLimit = 16;
        _playerNameInput.onValueChanged.AddListener(GameSettings.SetPlayerName);

        CreateLabel("ModeBadge", dock, bodyFont, "FFA · 15 KILLS · 3:00", 12.5f, Palette.CombatAmber,
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(274f, -12f), new Vector2(138f, 32f), TextAlignmentOptions.Left);

        CreateActionButton("BtnOpenOptions", dock, displayFont, "OPTIONS & TOUCHES", Palette.SurfaceElevated, Palette.NeutralLight,
            new Vector2(0f, 1f), new Vector2(418f, -12f), new Vector2(168f, 32f), () =>
            {
                if (_mainMenuOptionsModal != null)
                {
                    _mainMenuOptionsModal.gameObject.SetActive(true);
                    RefreshAllSettingsViews();
                }
            }, 15f);

        CreateActionButton("BtnHostLocal", dock, displayFont, "JOUER / HÉBERGER LOCAL", Palette.NeonOrange, Palette.NeutralLight,
            new Vector2(0f, 1f), new Vector2(596f, -12f), new Vector2(182f, 32f), CreateLocalSessionClicked, 15f);

        CreateActionButton("BtnJoinLocal", dock, displayFont, "REJOINDRE LOCAL", Palette.SurfacePanel, Palette.NeutralLight,
            new Vector2(0f, 1f), new Vector2(786f, -12f), new Vector2(156f, 32f), JoinLocalSessionClicked, 15f);

        // Row 2: AI Bots Count + 4 Difficulty Levels
        CreateLabel("BotCountTitle", dock, bodyFont, "BOTS IA :", 13f, Palette.MutedText,
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(18f, -58f), new Vector2(76f, 32f), TextAlignmentOptions.Left);

        CreateActionButton("BtnBotMinus", dock, bodyFont, "-", Palette.SurfacePanel, Palette.NeutralLight,
            new Vector2(0f, 1f), new Vector2(98f, -58f), new Vector2(32f, 32f), () => AdjustBotCount(-1));

        _botCountValueText = CreateLabel("BotCountValue", dock, displayFont, FormatBotCountLabel(BotCount), 16f, Palette.NeonOrange,
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(134f, -58f), new Vector2(96f, 32f), TextAlignmentOptions.Center);

        CreateActionButton("BtnBotPlus", dock, bodyFont, "+", Palette.SurfacePanel, Palette.NeutralLight,
            new Vector2(0f, 1f), new Vector2(234f, -58f), new Vector2(32f, 32f), () => AdjustBotCount(1));

        CreateLabel("BotDiffTitle", dock, bodyFont, "NIVEAU :", 13f, Palette.MutedText,
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(282f, -58f), new Vector2(76f, 32f), TextAlignmentOptions.Left);

        _botDiffPillBackgrounds.Clear();
        float diffStartX = 366f;
        float diffPillW = 138f;
        float diffGap = 8f;
        for (int d = 0; d < BotDifficultyLabels.Length; d++)
        {
            BotDifficulty capturedDiff = (BotDifficulty)d;
            Button diffBtn = CreateActionButton($"BotDiffPill_{d}", dock, displayFont,
                BotDifficultyLabels[d], Palette.SurfacePanel, Palette.NeutralLight,
                new Vector2(0f, 1f), new Vector2(diffStartX + d * (diffPillW + diffGap), -58f), new Vector2(diffPillW, 32f),
                () => SelectBotDifficulty(capturedDiff), 15f);
            _botDiffPillBackgrounds.Add(diffBtn.GetComponent<Image>());
        }

        // Row 3: Visual Map Selector Pills (1..4)
        CreateLabel("MapSelectLabel", dock, bodyFont, "ARÈNE :", 13f, Palette.MutedText,
            new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
            new Vector2(18f, 12f), new Vector2(76f, 34f), TextAlignmentOptions.Left);

        _mapPillBackgrounds.Clear();
        float startX = 98f;
        float pillW = 205f;
        float gap = 8f;
        for (int i = 0; i < LevelManager.MapDisplayNames.Length; i++)
        {
            int mapId1Based = i + 1;
            Button btn = CreateActionButton($"MapPill_{mapId1Based}", dock, bodyFont,
                LevelManager.MapDisplayNames[i].ToUpperInvariant(), Palette.SurfacePanel, Palette.NeutralLight,
                new Vector2(0f, 0f), new Vector2(startX + i * (pillW + gap), 12f), new Vector2(pillW, 34f),
                () => SelectMapPreset(mapId1Based), 12.5f);
            _mapPillBackgrounds.Add(btn.GetComponent<Image>());
        }

        RefreshMapPillHighlights();
        RefreshBotUi();
    }

    private void BuildMainMenuOptionsModal()
    {
        if (mainMenuGo == null || mainMenuGo.transform.Find("MainMenu_OptionsModal") != null) return;

        _mainMenuOptionsModal = CreatePanelRect("MainMenu_OptionsModal", mainMenuGo.transform,
            Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, Palette.ShadowBackdrop);
        _mainMenuOptionsModal.GetComponent<Image>().raycastTarget = true;

        RectTransform card = CreatePanelRect("OptionsCard", _mainMenuOptionsModal,
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            Vector2.zero, new Vector2(780f, 560f), Palette.SlateDark);

        CreatePanelRect("TopNeonLine", card,
            new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
            Vector2.zero, new Vector2(0f, 3f), Palette.NeonOrange);

        CreateLabel("ModalTitle", card, Palette.DisplayFont, "CONFIGURATION & TOUCHES", 26f, Palette.NeonOrange,
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(24f, -14f), new Vector2(460f, 36f), TextAlignmentOptions.Left);

        CreateActionButton("BtnCloseModal", card, Palette.DisplayFont, "FERMER [ÉCHAP]", Palette.SurfaceElevated, Palette.NeutralLight,
            new Vector2(1f, 1f), new Vector2(-24f, -14f), new Vector2(160f, 34f), () =>
            {
                _listeningAction = null;
                _mainMenuOptionsModal.gameObject.SetActive(false);
            }, 15f);

        RectTransform contentArea = CreatePanelRect("Workspace", card,
            new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f),
            Vector2.zero, Vector2.zero, Color.clear);
        contentArea.offsetMin = new Vector2(20f, 18f);
        contentArea.offsetMax = new Vector2(-20f, -58f);

        _settingsViews.Add(BuildTwoTabSettingsWorkspace(contentArea));
        _mainMenuOptionsModal.gameObject.SetActive(false);
    }
    #endregion

    #region Full In-Game Pause & Options / Keybinds Hub (Échap)
    private void BuildPauseHub()
    {
        if (pausedMenuGo == null || pausedMenuGo.transform.Find("PolyRaid_PauseHub") != null) return;

        // Hide legacy 2021 grey/white prefab children cleanly while preserving pausedMenuGo root
        for (int i = 0; i < pausedMenuGo.transform.childCount; i++)
        {
            Transform child = pausedMenuGo.transform.GetChild(i);
            if (child != null) child.gameObject.SetActive(false);
        }

        TMP_FontAsset displayFont = Palette.DisplayFont;
        TMP_FontAsset bodyFont = Palette.BodyFont;

        RectTransform backdrop = CreatePanelRect("PolyRaid_PauseHub", pausedMenuGo.transform,
            Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, Palette.ShadowBackdrop);

        RectTransform hub = CreatePanelRect("HubCard", backdrop,
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            Vector2.zero, new Vector2(1060f, 590f), Palette.SlateDark);

        // Signature PolyRaid horizontal lens-flare stripe
        CreatePanelRect("TopFlare", hub,
            new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
            Vector2.zero, new Vector2(0f, 4f), Palette.NeonOrange);
        CreatePanelRect("TopFlareCenter", hub,
            new Vector2(0.2f, 1f), new Vector2(0.8f, 1f), new Vector2(0.5f, 1f),
            Vector2.zero, new Vector2(0f, 4f), Palette.CombatAmber);

        // --- LEFT SIDEBAR: SESSION & MATCH ACTIONS ---
        RectTransform sidebar = CreatePanelRect("LeftSidebar", hub,
            new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
            Vector2.zero, new Vector2(300f, 0f), new Color(0.055f, 0.075f, 0.092f, 0.96f));
        sidebar.offsetMin = new Vector2(0f, 0f);
        sidebar.offsetMax = new Vector2(300f, -4f);

        CreateLabel("PauseTitle", sidebar, displayFont, "POLYRAID // PAUSE", 28f, Palette.NeonOrange,
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(22f, -18f), new Vector2(256f, 36f), TextAlignmentOptions.Left);

        _pauseSessionText = CreateLabel("PauseSessionCode", sidebar, bodyFont, "SESSION : #---", 13.5f, Palette.CombatAmber,
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(22f, -56f), new Vector2(168f, 28f), TextAlignmentOptions.Left);

        CreateActionButton("BtnCopyCode", sidebar, bodyFont, "COPIER", Palette.SurfaceElevated, Palette.NeutralLight,
            new Vector2(1f, 1f), new Vector2(-20f, -56f), new Vector2(82f, 28f), () =>
            {
                if (GameManager.Instance != null && !string.IsNullOrEmpty(GameManager.Instance.CurrentJoinCode))
                {
                    GUIUtility.systemCopyBuffer = GameManager.Instance.CurrentJoinCode;
                }
            }, 11.5f);

        CreateActionButton("BtnResumeBig", sidebar, displayFont, "REPRENDRE [ÉCHAP]", Palette.NeonOrange, Palette.NeutralLight,
            new Vector2(0.5f, 1f), new Vector2(0f, -100f), new Vector2(258f, 44f), ResumeButtonHasBeenClicked, 18f);

        // Live Bots control block inside Sidebar
        CreateLabel("SidebarBotsHeader", sidebar, bodyFont, "BOTS IA (EN DIRECT)", 12f, Palette.MutedText,
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(22f, -162f), new Vector2(256f, 22f), TextAlignmentOptions.Left);

        CreateActionButton("BtnSbBotMinus", sidebar, bodyFont, "-", Palette.SurfacePanel, Palette.NeutralLight,
            new Vector2(0f, 1f), new Vector2(22f, -188f), new Vector2(38f, 34f), () => AdjustBotCount(-1));

        _pauseSidebarBotCountText = CreateLabel("SbBotCount", sidebar, displayFont, FormatBotCountLabel(BotCount), 16f, Palette.NeutralLight,
            new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -188f), new Vector2(166f, 34f), TextAlignmentOptions.Center);

        CreateActionButton("BtnSbBotPlus", sidebar, bodyFont, "+", Palette.SurfacePanel, Palette.NeutralLight,
            new Vector2(1f, 1f), new Vector2(-22f, -188f), new Vector2(38f, 34f), () => AdjustBotCount(1));

        Button sbDiffBtn = CreateActionButton("BtnSbBotDiff", sidebar, displayFont,
            $"DIFFICULTÉ : {BotDifficultyLabels[(int)SelectedBotDifficulty]}", Palette.SurfaceElevated, GetDifficultyAccentColor(SelectedBotDifficulty),
            new Vector2(0.5f, 1f), new Vector2(0f, -230f), new Vector2(256f, 34f), CycleBotDifficulty, 15f);
        _pauseSidebarBotDiffText = sbDiffBtn.GetComponentInChildren<TMP_Text>();

        // Live Arena Lighting quick button inside Sidebar
        CreateLabel("SidebarLightHeader", sidebar, bodyFont, "AMBIANCE LUMINEUSE DES MAPS", 12f, Palette.MutedText,
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(22f, -280f), new Vector2(256f, 22f), TextAlignmentOptions.Left);

        Button sbLightBtn = CreateActionButton("BtnSbLightMode", sidebar, displayFont,
            GameSettings.GetLightingModeLabel(GameSettings.LightingMode), Palette.SurfaceElevated, Palette.CombatAmber,
            new Vector2(0.5f, 1f), new Vector2(0f, -306f), new Vector2(256f, 36f), GameSettings.CycleLightingMode, 14.5f);
        _pauseSidebarLightingText = sbLightBtn.GetComponentInChildren<TMP_Text>();

        // Bottom Sidebar navigation buttons
        CreateActionButton("BtnPauseMainMenu", sidebar, displayFont, "MENU PRINCIPAL", Palette.SurfacePanel, Palette.NeutralLight,
            new Vector2(0.5f, 0f), new Vector2(0f, 70f), new Vector2(258f, 40f), MainMenuButtonHasBeenClicked, 16f);

        CreateActionButton("BtnPauseQuit", sidebar, displayFont, "QUITTER LE JEU", Palette.SurfacePanel, Palette.DangerCrimson,
            new Vector2(0.5f, 0f), new Vector2(0f, 20f), new Vector2(258f, 40f), QuitButtonHasBeenClicked, 16f);

        // --- RIGHT WORKSPACE: TWO-TAB SETTINGS & KEYBINDS ---
        RectTransform rightArea = CreatePanelRect("RightWorkspace", hub,
            new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f),
            Vector2.zero, Vector2.zero, Color.clear);
        rightArea.offsetMin = new Vector2(318f, 18f);
        rightArea.offsetMax = new Vector2(-20f, -20f);

        _settingsViews.Add(BuildTwoTabSettingsWorkspace(rightArea));
        RefreshBotUi();
        RefreshAllSettingsViews();
    }

    private SettingsViewRefs BuildTwoTabSettingsWorkspace(RectTransform container)
    {
        SettingsViewRefs view = new SettingsViewRefs();
        TMP_FontAsset displayFont = Palette.DisplayFont;
        TMP_FontAsset bodyFont = Palette.BodyFont;

        // Top Tabs Bar
        Button tabGenBtn = CreateActionButton("TabBtn_General", container, displayFont,
            "SENSIBILITÉ, CAMÉRA & AUDIO", Palette.NeonOrange, Palette.NeutralLight,
            new Vector2(0f, 1f), new Vector2(0f, 0f), new Vector2(352f, 38f), null, 16f);
        view.TabGeneralBtnBg = tabGenBtn.GetComponent<Image>();
        view.TabGeneralBtnLabel = tabGenBtn.GetComponentInChildren<TMP_Text>();

        Button tabKeysBtn = CreateActionButton("TabBtn_Keys", container, displayFont,
            "TOUCHES CLAVIER (PERSONNALISER)", Palette.SurfacePanel, Palette.MutedText,
            new Vector2(0f, 1f), new Vector2(362f, 0f), new Vector2(358f, 38f), null, 16f);
        view.TabKeysBtnBg = tabKeysBtn.GetComponent<Image>();
        view.TabKeysBtnLabel = tabKeysBtn.GetComponentInChildren<TMP_Text>();

        // --- TAB 1: GENERAL / SENSITIVITY / CAMERA / LIGHTING ---
        RectTransform genPanel = CreatePanelRect("Panel_General", container,
            Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, Color.clear);
        genPanel.offsetMin = new Vector2(0f, 0f);
        genPanel.offsetMax = new Vector2(0f, -50f);
        view.TabGeneralPanel = genPanel.gameObject;

        BuildSliderSettingRow(genPanel, bodyFont, displayFont, "SENSIBILITÉ SOURIS",
            0.15f, 3.00f, GameSettings.SensitivityMultiplier, -8f,
            out view.SensSlider, out view.SensValue,
            v => GameSettings.SetSensitivityMultiplier(v),
            () => GameSettings.SetSensitivityMultiplier(GameSettings.SensitivityMultiplier - 0.10f),
            () => GameSettings.SetSensitivityMultiplier(GameSettings.SensitivityMultiplier + 0.10f));

        BuildSliderSettingRow(genPanel, bodyFont, displayFont, "SENSIBILITÉ VISÉE (CLIC DROIT)",
            0.25f, 1.00f, GameSettings.AdsSensitivityMultiplier, -68f,
            out view.AdsSensSlider, out view.AdsSensValue,
            v => GameSettings.SetAdsSensitivityMultiplier(v),
            () => GameSettings.SetAdsSensitivityMultiplier(GameSettings.AdsSensitivityMultiplier - 0.05f),
            () => GameSettings.SetAdsSensitivityMultiplier(GameSettings.AdsSensitivityMultiplier + 0.05f));

        BuildSliderSettingRow(genPanel, bodyFont, displayFont, "CHAMP DE VISION (FOV CAMÉRA)",
            70f, 110f, GameSettings.BaseFov, -128f,
            out view.FovSlider, out view.FovValue,
            v => GameSettings.SetBaseFov(v),
            () => GameSettings.SetBaseFov(GameSettings.BaseFov - 5f),
            () => GameSettings.SetBaseFov(GameSettings.BaseFov + 5f));

        BuildSliderSettingRow(genPanel, bodyFont, displayFont, "VOLUME AUDIO GLOBAL",
            0.0f, 1.0f, GameSettings.MasterVolume, -188f,
            out view.VolSlider, out view.VolValue,
            v => GameSettings.SetMasterVolume(v),
            () => GameSettings.SetMasterVolume(GameSettings.MasterVolume - 0.10f),
            () => GameSettings.SetMasterVolume(GameSettings.MasterVolume + 0.10f));

        // Toggles Row: Invert Y + Crouch Mode
        CreateLabel("LblInvertY", genPanel, bodyFont, "AXE VERTICAL SOURIS (Y)", 13f, Palette.NeutralLight,
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(4f, -256f), new Vector2(240f, 36f), TextAlignmentOptions.Left);

        Button invBtn = CreateActionButton("BtnToggleInvertY", genPanel, displayFont,
            "AXE Y : NORMAL", Palette.SurfaceElevated, Palette.NeutralLight,
            new Vector2(0f, 1f), new Vector2(250f, -256f), new Vector2(200f, 36f),
            () => GameSettings.SetInvertMouseY(!GameSettings.InvertMouseY), 15f);
        view.InvertYBg = invBtn.GetComponent<Image>();
        view.InvertYLabel = invBtn.GetComponentInChildren<TMP_Text>();

        CreateLabel("LblCrouchMode", genPanel, bodyFont, "ACCROUPISSEMENT", 13f, Palette.NeutralLight,
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(468f, -256f), new Vector2(140f, 36f), TextAlignmentOptions.Left);

        Button crouchBtn = CreateActionButton("BtnToggleCrouch", genPanel, displayFont,
            "BASCULER", Palette.SurfaceElevated, Palette.NeutralLight,
            new Vector2(1f, 1f), new Vector2(0f, -256f), new Vector2(112f, 36f),
            () => GameSettings.SetCrouchToggleMode(!GameSettings.CrouchToggleMode), 15f);
        view.CrouchModeBg = crouchBtn.GetComponent<Image>();
        view.CrouchModeLabel = crouchBtn.GetComponentInChildren<TMP_Text>();

        // Lighting Preset Selector Row (3 modes)
        CreateLabel("LblLightPreset", genPanel, bodyFont, "ÉCLAIRAGE DES ARÈNES & INTÉRIEURS DE BÂTIMENTS :", 13f, Palette.CombatAmber,
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(4f, -316f), new Vector2(520f, 26f), TextAlignmentOptions.Left);

        string[] lightLabels = { "NÉON CRÉPUSCULE (DA)", "NÉON NUIT INTENSE", "JOUR TACTIQUE CLAIR" };
        float lPillW = 232f;
        for (int lm = 0; lm < 3; lm++)
        {
            ArenaLightingMode capturedMode = (ArenaLightingMode)lm;
            Button lBtn = CreateActionButton($"BtnLight_{lm}", genPanel, displayFont,
                lightLabels[lm], Palette.SurfacePanel, Palette.NeutralLight,
                new Vector2(0f, 1f), new Vector2(lm * (lPillW + 11f), -346f), new Vector2(lPillW, 38f),
                () => GameSettings.SetLightingMode(capturedMode), 14.5f);
            view.LightingPillBgs.Add(lBtn.GetComponent<Image>());
        }

        CreateLabel("HintControlsSummary", genPanel, bodyFont,
            "Astuce : Les tubes néon éclairent automatiquement l'intérieur des bâtiments sombres sur toutes les cartes.",
            12f, Palette.MutedText,
            new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0f, 6f), new Vector2(0f, 24f), TextAlignmentOptions.Left);

        // --- TAB 2: INTERACTIVE KEYBINDINGS GRID ---
        RectTransform keysPanel = CreatePanelRect("Panel_Keys", container,
            Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, Color.clear);
        keysPanel.offsetMin = new Vector2(0f, 0f);
        keysPanel.offsetMax = new Vector2(0f, -50f);
        view.TabKeysPanel = keysPanel.gameObject;

        CreateLabel("KeybindHelp", keysPanel, bodyFont,
            "Cliquez sur une touche puis appuyez sur la nouvelle touche souhaitée (Échap pour annuler).",
            12.5f, Palette.CombatAmber,
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(4f, -4f), new Vector2(520f, 28f), TextAlignmentOptions.Left);

        CreateActionButton("BtnResetKeys", keysPanel, displayFont, "RÉINITIALISER DÉFAUT", Palette.SurfaceElevated, Palette.NeutralLight,
            new Vector2(1f, 1f), new Vector2(0f, -2f), new Vector2(182f, 30f), () =>
            {
                _listeningAction = null;
                GameSettings.ResetDefaultKeys();
            }, 14f);

        for (int i = 0; i < GameSettings.ActionCount; i++)
        {
            BindableAction action = (BindableAction)i;
            int col = i / 7;
            int row = i % 7;

            float colX = col * 364f;
            float rowY = -40f - row * 48f;

            RectTransform rowCard = CreatePanelRect($"KeyRow_{action}", keysPanel,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(colX, rowY), new Vector2(354f, 41f), Palette.SurfacePanel);

            CreateLabel("ActionName", rowCard, bodyFont, GameSettings.GetActionLabel(action), 12.5f, Palette.NeutralLight,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(14f, 0f), new Vector2(196f, 32f), TextAlignmentOptions.Left);

            BindableAction captured = action;
            Button keyBtn = CreateActionButton("BtnKey", rowCard, displayFont,
                GameSettings.GetKeyDisplayLabel(action), Palette.SurfaceElevated, Palette.NeonOrange,
                new Vector2(1f, 0.5f), new Vector2(-8f, 0f), new Vector2(132f, 31f),
                () => StartListeningForKey(captured), 14.5f);

            view.KeyBtnBgs[action] = keyBtn.GetComponent<Image>();
            view.KeyBtnLabels[action] = keyBtn.GetComponentInChildren<TMP_Text>();
        }

        CreateLabel("MouseFixedInfo", keysPanel, bodyFont,
            "Souris : [Clic Gauche] Tirer   ·   [Clic Droit] Viser (ADS)   ·   [Molette] Changer d'arme   ·   [Clic Milieu] Grenade",
            12f, Palette.MutedText,
            new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0f, 4f), new Vector2(0f, 24f), TextAlignmentOptions.Center);

        tabGenBtn.onClick.AddListener(() => SwitchSettingsTab(view, false));
        tabKeysBtn.onClick.AddListener(() => SwitchSettingsTab(view, true));
        SwitchSettingsTab(view, false);

        return view;
    }

    private void SwitchSettingsTab(SettingsViewRefs view, bool showKeys)
    {
        _listeningAction = null;
        if (view.TabGeneralPanel != null) view.TabGeneralPanel.SetActive(!showKeys);
        if (view.TabKeysPanel != null) view.TabKeysPanel.SetActive(showKeys);

        if (view.TabGeneralBtnBg != null) view.TabGeneralBtnBg.color = !showKeys ? Palette.NeonOrange : Palette.SurfacePanel;
        if (view.TabGeneralBtnLabel != null) view.TabGeneralBtnLabel.color = !showKeys ? Palette.NeutralLight : Palette.MutedText;

        if (view.TabKeysBtnBg != null) view.TabKeysBtnBg.color = showKeys ? Palette.NeonOrange : Palette.SurfacePanel;
        if (view.TabKeysBtnLabel != null) view.TabKeysBtnLabel.color = showKeys ? Palette.NeutralLight : Palette.MutedText;

        RefreshAllSettingsViews();
    }

    private void StartListeningForKey(BindableAction action)
    {
        _listeningAction = action;
        _listeningStartedFrame = Time.frameCount;
        RefreshAllSettingsViews();
    }

    private void RefreshAllSettingsViews()
    {
        if (_playerNameInput != null && _playerNameInput.text != GameSettings.PlayerDisplayName && !_playerNameInput.isFocused)
        {
            _playerNameInput.SetTextWithoutNotify(GameSettings.PlayerDisplayName);
        }

        if (_pauseSidebarLightingText != null)
        {
            _pauseSidebarLightingText.text = GameSettings.GetLightingModeLabel(GameSettings.LightingMode);
        }

        for (int v = 0; v < _settingsViews.Count; v++)
        {
            SettingsViewRefs view = _settingsViews[v];
            if (view == null) continue;

            if (view.SensSlider != null) view.SensSlider.SetValueWithoutNotify(GameSettings.SensitivityMultiplier);
            if (view.SensValue != null) view.SensValue.text = $"{Mathf.RoundToInt(GameSettings.SensitivityMultiplier * 100f)}%";

            if (view.AdsSensSlider != null) view.AdsSensSlider.SetValueWithoutNotify(GameSettings.AdsSensitivityMultiplier);
            if (view.AdsSensValue != null) view.AdsSensValue.text = $"{Mathf.RoundToInt(GameSettings.AdsSensitivityMultiplier * 100f)}%";

            if (view.FovSlider != null) view.FovSlider.SetValueWithoutNotify(GameSettings.BaseFov);
            if (view.FovValue != null) view.FovValue.text = $"{Mathf.RoundToInt(GameSettings.BaseFov)}°";

            if (view.VolSlider != null) view.VolSlider.SetValueWithoutNotify(GameSettings.MasterVolume);
            if (view.VolValue != null) view.VolValue.text = $"{Mathf.RoundToInt(GameSettings.MasterVolume * 100f)}%";

            if (view.InvertYBg != null) view.InvertYBg.color = GameSettings.InvertMouseY ? Palette.CombatAmber : Palette.SurfaceElevated;
            if (view.InvertYLabel != null)
            {
                view.InvertYLabel.text = GameSettings.InvertMouseY ? "INVERSÉ" : "NORMAL";
                view.InvertYLabel.color = GameSettings.InvertMouseY ? Palette.SlateDark : Palette.NeutralLight;
            }

            if (view.CrouchModeLabel != null)
            {
                view.CrouchModeLabel.text = GameSettings.CrouchToggleMode ? "BASCULER" : "MAINTENIR";
                view.CrouchModeLabel.color = Palette.NeonOrange;
            }

            for (int lm = 0; lm < view.LightingPillBgs.Count; lm++)
            {
                Image bg = view.LightingPillBgs[lm];
                if (bg == null) continue;
                bool active = lm == (int)GameSettings.LightingMode;
                bg.color = active ? Palette.NeonOrange : Palette.SurfacePanel;
                TMP_Text lbl = bg.GetComponentInChildren<TMP_Text>();
                if (lbl != null) lbl.color = Palette.NeutralLight;
            }

            foreach (KeyValuePair<BindableAction, TMP_Text> kvp in view.KeyBtnLabels)
            {
                bool waiting = _listeningAction.HasValue && _listeningAction.Value == kvp.Key;
                kvp.Value.text = waiting ? "APPUYEZ..." : $"[ {GameSettings.GetKeyDisplayLabel(kvp.Key)} ]";
                kvp.Value.color = waiting ? Palette.SlateDark : Palette.NeonOrange;

                if (view.KeyBtnBgs.TryGetValue(kvp.Key, out Image btnBg) && btnBg != null)
                {
                    btnBg.color = waiting ? Palette.CombatAmber : Palette.SurfaceElevated;
                }
            }
        }
    }
    #endregion

    #region Bots & Map Selection Helpers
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

    private static Color GetDifficultyAccentColor(BotDifficulty difficulty)
    {
        switch (difficulty)
        {
            case BotDifficulty.Easy: return Palette.HealthEmerald;
            case BotDifficulty.Hard: return Palette.CombatAmber;
            case BotDifficulty.Veteran: return Palette.DangerCrimson;
            default: return Palette.NeonOrange;
        }
    }

    private void RefreshBotUi()
    {
        if (_botCountValueText != null)
        {
            _botCountValueText.text = FormatBotCountLabel(BotCount);
            _botCountValueText.color = BotCount > 0 ? Palette.NeonOrange : Palette.MutedText;
        }

        if (_pauseSidebarBotCountText != null)
        {
            _pauseSidebarBotCountText.text = FormatBotCountLabel(BotCount);
            _pauseSidebarBotCountText.color = BotCount > 0 ? Palette.NeutralLight : Palette.MutedText;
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
                    label.color = (SelectedBotDifficulty == BotDifficulty.Easy || SelectedBotDifficulty == BotDifficulty.Hard)
                        ? Palette.SlateDark
                        : Palette.NeutralLight;
                }
                else
                {
                    label.color = BotCount > 0 ? Palette.NeutralLight : Palette.MutedText;
                }
            }
        }

        if (_pauseSidebarBotDiffText != null)
        {
            string diffLabel = BotDifficultyLabels[selectedDiffIdx];
            _pauseSidebarBotDiffText.text = BotCount <= 0 ? "BOTS DÉSACTIVÉS" : $"NIVEAU : {diffLabel}";
            _pauseSidebarBotDiffText.color = BotCount > 0 ? activeColor : Palette.MutedText;
        }
    }

    private void RefreshMapPillHighlights()
    {
        int selectedIdx = Mathf.Clamp(GetInputMapId() - 1, 0, 3);
        for (int i = 0; i < _mapPillBackgrounds.Count; i++)
        {
            Image bg = _mapPillBackgrounds[i];
            if (bg == null) continue;
            bool active = i == selectedIdx;
            bg.color = active ? Palette.NeonOrange : Palette.SurfacePanel;
            TMP_Text label = bg.GetComponentInChildren<TMP_Text>();
            if (label != null) label.color = Palette.NeutralLight;
        }
    }
    #endregion

    #region Procedural UI Primitives
    private static void BuildSliderSettingRow(RectTransform parent, TMP_FontAsset bodyFont, TMP_FontAsset displayFont,
        string labelText, float minVal, float maxVal, float initialVal, float topOffsetY,
        out Slider sliderOut, out TMP_Text valueOut,
        UnityEngine.Events.UnityAction<float> onSliderChanged,
        UnityEngine.Events.UnityAction onMinus,
        UnityEngine.Events.UnityAction onPlus)
    {
        RectTransform row = CreatePanelRect($"Row_{labelText}", parent,
            new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, topOffsetY), new Vector2(0f, 50f), Palette.SurfacePanel);

        CreateLabel("Label", row, bodyFont, labelText, 13.5f, Palette.NeutralLight,
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
            new Vector2(16f, 0f), new Vector2(260f, 36f), TextAlignmentOptions.Left);

        CreateActionButton("BtnMinus", row, bodyFont, "-", Palette.SurfaceElevated, Palette.NeutralLight,
            new Vector2(0f, 0.5f), new Vector2(284f, 0f), new Vector2(32f, 32f), onMinus);

        // Slider Track
        RectTransform sliderRt = CreatePanelRect("Slider", row,
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
            new Vector2(326f, 0f), new Vector2(246f, 10f), Palette.SlateDark);

        RectTransform fillArea = CreatePanelRect("Fill Area", sliderRt,
            Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, Color.clear);
        RectTransform fill = CreatePanelRect("Fill", fillArea,
            Vector2.zero, Vector2.one, new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero, Palette.NeonOrange);

        RectTransform handleArea = CreatePanelRect("Handle Slide Area", sliderRt,
            Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, Color.clear);
        RectTransform handle = CreatePanelRect("Handle", handleArea,
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f),
            Vector2.zero, new Vector2(14f, 24f), Palette.NeutralLight);

        Slider slider = sliderRt.gameObject.AddComponent<Slider>();
        slider.minValue = minVal;
        slider.maxValue = maxVal;
        slider.fillRect = fill;
        slider.handleRect = handle;
        slider.targetGraphic = handle.GetComponent<Image>();
        slider.direction = Slider.Direction.LeftToRight;
        slider.SetValueWithoutNotify(initialVal);
        if (onSliderChanged != null) slider.onValueChanged.AddListener(onSliderChanged);

        CreateActionButton("BtnPlus", row, bodyFont, "+", Palette.SurfaceElevated, Palette.NeutralLight,
            new Vector2(0f, 0.5f), new Vector2(582f, 0f), new Vector2(32f, 32f), onPlus);

        valueOut = CreateLabel("ValText", row, displayFont, "", 18f, Palette.NeonOrange,
            new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
            new Vector2(-16f, 0f), new Vector2(82f, 36f), TextAlignmentOptions.Right);

        sliderOut = slider;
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
        if (bgColor.a <= 0.001f) img.raycastTarget = false;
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
        tmp.color = color;
        tmp.alignment = align;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.overflowMode = TextOverflowModes.Truncate;
        tmp.raycastTarget = false;
        return tmp;
    }

    private static Button CreateActionButton(string name, Transform parent, TMP_FontAsset font, string caption,
        Color bgColor, Color textColor, Vector2 anchorAndPivot, Vector2 anchoredPos, Vector2 sizeDelta,
        UnityEngine.Events.UnityAction onClick, float fontSize = 13.5f)
    {
        RectTransform rt = CreatePanelRect(name, parent, anchorAndPivot, anchorAndPivot, anchorAndPivot, anchoredPos, sizeDelta, bgColor);
        Button btn = rt.gameObject.AddComponent<Button>();
        ColorBlock cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1f, 0.92f, 0.86f, 0.95f);
        cb.pressedColor = new Color(0.85f, 0.78f, 0.74f, 1f);
        btn.colors = cb;
        btn.targetGraphic = rt.GetComponent<Image>();
        if (onClick != null) btn.onClick.AddListener(onClick);

        CreateLabel("Text", rt, font, caption, fontSize, textColor,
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

        TMP_Text textComp = CreateLabel("Text", vpRt, font, initialValue, 14f, Palette.NeonOrange,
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
