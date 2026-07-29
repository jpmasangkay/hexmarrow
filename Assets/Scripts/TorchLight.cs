using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Attach to a Torch prefab's child Light2D GameObject.
/// Animates the light intensity with smooth Perlin-noise flicker,
/// giving the dungeon warm atmospheric lighting.
/// </summary>
[RequireComponent(typeof(Light2D))]
public class TorchLight : MonoBehaviour
{
    [Header("Flicker Settings")]
    [Tooltip("Base intensity of the light when not flickering.")]
    public float baseIntensity = 1.4f;

    [Tooltip("Maximum random deviation from base intensity.")]
    public float flickerAmount = 0.45f;

    [Tooltip("How fast the flicker cycles (higher = more rapid).")]
    public float flickerSpeed = 3.8f;

    [Tooltip("Unique time offset so torches are not all in sync.")]
    private float timeOffset;

    [Header("Radius Pulse")]
    [Tooltip("Base outer radius of the light cone.")]
    public float baseRadius = 5.5f;

    [Tooltip("How much the radius subtly pulses.")]
    public float radiusPulse = 0.35f;

    private Light2D _light;

    private void Awake()
    {
        _light = GetComponent<Light2D>();
        // Give each torch a random offset so they flicker independently
        timeOffset = Random.Range(0f, 100f);

        _light.color = new Color(1f, 0.68f, 0.18f, 1f);   // rich amber-gold
        _light.intensity = baseIntensity;
        _light.pointLightOuterRadius = baseRadius;
    }

    private void Update()
    {
        float t = Time.time * flickerSpeed + timeOffset;

        // Layer two Perlin noise samples for organic, non-repeating flicker
        float noise1 = Mathf.PerlinNoise(t, 0f);
        float noise2 = Mathf.PerlinNoise(t * 0.37f, 99f);
        float noise3 = Mathf.PerlinNoise(t * 1.7f, 53f); // fast micro-flicker
        float combined = (noise1 * 0.55f + noise2 * 0.3f + noise3 * 0.15f);

        _light.intensity = baseIntensity + (combined - 0.5f) * 2f * flickerAmount;
        _light.pointLightOuterRadius = baseRadius + (Mathf.PerlinNoise(t * 0.4f, 42f) - 0.5f) * 2f * radiusPulse;
    }
}
