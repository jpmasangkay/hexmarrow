using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// DungeonAtmosphere — Controls ambient dust motes, torch smoke, rising braziers embers,
/// ground-hugging mist, lighting events, and proximity tension cues.
/// </summary>
public class DungeonAtmosphere : MonoBehaviour
{
    [Header("Atmosphere Particle Sprites")]
    public Sprite fxParticleSprite;
    public Color warmDustColor = new Color(1f, 0.85f, 0.5f, 0.25f);
    public Color coolDustColor = new Color(0.4f, 0.6f, 0.9f, 0.2f);

    private ParticleSystem _dustSystem;
    private ParticleSystem _mistSystem;
    private Transform _playerTransform;

    private Volume _volume;
    private Vignette _vignette;
    private float _baseVignette = 0.20f;

    private void Start()
    {
        var player = GameObject.FindWithTag("Player");
        if (player != null)
            _playerTransform = player.transform;

        _volume = Object.FindAnyObjectByType<Volume>();
        if (_volume != null && _volume.profile != null)
            _volume.profile.TryGet(out _vignette);

        CreateDustParticleSystem();
        CreateMistParticleSystem();
        SetupBrazierEmbers();
        StartCoroutine(LightingEventsRoutine());
    }

    private void Update()
    {
        if (_playerTransform == null) return;

        if (_dustSystem != null)
        {
            _dustSystem.transform.position = _playerTransform.position;

            var nearestTorch = FindNearestTorch(_playerTransform.position);
            bool isNearTorch = (nearestTorch != null && Vector3.Distance(_playerTransform.position, nearestTorch.transform.position) < 4.0f);
            var main = _dustSystem.main;
            main.startColor = Color.Lerp(main.startColor.color, isNearTorch ? warmDustColor : coolDustColor, Time.deltaTime * 2f);
        }

        if (_mistSystem != null)
        {
            _mistSystem.transform.position = new Vector3(_playerTransform.position.x, _playerTransform.position.y - 0.5f, 0f);
        }

        // Screen-edge tension pulse when near danger
        bool nearDanger = IsNearSpikeOrAggroEnemy(_playerTransform.position, 2.5f);
        if (_vignette != null)
        {
            float targetVignette = nearDanger ? (_baseVignette + Mathf.PingPong(Time.time * 3f, 0.08f)) : _baseVignette;
            _vignette.intensity.value = Mathf.Lerp(_vignette.intensity.value, targetVignette, Time.deltaTime * 4f);
        }
    }

    private Transform FindNearestTorch(Vector3 pos)
    {
        var flickers = Object.FindObjectsByType<TorchFlicker>(FindObjectsInactive.Exclude);
        Transform closest = null;
        float minDist = float.MaxValue;
        foreach (var tf in flickers)
        {
            float d = Vector3.Distance(pos, tf.transform.position);
            if (d < minDist) { minDist = d; closest = tf.transform; }
        }
        return closest;
    }

    private bool IsNearSpikeOrAggroEnemy(Vector3 pos, float radius)
    {
        var spikes = Object.FindObjectsByType<SpikeTrap>(FindObjectsInactive.Exclude);
        foreach (var st in spikes)
        {
            if (Vector3.Distance(pos, st.transform.position) <= radius) return true;
        }

        var enemies = Object.FindObjectsByType<Enemy>(FindObjectsInactive.Exclude);
        foreach (var e in enemies)
        {
            if (Vector3.Distance(pos, e.transform.position) <= radius) return true;
        }

        return false;
    }

    private void CreateDustParticleSystem()
    {
        var dustGO = new GameObject("DungeonDustMotes");
        dustGO.transform.SetParent(transform, false);

        _dustSystem = dustGO.AddComponent<ParticleSystem>();
        _dustSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = _dustSystem.main;
        main.duration = 5f;
        main.loop = true;
        main.startLifetime = 4f;
        main.startSpeed = 0.25f;
        main.startSize = 0.15f;
        main.startColor = warmDustColor;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        var emission = _dustSystem.emission;
        emission.rateOverTime = 16;

        var shape = _dustSystem.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(16f, 12f, 1f);

        var velocity = _dustSystem.velocityOverLifetime;
        velocity.enabled = true;
        velocity.x = new ParticleSystem.MinMaxCurve(-0.12f, 0.12f);
        velocity.y = new ParticleSystem.MinMaxCurve(-0.05f, 0.18f);
        velocity.z = new ParticleSystem.MinMaxCurve(0f, 0f);

        var renderer = dustGO.GetComponent<ParticleSystemRenderer>();
        renderer.sortingLayerName = "Default";
        renderer.sortingOrder = 5;

        renderer.material = GetParticleMaterial(fxParticleSprite != null ? fxParticleSprite.texture : null);
        if (fxParticleSprite != null)
        {
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = CreateQuadMesh();
        }

        _dustSystem.Play();
    }

    private void CreateMistParticleSystem()
    {
        var mistGO = new GameObject("GroundMistLayer");
        mistGO.transform.SetParent(transform, false);

        _mistSystem = mistGO.AddComponent<ParticleSystem>();
        _mistSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = _mistSystem.main;
        main.duration = 6f;
        main.loop = true;
        main.startLifetime = 5f;
        main.startSpeed = 0.15f;
        main.startSize = 1.2f;
        main.startColor = new Color(0.35f, 0.45f, 0.55f, 0.08f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        var emission = _mistSystem.emission;
        emission.rateOverTime = 4;

        var shape = _mistSystem.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(18f, 6f, 1f);

        var renderer = mistGO.GetComponent<ParticleSystemRenderer>();
        renderer.sortingLayerName = "Default";
        renderer.sortingOrder = -7; // Floor level mist

        renderer.material = GetParticleMaterial(null);
        _mistSystem.Play();
    }

    public static void SetupBrazierEmbers()
    {
        var braziers = GameObject.FindObjectsByType<GameObject>(FindObjectsInactive.Include);
        foreach (var go in braziers)
        {
            if (go.name.Contains("Brazier") || go.name.Contains("FirePit"))
            {
                if (go.transform.Find("BrazierEmbers") == null)
                {
                    var emberGO = new GameObject("BrazierEmbers");
                    emberGO.transform.SetParent(go.transform, false);
                    emberGO.transform.localPosition = new Vector3(0f, 0.3f, 0f);

                    var ps = emberGO.AddComponent<ParticleSystem>();
                    ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    var main = ps.main;
                    main.duration = 2f;
                    main.loop = true;
                    main.startLifetime = 1.2f;
                    main.startSpeed = 0.6f;
                    main.startSize = 0.08f;
                    main.startColor = new Color(1f, 0.5f, 0.1f, 0.8f);

                    var emission = ps.emission;
                    emission.rateOverTime = 6;

                    var shape = ps.shape;
                    shape.shapeType = ParticleSystemShapeType.Cone;
                    shape.angle = 10f;
                    shape.radius = 0.1f;

                    var renderer = emberGO.GetComponent<ParticleSystemRenderer>();
                    renderer.sortingLayerName = "Default";
                    renderer.sortingOrder = 6;
                    renderer.material = GetParticleMaterial(null);

                    ps.Play();
                }
            }
        }
    }

    public static void AttachTorchSmoke(GameObject torchGO, Sprite smokeSprite)
    {
        var smokeGO = new GameObject("TorchSmokeParticles");
        smokeGO.transform.SetParent(torchGO.transform, false);
        smokeGO.transform.localPosition = new Vector3(0f, 0.4f, 0f);

        var ps = smokeGO.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = 2f;
        main.loop = true;
        main.startLifetime = 1.5f;
        main.startSpeed = 0.4f;
        main.startSize = 0.2f;
        main.startColor = new Color(0.8f, 0.8f, 0.8f, 0.3f);

        var emission = ps.emission;
        emission.rateOverTime = 2.5f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 15f;
        shape.radius = 0.05f;

        var renderer = smokeGO.GetComponent<ParticleSystemRenderer>();
        renderer.sortingLayerName = "Default";
        renderer.sortingOrder = 4;

        renderer.material = GetParticleMaterial(smokeSprite != null ? smokeSprite.texture : null);
        if (smokeSprite != null)
        {
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = CreateQuadMesh();
        }

        ps.Play();
    }

    private static Material GetParticleMaterial(Texture tex)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Particles/2D/Sprite-Unlit-Default");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("UI/Default");
        if (shader == null) shader = Shader.Find("Unlit/Transparent");

        Material mat = (shader != null) ? new Material(shader) : new Material(Shader.Find("Sprites/Default"));
        Texture targetTex = (tex != null) ? tex : Texture2D.whiteTexture;

        mat.mainTexture = targetTex;
        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", targetTex);

        return mat;
    }

    private IEnumerator LightingEventsRoutine()
    {
        while (true)
        {
            yield return new WaitForSeconds(Random.Range(15f, 30f));

            var torches = Object.FindObjectsByType<TorchFlicker>(FindObjectsInactive.Exclude);
            if (torches.Length > 0)
            {
                var torch = torches[Random.Range(0, torches.Length)];
                float origIntensity = torch.baseIntensity;
                torch.baseIntensity = 0.2f;
                yield return new WaitForSeconds(Random.Range(1.0f, 2.5f));
                torch.baseIntensity = origIntensity;
            }
        }
    }

    private static Mesh CreateQuadMesh()
    {
        Mesh mesh = new Mesh();
        mesh.vertices = new Vector3[] {
            new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, -0.5f, 0),
            new Vector3(-0.5f, 0.5f, 0), new Vector3(0.5f, 0.5f, 0)
        };
        mesh.uv = new Vector2[] {
            new Vector2(0, 0), new Vector2(1, 0),
            new Vector2(0, 1), new Vector2(1, 1)
        };
        mesh.triangles = new int[] { 0, 2, 1, 2, 3, 1 };
        return mesh;
    }
}
