using System.Collections;
using System.Collections.Generic;
using Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 7-Kill Streak: Supersonic Stealth Jet Air Strike using SM_Strike_Jet.obj.
/// Projects a pulsing neon warning zone on the ground, roars overhead at Mach speed,
/// and rains 4 guided neon cruise missiles with shockwave spheres, camera shake, and server-authoritative blast damage.
/// </summary>
public class AirStrikeSequence : MonoBehaviour
{
    private const float WarningLeadSeconds = 1.25f;
    private const float BlastRadius = 9.0f;
    private const int MaxBlastDamage = 135;

    private ulong _ownerNetObjId;
    private Vector3 _targetCenter;
    private Vector3 _approachDir;
    private bool _serverAuthoritative;

    private Material _jetHullMat;
    private Material _neonBurnerMat;
    private Material _ringMat;

    public static AirStrikeSequence Launch(ulong ownerNetObjId, Vector3 targetCenter, Vector3 approachDir, bool serverAuthoritative)
    {
        GameObject go = new GameObject($"Killstreak_AirStrike_{ownerNetObjId}");
        AirStrikeSequence seq = go.AddComponent<AirStrikeSequence>();
        seq._ownerNetObjId = ownerNetObjId;
        seq._targetCenter = targetCenter;
        Vector3 flatDir = new Vector3(approachDir.x, 0f, approachDir.z);
        seq._approachDir = flatDir.sqrMagnitude > 0.01f ? flatDir.normalized : Vector3.forward;
        seq._serverAuthoritative = serverAuthoritative;
        seq.StartCoroutine(seq.ExecuteSequenceCoroutine());
        return seq;
    }

    private void OnDestroy()
    {
        if (_jetHullMat != null) Destroy(_jetHullMat);
        if (_neonBurnerMat != null) Destroy(_neonBurnerMat);
        if (_ringMat != null) Destroy(_ringMat);
    }

    private IEnumerator ExecuteSequenceCoroutine()
    {
        Shader std = Shader.Find("Standard") ?? Shader.Find("Universal Render Pipeline/Lit");
        Shader unlit = Shader.Find("Unlit/Color") ?? std;

        _jetHullMat = new Material(std) { color = new Color(0.11f, 0.14f, 0.17f, 1f) };
        _neonBurnerMat = new Material(unlit) { color = Palette.NeonOrange };
        _ringMat = new Material(Shader.Find("Sprites/Default") ?? unlit);

        // 1. Ground Neon Laser Target Ring + Minimap Danger Zone Ping
        bool isFriendly = PlayerController.LocalInstance != null && _ownerNetObjId == PlayerController.LocalInstance.NetworkObjectId;
        MinimapRadarSystem.RegisterStrikeZone(_targetCenter, BlastRadius, isFriendly, 2.5f);
        GameObject ringGo = BuildGroundTargetRing(_targetCenter, BlastRadius);
        ProceduralAudio.Play3D(ProceduralAudio.GrenadeBeep, _targetCenter + Vector3.up * 1.5f, 0.90f, 0.02f, 65f);

        // 2. Spawn Stealth Strike Jet roaring across the sky
        StartCoroutine(FlyStealthJetOverheadCoroutine());

        // Pulse warning ring during lead-in
        float elapsed = 0f;
        LineRenderer ringLr = ringGo.GetComponent<LineRenderer>();
        while (elapsed < WarningLeadSeconds)
        {
            elapsed += Time.deltaTime;
            if (ringLr != null)
            {
                float pulse = 0.55f + 0.45f * Mathf.Sin(elapsed * 26f);
                Color c = Color.Lerp(Palette.NeonOrange, Palette.DangerCrimson, pulse);
                ringLr.startColor = c;
                ringLr.endColor = c;
            }
            yield return null;
        }

        // 3. Rain 4 Guided Neon Missiles onto the strike zone
        Vector3 right = Vector3.Cross(Vector3.up, _approachDir).normalized;
        Vector3[] offsets =
        {
            Vector3.zero,
            _approachDir * 3.4f + right * 2.2f,
            -_approachDir * 3.2f - right * 2.4f,
            _approachDir * 4.8f - right * 1.5f
        };

        for (int i = 0; i < offsets.Length; i++)
        {
            Vector3 subTarget = _targetCenter + offsets[i];
            Vector3 launchPos = subTarget - _approachDir * 22f + Vector3.up * 44f;
            StartCoroutine(FallAndDetonateMissileCoroutine(launchPos, subTarget));
            yield return new WaitForSeconds(0.17f);
        }

        if (ringGo != null) Destroy(ringGo, 0.35f);
        yield return new WaitForSeconds(2.2f);
        Destroy(gameObject);
    }

    private IEnumerator FlyStealthJetOverheadCoroutine()
    {
        Vector3 flyCenter = _targetCenter + Vector3.up * 36f;
        Vector3 startPos = flyCenter - _approachDir * 115f;
        Vector3 endPos = flyCenter + _approachDir * 125f;

        GameObject jetRoot = new GameObject("StealthStrikeJet");
        jetRoot.transform.SetParent(transform, false);
        jetRoot.transform.position = startPos;
        jetRoot.transform.rotation = Quaternion.LookRotation(_approachDir, Vector3.up);
        jetRoot.transform.localScale = Vector3.one * 1.45f;

        GameObject jetAsset = Resources.Load<GameObject>("Meshes/Killstreaks/SM_Strike_Jet");
        if (jetAsset != null)
        {
            GameObject inst = Instantiate(jetAsset, jetRoot.transform, false);
            Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++)
            {
                rends[i].sharedMaterial = _jetHullMat;
                rends[i].shadowCastingMode = ShadowCastingMode.Off;
            }
        }
        else
        {
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(body.GetComponent<Collider>());
            body.transform.SetParent(jetRoot.transform, false);
            body.transform.localScale = new Vector3(4.5f, 0.35f, 6.0f);
            body.GetComponent<Renderer>().sharedMaterial = _jetHullMat;
        }

        // Twin glowing Orange Neon Afterburners
        for (int s = -1; s <= 1; s += 2)
        {
            GameObject flame = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(flame.GetComponent<Collider>());
            flame.transform.SetParent(jetRoot.transform, false);
            flame.transform.localPosition = new Vector3(s * 0.34f, 0.05f, -3.1f);
            flame.transform.localScale = new Vector3(0.32f, 0.28f, 1.85f);
            flame.GetComponent<Renderer>().sharedMaterial = _neonBurnerMat;
        }

        ProceduralAudio.Play3D(ProceduralAudio.JetFlyby, flyCenter, 1.0f, 0.03f, 140f);

        float flyDuration = 1.75f;
        for (float t = 0f; t < 1f; t += Time.deltaTime / flyDuration)
        {
            if (jetRoot != null)
            {
                jetRoot.transform.position = Vector3.Lerp(startPos, endPos, t);
            }
            yield return null;
        }

        if (jetRoot != null) Destroy(jetRoot);
    }

    private IEnumerator FallAndDetonateMissileCoroutine(Vector3 launchPos, Vector3 desiredGroundTarget)
    {
        // Raycast along missile trajectory so roofs intercept missiles realistically!
        Vector3 dir = (desiredGroundTarget - launchPos).normalized;
        float maxDist = Vector3.Distance(launchPos, desiredGroundTarget) + 12f;
        Vector3 impactPoint = desiredGroundTarget;

        if (Physics.Raycast(launchPos, dir, out RaycastHit hit, maxDist, ~0, QueryTriggerInteraction.Ignore))
        {
            impactPoint = hit.point;
        }

        GameObject missile = new GameObject("CruiseMissile");
        missile.transform.SetParent(transform, false);
        missile.transform.position = launchPos;
        missile.transform.rotation = Quaternion.LookRotation(dir);

        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Destroy(body.GetComponent<Collider>());
        body.transform.SetParent(missile.transform, false);
        body.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        body.transform.localScale = new Vector3(0.22f, 0.85f, 0.22f);
        body.GetComponent<Renderer>().sharedMaterial = _jetHullMat;

        GameObject plume = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(plume.GetComponent<Collider>());
        plume.transform.SetParent(missile.transform, false);
        plume.transform.localPosition = new Vector3(0f, 0f, -0.95f);
        plume.transform.localScale = new Vector3(0.30f, 0.30f, 1.15f);
        plume.GetComponent<Renderer>().sharedMaterial = _neonBurnerMat;

        float flightTime = 0.36f;
        for (float t = 0f; t < 1f; t += Time.deltaTime / flightTime)
        {
            if (missile != null)
            {
                missile.transform.position = Vector3.Lerp(launchPos, impactPoint, t);
            }
            yield return null;
        }

        if (missile != null) Destroy(missile);

        DetonateStrikeImpact(impactPoint);
    }

    private void DetonateStrikeImpact(Vector3 impactPos)
    {
        Vector3 blastOrigin = impactPos + Vector3.up * 0.25f;
        ProceduralAudio.Play3D(ProceduralAudio.GrenadeBoom, blastOrigin, 1.0f, 0.06f, 85f);
        StartCoroutine(AnimateShockwaveSphereCoroutine(blastOrigin));

        // Distance-based Camera Shake for local human player
        PlayerController local = PlayerController.LocalInstance;
        if (local != null)
        {
            float dist = Vector3.Distance(local.transform.position, blastOrigin);
            if (dist < 32f)
            {
                float shake = Mathf.Lerp(0.55f, 0.06f, dist / 32f);
                local.TriggerCameraShake(shake, 0.32f);
            }
        }

        if (_serverAuthoritative && NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
        {
            ApplyServerStrikeDamage(blastOrigin);
        }
    }

    private void ApplyServerStrikeDamage(Vector3 blastOrigin)
    {
        PlayerNetworkHealth[] participants = FindObjectsByType<PlayerNetworkHealth>();
        for (int i = 0; i < participants.Length; i++)
        {
            PlayerNetworkHealth hp = participants[i];
            if (hp == null || !hp.IsSpawned || hp.IsPlayerDead) continue;

            Vector3 chest = hp.transform.position + Vector3.up * 1.0f;
            float dist = Vector3.Distance(blastOrigin, chest);
            if (dist > BlastRadius) continue;

            // Roof / wall cover protection check!
            Vector3 toTarget = chest - blastOrigin;
            if (dist > 1.2f && Physics.Raycast(blastOrigin, toTarget.normalized, out RaycastHit hit, dist - 0.2f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform != null && hit.transform.root != hp.transform.root)
                {
                    continue; // Saved by diving inside a building!
                }
            }

            float falloff = 1f - Mathf.Clamp01(dist / BlastRadius);
            int dmg = Mathf.RoundToInt(Mathf.Lerp(30f, MaxBlastDamage, falloff));

            // Half self-damage if caller stands inside their own airstrike, full damage to all enemies
            if (hp.NetworkObjectId == _ownerNetObjId) dmg = Mathf.RoundToInt(dmg * 0.45f);
            hp.ApplyDamageServer(dmg, _ownerNetObjId, "FRAPPE AÉRIENNE", false, chest);
        }

        // Also destroy/damage enemy Sentry Turrets in the blast zone!
        if (GameManager.Instance != null)
        {
            List<int> hitTurretIds = new List<int>();
            foreach (SentryTurretController turret in SentryTurretController.AllActive)
            {
                if (turret == null || turret.OwnerNetObjId == _ownerNetObjId) continue;
                if (Vector3.Distance(blastOrigin, turret.transform.position) <= BlastRadius)
                {
                    hitTurretIds.Add(turret.TurretId);
                }
            }
            for (int t = 0; t < hitTurretIds.Count; t++)
            {
                GameManager.Instance.DamageSentryTurretServer(hitTurretIds[t], 200, _ownerNetObjId);
            }
        }
    }

    private IEnumerator AnimateShockwaveSphereCoroutine(Vector3 center)
    {
        GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(sphere.GetComponent<Collider>());
        sphere.transform.position = center;

        Material mat = new Material(Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color"));
        Renderer rend = sphere.GetComponent<Renderer>();
        rend.material = mat;
        rend.shadowCastingMode = ShadowCastingMode.Off;

        Light flash = sphere.AddComponent<Light>();
        flash.type = LightType.Point;
        flash.color = Palette.NeonOrange;
        flash.range = 18f;

        float dur = 0.28f;
        for (float t = 0f; t < 1f; t += Time.deltaTime / dur)
        {
            float scale = Mathf.Lerp(1.2f, BlastRadius * 1.65f, Ease.OutCubic(t));
            sphere.transform.localScale = Vector3.one * scale;
            Color c = Color.Lerp(Palette.CombatAmber, Palette.NeonOrange, t);
            c.a = (1f - t) * 0.72f;
            mat.color = c;
            flash.intensity = (1f - t) * 6.5f;
            yield return null;
        }

        Destroy(mat);
        Destroy(sphere);
    }

    private GameObject BuildGroundTargetRing(Vector3 center, float radius)
    {
        GameObject ringGo = new GameObject("AirStrikeTargetRing");
        ringGo.transform.SetParent(transform, false);

        LineRenderer lr = ringGo.AddComponent<LineRenderer>();
        int segs = 40;
        lr.positionCount = segs + 1;
        lr.loop = true;
        lr.startWidth = 0.14f;
        lr.endWidth = 0.14f;
        lr.material = _ringMat;
        lr.startColor = Palette.NeonOrange;
        lr.endColor = Palette.DangerCrimson;
        lr.shadowCastingMode = ShadowCastingMode.Off;

        for (int i = 0; i <= segs; i++)
        {
            float ang = (i / (float)segs) * Mathf.PI * 2f;
            Vector3 pt = center + new Vector3(Mathf.Cos(ang) * radius, 0.14f, Mathf.Sin(ang) * radius);
            if (Physics.Raycast(pt + Vector3.up * 3.5f, Vector3.down, out RaycastHit gHit, 8.0f, ~0, QueryTriggerInteraction.Ignore))
            {
                pt.y = gHit.point.y + 0.12f;
            }
            lr.SetPosition(i, pt);
        }

        return ringGo;
    }
}
