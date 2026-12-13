using System.IO;
using UnityEditor.AssetImporters;
using UnityEngine;

// Per-vertex elevation above the same cross sections the water mesh was baked from.
// This data is only needed by the lower tiles of the two river-facing escarpments.
internal sealed class CanyonRiverStages
{
    const string Source = CanyonRiverImporter.Folder + "River stages.bytes";
    readonly Vector3[] left, right;
    readonly Vector2[] downstreamNormals;
    readonly float highest;

    internal CanyonRiverStages(AssetImportContext ctx)
    {
        ctx.DependsOnSourceAsset(Source);
        using (var data = new BinaryReader(File.OpenRead(Source)))
        {
            int count = data.ReadInt32();
            if (count < 2 || count > 256 || data.BaseStream.Length != 4 + count * 24)
                throw new InvalidDataException("Invalid canyon river cross sections.");
            left = new Vector3[count];
            right = new Vector3[count];
            downstreamNormals = new Vector2[count];
            highest = float.NegativeInfinity;
            for (int i = 0; i < count; i++)
            {
                left[i] = ReadPoint(data);
                right[i] = ReadPoint(data);
                highest = Mathf.Max(highest, left[i].y, right[i].y);
            }
        }
        for (int i = 0; i < left.Length; i++)
        {
            var width = XZ(right[i] - left[i]);
            var axis = new Vector2(-width.y, width.x).normalized;
            int k = Mathf.Min(i, left.Length - 2);
            var flow = XZ((left[k + 1] + right[k + 1]) - (left[k] + right[k]));
            downstreamNormals[i] = Vector2.Dot(axis, flow) < 0 ? -axis : axis;
        }
    }

    static Vector3 ReadPoint(BinaryReader data) => new Vector3(data.ReadSingle(), data.ReadSingle(), data.ReadSingle());
    static Vector2 XZ(Vector3 p) => new Vector2(p.x, p.z);

    internal void Apply(Mesh mesh, Vector3 origin)
    {
        if (origin.y + mesh.bounds.min.y > highest + 2) return;
        var vertices = mesh.vertices;
        var normals = mesh.normals;
        var wet = new Vector2[vertices.Length];
        for (int i = 0; i < wet.Length; i++)
            wet[i] = Sample(vertices[i] + origin, XZ(normals[i]).normalized);
        mesh.uv3 = wet;
    }

    Vector2 Sample(Vector3 p, Vector2 face)
    {
        var xz = XZ(p);
        for (int k = 0; k + 1 < left.Length; k++)
        {
            float start = Vector2.Dot(xz - XZ(left[k]), downstreamNormals[k]);
            float end = Vector2.Dot(xz - XZ(left[k+1]), downstreamNormals[k+1]);
            if (start < -.02f || end > .02f) continue;
            // Mitred cross sections are generally not parallel. Find the particular
            // interpolated section containing this vertex, even on the outside of a bend.
            float lo = 0, hi = 1;
            for (int j = 0; j < 10; j++)
            {
                float t = (lo + hi) * .5f;
                var a = Vector3.Lerp(left[k], left[k+1], t);
                var across = XZ(Vector3.Lerp(right[k], right[k+1], t) - a);
                var normal = new Vector2(-across.y, across.x);
                if (Vector2.Dot(normal, downstreamNormals[k]) < 0) normal = -normal;
                if (Vector2.Dot(xz - XZ(a), normal) > 0) lo = t; else hi = t;
            }
            float s = (lo + hi) * .5f;
            var edge = Vector3.Lerp(left[k], left[k+1], s);
            var other = Vector3.Lerp(right[k], right[k+1], s);
            var delta = XZ(other - edge);
            float u = Vector2.Dot(xz - XZ(edge), delta) / delta.sqrMagnitude;
            if (u < -.35f || u > 1.35f) continue;
            var direction = XZ(Vector3.LerpUnclamped(left[k+1],right[k+1],u) -
                               Vector3.LerpUnclamped(left[k],right[k],u)).normalized;
            float impact = Mathf.Clamp01(.46f - .55f * Vector2.Dot(face, direction));
            return new Vector2(p.y - Mathf.LerpUnclamped(edge.y,other.y,u), 1 + impact);
        }
        return new Vector2(8, 0);
    }
}
