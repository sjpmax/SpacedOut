using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;

public class InventoryPanel : MonoBehaviour
{
    public static InventoryPanel Instance { get; private set; }

    [Tooltip("Sort order for the inventory canvas. Sits above HUD.")]
    public int canvasSortOrder = 10;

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

    private InputAction toggleAction;
    private GameObject panelRoot;
    private Transform rowsParent;
    private readonly Dictionary<ItemType, PanelRow> rows = new Dictionary<ItemType, PanelRow>();

    private class PanelRow
    {
        public GameObject go;
        public TextMeshProUGUI countText;
        public TextMeshProUGUI labelText;
    }

    /// <summary>Re-read item names (e.g. after Gold is revealed as Sporkconium).</summary>
    public void RefreshLabels()
    {
        foreach (var kv in rows)
            if (kv.Value.labelText != null) kv.Value.labelText.text = ItemNames.Display(kv.Key);
    }

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;

        toggleAction = new InputAction("ToggleInventory", InputActionType.Button, "<Keyboard>/i");

        BuildCanvas();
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
        }
        AutoPullIconsFromDebrisPrefabs();
    }

    void OnDestroy()
    {
        if (Inventory.Instance != null) Inventory.Instance.OnCountChanged -= HandleCountChanged;
    }

    void OnToggle(InputAction.CallbackContext ctx)
    {
        if (panelRoot == null) return;
        bool wasOpen = panelRoot.activeSelf;
        panelRoot.SetActive(!wasOpen);
        if (!wasOpen) RefreshAllRows();
        Cursor.lockState = panelRoot.activeSelf ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = panelRoot.activeSelf;
    }

    void HandleCountChanged(ItemType type, int oldCount, int newCount)
    {
        if (!rows.ContainsKey(type) && newCount > 0)
        {
            CreateRow(type);
        }
        if (rows.TryGetValue(type, out var row))
        {
            row.countText.text = newCount.ToString();
        }
    }

    void RefreshAllRows()
    {
        if (Inventory.Instance == null) return;
        foreach (var kv in rows)
        {
            kv.Value.countText.text = Inventory.Instance.Get(kv.Key).ToString();
        }
    }

    void BuildCanvas()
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

        panelRoot = new GameObject("Root", typeof(RectTransform), typeof(Image));
        panelRoot.transform.SetParent(canvasGO.transform, false);
        var rootRT = panelRoot.GetComponent<RectTransform>();
        rootRT.anchorMin = Vector2.zero;
        rootRT.anchorMax = Vector2.one;
        rootRT.offsetMin = Vector2.zero;
        rootRT.offsetMax = Vector2.zero;
        var dim = panelRoot.GetComponent<Image>();
        dim.color = new Color(0, 0, 0, 0.7f);

        var panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(panelRoot.transform, false);
        var panelRT = panel.GetComponent<RectTransform>();
        panelRT.anchorMin = new Vector2(0.5f, 0.5f);
        panelRT.anchorMax = new Vector2(0.5f, 0.5f);
        panelRT.pivot = new Vector2(0.5f, 0.5f);
        panelRT.sizeDelta = new Vector2(560, 640);
        var panelBg = panel.GetComponent<Image>();
        panelBg.color = new Color(0.08f, 0.1f, 0.14f, 0.95f);

        var title = new GameObject("Title", typeof(RectTransform));
        title.transform.SetParent(panel.transform, false);
        var titleTMP = title.AddComponent<TextMeshProUGUI>();
        titleTMP.text = "INVENTORY";
        titleTMP.fontSize = 32;
        titleTMP.color = Color.white;
        titleTMP.alignment = TextAlignmentOptions.Top;
        var titleRT = title.GetComponent<RectTransform>();
        titleRT.anchorMin = new Vector2(0, 1);
        titleRT.anchorMax = new Vector2(1, 1);
        titleRT.pivot = new Vector2(0.5f, 1);
        titleRT.anchoredPosition = new Vector2(0, -20);
        titleRT.sizeDelta = new Vector2(0, 50);

        var rowsGO = new GameObject("Rows", typeof(RectTransform));
        rowsGO.transform.SetParent(panel.transform, false);
        var rowsRT = rowsGO.GetComponent<RectTransform>();
        rowsRT.anchorMin = new Vector2(0, 0);
        rowsRT.anchorMax = new Vector2(1, 1);
        rowsRT.offsetMin = new Vector2(24, 24);
        rowsRT.offsetMax = new Vector2(-24, -90);
        var vlg = rowsGO.AddComponent<VerticalLayoutGroup>();
        vlg.childAlignment = TextAnchor.UpperLeft;
        vlg.childControlWidth = true;
        vlg.childForceExpandWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandHeight = false;
        vlg.spacing = 8;
        rowsParent = rowsGO.transform;
    }

    void CreateRow(ItemType type)
    {
        var row = new GameObject($"Row_{type}", typeof(RectTransform), typeof(Image));
        row.transform.SetParent(rowsParent, false);
        var rt = row.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(0, 44);
        row.GetComponent<Image>().color = new Color(1, 1, 1, 0.05f);

        var hlg = row.AddComponent<HorizontalLayoutGroup>();
        hlg.childAlignment = TextAnchor.MiddleLeft;
        hlg.padding = new RectOffset(10, 10, 4, 4);
        hlg.spacing = 12;
        hlg.childControlWidth = false;
        hlg.childControlHeight = false;
        hlg.childForceExpandWidth = false;

        var iconGO = new GameObject("Icon", typeof(RectTransform), typeof(Image));
        iconGO.transform.SetParent(row.transform, false);
        iconGO.GetComponent<RectTransform>().sizeDelta = new Vector2(32, 32);
        var iconImg = iconGO.GetComponent<Image>();
        var sprite = GetIconFor(type);
        if (sprite != null) iconImg.sprite = sprite;
        else iconImg.color = GetFallbackColor(type);

        var labelGO = new GameObject("Label", typeof(RectTransform));
        labelGO.transform.SetParent(row.transform, false);
        labelGO.GetComponent<RectTransform>().sizeDelta = new Vector2(360, 32);
        var labelTMP = labelGO.AddComponent<TextMeshProUGUI>();
        labelTMP.text = ItemNames.Display(type);
        labelTMP.fontSize = 22;
        labelTMP.color = Color.white;
        labelTMP.alignment = TextAlignmentOptions.MidlineLeft;

        var countGO = new GameObject("Count", typeof(RectTransform));
        countGO.transform.SetParent(row.transform, false);
        countGO.GetComponent<RectTransform>().sizeDelta = new Vector2(80, 32);
        var countTMP = countGO.AddComponent<TextMeshProUGUI>();
        countTMP.text = "0";
        countTMP.fontSize = 22;
        countTMP.color = Color.white;
        countTMP.alignment = TextAlignmentOptions.MidlineRight;

        rows[type] = new PanelRow { go = row, countText = countTMP, labelText = labelTMP };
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
            case ItemType.Fasteners: return new Color(0.35f, 0.85f, 0.75f);
            case ItemType.Gold: return new Color(1f, 0.78f, 0.25f);
            case ItemType.Copper: return new Color(0.85f, 0.45f, 0.25f);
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
