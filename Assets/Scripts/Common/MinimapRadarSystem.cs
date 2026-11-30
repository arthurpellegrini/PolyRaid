using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Call of Duty-style Tactical Minimap & Radar backend:
/// 1) Bakes a crisp top-down architectural blueprint Texture2D (walls, cover, indoor rooms, tactical grid)
///    once per map load (<10ms, zero per-frame GPU camera cost).
/// 2) Tracks unsuppressed gunfire pings, grenade blasts, and active AirStrike danger zones.
/// 3) Provides cached Killstreak icon Sprites (UAV, Sentry, AirStrike) loaded from Resources.
/// </summary>
public static class MinimapRadarSystem
{
    public struct GunfirePing
    {
        public ulong ShooterNetObjId;
        public Vector3 WorldPos;
        public float SpawnTime;
        public float ExpireTime;
    }

    public struct StrikeZonePing
    {
        public Vector3 Center;
        public float Radius;
        public float ExpireTime;
        public bool IsFriendly;
    }

    private const int BlueprintRes = 192;

    public static Texture2D BlueprintTexture { get; private set; }
    public static Vector2 BlueprintCenterXZ { get; private set; }
    public static float BlueprintHalfExtent { get; private set; } = 52f;

    private static readonly List<GunfirePing> ActiveGunfirePings = new List<GunfirePing>();
    private static readonly List<StrikeZonePing> ActiveStrikeZones = new List<StrikeZonePing>();
    private static readonly Dictionary<KillstreakType, Sprite> CachedIcons = new Dictionary<KillstreakType, Sprite>();

    public static IReadOnlyList<GunfirePing> GunfirePings => ActiveGunfirePings;
    public static IReadOnlyList<StrikeZonePing> StrikeZones => ActiveStrikeZones;

    public static Sprite GetKillstreakIcon(KillstreakType type)
    {
        if (type == KillstreakType.None) return null;
        if (CachedIcons.TryGetValue(type, out Sprite cached) && cached != null) return cached;

        string path = type == KillstreakType.UavRecon
            ? "Textures/Killstreaks/Icon_UAV"
            : (type == KillstreakType.SentryTurret
                ? "Textures/Killstreaks/Icon_Sentry"
                : "Textures/Killstreaks/Icon_AirStrike");

        Sprite spr = Resources.Load<Sprite>(path);
        if (spr == null)
        {
            Texture2D tex = Resources.Load<Texture2D>(path);
            if (tex != null)
            {
                spr = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            }
        }

        if (spr != null) CachedIcons[type] = spr;
        return spr;
    }

    public static void RegisterGunfirePing(ulong shooterNetObjId, Vector3 worldPos, float duration = 2.4f)
    {
        PruneExpiredPings();

        for (int i = 0; i < ActiveGunfirePings.Count; i++)
        {
            if (shooterNetObjId != ulong.MaxValue && ActiveGunfirePings[i].ShooterNetObjId == shooterNetObjId)
            {
                ActiveGunfirePings[i] = new GunfirePing
                {
                    ShooterNetObjId = shooterNetObjId,
                    WorldPos = worldPos,
                    SpawnTime = Time.time,
                    ExpireTime = Time.time + duration
                };
                return;
            }
        }

        ActiveGunfirePings.Add(new GunfirePing
        {
            ShooterNetObjId = shooterNetObjId,
            WorldPos = worldPos,
            SpawnTime = Time.time,
            ExpireTime = Time.time + duration
        });
    }

    public static void RegisterStrikeZone(Vector3 worldCenter, float radius, bool isFriendly, float duration = 2.6f)
    {
        PruneExpiredPings();
        ActiveStrikeZones.Add(new StrikeZonePing
        {
            Center = worldCenter,
            Radius = radius,
            ExpireTime = Time.time + duration,
            IsFriendly = isFriendly
        });
    }

    public static void PruneExpiredPings()
    {
        float now = Time.time;
        for (int i = ActiveGunfirePings.Count - 1; i >= 0; i--)
        {
            if (now >= ActiveGunfirePings[i].ExpireTime) ActiveGunfirePings.RemoveAt(i);
        }
        for (int i = ActiveStrikeZones.Count - 1; i >= 0; i--)
        {
            if (now >= ActiveStrikeZones[i].ExpireTime) ActiveStrikeZones.RemoveAt(i);
        }
    }

    public static void ClearAll()
    {
        ActiveGunfirePings.Clear();
        ActiveStrikeZones.Clear();
    }

    public static void BakeArenaBlueprint(Map activeMap)
    {
        ClearAll();

        Bounds bounds = ComputeArenaBounds(activeMap);
        BlueprintCenterXZ = new Vector2(bounds.center.x, bounds.center.z);
        BlueprintHalfExtent = Mathf.Max(bounds.extents.x, bounds.extents.z, 38f) + 6f;

        if (BlueprintTexture == null)
        {
            BlueprintTexture = new Texture2D(BlueprintRes, BlueprintRes, TextureFormat.RGBA32, false)
            {
                name = "T_PolyRaid_MinimapBlueprint",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
        }

        // Cell types: 0 = void, 1 = outdoor floor, 2 = indoor building floor, 3 = solid wall/cover
        byte[,] cells = new byte[BlueprintRes, BlueprintRes];
        float topY = bounds.max.y + 18f;
        float castDist = bounds.size.y + 32f;
        float worldSize = BlueprintHalfExtent * 2f;
        float minX = BlueprintCenterXZ.x - BlueprintHalfExtent;
        float minZ = BlueprintCenterXZ.y - BlueprintHalfExtent;

        Physics.SyncTransforms();
        bool prevBackfaces = Physics.queriesHitBackfaces;

        try
        {
            Physics.queriesHitBackfaces = true;

            for (int py = 0; py < BlueprintRes; py++)
            {
                float wz = minZ + ((py + 0.5f) / BlueprintRes) * worldSize;
                for (int px = 0; px < BlueprintRes; px++)
                {
                    float wx = minX + ((px + 0.5f) / BlueprintRes) * worldSize;
                    cells[px, py] = ClassifyMapColumn(wx, wz, topY, castDist);
                }
            }
        }
        finally
        {
            Physics.queriesHitBackfaces = prevBackfaces;
        }

        // Render stylized CoD architectural radar palette with crisp wall outlines
        Color32 colVoid = new Color32(10, 15, 19, 255);
        Color32 colOutdoor = new Color32(19, 29, 36, 255);
        Color32 colGrid = new Color32(27, 40, 49, 255);
        Color32 colIndoor = new Color32(31, 45, 55, 255);
        Color32 colWallFill = new Color32(54, 69, 82, 255);
        Color32 colWallEdge = new Color32(124, 152, 174, 255);
        Color32 colIndoorEdge = new Color32(235, 112, 62, 255); // Subtle PolyRaid Neon Orange doorway/building contour!

        Color32[] pixels = new Color32[BlueprintRes * BlueprintRes];
        for (int y = 0; y < BlueprintRes; y++)
        {
            for (int x = 0; x < BlueprintRes; x++)
            {
                byte c = cells[x, y];
                Color32 outCol;

                if (c == 0)
                {
                    outCol = colVoid;
                }
                else if (c == 3)
                {
                    bool touchesWalkable = false;
                    bool touchesIndoor = false;
                    if (x > 0 && cells[x - 1, y] != 3 && cells[x - 1, y] != 0) { touchesWalkable = true; if (cells[x - 1, y] == 2) touchesIndoor = true; }
                    if (x < BlueprintRes - 1 && cells[x + 1, y] != 3 && cells[x + 1, y] != 0) { touchesWalkable = true; if (cells[x + 1, y] == 2) touchesIndoor = true; }
                    if (y > 0 && cells[x, y - 1] != 3 && cells[x, y - 1] != 0) { touchesWalkable = true; if (cells[x, y - 1] == 2) touchesIndoor = true; }
                    if (y < BlueprintRes - 1 && cells[x, y + 1] != 3 && cells[x, y + 1] != 0) { touchesWalkable = true; if (cells[x, y + 1] == 2) touchesIndoor = true; }

                    outCol = touchesIndoor ? colIndoorEdge : (touchesWalkable ? colWallEdge : colWallFill);
                }
                else if (c == 2)
                {
                    outCol = colIndoor;
                }
                else
                {
                    bool onGridLine = (x % 16 == 0) || (y % 16 == 0);
                    outCol = onGridLine ? colGrid : colOutdoor;
                }

                pixels[y * BlueprintRes + x] = outCol;
            }
        }

        BlueprintTexture.SetPixels32(pixels);
        BlueprintTexture.Apply(false, false);
    }

    private static byte ClassifyMapColumn(float wx, float wz, float topY, float castDist)
    {
        RaycastHit[] hits = Physics.RaycastAll(new Vector3(wx, topY, wz), Vector3.down, castDist, ~0, QueryTriggerInteraction.Ignore);
        if (hits == null || hits.Length == 0) return 0;

        System.Array.Sort(hits, (a, b) => a.point.y.CompareTo(b.point.y));

        bool foundWalkableFloor = false;
        float floorY = 0f;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col == null) continue;
            if (col.name.IndexOf("Invisible", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
            if (col.GetComponentInParent<PlayerNetworkHealth>() != null) continue;

            if (!foundWalkableFloor && hits[i].normal.y >= 0.50f)
            {
                foundWalkableFloor = true;
                floorY = hits[i].point.y;
                break;
            }
        }

        if (!foundWalkableFloor)
        {
            return 3; // Steep wall/prop column with no flat ground beneath
        }

        // Check if waist/chest height above floor is blocked by a wall, crate, or container side
        Vector3 chestPt = new Vector3(wx, floorY + 1.05f, wz);
        Collider[] overlaps = Physics.OverlapSphere(chestPt, 0.28f, ~0, QueryTriggerInteraction.Ignore);
        for (int o = 0; o < overlaps.Length; o++)
        {
            Collider c = overlaps[o];
            if (c == null) continue;
            if (c.name.IndexOf("Invisible", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
            if (c.GetComponentInParent<PlayerNetworkHealth>() != null) continue;
            return 3;
        }

        // Also check if another horizontal surface sits between +0.45m and +1.95m (crates / barriers / thick walls)
        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col == null) continue;
            if (col.name.IndexOf("Invisible", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
            float dy = hits[i].point.y - floorY;
            if (dy >= 0.45f && dy <= 1.95f) return 3;
        }

        // Check if covered by a building roof (+2.0m .. +9.8m) -> Indoor room!
        if (Physics.Raycast(new Vector3(wx, floorY + 0.45f, wz), Vector3.up, out RaycastHit roofHit, 9.5f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (roofHit.collider != null && roofHit.collider.name.IndexOf("Invisible", System.StringComparison.OrdinalIgnoreCase) < 0)
            {
                return 2;
            }
        }

        return 1;
    }

    private static Bounds ComputeArenaBounds(Map map)
    {
        bool init = false;
        Bounds b = new Bounds(Vector3.zero, new Vector3(64f, 18f, 64f));

        if (map != null && map.SpawnPoints != null)
        {
            for (int i = 0; i < map.SpawnPoints.Count; i++)
            {
                if (map.SpawnPoints[i] == null) continue;
                if (!init)
                {
                    b = new Bounds(map.SpawnPoints[i].position, Vector3.zero);
                    init = true;
                }
                else
                {
                    b.Encapsulate(map.SpawnPoints[i].position);
                }
            }
        }

        if (init)
        {
            b.Expand(new Vector3(44f, 22f, 44f));
            return b;
        }

        if (map != null)
        {
            Renderer[] rends = map.GetComponentsInChildren<Renderer>();
            for (int i = 0; i < rends.Length; i++)
            {
                if (rends[i] == null) continue;
                if (!init) { b = rends[i].bounds; init = true; }
                else b.Encapsulate(rends[i].bounds);
            }
        }

        b.extents = new Vector3(Mathf.Min(b.extents.x, 62f), Mathf.Min(b.extents.y, 20f), Mathf.Min(b.extents.z, 62f));
        return b;
    }
}
