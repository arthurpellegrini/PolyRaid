using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Runtime lighting & neon fixture director for PolyRaid arenas.
/// Solves pitch-black unbaked building interiors by configuring Forward multi-pixel-light support,
/// dual warm-sunset + cool-teal directional rim lighting, rich 3-zone trilight ambient bounce,
/// and automatic raycast placement of 3D emissive neon ceiling strips inside roofed buildings/containers.
/// </summary>
public static class ArenaLightingDirector
{
    private const int MaxIndoorLights = 16;
    private const int MaxOutdoorBeacons = 6;

    private static GameObject _lightingRigRoot;
    private static Light _cachedMainSun;
    private static Quaternion _originalSunRot;
    private static Color _originalSunColor;
    private static float _originalSunIntensity = 1f;
    private static float _originalShadowStrength = 1f;
    private static Material _originalSkybox;
    private static Material _proceduralTwilightSkybox;
    private static bool _capturedOriginals;

    private static Material _gunmetalMat;
    private static Material _neonOrangeMat;
    private static Material _neonAmberMat;
    private static Material _neonTealMat;
    private static Material _neonWarmWhiteMat;

    public static void ApplyToArena(Map activeMap)
    {
        GameSettings.EnsureLoaded();
        CaptureSceneOriginalsIfNeeded();
        CleanupSpawnedFixtures();

        // Crucial for combined single-mesh FBX maps (MAP_Cargo, MAP_Yassine):
        // allow up to 24 real-time Point Lights to render per-pixel on a single MeshRenderer!
        if (QualitySettings.pixelLightCount < 24)
        {
            QualitySettings.pixelLightCount = 24;
        }

        _lightingRigRoot = new GameObject("PolyRaid_NeonLightingRig");
        ArenaLightingMode mode = GameSettings.LightingMode;

        ApplyGlobalAtmosphere(mode);

        if (activeMap != null)
        {
            BuildArenaNeonFixtures(activeMap, mode);
        }
    }

    public static void RestoreMenuLighting()
    {
        CleanupSpawnedFixtures();
        if (!_capturedOriginals) return;

        if (_cachedMainSun != null)
        {
            _cachedMainSun.transform.rotation = _originalSunRot;
            _cachedMainSun.color = _originalSunColor;
            _cachedMainSun.intensity = _originalSunIntensity;
            _cachedMainSun.shadowStrength = _originalShadowStrength;
        }

        if (_originalSkybox != null)
        {
            RenderSettings.skybox = _originalSkybox;
        }
        RenderSettings.fog = false;
    }

    private static void CaptureSceneOriginalsIfNeeded()
    {
        if (_capturedOriginals) return;
        _capturedOriginals = true;

        _originalSkybox = RenderSettings.skybox;
        _cachedMainSun = RenderSettings.sun;
        if (_cachedMainSun == null)
        {
            Light[] lights = Object.FindObjectsByType<Light>();
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] != null && lights[i].type == LightType.Directional)
                {
                    _cachedMainSun = lights[i];
                    break;
                }
            }
        }

        if (_cachedMainSun != null)
        {
            _originalSunRot = _cachedMainSun.transform.rotation;
            _originalSunColor = _cachedMainSun.color;
            _originalSunIntensity = _cachedMainSun.intensity;
            _originalShadowStrength = _cachedMainSun.shadowStrength;
        }
    }

    private static void ApplyGlobalAtmosphere(ArenaLightingMode mode)
    {
        EnsureSharedMaterials();

        RenderSettings.ambientMode = AmbientMode.Trilight;

        if (mode == ArenaLightingMode.NeonSunset)
        {
            // Signature PolyRaid Splash Art Atmosphere: Twilight Petrol Sky + Fiery Sunset Orange Rim
            ApplyProceduralSkybox(
                skyTint: new Color(0.11f, 0.22f, 0.29f, 1f),
                groundCol: new Color(0.15f, 0.12f, 0.13f, 1f),
                atmosphereThickness: 1.48f,
                exposure: 1.02f);

            RenderSettings.ambientSkyColor = new Color(0.36f, 0.48f, 0.58f, 1f);
            RenderSettings.ambientEquatorColor = new Color(0.50f, 0.38f, 0.35f, 1f);
            RenderSettings.ambientGroundColor = new Color(0.32f, 0.34f, 0.40f, 1f);

            ConfigurePrimarySun(
                rotation: Quaternion.Euler(27f, -42f, 0f),
                color: new Color(1.00f, 0.58f, 0.36f, 1f),
                intensity: 1.18f,
                shadowStrength: 0.48f);

            CreateSecondaryRimLight(
                rotation: Quaternion.Euler(42f, 138f, 0f),
                color: new Color(0.35f, 0.74f, 0.92f, 1f),
                intensity: 0.58f);

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.12f, 0.17f, 0.21f, 1f);
            RenderSettings.fogDensity = 0.0026f;
        }
        else if (mode == ArenaLightingMode.NeonNight)
        {
            // High-Contrast Cyber-Nocturne Neon Mode (with strong interior fill so buildings stay readable!)
            ApplyProceduralSkybox(
                skyTint: new Color(0.06f, 0.13f, 0.20f, 1f),
                groundCol: new Color(0.08f, 0.09f, 0.12f, 1f),
                atmosphereThickness: 0.95f,
                exposure: 0.62f);

            RenderSettings.ambientSkyColor = new Color(0.27f, 0.37f, 0.48f, 1f);
            RenderSettings.ambientEquatorColor = new Color(0.34f, 0.29f, 0.34f, 1f);
            RenderSettings.ambientGroundColor = new Color(0.25f, 0.27f, 0.33f, 1f);

            ConfigurePrimarySun(
                rotation: Quaternion.Euler(36f, -35f, 0f),
                color: new Color(0.45f, 0.68f, 0.95f, 1f),
                intensity: 0.72f,
                shadowStrength: 0.45f);

            CreateSecondaryRimLight(
                rotation: Quaternion.Euler(32f, 145f, 0f),
                color: new Color(1.00f, 0.42f, 0.22f, 1f),
                intensity: 0.46f);

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.07f, 0.10f, 0.14f, 1f);
            RenderSettings.fogDensity = 0.0034f;
        }
        else
        {
            // Tactical Daylight Mode (crisp visibility + indoor building fill lights)
            if (_originalSkybox != null)
            {
                RenderSettings.skybox = _originalSkybox;
            }

            RenderSettings.ambientSkyColor = new Color(0.56f, 0.64f, 0.74f, 1f);
            RenderSettings.ambientEquatorColor = new Color(0.50f, 0.49f, 0.48f, 1f);
            RenderSettings.ambientGroundColor = new Color(0.38f, 0.39f, 0.42f, 1f);

            ConfigurePrimarySun(
                rotation: Quaternion.Euler(46f, -38f, 0f),
                color: new Color(1.00f, 0.95f, 0.88f, 1f),
                intensity: 1.12f,
                shadowStrength: 0.44f);

            CreateSecondaryRimLight(
                rotation: Quaternion.Euler(38f, 142f, 0f),
                color: new Color(0.62f, 0.78f, 0.94f, 1f),
                intensity: 0.42f);

            RenderSettings.fog = false;
        }

        DynamicGI.UpdateEnvironment();
    }

    private static void ApplyProceduralSkybox(Color skyTint, Color groundCol, float atmosphereThickness, float exposure)
    {
        Shader skyShader = Shader.Find("Skybox/Procedural");
        if (skyShader == null) return;

        if (_proceduralTwilightSkybox == null)
        {
            _proceduralTwilightSkybox = new Material(skyShader)
            {
                name = "M_PolyRaid_TwilightSky"
            };
        }

        if (_proceduralTwilightSkybox.HasProperty("_SunDisk")) _proceduralTwilightSkybox.SetInt("_SunDisk", 2);
        if (_proceduralTwilightSkybox.HasProperty("_SunSize")) _proceduralTwilightSkybox.SetFloat("_SunSize", 0.045f);
        if (_proceduralTwilightSkybox.HasProperty("_SunSizeConvergence")) _proceduralTwilightSkybox.SetFloat("_SunSizeConvergence", 6f);
        if (_proceduralTwilightSkybox.HasProperty("_AtmosphereThickness")) _proceduralTwilightSkybox.SetFloat("_AtmosphereThickness", atmosphereThickness);
        if (_proceduralTwilightSkybox.HasProperty("_SkyTint")) _proceduralTwilightSkybox.SetColor("_SkyTint", skyTint);
        if (_proceduralTwilightSkybox.HasProperty("_GroundColor")) _proceduralTwilightSkybox.SetColor("_GroundColor", groundCol);
        if (_proceduralTwilightSkybox.HasProperty("_Exposure")) _proceduralTwilightSkybox.SetFloat("_Exposure", exposure);

        RenderSettings.skybox = _proceduralTwilightSkybox;
    }

    private static void ConfigurePrimarySun(Quaternion rotation, Color color, float intensity, float shadowStrength)
    {
        if (_cachedMainSun == null) return;
        _cachedMainSun.transform.rotation = rotation;
        _cachedMainSun.color = color;
        _cachedMainSun.intensity = intensity;
        _cachedMainSun.shadows = LightShadows.Soft;
        _cachedMainSun.shadowStrength = shadowStrength;
    }

    private static void CreateSecondaryRimLight(Quaternion rotation, Color color, float intensity)
    {
        if (_lightingRigRoot == null) return;
        GameObject rimGo = new GameObject("PolyRaid_RimFillDirectional");
        rimGo.transform.SetParent(_lightingRigRoot.transform, false);
        rimGo.transform.rotation = rotation;

        Light rim = rimGo.AddComponent<Light>();
        rim.type = LightType.Directional;
        rim.color = color;
        rim.intensity = intensity;
        rim.shadows = LightShadows.None;
    }

    private static void BuildArenaNeonFixtures(Map map, ArenaLightingMode mode)
    {
        Physics.SyncTransforms();

        // Compute playable envelope around SpawnPoints & map colliders
        Bounds searchBounds = ComputePlayableSearchBounds(map);
        float minX = searchBounds.min.x;
        float maxX = searchBounds.max.x;
        float minZ = searchBounds.min.z;
        float maxZ = searchBounds.max.z;
        float topCastY = searchBounds.max.y + 18f;
        float castDist = (searchBounds.size.y + 30f);

        List<Vector3> placedIndoorPositions = new List<Vector3>();
        bool prevBackfaces = Physics.queriesHitBackfaces;

        float intensityMult = mode == ArenaLightingMode.NeonNight ? 1.32f : (mode == ArenaLightingMode.TacticalDay ? 0.85f : 1.12f);

        try
        {
            // Temporarily enable backface hits so single-sided FBX building roofs are 100% detected from below!
            Physics.queriesHitBackfaces = true;

            float step = 6.2f;
            int colorIndex = 0;

            for (float x = minX; x <= maxX && placedIndoorPositions.Count < MaxIndoorLights; x += step)
            {
                for (float z = minZ; z <= maxZ && placedIndoorPositions.Count < MaxIndoorLights; z += step)
                {
                    Vector3 rayStart = new Vector3(x, topCastY, z);
                    RaycastHit[] downHits = Physics.RaycastAll(rayStart, Vector3.down, castDist, ~0, QueryTriggerInteraction.Ignore);
                    if (downHits == null || downHits.Length == 0) continue;

                    System.Array.Sort(downHits, (a, b) => a.point.y.CompareTo(b.point.y));

                    // Check lowest walkable floor candidate for an overhead roof/ceiling
                    for (int h = 0; h < downHits.Length; h++)
                    {
                        RaycastHit floorHit = downHits[h];
                        if (floorHit.transform == null || IsIgnoreCollider(floorHit.collider)) continue;
                        if (floorHit.normal.y < 0.45f) continue;

                        Vector3 floorPt = floorHit.point;

                        // Probe upward from 0.4m above floor to find a roof/ceiling between 2.1m and 9.8m
                        if (Physics.Raycast(floorPt + Vector3.up * 0.40f, Vector3.up, out RaycastHit ceilingHit, 9.6f, ~0, QueryTriggerInteraction.Ignore))
                        {
                            if (IsIgnoreCollider(ceilingHit.collider)) continue;

                            float roomHeight = ceilingHit.point.y - floorPt.y;
                            if (roomHeight < 2.05f || roomHeight > 9.8f) continue;

                            // Ensure interior has open player headroom (not inside solid pillar)
                            if (Physics.CheckSphere(floorPt + Vector3.up * 1.05f, 0.38f, ~0, QueryTriggerInteraction.Ignore))
                            {
                                continue;
                            }

                            Vector3 mountPos = new Vector3(floorPt.x, ceilingHit.point.y - 0.16f, floorPt.z);
                            if (IsTooCloseToExisting(mountPos, placedIndoorPositions, 7.2f)) continue;

                            placedIndoorPositions.Add(mountPos);
                            SpawnCeilingNeonStrip(mountPos, roomHeight, colorIndex++, mode, intensityMult);
                            break;
                        }
                    }
                }
            }
        }
        finally
        {
            Physics.queriesHitBackfaces = prevBackfaces;
        }

        // Also place sleek Sunset-Neon Outdoor Bollard Beacons near open SpawnPoints (in Neon modes)
        if (mode != ArenaLightingMode.TacticalDay && map.SpawnPoints != null)
        {
            List<Vector3> outdoorPositions = new List<Vector3>();
            for (int i = 0; i < map.SpawnPoints.Count && outdoorPositions.Count < MaxOutdoorBeacons; i++)
            {
                Transform sp = map.SpawnPoints[i];
                if (sp == null) continue;

                Vector3 basePos = sp.position;
                if (IsTooCloseToExisting(basePos, placedIndoorPositions, 8.5f)) continue;
                if (IsTooCloseToExisting(basePos, outdoorPositions, 11.0f)) continue;

                // Offset beacon slightly aside so players never spawn inside or bump into it
                Vector3 sideOffset = sp.right * 2.4f;
                Vector3 candidate = basePos + sideOffset;
                if (Physics.Raycast(candidate + Vector3.up * 3.0f, Vector3.down, out RaycastHit groundHit, 8.0f, ~0, QueryTriggerInteraction.Ignore))
                {
                    candidate = groundHit.point;
                }

                outdoorPositions.Add(candidate);
                SpawnOutdoorNeonBeacon(candidate, i, intensityMult);
            }
        }
    }

    private static Bounds ComputePlayableSearchBounds(Map map)
    {
        bool initialized = false;
        Bounds b = new Bounds(Vector3.zero, new Vector3(60f, 20f, 60f));

        if (map.SpawnPoints != null)
        {
            for (int i = 0; i < map.SpawnPoints.Count; i++)
            {
                if (map.SpawnPoints[i] == null) continue;
                if (!initialized)
                {
                    b = new Bounds(map.SpawnPoints[i].position, Vector3.zero);
                    initialized = true;
                }
                else
                {
                    b.Encapsulate(map.SpawnPoints[i].position);
                }
            }
        }

        if (initialized)
        {
            b.Expand(new Vector3(36f, 22f, 36f));
            return b;
        }

        Renderer[] renderers = map.GetComponentsInChildren<Renderer>();
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] == null) continue;
            if (!initialized)
            {
                b = renderers[i].bounds;
                initialized = true;
            }
            else
            {
                b.Encapsulate(renderers[i].bounds);
            }
        }

        // Clamp against huge decorative terrain planes
        b.extents = new Vector3(Mathf.Min(b.extents.x, 58f), Mathf.Min(b.extents.y, 20f), Mathf.Min(b.extents.z, 58f));
        return b;
    }

    private static bool IsIgnoreCollider(Collider col)
    {
        if (col == null) return true;
        string n = col.name;
        if (n.IndexOf("Invisible", System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
        if (col.GetComponentInParent<PlayerNetworkHealth>() != null) return true;
        return false;
    }

    private static bool IsTooCloseToExisting(Vector3 pos, List<Vector3> existing, float minDist)
    {
        float minSq = minDist * minDist;
        for (int i = 0; i < existing.Count; i++)
        {
            if ((existing[i] - pos).sqrMagnitude < minSq) return true;
        }
        return false;
    }

    private static void SpawnCeilingNeonStrip(Vector3 ceilingMountPos, float roomHeight, int styleIndex, ArenaLightingMode mode, float intensityMult)
    {
        if (_lightingRigRoot == null) return;

        Color lightCol;
        Material tubeMat;

        if (mode == ArenaLightingMode.TacticalDay)
        {
            lightCol = new Color(1.00f, 0.92f, 0.82f, 1f);
            tubeMat = _neonWarmWhiteMat;
        }
        else
        {
            int mod = styleIndex % 3;
            if (mod == 0)
            {
                lightCol = new Color(1.00f, 0.45f, 0.22f, 1f); // PolyRaid Sunset-Neon Orange
                tubeMat = _neonOrangeMat;
            }
            else if (mod == 1)
            {
                lightCol = new Color(1.00f, 0.72f, 0.36f, 1f); // Warm Solar Flare Amber
                tubeMat = _neonAmberMat;
            }
            else
            {
                lightCol = new Color(0.35f, 0.84f, 0.98f, 1f); // Cool Nocturnal Cyan-Teal Contrast
                tubeMat = _neonTealMat;
            }
        }

        GameObject root = new GameObject($"IndoorNeonStrip_{styleIndex}");
        root.transform.SetParent(_lightingRigRoot.transform, false);
        root.transform.position = ceilingMountPos;
        root.transform.rotation = Quaternion.Euler(0f, (styleIndex % 2 == 0) ? 0f : 90f, 0f);

        // Gunmetal Ceiling Housing (no collider)
        GameObject housing = GameObject.CreatePrimitive(PrimitiveType.Cube);
        housing.name = "Housing";
        Object.Destroy(housing.GetComponent<Collider>());
        housing.transform.SetParent(root.transform, false);
        housing.transform.localPosition = new Vector3(0f, 0.05f, 0f);
        housing.transform.localScale = new Vector3(1.60f, 0.06f, 0.16f);
        Renderer hRend = housing.GetComponent<Renderer>();
        if (hRend != null)
        {
            hRend.sharedMaterial = _gunmetalMat;
            hRend.shadowCastingMode = ShadowCastingMode.Off;
        }

        // Emissive Glowing Neon Tube
        GameObject tube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        tube.name = "NeonTube";
        Object.Destroy(tube.GetComponent<Collider>());
        tube.transform.SetParent(root.transform, false);
        tube.transform.localPosition = Vector3.zero;
        tube.transform.localScale = new Vector3(1.48f, 0.055f, 0.09f);
        Renderer tRend = tube.GetComponent<Renderer>();
        if (tRend != null)
        {
            tRend.sharedMaterial = tubeMat;
            tRend.shadowCastingMode = ShadowCastingMode.Off;
        }

        // Real-time Pixel Point Light flooding the entire room / container interior
        GameObject lightGo = new GameObject("InteriorPointLight");
        lightGo.transform.SetParent(root.transform, false);
        lightGo.transform.localPosition = new Vector3(0f, -Mathf.Clamp(roomHeight * 0.18f, 0.28f, 0.85f), 0f);

        Light pt = lightGo.AddComponent<Light>();
        pt.type = LightType.Point;
        pt.color = lightCol;
        pt.range = Mathf.Clamp(13.5f + roomHeight * 0.9f, 14f, 20f);
        pt.intensity = 2.05f * intensityMult;
        pt.shadows = LightShadows.None;
        pt.renderMode = LightRenderMode.ForcePixel;
    }

    private static void SpawnOutdoorNeonBeacon(Vector3 groundPos, int index, float intensityMult)
    {
        if (_lightingRigRoot == null) return;

        bool isOrange = index % 3 != 2;
        Material neonMat = isOrange ? _neonOrangeMat : _neonTealMat;
        Color lightCol = isOrange
            ? new Color(1.00f, 0.44f, 0.20f, 1f)
            : new Color(0.32f, 0.82f, 0.96f, 1f);

        GameObject beacon = new GameObject($"OutdoorNeonBeacon_{index}");
        beacon.transform.SetParent(_lightingRigRoot.transform, false);
        beacon.transform.position = groundPos;

        // Sleek non-colliding low-poly bollard post
        GameObject post = GameObject.CreatePrimitive(PrimitiveType.Cube);
        post.name = "Post";
        Object.Destroy(post.GetComponent<Collider>());
        post.transform.SetParent(beacon.transform, false);
        post.transform.localPosition = new Vector3(0f, 1.15f, 0f);
        post.transform.localScale = new Vector3(0.14f, 2.30f, 0.14f);
        Renderer pRend = post.GetComponent<Renderer>();
        if (pRend != null)
        {
            pRend.sharedMaterial = _gunmetalMat;
            pRend.shadowCastingMode = ShadowCastingMode.Off;
        }

        // Vertical glowing neon core
        GameObject glow = GameObject.CreatePrimitive(PrimitiveType.Cube);
        glow.name = "VerticalNeon";
        Object.Destroy(glow.GetComponent<Collider>());
        glow.transform.SetParent(beacon.transform, false);
        glow.transform.localPosition = new Vector3(0f, 1.45f, 0f);
        glow.transform.localScale = new Vector3(0.08f, 1.45f, 0.16f);
        Renderer gRend = glow.GetComponent<Renderer>();
        if (gRend != null)
        {
            gRend.sharedMaterial = neonMat;
            gRend.shadowCastingMode = ShadowCastingMode.Off;
        }

        GameObject lightGo = new GameObject("BeaconPointLight");
        lightGo.transform.SetParent(beacon.transform, false);
        lightGo.transform.localPosition = new Vector3(0f, 1.85f, 0f);

        Light pt = lightGo.AddComponent<Light>();
        pt.type = LightType.Point;
        pt.color = lightCol;
        pt.range = 13.5f;
        pt.intensity = 1.45f * intensityMult;
        pt.shadows = LightShadows.None;
        pt.renderMode = LightRenderMode.ForcePixel;
    }

    private static void EnsureSharedMaterials()
    {
        if (_gunmetalMat != null) return;

        Shader std = Shader.Find("Standard") ?? Shader.Find("Universal Render Pipeline/Lit");
        Shader unlit = Shader.Find("Unlit/Color") ?? std;

        _gunmetalMat = new Material(std)
        {
            name = "M_NeonHousing_Gunmetal",
            color = new Color(0.12f, 0.15f, 0.18f, 1f)
        };

        _neonOrangeMat = CreateNeonTubeMaterial("M_NeonTube_Orange", unlit, std, new Color(1.00f, 0.42f, 0.18f, 1f));
        _neonAmberMat = CreateNeonTubeMaterial("M_NeonTube_Amber", unlit, std, new Color(1.00f, 0.72f, 0.28f, 1f));
        _neonTealMat = CreateNeonTubeMaterial("M_NeonTube_Teal", unlit, std, new Color(0.28f, 0.86f, 1.00f, 1f));
        _neonWarmWhiteMat = CreateNeonTubeMaterial("M_NeonTube_WarmWhite", unlit, std, new Color(1.00f, 0.96f, 0.88f, 1f));
    }

    private static Material CreateNeonTubeMaterial(string matName, Shader unlit, Shader fallbackStd, Color brightColor)
    {
        Material m = new Material(unlit != null ? unlit : fallbackStd)
        {
            name = matName,
            color = brightColor
        };
        if (m.HasProperty("_EmissionColor"))
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", brightColor * 2.4f);
        }
        return m;
    }

    private static void CleanupSpawnedFixtures()
    {
        if (_lightingRigRoot != null)
        {
            Object.Destroy(_lightingRigRoot);
            _lightingRigRoot = null;
        }
    }
}
