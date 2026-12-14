using UnityEngine;
using UnityEngine.InputSystem;
using TMPro;
using System.Collections;
using System.Collections.Generic;

public class DialogueManager : MonoBehaviour
{
    public static DialogueManager Instance;

    [Header("UI References")]
    public TextMeshProUGUI dialogueText;

    [Header("Terminal Style Settings")]
    public Color normalColor = new Color(0f, 1f, 0f); // Green
    public Color warningColor = new Color(1f, 0f, 0f); // Red
    public Color systemColor = new Color(0f, 0.8f, 1f); // Cyan
    [Range(0f, 1f)]
    public float outlineWidth = 0.2f;
    public Color outlineColor = Color.black;

    [Header("Layout")]
    [Tooltip("At start, place the text box just to the right of the DORK icon so the words never sit under it.")]
    public bool layoutBesideIcon = true;
    [Tooltip("Gap in canvas pixels between the DORK icon and the text.")]
    public float iconGap = 24f;
    [Tooltip("Width of the text box in canvas pixels. Long lines wrap.")]
    public float textBoxWidth = 1100f;
    public float textBoxHeight = 320f;
    public float layoutFontSize = 32f;

    [Header("Typewriter Settings")]
    public float defaultTypeSpeed = 0.03f;
    public bool skipOnClick = true;

    private InputSystem_Actions inputActions;
    private string currentFullText;
    private Coroutine currentTypewriter;
    private bool isTyping = false;
    private float messageTimer = 0f;
    private bool waitingForContinue = false;
    private bool currentWaitForContinue = false;
    private float currentDuration = 0f;

    // True while any message is either typing or waiting on screen. Callers
    // (e.g. TutorialManager) can WaitUntil(!IsShowingMessage) to sequence
    // dialogue at reader pace.
    public bool IsShowingMessage => isTyping || waitingForContinue || messageTimer > 0f;

    void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else
        {
            Destroy(gameObject);
        }

        inputActions = new InputSystem_Actions();

        // Set up text outline
        if (dialogueText != null)
        {
            dialogueText.outlineWidth = outlineWidth;
            dialogueText.outlineColor = outlineColor;
            dialogueText.fontStyle = FontStyles.Normal; // No bold, italic, etc.
        }
    }

    void OnEnable()
    {
        if (inputActions != null)
        {
            inputActions.Enable();
            // Try to hook up skip dialogue if action exists
            try
            {
                inputActions.Player.SkipDialogue.performed += OnSkipDialogue;
            }
            catch
            {
                Debug.LogWarning("SkipDialogue action not found in InputSystem_Actions.");
            }
        }
    }

    void OnDisable()
    {
        if (inputActions != null)
        {
            try
            {
                inputActions.Player.SkipDialogue.performed -= OnSkipDialogue;
            }
            catch { }
            inputActions.Disable();
        }
    }

    void Start()
    {
        if (dialogueText != null)
            dialogueText.text = "";
        if (layoutBesideIcon)
            LayoutBesideIcon();
    }

    // Puts the top-left corner of the text box just right of the DORK icon,
    // lined up with the icon's top edge. Works in the icon's parent space, so
    // it holds at any screen size the Canvas Scaler produces.
    void LayoutBesideIcon()
    {
        if (dialogueText == null) return;
        var icon = FindFirstObjectByType<DialogueIcon>(FindObjectsInactive.Include);
        if (icon == null) return;

        var iconRect = icon.transform as RectTransform;
        var textRect = dialogueText.rectTransform;
        if (iconRect == null) return;
        if (textRect.parent != iconRect.parent) textRect.SetParent(iconRect.parent, false);

        Vector3[] corners = new Vector3[4]; // bottom-left, top-left, top-right, bottom-right
        iconRect.GetWorldCorners(corners);
        var parent = (RectTransform)iconRect.parent;
        Vector3 topRight = parent.InverseTransformPoint(corners[2]);

        textRect.localScale = Vector3.one;
        textRect.anchorMin = textRect.anchorMax = new Vector2(0.5f, 0.5f);
        textRect.pivot = new Vector2(0f, 1f);
        textRect.anchoredPosition = new Vector2(topRight.x + iconGap, topRight.y);
        textRect.sizeDelta = new Vector2(textBoxWidth, textBoxHeight);

        dialogueText.margin = Vector4.zero;
        dialogueText.enableAutoSizing = false;
        dialogueText.fontSize = layoutFontSize;
        dialogueText.textWrappingMode = TextWrappingModes.Normal;
        dialogueText.horizontalAlignment = HorizontalAlignmentOptions.Left;
        dialogueText.verticalAlignment = VerticalAlignmentOptions.Top;
    }

    void Update()
    {
        if (messageTimer > 0)
        {
            messageTimer -= Time.deltaTime;
            if (messageTimer <= 0)
            {
                // Timer expiration clears both chatter and story dialogue.
                // Story lines that are waiting for a press auto-advance on
                // timeout so an idle / away-from-keys player still progresses.
                waitingForContinue = false;
                ClearMessage();
            }
        }

        // Fallback: Right-click to skip typing
        if (isTyping && skipOnClick && Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame)
        {
            SkipTypewriter();
        }
    }

    private void OnSkipDialogue(InputAction.CallbackContext context)
    {
        // Two modes:
        //  - Story dialogue (waitForContinue): C skips typing, then C dismisses.
        //  - Gameplay chatter (auto-timer): C skips typing only. Never dismisses
        //    early — chatter clears on its own timer so a press mid-play can't
        //    accidentally clip DORK before the player registers the message.
        if (isTyping && skipOnClick)
        {
            SkipTypewriter();
        }
        else if (waitingForContinue)
        {
            waitingForContinue = false;
            ClearMessage();
        }
    }

    // Show DORK message using localization key
    public void ShowDorkMessage(string messageKey, float duration = 3f, bool waitForContinue = false)
    {
        string localizedText = LocalizationManager.Instance.GetText(messageKey);
        ShowMessage($"> DORK: {localizedText}", duration, MessageType.Normal, waitForContinue);
    }

    // Show message with type (Normal, Warning, System)
    public void ShowMessage(string message, float duration = 3f, MessageType type = MessageType.Normal, bool waitForContinue = false)
    {
        if (currentTypewriter != null)
        {
            StopCoroutine(currentTypewriter);
        }

        // Apply color based on type
        Color textColor = type switch
        {
            MessageType.Warning => warningColor,
            MessageType.System => systemColor,
            _ => normalColor
        };

        // Set the vertex color directly
        dialogueText.color = textColor;

        currentFullText = message;
        messageTimer = 0f; // Don't start timer yet
        waitingForContinue = false;

        currentTypewriter = StartCoroutine(TypewriterEffect(message, defaultTypeSpeed, duration, waitForContinue));
    }

    IEnumerator TypewriterEffect(string text, float speed, float displayDuration, bool waitForContinue)
    {
        currentDuration = displayDuration;
        currentWaitForContinue = waitForContinue;
        isTyping = true;
        dialogueText.text = text;

        // CRITICAL: Force TextMeshPro to update
        dialogueText.ForceMeshUpdate();

        dialogueText.maxVisibleCharacters = 0;

        int totalChars = dialogueText.textInfo.characterCount;

        for (int i = 0; i <= totalChars; i++)
        {
            dialogueText.maxVisibleCharacters = i;
            yield return new WaitForSeconds(speed);
        }

        FinishTyping();
    }

    void SkipTypewriter()
    {
        // Fast-forward: kill the coroutine so it can't re-hide characters,
        // then commit the post-typing state (timer or waiting-for-continue).
        if (currentTypewriter != null)
        {
            StopCoroutine(currentTypewriter);
            currentTypewriter = null;
        }
        dialogueText.maxVisibleCharacters = 99999;
        FinishTyping();
    }

    void FinishTyping()
    {
        isTyping = false;
        // Story dialogue: show the hint and start a fallback timer. Press-C
        // dismisses early; if the player never presses, the timer clears it.
        // Chatter: just start the timer.
        messageTimer = currentDuration;
        if (currentWaitForContinue)
        {
            waitingForContinue = true;
            dialogueText.text += "\n<size=60%>[press C to continue]</size>";
            // The typewriter left maxVisibleCharacters at the pre-hint count,
            // so the appended hint would render invisibly. Uncap it now.
            dialogueText.maxVisibleCharacters = int.MaxValue;
        }
    }

    void ClearMessage()
    {
        if (dialogueText != null)
            dialogueText.text = "";
    }

    public enum MessageType
    {
        Normal,   // Green/Amber
        Warning,  // Red
        System    // Cyan
    }
}