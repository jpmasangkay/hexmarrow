using System.Collections;
using UnityEngine;

/// <summary>
/// Enemy AI with:
/// - Detection radius chase behaviour & EnemyAwareness ('?' / '!') icons
/// - 4-directional animation (Speed, Horizontal, Vertical params)
/// - Sprite flip for left/right movement
/// - White-flash tint & spark bursts on hit & death
/// - Death trigger when health reaches 0
/// </summary>
[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(Animator))]
public class Enemy : MonoBehaviour
{
    [Header("Combat")]
    public float moveSpeed = 2f;
    public float detectionRadius = 5f;
    public float attackRadius = 0.6f;
    public int maxHealth = 3;

    [Header("Knockback")]
    public float knockbackForce = 4f;
    public float knockbackDuration = 0.15f;

    [Header("FX Sprites")]
    public Sprite sparkFxSprite;

    private Rigidbody2D _rb;
    private Animator _animator;
    private SpriteRenderer _sr;
    private Transform _player;
    private EnemyAwareness _awareness;

    private int _currentHealth;
    private bool _isDead;
    private float _knockbackTimer;
    private Vector2 _knockbackDir;
    private bool _hasController;

    // ─── Animator parameter hashes ─────────────────
    private static readonly int HashSpeed      = Animator.StringToHash("Speed");
    private static readonly int HashHorizontal = Animator.StringToHash("Horizontal");
    private static readonly int HashVertical   = Animator.StringToHash("Vertical");
    private static readonly int HashDie        = Animator.StringToHash("Die");
    private static readonly int HashHit        = Animator.StringToHash("Hit");

    private bool HasParam(int hash)
    {
        if (_animator.runtimeAnimatorController == null) return false;
        foreach (AnimatorControllerParameter p in _animator.parameters)
            if (p.nameHash == hash) return true;
        return false;
    }

    private void Start()
    {
        _rb = GetComponent<Rigidbody2D>();
        _animator = GetComponent<Animator>();
        _sr = GetComponent<SpriteRenderer>();

        _rb.bodyType = RigidbodyType2D.Dynamic;
        _rb.gravityScale = 0f;
        _rb.freezeRotation = true;
        _rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;

        _currentHealth = maxHealth;

        // Guarantee runtime wall repulsion if spawned near a wall composite collider
        Collider2D hitWall = Physics2D.OverlapCircle(transform.position, 0.45f);
        if (hitWall != null && hitWall.gameObject != gameObject && hitWall.GetComponent<CompositeCollider2D>() != null)
        {
            transform.position += Vector3.down * 0.85f;
        }

        _awareness = GetComponent<EnemyAwareness>();
        if (_awareness == null)
            _awareness = gameObject.AddComponent<EnemyAwareness>();

        _hasController = _animator.runtimeAnimatorController != null
                      && HasParam(HashSpeed)
                      && HasParam(HashHorizontal)
                      && HasParam(HashVertical)
                      && HasParam(HashDie)
                      && HasParam(HashHit);

        PlayerController pc = FindAnyObjectByType<PlayerController>();
        if (pc != null) _player = pc.transform;
    }

    private void FixedUpdate()
    {
        if (_isDead) return;

        if (_knockbackTimer > 0f)
        {
            _knockbackTimer -= Time.fixedDeltaTime;
            _rb.MovePosition(_rb.position + _knockbackDir * knockbackForce * Time.fixedDeltaTime);
            return;
        }

        if (_player == null) return;

        float distance = Vector2.Distance(_rb.position, _player.position);

        // Update Awareness State
        if (distance < detectionRadius * 1.5f && distance >= detectionRadius)
        {
            _awareness.SetState(EnemyAwareness.DetectionState.Suspicious);
        }
        else if (distance < detectionRadius)
        {
            _awareness.SetState(EnemyAwareness.DetectionState.Aggro);
        }
        else
        {
            _awareness.SetState(EnemyAwareness.DetectionState.Idle);
        }

        if (distance < detectionRadius && distance > attackRadius)
        {
            Vector2 direction = ((Vector2)_player.position - _rb.position).normalized;
            _rb.MovePosition(_rb.position + direction * moveSpeed * Time.fixedDeltaTime);

            if (_hasController)
            {
                _animator.SetFloat(HashSpeed, 1f);
                _animator.SetFloat(HashHorizontal, direction.x);
                _animator.SetFloat(HashVertical, direction.y);
            }

            if (_sr != null && Mathf.Abs(direction.x) > 0.1f)
                _sr.flipX = direction.x < 0f;
        }
        else
        {
            if (_hasController)
                _animator.SetFloat(HashSpeed, 0f);
        }
    }

    public void TakeDamage(int amount, Vector2 hitDirection)
    {
        if (_isDead) return;

        _currentHealth -= amount;
        _knockbackDir = hitDirection;
        _knockbackTimer = knockbackDuration;

        if (_hasController) _animator.SetTrigger(HashHit);

        // Hit flash + Spark burst
        StartCoroutine(HitFlashRoutine());
        SpawnSparkFx(transform.position);

        if (_currentHealth <= 0)
            Die();
    }

    private IEnumerator HitFlashRoutine()
    {
        if (_sr == null) yield break;
        Color origColor = _sr.color;
        _sr.color = Color.white * 3f; // Solid white flash tint for 2-3 frames
        yield return new WaitForSeconds(0.06f);
        _sr.color = origColor;
    }

    private void SpawnSparkFx(Vector3 pos)
    {
        var fxGO = new GameObject("SparkFxBurst");
        fxGO.transform.position = pos;

        var ps = fxGO.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = 0.2f;
        main.loop = false;
        main.startLifetime = 0.25f;
        main.startSpeed = 4f;
        main.startSize = 0.3f;
        main.startColor = new Color(1f, 0.85f, 0.4f, 1f);

        var emission = ps.emission;
        emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 10) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = 0.15f;

        ps.Play();
        Destroy(fxGO, 0.5f);
    }

    private void Die()
    {
        _isDead = true;
        _rb.linearVelocity = Vector2.zero;
        _rb.bodyType = RigidbodyType2D.Kinematic;

        if (_hasController) _animator.SetTrigger(HashDie);

        SpawnSparkFx(transform.position);

        var col = GetComponent<Collider2D>();
        if (col != null) col.enabled = false;

        Destroy(gameObject, 1.5f);
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        if (_isDead) return;
        var player = collision.gameObject.GetComponent<PlayerController>();
        if (player != null)
        {
            Debug.Log("[Enemy] Hit the player!");
            SpawnSparkFx(collision.contacts[0].point);
        }
    }
}
