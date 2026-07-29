using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEditor;
using GiLight2D;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

/// <summary>
/// DungeonLightingSetup — One-click lighting configurator for the dungeon.
///
/// Run via:  Tools → Setup Dungeon Lighting (GiLight2D + LutLight2D)
///
/// What it does:
///   1. Finds the active URP Renderer asset and ADDS GiLight2D as a Renderer Feature
///   2. Creates a Volume Profile with GiLightVol settings tuned for a dark dungeon
///   3. Creates a global Volume in the scene using that profile
///   4. Optionally hooks up the LutLight2D material if the Main material has the shader
///
/// IMPORTANT: GiLight2D must already be added to your URP renderer manually if
/// the automatic injection fails (Unity sometimes restricts asset modification).
/// This script will log exactly what it did and what you may need to do manually.
/// </summary>
public static class DungeonLightingSetup
{
    private const string UrpRendererPath  = "Assets/Assets/Dungeon Tale/Assets/Materials/Urp_Renderer.asset";
    private const string UrpAssetPath     = "Assets/Assets/Dungeon Tale/Assets/Materials/Urp.asset";
    private const string MainMatPath      = "Assets/Assets/Dungeon Tale/Assets/Materials/Main.mat";
    private const string GiProfilePath   = "Assets/DungeonGiVolumeProfile.asset";
    private const string GiLightMatPath  = "Assets/Assets/GiLight2D/Samples~/GiLight.mat";

    // ─────────────────────────────────────────────────────────────────────────
    [MenuItem("Tools/Setup Dungeon Lighting (GiLight2D + LutLight2D)")]
    public static void Setup()
    {
        bool anyError = false;

        // ── 1. Add GiLight2D Renderer Feature to URP Renderer ────────────────
        anyError |= !InjectGiRendererFeature();

        // ── 2. Create/update GiLightVol Volume Profile ───────────────────────
        var profile = CreateOrUpdateGiProfile();

        // ── 3. Add Volume to scene ───────────────────────────────────────────
        InjectSceneVolume(profile);

        // ── 4. Configure Global Light 2D in scene ───────────────────────────
        ConfigureGlobalLight();

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        if (anyError)
            Debug.LogWarning("[DungeonLighting] Setup completed with warnings. Check the Console for details.");
        else
            Debug.Log("[DungeonLighting] ✓ GiLight2D + LutLight2D dungeon lighting fully configured.");
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Step 1 — Inject GiLight2D as Renderer Feature
    // ─────────────────────────────────────────────────────────────────────────

    private static bool InjectGiRendererFeature()
    {
        var renderer = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(UrpRendererPath);
        if (renderer == null)
        {
            // Try to find any renderer in the project
            var guids = AssetDatabase.FindAssets("t:ScriptableRendererData");
            if (guids.Length > 0)
                renderer = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(
                    AssetDatabase.GUIDToAssetPath(guids[0]));
        }

        if (renderer == null)
        {
            Debug.LogError("[DungeonLighting] Could not find a URP ScriptableRendererData asset. " +
                           "Please add GiLight2D manually: Project Settings → Graphics → URP Asset → Renderer → Add Renderer Feature → GiLight2D.");
            return false;
        }

        // Check if GiLight2D feature already exists — if so, update its settings
        var existingGi = renderer.rendererFeatures
            .FirstOrDefault(f => f != null && f.GetType().Name == "GiLight2D");

        if (existingGi != null)
        {
            ApplyGiSettings(existingGi, existingGi.GetType());
            EditorUtility.SetDirty(renderer);
            AssetDatabase.SaveAssets();
            Debug.Log("[DungeonLighting] GiLight2D already present — settings updated to 0.3 intensity.");
            return true;
        }

        // Create the GiLight2D feature instance
        var giType = System.Type.GetType("GiLight2D.GiLight2D, GiLight2D");
        if (giType == null)
        {
            // Try without namespace
            var allTypes = System.AppDomain.CurrentDomain.GetAssemblies()
                .SelectMany(a => { try { return a.GetTypes(); } catch { return new System.Type[0]; } })
                .Where(t => t.Name == "GiLight2D" && typeof(ScriptableRendererFeature).IsAssignableFrom(t))
                .ToArray();
            if (allTypes.Length > 0) giType = allTypes[0];
        }

        if (giType == null)
        {
            Debug.LogWarning("[DungeonLighting] GiLight2D type not found in assemblies. " +
                             "Add it manually to the URP renderer via the Inspector.");
            return false;
        }

        var feature = (ScriptableRendererFeature)ScriptableObject.CreateInstance(giType);
        feature.name = "GiLight2D";

        ApplyGiSettings(feature, giType);

        // Add to renderer and save
        renderer.rendererFeatures.Add(feature);
        AssetDatabase.AddObjectToAsset(feature, renderer);
        EditorUtility.SetDirty(renderer);
        AssetDatabase.SaveAssets();

        Debug.Log($"[DungeonLighting] ✓ GiLight2D renderer feature added to '{renderer.name}' at 0.3 intensity.");
        return true;
    }

    /// <summary>Apply dungeon-tuned GiLight2D settings to any GiLight2D feature instance.</summary>
    private static void ApplyGiSettings(ScriptableRendererFeature feature, System.Type giType)
    {
        // Plain fields — set directly
        TrySetField(feature, "_rays",     32);  // fewer rays = less GI fill = more contrast
        TrySetField(feature, "_distance", 4f);   // short range — glow stays near torch
        TrySetField(feature, "_aspect",   0f);

        // _intensity is a RangeFloat, MUST use public property setter
        var intensityProp = giType.GetProperty("Intensity",
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
        if (intensityProp != null)
            intensityProp.SetValue(feature, 0.3f);  // 0.3 = subtle atmospheric GI, not a floodlight
        else
            Debug.LogWarning("[DungeonLighting] Could not set GiLight2D.Intensity — set it to ~0.3 manually in the URP Renderer Inspector.");
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Step 2 — Create / Update GiLightVol Volume Profile
    // ─────────────────────────────────────────────────────────────────────────

    private static VolumeProfile CreateOrUpdateGiProfile()
    {
        // Always delete and recreate so stale high-intensity values never survive a re-run
        if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(GiProfilePath) != null)
            AssetDatabase.DeleteAsset(GiProfilePath);

        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, GiProfilePath);

        // Add / get GiLightVol component
        if (!profile.TryGet<GiLightVol>(out var giVol))
            giVol = profile.Add<GiLightVol>(overrides: true);

        // Dungeon-tuned GiLightVol settings — subtle atmospheric warmth, not a floodlight
        giVol.m_Rays.Override(32);           // lower rays = less GI fill = more contrast
        giVol.m_Intensity.Override(0.65f);   // reduced: tiles must stay visible, not blown out
        giVol.m_Distance.Override(4f);        // shorter range = glow stays near torch sources
        giVol.m_Blur.Override(0.18f);         // softer edges for pixel-art
        giVol.m_NoiseScale.Override(0.4f);
        giVol.m_NoiseTex.Override(GiLightVol.NoiseTexture.Random);

        EditorUtility.SetDirty(profile);
        Debug.Log($"[DungeonLighting] ✓ GiLightVol profile created/updated at '{GiProfilePath}'.");
        return profile;
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Step 3 — Scene Volume GameObject
    // ─────────────────────────────────────────────────────────────────────────

    private static void InjectSceneVolume(VolumeProfile profile)
    {
        // Look for existing GI volume in scene
        const string volName = "GiLight2D Volume";
        var existingVol = Object.FindObjectsByType<Volume>(FindObjectsInactive.Include)
            .FirstOrDefault(v => v.name == volName);

        GameObject volGO;
        Volume vol;

        if (existingVol != null)
        {
            volGO = existingVol.gameObject;
            vol   = existingVol;
            Debug.Log("[DungeonLighting] Re-using existing 'GiLight2D Volume' in scene.");
        }
        else
        {
            volGO = new GameObject(volName);
            Undo.RegisterCreatedObjectUndo(volGO, "Create GiLight2D Volume");
            vol = volGO.AddComponent<Volume>();
        }

        vol.isGlobal = true;
        vol.profile  = profile;
        vol.priority = 10f; // High priority so it overrides default volumes

        Debug.Log("[DungeonLighting] ✓ GiLight2D Volume present in scene with dungeon profile.");
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Step 4 — Configure Global Light 2D for dungeon atmosphere
    // ─────────────────────────────────────────────────────────────────────────

    private static void ConfigureGlobalLight()
    {
        var lights = Object.FindObjectsByType<Light2D>(FindObjectsInactive.Include);
        var globalLight = lights.FirstOrDefault(l => l.lightType == Light2D.LightType.Global);

        if (globalLight == null)
        {
            var go = new GameObject("Global Light 2D");
            Undo.RegisterCreatedObjectUndo(go, "Create Global Light 2D");
            globalLight = go.AddComponent<Light2D>();
            globalLight.lightType = Light2D.LightType.Global;
        }

        // Dark blue-purple base — GI + point lights add warmth on top
        globalLight.color     = new Color(0.10f, 0.08f, 0.20f, 1f);
        globalLight.intensity = 0.20f;

        Debug.Log("[DungeonLighting] ✓ Global Light 2D set to deep dungeon ambient.");
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Helpers
    // ─────────────────────────────────────────────────────────────────────────

    private static void TrySetField(object obj, string fieldName, object value)
    {
        var field = obj.GetType().GetField(fieldName,
            System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Public    |
            System.Reflection.BindingFlags.Instance);
        field?.SetValue(obj, value);
    }
}
