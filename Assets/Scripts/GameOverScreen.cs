using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Death screen. ResourceManager calls GameOverScreen.Show() when oxygen runs out:
/// the screen fades to black, then shows the cause, DORK's line, your run's stats,
/// and Restart / Quit buttons. Built in code and created automatically on Play.
/// Text: "game_over" (DORK) and "game_over_epitaph" in localizedText_en.json.
/// </summary>
public class GameOverScreen : MonoBehaviour
{
    public static GameOverScreen Instance { get; private set; }

    [Tooltip("Seconds to fade to black before the panel appears.")]
    public float fadeSeconds = 2.5f;

    static readonly Color Cyan = new Color(0.25f, 0.85f, 1f);
    static readonly Color Red = new Color(1f, 0.35f, 0.3f);

    CanvasGroup group;
    Image blackout;
    GameObject panel;
    TextMeshProUGUI dorkLine, epitaph, stats;
    bool shown;
    float shownAt;

    int itemsCollected;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Instance = null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap() => EnsureExists();

    static void EnsureExists()
    {
        if (Instance != null) return;
        new GameObject("[GameOverScreen]").AddComponent<GameOverScreen>();
    }

    /// <summary>Call once when the player dies.</summary>
    public static void Show()
    {
        EnsureExists();
        Instance.ShowInternal();
    }

    void Awake()
    {
        Instance = this;
        Build();
        group.alpha = 0f;
        group.gameObject.SetActive(false);
    }

    Inventory watched;

    void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;

    void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        if (watched != null) watched.OnCountChanged -= CountPickups;
    }

    void OnSceneLoaded(Scene s, LoadSceneMode m) => watched = null; // a restart brings a new Inventory

    void LateUpdate()
    {
        // Follow whichever Inventory is current (there's a new one after Restart).
        if (watched == null && Inventory.Instance != null)
        {
            watched = Inventory.Instance;
            watched.OnCountChanged += CountPickups;
        }
    }

    void CountPickups(ItemType type, int oldCount, int newCount)
    {
        if (!shown && newCount > oldCount) itemsCollected += newCount - oldCount;
    }

    void ShowInternal()
    {
        if (shown) return;
        shown = true;
        shownAt = Time.unscaledTime;
        Time.timeScale = 0f;

        // Stop looking around / acting while dead.
        var pc = FindFirstObjectByType<PlayerController>();
        if (pc != null) pc.enabled = false;
        if (PlatformBuilder.Instance != null) PlatformBuilder.Instance.enabled = false;

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        EnsureEventSystem();

        dorkLine.text = "> DORK: " + Text("game_over", "Well, that was predictable. You're dead. Try again?");
        epitaph.text = Text("game_over_epitaph", "");
        stats.text = BuildStats();

        group.gameObject.SetActive(true);
        panel.SetActive(false);
    }

    void Update()
    {
        if (!shown) return;
        float t = (Time.unscaledTime - shownAt) / Mathf.Max(0.01f, fadeSeconds);
        group.alpha = 1f;
        blackout.color = new Color(0, 0, 0, Mathf.Clamp01(t) * 0.92f);
        if (t >= 1f && !panel.activeSelf) panel.SetActive(true);
    }

    string BuildStats()
    {
        float survived = Time.timeSinceLevelLoad;
        int min = (int)(survived / 60f), sec = (int)(survived % 60f);
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"Survived    {min}:{sec:00}");
        var ws = WorldScroller.Instance;
        if (ws != null)
        {
            sb.AppendLine($"Drifted     {ws.distanceTravelled / 1000.0:0.0} km");
            sb.AppendLine($"Hub ETA     {ws.yearsRemaining:N0} years");
        }
        sb.AppendLine($"Collected   {itemsCollected} items");
        if (Sporkconium.JettisonedCount > 0)
            sb.AppendLine($"Jettisoned  {Sporkconium.JettisonedCount} {ItemNames.Display(ItemType.Gold).ToLower()}");
        return sb.ToString();
    }

    static string Text(string key, string fallback)
    {
        if (LocalizationManager.Instance == null) return fallback;
        string s = LocalizationManager.Instance.GetText(key);
        return string.IsNullOrEmpty(s) || s == key ? fallback : s;
    }

    // ------------------------------------------------------------------ buttons

    void Restart()
    {
        Time.timeScale = 1f;
        // Inventory survives scene loads on purpose; a fresh run starts empty.
        if (Inventory.Instance != null) Destroy(Inventory.Instance.gameObject);
        watched = null;
        shown = false;
        itemsCollected = 0;
        group.alpha = 0f;
        group.gameObject.SetActive(false);
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ------------------------------------------------------------------ building

    void Build()
    {
        DontDestroyOnLoad(gameObject);

        var canvasGO = new GameObject("GameOverCanvas");
        canvasGO.transform.SetParent(transform, false);
        var canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100; // above HUD, inventory and dialogue
        var scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        canvasGO.AddComponent<GraphicRaycaster>();
        group = canvasGO.AddComponent<CanvasGroup>();

        blackout = NewImage("Blackout", canvasGO.transform, new Color(0, 0, 0, 0));
        Stretch(blackout.rectTransform);

        panel = new GameObject("Panel", typeof(RectTransform));
        panel.transform.SetParent(canvasGO.transform, false);
        var prt = (RectTransform)panel.transform;
        prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0.5f, 0.5f);
        prt.sizeDelta = new Vector2(900, 640);
        var v = panel.AddComponent<VerticalLayoutGroup>();
        v.childAlignment = TextAnchor.UpperCenter;
        v.spacing = 18;
        v.childControlWidth = true; v.childControlHeight = true;
        v.childForceExpandWidth = true; v.childForceExpandHeight = false;

        var title = NewText("Title", panel.transform, "OXYGEN DEPLETED", 72, Red, TextAlignmentOptions.Center);
        title.fontStyle = FontStyles.Bold;
        title.characterSpacing = 10;

        dorkLine = NewText("Dork", panel.transform, "", 30, new Color(0.2f, 1f, 0.3f), TextAlignmentOptions.Center);
        epitaph = NewText("Epitaph", panel.transform, "", 24, new Color(0.75f, 0.8f, 0.85f), TextAlignmentOptions.Center);
        epitaph.fontStyle = FontStyles.Italic;

        stats = NewText("Stats", panel.transform, "", 28, Cyan, TextAlignmentOptions.Center);

        var row = new GameObject("Buttons", typeof(RectTransform));
        row.transform.SetParent(panel.transform, false);
        var h = row.AddComponent<HorizontalLayoutGroup>();
        h.childAlignment = TextAnchor.MiddleCenter;
        h.spacing = 40;
        h.childControlWidth = false; h.childControlHeight = false;
        row.AddComponent<LayoutElement>().minHeight = 80;

        NewButton(row.transform, "RESTART", Restart);
        NewButton(row.transform, "QUIT", Quit);
    }

    void NewButton(Transform parent, string label, UnityEngine.Events.UnityAction onClick)
    {
        var img = NewImage(label, parent, new Color(0.06f, 0.08f, 0.11f, 0.95f));
        img.rectTransform.sizeDelta = new Vector2(240, 70);
        var outline = img.gameObject.AddComponent<Outline>();
        outline.effectColor = Cyan;
        outline.effectDistance = new Vector2(2, -2);
        var btn = img.gameObject.AddComponent<Button>();
        var colors = btn.colors;
        colors.highlightedColor = new Color(0.6f, 0.9f, 1f);
        btn.colors = colors;
        btn.onClick.AddListener(onClick);
        var t = NewText("Label", img.transform, label, 32, Cyan, TextAlignmentOptions.Center);
        t.fontStyle = FontStyles.Bold;
        Stretch(t.rectTransform);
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

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
    }

    static void EnsureEventSystem()
    {
        if (FindFirstObjectByType<EventSystem>() != null) return;
        new GameObject("EventSystem", typeof(EventSystem),
                       typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
    }
}
