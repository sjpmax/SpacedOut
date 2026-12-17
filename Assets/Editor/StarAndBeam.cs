using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Menu: Spaced Out > Build Star and Front Beam.
///
/// Lighting pass two, after the fishing-pole lamp:
///  - "Aquatica's Sun": the old Sun switched back on, dimmer and warmer, low off the left side
///    and slightly behind, so it's easy to see. Story-wise it's the star the water planet orbited; you're drifting away from it
///    toward the Federation Hub. A glowing disc marks it in the sky.
///  - "Front Beam": a spotlight on the front edge of the deck, lighting debris as it comes in.
///  - The fishing-pole lamp gets brighter and reaches further.
///
/// All plain scene objects: tweak in the Inspector, Ctrl+Z to undo, run again to reset.
/// </summary>
public static class StarAndBeam
{
    // ---- distant star ----
    // Direction the light travels. The star sits off your left side, a little behind and low
    // (about 15 degrees up), so you see it whenever you glance left, but you're never heading at it.
    static readonly Vector3 StarLightDirection = new Vector3(1f, -0.28f, 0.3f);
    static readonly Color StarColor = new Color(1.00f, 0.86f, 0.70f);
    const float StarIntensity = 1.6f;       // was 3.2 as a near sun; this one is far away
    const float StarDiscDistance = 850f;    // inside the camera's 1000 far clip
    const float StarDiscSize = 38f;          // about 2.5 degrees across: clearly a sun, not a star
    const float StarGlow = 25f;             // HDR emission so bloom blows it out into a star

    // ---- front beam ----
    static readonly Color BeamColor = new Color(0.90f, 0.95f, 1.00f); // cool white work light
    const float BeamIntensity = 12f;
    const float BeamRange = 70f;
    const float BeamAngle = 38f;

    // ---- lamp boost ----
    const float LampIntensity = 9f;
    const float LampRange = 20f;

    [MenuItem("Spaced Out/Build Star and Front Beam")]
    public static void Build()
    {
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Build Star and Front Beam");

        var sun = SetupStar();
        BuildStarDisc(sun);
        BuildFrontBeam();
        BoostLamp();

        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        Debug.Log("[Lighting] Aquatica's Sun, Front Beam and a brighter lamp are in. Save the scene (Ctrl+S). " +
                  "Tweak: 'Aquatica's Sun' (intensity), 'Front Beam' (intensity, range, spot angle), 'Lamp Light'.");
    }

    static Light SetupStar()
    {
        Light sun = null;
        foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (l.type == LightType.Directional && (l.name == "Sun" || l.name == "Aquatica's Sun")) { sun = l; break; }

        if (sun == null)
        {
            var go = new GameObject("Aquatica's Sun");
            Undo.RegisterCreatedObjectUndo(go, "Create star");
            sun = go.AddComponent<Light>();
            sun.type = LightType.Directional;
        }

        Undo.RecordObject(sun.gameObject, "Star");
        Undo.RecordObject(sun, "Star");
        Undo.RecordObject(sun.transform, "Star");
        sun.gameObject.SetActive(true);
        sun.name = "Aquatica's Sun";
        sun.color = StarColor;
        sun.intensity = StarIntensity;
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 0.85f;
        sun.transform.rotation = Quaternion.LookRotation(StarLightDirection.normalized);
        RenderSettings.sun = sun;
        return sun;
    }

    static void BuildStarDisc(Light sun)
    {
        var old = GameObject.Find("Aquatica's Sun Disc");
        if (old != null) Undo.DestroyObjectImmediate(old);

        var disc = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        disc.name = "Aquatica's Sun Disc";
        Undo.RegisterCreatedObjectUndo(disc, "Star disc");
        Object.DestroyImmediate(disc.GetComponent<Collider>());
        // Opposite the light's travel direction: that's where the star is in the sky.
        disc.transform.position = -sun.transform.forward * StarDiscDistance;
        disc.transform.localScale = Vector3.one * StarDiscSize;

        var r = disc.GetComponent<Renderer>();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.sharedMaterial = Glow("Assets/Materials/Star_Disc.mat", sun.color, StarGlow);
    }

    static void BuildFrontBeam()
    {
        var old = GameObject.Find("Front Beam");
        if (old != null) Undo.DestroyObjectImmediate(old);

        var mover = Object.FindFirstObjectByType<PlatformMover>();
        Transform platform = mover != null ? mover.transform : GameObject.Find("Starting Platform")?.transform;
        var b = platform != null ? DeckBounds(platform) : new Bounds(Vector3.zero, new Vector3(10, 0.2f, 10));

        var rig = new GameObject("Front Beam");
        Undo.RegisterCreatedObjectUndo(rig, "Front Beam");
        if (platform != null && (platform.lossyScale - Vector3.one).sqrMagnitude < 0.0001f)
            rig.transform.SetParent(platform, false);
        // Front edge (+Z), centred, just above the deck, aimed ahead and slightly down.
        rig.transform.position = new Vector3(b.center.x, b.max.y + 0.35f, b.max.z - 0.2f);
        rig.transform.rotation = Quaternion.Euler(6f, 0f, 0f);

        var housing = GameObject.CreatePrimitive(PrimitiveType.Cube);
        housing.name = "Housing";
        Object.DestroyImmediate(housing.GetComponent<Collider>());
        housing.transform.SetParent(rig.transform, false);
        housing.transform.localPosition = new Vector3(0, 0, -0.15f);
        housing.transform.localScale = new Vector3(0.5f, 0.3f, 0.3f);
        housing.GetComponent<Renderer>().sharedMaterial =
            AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Lamp_Pole.mat") ??
            Mat("Assets/Materials/Beam_Housing.mat", new Color(0.18f, 0.18f, 0.2f), Color.black);

        var lens = GameObject.CreatePrimitive(PrimitiveType.Quad);
        lens.name = "Lens";
        Object.DestroyImmediate(lens.GetComponent<Collider>());
        lens.transform.SetParent(rig.transform, false);
        lens.transform.localPosition = new Vector3(0, 0, 0.002f);
        lens.transform.localRotation = Quaternion.Euler(0, 180, 0); // quad faces -Z by default; face forward
        lens.transform.localScale = new Vector3(0.44f, 0.24f, 1f);
        var lensR = lens.GetComponent<Renderer>();
        lensR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lensR.sharedMaterial = Glow("Assets/Materials/Beam_Lens.mat", BeamColor, 6f);

        var lightGo = new GameObject("Beam Light");
        lightGo.transform.SetParent(rig.transform, false);
        lightGo.transform.localPosition = new Vector3(0, 0, 0.05f);
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Spot;
        light.color = BeamColor;
        light.intensity = BeamIntensity;
        light.range = BeamRange;
        light.spotAngle = BeamAngle;
        light.innerSpotAngle = BeamAngle * 0.6f;
        light.shadows = LightShadows.None; // debris is many small moving things; shadows here cost a lot
    }

    static void BoostLamp()
    {
        var lamp = GameObject.Find("Lamp Light");
        if (lamp == null) { Debug.Log("[Lighting] No fishing-pole lamp in the scene; skipped the lamp boost."); return; }
        var l = lamp.GetComponent<Light>();
        Undo.RecordObject(l, "Lamp boost");
        l.intensity = LampIntensity;
        l.range = LampRange;
        // The bulb's lit-with-emission material rendered dark; make it a self-lit glow like the star.
        var bulb = lamp.transform.parent != null ? lamp.transform.parent.Find("Bulb") : null;
        if (bulb != null)
        {
            var br = bulb.GetComponent<Renderer>();
            Undo.RecordObject(br, "Lamp bulb");
            br.sharedMaterial = Glow("Assets/Materials/Lamp_Bulb_Glow.mat", l.color, 5f);
        }
        var sway = lamp.GetComponentInParent<LampSway>();
        if (sway != null) EditorUtility.SetDirty(sway); // LampSway reads the new intensity on Play
    }

    static Bounds DeckBounds(Transform platform)
    {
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

    /// <summary>
    /// Self-lit glow: URP Unlit with an HDR colour, so it's bright from every side whatever the
    /// lighting, and bloom turns it into a glow. (Lit + emission came out black on the star.)
    /// Re-applied on every run, so an old dark material gets fixed too.
    /// </summary>
    static Material Glow(string path, Color color, float hdrIntensity)
    {
        var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(shader) { name = System.IO.Path.GetFileNameWithoutExtension(path) };
            if (!AssetDatabase.IsValidFolder("Assets/Materials")) AssetDatabase.CreateFolder("Assets", "Materials");
            AssetDatabase.CreateAsset(mat, path);
        }
        Undo.RecordObject(mat, "Glow material");
        mat.shader = shader;
        var hdr = new Color(color.r * hdrIntensity, color.g * hdrIntensity, color.b * hdrIntensity, 1f);
        mat.SetColor("_BaseColor", hdr);
        mat.SetColor("_Color", hdr);
        mat.SetTexture("_BaseMap", null);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static Material Mat(string path, Color color, Color emission)
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat != null) return mat;
        var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        mat = new Material(shader) { name = System.IO.Path.GetFileNameWithoutExtension(path) };
        mat.SetColor("_BaseColor", color);
        mat.SetColor("_Color", color);
        mat.SetFloat("_Smoothness", 0.5f);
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
