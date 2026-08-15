using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEditor;
using UnityEngine.Tilemaps;
using GiLight2D;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

/// <summary>
/// DungeonLightingSetup — One-click lighting & visual atmosphere configurator for the dungeon.
///
/// Run via: Tools → Setup Dungeon Lighting (GiLight2D + LutLight2D)
/// </summary>
public static class DungeonLightingSetup
{
    private const string UrpRendererPath  = "Assets/Assets/Dungeon Tale/Assets/Materials/Urp_Renderer.asset";
    private const string UrpAssetPath     = "Assets/Assets/Dungeon Tale/Assets/Materials/Urp.asset";
    private const string MainMatPath      = "Assets/Assets/Dungeon Tale/Assets/Materials/Main.mat";
    private const string GiProfilePath   = "Assets/DungeonGiVolumeProfile.asset";
    private const string AtlasPath        = "Assets/Assets/Dungeon Tale/Assets/Sprites/Atlas.png";
    private const string FxPath           = "Assets/Assets/Dungeon Tale/Assets/Sprites/Fx.png";
    private const string BubblesPath      = "Assets/Assets/Dungeon Tale/Assets/Sprites/Bubbles.png";

    // ─────────────────────────────────────────────────────────────────────────
    [MenuItem("Tools/Setup Dungeon Lighting (GiLight2D + LutLight2D)")]
    public static void Setup()
    {
        bool anyError = false;

        // ── 1. Add GiLight2D Renderer Feature to URP Renderer ────────────────
        anyError |= !InjectGiRendererFeature();

        // ── 2. Create/update GiLightVol Volume Profile & Post-Processing ──────
        var profile = CreateOrUpdateGiProfile();

        // ── 3. Add Volume to scene ───────────────────────────────────────────
        InjectSceneVolume(profile);

        // ── 4. Configure Global Light 2D (Warm near-black ambient intensity 0.10f)
        ConfigureGlobalLight();

        // ── 5. Run Atmosphere & Lighting Extension Passes ─────────────────────
        SetupTorchLights();
        SetupShadowCasters();
        SetupMixedLightSources();
        SetupAmbientFx();
        SetupPickupFx();
        SetupEnemyAwarenessIcons();
        SetupFloorWallVariety();
        SetupRoomState();

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        if (anyError)
            Debug.LogWarning("[DungeonLighting] Setup completed with warnings. Check the Console for details.");
        else
            Debug.Log("[DungeonLighting] ✓ Dungeon Tale Lighting, Shadows, Atmosphere & Room State fully configured.");
    }

    private static bool InjectGiRendererFeature()
    {
        var renderer = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(UrpRendererPath);
        if (renderer == null)
        {
            var guids = AssetDatabase.FindAssets("t:ScriptableRendererData");
            if (guids.Length > 0)
                renderer = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(
                    AssetDatabase.GUIDToAssetPath(guids[0]));
        }

        if (renderer == null)
        {
            Debug.LogError("[DungeonLighting] Could not find a URP ScriptableRendererData asset.");
            return false;
        }

        var existingGi = renderer.rendererFeatures
            .FirstOrDefault(f => f != null && f.GetType().Name == "GiLight2D");

        if (existingGi != null)
        {
            ApplyGiSettings(existingGi, existingGi.GetType());
            EditorUtility.SetDirty(renderer);
            AssetDatabase.SaveAssets();
            return true;
        }

        var giType = System.Type.GetType("GiLight2D.GiLight2D, GiLight2D");
        if (giType == null)
        {
            var allTypes = System.AppDomain.CurrentDomain.GetAssemblies()
                .SelectMany(a => { try { return a.GetTypes(); } catch { return new System.Type[0]; } })
                .Where(t => t.Name == "GiLight2D" && typeof(ScriptableRendererFeature).IsAssignableFrom(t))
                .ToArray();
            if (allTypes.Length > 0) giType = allTypes[0];
        }

        if (giType == null) return false;

        var feature = (ScriptableRendererFeature)ScriptableObject.CreateInstance(giType);
        feature.name = "GiLight2D";

        ApplyGiSettings(feature, giType);

        renderer.rendererFeatures.Add(feature);
        AssetDatabase.AddObjectToAsset(feature, renderer);
        EditorUtility.SetDirty(renderer);
        AssetDatabase.SaveAssets();

        return true;
    }

    private static void ApplyGiSettings(ScriptableRendererFeature feature, System.Type giType)
    {
        TrySetField(feature, "_rays",     32);
        TrySetField(feature, "_distance", 4.5f);
        TrySetField(feature, "_aspect",   0f);

        var intensityProp = giType.GetProperty("Intensity",
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
        if (intensityProp != null)
            intensityProp.SetValue(feature, 0.3f);
    }

    private static VolumeProfile CreateOrUpdateGiProfile()
    {
        if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(GiProfilePath) != null)
            AssetDatabase.DeleteAsset(GiProfilePath);

        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, GiProfilePath);

        if (!profile.TryGet<GiLightVol>(out var giVol))
            giVol = profile.Add<GiLightVol>(overrides: true);

        giVol.m_Rays.Override(32);
        giVol.m_Intensity.Override(0.45f);
        giVol.m_Distance.Override(4.5f);
        giVol.m_Blur.Override(0.18f);
        giVol.m_NoiseScale.Override(0.4f);
        giVol.m_NoiseTex.Override(GiLightVol.NoiseTexture.Random);

        // Vignette
        if (!profile.TryGet<Vignette>(out var vignette))
            vignette = profile.Add<Vignette>(overrides: true);

        vignette.intensity.Override(0.20f);
        vignette.color.Override(Color.black);
        vignette.smoothness.Override(0.4f);

        // Color Adjustments
        if (!profile.TryGet<ColorAdjustments>(out var colorAdj))
            colorAdj = profile.Add<ColorAdjustments>(overrides: true);
        colorAdj.postExposure.Override(-0.3f);
        colorAdj.saturation.Override(-12f);
        colorAdj.colorFilter.Override(new Color(1.0f, 0.92f, 0.82f));

        // Bloom
        if (!profile.TryGet<Bloom>(out var bloom))
            bloom = profile.Add<Bloom>(overrides: true);
        bloom.threshold.Override(0.85f);
        bloom.intensity.Override(0.4f);
        bloom.scatter.Override(0.7f);

        // Film Grain
        if (!profile.TryGet<FilmGrain>(out var grain))
            grain = profile.Add<FilmGrain>(overrides: true);
        grain.type.Override(FilmGrainLookup.Thin1);
        grain.intensity.Override(0.20f);

        EditorUtility.SetDirty(profile);
        return profile;
    }

    private static void InjectSceneVolume(VolumeProfile profile)
    {
        const string volName = "GiLight2D Volume";
        var existingVol = Object.FindObjectsByType<Volume>(FindObjectsInactive.Include)
            .FirstOrDefault(v => v.name == volName);

        GameObject volGO;
        Volume vol;

        if (existingVol != null)
        {
            volGO = existingVol.gameObject;
            vol   = existingVol;
        }
        else
        {
            volGO = new GameObject(volName);
            Undo.RegisterCreatedObjectUndo(volGO, "Create GiLight2D Volume");
            vol = volGO.AddComponent<Volume>();
        }

        vol.isGlobal = true;
        vol.profile  = profile;
        vol.priority = 10f;
    }

    public static void ConfigureGlobalLight()
    {
        var lights = Object.FindObjectsByType<Light2D>(FindObjectsInactive.Include);
        var globalLights = lights.Where(l => l.lightType == Light2D.LightType.Global || l.name.Contains("Global")).ToList();

        // Enforce single-source global light governance: purge all extra global lights
        if (globalLights.Count > 1)
        {
            for (int i = 1; i < globalLights.Count; i++)
            {
                if (globalLights[i] != null && globalLights[i].gameObject != null)
                    Object.DestroyImmediate(globalLights[i].gameObject);
            }
        }

        var globalLight = globalLights.FirstOrDefault();
        if (globalLight == null)
        {
            var go = new GameObject("Global Light 2D");
            Undo.RegisterCreatedObjectUndo(go, "Create Global Light 2D");
            globalLight = go.AddComponent<Light2D>();
            globalLight.lightType = Light2D.LightType.Global;
        }

        globalLight.lightType = Light2D.LightType.Global;
        // Warm, readable dungeon ambient (0.45f intensity, rich warm charcoal tint)
        globalLight.color     = new Color(0.36f, 0.32f, 0.42f, 1.0f);
        globalLight.intensity = 0.45f;
    }

    public static void SetupTorchLights()
    {
        var torchObjs = GameObject.FindObjectsByType<GameObject>(FindObjectsInactive.Include)
            .Where(go => go.name.StartsWith("Torch") && !go.name.Contains("Light") && !go.name.Contains("Smoke")).ToArray();

        foreach (var torch in torchObjs)
        {
            // Remove any nested child light GameObjects if present from older generators
            var childLights = torch.GetComponentsInChildren<Light2D>()
                .Where(l => l.gameObject != torch).ToArray();
            foreach (var cl in childLights)
            {
                if (cl != null && cl.gameObject != null)
                    Object.DestroyImmediate(cl.gameObject);
            }

            var light2D = torch.GetComponent<Light2D>();
            if (light2D == null)
                light2D = torch.AddComponent<Light2D>();

            light2D.lightType = Light2D.LightType.Point;
            light2D.color = new Color(1f, 0.72f, 0.22f, 1f); // Rich warm amber #FFB838
            light2D.intensity = 1.45f;
            light2D.pointLightOuterRadius = 6.5f;
            light2D.pointLightInnerRadius = 0.4f;
            light2D.shadowsEnabled = true;
            light2D.shadowIntensity = 0.55f;

            var tf = torch.GetComponent<TorchFlicker>();
            if (tf == null)
                tf = torch.AddComponent<TorchFlicker>();
        }
        Debug.Log($"[DungeonLighting] SetupTorchLights configured {torchObjs.Length} torch(es).");
    }

    public static void SetupShadowCasters()
    {
        var wallMap = Object.FindObjectsByType<Tilemap>(FindObjectsInactive.Include)
            .FirstOrDefault(t => t.name.Contains("Wall"));

        if (wallMap != null)
        {
            var shadowCaster = wallMap.GetComponent<ShadowCaster2D>();
            if (shadowCaster == null)
            {
                shadowCaster = wallMap.gameObject.AddComponent<ShadowCaster2D>();
                shadowCaster.selfShadows = true;
            }
        }

        var props = Object.FindObjectsByType<SpriteRenderer>(FindObjectsInactive.Include)
            .Where(sr => sr.name.Contains("Statue") || sr.name.Contains("Pillar") || sr.name.Contains("Prop_Vase"));

        foreach (var prop in props)
        {
            if (prop.GetComponent<ShadowCaster2D>() == null)
            {
                var sc = prop.gameObject.AddComponent<ShadowCaster2D>();
                sc.selfShadows = true;
            }
        }
        Debug.Log("[DungeonLighting] SetupShadowCasters added ShadowCaster2D to walls & obstacles.");
    }

    public static void SetupMixedLightSources()
    {
        var braziers = Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include)
            .Where(go => go.name.Contains("Brazier") || go.name.Contains("FirePit"));

        foreach (var b in braziers)
        {
            var l = b.GetComponentInChildren<Light2D>();
            if (l == null)
            {
                var lGO = new GameObject("BrazierLight");
                lGO.transform.SetParent(b.transform, false);
                l = lGO.AddComponent<Light2D>();
            }
            l.lightType = Light2D.LightType.Point;
            l.color = new Color(1f, 0.45f, 0.15f, 1f);
            l.intensity = 1.3f;
            l.pointLightOuterRadius = 4.2f;
            l.shadowsEnabled = true;
        }

        var runeDecals = Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include)
            .Where(go => go.name.Contains("Rune") || go.name.Contains("Arcane") || go.name.Contains("Shrine"));

        foreach (var r in runeDecals)
        {
            var l = r.GetComponentInChildren<Light2D>();
            if (l == null)
            {
                var lGO = new GameObject("RuneLight");
                lGO.transform.SetParent(r.transform, false);
                l = lGO.AddComponent<Light2D>();
            }
            l.lightType = Light2D.LightType.Point;
            l.color = new Color(0.35f, 0.75f, 1f, 1f);
            l.intensity = 1.1f;
            l.pointLightOuterRadius = 3.2f;
            l.shadowsEnabled = false;
        }

        var doors = Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include)
            .Where(go => go.name.Contains("Door") || go.name.Contains("Gate"));

        foreach (var d in doors)
        {
            if (d.transform.Find("DoorGlow") == null)
            {
                var glowGO = new GameObject("DoorGlow");
                glowGO.transform.SetParent(d.transform, false);
                glowGO.transform.localPosition = new Vector3(0f, -0.3f, 0f);

                var l = glowGO.AddComponent<Light2D>();
                l.lightType = Light2D.LightType.Point;
                l.color = new Color(1f, 0.85f, 0.5f, 0.8f);
                l.intensity = 0.9f;
                l.pointLightOuterRadius = 2.0f;
            }
        }
        Debug.Log("[DungeonLighting] SetupMixedLightSources configured braziers, rune lights, and door glow.");
    }

    public static void SetupAmbientFx()
    {
        var atmo = Object.FindAnyObjectByType<DungeonAtmosphere>();
        if (atmo == null)
        {
            var atmoGO = new GameObject("DungeonAtmosphere");
            atmo = atmoGO.AddComponent<DungeonAtmosphere>();
        }

        var fxSprites = AssetDatabase.LoadAllAssetsAtPath(FxPath).OfType<Sprite>().ToArray();
        Sprite smokeSprite = fxSprites.FirstOrDefault(s => s.name.Contains("Smoke") || s.name.Contains("Dust"));

        var torches = Object.FindObjectsByType<TorchFlicker>(FindObjectsInactive.Include);
        foreach (var t in torches)
        {
            if (t.transform.Find("TorchSmokeParticles") == null)
            {
                DungeonAtmosphere.AttachTorchSmoke(t.gameObject, smokeSprite);
            }
        }
        Debug.Log("[DungeonLighting] SetupAmbientFx initialized dust motes & torch smoke.");
    }

    public static void SetupPickupFx()
    {
        var fxSprites = AssetDatabase.LoadAllAssetsAtPath(FxPath).OfType<Sprite>().ToArray();
        Sprite sparkleSprite = fxSprites.FirstOrDefault(s => s.name.Contains("Sparkle") || s.name.Contains("Fx"));

        var coins = Object.FindObjectsByType<Coin>(FindObjectsInactive.Include);
        foreach (var coin in coins)
        {
            var feedback = coin.GetComponent<PickupFeedback>();
            if (feedback == null)
                feedback = coin.gameObject.AddComponent<PickupFeedback>();

            feedback.sparkleSprite = sparkleSprite;
        }
        Debug.Log($"[DungeonLighting] SetupPickupFx attached PickupFeedback to {coins.Length} coins.");
    }

    public static void SetupEnemyAwarenessIcons()
    {
        var bubbleSprites = AssetDatabase.LoadAllAssetsAtPath(BubblesPath).OfType<Sprite>().ToArray();
        Sprite qSprite = bubbleSprites.FirstOrDefault(s => s.name.Contains("Bubbles_0") || s.name.Contains("0"));
        Sprite eSprite = bubbleSprites.FirstOrDefault(s => s.name.Contains("Bubbles_1") || s.name.Contains("1"));

        var enemies = Object.FindObjectsByType<Enemy>(FindObjectsInactive.Include);
        foreach (var enemy in enemies)
        {
            var awareness = enemy.GetComponent<EnemyAwareness>();
            if (awareness == null)
                awareness = enemy.gameObject.AddComponent<EnemyAwareness>();

            awareness.questionMarkSprite = qSprite;
            awareness.exclamationMarkSprite = eSprite;
        }
        Debug.Log($"[DungeonLighting] SetupEnemyAwarenessIcons configured {enemies.Length} enemies.");
    }

    public static void SetupFloorWallVariety()
    {
        // Clears any previously scattered decal game objects so the wood floor is 100% clean and continuous
        Transform decalRoot = GameObject.Find("--- Floor Decals ---")?.transform;
        if (decalRoot != null)
        {
            for (int i = decalRoot.childCount - 1; i >= 0; i--)
            {
                var child = decalRoot.GetChild(i);
                if (child != null && child.gameObject != null)
                    Object.DestroyImmediate(child.gameObject);
            }
        }
        Debug.Log("[DungeonLighting] SetupFloorWallVariety cleared floor decal layer for continuous floor wood.");
    }

    public static void SetupRoomState()
    {
        var roomCtrl = Object.FindAnyObjectByType<RoomStateController>();
        if (roomCtrl == null)
        {
            var go = new GameObject("RoomStateController");
            roomCtrl = go.AddComponent<RoomStateController>();
        }
        Debug.Log("[DungeonLighting] SetupRoomState controller active.");
    }

    private static void TrySetField(object obj, string fieldName, object value)
    {
        var field = obj.GetType().GetField(fieldName,
            System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Public    |
            System.Reflection.BindingFlags.Instance);
        field?.SetValue(obj, value);
    }
}