using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Spawns enemies in waves. Each wave spawns `enemiesPerWave` enemies; when they're all dead
/// the next wave comes in, until `totalWaves` have been cleared.
/// Place it on the floor where the fight should happen. The yellow box in the Scene view is the spawn area.
/// </summary>
public class EnemySpawner : MonoBehaviour
{
    [Header("What to spawn")]
    [SerializeField] private GameObject enemyPrefab;

    [Header("Waves")]
    [SerializeField] private int enemiesPerWave = 4;
    [SerializeField] private int totalWaves = 5;
    [Tooltip("Pause after a wave is cleared before the next one arrives.")]
    [SerializeField] private float timeBetweenWaves = 1.5f;
    [Tooltip("Small gap between each enemy in a wave so they don't all pop in on the same frame.")]
    [SerializeField] private float timeBetweenSpawns = 0.25f;

    [Header("Where")]
    [Tooltip("Optional. If empty, enemies spawn at random points inside the spawn area.")]
    [SerializeField] private Transform[] spawnPoints;
    [Tooltip("Width (X) and depth (Z) of the random spawn area, centred on this object.")]
    [SerializeField] private Vector2 spawnAreaSize = new Vector2(10f, 4f);
    [Tooltip("Spawn on the left and right edges of the area (classic brawler style) instead of anywhere inside it.")]
    [SerializeField] private bool spawnFromSides = true;
    [SerializeField] private float minSpacing = 0.8f;
    [SerializeField] private LayerMask groundMask = ~0;

    [Header("When")]
    [Tooltip("Start as soon as the scene starts. Untick to start when the player walks within Trigger Range.")]
    [SerializeField] private bool startOnSceneStart = true;
    [SerializeField] private float triggerRange = 8f;

    [Header("Events (optional)")]
    public UnityEvent<int> onWaveStarted;       // wave number, 1-based
    public UnityEvent onAllWavesCleared;

    [Header("Debug")]
    [SerializeField] private bool debugLogs = true;

    // Set by an EncounterZone: the spawner then waits for the zone to call Begin().
    [HideInInspector] public bool controlledByZone;

    public int CurrentWave { get; private set; }    // 1-based, 0 = not started
    public int AliveCount => alive.Count;
    public bool Finished { get; private set; }

    private readonly List<Enemy> alive = new List<Enemy>();
    private readonly List<Vector3> usedThisWave = new List<Vector3>();
    private bool started;
    private Transform player;

    private void Start()
    {
        if (enemyPrefab == null)
        {
            Debug.LogError($"{name}: EnemySpawner has no Enemy Prefab assigned.", this);
            enabled = false;
            return;
        }
        var pc = FindFirstObjectByType<PlayerController>();
        if (pc != null) player = pc.transform;

        if (startOnSceneStart && !controlledByZone) Begin();
    }

    private void Update()
    {
        if (controlledByZone) return;
        if (!started && player != null && Mathf.Abs(player.position.x - transform.position.x) <= triggerRange)
            Begin();
    }

    /// <summary>Start the waves (also callable from other scripts or events).</summary>
    public void Begin()
    {
        if (started) return;
        started = true;
        StartCoroutine(RunWaves());
    }

    private IEnumerator RunWaves()
    {
        for (int wave = 1; wave <= totalWaves; wave++)
        {
            CurrentWave = wave;
            if (debugLogs) Debug.Log($"[EnemySpawner] Wave {wave}/{totalWaves}");
            onWaveStarted?.Invoke(wave);

            yield return SpawnWave();

            // Wait until every enemy in this wave is dead (or destroyed some other way).
            while (true)
            {
                alive.RemoveAll(e => e == null || e.IsDead);
                if (alive.Count == 0) break;
                yield return null;
            }

            if (wave < totalWaves) yield return new WaitForSeconds(timeBetweenWaves);
        }

        Finished = true;
        if (debugLogs) Debug.Log("[EnemySpawner] All waves cleared!");
        onAllWavesCleared?.Invoke();
    }

    private IEnumerator SpawnWave()
    {
        usedThisWave.Clear();
        for (int i = 0; i < enemiesPerWave; i++)
        {
            SpawnOne(i);
            if (timeBetweenSpawns > 0f) yield return new WaitForSeconds(timeBetweenSpawns);
        }
    }

    private void SpawnOne(int index)
    {
        Vector3 pos = PickPosition(index);
        GameObject go = Instantiate(enemyPrefab, pos, Quaternion.identity);
        go.name = $"{enemyPrefab.name}_W{CurrentWave}_{index + 1}";

        var enemy = go.GetComponent<Enemy>();
        if (enemy != null) alive.Add(enemy);
        else Debug.LogWarning($"[EnemySpawner] Spawned prefab has no Enemy component, it won't count towards the wave.", go);
    }

    private Vector3 PickPosition(int index)
    {
        Vector3 pos;
        if (spawnPoints != null && spawnPoints.Length > 0)
        {
            pos = spawnPoints[index % spawnPoints.Length].position;
        }
        else
        {
            Vector3 c = transform.position;
            float halfW = spawnAreaSize.x * 0.5f, halfD = spawnAreaSize.y * 0.5f;
            pos = c;
            for (int attempt = 0; attempt < 12; attempt++)
            {
                float x = spawnFromSides
                    ? c.x + (index % 2 == 0 ? -halfW : halfW) + Random.Range(-0.5f, 0.5f)  // alternate left/right
                    : c.x + Random.Range(-halfW, halfW);
                float z = c.z + Random.Range(-halfD, halfD);
                pos = new Vector3(x, c.y, z);

                bool clear = true;
                foreach (var p in usedThisWave)
                    if ((p - pos).sqrMagnitude < minSpacing * minSpacing) { clear = false; break; }
                if (clear) break;
            }
        }

        // Drop onto the floor so enemies don't spawn inside or above it.
        if (Physics.Raycast(pos + Vector3.up * 5f, Vector3.down, out RaycastHit hit, 20f, groundMask, QueryTriggerInteraction.Ignore))
            pos.y = hit.point.y + 0.02f;

        usedThisWave.Add(pos);
        return pos;
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = new Color(1f, 0.85f, 0f, 0.8f);
        Gizmos.DrawWireCube(transform.position, new Vector3(spawnAreaSize.x, 0.05f, spawnAreaSize.y));
        if (spawnFromSides && (spawnPoints == null || spawnPoints.Length == 0))
        {
            Vector3 c = transform.position;
            Gizmos.DrawLine(c + new Vector3(-spawnAreaSize.x / 2, 0, -spawnAreaSize.y / 2), c + new Vector3(-spawnAreaSize.x / 2, 1.5f, -spawnAreaSize.y / 2));
            Gizmos.DrawLine(c + new Vector3(spawnAreaSize.x / 2, 0, -spawnAreaSize.y / 2), c + new Vector3(spawnAreaSize.x / 2, 1.5f, -spawnAreaSize.y / 2));
        }
        if (!startOnSceneStart)
        {
            Gizmos.color = new Color(0f, 1f, 1f, 0.5f);
            Gizmos.DrawLine(transform.position + Vector3.left * triggerRange, transform.position + Vector3.right * triggerRange);
        }
    }
}
