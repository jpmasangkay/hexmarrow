using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// TorchFlicker — Authoritative per-torch local light & shadow controller with rich amber glow,
/// multi-frequency Perlin flicker, breathing radius, dynamic shadow coupling, and floor light pool.
/// </summary>
[RequireComponent(typeof(Light2D))]
public class TorchFlicker : MonoBehaviour
{
    [Header("Light Color & Radius")]
    [Tooltip("Rich amber torchlight color (#FFAE2E).")]
    public Color torchColor = new Color(1f, 0.68f, 0.18f, 1f);

    [Tooltip("Base intensity (balanced 1.05f).")]
    public float baseIntensity = 1.05f;

    [Tooltip("Outer light radius in world units (4.0f).")]
    public float baseRadius = 4.0f;

    [Tooltip("Inner light radius (soft falloff).")]
    public float innerRadius = 0.3f;

    [Header("Flicker Animation")]
    [Tooltip("Flicker speed in Hz (3 - 6Hz).")]
    public float flickerFrequency = 4.2f;

    [Tooltip("Flicker amplitude (±20% deviation).")]
    public float flickerAmplitude = 0.22f;

    [Tooltip("Radius pulse amount.")]
    public float radiusPulse = 0.25f;

    [Header("Floor Light Pool Decal")]
    public bool spawnFloorLightPool = true;
    public Color lightPoolColor = new Color(1f, 0.62f, 0.2f, 0.35f);

    private Light2D _light;
    private float _timeOffset;
    private float _randomIntensityMod;
    private SpriteRenderer _floorPoolSR;

    private void Awake()
    {
        _light = GetComponent<Light2D>();
        if (_light == null)
            _light = GetComponentInChildren<Light2D>();

        _timeOffset = Random.Range(0f, 100f);
        _randomIntensityMod = Random.Range(0.95f, 1.05f);

        if (_light != null)
        {
            _light.lightType = Light2D.LightType.Point;
            _light.color = torchColor;
            _light.pointLightOuterRadius = baseRadius;
            _light.pointLightInnerRadius = innerRadius;
            _light.intensity = baseIntensity * _randomIntensityMod;
            _light.shadowsEnabled = true;
            _light.shadowIntensity = 0.65f;
        }
    }

    private void Start()
    {
        if (spawnFloorLightPool && _floorPoolSR == null)
        {
            CreateFloorLightPool();
        }

        // Remove duplicate TorchLight component if present to avoid dual-noise conflict
        var duplicateTorchLight = GetComponent<TorchLight>();
        if (duplicateTorchLight != null)
        {
            Destroy(duplicateTorchLight);
        }

        // Purge duplicate Light2D child objects if more than one exists under this torch
        var lights = GetComponentsInChildren<Light2D>();
        if (lights.Length > 1)
        {
            for (int i = 1; i < lights.Length; i++)
            {
                if (lights[i] != null && lights[i].gameObject != gameObject)
                    Destroy(lights[i].gameObject);
            }
        }
    }

    private void Update()
    {
        float t = (Time.time + _timeOffset) * flickerFrequency;

        // Blended multi-octave Perlin noise for organic flickering
        float noise1 = Mathf.PerlinNoise(t, 0f);
        float noise2 = Mathf.PerlinNoise(t * 0.43f, 77f);
        float noise3 = Mathf.PerlinNoise(t * 1.7f, 123f);
        float combinedNoise = (noise1 * 0.55f + noise2 * 0.30f + noise3 * 0.15f) - 0.5f;

        float targetIntensity = (baseIntensity * _randomIntensityMod) + (combinedNoise * 2f * flickerAmplitude);
        _light.intensity = Mathf.Max(0.2f, targetIntensity);

        float radiusNoise = Mathf.PerlinNoise(t * 0.4f, 19f) - 0.5f;
        _light.pointLightOuterRadius = Mathf.Max(1.5f, baseRadius + (radiusNoise * 2f * radiusPulse));

        // Coupled shadow breathing: shadows expand and pulse with flame intensity
        _light.shadowIntensity = Mathf.Clamp(0.65f + (combinedNoise * 0.2f), 0.5f, 0.9f);

        if (_floorPoolSR != null)
        {
            Color c = lightPoolColor;
            c.a = lightPoolColor.a * (_light.intensity / baseIntensity);
            _floorPoolSR.color = c;
        }
    }

    private void CreateFloorLightPool()
    {
        var poolGO = new GameObject("FloorLightPool");
        poolGO.transform.SetParent(transform, false);
        poolGO.transform.localPosition = new Vector3(0f, -0.4f, 0f);

        _floorPoolSR = poolGO.AddComponent<SpriteRenderer>();
        _floorPoolSR.sprite = CreateRadialGradientSprite();
        _floorPoolSR.color = lightPoolColor;
        _floorPoolSR.sortingLayerName = "Default";
        _floorPoolSR.sortingOrder = -8; // On floor tile level, above base floor
    }

    private static Sprite CreateRadialGradientSprite()
    {
        int res = 64;
        Texture2D tex = new Texture2D(res, res, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        tex.wrapMode = TextureWrapMode.Clamp;

        Vector2 center = new Vector2(res * 0.5f, res * 0.5f);
        float maxRadius = res * 0.5f;

        for (int y = 0; y < res; y++)
        {
            for (int x = 0; x < res; x++)
            {
                float dist = Vector2.Distance(new Vector2(x, y), center);
                float norm = Mathf.Clamp01(dist / maxRadius);
                float alpha = Mathf.SmoothStep(1f, 0f, norm);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, res, res), new Vector2(0.5f, 0.5f), 16f);
    }
}
