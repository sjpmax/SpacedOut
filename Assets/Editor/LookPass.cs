using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// One-click look pass for the open scene: menu  Spaced Out > Apply Look Pass.
///
/// It only sets values on normal scene objects and assets (the lights, the Global Volume's
/// profile, a new ice material), so after running it you tweak everything in the Inspector as
/// usual. Undo (Ctrl+Z) reverts the scene changes. Run it again any time to reset to these values.
///
/// The look: deep space. One hard, warm sun for strong shadows, a faint blue fill from the
/// opposite side (like light bouncing off a planet), near-black ambient, real stars, bloom so the
/// ice glows, ACES tonemapping and a cool-shadows / warm-highlights grade.
/// </summary>
public static class LookPass
{
    // ---- palette (change here, or tweak on the objects afterwards) ----
    static readonly Color SunColor = new Color(1.00f, 0.93f, 0.82f);
    const float SunIntensity = 2.6f;
    static readonly Vector3 SunAngles = new Vector3(32f, -55f, 0f);

    static readonly Color FillColor = new Color(0.30f, 0.45f, 0.95f);
    const float FillIntensity = 0.35f;
    static readonly Vector3 FillAngles = new Vector3(-25f, 125f, 0f);

    static readonly Color AmbientColor = new Color(0.035f, 0.045f, 0.08f);

    static readonly Color IceBase = new Color(0.55f, 0.82f, 1.00f);
    static readonly Color IceGlow = new Color(0.15f, 0.55f, 1.00f);
    const float IceGlowIntensity = 2.2f; // HDR multiplier: above 1 so bloom picks it up

    const string IceMaterialPath = "Assets/Materials/Ice_Glow.mat";

    [MenuItem("Spaced Out/Apply Look Pass")]
    public static void Apply()
    {
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Apply Look Pass");

        var sun = SetupLights();
        SetupEnvironment(sun);
        SetupRenderer();
        SetupPostProcessing();
        SetupIce();

        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        Debug.Log("[Look Pass] Applied. Save the scene (Ctrl+S) to keep it. Tweak: 'Sun', 'Blue Fill', 'Global Volume', and Assets/Materials/Ice_Glow.");
    }

    // ------------------------------------------------------------------ lights

    static Light SetupLights()
    {
        var lights = Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        // Sun: prefer one already called "Sun", then "Directional Light", then any other directional.
        Light sun = null, fill = null;
        int sunRank = 0;
        foreach (var l in lights)
        {
            if (l.type != LightType.Directional) continue;
            if (l.name == "Blue Fill") { fill = l; continue; }
            int rank = l.name == "Sun" ? 3 : l.name == "Directional Light" ? 2 : 1;
            if (rank > sunRank) { sun = l; sunRank = rank; }
        }

        if (sun == null)
        {
            var go = new GameObject("Sun");
            Undo.RegisterCreatedObjectUndo(go, "Create Sun");
            sun = go.AddComponent<Light>();
            sun.type = LightType.Directional;
        }
        Undo.RecordObject(sun, "Sun");
        Undo.RecordObject(sun.gameObject, "Sun");
        Undo.RecordObject(sun.transform, "Sun");
        sun.name = "Sun";
        sun.color = SunColor;
        sun.intensity = SunIntensity;
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 1f;
        sun.transform.rotation = Quaternion.Euler(SunAngles);

        if (fill == null)
        {
            var go = new GameObject("Blue Fill");
            Undo.RegisterCreatedObjectUndo(go, "Create Blue Fill");
            fill = go.AddComponent<Light>();
            fill.type = LightType.Directional;
        }
        Undo.RecordObject(fill, "Blue Fill");
        Undo.RecordObject(fill.transform, "Blue Fill");
        fill.color = FillColor;
        fill.intensity = FillIntensity;
        fill.shadows = LightShadows.None;
        fill.transform.rotation = Quaternion.Euler(FillAngles);

        return sun;
    }

    // ------------------------------------------------------------------ sky + ambient

    static void SetupEnvironment(Light sun)
    {
        // RenderSettings isn't a scene object Undo can track reliably, so this part isn't undoable.
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = AmbientColor;
        RenderSettings.reflectionIntensity = 0.4f;
        RenderSettings.sun = sun;
        RenderSettings.fog = false;

        if (RenderSettings.skybox == null)
        {
            var guids = AssetDatabase.FindAssets("StarSkybox04 t:Material");
            if (guids.Length > 0)
                RenderSettings.skybox = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guids[0]));
        }

        DynamicGI.UpdateEnvironment();
    }

    // ------------------------------------------------------------------ renderer / camera

    static void SetupRenderer()
    {
        // HDR is needed for bloom to make things glow.
        var assets = new HashSet<UniversalRenderPipelineAsset>();
        if (GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset d) assets.Add(d);
        if (QualitySettings.renderPipeline is UniversalRenderPipelineAsset q) assets.Add(q);
        foreach (var a in assets)
        {
            Undo.RecordObject(a, "URP HDR");
            a.supportsHDR = true;
            EditorUtility.SetDirty(a);
        }

        foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
        {
            Undo.RecordObject(cam, "Camera");
            cam.allowHDR = true;
            var data = cam.GetUniversalAdditionalCameraData();
            if (data != null)
            {
                Undo.RecordObject(data, "Camera");
                data.renderPostProcessing = true;
                data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            }
        }
    }

    // ------------------------------------------------------------------ post-processing

    static void SetupPostProcessing()
    {
        var profiles = new HashSet<VolumeProfile>();
        foreach (var v in Object.FindObjectsByType<Volume>(FindObjectsSortMode.None))
            if (v.isGlobal && v.sharedProfile != null) profiles.Add(v.sharedProfile);

        if (profiles.Count == 0)
        {
            var go = new GameObject("Global Volume");
            Undo.RegisterCreatedObjectUndo(go, "Create Global Volume");
            var vol = go.AddComponent<Volume>();
            vol.isGlobal = true;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            EnsureFolder("Assets/Settings");
            AssetDatabase.CreateAsset(profile, "Assets/Settings/Look Pass Volume Profile.asset");
            vol.sharedProfile = profile;
            profiles.Add(profile);
        }

        foreach (var p in profiles)
        {
            Undo.RecordObject(p, "Look Pass Volume");

            var tone = Get<Tonemapping>(p);
            tone.mode.Override(TonemappingMode.ACES);

            var bloom = Get<Bloom>(p);
            bloom.threshold.Override(0.95f);
            bloom.intensity.Override(1.1f);
            bloom.scatter.Override(0.65f);
            bloom.tint.Override(Color.white);
            bloom.highQualityFiltering.Override(true);

            var color = Get<ColorAdjustments>(p);
            color.postExposure.Override(0.25f);
            color.contrast.Override(18f);
            color.saturation.Override(8f);
            color.colorFilter.Override(Color.white);

            var split = Get<SplitToning>(p);
            split.shadows.Override(new Color(0.30f, 0.42f, 0.70f));  // cool shadows
            split.highlights.Override(new Color(1.00f, 0.80f, 0.60f)); // warm highlights
            split.balance.Override(-15f);

            var vignette = Get<Vignette>(p);
            vignette.intensity.Override(0.32f);
            vignette.smoothness.Override(0.45f);
            vignette.color.Override(Color.black);

            var grain = Get<FilmGrain>(p);
            grain.type.Override(FilmGrainLookup.Thin1);
            grain.intensity.Override(0.15f);

            EditorUtility.SetDirty(p);
        }
    }

    static T Get<T>(VolumeProfile profile) where T : VolumeComponent
    {
        if (profile.TryGet(out T existing))
        {
            existing.active = true;
            return existing;
        }

        T added = profile.Add<T>(false);
        // A profile saved as an asset keeps its effects as sub-assets.
        if (AssetDatabase.Contains(profile))
        {
            added.name = typeof(T).Name;
            added.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(added, profile);
        }
        return added;
    }

    // ------------------------------------------------------------------ materials

    static void SetupIce()
    {
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) { Debug.LogWarning("[Look Pass] URP Lit shader not found; ice left as is."); return; }

        var mat = AssetDatabase.LoadAssetAtPath<Material>(IceMaterialPath);
        if (mat == null)
        {
            EnsureFolder("Assets/Materials");
            mat = new Material(shader) { name = "Ice_Glow" };
            AssetDatabase.CreateAsset(mat, IceMaterialPath);
        }

        Undo.RecordObject(mat, "Ice material");
        mat.shader = shader;
        mat.SetColor("_BaseColor", IceBase);
        mat.SetFloat("_Smoothness", 0.92f);
        mat.SetFloat("_Metallic", 0f);
        mat.EnableKeyword("_EMISSION");
        mat.SetColor("_EmissionColor", IceGlow * IceGlowIntensity);
        mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        EditorUtility.SetDirty(mat);

        // Put it on the ice debris prefab(s).
        foreach (var guid in AssetDatabase.FindAssets("IceDebris t:Prefab"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var root = PrefabUtility.LoadPrefabContents(path);
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                r.sharedMaterials = mats;
            }
            PrefabUtility.SaveAsPrefabAsset(root, path);
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
    }
}
