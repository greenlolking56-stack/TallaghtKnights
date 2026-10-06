using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerController : MonoBehaviour
{
    public float moveSpeed = 5f;
    public enum Plane { XZ, XY }
    public Plane movementPlane = Plane.XZ;

    private Rigidbody rb;
    private Vector2 movement;
    [SerializeField] private Animator animator;
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private UnityEngine.InputSystem.InputActionReference moveAction;
    //[SerializeField] private UnityEngine.InputSystem.InputActionReference jumpAction;
    [SerializeField] private float jumpForce = 5f;
    [SerializeField] private Transform groundCheck;
    [SerializeField] private float groundCheckRadius = 0.15f;
    [SerializeField] private LayerMask groundMask;
    [SerializeField] private bool debugJump = true;
    [SerializeField] private float minJumpRepeatTime = 0.15f;
    private float lastJumpTime = -10f;

    private Vector2 moveInput;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        if (animator == null) animator = GetComponent<Animator>();
        if (spriteRenderer == null) spriteRenderer = GetComponentInChildren<SpriteRenderer>();
        // ensure reliable collision behavior for fast movement/jumps
        if (rb != null)
        {
            rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
        }
    }

    void OnEnable()
    {
        if (moveAction?.action != null)
        {
            moveAction.action.Enable();
            moveAction.action.performed += OnMove;
            moveAction.action.canceled += OnMove;
        }
        //if (jumpAction?.action != null)
        //{
        //    jumpAction.action.Enable();
        //    // subscribe to performed; started is left out to avoid duplicates, but we'll tolerate
        //    // multiple phases by guarding with a small cooldown in OnJump
        //    jumpAction.action.performed += OnJump;
        //    jumpAction.action.started += OnJump;
        //}
    }

    void OnDisable()
    {
        if (moveAction?.action != null)
        {
            moveAction.action.performed -= OnMove;
            moveAction.action.canceled -= OnMove;
            moveAction.action.Disable();
        }
        //if (jumpAction?.action != null)
        //{
        //    jumpAction.action.performed -= OnJump;
        //    jumpAction.action.started -= OnJump;
        //    jumpAction.action.Disable();
        //}
    }

    private void OnMove(InputAction.CallbackContext ctx)
    {
        moveInput = ctx.ReadValue<Vector2>();
    }

    //private void OnJump(InputAction.CallbackContext ctx)
    //{
    //    //if (debugJump) Debug.Log($"OnJump invoked. phase={ctx.phase} time={Time.time}");

    //    // prevent duplicate callbacks (started+performed) from applying multiple impulses
    //    if (Time.time - lastJumpTime < minJumpRepeatTime) return;

    //    if (rb == null)
    //    {
    //        //if (debugJump) Debug.Log("OnJump: no Rigidbody on player");
    //        //return;
    //    }

    //    // require grounded to jump
    //    bool grounded = IsGrounded();
        
       

    //    // apply upward impulse in world Y
    //    rb.AddForce(Vector3.up * jumpForce, ForceMode.Impulse);
    //    lastJumpTime = Time.time;
    //}

    private bool IsGrounded()
    {
        // if a groundCheck transform is provided, use that, otherwise use object position
        Vector3 origin = groundCheck != null ? groundCheck.position : transform.position;
        // try a small downward offset because the object's pivot may be centered
        Vector3 spherePos = origin + Vector3.down * 0.05f;
        int mask = groundMask.value == 0 ? ~0 : groundMask.value;

        // first try a sphere overlap at the feet
        bool sphereHit = Physics.CheckSphere(spherePos, groundCheckRadius, mask);

        // also raycast down a short distance as a fallback
        bool rayHit = Physics.Raycast(origin, Vector3.down, groundCheckRadius + 0.1f, mask);

        if (debugJump) Debug.Log($"IsGrounded: origin={origin} spherePos={spherePos} sphereHit={sphereHit} rayHit={rayHit}");

        return sphereHit || rayHit;
    }

 
    void Update()
    {
        // sync movement with latest input
        movement = moveInput;

        // if the player - set the walking animation to true
        bool isWalking = movement.sqrMagnitude > 0.01f;
        if (animator != null) animator.SetBool("Walk", isWalking);

        if (spriteRenderer != null && Mathf.Abs(movement.x) > 0.01f)
        {
            spriteRenderer.flipX = movement.x < 0f;
        }
    }
    void FixedUpdate()
    {
        Vector3 input = movementPlane == Plane.XZ
            ? new Vector3(moveInput.x, 0f, moveInput.y)
            : new Vector3(moveInput.x, moveInput.y, 0f);



        if (rb != null)
        {
            // preserve vertical velocity if using 3D rigidbody with gravity
            if (movementPlane == Plane.XZ)
                rb.linearVelocity = new Vector3(input.x * moveSpeed, rb.linearVelocity.y, input.z * moveSpeed);
            else
                rb.linearVelocity = new Vector3(input.x * moveSpeed, input.y * moveSpeed, rb.linearVelocity.z);
        }
        else
        {
            transform.Translate(input * moveSpeed * Time.fixedDeltaTime, Space.World);
        }
    }
}