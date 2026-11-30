using System.Collections;
using System.Collections.Generic;
using SDD.Events;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class HudManager : Manager<HudManager>
{
    [Header("HudManager")]
    [SerializeField] private TMP_Text _timer;
    [SerializeField] private TMP_Text _score;
    [SerializeField] private TMP_Text _health;
    [SerializeField] private TMP_Text _sessionID;
    [SerializeField] private TMP_Text _fps;
    [SerializeField] private TMP_Text _mag;
    [SerializeField] private TMP_Text _munition;
    [SerializeField] private TMP_Text _grenade;
    [SerializeField] private GameObject _weaponGO;
    private Image _weapon;
    [SerializeField] private List<Sprite> _weaponSpriteList;
    [SerializeField] private GameObject _crouching;

    // Runtime tactical overlays
    private RectTransform _hudRoot;
    private Image _damageVignette;
    private float _vignetteAlpha;
    private int _lastHealth = 100;

    private RectTransform _hitmarkerGroup;
    private readonly List<Image> _hitmarkerTicks = new List<Image>();
    private Coroutine _hitmarkerRoutine;

    private RectTransform _killFeedContainer;
    private readonly List<KillFeedItem> _killFeedItems = new List<KillFeedItem>();

    private RectTransform _respawnBanner;
    private TMP_Text _respawnBannerText;

    private TMP_Text _reloadBadgeText;
    private TMP_Text _weaponTitleText;

    private RectTransform _scoreboardPanel;
    private TMP_Text _scoreboardSubtitle;
    private readonly List<ScoreboardRow> _scoreboardRows = new List<ScoreboardRow>();
    private float _scoreboardNextRefresh;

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
        if (_weaponGO != null)
        {
            _weapon = _weaponGO.GetComponent<Image>();
        }
        if (_crouching != null)
        {
            _crouching.SetActive(false);
        }

        BuildRuntimeHudOverlays();
        BuildRuntimeGameOverSummary();
        yield break;
    }

    private void Update()
    {
        // Fade damage vignette smoothly
        if (_damageVignette != null)
        {
            float lowHpFloor = _lastHealth > 0 && _lastHealth <= 30
                ? 0.14f + 0.08f * Mathf.Sin(Time.unscaledTime * 6f)
                : 0f;
            _vignetteAlpha = Mathf.MoveTowards(_vignetteAlpha, lowHpFloor, Time.unscaledDeltaTime * 0.85f);
            Color c = Palette.DangerCrimson;
            c.a = Mathf.Clamp01(_vignetteAlpha);
            _damageVignette.color = c;
        }

        // Expire killfeed entries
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

        // Tab Scoreboard visibility & live refresh
        if (_scoreboardPanel != null)
        {
            bool tabHeld = GameManager.Instance != null &&
                           GameManager.Instance.IsPlaying &&
                           Keyboard.current != null &&
                           Keyboard.current.tabKey.isPressed;

            if (_scoreboardPanel.gameObject.activeSelf != tabHeld)
            {
                _scoreboardPanel.gameObject.SetActive(tabHeld);
                if (tabHeld) PopulateScoreboard();
            }
            else if (tabHeld && Time.unscaledTime >= _scoreboardNextRefresh)
            {
                PopulateScoreboard();
            }
        }
    }

    #region Core Widget Refreshers
    private void RefreshTimerUI(float timer)
    {
        if (_timer == null) return;
        int totalSeconds = Mathf.CeilToInt(Mathf.Max(0f, timer));
        int minutes = totalSeconds / 60;
        int seconds = totalSeconds % 60;
        _timer.text = $"{minutes:00}:{seconds:00}";
        _timer.color = totalSeconds <= 30 ? Palette.DangerCrimson : Palette.NeutralLight;
    }

    private void RefreshPlayerHealth(PlayerHealthChangedEvent e)
    {
        _lastHealth = e.eHealth;
        if (_health != null)
        {
            _health.text = Mathf.Max(0, e.eHealth).ToString();
            if (e.eHealth > 60) _health.color = Palette.HealthEmerald;
            else if (e.eHealth > 30) _health.color = Palette.CombatAmber;
            else _health.color = Palette.DangerCrimson;
        }

        if (e.eTookDamage && _damageVignette != null)
        {
            _vignetteAlpha = Mathf.Max(_vignetteAlpha, 0.36f);
        }
    }

    private void RefreshPlayerScore(PlayerScoreChangedEvent e)
    {
        if (_score == null) return;
        _score.text = $"{e.eKills}/{GameManager.TargetKills} K · {e.eScore}";
    }

    private void RefreshSessionIDUI(string sessionID)
    {
        if (_sessionID == null) return;
        string code = string.IsNullOrEmpty(sessionID) ? "---" : sessionID;
        _sessionID.text = $"#{code}";
    }

    private void RefreshFpsUI(int fps)
    {
        if (_fps == null) return;
        _fps.text = $"FPS:{fps}";
    }

    private void RefreshMagUI(PlayerMagChangedEvent e)
    {
        if (_mag != null)
        {
            _mag.text = e.eMag.ToString();
            _mag.color = e.eMag <= 5 ? Palette.DangerCrimson : Palette.NeutralLight;
        }

        if (_munition != null && e.eReserveAmmo >= 0)
        {
            _munition.text = e.eReserveAmmo.ToString();
        }

        if (_weapon != null && _weaponSpriteList != null)
        {
            int idx = Mathf.Clamp((int)e.eWeaponType, 0, _weaponSpriteList.Count - 1);
            if (idx >= 0 && idx < _weaponSpriteList.Count && _weaponSpriteList[idx] != null)
            {
                _weapon.sprite = _weaponSpriteList[idx];
            }
        }

        if (_weaponTitleText != null && !string.IsNullOrEmpty(e.eWeaponName))
        {
            _weaponTitleText.text = e.eWeaponName;
        }

        if (_reloadBadgeText != null)
        {
            _reloadBadgeText.gameObject.SetActive(e.eIsReloading || e.eMag == 0);
            _reloadBadgeText.text = e.eIsReloading ? "RECHARGEMENT..." : "[R] RECHARGER";
            _reloadBadgeText.color = e.eIsReloading ? Palette.CombatAmber : Palette.DangerCrimson;
        }
    }

    private void RefreshGrenadeUI(int grenades)
    {
        if (_grenade != null)
        {
            _grenade.text = grenades.ToString();
            _grenade.color = grenades > 0 ? Palette.NeutralLight : Palette.MutedText;
        }
    }

    private void RefreshCrouchUI(bool isCrouching)
    {
        if (_crouching != null)
        {
            _crouching.SetActive(isCrouching);
        }
    }
    #endregion

    #region Runtime Overlays Construction
    private void BuildRuntimeHudOverlays()
    {
        if (_timer == null) return;
        Canvas parentCanvas = _timer.GetComponentInParent<Canvas>();
        Transform hudTransform = _timer.transform;
        while (hudTransform.parent != null && hudTransform.parent != parentCanvas.transform)
        {
            hudTransform = hudTransform.parent;
        }

        _hudRoot = hudTransform as RectTransform;
        if (_hudRoot == null || _hudRoot.Find("TacticalOverlays") != null) return;

        TMP_FontAsset font = _timer.font;

        GameObject overlayGo = new GameObject("TacticalOverlays", typeof(RectTransform));
        overlayGo.transform.SetParent(_hudRoot, false);
        RectTransform overlayRt = overlayGo.GetComponent<RectTransform>();
        overlayRt.anchorMin = Vector2.zero;
        overlayRt.anchorMax = Vector2.one;
        overlayRt.offsetMin = Vector2.zero;
        overlayRt.offsetMax = Vector2.zero;

        // 1. Damage Vignette (non-blocking)
        GameObject vigGo = new GameObject("DamageVignette", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        vigGo.transform.SetParent(overlayRt, false);
        RectTransform vigRt = vigGo.GetComponent<RectTransform>();
        vigRt.anchorMin = Vector2.zero;
        vigRt.anchorMax = Vector2.one;
        vigRt.offsetMin = Vector2.zero;
        vigRt.offsetMax = Vector2.zero;
        _damageVignette = vigGo.GetComponent<Image>();
        _damageVignette.color = new Color(Palette.DangerCrimson.r, Palette.DangerCrimson.g, Palette.DangerCrimson.b, 0f);
        _damageVignette.raycastTarget = false;

        // 2. Crisp Tactical Reticle + Hitmarker X
        CreateDotReticle(overlayRt);
        BuildHitmarkerTicks(overlayRt);

        // 3. Reload / Empty Mag center prompt
        _reloadBadgeText = CreateOverlayText("ReloadPrompt", overlayRt, font, "", 16f, Palette.CombatAmber,
            new Vector2(0.5f, 0.5f), new Vector2(0f, -48f), new Vector2(260f, 30f), TextAlignmentOptions.Center);
        _reloadBadgeText.gameObject.SetActive(false);

        // 4. Weapon Title + Controls Strip (bottom center)
        _weaponTitleText = CreateOverlayText("WeaponActiveLabel", overlayRt, font, "M4 CARBINE [AUTO]", 14f, Palette.AccentCyan,
            new Vector2(0.5f, 0f), new Vector2(0f, 36f), new Vector2(360f, 24f), TextAlignmentOptions.Center);

        CreateOverlayText("ControlsStrip", overlayRt, font,
            "[ZQSD / Flèches] Bouger   [1/2/Molette] Arme   [Clic Droit] Viser   [R] Recharger   [G] Grenade   [C/Ctrl] Accroupi   [Tab] Scores",
            12f, Palette.MutedText, new Vector2(0.5f, 0f), new Vector2(0f, 14f), new Vector2(880f, 22f), TextAlignmentOptions.Center);

        // 5. Top-Right Killfeed stack
        GameObject kfGo = new GameObject("KillFeedContainer", typeof(RectTransform), typeof(VerticalLayoutGroup));
        kfGo.transform.SetParent(overlayRt, false);
        _killFeedContainer = kfGo.GetComponent<RectTransform>();
        _killFeedContainer.anchorMin = new Vector2(1f, 1f);
        _killFeedContainer.anchorMax = new Vector2(1f, 1f);
        _killFeedContainer.pivot = new Vector2(1f, 1f);
        _killFeedContainer.anchoredPosition = new Vector2(-20f, -72f);
        _killFeedContainer.sizeDelta = new Vector2(360f, 180f);
        VerticalLayoutGroup vlg = kfGo.GetComponent<VerticalLayoutGroup>();
        vlg.spacing = 6f;
        vlg.childAlignment = TextAnchor.UpperRight;
        vlg.childControlWidth = true;
        vlg.childControlHeight = false;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        // 6. Respawn Countdown Banner
        _respawnBanner = CreateBox("RespawnBanner", overlayRt, new Vector2(0.5f, 0.5f), new Vector2(0f, 80f), new Vector2(460f, 74f), Palette.SlateDark);
        CreateBox("TopBar", _respawnBanner, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(460f, 3f), Palette.DangerCrimson);
        _respawnBannerText = CreateOverlayText("RespawnText", _respawnBanner, font, "", 18f, Palette.NeutralLight,
            new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(430f, 60f), TextAlignmentOptions.Center);
        _respawnBanner.gameObject.SetActive(false);

        // 7. Live Deathmatch Scoreboard (Tab)
        BuildScoreboardOverlay(overlayRt, font);
    }

    private void CreateDotReticle(RectTransform parent)
    {
        CreateBox("CenterDot", parent, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(4f, 4f), Palette.AccentCyan);
        CreateBox("TickL", parent, new Vector2(0.5f, 0.5f), new Vector2(-10f, 0f), new Vector2(6f, 2f), new Color(1f, 1f, 1f, 0.75f));
        CreateBox("TickR", parent, new Vector2(0.5f, 0.5f), new Vector2(10f, 0f), new Vector2(6f, 2f), new Color(1f, 1f, 1f, 0.75f));
        CreateBox("TickU", parent, new Vector2(0.5f, 0.5f), new Vector2(0f, 10f), new Vector2(2f, 6f), new Color(1f, 1f, 1f, 0.75f));
        CreateBox("TickD", parent, new Vector2(0.5f, 0.5f), new Vector2(0f, -10f), new Vector2(2f, 6f), new Color(1f, 1f, 1f, 0.75f));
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

    private void BuildScoreboardOverlay(RectTransform parent, TMP_FontAsset font)
    {
        _scoreboardPanel = CreateBox("ScoreboardPanel", parent, new Vector2(0.5f, 0.5f), new Vector2(0f, 20f), new Vector2(680f, 410f), Palette.SlateDark);
        CreateBox("AccentHeader", _scoreboardPanel, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(680f, 4f), Palette.AccentCyan);

        CreateOverlayText("Title", _scoreboardPanel, font, "CLASSEMENT DEATHMATCH", 22f, Palette.NeutralLight,
            new Vector2(0f, 1f), new Vector2(24f, -18f), new Vector2(380f, 30f), TextAlignmentOptions.Left, new Vector2(0f, 1f));

        _scoreboardSubtitle = CreateOverlayText("Subtitle", _scoreboardPanel, font, $"OBJECTIF : {GameManager.TargetKills} KILLS", 14f, Palette.CombatAmber,
            new Vector2(1f, 1f), new Vector2(-24f, -22f), new Vector2(260f, 26f), TextAlignmentOptions.Right, new Vector2(1f, 1f));

        // Column headers
        RectTransform headerRow = CreateBox("HeaderRow", _scoreboardPanel, new Vector2(0.5f, 1f), new Vector2(0f, -64f), new Vector2(636f, 30f), Palette.SurfacePanel, new Vector2(0.5f, 1f));
        CreateRowColumns(headerRow, font, "#", "JOUEUR", "KILLS", "MORTS", "SCORE", Palette.MutedText);

        _scoreboardRows.Clear();
        for (int i = 0; i < 8; i++)
        {
            RectTransform rowRt = CreateBox($"PlayerRow_{i}", _scoreboardPanel, new Vector2(0.5f, 1f),
                new Vector2(0f, -100f - i * 36f), new Vector2(636f, 32f), Palette.SurfacePanel, new Vector2(0.5f, 1f));

            ScoreboardRow row = new ScoreboardRow
            {
                Root = rowRt.gameObject,
                Bg = rowRt.GetComponent<Image>()
            };
            TMP_Text[] cols = CreateRowColumns(rowRt, font, "-", "-", "0", "0", "0", Palette.NeutralLight);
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

        // Locate GameOver panel by looking for sibling panel containing "Over" or "End"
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

        TMP_FontAsset font = _timer.font;
        RectTransform card = CreateBox("MatchSummaryCard", gameOverTr as RectTransform,
            new Vector2(0.5f, 0f), new Vector2(0f, 28f), new Vector2(620f, 136f), Palette.SlateDark, new Vector2(0.5f, 0f));
        card.GetComponent<Image>().raycastTarget = true;

        CreateBox("TopAccent", card, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(620f, 3f), Palette.CombatAmber, new Vector2(0.5f, 1f));

        _gameOverWinnerText = CreateOverlayText("WinnerTitle", card, font, "FIN DE MANCHE", 22f, Palette.CombatAmber,
            new Vector2(0.5f, 1f), new Vector2(0f, -14f), new Vector2(580f, 32f), TextAlignmentOptions.Center, new Vector2(0.5f, 1f));

        _gameOverSummaryText = CreateOverlayText("SummaryStats", card, font, "", 15f, Palette.NeutralLight,
            new Vector2(0.5f, 1f), new Vector2(0f, -48f), new Vector2(580f, 28f), TextAlignmentOptions.Center, new Vector2(0.5f, 1f));

        // Host Rematch button
        GameObject btnGo = new GameObject("RematchButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        btnGo.transform.SetParent(card, false);
        RectTransform btnRt = btnGo.GetComponent<RectTransform>();
        btnRt.anchorMin = new Vector2(0.5f, 0f);
        btnRt.anchorMax = new Vector2(0.5f, 0f);
        btnRt.pivot = new Vector2(0.5f, 0f);
        btnRt.anchoredPosition = new Vector2(0f, 14f);
        btnRt.sizeDelta = new Vector2(240f, 38f);
        btnGo.GetComponent<Image>().color = Palette.AccentCyan;

        _rematchButton = btnGo.GetComponent<Button>();
        _rematchButton.onClick.AddListener(() =>
        {
            if (GameManager.Instance != null) GameManager.Instance.RequestRematch();
        });

        CreateOverlayText("BtnText", btnRt, font, "REJOUER LA MANCHE", 15f, Palette.SlateDark,
            new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(220f, 34f), TextAlignmentOptions.Center);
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

        ulong localId = NetworkManager.Singleton != null ? NetworkManager.Singleton.LocalClientId : ulong.MaxValue;

        for (int i = 0; i < _scoreboardRows.Count; i++)
        {
            ScoreboardRow row = _scoreboardRows[i];
            if (i < players.Length && players[i] != null)
            {
                PlayerNetworkHealth p = players[i];
                bool isLocal = p.OwnerClientId == localId;
                row.Root.SetActive(true);
                row.Bg.color = isLocal
                    ? new Color(Palette.AccentCyan.r, Palette.AccentCyan.g, Palette.AccentCyan.b, 0.22f)
                    : Palette.SurfacePanel;

                Color textCol = isLocal ? Palette.AccentCyan : Palette.NeutralLight;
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
        if (_killFeedContainer == null || _timer == null) return;

        while (_killFeedItems.Count >= 4)
        {
            if (_killFeedItems[0].Root != null) Destroy(_killFeedItems[0].Root);
            _killFeedItems.RemoveAt(0);
        }

        GameObject itemGo = new GameObject("KillFeedEntry", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(CanvasGroup));
        itemGo.transform.SetParent(_killFeedContainer, false);
        RectTransform rt = itemGo.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(350f, 30f);

        Image bg = itemGo.GetComponent<Image>();
        bg.color = Palette.SlateDark;
        bg.raycastTarget = false;

        string hsTag = e.eIsHeadshot ? " <color=#FFB020>[HEADSHOT]</color>" : "";
        string label = $"<color=#2CE5FF>{e.eKiller}</color>  <color=#9EACBE>[{e.eWeapon}]</color>{hsTag}  <color=#EB3B5A>{e.eVictim}</color>";

        CreateOverlayText("FeedText", rt, _timer.font, label, 13f, Palette.NeutralLight,
            new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(330f, 26f), TextAlignmentOptions.Right);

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
        Color col = e.eIsKill ? Palette.DangerCrimson : (e.eIsHeadshot ? Palette.CombatAmber : Palette.NeutralLight);
        foreach (Image tick in _hitmarkerTicks)
        {
            if (tick != null) tick.color = col;
        }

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

    private static TMP_Text[] CreateRowColumns(RectTransform rowRt, TMP_FontAsset font,
        string c0, string c1, string c2, string c3, string c4, Color col)
    {
        TMP_Text t0 = CreateOverlayText("ColRank", rowRt, font, c0, 14f, col, new Vector2(0f, 0.5f), new Vector2(14f, 0f), new Vector2(46f, 28f), TextAlignmentOptions.Left, new Vector2(0f, 0.5f));
        TMP_Text t1 = CreateOverlayText("ColName", rowRt, font, c1, 14f, col, new Vector2(0f, 0.5f), new Vector2(68f, 0f), new Vector2(260f, 28f), TextAlignmentOptions.Left, new Vector2(0f, 0.5f));
        TMP_Text t2 = CreateOverlayText("ColKills", rowRt, font, c2, 14f, col, new Vector2(0f, 0.5f), new Vector2(340f, 0f), new Vector2(85f, 28f), TextAlignmentOptions.Center, new Vector2(0f, 0.5f));
        TMP_Text t3 = CreateOverlayText("ColDeaths", rowRt, font, c3, 14f, col, new Vector2(0f, 0.5f), new Vector2(435f, 0f), new Vector2(85f, 28f), TextAlignmentOptions.Center, new Vector2(0f, 0.5f));
        TMP_Text t4 = CreateOverlayText("ColScore", rowRt, font, c4, 14f, col, new Vector2(0f, 0.5f), new Vector2(530f, 0f), new Vector2(94f, 28f), TextAlignmentOptions.Right, new Vector2(0f, 0.5f));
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
        tmp.fontStyle = FontStyles.Bold;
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
            string killerInfo = string.IsNullOrEmpty(e.eKillerName) ? "ÉLIMINÉ" : $"ÉLIMINÉ PAR <color=#EB3B5A>{e.eKillerName}</color>";
            _respawnBannerText.text = $"{killerInfo}\n<size=14><color=#9EACBE>RÉAPPARITION DANS {e.eRemainingSeconds:0.0}s</color></size>";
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
