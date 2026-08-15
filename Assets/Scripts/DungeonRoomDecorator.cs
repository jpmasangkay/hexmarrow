using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Tilemaps;
using UnityEngine.Rendering.Universal;

/// <summary>
/// DungeonRoomDecorator — Runtime procedural dungeon beautifier.
///
/// HOW TO USE:
///   1. Assign Wall, Floor, and FloorDetail tilemaps.
///   2. Assign Torch, Enemy, Spike, Coin prefabs.
///   3. Drag ALL sub-sprites from Atlas.png into the "Atlas Sprites" array
///      (select Atlas.png in Project, expand it, Ctrl+A all sub-sprites, drag).
///      Wall props (vases, candles) and floor props (bones, skulls, roots) are
///      auto-categorised and spawned at runtime — no prefabs needed.
///   4. Press Play.
///
/// ALGORITHMS:
///   • Perlin Noise   — Floor tile variety
///   • Poisson Disk   — Prop/torch placement (minimum spacing guaranteed)
///   • Zone Grid 3×3  — Enemy placement (outer zones only)
///   • Perlin Flicker — Per-torch Light2D animation (TorchLight.cs)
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

    [Tooltip("A SECOND floor tilemap layer placed above the main floor, used for detail tiles. Create this in the scene and assign here.")]
    public Tilemap floorDetailTilemap;

    [Header("Floor Detail Tiles (from Atlas)")]
    [Tooltip("Assign Floor_A, Floor_B, Floor_C, Floor_D tiles from Dungeon Tale Assets/Tiles.")]
    public TileBase[] floorDetailTiles;

    [Tooltip("Assign the Carpet Rule Tile from Assets/Tiles/Carpet.asset.")]
    public TileBase carpetTile;

    [Header("Prefabs")]
    [Tooltip("Torch prefab with Animator + SpriteRenderer.")]
    public GameObject torchPrefab;

    [Tooltip("Enemy prefab with Enemy.cs, Animator, SpriteRenderer.")]
    public GameObject enemyPrefab;

    [Tooltip("Spike prefab with Animator + SpriteRenderer.")]
    public GameObject spikePrefab;

    [Tooltip("Coin prefab with Coin.cs, Animator, SpriteRenderer.")]
    public GameObject coinPrefab;

    [Header("Atlas Sprites — Auto Prop Generation")]
    [Tooltip("Drag ALL sub-sprites from Atlas.png here (expand Atlas.png in Project window, " +
             "select all, drag onto this field). The system automatically categorises them:\n" +
             "• Wall props (placed at north-wall bases): Prop_Vase_*, Prop_Candles\n" +
             "• Floor props (scattered on open floor): Prop_Bone, Prop_Skull, Prop_Root_*, Prop_Env_I, Prop_Env_U\n" +
             "No prefabs needed — GameObjects are created at runtime from these sprites.")]
    public Sprite[] atlasSprites;

    [Header("Decoration Settings")]
    [Tooltip("Randomisation seed. 0 = random each run.")]
    public int seed = 0;

    [Range(0f, 1f)]
    [Tooltip("Perlin noise threshold for floor detail tiles. Higher = denser.")]
    public float floorDetailDensity = 0.45f;

    [Tooltip("Minimum world-unit distance between torches.")]
    public float torchMinDistance = 6.0f;

    [Tooltip("Minimum world-unit distance between wall props (vases, candles).")]
    public float wallPropMinDistance = 2.5f;

    [Tooltip("Minimum world-unit distance between floor props (bones, skulls).")]
    public float floorPropMinDistance = 2.2f;

    [Tooltip("Maximum enemies per room.")]
    [Range(1, 10)]
    public int maxEnemiesPerRoom = 3;

    [Tooltip("Maximum spike traps per room.")]
    [Range(0, 8)]
    public int maxSpikesPerRoom = 4;

    [Tooltip("Maximum coins per room.")]
    [Range(0, 10)]
    public int maxCoinsPerRoom = 4;

    [Header("Tutorial Room")]
    [Tooltip("Enable to treat the room nearest the spawn as a safe tutorial room (no enemies or spikes).")]
    public bool isTutorialScene = false;

    [Tooltip("Player spawn Transform for tutorial room detection. Leave null to use world origin (0,0).")]
    public Transform playerSpawnPoint;

    [Tooltip("Minimum guaranteed torches in the tutorial room.")]
    [Range(2, 8)]
    public int tutorialMinTorches = 4;

    [Tooltip("Warm ambient fill light colour for the tutorial room.")]
    public Color tutorialRoomLightColor = new Color(1f, 0.88f, 0.55f, 1f);

    [Tooltip("Intensity of the tutorial room's ambient fill light.")]
    [Range(0f, 1.5f)]
    public float tutorialRoomLightIntensity = 0.4f;

    [Header("Lighting")]
    [Tooltip("A Global Light 2D in the scene. If null, one is auto-created.")]
    public Light2D globalLight;

    [Tooltip("Ambient dungeon colour.")]
    public Color ambientColor = new Color(0.16f, 0.14f, 0.20f, 1f);

    [Tooltip("Global ambient intensity. Balanced for moody dungeon readable darkness.")]
    [Range(0f, 0.5f)]
    public float ambientIntensity = 0.22f;

    // ─────────────────────────────────────────────────────────────────────────
    //  Sprite name lists — auto-categorised from atlasSprites in Awake()
    // ─────────────────────────────────────────────────────────────────────────

    // Sprite names that make sense hugging a north-facing wall base
    private static readonly string[] k_WallPropNames =
    {
        "Prop_Vase_A", "Prop_Vase_B", "Prop_Vase_C", "Prop_Vase_E",
        "Prop_Candles"
    };

    // Sprite names that make sense scattered on open floor
    private static readonly string[] k_FloorPropNames =
    {
        "Prop_Bone", "Prop_Skull",
        "Prop_Root_A", "Prop_Root_B", "Prop_Root_E", "Prop_Root_K",
        "Prop_Env_I",   // barrel / pot
        "Prop_Env_U",   // log / debris
    };

    // ─────────────────────────────────────────────────────────────────────────
    //  Runtime State
    // ─────────────────────────────────────────────────────────────────────────

    private System.Random _rng;
    private Transform     _decorationRoot;
    private int           _tutorialRoomIndex = -1;

    // Filtered sprite lists populated from atlasSprites at runtime
    private readonly List<Sprite> _wallPropSprites  = new List<Sprite>();
    private readonly List<Sprite> _floorPropSprites = new List<Sprite>();

    // ─────────────────────────────────────────────────────────────────────────
    //  Unity Lifecycle
    // ─────────────────────────────────────────────────────────────────────────

    private void Awake()
    {
        int usedSeed = (seed == 0) ? Time.frameCount + System.Environment.TickCount : seed;
        _rng = new System.Random(usedSeed);

        _decorationRoot = new GameObject("--- Generated Decorations ---").transform;
        _decorationRoot.SetParent(transform);

        // Auto-categorise atlas sprites by name — no prefabs needed
        BuildPropListsFromAtlas();

        SetupGlobalLight();
        DecorateAll();
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Atlas Auto-Categorisation
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Filters atlasSprites into wall-prop and floor-prop buckets by sprite name.
    /// Called once in Awake — no prefab creation needed.
    /// </summary>
    private void BuildPropListsFromAtlas()
    {
        _wallPropSprites.Clear();
        _floorPropSprites.Clear();

        if (atlasSprites == null || atlasSprites.Length == 0)
        {
            Debug.LogWarning("[DungeonRoomDecorator] atlasSprites is empty — no decorative props will be placed. " +
                             "Drag all Atlas.png sub-sprites into the Atlas Sprites field.", this);
            return;
        }

        foreach (var sprite in atlasSprites)
        {
            if (sprite == null) continue;
            string n = sprite.name;
            if (n.Contains("Painting") || n.Contains("Frame") || n.Contains("Banner") || n.Contains("Web") || n.Contains("Vase") || n.Contains("Candles") || n.Contains("Shade"))
            {
                _wallPropSprites.Add(sprite);
            }
            else if (n.StartsWith("Prop_Env") || n.StartsWith("Prop_Bone") || n.StartsWith("Prop_Skull") || n.StartsWith("Prop_Root") || n.StartsWith("Prop_"))
            {
                _floorPropSprites.Add(sprite);
            }
        }

        Debug.Log($"[DungeonRoomDecorator] Auto-categorised: " +
                  $"{_wallPropSprites.Count} wall prop(s), {_floorPropSprites.Count} floor prop(s) " +
                  $"from {atlasSprites.Length} atlas sprite(s).");
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Public API
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>Re-runs decoration (clears previous decorations first).</summary>
    public void DecorateAll()
    {
        ClearDecorations();

        if (wallTilemap != null)
        {
            var wallCol = wallTilemap.GetComponent<TilemapCollider2D>();
            if (wallCol == null) wallCol = wallTilemap.gameObject.AddComponent<TilemapCollider2D>();

            var compCol = wallTilemap.GetComponent<CompositeCollider2D>();
            if (compCol == null)
            {
                compCol = wallTilemap.gameObject.AddComponent<CompositeCollider2D>();
                compCol.geometryType = CompositeCollider2D.GeometryType.Polygons;
                wallCol.compositeOperation = Collider2D.CompositeOperation.Merge;
            }
            var wallRb = wallTilemap.GetComponent<Rigidbody2D>();
            if (wallRb != null) wallRb.bodyType = RigidbodyType2D.Static;
        }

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

        if (isTutorialScene)
            _tutorialRoomIndex = FindTutorialRoomIndex(rooms);

        Debug.Log($"[DungeonRoomDecorator] Decorating {rooms.Count} room(s). Tutorial room index: {_tutorialRoomIndex}.");

        for (int i = 0; i < rooms.Count; i++)
        {
            bool isTutorial = (i == _tutorialRoomIndex);
            var  room       = rooms[i];

            PaintFloorDetail(room);
            PlaceCarpet(room);
            PlaceTorches(room, isTutorial);
            PlaceWallProps(room);
            PlaceFloorProps(room);

            if (!isTutorial)
            {
                PlaceEnemies(room);
                PlaceSpikes(room);
            }

            PlaceCoins(room);

            if (isTutorial)
                PlaceTutorialRoomLight(room);
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Room Detection — BFS flood-fill connected floor regions
    // ─────────────────────────────────────────────────────────────────────────

    private List<BoundsInt> DetectRooms()
    {
        var rooms   = new List<BoundsInt>();
        var visited = new HashSet<Vector3Int>();

        foreach (var pos in floorTilemap.cellBounds.allPositionsWithin)
        {
            if (!floorTilemap.HasTile(pos)) continue;
            if (visited.Contains(pos)) continue;

            var region = new List<Vector3Int>();
            var queue  = new Queue<Vector3Int>();
            queue.Enqueue(pos);
            visited.Add(pos);

            while (queue.Count > 0)
            {
                var cur = queue.Dequeue();
                region.Add(cur);

                Vector3Int[] neighbours = {
                    cur + Vector3Int.right, cur + Vector3Int.left,
                    cur + Vector3Int.up,    cur + Vector3Int.down
                };
                foreach (var n in neighbours)
                    if (!visited.Contains(n) && floorTilemap.HasTile(n))
                    { visited.Add(n); queue.Enqueue(n); }
            }

            if (region.Count >= 4)
            {
                int minX = int.MaxValue, minY = int.MaxValue;
                int maxX = int.MinValue, maxY = int.MinValue;
                foreach (var c in region)
                {
                    if (c.x < minX) minX = c.x; if (c.x > maxX) maxX = c.x;
                    if (c.y < minY) minY = c.y; if (c.y > maxY) maxY = c.y;
                }
                rooms.Add(new BoundsInt(minX, minY, 0, maxX - minX + 1, maxY - minY + 1, 1));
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

        // Filter out hazard block tiles (Floor Green, Floor Red)
        var safeTiles = System.Array.FindAll(floorDetailTiles, t => t != null && !t.name.Contains("Green") && !t.name.Contains("Red"));
        if (safeTiles.Length == 0) return;

        float offsetX = (float)(_rng.NextDouble() * 999);
        float offsetY = (float)(_rng.NextDouble() * 999);
        const float scale = 0.18f;

        foreach (var pos in room.allPositionsWithin)
        {
            if (!floorTilemap.HasTile(pos)) continue;
            if (IsWallAdjacent(pos)) continue;

            float noise = Mathf.PerlinNoise((pos.x + offsetX) * scale, (pos.y + offsetY) * scale);
            if (noise > (1f - floorDetailDensity))
            {
                float sel  = Mathf.PerlinNoise((pos.x + offsetX + 50) * scale * 2f, (pos.y + offsetY + 50) * scale * 2f);
                int   idx  = Mathf.Clamp(Mathf.FloorToInt(sel * safeTiles.Length), 0, safeTiles.Length - 1);
                floorDetailTilemap.SetTile(pos, safeTiles[idx]);
            }
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Carpet — centre strip in wide rooms
    // ─────────────────────────────────────────────────────────────────────────

    private void PlaceCarpet(BoundsInt room)
    {
        if (carpetTile == null || floorDetailTilemap == null) return;
        if (room.size.x < 7) return;

        int centreY     = room.yMin + room.size.y / 2;
        int carpetWidth = Mathf.Min(room.size.x - 2, 6);
        int startX      = room.xMin + (room.size.x - carpetWidth) / 2;

        for (int x = startX; x < startX + carpetWidth; x++)
        {
            var pos = new Vector3Int(x, centreY, 0);
            if (floorTilemap.HasTile(pos))
                floorDetailTilemap.SetTile(pos, carpetTile);
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Torches — Poisson Disk on north-wall-adjacent floor tiles
    // ─────────────────────────────────────────────────────────────────────────

    private void PlaceTorches(BoundsInt room, bool isTutorialRoom = false)
    {
        if (torchPrefab == null) return;

        var northWallCells = new List<Vector3Int>();
        foreach (var pos in room.allPositionsWithin)
        {
            if (!floorTilemap.HasTile(pos)) continue;
            if (wallTilemap != null && wallTilemap.HasTile(pos + Vector3Int.up))
                northWallCells.Add(pos);
        }
        if (northWallCells.Count == 0) return;

        float minDist = isTutorialRoom ? Mathf.Min(torchMinDistance, 2.2f) : torchMinDistance;

        var worldPos2D = new List<Vector2>();
        foreach (var c in northWallCells)
            worldPos2D.Add(floorTilemap.GetCellCenterWorld(c));

        var candidates = FilterByPoissonDisk(worldPos2D, minDist);

        int perimeterBudget = Mathf.Max(2, (room.size.x + room.size.y) / 3);
        int max = isTutorialRoom
            ? Mathf.Clamp(candidates.Count, tutorialMinTorches, candidates.Count)
            : Mathf.Min(candidates.Count, perimeterBudget);

        for (int i = 0; i < max && i < candidates.Count; i++)
        {
            float xJitter = (float)(_rng.NextDouble() - 0.5) * 0.12f;
            var   pos3D   = new Vector3(candidates[i].x + xJitter, candidates[i].y + 0.45f, 0f);
            var   torch   = Instantiate(torchPrefab, pos3D, Quaternion.identity, _decorationRoot);
            torch.name = isTutorialRoom ? "Torch_Tutorial" : "Torch";
            AddTorchLight(torch);
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Tutorial Room Ambient Light
    // ─────────────────────────────────────────────────────────────────────────

    private void PlaceTutorialRoomLight(BoundsInt room)
    {
        var centre = floorTilemap.GetCellCenterWorld(
            new Vector3Int(room.xMin + room.size.x / 2, room.yMin + room.size.y / 2, 0));

        var lightGO = new GameObject("TutorialRoomAmbientLight");
        lightGO.transform.SetParent(_decorationRoot);
        lightGO.transform.position = new Vector3(centre.x, centre.y, 0f);

        var light2D = lightGO.AddComponent<Light2D>();
        light2D.lightType             = Light2D.LightType.Point;
        light2D.pointLightOuterRadius = Mathf.Min(room.size.x, room.size.y) * 0.6f;
        light2D.pointLightInnerRadius = 0.4f;
        light2D.color                 = tutorialRoomLightColor;
        light2D.intensity             = tutorialRoomLightIntensity;
        light2D.shadowsEnabled        = false;
    }

    /// <summary>
    /// Ensures a torch has a Light2D + TorchLight.
    /// Intentionally does NOT set intensity/radius — TorchLight.Awake() owns those.
    /// </summary>
    private void AddTorchLight(GameObject torch)
    {
        var existing = torch.GetComponentInChildren<Light2D>();
        if (existing != null)
        {
            existing.lightType        = Light2D.LightType.Point;
            existing.color            = new Color(1f, 0.58f, 0.18f, 1f);
            existing.shadowsEnabled   = true;
            existing.shadowIntensity  = 0.6f;
            if (existing.GetComponent<TorchLight>() == null)
                existing.gameObject.AddComponent<TorchLight>();
            return;
        }

        var lightGO = new GameObject("TorchLight2D");
        lightGO.transform.SetParent(torch.transform, false);
        lightGO.transform.localPosition = new Vector3(0f, 0.25f, 0f);

        var l = lightGO.AddComponent<Light2D>();
        l.lightType       = Light2D.LightType.Point;
        l.color           = new Color(1f, 0.58f, 0.18f, 1f);
        l.shadowsEnabled  = true;
        l.shadowIntensity = 0.6f;

        lightGO.AddComponent<TorchLight>();
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Wall Props — auto-spawned at north-wall bases from atlas sprites
    // ─────────────────────────────────────────────────────────────────────────

    private readonly List<string> _recentPropNames = new List<string>();

    private void PlaceWallProps(BoundsInt room)
    {
        if (_wallPropSprites.Count == 0) return;

        var wallBaseCells = new List<Vector3Int>();
        foreach (var pos in room.allPositionsWithin)
        {
            if (!floorTilemap.HasTile(pos)) continue;
            if (IsWallAdjacent(pos))
                wallBaseCells.Add(pos);
        }
        if (wallBaseCells.Count == 0) return;

        var worldPos2D = new List<Vector2>();
        foreach (var c in wallBaseCells)
            worldPos2D.Add(floorTilemap.GetCellCenterWorld(c));

        var candidates = FilterByPoissonDisk(worldPos2D, wallPropMinDistance);
        int roomArea = room.size.x * room.size.y;
        // Density rule: 1 decor item per 6 to 8 floor tiles
        int targetCount = Mathf.Clamp(roomArea / 7, 2, 10);
        // 70% wall-hugging bias
        int wallCount = Mathf.Clamp(Mathf.RoundToInt(targetCount * 0.70f), 1, candidates.Count);

        for (int i = 0; i < wallCount && i < candidates.Count; i++)
        {
            var sprite = PickNoRepeatSprite(_wallPropSprites);
            float xJitter = (float)(_rng.NextDouble() - 0.5) * 0.15f;
            float yNudge = (float)(_rng.NextDouble() * 0.08);
            var pos3D = new Vector3(candidates[i].x + xJitter, candidates[i].y - yNudge, 0f);

            SpawnSpriteObject(sprite, pos3D, "WallProp_" + sprite.name);
        }
    }

    private void PlaceFloorProps(BoundsInt room)
    {
        if (_floorPropSprites.Count == 0) return;

        // Place Corner Clutter first (1 cluster per room corner)
        PlaceCornerClutter(room);

        var innerCells = GetInnerFloorCells(room, borderPadding: 1);
        if (innerCells.Count == 0) return;

        var worldPos2D = new List<Vector2>();
        foreach (var c in innerCells)
            worldPos2D.Add(floorTilemap.GetCellCenterWorld(c));

        var candidates = FilterByPoissonDisk(worldPos2D, floorPropMinDistance);
        int roomArea = room.size.x * room.size.y;
        int targetCount = Mathf.Clamp(roomArea / 7, 2, 10);
        int floorCount = Mathf.Clamp(Mathf.RoundToInt(targetCount * 0.30f), 1, candidates.Count);

        for (int i = 0; i < floorCount && i < candidates.Count; i++)
        {
            var sprite = PickNoRepeatSprite(_floorPropSprites);
            float xJitter = (float)(_rng.NextDouble() - 0.5) * 0.2f;
            float yJitter = (float)(_rng.NextDouble() - 0.5) * 0.2f;
            var pos3D = new Vector3(candidates[i].x + xJitter, candidates[i].y + yJitter, 0f);

            SpawnSpriteObject(sprite, pos3D, "FloorProp_" + sprite.name);
        }
    }

    private void PlaceCornerClutter(BoundsInt room)
    {
        if (_floorPropSprites.Count == 0) return;

        Vector3Int[] corners = {
            new Vector3Int(room.xMin + 1, room.yMin + 1, 0),
            new Vector3Int(room.xMax - 2, room.yMin + 1, 0),
            new Vector3Int(room.xMin + 1, room.yMax - 2, 0),
            new Vector3Int(room.xMax - 2, room.yMax - 2, 0)
        };

        foreach (var corner in corners)
        {
            if (floorTilemap.HasTile(corner))
            {
                var sprite = PickNoRepeatSprite(_floorPropSprites);
                var pos3D = floorTilemap.GetCellCenterWorld(corner);
                SpawnSpriteObject(sprite, pos3D, "CornerProp_" + sprite.name);
            }
        }
    }

    private Sprite PickNoRepeatSprite(List<Sprite> sprites)
    {
        if (sprites == null || sprites.Count == 0) return null;
        for (int attempt = 0; attempt < 10; attempt++)
        {
            var chosen = sprites[_rng.Next(0, sprites.Count)];
            if (!_recentPropNames.Contains(chosen.name))
            {
                _recentPropNames.Add(chosen.name);
                if (_recentPropNames.Count > 4) _recentPropNames.RemoveAt(0); // Rolling exclusion list of 4
                return chosen;
            }
        }
        return sprites[0];
    }

    /// <summary>
    /// Creates a minimal GameObject with a SpriteRenderer for an atlas sprite.
    /// Uses the sprite's PPU (pixels-per-unit = 16) so it renders at the correct tile scale.
    /// </summary>
    private void SpawnSpriteObject(Sprite sprite, Vector3 worldPos, string goName)
    {
        var go = new GameObject(goName);
        go.transform.SetParent(_decorationRoot);
        go.transform.position = worldPos;

        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        // Sort props above the floor but below characters (order 1)
        sr.sortingLayerName = "Default";
        sr.sortingOrder     = 1;

        if (sprite != null && (sprite.name.Contains("Vase") || sprite.name.Contains("Env") || sprite.name.Contains("Candles") || sprite.name.Contains("Pillar") || sprite.name.Contains("Statue")))
        {
            var col = go.AddComponent<CircleCollider2D>();
            col.radius = 0.3f;
            col.offset = new Vector2(0f, -0.15f);
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Enemies — 3×3 zones with fallback cell search
    // ─────────────────────────────────────────────────────────────────────────

    private void PlaceEnemies(BoundsInt room)
    {
        if (enemyPrefab == null) return;

        int zoneW = Mathf.Max(1, room.size.x / 3);
        int zoneH = Mathf.Max(1, room.size.y / 3);

        int[] outerZones = { 0, 1, 2, 3, 5, 6, 7, 8 };
        ShuffleArray(outerZones);

        int placed = 0;
        foreach (int zone in outerZones)
        {
            if (placed >= maxEnemiesPerRoom) break;

            int zx = zone % 3, zy = zone / 3;
            int cx = room.xMin + zx * zoneW + zoneW / 2;
            int cy = room.yMin + zy * zoneH + zoneH / 2;

            Vector3Int? cell = FindValidFloorCell(cx, cy, searchRadius: 2);
            if (!cell.HasValue) continue;

            var go = Instantiate(enemyPrefab, floorTilemap.GetCellCenterWorld(cell.Value),
                                 Quaternion.identity, _decorationRoot);
            go.name = "Enemy_Zone" + zone;
            placed++;
        }
    }

    private Vector3Int? FindValidFloorCell(int cx, int cy, int searchRadius)
    {
        for (int r = 0; r <= searchRadius; r++)
        for (int dx = -r; dx <= r; dx++)
        for (int dy = -r; dy <= r; dy++)
        {
            if (Mathf.Abs(dx) != r && Mathf.Abs(dy) != r) continue;
            var c = new Vector3Int(cx + dx, cy + dy, 0);
            if (floorTilemap.HasTile(c) && !IsWallAdjacent(c)) return c;
        }
        return null;
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Spikes — Continuous floor-aligned grid arrays
    // ─────────────────────────────────────────────────────────────────────────

    private void PlaceSpikes(BoundsInt room)
    {
        if (spikePrefab == null) return;

        var safeInner = GetInnerFloorCells(room, borderPadding: 2);
        if (safeInner.Count == 0) return;

        ShuffleList(safeInner);
        int targetStrips = Mathf.Min(maxSpikesPerRoom, safeInner.Count / 3 + 1);
        var placedCells  = new List<Vector3Int>();

        foreach (var startCell in safeInner)
        {
            if (placedCells.Count / 2 >= targetStrips) break;
            if (placedCells.Contains(startCell)) continue;

            bool tooClose = false;
            foreach (var p in placedCells)
                if (Mathf.Abs(startCell.x - p.x) + Mathf.Abs(startCell.y - p.y) < 3)
                { tooClose = true; break; }
            if (tooClose) continue;

            // Spawn continuous strip (1x2 or 1x3 grid cells)
            bool horizontal = (_rng.Next(2) == 0);
            int stripLength = _rng.Next(1, 3); // 2 to 3 tiles contiguous

            for (int s = 0; s <= stripLength; s++)
            {
                var targetCell = startCell + new Vector3Int(horizontal ? s : 0, horizontal ? 0 : s, 0);
                if (floorTilemap.HasTile(targetCell) && !IsWallAdjacent(targetCell) && !placedCells.Contains(targetCell))
                {
                    var go = Instantiate(spikePrefab, floorTilemap.GetCellCenterWorld(targetCell),
                                         Quaternion.identity, _decorationRoot);
                    go.name = "Spikes_Strip";
                    placedCells.Add(targetCell);
                }
            }
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Coins — spaced on inner floor
    // ─────────────────────────────────────────────────────────────────────────

    private void PlaceCoins(BoundsInt room)
    {
        if (coinPrefab == null) return;

        var innerCells = GetInnerFloorCells(room, borderPadding: 1);
        if (innerCells.Count == 0) return;

        ShuffleList(innerCells);
        int count       = Mathf.Min(maxCoinsPerRoom, innerCells.Count);
        var placedCells = new List<Vector3Int>();

        foreach (var cell in innerCells)
        {
            if (placedCells.Count >= count) break;
            bool tooClose = false;
            foreach (var p in placedCells)
                if (Mathf.Abs(cell.x - p.x) + Mathf.Abs(cell.y - p.y) < 2)
                { tooClose = true; break; }
            if (tooClose) continue;

            var pos = floorTilemap.GetCellCenterWorld(cell) + new Vector3(
                (float)(_rng.NextDouble() - 0.5) * 0.28f,
                (float)(_rng.NextDouble() - 0.5) * 0.28f, 0f);
            var go = Instantiate(coinPrefab, pos, Quaternion.identity, _decorationRoot);
            go.name = "Coin";
            placedCells.Add(cell);
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Global Lighting
    // ─────────────────────────────────────────────────────────────────────────

    private void SetupGlobalLight()
    {
        var existingGlobals = FindObjectsByType<Light2D>(FindObjectsInactive.Include)
            .Where(l => l.lightType == Light2D.LightType.Global || l.name.Contains("Global")).ToList();

        if (existingGlobals.Count > 1)
        {
            for (int i = 1; i < existingGlobals.Count; i++)
            {
                if (existingGlobals[i] != null && existingGlobals[i].gameObject != null)
                    DestroyImmediate(existingGlobals[i].gameObject);
            }
        }

        if (globalLight == null && existingGlobals.Count > 0)
            globalLight = existingGlobals[0];

        if (globalLight == null)
        {
            var go = new GameObject("GlobalDungeonLight");
            globalLight = go.AddComponent<Light2D>();
            globalLight.lightType = Light2D.LightType.Global;
        }
        globalLight.lightType = Light2D.LightType.Global;
        globalLight.color     = ambientColor;
        globalLight.intensity = ambientIntensity;
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Tutorial Room Detection
    // ─────────────────────────────────────────────────────────────────────────

    private int FindTutorialRoomIndex(List<BoundsInt> rooms)
    {
        Vector2 spawnWorld = playerSpawnPoint != null
            ? (Vector2)playerSpawnPoint.position
            : Vector2.zero;

        int   bestIndex = 0;
        float bestDist  = float.MaxValue;

        for (int i = 0; i < rooms.Count; i++)
        {
            var r = rooms[i];
            var centre = floorTilemap.GetCellCenterWorld(
                new Vector3Int(r.xMin + r.size.x / 2, r.yMin + r.size.y / 2, 0));
            float dist = Vector2.Distance(spawnWorld, centre);
            if (dist < bestDist) { bestDist = dist; bestIndex = i; }
        }

        Debug.Log($"[DungeonRoomDecorator] Tutorial room #{bestIndex} (spawn distance: {bestDist:F2} units).");
        return bestIndex;
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Helpers
    // ─────────────────────────────────────────────────────────────────────────

    private bool IsWallAdjacent(Vector3Int pos)
    {
        if (wallTilemap == null) return false;
        return wallTilemap.HasTile(pos + Vector3Int.up)   ||
               wallTilemap.HasTile(pos + Vector3Int.down) ||
               wallTilemap.HasTile(pos + Vector3Int.left) ||
               wallTilemap.HasTile(pos + Vector3Int.right);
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

    private List<Vector2> FilterByPoissonDisk(List<Vector2> candidates, float minDist)
    {
        var selected = new List<Vector2>();
        var shuffled = new List<Vector2>(candidates);
        ShuffleList(shuffled);

        foreach (var pt in shuffled)
        {
            bool valid = true;
            foreach (var s in selected)
                if (Vector2.Distance(pt, s) < minDist) { valid = false; break; }
            if (valid) selected.Add(pt);
        }
        return selected;
    }

    private void ClearDecorations()
    {
        if (floorDetailTilemap != null)
            floorDetailTilemap.ClearAllTiles();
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
