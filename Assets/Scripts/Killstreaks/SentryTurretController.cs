using System.Collections;
using System.Collections.Generic;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>
/// 5-Kill Streak: Deployable Automated Sentry Gun using SM_Sentry_Tripod.obj + SM_Sentry_Head.obj.
/// Sweeps with a visible neon laser sight, locks onto enemies within 38m on the Server,
/// fires rapid tracer bursts credited to its owner, and can be destroyed by enemy gunfire/explosives.
/// </summary>
public class SentryTurretController : MonoBehaviour
{
    public const int MaxHealth = 180;
    public const float LifetimeSeconds = 30.0f;
    private const float SightRange = 38.0f;
    private const float TurnSpeedDeg = 230.0f;
    private const float FireInterval = 0.135f;
    private const int BulletDamage = 11;

    private static readonly Dictionary<int, SentryTurretController> ActiveTurrets = new Dictionary<int, SentryTurretController>();

    private int _turretId;
    private ulong _ownerNetObjId;
    private string _ownerDisplayName = "Agent";
    private int _currentHp = MaxHealth;
    private float _expireAtTime;

    private Transform _headPivot;
    private Transform _muzzlePoint;
    private Transform _laserOrigin;
    private LineRenderer _laserBeam;
    private Light _muzzleLight;

    // 3D Overhead Plate
    private Canvas _plateCanvas;
    private RectTransform _hpFillRt;

    // Server AI state
    private PlayerNetworkHealth _lockedTarget;
    private float _nextScanTime;
    private float _nextFireTime;
    private float _baseYaw;

    // Materials cleanup
    private Material _armorMat;
    private Material _headMat;
    private Material _accentMat;
    private Material _laserMat;

    public int TurretId => _turretId;
    public ulong OwnerNetObjId => _ownerNetObjId;
    public int CurrentHp => _currentHp;
    public bool IsDestroyed => _currentHp <= 0;

    public static SentryTurretController GetById(int turretId)
    {
        return ActiveTurrets.TryGetValue(turretId, out SentryTurretController t) ? t : null;
    }

    public static IReadOnlyCollection<SentryTurretController> AllActive => ActiveTurrets.Values;

    public static void ClearAllTurrets()
    {
        foreach (KeyValuePair<int, SentryTurretController> kvp in ActiveTurrets)
        {
            if (kvp.Value != null) Destroy(kvp.Value.gameObject);
        }
        ActiveTurrets.Clear();
    }

    public static SentryTurretController Spawn(int turretId, ulong ownerNetObjId, string ownerName, Vector3 groundPos, float initialYaw, bool isFriendlyToLocal)
    {
        if (ActiveTurrets.TryGetValue(turretId, out SentryTurretController existing) && existing != null)
        {
            Destroy(existing.gameObject);
            ActiveTurrets.Remove(turretId);
        }

        GameObject root = new GameObject($"Killstreak_Sentry_{turretId}");
        root.transform.position = groundPos;
        root.transform.rotation = Quaternion.Euler(0f, initialYaw, 0f);

        BoxCollider hitBox = root.AddComponent<BoxCollider>();
        hitBox.center = new Vector3(0f, 0.58f, 0f);
        hitBox.size = new Vector3(0.75f, 1.16f, 0.75f);

        SentryTurretController sentry = root.AddComponent<SentryTurretController>();
        sentry.BuildVisualsAndInit(turretId, ownerNetObjId, ownerName, initialYaw, isFriendlyToLocal);
        ActiveTurrets[turretId] = sentry;
        return sentry;
    }

    private void BuildVisualsAndInit(int turretId, ulong ownerNetObjId, string ownerName, float initialYaw, bool isFriendlyToLocal)
    {
        _turretId = turretId;
        _ownerNetObjId = ownerNetObjId;
        _ownerDisplayName = string.IsNullOrEmpty(ownerName) ? "Agent" : ownerName;
        _currentHp = MaxHealth;
        _expireAtTime = Time.time + LifetimeSeconds;
        _baseYaw = initialYaw;

        Shader std = Shader.Find("Standard") ?? Shader.Find("Universal Render Pipeline/Lit");
        Shader unlit = Shader.Find("Unlit/Color") ?? std;
        Color accentCol = isFriendlyToLocal ? Palette.AccentCyan : Palette.NeonOrange;

        _armorMat = new Material(std) { color = new Color(0.15f, 0.18f, 0.21f, 1f) };
        _headMat = new Material(std) { color = new Color(0.22f, 0.26f, 0.30f, 1f) };
        _accentMat = new Material(unlit) { color = accentCol };
        _laserMat = new Material(Shader.Find("Sprites/Default") ?? unlit);

        // 1. Tripod Base
        GameObject tripodAsset = Resources.Load<GameObject>("Meshes/Killstreaks/SM_Sentry_Tripod");
        if (tripodAsset != null)
        {
            GameObject tripodInst = Instantiate(tripodAsset, transform, false);
            ApplyMatToHierarchy(tripodInst, _armorMat);
        }
        else
        {
            GameObject fallbackPost = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(fallbackPost.GetComponent<Collider>());
            fallbackPost.transform.SetParent(transform, false);
            fallbackPost.transform.localPosition = new Vector3(0f, 0.38f, 0f);
            fallbackPost.transform.localScale = new Vector3(0.24f, 0.38f, 0.24f);
            fallbackPost.GetComponent<Renderer>().sharedMaterial = _armorMat;
        }

        // 2. Rotating Head Pivot
        GameObject pivotGo = new GameObject("HeadPivot");
        pivotGo.transform.SetParent(transform, false);
        pivotGo.transform.localPosition = new Vector3(0f, 0.78f, 0f);
        _headPivot = pivotGo.transform;

        GameObject headAsset = Resources.Load<GameObject>("Meshes/Killstreaks/SM_Sentry_Head");
        if (headAsset != null)
        {
            GameObject headInst = Instantiate(headAsset, _headPivot, false);
            ApplyMatToHierarchy(headInst, _headMat);
        }
        else
        {
            GameObject fallbackHead = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(fallbackHead.GetComponent<Collider>());
            fallbackHead.transform.SetParent(_headPivot, false);
            fallbackHead.transform.localPosition = new Vector3(0f, 0.12f, 0.12f);
            fallbackHead.transform.localScale = new Vector3(0.32f, 0.22f, 0.65f);
            fallbackHead.GetComponent<Renderer>().sharedMaterial = _headMat;
        }

        // Glowing Neon Optics Lens
        GameObject lens = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(lens.GetComponent<Collider>());
        lens.transform.SetParent(_headPivot, false);
        lens.transform.localPosition = new Vector3(0.22f, 0.16f, 0.21f);
        lens.transform.localScale = new Vector3(0.08f, 0.08f, 0.05f);
        lens.GetComponent<Renderer>().sharedMaterial = _accentMat;
        _laserOrigin = lens.transform;

        // Muzzle Point + Point Flash Light
        GameObject muzzleGo = new GameObject("TurretMuzzle");
        muzzleGo.transform.SetParent(_headPivot, false);
        muzzleGo.transform.localPosition = new Vector3(0f, 0.11f, 0.80f);
        _muzzlePoint = muzzleGo.transform;

        _muzzleLight = muzzleGo.AddComponent<Light>();
        _muzzleLight.type = LightType.Point;
        _muzzleLight.color = Palette.NeonOrange;
        _muzzleLight.range = 5.5f;
        _muzzleLight.intensity = 0f;

        // Laser Sight Beam
        GameObject laserGo = new GameObject("LaserSight");
        laserGo.transform.SetParent(_headPivot, false);
        _laserBeam = laserGo.AddComponent<LineRenderer>();
        _laserBeam.positionCount = 2;
        _laserBeam.startWidth = 0.018f;
        _laserBeam.endWidth = 0.006f;
        _laserBeam.material = _laserMat;
        Color beamStart = new Color(accentCol.r, accentCol.g, accentCol.b, 0.82f);
        Color beamEnd = new Color(accentCol.r, accentCol.g, accentCol.b, 0.08f);
        _laserBeam.startColor = beamStart;
        _laserBeam.endColor = beamEnd;
        _laserBeam.shadowCastingMode = ShadowCastingMode.Off;

        BuildWorldTag(accentCol);
        ProceduralAudio.Play3D(ProceduralAudio.TurretBeep, transform.position, 0.75f, 0.03f, 32f);
    }

    private void BuildWorldTag(Color accentCol)
    {
        GameObject canvasGo = new GameObject("TurretCanvas", typeof(RectTransform), typeof(Canvas));
        canvasGo.transform.SetParent(transform, false);
        RectTransform cRt = canvasGo.GetComponent<RectTransform>();
        cRt.localPosition = new Vector3(0f, 1.42f, 0f);
        cRt.sizeDelta = new Vector2(180f, 42f);
        cRt.localScale = new Vector3(0.0042f, 0.0042f, 0.0042f);

        _plateCanvas = canvasGo.GetComponent<Canvas>();
        _plateCanvas.renderMode = RenderMode.WorldSpace;

        GameObject txtGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        txtGo.transform.SetParent(cRt, false);
        RectTransform tRt = txtGo.GetComponent<RectTransform>();
        tRt.anchorMin = new Vector2(0f, 0.4f);
        tRt.anchorMax = Vector2.one;
        tRt.offsetMin = Vector2.zero;
        tRt.offsetMax = Vector2.zero;

        TextMeshProUGUI tmp = txtGo.GetComponent<TextMeshProUGUI>();
        tmp.font = Palette.DisplayFont != null ? Palette.DisplayFont : Palette.BodyFont;
        tmp.fontSize = 15f;
        tmp.text = $"TOURELLE · {_ownerDisplayName.ToUpperInvariant()}";
        tmp.color = accentCol;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.raycastTarget = false;

        GameObject barBg = new GameObject("BarBg", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        barBg.transform.SetParent(cRt, false);
        RectTransform bgRt = barBg.GetComponent<RectTransform>();
        bgRt.anchorMin = new Vector2(0.5f, 0f);
        bgRt.anchorMax = new Vector2(0.5f, 0f);
        bgRt.anchoredPosition = new Vector2(0f, 8f);
        bgRt.sizeDelta = new Vector2(140f, 9f);
        barBg.GetComponent<Image>().color = new Color(0.06f, 0.08f, 0.10f, 0.92f);

        GameObject fillGo = new GameObject("BarFill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        fillGo.transform.SetParent(bgRt, false);
        _hpFillRt = fillGo.GetComponent<RectTransform>();
        _hpFillRt.anchorMin = Vector2.zero;
        _hpFillRt.anchorMax = Vector2.one;
        _hpFillRt.offsetMin = Vector2.zero;
        _hpFillRt.offsetMax = Vector2.zero;
        fillGo.GetComponent<Image>().color = accentCol;
    }

    private static void ApplyMatToHierarchy(GameObject go, Material mat)
    {
        Renderer[] rends = go.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < rends.Length; i++)
        {
            rends[i].sharedMaterial = mat;
        }
    }

    private void OnDestroy()
    {
        if (ActiveTurrets.TryGetValue(_turretId, out SentryTurretController cur) && cur == this)
        {
            ActiveTurrets.Remove(_turretId);
        }
        if (_armorMat != null) Destroy(_armorMat);
        if (_headMat != null) Destroy(_headMat);
        if (_accentMat != null) Destroy(_accentMat);
        if (_laserMat != null) Destroy(_laserMat);
    }

    private void Update()
    {
        bool isServer = NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;

        if (isServer && Time.time >= _expireAtTime)
        {
            if (GameManager.Instance != null)
            {
                GameManager.Instance.DestroySentryTurretServer(_turretId, false);
            }
            else
            {
                Destroy(gameObject);
            }
            return;
        }

        if (isServer)
        {
            UpdateServerTargetingAndFire(Time.deltaTime);
        }
        else if (_lockedTarget == null && _headPivot != null)
        {
            // Smooth idle radar sweep on clients between server shot updates
            float sweepYaw = _baseYaw + Mathf.Sin(Time.time * 1.45f) * 58f;
            Quaternion idleRot = Quaternion.Euler(0f, sweepYaw, 0f);
            _headPivot.rotation = Quaternion.RotateTowards(_headPivot.rotation, idleRot, 95f * Time.deltaTime);
        }

        UpdateLaserAndBillboard();
    }

    private void UpdateServerTargetingAndFire(float dt)
    {
        if (GameManager.Instance != null && GameManager.Instance.IsGameOver) return;

        if (Time.time >= _nextScanTime)
        {
            _nextScanTime = Time.time + 0.14f;
            PlayerNetworkHealth prev = _lockedTarget;
            _lockedTarget = FindBestVisibleTarget();
            if (_lockedTarget != null && _lockedTarget != prev)
            {
                ProceduralAudio.Play3D(ProceduralAudio.TurretBeep, transform.position, 0.70f, 0.04f, 30f);
            }
        }

        if (_lockedTarget != null && !_lockedTarget.IsPlayerDead && _lockedTarget.IsSpawned)
        {
            Vector3 aimPoint = _lockedTarget.transform.position + Vector3.up * 1.12f;
            Vector3 toTarget = aimPoint - _headPivot.position;
            if (toTarget.sqrMagnitude > 0.04f)
            {
                Quaternion desiredRot = Quaternion.LookRotation(toTarget.normalized, Vector3.up);
                _headPivot.rotation = Quaternion.RotateTowards(_headPivot.rotation, desiredRot, TurnSpeedDeg * dt);

                if (Time.time >= _nextFireTime && Quaternion.Angle(_headPivot.rotation, desiredRot) <= 14f)
                {
                    _nextFireTime = Time.time + FireInterval;
                    FireServerRound(aimPoint);
                }
            }
        }
        else
        {
            float sweepYaw = _baseYaw + Mathf.Sin(Time.time * 1.45f) * 58f;
            Quaternion idleRot = Quaternion.Euler(0f, sweepYaw, 0f);
            _headPivot.rotation = Quaternion.RotateTowards(_headPivot.rotation, idleRot, 110f * dt);
        }
    }

    private PlayerNetworkHealth FindBestVisibleTarget()
    {
        PlayerNetworkHealth[] all = FindObjectsByType<PlayerNetworkHealth>();
        Vector3 origin = _headPivot.position + Vector3.up * 0.12f;
        PlayerNetworkHealth best = null;
        float bestDist = SightRange;

        for (int i = 0; i < all.Length; i++)
        {
            PlayerNetworkHealth p = all[i];
            if (p == null || !p.IsSpawned || p.IsPlayerDead) continue;
            if (p.NetworkObjectId == _ownerNetObjId) continue;

            Vector3 chest = p.transform.position + Vector3.up * 1.12f;
            Vector3 dir = chest - origin;
            float d = dir.magnitude;
            if (d > bestDist || d < 0.3f) continue;

            if (HasClearShot(origin, dir / d, d, p.transform.root))
            {
                bestDist = d;
                best = p;
            }
        }
        return best;
    }

    private bool HasClearShot(Vector3 origin, Vector3 dirNorm, float dist, Transform targetRoot)
    {
        RaycastHit[] hits = Physics.RaycastAll(origin, dirNorm, dist, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        for (int i = 0; i < hits.Length; i++)
        {
            Transform h = hits[i].transform;
            if (h == null || h.root == transform.root) continue;
            return h.root == targetRoot;
        }
        return true;
    }

    private void FireServerRound(Vector3 aimPoint)
    {
        Vector3 start = _muzzlePoint != null ? _muzzlePoint.position : (_headPivot.position + _headPivot.forward * 0.6f);
        Vector3 dir = (aimPoint - start).normalized;
        dir = (Quaternion.Euler(Random.Range(-1.1f, 1.1f), Random.Range(-1.1f, 1.1f), 0f) * dir).normalized;

        Vector3 endPt = start + dir * SightRange;
        RaycastHit[] hits = Physics.RaycastAll(start, dir, SightRange, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        for (int i = 0; i < hits.Length; i++)
        {
            RaycastHit hit = hits[i];
            if (hit.transform == null || hit.transform.root == transform.root) continue;
            endPt = hit.point;

            PlayerNetworkHealth victim = hit.collider.GetComponentInParent<PlayerNetworkHealth>();
            if (victim != null && !victim.IsPlayerDead && victim.NetworkObjectId != _ownerNetObjId)
            {
                victim.ApplyDamageServer(BulletDamage, _ownerNetObjId, "TOURELLE", false, hit.point);
            }
            break;
        }

        if (GameManager.Instance != null)
        {
            GameManager.Instance.BroadcastSentryShotServer(_turretId, endPt);
        }
        else
        {
            PlayShotVisualLocal(endPt);
        }
    }

    public void PlayShotVisualLocal(Vector3 targetPoint)
    {
        if (_headPivot != null)
        {
            Vector3 dir = targetPoint - _headPivot.position;
            if (dir.sqrMagnitude > 0.04f)
            {
                _headPivot.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
            }
        }

        Vector3 muzzle = _muzzlePoint != null ? _muzzlePoint.position : transform.position + Vector3.up * 0.9f;
        ProceduralAudio.Play3D(ProceduralAudio.RifleShot, muzzle, 0.62f, 0.08f, 44f);
        StartCoroutine(SpawnTracerRoutine(muzzle, targetPoint));
    }

    public void ApplyHitStateLocal(int newHp)
    {
        _currentHp = Mathf.Clamp(newHp, 0, MaxHealth);
        if (_hpFillRt != null)
        {
            _hpFillRt.anchorMax = new Vector2(_currentHp / (float)MaxHealth, 1f);
        }
    }

    public bool ApplyServerDamage(int damage)
    {
        if (_currentHp <= 0 || damage <= 0) return false;
        _currentHp = Mathf.Max(0, _currentHp - damage);
        ApplyHitStateLocal(_currentHp);
        return _currentHp == 0;
    }

    public void ExplodeAndDestroyLocal(bool playExplosion)
    {
        if (playExplosion)
        {
            Vector3 center = transform.position + Vector3.up * 0.6f;
            ProceduralAudio.Play3D(ProceduralAudio.GrenadeBoom, center, 0.85f, 0.05f, 50f);
            GameObject flash = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(flash.GetComponent<Collider>());
            flash.transform.position = center;
            flash.transform.localScale = Vector3.one * 2.4f;
            Renderer r = flash.GetComponent<Renderer>();
            if (r != null)
            {
                r.material = new Material(Shader.Find("Unlit/Color") ?? Shader.Find("Standard")) { color = Palette.NeonOrange };
            }
            Destroy(flash, 0.16f);
        }
        Destroy(gameObject);
    }

    private IEnumerator SpawnTracerRoutine(Vector3 from, Vector3 to)
    {
        if (_muzzleLight != null) _muzzleLight.intensity = 2.8f;

        GameObject tracerGo = new GameObject("TurretTracer");
        LineRenderer lr = tracerGo.AddComponent<LineRenderer>();
        lr.positionCount = 2;
        lr.SetPosition(0, from);
        lr.SetPosition(1, to);
        lr.startWidth = 0.032f;
        lr.endWidth = 0.010f;
        lr.material = _laserMat;
        lr.startColor = Palette.NeonOrange;
        lr.endColor = Palette.CombatAmber;
        lr.shadowCastingMode = ShadowCastingMode.Off;

        yield return new WaitForSeconds(0.045f);
        if (_muzzleLight != null) _muzzleLight.intensity = 0f;
        Destroy(tracerGo);
    }

    private void UpdateLaserAndBillboard()
    {
        if (_laserBeam != null && _laserOrigin != null)
        {
            Vector3 start = _laserOrigin.position;
            Vector3 fwd = _headPivot.forward;
            Vector3 end = start + fwd * 18f;
            if (Physics.Raycast(start, fwd, out RaycastHit hit, 18f, ~0, QueryTriggerInteraction.Ignore) && hit.transform.root != transform.root)
            {
                end = hit.point;
            }
            _laserBeam.SetPosition(0, start);
            _laserBeam.SetPosition(1, end);
        }

        Camera cam = Camera.main;
        if (cam != null && _plateCanvas != null)
        {
            Vector3 dir = _plateCanvas.transform.position - cam.transform.position;
            if (dir.sqrMagnitude > 0.01f)
            {
                _plateCanvas.transform.rotation = Quaternion.LookRotation(dir);
            }
        }
    }
}
