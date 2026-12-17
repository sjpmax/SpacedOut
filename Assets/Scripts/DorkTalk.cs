using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Talking to DORK and his belly furnace.
///
/// Walk up to DORK: "[E] Talk to DORK" appears. The first talk plays his melting idea
/// ("dork_melt_idea") and unlocks building. Every talk opens the furnace menu, where you tell him
/// what to melt (see <see cref="MeltRecipes"/>). Ice still goes in automatically for air.
/// Built in code and created automatically on Play.
/// </summary>
public class DorkTalk : MonoBehaviour
{
    /// <summary>Building (B) only works after DORK's melting talk.</summary>
    public static bool BuildingUnlocked;
    public static DorkTalk Instance { get; private set; }
    public bool IsOpen => menu != null && menu.activeSelf;

    [Tooltip("How close you need to be to talk.")]
    public float talkRange = 3f;

    InputAction talkAction;
    Transform dork, player;
    PlayerController playerController;
    GameObject prompt, menu;
    readonly List<(MeltRecipes.Recipe recipe, TextMeshProUGUI label, Button one, Button all)> rows =
        new List<(MeltRecipes.Recipe, TextMeshProUGUI, Button, Button)>();
    bool meltedThisVisit;

    static readonly Color Cyan = new Color(0.25f, 0.85f, 1f);
    static readonly Color Panel = new Color(0.06f, 0.08f, 0.11f, 0.96f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { BuildingUnlocked = false; Instance = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (Instance != null) return;
        var go = new GameObject("[DorkTalk]");
        DontDestroyOnLoad(go);
        go.AddComponent<DorkTalk>();
    }

    void Awake()
    {
        Instance = this;
        talkAction = new InputAction("TalkToDork", InputActionType.Button, "<Keyboard>/e");
        BuildUI();
    }

    void OnEnable()
    {
        talkAction.performed += OnTalk;
        talkAction.Enable();
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    void OnDisable()
    {
        talkAction.performed -= OnTalk;
        talkAction.Disable();
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    // Restart from the game over screen is a fresh run.
    void OnSceneLoaded(Scene s, LoadSceneMode m) { BuildingUnlocked = false; dork = null; player = null; CloseMenu(); }

    void Update()
    {
        if (dork == null) { var d = FindFirstObjectByType<DorkIdle>(); if (d != null) dork = d.transform; }
        if (player == null)
        {
            playerController = FindFirstObjectByType<PlayerController>();
            if (playerController != null) player = playerController.transform;
        }

        prompt.SetActive(!IsOpen && CanTalk());

        if (IsOpen)
        {
            RefreshRows();
            var kb = Keyboard.current;
            if ((kb != null && kb.escapeKey.wasPressedThisFrame) || !InRange()) CloseMenu();
        }
    }

    bool InRange() => dork != null && player != null &&
                      Vector3.Distance(dork.position, player.position) <= talkRange;

    bool CanTalk()
    {
        if (!InRange() || Time.timeScale == 0f) return false;
        if (SleepPod.Instance != null && SleepPod.Instance.IsPlayerInside) return false;
        if (InventoryPanel.Instance != null && InventoryPanel.Instance.IsOpen) return false;
        if (PlatformBuilder.Instance != null && PlatformBuilder.Instance.IsBuilding) return false;
        return true;
    }

    void OnTalk(InputAction.CallbackContext ctx)
    {
        if (IsOpen) { CloseMenu(); return; }
        if (!CanTalk()) return;

        if (!BuildingUnlocked)
        {
            BuildingUnlocked = true;
            if (DialogueManager.Instance != null) DialogueManager.Instance.ShowDorkMessage("dork_melt_idea", 7f);
        }
        else if (!MeltRecipes.CanMeltAnything() && DialogueManager.Instance != null)
        {
            DialogueManager.Instance.ShowDorkMessage("dork_nothing_to_melt", 4f);
        }
        OpenMenu();
    }

    void OpenMenu()
    {
        meltedThisVisit = false;
        menu.SetActive(true);
        if (playerController != null) playerController.enabled = false; // stop looking around while choosing
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        EnsureEventSystem();
        RefreshRows();
    }

    void CloseMenu()
    {
        if (menu == null || !menu.activeSelf) return;
        menu.SetActive(false);
        if (playerController != null) playerController.enabled = true;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    void Melt(MeltRecipes.Recipe r, bool all)
    {
        int batches = MeltRecipes.Melt(r, all ? int.MaxValue : 1);
        if (batches <= 0) return;
        if (DorkBelly.Instance != null)
            for (int i = 0; i < Mathf.Min(batches, 3); i++) DorkBelly.Instance.AddChunk(DorkBelly.Kind.Metal);
        if (!meltedThisVisit && DialogueManager.Instance != null)
        {
            meltedThisVisit = true;
            DialogueManager.Instance.ShowDorkMessage("dork_melted", 3f);
        }
        RefreshRows();
    }

    void RefreshRows()
    {
        var inv = Inventory.Instance;
        foreach (var row in rows)
        {
            var r = row.recipe;
            int have = inv != null ? inv.Get(r.input) : 0;
            row.label.text = $"{r.inputAmount} {ItemNames.Display(r.input)}  >  {r.outputAmount} {ItemNames.Display(r.output)}" +
                             $"   <color=#8899aa>(you have {have})</color>";
            bool can = have >= r.inputAmount;
            row.one.interactable = can;
            row.all.interactable = can;
        }
    }

    // ------------------------------------------------------------------ UI

    void BuildUI()
    {
        var canvasGO = new GameObject("DorkTalkCanvas");
        canvasGO.transform.SetParent(transform, false);
        var canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 20;
        var scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        canvasGO.AddComponent<GraphicRaycaster>();

        // Prompt, just below the screen centre.
        var p = NewText("Prompt", canvasGO.transform, "[E]  Talk to DORK", 30, Cyan, TextAlignmentOptions.Center);
        p.outlineWidth = 0.2f; p.outlineColor = Color.black;
        var prt = p.rectTransform;
        prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0.5f, 0.5f);
        prt.anchoredPosition = new Vector2(0, -90);
        prt.sizeDelta = new Vector2(600, 50);
        prompt = p.gameObject;
        prompt.SetActive(false);

        // Furnace menu.
        var border = NewImage("Furnace", canvasGO.transform, Cyan);
        var brt = border.rectTransform;
        brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0.5f, 0.5f);
        brt.anchoredPosition = new Vector2(0, 60);
        float h = 150 + MeltRecipes.All.Count * 80;
        brt.sizeDelta = new Vector2(860, h);
        menu = border.gameObject;

        var body = NewImage("Body", border.transform, Panel);
        Stretch(body.rectTransform, 3);
        var v = body.gameObject.AddComponent<VerticalLayoutGroup>();
        v.padding = new RectOffset(28, 28, 20, 20);
        v.spacing = 14;
        v.childControlWidth = true; v.childControlHeight = true;
        v.childForceExpandWidth = true; v.childForceExpandHeight = false;

        var title = NewText("Title", body.transform, "DORK'S BELLY FURNACE", 36, Cyan, TextAlignmentOptions.Center);
        title.fontStyle = FontStyles.Bold; title.characterSpacing = 6;
        var sub = NewText("Sub", body.transform, "Ice goes in automatically for air. Everything else, just ask.   [E] or [Esc] to close",
                          20, new Color(0.7f, 0.78f, 0.85f), TextAlignmentOptions.Center);

        foreach (var r in MeltRecipes.All)
        {
            var row = new GameObject("Row", typeof(RectTransform));
            row.transform.SetParent(body.transform, false);
            var hl = row.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 14; hl.childAlignment = TextAnchor.MiddleLeft;
            hl.childControlWidth = true; hl.childControlHeight = true;
            hl.childForceExpandWidth = false; hl.childForceExpandHeight = false;
            row.AddComponent<LayoutElement>().minHeight = 56;

            var label = NewText("Label", row.transform, "", 26, new Color(0.88f, 0.95f, 1f), TextAlignmentOptions.MidlineLeft);
            label.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            var recipe = r;
            var one = NewButton(row.transform, "MELT 1", () => Melt(recipe, false));
            var all = NewButton(row.transform, "MELT ALL", () => Melt(recipe, true));
            rows.Add((r, label, one, all));
        }
        menu.SetActive(false);
    }

    Button NewButton(Transform parent, string text, UnityEngine.Events.UnityAction onClick)
    {
        var img = NewImage(text, parent, new Color(0.1f, 0.14f, 0.18f, 1f));
        var le = img.gameObject.AddComponent<LayoutElement>();
        le.minWidth = 150; le.minHeight = 52;
        var o = img.gameObject.AddComponent<Outline>();
        o.effectColor = new Color(Cyan.r, Cyan.g, Cyan.b, 0.7f);
        var b = img.gameObject.AddComponent<Button>();
        var c = b.colors; c.disabledColor = new Color(0.4f, 0.4f, 0.4f, 0.5f); b.colors = c;
        b.onClick.AddListener(onClick);
        var t = NewText("Label", img.transform, text, 22, Cyan, TextAlignmentOptions.Center);
        t.fontStyle = FontStyles.Bold;
        Stretch(t.rectTransform, 0);
        return b;
    }

    static Image NewImage(string name, Transform parent, Color c)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = c;
        return img;
    }

    static TextMeshProUGUI NewText(string name, Transform parent, string text, float size, Color color, TextAlignmentOptions align)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<TextMeshProUGUI>();
        t.text = text; t.fontSize = size; t.color = color; t.alignment = align;
        t.raycastTarget = false;
        return t;
    }

    static void Stretch(RectTransform rt, float inset)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(inset, inset); rt.offsetMax = new Vector2(-inset, -inset);
    }

    static void EnsureEventSystem()
    {
        if (FindFirstObjectByType<EventSystem>() != null) return;
        new GameObject("EventSystem", typeof(EventSystem),
                       typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
    }
}

/// <summary>
/// What DORK can melt. Add a line here for new recipes; the furnace menu lists them all.
/// </summary>
public static class MeltRecipes
{
    public struct Recipe
    {
        public ItemType input; public int inputAmount;
        public ItemType output; public int outputAmount;
    }

    public static readonly List<Recipe> All = new List<Recipe>
    {
        new Recipe { input = ItemType.Aluminum, inputAmount = 2, output = ItemType.MetalSheet, outputAmount = 1 }, // scrap -> sheet (really steel)
        new Recipe { input = ItemType.Copper,   inputAmount = 1, output = ItemType.Wire,       outputAmount = 2 },
    };

    public static bool CanMeltAnything()
    {
        var inv = Inventory.Instance;
        if (inv == null) return false;
        foreach (var r in All) if (inv.Get(r.input) >= r.inputAmount) return true;
        return false;
    }

    /// <summary>Melts up to maxBatches of a recipe. Returns how many batches were melted.</summary>
    public static int Melt(Recipe r, int maxBatches)
    {
        var inv = Inventory.Instance;
        if (inv == null) return 0;
        int batches = Mathf.Min(maxBatches, inv.Get(r.input) / r.inputAmount);
        if (batches <= 0) return 0;
        inv.TryConsume(r.input, batches * r.inputAmount);
        inv.Add(r.output, batches * r.outputAmount);
        return batches;
    }
}
