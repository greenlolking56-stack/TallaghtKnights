using UnityEngine;

// Plays an enemy's sounds: attack and death.
// Put this on an enemy (it's already on the EliteSoldier prefab) and drag sound files into the slots.
// Each slot takes a list, so you can add a few variations and a random one is picked each time.
public class EnemySounds : MonoBehaviour
{
    [Header("Sounds")]
    public AudioClip[] attackSounds;
    public AudioClip[] deathSounds;

    [Header("Volume")]
    [Range(0f, 1f)] public float volume = 0.7f;

    [Header("Variety")]
    [Tooltip("Each sound plays at a slightly random pitch so a group of enemies doesn't sound identical.")]
    [Range(0f, 0.3f)] public float pitchVariation = 0.15f;

    private Enemy enemy;
    private AudioSource audioSource;

    void Awake()
    {
        enemy = GetComponent<Enemy>();

        // Use the AudioSource on this object, or add one if there isn't one.
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
    }

    // Listen to the enemy's events.
    void OnEnable()
    {
        enemy.Attacked += PlayAttack;
        enemy.Died += PlayDeath;
    }

    void OnDisable()
    {
        enemy.Attacked -= PlayAttack;
        enemy.Died -= PlayDeath;
    }

    void PlayAttack(Enemy e) { PlayRandom(attackSounds); }
    void PlayDeath(Enemy e)  { PlayRandom(deathSounds); }

    // Picks a random clip from the list and plays it once.
    void PlayRandom(AudioClip[] clips)
    {
        if (clips == null || clips.Length == 0) return;   // nothing assigned yet

        AudioClip clip = clips[Random.Range(0, clips.Length)];
        if (clip == null) return;

        audioSource.pitch = 1f + Random.Range(-pitchVariation, pitchVariation);
        audioSource.PlayOneShot(clip, volume);
    }
}
