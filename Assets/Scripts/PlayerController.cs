using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(Animator))]
[RequireComponent(typeof(SpriteRenderer))]
public class PlayerController : MonoBehaviour
{
    [Header("Movement Settings")]
    public float moveSpeed = 5f;

    private Rigidbody2D rb;
    private Animator animator;
    private SpriteRenderer spriteRenderer;
    
    private Vector2 movement;

    void Start()
    {
        rb = GetComponent<Rigidbody2D>();
        animator = GetComponent<Animator>();
        spriteRenderer = GetComponent<SpriteRenderer>();

        // Ensure gravity doesn't affect top-down character
        rb.gravityScale = 0f; 
        
        // Prevent rotation from physics collisions
        rb.freezeRotation = true;
    }

    void Update()
    {
        // 1. Get Input (New Input System)
        movement = Vector2.zero;
        
        if (Keyboard.current != null)
        {
            if (Keyboard.current.wKey.isPressed || Keyboard.current.upArrowKey.isPressed) movement.y += 1;
            if (Keyboard.current.sKey.isPressed || Keyboard.current.downArrowKey.isPressed) movement.y -= 1;
            if (Keyboard.current.dKey.isPressed || Keyboard.current.rightArrowKey.isPressed) movement.x += 1;
            if (Keyboard.current.aKey.isPressed || Keyboard.current.leftArrowKey.isPressed) movement.x -= 1;
        }

        if (Gamepad.current != null)
        {
            movement += Gamepad.current.leftStick.ReadValue();
        }

        // Normalize movement to prevent faster diagonal movement
        if (movement.sqrMagnitude > 1)
        {
            movement.Normalize();
        }

        // 2. Update Animations
        // If we are moving, set the animation parameters
        bool isMoving = movement.sqrMagnitude > 0.01f;
        if (HasParam("Speed")) animator.SetFloat("Speed", movement.sqrMagnitude);

        if (isMoving)
        {
            if (HasParam("Horizontal")) animator.SetFloat("Horizontal", movement.x);
            if (HasParam("Vertical")) animator.SetFloat("Vertical", movement.y);

            // Flip sprite based on horizontal direction
            if (movement.x > 0)
            {
                spriteRenderer.flipX = false;
            }
            else if (movement.x < 0)
            {
                spriteRenderer.flipX = true;
            }
        }
    }

    private bool HasParam(string name)
    {
        if (animator == null || animator.runtimeAnimatorController == null) return false;
        foreach (var p in animator.parameters)
            if (p.name == name) return true;
        return false;
    }

    void FixedUpdate()
    {
        // 3. Apply Movement via velocity so Rigidbody2D physics properly
        //    resolves collisions against walls (TilemapCollider2D).
        //    MovePosition can tunnel through colliders at low framerates;
        //    velocity lets the solver push the body back naturally.
        rb.linearVelocity = movement * moveSpeed;
    }

    public void TakeDamage(int amount)
    {
        // White-flash tint & camera screen shake
        StartCoroutine(HitFlashRoutine());
        SpawnHitSparkFx(transform.position);

        var cam = Camera.main != null ? Camera.main.GetComponent<CameraFollow>() : null;
        if (cam != null)
        {
            cam.TriggerShake(0.15f, 0.09f);
        }
    }

    private System.Collections.IEnumerator HitFlashRoutine()
    {
        if (spriteRenderer == null) yield break;
        Color origColor = spriteRenderer.color;
        spriteRenderer.color = Color.white * 3f; // Solid white flash tint for 2-3 frames
        yield return new WaitForSeconds(0.06f);
        spriteRenderer.color = origColor;
    }

    private void SpawnHitSparkFx(Vector3 pos)
    {
        var fxGO = new GameObject("PlayerHitSparkFx");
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
}
