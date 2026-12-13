using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Each far leaf keeps its own orientation, scale, palette and view atlas inside one patch draw.
internal sealed class AztecRiverbankPatch
{
    internal sealed class Outline
    {
        internal readonly Vector2[] uv;
        internal readonly int[] triangles;
        internal readonly Vector4 frame;

        internal Outline(Mesh mesh)
        {
            uv = mesh.uv;
            triangles = mesh.triangles;
            var frames = new List<Vector4>();
            mesh.GetUVs(1, frames);
            frame = frames[0];
        }
    }

    private readonly List<Vector3> centres = new List<Vector3>();
    private readonly List<Vector2> atlas = new List<Vector2>();
    private readonly List<Vector3> across = new List<Vector3>();
    private readonly List<Vector3> up = new List<Vector3>();
    private readonly List<Vector3> front = new List<Vector3>();
    private readonly List<Color32> colors = new List<Color32>();
    private readonly List<int> triangles = new List<int>();
    private Bounds bounds;

    internal void Add(Outline card, Matrix4x4 local, Matrix4x4 world, Color32 color)
    {
        Vector3 centre = local.MultiplyPoint3x4(new Vector3(card.frame.x, card.frame.y, card.frame.z));
        Vector3 x = local.MultiplyVector(Vector3.right * card.frame.w);
        Vector3 y = local.MultiplyVector(Vector3.forward * card.frame.w);
        Vector3 z = local.MultiplyVector(Vector3.down * card.frame.w);
        // Bound even the corners of a rotated cutout under non-uniform planting scales.
        Vector3 span = new Vector3(
            new Vector3(x.x, y.x, z.x).magnitude,
            new Vector3(x.y, y.y, z.y).magnitude,
            new Vector3(x.z, y.z, z.z).magnitude) * 1.42f;
        var envelope = new Bounds(centre, span);
        if (centres.Count == 0) bounds = envelope;
        else bounds.Encapsulate(envelope);
        // Static batching may rebase POSITION into its owner's coordinate space.
        // World-space axes carried in UVs give identical lighting and facing in both cases.
        var worldX = world.MultiplyVector(Vector3.right * card.frame.w);
        var worldY = world.MultiplyVector(Vector3.forward * card.frame.w);
        var worldZ = world.MultiplyVector(Vector3.down * card.frame.w);
        int first = centres.Count;
        foreach (var coord in card.uv)
        {
            float v = coord.y - 2 * Mathf.Floor(coord.y * .5f + .001f);
            centres.Add(centre + x * (coord.x - 2.5f) + y * (v - .5f));
            atlas.Add(coord);
            across.Add(worldX);
            up.Add(worldY);
            front.Add(worldZ);
            colors.Add(color);
        }
        foreach (int index in card.triangles) triangles.Add(first + index);
    }

    // The colony meshes are separate 3x3, alpha-cut branch sprays. Keep all
    // thirteen branches, their tips and curved silhouettes. Two edge vertices
    // per row are enough to carry the branch texture on these road shoulders.
    internal static Mesh ShoulderMesh(Mesh mesh)
    {
        if (mesh.name != "Pepper understory Leaves" && mesh.name != "Fern understory Leaves") return mesh;
        var p = mesh.vertices;
        var n = mesh.normals;
        var uv = mesh.uv;
        var col = mesh.colors32;
        var tris = mesh.triangles;
        var parent = Enumerable.Range(0, p.Length).ToArray();
        int Root(int i) { while (parent[i] != i) i = parent[i]; return i; }
        for (int i = 0; i < tris.Length; i += 3)
        {
            int k = Root(tris[i]);
            parent[Root(tris[i + 1])] = k;
            parent[Root(tris[i + 2])] = k;
        }
        var pick = new List<int>();
        var faces = new List<int>();
        foreach (var spray in Enumerable.Range(0, p.Length).GroupBy(Root))
        {
            var rows = spray.GroupBy(i => uv[i].y).OrderBy(r => r.Key).ToArray();
            if (rows.Length != 3 || rows.Any(r => r.Count() != 3)) return mesh;
            int start = pick.Count;
            foreach (var row in rows)
            {
                var ordered = row.OrderBy(i => uv[i].x).ToArray();
                pick.Add(ordered[0]);
                pick.Add(ordered[2]);
            }
            for (int row = 0; row < 2; row++)
            {
                int k = start + row * 2;
                faces.AddRange(new[] { k, k + 1, k + 3, k, k + 3, k + 2 });
            }
        }
        var result = new Mesh { name = mesh.name + " (hill shoulder)" };
        result.vertices = pick.Select(i => p[i]).ToArray();
        result.normals = pick.Select(i => n[i]).ToArray();
        result.uv = pick.Select(i => uv[i]).ToArray();
        result.colors32 = pick.Select(i => col[i]).ToArray();
        result.SetTriangles(faces, 0);
        return result;
    }

    internal Mesh CreateMesh()
    {
        var mesh = new Mesh { name = "Riverbank distance patch" };
        mesh.SetVertices(centres);
        mesh.SetUVs(0, atlas);
        mesh.SetUVs(2, across);
        mesh.SetUVs(3, up);
        mesh.SetUVs(4, front);
        mesh.SetColors(colors);
        mesh.SetTriangles(triangles, 0, false);
        mesh.bounds = bounds;
        return mesh;
    }
}

