using UnityEngine;

/// <summary>
/// Marks a piece of debris as giving a specific item when collected (instead of the old
/// Ice / Metal tag handling). DebrisSpawner adds it to rocket wreckage (Fasteners).
/// </summary>
public class DebrisItem : MonoBehaviour
{
    public ItemType item = ItemType.Fasteners;
    public int amount = 1;
    [Tooltip("Localization key for DORK's line when you pick it up. Empty = no line.")]
    public string dorkLineKey = "";
}
