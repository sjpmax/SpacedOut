using UnityEngine;

/// <summary>A tile the player built. Only these can be removed (the starting platform can't).</summary>
public class PlacedTile : MonoBehaviour
{
    public TileType type;
    public Vector2Int cell;
}
