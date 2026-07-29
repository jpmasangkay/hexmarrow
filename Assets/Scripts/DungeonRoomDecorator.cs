using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;
using UnityEngine.Rendering.Universal;

/// <summary>
/// DungeonRoomDecorator — Runtime procedural dungeon beautifier.
///
/// HOW TO USE:
///   1. Create an empty GameObject in your scene and name it "RoomManager".
///   2. Add this component to it.
///   3. Fill in all Inspector references (tilemaps, prefabs, tiles).
///   4. Press Play — the room is decorated automatically.
///
/// ALGORITHMS USED:
///   • Perlin Noise    — Floor tile variety (clusters naturally, not random chaos)
///   • Poisson Disk    — Prop/torch placement (guaranteed minimum spacing)
///   • Zone Grid 3×3   — Enemy/spike placement (outer zones only, safe from spawn)
///   • Perlin Flicker  — Per-torch Light2D intensity animation (see TorchLight.cs)
/// </summary>
public class DungeonRoomDecorator : MonoBehaviour
{
    // ─────────────────────────────────────────────────────────────────────────
    //  Inspector References
    // ─────────────────────────────────────────────────────────────────────────

    [Header("Tilemaps — assign from the scene hierarchy")]
    [Tooltip("The primary Wall tilemap layer (used to detect room boundaries).")]
    public Tilemap wallTilemap;

    [Tooltip("The primary Floor tilemap (already painted with Floor Wood Rule Tile).")]
    public Tilemap floorTilemap;

    [Tooltip("A SECOND floor tilemap layer placed above the main floor, used for detail tiles (Floor_A/B/C/D). Create this in the scene and assign here.")]
    public Tilemap floorDetailTilemap;

    [Header("Floor Detail Tiles (from Atlas)")]
    [Tooltip("Assign Floor_A, Floor_B, Floor_C, Floor_D tiles from the Dungeon Tale Assets/Tiles folder.")]
    public TileBase[] floorDetailTiles;

    [Tooltip("Assign the Carpet Rule Tile from Assets/Tiles/Carpet.asset.")]
    public TileBase carpetTile;

    [Header("Prefabs")]
    [Tooltip("Torch prefab — must have an Animator + SpriteRenderer already set up from Torch.ase.")]
    public GameObject torchPrefab;

    [Tooltip("Enemy prefab — must have Enemy.cs, Animator, and SpriteRenderer.")]
    public GameObject enemyPrefab;

    [Tooltip("Spike prefab — must have an Animator + SpriteRenderer from Spikes.ase.")]
    public GameObject spikePrefab;

    [Tooltip("Coin prefab — must have Coin.cs, Animator, and SpriteRenderer.")]
    public GameObject coinPrefab;

    [Tooltip("Optional vase/prop prefabs to scatter for visual variety.")]
    public GameObject[] propPrefabs;

    [Header("Decoration Settings")]
    [Tooltip("Randomisation seed. 0 = use current frame count (different each run).")]
    public int seed = 0;

    [Range(0f, 1f)]
    [Tooltip("Probability threshold for Perlin noise to place a floor detail tile. Higher = denser detail.")]
    public float floorDetailDensity = 0.45f;

    [Tooltip("Minimum world-unit distance between torches.")]
    public float torchMinDistance = 3.5f;

    [Tooltip("Minimum world-unit distance between props/vases.")]
    public float propMinDistance = 2.0f;

    [Tooltip("Maximum number of enemies spawned per room segment.")]
    [Range(1, 10)]
    public int maxEnemiesPerRoom = 3;

    [Tooltip("Maximum number of spike traps placed per room.")]
    [Range(0, 8)]
    public int maxSpikesPerRoom = 4;

    [Tooltip("Maximum coins scattered per room.")]
    [Range(0, 10)]
    public int maxCoinsPerRoom = 4;

    [Header("Lighting")]
    [Tooltip("A Global Light 2D in the scene for ambient dungeon darkness. If null, one is auto-created.")]
    public Light2D globalLight;

    [Tooltip("Ambient dungeon colour — deep warm-shadow for atmosphere.")]
    public Color ambientColor = new Color(0.12f, 0.09f, 0.06f, 1f);

    [Tooltip("Global ambient intensity (0 = pitch black, 1 = fully lit).")]
    [Range(0f, 1f)]
    public float ambientIntensity = 0.10f;

    // ─────────────────────────────────────────────────────────────────────────
    //  Runtime State
    // ─────────────────────────────────────────────────────────────────────────

    private System.Random _rng;
    private Transform _decorationRoot;

    // ─────────────────────────────────────────────────────────────────────────
    //  Unity Lifecycle
    // ─────────────────────────────────────────────────────────────────────────

    private void Awake()
    {
        int usedSeed = (seed == 0) ? Time.frameCount + System.Environment.TickCount : seed;
        _rng = new System.Random(usedSeed);

        // Create a clean parent object so all generated objects are organised
        _decorationRoot = new GameObject("--- Generated Decorations ---").transform;
        _decorationRoot.SetParent(transform);

        SetupGlobalLight();
        DecorateAll();
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Public API
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>Call this to re-run decoration (clears previous decorations first).</summary>
    public void DecorateAll()
    {
        ClearDecorations();

        if (floorTilemap == null)
        {
            Debug.LogError("[DungeonRoomDecorator] floorTilemap is not assigned!", this);
            return;
        }

        List<BoundsInt> rooms = DetectRooms();

        if (rooms.Count == 0)
        {
            Debug.LogWarning("[DungeonRoomDecorator] No rooms detected. Make sure the Floor tilemap is painted.", this);
            return;
        }

        Debug.Log($"[DungeonRoomDecorator] Found {rooms.Count} room(s). Decorating...");

        foreach (var room in rooms)
        {
            PaintFloorDetail(room);
            PlaceCarpet(room);
            PlaceTorches(room);
            PlaceProps(room);
            PlaceEnemies(room);
            PlaceSpikes(room);
            PlaceCoins(room);
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Room Detection — flood-fill connected regions of floor tiles
    // ─────────────────────────────────────────────────────────────────────────

    private List<BoundsInt> DetectRooms()
    {
        var rooms = new List<BoundsInt>();
        var visited = new HashSet<Vector3Int>();

        BoundsInt mapBounds = floorTilemap.cellBounds;

        foreach (var pos in floorTilemap.cellBounds.allPositionsWithin)
        {
            if (!floorTilemap.HasTile(pos)) continue;
            if (visited.Contains(pos)) continue;

            // BFS flood fill
            var region = new List<Vector3Int>();
            var queue = new Queue<Vector3Int>();
            queue.Enqueue(pos);
            visited.Add(pos);

            while (queue.Count > 0)
            {
                var cur = queue.Dequeue();
                region.Add(cur);

                Vector3Int[] neighbours = {
                    cur + Vector3Int.right,
                    cur + Vector3Int.left,
                    cur + Vector3Int.up,
                    cur + Vector3Int.down
                };

                foreach (var n in neighbours)
                {
                    if (!visited.Contains(n) && floorTilemap.HasTile(n))
                    {
                        visited.Add(n);
                        queue.Enqueue(n);
                    }
                }
            }

            // Build AABB for this region
            if (region.Count >= 4)
            {
                int minX = int.MaxValue, minY = int.MaxValue;
                int maxX = int.MinValue, maxY = int.MinValue;
                foreach (var c in region)
                {
                    if (c.x < minX) minX = c.x;
                    if (c.x > maxX) maxX = c.x;
                    if (c.y < minY) minY = c.y;
                    if (c.y > maxY) maxY = c.y;
                }
                var bounds = new BoundsInt(minX, minY, 0, maxX - minX + 1, maxY - minY + 1, 1);
                rooms.Add(bounds);
            }
        }

        return rooms;
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Floor Detail — Perlin Noise tile variety
    // ─────────────────────────────────────────────────────────────────────────

    private void PaintFloorDetail(BoundsInt room)
    {
        if (floorDetailTilemap == null || floorDetailTiles == null || floorDetailTiles.Length == 0)
            return;

        float offsetX = (float)(_rng.NextDouble() * 999);
        float offsetY = (float)(_rng.NextDouble() * 999);
        float scale = 0.18f; // controls cluster size — lower = larger patches

        foreach (var pos in room.allPositionsWithin)
        {
            if (!floorTilemap.HasTile(pos)) continue;
            if (IsWallAdjacent(pos)) continue; // don't clutter wall edges

            float noise = Mathf.PerlinNoise(
                (pos.x + offsetX) * scale,
                (pos.y + offsetY) * scale);

            if (noise > (1f - floorDetailDensity))
            {
                // Pick detail tile variant based on a second noise layer
                float selector = Mathf.PerlinNoise(
                    (pos.x + offsetX + 50) * scale * 2f,
                    (pos.y + offsetY + 50) * scale * 2f);
                int tileIdx = Mathf.FloorToInt(selector * floorDetailTiles.Length);
                tileIdx = Mathf.Clamp(tileIdx, 0, floorDetailTiles.Length - 1);

                floorDetailTilemap.SetTile(pos, floorDetailTiles[tileIdx]);
            }
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Carpet — horizontal strip across room centre for large rooms
    // ─────────────────────────────────────────────────────────────────────────

    private void PlaceCarpet(BoundsInt room)
    {
        if (carpetTile == null || floorDetailTilemap == null) return;
        if (room.size.x < 7) return; // only in wider rooms

        int centreY = room.yMin + room.size.y / 2;
        int carpetWidth = Mathf.Min(room.size.x - 2, 6);
        int startX = room.xMin + (room.size.x - carpetWidth) / 2;

        for (int x = startX; x < startX + carpetWidth; x++)
        {
            var pos = new Vector3Int(x, centreY, 0);
            if (floorTilemap.HasTile(pos))
                floorDetailTilemap.SetTile(pos, carpetTile);
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Torches — Poisson Disk on wall-adjacent floor tiles
    // ─────────────────────────────────────────────────────────────────────────

    private void PlaceTorches(BoundsInt room)
    {
        if (torchPrefab == null) return;

        // Collect valid wall-adjacent floor tiles
        var wallAdjacentCells = new List<Vector3Int>();
        foreach (var pos in room.allPositionsWithin)
        {
            if (!floorTilemap.HasTile(pos)) continue;
            if (IsWallAdjacent(pos)) wallAdjacentCells.Add(pos);
        }

        if (wallAdjacentCells.Count == 0) return;

        // Convert to world positions and run Poisson Disk
        var worldPositions = new List<Vector2>();
        foreach (var c in wallAdjacentCells)
            worldPositions.Add(floorTilemap.GetCellCenterWorld(c));

        var candidates = FilterByPoissonDisk(worldPositions, torchMinDistance);
        int max = Mathf.Min(candidates.Count, Mathf.Max(2, room.size.x + room.size.y));

        for (int i = 0; i < max && i < candidates.Count; i++)
        {
            var worldPos = new Vector3(candidates[i].x, candidates[i].y, 0f);
            var torch = Instantiate(torchPrefab, worldPos, Quaternion.identity, _decorationRoot);
            torch.name = "Torch";
            AddTorchLight(torch);
        }
    }

    /// <summary>
    /// Dynamically adds a Light2D + TorchLight component to a spawned torch.
    /// This works even if the prefab doesn't already have a light.
    /// </summary>
    private void AddTorchLight(GameObject torch)
    {
        // Look for existing Light2D on any child first
        var existingLight = torch.GetComponentInChildren<Light2D>();
        if (existingLight != null)
        {
            // Configure the existing light for atmosphere before TorchLight takes over
            existingLight.lightType        = Light2D.LightType.Point;
            existingLight.pointLightOuterRadius = 5.5f;
            existingLight.pointLightInnerRadius = 0f;
            existingLight.intensity        = 1.4f;
            existingLight.color            = new Color(1f, 0.68f, 0.18f, 1f);
            existingLight.shadowsEnabled   = true;
            existingLight.shadowIntensity  = 0.75f;
            if (existingLight.GetComponent<TorchLight>() == null)
                existingLight.gameObject.AddComponent<TorchLight>();
            return;
        }

        // Create a new child GameObject with Light2D
        var lightGO = new GameObject("TorchLight2D");
        lightGO.transform.SetParent(torch.transform, false);
        lightGO.transform.localPosition = new Vector3(0f, 0.3f, 0f);

        var light2D = lightGO.AddComponent<Light2D>();
        light2D.lightType               = Light2D.LightType.Point;
        light2D.pointLightOuterRadius   = 5.5f;
        light2D.pointLightInnerRadius   = 0f;
        light2D.intensity               = 1.4f;
        light2D.color                   = new Color(1f, 0.68f, 0.18f, 1f);
        light2D.shadowsEnabled          = true;
        light2D.shadowIntensity         = 0.75f;

        lightGO.AddComponent<TorchLight>();
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Props (vases, debris) — Poisson Disk on inner floor tiles
    // ─────────────────────────────────────────────────────────────────────────

    private void PlaceProps(BoundsInt room)
    {
        if (propPrefabs == null || propPrefabs.Length == 0) return;

        var innerCells = GetInnerFloorCells(room, borderPadding: 1);
        if (innerCells.Count == 0) return;

        var worldPositions = new List<Vector2>();
        foreach (var c in innerCells)
            worldPositions.Add(floorTilemap.GetCellCenterWorld(c));

        var candidates = FilterByPoissonDisk(worldPositions, propMinDistance);
        int count = Mathf.Min(candidates.Count, _rng.Next(1, 4));

        for (int i = 0; i < count; i++)
        {
            var prefab = propPrefabs[_rng.Next(0, propPrefabs.Length)];
            if (prefab == null) continue;
            var worldPos = new Vector3(candidates[i].x, candidates[i].y, 0f);
            var prop = Instantiate(prefab, worldPos, Quaternion.identity, _decorationRoot);
            prop.name = "Prop_" + prefab.name;
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Enemies — 3×3 zone grid, outer zones only, avoid spawn point
    // ─────────────────────────────────────────────────────────────────────────

    private void PlaceEnemies(BoundsInt room)
    {
        if (enemyPrefab == null) return;

        int zoneW = Mathf.Max(1, room.size.x / 3);
        int zoneH = Mathf.Max(1, room.size.y / 3);

        // Outer 8 zones indices: all except the centre (index 4)
        int[] outerZones = { 0, 1, 2, 3, 5, 6, 7, 8 };

        int placed = 0;
        // Shuffle outer zones
        ShuffleArray(outerZones);

        foreach (int zone in outerZones)
        {
            if (placed >= maxEnemiesPerRoom) break;

            int zx = zone % 3;
            int zy = zone / 3;

            int cellX = room.xMin + zx * zoneW + zoneW / 2;
            int cellY = room.yMin + zy * zoneH + zoneH / 2;
            var cellPos = new Vector3Int(cellX, cellY, 0);

            if (!floorTilemap.HasTile(cellPos)) continue;
            if (IsWallAdjacent(cellPos)) continue;

            var worldPos = floorTilemap.GetCellCenterWorld(cellPos);
            var enemy = Instantiate(enemyPrefab, worldPos, Quaternion.identity, _decorationRoot);
            enemy.name = "Enemy_Zone" + zone;
            placed++;
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Spikes — floor tiles not adjacent to walls, random scatter
    // ─────────────────────────────────────────────────────────────────────────

    private void PlaceSpikes(BoundsInt room)
    {
        if (spikePrefab == null) return;

        var safeInner = GetInnerFloorCells(room, borderPadding: 2);
        if (safeInner.Count == 0) return;

        ShuffleList(safeInner);
        int count = Mathf.Min(maxSpikesPerRoom, safeInner.Count);

        // Space spikes at least 2 cells apart
        var placed = new List<Vector3Int>();
        foreach (var cell in safeInner)
        {
            if (placed.Count >= count) break;
            bool tooClose = false;
            foreach (var p in placed)
                if (Mathf.Abs(cell.x - p.x) + Mathf.Abs(cell.y - p.y) < 3)
                { tooClose = true; break; }
            if (tooClose) continue;

            var worldPos = floorTilemap.GetCellCenterWorld(cell);
            var spike = Instantiate(spikePrefab, worldPos, Quaternion.identity, _decorationRoot);
            spike.name = "Spikes";
            placed.Add(cell);
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Coins — scattered near room centre
    // ─────────────────────────────────────────────────────────────────────────

    private void PlaceCoins(BoundsInt room)
    {
        if (coinPrefab == null) return;

        var innerCells = GetInnerFloorCells(room, borderPadding: 1);
        if (innerCells.Count == 0) return;

        ShuffleList(innerCells);
        int count = Mathf.Min(maxCoinsPerRoom, innerCells.Count);

        for (int i = 0; i < count; i++)
        {
            var worldPos = floorTilemap.GetCellCenterWorld(innerCells[i]);
            // Slight random offset so coins don't sit perfectly centred
            worldPos += new Vector3((float)(_rng.NextDouble() - 0.5) * 0.3f,
                                    (float)(_rng.NextDouble() - 0.5) * 0.3f, 0f);
            var coin = Instantiate(coinPrefab, worldPos, Quaternion.identity, _decorationRoot);
            coin.name = "Coin";
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Global Lighting Setup
    // ─────────────────────────────────────────────────────────────────────────

    private void SetupGlobalLight()
    {
        if (globalLight == null)
        {
            // Auto-create a global light
            var go = new GameObject("GlobalDungeonLight");
            globalLight = go.AddComponent<Light2D>();
            globalLight.lightType = Light2D.LightType.Global;
        }

        globalLight.lightType = Light2D.LightType.Global;
        globalLight.color = ambientColor;
        globalLight.intensity = ambientIntensity;
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Helper Utilities
    // ─────────────────────────────────────────────────────────────────────────

    private bool IsWallAdjacent(Vector3Int pos)
    {
        if (wallTilemap == null) return false;
        Vector3Int[] dirs = {
            Vector3Int.up, Vector3Int.down, Vector3Int.left, Vector3Int.right
        };
        foreach (var d in dirs)
            if (wallTilemap.HasTile(pos + d))
                return true;
        return false;
    }

    private List<Vector3Int> GetInnerFloorCells(BoundsInt room, int borderPadding)
    {
        var result = new List<Vector3Int>();
        foreach (var pos in room.allPositionsWithin)
        {
            if (pos.x < room.xMin + borderPadding || pos.x > room.xMax - borderPadding) continue;
            if (pos.y < room.yMin + borderPadding || pos.y > room.yMax - borderPadding) continue;
            if (!floorTilemap.HasTile(pos)) continue;
            if (IsWallAdjacent(pos)) continue;
            result.Add(pos);
        }
        return result;
    }

    /// <summary>
    /// Given a flat list of world positions, return a Poisson-disk filtered subset.
    /// </summary>
    private List<Vector2> FilterByPoissonDisk(List<Vector2> candidates, float minDist)
    {
        var selected = new List<Vector2>();
        // Shuffle so we don't always pick in list order
        var shuffled = new List<Vector2>(candidates);
        ShuffleList(shuffled);

        foreach (var pt in shuffled)
        {
            bool valid = true;
            foreach (var s in selected)
            {
                if (Vector2.Distance(pt, s) < minDist)
                { valid = false; break; }
            }
            if (valid) selected.Add(pt);
        }
        return selected;
    }

    private void ClearDecorations()
    {
        // Clear generated tiles from detail tilemap
        if (floorDetailTilemap != null)
            floorDetailTilemap.ClearAllTiles();

        // Destroy all generated GameObjects
        if (_decorationRoot != null)
            foreach (Transform child in _decorationRoot)
                Destroy(child.gameObject);
    }

    private void ShuffleArray<T>(T[] array)
    {
        for (int i = array.Length - 1; i > 0; i--)
        {
            int j = _rng.Next(0, i + 1);
            (array[i], array[j]) = (array[j], array[i]);
        }
    }

    private void ShuffleList<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = _rng.Next(0, i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }
}
