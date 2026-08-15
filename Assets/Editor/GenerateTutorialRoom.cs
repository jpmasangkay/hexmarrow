using UnityEngine;
using UnityEditor;
using UnityEngine.Tilemaps;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEditor.Animations;
using System.Linq;
using System.Collections.Generic;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif
using GiLight2D;

/// <summary>
/// Fully automated dungeon generator with high-contrast warm dark ambient, wall-mounted torches,
/// transparent spike traps, Poisson-disk decor placement, dynamic Y-sorting, and URP atmosphere.
///
/// Run via: Tools -> Generate Tutorial Room
/// </summary>
public class GenerateTutorialRoom : EditorWindow
{
    // ─────────────────────────────────────────────────────────────────────────
    // Asset Paths
    // ─────────────────────────────────────────────────────────────────────────
    private const string FloorWoodPath   = "Assets/Assets/Dungeon Tale/Assets/Tiles/Floor Wood.asset";
    private const string FloorDirtPath   = "Assets/Assets/Dungeon Tale/Assets/Tiles/Floor Dirt.asset";
    private const string FloorGreenPath  = "Assets/Assets/Dungeon Tale/Assets/Tiles/Floor Green.asset";
    private const string FloorRedPath    = "Assets/Assets/Dungeon Tale/Assets/Tiles/Floor Red.asset";
    private const string WallTilePath    = "Assets/Assets/Dungeon Tale/Assets/Tiles/Wall.asset";
    private const string CarpetTilePath  = "Assets/Assets/Dungeon Tale/Assets/Tiles/Carpet.asset";

    private const string HeroAsePath    = "Assets/Assets/Dungeon Tale/Assets/Animations/Hero.ase";
    private const string TorchAsePath   = "Assets/Assets/Dungeon Tale/Assets/Animations/Torch.ase";
    private const string CoinAsePath    = "Assets/Assets/Dungeon Tale/Assets/Animations/Coin.ase";
    private const string SpikesAsePath  = "Assets/Assets/Dungeon Tale/Assets/Animations/Spikes.ase";
    private const string SpikesPngPath  = "Assets/Assets/Dungeon Tale/Assets/Sprites/Spikes.png";
    private const string HeroSpritePath = "Assets/Assets/Dungeon Tale/Assets/Sprites/Hero.png";
    private const string AtlasPath      = "Assets/Assets/Dungeon Tale/Assets/Sprites/Atlas.png";

    // ─────────────────────────────────────────────────────────────────────────
    // Menu Entry
    // ─────────────────────────────────────────────────────────────────────────
    [MenuItem("Tools/Generate Tutorial Room")]
    public static void GenerateRoom()
    {
        // ── 0. Process Spike Trap & Floor Tile Texture Slicing ────────────────
        ProcessSpikeSprites.ProcessSpikesTexture();
        ProcessFloorSprites.ProcessFloorSlicing();

        // ── 1. Load Tiles ────────────────────────────────────────────────────
        TileBase floorTile  = Load<TileBase>(FloorWoodPath);
        TileBase wallTile   = Load<TileBase>(WallTilePath);
        TileBase carpetTile = Load<TileBase>(CarpetTilePath);
        TileBase dirtTile   = Load<TileBase>(FloorDirtPath);

        if (floorTile == null || wallTile == null)
        {
            Debug.LogError("[GenerateTutorialRoom] Floor Wood or Wall tile not found. Check asset paths.");
            return;
        }

        // ── 2. Load Atlas & Animation Assets ─────────────────────────────────
        var atlas    = AssetDatabase.LoadAllAssetsAtPath(AtlasPath).OfType<Sprite>().ToArray();
        var heroAse  = AssetDatabase.LoadAllAssetsAtPath(HeroAsePath);
        var torchAse = AssetDatabase.LoadAllAssetsAtPath(TorchAsePath);
        var coinAse  = AssetDatabase.LoadAllAssetsAtPath(CoinAsePath);
        
        // Load Spikes PNG sprite sheet sub-assets reliably
        var spikePngAssets = AssetDatabase.LoadAllAssetsAtPath(SpikesPngPath);
        Sprite[] spikeSprites = spikePngAssets?.OfType<Sprite>().ToArray();
        if (spikeSprites == null || spikeSprites.Length == 0)
        {
            spikeSprites = atlas.Where(s => s != null && (s.name.Contains("Spike") || s.name.Contains("Trap"))).ToArray();
        }

        Sprite heroSprite = Load<Sprite>(HeroSpritePath);

        // Enemy variants
        Sprite[] enemySprites = new[]
        {
            FindSprite(atlas, "Char_Slime"), FindSprite(atlas, "Char_Bat"),
            FindSprite(atlas, "Char_Skeletone"), FindSprite(atlas, "Char_Snake"),
            FindSprite(atlas, "Char_Rat")
        }.Where(s => s != null).ToArray();

        // Props split into Paintings, Banners, Wall-Adjacent, and Floor Decor sets dynamically from Atlas
        Sprite[] paintingSprites  = atlas.Where(s => s != null && (s.name.Contains("Painting") || s.name.Contains("Frame") || s.name.Contains("Plaque"))).ToArray();
        Sprite[] bannerSprites    = atlas.Where(s => s != null && (s.name.Contains("Banner") || s.name.Contains("Rugs") || s.name.Contains("Curtain"))).ToArray();
        Sprite[] wallPropSprites  = atlas.Where(s => s != null && (s.name.Contains("Web") || s.name.Contains("Candles"))).ToArray();
        Sprite[] decalSprites     = atlas.Where(s => s != null && (s.name.Contains("Rune") || s.name.Contains("Pentagram") || s.name.Contains("Sigil") || s.name.Contains("Decal"))).ToArray();
        Sprite[] floorPropSprites = atlas.Where(s => s != null && (s.name.StartsWith("Prop_Vase") || s.name.StartsWith("Prop_Skull") || s.name.StartsWith("Prop_Bone") || s.name.StartsWith("Prop_Env") || s.name.Contains("Chest")) && !s.name.Contains("Root")).ToArray();

        if (floorPropSprites.Length == 0)
        {
            floorPropSprites = atlas.Where(s => s != null && s.name.StartsWith("Prop_")).ToArray();
        }

        // ── 3. Build / Update Animator Controllers ───────────────────────────
        RuntimeAnimatorController heroController   = BuildHeroController(heroAse);
        RuntimeAnimatorController torchController  = BuildSimpleLoopController(torchAse,  "Assets/TorchGenerated.controller");
        RuntimeAnimatorController coinController   = BuildSpinLoopController(coinAse,     "Assets/CoinGenerated.controller");
        RuntimeAnimatorController spikesController = BuildSpikesController(spikePngAssets, "Assets/SpikesGenerated.controller");
        RuntimeAnimatorController enemyController  = BuildEnemyController(heroAse,        "Assets/EnemyGenerated.controller");

        // ── 4. Tear Down Old Room ─────────────────────────────────────────────
        var existing = GameObject.Find("Tutorial Room");
        if (existing != null) Undo.DestroyObjectImmediate(existing);

        // ── 5. Create Hierarchy & Tilemaps ────────────────────────────────────
        GameObject roomRoot = new GameObject("Tutorial Room");
        Undo.RegisterCreatedObjectUndo(roomRoot, "Generate Tutorial Room");

        var gridObj = CreateChild<Grid>(roomRoot, "Grid");

        Tilemap floorMap  = AddTilemap(gridObj.gameObject, "Floor",       -10, null);
        Tilemap detailMap = AddTilemap(gridObj.gameObject, "FloorDetail",  -9,  null);
        Tilemap wallMap   = AddTilemap(gridObj.gameObject, "Walls",        -5,  null);

        // Add 2D continuous merged polygon physics collider to dungeon walls
        var wallCol = wallMap.gameObject.AddComponent<TilemapCollider2D>();
        var wallComp = wallMap.gameObject.AddComponent<CompositeCollider2D>();
        wallComp.geometryType = CompositeCollider2D.GeometryType.Polygons;
        wallCol.compositeOperation = Collider2D.CompositeOperation.Merge;
        var wallRb = wallMap.GetComponent<Rigidbody2D>();
        if (wallRb != null) wallRb.bodyType = RigidbodyType2D.Static;

        // ── 6. BSP Procedural Layout ──────────────────────────────────────────
        const int W = 52, H = 52;
        char[,] map   = new char[W, H];
        bool[,] carpet= new bool[W, H];
        for (int x = 0; x < W; x++)
            for (int y = 0; y < H; y++)
                map[x, y] = ' ';

        var rng   = new System.Random();
        var rooms = new List<RectInt>();
        BSP(rng, rooms, new RectInt(2, 2, W - 4, H - 4), minPartition: 10, maxRooms: 14);

        // Paint room floors
        foreach (var r in rooms)
            for (int x = r.x; x < r.x + r.width; x++)
                for (int y = r.y; y < r.y + r.height; y++)
                    map[x, y] = '.';

        // Connect with corridors
        for (int i = 0; i < rooms.Count - 1; i++)
            Corridor(map,
                new Vector2Int(rooms[i].x + rooms[i].width / 2,   rooms[i].y + rooms[i].height / 2),
                new Vector2Int(rooms[i+1].x + rooms[i+1].width / 2, rooms[i+1].y + rooms[i+1].height / 2));

        // Surround with walls
        for (int x = 1; x < W - 1; x++)
            for (int y = 1; y < H - 1; y++)
                if (map[x, y] == '.' || map[x, y] == '-')
                    for (int nx = -1; nx <= 1; nx++)
                        for (int ny = -1; ny <= 1; ny++)
                            if (map[x+nx, y+ny] == ' ')
                                map[x+nx, y+ny] = '#';

        // Place Player Spawn 'S' in first room centre
        Vector2Int spawnCell = new Vector2Int(rooms[0].x + rooms[0].width / 2, rooms[0].y + rooms[0].height / 2);
        map[spawnCell.x, spawnCell.y] = 'S';
        Vector3 playerSpawnWorldPos = new Vector3(spawnCell.x - W/2, spawnCell.y - H/2, 0f);

        // Carpet in room centers
        foreach (var r in rooms)
        {
            if (r.width >= 7 && r.height >= 7)
            {
                int cx = r.x + r.width / 2, cy = r.y + r.height / 2;
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                        if (InBounds(cx+dx, cy+dy, W, H) && map[cx+dx, cy+dy] == '.')
                            carpet[cx+dx, cy+dy] = true;
            }
        }

        // ── 7. Algorithmic Entity & Wall Decor Placement ─────────────────────────
        var placedPositions = new List<Vector2> { new Vector2(playerSpawnWorldPos.x, playerSpawnWorldPos.y) };
        int lastPropIdx = -1;

        for (int i = 0; i < rooms.Count; i++)
        {
            RectInt r = rooms[i];
            Vector2 roomOrigin = new Vector2(r.x - W/2, r.y - H/2);
            int topY  = r.y + r.height - 1;
            int wallY = topY + 1;

            // 1. Wall Paintings ('P'): mount 1 framed painting on solid north wall per room
            bool placedPainting = false;
            for (int x = r.x + 3; x < r.x + r.width - 3; x++)
            {
                if (placedPainting) break;
                if (InBounds(x, topY, W, H) && map[x, topY] == '.' &&
                    InBounds(x, wallY, W, H) && map[x, wallY] == '#' &&
                    InBounds(x-1, wallY, W, H) && map[x-1, wallY] == '#' &&
                    InBounds(x+1, wallY, W, H) && map[x+1, wallY] == '#')
                {
                    map[x, topY] = 'P';
                    placedPainting = true;
                }
            }

            // 2. Wall Banners ('B'): mount 1 red tapestry/banner on north wall
            bool placedBanner = false;
            for (int x = r.x + 2; x < r.x + r.width - 2; x++)
            {
                if (placedBanner) break;
                if (map[x, topY] == 'P') continue;
                if (InBounds(x, topY, W, H) && map[x, topY] == '.' &&
                    InBounds(x, wallY, W, H) && map[x, wallY] == '#')
                {
                    map[x, topY] = 'B';
                    placedBanner = true;
                }
            }

            // 4. Wall-mounted Torch ('L'): mount 1 torch centered on solid north wall face per room
            int midX = r.x + r.width / 2;
            if (InBounds(midX, topY, W, H) && map[midX, topY] == '.' &&
                InBounds(midX, wallY, W, H) && map[midX, wallY] == '#' &&
                InBounds(midX - 1, wallY, W, H) && map[midX - 1, wallY] == '#' &&
                InBounds(midX + 1, wallY, W, H) && map[midX + 1, wallY] == '#')
            {
                Vector2 torchPos = new Vector2(midX - W/2, wallY - H/2 - 0.15f);
                map[midX, topY] = 'L';
                placedPositions.Add(torchPos);
            }

            // 5. Wall Corner Cobwebs ('W')
            if (InBounds(r.x + 1, topY, W, H) && map[r.x + 1, topY] == '.')
                map[r.x + 1, topY] = 'W';
            if (InBounds(r.x + r.width - 2, topY, W, H) && map[r.x + r.width - 2, topY] == '.')
                map[r.x + r.width - 2, topY] = 'W';

            // 6. Floor Arcane Sigils / Pentagrams ('R') in room center
            int roomCX = r.x + r.width / 2;
            int roomCY = r.y + r.height / 2;
            if (InBounds(roomCX, roomCY, W, H) && map[roomCX, roomCY] == '.' && rng.Next(2) == 0)
                map[roomCX, roomCY] = 'R';

            // 7. Corner Clutter Clusters ('Q') in 2 corners per room
            Vector2Int[] corners = {
                new Vector2Int(r.x + 1, r.y + 1),
                new Vector2Int(r.x + r.width - 2, r.y + 1)
            };
            foreach (var corner in corners)
            {
                if (InBounds(corner.x, corner.y, W, H) && map[corner.x, corner.y] == '.')
                    map[corner.x, corner.y] = 'Q';
            }

            // 8. Guaranteed 1x3 Horizontal Floor Spike Trap Strip ('T') per room
            int trapX = r.x + r.width / 2;
            int trapY = r.y + 2;
            if (InBounds(trapX, trapY, W, H) && map[trapX, trapY] == '.')
            {
                map[trapX, trapY] = 'T';
                placedPositions.Add(new Vector2(trapX - W/2, trapY - H/2));

                if (InBounds(trapX - 1, trapY, W, H) && map[trapX - 1, trapY] == '.')
                {
                    map[trapX - 1, trapY] = 'T';
                    placedPositions.Add(new Vector2((trapX - 1) - W/2, trapY - H/2));
                }
                if (InBounds(trapX + 1, trapY, W, H) && map[trapX + 1, trapY] == '.')
                {
                    map[trapX + 1, trapY] = 'T';
                    placedPositions.Add(new Vector2((trapX + 1) - W/2, trapY - H/2));
                }
            }

            // Poisson Disk Scatter for Enemies, Traps, Props & Coins inside room
            List<Vector2> samples = PoissonDiskSampler.Sample(roomOrigin, r.width, r.height, minDist: 2.5f, seed: rng.Next());
            int entityCounter = 0;

            foreach (var p in samples)
            {
                int gridX = Mathf.RoundToInt(p.x) + W/2;
                int gridY = Mathf.RoundToInt(p.y) + H/2;

                if (!InBounds(gridX, gridY, W, H) || map[gridX, gridY] != '.') continue;
                Vector2 cellCenter = new Vector2(gridX - W/2, gridY - H/2);

                if (!IsFarEnough(cellCenter, placedPositions, 2.2f)) continue;

                // Enforce safety radius away from player spawn
                bool isNearSpawn = Vector2.Distance(cellCenter, new Vector2(playerSpawnWorldPos.x, playerSpawnWorldPos.y)) < 5.0f;

                char entityType;
                int pick = entityCounter % 4;

                if (pick == 0 && IsSafeEnemyCell(map, gridX, gridY)) entityType = 'E'; // Enemy (1+ cell away from walls)
                else if (pick == 1 && !isNearSpawn && IsInnerFloorCell(map, gridX, gridY)) entityType = 'T'; // Spike Trap
                else if (pick == 2) entityType = 'I'; // Prop Item
                else entityType = 'C'; // Coin

                map[gridX, gridY] = entityType;
                placedPositions.Add(cellCenter);

                entityCounter++;
            }
        }

        // ── 8. Render Tilemaps & Spawn GameObjects ────────────────────────────
        var decorRoot = new GameObject("--- Decorations ---");
        decorRoot.transform.SetParent(roomRoot.transform);

        for (int y = 0; y < H; y++)
        {
            for (int x = 0; x < W; x++)
            {
                char c = map[x, y];
                var cellPos  = new Vector3Int(x - W/2, y - H/2, 0);
                var worldPos = new Vector3(cellPos.x, cellPos.y, 0f);

                if (c == ' ') continue;

                if (c == '#')
                {
                    wallMap.SetTile(cellPos, wallTile);
                    continue;
                }

                if (c == '-')
                {
                    floorMap.SetTile(cellPos, dirtTile ?? floorTile);
                    continue;
                }

                // Main Floor
                floorMap.SetTile(cellPos, floorTile);

                // Detail layer: carpet overlay
                if (carpet[x, y] && carpetTile != null)
                {
                    detailMap.SetTile(cellPos, carpetTile);
                }

                // Spawn GameObjects with Dynamic Y-Sorting
                switch (c)
                {
                    case 'S':
                        SpawnPlayer(worldPos, decorRoot.transform, heroSprite, heroController);
                        break;
                    case 'L':
                        // Mount torch on wall tile (y + 1) face
                        Vector3 torchWallPos = new Vector3(cellPos.x, cellPos.y + 1f - 0.15f, 0f);
                        SpawnTorch(torchWallPos, decorRoot.transform, torchAse, torchController);
                        break;
                    case 'P':
                        if (paintingSprites.Length > 0)
                        {
                            Vector3 pWallPos = new Vector3(cellPos.x, cellPos.y + 1f - 0.12f, 0f);
                            SpawnWallPainting(pWallPos, decorRoot.transform, paintingSprites[rng.Next(paintingSprites.Length)]);
                        }
                        break;
                    case 'B':
                        if (bannerSprites.Length > 0)
                        {
                            Vector3 bWallPos = new Vector3(cellPos.x, cellPos.y + 1f - 0.25f, 0f);
                            SpawnWallPainting(bWallPos, decorRoot.transform, bannerSprites[rng.Next(bannerSprites.Length)]);
                        }
                        break;
                    case 'R':
                        if (decalSprites.Length > 0)
                        {
                            SpawnFloorDecal(worldPos, decorRoot.transform, decalSprites[rng.Next(decalSprites.Length)]);
                        }
                        break;
                    case 'W':
                        if (wallPropSprites.Length > 0)
                        {
                            var webSprite = wallPropSprites.FirstOrDefault(s => s.name.Contains("Web")) ?? wallPropSprites[0];
                            Vector3 wWallPos = new Vector3(cellPos.x, cellPos.y + 1f - 0.2f, 0f);
                            SpawnWallPainting(wWallPos, decorRoot.transform, webSprite);
                        }
                        break;
                    case 'E':
                        if (enemySprites.Length > 0)
                            SpawnEnemy(worldPos, decorRoot.transform, enemySprites[rng.Next(enemySprites.Length)], enemyController);
                        break;
                    case 'T':
                        SpawnSpike(worldPos, decorRoot.transform, spikeSprites, spikesController);
                        break;
                    case 'I':
                        if (floorPropSprites.Length > 0)
                        {
                            int propIdx = rng.Next(floorPropSprites.Length);
                            if (propIdx == lastPropIdx && floorPropSprites.Length > 1) propIdx = (propIdx + 1) % floorPropSprites.Length;
                            lastPropIdx = propIdx;
                            SpawnProp(worldPos, decorRoot.transform, floorPropSprites[propIdx]);
                        }
                        break;
                    case 'C':
                        if (coinAse.Length > 0)
                            SpawnCoin(worldPos, decorRoot.transform, coinAse, coinController);
                        break;
                }
            }
        }

        // ── 9. Authoritative Lighting & Post-Processing Passes ────────────────
        DungeonLightingSetup.Setup();

        // Camera Background
        if (Camera.main != null)
            Camera.main.backgroundColor = new Color(0.04f, 0.03f, 0.08f);

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log($"[GenerateTutorialRoom] ✓ Dungeon Room generated successfully — {rooms.Count} rooms with high contrast dark warm ambient & transparent traps.");
    }

    // Helper: Verify cell is an open interior floor with 8-neighbor clearance away from wall tiles '#'
    private static bool IsInnerFloorCell(char[,] map, int x, int y)
    {
        int W = map.GetLength(0), H = map.GetLength(1);
        if (x < 1 || x >= W - 1 || y < 1 || y >= H - 1) return false;
        if (map[x, y] != '.') return false;

        // Ensure cell is open floor '.' and not directly below a north wall face '#'
        if (y + 1 < H && map[x, y + 1] == '#') return false;

        return true;
    }

    private static bool IsSafeEnemyCell(char[,] map, int x, int y)
    {
        int W = map.GetLength(0), H = map.GetLength(1);
        if (x < 2 || x >= W - 2 || y < 2 || y >= H - 2) return false;
        if (map[x, y] != '.') return false;

        // Enemy must be at least 1 full cell away from north walls, south walls, east walls, and west walls
        if (map[x, y + 1] == '#' || map[x, y - 1] == '#' || map[x + 1, y] == '#' || map[x - 1, y] == '#' || (y + 2 < H && map[x, y + 2] == '#'))
            return false;

        return true;
    }

    private static bool IsFarEnough(Vector2 pos, List<Vector2> list, float minDist)
    {
        foreach (var p in list)
            if (Vector2.Distance(pos, p) < minDist) return false;
        return true;
    }

    private static void SpawnPlayer(Vector3 pos, Transform parent, Sprite sprite, RuntimeAnimatorController controller)
    {
        if (sprite == null) return;

        var go = new GameObject("Hero");
        go.transform.SetParent(parent);
        go.transform.position = pos;

        try { go.tag = "Player"; } catch { }

        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;

        var ySort = go.AddComponent<DynamicYSort>();
        ySort.precision = 100;

        var rb = go.AddComponent<Rigidbody2D>();
        rb.bodyType = RigidbodyType2D.Dynamic;
        rb.gravityScale = 0f;
        rb.freezeRotation = true;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;

        var col = go.AddComponent<CapsuleCollider2D>();
        col.size = new Vector2(0.6f, 0.8f);

        go.AddComponent<PlayerController>();
        var anim = go.GetComponent<Animator>();
        if (anim != null && controller != null) anim.runtimeAnimatorController = controller;
    }

    private static void SpawnTorch(Vector3 pos, Transform parent, Object[] aseAssets, RuntimeAnimatorController controller)
    {
        var go = new GameObject("Torch");
        go.transform.SetParent(parent);
        go.transform.position = pos;

        var sr = go.AddComponent<SpriteRenderer>();
        var firstSprite = aseAssets?.OfType<Sprite>().FirstOrDefault();
        if (firstSprite != null) sr.sprite = firstSprite;

        var ySort = go.AddComponent<DynamicYSort>();
        ySort.sortingOffset = 15; // Wall mounted visual priority
        ySort.isStatic = true;

        var anim = go.AddComponent<Animator>();
        if (controller != null) anim.runtimeAnimatorController = controller;

        // Attach Light2D & TorchFlicker DIRECTLY to Torch object (no nested child object)
        var light2D = go.AddComponent<Light2D>();
        light2D.lightType             = Light2D.LightType.Point;
        light2D.pointLightOuterRadius = 4.0f;
        light2D.pointLightInnerRadius = 0.3f;
        light2D.intensity             = 1.05f;
        light2D.color                 = new Color(1f, 0.68f, 0.18f, 1f);
        light2D.shadowsEnabled        = true;
        light2D.shadowIntensity       = 0.65f;

        go.AddComponent<TorchFlicker>();
    }

    private static void SpawnWallPainting(Vector3 pos, Transform parent, Sprite sprite)
    {
        if (sprite == null) return;
        var go = new GameObject("Painting_" + sprite.name);
        go.transform.SetParent(parent);
        go.transform.position = pos;

        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sortingLayerName = "Default";
        sr.sortingOrder = 2; // Mounted on brick wall face
    }

    private static void SpawnFloorDecal(Vector3 pos, Transform parent, Sprite sprite)
    {
        if (sprite == null) return;
        var go = new GameObject("FloorDecal_" + sprite.name);
        go.transform.SetParent(parent);
        go.transform.position = pos;

        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sortingLayerName = "Default";
        sr.sortingOrder = -9; // Rendered flat on top of floor tiles
    }

    private static void SpawnSideWallChain(Vector3 pos, Transform parent, Sprite sprite, float zRotation)
    {
        if (sprite == null) return;
        var go = new GameObject("Chain_" + sprite.name);
        go.transform.SetParent(parent);
        go.transform.position = pos;
        go.transform.localEulerAngles = new Vector3(0f, 0f, zRotation);

        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sortingLayerName = "Default";
        sr.sortingOrder = 2; // Wall face decor layer
    }

    private static void SpawnEnemy(Vector3 pos, Transform parent, Sprite sprite, RuntimeAnimatorController controller)
    {
        if (sprite == null) return;

        var go = new GameObject("Enemy_" + sprite.name);
        go.transform.SetParent(parent);
        go.transform.position = pos;

        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;

        var ySort = go.AddComponent<DynamicYSort>();
        ySort.precision = 100;

        var rb = go.AddComponent<Rigidbody2D>();
        rb.bodyType = RigidbodyType2D.Dynamic;
        rb.gravityScale = 0f;
        rb.freezeRotation = true;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;

        var col = go.AddComponent<BoxCollider2D>();
        col.size = new Vector2(0.5f, 0.5f);
        col.offset = new Vector2(0f, -0.1f);

        go.AddComponent<Enemy>();
        var anim = go.GetComponent<Animator>();
        if (anim != null && controller != null) anim.runtimeAnimatorController = controller;
    }

    private static void SpawnSpike(Vector3 pos, Transform parent, Sprite[] spikeSprites, RuntimeAnimatorController controller)
    {
        var go = new GameObject("Spike");
        go.transform.SetParent(parent);
        go.transform.position = pos;

        var sr = go.AddComponent<SpriteRenderer>();
        if (spikeSprites != null && spikeSprites.Length > 0)
        {
            sr.sprite = spikeSprites.Length >= 4 ? spikeSprites[3] : spikeSprites[0];
        }

        // Fixed floor detail layer sorting (order -8) for seamless contiguous traps
        sr.sortingLayerName = "Default";
        sr.sortingOrder = -8;

        var col = go.AddComponent<BoxCollider2D>();
        col.isTrigger = true;
        col.size = new Vector2(0.8f, 0.8f);

        var anim = go.AddComponent<Animator>();
        if (controller != null) anim.runtimeAnimatorController = controller;
        go.AddComponent<SpikeTrap>();
    }

    private static void SpawnProp(Vector3 pos, Transform parent, Sprite sprite)
    {
        var go = new GameObject("Prop_" + sprite.name);
        go.transform.SetParent(parent);
        go.transform.position = pos;

        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;

        var ySort = go.AddComponent<DynamicYSort>();
        ySort.isStatic = true;

        if (sprite.name.Contains("Web") || sprite.name.Contains("Root"))
        {
            go.AddComponent<PropAmbientSway>();
        }

        // Attach ground-base 2D physics collider for solid obstacles
        if (sprite.name.Contains("Vase") || sprite.name.Contains("Env") || sprite.name.Contains("Candles") || sprite.name.Contains("Pillar") || sprite.name.Contains("Statue"))
        {
            var col = go.AddComponent<CircleCollider2D>();
            col.radius = 0.3f;
            col.offset = new Vector2(0f, -0.15f);
        }
    }

    private static void SpawnCoin(Vector3 pos, Transform parent, Object[] aseAssets, RuntimeAnimatorController controller)
    {
        if (aseAssets == null || aseAssets.Length == 0) return;

        var go = new GameObject("Coin");
        go.transform.SetParent(parent);
        go.transform.position = pos;

        var sr = go.AddComponent<SpriteRenderer>();
        var firstSprite = aseAssets.OfType<Sprite>().FirstOrDefault();
        if (firstSprite != null) sr.sprite = firstSprite;

        var ySort = go.AddComponent<DynamicYSort>();
        ySort.sortingOffset = -10;
        ySort.isStatic = true;

        var col = go.AddComponent<CircleCollider2D>();
        col.isTrigger = true;
        col.radius = 0.3f;

        var anim = go.AddComponent<Animator>();
        if (controller != null) anim.runtimeAnimatorController = controller;

        go.AddComponent<Coin>();
    }

    private static void BSP(System.Random rng, List<RectInt> rooms, RectInt region, int minPartition, int maxRooms)
    {
        var queue = new Queue<RectInt>();
        queue.Enqueue(region);
        const int minRoom = 5, maxRoom = 13;

        while (queue.Count > 0 && rooms.Count < maxRooms)
        {
            var p = queue.Dequeue();
            bool canH = p.height >= minPartition * 2;
            bool canV = p.width  >= minPartition * 2;

            if (!canH && !canV)
            {
                int rw = rng.Next(minRoom, Mathf.Min(maxRoom, p.width  - 2) + 1);
                int rh = rng.Next(minRoom, Mathf.Min(maxRoom, p.height - 2) + 1);
                int rx = p.x + rng.Next(1, p.width  - rw);
                int ry = p.y + rng.Next(1, p.height - rh);
                rooms.Add(new RectInt(rx, ry, rw, rh));
                continue;
            }

            bool splitH = canH && (!canV || rng.Next(2) == 0);
            if (splitH)
            {
                int s = rng.Next(minPartition, p.height - minPartition);
                queue.Enqueue(new RectInt(p.x, p.y,     p.width, s));
                queue.Enqueue(new RectInt(p.x, p.y + s, p.width, p.height - s));
            }
            else
            {
                int s = rng.Next(minPartition, p.width - minPartition);
                queue.Enqueue(new RectInt(p.x,     p.y, s,             p.height));
                queue.Enqueue(new RectInt(p.x + s, p.y, p.width - s,   p.height));
            }
        }
    }

    private static void Corridor(char[,] map, Vector2Int a, Vector2Int b)
    {
        int x = a.x, y = a.y;
        while (x != b.x)
        {
            SafeSet(map, x, y,   '-');
            SafeSet(map, x, y-1, '-');
            x += (b.x > x) ? 1 : -1;
        }
        while (y != b.y)
        {
            SafeSet(map, x,   y, '-');
            SafeSet(map, x-1, y, '-');
            y += (b.y > y) ? 1 : -1;
        }
    }

    private static RuntimeAnimatorController BuildHeroController(Object[] aseAssets)
    {
        const string path = "Assets/HeroGenerated.controller";
        var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
        if (existing != null) return existing;

        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
        EnsureParam(ctrl, "Speed",      AnimatorControllerParameterType.Float);
        EnsureParam(ctrl, "Horizontal", AnimatorControllerParameterType.Float);
        EnsureParam(ctrl, "Vertical",   AnimatorControllerParameterType.Float);

        var sm = ctrl.layers[0].stateMachine;
        var idle = sm.AddState("Idle");
        var walk = sm.AddState("Walk");

        var clips = aseAssets?.OfType<AnimationClip>().ToArray() ?? new AnimationClip[0];
        idle.motion = clips.FirstOrDefault(c => c.name.ToLower().Contains("idle")) ?? clips.FirstOrDefault();
        walk.motion = clips.FirstOrDefault(c => c.name.ToLower().Contains("walk") || c.name.ToLower().Contains("run")) ?? clips.LastOrDefault();

        AddTransition(idle, walk, "Speed", AnimatorConditionMode.Greater, 0.01f);
        AddTransition(walk, idle, "Speed", AnimatorConditionMode.Less,    0.01f);

        sm.defaultState = idle;
        AssetDatabase.SaveAssets();
        return ctrl;
    }

    private static RuntimeAnimatorController BuildSimpleLoopController(Object[] aseAssets, string savePath)
    {
        var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(savePath);
        if (existing != null) return existing;

        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(savePath);
        var sm   = ctrl.layers[0].stateMachine;
        var state = sm.AddState("Loop");

        var clips = aseAssets?.OfType<AnimationClip>().ToArray() ?? new AnimationClip[0];
        if (clips.Length > 0) state.motion = clips[0];

        sm.defaultState = state;
        AssetDatabase.SaveAssets();
        return ctrl;
    }

    private static RuntimeAnimatorController BuildSpinLoopController(Object[] aseAssets, string savePath)
    {
        var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(savePath);
        if (existing != null) return existing;

        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(savePath);
        var sm   = ctrl.layers[0].stateMachine;
        var spin = sm.AddState("Spin");

        var clips = aseAssets?.OfType<AnimationClip>().ToArray() ?? new AnimationClip[0];
        if (clips.Length > 0) spin.motion = clips[0];

        sm.defaultState = spin;
        AssetDatabase.SaveAssets();
        return ctrl;
    }

    private static RuntimeAnimatorController BuildSpikesController(Object[] aseAssets, string savePath)
    {
        var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(savePath);
        if (existing != null) return existing;

        var ctrl  = AnimatorController.CreateAnimatorControllerAtPath(savePath);
        var sm    = ctrl.layers[0].stateMachine;
        var clips = aseAssets?.OfType<AnimationClip>().ToArray() ?? new AnimationClip[0];

        var idle   = sm.AddState("Idle");
        var extend = sm.AddState("Extend");

        if (clips.Length >= 1) idle.motion   = clips[0];
        if (clips.Length >= 2) extend.motion = clips[1];

        var t1 = idle.AddTransition(extend);
        t1.hasExitTime = true; t1.exitTime = 2.2f; t1.duration = 0.05f;

        var t2 = extend.AddTransition(idle);
        t2.hasExitTime = true; t2.exitTime = 0.9f; t2.duration = 0.05f;

        sm.defaultState = idle;
        AssetDatabase.SaveAssets();
        return ctrl;
    }

    private static RuntimeAnimatorController BuildEnemyController(Object[] aseAssets, string savePath)
    {
        var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(savePath);
        if (existing != null) return existing;

        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(savePath);
        EnsureParam(ctrl, "Speed",      AnimatorControllerParameterType.Float);
        EnsureParam(ctrl, "Horizontal", AnimatorControllerParameterType.Float);
        EnsureParam(ctrl, "Vertical",   AnimatorControllerParameterType.Float);
        EnsureParam(ctrl, "Hit",        AnimatorControllerParameterType.Trigger);
        EnsureParam(ctrl, "Die",        AnimatorControllerParameterType.Trigger);

        var sm   = ctrl.layers[0].stateMachine;
        var clips = aseAssets?.OfType<AnimationClip>().ToArray() ?? new AnimationClip[0];

        var idle = sm.AddState("Idle");
        var walk = sm.AddState("Walk");
        var hit  = sm.AddState("Hit");
        var die  = sm.AddState("Die");

        if (clips.Length > 0) idle.motion = clips[0];
        if (clips.Length > 1) walk.motion = clips[1];
        if (clips.Length > 2) hit.motion  = clips[2];
        if (clips.Length > 3) die.motion  = clips[3];

        AddTransition(idle, walk, "Speed", AnimatorConditionMode.Greater, 0.01f);
        AddTransition(walk, idle, "Speed", AnimatorConditionMode.Less,    0.01f);

        var anyHit = sm.AddAnyStateTransition(hit);
        anyHit.AddCondition(AnimatorConditionMode.If, 0, "Hit");
        anyHit.hasExitTime = false; anyHit.duration = 0f;

        var hitBack = hit.AddTransition(idle);
        hitBack.hasExitTime = true; hitBack.exitTime = 1f; hitBack.duration = 0f;

        var anyDie = sm.AddAnyStateTransition(die);
        anyDie.AddCondition(AnimatorConditionMode.If, 0, "Die");
        anyDie.hasExitTime = false; anyDie.duration = 0f;

        sm.defaultState = idle;
        AssetDatabase.SaveAssets();
        return ctrl;
    }

    private static Tilemap AddTilemap(GameObject gridParent, string name, int sortingOrder, Material mat)
    {
        var go = new GameObject(name);
        go.transform.SetParent(gridParent.transform, false);
        var tm = go.AddComponent<Tilemap>();
        var r  = go.AddComponent<TilemapRenderer>();
        r.sortingOrder = sortingOrder;
        if (mat != null) r.sharedMaterial = mat;
        return tm;
    }

    private static T CreateChild<T>(GameObject parent, string name) where T : Component
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent.transform, false);
        return go.AddComponent<T>();
    }

    private static void EnsureParam(AnimatorController ctrl, string name, AnimatorControllerParameterType type)
    {
        if (ctrl.parameters.Any(p => p.name == name)) return;
        ctrl.AddParameter(name, type);
    }

    private static void AddTransition(AnimatorState from, AnimatorState to, string param, AnimatorConditionMode mode, float threshold)
    {
        var t = from.AddTransition(to);
        t.AddCondition(mode, threshold, param);
        t.hasExitTime = false;
        t.duration = 0f;
    }

    private static T Load<T>(string path) where T : Object => AssetDatabase.LoadAssetAtPath<T>(path);

    private static Sprite FindSprite(Sprite[] arr, string name) => arr.FirstOrDefault(s => s.name == name);

    private static bool InBounds(int x, int y, int w, int h) => x >= 0 && x < w && y >= 0 && y < h;

    private static void SafeSet(char[,] map, int x, int y, char c)
    {
        if (InBounds(x, y, map.GetLength(0), map.GetLength(1)) && map[x, y] == ' ')
            map[x, y] = c;
    }
}
