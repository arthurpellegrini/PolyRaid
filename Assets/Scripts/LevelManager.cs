using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

public class LevelManager : Manager<LevelManager>
{
    public static readonly string[] MapDisplayNames =
    {
        "1 · Zone d'Essai",
        "2 · Arène ESIEE",
        "3 · Plaine (Yassine)",
        "4 · Port Cargo"
    };

    public NetworkVariable<int> _currentMapId = new NetworkVariable<int>(
        3,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);

    [SerializeField] private Map _testPrefab;
    [SerializeField] private Map _esieeItPrefab;
    [SerializeField] private Map _yassinePrefab;
    [SerializeField] private Map _clementPrefab;

    private List<Map> allMapsPrefab;
    private Map _currentMap;
    private NetworkObject _currentMapNo;
    private List<Transform> _spawnTransforms;
    private int _randomSpawnNumber;
    private ArenaLightingMode _lastAppliedLightingMode = (ArenaLightingMode)(-1);

    public int CurrentMapIndex => Mathf.Clamp(_currentMapId.Value, 0, Mathf.Max(0, (allMapsPrefab?.Count ?? 1) - 1));
    public string CurrentMapName => CurrentMapIndex < MapDisplayNames.Length ? MapDisplayNames[CurrentMapIndex] : $"Map {CurrentMapIndex + 1}";

    protected override IEnumerator InitCoroutine()
    {
        RegisterMaps();
        yield break;
    }

    private void RegisterMaps()
    {
        allMapsPrefab = new List<Map>
        {
            _testPrefab,
            _esieeItPrefab,
            _yassinePrefab,
            _clementPrefab
        };
    }

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();
        if (allMapsPrefab == null || allMapsPrefab.Count == 0) RegisterMaps();

        _currentMapId.OnValueChanged += OnMapIdChanged;
        GameSettings.OnSettingsChanged += OnGameSettingsChanged;

        if (IsServer)
        {
            int requestedIndex = MenuManager.Instance != null
                ? Mathf.Clamp(MenuManager.Instance.GetInputMapId() - 1, 0, allMapsPrefab.Count - 1)
                : 3;
            _currentMapId.Value = requestedIndex;
            SpawnServerMap(requestedIndex);
        }

        UpdateSpawnTransforms();
        StartCoroutine(ApplyArenaLightingWhenReadyCoroutine());
    }

    public override void OnNetworkDespawn()
    {
        _currentMapId.OnValueChanged -= OnMapIdChanged;
        GameSettings.OnSettingsChanged -= OnGameSettingsChanged;
        _lastAppliedLightingMode = (ArenaLightingMode)(-1);
        ArenaLightingDirector.RestoreMenuLighting();
        MinimapRadarSystem.ClearAll();
        CleanupLocalMapReference();
        base.OnNetworkDespawn();
    }

    private void OnGameSettingsChanged()
    {
        if (!IsSpawned) return;
        if (GameSettings.LightingMode != _lastAppliedLightingMode)
        {
            ApplyLightingToCurrentArena();
        }
    }

    private IEnumerator ApplyArenaLightingWhenReadyCoroutine()
    {
        // Wait up to a few frames on clients if replicated Map NetworkObject arrives slightly after LevelManager
        for (int i = 0; i < 20; i++)
        {
            Map active = _currentMap != null ? _currentMap : FindAnyObjectByType<Map>();
            if (active != null)
            {
                _currentMap = active;
                UpdateSpawnTransforms();
                ApplyLightingToCurrentArena();
                MinimapRadarSystem.BakeArenaBlueprint(active);
                yield break;
            }
            yield return null;
        }
        ApplyLightingToCurrentArena();
    }

    private void ApplyLightingToCurrentArena()
    {
        Map active = _currentMap != null ? _currentMap : FindAnyObjectByType<Map>();
        _lastAppliedLightingMode = GameSettings.LightingMode;
        ArenaLightingDirector.ApplyToArena(active);
    }

    private void OnMapIdChanged(int previousValue, int newValue)
    {
        UpdateSpawnTransforms();
    }

    private void SpawnServerMap(int mapIndex)
    {
        DespawnServerMap();

        if (allMapsPrefab == null || mapIndex < 0 || mapIndex >= allMapsPrefab.Count) return;
        Map prefab = allMapsPrefab[mapIndex];
        if (prefab == null)
        {
            // Fallback to first non-null map prefab
            prefab = allMapsPrefab.Find(m => m != null);
        }
        if (prefab == null) return;

        _currentMap = Instantiate(prefab, Vector3.zero, Quaternion.identity);
        _currentMapNo = _currentMap.GetComponent<NetworkObject>();
        if (_currentMapNo != null && !_currentMapNo.IsSpawned)
        {
            _currentMapNo.Spawn();
        }
    }

    private void DespawnServerMap()
    {
        if (_currentMapNo != null && _currentMapNo.IsSpawned && IsServer)
        {
            _currentMapNo.Despawn(true);
        }
        else if (_currentMap != null)
        {
            Destroy(_currentMap.gameObject);
        }

        _currentMap = null;
        _currentMapNo = null;
    }

    private void CleanupLocalMapReference()
    {
        if (_currentMap != null && (_currentMapNo == null || !_currentMapNo.IsSpawned))
        {
            Destroy(_currentMap.gameObject);
        }
        _currentMap = null;
        _currentMapNo = null;
    }

    public void RandomizeSpawnPoints()
    {
        _randomSpawnNumber = Random.Range(0, 65536);
    }

    public Transform GetRandomSpawn()
    {
        ulong localNetObjId = ulong.MaxValue;
        if (NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClient != null && NetworkManager.Singleton.LocalClient.PlayerObject != null)
        {
            localNetObjId = NetworkManager.Singleton.LocalClient.PlayerObject.NetworkObjectId;
        }
        return GetBestSpawnPoint(localNetObjId);
    }

    public IReadOnlyList<Transform> ActiveSpawnPoints
    {
        get
        {
            if (_spawnTransforms == null || _spawnTransforms.Count == 0) UpdateSpawnTransforms();
            return _spawnTransforms;
        }
    }

    /// <summary>
    /// Selects the spawn point farthest from all living participants (humans and bots) to prevent spawn-killing.
    /// </summary>
    public Transform GetBestSpawnPoint(ulong excludeNetObjectId)
    {
        if (_spawnTransforms == null || _spawnTransforms.Count == 0)
        {
            UpdateSpawnTransforms();
        }

        if (_spawnTransforms == null || _spawnTransforms.Count == 0)
        {
            return transform;
        }

        List<Vector3> enemyPositions = new List<Vector3>();
        PlayerNetworkHealth[] allParticipants = FindObjectsByType<PlayerNetworkHealth>();
        for (int i = 0; i < allParticipants.Length; i++)
        {
            PlayerNetworkHealth hp = allParticipants[i];
            if (hp == null || !hp.IsSpawned || hp.IsPlayerDead) continue;
            if (hp.NetworkObjectId == excludeNetObjectId) continue;
            enemyPositions.Add(hp.transform.position);
        }

        if (enemyPositions.Count == 0)
        {
            RandomizeSpawnPoints();
            Transform pick = _spawnTransforms[_randomSpawnNumber % _spawnTransforms.Count];
            return pick != null ? pick : transform;
        }

        Transform bestSpawn = null;
        float bestMinDistSq = -1f;
        int offset = Random.Range(0, _spawnTransforms.Count);

        for (int i = 0; i < _spawnTransforms.Count; i++)
        {
            Transform candidate = _spawnTransforms[(i + offset) % _spawnTransforms.Count];
            if (candidate == null) continue;

            float minEnemyDistSq = float.MaxValue;
            for (int e = 0; e < enemyPositions.Count; e++)
            {
                float dSq = (candidate.position - enemyPositions[e]).sqrMagnitude;
                if (dSq < minEnemyDistSq) minEnemyDistSq = dSq;
            }

            if (minEnemyDistSq > bestMinDistSq)
            {
                bestMinDistSq = minEnemyDistSq;
                bestSpawn = candidate;
            }
        }

        return bestSpawn != null ? bestSpawn : transform;
    }

    public void UpdateSpawnTransforms()
    {
        if (allMapsPrefab == null || allMapsPrefab.Count == 0) RegisterMaps();

        // Prefer scene-spawned Map instance so world-space transforms are accurate
        Map activeMap = _currentMap != null ? _currentMap : FindAnyObjectByType<Map>();
        if (activeMap != null && activeMap.SpawnPoints != null && activeMap.SpawnPoints.Count > 0)
        {
            _spawnTransforms = activeMap.SpawnPoints;
            return;
        }

        int idx = CurrentMapIndex;
        if (allMapsPrefab != null && idx >= 0 && idx < allMapsPrefab.Count && allMapsPrefab[idx] != null)
        {
            _spawnTransforms = allMapsPrefab[idx].SpawnPoints;
        }
    }

    protected override void GameMainMenu(GameMainMenuEvent e)
    {
        _lastAppliedLightingMode = (ArenaLightingMode)(-1);
        ArenaLightingDirector.RestoreMenuLighting();
        DespawnServerMap();
    }
}
