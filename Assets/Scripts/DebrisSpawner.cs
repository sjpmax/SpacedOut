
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

    [Header("Tutorial Settings")]
    public bool tutorialMode = true; // Spawn mostly ice during tutorial

    private Transform platform;

    void Start()
    {
        platform = FindFirstObjectByType<PlatformMover>().transform;
        InvokeRepeating("SpawnDebris", 1f, spawnInterval);
    }



    void SpawnDebris()
    {
        if (TutorialManager.Instance != null && TutorialManager.Instance.IsInAwakening)
            return;

        Vector3 spawnPos = platform.position + Vector3.forward * spawnDistance;
        spawnPos.x += Random.Range(-horizontalRange, horizontalRange);
        spawnPos.y += Random.Range(-verticalRange, verticalRange);
        spawnPos.z += Random.Range(-5f, 5f);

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

        // Some pieces are wreckage from the Aquatican rocket: painted panels full of bolts.
        if (Random.value < wreckageChance && metalDebrisPrefabs.Length > 0)
            MakeWreckage(spawnedDebris);

        // Drift backward past the (stationary) platform. DebrisDrifter's
        // RequireComponent will attach a Rigidbody if the prefab lacks one.
        if (spawnedDebris.GetComponent<DebrisDrifter>() == null)
            spawnedDebris.AddComponent<DebrisDrifter>();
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
            r.SetPropertyBlock(block);
        }
    }

    public void EndTutorialMode()
    {
        tutorialMode = false;
    }
}

