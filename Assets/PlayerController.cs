using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerController : MonoBehaviour
{
    public float speed;
    public float groundDist;

    public LayerMask terrainLayer;
    public Rigidbody rb;
    public SpriteRenderer sr;
    // input from the new Input System
    private Vector2 moveInput = Vector2.zero;
    public float hopForce = 5f;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        rb=gameObject.GetComponent<Rigidbody>();
    }

    // Update is called once per frame
    void Update()
    {
        RaycastHit hit;
        Vector3 castPos = transform.position;
        castPos.y += 1;
        if (Physics.Raycast(castPos, -transform.up, out hit, Mathf.Infinity, terrainLayer))
        {
            if (hit.collider != null)
            {
                Vector3 movePos = transform.position;
                movePos.y = hit.point.y + groundDist;
                transform.position = movePos;
            }
        }
        // movement is handled in FixedUpdate using the input system callbacks (OnMove)
        // flip sprite based on last horizontal input
        if (moveInput.x > 0.01f)
            sr.flipX = false;
        else if (moveInput.x < -0.01f)
            sr.flipX = true;

        

    }
    void OnHop()
    {
        Debug.Log("hop");
    }
}
