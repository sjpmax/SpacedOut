using UnityEngine;

/// <summary>
/// Keeps the placeholder DORK alive-looking: a gentle hover bob, a little head tilt, and he
/// turns to face the player. Put on the DORK root; the "Head" child gets the tilt.
/// </summary>
public class DorkIdle : MonoBehaviour
{
    [Tooltip("How high the hover bob goes (m).")]
    public float bobHeight = 0.05f;
    [Tooltip("Bobs per second.")]
    public float bobSpeed = 0.6f;
    [Tooltip("How quickly he turns to face you (higher = snappier).")]
    public float turnSpeed = 2f;
    [Tooltip("Max curious head tilt (degrees).")]
    public float headTilt = 12f;

    private Vector3 restLocalPosition;
    private Transform head;
    private Transform player;
    private float seed;

    void Start()
    {
        restLocalPosition = transform.localPosition;
        head = transform.Find("Head");
        var pc = FindFirstObjectByType<PlayerController>();
        if (pc != null) player = pc.transform;
        seed = Random.value * 10f;
    }

    void Update()
    {
        float t = Time.time + seed;
        Vector3 upLocal = transform.parent != null ? transform.parent.InverseTransformDirection(transform.up) : transform.up;
        transform.localPosition = restLocalPosition + upLocal * (Mathf.Sin(t * bobSpeed * Mathf.PI * 2f) * bobHeight);

        if (player != null)
        {
            Vector3 toPlayer = Vector3.ProjectOnPlane(player.position - transform.position, transform.up);
            if (toPlayer.sqrMagnitude > 0.01f)
            {
                Quaternion face = Quaternion.LookRotation(toPlayer, transform.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, face, 1f - Mathf.Exp(-turnSpeed * Time.deltaTime));
            }
        }

        if (head != null)
            head.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 0.37f) * headTilt);
    }
}
