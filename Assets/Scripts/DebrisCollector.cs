using UnityEngine;


public class DebrisCollector : MonoBehaviour
{
    [Header("Collection Settings")]
    public float collectionRange = 2f;
    public LayerMask debrisLayer = -1; // What layers to collect from

    [Header("Audio/Effects")]
    public AudioSource collectSound;
    public ParticleSystem collectEffect;

    void Update()
    {
        // No collection while the player is horizontal in the pod.
        if (SleepPod.Instance != null && SleepPod.Instance.IsPlayerInside) return;
        CheckForDebris();
    }

    void CheckForDebris()
    {
        Collider[] nearbyDebris = Physics.OverlapSphere(transform.position, collectionRange, debrisLayer);

        foreach (Collider debris in nearbyDebris)
        {
            if (debris.GetComponentInParent<DebrisItem>() != null || debris.CompareTag("Ice") || debris.CompareTag("Metal"))
            {
                CollectDebris(debris.gameObject);
                break; // Only collect one per frame
            }
        }
    }

    void CollectDebris(GameObject debris)
    {
        // Debris that says what it gives (e.g. rocket wreckage -> Fasteners) goes straight to the inventory.
        var item = debris.GetComponentInParent<DebrisItem>();
        if (item != null)
        {
            CollectItem(item);
            PlayCollectionEffects();
            Destroy(item.gameObject);
            return;
        }

        string debrisType = debris.tag;

        switch (debrisType)
        {
            case "Ice":
                CollectIce(debris);
                break;
            case "Metal":
                CollectMetal(debris);
                break;
        }

        // Play collection effects
        PlayCollectionEffects();

        // Destroy the debris
        Destroy(debris);
    }

    void CollectIce(GameObject iceDebris)
    {
        // Get ice properties
        IceChunk iceChunk = iceDebris.GetComponent<IceChunk>();
        float oxygenGained = 30f; // Default
        string sizeName = "medium";

        if (iceChunk != null)
        {
            oxygenGained = iceChunk.GetOxygenValue();
            sizeName = iceChunk.GetSizeName();
        }

        // Add oxygen to resource manager
        if (ResourceManager.Instance != null)
        {
            ResourceManager.Instance.AddOxygen(oxygenGained);
        }

        // Drop a chunk into DORK's glass belly so you can watch it heat up.
        if (DorkBelly.Instance != null)
            DorkBelly.Instance.AddChunk();

        // Notify tutorial system
        if (TutorialManager.Instance?.debrisTutorial != null)
        {
            TutorialManager.Instance.debrisTutorial.OnIceCollected();
        }

        // Show feedback message ONLY if not in awakening phase
        if (DialogueManager.Instance != null && TutorialManager.Instance != null)
        {
            if (!TutorialManager.Instance.IsInAwakening)
            {
                DialogueManager.Instance.ShowDorkMessage($"ice_collected_{sizeName}", 5f);
            }
        }

        Debug.Log($"Collected {sizeName} ice chunk! +{oxygenGained} seconds oxygen");
    }

    void CollectMetal(GameObject metalDebris)
    {
        if (DorkBelly.Instance != null)
            DorkBelly.Instance.AddChunk(DorkBelly.Kind.Metal);

        int metalAfter = 0;
        if (Inventory.Instance != null)
        {
            Inventory.Instance.Add(ItemType.Aluminum, 1);
            metalAfter = Inventory.Instance.Get(ItemType.Aluminum);
        }

        // Story beat at 3 metal: DORK realizes he can fabricate things.
        // Also unlocks the magnet-boot toggle (canToggleBoots = true) so the
        // Phase 2 boots-off gameplay becomes available.
        if (metalAfter == 3)
        {
            if (DialogueManager.Instance != null)
                DialogueManager.Instance.ShowDorkMessage("metal_three_fabrication", 6f);
            var pc = FindFirstObjectByType<PlayerController>();
            if (pc != null) pc.UnlockBoots();
        }
        else if (DialogueManager.Instance != null)
        {
            string key = Random.value < 0.5f ? "metal_collected" : "metal_collected_sass";
            DialogueManager.Instance.ShowDorkMessage(key, 3f);
        }

        Debug.Log($"Collected metal scrap! Total: {metalAfter}");
    }

    private static bool firstCopperSeen;
    private static bool firstGoldSeen;

    // Statics survive between Play sessions when domain reload is off; reset them.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { firstCopperSeen = false; firstGoldSeen = false; }

    void CollectItem(DebrisItem item)
    {
        if (Inventory.Instance != null)
            Inventory.Instance.Add(item.item, item.amount);

        string line = item.dorkLineKey;

        // Gold: DORK's opinion changes once it's revealed as sporkconium.
        // Before that: a "don't bother" the first time, then disgust.
        if (item.item == ItemType.Gold)
        {
            if (Sporkconium.Revealed) line = "sporkconium_collected";
            else if (!firstGoldSeen) { firstGoldSeen = true; line = "gold_first"; }
            else line = "gold_collected";
        }

        // First copper ever: DORK works out how to wire the deck, unlocking Wired Plates.
        if (item.item == ItemType.Copper && !firstCopperSeen)
        {
            firstCopperSeen = true;
            line = ""; // the research line says it all
            if (PlatformBuilder.Instance != null) PlatformBuilder.Instance.ResearchByName("WiredPlate");
        }

        if (DialogueManager.Instance != null && !string.IsNullOrEmpty(line))
            DialogueManager.Instance.ShowDorkMessage(line, 4f);

        Debug.Log($"Collected {item.amount} {item.item}");
    }

    void PlayCollectionEffects()
    {
        // Play sound effect
        if (collectSound != null)
        {
            collectSound.Play();
        }

        // Play particle effect
        if (collectEffect != null)
        {
            collectEffect.Play();
        }
    }

    // Visual debug in Scene view
    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, collectionRange);
    }
}