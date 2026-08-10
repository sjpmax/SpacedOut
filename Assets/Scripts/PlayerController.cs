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

    void Awake()
    {
        inputActions = new InputSystem_Actions();
        rb = GetComponent<Rigidbody>();
        playerCamera = GetComponentInChildren<Camera>();
        mainPlatformLayer = LayerMask.NameToLayer("MainPlatform");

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
                Vector3 attractionDir = (bestHit.point - transform.position).normalized;
                rb.AddForce(attractionDir * bootAttractionForce, ForceMode.Acceleration);
                lastGroundNormal = smoothedGroundNormal;
            }
            else
            {
                // Auto-magnet safety net: closest MainPlatform point within range.
                if (TryFindClosestSurfacePoint(out Vector3 targetPoint, out Vector3 targetNormal))
                {
                    Vector3 pullDir = (targetPoint - transform.position).normalized;
                    rb.AddForce(pullDir * magnetPullAcceleration, ForceMode.Acceleration);
                    lastGroundNormal = targetNormal;
                }
                else
                {
                    // Beyond range: legacy fallback keeps a whisper of pull toward last normal
                    // so drift settles rather than accelerates. Set to 0 for pure drift.
                    rb.AddForce(-lastGroundNormal * (bootAttractionForce * 0.5f), ForceMode.Acceleration);
                }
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
        float closestDistance = float.MaxValue;

        TryFindClosestHit(-transform.up, ref closestDistance);

        if (!foundGround)
        {
            TryFindClosestHit((transform.forward - transform.up).normalized, ref closestDistance);
            TryFindClosestHit((-transform.forward - transform.up).normalized, ref closestDistance);
            TryFindClosestHit((transform.right - transform.up).normalized, ref closestDistance);
            TryFindClosestHit((-transform.right - transform.up).normalized, ref closestDistance);

            TryFindClosestHit(transform.forward, ref closestDistance);
            TryFindClosestHit(-transform.forward, ref closestDistance);
            TryFindClosestHit(transform.right, ref closestDistance);
            TryFindClosestHit(-transform.right, ref closestDistance);
        }

        if (foundGround)
        {
            isGrounded = true;
            targetGroundNormal = bestHit.normal;
            Debug.DrawRay(transform.position, bestHit.normal * 2f, Color.red);
        }
        else
        {
            isGrounded = false;
        }
    }


    private void TryFindClosestHit(Vector3 direction, ref float closestDistance)
    {
        if (Physics.Raycast(transform.position, direction, out RaycastHit hit, AttractionCheckDistance))
        {
            if (hit.collider.gameObject.layer == LayerMask.NameToLayer("MainPlatform"))
            {
                if (hit.distance < closestDistance)
                {
                    closestDistance = hit.distance;
                    bestHit = hit;
                    foundGround = true;
                }
            }
        }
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

        Quaternion targetRotation = Quaternion.FromToRotation(transform.up, smoothedGroundNormal) * transform.rotation;

        Quaternion smoothed = Quaternion.Slerp(
            rb.rotation,
            targetRotation,
            Time.fixedDeltaTime * rotationAlignmentSpeed
        );
        rb.MoveRotation(smoothed);
    }
}
