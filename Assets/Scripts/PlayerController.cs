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
        animator.SetFloat("Speed", movement.sqrMagnitude);

        if (isMoving)
        {
            animator.SetFloat("Horizontal", movement.x);
            animator.SetFloat("Vertical", movement.y);
            
            // Optional: Flip sprite based on horizontal direction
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

    void FixedUpdate()
    {
        // 3. Apply Movement
        rb.MovePosition(rb.position + movement * moveSpeed * Time.fixedDeltaTime);
    }
}
