using UnityEngine;

/// <summary>
/// Enemy AI with:
/// - Detection radius chase behaviour
/// - 4-directional animation (Speed, Horizontal, Vertical params)
/// - Sprite flip for left/right movement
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

    private Rigidbody2D _rb;
    private Animator _animator;
    private SpriteRenderer _sr;
    private Transform _player;

    private int _currentHealth;
    private bool _isDead;
    private float _knockbackTimer;
    private Vector2 _knockbackDir;

    // ─── Animator parameter hashes (cached for performance) ─────────────────
    private static readonly int HashSpeed      = Animator.StringToHash("Speed");
    private static readonly int HashHorizontal = Animator.StringToHash("Horizontal");
    private static readonly int HashVertical   = Animator.StringToHash("Vertical");
    private static readonly int HashDie        = Animator.StringToHash("Die");
    private static readonly int HashHit        = Animator.StringToHash("Hit");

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

        PlayerController pc = FindAnyObjectByType<PlayerController>();
        if (pc != null) _player = pc.transform;
    }

    private void FixedUpdate()
    {
        if (_isDead) return;

        // Knockback overrides movement
        if (_knockbackTimer > 0f)
        {
            _knockbackTimer -= Time.fixedDeltaTime;
            _rb.MovePosition(_rb.position + _knockbackDir * knockbackForce * Time.fixedDeltaTime);
            return;
        }

        if (_player == null) return;

        float distance = Vector2.Distance(_rb.position, _player.position);

        if (distance < detectionRadius && distance > attackRadius)
        {
            Vector2 direction = ((Vector2)_player.position - _rb.position).normalized;
            _rb.MovePosition(_rb.position + direction * moveSpeed * Time.fixedDeltaTime);

            // ── Animation parameters ──────────────────────────────────────
            _animator.SetFloat(HashSpeed, 1f);
            _animator.SetFloat(HashHorizontal, direction.x);
            _animator.SetFloat(HashVertical, direction.y);

            // Flip sprite for left/right (only when moving more horizontally)
            if (_sr != null && Mathf.Abs(direction.x) > 0.1f)
                _sr.flipX = direction.x < 0f;
        }
        else
        {
            _animator.SetFloat(HashSpeed, 0f);
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Damage & Death
    // ─────────────────────────────────────────────────────────────────────────

    public void TakeDamage(int amount, Vector2 hitDirection)
    {
        if (_isDead) return;

        _currentHealth -= amount;
        _knockbackDir = hitDirection;
        _knockbackTimer = knockbackDuration;

        _animator.SetTrigger(HashHit);

        if (_currentHealth <= 0)
            Die();
    }

    private void Die()
    {
        _isDead = true;
        _rb.linearVelocity = Vector2.zero;
        _rb.bodyType = RigidbodyType2D.Kinematic;

        _animator.SetTrigger(HashDie);

        // Disable collider so the player doesn't get stuck on the corpse
        var col = GetComponent<Collider2D>();
        if (col != null) col.enabled = false;

        // Destroy after the death animation has had time to play
        Destroy(gameObject, 1.5f);
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Collision
    // ─────────────────────────────────────────────────────────────────────────

    private void OnCollisionEnter2D(Collision2D collision)
    {
        if (_isDead) return;
        if (collision.gameObject.GetComponent<PlayerController>() != null)
        {
            Debug.Log("Enemy hit the player!");
            // Plug in damage system here: playerController.TakeDamage(1);
        }
    }
}
