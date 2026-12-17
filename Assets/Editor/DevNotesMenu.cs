using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>
/// Spaced Out > Dev Notes menu: start or stop the F1 note watcher
/// (Tools/watch-devnotes.ps1), and open the notes folder.
/// The watcher runs in its own window, so you can see what Claude is doing.
/// </summary>
public static class DevNotesMenu
{
    const string Root = "Spaced Out/Dev Notes/";
    const string PidKey = "SpacedOut.DevNotesWatcherPid";
    const string AutoStartKey = "SpacedOut.DevNotesWatcherAutoStart";

    static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
    static string Script => Path.Combine(ProjectRoot, "Tools", "watch-devnotes.ps1");
    static string NotesDir => Path.Combine(ProjectRoot, ".devnotes");

    [MenuItem(Root + "Start Watcher", priority = 0)]
    static void Start()
    {
        if (IsRunning()) { Debug.Log("[DevNotes] Watcher is already running."); return; }
        if (!File.Exists(Script)) { Debug.LogError("[DevNotes] Missing " + Script); return; }

        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -NoExit -File \"{Script}\"",
            WorkingDirectory = ProjectRoot,
            UseShellExecute = true, // its own visible window
        };
        var p = Process.Start(psi);
        if (p == null) { Debug.LogError("[DevNotes] Couldn't start PowerShell."); return; }
        EditorPrefs.SetInt(PidKey, p.Id);
        Debug.Log("[DevNotes] Watcher started. F1 notes will be picked up automatically.");
    }

    [MenuItem(Root + "Start Watcher", true)]
    static bool CanStart() => !IsRunning();

    [MenuItem(Root + "Stop Watcher", priority = 1)]
    static void Stop()
    {
        int pid = EditorPrefs.GetInt(PidKey, 0);
        EditorPrefs.DeleteKey(PidKey);
        if (pid == 0) return;
        try
        {
            // /T also stops a Claude Code run the watcher started.
            Process.Start(new ProcessStartInfo("taskkill", $"/PID {pid} /T /F")
            { CreateNoWindow = true, UseShellExecute = false })?.WaitForExit(5000);
            Debug.Log("[DevNotes] Watcher stopped.");
        }
        catch (System.Exception e) { Debug.LogWarning("[DevNotes] " + e.Message); }
    }

    [MenuItem(Root + "Stop Watcher", true)]
    static bool CanStop() => IsRunning();

    [MenuItem(Root + "Start Watcher With Editor", priority = 20)]
    static void ToggleAutoStart()
    {
        bool on = !EditorPrefs.GetBool(AutoStartKey, false);
        EditorPrefs.SetBool(AutoStartKey, on);
        if (on && !IsRunning()) Start();
    }

    [MenuItem(Root + "Start Watcher With Editor", true)]
    static bool AutoStartCheck()
    {
        Menu.SetChecked(Root + "Start Watcher With Editor", EditorPrefs.GetBool(AutoStartKey, false));
        return true;
    }

    [MenuItem(Root + "Open Notes Folder", priority = 40)]
    static void OpenFolder()
    {
        Directory.CreateDirectory(NotesDir);
        EditorUtility.RevealInFinder(NotesDir);
    }

    [InitializeOnLoadMethod]
    static void AutoStartOnLoad()
    {
        // Runs after every script reload too, so only start if it isn't already running.
        if (SessionState.GetBool("SpacedOut.DevNotesAutoStarted", false)) return;
        SessionState.SetBool("SpacedOut.DevNotesAutoStarted", true);
        if (EditorPrefs.GetBool(AutoStartKey, false) && !IsRunning())
            EditorApplication.delayCall += Start;
    }

    static bool IsRunning()
    {
        int pid = EditorPrefs.GetInt(PidKey, 0);
        if (pid == 0) return false;
        try
        {
            var p = Process.GetProcessById(pid);
            if (!p.HasExited && p.ProcessName.ToLowerInvariant().Contains("powershell")) return true;
        }
        catch { }
        EditorPrefs.DeleteKey(PidKey);
        return false;
    }
}
