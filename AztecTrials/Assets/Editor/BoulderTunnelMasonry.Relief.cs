using System;
using System.Collections.Generic;
using UnityEngine;

internal sealed partial class BoulderTunnelMasonry
{
    // Project the carving onto the triangles that actually carry the painting.
    // Interpolating the route itself here would leave a gap at curved sections.
    readonly List<WallChart> walls = new List<WallChart>();
    WallChart chart;

    sealed class WallChart
    {
        internal readonly int side;
        readonly List<(Corner a, Corner b, Corner c)> faces = new List<(Corner, Corner, Corner)>();

        internal WallChart(int side) { this.side = side; }
        internal void Add(Corner a, Corner b, Corner c) => faces.Add((a, b, c));

        internal Corner Project(Vector2 uv)
        {
            foreach (var (a, b, c) in faces)
            {
                Vector2 e = b.uv - a.uv, f = c.uv - a.uv, p = uv - a.uv;
                float det = e.x * f.y - e.y * f.x;
                if (Mathf.Abs(det) < 1e-10f) continue;
                float v = (p.x * f.y - p.y * f.x) / det, w = (e.x * p.y - e.y * p.x) / det;
                if (v < -.0001f || w < -.0001f || v + w > 1.0001f) continue;
                return new Corner {
                    uv = uv, point = a.point + (b.point - a.point) * v + (c.point - a.point) * w,
                    station = a.station + (b.station - a.station) * v + (c.station - a.station) * w
                };
            }
            throw new InvalidOperationException("Carved stone falls outside the wall at atlas UV " + uv.ToString("F5"));
        }
    }

    void AddCarving(WallChart wall, BoulderNookCarving carving)
    {
        var projected = new Dictionary<Vector2, (Corner surface, BoulderTunnelRoute.Frame frame)>();
        var indices = new int[carving.vertices.Count];
        for (int i = 0; i < indices.Length; i++)
        {
            var v = carving.vertices[i];
            var uv = BoulderNookCarving.AtlasUV(v.point);
            if (!projected.TryGetValue(uv, out var placement))
            {
                var surface = wall.Project(uv);
                placement = (surface, route.At(surface.station));
                projected.Add(uv, placement);
            }
            var corner = placement.surface;
            var inward = -wall.side * placement.frame.right;
            corner.point += inward * v.point.z;
            corner.uv = v.uv;
            var normal = placement.frame.forward * v.normal.x - Vector3.up * v.normal.y + inward * v.normal.z;
            indices[i] = visible.Skin(corner, route.BakedLight(corner.point, normal, corner.station,
                v.exposure, v.horizon, placement.frame.forward, inward));
        }
        for (int i = 0; i < carving.triangles.Count; i += 3)
        {
            visible.indices.Add(indices[carving.triangles[i]]);
            visible.indices.Add(indices[carving.triangles[i + (wall.side < 0 ? 1 : 2)]]);
            visible.indices.Add(indices[carving.triangles[i + (wall.side < 0 ? 2 : 1)]]);
        }
    }
}
