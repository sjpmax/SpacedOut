using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;


public class ResourceManager : MonoBehaviour
{
    public static ResourceManager Instance;

    [Header("Survival")]
    public float maxOxygen = 120f;
    public float currentOxygen;
    public float oxygenDrainRate = 1f;

    [Header("UI References (legacy — HUDManager subscribes to OnOxygenChanged directly)")]
    public Slider oxygenBar;
    public TextMeshProUGUI oxygenText;

    public event Action<float, float> OnOxygenChanged;

    void Awake()
    {
        Instance = this;
    }

    void Start()
    {
        currentOxygen = maxOxygen;
        OnOxygenChanged?.Invoke(currentOxygen, maxOxygen);
    }

    void Update()
    {
        // Oxygen only drains when the player is out of the sleep pod. SleepPod
        // is the authoritative "player is active" state; TutorialManager's
        // awakening flag is a subset of "in pod" and no longer gates drain.
        bool inPod = SleepPod.Instance != null && SleepPod.Instance.IsPlayerInside;
        if (!inPod)
        {
            float prev = currentOxygen;
            currentOxygen -= oxygenDrainRate * Time.deltaTime;
            if (currentOxygen != prev) OnOxygenChanged?.Invoke(currentOxygen, maxOxygen);
        }

        if (TutorialManager.Instance != null)
            TutorialManager.Instance.OnLowOxygen(currentOxygen);

        UpdateUI();

        if (currentOxygen <= 0)
            GameOver();
    }

    public void AddOxygen(float amount)
    {
        float prev = currentOxygen;
        currentOxygen += amount;
        currentOxygen = Mathf.Min(currentOxygen, maxOxygen);
        if (currentOxygen != prev) OnOxygenChanged?.Invoke(currentOxygen, maxOxygen);
    }

    void UpdateUI()
    {
        if (oxygenBar != null)
            oxygenBar.value = currentOxygen / maxOxygen;

        if (oxygenText != null)
        {
            string newText = $"{currentOxygen:F0}s";
            oxygenText.text = newText;
        }
    }

    void GameOver()
    {
        DialogueManager.Instance.ShowDorkMessage("game_over");
        Time.timeScale = 0;
    }
}
