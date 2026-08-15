using UnityEngine;

public enum RoomType
{
    Normal,
    Treasure,
    Prison,
    Boss,
    Shrine
}

/// <summary>
/// RoomLightProfile — ScriptableObject defining room mood, color bias, GI lighting tint,
/// URP Vignette intensity, and atmospheric ambient particle colors.
/// </summary>
[CreateAssetMenu(fileName = "RoomLightProfile", menuName = "Dungeon Tale/Room Light Profile")]
public class RoomLightProfile : ScriptableObject
{
    public RoomType roomType = RoomType.Normal;

    [Header("Global Ambient Light")]
    public Color globalLightColor = new Color(0.38f, 0.38f, 0.45f, 1f); // cool gray-blue
    [Range(0.1f, 0.5f)]
    public float globalLightIntensity = 0.28f;

    [Header("GI Light Volume Color Tint")]
    public Color giColorTint = new Color(1f, 0.75f, 0.45f, 1f);

    [Header("URP Vignette Override")]
    [Range(0.05f, 0.5f)]
    public float vignetteIntensity = 0.20f;
    public Color vignetteColor = Color.black;

    [Header("Ambient Particle Color")]
    public Color ambientParticleColor = new Color(1f, 0.85f, 0.6f, 0.4f);

    public static RoomLightProfile CreateDefault(RoomType type)
    {
        var profile = CreateInstance<RoomLightProfile>();
        profile.roomType = type;

        switch (type)
        {
            case RoomType.Treasure:
                profile.globalLightColor = new Color(0.55f, 0.45f, 0.25f, 1f); // Warm gold tint
                profile.giColorTint = new Color(1f, 0.84f, 0.34f, 1f);
                profile.globalLightIntensity = 0.32f;
                profile.vignetteIntensity = 0.18f;
                profile.ambientParticleColor = new Color(1f, 0.9f, 0.4f, 0.5f);
                break;
            case RoomType.Prison:
                profile.globalLightColor = new Color(0.28f, 0.35f, 0.30f, 1f); // Desaturated green-gray
                profile.giColorTint = new Color(0.45f, 0.60f, 0.48f, 1f);
                profile.globalLightIntensity = 0.24f;
                profile.vignetteIntensity = 0.25f;
                profile.ambientParticleColor = new Color(0.4f, 0.7f, 0.5f, 0.35f);
                break;
            case RoomType.Boss:
            case RoomType.Shrine:
                profile.globalLightColor = new Color(0.32f, 0.25f, 0.42f, 1f); // Cold violet tint
                profile.giColorTint = new Color(0.65f, 0.42f, 0.90f, 1f);
                profile.globalLightIntensity = 0.26f;
                profile.vignetteIntensity = 0.28f;
                profile.ambientParticleColor = new Color(0.7f, 0.5f, 1f, 0.45f);
                break;
            case RoomType.Normal:
            default:
                profile.globalLightColor = new Color(0.35f, 0.36f, 0.42f, 1f);
                profile.giColorTint = new Color(1f, 0.70f, 0.45f, 1f);
                profile.globalLightIntensity = 0.28f;
                profile.vignetteIntensity = 0.20f;
                profile.ambientParticleColor = new Color(0.9f, 0.8f, 0.6f, 0.4f);
                break;
        }

        return profile;
    }
}
