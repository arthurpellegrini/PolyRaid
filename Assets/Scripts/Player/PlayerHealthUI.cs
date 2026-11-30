using Player;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Clean PolyRaid Sunset-Neon 3D world-space player/bot overhead tag & health plate:
/// features role badge, callsign, smooth dual-layer health bar (with white damage-impact trail),
/// crouch-aware height tracking, distance scale clamping, and wall-occlusion fade.
/// </summary>
public class PlayerHealthUI : MonoBehaviour
{
    [SerializeField] private RectTransform HeathUI;
    [SerializeField] private PlayerNetworkHealth playerNetworkHealth;

    private Canvas _worldCanvas;
    private RectTransform _canvasRt;
    private PlayerController _ownerController;
    private CanvasGroup _plateGroup;

    private TMP_Text _callsignText;
    private RectTransform _hpFillRt;
    private Image _hpFillImg;
    private RectTransform _damageTrailRt;

    private int _lastObservedHp = PlayerNetworkHealth.MaxHealth;
    private float _displayedHpRatio = 1f;
    private float _trailHpRatio = 1f;
    private float _trailHoldTimer;
    private float _revealedUntilTime;
    private float _nextOcclusionCheckTime;
    private bool _hasLineOfSight = true;
    private float _currentAlpha = 1f;
    private float _currentLocalY = 2.12f;

    private void Awake()
    {
        _worldCanvas = GetComponentInParent<Canvas>();
        if (_worldCanvas != null)
        {
            _canvasRt = _worldCanvas.GetComponent<RectTransform>();
        }
        if (playerNetworkHealth != null)
        {
            _ownerController = playerNetworkHealth.GetComponent<PlayerController>();
        }
        BuildModernWorldPlate();
    }

    private void BuildModernWorldPlate()
    {
        if (_worldCanvas == null || _canvasRt == null) return;
        if (_worldCanvas.transform.Find("ModernOverheadPlate") != null) return;

        // Hide legacy oversized slider child while preserving serialized HeathUI reference
        if (HeathUI != null)
        {
            HeathUI.gameObject.SetActive(false);
        }

        _canvasRt.sizeDelta = new Vector2(220f, 62f);
        _canvasRt.localPosition = new Vector3(0f, 2.12f, 0f);
        _canvasRt.localScale = new Vector3(0.0046f, 0.0046f, 0.0046f);

        GameObject plateGo = new GameObject("ModernOverheadPlate", typeof(RectTransform), typeof(CanvasGroup));
        plateGo.transform.SetParent(_worldCanvas.transform, false);
        RectTransform plateRt = plateGo.GetComponent<RectTransform>();
        plateRt.anchorMin = Vector2.zero;
        plateRt.anchorMax = Vector2.one;
        plateRt.offsetMin = Vector2.zero;
        plateRt.offsetMax = Vector2.zero;
        _plateGroup = plateGo.GetComponent<CanvasGroup>();

        // Callsign capsule backdrop
        RectTransform nameBg = CreateRect("CallsignBg", plateRt,
            new Vector2(0.5f, 1f), new Vector2(0f, -2f), new Vector2(204f, 28f),
            new Color(0.06f, 0.085f, 0.105f, 0.86f), new Vector2(0.5f, 1f));

        GameObject txtGo = new GameObject("CallsignText", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        txtGo.transform.SetParent(nameBg, false);
        RectTransform txtRt = txtGo.GetComponent<RectTransform>();
        txtRt.anchorMin = Vector2.zero;
        txtRt.anchorMax = Vector2.one;
        txtRt.offsetMin = new Vector2(6f, 1f);
        txtRt.offsetMax = new Vector2(-6f, -1f);

        _callsignText = txtGo.GetComponent<TextMeshProUGUI>();
        _callsignText.font = Palette.DisplayFont != null ? Palette.DisplayFont : Palette.BodyFont;
        _callsignText.fontSize = 18.5f;
        _callsignText.color = Palette.NeutralLight;
        _callsignText.alignment = TextAlignmentOptions.Center;
        _callsignText.richText = true;
        _callsignText.textWrappingMode = TextWrappingModes.NoWrap;
        _callsignText.overflowMode = TextOverflowModes.Truncate;
        _callsignText.raycastTarget = false;

        // Framed Health Bar Container
        RectTransform barFrame = CreateRect("HealthBarFrame", plateRt,
            new Vector2(0.5f, 0f), new Vector2(0f, 8f), new Vector2(186f, 18f),
            new Color(0.05f, 0.07f, 0.09f, 0.94f), new Vector2(0.5f, 0f));

        // Top Neon Rim Accent
        CreateRect("TopNeonRim", barFrame,
            new Vector2(0.5f, 1f), Vector2.zero, new Vector2(186f, 2f),
            Palette.NeonOrange, new Vector2(0.5f, 1f));

        RectTransform innerTrack = CreateRect("InnerTrack", barFrame,
            new Vector2(0.5f, 0.5f), new Vector2(0f, -0.5f), new Vector2(178f, 11f),
            new Color(0.11f, 0.14f, 0.17f, 0.95f));

        _damageTrailRt = CreateStretchBar("DamageTrailFill", innerTrack, new Color(1f, 0.94f, 0.88f, 0.92f));
        _hpFillRt = CreateStretchBar("MainHpFill", innerTrack, Palette.DangerCrimson);
        _hpFillImg = _hpFillRt.GetComponent<Image>();
    }

    private void LateUpdate()
    {
        if (playerNetworkHealth == null || _worldCanvas == null || _canvasRt == null) return;

        bool shouldShow = playerNetworkHealth.IsSpawned &&
                          !playerNetworkHealth.IsLocalHuman &&
                          !playerNetworkHealth.IsPlayerDead;

        if (!shouldShow)
        {
            if (_worldCanvas.enabled) _worldCanvas.enabled = false;
            _lastObservedHp = PlayerNetworkHealth.MaxHealth;
            _displayedHpRatio = 1f;
            _trailHpRatio = 1f;
            return;
        }

        Camera mainCam = Camera.main;
        if (mainCam == null) return;

        float dt = Time.deltaTime;
        int hp = Mathf.Clamp(playerNetworkHealth.GetHealthPoint(), 0, PlayerNetworkHealth.MaxHealth);
        if (hp < _lastObservedHp)
        {
            _revealedUntilTime = Time.time + 2.6f;
            _trailHoldTimer = 0.20f;
        }
        _lastObservedHp = hp;

        // Smooth crouch-aware vertical offset
        bool crouched = _ownerController != null && _ownerController.IsCrouching;
        float desiredY = crouched ? 1.50f : 2.12f;
        _currentLocalY = Mathf.Lerp(_currentLocalY, desiredY, dt * 14f);
        _canvasRt.localPosition = new Vector3(0f, _currentLocalY, 0f);

        // Distance & Line-of-Sight occlusion check (throttled to 10Hz per unit)
        Vector3 toPlate = _canvasRt.position - mainCam.transform.position;
        float dist = toPlate.magnitude;

        if (Time.time >= _nextOcclusionCheckTime)
        {
            _nextOcclusionCheckTime = Time.time + 0.10f;
            _hasLineOfSight = CheckVisibilityFromCamera(mainCam.transform.position, playerNetworkHealth.transform);
        }

        bool visibleNow = (_hasLineOfSight && dist <= 68f) || dist <= 8.5f || Time.time < _revealedUntilTime;
        float targetAlpha = visibleNow ? 1f : 0f;
        _currentAlpha = Mathf.MoveTowards(_currentAlpha, targetAlpha, dt * 7.5f);

        if (_currentAlpha <= 0.01f)
        {
            if (_worldCanvas.enabled) _worldCanvas.enabled = false;
            return;
        }

        if (!_worldCanvas.enabled) _worldCanvas.enabled = true;
        if (_plateGroup != null) _plateGroup.alpha = _currentAlpha;

        // Distance-normalized scale so overhead plates stay crisp at mid/far range without dominating CQB
        float scaleFactor = Mathf.Clamp(0.82f + dist * 0.032f, 0.85f, 2.05f) * 0.0046f;
        _canvasRt.localScale = new Vector3(scaleFactor, scaleFactor, scaleFactor);

        if (toPlate.sqrMagnitude > 0.001f)
        {
            _canvasRt.rotation = Quaternion.LookRotation(toPlate);
        }

        // Update Health & Damage Trail Bars
        float targetRatio = hp / (float)PlayerNetworkHealth.MaxHealth;
        _displayedHpRatio = Mathf.Lerp(_displayedHpRatio, targetRatio, dt * 18f);
        if (_hpFillRt != null) _hpFillRt.anchorMax = new Vector2(_displayedHpRatio, 1f);

        if (_trailHpRatio > targetRatio)
        {
            if (_trailHoldTimer > 0f) _trailHoldTimer -= dt;
            else _trailHpRatio = Mathf.MoveTowards(_trailHpRatio, targetRatio, dt * 0.95f);
        }
        else
        {
            _trailHpRatio = targetRatio;
        }
        if (_damageTrailRt != null) _damageTrailRt.anchorMax = new Vector2(_trailHpRatio, 1f);

        if (_hpFillImg != null)
        {
            if (targetRatio > 0.55f) _hpFillImg.color = Palette.NeonOrange;
            else if (targetRatio > 0.28f) _hpFillImg.color = Palette.CombatAmber;
            else _hpFillImg.color = Palette.DangerCrimson;
        }

        // Update Stylized Callsign
        if (_callsignText != null)
        {
            string raw = playerNetworkHealth.DisplayName;
            if (playerNetworkHealth.IsBot.Value)
            {
                string cleanName = raw.StartsWith("[BOT]") ? raw.Substring(5).Trim() : raw;
                _callsignText.text = $"<color=#FF5E2B>BOT</color>  {cleanName.ToUpperInvariant()}";
            }
            else
            {
                _callsignText.text = $"<color=#3CCBE0>JOUEUR</color>  {raw.ToUpperInvariant()}";
            }
        }
    }

    private static bool CheckVisibilityFromCamera(Vector3 camPos, Transform targetRoot)
    {
        Vector3 headPoint = targetRoot.position + Vector3.up * 1.48f;
        Vector3 dir = headPoint - camPos;
        float dist = dir.magnitude;
        if (dist <= 0.25f) return true;

        RaycastHit[] hits = Physics.RaycastAll(camPos, dir / dist, dist, ~0, QueryTriggerInteraction.Ignore);
        Transform root = targetRoot.root;
        float closestBlocker = float.MaxValue;
        float targetHitDist = dist;

        for (int i = 0; i < hits.Length; i++)
        {
            Transform h = hits[i].transform;
            if (h == null) continue;
            if (h.root == root)
            {
                if (hits[i].distance < targetHitDist) targetHitDist = hits[i].distance;
            }
            else if (PlayerController.LocalInstance == null || h.root != PlayerController.LocalInstance.transform.root)
            {
                if (hits[i].distance < closestBlocker) closestBlocker = hits[i].distance;
            }
        }

        return closestBlocker >= targetHitDist - 0.15f;
    }

    private static RectTransform CreateRect(string name, RectTransform parent, Vector2 anchor, Vector2 pos, Vector2 size, Color col, Vector2? pivot = null)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.pivot = pivot ?? new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        Image img = go.GetComponent<Image>();
        img.color = col;
        img.raycastTarget = false;
        return rt;
    }

    private static RectTransform CreateStretchBar(string name, RectTransform parent, Color col)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        Image img = go.GetComponent<Image>();
        img.color = col;
        img.raycastTarget = false;
        return rt;
    }
}
