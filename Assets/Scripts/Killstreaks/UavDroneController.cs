using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 3-Kill Streak: Tactical Stealth UAV Recon Drone.
/// Circles overhead at 27m altitude for 20s using the custom SM_UAV_Drone.obj mesh,
/// emitting periodic sonar radar sweeps and revealing live enemy diamond markers on the owner's HUD.
/// </summary>
public class UavDroneController : MonoBehaviour
{
    public const float DurationSeconds = 20.0f;
    private const float OrbitAltitude = 27.0f;
    private const float OrbitRadius = 26.0f;
    private const float OrbitAngularSpeedDeg = 28.0f;

    private static readonly List<UavDroneController> ActiveDrones = new List<UavDroneController>();

    private ulong _ownerNetObjId;
    private Vector3 _orbitCenter;
    private float _orbitAngleDeg;
    private float _expireAtTime;
    private float _nextPingTime;
    private Renderer _strobeRenderer;
    private Material _gunmetalMat;
    private Material _neonMat;

    public ulong OwnerNetObjId => _ownerNetObjId;
    public float RemainingSeconds => Mathf.Max(0f, _expireAtTime - Time.time);

    public static bool IsActiveForOwner(ulong ownerNetObjId, out float maxRemainingSeconds)
    {
        maxRemainingSeconds = 0f;
        if (ownerNetObjId == ulong.MaxValue) return false;

        bool found = false;
        for (int i = ActiveDrones.Count - 1; i >= 0; i--)
        {
            UavDroneController d = ActiveDrones[i];
            if (d == null)
            {
                ActiveDrones.RemoveAt(i);
                continue;
            }
            if (d._ownerNetObjId == ownerNetObjId && d.RemainingSeconds > 0.05f)
            {
                found = true;
                if (d.RemainingSeconds > maxRemainingSeconds) maxRemainingSeconds = d.RemainingSeconds;
            }
        }
        return found;
    }

    public static void ClearAllDrones()
    {
        for (int i = ActiveDrones.Count - 1; i >= 0; i--)
        {
            if (ActiveDrones[i] != null) Destroy(ActiveDrones[i].gameObject);
        }
        ActiveDrones.Clear();
    }

    public static UavDroneController Spawn(ulong ownerNetObjId, Vector3 centerPos, bool isFriendlyToLocal)
    {
        GameObject root = new GameObject($"Killstreak_UAV_{ownerNetObjId}");
        UavDroneController ctrl = root.AddComponent<UavDroneController>();
        ctrl.Initialize(ownerNetObjId, centerPos, isFriendlyToLocal);
        return ctrl;
    }

    private void Initialize(ulong ownerNetObjId, Vector3 centerPos, bool isFriendlyToLocal)
    {
        _ownerNetObjId = ownerNetObjId;
        _orbitCenter = new Vector3(centerPos.x, centerPos.y + OrbitAltitude, centerPos.z);
        _orbitAngleDeg = Random.Range(0f, 360f);
        _expireAtTime = Time.time + DurationSeconds;
        _nextPingTime = Time.time + 0.15f;

        Shader std = Shader.Find("Standard") ?? Shader.Find("Universal Render Pipeline/Lit");
        Shader unlit = Shader.Find("Unlit/Color") ?? std;
        Color accent = isFriendlyToLocal ? Palette.AccentCyan : Palette.NeonOrange;

        _gunmetalMat = new Material(std) { color = new Color(0.14f, 0.17f, 0.21f, 1f) };
        _neonMat = new Material(unlit) { color = accent };

        GameObject modelRoot = new GameObject("UAV_Visual");
        modelRoot.transform.SetParent(transform, false);
        modelRoot.transform.localScale = Vector3.one * 1.45f;

        GameObject uavAsset = Resources.Load<GameObject>("Meshes/Killstreaks/SM_UAV_Drone");
        if (uavAsset != null)
        {
            GameObject meshInst = Instantiate(uavAsset, modelRoot.transform, false);
            Renderer[] rends = meshInst.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++)
            {
                rends[i].sharedMaterial = _gunmetalMat;
                rends[i].shadowCastingMode = ShadowCastingMode.Off;
            }
        }
        else
        {
            // Fallback delta wing if .obj hasn't imported yet
            GameObject wing = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(wing.GetComponent<Collider>());
            wing.transform.SetParent(modelRoot.transform, false);
            wing.transform.localScale = new Vector3(2.8f, 0.12f, 1.2f);
            wing.GetComponent<Renderer>().sharedMaterial = _gunmetalMat;
        }

        // Glowing Neon Belly Beacon + Thruster Core
        GameObject strobe = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(strobe.GetComponent<Collider>());
        strobe.transform.SetParent(modelRoot.transform, false);
        strobe.transform.localPosition = new Vector3(0f, -0.16f, 0.25f);
        strobe.transform.localScale = new Vector3(0.32f, 0.18f, 0.32f);
        _strobeRenderer = strobe.GetComponent<Renderer>();
        _strobeRenderer.sharedMaterial = _neonMat;

        GameObject thruster = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(thruster.GetComponent<Collider>());
        thruster.transform.SetParent(modelRoot.transform, false);
        thruster.transform.localPosition = new Vector3(0f, 0.05f, -0.78f);
        thruster.transform.localScale = new Vector3(0.26f, 0.22f, 0.45f);
        thruster.GetComponent<Renderer>().sharedMaterial = _neonMat;

        ActiveDrones.Add(this);
        UpdateOrbitPosition(0f);
    }

    private void OnDestroy()
    {
        ActiveDrones.Remove(this);
        if (_gunmetalMat != null) Destroy(_gunmetalMat);
        if (_neonMat != null) Destroy(_neonMat);
    }

    private void Update()
    {
        if (Time.time >= _expireAtTime)
        {
            Destroy(gameObject);
            return;
        }

        UpdateOrbitPosition(Time.deltaTime);

        if (_strobeRenderer != null)
        {
            _strobeRenderer.enabled = Mathf.Sin(Time.time * 12f) > -0.2f;
        }

        if (Time.time >= _nextPingTime)
        {
            _nextPingTime = Time.time + 2.2f;
            PlayerNetworkHealth ownerHp = PlayerNetworkHealth.ResolveParticipantByNetObjId(_ownerNetObjId);
            if (ownerHp != null && ownerHp.IsLocalHuman)
            {
                ProceduralAudio.Play2D(ProceduralAudio.RadarPing, 0.42f, 0.02f);
            }
            else
            {
                ProceduralAudio.Play3D(ProceduralAudio.RadarPing, transform.position, 0.50f, 0.04f, 55f);
            }
        }
    }

    private void UpdateOrbitPosition(float dt)
    {
        _orbitAngleDeg = (_orbitAngleDeg + OrbitAngularSpeedDeg * dt) % 360f;
        float rad = _orbitAngleDeg * Mathf.Deg2Rad;

        Vector3 offset = new Vector3(Mathf.Cos(rad) * OrbitRadius, 0f, Mathf.Sin(rad) * OrbitRadius);
        Vector3 tangent = new Vector3(-Mathf.Sin(rad), 0f, Mathf.Cos(rad)).normalized;

        transform.position = _orbitCenter + offset;
        if (tangent.sqrMagnitude > 0.01f)
        {
            // Bank 20 degrees inward toward center while flying along tangent
            Quaternion forwardRot = Quaternion.LookRotation(tangent, Vector3.up);
            transform.rotation = forwardRot * Quaternion.Euler(0f, 0f, -20f);
        }
    }
}
