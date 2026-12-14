using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>What the player sees an item called. Gold becomes "Sporkconium" after the reveal.</summary>
public static class ItemNames
{
    public static string Display(ItemType t)
    {
        if (t == ItemType.Gold) return Sporkconium.Revealed ? "Sporkconium" : "Gold";
        return t.ToString();
    }
}

/// <summary>
/// The gold running gag.
///
/// Early on DORK calls gold worthless, and J jettisons all of it into space. Later in the story,
/// call <see cref="Reveal"/>: DORK realises it was sporkconium all along ("We've been throwing away
/// thousands of dollars worth of that stuff!"), it's renamed everywhere, and jettisoning stops.
/// Nothing calls Reveal yet; hook it to the story beat when it exists.
/// (For testing: Spaced Out > Debug > Reveal Sporkconium while playing.)
///
/// Created automatically on Play.
/// </summary>
public class Sporkconium : MonoBehaviour
{
    public static bool Revealed { get; private set; }

    /// <summary>How many chunks the player has thrown away. For DORK to rub it in later.</summary>
    public static int JettisonedCount { get; private set; }

    [Tooltip("Key that throws all your gold overboard (only before the reveal).")]
    public Key jettisonKey = Key.J;
    public Color goldColor = new Color(1f, 0.78f, 0.25f);

    private bool firstJettisonLineShown;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void CreateIfMissing()
    {
        Revealed = false;
        JettisonedCount = 0;
        if (FindFirstObjectByType<Sporkconium>() != null) return;
        new GameObject("Sporkconium").AddComponent<Sporkconium>();
    }

    /// <summary>The story beat: gold was sporkconium all along.</summary>
    public static void Reveal()
    {
        if (Revealed) return;
        Revealed = true;
        if (DialogueManager.Instance != null)
            DialogueManager.Instance.ShowDorkMessage("sporkconium_reveal", 7f);
        if (InventoryPanel.Instance != null)
            InventoryPanel.Instance.RefreshLabels();
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb == null || !kb[jettisonKey].wasPressedThisFrame) return;
        if (SleepPod.Instance != null && SleepPod.Instance.IsPlayerInside) return;
        if (InventoryPanel.Instance != null && InventoryPanel.Instance.IsOpen) return;
        Jettison();
    }

    void Jettison()
    {
        var inv = Inventory.Instance;
        if (inv == null) return;
        int count = inv.Get(ItemType.Gold);
        if (count <= 0) return;

        if (Revealed)
        {
            if (DialogueManager.Instance != null)
                DialogueManager.Instance.ShowDorkMessage("sporkconium_no_jettison", 3f);
            return;
        }

        inv.TryConsume(ItemType.Gold, count);
        JettisonedCount += count;

        var cam = Camera.main;
        if (cam != null)
            for (int i = 0; i < Mathf.Min(count, 6); i++) Toss(cam.transform);

        if (!firstJettisonLineShown && DialogueManager.Instance != null)
        {
            firstJettisonLineShown = true;
            DialogueManager.Instance.ShowDorkMessage("gold_jettison", 4f);
        }
    }

    /// <summary>A little gold nugget flung off into the dark. Purely for show.</summary>
    void Toss(Transform from)
    {
        var nugget = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        nugget.name = "Jettisoned Gold";
        Destroy(nugget.GetComponent<Collider>());
        nugget.transform.position = from.position + from.forward * 0.8f + Random.insideUnitSphere * 0.2f;
        nugget.transform.localScale = Vector3.one * Random.Range(0.12f, 0.22f);

        var r = nugget.GetComponent<Renderer>();
        var block = new MaterialPropertyBlock();
        block.SetColor("_BaseColor", goldColor);
        block.SetFloat("_Metallic", 1f);
        block.SetFloat("_Smoothness", 0.8f);
        r.SetPropertyBlock(block);

        var rb = nugget.AddComponent<Rigidbody>();
        rb.useGravity = false;
        rb.linearVelocity = (from.forward + Random.insideUnitSphere * 0.25f).normalized * Random.Range(5f, 8f);
        rb.angularVelocity = Random.insideUnitSphere * 5f;
        Destroy(nugget, 10f);
    }
}
