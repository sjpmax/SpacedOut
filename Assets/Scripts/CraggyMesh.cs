using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Lumpy, faceted nugget meshes (rounded overall, jagged up close), made in code.
/// A few variants are built once and shared, so this costs nothing per spawn.
/// Used for copper chunks: CraggyMesh.Apply(debris).
/// </summary>
public static class CraggyMesh
{
    const int Variants = 5;
    const int Subdivisions = 2;      // 320 faces: round enough, still chunky
    const float Lumpiness = 0.28f;   // big bumps
    const float Jaggedness = 0.07f;  // small sharp facets

    static readonly List<Mesh> cache = new List<Mesh>();

    /// <summary>Swap the debris' mesh for a random craggy nugget the same size as the old one.</summary>
    public static void Apply(GameObject debris)
    {
        var mf = debris.GetComponentInChildren<MeshFilter>();
        if (mf == null) return;

        float oldSize = mf.sharedMesh != null ? mf.sharedMesh.bounds.extents.magnitude / Mathf.Sqrt(3f) : 0.5f;
        var mesh = Get(Random.Range(0, Variants));
        mf.sharedMesh = mesh;
        // The nugget has radius ~1; scale the mesh object to match the old mesh's size.
        mf.transform.localScale = Vector3.Scale(mf.transform.localScale, Vector3.one * Mathf.Max(0.05f, oldSize));

        if (mf.TryGetComponent<MeshCollider>(out var mc)) { mc.sharedMesh = mesh; mc.convex = true; }
    }

    public static Mesh Get(int variant)
    {
        while (cache.Count < Variants) cache.Add(Build(cache.Count * 17 + 3));
        return cache[Mathf.Abs(variant) % Variants];
    }

    static Mesh Build(int seed)
    {
        var rng = new System.Random(seed);
        var offset = new Vector3((float)rng.NextDouble() * 100f, (float)rng.NextDouble() * 100f, (float)rng.NextDouble() * 100f);
        var stretch = new Vector3(1f + (float)rng.NextDouble() * 0.35f, 0.8f + (float)rng.NextDouble() * 0.2f, 1f);

        Icosphere(Subdivisions, out var verts, out var tris);

        // Push each shared vertex in or out by noise, so neighbouring faces stay joined.
        for (int i = 0; i < verts.Count; i++)
        {
            Vector3 d = verts[i];
            float big = Noise(d * 1.6f + offset) - 0.5f;
            float small = Noise(d * 5.5f + offset * 2f) - 0.5f;
            float r = 1f + big * 2f * Lumpiness + small * 2f * Jaggedness;
            verts[i] = Vector3.Scale(d * r, stretch);
        }

        // Unweld so every face is flat-shaded: that's what makes it read as rock, not a blob.
        var fv = new Vector3[tris.Count];
        var ft = new int[tris.Count];
        for (int i = 0; i < tris.Count; i += 3)
        {
            Vector3 a = verts[tris[i]], b = verts[tris[i + 1]], c = verts[tris[i + 2]];
            // Unity draws a face whose cross(b-a, c-a) points at the camera; make every face point out.
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c) < 0f) { var tmp = b; b = c; c = tmp; }
            fv[i] = a; fv[i + 1] = b; fv[i + 2] = c;
            ft[i] = i; ft[i + 1] = i + 1; ft[i + 2] = i + 2;
        }

        var mesh = new Mesh { name = "CraggyNugget_" + seed, vertices = fv, triangles = ft };
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        return mesh;
    }

    // Cheap 3D noise from three 2D Perlin slices, roughly 0..1.
    static float Noise(Vector3 p) =>
        (Mathf.PerlinNoise(p.x, p.y) + Mathf.PerlinNoise(p.y + 31.7f, p.z) + Mathf.PerlinNoise(p.z + 57.1f, p.x)) / 3f;

    static void Icosphere(int subdivisions, out List<Vector3> verts, out List<int> tris)
    {
        float t = (1f + Mathf.Sqrt(5f)) / 2f;
        verts = new List<Vector3>
        {
            new Vector3(-1,  t, 0), new Vector3( 1,  t, 0), new Vector3(-1, -t, 0), new Vector3( 1, -t, 0),
            new Vector3( 0, -1, t), new Vector3( 0,  1, t), new Vector3( 0, -1, -t), new Vector3( 0,  1, -t),
            new Vector3( t, 0, -1), new Vector3( t, 0,  1), new Vector3(-t, 0, -1), new Vector3(-t, 0,  1),
        };
        for (int i = 0; i < verts.Count; i++) verts[i] = verts[i].normalized;

        tris = new List<int>
        {
            0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11,
            1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
            3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9,
            4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1,
        };

        for (int s = 0; s < subdivisions; s++)
        {
            var mid = new Dictionary<long, int>();
            var next = new List<int>(tris.Count * 4);
            for (int i = 0; i < tris.Count; i += 3)
            {
                int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                int ab = Mid(a, b, verts, mid), bc = Mid(b, c, verts, mid), ca = Mid(c, a, verts, mid);
                next.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }
            tris = next;
        }
    }

    static int Mid(int a, int b, List<Vector3> verts, Dictionary<long, int> cache)
    {
        long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
        if (cache.TryGetValue(key, out int i)) return i;
        verts.Add(((verts[a] + verts[b]) * 0.5f).normalized);
        return cache[key] = verts.Count - 1;
    }
}
