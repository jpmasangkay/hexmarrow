using System.Collections;
using UnityEngine;

/// <summary>
/// PickupFeedback — Idle bobbing & sparkle, magnet pull arc towards player on collect,
/// and Fx.png sparkle burst instantiation.
/// </summary>
public class PickupFeedback : MonoBehaviour
{
    [Header("Idle Animation")]
    public float bobAmplitude = 0.08f;
    public float bobFrequency = 2.5f;
    public float idleRotationSpeed = 45f;

    [Header("Magnet Pull")]
    public float detectRadius = 2.5f;
    public float magnetSpeed = 8f;
    public float arcHeight = 0.4f;

    [Header("Sparkle Particle Sprite (Fx.png)")]
    public Sprite sparkleSprite;

    private Vector3 _startPos;
    private Transform _player;
    private bool _isBeingCollected = false;
    private SpriteRenderer _sr;

    private void Start()
    {
        _startPos = transform.position;
        _sr = GetComponent<SpriteRenderer>();

        var playerObj = GameObject.FindWithTag("Player");
        if (playerObj == null)
        {
            var pc = FindAnyObjectByType<PlayerController>();
            if (pc != null) playerObj = pc.gameObject;
        }

        if (playerObj != null)
            _player = playerObj.transform;

        // Subtle random offset for bobbing
        _startPos += new Vector3(0f, Random.Range(0f, 0.1f), 0f);
    }

    private void Update()
    {
        if (_isBeingCollected) return;

        // Idle Bobbing
        float newY = _startPos.y + Mathf.Sin(Time.time * bobFrequency) * bobAmplitude;
        transform.position = new Vector3(_startPos.x, newY, _startPos.z);

        // Check magnet trigger distance
        if (_player != null)
        {
            float dist = Vector2.Distance(transform.position, _player.position);
            if (dist <= detectRadius)
            {
                StartCoroutine(MagnetPullRoutine());
            }
        }
    }

    private IEnumerator MagnetPullRoutine()
    {
        _isBeingCollected = true;
        Vector3 initialPos = transform.position;
        float elapsed = 0f;
        float duration = 0.35f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / duration;
            if (_player == null) break;

            Vector3 targetPos = _player.position;
            // Arc curve in final approach
            Vector3 currentPos = Vector3.Lerp(initialPos, targetPos, t);
            currentPos.y += Mathf.Sin(t * Mathf.PI) * arcHeight;
            transform.position = currentPos;

            yield return null;
        }

        SpawnSparkleBurst();
        Destroy(gameObject);
    }

    public void SpawnSparkleBurst()
    {
        var fxGO = new GameObject("CoinSparkleBurst");
        fxGO.transform.position = transform.position;

        var ps = fxGO.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = 0.3f;
        main.loop = false;
        main.startLifetime = 0.4f;
        main.startSpeed = 2.5f;
        main.startSize = 0.25f;
        main.startColor = new Color(1f, 0.9f, 0.3f, 1f);

        var emission = ps.emission;
        emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 8) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = 0.1f;

        var renderer = fxGO.GetComponent<ParticleSystemRenderer>();
        renderer.sortingLayerName = "Default";
        renderer.sortingOrder = 10;

        if (sparkleSprite != null)
        {
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = CreateQuadMesh();
            Material particleMat = new Material(Shader.Find("Sprites/Default"));
            particleMat.mainTexture = sparkleSprite.texture;
            renderer.material = particleMat;
        }

        ps.Play();
        Destroy(fxGO, 0.6f);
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
