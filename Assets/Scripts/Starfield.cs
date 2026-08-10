using UnityEngine;

public class Starfield : MonoBehaviour
{
    [System.Serializable]
    public class Layer
    {
        public string name = "Far";
        public int starCount = 300;
        public float depthZ = 800f;
        public float spreadX = 800f;
        public float spreadY = 500f;
        public float speedMultiplier = 0.05f;
        public float pointSize = 1.5f;
        public Color color = Color.white;
        public float recycleBackZ = -80f;
        public float recycleFrontZ = 500f;

        [HideInInspector] public Mesh mesh;
        [HideInInspector] public Vector3[] centers;
        [HideInInspector] public Vector3[] vertices;
        [HideInInspector] public GameObject go;
    }

    public Layer[] layers = new Layer[]
    {
        new Layer { name = "Far",  starCount = 300, depthZ = 800f, spreadX = 900f, spreadY = 550f, speedMultiplier = 0.05f, pointSize = 1.2f },
        new Layer { name = "Mid",  starCount = 200, depthZ = 400f, spreadX = 500f, spreadY = 350f, speedMultiplier = 0.20f, pointSize = 1.6f },
        new Layer { name = "Near", starCount = 100, depthZ = 150f, spreadX = 300f, spreadY = 220f, speedMultiplier = 0.50f, pointSize = 2.0f }
    };

    [Header("Star tint palette (per-star color picked randomly)")]
    public Color[] palette = new Color[]
    {
        new Color(0.72f, 0.82f, 1.00f),  // pale blue
        new Color(0.55f, 0.70f, 1.00f),  // sky blue
        new Color(0.40f, 0.55f, 0.95f),  // deep blue
        new Color(0.78f, 0.68f, 1.00f),  // pale violet
        new Color(0.65f, 0.50f, 0.95f),  // medium purple
        new Color(0.50f, 0.35f, 0.85f),  // deep purple
        new Color(0.90f, 0.82f, 1.00f),  // near-white lilac
        new Color(1.00f, 1.00f, 1.00f),  // pure white accent
    };

    void Start()
    {
        for (int i = 0; i < layers.Length; i++)
        {
            BuildLayer(layers[i]);
        }
    }

    void BuildLayer(Layer layer)
    {
        layer.go = new GameObject($"StarLayer_{layer.name}");
        layer.go.transform.SetParent(transform, false);

        int quadCount = layer.starCount;
        int vertCount = quadCount * 4;
        int triCount = quadCount * 6;

        layer.centers = new Vector3[quadCount];
        layer.vertices = new Vector3[vertCount];
        Color[] colors = new Color[vertCount];
        Vector2[] uvs = new Vector2[vertCount];
        int[] tris = new int[triCount];

        float halfSize = layer.pointSize * 0.5f;

        for (int i = 0; i < quadCount; i++)
        {
            Vector3 center = RandomStarCenter(layer);
            layer.centers[i] = center;

            int v = i * 4;
            layer.vertices[v + 0] = center + new Vector3(-halfSize, -halfSize, 0);
            layer.vertices[v + 1] = center + new Vector3(-halfSize,  halfSize, 0);
            layer.vertices[v + 2] = center + new Vector3( halfSize,  halfSize, 0);
            layer.vertices[v + 3] = center + new Vector3( halfSize, -halfSize, 0);

            Color tint = palette != null && palette.Length > 0 ? palette[Random.Range(0, palette.Length)] : layer.color;
            // Slight brightness variance so the field looks less uniform.
            float brightness = Random.Range(0.7f, 1.1f);
            tint = new Color(tint.r * brightness, tint.g * brightness, tint.b * brightness, 1f);
            colors[v + 0] = colors[v + 1] = colors[v + 2] = colors[v + 3] = tint;

            uvs[v + 0] = new Vector2(0, 0);
            uvs[v + 1] = new Vector2(0, 1);
            uvs[v + 2] = new Vector2(1, 1);
            uvs[v + 3] = new Vector2(1, 0);

            int t = i * 6;
            tris[t + 0] = v + 0;
            tris[t + 1] = v + 1;
            tris[t + 2] = v + 2;
            tris[t + 3] = v + 0;
            tris[t + 4] = v + 2;
            tris[t + 5] = v + 3;
        }

        layer.mesh = new Mesh();
        layer.mesh.name = $"StarMesh_{layer.name}";
        layer.mesh.indexFormat = vertCount > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        layer.mesh.vertices = layer.vertices;
        layer.mesh.colors = colors;
        layer.mesh.uv = uvs;
        layer.mesh.triangles = tris;
        layer.mesh.bounds = new Bounds(new Vector3(0, 0, layer.depthZ), new Vector3(layer.spreadX * 4f, layer.spreadY * 4f, (layer.recycleFrontZ - layer.recycleBackZ) * 2f));

        var mf = layer.go.AddComponent<MeshFilter>();
        mf.mesh = layer.mesh;

        var mr = layer.go.AddComponent<MeshRenderer>();
        // Sprites/Default respects vertex colors — needed so per-star palette
        // picks actually render. Unlit/Color ignores vertex color.
        var shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Unlit/Color");
        var mat = new Material(shader);
        mat.color = Color.white;
        mr.material = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
    }

    Vector3 RandomStarCenter(Layer layer)
    {
        float x = Random.Range(-layer.spreadX, layer.spreadX);
        float y = Random.Range(-layer.spreadY, layer.spreadY);
        float z = layer.depthZ + Random.Range(layer.recycleBackZ, layer.recycleFrontZ);
        return new Vector3(x, y, z);
    }

    void Update()
    {
        if (WorldScroller.Instance == null) return;
        float baseSpeed = WorldScroller.Instance.travelSpeed;
        float dt = Time.deltaTime;

        for (int i = 0; i < layers.Length; i++)
        {
            var layer = layers[i];
            if (layer.mesh == null) continue;

            float delta = -baseSpeed * layer.speedMultiplier * dt;
            float halfSize = layer.pointSize * 0.5f;

            for (int s = 0; s < layer.centers.Length; s++)
            {
                Vector3 c = layer.centers[s];
                c.z += delta;

                float localZ = c.z - layer.depthZ;
                if (localZ < layer.recycleBackZ)
                {
                    c.x = Random.Range(-layer.spreadX, layer.spreadX);
                    c.y = Random.Range(-layer.spreadY, layer.spreadY);
                    c.z = layer.depthZ + layer.recycleFrontZ;
                }
                layer.centers[s] = c;

                int v = s * 4;
                layer.vertices[v + 0] = c + new Vector3(-halfSize, -halfSize, 0);
                layer.vertices[v + 1] = c + new Vector3(-halfSize,  halfSize, 0);
                layer.vertices[v + 2] = c + new Vector3( halfSize,  halfSize, 0);
                layer.vertices[v + 3] = c + new Vector3( halfSize, -halfSize, 0);
            }
            layer.mesh.vertices = layer.vertices;
        }
    }
}
