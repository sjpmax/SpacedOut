using System;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerController : MonoBehaviour
{
    public float moveSpeed = 8f;
    public float lookSensitivity = .2f;
    public bool magnetBootsOn = true;
    public float bootAttractionForce = 400f;
    public float AttractionCheckDistance = 5f;
    public float rotationAlignmentSpeed = 30f;
    public bool canToggleBoots = false;
    private bool hasTriedToToggle = false;
    private bool hasHeardSafetyOverride = false;

    // Stability settings
    public float groundNormalSmoothSpeed = 40f;
    public float surfaceChangeThreshold = 0.85f;

    [Header("Jump")]
    public float jumpImpulse = 6f;
    public float jumpSuppressWindow = 0.2f;
    public float coyoteTime = 0.1f;

    [Header("Standing on the surface")]
    [Tooltip("Fastest the boots will pull you down onto, or push you back out of, the surface (m/s).")]
    public float maxSnapSpeed = 6f;
    [Tooltip("How close the feet must be to the surface to count as standing on it (m).")]
    public float snapSkin = 0.05f;

    [Header("Changing planes (walls, edges)")]
    [Tooltip("Surfaces tilted less than this from the one you're on count as the same plane (degrees).")]
    public float samePlaneAngle = 10f;
    [Tooltip("To step onto a surface at a different angle, it must be at least this wide and tall (m). Stops small bumps like crates from flipping you.")]
    public float minSurfaceSize = 1.5f;
    [Tooltip("After switching planes (e.g. wrapping over an edge), ignore further switches for this long (s). Stops flip-flopping on thin edges.")]
    public float planeChangeCooldown = 0.35f;

    [Header("Getting unstuck")]
    [Tooltip("With the boots on, if you've had no surface under you for this long, you're put back at the last safe spot on the platform (s).")]
    public float recoverAfterSeconds = 3f;

    [Header("Auto-magnet (10ft safety net)")]
    public float autoMagnetRange = 3f;
    public float magnetPullAcceleration = 25f;
    public LayerMask magnetLayerMask = ~0;

    private InputSystem_Actions inputActions;
    private Vector2 moveInput;
    private Vector2 lookInput;
    private Rigidbody rb;
    private Camera playerCamera;
    private float cameraPitch = 0f;
    private float cameraYaw = 0f;
    private bool isGrounded = true;
    private Vector3 groundNormal = Vector3.up;
    private Vector3 lastGroundNormal = Vector3.up;
    private Vector3 targetGroundNormal = Vector3.up;
    private Vector3 smoothedGroundNormal = Vector3.up;
    private RaycastHit bestHit;
    private bool foundGround;

    private float magnetSuppressUntil = 0f;
    private float lastGroundedTime = 0f;
    private float airborneStartTime = -1f;
    private bool bootsAutoMagnetLineShown = false;
    private int mainPlatformLayer;
    private int platformMask;
    private CapsuleCollider capsule;
    private float footGap; // distance from the bottom of the capsule to the surface; negative = sunk into it
    private Vector3 acceptedNormal = Vector3.up; // the plane we're standing on; bumps can't change it
    private float lastPlaneChangeTime = -10f;
    private Vector3 lastSafePosition;
    private Quaternion lastSafeRotation = Quaternion.identity;
    private bool hasSafeSpot;
    private float lostGroundSince = -1f;

    void Awake()
    {
        inputActions = new InputSystem_Actions();
        rb = GetComponent<Rigidbody>();
        playerCamera = GetComponentInChildren<Camera>();
        mainPlatformLayer = LayerMask.NameToLayer("MainPlatform");
        platformMask = LayerMask.GetMask("MainPlatform");
        capsule = GetComponent<CapsuleCollider>();

        inputActions.Player.Move.performed += ctx => moveInput = ctx.ReadValue<Vector2>();
        inputActions.Player.Move.canceled += ctx => moveInput = Vector2.zero;
        inputActions.Player.Look.performed += ctx => lookInput = ctx.ReadValue<Vector2>();
        inputActions.Player.Look.canceled += ctx => lookInput = Vector2.zero;
        inputActions.Player.ToggleGravityBoots.performed += ctx => ToggleGravityBoots();
        inputActions.Player.Jump.performed += ctx => TryJump();

        Cursor.lockState = CursorLockMode.Locked;
    }

    private bool IsInPod => SleepPod.Instance != null && SleepPod.Instance.IsPlayerInside;
    private bool IsInventoryOpen => InventoryPanel.Instance != null && InventoryPanel.Instance.IsOpen;
    private bool IsMovementSuppressed => IsInPod || IsInventoryOpen;
    private bool IsLookSuppressed => IsInventoryOpen;

    public float podLookConeDegrees = 75f;

    void Update()
    {
        if (IsLookSuppressed) return;

        float mouseX = lookInput.x * lookSensitivity;
        float mouseY = lookInput.y * lookSensitivity;

        cameraYaw += mouseX;
        cameraPitch -= mouseY;
        cameraPitch = Mathf.Clamp(cameraPitch, -90f, 90f);

        if (IsInPod)
        {
            cameraYaw = Mathf.Clamp(cameraYaw, -podLookConeDegrees, podLookConeDegrees);
            cameraPitch = Mathf.Clamp(cameraPitch, -podLookConeDegrees, podLookConeDegrees);
        }

        Quaternion localYaw = Quaternion.AngleAxis(cameraYaw, Vector3.up);
        Quaternion localPitch = Quaternion.AngleAxis(cameraPitch, Vector3.right);

        playerCamera.transform.localRotation = localYaw * localPitch;
    }

    void FixedUpdate()
    {
        if (IsInPod)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            return;
        }

        CheckGround();
        SmoothGroundNormal();
        AlignToSurface();

        // Grounded state bookkeeping for jump/coyote.
        if (foundGround && Time.time >= magnetSuppressUntil)
        {
            if (airborneStartTime > 0f)
            {
                float airborneDuration = Time.time - airborneStartTime;
                if (airborneDuration > 0.5f && !bootsAutoMagnetLineShown)
                {
                    bootsAutoMagnetLineShown = true;
                    if (DialogueManager.Instance != null)
                        DialogueManager.Instance.ShowDorkMessage("boots_auto_magnet_explain", 5f);
                }
                airborneStartTime = -1f;
            }
            lastGroundedTime = Time.time;
        }
        else
        {
            if (airborneStartTime < 0f) airborneStartTime = Time.time;
        }

        // Magnet forces.
        if (magnetBootsOn && Time.time >= magnetSuppressUntil)
        {
            if (foundGround)
            {
                // Hold the feet exactly on the surface instead of shoving into it with a
                // constant 400 m/s² force. That force sank the capsule into the floor, the
                // ground rays then started inside the floor, hit the side faces of the
                // neighbouring tiles, and the player tilted toward them.
                //
                // Walking is done with MovePosition below, so the body itself carries no velocity
                // while the boots hold it. Any leftover velocity (from the snap toward the old
                // face during an edge wrap, or a bump from debris) used to turn into sideways
                // speed on the new face and launch the player.
                Vector3 n = acceptedNormal;
                float snapSpeed = 0f;
                if (footGap > snapSkin || footGap < -snapSkin)
                    snapSpeed = Mathf.Clamp(footGap / Time.fixedDeltaTime, -maxSnapSpeed, maxSnapSpeed);
                rb.linearVelocity = -n * snapSpeed;
                lastGroundNormal = smoothedGroundNormal;
                RememberSafeSpot();
                lostGroundSince = -1f;
            }
            else
            {
                // Auto-magnet safety net: closest MainPlatform point within range.
                if (TryFindClosestSurfacePoint(out Vector3 targetPoint, out Vector3 targetNormal))
                {
                    Vector3 pullDir = (targetPoint - transform.position).normalized;
                    rb.AddForce(pullDir * magnetPullAcceleration, ForceMode.Acceleration);
                    lastGroundNormal = targetNormal;

                    // Turn the feet toward the surface we're being pulled to, so the ground
                    // check can find it when we arrive (instead of landing sideways and stuck).
                    Quaternion current = rb.rotation;
                    Quaternion feetToSurface = Quaternion.FromToRotation(current * Vector3.up, targetNormal) * current;
                    rb.MoveRotation(Quaternion.Slerp(current, feetToSurface, Mathf.Clamp01(Time.fixedDeltaTime * rotationAlignmentSpeed * 0.5f)));
                }
                // Out of range: drift. (The old constant 200 m/s² push along the last normal
                // here could fling the player.)

                if (lostGroundSince < 0f) lostGroundSince = Time.time;
                if (Time.time - lostGroundSince > recoverAfterSeconds)
                    RecoverToSafeSpot();
            }
        }

        // Movement. MovePosition on a non-kinematic Rigidbody overrides
        // physics integration for the step — if we call it while airborne, the
        // jump impulse's velocity gets clobbered and the player only travels
        // ~6 inches. Skip it while jumping (suppression window active) or while
        // not grounded so the impulse actually carries.
        if (IsMovementSuppressed) return;
        if (!foundGround) return;
        if (Time.time < magnetSuppressUntil) return;

        Vector3 cameraForward = playerCamera.transform.forward;
        Vector3 cameraRight = playerCamera.transform.right;

        Vector3 forward = Vector3.ProjectOnPlane(cameraForward, transform.up).normalized;
        Vector3 right = Vector3.ProjectOnPlane(cameraRight, transform.up).normalized;

        Vector3 move = right * moveInput.x + forward * moveInput.y;
        if (move.sqrMagnitude > 1f) move.Normalize();
        rb.MovePosition(rb.position + moveSpeed * Time.fixedDeltaTime * move);
    }

    private void TryJump()
    {
        if (IsMovementSuppressed) return;
        bool canJump = foundGround || (Time.time - lastGroundedTime) < coyoteTime;
        if (!canJump) return;

        rb.AddForce(transform.up * jumpImpulse, ForceMode.VelocityChange);
        magnetSuppressUntil = Time.time + jumpSuppressWindow;
        airborneStartTime = Time.time;
    }

    private bool TryFindClosestSurfacePoint(out Vector3 point, out Vector3 normal)
    {
        point = default;
        normal = Vector3.up;

        Collider[] hits = Physics.OverlapSphere(transform.position, autoMagnetRange, magnetLayerMask, QueryTriggerInteraction.Ignore);
        float bestDist = float.MaxValue;
        bool found = false;

        for (int i = 0; i < hits.Length; i++)
        {
            var c = hits[i];
            if (mainPlatformLayer >= 0 && c.gameObject.layer != mainPlatformLayer) continue;
            Vector3 p = c.ClosestPoint(transform.position);
            float d = Vector3.Distance(p, transform.position);
            if (d < bestDist)
            {
                bestDist = d;
                point = p;
                // Cheap normal estimate: from surface point toward player.
                normal = (transform.position - p).normalized;
                if (normal.sqrMagnitude < 0.001f) normal = Vector3.up;
                found = true;
            }
        }

        return found;
    }


    private void OnEnable()
    {
        inputActions.Enable();
    }

    private void OnDisable()
    {
        inputActions.Disable();
    }

    private void ToggleGravityBoots()
    {
        if (!canToggleBoots)
        {
            // Locked until DORK fabricates the toggle controls from salvaged
            // metal (3+ Metal in inventory). Nag the player the first time
            // they try so they know it's not a broken key.
            if (!hasTriedToToggle)
            {
                hasTriedToToggle = true;
                if (DialogueManager.Instance != null)
                    DialogueManager.Instance.ShowDorkMessage("boots_locked_oops", 5f);
            }
            return;
        }
        magnetBootsOn = !magnetBootsOn;

        // First time the player toggles boots OFF, DORK reveals the 5m safety
        // override — the fictional reason for the auto-magnet's finite range.
        if (!magnetBootsOn && !hasHeardSafetyOverride)
        {
            hasHeardSafetyOverride = true;
            if (DialogueManager.Instance != null)
                DialogueManager.Instance.ShowDorkMessage("boots_safety_override", 6f);
        }
    }

    // Called by DebrisCollector once fabrication conditions are met (3 metal).
    public void UnlockBoots()
    {
        if (canToggleBoots) return;
        canToggleBoots = true;
        if (DialogueManager.Instance != null)
            DialogueManager.Instance.ShowDorkMessage("boots_now_unlocked", 4f);
    }

    private void CheckGround()
    {
        bestHit = default;
        foundGround = false;
        footGap = 0f;

        // Cast down from the top of the capsule, not its middle. If the player ever ends up
        // partly inside the floor, a ray from the middle starts inside the floor collider,
        // can't see it, and finds a wrong surface instead.
        Vector3 up = transform.up;
        float halfHeight = capsule != null ? capsule.height * 0.5f : 1f;
        float radius = capsule != null ? capsule.radius : 0.5f;
        Vector3 center = capsule != null ? transform.TransformPoint(capsule.center) : transform.position;
        Vector3 top = center + up * (halfHeight - radius);
        float castRadius = radius * 0.9f;
        float bodyLength = halfHeight * 2f - radius; // top sphere center to the bottom of the feet

        bool cameFromDownCast = false;
        if (Physics.SphereCast(top, castRadius, -up, out RaycastHit downHit,
                bodyLength + AttractionCheckDistance, platformMask, QueryTriggerInteraction.Ignore))
        {
            bestHit = downHit;
            foundGround = true;
            cameFromDownCast = true;
            footGap = downHit.distance + castRadius - bodyLength;

            // A sphere that touches a box edge reports a slanted "edge" normal, which would
            // tilt the player near the platform's edges and seams. Re-read the flat face
            // normal with a short ray at the contact point.
            if (Physics.Raycast(downHit.point + up * 0.1f, -up, out RaycastHit faceHit, 0.3f,
                    platformMask, QueryTriggerInteraction.Ignore))
            {
                bestHit.normal = faceHit.normal;
            }
        }
        else
        {
            // Nothing underfoot (walked off an edge): look around for the face we're stepping onto.
            float closestDistance = float.MaxValue;
            TryFindClosestHit((transform.forward - up).normalized, ref closestDistance);
            TryFindClosestHit((-transform.forward - up).normalized, ref closestDistance);
            TryFindClosestHit((transform.right - up).normalized, ref closestDistance);
            TryFindClosestHit((-transform.right - up).normalized, ref closestDistance);

            TryFindClosestHit(transform.forward, ref closestDistance);
            TryFindClosestHit(-transform.forward, ref closestDistance);
            TryFindClosestHit(transform.right, ref closestDistance);
            TryFindClosestHit(-transform.right, ref closestDistance);

            if (foundGround)
                footGap = Mathf.Max(0f, closestDistance - radius);
        }

        if (foundGround && cameFromDownCast)
            FilterPlaneChange(top, bodyLength);
        else if (foundGround)
            WrapOntoNextFace(); // walked off an edge: wrap onto the next face

        if (foundGround)
        {
            isGrounded = true;
            targetGroundNormal = acceptedNormal;
            Debug.DrawRay(bestHit.point, bestHit.normal * 2f, Color.red);
        }
        else
        {
            isGrounded = false;
        }
    }


    private void TryFindClosestHit(Vector3 direction, ref float closestDistance)
    {
        // Masked cast, so crates, the sleep pod and debris don't block the platform behind them.
        if (Physics.Raycast(transform.position, direction, out RaycastHit hit, AttractionCheckDistance,
                platformMask, QueryTriggerInteraction.Ignore))
        {
            if (hit.distance < closestDistance)
            {
                closestDistance = hit.distance;
                bestHit = hit;
                foundGround = true;
            }
        }
    }


    /// <summary>
    /// Decide whether the surface under us is a new plane to stand on, or just a bump.
    /// Same plane (or close): accept. Different angle: only accept if the surface is at least
    /// minSurfaceSize across in both directions. Otherwise keep the current plane.
    /// </summary>
    private void FilterPlaneChange(Vector3 top, float bodyLength)
    {
        Vector3 candidate = bestHit.normal;
        Vector3 current = isGrounded ? acceptedNormal : transform.up;

        bool samePlane = Vector3.Angle(current, candidate) <= samePlaneAngle;
        bool accept = samePlane
            || (!PlaneChangeOnCooldown
                && IsLargeSurface(bestHit.point, candidate)
                && CenterIsOver(top, bodyLength, current, candidate));
        if (accept && !samePlane) lastPlaneChangeTime = Time.time;
        acceptedNormal = accept ? candidate : current; // too small, or just switched: stay on our plane

        // Measure how high the feet are with a thin ray straight down the middle. The wide sphere
        // cast can catch the top edge of a crate beside us, which would yank us up onto it.
        if (Physics.Raycast(top, -acceptedNormal, out RaycastHit floor, bodyLength + AttractionCheckDistance,
                platformMask, QueryTriggerInteraction.Ignore)
            && Vector3.Angle(floor.normal, acceptedNormal) <= samePlaneAngle)
        {
            footGap = floor.distance - bodyLength;
        }
        else
        {
            footGap = Mathf.Max(0f, footGap); // never pull up onto an edge we're only brushing
        }
    }

    /// <summary>Remember where we last stood on the platform's top face, upright, to recover to.</summary>
    private void RememberSafeSpot()
    {
        if (PlaneChangeOnCooldown) return;
        if (Vector3.Angle(acceptedNormal, Vector3.up) > samePlaneAngle) return;
        if (footGap > 0.2f || footGap < -0.2f) return;
        lastSafePosition = rb.position;
        lastSafeRotation = rb.rotation;
        hasSafeSpot = true;
    }

    /// <summary>Stuck or lost with the boots on: put the player back where they last stood safely.</summary>
    private void RecoverToSafeSpot()
    {
        lostGroundSince = -1f;
        if (!hasSafeSpot) return;

        rb.position = lastSafePosition;
        rb.rotation = lastSafeRotation;
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        acceptedNormal = Vector3.up;
        smoothedGroundNormal = Vector3.up;
        targetGroundNormal = Vector3.up;
        lastPlaneChangeTime = Time.time;

        if (DialogueManager.Instance != null)
            DialogueManager.Instance.ShowDorkMessage("boots_recovered", 4f);
    }

    private bool PlaneChangeOnCooldown => Time.time - lastPlaneChangeTime < planeChangeCooldown;

    /// <summary>Nothing under us: step onto the face we found around the edge, unless we only just switched.</summary>
    private void WrapOntoNextFace()
    {
        Vector3 current = isGrounded ? acceptedNormal : transform.up;
        if (Vector3.Angle(current, bestHit.normal) <= samePlaneAngle)
        {
            acceptedNormal = bestHit.normal;
            return;
        }
        if (PlaneChangeOnCooldown)
        {
            acceptedNormal = current;
            footGap = 0f; // hold still on this plane until the cooldown ends
            return;
        }
        acceptedNormal = bestHit.normal;
        lastPlaneChangeTime = Time.time;
    }

    /// <summary>
    /// Does the middle of the body actually stand over the candidate surface? A wide sphere cast
    /// can brush a neighbouring face (like the top of the platform while you stand on its thin
    /// side); only switch when a ray straight down the middle agrees.
    /// </summary>
    private bool CenterIsOver(Vector3 top, float bodyLength, Vector3 down, Vector3 candidate)
    {
        return Physics.Raycast(top, -down, out RaycastHit h, bodyLength + AttractionCheckDistance,
                   platformMask, QueryTriggerInteraction.Ignore)
               && Vector3.Angle(h.normal, candidate) <= samePlaneAngle;
    }

    /// <summary>Is there flat surface with this normal reaching minSurfaceSize/2 out from the point, in all four directions?</summary>
    private bool IsLargeSurface(Vector3 point, Vector3 normal)
    {
        Vector3 t1 = Vector3.Cross(normal, Mathf.Abs(normal.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
        Vector3 t2 = Vector3.Cross(normal, t1);
        float reach = minSurfaceSize * 0.5f;
        Vector3[] offsets = { t1 * reach, -t1 * reach, t2 * reach, -t2 * reach };

        foreach (var offset in offsets)
        {
            Vector3 origin = point + offset + normal * 0.2f;
            if (!Physics.Raycast(origin, -normal, out RaycastHit h, 0.4f, platformMask, QueryTriggerInteraction.Ignore))
                return false;
            if (Vector3.Angle(h.normal, normal) > samePlaneAngle)
                return false;
        }
        return true;
    }

    private void SmoothGroundNormal()
    {
        if (!isGrounded)
        {
            smoothedGroundNormal = Vector3.up;
            return;
        }

        smoothedGroundNormal = Vector3.Slerp(
            smoothedGroundNormal,
            targetGroundNormal,
            Time.fixedDeltaTime * groundNormalSmoothSpeed
        );

        smoothedGroundNormal.Normalize();
        groundNormal = smoothedGroundNormal;
    }

    private void AlignToSurface()
    {
        if (!magnetBootsOn || !isGrounded) return;

        lastGroundNormal = smoothedGroundNormal;

        // Rotate so "up" matches the surface normal, keeping the current heading.
        Quaternion current = rb.rotation;
        Quaternion targetRotation = Quaternion.FromToRotation(current * Vector3.up, smoothedGroundNormal) * current;

        Quaternion smoothed = Quaternion.Slerp(
            current,
            targetRotation,
            Mathf.Clamp01(Time.fixedDeltaTime * rotationAlignmentSpeed)
        );
        rb.MoveRotation(smoothed);
    }
}
