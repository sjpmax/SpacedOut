#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Auto-saves the open scene(s) on two triggers:
//   1. Just before entering play mode (biggest cause of "lost my scene changes")
//   2. On a repeating timer while in edit mode (default: every 5 minutes)
//
// Toggle on/off and change interval via the Tools > Auto Save menu.
// Never saves while play mode is running (avoids persisting play-mode mutations).
[InitializeOnLoad]
public static class AutoSave
{
    const string ENABLED_KEY = "SpacedOut.AutoSave.Enabled";
    const string INTERVAL_KEY = "SpacedOut.AutoSave.IntervalMinutes";
    const string LAST_SAVE_KEY = "SpacedOut.AutoSave.LastSaveTime";

    static double lastSaveTime;

    static AutoSave()
    {
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
        EditorApplication.update += TimerTick;
        lastSaveTime = EditorApplication.timeSinceStartup;
    }

    static bool Enabled
    {
        get => EditorPrefs.GetBool(ENABLED_KEY, true);
        set => EditorPrefs.SetBool(ENABLED_KEY, value);
    }

    static float IntervalMinutes
    {
        get => EditorPrefs.GetFloat(INTERVAL_KEY, 5f);
        set => EditorPrefs.SetFloat(INTERVAL_KEY, Mathf.Max(0.5f, value));
    }

    static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (!Enabled) return;
        if (state == PlayModeStateChange.ExitingEditMode)
        {
            SaveNow("entering play mode");
        }
    }

    static void TimerTick()
    {
        if (!Enabled) return;
        if (EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;

        double intervalSeconds = IntervalMinutes * 60.0;
        if (EditorApplication.timeSinceStartup - lastSaveTime >= intervalSeconds)
        {
            SaveNow($"timer ({IntervalMinutes:F1}m)");
        }
    }

    static void SaveNow(string reason)
    {
        try
        {
            bool anyDirty = false;
            for (int i = 0; i < EditorSceneManager.sceneCount; i++)
            {
                if (EditorSceneManager.GetSceneAt(i).isDirty) { anyDirty = true; break; }
            }

            if (anyDirty)
            {
                EditorSceneManager.SaveOpenScenes();
                AssetDatabase.SaveAssets();
                Debug.Log($"[AutoSave] Saved ({reason}) at {DateTime.Now:HH:mm:ss}");
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[AutoSave] Save failed: {e.Message}");
        }
        finally
        {
            lastSaveTime = EditorApplication.timeSinceStartup;
        }
    }

    // -------- Menu --------

    [MenuItem("Tools/Auto Save/Enabled", priority = 100)]
    static void ToggleEnabled() { Enabled = !Enabled; Debug.Log($"[AutoSave] {(Enabled ? "enabled" : "disabled")}"); }

    [MenuItem("Tools/Auto Save/Enabled", true)]
    static bool ToggleEnabledValidate() { Menu.SetChecked("Tools/Auto Save/Enabled", Enabled); return true; }

    [MenuItem("Tools/Auto Save/Interval/1 minute", priority = 200)]  static void Interval1() { IntervalMinutes = 1f; Debug.Log("[AutoSave] interval: 1 min"); }
    [MenuItem("Tools/Auto Save/Interval/3 minutes", priority = 201)] static void Interval3() { IntervalMinutes = 3f; Debug.Log("[AutoSave] interval: 3 min"); }
    [MenuItem("Tools/Auto Save/Interval/5 minutes", priority = 202)] static void Interval5() { IntervalMinutes = 5f; Debug.Log("[AutoSave] interval: 5 min"); }
    [MenuItem("Tools/Auto Save/Interval/10 minutes", priority = 203)] static void Interval10() { IntervalMinutes = 10f; Debug.Log("[AutoSave] interval: 10 min"); }

    [MenuItem("Tools/Auto Save/Save Now", priority = 300)]
    static void SaveNowMenu() { SaveNow("manual"); }
}
#endif
