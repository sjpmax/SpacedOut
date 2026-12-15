using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class HUDManager : MonoBehaviour
{
    public static HUDManager Instance { get; private set; }

    [Tooltip("Sort order for the HUD overlay canvas. HUD sits below inventory panel.")]
    public int canvasSortOrder = 0;

    private Canvas canvas;
    private Slider oxygenSlider;
    private TextMeshProUGUI oxygenText;
    private TextMeshProUGUI yearsText;
    private GameObject oxygenRow;
    private GameObject yearsRow;

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        BuildCanvas();
    }

    void Start()
    {
        if (ResourceManager.Instance != null)
        {
            ResourceManager.Instance.OnOxygenChanged += HandleOxygen;
            HandleOxygen(ResourceManager.Instance.currentOxygen, ResourceManager.Instance.maxOxygen);
        }
        if (WorldScroller.Instance != null)
        {
            WorldScroller.Instance.OnYearsChanged += HandleYears;
            HandleYears();
        }
    }

    void OnDestroy()
    {
        if (ResourceManager.Instance != null) ResourceManager.Instance.OnOxygenChanged -= HandleOxygen;
        if (WorldScroller.Instance != null) WorldScroller.Instance.OnYearsChanged -= HandleYears;
    }

    void Update()
    {
        bool inPod = SleepPod.Instance != null && SleepPod.Instance.IsPlayerInside;
        if (oxygenRow != null && oxygenRow.activeSelf == inPod) oxygenRow.SetActive(!inPod);
    }

    void BuildCanvas()
    {
        var canvasGO = new GameObject("HUDCanvas");
        canvasGO.transform.SetParent(transform, false);
        canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = canvasSortOrder;
        canvasGO.AddComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        var scaler = canvasGO.GetComponent<CanvasScaler>();
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        canvasGO.AddComponent<GraphicRaycaster>();

        var stack = new GameObject("Stack", typeof(RectTransform));
        stack.transform.SetParent(canvasGO.transform, false);
        var stackRT = stack.GetComponent<RectTransform>();
        stackRT.anchorMin = new Vector2(0, 1);
        stackRT.anchorMax = new Vector2(0, 1);
        stackRT.pivot = new Vector2(0, 1);
        stackRT.anchoredPosition = new Vector2(24, -24);
        stackRT.sizeDelta = new Vector2(420, 200);

        var vlg = stack.AddComponent<VerticalLayoutGroup>();
        vlg.childAlignment = TextAnchor.UpperLeft;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;
        vlg.spacing = 10;

        oxygenRow = BuildOxygenRow(stack.transform);
        yearsRow = BuildYearsRow(stack.transform);
    }

    GameObject BuildOxygenRow(Transform parent)
    {
        var row = new GameObject("OxygenRow", typeof(RectTransform));
        row.transform.SetParent(parent, false);
        var rt = row.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(0, 40);

        var bg = new GameObject("BarBG", typeof(RectTransform), typeof(Image));
        bg.transform.SetParent(row.transform, false);
        var bgImg = bg.GetComponent<Image>();
        bgImg.color = new Color(0, 0, 0, 0.6f);
        var bgRT = bg.GetComponent<RectTransform>();
        bgRT.anchorMin = new Vector2(0, 0);
        bgRT.anchorMax = new Vector2(1, 1);
        bgRT.offsetMin = Vector2.zero;
        bgRT.offsetMax = Vector2.zero;

        var fill = new GameObject("Fill", typeof(RectTransform), typeof(Image));
        fill.transform.SetParent(row.transform, false);
        var fillImg = fill.GetComponent<Image>();
        fillImg.color = new Color(0.3f, 1f, 0.4f, 0.85f);
        var fillRT = fill.GetComponent<RectTransform>();
        fillRT.anchorMin = new Vector2(0, 0);
        fillRT.anchorMax = new Vector2(1, 1);
        fillRT.offsetMin = new Vector2(2, 2);
        fillRT.offsetMax = new Vector2(-2, -2);

        var slider = row.AddComponent<Slider>();
        slider.transition = Selectable.Transition.None;
        slider.fillRect = fillRT;
        slider.minValue = 0;
        slider.maxValue = 1;
        slider.value = 1;
        slider.interactable = false;
        oxygenSlider = slider;

        var textGO = new GameObject("OxygenText", typeof(RectTransform));
        textGO.transform.SetParent(row.transform, false);
        var tmp = textGO.AddComponent<TextMeshProUGUI>();
        tmp.text = "120s";
        tmp.fontSize = 22;
        tmp.color = Color.white;
        tmp.alignment = TextAlignmentOptions.MidlineRight;
        tmp.raycastTarget = false;
        var textRT = textGO.GetComponent<RectTransform>();
        textRT.anchorMin = new Vector2(0, 0);
        textRT.anchorMax = new Vector2(1, 1);
        textRT.offsetMin = new Vector2(8, 0);
        textRT.offsetMax = new Vector2(-8, 0);
        oxygenText = tmp;

        return row;
    }

    GameObject BuildYearsRow(Transform parent)
    {
        var row = new GameObject("YearsRow", typeof(RectTransform));
        row.transform.SetParent(parent, false);
        var rt = row.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(0, 34);

        var textGO = new GameObject("YearsText", typeof(RectTransform));
        textGO.transform.SetParent(row.transform, false);
        var tmp = textGO.AddComponent<TextMeshProUGUI>();
        tmp.text = "47,000 years to Federation Hub";
        tmp.fontSize = 22;
        tmp.color = Color.white;
        tmp.alignment = TextAlignmentOptions.MidlineLeft;
        tmp.raycastTarget = false;
        tmp.outlineWidth = 0.2f;
        tmp.outlineColor = Color.black;
        var textRT = textGO.GetComponent<RectTransform>();
        textRT.anchorMin = new Vector2(0, 0);
        textRT.anchorMax = new Vector2(1, 1);
        textRT.offsetMin = Vector2.zero;
        textRT.offsetMax = Vector2.zero;
        yearsText = tmp;

        return row;
    }

    void HandleOxygen(float current, float max)
    {
        if (oxygenSlider != null) oxygenSlider.value = max > 0 ? current / max : 0;
        if (oxygenText != null) oxygenText.text = $"{Mathf.Max(0, current):F0}s";
    }

    void HandleYears()
    {
        if (yearsText == null || WorldScroller.Instance == null) return;
        long years = (long)System.Math.Floor(WorldScroller.Instance.yearsRemaining);
        yearsText.text = $"{years:N0} years to Federation Hub";
    }
}
