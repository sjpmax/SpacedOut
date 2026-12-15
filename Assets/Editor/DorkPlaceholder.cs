using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Menu: Spaced Out > Create DORK Placeholder.
/// Builds a simple penguin-robot DORK out of primitives on the platform, near the player:
/// cylinder body, a glass belly chamber where ice chunks heat up, sphere head, glowing eyes,
/// orange beak, flippers and feet. Only the head moves (DorkIdle).
/// Run it again to rebuild him (the old one is replaced). Move him anywhere afterwards.
/// </summary>
public static class DorkPlaceholder
{
    static readonly Color BodyColor = new Color(0.10f, 0.12f, 0.16f);   // dark gunmetal
    static readonly Color BellyColor = new Color(0.90f, 0.90f, 0.86f);  // off-white
    static readonly Color BeakColor = new Color(1.00f, 0.55f, 0.10f);   // safety orange
    static readonly Color GlassTint = new Color(0.95f, 0.97f, 1.00f, 0.14f); // barely-tinted clear glass
    static readonly Color EyeGlow = new Color(0.20f, 0.90f, 1.00f);     // cyan, HDR glow

    [MenuItem("Spaced Out/Create DORK Placeholder")]
    public static void Create()
    {
        var old = GameObject.Find("DORK");
        if (old != null) Undo.DestroyObjectImmediate(old);

        var body = Mat("DORK_Body", BodyColor, 0.3f, 0.6f);
        var belly = Mat("DORK_Belly", BellyColor, 0f, 0.4f);
        var beak = Mat("DORK_Beak", BeakColor, 0f, 0.5f);
        var eyes = Mat("DORK_Eyes", Color.black, 0f, 0.9f, EyeGlow * 3f);
        var glass = GlassMat("DORK_Glass", GlassTint);
        var ice = Mat("DORK_IceChunk", new Color(0.55f, 0.80f, 1.00f), 0f, 0.85f, Color.black);

        var root = new GameObject("DORK");
        Undo.RegisterCreatedObjectUndo(root, "Create DORK");

        // Sizes in metres; DORK is about 1.1 m tall, roughly waist height on the player.
        // Body sits a little back so the glass belly has room in front for the chamber.
        Part(root, "Body", PrimitiveType.Cylinder, new Vector3(0f, 0.35f, -0.08f), new Vector3(0.55f, 0.35f, 0.5f), Vector3.zero, body);
        var bellyGlass = Part(root, "Belly", PrimitiveType.Sphere, new Vector3(0f, 0.38f, 0.17f), new Vector3(0.40f, 0.52f, 0.36f), Vector3.zero, glass);
        bellyGlass.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        // Thermal processor: ice chunks inside the glass heat up and melt into oxygen.
        var chamber = new GameObject("Chamber");
        chamber.transform.SetParent(root.transform, false);
        chamber.transform.localPosition = new Vector3(0f, 0.38f, 0.22f);
        var furnace = chamber.AddComponent<DorkBelly>();
        furnace.chunkMaterial = ice;

        var head = new GameObject("Head");
        head.transform.SetParent(root.transform, false);
        head.transform.localPosition = new Vector3(0f, 0.85f, 0f);
        Part(head, "Skull", PrimitiveType.Sphere, Vector3.zero, new Vector3(0.48f, 0.44f, 0.46f), Vector3.zero, body);
        Part(head, "Face", PrimitiveType.Sphere, new Vector3(0f, -0.02f, 0.12f), new Vector3(0.34f, 0.3f, 0.26f), Vector3.zero, belly);
        Part(head, "Eye L", PrimitiveType.Sphere, new Vector3(-0.08f, 0.04f, 0.23f), Vector3.one * 0.08f, Vector3.zero, eyes);
        Part(head, "Eye R", PrimitiveType.Sphere, new Vector3(0.08f, 0.04f, 0.23f), Vector3.one * 0.08f, Vector3.zero, eyes);
        // Beak: a stretched cube turned 45° so it reads as a wedge pointing forward.
        Part(head, "Beak", PrimitiveType.Cube, new Vector3(0f, -0.06f, 0.29f), new Vector3(0.09f, 0.09f, 0.18f), new Vector3(0f, 0f, 45f), beak);

        Part(root, "Flipper L", PrimitiveType.Cube, new Vector3(-0.3f, 0.42f, 0f), new Vector3(0.05f, 0.4f, 0.16f), new Vector3(0f, 0f, -15f), body);
        Part(root, "Flipper R", PrimitiveType.Cube, new Vector3(0.3f, 0.42f, 0f), new Vector3(0.05f, 0.4f, 0.16f), new Vector3(0f, 0f, 15f), body);
        Part(root, "Foot L", PrimitiveType.Cube, new Vector3(-0.12f, 0.02f, 0.08f), new Vector3(0.14f, 0.04f, 0.22f), Vector3.zero, beak);
        Part(root, "Foot R", PrimitiveType.Cube, new Vector3(0.12f, 0.02f, 0.08f), new Vector3(0.14f, 0.04f, 0.22f), Vector3.zero, beak);

        // One simple collider for the whole robot so you bump into him, not his parts.
        var col = root.AddComponent<CapsuleCollider>();
        col.center = new Vector3(0f, 0.55f, 0f);
        col.height = 1.1f;
        col.radius = 0.3f;

        root.AddComponent<DorkIdle>();
        Place(root);

        Selection.activeGameObject = root;
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        Debug.Log("[DORK] Placeholder created. Save the scene (Ctrl+S) to keep him.");
    }

    /// <summary>Stand him on the platform a couple of metres in front of the player.</summary>
    static void Place(GameObject dork)
    {
        var player = Object.FindFirstObjectByType<PlayerController>();
        Vector3 origin = player != null ? player.transform.position + player.transform.forward * 2.5f + player.transform.right * 0.8f : Vector3.zero;

        Physics.SyncTransforms(); // make sure edit-mode colliders are where the scene shows them
        int mask = LayerMask.GetMask("MainPlatform");
        if (Physics.Raycast(origin + Vector3.up * 5f, Vector3.down, out RaycastHit hit, 20f, mask))
        {
            dork.transform.SetParent(hit.collider.transform.root, true);
            dork.transform.position = hit.point;
            dork.transform.rotation = Quaternion.FromToRotation(Vector3.up, hit.normal);
        }
        else
        {
            dork.transform.position = origin;
        }

        if (player != null)
        {
            Vector3 face = Vector3.ProjectOnPlane(player.transform.position - dork.transform.position, dork.transform.up);
            if (face.sqrMagnitude > 0.01f) dork.transform.rotation = Quaternion.LookRotation(face, dork.transform.up);
        }
    }

    /// <summary>Clear, transparent URP Lit glass.</summary>
    static Material GlassMat(string name, Color tint)
    {
        var mat = Mat(name, tint, 0f, 0.95f);
        mat.SetFloat("_Surface", 1f);          // Transparent
        mat.SetFloat("_Blend", 0f);            // Alpha
        mat.SetFloat("_AlphaClip", 0f);
        mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
        mat.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_ZWrite", 0f);
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.DisableKeyword("_ALPHATEST_ON");
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        mat.SetShaderPassEnabled("ShadowCaster", false);
        mat.SetShaderPassEnabled("DepthOnly", false);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static GameObject Part(GameObject parent, string name, PrimitiveType type, Vector3 pos, Vector3 scale, Vector3 euler, Material mat)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent.transform, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        go.transform.localRotation = Quaternion.Euler(euler);
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    static Material Mat(string name, Color color, float metallic, float smoothness, Color? emission = null)
    {
        string path = $"Assets/Materials/{name}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            if (!AssetDatabase.IsValidFolder("Assets/Materials")) AssetDatabase.CreateFolder("Assets", "Materials");
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Metallic", metallic);
        mat.SetFloat("_Smoothness", smoothness);
        if (emission.HasValue)
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emission.Value);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
        EditorUtility.SetDirty(mat);
        return mat;
    }
}
