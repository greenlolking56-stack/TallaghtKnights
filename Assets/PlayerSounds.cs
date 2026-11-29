using UnityEngine;

// Plays the player's sounds: attack, jump, death and footsteps.
// Put this on the Player (it's already on the Player prefab) and drag sound files into the slots.
// Each slot takes a list, so you can add a few variations and a random one is picked each time.
public class PlayerSounds : MonoBehaviour
{
    [Header("Sounds")]
    public AudioClip[] attackSounds;
    public AudioClip[] jumpSounds;
    public AudioClip[] deathSounds;
    public AudioClip[] footstepSounds;

    [Header("Volume")]
    [Range(0f, 1f)] public float volume = 0.8f;
    [Range(0f, 1f)] public float footstepVolume = 0.4f;

    [Header("Footsteps")]
    public float timeBetweenSteps = 0.35f;      // walking
    public float timeBetweenRunSteps = 0.22f;   // running

    [Header("Variety")]
    [Tooltip("Each sound plays at a slightly random pitch so repeats don't sound identical.")]
    [Range(0f, 0.3f)] public float pitchVariation = 0.1f;

    private PlayerController player;
    private Rigidbody body;
    private AudioSource audioSource;
    private float stepTimer;

    void Awake()
    {
        player = GetComponent<PlayerController>();
        body = GetComponent<Rigidbody>();

        // Use the AudioSource on this object, or add one if there isn't one.
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
    }

    // Listen to the player's events.
    void OnEnable()
    {
        player.OnAttack += PlayAttack;
        player.OnJump += PlayJump;
        player.OnDeath += PlayDeath;
    }

    void OnDisable()
    {
        player.OnAttack -= PlayAttack;
        player.OnJump -= PlayJump;
        player.OnDeath -= PlayDeath;
    }

    void PlayAttack() { PlayRandom(attackSounds, volume); }
    void PlayJump()   { PlayRandom(jumpSounds, volume); }
    void PlayDeath()  { PlayRandom(deathSounds, volume); }

    void Update()
    {
        // Footsteps: only while alive, on the ground, and actually moving.
        Vector3 v = body.linearVelocity;
        float speed = new Vector2(v.x, v.z).magnitude;
        bool walking = !player.IsDead && player.IsGrounded && speed > 0.5f;

        if (!walking)
        {
            stepTimer = 0f;     // so the first step plays straight away next time
            return;
        }

        stepTimer -= Time.deltaTime;
        if (stepTimer <= 0f)
        {
            PlayRandom(footstepSounds, footstepVolume);
            stepTimer = player.IsRunning ? timeBetweenRunSteps : timeBetweenSteps;
        }
    }

    // Picks a random clip from the list and plays it once.
    void PlayRandom(AudioClip[] clips, float vol)
    {
        if (clips == null || clips.Length == 0) return;   // nothing assigned yet

        AudioClip clip = clips[Random.Range(0, clips.Length)];
        if (clip == null) return;

        audioSource.pitch = 1f + Random.Range(-pitchVariation, pitchVariation);
        audioSource.PlayOneShot(clip, vol);
    }
}
