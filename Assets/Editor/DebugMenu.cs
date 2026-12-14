using UnityEditor;
using UnityEngine;

/// <summary>Play-mode test shortcuts. Menu: Spaced Out > Debug.</summary>
public static class DebugMenu
{
    [MenuItem("Spaced Out/Debug/Give Build Materials")]
    static void GiveMaterials()
    {
        var inv = Inventory.Instance;
        if (inv == null) { Debug.LogWarning("Press Play first."); return; }
        inv.Add(ItemType.Aluminum, 20);
        inv.Add(ItemType.Fasteners, 10);
        inv.Add(ItemType.Copper, 6);
        inv.Add(ItemType.Gold, 3);
    }

    [MenuItem("Spaced Out/Debug/Research Wired Plate")]
    static void ResearchWired()
    {
        if (PlatformBuilder.Instance == null) { Debug.LogWarning("Press Play first."); return; }
        PlatformBuilder.Instance.ResearchByName("WiredPlate");
    }

    [MenuItem("Spaced Out/Debug/Reveal Sporkconium")]
    static void RevealSporkconium()
    {
        if (!Application.isPlaying) { Debug.LogWarning("Press Play first."); return; }
        Sporkconium.Reveal();
    }

    [MenuItem("Spaced Out/Debug/Give Build Materials", true)]
    [MenuItem("Spaced Out/Debug/Research Wired Plate", true)]
    [MenuItem("Spaced Out/Debug/Reveal Sporkconium", true)]
    static bool PlayingOnly() => Application.isPlaying;
}
