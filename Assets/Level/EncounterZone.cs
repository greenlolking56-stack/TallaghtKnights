using UnityEngine;

// One fight in the level.
// 1. The player walks past the green line.
// 2. The camera locks and the player can't leave the arena (red lines).
// 3. The spawner sends its waves.
// 4. When every wave is dead: camera unlocks and "GO >" appears.
//
// Setup: add this to an empty GameObject placed where the fight should be,
// then drag an EnemySpawner into the Spawner slot.
public class EncounterZone : MonoBehaviour
{
    public EnemySpawner spawner;
    public float arenaWidth = 14f;      // how far the player can walk during the fight (red lines)
    public float startDistance = 3f;    // fight starts when the player is this far before the centre (green line)
    public bool isFinalZone = false;    // tick on the last fight to show "STAGE CLEAR" instead of "GO"

    private bool hasStarted = false;    // each zone only triggers once
    private bool fightActive = false;
    private Transform player;
    private Rigidbody playerBody;
    private GameCamera gameCamera;

    void Awake()
    {
        // If no spawner was dragged in, look for one on this object or its children.
        if (spawner == null)
            spawner = GetComponentInChildren<EnemySpawner>();

        // Tell the spawner to wait for us instead of starting on its own.
        if (spawner != null)
            spawner.controlledByZone = true;
    }

    void Start()
    {
        PlayerController pc = FindFirstObjectByType<PlayerController>();
        if (pc != null)
        {
            player = pc.transform;
            playerBody = pc.GetComponent<Rigidbody>();
        }

        // Find the camera script. If it's missing, add it to the Main Camera for you.
        gameCamera = FindFirstObjectByType<GameCamera>();
        if (gameCamera == null && Camera.main != null)
        {
            gameCamera = Camera.main.gameObject.AddComponent<GameCamera>();
            Debug.Log("[EncounterZone] Main Camera had no GameCamera, so one was added.");
        }

        if (spawner == null)
            Debug.LogWarning($"[EncounterZone] '{name}' has no EnemySpawner. Drag one into its Spawner slot.", this);

        // Each zone needs its OWN spawner. Duplicating a zone keeps the old spawner in the slot,
        // so check that no other zone is using the same one.
        foreach (EncounterZone other in FindObjectsByType<EncounterZone>(FindObjectsSortMode.None))
        {
            if (other != this && other.spawner == spawner && spawner != null)
                Debug.LogError($"[EncounterZone] '{name}' and '{other.name}' use the same spawner '{spawner.name}'. " +
                               "Give each zone its own spawner.", this);
        }
    }

    void Update()
    {
        if (hasStarted || player == null) return;

        // Has the player walked past the green line?
        float startLineX = transform.position.x - startDistance;
        if (player.position.x >= startLineX)
            StartFight();
    }

    void StartFight()
    {
        hasStarted = true;
        fightActive = true;
        Debug.Log($"[EncounterZone] Fight started: {name}");

        // Lock the camera on this zone.
        if (gameCamera != null)
            gameCamera.Lock(transform.position.x);

        // Hide the GO arrow from the previous fight.
        GoArrow.Hide();

        // Start the waves and listen for when they're all cleared.
        if (spawner != null && spawner.CurrentWave > 0)
        {
            // This spawner was already used by another fight, so it will never send "cleared" again.
            Debug.LogError($"[EncounterZone] '{name}': spawner '{spawner.name}' was already used. Skipping this fight.", this);
            EndFight(); // don't trap the player
        }
        else if (spawner != null)
        {
            spawner.onAllWavesCleared.AddListener(EndFight);
            spawner.Begin();
        }
        else
        {
            EndFight(); // nothing to fight, so don't trap the player
        }
    }

    void EndFight()
    {
        fightActive = false;
        Debug.Log($"[EncounterZone] Fight cleared: {name}");

        if (gameCamera != null)
            gameCamera.Unlock();

        if (isFinalZone)
            GoArrow.Show("STAGE CLEAR");
        else
            GoArrow.Show("GO  >");
    }

    void FixedUpdate()
    {
        if (!fightActive || playerBody == null) return;

        // Keep the player inside the arena (invisible walls on the left and right).
        float left = transform.position.x - arenaWidth / 2f;
        float right = transform.position.x + arenaWidth / 2f;

        Vector3 pos = playerBody.position;
        if (pos.x < left || pos.x > right)
        {
            pos.x = Mathf.Clamp(pos.x, left, right);
            playerBody.position = pos;

            // Stop the player pushing into the wall.
            Vector3 vel = playerBody.linearVelocity;
            vel.x = 0f;
            playerBody.linearVelocity = vel;
        }
    }

    // Draw the lines in the Scene view so you can see them.
    void OnDrawGizmos()
    {
        Vector3 c = transform.position;

        // Red = arena walls
        Gizmos.color = Color.red;
        DrawLineAtX(c.x - arenaWidth / 2f, c);
        DrawLineAtX(c.x + arenaWidth / 2f, c);

        // Green = where the fight starts
        Gizmos.color = Color.green;
        DrawLineAtX(c.x - startDistance, c);
    }

    void DrawLineAtX(float x, Vector3 centre)
    {
        Vector3 bottom = new Vector3(x, centre.y, centre.z);
        Gizmos.DrawLine(bottom + Vector3.back * 5f, bottom + Vector3.forward * 5f);
        Gizmos.DrawLine(bottom, bottom + Vector3.up * 3f);
    }
}
