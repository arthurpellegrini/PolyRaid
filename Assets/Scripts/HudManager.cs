using System.Collections;
using System.Collections.Generic;
using Player;
using SDD.Events;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class HudManager : Manager<HudManager>
{
    [Header("HudManager (Legacy Scene Bindings Preserved)")]
    [SerializeField] private TMP_Text _timer;
    [SerializeField] private TMP_Text _score;
    [SerializeField] private TMP_Text _health;
    [SerializeField] private TMP_Text _sessionID;
    [SerializeField] private TMP_Text _fps;
    [SerializeField] private TMP_Text _mag;
    [SerializeField] private TMP_Text _munition;
    [SerializeField] private TMP_Text _grenade;
    [SerializeField] private GameObject _weaponGO;
    [SerializeField] private List<Sprite> _weaponSpriteList;
    [SerializeField] private GameObject _crouching;

    // Modern PolyRaid Sunset-Neon HUD references
    private RectTransform _hudRoot;
    private Image _damageVignette;
    private float _vignetteAlpha;

    // Top Match Header & Telemetry
    private TMP_Text _modernTimerText;
    private TMP_Text _modernKillsText;
    private TMP_Text _modernScoreText;
    private TMP_Text _modernTelemetryText;
    private string _cachedSessionCode = "---";
    private int _cachedFps = 60;

    // Bottom-Left Vitality & Stance Card
    private TMP_Text _modernHpValueText;
    private TMP_Text _modernStanceBadgeText;
    private Image _vitalityEdgeStripe;
    private RectTransform _hpMainFillRt;
    private Image _hpMainFillImg;
    private RectTransform _hpTrailFillRt;
    private float _targetHpRatio = 1f;
    private float _trailHpRatio = 1f;
    private float _trailHoldTimer;
    private int _lastHealth = 100;
    private bool _isCrouchingState;

    // Bottom-Right Arsenal Card
    private Image _modernWeaponIcon;
    private TMP_Text _modernWeaponNameText;
    private TMP_Text _modernMagText;
    private TMP_Text _modernReserveText;
    private RectTransform _ammoBarFillRt;
    private Image _ammoBarFillImg;
    private Image _slot1Bg;
    private TMP_Text _slot1Label;
    private Image _slot2Bg;
    private TMP_Text _slot2Label;
    private TMP_Text _grenadeKeyLabel;
    private readonly List<Image> _grenadePipImages = new List<Image>();
    private WeaponType _currentWeaponType = WeaponType.M4;
    private int _currentMagCount = 30;
    private int _currentMaxMag = 30;

    // Center Reticle, Hitmarker, Prompts & Controls Strip
    private RectTransform _reticleTickL;
    private RectTransform _reticleTickR;
    private RectTransform _reticleTickU;
    private RectTransform _reticleTickD;
    private float _currentReticleSpread = 9f;

    private RectTransform _hitmarkerGroup;
    private readonly List<Image> _hitmarkerTicks = new List<Image>();
    private Coroutine _hitmarkerRoutine;

    private RectTransform _reloadPill;
    private TMP_Text _reloadBadgeText;
    private TMP_Text _controlsHintStrip;

    // Killfeed, Respawn & Scoreboard
    private RectTransform _killFeedContainer;
    private readonly List<KillFeedItem> _killFeedItems = new List<KillFeedItem>();

    private RectTransform _respawnBanner;
    private TMP_Text _respawnBannerText;

    private RectTransform _scoreboardPanel;
    private TMP_Text _scoreboardSubtitle;
    private readonly List<ScoreboardRow> _scoreboardRows = new List<ScoreboardRow>();
    private float _scoreboardNextRefresh;

    // CoD Killstreak Stack, Icons, Callout Banner & UAV 2D Radar Diamonds
    private TMP_Text _streakCounterText;
    private RectTransform _uavActivePill;
    private TMP_Text _uavActiveTimerText;
    private readonly Image[] _streakTierBgs = new Image[3];
    private readonly Image[] _streakTierIconBgs = new Image[3];
    private readonly Image[] _streakTierIcons = new Image[3];
    private readonly TMP_Text[] _streakTierTexts = new TMP_Text[3];
    private int _currentStreakCount;
    private int _availableStreaksMask;

    private RectTransform _streakCalloutBanner;
    private CanvasGroup _streakCalloutGroup;
    private Image _streakCalloutAccent;
    private Image _streakCalloutIcon;
    private TMP_Text _streakCalloutTitle;
    private TMP_Text _streakCalloutSubtitle;
    private Coroutine _streakBannerRoutine;

    private RectTransform _uavRadarLayer;
    private readonly List<UavDiamondMarker> _uavMarkers = new List<UavDiamondMarker>();

    // Top-Left Call of Duty Tactical Minimap Radar
    private const float MinimapHalfViewportPx = 86f;
    private const float MinimapRangeMeters = 36f;
    private RectTransform _minimapFrame;
    private Image _minimapTopFlare;
    private TMP_Text _minimapArenaNameText;
    private RectTransform _minimapPivotRt;
    private RawImage _minimapBlueprintImg;
    private RectTransform _minimapBlueprintRt;
    private RectTransform _minimapSweepLineRt;
    private RectTransform _minimapNorthBadgeRt;
    private readonly List<MinimapBlipRefs> _minimapEnemyBlips = new List<MinimapBlipRefs>();
    private readonly List<MinimapBlipRefs> _minimapTurretBlips = new List<MinimapBlipRefs>();
    private readonly List<RectTransform> _minimapStrikeCircles = new List<RectTransform>();

    private class MinimapBlipRefs
    {
        public RectTransform Root;
        public Image Img;
    }

    private class UavDiamondMarker
    {
        public RectTransform Root;
        public Image DiamondImg;
        public TMP_Text DistLabel;
    }

    // GameOver dynamic summary
    private TMP_Text _gameOverWinnerText;
    private TMP_Text _gameOverSummaryText;
    private Button _rematchButton;

    private class KillFeedItem
    {
        public GameObject Root;
        public CanvasGroup Group;
        public float ExpireAt;
    }

    private class ScoreboardRow
    {
        public GameObject Root;
        public Image Bg;
        public TMP_Text Rank;
        public TMP_Text Name;
        public TMP_Text Kills;
        public TMP_Text Deaths;
        public TMP_Text Score;
    }

    protected override IEnumerator InitCoroutine()
    {
        GameSettings.EnsureLoaded();
        GameSettings.OnSettingsChanged += RefreshDynamicKeybindLabels;

        BuildModernPolyRaidHud();
        BuildRuntimeGameOverSummary();
        RefreshDynamicKeybindLabels();
        yield break;
    }

    public override void OnDestroy()
    {
        GameSettings.OnSettingsChanged -= RefreshDynamicKeybindLabels;
        base.OnDestroy();
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;

        // 1. Damage Vignette smooth fade + critical low-HP pulse
        if (_damageVignette != null)
        {
            float lowHpFloor = _lastHealth > 0 && _lastHealth <= 30
                ? 0.14f + 0.07f * Mathf.Sin(Time.unscaledTime * 6f)
                : 0f;
            _vignetteAlpha = Mathf.MoveTowards(_vignetteAlpha, lowHpFloor, dt * 0.90f);
            Color c = Palette.DangerCrimson;
            c.a = Mathf.Clamp01(_vignetteAlpha);
            _damageVignette.color = c;
        }

        // 2. Smooth Health Bar + Delayed White Damage Trail
        if (_hpMainFillRt != null && _hpTrailFillRt != null)
        {
            float mainCur = _hpMainFillRt.anchorMax.x;
            float nextMain = Mathf.Lerp(mainCur, _targetHpRatio, dt * 18f);
            _hpMainFillRt.anchorMax = new Vector2(nextMain, 1f);

            if (_trailHpRatio > _targetHpRatio)
            {
                if (_trailHoldTimer > 0f)
                {
                    _trailHoldTimer -= dt;
                }
                else
                {
                    _trailHpRatio = Mathf.MoveTowards(_trailHpRatio, _targetHpRatio, dt * 0.85f);
                }
            }
            else
            {
                _trailHpRatio = _targetHpRatio;
            }
            _hpTrailFillRt.anchorMax = new Vector2(_trailHpRatio, 1f);
        }

        // 3. Dynamic Crosshair Spread, Stance, UAV Diamonds & Top-Left CoD Minimap
        UpdateDynamicReticleAndStance(dt);
        UpdateUavRadarDiamonds();
        UpdateTacticalMinimap(dt);

        // 4. Expire Killfeed entries
        for (int i = _killFeedItems.Count - 1; i >= 0; i--)
        {
            KillFeedItem item = _killFeedItems[i];
            if (item.Root == null)
            {
                _killFeedItems.RemoveAt(i);
                continue;
            }

            float remaining = item.ExpireAt - Time.unscaledTime;
            if (remaining <= 0f)
            {
                Destroy(item.Root);
                _killFeedItems.RemoveAt(i);
            }
            else if (remaining < 0.6f && item.Group != null)
            {
                item.Group.alpha = remaining / 0.6f;
            }
        }

        // 5. Scoreboard visibility (respects custom Scoreboard keybinding!)
        if (_scoreboardPanel != null)
        {
            Keyboard kb = Keyboard.current;
            bool scoreHeld = GameManager.Instance != null &&
                             GameManager.Instance.IsPlaying &&
                             GameSettings.IsActionHeld(kb, BindableAction.Scoreboard);

            if (_scoreboardPanel.gameObject.activeSelf != scoreHeld)
            {
                _scoreboardPanel.gameObject.SetActive(scoreHeld);
                if (scoreHeld) PopulateScoreboard();
            }
            else if (scoreHeld && Time.unscaledTime >= _scoreboardNextRefresh)
            {
                PopulateScoreboard();
            }
        }
    }

    private void UpdateDynamicReticleAndStance(float dt)
    {
        PlayerController local = PlayerController.LocalInstance;
        bool aiming = local != null && local.IsAiming;
        bool sprinting = local != null && local.IsSprinting;
        float planarSpd = local != null ? local.PlanarSpeed : 0f;

        float desiredSpread = aiming ? 4.5f : (sprinting ? 17f : (_isCrouchingState ? 6.8f : 9.2f + planarSpd * 0.55f));
        _currentReticleSpread = Mathf.Lerp(_currentReticleSpread, desiredSpread, dt * 16f);

        if (_reticleTickL != null)
        {
            _reticleTickL.anchoredPosition = new Vector2(-_currentReticleSpread, 0f);
            _reticleTickR.anchoredPosition = new Vector2(_currentReticleSpread, 0f);
            _reticleTickU.anchoredPosition = new Vector2(0f, _currentReticleSpread);
            _reticleTickD.anchoredPosition = new Vector2(0f, -_currentReticleSpread);
        }

        if (_modernStanceBadgeText != null)
        {
            if (_isCrouchingState)
            {
                _modernStanceBadgeText.text = "ACCROUPI";
                _modernStanceBadgeText.color = Palette.NeonOrange;
            }
            else if (aiming)
            {
                _modernStanceBadgeText.text = "VISÉE PRÉCISE";
                _modernStanceBadgeText.color = Palette.AccentCyan;
            }
            else if (sprinting)
            {
                _modernStanceBadgeText.text = "SPRINT";
                _modernStanceBadgeText.color = Palette.CombatAmber;
            }
            else
            {
                _modernStanceBadgeText.text = "DEBOUT";
                _modernStanceBadgeText.color = Palette.MutedText;
            }
        }
    }

    #region Core Widget Refreshers
    private void RefreshTimerUI(float timer)
    {
        int totalSeconds = Mathf.CeilToInt(Mathf.Max(0f, timer));
        int minutes = totalSeconds / 60;
        int seconds = totalSeconds % 60;
        string formatted = $"{minutes:00}:{seconds:00}";

        if (_modernTimerText != null)
        {
            _modernTimerText.text = formatted;
            _modernTimerText.color = totalSeconds <= 30 ? Palette.DangerCrimson : Palette.NeutralLight;
        }
    }

    private void RefreshPlayerHealth(PlayerHealthChangedEvent e)
    {
        int clampedHp = Mathf.Clamp(e.eHealth, 0, PlayerNetworkHealth.MaxHealth);
        _lastHealth = clampedHp;
        float newRatio = clampedHp / (float)PlayerNetworkHealth.MaxHealth;

        if (newRatio < _targetHpRatio)
        {
            _trailHoldTimer = 0.22f;
        }
        _targetHpRatio = newRatio;

        Color hpCol = clampedHp <= 30
            ? Palette.DangerCrimson
            : (clampedHp <= 60 ? Palette.CombatAmber : Palette.NeutralLight);

        Color barCol = clampedHp <= 30
            ? Palette.DangerCrimson
            : (clampedHp <= 60 ? Palette.CombatAmber : Palette.NeonOrange);

        if (_modernHpValueText != null)
        {
            _modernHpValueText.text = clampedHp.ToString();
            _modernHpValueText.color = hpCol;
        }
        if (_hpMainFillImg != null) _hpMainFillImg.color = barCol;
        if (_vitalityEdgeStripe != null) _vitalityEdgeStripe.color = barCol;

        if (e.eTookDamage)
        {
            _vignetteAlpha = Mathf.Max(_vignetteAlpha, 0.38f);
            _currentReticleSpread = Mathf.Min(_currentReticleSpread + 6f, 24f);
        }
    }

    private void RefreshPlayerScore(PlayerScoreChangedEvent e)
    {
        if (_modernKillsText != null)
        {
            _modernKillsText.text = $"{e.eKills} <size=14><color=#98A5B0>/ {GameManager.TargetKills}</color></size>";
        }
        if (_modernScoreText != null)
        {
            _modernScoreText.text = e.eScore.ToString();
        }
    }

    private void RefreshSessionIDUI(string sessionID)
    {
        _cachedSessionCode = string.IsNullOrEmpty(sessionID) ? "---" : sessionID;
        RefreshTelemetryBadge();
    }

    private void RefreshFpsUI(int fps)
    {
        _cachedFps = fps;
        RefreshTelemetryBadge();
    }

    private void RefreshTelemetryBadge()
    {
        if (_modernTelemetryText != null)
        {
            _modernTelemetryText.text = $"<color=#FF5E2B>#{_cachedSessionCode}</color>   ·   {_cachedFps} FPS";
        }
    }

    private void RefreshMagUI(PlayerMagChangedEvent e)
    {
        _currentWeaponType = e.eWeaponType;
        _currentMagCount = Mathf.Max(0, e.eMag);
        _currentMaxMag = e.eWeaponType == WeaponType.M19 ? 12 : 30;

        if (_modernMagText != null)
        {
            _modernMagText.text = _currentMagCount.ToString();
            _modernMagText.color = _currentMagCount <= Mathf.Max(2, _currentMaxMag / 5)
                ? Palette.DangerCrimson
                : Palette.NeutralLight;
        }

        if (_modernReserveText != null && e.eReserveAmmo >= 0)
        {
            _modernReserveText.text = $"/ {e.eReserveAmmo}";
        }

        if (_ammoBarFillRt != null)
        {
            float ratio = Mathf.Clamp01(_currentMagCount / (float)Mathf.Max(1, _currentMaxMag));
            _ammoBarFillRt.anchorMax = new Vector2(ratio, 1f);
            if (_ammoBarFillImg != null)
            {
                _ammoBarFillImg.color = ratio <= 0.22f ? Palette.DangerCrimson : Palette.NeonOrange;
            }
        }

        if (_modernWeaponIcon != null && _weaponSpriteList != null && _weaponSpriteList.Count > 0)
        {
            int idx = Mathf.Clamp((int)e.eWeaponType, 0, _weaponSpriteList.Count - 1);
            if (_weaponSpriteList[idx] != null)
            {
                _modernWeaponIcon.sprite = _weaponSpriteList[idx];
                _modernWeaponIcon.enabled = true;
            }
        }

        if (_modernWeaponNameText != null && !string.IsNullOrEmpty(e.eWeaponName))
        {
            _modernWeaponNameText.text = e.eWeaponName.ToUpperInvariant();
        }

        RefreshWeaponSlotHighlights();

        if (_reloadPill != null && _reloadBadgeText != null)
        {
            bool showPrompt = e.eIsReloading || _currentMagCount == 0;
            _reloadPill.gameObject.SetActive(showPrompt);
            if (showPrompt)
            {
                string rKey = GameSettings.GetKeyDisplayLabel(BindableAction.Reload);
                _reloadBadgeText.text = e.eIsReloading ? "RECHARGEMENT EN COURS..." : $"[{rKey}] RECHARGER";
                _reloadBadgeText.color = e.eIsReloading ? Palette.CombatAmber : Palette.DangerCrimson;
            }
        }
    }

    private void RefreshGrenadeUI(int grenades)
    {
        for (int i = 0; i < _grenadePipImages.Count; i++)
        {
            Image pip = _grenadePipImages[i];
            if (pip == null) continue;
            pip.color = i < grenades ? Palette.NeonOrange : new Color(0.18f, 0.22f, 0.25f, 0.75f);
        }
    }

    private void RefreshCrouchUI(bool isCrouching)
    {
        _isCrouchingState = isCrouching;
    }

    private void RefreshWeaponSlotHighlights()
    {
        bool m4Active = _currentWeaponType == WeaponType.M4;
        string k1 = GameSettings.GetKeyDisplayLabel(BindableAction.Weapon1);
        string k2 = GameSettings.GetKeyDisplayLabel(BindableAction.Weapon2);

        if (_slot1Bg != null) _slot1Bg.color = m4Active ? Palette.NeonOrange : Palette.SurfaceElevated;
        if (_slot1Label != null)
        {
            _slot1Label.text = $"[{k1}] M4A1";
            _slot1Label.color = m4Active ? Palette.NeutralLight : Palette.MutedText;
        }

        if (_slot2Bg != null) _slot2Bg.color = !m4Active ? Palette.NeonOrange : Palette.SurfaceElevated;
        if (_slot2Label != null)
        {
            _slot2Label.text = $"[{k2}] M19";
            _slot2Label.color = !m4Active ? Palette.NeutralLight : Palette.MutedText;
        }
    }

    private void RefreshDynamicKeybindLabels()
    {
        RefreshWeaponSlotHighlights();

        if (_grenadeKeyLabel != null)
        {
            _grenadeKeyLabel.text = $"GRENADES [{GameSettings.GetKeyDisplayLabel(BindableAction.Grenade)}]";
        }

        RefreshKillstreakStackUI();

        if (_controlsHintStrip != null)
        {
            string kR = GameSettings.GetKeyDisplayLabel(BindableAction.Reload);
            string kG = GameSettings.GetKeyDisplayLabel(BindableAction.Grenade);
            string kC = GameSettings.GetKeyDisplayLabel(BindableAction.Crouch);
            string kV = GameSettings.GetKeyDisplayLabel(BindableAction.ActivateKillstreak);
            string kTab = GameSettings.GetKeyDisplayLabel(BindableAction.Scoreboard);
            _controlsHintStrip.text =
                $"[{kR}] Recharger  ·  [{kG}] Grenade  ·  [{kC}] Accroupi  ·  [{kV}] Killstreak  ·  [{kTab}] Scores  ·  [ÉCHAP] Options";
        }
    }

    private void RefreshKillstreakStackUI()
    {
        if (_streakCounterText != null)
        {
            _streakCounterText.text = $"SÉRIE : {_currentStreakCount}";
            _streakCounterText.color = _currentStreakCount >= 3 ? Palette.NeonOrange : Palette.MutedText;
        }

        string actKey = GameSettings.GetKeyDisplayLabel(BindableAction.ActivateKillstreak);
        string[] names = { "3 · UAV RECON", "5 · TOURELLE", "7 · FRAPPE AÉR." };
        string[] slotKeys = { "3", "4", "5" };
        KillstreakType[] types = { KillstreakType.UavRecon, KillstreakType.SentryTurret, KillstreakType.AirStrike };

        // Highlight highest ready slot with the main [V] trigger hint
        int highestReadyIdx = -1;
        for (int i = 2; i >= 0; i--)
        {
            if ((_availableStreaksMask & (1 << i)) != 0)
            {
                highestReadyIdx = i;
                break;
            }
        }

        for (int i = 0; i < 3; i++)
        {
            bool ready = (_availableStreaksMask & (1 << i)) != 0;
            if (_streakTierBgs[i] != null)
            {
                _streakTierBgs[i].color = ready ? new Color(0.18f, 0.11f, 0.09f, 0.96f) : Palette.SlateDark;
            }
            if (_streakTierIconBgs[i] != null)
            {
                _streakTierIconBgs[i].color = ready ? Palette.NeonOrange : Palette.SurfaceElevated;
            }
            if (_streakTierIcons[i] != null)
            {
                Sprite sp = MinimapRadarSystem.GetKillstreakIcon(types[i]);
                if (sp != null) _streakTierIcons[i].sprite = sp;
                _streakTierIcons[i].color = ready ? Palette.NeutralLight : Palette.MutedText;
            }
            if (_streakTierTexts[i] != null)
            {
                string keyTag = ready
                    ? (i == highestReadyIdx ? $"<color=#FF5E2B>[{actKey}]</color> PRÊT" : $"<color=#FFA02E>[{slotKeys[i]}]</color> PRÊT")
                    : "";
                _streakTierTexts[i].text = ready ? $"{names[i]}  {keyTag}" : names[i];
                _streakTierTexts[i].color = ready ? Palette.NeutralLight : Palette.MutedText;
            }
        }
    }

    private void UpdateUavRadarDiamonds()
    {
        if (_uavRadarLayer == null) return;

        PlayerController local = PlayerController.LocalInstance;
        float remSec = 0f;
        bool uavActive = local != null &&
                         GameManager.Instance != null &&
                         GameManager.Instance.IsPlaying &&
                         UavDroneController.IsActiveForOwner(local.NetworkObjectId, out remSec);

        if (_uavActivePill != null && _uavActivePill.gameObject.activeSelf != uavActive)
        {
            _uavActivePill.gameObject.SetActive(uavActive);
        }

        if (!uavActive)
        {
            for (int i = 0; i < _uavMarkers.Count; i++)
            {
                if (_uavMarkers[i].Root.gameObject.activeSelf) _uavMarkers[i].Root.gameObject.SetActive(false);
            }
            return;
        }

        if (_uavActiveTimerText != null)
        {
            _uavActiveTimerText.text = $"UAV RADAR ACTIF · {remSec:0.0}s";
        }

        Camera cam = Camera.main;
        if (cam == null) return;

        PlayerNetworkHealth[] all = FindObjectsByType<PlayerNetworkHealth>();
        int used = 0;
        float pulse = 0.78f + 0.22f * Mathf.Sin(Time.unscaledTime * 8f);

        for (int i = 0; i < all.Length && used < _uavMarkers.Count; i++)
        {
            PlayerNetworkHealth target = all[i];
            if (target == null || !target.IsSpawned || target.IsPlayerDead) continue;
            if (target.NetworkObjectId == local.NetworkObjectId) continue;

            Vector3 worldPt = target.transform.position + Vector3.up * 1.25f;
            Vector3 screenPt = cam.WorldToScreenPoint(worldPt);

            // Mirror behind-camera enemies onto screen edges so player gets 360° radar awareness
            if (screenPt.z < 0f)
            {
                screenPt.x = Screen.width - screenPt.x;
                screenPt.y = 48f;
            }

            screenPt.x = Mathf.Clamp(screenPt.x, 42f, Screen.width - 42f);
            screenPt.y = Mathf.Clamp(screenPt.y, 48f, Screen.height - 48f);

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_uavRadarLayer, new Vector2(screenPt.x, screenPt.y), null, out Vector2 localUiPos))
            {
                UavDiamondMarker m = _uavMarkers[used++];
                if (!m.Root.gameObject.activeSelf) m.Root.gameObject.SetActive(true);
                m.Root.anchoredPosition = localUiPos;

                int distMeters = Mathf.RoundToInt(Vector3.Distance(local.transform.position, target.transform.position));
                m.DistLabel.text = $"{distMeters}m";

                Color col = Palette.NeonOrange;
                col.a = pulse;
                m.DiamondImg.color = col;
            }
        }

        for (int j = used; j < _uavMarkers.Count; j++)
        {
            if (_uavMarkers[j].Root.gameObject.activeSelf) _uavMarkers[j].Root.gameObject.SetActive(false);
        }
    }
    #endregion

    #region Clean PolyRaid Sunset-Neon HUD Construction
    private void BuildModernPolyRaidHud()
    {
        if (_timer == null) return;
        Canvas parentCanvas = _timer.GetComponentInParent<Canvas>();
        Transform hudTransform = _timer.transform;
        while (hudTransform.parent != null && hudTransform.parent != parentCanvas.transform)
        {
            hudTransform = hudTransform.parent;
        }

        _hudRoot = hudTransform as RectTransform;
        if (_hudRoot == null || _hudRoot.Find("PolyRaid_ModernHUD") != null) return;

        // Deactivate cluttered legacy 2021 HUD children cleanly while preserving serialized references
        for (int i = 0; i < _hudRoot.childCount; i++)
        {
            Transform legacyChild = _hudRoot.GetChild(i);
            if (legacyChild != null) legacyChild.gameObject.SetActive(false);
        }

        TMP_FontAsset displayFont = Palette.DisplayFont;
        TMP_FontAsset bodyFont = Palette.BodyFont;

        GameObject rootGo = new GameObject("PolyRaid_ModernHUD", typeof(RectTransform));
        rootGo.transform.SetParent(_hudRoot, false);
        RectTransform rootRt = rootGo.GetComponent<RectTransform>();
        rootRt.anchorMin = Vector2.zero;
        rootRt.anchorMax = Vector2.one;
        rootRt.offsetMin = Vector2.zero;
        rootRt.offsetMax = Vector2.zero;

        // 1. Damage Vignette
        RectTransform vigRt = CreateBox("DamageVignette", rootRt, Vector2.zero, Vector2.zero, Vector2.zero, Color.clear);
        vigRt.anchorMin = Vector2.zero;
        vigRt.anchorMax = Vector2.one;
        _damageVignette = vigRt.GetComponent<Image>();

        // 2. Top-Center Match Header (Timer + Kills + Score + Sunset Lens-Flare Line)
        RectTransform topHeader = CreateBox("TopMatchHeader", rootRt,
            new Vector2(0.5f, 1f), new Vector2(0f, -14f), new Vector2(396f, 58f), Palette.SlateDark, new Vector2(0.5f, 1f));
        CreateBox("HeaderFlare", topHeader, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(396f, 3f), Palette.NeonOrange, new Vector2(0.5f, 1f));
        CreateBox("HeaderFlareCenter", topHeader, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(180f, 3f), Palette.CombatAmber, new Vector2(0.5f, 1f));

        // Left sub-column: KILLS
        CreateOverlayText("LblKills", topHeader, bodyFont, "ÉLIMINATIONS", 10.5f, Palette.MutedText,
            new Vector2(0f, 1f), new Vector2(18f, -8f), new Vector2(110f, 16f), TextAlignmentOptions.Left, new Vector2(0f, 1f));
        _modernKillsText = CreateOverlayText("ValKills", topHeader, displayFont, $"0 <size=14><color=#98A5B0>/ {GameManager.TargetKills}</color></size>", 22f, Palette.NeonOrange,
            new Vector2(0f, 0f), new Vector2(18f, 6f), new Vector2(120f, 28f), TextAlignmentOptions.Left, new Vector2(0f, 0f));

        // Center Timer Pill
        RectTransform timerBox = CreateBox("TimerCenterBox", topHeader,
            new Vector2(0.5f, 0.5f), new Vector2(0f, -1f), new Vector2(118f, 42f), Palette.SurfacePanel);
        _modernTimerText = CreateOverlayText("ValTimer", timerBox, displayFont, "03:00", 28f, Palette.NeutralLight,
            new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(110f, 38f), TextAlignmentOptions.Center);

        // Right sub-column: SCORE
        CreateOverlayText("LblScore", topHeader, bodyFont, "SCORE", 10.5f, Palette.MutedText,
            new Vector2(1f, 1f), new Vector2(-18f, -8f), new Vector2(110f, 16f), TextAlignmentOptions.Right, new Vector2(1f, 1f));
        _modernScoreText = CreateOverlayText("ValScore", topHeader, displayFont, "0", 22f, Palette.CombatAmber,
            new Vector2(1f, 0f), new Vector2(-18f, 6f), new Vector2(110f, 28f), TextAlignmentOptions.Right, new Vector2(1f, 0f));

        // 3. Top-Left CoD Tactical Minimap Radar + Discreet Telemetry Pill docked right below it
        BuildTacticalMinimap(rootRt, displayFont, bodyFont);

        RectTransform telemetryBox = CreateBox("TopLeftTelemetry", rootRt,
            new Vector2(0f, 1f), new Vector2(20f, -208f), new Vector2(186f, 26f), Palette.SlateDark, new Vector2(0f, 1f));
        CreateBox("LeftTick", telemetryBox, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(3f, 28f), Palette.NeonOrange, new Vector2(0f, 0.5f));
        _modernTelemetryText = CreateOverlayText("TelemetryText", telemetryBox, bodyFont, "<color=#FF5E2B>#---</color>   ·   60 FPS", 12f, Palette.MutedText,
            new Vector2(0.5f, 0.5f), new Vector2(4f, 0f), new Vector2(172f, 24f), TextAlignmentOptions.Left);

        // 4. Bottom-Left Vitality & Stance Card
        RectTransform vitCard = CreateBox("BottomLeftVitality", rootRt,
            new Vector2(0f, 0f), new Vector2(24f, 26f), new Vector2(304f, 84f), Palette.SlateDark, new Vector2(0f, 0f));
        RectTransform vitEdge = CreateBox("LeftNeonBar", vitCard,
            new Vector2(0f, 0.5f), Vector2.zero, new Vector2(4f, 84f), Palette.NeonOrange, new Vector2(0f, 0.5f));
        _vitalityEdgeStripe = vitEdge.GetComponent<Image>();

        CreateOverlayText("HpTag", vitCard, bodyFont, "PV", 13f, Palette.MutedText,
            new Vector2(0f, 1f), new Vector2(18f, -14f), new Vector2(34f, 22f), TextAlignmentOptions.Left, new Vector2(0f, 1f));

        _modernHpValueText = CreateOverlayText("HpBigNumber", vitCard, displayFont, "100", 40f, Palette.NeutralLight,
            new Vector2(0f, 1f), new Vector2(48f, -6f), new Vector2(110f, 46f), TextAlignmentOptions.Left, new Vector2(0f, 1f));

        RectTransform stancePill = CreateBox("StancePill", vitCard,
            new Vector2(1f, 1f), new Vector2(-14f, -12f), new Vector2(118f, 24f), Palette.SurfacePanel, new Vector2(1f, 1f));
        _modernStanceBadgeText = CreateOverlayText("StanceText", stancePill, bodyFont, "DEBOUT", 11.5f, Palette.MutedText,
            new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(108f, 20f), TextAlignmentOptions.Center);

        // Layered Health Track (Background + Delayed White Trail + Active Fill)
        RectTransform hpTrack = CreateBox("HpTrackBg", vitCard,
            new Vector2(0f, 0f), new Vector2(18f, 14f), new Vector2(272f, 14f), new Color(0.04f, 0.06f, 0.075f, 0.95f), new Vector2(0f, 0f));

        _hpTrailFillRt = CreateStretchFill("HpDamageTrail", hpTrack, new Color(1f, 0.92f, 0.85f, 0.85f));
        _hpMainFillRt = CreateStretchFill("HpMainFill", hpTrack, Palette.NeonOrange);
        _hpMainFillImg = _hpMainFillRt.GetComponent<Image>();

        // 5. Bottom-Right Arsenal & Grenades Card
        RectTransform arsCard = CreateBox("BottomRightArsenal", rootRt,
            new Vector2(1f, 0f), new Vector2(-24f, 26f), new Vector2(336f, 96f), Palette.SlateDark, new Vector2(1f, 0f));
        CreateBox("RightNeonBar", arsCard,
            new Vector2(1f, 0.5f), Vector2.zero, new Vector2(4f, 96f), Palette.NeonOrange, new Vector2(1f, 0.5f));

        _modernWeaponNameText = CreateOverlayText("WeaponTitle", arsCard, bodyFont, "M4 CARBINE [AUTO]", 12f, Palette.CombatAmber,
            new Vector2(0f, 1f), new Vector2(16f, -8f), new Vector2(200f, 18f), TextAlignmentOptions.Left, new Vector2(0f, 1f));

        // Weapon silhouette icon
        GameObject iconGo = new GameObject("WeaponSilhouette", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        iconGo.transform.SetParent(arsCard, false);
        RectTransform iconRt = iconGo.GetComponent<RectTransform>();
        iconRt.anchorMin = new Vector2(0f, 1f);
        iconRt.anchorMax = new Vector2(0f, 1f);
        iconRt.pivot = new Vector2(0f, 1f);
        iconRt.anchoredPosition = new Vector2(16f, -26f);
        iconRt.sizeDelta = new Vector2(124f, 34f);
        _modernWeaponIcon = iconGo.GetComponent<Image>();
        _modernWeaponIcon.preserveAspect = true;
        _modernWeaponIcon.color = new Color(0.95f, 0.96f, 0.98f, 0.92f);
        _modernWeaponIcon.raycastTarget = false;
        if (_weaponSpriteList != null && _weaponSpriteList.Count > 0 && _weaponSpriteList[0] != null)
        {
            _modernWeaponIcon.sprite = _weaponSpriteList[0];
        }
        else
        {
            _modernWeaponIcon.enabled = false;
        }

        // Big Magazine + Reserve numbers
        _modernMagText = CreateOverlayText("MagBig", arsCard, displayFont, "30", 40f, Palette.NeutralLight,
            new Vector2(1f, 1f), new Vector2(-78f, -6f), new Vector2(90f, 44f), TextAlignmentOptions.Right, new Vector2(1f, 1f));
        _modernReserveText = CreateOverlayText("ReserveSmall", arsCard, displayFont, "/ 120", 20f, Palette.MutedText,
            new Vector2(1f, 1f), new Vector2(-16f, -18f), new Vector2(60f, 28f), TextAlignmentOptions.Right, new Vector2(1f, 1f));

        // Thin Magazine Depletion Bar
        RectTransform ammoTrack = CreateBox("AmmoBarTrack", arsCard,
            new Vector2(1f, 1f), new Vector2(-16f, -52f), new Vector2(158f, 5f), new Color(0.04f, 0.06f, 0.075f, 0.95f), new Vector2(1f, 1f));
        _ammoBarFillRt = CreateStretchFill("AmmoBarFill", ammoTrack, Palette.NeonOrange);
        _ammoBarFillImg = _ammoBarFillRt.GetComponent<Image>();

        // Bottom Row inside Arsenal Card: Weapon Slots [1]/[2] + Grenade Pips
        RectTransform slot1Rt = CreateBox("Slot1Pill", arsCard,
            new Vector2(0f, 0f), new Vector2(16f, 8f), new Vector2(82f, 22f), Palette.NeonOrange, new Vector2(0f, 0f));
        _slot1Bg = slot1Rt.GetComponent<Image>();
        _slot1Label = CreateOverlayText("Slot1Text", slot1Rt, bodyFont, "[1] M4A1", 11f, Palette.NeutralLight,
            new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(76f, 20f), TextAlignmentOptions.Center);

        RectTransform slot2Rt = CreateBox("Slot2Pill", arsCard,
            new Vector2(0f, 0f), new Vector2(104f, 8f), new Vector2(76f, 22f), Palette.SurfaceElevated, new Vector2(0f, 0f));
        _slot2Bg = slot2Rt.GetComponent<Image>();
        _slot2Label = CreateOverlayText("Slot2Text", slot2Rt, bodyFont, "[2] M19", 11f, Palette.MutedText,
            new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(70f, 20f), TextAlignmentOptions.Center);

        _grenadeKeyLabel = CreateOverlayText("GrenadeLbl", arsCard, bodyFont, "GRENADES [G]", 10.5f, Palette.MutedText,
            new Vector2(1f, 0f), new Vector2(-58f, 8f), new Vector2(90f, 22f), TextAlignmentOptions.Right, new Vector2(1f, 0f));

        _grenadePipImages.Clear();
        for (int g = 0; g < 2; g++)
        {
            RectTransform pipRt = CreateBox($"GrenadePip_{g}", arsCard,
                new Vector2(1f, 0f), new Vector2(-38f + g * 20f, 11f), new Vector2(14f, 16f), Palette.NeonOrange, new Vector2(1f, 0f));
            _grenadePipImages.Add(pipRt.GetComponent<Image>());
        }

        // 6. Dynamic Crosshair + Hitmarker + Reload Pill + Bottom Hint Strip
        BuildDynamicReticle(rootRt);
        BuildHitmarkerTicks(rootRt);

        _reloadPill = CreateBox("ReloadPromptPill", rootRt,
            new Vector2(0.5f, 0.5f), new Vector2(0f, -54f), new Vector2(230f, 28f), Palette.SlateDark);
        _reloadBadgeText = CreateOverlayText("ReloadPromptText", _reloadPill, bodyFont, "", 13f, Palette.CombatAmber,
            new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(216f, 24f), TextAlignmentOptions.Center);
        _reloadPill.gameObject.SetActive(false);

        _controlsHintStrip = CreateOverlayText("ControlsStrip", rootRt, bodyFont, "", 11.5f, new Color(0.65f, 0.70f, 0.75f, 0.78f),
            new Vector2(0.5f, 0f), new Vector2(0f, 10f), new Vector2(760f, 20f), TextAlignmentOptions.Center);

        // 7. Top-Right Killfeed stack
        GameObject kfGo = new GameObject("KillFeedContainer", typeof(RectTransform), typeof(VerticalLayoutGroup));
        kfGo.transform.SetParent(rootRt, false);
        _killFeedContainer = kfGo.GetComponent<RectTransform>();
        _killFeedContainer.anchorMin = new Vector2(1f, 1f);
        _killFeedContainer.anchorMax = new Vector2(1f, 1f);
        _killFeedContainer.pivot = new Vector2(1f, 1f);
        _killFeedContainer.anchoredPosition = new Vector2(-20f, -16f);
        _killFeedContainer.sizeDelta = new Vector2(360f, 180f);
        VerticalLayoutGroup vlg = kfGo.GetComponent<VerticalLayoutGroup>();
        vlg.spacing = 5f;
        vlg.childAlignment = TextAnchor.UpperRight;
        vlg.childControlWidth = true;
        vlg.childControlHeight = false;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        // 8. Respawn Countdown Banner
        _respawnBanner = CreateBox("RespawnBanner", rootRt, new Vector2(0.5f, 0.5f), new Vector2(0f, 84f), new Vector2(460f, 76f), Palette.SlateDark);
        CreateBox("TopBar", _respawnBanner, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(460f, 3f), Palette.DangerCrimson);
        _respawnBannerText = CreateOverlayText("RespawnText", _respawnBanner, displayFont, "", 20f, Palette.NeutralLight,
            new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(430f, 64f), TextAlignmentOptions.Center);
        _respawnBanner.gameObject.SetActive(false);

        // 9. Live Deathmatch Scoreboard + CoD Killstreak Stack, Radar & Callouts
        BuildKillstreakHudElements(rootRt, displayFont, bodyFont);
        BuildScoreboardOverlay(rootRt, displayFont, bodyFont);
    }

    private void BuildKillstreakHudElements(RectTransform rootRt, TMP_FontAsset displayFont, TMP_FontAsset bodyFont)
    {
        // Fullscreen non-blocking layer behind crosshair for UAV 2D Target Diamonds
        GameObject radarGo = new GameObject("UAV_RadarDiamondsLayer", typeof(RectTransform));
        radarGo.transform.SetParent(rootRt, false);
        radarGo.transform.SetSiblingIndex(1); // Right above DamageVignette
        _uavRadarLayer = radarGo.GetComponent<RectTransform>();
        _uavRadarLayer.anchorMin = Vector2.zero;
        _uavRadarLayer.anchorMax = Vector2.one;
        _uavRadarLayer.offsetMin = Vector2.zero;
        _uavRadarLayer.offsetMax = Vector2.zero;

        _uavMarkers.Clear();
        for (int i = 0; i < 8; i++)
        {
            GameObject mGo = new GameObject($"UavDiamond_{i}", typeof(RectTransform));
            mGo.transform.SetParent(_uavRadarLayer, false);
            RectTransform mRt = mGo.GetComponent<RectTransform>();
            mRt.anchorMin = new Vector2(0.5f, 0.5f);
            mRt.anchorMax = new Vector2(0.5f, 0.5f);
            mRt.sizeDelta = new Vector2(36f, 36f);

            RectTransform diamond = CreateBox("Diamond", mRt, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(14f, 14f), Palette.NeonOrange);
            diamond.localRotation = Quaternion.Euler(0f, 0f, 45f);

            RectTransform core = CreateBox("Core", diamond, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(6f, 6f), Palette.SlateDark);
            core.localRotation = Quaternion.identity;

            TMP_Text distTxt = CreateOverlayText("Dist", mRt, bodyFont, "20m", 11f, Palette.CombatAmber,
                new Vector2(0.5f, 0f), new Vector2(0f, -12f), new Vector2(64f, 16f), TextAlignmentOptions.Center);

            mGo.SetActive(false);
            _uavMarkers.Add(new UavDiamondMarker
            {
                Root = mRt,
                DiamondImg = diamond.GetComponent<Image>(),
                DistLabel = distTxt
            });
        }

        // Right-Side CoD Killstreak Stack (anchored cleanly above BottomRightArsenal)
        RectTransform stackRoot = CreateBox("KillstreakStack", rootRt,
            new Vector2(1f, 0f), new Vector2(-24f, 132f), new Vector2(252f, 134f), Color.clear, new Vector2(1f, 0f));

        // Streak counter header
        RectTransform hdrPill = CreateBox("StreakHeader", stackRoot,
            new Vector2(1f, 1f), Vector2.zero, new Vector2(138f, 22f), Palette.SurfacePanel, new Vector2(1f, 1f));
        _streakCounterText = CreateOverlayText("StreakCountTxt", hdrPill, displayFont, "SÉRIE : 0", 13.5f, Palette.MutedText,
            new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(126f, 20f), TextAlignmentOptions.Center);

        // 3 Tier Slots with Dedicated Icons (bottom = 3 UAV, middle = 5 Sentry, top = 7 AirStrike)
        KillstreakType[] iconTypes = { KillstreakType.UavRecon, KillstreakType.SentryTurret, KillstreakType.AirStrike };
        for (int i = 0; i < 3; i++)
        {
            float yPos = i * 34f;
            RectTransform tierRt = CreateBox($"StreakTier_{i}", stackRoot,
                new Vector2(1f, 0f), new Vector2(0f, yPos), new Vector2(252f, 30f), Palette.SlateDark, new Vector2(1f, 0f));
            CreateBox("RightTick", tierRt, new Vector2(1f, 0.5f), Vector2.zero, new Vector2(3f, 30f), Palette.NeonOrange, new Vector2(1f, 0.5f));

            // Left Icon Square inside Tier Card
            RectTransform iconBadge = CreateBox("IconBox", tierRt,
                new Vector2(0f, 0.5f), new Vector2(3f, 0f), new Vector2(26f, 26f), Palette.SurfaceElevated, new Vector2(0f, 0.5f));
            _streakTierIconBgs[i] = iconBadge.GetComponent<Image>();

            GameObject icGo = new GameObject("StreakSprite", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            icGo.transform.SetParent(iconBadge, false);
            RectTransform icRt = icGo.GetComponent<RectTransform>();
            icRt.anchorMin = Vector2.zero;
            icRt.anchorMax = Vector2.one;
            icRt.offsetMin = new Vector2(2f, 2f);
            icRt.offsetMax = new Vector2(-2f, -2f);
            Image icImg = icGo.GetComponent<Image>();
            icImg.preserveAspect = true;
            icImg.raycastTarget = false;
            Sprite sp = MinimapRadarSystem.GetKillstreakIcon(iconTypes[i]);
            if (sp != null) icImg.sprite = sp;
            _streakTierIcons[i] = icImg;

            _streakTierBgs[i] = tierRt.GetComponent<Image>();
            _streakTierTexts[i] = CreateOverlayText("TierTxt", tierRt, bodyFont, "", 11.5f, Palette.MutedText,
                new Vector2(1f, 0.5f), new Vector2(-10f, 0f), new Vector2(206f, 24f), TextAlignmentOptions.Right, new Vector2(1f, 0.5f));
        }

        // Active UAV Countdown Pill right above KillstreakStack
        _uavActivePill = CreateBox("UavActiveBadge", rootRt,
            new Vector2(1f, 0f), new Vector2(-24f, 272f), new Vector2(252f, 26f), Palette.SlateDark, new Vector2(1f, 0f));
        CreateBox("CyanBar", _uavActivePill, new Vector2(1f, 0.5f), Vector2.zero, new Vector2(4f, 26f), Palette.AccentCyan, new Vector2(1f, 0.5f));
        _uavActiveTimerText = CreateOverlayText("UavTimerTxt", _uavActivePill, displayFont, "UAV RADAR ACTIF", 14f, Palette.AccentCyan,
            new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(236f, 22f), TextAlignmentOptions.Center);
        _uavActivePill.gameObject.SetActive(false);

        // Top-Center Animated CoD Radio Callout Banner (below TopMatchHeader) + Streak Icon
        _streakCalloutBanner = CreateBox("KillstreakCalloutBanner", rootRt,
            new Vector2(0.5f, 1f), new Vector2(0f, -82f), new Vector2(540f, 58f), Palette.SlateDark, new Vector2(0.5f, 1f));
        _streakCalloutGroup = _streakCalloutBanner.gameObject.AddComponent<CanvasGroup>();
        RectTransform topStripe = CreateBox("CalloutStripe", _streakCalloutBanner,
            new Vector2(0.5f, 1f), Vector2.zero, new Vector2(540f, 3f), Palette.NeonOrange, new Vector2(0.5f, 1f));
        _streakCalloutAccent = topStripe.GetComponent<Image>();

        GameObject bannerIcGo = new GameObject("CalloutIcon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        bannerIcGo.transform.SetParent(_streakCalloutBanner, false);
        RectTransform bannerIcRt = bannerIcGo.GetComponent<RectTransform>();
        bannerIcRt.anchorMin = new Vector2(0f, 0.5f);
        bannerIcRt.anchorMax = new Vector2(0f, 0.5f);
        bannerIcRt.pivot = new Vector2(0f, 0.5f);
        bannerIcRt.anchoredPosition = new Vector2(16f, -1f);
        bannerIcRt.sizeDelta = new Vector2(38f, 38f);
        _streakCalloutIcon = bannerIcGo.GetComponent<Image>();
        _streakCalloutIcon.preserveAspect = true;
        _streakCalloutIcon.raycastTarget = false;

        _streakCalloutTitle = CreateOverlayText("CalloutTitle", _streakCalloutBanner, displayFont, "", 19f, Palette.NeonOrange,
            new Vector2(0f, 1f), new Vector2(66f, -7f), new Vector2(456f, 26f), TextAlignmentOptions.Left, new Vector2(0f, 1f));
        _streakCalloutSubtitle = CreateOverlayText("CalloutSub", _streakCalloutBanner, bodyFont, "", 12f, Palette.NeutralLight,
            new Vector2(0f, 0f), new Vector2(66f, 7f), new Vector2(456f, 20f), TextAlignmentOptions.Left, new Vector2(0f, 0f));
        _streakCalloutBanner.gameObject.SetActive(false);

        RefreshKillstreakStackUI();
    }

    private void BuildTacticalMinimap(RectTransform rootRt, TMP_FontAsset displayFont, TMP_FontAsset bodyFont)
    {
        _minimapFrame = CreateBox("TopLeft_CoDMinimap", rootRt,
            new Vector2(0f, 1f), new Vector2(20f, -16f), new Vector2(186f, 186f), Palette.SlateDark, new Vector2(0f, 1f));

        RectTransform flare = CreateBox("TopFlare", _minimapFrame,
            new Vector2(0.5f, 1f), Vector2.zero, new Vector2(186f, 3f), Palette.NeonOrange, new Vector2(0.5f, 1f));
        _minimapTopFlare = flare.GetComponent<Image>();

        // Masked inner radar viewport (172 x 172 px -> HalfViewportPx = 86f)
        GameObject vpGo = new GameObject("RadarViewport", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(RectMask2D));
        vpGo.transform.SetParent(_minimapFrame, false);
        RectTransform vpRt = vpGo.GetComponent<RectTransform>();
        vpRt.anchorMin = new Vector2(0.5f, 0.5f);
        vpRt.anchorMax = new Vector2(0.5f, 0.5f);
        vpRt.anchoredPosition = new Vector2(0f, -1f);
        vpRt.sizeDelta = new Vector2(MinimapHalfViewportPx * 2f, MinimapHalfViewportPx * 2f);
        Image vpBg = vpGo.GetComponent<Image>();
        vpBg.color = new Color(0.05f, 0.08f, 0.10f, 0.96f);
        vpBg.raycastTarget = false;

        // Rotating World Blueprint Layer inside Viewport
        GameObject pivotGo = new GameObject("WorldBlueprintPivot", typeof(RectTransform));
        pivotGo.transform.SetParent(vpRt, false);
        _minimapPivotRt = pivotGo.GetComponent<RectTransform>();
        _minimapPivotRt.anchorMin = new Vector2(0.5f, 0.5f);
        _minimapPivotRt.anchorMax = new Vector2(0.5f, 0.5f);
        _minimapPivotRt.sizeDelta = Vector2.zero;

        GameObject bpGo = new GameObject("BlueprintRawImage", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
        bpGo.transform.SetParent(_minimapPivotRt, false);
        _minimapBlueprintRt = bpGo.GetComponent<RectTransform>();
        _minimapBlueprintRt.anchorMin = new Vector2(0.5f, 0.5f);
        _minimapBlueprintRt.anchorMax = new Vector2(0.5f, 0.5f);
        _minimapBlueprintImg = bpGo.GetComponent<RawImage>();
        _minimapBlueprintImg.raycastTarget = false;

        // Subtle radar range ring + crosshair hairlines
        CreateBox("CrosshairH", vpRt, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(172f, 1f), new Color(1f, 1f, 1f, 0.06f));
        CreateBox("CrosshairV", vpRt, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1f, 172f), new Color(1f, 1f, 1f, 0.06f));

        // FOV Vision Cone Rays (+34 deg / -34 deg from center pointing UP)
        RectTransform fovL = CreateBox("FovRayL", vpRt, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1.5f, 74f), new Color(0.95f, 0.97f, 1f, 0.18f), new Vector2(0.5f, 0f));
        fovL.localRotation = Quaternion.Euler(0f, 0f, 34f);
        RectTransform fovR = CreateBox("FovRayR", vpRt, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1.5f, 74f), new Color(0.95f, 0.97f, 1f, 0.18f), new Vector2(0.5f, 0f));
        fovR.localRotation = Quaternion.Euler(0f, 0f, -34f);

        // Rotating UAV Sonar Sweep Line
        _minimapSweepLineRt = CreateBox("UavSonarSweepLine", vpRt,
            new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(2.5f, 92f),
            new Color(Palette.AccentCyan.r, Palette.AccentCyan.g, Palette.AccentCyan.b, 0.65f), new Vector2(0.5f, 0f));
        _minimapSweepLineRt.gameObject.SetActive(false);

        // Incoming AirStrike Danger Zone Indicators (pool of 3)
        _minimapStrikeCircles.Clear();
        for (int s = 0; s < 3; s++)
        {
            RectTransform sz = CreateBox($"StrikeZone_{s}", vpRt,
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(36f, 36f),
                new Color(Palette.DangerCrimson.r, Palette.DangerCrimson.g, Palette.DangerCrimson.b, 0.35f));
            sz.localRotation = Quaternion.Euler(0f, 0f, 45f);
            sz.gameObject.SetActive(false);
            _minimapStrikeCircles.Add(sz);
        }

        // Deployed Sentry Turret Icons on Minimap (pool of 4)
        _minimapTurretBlips.Clear();
        Sprite sentrySp = MinimapRadarSystem.GetKillstreakIcon(KillstreakType.SentryTurret);
        for (int t = 0; t < 4; t++)
        {
            RectTransform tRt = CreateBox($"TurretBlip_{t}", vpRt, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(15f, 15f), Palette.AccentCyan);
            Image tImg = tRt.GetComponent<Image>();
            if (sentrySp != null)
            {
                tImg.sprite = sentrySp;
                tImg.preserveAspect = true;
            }
            tRt.gameObject.SetActive(false);
            _minimapTurretBlips.Add(new MinimapBlipRefs { Root = tRt, Img = tImg });
        }

        // Enemy / Bot Blips (Gunfire Pings + UAV Sweep Diamonds, pool of 10)
        _minimapEnemyBlips.Clear();
        for (int e = 0; e < 10; e++)
        {
            RectTransform bRt = CreateBox($"EnemyBlip_{e}", vpRt, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(9f, 9f), Palette.DangerCrimson);
            bRt.localRotation = Quaternion.Euler(0f, 0f, 45f);
            bRt.gameObject.SetActive(false);
            _minimapEnemyBlips.Add(new MinimapBlipRefs { Root = bRt, Img = bRt.GetComponent<Image>() });
        }

        // Local Player Center Chevron (always centered, pointing UP = view direction)
        RectTransform selfShadow = CreateBox("SelfOutline", vpRt, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(11f, 11f), Palette.SlateDark);
        selfShadow.localRotation = Quaternion.Euler(0f, 0f, 45f);
        RectTransform selfCore = CreateBox("SelfCore", vpRt, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(7.5f, 7.5f), Palette.AccentCyan);
        selfCore.localRotation = Quaternion.Euler(0f, 0f, 45f);
        CreateBox("SelfNose", vpRt, new Vector2(0.5f, 0.5f), new Vector2(0f, 5.5f), new Vector2(3f, 5f), Palette.NeutralLight);

        // Orbiting North ('N') Cardinal Badge + Arena Footer Tag
        _minimapNorthBadgeRt = CreateBox("CompassNorthPill", vpRt, new Vector2(0.5f, 0.5f), new Vector2(0f, 76f), new Vector2(16f, 15f), Palette.SlateDark);
        CreateOverlayText("N_Txt", _minimapNorthBadgeRt, displayFont, "N", 11.5f, Palette.NeonOrange,
            new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(16f, 15f), TextAlignmentOptions.Center);

        RectTransform mapNameStrip = CreateBox("ArenaNameFooter", vpRt,
            new Vector2(0.5f, 0f), Vector2.zero, new Vector2(172f, 18f), new Color(0.05f, 0.07f, 0.09f, 0.84f), new Vector2(0.5f, 0f));
        _minimapArenaNameText = CreateOverlayText("ArenaNameTxt", mapNameStrip, bodyFont, "RADAR TACTIQUE", 9.5f, Palette.MutedText,
            new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(162f, 16f), TextAlignmentOptions.Center);
    }

    private void UpdateTacticalMinimap(float dt)
    {
        if (_minimapFrame == null) return;

        PlayerController local = PlayerController.LocalInstance;
        if (local == null) return;

        MinimapRadarSystem.PruneExpiredPings();

        Vector3 playerPos = local.transform.position;
        Camera cam = Camera.main;
        float yawDeg = cam != null ? cam.transform.eulerAngles.y : local.transform.eulerAngles.y;
        float pxPerMeter = MinimapHalfViewportPx / MinimapRangeMeters;

        // 1. Update Blueprint Texture alignment & rotation (0ms GPU cost!)
        if (_minimapBlueprintImg != null && MinimapRadarSystem.BlueprintTexture != null)
        {
            if (_minimapBlueprintImg.texture != MinimapRadarSystem.BlueprintTexture)
            {
                _minimapBlueprintImg.texture = MinimapRadarSystem.BlueprintTexture;
            }
            float fullWorldMeters = MinimapRadarSystem.BlueprintHalfExtent * 2f;
            float bpSizePx = fullWorldMeters * pxPerMeter;
            _minimapBlueprintRt.sizeDelta = new Vector2(bpSizePx, bpSizePx);

            Vector2 centerXZ = MinimapRadarSystem.BlueprintCenterXZ;
            _minimapBlueprintRt.anchoredPosition = new Vector2(
                -(playerPos.x - centerXZ.x) * pxPerMeter,
                -(playerPos.z - centerXZ.y) * pxPerMeter);
            _minimapPivotRt.localRotation = Quaternion.Euler(0f, 0f, yawDeg);
        }

        // 2. Orbit North ('N') compass indicator along edge
        if (_minimapNorthBadgeRt != null)
        {
            Vector3 northRel = Quaternion.Euler(0f, -yawDeg, 0f) * Vector3.forward;
            _minimapNorthBadgeRt.anchoredPosition = new Vector2(northRel.x, northRel.z) * (MinimapHalfViewportPx - 10f);
        }

        if (_minimapArenaNameText != null && LevelManager.Instance != null)
        {
            _minimapArenaNameText.text = LevelManager.Instance.CurrentMapName.ToUpperInvariant();
        }

        // 3. Check UAV Recon active state
        bool uavOnline = UavDroneController.IsActiveForOwner(local.NetworkObjectId, out _);
        if (_minimapTopFlare != null)
        {
            _minimapTopFlare.color = uavOnline ? Palette.AccentCyan : Palette.NeonOrange;
        }
        if (_minimapSweepLineRt != null)
        {
            if (_minimapSweepLineRt.gameObject.activeSelf != uavOnline)
            {
                _minimapSweepLineRt.gameObject.SetActive(uavOnline);
            }
            if (uavOnline)
            {
                float sweepAngle = -(Time.unscaledTime * 210f) % 360f;
                _minimapSweepLineRt.localRotation = Quaternion.Euler(0f, 0f, sweepAngle);
            }
        }

        // 4. AirStrike Danger Zones on Minimap
        IReadOnlyList<MinimapRadarSystem.StrikeZonePing> zones = MinimapRadarSystem.StrikeZones;
        int zUsed = 0;
        for (int i = 0; i < zones.Count && zUsed < _minimapStrikeCircles.Count; i++)
        {
            RectTransform zRt = _minimapStrikeCircles[zUsed++];
            if (!zRt.gameObject.activeSelf) zRt.gameObject.SetActive(true);
            zRt.anchoredPosition = WorldToMinimapClamped(zones[i].Center, playerPos, yawDeg, pxPerMeter, false);
            float diamPx = zones[i].Radius * 2f * pxPerMeter;
            zRt.sizeDelta = new Vector2(diamPx, diamPx);
            Image zImg = zRt.GetComponent<Image>();
            if (zImg != null)
            {
                Color c = zones[i].IsFriendly ? Palette.AccentCyan : Palette.DangerCrimson;
                c.a = 0.25f + 0.20f * Mathf.Sin(Time.unscaledTime * 18f);
                zImg.color = c;
            }
        }
        for (int i = zUsed; i < _minimapStrikeCircles.Count; i++)
        {
            if (_minimapStrikeCircles[i].gameObject.activeSelf) _minimapStrikeCircles[i].gameObject.SetActive(false);
        }

        // 5. Deployed Sentry Turrets on Minimap
        int tUsed = 0;
        foreach (SentryTurretController turret in SentryTurretController.AllActive)
        {
            if (turret == null || turret.IsDestroyed || tUsed >= _minimapTurretBlips.Count) continue;
            MinimapBlipRefs tb = _minimapTurretBlips[tUsed++];
            if (!tb.Root.gameObject.activeSelf) tb.Root.gameObject.SetActive(true);
            tb.Root.anchoredPosition = WorldToMinimapClamped(turret.transform.position, playerPos, yawDeg, pxPerMeter, true);
            tb.Img.color = turret.OwnerNetObjId == local.NetworkObjectId ? Palette.AccentCyan : Palette.NeonOrange;
        }
        for (int i = tUsed; i < _minimapTurretBlips.Count; i++)
        {
            if (_minimapTurretBlips[i].Root.gameObject.activeSelf) _minimapTurretBlips[i].Root.gameObject.SetActive(false);
        }

        // 6. Enemy Blips: Full Real-Time Positions when UAV Online, OR Gunfire Red Dots (CoD Unsuppressed Fire!)
        int bUsed = 0;
        if (uavOnline)
        {
            PlayerNetworkHealth[] all = FindObjectsByType<PlayerNetworkHealth>();
            float pulse = 0.78f + 0.22f * Mathf.Sin(Time.unscaledTime * 10f);
            for (int i = 0; i < all.Length && bUsed < _minimapEnemyBlips.Count; i++)
            {
                PlayerNetworkHealth p = all[i];
                if (p == null || !p.IsSpawned || p.IsPlayerDead) continue;
                if (p.NetworkObjectId == local.NetworkObjectId) continue;

                MinimapBlipRefs blip = _minimapEnemyBlips[bUsed++];
                if (!blip.Root.gameObject.activeSelf) blip.Root.gameObject.SetActive(true);
                blip.Root.anchoredPosition = WorldToMinimapClamped(p.transform.position, playerPos, yawDeg, pxPerMeter, true);
                Color c = Palette.NeonOrange;
                c.a = pulse;
                blip.Img.color = c;
            }
        }
        else
        {
            IReadOnlyList<MinimapRadarSystem.GunfirePing> pings = MinimapRadarSystem.GunfirePings;
            float now = Time.time;
            for (int i = 0; i < pings.Count && bUsed < _minimapEnemyBlips.Count; i++)
            {
                MinimapRadarSystem.GunfirePing ping = pings[i];
                if (ping.ShooterNetObjId == local.NetworkObjectId) continue;

                float alpha = Mathf.Clamp01((ping.ExpireTime - now) / 1.4f);
                if (alpha <= 0.02f) continue;

                MinimapBlipRefs blip = _minimapEnemyBlips[bUsed++];
                if (!blip.Root.gameObject.activeSelf) blip.Root.gameObject.SetActive(true);
                blip.Root.anchoredPosition = WorldToMinimapClamped(ping.WorldPos, playerPos, yawDeg, pxPerMeter, true);
                Color c = Palette.DangerCrimson;
                c.a = alpha;
                blip.Img.color = c;
            }
        }

        for (int i = bUsed; i < _minimapEnemyBlips.Count; i++)
        {
            if (_minimapEnemyBlips[i].Root.gameObject.activeSelf) _minimapEnemyBlips[i].Root.gameObject.SetActive(false);
        }
    }

    private static Vector2 WorldToMinimapClamped(Vector3 worldTarget, Vector3 playerPos, float yawDeg, float pxPerMeter, bool clampToEdge)
    {
        Vector3 d = worldTarget - playerPos;
        Vector3 localRel = Quaternion.Euler(0f, -yawDeg, 0f) * new Vector3(d.x, 0f, d.z);
        Vector2 uiPos = new Vector2(localRel.x * pxPerMeter, localRel.z * pxPerMeter);

        if (clampToEdge)
        {
            float maxCoord = MinimapHalfViewportPx - 7f;
            float peak = Mathf.Max(Mathf.Abs(uiPos.x), Mathf.Abs(uiPos.y));
            if (peak > maxCoord && peak > 0.001f)
            {
                uiPos *= (maxCoord / peak);
            }
        }
        return uiPos;
    }

    private void ShowKillstreakBanner(KillstreakBannerEvent e)
    {
        if (_streakCalloutBanner == null || e == null) return;

        Color accent = e.eIsAlert ? Palette.DangerCrimson : Palette.NeonOrange;
        if (_streakCalloutAccent != null) _streakCalloutAccent.color = accent;

        if (_streakCalloutIcon != null)
        {
            Sprite icon = MinimapRadarSystem.GetKillstreakIcon(e.eStreakType);
            _streakCalloutIcon.enabled = icon != null;
            if (icon != null)
            {
                _streakCalloutIcon.sprite = icon;
                _streakCalloutIcon.color = accent;
            }
        }

        if (_streakCalloutTitle != null)
        {
            _streakCalloutTitle.text = e.eTitle ?? string.Empty;
            _streakCalloutTitle.color = accent;
        }
        if (_streakCalloutSubtitle != null)
        {
            _streakCalloutSubtitle.text = e.eSubtitle ?? string.Empty;
            _streakCalloutSubtitle.color = Palette.NeutralLight;
        }

        if (_streakBannerRoutine != null) StopCoroutine(_streakBannerRoutine);
        _streakBannerRoutine = StartCoroutine(AnimateKillstreakBannerCoroutine());
    }

    private IEnumerator AnimateKillstreakBannerCoroutine()
    {
        _streakCalloutBanner.gameObject.SetActive(true);
        if (_streakCalloutGroup != null) _streakCalloutGroup.alpha = 1f;

        yield return Ease.Tween(0.18f, k =>
        {
            float s = Mathf.Lerp(0.82f, 1f, k);
            _streakCalloutBanner.localScale = new Vector3(s, s, 1f);
        }, Ease.OutBack);

        yield return new WaitForSecondsRealtime(2.8f);

        yield return Ease.Tween(0.35f, k =>
        {
            if (_streakCalloutGroup != null) _streakCalloutGroup.alpha = 1f - k;
        }, Ease.OutCubic);

        _streakCalloutBanner.gameObject.SetActive(false);
        _streakBannerRoutine = null;
    }

    private void BuildDynamicReticle(RectTransform parent)
    {
        CreateBox("ReticleCenterShadow", parent, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(5f, 5f), new Color(0f, 0f, 0f, 0.65f));
        CreateBox("ReticleCenterDot", parent, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(3f, 3f), Palette.NeonOrange);

        Color tickCol = new Color(0.96f, 0.97f, 0.99f, 0.88f);
        _reticleTickL = CreateBox("TickL", parent, new Vector2(0.5f, 0.5f), new Vector2(-9f, 0f), new Vector2(7f, 2f), tickCol);
        _reticleTickR = CreateBox("TickR", parent, new Vector2(0.5f, 0.5f), new Vector2(9f, 0f), new Vector2(7f, 2f), tickCol);
        _reticleTickU = CreateBox("TickU", parent, new Vector2(0.5f, 0.5f), new Vector2(0f, 9f), new Vector2(2f, 7f), tickCol);
        _reticleTickD = CreateBox("TickD", parent, new Vector2(0.5f, 0.5f), new Vector2(0f, -9f), new Vector2(2f, 7f), tickCol);
    }

    private void BuildHitmarkerTicks(RectTransform parent)
    {
        GameObject hmGo = new GameObject("HitmarkerGroup", typeof(RectTransform));
        hmGo.transform.SetParent(parent, false);
        _hitmarkerGroup = hmGo.GetComponent<RectTransform>();
        _hitmarkerGroup.anchorMin = new Vector2(0.5f, 0.5f);
        _hitmarkerGroup.anchorMax = new Vector2(0.5f, 0.5f);
        _hitmarkerGroup.sizeDelta = new Vector2(40f, 40f);

        _hitmarkerTicks.Clear();
        float[] angles = { 45f, 135f, 225f, 315f };
        foreach (float angle in angles)
        {
            RectTransform tick = CreateBox($"HMTick_{angle}", _hitmarkerGroup, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(12f, 2.5f), Palette.NeutralLight);
            float rad = angle * Mathf.Deg2Rad;
            tick.anchoredPosition = new Vector2(Mathf.Cos(rad) * 11f, Mathf.Sin(rad) * 11f);
            tick.localRotation = Quaternion.Euler(0f, 0f, angle);
            _hitmarkerTicks.Add(tick.GetComponent<Image>());
        }

        _hitmarkerGroup.gameObject.SetActive(false);
    }

    private void BuildScoreboardOverlay(RectTransform parent, TMP_FontAsset displayFont, TMP_FontAsset bodyFont)
    {
        _scoreboardPanel = CreateBox("ScoreboardPanel", parent, new Vector2(0.5f, 0.5f), new Vector2(0f, 20f), new Vector2(700f, 420f), Palette.SlateDark);
        CreateBox("AccentHeader", _scoreboardPanel, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(700f, 4f), Palette.NeonOrange);

        CreateOverlayText("Title", _scoreboardPanel, displayFont, "POLYRAID // CLASSEMENT", 24f, Palette.NeonOrange,
            new Vector2(0f, 1f), new Vector2(24f, -16f), new Vector2(380f, 32f), TextAlignmentOptions.Left, new Vector2(0f, 1f));

        _scoreboardSubtitle = CreateOverlayText("Subtitle", _scoreboardPanel, bodyFont, $"OBJECTIF : {GameManager.TargetKills} KILLS", 13f, Palette.CombatAmber,
            new Vector2(1f, 1f), new Vector2(-24f, -22f), new Vector2(280f, 24f), TextAlignmentOptions.Right, new Vector2(1f, 1f));

        RectTransform headerRow = CreateBox("HeaderRow", _scoreboardPanel, new Vector2(0.5f, 1f), new Vector2(0f, -64f), new Vector2(656f, 30f), Palette.SurfacePanel, new Vector2(0.5f, 1f));
        CreateRowColumns(headerRow, bodyFont, "#", "COMBATTANT", "KILLS", "MORTS", "SCORE", Palette.MutedText);

        _scoreboardRows.Clear();
        for (int i = 0; i < 8; i++)
        {
            RectTransform rowRt = CreateBox($"PlayerRow_{i}", _scoreboardPanel, new Vector2(0.5f, 1f),
                new Vector2(0f, -100f - i * 37f), new Vector2(656f, 33f), Palette.SurfacePanel, new Vector2(0.5f, 1f));

            ScoreboardRow row = new ScoreboardRow
            {
                Root = rowRt.gameObject,
                Bg = rowRt.GetComponent<Image>()
            };
            TMP_Text[] cols = CreateRowColumns(rowRt, bodyFont, "-", "-", "0", "0", "0", Palette.NeutralLight);
            row.Rank = cols[0];
            row.Name = cols[1];
            row.Kills = cols[2];
            row.Deaths = cols[3];
            row.Score = cols[4];
            row.Root.SetActive(false);
            _scoreboardRows.Add(row);
        }

        _scoreboardPanel.gameObject.SetActive(false);
    }

    private void BuildRuntimeGameOverSummary()
    {
        if (_timer == null) return;
        Canvas rootCanvas = _timer.GetComponentInParent<Canvas>();
        if (rootCanvas == null) return;

        Transform gameOverTr = null;
        foreach (Transform child in rootCanvas.transform)
        {
            if (child.name.IndexOf("Over", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                child.name.IndexOf("End", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                gameOverTr = child;
                break;
            }
        }
        if (gameOverTr == null || gameOverTr.Find("MatchSummaryCard") != null) return;

        TMP_FontAsset displayFont = Palette.DisplayFont;
        TMP_FontAsset bodyFont = Palette.BodyFont;

        RectTransform card = CreateBox("MatchSummaryCard", gameOverTr as RectTransform,
            new Vector2(0.5f, 0f), new Vector2(0f, 28f), new Vector2(620f, 138f), Palette.SlateDark, new Vector2(0.5f, 0f));
        card.GetComponent<Image>().raycastTarget = true;

        CreateBox("TopAccent", card, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(620f, 3f), Palette.NeonOrange, new Vector2(0.5f, 1f));

        _gameOverWinnerText = CreateOverlayText("WinnerTitle", card, displayFont, "FIN DE MANCHE", 25f, Palette.NeonOrange,
            new Vector2(0.5f, 1f), new Vector2(0f, -12f), new Vector2(580f, 34f), TextAlignmentOptions.Center, new Vector2(0.5f, 1f));

        _gameOverSummaryText = CreateOverlayText("SummaryStats", card, bodyFont, "", 14.5f, Palette.NeutralLight,
            new Vector2(0.5f, 1f), new Vector2(0f, -48f), new Vector2(580f, 28f), TextAlignmentOptions.Center, new Vector2(0.5f, 1f));

        GameObject btnGo = new GameObject("RematchButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        btnGo.transform.SetParent(card, false);
        RectTransform btnRt = btnGo.GetComponent<RectTransform>();
        btnRt.anchorMin = new Vector2(0.5f, 0f);
        btnRt.anchorMax = new Vector2(0.5f, 0f);
        btnRt.pivot = new Vector2(0.5f, 0f);
        btnRt.anchoredPosition = new Vector2(0f, 14f);
        btnRt.sizeDelta = new Vector2(246f, 38f);
        btnGo.GetComponent<Image>().color = Palette.NeonOrange;

        _rematchButton = btnGo.GetComponent<Button>();
        _rematchButton.onClick.AddListener(() =>
        {
            if (GameManager.Instance != null) GameManager.Instance.RequestRematch();
        });

        CreateOverlayText("BtnText", btnRt, displayFont, "REJOUER LA MANCHE", 17f, Palette.NeutralLight,
            new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(230f, 34f), TextAlignmentOptions.Center);
    }

    private void PopulateScoreboard()
    {
        _scoreboardNextRefresh = Time.unscaledTime + 0.25f;
        if (_scoreboardSubtitle != null && LevelManager.Instance != null)
        {
            _scoreboardSubtitle.text = $"{LevelManager.Instance.CurrentMapName.ToUpperInvariant()}  ·  {GameManager.TargetKills} KILLS";
        }

        PlayerNetworkHealth[] players = FindObjectsByType<PlayerNetworkHealth>();
        System.Array.Sort(players, (a, b) =>
        {
            int kCmp = b.Kills.Value.CompareTo(a.Kills.Value);
            if (kCmp != 0) return kCmp;
            int sCmp = b.Score.Value.CompareTo(a.Score.Value);
            if (sCmp != 0) return sCmp;
            return a.Deaths.Value.CompareTo(b.Deaths.Value);
        });

        for (int i = 0; i < _scoreboardRows.Count; i++)
        {
            ScoreboardRow row = _scoreboardRows[i];
            if (i < players.Length && players[i] != null)
            {
                PlayerNetworkHealth p = players[i];
                bool isLocal = p.IsLocalHuman;
                row.Root.SetActive(true);
                row.Bg.color = isLocal
                    ? new Color(Palette.NeonOrange.r, Palette.NeonOrange.g, Palette.NeonOrange.b, 0.24f)
                    : Palette.SurfacePanel;

                Color textCol = isLocal ? Palette.NeonOrange : (p.IsBot.Value ? Palette.CombatAmber : Palette.NeutralLight);
                row.Rank.text = $"#{i + 1}";
                row.Rank.color = i == 0 ? Palette.CombatAmber : textCol;
                row.Name.text = isLocal ? $"{p.DisplayName} (VOUS)" : p.DisplayName;
                row.Name.color = textCol;
                row.Kills.text = p.Kills.Value.ToString();
                row.Kills.color = textCol;
                row.Deaths.text = p.Deaths.Value.ToString();
                row.Deaths.color = Palette.MutedText;
                row.Score.text = p.Score.Value.ToString();
                row.Score.color = Palette.CombatAmber;
            }
            else
            {
                row.Root.SetActive(false);
            }
        }
    }

    private void PushKillFeedEntry(KillFeedEvent e)
    {
        if (_killFeedContainer == null) return;

        while (_killFeedItems.Count >= 4)
        {
            if (_killFeedItems[0].Root != null) Destroy(_killFeedItems[0].Root);
            _killFeedItems.RemoveAt(0);
        }

        GameObject itemGo = new GameObject("KillFeedEntry", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(CanvasGroup));
        itemGo.transform.SetParent(_killFeedContainer, false);
        RectTransform rt = itemGo.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(354f, 30f);

        Image bg = itemGo.GetComponent<Image>();
        bg.color = Palette.SlateDark;
        bg.raycastTarget = false;

        CreateBox("RightAccent", rt, new Vector2(1f, 0.5f), Vector2.zero, new Vector2(3f, 30f), Palette.NeonOrange, new Vector2(1f, 0.5f));

        string hsTag = e.eIsHeadshot ? " <color=#FFA02E>[TÊTE]</color>" : "";
        string label = $"<color=#FF5E2B>{e.eKiller}</color>  <color=#98A5B0>[{e.eWeapon}]</color>{hsTag}  <color=#F4F6F8>{e.eVictim}</color>";

        CreateOverlayText("FeedText", rt, Palette.BodyFont, label, 12.5f, Palette.NeutralLight,
            new Vector2(0.5f, 0.5f), new Vector2(-4f, 0f), new Vector2(332f, 26f), TextAlignmentOptions.Right);

        _killFeedItems.Add(new KillFeedItem
        {
            Root = itemGo,
            Group = itemGo.GetComponent<CanvasGroup>(),
            ExpireAt = Time.unscaledTime + 4.5f
        });
    }

    private void ShowHitmarker(HitmarkerEvent e)
    {
        if (_hitmarkerGroup == null) return;
        Color col = e.eIsKill ? Palette.DangerCrimson : (e.eIsHeadshot ? Palette.NeonOrange : Palette.NeutralLight);
        foreach (Image tick in _hitmarkerTicks)
        {
            if (tick != null) tick.color = col;
        }

        _currentReticleSpread = Mathf.Min(_currentReticleSpread + 2.5f, 22f);

        if (_hitmarkerRoutine != null) StopCoroutine(_hitmarkerRoutine);
        _hitmarkerRoutine = StartCoroutine(AnimateHitmarkerCoroutine(e.eIsKill));

        ProceduralAudio.Play2D(e.eIsKill ? ProceduralAudio.KillSting : ProceduralAudio.Hitmarker, e.eIsKill ? 0.80f : 0.60f, 0.04f);
    }

    private IEnumerator AnimateHitmarkerCoroutine(bool isKill)
    {
        _hitmarkerGroup.gameObject.SetActive(true);
        float peakScale = isKill ? 1.45f : 1.18f;
        yield return Ease.Tween(0.08f, k =>
        {
            float s = Mathf.Lerp(0.65f, peakScale, k);
            _hitmarkerGroup.localScale = new Vector3(s, s, 1f);
        }, Ease.OutBack);

        yield return Ease.Tween(0.14f, k =>
        {
            float s = Mathf.Lerp(peakScale, 0.9f, k);
            _hitmarkerGroup.localScale = new Vector3(s, s, 1f);
            foreach (Image tick in _hitmarkerTicks)
            {
                if (tick == null) continue;
                Color c = tick.color;
                c.a = 1f - k;
                tick.color = c;
            }
        }, Ease.OutCubic);

        _hitmarkerGroup.gameObject.SetActive(false);
    }

    private static RectTransform CreateStretchFill(string name, RectTransform parent, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        Image img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return rt;
    }

    private static TMP_Text[] CreateRowColumns(RectTransform rowRt, TMP_FontAsset font,
        string c0, string c1, string c2, string c3, string c4, Color col)
    {
        TMP_Text t0 = CreateOverlayText("ColRank", rowRt, font, c0, 13.5f, col, new Vector2(0f, 0.5f), new Vector2(14f, 0f), new Vector2(46f, 28f), TextAlignmentOptions.Left, new Vector2(0f, 0.5f));
        TMP_Text t1 = CreateOverlayText("ColName", rowRt, font, c1, 13.5f, col, new Vector2(0f, 0.5f), new Vector2(68f, 0f), new Vector2(276f, 28f), TextAlignmentOptions.Left, new Vector2(0f, 0.5f));
        TMP_Text t2 = CreateOverlayText("ColKills", rowRt, font, c2, 13.5f, col, new Vector2(0f, 0.5f), new Vector2(356f, 0f), new Vector2(85f, 28f), TextAlignmentOptions.Center, new Vector2(0f, 0.5f));
        TMP_Text t3 = CreateOverlayText("ColDeaths", rowRt, font, c3, 13.5f, col, new Vector2(0f, 0.5f), new Vector2(451f, 0f), new Vector2(85f, 28f), TextAlignmentOptions.Center, new Vector2(0f, 0.5f));
        TMP_Text t4 = CreateOverlayText("ColScore", rowRt, font, c4, 13.5f, col, new Vector2(0f, 0.5f), new Vector2(546f, 0f), new Vector2(96f, 28f), TextAlignmentOptions.Right, new Vector2(0f, 0.5f));
        return new[] { t0, t1, t2, t3, t4 };
    }

    private static RectTransform CreateBox(string name, RectTransform parent, Vector2 anchor, Vector2 pos, Vector2 size, Color color, Vector2? pivotOverride = null)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.pivot = pivotOverride ?? new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        Image img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return rt;
    }

    private static TMP_Text CreateOverlayText(string name, RectTransform parent, TMP_FontAsset font, string content,
        float fontSize, Color color, Vector2 anchor, Vector2 pos, Vector2 size, TextAlignmentOptions align, Vector2? pivotOverride = null)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.pivot = pivotOverride ?? new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;

        TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.text = content;
        tmp.fontSize = fontSize;
        tmp.color = color;
        tmp.alignment = align;
        tmp.richText = true;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.overflowMode = TextOverflowModes.Truncate;
        tmp.raycastTarget = false;
        return tmp;
    }
    #endregion

    #region Callbacks to GameManager events
    protected override void GameTimerChanged(GameTimerChangedEvent e) { RefreshTimerUI(e.eTimer); }
    protected override void PlayerHealthChanged(PlayerHealthChangedEvent e) { RefreshPlayerHealth(e); }
    protected override void PlayerScoreChanged(PlayerScoreChangedEvent e) { RefreshPlayerScore(e); }
    protected override void SessionIDChanged(SessionIDChangedEvent e) { RefreshSessionIDUI(e.eSessionID); }
    protected override void FpsChanged(FpsChangedEvent e) { RefreshFpsUI(e.eFps); }
    protected override void PlayerMagChanged(PlayerMagChangedEvent e) { RefreshMagUI(e); }
    protected override void PlayerGrenadeChanged(PlayerGrenadeChangedEvent e) { RefreshGrenadeUI(e.eGrenades); }
    protected override void PlayerCrouchChanged(PlayerCrouchChangedEvent e) { RefreshCrouchUI(e.eIsCrouching); }
    protected override void Hitmarker(HitmarkerEvent e) { ShowHitmarker(e); }
    protected override void KillFeed(KillFeedEvent e) { PushKillFeedEntry(e); }
    protected override void PlayerKillstreakState(PlayerKillstreakStateEvent e)
    {
        _currentStreakCount = e.eCurrentStreak;
        _availableStreaksMask = e.eAvailableMask;
        RefreshKillstreakStackUI();
    }
    protected override void KillstreakBanner(KillstreakBannerEvent e) { ShowKillstreakBanner(e); }

    protected override void PlayerRespawnCountdown(PlayerRespawnCountdownEvent e)
    {
        if (_respawnBanner == null || _respawnBannerText == null) return;
        if (e.eRemainingSeconds <= 0.01f)
        {
            _respawnBanner.gameObject.SetActive(false);
        }
        else
        {
            _respawnBanner.gameObject.SetActive(true);
            string killerInfo = string.IsNullOrEmpty(e.eKillerName) ? "ÉLIMINÉ" : $"ÉLIMINÉ PAR <color=#FF5E2B>{e.eKillerName}</color>";
            _respawnBannerText.text = $"{killerInfo}\n<size=14><color=#98A5B0>RÉAPPARITION DANS {e.eRemainingSeconds:0.0}s</color></size>";
        }
    }

    protected override void GameOver(GameOverEvent e)
    {
        if (_respawnBanner != null) _respawnBanner.gameObject.SetActive(false);
        if (_scoreboardPanel != null) _scoreboardPanel.gameObject.SetActive(false);

        if (_gameOverWinnerText != null)
        {
            string winner = string.IsNullOrEmpty(e.eWinnerName) ? "FIN DU TEMPS" : $"VICTOIRE : {e.eWinnerName.ToUpperInvariant()}";
            _gameOverWinnerText.text = winner;
        }
        if (_gameOverSummaryText != null)
        {
            _gameOverSummaryText.text = $"{e.eWinnerKills} Éliminations  ·  {e.eWinnerScore} Points";
        }
        if (_rematchButton != null)
        {
            bool isHost = NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;
            _rematchButton.gameObject.SetActive(isHost);
        }
    }

    protected override void GameResume(GameResumeEvent e)
    {
        if (_respawnBanner != null) _respawnBanner.gameObject.SetActive(false);
    }
    #endregion
}
