#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// In-game developer notes. Press F1 while playing: the current frame is captured,
/// a small note window opens, and on Send the screenshot (PNG) plus a game snapshot
/// (JSON) are written to the project's .devnotes/ folder for Claude Code to pick up.
/// A panel in the top-right corner shows each note's status and Claude's reply,
/// read live from the note files (F2 pins it open).
///
/// Editor and development builds only. Creates itself on play, so no scene setup is needed.
/// </summary>
public class DevNotes : MonoBehaviour
{
    // Components whose public / [SerializeField] values go into the snapshot.
    // Matched by class name, so it's fine if some of these don't exist yet.
    static readonly string[] SnapshotTypes =
    {
        "PlayerController", "ResourceManager", "PlatformMover", "PlatformBuilder",
        "Inventory", "TutorialManager", "DialogueManager", "DorkPersonalitySystem",
        "DebrisSpawner", "DebrisCollector", "SleepPod", "EngineDrone",
        "HUDManager", "InventoryPanel", "WorldScroller", "DorkBelly", "DorkIdle",
    };

    const int MaxLogLines = 50;
    const int MaxDepthItems = 40; // cap for arrays/lists in the snapshot

    static DevNotes instance;

    readonly Queue<string> recentLogs = new Queue<string>();
    readonly List<string> recentErrors = new List<string>();

    bool isOpen;
    bool focusPending;
    string note = "";
    string status = "";
    float statusUntil;
    Texture2D shot;
    string snapshotJson;

    float savedTimeScale;
    CursorLockMode savedLockState;
    bool savedCursorVisible;
    Rect windowRect;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (instance != null) return;
        var go = new GameObject("[DevNotes]");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<DevNotes>();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => instance = null;

    void OnEnable() => Application.logMessageReceived += OnLog;

    void OnDisable()
    {
        Application.logMessageReceived -= OnLog;
        if (isOpen) Close();
    }

    void OnLog(string message, string stackTrace, LogType type)
    {
        string line = $"[{Time.realtimeSinceStartup:F1}s {type}] {message}";
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
        {
            string firstFrame = stackTrace?.Split('\n')[0];
            if (!string.IsNullOrEmpty(firstFrame)) line += "  @ " + firstFrame.Trim();
            recentErrors.Add(line);
            if (recentErrors.Count > 20) recentErrors.RemoveAt(0);
        }
        recentLogs.Enqueue(line);
        while (recentLogs.Count > MaxLogLines) recentLogs.Dequeue();
    }

    void Update()
    {
        PollNotes();
        if (isOpen) return; // Esc / Enter are handled in OnGUI while open
        var kb = Keyboard.current;
        if (kb == null) return;
        if (kb.f1Key.wasPressedThisFrame) StartCoroutine(CaptureThenOpen());
        if (kb.f2Key.wasPressedThisFrame) panelPinned = !panelPinned;
    }

    // ---------- live status / reply panel ----------

    [Serializable]
    class NoteFile { public string status; public string note; public string summary; public string reply; }

    class NoteView
    {
        public string file, stamp, status, note, reply;
        public DateTime lastWrite;
        public float changedAt, createdAt;
    }

    [Serializable]
    class WatcherState { public string state; public string activity; public long updated; }

    string watcherState = "off";   // off | idle | busy
    string watcherActivity = "";

    const int PanelNotes = 5;
    const float PollSeconds = 1.5f;
    const float ShowAfterChangeSeconds = 20f;

    readonly List<NoteView> notes = new List<NoteView>();
    float nextPoll;
    bool panelPinned;
    Vector2 panelScroll;

    void PollNotes()
    {
        if (Time.unscaledTime < nextPoll) return;
        nextPoll = Time.unscaledTime + PollSeconds;

        string dir = NotesFolder();
        ReadWatcherState(dir);
        if (!Directory.Exists(dir)) return;

        string[] files;
        try { files = Directory.GetFiles(dir, "*.json"); } catch { return; }
        Array.Sort(files, StringComparer.Ordinal); // timestamp names sort by time
        int start = Mathf.Max(0, files.Length - PanelNotes);

        var keep = new List<NoteView>();
        for (int i = start; i < files.Length; i++)
        {
            string f = files[i];
            var view = notes.Find(n => n.file == f);
            DateTime lw;
            try { lw = File.GetLastWriteTimeUtc(f); } catch { continue; }

            if (view == null || view.lastWrite != lw)
            {
                NoteFile data;
                try { data = JsonUtility.FromJson<NoteFile>(File.ReadAllText(f)); }
                catch { if (view != null) keep.Add(view); continue; } // half-written; retry next poll
                if (data == null) continue;

                string reply = !string.IsNullOrEmpty(data.reply) ? data.reply : data.summary;
                if (view == null)
                {
                    view = new NoteView { file = f, stamp = Path.GetFileNameWithoutExtension(f) };
                    // Notes from before this play session start "quiet" unless still open.
                    bool fresh = (DateTime.UtcNow - lw).TotalSeconds < 30;
                    view.createdAt = Time.unscaledTime - (fresh ? 0 : 9999);
                    view.changedAt = fresh ? Time.unscaledTime : -9999;
                }
                else if (view.status != data.status || view.reply != reply)
                {
                    view.changedAt = Time.unscaledTime;
                }
                view.status = string.IsNullOrEmpty(data.status) ? "new" : data.status;
                view.note = data.note ?? "";
                view.reply = reply;
                view.lastWrite = lw;
            }
            keep.Add(view);
        }
        notes.Clear();
        notes.AddRange(keep);
    }

    void ReadWatcherState(string dir)
    {
        string prevState = watcherState, prevActivity = watcherActivity;
        watcherState = "off";
        watcherActivity = "";
        string f = Path.Combine(dir, "watcher.state");
        if (!File.Exists(f)) return;
        try
        {
            var w = JsonUtility.FromJson<WatcherState>(File.ReadAllText(f));
            if (w == null || string.IsNullOrEmpty(w.state)) return;
            long age = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - w.updated;
            // The watcher rewrites the file every few seconds while idle, and on every step while busy.
            bool alive = w.state == "idle" ? age < 20 : w.state == "busy" ? age < 600 : false;
            if (!alive) return;
            watcherState = w.state;
            watcherActivity = w.activity ?? "";
        }
        catch { watcherState = prevState; watcherActivity = prevActivity; } // mid-write: keep last values
    }

    bool PanelVisible()
    {
        if (panelPinned || watcherState == "busy") return true;
        foreach (var n in notes)
        {
            if (Time.unscaledTime - n.changedAt < ShowAfterChangeSeconds) return true;
            if (n.status != "done" && Time.unscaledTime - n.createdAt < 9000) return true;
        }
        return false;
    }

    static string StatusLabel(NoteView n, out Color color)
    {
        switch (n.status)
        {
            case "new":      color = new Color(0.8f, 0.8f, 0.8f); return "SENT";
            case "seen":     color = new Color(0.4f, 0.8f, 1f);   return "SEEN";
            case "working":  color = new Color(1f, 0.8f, 0.3f);   return "WORKING";
            case "done":     color = new Color(0.4f, 1f, 0.5f);   return "DONE";
            case "question": color = new Color(1f, 0.5f, 0.9f);   return "QUESTION";
            default:         color = Color.white;                 return n.status.ToUpperInvariant();
        }
    }

    void DrawPanel()
    {
        if (notes.Count == 0 || !PanelVisible()) return;

        float w = Mathf.Min(440, Screen.width * 0.4f);
        float h = Mathf.Min(320, Screen.height * 0.5f);
        var area = new Rect(Screen.width - w - 12, 60, w, h);
        GUI.Box(area, GUIContent.none);
        GUILayout.BeginArea(new Rect(area.x + 8, area.y + 6, area.width - 16, area.height - 12));
        string watcher = watcherState == "busy" ? "WORKING" : watcherState == "idle" ? "on" : "OFF";
        GUILayout.Label((panelPinned ? "Claude notes  (F2 to hide)" : "Claude notes  (F2 to pin)") + "     Watcher: " + watcher);
        var wrapTop = new GUIStyle(GUI.skin.label) { wordWrap = true };
        if (watcherState == "busy" && !string.IsNullOrEmpty(watcherActivity))
        {
            var old = GUI.contentColor;
            GUI.contentColor = new Color(1f, 0.8f, 0.3f);
            GUILayout.Label("Claude is: " + watcherActivity, wrapTop);
            GUI.contentColor = old;
        }
        else if (watcherState == "idle" && !string.IsNullOrEmpty(watcherActivity))
            GUILayout.Label(watcherActivity, wrapTop);
        panelScroll = GUILayout.BeginScrollView(panelScroll);

        var wrap = new GUIStyle(GUI.skin.label) { wordWrap = true };
        var tag = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
        for (int i = notes.Count - 1; i >= 0; i--) // newest first
        {
            var n = notes[i];
            string label = StatusLabel(n, out Color c);
            GUILayout.BeginHorizontal();
            var old = GUI.contentColor;
            GUI.contentColor = c;
            GUILayout.Label(label, tag, GUILayout.Width(84));
            GUI.contentColor = old;
            GUILayout.Label(Truncate(n.note, 90), wrap);
            GUILayout.EndHorizontal();

            if (!string.IsNullOrEmpty(n.reply))
                GUILayout.Label("Claude: " + n.reply, wrap);
            else if ((n.status == "new" || n.status == "seen") && watcherState == "off"
                     && Time.unscaledTime - n.createdAt > 5 && Time.unscaledTime - n.createdAt < 9000)
                GUILayout.Label("Watcher is off. Start it from Spaced Out > Dev Notes > Start Watcher.", wrap);
            GUILayout.Space(6);
        }
        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }

    static string Truncate(string s, int max) =>
        string.IsNullOrEmpty(s) || s.Length <= max ? s : s.Substring(0, max - 1) + "…";

    IEnumerator CaptureThenOpen()
    {
        // Grab the frame before the window exists, so it isn't in the shot.
        yield return new WaitForEndOfFrame();
        if (shot != null) Destroy(shot);
        shot = ScreenCapture.CaptureScreenshotAsTexture();
        snapshotJson = BuildSnapshot();
        Open();
    }

    // ---------- window ----------

    void Open()
    {
        isOpen = true;
        focusPending = true;
        note = "";

        savedTimeScale = Time.timeScale;
        Time.timeScale = 0f;

        savedLockState = Cursor.lockState;
        savedCursorVisible = Cursor.visible;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        // Stop game input (move, look, E, G, I...) while typing. IMGUI still gets keys.
        if (Keyboard.current != null) InputSystem.DisableDevice(Keyboard.current);
        if (Mouse.current != null) InputSystem.DisableDevice(Mouse.current);

        float w = Mathf.Min(520, Screen.width - 40), h = 330;
        windowRect = new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h);
    }

    void Close()
    {
        isOpen = false;
        if (Keyboard.current != null) InputSystem.EnableDevice(Keyboard.current);
        if (Mouse.current != null) InputSystem.EnableDevice(Mouse.current);
        Time.timeScale = savedTimeScale;
        Cursor.lockState = savedLockState;
        Cursor.visible = savedCursorVisible;
    }

    void OnGUI()
    {
        DrawPanel();
        if (!isOpen)
        {
            if (Time.unscaledTime < statusUntil)
                GUI.Label(new Rect(10, Screen.height - 30, 600, 24), status);
            return;
        }

        var e = Event.current;
        if (e.type == EventType.KeyDown)
        {
            if (e.keyCode == KeyCode.Escape) { e.Use(); Close(); return; }
            if ((e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) && !e.shift)
            {
                e.Use(); Send(); return;
            }
        }

        windowRect = GUI.Window(0x5EED, windowRect, DrawWindow, "Dev note for Claude  (Enter = send, Esc = cancel)");
    }

    void DrawWindow(int id)
    {
        GUILayout.BeginHorizontal();
        if (shot != null)
        {
            float tw = 200, th = tw * shot.height / Mathf.Max(1, shot.width);
            GUILayout.Box(shot, GUILayout.Width(tw), GUILayout.Height(th));
        }
        GUILayout.BeginVertical();
        GUILayout.Label("What's wrong, or what should feel different?");
        GUI.SetNextControlName("DevNoteText");
        note = GUILayout.TextArea(note, GUILayout.ExpandHeight(true), GUILayout.MinHeight(120));
        GUILayout.EndVertical();
        GUILayout.EndHorizontal();

        GUILayout.Label("Shift+Enter for a new line.");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Send")) Send();
        if (GUILayout.Button("Cancel")) Close();
        GUILayout.EndHorizontal();

        if (focusPending) { GUI.FocusControl("DevNoteText"); focusPending = false; }
        GUI.DragWindow();
    }

    // ---------- saving ----------

    void Send()
    {
        string text = note.Trim();
        if (text.Length == 0) { Close(); return; }

        try
        {
            string dir = NotesFolder();
            Directory.CreateDirectory(dir);
            string stamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture);
            string baseName = Path.Combine(dir, stamp);

            if (shot != null) File.WriteAllBytes(baseName + ".png", shot.EncodeToPNG());

            var j = new Json();
            j.Begin();
            j.Field("status", "new");
            j.Field("note", text);
            j.Field("created", DateTime.Now.ToString("s", CultureInfo.InvariantCulture));
            j.Field("screenshot", shot != null ? stamp + ".png" : null);
            j.Raw("snapshot", snapshotJson ?? "{}");
            j.Field("reply", ""); // Claude's answer, shown in the in-game panel
            j.End();
            File.WriteAllText(baseName + ".json", j.ToString());

            ShowStatus($"Note sent: .devnotes/{stamp}.json");
            nextPoll = 0; // show it in the panel right away
        }
        catch (Exception ex)
        {
            ShowStatus("Couldn't save dev note: " + ex.Message);
            Debug.LogException(ex);
        }
        Close();
    }

    void ShowStatus(string s) { status = s; statusUntil = Time.unscaledTime + 4f; }

    static string NotesFolder()
    {
#if UNITY_EDITOR
        // Project root, next to Assets/, so Claude Code can see it.
        return Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".devnotes"));
#else
        return Path.Combine(Application.persistentDataPath, "devnotes");
#endif
    }

    // ---------- snapshot ----------

    string BuildSnapshot()
    {
        var j = new Json();
        j.Begin();
        j.Field("scene", SceneManager.GetActiveScene().name);
        j.Field("playTimeSeconds", Time.timeSinceLevelLoad);
        j.Field("fps", Time.smoothDeltaTime > 0 ? 1f / Time.smoothDeltaTime : 0f);
        j.Field("gitCommit", GitCommit());
        j.Field("timeScale", Time.timeScale);

        var cam = Camera.main;
        if (cam != null)
        {
            j.Key("camera"); j.Begin();
            j.Field("position", cam.transform.position);
            j.Field("rotationEuler", cam.transform.eulerAngles);
            j.Field("fieldOfView", cam.fieldOfView);
            j.End();
        }

        j.Key("objects"); j.Begin();
        var wanted = new HashSet<string>(SnapshotTypes);
        var all = FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        var seen = new Dictionary<string, int>();
        foreach (var mb in all)
        {
            if (mb == null) continue;
            string typeName = mb.GetType().Name;
            if (!wanted.Contains(typeName)) continue;
            seen.TryGetValue(typeName, out int n);
            seen[typeName] = n + 1;
            if (n >= 3) continue; // a few instances per type is plenty
            j.Key(n == 0 ? typeName : typeName + "#" + n);
            DumpComponent(j, mb);
        }
        j.End();

        j.Key("recentErrors"); j.BeginArray();
        foreach (var e in recentErrors) j.Item(e);
        j.EndArray();

        j.Key("recentLog"); j.BeginArray();
        foreach (var l in recentLogs) j.Item(l);
        j.EndArray();

        j.End();
        return j.ToString();
    }

    static void DumpComponent(Json j, MonoBehaviour mb)
    {
        j.Begin();
        var t = mb.transform;
        j.Field("gameObject", mb.gameObject.name);
        j.Field("position", t.position);
        j.Field("rotationEuler", t.eulerAngles);

        var rb = mb.GetComponent<Rigidbody>();
        if (rb != null)
        {
            j.Field("velocity", rb.linearVelocity);
            j.Field("angularVelocity", rb.angularVelocity);
        }

        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        for (var type = mb.GetType(); type != null && type != typeof(MonoBehaviour); type = type.BaseType)
        {
            foreach (var f in type.GetFields(flags | BindingFlags.DeclaredOnly))
            {
                bool serialized = f.IsPublic || f.IsDefined(typeof(SerializeField), true);
                if (!serialized || f.IsDefined(typeof(NonSerializedAttribute), true)) continue;
                object v;
                try { v = f.GetValue(mb); } catch { continue; }
                WriteValue(j, f.Name, v);
            }
        }
        j.End();
    }

    static void WriteValue(Json j, string name, object v)
    {
        switch (v)
        {
            case null: return;
            case string s: j.Field(name, s); return;
            case bool b: j.Field(name, b); return;
            case int i: j.Field(name, i); return;
            case float f: j.Field(name, f); return;
            case double d: j.Field(name, (float)d); return;
            case Enum en: j.Field(name, en.ToString()); return;
            case Vector2 v2: j.Field(name, (Vector3)v2); return;
            case Vector3 v3: j.Field(name, v3); return;
            case Quaternion q: j.Field(name, q.eulerAngles); return;
            case Color c: j.Field(name, $"rgba({c.r:F2},{c.g:F2},{c.b:F2},{c.a:F2})"); return;
            case UnityEngine.Object o: j.Field(name, o ? o.name : "(missing)"); return;
            case System.Collections.IList list:
                j.Key(name); j.BeginArray();
                int count = 0;
                foreach (var item in list)
                {
                    if (count++ >= MaxDepthItems) { j.Item("..."); break; }
                    j.Item(item switch
                    {
                        null => "null",
                        UnityEngine.Object o => o ? o.name : "(missing)",
                        _ => Convert.ToString(item, CultureInfo.InvariantCulture),
                    });
                }
                j.EndArray();
                return;
        }
    }

    static string GitCommit()
    {
#if UNITY_EDITOR
        try
        {
            string git = Path.Combine(Application.dataPath, "..", ".git");
            string head = File.ReadAllText(Path.Combine(git, "HEAD")).Trim();
            if (!head.StartsWith("ref: ")) return head;
            string refName = head.Substring(5);
            string refFile = Path.Combine(git, refName);
            if (File.Exists(refFile)) return refName + " " + File.ReadAllText(refFile).Trim();
            string packed = Path.Combine(git, "packed-refs");
            if (File.Exists(packed))
                foreach (var line in File.ReadAllLines(packed))
                    if (line.EndsWith(" " + refName)) return refName + " " + line.Split(' ')[0];
            return refName;
        }
        catch { return "unknown"; }
#else
        return "build";
#endif
    }

    // ---------- tiny JSON writer (JsonUtility can't do nested dictionaries) ----------

    class Json
    {
        readonly StringBuilder sb = new StringBuilder();
        readonly Stack<bool> first = new Stack<bool>();

        void Comma()
        {
            if (first.Count == 0) return;
            if (!first.Peek()) sb.Append(',');
            first.Pop(); first.Push(false);
        }

        public void Begin() { sb.Append('{'); first.Push(true); }
        public void End() { sb.Append('}'); first.Pop(); }
        public void BeginArray() { sb.Append('['); first.Push(true); }
        public void EndArray() { sb.Append(']'); first.Pop(); }

        // Key() is followed by exactly one Begin() or BeginArray(), which never adds a comma.
        public void Key(string k) { Comma(); Str(k); sb.Append(':'); }

        public void Field(string k, string v) { Comma(); Str(k); sb.Append(':'); if (v == null) sb.Append("null"); else Str(v); }
        public void Field(string k, bool v) { Comma(); Str(k); sb.Append(':').Append(v ? "true" : "false"); }
        public void Field(string k, int v) { Comma(); Str(k); sb.Append(':').Append(v.ToString(CultureInfo.InvariantCulture)); }
        public void Field(string k, float v) { Comma(); Str(k); sb.Append(':').Append(Num(v)); }
        public void Field(string k, Vector3 v) { Comma(); Str(k); sb.Append(":[").Append(Num(v.x)).Append(',').Append(Num(v.y)).Append(',').Append(Num(v.z)).Append(']'); }
        public void Raw(string k, string rawJson) { Comma(); Str(k); sb.Append(':').Append(rawJson); }
        public void Item(string v) { Comma(); Str(v); }

        static string Num(float f) =>
            float.IsNaN(f) || float.IsInfinity(f) ? "null" : Math.Round(f, 3).ToString(CultureInfo.InvariantCulture);

        void Str(string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        public override string ToString() => sb.ToString();
    }
}
#endif
