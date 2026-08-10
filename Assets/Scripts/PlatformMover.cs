using UnityEngine;

// Platform now sits at world origin. Motion is inverted onto the world
// (see WorldScroller + DebrisDrifter). Class kept so existing scene
// references and DebrisSpawner.FindFirstObjectByType<PlatformMover>()
// continue to resolve.
public class PlatformMover : MonoBehaviour
{
    public float speed = 20f;

    void Start()
    {
        var rb = GetComponent<Rigidbody>();
        if (rb != null) rb.isKinematic = true;
    }
}
