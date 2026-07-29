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
/// Fully automated dungeon generator.
/// Run via:  Tools → Generate Tutorial Room
///
/// Everything is created in code — no manual Inspector wiring needed.
/// Algorithms:
///   • BSP (Binary Space Partition) — room layout
///   • Perlin Noise                 — floor detail tile scatter
///   • Poisson Disk                 — torch / prop spacing
///   • 3×3 Zone Grid               — enemy placement (outer zones only)
///   • Dual Perlin Flicker          — TorchLight auto-attached per torch
/// </summary>
public class GenerateTutorialRoom : EditorWindow
{
    // ─────────────────────────────────────────────────────────────────────────
    //  Asset Paths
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
    private const string HeroSpritePath = "Assets/Assets/Dungeon Tale/Assets/Sprites/Hero.png";
    private const string AtlasPath      = "Assets/Assets/Dungeon Tale/Assets/Sprites/Atlas.png";

    // GiLight2D integration — Unlit2D material makes sprites act as GI light emitters
    private const string Unlit2DMatPath = "Assets/Assets/Dungeon Tale/Assets/Materials/Main.mat";
    // Fallback: the sample Unlit material from GiLight2D samples
    private const string GiUnlitMatPath = "Assets/Assets/LutLight2D/Samples/Data/Unlit2D.mat";

    // ─────────────────────────────────────────────────────────────────────────
    //  Menu Entry
    // ─────────────────────────────────────────────────────────────────────────

    [MenuItem("Tools/Generate Tutorial Room")]
    public static void GenerateRoom()
    {
        // ── Load Tiles ───────────────────────────────────────────────────────
        TileBase floorTile  = Load<TileBase>(FloorWoodPath);
        TileBase wallTile   = Load<TileBase>(WallTilePath);
        TileBase carpetTile = Load<TileBase>(CarpetTilePath);
        TileBase dirtTile   = Load<TileBase>(FloorDirtPath);
        TileBase greenTile  = Load<TileBase>(FloorGreenPath);
        TileBase redTile    = Load<TileBase>(FloorRedPath);

        if (floorTile == null || wallTile == null)
        {
            Debug.LogError("[GenerateTutorialRoom] Floor Wood or Wall tile not found. Check asset paths.");
            return;
        }

        // ── Load Atlas Sprites ───────────────────────────────────────────────
        var atlas    = AssetDatabase.LoadAllAssetsAtPath(AtlasPath).OfType<Sprite>().ToArray();
        var heroAse  = AssetDatabase.LoadAllAssetsAtPath(HeroAsePath);
        var torchAse = AssetDatabase.LoadAllAssetsAtPath(TorchAsePath);
        var coinAse  = AssetDatabase.LoadAllAssetsAtPath(CoinAsePath);
        var spikesAse= AssetDatabase.LoadAllAssetsAtPath(SpikesAsePath);

        Sprite heroSprite   = Load<Sprite>(HeroSpritePath);

        // Enemy sprite variants from atlas
        Sprite[] enemySprites = new[]
        {
            FindSprite(atlas, "Char_Slime"), FindSprite(atlas, "Char_Bat"),
            FindSprite(atlas, "Char_Skeletone"), FindSprite(atlas, "Char_Snake"),
            FindSprite(atlas, "Char_Rat")
        }.Where(s => s != null).ToArray();

        // Prop sprites from atlas
        Sprite[] propSprites = new[]
        {
            FindSprite(atlas, "Prop_Vase_A"), FindSprite(atlas, "Prop_Vase_B"),
            FindSprite(atlas, "Prop_Skull"),  FindSprite(atlas, "Prop_Bone"),
            FindSprite(atlas, "Prop_Web")
        }.Where(s => s != null).ToArray();

        Sprite chestSprite  = FindSprite(atlas, "Env_Chess_A");
        Sprite potionSprite = FindSprite(atlas, "Item_Poition_Red");

        // ── Build / Update Animator Controllers ─────────────────────────────
        RuntimeAnimatorController heroController  = BuildHeroController(heroAse);
        RuntimeAnimatorController torchController = BuildSimpleLoopController(torchAse,  "Assets/TorchGenerated.controller");
        RuntimeAnimatorController coinController  = BuildSimpleLoopController(coinAse,   "Assets/CoinGenerated.controller");
        RuntimeAnimatorController spikesController= BuildSpikesController(spikesAse,     "Assets/SpikesGenerated.controller");
        RuntimeAnimatorController enemyController = BuildEnemyController(heroAse,        "Assets/EnemyGenerated.controller");

        // ── Tear Down Old Room ───────────────────────────────────────────────
        var existing = GameObject.Find("Tutorial Room");
        if (existing != null) Undo.DestroyObjectImmediate(existing);

        // ── Create Hierarchy ─────────────────────────────────────────────────
        //   Tutorial Room
        //   └── Grid
        //       ├── Floor        (sortingOrder -10)
        //       ├── FloorDetail  (sortingOrder  -9)   ← auto-created here
        //       └── Walls        (sortingOrder  -5)

        GameObject roomRoot = new GameObject("Tutorial Room");
        Undo.RegisterCreatedObjectUndo(roomRoot, "Generate Tutorial Room");

        var gridObj = CreateChild<Grid>(roomRoot, "Grid");

        Tilemap floorMap  = AddTilemap(gridObj.gameObject, "Floor",       -10, Load<Material>("Assets/Assets/Dungeon Tale/Assets/Materials/Main.mat"));
        Tilemap detailMap = AddTilemap(gridObj.gameObject, "FloorDetail",  -9,  Load<Material>("Assets/Assets/Dungeon Tale/Assets/Materials/Main.mat"));
        Tilemap wallMap   = AddTilemap(gridObj.gameObject, "Walls",        -5,  Load<Material>("Assets/Assets/Dungeon Tale/Assets/Materials/Main.mat"));

        // ── BSP Procedural Layout ────────────────────────────────────────────
        const int W = 52, H = 52;
        char[,] map   = new char[W, H];
        bool[,] carpet= new bool[W, H];
        for (int x = 0; x < W; x++)
            for (int y = 0; y < H; y++)
                map[x, y] = ' ';

        var rng   = new System.Random();
        var rooms = new List<RectInt>();
        BSP(rng, rooms, new RectInt(2, 2, W - 4, H - 4), minPartition: 10, maxRooms: 14);

        // Paint floors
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

        // Place entities using zone-grid + carpet logic
        bool playerPlaced = false;
        var usedCells = new HashSet<Vector2Int>();

        for (int i = 0; i < rooms.Count; i++)
        {
            RectInt r = rooms[i];

            // Carpet: 3x3 centre of each large room
            if (r.width >= 7 && r.height >= 7)
            {
                int cx = r.x + r.width / 2, cy = r.y + r.height / 2;
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                        if (InBounds(cx+dx, cy+dy, W, H) && map[cx+dx, cy+dy] == '.')
                            carpet[cx+dx, cy+dy] = true;
            }

            if (!playerPlaced)
            {
                map[r.x + r.width / 2, r.y + r.height / 2] = 'S';
                playerPlaced = true;
            }
            else
            {
                // Zone-grid enemies: place in outer zones only
                PlaceZoneEntities(map, r, rng, 'E', 'T', 'I', usedCells);
            }

            // Torches: 2 per corner of the top wall
            TrySet(map, r.x + 1,           r.y + r.height - 1, 'L', usedCells);
            TrySet(map, r.x + r.width - 2, r.y + r.height - 1, 'L', usedCells);
            if (r.width > 8)
                TrySet(map, r.x + r.width / 2, r.y + r.height - 1, 'L', usedCells);
        }

        // ── Render map to tilemaps + spawn objects ───────────────────────────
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

                // Corridor — paint floor tile
                if (c == '-')
                {
                    floorMap.SetTile(cellPos, dirtTile ?? floorTile);

                    // Scatter torches sparingly along corridors — every 9 tiles to avoid over-brightening
                    if (InBounds(x, y, W, H) && (x + y) % 9 == 0)
                        SpawnTorch(worldPos, decorRoot.transform, torchAse, torchController);

                    continue;
                }

                // Normal floor
                floorMap.SetTile(cellPos, floorTile);

                // Detail layer: carpet > Perlin noise
                if (carpet[x, y] && carpetTile != null)
                {
                    detailMap.SetTile(cellPos, carpetTile);
                }
                else
                {
                    float n = Mathf.PerlinNoise((x + 37) * 0.28f, (y + 13) * 0.28f);
                    if      (n > 0.80f && greenTile != null) detailMap.SetTile(cellPos, greenTile);
                    else if (n > 0.72f && redTile   != null) detailMap.SetTile(cellPos, redTile);
                }

                // Spawn GameObjects
                switch (c)
                {
                    case 'S':
                        SpawnPlayer(worldPos, decorRoot.transform, heroSprite, heroController);
                        break;
                    case 'L':
                        SpawnTorch(worldPos, decorRoot.transform, torchAse, torchController);
                        break;
                    case 'E':
                        if (enemySprites.Length > 0)
                            SpawnEnemy(worldPos, decorRoot.transform, enemySprites[rng.Next(enemySprites.Length)], enemyController);
                        break;
                    case 'T': // spike trap
                        SpawnSpike(worldPos, decorRoot.transform, spikesAse, spikesController);
                        break;
                    case 'I': // item / prop
                        if (propSprites.Length > 0)
                            SpawnProp(worldPos, decorRoot.transform, propSprites[rng.Next(propSprites.Length)]);
                        break;
                    case 'C':
                        if (coinAse.Length > 0)
                            SpawnCoin(worldPos, decorRoot.transform, coinAse, coinController);
                        break;
                }
            }
        }

        // ── Global Lighting ───────────────────────────────────────────────────
        SetupLighting(roomRoot.transform);

        // ── Camera background ─────────────────────────────────────────────────
        if (Camera.main != null)
            Camera.main.backgroundColor = new Color(0.04f, 0.03f, 0.08f);

        // ── GiLight2D + LutLight2D full lighting stack ────────────────────────
        // Injects GiLight2D renderer feature, creates GiLightVol profile,
        // and adds a global Volume to the scene — fully automatic.
        DungeonLightingSetup.Setup();

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log($"[GenerateTutorialRoom] Done — {rooms.Count} rooms, GiLight2D active, TorchLight on every torch.");
    }

    // ═════════════════════════════════════════════════════════════════════════
    //  BSP + Layout helpers
    // ═════════════════════════════════════════════════════════════════════════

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
                // Leaf — carve a room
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

    /// <summary>
    /// Place enemies (E), spike traps (T), and items (I) using 3×3 zone grid.
    /// Only outer 8 zones are used (never the centre zone 4).
    /// </summary>
    private static void PlaceZoneEntities(char[,] map, RectInt r, System.Random rng,
        char enemyChar, char trapChar, char itemChar, HashSet<Vector2Int> used)
    {
        int[] outerZones = { 0, 1, 2, 3, 5, 6, 7, 8 };
        Shuffle(rng, outerZones);

        int zw = Mathf.Max(1, r.width  / 3);
        int zh = Mathf.Max(1, r.height / 3);
        int placed = 0;

        foreach (int z in outerZones)
        {
            if (placed >= 3) break;

            int zx = r.x + (z % 3) * zw + zw / 2;
            int zy = r.y + (z / 3) * zh + zh / 2;

            if (!InBounds(zx, zy, map.GetLength(0), map.GetLength(1))) continue;
            if (map[zx, zy] != '.') continue;
            var cell = new Vector2Int(zx, zy);
            if (used.Contains(cell)) continue;

            // Alternate entity type per zone
            char entity = (placed % 3 == 0) ? enemyChar
                         :(placed % 3 == 1) ? trapChar
                                            : itemChar;

            map[zx, zy] = entity;
            used.Add(cell);
            placed++;
        }

        // Scatter a coin
        int cx = r.x + rng.Next(1, r.width - 1);
        int cy = r.y + rng.Next(1, r.height - 1);
        if (InBounds(cx, cy, map.GetLength(0), map.GetLength(1)) && map[cx, cy] == '.')
            map[cx, cy] = 'C';
    }

    // ═════════════════════════════════════════════════════════════════════════
    //  Spawners
    // ═════════════════════════════════════════════════════════════════════════

    private static void SpawnPlayer(Vector3 pos, Transform parent, Sprite sprite,
        RuntimeAnimatorController controller)
    {
        if (sprite == null) return;

        var go = new GameObject("Hero");
        go.transform.SetParent(parent);
        go.transform.position = pos;

        // Set tag safely — falls back to Untagged if "Player" tag not defined
        try { go.tag = "Player"; } catch { }

        // SpriteRenderer, Rigidbody2D, CapsuleCollider2D added first
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sortingOrder = 10;

        var rb = go.AddComponent<Rigidbody2D>();
        rb.bodyType = RigidbodyType2D.Dynamic;
        rb.gravityScale = 0f;
        rb.freezeRotation = true;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;

        var col = go.AddComponent<CapsuleCollider2D>();
        col.size = new Vector2(0.6f, 0.8f);

        // AddComponent<PlayerController> triggers RequireComponent to auto-inject Animator.
        // Then GetComponent retrieves that exact instance to assign the controller.
        go.AddComponent<PlayerController>();
        var anim = go.GetComponent<Animator>();
        if (anim != null && controller != null) anim.runtimeAnimatorController = controller;
    }

    private static void SpawnTorch(Vector3 pos, Transform parent,
        Object[] aseAssets, RuntimeAnimatorController controller)
    {
        var go = new GameObject("Torch");
        go.transform.SetParent(parent);
        go.transform.position = pos;

        var sr = go.AddComponent<SpriteRenderer>();
        sr.sortingOrder = 7;

        // Find first sprite frame from the .ase assets
        var firstSprite = aseAssets?.OfType<Sprite>().FirstOrDefault();
        if (firstSprite != null) sr.sprite = firstSprite;

        // Keep default sprite material — the child Light2D handles all illumination.
        // Using Unlit here would make the sprite a pure-white GI emitter, flooding the scene.

        var anim = go.AddComponent<Animator>();
        if (controller != null) anim.runtimeAnimatorController = controller;

        // ── Child Light2D for URP 2D lighting (works alongside GiLight2D) ────
        var lightGO = new GameObject("TorchLight2D");
        lightGO.transform.SetParent(go.transform, false);
        lightGO.transform.localPosition = new Vector3(0f, 0.4f, 0f);

        var light2D = lightGO.AddComponent<Light2D>();
        light2D.lightType             = Light2D.LightType.Point;
        light2D.pointLightOuterRadius = 5.5f;   // wide enough to fill a room corner
        light2D.pointLightInnerRadius = 0f;
        light2D.intensity             = 1.4f;   // punchy against the dark global
        light2D.color                 = new Color(1f, 0.68f, 0.18f, 1f); // rich amber-gold
        light2D.falloffIntensity      = 0.85f;  // steep falloff — crisp halo edge
        light2D.shadowsEnabled        = true;
        light2D.shadowIntensity       = 0.70f;

        // TorchLight runtime flicker — Perlin noise on intensity + radius
        lightGO.AddComponent<TorchLight>();
    }

    private static void SpawnEnemy(Vector3 pos, Transform parent,
        Sprite sprite, RuntimeAnimatorController controller)
    {
        if (sprite == null) return;

        var go = new GameObject("Enemy_" + sprite.name);
        go.transform.SetParent(parent);
        go.transform.position = pos;

        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sortingOrder = 8;

        var rb = go.AddComponent<Rigidbody2D>();
        rb.bodyType = RigidbodyType2D.Dynamic;
        rb.gravityScale = 0f;
        rb.freezeRotation = true;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;

        var col = go.AddComponent<BoxCollider2D>();
        col.size = new Vector2(0.7f, 0.7f);

        // AddComponent<Enemy> triggers RequireComponent to auto-inject Animator.
        // GetComponent then retrieves that exact Animator instance to assign the controller.
        go.AddComponent<Enemy>();
        var anim = go.GetComponent<Animator>();
        if (anim != null && controller != null) anim.runtimeAnimatorController = controller;
    }

    private static void SpawnSpike(Vector3 pos, Transform parent,
        Object[] aseAssets, RuntimeAnimatorController controller)
    {
        var go = new GameObject("Spike");
        go.transform.SetParent(parent);
        go.transform.position = pos;

        var sr = go.AddComponent<SpriteRenderer>();
        sr.sortingOrder = 3;
        var firstSprite = aseAssets?.OfType<Sprite>().FirstOrDefault();
        if (firstSprite != null) sr.sprite = firstSprite;

        var col = go.AddComponent<BoxCollider2D>();
        col.isTrigger = true;
        col.size = new Vector2(0.8f, 0.3f);

        var anim = go.AddComponent<Animator>();
        if (controller != null) anim.runtimeAnimatorController = controller;
    }

    private static void SpawnProp(Vector3 pos, Transform parent, Sprite sprite)
    {
        var go = new GameObject("Prop_" + sprite.name);
        go.transform.SetParent(parent);
        go.transform.position = pos;

        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sortingOrder = 5;
    }

    private static void SpawnCoin(Vector3 pos, Transform parent,
        Object[] aseAssets, RuntimeAnimatorController controller)
    {
        if (aseAssets == null || aseAssets.Length == 0) return;

        var go = new GameObject("Coin");
        go.transform.SetParent(parent);
        go.transform.position = pos;

        var sr = go.AddComponent<SpriteRenderer>();
        sr.sortingOrder = 6;
        var firstSprite = aseAssets.OfType<Sprite>().FirstOrDefault();
        if (firstSprite != null) sr.sprite = firstSprite;

        // CircleCollider2D before Coin — Coin requires CircleCollider2D
        var col = go.AddComponent<CircleCollider2D>();
        col.isTrigger = true;
        col.radius = 0.3f;

        // Animator before Coin in case we add RequireComponent later
        var anim = go.AddComponent<Animator>();
        if (controller != null) anim.runtimeAnimatorController = controller;

        go.AddComponent<Coin>();
    }

    // ═════════════════════════════════════════════════════════════════════════
    //  Lighting
    // ═════════════════════════════════════════════════════════════════════════

    private static void SetupLighting(Transform parent)
    {
        // Global Light 2D — dark dungeon ambient.
        // GiLight2D will add the bright warm patches from torch sprites.
        // Keep this very dim: GI provides the beautiful fill light.
        var existing = Object.FindObjectsByType<Light2D>(FindObjectsInactive.Include)
            .FirstOrDefault(l => l.lightType == Light2D.LightType.Global);

        Light2D gl;
        if (existing != null)
        {
            gl = existing;
        }
        else
        {
            var glGO = new GameObject("Global Light 2D");
            glGO.transform.SetParent(parent);
            gl = glGO.AddComponent<Light2D>();
            gl.lightType = Light2D.LightType.Global;
        }

        gl.intensity = 0.10f; // dark dungeon — GiLight2D + torch halos add warmth on top
        gl.color     = new Color(0.12f, 0.09f, 0.06f); // deep warm-shadow base (not cold blue)
        // Note: DungeonLightingSetup.Setup() is called after this to handle
        // the full GiLight2D renderer feature + GiLightVol volume injection.
    }

    // ═════════════════════════════════════════════════════════════════════════
    //  Animator Controller Builders
    // ═════════════════════════════════════════════════════════════════════════

    /// <summary>Builds (or reuses) the Hero controller with Idle + Walk blend tree.</summary>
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
        idle.motion = clips.FirstOrDefault(c => c.name.ToLower().Contains("idle"))
                   ?? clips.FirstOrDefault();
        walk.motion = clips.FirstOrDefault(c => c.name.ToLower().Contains("walk") || c.name.ToLower().Contains("run"))
                   ?? clips.LastOrDefault();

        AddTransition(idle, walk, "Speed", AnimatorConditionMode.Greater, 0.01f);
        AddTransition(walk, idle, "Speed", AnimatorConditionMode.Less,    0.01f);

        sm.defaultState = idle;
        AssetDatabase.SaveAssets();
        return ctrl;
    }

    /// <summary>Builds (or reuses) a simple looping single-state controller.</summary>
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

    /// <summary>Builds the Spikes controller: Idle retracted → Extend → Retract loop.</summary>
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

        // Auto-loop: idle → extend with exit time, extend → idle with exit time
        var t1 = idle.AddTransition(extend);
        t1.hasExitTime = true; t1.exitTime = 2.5f; t1.duration = 0f;

        var t2 = extend.AddTransition(idle);
        t2.hasExitTime = true; t2.exitTime = 1f; t2.duration = 0f;

        sm.defaultState = idle;
        AssetDatabase.SaveAssets();
        return ctrl;
    }

    /// <summary>Builds the Enemy controller with Speed, Hit, Die params.</summary>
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

        // Hit from any state
        var anyHit = sm.AddAnyStateTransition(hit);
        anyHit.AddCondition(AnimatorConditionMode.If, 0, "Hit");
        anyHit.hasExitTime = false; anyHit.duration = 0f;

        var hitBack = hit.AddTransition(idle);
        hitBack.hasExitTime = true; hitBack.exitTime = 1f; hitBack.duration = 0f;

        // Die from any state
        var anyDie = sm.AddAnyStateTransition(die);
        anyDie.AddCondition(AnimatorConditionMode.If, 0, "Die");
        anyDie.hasExitTime = false; anyDie.duration = 0f;

        sm.defaultState = idle;
        AssetDatabase.SaveAssets();
        return ctrl;
    }

    // ═════════════════════════════════════════════════════════════════════════
    //  Tilemap + GameObject helpers
    // ═════════════════════════════════════════════════════════════════════════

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

    // ═════════════════════════════════════════════════════════════════════════
    //  Animator helpers
    // ═════════════════════════════════════════════════════════════════════════

    private static void EnsureParam(AnimatorController ctrl, string name, AnimatorControllerParameterType type)
    {
        if (ctrl.parameters.Any(p => p.name == name)) return;
        ctrl.AddParameter(name, type);
    }

    private static void AddTransition(AnimatorState from, AnimatorState to,
        string param, AnimatorConditionMode mode, float threshold)
    {
        var t = from.AddTransition(to);
        t.AddCondition(mode, threshold, param);
        t.hasExitTime = false;
        t.duration = 0f;
    }

    // ═════════════════════════════════════════════════════════════════════════
    //  Misc helpers
    // ═════════════════════════════════════════════════════════════════════════

    private static T Load<T>(string path) where T : Object
        => AssetDatabase.LoadAssetAtPath<T>(path);

    private static Sprite FindSprite(Sprite[] arr, string name)
        => arr.FirstOrDefault(s => s.name == name);

    private static bool InBounds(int x, int y, int w, int h)
        => x >= 0 && x < w && y >= 0 && y < h;

    private static void SafeSet(char[,] map, int x, int y, char c)
    {
        if (InBounds(x, y, map.GetLength(0), map.GetLength(1)) && map[x, y] == ' ')
            map[x, y] = c;
    }

    private static void TrySet(char[,] map, int x, int y, char c, HashSet<Vector2Int> used)
    {
        if (!InBounds(x, y, map.GetLength(0), map.GetLength(1))) return;
        if (map[x, y] != '.') return;
        var v = new Vector2Int(x, y);
        if (used.Contains(v)) return;
        map[x, y] = c;
        used.Add(v);
    }

    private static void Shuffle<T>(System.Random rng, T[] arr)
    {
        for (int i = arr.Length - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (arr[i], arr[j]) = (arr[j], arr[i]);
        }
    }
}
