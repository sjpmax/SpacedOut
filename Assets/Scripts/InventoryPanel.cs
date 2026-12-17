using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Inventory UI, built in code:
///  - Tab opens a slot grid (10 x 3). The top row is numbered 1-0 like a hotbar.
///  - An always-on hotbar at the top centre of the screen shows the first 10 items you hold.
/// Items appear in the order you first picked them up, and drop out when you run out.
/// Without an icon sprite, a slot shows a coloured tile with the item's symbol (Al, Fe, Cu...).
/// </summary>
public class InventoryPanel : MonoBehaviour
{
    public static InventoryPanel Instance { get; private set; }

    [Tooltip("Sort order for the inventory canvas. Sits above HUD.")]
    public int canvasSortOrder = 10;

    [Header("Layout")]
    public int columns = 10;
    public int rows = 3;
    public float slotSize = 84f;
    public float slotGap = 8f;
    [Tooltip("Always-on hotbar at the top centre of the screen.")]
    public bool showHotbar = true;
    public float hotbarSlotSize = 56f;
    public float hotbarTopMargin = 64f;

    [Header("Optional explicit icons (override auto-pull from debris prefabs)")]
    public Sprite aluminumIcon;
    public Sprite ironIcon;
    public Sprite leadIcon;
    public Sprite steelIcon;
    public Sprite iceIcon;
    public Sprite dataFragmentIcon;
    public Sprite biologyChunkIcon;
    public Sprite fastenersIcon;
    public Sprite goldIcon;
    public Sprite copperIcon;

    public bool IsOpen => panelRoot != null && panelRoot.activeSelf;

    // ---- look (dark sci-fi panel, cyan trim to match DORK's terminal) ----
    static readonly Color PanelColor = new Color(0.06f, 0.08f, 0.11f, 0.96f);
    static readonly Color TrimColor = new Color(0.25f, 0.85f, 1f, 0.9f);
    static readonly Color SlotColor = new Color(1f, 1f, 1f, 0.06f);
    static readonly Color SlotHotbarColor = new Color(0.25f, 0.85f, 1f, 0.10f);
    static readonly Color TextColor = new Color(0.85f, 0.95f, 1f);

    private InputAction toggleAction;
    private GameObject panelRoot;
    private TextMeshProUGUI tooltip;
    private readonly List<Slot> gridSlots = new List<Slot>();
    private readonly List<Slot> hotbarSlots = new List<Slot>();
    private readonly List<ItemType> order = new List<ItemType>(); // first-picked-up order

    private class Slot
    {
        public Image frame, icon;
        public TextMeshProUGUI symbol, count;
        public ItemType? item;
    }

    /// <summary>Re-read item names (e.g. after Gold is revealed as Sporkconium).</summary>
    public void RefreshLabels() => RefreshAll();

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;

        toggleAction = new InputAction("ToggleInventory", InputActionType.Button, "<Keyboard>/tab");

        var canvas = BuildCanvas();
        BuildPanel(canvas);
        if (showHotbar) BuildHotbar(canvas);
        panelRoot.SetActive(false);
    }

    void OnEnable()
    {
        toggleAction.performed += OnToggle;
        toggleAction.Enable();
    }

    void OnDisable()
    {
        toggleAction.performed -= OnToggle;
        toggleAction.Disable();
    }

    void Start()
    {
        if (Inventory.Instance != null)
        {
            Inventory.Instance.OnCountChanged += HandleCountChanged;
            // Pick up anything already held (e.g. debug "Give Build Materials" before this existed).
            foreach (ItemType t in System.Enum.GetValues(typeof(ItemType)))
                if (Inventory.Instance.Get(t) > 0 && !order.Contains(t)) order.Add(t);
        }
        AutoPullIconsFromDebrisPrefabs();
        EnsureEventSystem();
        RefreshAll();
    }

    // Hover tooltips need an EventSystem; add one if the scene doesn't have it.
    static void EnsureEventSystem()
    {
        if (FindFirstObjectByType<EventSystem>() != null) return;
        var go = new GameObject("EventSystem", typeof(EventSystem),
                                typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
        DontDestroyOnLoad(go);
    }

    void OnDestroy()
    {
        if (Inventory.Instance != null) Inventory.Instance.OnCountChanged -= HandleCountChanged;
    }

    void OnToggle(InputAction.CallbackContext ctx)
    {
        if (panelRoot == null) return;
        bool open = !panelRoot.activeSelf;
        panelRoot.SetActive(open);
        if (open) RefreshAll();
        if (tooltip != null) tooltip.text = "";
        Cursor.lockState = open ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = open;
    }

    void HandleCountChanged(ItemType type, int oldCount, int newCount)
    {
        if (newCount > 0 && !order.Contains(type)) order.Add(type);
        RefreshAll();
    }

    // ------------------------------------------------------------------ refresh

    void RefreshAll()
    {
        var held = new List<ItemType>();
        foreach (var t in order)
            if (Inventory.Instance != null && Inventory.Instance.Get(t) > 0) held.Add(t);

        for (int i = 0; i < gridSlots.Count; i++) Fill(gridSlots[i], i < held.Count ? held[i] : (ItemType?)null);
        for (int i = 0; i < hotbarSlots.Count; i++) Fill(hotbarSlots[i], i < held.Count ? held[i] : (ItemType?)null);
    }

    void Fill(Slot s, ItemType? item)
    {
        s.item = item;
        if (item == null)
        {
            s.icon.enabled = false;
            s.symbol.text = "";
            s.count.text = "";
            return;
        }
        var t = item.Value;
        var sprite = GetIconFor(t);
        s.icon.enabled = true;
        s.icon.sprite = sprite;
        s.icon.color = sprite != null ? Color.white : GetFallbackColor(t);
        s.symbol.text = sprite != null ? "" : Symbol(t);
        int n = Inventory.Instance != null ? Inventory.Instance.Get(t) : 0;
        s.count.text = n > 1 ? n.ToString() : "";
    }

    // ------------------------------------------------------------------ building

    Canvas BuildCanvas()
    {
        var canvasGO = new GameObject("InventoryCanvas");
        canvasGO.transform.SetParent(transform, false);
        var canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = canvasSortOrder;
        var scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        canvasGO.AddComponent<GraphicRaycaster>();
        return canvas;
    }

    void BuildPanel(Canvas canvas)
    {
        panelRoot = new GameObject("Root", typeof(RectTransform), typeof(Image));
        panelRoot.transform.SetParent(canvas.transform, false);
        Stretch(panelRoot.GetComponent<RectTransform>());
        panelRoot.GetComponent<Image>().color = new Color(0, 0, 0, 0.55f);

        float gridW = columns * slotSize + (columns - 1) * slotGap;
        float gridH = rows * slotSize + (rows - 1) * slotGap;
        float pad = 28f, titleH = 70f, tipH = 44f;

        // Trim (outer) and body (inner) give a simple framed panel without needing sprites.
        var trim = Box("Panel", panelRoot.transform, TrimColor);
        var trimRT = trim.rectTransform;
        trimRT.anchorMin = trimRT.anchorMax = trimRT.pivot = new Vector2(0.5f, 0.5f);
        trimRT.sizeDelta = new Vector2(gridW + pad * 2 + 6, gridH + pad * 2 + titleH + tipH + 6);

        var body = Box("Body", trim.transform, PanelColor);
        Stretch(body.rectTransform, 3);

        var title = Text("Title", body.transform, "INVENTORY", 40, TextAlignmentOptions.Center);
        title.fontStyle = FontStyles.Bold;
        title.characterSpacing = 8;
        var titleRT = title.rectTransform;
        titleRT.anchorMin = new Vector2(0, 1); titleRT.anchorMax = new Vector2(1, 1); titleRT.pivot = new Vector2(0.5f, 1);
        titleRT.anchoredPosition = new Vector2(0, -12); titleRT.sizeDelta = new Vector2(0, titleH);

        var grid = new GameObject("Grid", typeof(RectTransform)).GetComponent<RectTransform>();
        grid.SetParent(body.transform, false);
        grid.anchorMin = grid.anchorMax = new Vector2(0.5f, 1); grid.pivot = new Vector2(0.5f, 1);
        grid.anchoredPosition = new Vector2(0, -titleH - 8);
        grid.sizeDelta = new Vector2(gridW, gridH);
        var glg = grid.gameObject.AddComponent<GridLayoutGroup>();
        glg.cellSize = new Vector2(slotSize, slotSize);
        glg.spacing = new Vector2(slotGap, slotGap);
        glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        glg.constraintCount = columns;

        for (int i = 0; i < columns * rows; i++)
        {
            string number = i < columns ? ((i + 1) % 10).ToString() : null; // 1..9, 0 on the top row
            gridSlots.Add(MakeSlot(grid, slotSize, number, i < columns ? SlotHotbarColor : SlotColor, hoverable: true));
        }

        tooltip = Text("Tooltip", body.transform, "", 24, TextAlignmentOptions.Center);
        var tipRT = tooltip.rectTransform;
        tipRT.anchorMin = new Vector2(0, 0); tipRT.anchorMax = new Vector2(1, 0); tipRT.pivot = new Vector2(0.5f, 0);
        tipRT.anchoredPosition = new Vector2(0, 12); tipRT.sizeDelta = new Vector2(0, tipH);
    }

    void BuildHotbar(Canvas canvas)
    {
        int n = columns;
        float gap = 6f, pad = 6f;
        float w = n * hotbarSlotSize + (n - 1) * gap + pad * 2;

        var bar = Box("Hotbar", canvas.transform, new Color(0.06f, 0.08f, 0.11f, 0.75f));
        var rt = bar.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1); rt.pivot = new Vector2(0.5f, 1);
        rt.anchoredPosition = new Vector2(0, -hotbarTopMargin);
        rt.sizeDelta = new Vector2(w, hotbarSlotSize + pad * 2);
        bar.raycastTarget = false;

        var hlg = bar.gameObject.AddComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset((int)pad, (int)pad, (int)pad, (int)pad);
        hlg.spacing = gap;
        hlg.childControlWidth = hlg.childControlHeight = false;
        hlg.childForceExpandWidth = hlg.childForceExpandHeight = false;

        for (int i = 0; i < n; i++)
            hotbarSlots.Add(MakeSlot(rt, hotbarSlotSize, ((i + 1) % 10).ToString(), SlotHotbarColor, hoverable: false));
    }

    Slot MakeSlot(RectTransform parent, float size, string number, Color bg, bool hoverable)
    {
        var s = new Slot();
        s.frame = Box("Slot", parent, bg);
        s.frame.rectTransform.sizeDelta = new Vector2(size, size);
        s.frame.raycastTarget = hoverable;

        // thin cyan outline
        var outline = s.frame.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(TrimColor.r, TrimColor.g, TrimColor.b, 0.35f);
        outline.effectDistance = new Vector2(1.5f, -1.5f);

        s.icon = Box("Icon", s.frame.transform, Color.white);
        Stretch(s.icon.rectTransform, size * 0.16f);
        s.icon.preserveAspect = true;
        s.icon.raycastTarget = false;
        s.icon.enabled = false;

        s.symbol = Text("Symbol", s.icon.transform, "", size * 0.32f, TextAlignmentOptions.Center);
        s.symbol.fontStyle = FontStyles.Bold;
        s.symbol.color = new Color(0, 0, 0, 0.75f);
        Stretch(s.symbol.rectTransform);

        s.count = Text("Count", s.frame.transform, "", size * 0.26f, TextAlignmentOptions.BottomRight);
        s.count.fontStyle = FontStyles.Bold;
        s.count.outlineWidth = 0.25f;
        s.count.outlineColor = Color.black;
        Stretch(s.count.rectTransform, size * 0.07f);

        if (number != null)
        {
            var num = Text("Number", s.frame.transform, number, size * 0.2f, TextAlignmentOptions.TopLeft);
            num.color = new Color(TextColor.r, TextColor.g, TextColor.b, 0.6f);
            Stretch(num.rectTransform, size * 0.06f);
        }

        if (hoverable)
        {
            var trigger = s.frame.gameObject.AddComponent<EventTrigger>();
            AddTrigger(trigger, EventTriggerType.PointerEnter, () =>
            {
                if (tooltip == null || s.item == null) return;
                var t = s.item.Value;
                int n = Inventory.Instance != null ? Inventory.Instance.Get(t) : 0;
                tooltip.text = $"{ItemNames.Display(t)}  x{n}";
            });
            AddTrigger(trigger, EventTriggerType.PointerExit, () => { if (tooltip != null) tooltip.text = ""; });
        }
        return s;
    }

    static void AddTrigger(EventTrigger trigger, EventTriggerType type, System.Action action)
    {
        var entry = new EventTrigger.Entry { eventID = type };
        entry.callback.AddListener(_ => action());
        trigger.triggers.Add(entry);
    }

    static Image Box(string name, Transform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        return img;
    }

    static TextMeshProUGUI Text(string name, Transform parent, string text, float size, TextAlignmentOptions align)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var tmp = go.AddComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = size;
        tmp.color = TextColor;
        tmp.alignment = align;
        tmp.raycastTarget = false;
        return tmp;
    }

    static void Stretch(RectTransform rt, float inset = 0f)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(inset, inset);
        rt.offsetMax = new Vector2(-inset, -inset);
    }

    // ------------------------------------------------------------------ icons

    static string Symbol(ItemType type)
    {
        switch (type)
        {
            case ItemType.Aluminum: return "Al";
            case ItemType.Iron: return "Fe";
            case ItemType.Lead: return "Pb";
            case ItemType.Steel: return "St";
            case ItemType.Ice: return "H2O";
            case ItemType.DataFragment: return "Data";
            case ItemType.BiologyChunk: return "Bio";
            case ItemType.Fasteners: return "Bolt";
            case ItemType.Gold: return Sporkconium.Revealed ? "Au" : "Sp";
            case ItemType.Copper: return "Cu";
            case ItemType.MetalSheet: return Sporkconium.Revealed ? "St" : "Sh";
            case ItemType.Wire: return "Wire";
        }
        return type.ToString().Substring(0, 2);
    }

    Sprite GetIconFor(ItemType type)
    {
        switch (type)
        {
            case ItemType.Aluminum: return aluminumIcon;
            case ItemType.Iron: return ironIcon;
            case ItemType.Lead: return leadIcon;
            case ItemType.Steel: return steelIcon;
            case ItemType.Ice: return iceIcon;
            case ItemType.DataFragment: return dataFragmentIcon;
            case ItemType.BiologyChunk: return biologyChunkIcon;
            case ItemType.Fasteners: return fastenersIcon;
            case ItemType.Gold: return goldIcon;
            case ItemType.Copper: return copperIcon;
        }
        return null;
    }

    Color GetFallbackColor(ItemType type)
    {
        switch (type)
        {
            case ItemType.Aluminum: return new Color(0.82f, 0.82f, 0.86f);
            case ItemType.Iron: return new Color(0.55f, 0.52f, 0.50f);
            case ItemType.Lead: return new Color(0.42f, 0.45f, 0.50f);
            case ItemType.Steel: return new Color(0.65f, 0.70f, 0.78f);
            case ItemType.Ice: return new Color(0.5f, 0.8f, 1f);
            case ItemType.DataFragment: return new Color(1f, 0.9f, 0.3f);
            case ItemType.BiologyChunk: return new Color(0.9f, 0.4f, 0.4f);
            case ItemType.Fasteners: return new Color(0.48f, 0.52f, 0.58f); // gunmetal, like the wreckage now
            case ItemType.Gold: return new Color(1f, 0.78f, 0.25f);
            case ItemType.Copper: return new Color(0.85f, 0.45f, 0.25f);
            case ItemType.MetalSheet: return new Color(0.62f, 0.66f, 0.72f);
            case ItemType.Wire: return new Color(1f, 0.6f, 0.35f);
        }
        return Color.white;
    }

    void AutoPullIconsFromDebrisPrefabs()
    {
        // Best-effort: look for spawner refs and pull their prefabs' main textures.
        var spawner = FindFirstObjectByType<DebrisSpawner>();
        if (spawner == null) return;

        if (aluminumIcon == null)
        {
            // Existing debris prefabs are named "metal" — that art now represents aluminum.
            var tex = TryGetMainTextureFromSpawner(spawner, "metal");
            if (tex != null) aluminumIcon = SpriteFromTexture(tex);
        }
        if (iceIcon == null)
        {
            var tex = TryGetMainTextureFromSpawner(spawner, "ice");
            if (tex != null) iceIcon = SpriteFromTexture(tex);
        }
    }

    Texture2D TryGetMainTextureFromSpawner(DebrisSpawner spawner, string keyword)
    {
        var fields = spawner.GetType().GetFields();
        foreach (var f in fields)
        {
            if (!f.Name.ToLowerInvariant().Contains(keyword)) continue;
            var val = f.GetValue(spawner);
            if (val is GameObject go)
            {
                var renderer = go.GetComponentInChildren<Renderer>();
                if (renderer != null && renderer.sharedMaterial != null && renderer.sharedMaterial.mainTexture is Texture2D t)
                    return t;
            }
            else if (val is GameObject[] arr && arr.Length > 0)
            {
                var renderer = arr[0].GetComponentInChildren<Renderer>();
                if (renderer != null && renderer.sharedMaterial != null && renderer.sharedMaterial.mainTexture is Texture2D t)
                    return t;
            }
        }
        return null;
    }

    Sprite SpriteFromTexture(Texture2D tex)
    {
        return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
    }
}
