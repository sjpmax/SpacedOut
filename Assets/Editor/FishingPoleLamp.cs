using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Menu: Spaced Out > Build Fishing-Pole Lamp.
///
/// There's no star near enough to light the platform, so the "Sun" is switched off and the
/// platform gets its own light: a salvaged fishing pole clamped to the front-right corner,
/// leaning back over the deck, with a warm bulb dangling from the line.
/// The pole tip is an empty called "Tether Anchor" so the tether can hook onto it later.
///
/// Everything is plain scene objects under the platform, so tweak it in the Inspector.
/// Undo (Ctrl+Z) reverts it. Running it again rebuilds the rig with these defaults.
/// </summary>
public static class FishingPoleLamp
{
    const string RigName = "Fishing Pole Lamp";

    // ---- shape ----
    const float PoleLength = 3.5f;
    const float LineLength = 0.9f;
    const float CornerInset = 0.5f;
    // Leans up, back over the deck and in toward the middle, so the bulb hangs over the deck.
    static readonly Vector3 PoleDirection = new Vector3(-0.5f, 1f, -0.4f);

    // ---- light ----
    static readonly Color BulbColor = new Color(1.00f, 0.80f, 0.55f);
    const float LightIntensity = 9f;
    const float LightRange = 20f;
    const float BulbGlow = 4f; // HDR emission so bloom makes the bulb glow

    static readonly Color PoleColor = new Color(0.18f, 0.18f, 0.20f);
    static readonly Color ReelColor = new Color(0.65f, 0.15f, 0.12f); // a bit of kitsch

    [MenuItem("Spaced Out/Build Fishing-Pole Lamp")]
    public static void Build()
    {
        var mover = Object.FindFirstObjectByType<PlatformMover>();
        Transform platform = mover != null ? mover.transform : GameObject.Find("Starting Platform")?.transform;
        if (platform == null) { Debug.LogError("[Lamp] Couldn't find the platform (PlatformMover / 'Starting Platform')."); return; }

        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Build Fishing-Pole Lamp");

        var old = GameObject.Find(RigName);
        if (old != null) Undo.DestroyObjectImmediate(old);

        // Front-right corner of the deck. Debris comes from +Z, so that's the front; +X is right.
        var bounds = DeckBounds(platform);
        var corner = new Vector3(bounds.max.x - CornerInset, bounds.max.y, bounds.max.z - CornerInset);

        var poleMat = Mat("Assets/Materials/Lamp_Pole.mat", PoleColor, 0.6f, 0.4f, Color.black);
        var reelMat = Mat("Assets/Materials/Lamp_Reel.mat", ReelColor, 0.3f, 0.5f, Color.black);
        var bulbMat = Mat("Assets/Materials/Lamp_Bulb.mat", BulbColor, 0f, 0.8f, BulbColor * BulbGlow);

        var rig = new GameObject(RigName);
        Undo.RegisterCreatedObjectUndo(rig, "Lamp");
        rig.transform.position = Vector3.zero;
        // The platform sits still (the world scrolls past it), so the rig only goes under it when
        // that won't stretch the pole; a scaled platform would skew the tilted parts.
        if ((platform.lossyScale - Vector3.one).sqrMagnitude < 0.0001f)
            rig.transform.SetParent(platform, false);
        rig.transform.position = corner;
        rig.transform.rotation = Quaternion.identity;

        // Clamp on the deck.
        var clamp = Part(PrimitiveType.Cylinder, "Clamp", rig.transform, poleMat);
        clamp.localPosition = new Vector3(0, 0.15f, 0);
        clamp.localScale = new Vector3(0.22f, 0.15f, 0.22f);

        // Pole, leaning back over the deck.
        var pivot = new GameObject("Pole Pivot").transform;
        pivot.SetParent(rig.transform, false);
        pivot.localPosition = new Vector3(0, 0.3f, 0);
        pivot.localRotation = Quaternion.FromToRotation(Vector3.up, PoleDirection.normalized);

        var pole = Part(PrimitiveType.Cylinder, "Pole", pivot, poleMat);
        pole.localPosition = new Vector3(0, PoleLength / 2f, 0);
        pole.localScale = new Vector3(0.05f, PoleLength / 2f, 0.05f);

        var reel = Part(PrimitiveType.Cylinder, "Reel", pivot, reelMat);
        reel.localPosition = new Vector3(0.07f, 0.55f, 0);
        reel.localRotation = Quaternion.Euler(0, 0, 90);
        reel.localScale = new Vector3(0.16f, 0.03f, 0.16f);

        // Tip: where the line hangs from, and where the tether will attach later.
        var tip = new GameObject("Tether Anchor").transform;
        tip.SetParent(pivot, false);
        tip.localPosition = new Vector3(0, PoleLength, 0);

        // The line hangs straight down from the tip, whatever angle the pole is at.
        var swing = new GameObject("Line").transform;
        swing.SetParent(tip, false);
        swing.rotation = Quaternion.identity;

        var line = Part(PrimitiveType.Cylinder, "Line Cord", swing, poleMat);
        line.localPosition = new Vector3(0, -LineLength / 2f, 0);
        line.localScale = new Vector3(0.008f, LineLength / 2f, 0.008f);

        var bulb = Part(PrimitiveType.Sphere, "Bulb", swing, bulbMat);
        bulb.localPosition = new Vector3(0, -LineLength - 0.1f, 0);
        bulb.localScale = Vector3.one * 0.22f;

        var lightGo = new GameObject("Lamp Light");
        lightGo.transform.SetParent(swing, false);
        lightGo.transform.localPosition = new Vector3(0, -LineLength - 0.25f, 0);
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = BulbColor;
        light.intensity = LightIntensity;
        light.range = LightRange;
        light.shadows = LightShadows.Soft;
        light.shadowStrength = 0.9f;

        var sway = swing.gameObject.AddComponent<LampSway>();
        sway.lamp = light;

        // Switch the sun off (kept in the scene, so you can turn it back on).
        foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (l.type == LightType.Directional && l.name == "Sun" && l.gameObject.activeSelf)
            {
                Undo.RecordObject(l.gameObject, "Sun off");
                l.gameObject.SetActive(false);
            }
        }

        Undo.CollapseUndoOperations(group);
        Selection.activeGameObject = rig;
        EditorSceneManager.MarkSceneDirty(platform.gameObject.scene);
        AssetDatabase.SaveAssets();
        Debug.Log("[Lamp] Built. Sun switched off. Save the scene (Ctrl+S) to keep it. " +
                  "Tweak 'Lamp Light' (intensity, range), 'Line' (LampSway swing and flicker), and 'Blue Fill' if the dark side is too dark.");
    }

    static Bounds DeckBounds(Transform platform)
    {
        // The deck itself: renderers on the MainPlatform layer, not props like DORK or the pod.
        int deckLayer = LayerMask.NameToLayer("MainPlatform");
        Bounds? b = null;
        foreach (var r in platform.GetComponentsInChildren<Renderer>())
        {
            if (deckLayer >= 0 && r.gameObject.layer != deckLayer) continue;
            if (b == null) b = r.bounds; else { var x = b.Value; x.Encapsulate(r.bounds); b = x; }
        }
        if (b == null && platform.TryGetComponent<Renderer>(out var own)) b = own.bounds;
        return b ?? new Bounds(platform.position, new Vector3(10f, 0.2f, 10f));
    }

    static Transform Part(PrimitiveType type, string name, Transform parent, Material mat)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>()); // decoration only: don't trip the boots
        go.transform.SetParent(parent, false);
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        if (name == "Bulb") r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go.transform;
    }

    static Material Mat(string path, Color color, float metallic, float smoothness, Color emission)
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat != null) return mat; // keep any tweaks made in the Inspector

        var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        mat = new Material(shader) { name = System.IO.Path.GetFileNameWithoutExtension(path) };
        mat.SetColor("_BaseColor", color);
        mat.SetColor("_Color", color);
        mat.SetFloat("_Metallic", metallic);
        mat.SetFloat("_Smoothness", smoothness);
        if (emission.maxColorComponent > 0f)
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emission);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
        if (!AssetDatabase.IsValidFolder("Assets/Materials")) AssetDatabase.CreateFolder("Assets", "Materials");
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }
}
