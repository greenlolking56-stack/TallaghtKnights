using UnityEngine;

// Put this on the Main Camera.
// The camera follows the player left and right.
// An EncounterZone can "lock" it in place during a fight, then "unlock" it afterwards.
public class GameCamera : MonoBehaviour
{
    public Transform player;            // leave empty to find the player automatically
    public float smoothTime = 0.25f;    // how quickly the camera catches up (lower = snappier)

    private Vector3 offset;             // distance from the player, taken from where you placed the camera
    private bool isLocked = false;
    private float lockedX;
    private float velocityX;            // used by SmoothDamp

    void Start()
    {
        if (player == null)
            player = FindFirstObjectByType<PlayerController>().transform;

        // Remember how far the camera is from the player at the start.
        offset = transform.position - player.position;
    }

    void LateUpdate()
    {
        // Where do we want the camera to be on the X axis?
        float targetX;
        if (isLocked)
            targetX = lockedX;                      // stay on the fight
        else
            targetX = player.position.x + offset.x; // follow the player

        // Move smoothly towards it. Only X changes, height and depth stay the same.
        Vector3 pos = transform.position;
        pos.x = Mathf.SmoothDamp(pos.x, targetX, ref velocityX, smoothTime);
        transform.position = pos;
    }

    // Called by EncounterZone when a fight starts.
    public void Lock(float worldX)
    {
        isLocked = true;
        lockedX = worldX + offset.x;
    }

    // Called by EncounterZone when the fight is over.
    public void Unlock()
    {
        isLocked = false;
    }
}
