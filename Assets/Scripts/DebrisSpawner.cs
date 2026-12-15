
using UnityEngine;
using UnityEngine.InputSystem;

public class DebrisSpawner : MonoBehaviour
{
    [Header("Debris Prefabs")]
    public GameObject[] IceDebrisPrefabs;  // Array of white balls of ice
    public GameObject[] metalDebrisPrefabs;  // Array of gray/orange metal

    [Header("Spawn Settings")]
    public float spawnDistance = 50f;
    public float spawnInterval = 2f;
    public float horizontalRange = 15f;
    public float verticalRange = 10f;

    [Header("Reachability")]
    [Tooltip("Share of debris whose path passes close enough to the platform to grab. The rest float by out of reach.")]
    [Range(0f, 1f)] public float reachableChance = 0.4f;
    [Tooltip("How far past the platform's edge a piece can pass and still be grabbable (player height plus pickup range).")]
    public float reachMargin = 3f;
    [Tooltip("Gap between the platform's edge and a grabbable piece's path, so pieces skim past instead of hitting the hull.")]
    public float reachClearance = 0.6f;
    [Tooltip("Physics layers that make up the platform, used to measure how big it is now.")]
    public LayerMask platformLayers = 1 << 6;

    [Header("Size Variation")]
    public float minScale = 0.5f;  // Smallest debris
    public float maxScale = 3f;  // Largest debris

    [Header("Rocket wreckage (Fasteners)")]
    [Tooltip("Chance that a spawned piece is Aquatican rocket wreckage, which gives Fasteners instead of metal.")]
    [Range(0f, 1f)] public float wreckageChance = 0.25f;
    [Tooltip("Fasteners per wreckage piece.")]
    public int fastenersPerWreckage = 2;
    [Tooltip("Paint colour of the wreckage, so it reads differently from plain scrap.")]
    public Color wreckageColor = new Color(0.35f, 0.85f, 0.75f);

    [Header("Gold (\"worthless\" junk, secretly sporkconium)")]
    [Range(0f, 1f)] public float goldChance = 0.15f;
    public Color goldColor = new Color(1f, 0.78f, 0.25f);

    [Header("Copper (wiring for powered plates)")]
    [Tooltip("Kept rare so wired plates feel like something to work toward.")]
    [Range(0f, 1f)] public float copperChance = 0.08f;
    public Color copperColor = new Color(0.85f, 0.45f, 0.25f);

    [Header("Tutorial Settings")]
    public bool tutorialMode = true; // Spawn mostly ice during tutorial

    private Transform platform;
    private Bounds platformBounds;
    private float nextBoundsRefresh;

    void Start()
    {
        platform = FindFirstObjectByType<PlatformMover>().transform;
        InvokeRepeating("SpawnDebris", 1f, spawnInterval);
    }



    void SpawnDebris()
    {
        if (TutorialManager.Instance != null && TutorialManager.Instance.IsInAwakening)
            return;

        Vector3 spawnPos = PickSpawnPosition();

        GameObject debrisToSpawn;

        if (tutorialMode)
        {
            // 80% ice, 20% metal during tutorial
            if (Random.value < 0.8f)
                debrisToSpawn = IceDebrisPrefabs[Random.Range(0, IceDebrisPrefabs.Length)];
            else
                debrisToSpawn = metalDebrisPrefabs[Random.Range(0, metalDebrisPrefabs.Length)];
        }
        else
        {
            // 50/50 split after tutorial
            if (Random.value < 0.5f)
                debrisToSpawn = IceDebrisPrefabs[Random.Range(0, IceDebrisPrefabs.Length)];
            else
                debrisToSpawn = metalDebrisPrefabs[Random.Range(0, metalDebrisPrefabs.Length)];
        }

        // Spawn the debris
        GameObject spawnedDebris = Instantiate(debrisToSpawn, spawnPos, Random.rotation);

        // ADD SIZE VARIATION HERE
        float randomScale = Random.Range(minScale, maxScale);
        spawnedDebris.transform.localScale = Vector3.one * randomScale;

        // Some pieces are special: rocket wreckage (fasteners), gold, or copper.
        if (metalDebrisPrefabs.Length > 0)
        {
            float roll = Random.value;
            if (roll < wreckageChance)
                MakeWreckage(spawnedDebris);
            else if (roll < wreckageChance + goldChance)
                MakeSpecial(spawnedDebris, ItemType.Gold, 1, "gold_collected", "Gold Chunk", goldColor, 0.6f);
            else if (roll < wreckageChance + goldChance + copperChance)
                MakeSpecial(spawnedDebris, ItemType.Copper, 1, "copper_collected", "Copper Chunk", copperColor, 0.5f);
        }

        // Drift backward past the (stationary) platform. DebrisDrifter's
        // RequireComponent will attach a Rigidbody if the prefab lacks one.
        if (spawnedDebris.GetComponent<DebrisDrifter>() == null)
            spawnedDebris.AddComponent<DebrisDrifter>();
    }

    void MakeSpecial(GameObject debris, ItemType type, int amount, string lineKey, string name, Color color, float sizeScale)
    {
        var item = debris.AddComponent<DebrisItem>();
        item.item = type;
        item.amount = amount;
        item.dorkLineKey = lineKey;
        debris.name = name;
        debris.transform.localScale *= sizeScale; // nuggets, not boulders

        var block = new MaterialPropertyBlock();
        foreach (var r in debris.GetComponentsInChildren<Renderer>())
        {
            r.GetPropertyBlock(block);
            block.SetColor("_BaseColor", color);
            block.SetColor("_Color", color);
            // Drop the rusty scrap texture so gold and copper read as clean,
            // shiny metal and can't be mistaken for ordinary orange scrap.
            block.SetTexture("_BaseMap", Texture2D.whiteTexture);
            block.SetTexture("_MainTex", Texture2D.whiteTexture);
            block.SetTexture("_MetallicGlossMap", Texture2D.grayTexture); // half metallic if the material uses a metallic map
            block.SetFloat("_Metallic", 0.5f); // fully metallic would mirror black space and look dark
            block.SetFloat("_Smoothness", 0.8f);
            r.SetPropertyBlock(block);
        }
    }

    void MakeWreckage(GameObject debris)
    {
        var item = debris.AddComponent<DebrisItem>();
        item.item = ItemType.Fasteners;
        item.amount = fastenersPerWreckage;
        item.dorkLineKey = "fasteners_collected";
        debris.name = "Rocket Wreckage";

        var block = new MaterialPropertyBlock();
        foreach (var r in debris.GetComponentsInChildren<Renderer>())
        {
            r.GetPropertyBlock(block);
            block.SetColor("_BaseColor", wreckageColor);
            block.SetColor("_Color", wreckageColor);
            block.SetTexture("_BaseMap", Texture2D.whiteTexture);
            block.SetTexture("_MainTex", Texture2D.whiteTexture);
            r.SetPropertyBlock(block);
        }
    }

    // Picks where a new piece starts, ahead of the platform. About
    // reachableChance of pieces fly through a thin band hugging the platform's
    // outline (including its top and underside, since magnet boots let the
    // player walk there). The rest fly past further out. The band grows with
    // the platform as the player builds.
    Vector3 PickSpawnPosition()
    {
        Bounds b = GetPlatformBounds();
        float z = b.center.z + b.extents.z + spawnDistance + Random.Range(-5f, 5f);

        float innerX = b.extents.x + reachClearance;
        float innerY = b.extents.y + reachClearance;
        float outerX = b.extents.x + reachMargin;
        float outerY = b.extents.y + reachMargin;

        Vector2 offset;
        if (Random.value < reachableChance)
        {
            // Ring between the inner (clearance) and outer (reach) rectangles.
            offset = RandomInRing(innerX, innerY, outerX, outerY);
        }
        else
        {
            // Out of reach: beyond the reach rectangle, within the old spawn range.
            float farX = Mathf.Max(outerX + 2f, horizontalRange);
            float farY = Mathf.Max(outerY + 2f, verticalRange);
            offset = RandomInRing(outerX, outerY, farX, farY);
        }
        return new Vector3(b.center.x + offset.x, b.center.y + offset.y, z);
    }

    // Uniform-ish point inside the outer rectangle but outside the inner one.
    static Vector2 RandomInRing(float innerX, float innerY, float outerX, float outerY)
    {
        for (int i = 0; i < 20; i++)
        {
            var p = new Vector2(Random.Range(-outerX, outerX), Random.Range(-outerY, outerY));
            if (Mathf.Abs(p.x) > innerX || Mathf.Abs(p.y) > innerY) return p;
        }
        return new Vector2(outerX * (Random.value < 0.5f ? -1f : 1f), Random.Range(-outerY, outerY));
    }

    Bounds GetPlatformBounds()
    {
        if (Time.time < nextBoundsRefresh && platformBounds.size != Vector3.zero) return platformBounds;
        nextBoundsRefresh = Time.time + 2f;

        bool found = false;
        Bounds b = new Bounds(platform.position, Vector3.zero);
        foreach (var c in FindObjectsByType<Collider>(FindObjectsSortMode.None))
        {
            if (c.isTrigger || (platformLayers.value & (1 << c.gameObject.layer)) == 0) continue;
            if (c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic) continue; // loose objects, not hull
            if (!found) { b = c.bounds; found = true; }
            else b.Encapsulate(c.bounds);
        }
        if (!found) b = new Bounds(platform.position, new Vector3(8f, 1f, 8f));
        platformBounds = b;
        return b;
    }

    public void EndTutorialMode()
    {
        tutorialMode = false;
    }
}

