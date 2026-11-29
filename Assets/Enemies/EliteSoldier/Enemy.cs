using System;
using UnityEngine;

/// <summary>
/// Basic 2.5D beat 'em up enemy: walks up to the player (lining up on depth), knife-attacks,
/// flinches when hit, dies. Plays animator states directly by name: Idle, Walk, Attack, Hit, Death.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class Enemy : MonoBehaviour, IDamageable
{
    private enum State { Idle, Chase, Attack, Hit, Dead }

    [Header("References")]
    [SerializeField] private Animator animator;
    [SerializeField] private SpriteRenderer spriteRenderer;
    [Tooltip("Leave empty to find the player automatically.")]
    [SerializeField] private Transform target;
    [Tooltip("Tick if the sprite art faces left (this sheet does).")]
    [SerializeField] private bool spriteFacesLeft = true;

    [Header("Movement")]
    [SerializeField] private float moveSpeed = 2f;
    [SerializeField] private float depthSpeed = 1.5f;
    [Tooltip("Starts chasing when the player is this close.")]
    [SerializeField] private float aggroRange = 10f;

    [Header("Attack")]
    [SerializeField] private int attackDamage = 10;
    [Tooltip("Horizontal distance at which it will attack.")]
    [SerializeField] private float attackRange = 1.1f;
    [Tooltip("How closely it must line up with the player in depth (Z) before attacking.")]
    [SerializeField] private float depthTolerance = 0.3f;
    [SerializeField] private float attackDuration = 0.8f;   // length of the Attack clip
    [SerializeField] private float attackHitTime = 0.4f;    // when the knife connects
    [SerializeField] private float attackCooldown = 1.2f;
    [SerializeField] private float attackKnockback = 3f;
    [SerializeField] private Vector3 hitboxOffset = new Vector3(0.7f, 0.6f, 0f);
    [SerializeField] private Vector3 hitboxSize = new Vector3(1.0f, 1.0f, 0.7f);

    [Header("Health")]
    [SerializeField] private int maxHealth = 40;
    [SerializeField] private float hitStunTime = 0.35f;
    [SerializeField] private float destroyDelay = 2f;

    public int CurrentHealth { get; private set; }
    public bool IsDead => state == State.Dead;
    /// <summary>Fires the moment this enemy's health hits 0 (before the corpse is removed).</summary>
    public event Action<Enemy> Died;
    /// <summary>Fires when this enemy starts an attack (used by EnemySounds).</summary>
    public event Action<Enemy> Attacked;

    private Rigidbody rb;
    private Collider[] ownColliders;
    private readonly Collider[] buffer = new Collider[8];
    private State state = State.Idle;
    private bool facingRight;
    private float stateTimer;
    private float currentStun;
    private float deathSlide;
    private float nextAttackTime;
    private bool attackHitDone;
    private int currentAnim;

    private static readonly int A_Idle = Animator.StringToHash("Idle");
    private static readonly int A_Walk = Animator.StringToHash("Walk");
    private static readonly int A_Attack = Animator.StringToHash("Attack");
    private static readonly int A_Hit = Animator.StringToHash("Hit");
    private static readonly int A_Death = Animator.StringToHash("Death");

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.constraints = RigidbodyConstraints.FreezeRotation;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (spriteRenderer == null) spriteRenderer = GetComponentInChildren<SpriteRenderer>();
        ownColliders = GetComponentsInChildren<Collider>();
        CurrentHealth = maxHealth;
    }

    private void Start()
    {
        if (target == null)
        {
            var player = FindFirstObjectByType<PlayerController>();
            if (player != null) target = player.transform;
        }
        PlayAnim(A_Idle);
    }

    private void Update()
    {
        stateTimer += Time.deltaTime;

        switch (state)
        {
            case State.Idle:
            case State.Chase:
                UpdateChase();
                break;

            case State.Attack:
                if (!attackHitDone && stateTimer >= attackHitTime) { attackHitDone = true; DoAttackHit(); }
                if (stateTimer >= attackDuration) SetState(State.Chase);
                break;

            case State.Hit:
                if (stateTimer >= currentStun) SetState(State.Chase);
                break;

            case State.Dead:
                if (stateTimer >= destroyDelay) Destroy(gameObject);
                else if (stateTimer >= destroyDelay - 0.6f && spriteRenderer != null)
                    spriteRenderer.enabled = Mathf.Repeat(stateTimer * 15f, 1f) > 0.5f; // blink out
                break;
        }

        if (spriteRenderer != null)
            spriteRenderer.flipX = spriteFacesLeft ? facingRight : !facingRight;
    }

    private void FixedUpdate()
    {
        Vector3 v = rb.linearVelocity;
        Vector3 flat = Vector3.zero;

        if (state == State.Chase && TargetAlive())
        {
            Vector3 to = target.position - transform.position;
            float side = to.x >= 0f ? -1f : 1f;                       // stand on the side we're already on
            float wantX = target.position.x + side * attackRange * 0.8f;
            float dx = wantX - transform.position.x;
            float dz = to.z;

            flat.x = Mathf.Abs(dx) > 0.1f ? Mathf.Sign(dx) * moveSpeed : 0f;
            flat.z = Mathf.Abs(dz) > depthTolerance * 0.5f ? Mathf.Sign(dz) * depthSpeed : 0f;
            rb.linearVelocity = new Vector3(flat.x, v.y, flat.z);
        }
        else if (state == State.Dead)
        {
            // kinematic corpse: slide back a little then stop
            if (rb.isKinematic)
            {
                deathSlide = Mathf.MoveTowards(deathSlide, 0f, 6f * Time.fixedDeltaTime);
                rb.MovePosition(rb.position + Vector3.right * deathSlide * Time.fixedDeltaTime);
            }
        }
        else if (state == State.Hit)
        {
            // let knockback slide out
            Vector3 h = Vector3.MoveTowards(new Vector3(v.x, 0f, v.z), Vector3.zero, 12f * Time.fixedDeltaTime);
            rb.linearVelocity = new Vector3(h.x, v.y, h.z);
        }
        else
        {
            rb.linearVelocity = new Vector3(0f, v.y, 0f);
        }
    }

    private void UpdateChase()
    {
        if (!TargetAlive()) { if (state != State.Idle) SetState(State.Idle); return; }

        Vector3 to = target.position - transform.position;
        facingRight = to.x > 0f;

        if (Mathf.Abs(to.x) > aggroRange) { if (state != State.Idle) SetState(State.Idle); return; }
        if (state == State.Idle) SetState(State.Chase);

        bool inRange = Mathf.Abs(to.x) <= attackRange && Mathf.Abs(to.z) <= depthTolerance;
        if (inRange && Time.time >= nextAttackTime)
        {
            SetState(State.Attack);
            return;
        }

        bool moving = rb.linearVelocity.sqrMagnitude > 0.05f;
        PlayAnim(moving ? A_Walk : A_Idle);
    }

    private void DoAttackHit()
    {
        float sign = facingRight ? 1f : -1f;
        Vector3 center = transform.position + new Vector3(hitboxOffset.x * sign, hitboxOffset.y, hitboxOffset.z);
        int n = Physics.OverlapBoxNonAlloc(center, hitboxSize * 0.5f, buffer, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < n; i++)
        {
            if (IsOwn(buffer[i])) continue;
            var player = buffer[i].GetComponentInParent<PlayerController>(); // only hurt the player, not other enemies
            if (player == null) continue;

            player.TakeHit(new HitInfo
            {
                damage = attackDamage,
                knockback = new Vector3(sign * attackKnockback, 0f, 0f),
                stunTime = 0.3f,
                attacker = gameObject,
                hitPoint = buffer[i].ClosestPoint(center)
            });
            break;
        }
    }

    public void TakeHit(HitInfo hit)
    {
        if (state == State.Dead) return;

        CurrentHealth -= hit.damage;
        rb.linearVelocity = new Vector3(hit.knockback.x, rb.linearVelocity.y + hit.knockback.y, hit.knockback.z);
        if (hit.attacker != null) facingRight = hit.attacker.transform.position.x > transform.position.x;

        if (CurrentHealth <= 0)
        {
            SetState(State.Dead);
            Died?.Invoke(this);
            // Corpse: stop colliding and stop physics so it can't be hit or pushed again.
            deathSlide = hit.knockback.x * 0.5f;
            rb.linearVelocity = Vector3.zero;
            foreach (var c in ownColliders) if (c != null) c.enabled = false;
            rb.isKinematic = true;
            return;
        }

        currentStun = Mathf.Max(hitStunTime, hit.stunTime); // heavier hits stun longer
        SetState(State.Hit);
        nextAttackTime = Mathf.Max(nextAttackTime, Time.time + 0.5f); // don't counter-attack instantly
    }

    private void SetState(State s)
    {
        state = s;
        stateTimer = 0f;
        switch (s)
        {
            case State.Idle:  PlayAnim(A_Idle); break;
            case State.Chase: PlayAnim(A_Walk); break;
            case State.Attack:
                Attacked?.Invoke(this);
                attackHitDone = false;
                nextAttackTime = Time.time + attackDuration + attackCooldown;
                rb.linearVelocity = new Vector3(0f, rb.linearVelocity.y, 0f);
                PlayAnim(A_Attack, true);
                break;
            case State.Hit:   PlayAnim(A_Hit, true); break;
            case State.Dead:  PlayAnim(A_Death, true); break;
        }
    }

    private void PlayAnim(int hash, bool restart = false)
    {
        if (animator == null || (!restart && currentAnim == hash)) return;
        currentAnim = hash;
        animator.Play(hash, 0, 0f);
    }

    private bool TargetAlive()
    {
        if (target == null) return false;
        var p = target.GetComponent<PlayerController>();
        return p == null || !p.IsDead;
    }

    private bool IsOwn(Collider c)
    {
        foreach (var o in ownColliders) if (o == c) return true;
        return false;
    }

    private void OnDrawGizmosSelected()
    {
        float sign = Application.isPlaying ? (facingRight ? 1f : -1f) : -1f;
        Gizmos.color = new Color(1f, 0.5f, 0f, 0.6f);
        Gizmos.DrawWireCube(transform.position + new Vector3(hitboxOffset.x * sign, hitboxOffset.y, hitboxOffset.z), hitboxSize);
    }
}
