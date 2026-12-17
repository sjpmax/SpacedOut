using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The first time you're carrying enough to build a platform tile, DORK tells you
/// (lines "build_ready_1" and "build_ready_2" in localizedText_en.json).
/// The cost in the second line comes from the tile's own costs, so it stays right if they change.
/// Once per play session. Created automatically on Play.
/// </summary>
public class BuildReadyNotifier : MonoBehaviour
{
    [Tooltip("Wait after the pickup that makes it affordable, so DORK's pickup comment finishes first.")]
    public float delayAfterPickup = 6f;
    [Tooltip("Seconds the first line stays up after it finishes typing.")]
    public float holdAfterTyping = 3.5f;

    static bool announced;
    bool waiting;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => announced = false;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (FindFirstObjectByType<BuildReadyNotifier>() != null) return;
        new GameObject("[BuildReadyNotifier]").AddComponent<BuildReadyNotifier>();
    }

    IEnumerator Start()
    {
        // Inventory may be created in the same frame; give it a moment.
        while (Inventory.Instance == null) yield return null;
        Inventory.Instance.OnCountChanged += OnCountChanged;
        OnCountChanged(default, 0, 0); // already holding enough (e.g. debug materials)?
    }

    void OnDestroy()
    {
        if (Inventory.Instance != null) Inventory.Instance.OnCountChanged -= OnCountChanged;
    }

    void OnCountChanged(ItemType type, int oldCount, int newCount)
    {
        if (announced || waiting || AffordableTile() == null) return;
        StartCoroutine(Announce());
    }

    IEnumerator Announce()
    {
        waiting = true;
        yield return new WaitForSeconds(delayAfterPickup);

        // Not during the wake-up sequence, and not while already building.
        while (TutorialManager.Instance != null && TutorialManager.Instance.IsInAwakening) yield return new WaitForSeconds(1f);
        if (PlatformBuilder.Instance != null && PlatformBuilder.Instance.IsBuilding) { announced = true; waiting = false; yield break; } // already found it

        var tile = AffordableTile();
        if (tile == null || DialogueManager.Instance == null || LocalizationManager.Instance == null) { waiting = false; yield break; }
        announced = true;

        string line1 = LocalizationManager.Instance.GetText("build_ready_1");
        string line2 = LocalizationManager.Instance.GetText("build_ready_2")
            .Replace("{cost}", CostWords(tile))
            .Replace("{tile}", tile.displayName.ToLower());

        float typeSpeed = DialogueManager.Instance.defaultTypeSpeed;
        DialogueManager.Instance.ShowMessage($"> DORK: {line1}", holdAfterTyping);
        yield return new WaitForSeconds(line1.Length * typeSpeed + holdAfterTyping + 0.5f);
        DialogueManager.Instance.ShowMessage($"> DORK: {line2}", 6f);
        waiting = false;
    }

    static TileType AffordableTile()
    {
        var pb = PlatformBuilder.Instance;
        if (pb == null || Inventory.Instance == null) return null;
        foreach (var t in pb.TileTypes)
            if (t != null && t.IsAvailable && t.CanAfford(Inventory.Instance)) return t;
        return null;
    }

    static string CostWords(TileType tile)
    {
        var parts = new List<string>();
        foreach (var c in tile.costs) parts.Add($"{c.amount} {TileType.Pretty(c.item)}");
        if (parts.Count <= 1) return string.Join("", parts);
        return string.Join(", ", parts.GetRange(0, parts.Count - 1)) + " and " + parts[parts.Count - 1];
    }
}
