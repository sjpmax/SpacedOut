using System;
using UnityEngine;

public class SleepPod : MonoBehaviour
{
    public static SleepPod Instance { get; private set; }

    [Tooltip("Start the game asleep in the pod and play the wake-up sequence. Turn off to spawn standing wherever the Player is placed in the scene, ready to walk around.")]
    public bool playOpeningSequence = false;

    [Tooltip("Player is snapped here (position + rotation) while inside the pod. If null, uses this transform.")]
    public Transform sleeperAnchor;

    [Tooltip("Player is placed here when they exit. If null, uses this transform.")]
    public Transform exitAnchor;

    [Tooltip("Player Rigidbody. If null, will look up PlayerController via FindFirstObjectByType at Start.")]
    public Rigidbody playerRigidbody;

    public bool IsPlayerInside { get; private set; } = true;

    public event Action OnPlayerExitedPod;

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;

        // Skipping the opening: the player starts out of the pod, so oxygen, pickups and
        // movement are live right away. DORK's wake-up lines still play over the top.
        IsPlayerInside = playOpeningSequence;
    }

    void Start()
    {
        if (playerRigidbody == null)
        {
            var pc = FindFirstObjectByType<PlayerController>();
            if (pc != null) playerRigidbody = pc.GetComponent<Rigidbody>();
        }

        if (playerRigidbody != null && IsPlayerInside)
        {
            Transform anchor = sleeperAnchor != null ? sleeperAnchor : transform;
            playerRigidbody.position = anchor.position;
            playerRigidbody.rotation = anchor.rotation;
            playerRigidbody.linearVelocity = Vector3.zero;
            playerRigidbody.angularVelocity = Vector3.zero;
        }
    }

    public void Exit()
    {
        if (!IsPlayerInside) return;
        IsPlayerInside = false;

        if (playerRigidbody != null)
        {
            Transform anchor = exitAnchor != null ? exitAnchor : transform;
            playerRigidbody.position = anchor.position;
            playerRigidbody.rotation = anchor.rotation;
            playerRigidbody.linearVelocity = Vector3.zero;
            playerRigidbody.angularVelocity = Vector3.zero;
        }

        OnPlayerExitedPod?.Invoke();
    }
}
