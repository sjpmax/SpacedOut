using UnityEngine;

// Attach to the DORK Icon GameObject (or any UI element that should only
// show while DialogueManager is displaying a message). Uses CanvasGroup for
// a soft fade if one is present, otherwise toggles gameObject active state.
public class DialogueIcon : MonoBehaviour
{
    [Tooltip("Seconds of fade in/out. Set to 0 for instant toggle.")]
    public float fadeSeconds = 0.15f;

    private CanvasGroup canvasGroup;
    private float targetAlpha = 0f;

    void Awake()
    {
        canvasGroup = GetComponent<CanvasGroup>();
        if (canvasGroup == null) canvasGroup = gameObject.AddComponent<CanvasGroup>();
        canvasGroup.alpha = 0f;
    }

    void Update()
    {
        bool showing = DialogueManager.Instance != null && DialogueManager.Instance.IsShowingMessage;
        targetAlpha = showing ? 1f : 0f;

        if (fadeSeconds <= 0f)
        {
            canvasGroup.alpha = targetAlpha;
            return;
        }

        float step = Time.deltaTime / fadeSeconds;
        canvasGroup.alpha = Mathf.MoveTowards(canvasGroup.alpha, targetAlpha, step);
    }
}
