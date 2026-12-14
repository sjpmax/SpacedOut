using System;
using UnityEngine;

/// <summary>
/// One kind of platform tile (hull plate, and later grating, solar panel, airlock...).
/// Make new ones in the Project window: right-click > Create > Spaced Out > Tile Type, and put
/// them in Assets/Resources/TileTypes so the builder finds them.
///
/// Tiles stay hidden from the build menu until <see cref="researched"/> is true. Flip it from a
/// story beat ("DORK researched it") with PlatformBuilder.Instance.Research(tileType).
/// </summary>
[CreateAssetMenu(menuName = "Spaced Out/Tile Type", fileName = "New Tile Type")]
public class TileType : ScriptableObject
{
    [Serializable]
    public struct Cost
    {
        public ItemType item;
        public int amount;
    }

    public string displayName = "Hull Plate";
    [TextArea] public string description = "A slab of salvaged plating, bolted down. Stand on it. Don't think about it.";

    [Tooltip("What it takes to build one. Removing the tile refunds all of it.")]
    public Cost[] costs =
    {
        new Cost { item = ItemType.Aluminum, amount = 4 },
        new Cost { item = ItemType.Fasteners, amount = 2 },
    };

    [Tooltip("Shows up in build mode. Start false for tiles DORK hasn't figured out yet.")]
    public bool researched = true;

    [Tooltip("Look of the tile. Leave empty to match the starting platform.")]
    public Material material;

    [Header("Power")]
    [Tooltip("Wired tile: glowing conduit strip and a deck light. (Later: powers sealed rooms, oxygen...)")]
    public bool poweredLight = false;
    public Color lightColor = new Color(1f, 0.85f, 0.65f);
    public float lightRange = 7f;
    public float lightIntensity = 2.5f;

    [Tooltip("Localization key DORK says when you research this tile. Optional.")]
    public string researchedLineKey = "";

    [NonSerialized] public bool runtimeResearched; // research done this session (asset stays untouched)

    public bool IsAvailable => researched || runtimeResearched;

    public bool CanAfford(Inventory inv)
    {
        if (inv == null) return false;
        foreach (var c in costs) if (inv.Get(c.item) < c.amount) return false;
        return true;
    }

    public void Pay(Inventory inv)
    {
        foreach (var c in costs) inv.TryConsume(c.item, c.amount);
    }

    public void Refund(Inventory inv)
    {
        foreach (var c in costs) inv.Add(c.item, c.amount);
    }

    public string CostText(Inventory inv)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var c in costs)
        {
            if (sb.Length > 0) sb.Append("  +  ");
            int have = inv != null ? inv.Get(c.item) : 0;
            sb.Append($"{c.amount} {Pretty(c.item)} ({have})");
        }
        return sb.ToString();
    }

    public static string Pretty(ItemType t) => t == ItemType.Aluminum ? "scrap metal" : ItemNames.Display(t).ToLower();
}
