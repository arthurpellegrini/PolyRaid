using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

public class GrenadeProjectile : MonoBehaviour
{
    private const float FuseDuration = 2.4f;
    private const float ExplosionRadius = 6.5f;
    private const int MaxExplosionDamage = 110;

    private ulong _throwerNetObjId;
    private bool _serverAuthoritative;
    private bool _exploded;
    private float _spawnTime;
    private float _nextBeepTime;
    private Renderer _ledRenderer;
    private Material _ledMaterial;

    public static GrenadeProjectile Spawn(Vector3 position, Vector3 velocity, ulong throwerNetObjId, bool isServerAuthority)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = "FragGrenade";
        go.transform.position = position;
        go.transform.localScale = new Vector3(0.18f, 0.22f, 0.18f);

        SphereCollider col = go.GetComponent<SphereCollider>();
        PhysicsMaterial bounceMat = new PhysicsMaterial("GrenadeBounce")
        {
            bounciness = 0.36f,
            dynamicFriction = 0.45f,
            staticFriction = 0.5f,
            bounceCombine = PhysicsMaterialCombine.Maximum
        };
        col.material = bounceMat;

        Rigidbody rb = go.AddComponent<Rigidbody>();
        rb.mass = 0.45f;
        rb.linearDamping = 0.2f;
        rb.angularDamping = 0.8f;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.linearVelocity = velocity;
        rb.angularVelocity = new Vector3(9f, 5f, 3f);

        Renderer bodyRenderer = go.GetComponent<Renderer>();
        Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        if (bodyRenderer != null && litShader != null)
        {
            Material bodyMat = new Material(litShader) { color = new Color(0.18f, 0.24f, 0.20f, 1f) };
            bodyRenderer.material = bodyMat;
        }

        // Blinking tactical fuse ring
        GameObject led = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        led.name = "FuseLED";
        Destroy(led.GetComponent<Collider>());
        led.transform.SetParent(go.transform, false);
        led.transform.localPosition = new Vector3(0f, 0.52f, 0f);
        led.transform.localScale = new Vector3(0.45f, 0.35f, 0.45f);

        GrenadeProjectile proj = go.AddComponent<GrenadeProjectile>();
        proj._throwerNetObjId = throwerNetObjId;
        proj._serverAuthoritative = isServerAuthority;
        proj._spawnTime = Time.time;
        proj._nextBeepTime = Time.time + 0.15f;
        proj._ledRenderer = led.GetComponent<Renderer>();
        if (proj._ledRenderer != null && litShader != null)
        {
            proj._ledMaterial = new Material(litShader) { color = Palette.DangerCrimson };
            if (proj._ledMaterial.HasProperty("_EmissionColor"))
            {
                proj._ledMaterial.EnableKeyword("_EMISSION");
                proj._ledMaterial.SetColor("_EmissionColor", Palette.DangerCrimson * 2.5f);
            }
            proj._ledRenderer.material = proj._ledMaterial;
        }

        return proj;
    }

    private void Update()
    {
        if (_exploded) return;

        float elapsed = Time.time - _spawnTime;
        float progress = Mathf.Clamp01(elapsed / FuseDuration);

        if (Time.time >= _nextBeepTime)
        {
            ProceduralAudio.Play3D(ProceduralAudio.GrenadeBeep, transform.position, 0.55f, 0.03f, 26f);
            float interval = Mathf.Lerp(0.55f, 0.11f, progress);
            _nextBeepTime = Time.time + interval;
            if (_ledRenderer != null) _ledRenderer.enabled = true;
        }
        else if (_ledRenderer != null && Time.time >= _nextBeepTime - 0.06f)
        {
            _ledRenderer.enabled = false;
        }

        if (elapsed >= FuseDuration)
        {
            Detonate();
        }
    }

    private void Detonate()
    {
        if (_exploded) return;
        _exploded = true;

        Vector3 blastCenter = transform.position + Vector3.up * 0.15f;
        ProceduralAudio.Play3D(ProceduralAudio.GrenadeBoom, blastCenter, 1.0f, 0.05f, 65f);
        SpawnExplosionVisual(blastCenter);

        if (_serverAuthoritative && NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
        {
            ApplyServerBlastDamage(blastCenter);
        }

        if (_ledMaterial != null) Destroy(_ledMaterial);
        Destroy(gameObject);
    }

    private void ApplyServerBlastDamage(Vector3 blastCenter)
    {
        PlayerNetworkHealth[] participants = FindObjectsByType<PlayerNetworkHealth>();
        for (int i = 0; i < participants.Length; i++)
        {
            PlayerNetworkHealth hp = participants[i];
            if (hp == null || !hp.IsSpawned || hp.IsPlayerDead) continue;

            Vector3 targetChest = hp.transform.position + Vector3.up * 1.0f;
            float dist = Vector3.Distance(blastCenter, targetChest);
            if (dist > ExplosionRadius) continue;

            // Check wall occlusion
            if (Physics.Linecast(blastCenter, targetChest, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform.root != hp.transform.root)
                {
                    continue;
                }
            }

            float falloff = 1f - Mathf.Clamp01(dist / ExplosionRadius);
            int damage = Mathf.RoundToInt(Mathf.Lerp(22f, MaxExplosionDamage, falloff * falloff));
            hp.ApplyDamageServer(damage, _throwerNetObjId, "GRENADE", false, targetChest);
        }

        if (GameManager.Instance != null)
        {
            List<int> hitTurrets = new List<int>();
            foreach (SentryTurretController t in SentryTurretController.AllActive)
            {
                if (t == null || t.IsDestroyed || t.OwnerNetObjId == _throwerNetObjId) continue;
                float d = Vector3.Distance(blastCenter, t.transform.position + Vector3.up * 0.5f);
                if (d <= ExplosionRadius) hitTurrets.Add(t.TurretId);
            }
            for (int i = 0; i < hitTurrets.Count; i++)
            {
                GameManager.Instance.DamageSentryTurretServer(hitTurrets[i], 140, _throwerNetObjId);
            }
        }
    }

    private static void SpawnExplosionVisual(Vector3 pos)
    {
        GameObject fxRoot = new GameObject("GrenadeExplosionFX");
        fxRoot.transform.position = pos;

        // Flash sphere
        GameObject flashSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(flashSphere.GetComponent<Collider>());
        flashSphere.transform.SetParent(fxRoot.transform, false);
        Renderer r = flashSphere.GetComponent<Renderer>();
        Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
        Material flashMat = new Material(unlit) { color = Palette.CombatAmber };
        if (r != null) r.material = flashMat;

        Light pointLight = fxRoot.AddComponent<Light>();
        pointLight.type = LightType.Point;
        pointLight.color = Palette.CombatAmber;
        pointLight.range = 11f;
        pointLight.intensity = 5.5f;

        // Crisp low-poly spark burst
        ParticleSystem ps = fxRoot.AddComponent<ParticleSystem>();
        ParticleSystem.MainModule main = ps.main;
        main.startLifetime = 0.45f;
        main.startSpeed = new ParticleSystem.MinMaxCurve(6f, 15f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.22f);
        main.startColor = new ParticleSystem.MinMaxGradient(Palette.CombatAmber, Palette.DangerCrimson);
        main.gravityModifier = 1.2f;
        main.loop = false;
        main.playOnAwake = false;

        ParticleSystem.EmissionModule emission = ps.emission;
        emission.enabled = true;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 28) });

        ParticleSystem.ShapeModule shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.25f;

        ParticleSystemRenderer psr = fxRoot.GetComponent<ParticleSystemRenderer>();
        if (psr != null) psr.material = flashMat;

        ps.Play();

        // Animate flash expansion via HudManager coroutine runner if available, otherwise timed destroy
        if (HudManager.Instance != null)
        {
            HudManager.Instance.StartCoroutine(AnimateBlastSphereCoroutine(flashSphere.transform, pointLight, fxRoot, flashMat));
        }
        else
        {
            Destroy(flashMat, 0.65f);
            Destroy(fxRoot, 0.65f);
        }
    }

    private static IEnumerator AnimateBlastSphereCoroutine(Transform sphere, Light light, GameObject root, Material mat)
    {
        yield return Ease.Tween(0.22f, k =>
        {
            if (sphere != null)
            {
                float s = Mathf.Lerp(0.4f, 4.8f, k);
                sphere.localScale = new Vector3(s, s, s);
            }
            if (light != null)
            {
                light.intensity = Mathf.Lerp(6f, 0f, k);
            }
            if (mat != null)
            {
                Color c = Color.Lerp(Palette.CombatAmber, Palette.DangerCrimson, k);
                c.a = 1f - k;
                mat.color = c;
            }
        }, Ease.OutCubic, false);

        if (sphere != null) sphere.gameObject.SetActive(false);
        yield return new WaitForSeconds(0.4f);
        if (mat != null) Destroy(mat);
        if (root != null) Destroy(root);
    }
}
