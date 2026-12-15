using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Building onto the platform. Tab toggles build mode.
///
///   Look past an edge of the platform  -> a ghost tile shows where the new one would go
///   Left click                         -> build it (spends the materials)
///   Right click on a tile you built    -> remove it (refunds the materials)
///   1 / 2                              -> previous / next tile type (once DORK has researched more)
///
/// Tiles sit on a grid the size of the starting tiles (4 m). Every tile has a snap point in the
/// middle of each of its four edges; a new tile can go on any free snap point, so pieces always
/// line up flush. For now only the top face can be built on; other faces come later.
///
/// Created automatically on Play. Tweak it by selecting "Platform Builder" while playing, or add
/// the component to an object in the scene yourself.
/// </summary>
public class PlatformBuilder : MonoBehaviour
{
    public static PlatformBuilder Instance { get; private set; }

    [Tooltip("How far from you (m) you can build or remove.")]
    public float reach = 9f;
    [Tooltip("Layers that make up the platform.")]
    public LayerMask platformLayers;
    public Color validColor = new Color(0.3f, 1f, 0.55f, 0.35f);
    public Color invalidColor = new Color(1f, 0.3f, 0.3f, 0.35f);
    public Color removeColor = new Color(1f, 0.6f, 0.1f, 0.35f);
    public Color snapPointColor = new Color(0.3f, 0.9f, 1f, 1f);

    public bool IsBuilding { get; private set; }
    public IReadOnlyList<TileType> TileTypes => tileTypes;

    // Grid
    private bool gridReady;
    private Vector2 gridOrigin;      // world x,z of the centre of cell (0,0)
    private float cellSize = 4f;
    private float tileThickness = 0.25f;
    private float topY;
    private Transform platformRoot;
    private Material defaultTileMaterial;
    private readonly Dictionary<Vector2Int, Collider> occupied = new Dictionary<Vector2Int, Collider>();

    // Types
    private readonly List<TileType> tileTypes = new List<TileType>();
    private int typeIndex;

    // Visuals
    private GameObject ghost;
    private Material ghostMaterial;
    private readonly List<GameObject> snapMarkers = new List<GameObject>();
    private Material snapMaterial;

    // Aim state
    private enum AimKind { None, Place, Remove }
    private AimKind aimKind;
    private Vector2Int aimCell;
    private bool aimValid;
    private string aimProblem = "";

    private InputSystem_Actions input;
    private Camera cam;
    private PlayerController player;
    private bool firstTileLineShown;
    private float nextNagTime;

    private static readonly Vector2Int[] Neighbours =
        { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void CreateIfMissing()
    {
        if (FindFirstObjectByType<PlatformBuilder>() != null) return;
        new GameObject("Platform Builder").AddComponent<PlatformBuilder>();
    }

    void Awake()
    {
        Instance = this;
        if (platformLayers.value == 0) platformLayers = LayerMask.GetMask("MainPlatform");

        tileTypes.AddRange(Resources.LoadAll<TileType>("TileTypes"));
        if (tileTypes.Count == 0)
        {
            var hull = ScriptableObject.CreateInstance<TileType>(); // defaults are the hull plate
            hull.name = "Hull Plate (default)";
            tileTypes.Add(hull);
        }
        tileTypes.Sort((a, b) => string.CompareOrdinal(a.name, b.name));

        input = new InputSystem_Actions();
        input.Player.PlacePiece.performed += _ => ToggleBuildMode();
        input.Player.Attack.performed += _ => { if (IsBuilding) TryPlace(); };
        input.Player.Next.performed += _ => { if (IsBuilding) CycleType(+1); };
        input.Player.Previous.performed += _ => { if (IsBuilding) CycleType(-1); };
    }

    void OnEnable() => input.Enable();
    void OnDisable() => input.Disable();

    // ------------------------------------------------------------------ public API

    /// <summary>Story hook: "DORK researched it". Makes a tile type show up in build mode.</summary>
    public void Research(TileType type)
    {
        if (type == null || type.IsAvailable) return;
        type.runtimeResearched = true;
        if (!tileTypes.Contains(type)) tileTypes.Add(type);
        if (DialogueManager.Instance != null && !string.IsNullOrEmpty(type.researchedLineKey))
            DialogueManager.Instance.ShowDorkMessage(type.researchedLineKey, 5f);
    }

    /// <summary>Research a tile type by its asset name (e.g. "WiredPlate").</summary>
    public void ResearchByName(string assetName)
    {
        foreach (var t in tileTypes)
            if (t != null && t.name == assetName) { Research(t); return; }
        Debug.LogWarning($"[Builder] No tile type named {assetName} in Resources/TileTypes.");
    }

    // ------------------------------------------------------------------ mode

    void ToggleBuildMode()
    {
        if (!IsBuilding && !CanBuildNow()) return;
        IsBuilding = !IsBuilding;
        if (IsBuilding)
        {
            ScanPlatform();
            if (CurrentType() == null) { IsBuilding = false; return; }
        }
        else
        {
            HideVisuals();
        }
    }

    bool CanBuildNow()
    {
        if (SleepPod.Instance != null && SleepPod.Instance.IsPlayerInside) return false;
        if (InventoryPanel.Instance != null && InventoryPanel.Instance.IsOpen) return false;
        return true;
    }

    TileType CurrentType()
    {
        int count = tileTypes.Count;
        for (int i = 0; i < count; i++)
        {
            var t = tileTypes[(typeIndex + i) % count];
            if (t != null && t.IsAvailable) { typeIndex = (typeIndex + i) % count; return t; }
        }
        return null;
    }

    void CycleType(int dir)
    {
        int count = tileTypes.Count;
        for (int i = 1; i <= count; i++)
        {
            int idx = ((typeIndex + dir * i) % count + count) % count;
            if (tileTypes[idx] != null && tileTypes[idx].IsAvailable) { typeIndex = idx; return; }
        }
    }

    // ------------------------------------------------------------------ grid

    /// <summary>Work out the grid from the starting tiles, and which cells are already taken.</summary>
    void ScanPlatform()
    {
        occupied.Clear();
        var tiles = new List<Collider>();
        foreach (var c in FindObjectsByType<Collider>(FindObjectsSortMode.None))
        {
            if (c.isTrigger || !c.enabled) continue;
            if ((platformLayers.value & (1 << c.gameObject.layer)) == 0) continue;
            Vector3 s = c.bounds.size;
            bool squareish = s.x > 2f && Mathf.Abs(s.x - s.z) < 0.3f && s.y < 1f;
            if (squareish) tiles.Add(c);
        }
        if (tiles.Count == 0) { gridReady = false; Debug.LogWarning("[Builder] No platform tiles found."); return; }

        if (!gridReady)
        {
            // Prefer a starting tile (not one we built) as the reference.
            Collider reference = tiles[0];
            foreach (var t in tiles) if (t.GetComponent<PlacedTile>() == null) { reference = t; break; }

            Bounds b = reference.bounds;
            cellSize = Mathf.Round(b.size.x * 100f) / 100f;
            tileThickness = b.size.y;
            topY = b.max.y;
            gridOrigin = new Vector2(b.center.x, b.center.z);
            platformRoot = reference.transform.root;
            var r = reference.GetComponentInParent<Renderer>();
            if (r == null) r = reference.GetComponentInChildren<Renderer>();
            if (r != null) defaultTileMaterial = r.sharedMaterial;
            gridReady = true;
        }

        foreach (var t in tiles)
        {
            if (t.bounds.max.y < topY - 0.3f || t.bounds.max.y > topY + 0.3f) continue; // not on this level
            occupied[CellOf(t.bounds.center)] = t;
        }
    }

    Vector2Int CellOf(Vector3 world) => new Vector2Int(
        Mathf.RoundToInt((world.x - gridOrigin.x) / cellSize),
        Mathf.RoundToInt((world.z - gridOrigin.y) / cellSize));

    Vector3 CellCenter(Vector2Int cell) => new Vector3(
        gridOrigin.x + cell.x * cellSize, topY - tileThickness * 0.5f, gridOrigin.y + cell.y * cellSize);

    bool IsOccupied(Vector2Int cell) => occupied.TryGetValue(cell, out var c) && c != null;

    bool TouchesPlatform(Vector2Int cell)
    {
        foreach (var n in Neighbours) if (IsOccupied(cell + n)) return true;
        return false;
    }

    // ------------------------------------------------------------------ per frame

    void Update()
    {
        if (!IsBuilding) return;
        if (!CanBuildNow()) { IsBuilding = false; HideVisuals(); return; }
        if (!gridReady) return;

        if (cam == null) cam = Camera.main;
        if (player == null) player = FindFirstObjectByType<PlayerController>();
        if (cam == null || player == null) return;

        UpdateAim();
        UpdateGhost();
        UpdateSnapMarkers();

        if (Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame && aimKind == AimKind.Remove)
            TryRemove();
    }

    void UpdateAim()
    {
        aimKind = AimKind.None;
        aimValid = false;
        aimProblem = "";

        // Where the view ray crosses the top surface's level (works both on the platform and
        // out over the edge, where there's nothing for a normal raycast to hit).
        Ray ray = new Ray(cam.transform.position, cam.transform.forward);
        if (Mathf.Abs(ray.direction.y) < 0.02f) return;
        float t = (topY - ray.origin.y) / ray.direction.y;
        if (t <= 0f) return;
        Vector3 point = ray.GetPoint(t);

        Vector3 flat = point - player.transform.position; flat.y = 0f;
        if (flat.magnitude > reach) { aimProblem = "Too far"; return; }

        aimCell = CellOf(point);
        if (IsOccupied(aimCell))
        {
            occupied.TryGetValue(aimCell, out var col);
            if (col != null && col.GetComponent<PlacedTile>() != null)
            {
                aimKind = AimKind.Remove;
                aimValid = CanRemove(aimCell, out aimProblem);
            }
            return;
        }

        aimKind = AimKind.Place;
        var type = CurrentType();
        if (!TouchesPlatform(aimCell)) aimProblem = "Needs a free snap point on the platform";
        else if (type == null) aimProblem = "Nothing researched to build";
        else if (!type.CanAfford(Inventory.Instance)) aimProblem = "Not enough materials";
        else aimValid = true;
    }

    // ------------------------------------------------------------------ place / remove

    void TryPlace()
    {
        if (aimKind != AimKind.Place) return;
        var type = CurrentType();
        if (!aimValid)
        {
            if (aimProblem == "Not enough materials") Nag("build_cant_afford");
            return;
        }

        type.Pay(Inventory.Instance);

        var tile = GameObject.CreatePrimitive(PrimitiveType.Cube);
        tile.name = $"{type.displayName} ({aimCell.x}, {aimCell.y})";
        tile.layer = LayerMask.NameToLayer("MainPlatform");
        tile.transform.SetParent(platformRoot, true);
        tile.transform.position = CellCenter(aimCell);
        tile.transform.rotation = Quaternion.identity;
        SetWorldScale(tile.transform, new Vector3(cellSize, tileThickness, cellSize));
        var mat = type.material != null ? type.material : defaultTileMaterial;
        if (mat != null) tile.GetComponent<Renderer>().sharedMaterial = mat;

        if (type.poweredLight) AddPower(tile, type);

        var placed = tile.AddComponent<PlacedTile>();
        placed.type = type;
        placed.cell = aimCell;
        occupied[aimCell] = tile.GetComponent<Collider>();

        if (player != null) player.RefreshStructureNow();

        if (!firstTileLineShown)
        {
            firstTileLineShown = true;
            if (DialogueManager.Instance != null) DialogueManager.Instance.ShowDorkMessage("build_first_tile", 5f);
        }
    }

    /// <summary>Wired plate: a glowing copper conduit across the deck and a light above it.</summary>
    void AddPower(GameObject tile, TileType type)
    {
        var strip = GameObject.CreatePrimitive(PrimitiveType.Cube);
        strip.name = "Conduit";
        Destroy(strip.GetComponent<Collider>());
        strip.transform.SetParent(tile.transform, false);
        // Local space of the tile is scaled to cellSize x thickness x cellSize, so use fractions.
        strip.transform.localPosition = new Vector3(0f, 0.5f + 0.01f / tileThickness, 0f);
        strip.transform.localScale = new Vector3(0.9f, 0.04f / tileThickness, 0.06f / cellSize);
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        var mat = new Material(shader != null ? shader : Shader.Find("Sprites/Default"));
        mat.SetColor("_BaseColor", type.lightColor * 3f); // HDR so bloom glows it
        strip.GetComponent<Renderer>().sharedMaterial = mat;
        strip.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        var lightGO = new GameObject("Deck Light");
        lightGO.transform.SetParent(tile.transform, false);
        lightGO.transform.position = tile.transform.position + Vector3.up * (tileThickness * 0.5f + 1.2f);
        var light = lightGO.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = type.lightColor;
        light.range = type.lightRange;
        light.intensity = type.lightIntensity;
        light.shadows = LightShadows.None;
    }

    bool CanRemove(Vector2Int cell, out string problem)
    {
        problem = "";

        // Not out from under your own feet.
        Vector3 c = CellCenter(cell);
        Vector3 p = player.transform.position;
        float half = cellSize * 0.5f + 0.3f;
        if (Mathf.Abs(p.x - c.x) < half && Mathf.Abs(p.z - c.z) < half && p.y > topY - 0.5f)
        {
            problem = "You're standing on it";
            return false;
        }

        // Don't leave any tiles floating loose: everything must still connect to the starting tiles.
        var start = new List<Vector2Int>();
        foreach (var kv in occupied)
            if (kv.Key != cell && kv.Value != null && kv.Value.GetComponent<PlacedTile>() == null) start.Add(kv.Key);
        var seen = new HashSet<Vector2Int>(start);
        var queue = new Queue<Vector2Int>(start);
        while (queue.Count > 0)
        {
            var cur = queue.Dequeue();
            foreach (var n in Neighbours)
            {
                var nb = cur + n;
                if (nb == cell || seen.Contains(nb) || !IsOccupied(nb)) continue;
                seen.Add(nb);
                queue.Enqueue(nb);
            }
        }
        foreach (var kv in occupied)
        {
            if (kv.Key == cell || kv.Value == null) continue;
            if (!seen.Contains(kv.Key)) { problem = "Other tiles would float away"; return false; }
        }
        return true;
    }

    void TryRemove()
    {
        if (!aimValid)
        {
            Nag("build_cant_remove");
            return;
        }
        occupied.TryGetValue(aimCell, out var col);
        if (col == null) return;
        var placed = col.GetComponent<PlacedTile>();
        if (placed == null) return;

        if (placed.type != null && Inventory.Instance != null) placed.type.Refund(Inventory.Instance);
        occupied.Remove(aimCell);
        Destroy(placed.gameObject);
        if (player != null) player.RefreshStructureNow();
    }

    void Nag(string key)
    {
        if (Time.time < nextNagTime || DialogueManager.Instance == null) return;
        nextNagTime = Time.time + 4f;
        DialogueManager.Instance.ShowDorkMessage(key, 3f);
    }

    static void SetWorldScale(Transform t, Vector3 worldScale)
    {
        Vector3 parentScale = t.parent != null ? t.parent.lossyScale : Vector3.one;
        t.localScale = new Vector3(worldScale.x / parentScale.x, worldScale.y / parentScale.y, worldScale.z / parentScale.z);
    }

    // ------------------------------------------------------------------ visuals

    void UpdateGhost()
    {
        if (ghost == null) CreateGhost();
        bool show = aimKind != AimKind.None;
        ghost.SetActive(show);
        if (!show) return;

        ghost.transform.position = CellCenter(aimCell) + Vector3.up * 0.02f;
        ghost.transform.localScale = new Vector3(cellSize, tileThickness + 0.04f, cellSize);
        Color c = aimKind == AimKind.Remove ? (aimValid ? removeColor : invalidColor) : (aimValid ? validColor : invalidColor);
        ghostMaterial.SetColor("_BaseColor", c);
    }

    void UpdateSnapMarkers()
    {
        int used = 0;
        Vector3 playerPos = player.transform.position;
        foreach (var kv in occupied)
        {
            if (kv.Value == null) continue;
            Vector3 center = CellCenter(kv.Key);
            if ((center - playerPos).sqrMagnitude > (reach + cellSize) * (reach + cellSize)) continue;
            foreach (var n in Neighbours)
            {
                if (IsOccupied(kv.Key + n)) continue; // socket already used
                Vector3 edgeMid = center + new Vector3(n.x, 0f, n.y) * (cellSize * 0.5f);
                edgeMid.y = topY + 0.06f;
                var m = GetMarker(used++);
                m.transform.position = edgeMid;
                bool targeted = aimKind == AimKind.Place && kv.Key + n == aimCell;
                m.transform.localScale = Vector3.one * (targeted ? 0.35f : 0.2f);
            }
        }
        for (int i = used; i < snapMarkers.Count; i++) snapMarkers[i].SetActive(false);
    }

    GameObject GetMarker(int i)
    {
        while (snapMarkers.Count <= i)
        {
            var m = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            m.name = "Snap Point";
            Destroy(m.GetComponent<Collider>());
            m.GetComponent<Renderer>().sharedMaterial = SnapMaterial();
            m.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            m.transform.SetParent(transform, false);
            snapMarkers.Add(m);
        }
        snapMarkers[i].SetActive(true);
        return snapMarkers[i];
    }

    Material SnapMaterial()
    {
        if (snapMaterial != null) return snapMaterial;
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        snapMaterial = new Material(shader != null ? shader : Shader.Find("Sprites/Default"));
        snapMaterial.SetColor("_BaseColor", snapPointColor * 2f); // over 1 so bloom makes it glow
        snapMaterial.color = snapPointColor;
        return snapMaterial;
    }

    void CreateGhost()
    {
        ghost = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ghost.name = "Build Ghost";
        Destroy(ghost.GetComponent<Collider>());
        ghost.transform.SetParent(transform, false);

        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        ghostMaterial = new Material(shader != null ? shader : Shader.Find("Sprites/Default"));
        // URP Unlit, transparent.
        ghostMaterial.SetFloat("_Surface", 1f);
        ghostMaterial.SetFloat("_Blend", 0f);
        ghostMaterial.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        ghostMaterial.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        ghostMaterial.SetFloat("_ZWrite", 0f);
        ghostMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        ghostMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        var r = ghost.GetComponent<Renderer>();
        r.sharedMaterial = ghostMaterial;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    void HideVisuals()
    {
        if (ghost != null) ghost.SetActive(false);
        foreach (var m in snapMarkers) if (m != null) m.SetActive(false);
    }

    // ------------------------------------------------------------------ HUD

    private GUIStyle hudStyle;

    void OnGUI()
    {
        if (!IsBuilding) return;
        if (hudStyle == null)
        {
            hudStyle = new GUIStyle(GUI.skin.box) { fontSize = 18, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            hudStyle.normal.textColor = Color.white;
        }

        var type = CurrentType();
        string line1 = type != null ? $"BUILD: {type.displayName}   —   {type.CostText(Inventory.Instance)}" : "BUILD: nothing researched";
        string line2 = aimKind == AimKind.Remove
            ? (aimValid ? "Right click: remove (refund)" : aimProblem)
            : (aimValid ? "Left click: build" : (aimProblem == "" ? "Look past an edge of the platform" : aimProblem));
        string line3 = "Tab: exit    1 / 2: tile type";

        float w = 640f, h = 86f;
        GUI.Box(new Rect((Screen.width - w) * 0.5f, Screen.height - h - 120f, w, h), $"{line1}\n{line2}\n{line3}", hudStyle);
    }
}
