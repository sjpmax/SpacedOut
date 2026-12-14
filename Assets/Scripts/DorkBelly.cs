using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// DORK's glass belly: his thermal processor. Blue ice chunks sit inside and
/// slowly heat up to glowing orange, then melt away. The chamber stays empty
/// until the player collects ice or metal; each one drops in a chunk of
/// that kind to melt.
/// Put this on an empty "Chamber" object at the centre of the glass belly
/// (Spaced Out > Create DORK Placeholder does that for you).
/// </summary>
public class DorkBelly : MonoBehaviour
{
    public static DorkBelly Instance { get; private set; }

    [Header("Chamber size (metres, local to this object)")]
    public Vector3 halfSize = new Vector3(0.13f, 0.18f, 0.07f);

    [Header("Chunks")]
    [Tooltip("Chunks kept simmering even when nothing is being melted. 0 = empty until you collect ice or metal.")]
    public int keepSimmering = 0;
    [Tooltip("Most chunks in the chamber at once.")]
    public int maxChunks = 8;
    public Vector2 chunkSize = new Vector2(0.045f, 0.075f);
    [Tooltip("Seconds from cold to fully melted.")]
    public Vector2 heatSeconds = new Vector2(10f, 16f);
    [Tooltip("Optional. Leave empty to use a plain lit material.")]
    public Material chunkMaterial;

    [Header("Colours")]
    public Color iceColor = new Color(0.55f, 0.80f, 1.00f);
    public Color metalColor = new Color(0.55f, 0.57f, 0.60f);
    public Color hotColor = new Color(1.00f, 0.45f, 0.12f);
    [Tooltip("Emission strength when fully hot (HDR, feeds bloom).")]
    public float hotGlow = 3f;

    [Header("Glow light")]
    public float maxLightIntensity = 1.2f;
    public float lightRange = 0.9f;

    class Chunk
    {
        public Transform t;
        public Renderer r;
        public float heat;      // 0 cold .. 1 melted
        public float duration;
        public float size;
        public Vector3 spin;
        public Color cold;
    }

    public enum Kind { Ice, Metal }

    readonly List<Chunk> chunks = new List<Chunk>();
    MaterialPropertyBlock block;
    Light glow;

    void Awake()
    {
        Instance = this;
        block = new MaterialPropertyBlock();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Start()
    {
        if (chunkMaterial == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader != null)
            {
                chunkMaterial = new Material(shader) { name = "DORK_IceChunk (runtime)" };
                chunkMaterial.EnableKeyword("_EMISSION");
                chunkMaterial.SetFloat("_Smoothness", 0.85f);
                chunkMaterial.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
        }

        var lightGo = new GameObject("Belly Glow");
        lightGo.transform.SetParent(transform, false);
        glow = lightGo.AddComponent<Light>();
        glow.type = LightType.Point;
        glow.range = lightRange;
        glow.intensity = 0f;
        glow.shadows = LightShadows.None;

        // Stagger the starting heat so they don't all melt together.
        for (int i = 0; i < keepSimmering; i++)
            Spawn(Random.Range(0f, 0.7f), iceColor);
    }

    /// <summary>Drop a fresh, cold chunk in to melt.</summary>
    public void AddChunk(Kind kind = Kind.Ice)
    {
        if (chunks.Count >= maxChunks)
        {
            // Finish off the hottest one to make room.
            Chunk hottest = chunks[0];
            foreach (var c in chunks) if (c.heat > hottest.heat) hottest = c;
            Remove(hottest);
        }
        Spawn(0f, kind == Kind.Metal ? metalColor : iceColor);
    }

    void Spawn(float startHeat, Color cold)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "Ice Chunk";
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(
            Random.Range(-halfSize.x, halfSize.x) * 0.7f,
            Random.Range(-halfSize.y, halfSize.y) * 0.8f,
            Random.Range(-halfSize.z, halfSize.z) * 0.5f);
        go.transform.localRotation = Random.rotation;

        var c = new Chunk
        {
            t = go.transform,
            r = go.GetComponent<Renderer>(),
            heat = startHeat,
            duration = Random.Range(heatSeconds.x, heatSeconds.y),
            size = Random.Range(chunkSize.x, chunkSize.y),
            spin = Random.insideUnitSphere * 25f,
            cold = cold,
        };
        if (chunkMaterial != null) c.r.sharedMaterial = chunkMaterial;
        c.r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        chunks.Add(c);
        Apply(c);
    }

    void Remove(Chunk c)
    {
        chunks.Remove(c);
        if (c.t != null) Destroy(c.t.gameObject);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        float totalHeat = 0f;

        for (int i = chunks.Count - 1; i >= 0; i--)
        {
            var c = chunks[i];
            c.heat += dt / c.duration;
            if (c.heat >= 1f)
            {
                Remove(c);
                if (chunks.Count < keepSimmering) Spawn(0f, iceColor);
                continue;
            }

            // Hot chunks tumble a little faster and drift down as they soften.
            c.t.Rotate(c.spin * (0.3f + c.heat) * dt, Space.Self);
            Vector3 p = c.t.localPosition;
            p.y = Mathf.Max(-halfSize.y + c.size * 0.5f, p.y - 0.01f * dt);
            c.t.localPosition = p;

            Apply(c);
            totalHeat += c.heat;
        }

        if (glow != null)
        {
            float avg = chunks.Count > 0 ? totalHeat / chunks.Count : 0f;
            glow.color = Color.Lerp(iceColor, hotColor, avg);
            glow.intensity = chunks.Count > 0 ? maxLightIntensity * (0.25f + 0.75f * avg) : 0f;
        }
    }

    void Apply(Chunk c)
    {
        // Heats over the first 70%, then shrinks away (melting) over the last 30%.
        float warm = Mathf.Clamp01(c.heat / 0.7f);
        float melt = Mathf.Clamp01((c.heat - 0.7f) / 0.3f);
        c.t.localScale = Vector3.one * c.size * (1f - melt * 0.9f);

        Color baseCol = Color.Lerp(c.cold, hotColor, warm);
        Color emission = Color.Lerp(c.cold * 0.15f, hotColor * hotGlow, warm * warm);
        c.r.GetPropertyBlock(block);
        block.SetColor("_BaseColor", baseCol);
        block.SetColor("_EmissionColor", emission);
        c.r.SetPropertyBlock(block);
    }
}
