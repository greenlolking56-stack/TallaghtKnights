using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// Data passed along with every hit, so enemies and the player can react the same way.
/// </summary>
public struct HitInfo
{
    public int damage;
    public Vector3 knockback;      // world-space impulse direction * strength
    public float stunTime;         // how long the victim is stunned
    public bool knockdown;         // true for finishers / launchers
    public GameObject attacker;
    public Vector3 hitPoint;
}

/// <summary>
/// Implement this on enemies, breakables, etc. so the player's attacks can hit them.
/// </summary>
public interface IDamageable
{
    void TakeHit(HitInfo hit);
}

/// <summary>
/// 2.5D beat 'em up player: sprite character moving on the XZ "floor" (X = across, Z = depth),
/// with jumping on Y, a buffered 3-hit combo, air attack, run, hit reactions and a blob shadow.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class PlayerController : MonoBehaviour, IDamageable
{
    private enum State { Free, Attacking, Hurt, Dead }

    // ------------------------------------------------------------------ References
    [Header("References")]
    [SerializeField] private Animator animator;
    [SerializeField] private SpriteRenderer spriteRenderer;
    [Tooltip("Optional blob shadow (e.g. a dark circle sprite lying flat). Keeps depth readable while jumping.")]
    [SerializeField] private Transform shadow;

    // ------------------------------------------------------------------ Input
    [Header("Input (leave empty to use keyboard/gamepad fallback)")]
    [SerializeField] private InputActionReference moveAction;
    [SerializeField] private InputActionReference jumpAction;
    [SerializeField] private InputActionReference attackAction;
    [SerializeField] private InputActionReference sprintAction;

    // ------------------------------------------------------------------ Movement
    [Header("Movement")]
    [Tooltip("Speed left/right (X).")]
    public float moveSpeed = 5f;
    [Tooltip("Speed up/down the screen (Z depth). Beat 'em ups usually move slower in depth.")]
    [SerializeField] private float depthSpeed = 3.5f;
    [SerializeField] private float runMultiplier = 1.7f;
    [SerializeField] private float acceleration = 60f;
    [SerializeField] private float deceleration = 80f;
    [Range(0f, 1f)] [SerializeField] private float airControl = 0.6f;
    [Tooltip("Double-tap left/right to run, like classic brawlers.")]
    [SerializeField] private bool doubleTapToRun = true;
    [SerializeField] private float doubleTapWindow = 0.25f;

    [Header("Walkable Depth Band")]
    [SerializeField] private bool clampDepth = false;
    [SerializeField] private float minDepthZ = -3f;
    [SerializeField] private float maxDepthZ = 3f;

    // ------------------------------------------------------------------ Jump
    [Header("Jump")]
    [Tooltip("Upward velocity applied on jump.")]
    [SerializeField] private float jumpForce = 7f;
    [SerializeField] private float fallGravityMultiplier = 2f;
    [Tooltip("Extra gravity when jump is released early (short hop).")]
    [SerializeField] private float lowJumpGravityMultiplier = 2.5f;
    [SerializeField] private float coyoteTime = 0.1f;
    [SerializeField] private float jumpBufferTime = 0.12f;

    [Header("Ground Check")]
    [SerializeField] private Transform groundCheck;
    [SerializeField] private float groundCheckRadius = 0.15f;
    [SerializeField] private LayerMask groundMask = ~0;

    // ------------------------------------------------------------------ Combat
    [Header("Combo (one entry per hit in the chain)")]
    [SerializeField] private int[] comboDamage = { 8, 8, 15 };
    [Tooltip("Total length of each attack in seconds.")]
    [SerializeField] private float[] comboDuration = { 0.40f, 0.40f, 0.45f };
    [Tooltip("When the hitbox becomes active within each attack.")]
    [SerializeField] private float[] comboHitTime = { 0.20f, 0.20f, 0.20f };
    [SerializeField] private float[] comboKnockback = { 1.5f, 1.5f, 6f };
    [Tooltip("Small forward step on each hit so the player keeps pressure on enemies.")]
    [SerializeField] private float[] comboLunge = { 1.5f, 1.5f, 3f };
    [Tooltip("Time after an attack ends that you can still continue the combo.")]
    [SerializeField] private float comboResetTime = 0.35f;
    [SerializeField] private float attackBufferTime = 0.2f;

    [Header("Air Attack")]
    [SerializeField] private int airAttackDamage = 10;
    [SerializeField] private float airAttackDuration = 0.40f;
    [SerializeField] private float airAttackKnockback = 3f;

    [Header("Hitbox")]
    [Tooltip("Centre of the hitbox relative to the player, X is flipped with facing.")]
    [SerializeField] private Vector3 hitboxOffset = new Vector3(0.7f, 0.1f, 0f);
    [Tooltip("Full size of the hitbox. Keep Z (depth) fairly thin so enemies must be on your 'lane'.")]
    [SerializeField] private Vector3 hitboxSize = new Vector3(1.2f, 1.2f, 0.7f);
    [SerializeField] private LayerMask hittableMask = ~0;
    [SerializeField] private float hitStopDuration = 0.06f;

    // ------------------------------------------------------------------ Health
    [Header("Health")]
    [SerializeField] private int maxHealth = 100;
    [SerializeField] private float hurtStunTime = 0.35f;
    [SerializeField] private float invulnerableAfterHit = 0.5f;
    [Tooltip("Hide the sprite this long after dying (the death animation dissolves the character).")]
    [SerializeField] private float hideAfterDeath = 0.6f;
    [Tooltip("Seconds after dying before the level restarts.")]
    public float restartTimer = 2.0f;
    [Tooltip("Adds the on-screen health bar automatically if the scene doesn't have one.")]
    [SerializeField] private bool autoCreateHealthBar = true;

    [Header("Debug")]
    [SerializeField] private bool debugLogs = false;
    [SerializeField] private bool drawGizmos = true;

    // ------------------------------------------------------------------ Public read-only state
    public event Action<int, int> OnHealthChanged; // (current, max)
    public event Action OnDeath;
    public event Action OnJump;     // fired when the player jumps (used by PlayerSounds)
    public event Action OnAttack;   // fired at the start of every swing (used by PlayerSounds)
    public int CurrentHealth { get; private set; }
    public int MaxHealth => maxHealth;
    public bool IsGrounded { get; private set; }
    public bool FacingRight { get; private set; } = true;
    public bool IsDead => state == State.Dead;
    public bool IsRunning => running;

    // ------------------------------------------------------------------ Internals
    private Rigidbody rb;
    private Collider[] ownColliders;
    private readonly Collider[] overlapBuffer = new Collider[16];
    private readonly HashSet<GameObject> hitThisSwing = new HashSet<GameObject>();
    private readonly HashSet<int> animParams = new HashSet<int>();

    private State state = State.Free;
    private Vector2 moveInput;
    private bool jumpHeld;
    private bool running;

    private float lastGroundedTime = -10f;
    private float lastJumpPressedTime = -10f;
    private float lastAttackPressedTime = -10f;
    private float lastTapTime = -10f;
    private int lastTapDir;

    private bool airAttackUsed;       // one air attack per jump
    private int comboStep;            // 0-based index of the current/last attack
    private bool isAirAttack;
    private float attackTimer;
    private bool hitDone;
    private float lastAttackEndTime = -10f;
    private float hitStopTimer;
    private float hurtTimer;
    private float invulnerableUntil;

    // Animator parameter hashes. Only parameters that exist on the controller are set.
    private static readonly int P_Walk = Animator.StringToHash("Walk");
    private static readonly int P_Run = Animator.StringToHash("Run");
    private static readonly int P_Speed = Animator.StringToHash("Speed");
    private static readonly int P_Grounded = Animator.StringToHash("Grounded");
    private static readonly int P_VerticalSpeed = Animator.StringToHash("VerticalSpeed");
    private static readonly int P_Jump = Animator.StringToHash("Jump");
    private static readonly int P_Attack = Animator.StringToHash("Attack");
    private static readonly int P_Attacking = Animator.StringToHash("Attacking");
    private static readonly int P_ComboStep = Animator.StringToHash("ComboStep");
    private static readonly int P_AirAttack = Animator.StringToHash("AirAttack");
    private static readonly int P_Hurt = Animator.StringToHash("Hurt");
    private static readonly int P_Dead = Animator.StringToHash("Dead");

    // ================================================================== Lifecycle

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.constraints = RigidbodyConstraints.FreezeRotation; // never tip over

        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (spriteRenderer == null) spriteRenderer = GetComponentInChildren<SpriteRenderer>();
        ownColliders = GetComponentsInChildren<Collider>();

        if (animator != null)
            foreach (var p in animator.parameters) animParams.Add(p.nameHash);

        CurrentHealth = maxHealth;
    }

    private void Start()
    {
        if (autoCreateHealthBar && FindFirstObjectByType<PlayerHealthBar>() == null)
            gameObject.AddComponent<PlayerHealthBar>();
    }

    private void OnEnable()
    {
        moveAction?.action?.Enable();
        jumpAction?.action?.Enable();
        attackAction?.action?.Enable();
        sprintAction?.action?.Enable();
    }

    private void OnDisable()
    {
        moveAction?.action?.Disable();
        jumpAction?.action?.Disable();
        attackAction?.action?.Disable();
        sprintAction?.action?.Disable();
    }

    private void Update()
    {
        ReadInput();
        UpdateGrounded();

        // Hit stop: briefly freeze the animation for impact feel.
        if (hitStopTimer > 0f)
        {
            hitStopTimer -= Time.deltaTime;
            if (animator != null) animator.speed = hitStopTimer > 0f ? 0f : 1f;
            return;
        }

        switch (state)
        {
            case State.Free:      UpdateFree(); break;
            case State.Attacking: UpdateAttack(); break;
            case State.Hurt:      UpdateHurt(); break;
            case State.Dead:      UpdateDead(); break;
        }

        UpdateFacing();
        UpdateAnimator();
        UpdateShadow();
    }

    private void FixedUpdate()
    {
        if (hitStopTimer > 0f) return;

        Vector3 v = rb.linearVelocity;

        // ---- Horizontal (X) + depth (Z) movement
        Vector3 target = Vector3.zero;
        if (state == State.Free)
        {
            float speedMul = running ? runMultiplier : 1f;
            target = new Vector3(moveInput.x * moveSpeed * speedMul, 0f, moveInput.y * depthSpeed);
        }
        else if (state == State.Attacking && isAirAttack)
        {
            // keep momentum during air attacks
            target = new Vector3(v.x, 0f, v.z);
        }

        float rate = target.sqrMagnitude > 0.001f ? acceleration : deceleration;
        if (!IsGrounded) rate *= airControl;

        Vector3 flat = new Vector3(v.x, 0f, v.z);
        // During attacks/hurt on the ground let lunge/knockback decay naturally.
        if (state == State.Free || isAirAttack)
            flat = Vector3.MoveTowards(flat, target, rate * Time.fixedDeltaTime);
        else
            flat = Vector3.MoveTowards(flat, Vector3.zero, deceleration * 0.5f * Time.fixedDeltaTime);

        // ---- Better jump gravity
        if (v.y < 0f)
            v.y += Physics.gravity.y * (fallGravityMultiplier - 1f) * Time.fixedDeltaTime;
        else if (v.y > 0f && !jumpHeld)
            v.y += Physics.gravity.y * (lowJumpGravityMultiplier - 1f) * Time.fixedDeltaTime;

        rb.linearVelocity = new Vector3(flat.x, v.y, flat.z);

        // ---- Keep the player inside the walkable band
        if (clampDepth)
        {
            Vector3 p = rb.position;
            if (p.z < minDepthZ || p.z > maxDepthZ)
            {
                p.z = Mathf.Clamp(p.z, minDepthZ, maxDepthZ);
                rb.position = p;
                rb.linearVelocity = new Vector3(rb.linearVelocity.x, rb.linearVelocity.y, 0f);
            }
        }
    }

    // ================================================================== Input

    private void ReadInput()
    {
        Vector2 move = Vector2.zero;
        bool jumpPressed = false, attackPressed = false, sprintHeld = false;

        var kb = Keyboard.current;
        var pad = Gamepad.current;

        // Move
        if (moveAction != null && moveAction.action != null)
            move = moveAction.action.ReadValue<Vector2>();
        else
        {
            if (kb != null)
            {
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move.x -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move.x += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) move.y -= 1f;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) move.y += 1f;
            }
            if (pad != null && move == Vector2.zero) move = pad.leftStick.ReadValue();
        }

        // Jump
        if (jumpAction != null && jumpAction.action != null)
        {
            jumpPressed = jumpAction.action.WasPressedThisFrame();
            jumpHeld = jumpAction.action.IsPressed();
        }
        else
        {
            jumpPressed = (kb != null && kb.spaceKey.wasPressedThisFrame) || (pad != null && pad.buttonSouth.wasPressedThisFrame);
            jumpHeld = (kb != null && kb.spaceKey.isPressed) || (pad != null && pad.buttonSouth.isPressed);
        }

        // Attack
        if (attackAction != null && attackAction.action != null)
            attackPressed = attackAction.action.WasPressedThisFrame();
        else
            attackPressed = (kb != null && kb.jKey.wasPressedThisFrame)
                         || (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
                         || (pad != null && pad.buttonWest.wasPressedThisFrame);

        // Sprint
        if (sprintAction != null && sprintAction.action != null)
            sprintHeld = sprintAction.action.IsPressed();
        else
            sprintHeld = (kb != null && kb.leftShiftKey.isPressed) || (pad != null && pad.leftStickButton.isPressed);

        // Snap tiny stick values to zero and stop diagonal input exceeding 1.
        if (move.sqrMagnitude < 0.01f) move = Vector2.zero;
        moveInput = Vector2.ClampMagnitude(move, 1f);

        if (jumpPressed) lastJumpPressedTime = Time.time;
        if (attackPressed) lastAttackPressedTime = Time.time;

        // Running: hold sprint, or double-tap a direction. Stops when you let go.
        int dir = moveInput.x > 0.5f ? 1 : moveInput.x < -0.5f ? -1 : 0;
        if (doubleTapToRun && dir != 0 && dir != lastTapDir)
        {
            if (dir == lastTapDirMemory && Time.time - lastTapTime < doubleTapWindow) running = true;
            lastTapDirMemory = dir;
            lastTapTime = Time.time;
        }
        lastTapDir = dir;
        if (sprintHeld && dir != 0) running = true;
        if (dir == 0 && !sprintHeld) running = false;
    }
    private int lastTapDirMemory;

    // ================================================================== States

    private void UpdateFree()
    {
        // Jump (buffered + coyote time)
        bool jumpBuffered = Time.time - lastJumpPressedTime <= jumpBufferTime;
        bool canJump = IsGrounded || Time.time - lastGroundedTime <= coyoteTime;
        if (jumpBuffered && canJump) DoJump();

        // Attack (buffered)
        if (Time.time - lastAttackPressedTime <= attackBufferTime)
        {
            lastAttackPressedTime = -10f;
            if (IsGrounded)
            {
                // Continue the combo if we're within the reset window, else start fresh.
                int next = Time.time - lastAttackEndTime <= comboResetTime ? comboStep + 1 : 0;
                if (next >= ComboLength) next = 0;
                StartAttack(next, false);
            }
            else if (!airAttackUsed)
            {
                airAttackUsed = true;
                StartAttack(0, true);
            }
        }
    }

    private void DoJump()
    {
        lastJumpPressedTime = -10f;
        lastGroundedTime = -10f;
        IsGrounded = false;
        Vector3 v = rb.linearVelocity;
        rb.linearVelocity = new Vector3(v.x, jumpForce, v.z);
        SetTrigger(P_Jump);
        OnJump?.Invoke();
        if (debugLogs) Debug.Log("Jump");
    }

    private int ComboLength => Mathf.Min(comboDamage.Length, comboDuration.Length, comboHitTime.Length);

    private void StartAttack(int step, bool air)
    {
        OnAttack?.Invoke();
        state = State.Attacking;
        comboStep = step;
        isAirAttack = air;
        attackTimer = 0f;
        hitDone = false;
        hitThisSwing.Clear();

        // Small forward lunge on ground attacks
        if (!air)
        {
            float lunge = step < comboLunge.Length ? comboLunge[step] : 0f;
            rb.linearVelocity = new Vector3(FacingSign * lunge, rb.linearVelocity.y, 0f);
            SetInt(P_ComboStep, step + 1);
            SetTrigger(P_Attack);
        }
        else
        {
            SetTrigger(P_AirAttack);
            if (!animParams.Contains(P_AirAttack)) SetTrigger(P_Attack);
        }

        if (debugLogs) Debug.Log(air ? "Air attack" : $"Combo hit {step + 1}");
    }

    private void UpdateAttack()
    {
        attackTimer += Time.deltaTime;

        float duration = isAirAttack ? airAttackDuration : comboDuration[comboStep];
        float hitTime = isAirAttack ? 0.2f : comboHitTime[comboStep];

        // Air attack stays active until landing or the move ends.
        if (isAirAttack)
        {
            if (attackTimer >= hitTime) PerformHit();
            if (IsGrounded && attackTimer > 0.05f) { EndAttack(); return; }
        }
        else if (!hitDone && attackTimer >= hitTime)
        {
            PerformHit();
            hitDone = true;
        }

        if (attackTimer >= duration)
        {
            bool wasAir = isAirAttack;
            int finishedStep = comboStep;
            EndAttack();
            // Chain straight into the next hit if the player buffered an attack
            if (!wasAir && IsGrounded && Time.time - lastAttackPressedTime <= attackBufferTime + duration
                && finishedStep + 1 < ComboLength)
            {
                lastAttackPressedTime = -10f;
                StartAttack(finishedStep + 1, false);
            }
        }
    }

    private void EndAttack()
    {
        state = State.Free;
        lastAttackEndTime = Time.time;
        if (isAirAttack) comboStep = -1; // next ground attack starts at hit 1
        isAirAttack = false;
        if (comboStep >= ComboLength - 1) comboStep = -1; // finisher resets chain
    }

    /// <summary>
    /// Call from an Animation Event for frame-perfect timing (optional; timer-based hits are used otherwise).
    /// </summary>
    public void AnimationHit() => PerformHit();

    private void PerformHit()
    {
        Vector3 offset = new Vector3(hitboxOffset.x * FacingSign, hitboxOffset.y, hitboxOffset.z);
        Vector3 center = transform.position + offset;
        int count = Physics.OverlapBoxNonAlloc(center, hitboxSize * 0.5f, overlapBuffer,
                                               Quaternion.identity, hittableMask, QueryTriggerInteraction.Collide);

        bool finisher = !isAirAttack && comboStep == ComboLength - 1;
        int damage = isAirAttack ? airAttackDamage : comboDamage[comboStep];
        float kb = isAirAttack ? airAttackKnockback
                 : comboStep < comboKnockback.Length ? comboKnockback[comboStep] : 1f;

        bool landedAny = false;
        for (int i = 0; i < count; i++)
        {
            Collider c = overlapBuffer[i];
            if (IsOwnCollider(c)) continue;

            GameObject target = c.attachedRigidbody != null ? c.attachedRigidbody.gameObject : c.gameObject;
            if (!hitThisSwing.Add(target)) continue; // one hit per target per swing

            Vector3 knock = new Vector3(FacingSign, finisher ? 0.5f : 0f, 0f).normalized * kb;
            var info = new HitInfo
            {
                damage = damage,
                knockback = knock,
                stunTime = finisher ? 0.8f : 0.3f,
                knockdown = finisher,
                attacker = gameObject,
                hitPoint = c.ClosestPoint(center)
            };

            var dmg = target.GetComponentInParent<IDamageable>();
            if (dmg != null) { dmg.TakeHit(info); landedAny = true; }
            else if (c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic)
            {
                c.attachedRigidbody.AddForce(knock, ForceMode.Impulse); // props get knocked around
                landedAny = true;
            }
        }

        if (landedAny) hitStopTimer = finisher ? hitStopDuration * 2f : hitStopDuration;
    }

    // ================================================================== Taking damage

    public void TakeHit(HitInfo hit)
    {
        if (state == State.Dead || Time.time < invulnerableUntil) return;

        CurrentHealth = Mathf.Max(0, CurrentHealth - hit.damage);
        OnHealthChanged?.Invoke(CurrentHealth, maxHealth);

        // Face the attacker
        if (hit.attacker != null)
            FacingRight = hit.attacker.transform.position.x > transform.position.x;

        isAirAttack = false;
        rb.linearVelocity = hit.knockback;

        if (CurrentHealth <= 0)
        {
            state = State.Dead;
            deathTime = Time.time;
            invulnerableUntil = 0f;
            if (spriteRenderer != null) spriteRenderer.enabled = true;
            SetBool(P_Dead, true);
            OnDeath?.Invoke();
            return;
        }

        state = State.Hurt;
        hurtTimer = Mathf.Max(hurtStunTime, hit.stunTime);
        invulnerableUntil = Time.time + invulnerableAfterHit;
        comboStep = -1;
        SetTrigger(P_Hurt);
    }

    public void Heal(int amount)
    {
        if (state == State.Dead) return;
        CurrentHealth = Mathf.Min(maxHealth, CurrentHealth + amount);
        OnHealthChanged?.Invoke(CurrentHealth, maxHealth);
    }

    private float deathTime;
    private bool isRestarting;

    private void UpdateDead()
    {
        // Let the dissolve play, then hide what's left. Hook OnDeath for game over / respawn.
        float timeSinceDeath = Time.time - deathTime;

        if (spriteRenderer != null && timeSinceDeath >= hideAfterDeath)
        {
            spriteRenderer.enabled = false;
        }

        // When the restart timer runs out, reload the current level (only once).
        if (timeSinceDeath >= restartTimer && !isRestarting)
        {
            isRestarting = true;
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }
    }

    private void UpdateHurt()
    {
        hurtTimer -= Time.deltaTime;
        if (hurtTimer <= 0f && IsGrounded) state = State.Free;

        // Flicker while invulnerable
        if (spriteRenderer != null)
            spriteRenderer.enabled = Time.time >= invulnerableUntil || Mathf.Repeat(Time.time * 20f, 1f) > 0.5f;
    }

    // ================================================================== Helpers

    private float FacingSign => FacingRight ? 1f : -1f;

    private void UpdateFacing()
    {
        // Only turn around when free to move; attacks commit to a direction.
        if (state == State.Free && Mathf.Abs(moveInput.x) > 0.1f)
            FacingRight = moveInput.x > 0f;

        if (spriteRenderer != null)
        {
            spriteRenderer.flipX = !FacingRight;
            if (state != State.Hurt && state != State.Dead) spriteRenderer.enabled = true;
        }
    }

    private void UpdateGrounded()
    {
        bool wasGrounded = IsGrounded;
        Vector3 spherePos = GroundCheckPosition();

        IsGrounded = false;
        // Ignore ground while moving upward so we don't "land" on the first frame of a jump.
        if (rb.linearVelocity.y <= 0.1f)
        {
            int mask = groundMask.value == 0 ? ~0 : groundMask.value; // "Nothing" behaves like "Everything", as before
            int n = Physics.OverlapSphereNonAlloc(spherePos, groundCheckRadius, overlapBuffer, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (!IsOwnCollider(overlapBuffer[i])) { IsGrounded = true; break; }
        }

        if (IsGrounded) { lastGroundedTime = Time.time; airAttackUsed = false; }
        if (debugLogs && IsGrounded != wasGrounded) Debug.Log(IsGrounded ? "Landed" : "Left ground");
    }

    /// <summary>
    /// Where to look for ground: the Ground Check transform if assigned,
    /// otherwise the bottom of the player's own collider (works whatever the pivot is).
    /// </summary>
    private Vector3 GroundCheckPosition()
    {
        if (groundCheck != null) return groundCheck.position + Vector3.down * 0.05f;

        Collider body = null;
        if (ownColliders != null)
            foreach (var c in ownColliders)
                if (c != null && c.enabled && !c.isTrigger) { body = c; break; }
        if (body == null) body = GetComponent<Collider>();
        if (body == null) return transform.position + Vector3.down * 0.05f;

        Bounds b = body.bounds;
        return new Vector3(b.center.x, b.min.y - 0.05f, b.center.z);
    }

    private bool IsOwnCollider(Collider c)
    {
        for (int i = 0; i < ownColliders.Length; i++)
            if (ownColliders[i] == c) return true;
        return false;
    }

    private void UpdateAnimator()
    {
        if (animator == null) return;
        Vector3 v = rb.linearVelocity;
        float planarSpeed = new Vector2(v.x, v.z).magnitude;
        bool moving = state == State.Free && moveInput.sqrMagnitude > 0.01f;

        SetBool(P_Attacking, state == State.Attacking);
        SetBool(P_Dead, state == State.Dead);
        SetBool(P_Walk, moving);
        SetBool(P_Run, moving && running);
        SetFloat(P_Speed, planarSpeed);
        // Small grace period so bumps/steps don't flash the jump animation for one frame.
        // DoJump() clears lastGroundedTime, so real jumps still switch instantly.
        bool animGrounded = IsGrounded || (v.y <= 0.1f && Time.time - lastGroundedTime < coyoteTime);
        SetBool(P_Grounded, animGrounded);
        SetFloat(P_VerticalSpeed, v.y);
    }

    private void UpdateShadow()
    {
        if (shadow == null) return;
        Vector3 origin = transform.position + Vector3.up * 0.1f;
        if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 20f, groundMask, QueryTriggerInteraction.Ignore)
            && !IsOwnCollider(hit.collider))
        {
            shadow.gameObject.SetActive(true);
            shadow.position = hit.point + Vector3.up * 0.02f;
            float height = transform.position.y - hit.point.y;
            float scale = Mathf.Clamp(1f - height * 0.15f, 0.4f, 1f); // shrink as we rise
            shadow.localScale = Vector3.one * scale;
        }
        else shadow.gameObject.SetActive(false);
    }

    // Safe animator setters: silently skip parameters the controller doesn't have yet.
    private void SetBool(int id, bool v)   { if (animParams.Contains(id)) animator.SetBool(id, v); }
    private void SetFloat(int id, float v) { if (animParams.Contains(id)) animator.SetFloat(id, v); }
    private void SetInt(int id, int v)     { if (animParams.Contains(id)) animator.SetInteger(id, v); }
    private void SetTrigger(int id)        { if (animParams.Contains(id)) animator.SetTrigger(id); }

    private void OnValidate()
    {
        if (maxDepthZ < minDepthZ) maxDepthZ = minDepthZ;
    }

    private void OnDrawGizmosSelected()
    {
        if (!drawGizmos) return;
        float sign = Application.isPlaying ? FacingSign : 1f;

        Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.5f);
        Vector3 offset = new Vector3(hitboxOffset.x * sign, hitboxOffset.y, hitboxOffset.z);
        Gizmos.DrawWireCube(transform.position + offset, hitboxSize);

        Gizmos.color = Application.isPlaying && IsGrounded ? Color.green : Color.yellow;
        Gizmos.DrawWireSphere(GroundCheckPosition(), groundCheckRadius);

        if (clampDepth)
        {
            Gizmos.color = Color.cyan;
            Vector3 p = transform.position;
            Gizmos.DrawLine(new Vector3(p.x - 10f, p.y, minDepthZ), new Vector3(p.x + 10f, p.y, minDepthZ));
            Gizmos.DrawLine(new Vector3(p.x - 10f, p.y, maxDepthZ), new Vector3(p.x + 10f, p.y, maxDepthZ));
        }
    }
}
