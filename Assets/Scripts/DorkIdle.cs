using UnityEngine;

/// <summary>
/// Keeps the placeholder DORK alive-looking without moving his body: only the "Head" child
/// turns to watch the player and does a little curious tilt. Put on the DORK root.
/// </summary>
public class DorkIdle : MonoBehaviour
{
    [Tooltip("How quickly the head turns to follow you (higher = snappier).")]
    public float turnSpeed = 3f;
    [Tooltip("How far the head can turn left or right (degrees).")]
    public float maxHeadTurn = 110f;
    [Tooltip("Max curious head tilt (degrees).")]
    public float headTilt = 12f;

    private Transform head;
    private Transform player;
    private Quaternion headRest;
    private float yaw;
    private float seed;

    void Start()
    {
        head = transform.Find("Head");
        if (head != null) headRest = head.localRotation;
        var pc = FindFirstObjectByType<PlayerController>();
        if (pc != null) player = pc.transform;
        seed = Random.value * 10f;
    }

    void Update()
    {
        if (head == null) return;
        float t = Time.time + seed;

        float targetYaw = yaw;
        if (player != null)
        {
            // Player direction in DORK's own frame, flattened onto his "floor".
            Vector3 local = transform.InverseTransformPoint(player.position) - head.localPosition;
            local.y = 0f;
            if (local.sqrMagnitude > 0.01f)
                targetYaw = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -maxHeadTurn, maxHeadTurn);
        }
        yaw = Mathf.LerpAngle(yaw, targetYaw, 1f - Mathf.Exp(-turnSpeed * Time.deltaTime));

        head.localRotation = headRest * Quaternion.Euler(0f, yaw, Mathf.Sin(t * 0.37f) * headTilt);
    }
}
