using System;
using UnityEngine;

public class WorldScroller : MonoBehaviour
{
    static WorldScroller _instance;
    public static WorldScroller Instance
    {
        get
        {
            if (_instance == null)
            {
                var go = new GameObject("WorldScroller (auto)");
                _instance = go.AddComponent<WorldScroller>();
            }
            return _instance;
        }
    }

    [Header("Visual drift (debris + starfield)")]
    [Tooltip("How fast debris and stars stream past, in metres per second. Slow enough to walk over and grab things.")]
    public float travelSpeed = 6f;
    public double distanceTravelled;

    [Header("Years-to-Federation-Hub countdown")]
    public double yearsRemaining = 47000;
    [Tooltip("Residual thrust from DORK's improvised keg burst. Small but nonzero.")]
    public double baselineYearsPerSecond = 0.05;
    [Tooltip("Cumulative contribution from unlocked propulsion upgrades. Modified via AddYearsPerSecond.")]
    public double upgradeYearsPerSecond = 0;

    public double CurrentYearsPerSecond => baselineYearsPerSecond + upgradeYearsPerSecond;

    public event Action OnYearsChanged;

    void Awake()
    {
        if (_instance != null && _instance != this) { Destroy(gameObject); return; }
        _instance = this;
    }

    void FixedUpdate()
    {
        distanceTravelled += travelSpeed * Time.fixedDeltaTime;

        if (yearsRemaining > 0)
        {
            double prev = yearsRemaining;
            yearsRemaining = Math.Max(0, yearsRemaining - CurrentYearsPerSecond * Time.fixedDeltaTime);
            if (yearsRemaining != prev) OnYearsChanged?.Invoke();
        }
    }

    public void ReduceYears(double amount)
    {
        if (amount <= 0) return;
        yearsRemaining = Math.Max(0, yearsRemaining - amount);
        OnYearsChanged?.Invoke();
    }

    public void AddYearsPerSecond(double delta)
    {
        upgradeYearsPerSecond += delta;
    }
}
