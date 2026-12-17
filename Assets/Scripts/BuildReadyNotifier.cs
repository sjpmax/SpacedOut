using System.Collections;
using UnityEngine;

/// <summary>
/// Nudges you to go talk to DORK. The first time you're carrying enough to melt something
/// (and haven't talked to him yet), he calls you over ("build_talk_hint").
/// Talking to him (E) is what explains melting and unlocks building; see DorkTalk.
/// Once per play session. Created automatically on Play.
/// </summary>
public class BuildReadyNotifier : MonoBehaviour
{
    [Tooltip("Wait after the pickup, so DORK's pickup comment finishes first.")]
    public float delayAfterPickup = 6f;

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
        while (Inventory.Instance == null) yield return null;
        Inventory.Instance.OnCountChanged += OnCountChanged;
        OnCountChanged(default, 0, 0);
    }

    void OnDestroy()
    {
        if (Inventory.Instance != null) Inventory.Instance.OnCountChanged -= OnCountChanged;
    }

    void OnCountChanged(ItemType type, int oldCount, int newCount)
    {
        if (announced || waiting || DorkTalk.BuildingUnlocked || !MeltRecipes.CanMeltAnything()) return;
        StartCoroutine(Announce());
    }

    IEnumerator Announce()
    {
        waiting = true;
        yield return new WaitForSeconds(delayAfterPickup);
        while (TutorialManager.Instance != null && TutorialManager.Instance.IsInAwakening) yield return new WaitForSeconds(1f);

        waiting = false;
        announced = true;
        if (DorkTalk.BuildingUnlocked || DialogueManager.Instance == null) yield break;
        DialogueManager.Instance.ShowDorkMessage("build_talk_hint", 5f);
    }
}
