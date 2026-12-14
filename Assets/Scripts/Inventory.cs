using System;
using System.Collections.Generic;
using UnityEngine;

public enum ItemType
{
    // Debris tiers ordered by density — lighter fragments arrive first because
    // the exploding planet flung them at higher initial velocities.
    Aluminum,
    Iron,
    Lead,
    Steel,        // From the keg shell on the raft, not the debris field.
    Ice,
    DataFragment,
    BiologyChunk,
    Fasteners,    // Bolts, rivets and clips from Aquatican rocket wreckage. Holds hull plates together.
    Gold,         // "Worthless", says DORK. Secretly sporkconium (see Sporkconium.cs).
    Copper        // Conducts power through wired deck plates.
    // (New types go at the end so existing saved values keep their numbers.)
}

public class Inventory : MonoBehaviour
{
    public static Inventory Instance { get; private set; }

    public event Action<ItemType, int, int> OnCountChanged;

    private readonly Dictionary<ItemType, int> counts = new Dictionary<ItemType, int>();

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    public void Add(ItemType type, int amount)
    {
        if (amount <= 0) return;
        int oldCount = Get(type);
        int newCount = oldCount + amount;
        counts[type] = newCount;
        OnCountChanged?.Invoke(type, oldCount, newCount);
    }

    public bool TryConsume(ItemType type, int amount)
    {
        if (amount <= 0) return true;
        int oldCount = Get(type);
        if (oldCount < amount) return false;
        int newCount = oldCount - amount;
        counts[type] = newCount;
        OnCountChanged?.Invoke(type, oldCount, newCount);
        return true;
    }

    public int Get(ItemType type)
    {
        return counts.TryGetValue(type, out int v) ? v : 0;
    }
}
