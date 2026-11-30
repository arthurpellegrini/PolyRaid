using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class PlayerHealthUI : MonoBehaviour
{
    [SerializeField] private RectTransform HeathUI;
    [SerializeField] private PlayerNetworkHealth playerNetworkHealth;

    private Canvas _worldCanvas;
    private Image _barImage;
    private TMP_Text _nameTag;
    private float _displayedRatio = 1f;

    private void Awake()
    {
        _worldCanvas = GetComponentInParent<Canvas>();
        if (HeathUI != null)
        {
            _barImage = HeathUI.GetComponentInChildren<Image>();
        }
        BuildOverheadNameTag();
    }

    private void BuildOverheadNameTag()
    {
        if (_worldCanvas == null || _worldCanvas.transform.Find("OverheadNameTag") != null) return;

        GameObject go = new GameObject("OverheadNameTag", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.transform.SetParent(_worldCanvas.transform, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(0f, 0.24f);
        rt.sizeDelta = new Vector2(280f, 44f);
        rt.localScale = new Vector3(0.01f, 0.01f, 0.01f);

        _nameTag = go.GetComponent<TextMeshProUGUI>();
        if (TMP_Settings.defaultFontAsset != null) _nameTag.font = TMP_Settings.defaultFontAsset;
        _nameTag.fontSize = 26f;
        _nameTag.fontStyle = FontStyles.Bold;
        _nameTag.color = Palette.NeutralLight;
        _nameTag.alignment = TextAlignmentOptions.Center;
        _nameTag.textWrappingMode = TextWrappingModes.NoWrap;
        _nameTag.raycastTarget = false;
    }

    private void LateUpdate()
    {
        if (playerNetworkHealth == null || HeathUI == null) return;

        // Show overhead health + callsign for all remote humans AND all AI bots, never on local FPS camera
        bool shouldShow = playerNetworkHealth.IsSpawned &&
                          !playerNetworkHealth.IsLocalHuman &&
                          !playerNetworkHealth.IsPlayerDead;

        if (_worldCanvas != null && _worldCanvas.enabled != shouldShow)
        {
            _worldCanvas.enabled = shouldShow;
        }
        if (!shouldShow) return;

        float targetRatio = Mathf.Clamp01(playerNetworkHealth.GetHealthPoint() / (float)PlayerNetworkHealth.MaxHealth);
        _displayedRatio = Mathf.Lerp(_displayedRatio, targetRatio, Time.deltaTime * 14f);
        HeathUI.localScale = new Vector3(_displayedRatio, 1f, 1f);

        if (_barImage != null)
        {
            if (targetRatio > 0.6f) _barImage.color = Palette.HealthEmerald;
            else if (targetRatio > 0.3f) _barImage.color = Palette.CombatAmber;
            else _barImage.color = Palette.DangerCrimson;
        }

        if (_nameTag != null)
        {
            _nameTag.text = playerNetworkHealth.DisplayName;
            _nameTag.color = playerNetworkHealth.IsBot.Value ? Palette.CombatAmber : Palette.NeutralLight;
        }

        Camera mainCam = Camera.main;
        if (mainCam != null && _worldCanvas != null)
        {
            Vector3 dir = _worldCanvas.transform.position - mainCam.transform.position;
            if (dir.sqrMagnitude > 0.001f)
            {
                _worldCanvas.transform.rotation = Quaternion.LookRotation(dir);
            }
        }
    }
}
