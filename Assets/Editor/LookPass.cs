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
    const float SunIntensity = 3.2f;
    static readonly Vector3 SunAngles = new Vector3(32f, -55f, 0f);

    static readonly Color FillColor = new Color(0.62f, 0.70f, 0.88f); // pale steel blue: a cool hint, not a blue light
    const float FillIntensity = 0.15f;
    static readonly Vector3 FillAngles = new Vector3(-25f, 125f, 0f);

    // Ambient: dark, but not black, or anything in shadow disappears.
    static readonly Color AmbientSky = new Color(0.16f, 0.17f, 0.20f);
    static readonly Color AmbientEquator = new Color(0.11f, 0.11f, 0.13f);
    static readonly Color AmbientGround = new Color(0.07f, 0.06f, 0.06f);

    // Hull: the Yughues plate is fully metallic and mirror smooth. In space there's nothing
    // bright for metal to reflect, so it rendered black with one hot sun highlight.
    // The hull copy is rough painted steel that takes the sunlight.
    const string HullMaterialPath = "Assets/Materials/Hull_Rust.mat";
    const float HullMetallic = 0.15f;
    const float HullSmoothness = 0.35f;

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
        SetupHull();

        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        Debug.Log("[Look Pass] Applied. Save the scene (Ctrl+S) to keep it. Tweak: 'Sun', 'Blue Fill', 'Global Volume', Assets/Materials/Ice_Glow and Hull_Rust.");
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
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = AmbientSky;
        RenderSettings.ambientEquatorColor = AmbientEquator;
        RenderSettings.ambientGroundColor = AmbientGround;
        RenderSettings.ambientIntensity = 1f;
        RenderSettings.reflectionIntensity = 1f;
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
            color.postExposure.Override(0.5f);
            color.contrast.Override(18f);
            color.saturation.Override(8f);
            color.colorFilter.Override(Color.white);

            var split = Get<SplitToning>(p);
            split.shadows.Override(new Color(0.42f, 0.47f, 0.58f));  // cool shadows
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

    /// <summary>
    /// Give the platform a rough, lit hull material: a copy of whatever it uses now, with the
    /// metallic map removed and the shine turned down. The original pack material isn't touched.
    /// </summary>
    static void SetupHull()
    {
        var hull = AssetDatabase.LoadAssetAtPath<Material>(HullMaterialPath);
        var renderers = new List<Renderer>();
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            if (r.gameObject.layer == LayerMask.NameToLayer("MainPlatform") && r.sharedMaterial != null)
                renderers.Add(r);

        if (hull == null)
        {
            Material source = null;
            foreach (var r in renderers)
                if (r.sharedMaterial.name.StartsWith("M_YFMeM")) { source = r.sharedMaterial; break; }
            if (source == null) { Debug.LogWarning("[Look Pass] Platform material not found; hull left as is."); return; }

            EnsureFolder("Assets/Materials");
            hull = new Material(source) { name = "Hull_Rust" };
            AssetDatabase.CreateAsset(hull, HullMaterialPath);
        }

        Undo.RecordObject(hull, "Hull material");
        if (hull.HasProperty("_MetallicGlossMap")) hull.SetTexture("_MetallicGlossMap", null);
        hull.DisableKeyword("_METALLICSPECGLOSSMAP");
        hull.SetFloat("_Metallic", HullMetallic);
        hull.SetFloat("_Smoothness", HullSmoothness);
        hull.SetFloat("_SmoothnessTextureChannel", 0f);
        EditorUtility.SetDirty(hull);

        foreach (var r in renderers)
        {
            if (!r.sharedMaterial.name.StartsWith("M_YFMeM") && r.sharedMaterial != hull) continue;
            Undo.RecordObject(r, "Hull material");
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
                if (mats[i] != null && mats[i].name.StartsWith("M_YFMeM")) mats[i] = hull;
            r.sharedMaterials = mats;
        }
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
    }
}
