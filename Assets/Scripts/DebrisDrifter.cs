using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class DebrisDrifter : MonoBehaviour
{
    public float despawnBehindZ = -30f;
    public float tumbleAmount = 0.5f;

    Rigidbody rb;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.useGravity = false;
        rb.linearDamping = 0f;
        rb.angularDamping = 0f;
    }

    void Start()
    {
        float speed = WorldScroller.Instance.travelSpeed;
        rb.linearVelocity = Vector3.back * speed;
        rb.angularVelocity = Random.insideUnitSphere * tumbleAmount;
    }

    void Update()
    {
        if (transform.position.z < despawnBehindZ) Destroy(gameObject);
    }
}
