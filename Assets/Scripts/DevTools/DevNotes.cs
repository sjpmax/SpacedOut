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
        if (isOpen) return; // Esc / Enter are handled in OnGUI while open
        var kb = Keyboard.current;
        if (kb != null && kb.f1Key.wasPressedThisFrame)
            StartCoroutine(CaptureThenOpen());
    }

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
            j.Field("summary", ""); // filled in by Claude after the fix
            j.End();
            File.WriteAllText(baseName + ".json", j.ToString());

            ShowStatus($"Note saved: .devnotes/{stamp}.json");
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
