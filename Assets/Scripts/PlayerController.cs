using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// First-person player with magnet boots, rebuilt on the "custom gravity" approach from
/// Catlike Coding's Movement tutorials (Custom Gravity / Complex Gravity, the GravityBox):
/// https://catlikecoding.com/unity/tutorials/movement/complex-gravity/
///
/// The idea: the boots don't raycast for "the floor" and snap to whatever they hit. Instead the
/// platform makes a magnetic field. "Down" always points from the player to the CLOSEST POINT on
/// the platform's structure. On a flat face that's straight into the face. Near an edge the
/// closest point is the edge itself, so "down" swings smoothly around the edge as you walk over
/// it. Nothing can flip-flop, because the direction changes continuously, and small things like
/// crates don't count as structure, so they can't tip you over.
///
/// Walking is velocity based (no MovePosition): we steer the velocity along the surface toward
/// the input, and the field's pull keeps you on it, like gravity does on a planet.
///
/// Boots OFF: no pull, no control, you drift with whatever velocity you had.
/// </summary>
[RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider))]
public class PlayerController : MonoBehaviour
{
    [Header("Walking")]
    public float moveSpeed = 8f;
    [Tooltip("How quickly you reach walking speed on a surface (m/s²).")]
    public float groundAcceleration = 40f;
    [Tooltip("Steering while in the air with the boots on (m/s²). 0 = none.")]
    public float airAcceleration = 4f;

    [Header("Looking")]
    public float lookSensitivity = .2f;
    public float podLookConeDegrees = 75f;

    [Header("Magnet boots")]
    public bool magnetBootsOn = true;
    [Tooltip("False until DORK fabricates the toggle (3 metal).")]
    public bool canToggleBoots = false;
    [Tooltip("Strength of the boots' pull toward the platform (m/s²). Like gravity.")]
    public float magnetGravity = 25f;
    [Tooltip("The boots only reach the platform within this distance of your feet (m). Beyond it you drift.")]
    public float AttractionCheckDistance = 5f;
    [Tooltip("How fast the body turns to match the field (higher = snappier).")]
    public float rotationAlignmentSpeed = 15f;
    [Tooltip("Feet within this distance of the structure count as standing on it (m).")]
    public float groundedDistance = 0.12f;
    [Tooltip("Fastest the boots close a small gap to the surface while you're standing (m/s).")]
    public float maxSnapSpeed = 6f;

    [Header("What counts as platform")]
    [Tooltip("Layers that make the magnetic field.")]
    public LayerMask structureLayers;
    [Tooltip("Colliders smaller than this in their two largest directions (m) are bumps, not structure. They still block you, but don't bend 'down'.")]
    public float minStructureSize = 2f;
    [Tooltip("How often to look for new platform pieces (s), so building more platform just works.")]
    public float structureRefreshInterval = 1f;

    [Header("Jump")]
    public float jumpImpulse = 6f;
    public float jumpSuppressWindow = 0.2f;
    public float coyoteTime = 0.1f;

    [Header("Getting unstuck")]
    [Tooltip("With the boots on and out of reach of the platform this long, you're put back at the last safe spot (s).")]
    public float recoverAfterSeconds = 3f;

    // Input
    private InputSystem_Actions inputActions;
    private Vector2 moveInput;
    private Vector2 lookInput;

    // Components
    private Rigidbody rb;
    private CapsuleCollider capsule;
    private Camera playerCamera;

    // Look
    private float cameraPitch;
    private float cameraYaw;

    // Field / ground state
    private Collider[] structure = new Collider[0];
    private float nextStructureRefresh;
    private Vector3 fieldUp = Vector3.up;
    private float feetDistance = float.MaxValue;
    private bool inField;
    private bool grounded;
    private float lastGroundedTime = -10f;
    private float groundSuppressedUntil;
    private float airborneStartTime = -1f;

    // Recovery
    private Vector3 lastSafePosition;
    private Quaternion lastSafeRotation = Quaternion.identity;
    private bool hasSafeSpot;
    private float outOfFieldSince = -1f;

    // DORK one-shots
    private bool hasTriedToToggle;
    private bool hasHeardSafetyOverride;
    private bool bootsAutoMagnetLineShown;

    public bool IsGrounded => grounded;
    public Vector3 Up => fieldUp;

    private bool IsInPod => SleepPod.Instance != null && SleepPod.Instance.IsPlayerInside;
    private bool IsInventoryOpen => InventoryPanel.Instance != null && InventoryPanel.Instance.IsOpen;
    private bool IsMovementSuppressed => IsInPod || IsInventoryOpen;
    private bool IsLookSuppressed => IsInventoryOpen;

    void Awake()
    {
        inputActions = new InputSystem_Actions();
        rb = GetComponent<Rigidbody>();
        capsule = GetComponent<CapsuleCollider>();
        playerCamera = GetComponentInChildren<Camera>();

        // Space: no built-in gravity or drag. The boots' field does the pulling.
        rb.useGravity = false;
        rb.linearDamping = 0f;
        rb.angularDamping = 0f;
        rb.freezeRotation = true; // we turn the body ourselves
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        // No friction, so you slide along crates and walls instead of sticking to them.
        capsule.material = new PhysicsMaterial("Player (frictionless)")
        {
            dynamicFriction = 0f,
            staticFriction = 0f,
            frictionCombine = PhysicsMaterialCombine.Minimum,
            bounciness = 0f,
            bounceCombine = PhysicsMaterialCombine.Minimum,
        };

        if (structureLayers.value == 0)
            structureLayers = LayerMask.GetMask("MainPlatform");

        inputActions.Player.Move.performed += ctx => moveInput = ctx.ReadValue<Vector2>();
        inputActions.Player.Move.canceled += ctx => moveInput = Vector2.zero;
        inputActions.Player.Look.performed += ctx => lookInput = ctx.ReadValue<Vector2>();
        inputActions.Player.Look.canceled += ctx => lookInput = Vector2.zero;
        inputActions.Player.ToggleGravityBoots.performed += ctx => ToggleGravityBoots();
        inputActions.Player.Jump.performed += ctx => TryJump();

        Cursor.lockState = CursorLockMode.Locked;
    }

    void OnEnable() => inputActions.Enable();
    void OnDisable() => inputActions.Disable();

    // ---------------------------------------------------------------- look

    void Update()
    {
        if (IsLookSuppressed) return;

        cameraYaw += lookInput.x * lookSensitivity;
        cameraPitch -= lookInput.y * lookSensitivity;
        cameraPitch = Mathf.Clamp(cameraPitch, -89f, 89f);

        if (IsInPod)
        {
            cameraYaw = Mathf.Clamp(cameraYaw, -podLookConeDegrees, podLookConeDegrees);
            cameraPitch = Mathf.Clamp(cameraPitch, -podLookConeDegrees, podLookConeDegrees);
        }

        // Look is local to the body, so it stays right when the body turns onto another face.
        playerCamera.transform.localRotation =
            Quaternion.AngleAxis(cameraYaw, Vector3.up) * Quaternion.AngleAxis(cameraPitch, Vector3.right);
    }

    // ---------------------------------------------------------------- physics

    void FixedUpdate()
    {
        if (IsInPod)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            return;
        }

        float dt = Time.fixedDeltaTime;

        if (!magnetBootsOn)
        {
            // Floating free. Keep momentum, no pull, no steering. (Tether / rocket pack come later.)
            grounded = false;
            inField = false;
            outOfFieldSince = -1f;
            return;
        }

        SampleField();
        UpdateGrounded();
        AlignBody(dt);

        Vector3 velocity = rb.linearVelocity;

        if (inField)
        {
            outOfFieldSince = -1f;

            // Keep the velocity flowing along the surface as "down" swings around an edge.
            // Without this, walking over an edge would aim you off into space.
            if (grounded)
            {
                float speed = velocity.magnitude;
                Vector3 along = Vector3.ProjectOnPlane(velocity, fieldUp);
                if (along.sqrMagnitude > 0.0001f)
                    velocity = along.normalized * Mathf.Min(speed, moveSpeed * 1.5f);
                else
                    velocity = along;
            }

            // Steer along the surface toward the input.
            if (!IsMovementSuppressed)
            {
                Vector3 forward = Vector3.ProjectOnPlane(playerCamera.transform.forward, fieldUp).normalized;
                Vector3 right = Vector3.ProjectOnPlane(playerCamera.transform.right, fieldUp).normalized;
                Vector3 desired = Vector3.ClampMagnitude(right * moveInput.x + forward * moveInput.y, 1f) * moveSpeed;

                Vector3 current = Vector3.ProjectOnPlane(velocity, fieldUp);
                float accel = grounded ? groundAcceleration : airAcceleration;
                Vector3 change = Vector3.MoveTowards(current, desired, accel * dt) - current;
                velocity += change;
            }

            // The boots' pull. On the ground it just holds you down; collisions stop you sinking.
            velocity += -fieldUp * magnetGravity * dt;

            // Snap to the surface (Catlike's "SnapToGround"): when walking fast over an edge the
            // body would otherwise lift off a little each step. Close any small gap directly.
            if (grounded && feetDistance > 0.01f)
                velocity -= fieldUp * Mathf.Min(feetDistance / dt, maxSnapSpeed);

            if (grounded) RememberSafeSpot();
        }
        else
        {
            // Out of reach: drift. If it lasts, bring the player back.
            if (outOfFieldSince < 0f) outOfFieldSince = Time.time;
            if (Time.time - outOfFieldSince > recoverAfterSeconds)
            {
                RecoverToSafeSpot();
                return;
            }
        }

        rb.linearVelocity = velocity;
    }

    /// <summary>
    /// Find the closest point on the platform structure. "Up" points from that point to the
    /// middle of the body. Because Collider.ClosestPoint rounds off edges and corners, "up"
    /// turns smoothly as you walk over them.
    /// </summary>
    private void SampleField()
    {
        if (Time.time >= nextStructureRefresh) RefreshStructure();

        Vector3 center = BodyCenter();
        float best = float.MaxValue;
        Vector3 bestPoint = center;

        for (int i = 0; i < structure.Length; i++)
        {
            var c = structure[i];
            if (c == null || !c.enabled || !c.gameObject.activeInHierarchy) continue;
            Vector3 p = c.ClosestPoint(center);
            float d = (center - p).sqrMagnitude;
            if (d < best) { best = d; bestPoint = p; }
        }

        if (best == float.MaxValue)
        {
            inField = false;
            feetDistance = float.MaxValue;
            return;
        }

        float distance = Mathf.Sqrt(best);
        if (distance > 0.001f)
            fieldUp = (center - bestPoint) / distance;
        // (distance ~0 means we're inside the structure; keep the last "up" and let physics push us out)

        feetDistance = distance - capsule.height * 0.5f;
        inField = feetDistance <= AttractionCheckDistance;
    }

    /// <summary>Re-scan the platform on the next physics step (call after building or removing a tile).</summary>
    public void RefreshStructureNow() => nextStructureRefresh = 0f;

    /// <summary>Collect the colliders big enough to count as platform. Crates and other small bumps are left out.</summary>
    private void RefreshStructure()
    {
        nextStructureRefresh = Time.time + structureRefreshInterval;

        var found = new System.Collections.Generic.List<Collider>();
        foreach (var c in FindObjectsByType<Collider>(FindObjectsSortMode.None))
        {
            if (c.isTrigger || !c.enabled) continue;
            if ((structureLayers.value & (1 << c.gameObject.layer)) == 0) continue;
            if (c.attachedRigidbody == rb) continue;
            // ClosestPoint only works on boxes, spheres, capsules and convex meshes.
            if (c is MeshCollider mc && !mc.convex) continue;

            Vector3 size = c.bounds.size;
            float largest = Mathf.Max(size.x, size.y, size.z);
            float middle = size.x + size.y + size.z - largest - Mathf.Min(size.x, size.y, size.z);
            if (middle < minStructureSize) continue; // a bump, not a floor

            found.Add(c);
        }
        structure = found.ToArray();
    }

    private void UpdateGrounded()
    {
        bool wasGrounded = grounded;
        grounded = inField && Time.time >= groundSuppressedUntil && feetDistance <= groundedDistance;

        if (grounded)
        {
            // First catch by the boots after a real airtime: DORK explains the safety net.
            if (!wasGrounded && airborneStartTime > 0f)
            {
                if (Time.time - airborneStartTime > 0.5f && !bootsAutoMagnetLineShown)
                {
                    bootsAutoMagnetLineShown = true;
                    if (DialogueManager.Instance != null)
                        DialogueManager.Instance.ShowDorkMessage("boots_auto_magnet_explain", 5f);
                }
            }
            airborneStartTime = -1f;
            lastGroundedTime = Time.time;
        }
        else if (airborneStartTime < 0f)
        {
            airborneStartTime = Time.time;
        }
    }

    /// <summary>Turn the body so its feet point along the field, keeping the heading.</summary>
    private void AlignBody(float dt)
    {
        if (!inField) return;
        Quaternion current = rb.rotation;
        Quaternion target = Quaternion.FromToRotation(current * Vector3.up, fieldUp) * current;
        rb.MoveRotation(Quaternion.Slerp(current, target, 1f - Mathf.Exp(-rotationAlignmentSpeed * dt)));
    }

    private Vector3 BodyCenter() => transform.TransformPoint(capsule.center);

    // ---------------------------------------------------------------- jump

    private void TryJump()
    {
        if (IsMovementSuppressed || !magnetBootsOn) return;
        bool canJump = grounded || (Time.time - lastGroundedTime) < coyoteTime;
        if (!canJump) return;

        rb.linearVelocity += fieldUp * jumpImpulse;
        groundSuppressedUntil = Time.time + jumpSuppressWindow;
        grounded = false;
        airborneStartTime = Time.time;
    }

    // ---------------------------------------------------------------- boots toggle

    private void ToggleGravityBoots()
    {
        if (!canToggleBoots)
        {
            // Locked until DORK fabricates the toggle controls from salvaged metal (3 Metal).
            // Nag the first time so the player knows the key isn't broken.
            if (!hasTriedToToggle)
            {
                hasTriedToToggle = true;
                if (DialogueManager.Instance != null)
                    DialogueManager.Instance.ShowDorkMessage("boots_locked_oops", 5f);
            }
            return;
        }

        magnetBootsOn = !magnetBootsOn;

        // First time the boots go OFF, DORK reveals the safety override (the auto-magnet's range).
        if (!magnetBootsOn && !hasHeardSafetyOverride)
        {
            hasHeardSafetyOverride = true;
            if (DialogueManager.Instance != null)
                DialogueManager.Instance.ShowDorkMessage("boots_safety_override", 6f);
        }
    }

    /// <summary>Called by DebrisCollector once fabrication conditions are met (3 metal).</summary>
    public void UnlockBoots()
    {
        if (canToggleBoots) return;
        canToggleBoots = true;
        if (DialogueManager.Instance != null)
            DialogueManager.Instance.ShowDorkMessage("boots_now_unlocked", 4f);
    }

    // ---------------------------------------------------------------- recovery

    /// <summary>Remember where we last stood upright on the platform's top, to recover to.</summary>
    private void RememberSafeSpot()
    {
        if (Vector3.Angle(fieldUp, Vector3.up) > 5f) return;
        lastSafePosition = rb.position;
        lastSafeRotation = rb.rotation;
        hasSafeSpot = true;
    }

    private void RecoverToSafeSpot()
    {
        outOfFieldSince = -1f;
        if (!hasSafeSpot) return;

        rb.position = lastSafePosition;
        rb.rotation = lastSafeRotation;
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        fieldUp = Vector3.up;

        if (DialogueManager.Instance != null)
            DialogueManager.Instance.ShowDorkMessage("boots_recovered", 4f);
    }

    void OnDrawGizmosSelected()
    {
        if (!Application.isPlaying || capsule == null) return;
        Vector3 c = BodyCenter();
        Gizmos.color = grounded ? Color.green : (inField ? Color.yellow : Color.red);
        Gizmos.DrawLine(c, c - fieldUp * (capsule.height * 0.5f + Mathf.Max(0f, feetDistance)));
    }
}
