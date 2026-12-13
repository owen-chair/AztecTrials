using System.Collections.Generic;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

// In the editable cockpit a digit is a row of disabled candidate renderers.
// Emit each distinct segment once and select the character in the vertex shader.
internal sealed class ThunderInstrumentBatch : IProcessSceneWithReport
{
    public int callbackOrder => -98;

    public void OnProcessScene(Scene scene, BuildReport report)
    {
        var faces = new Dictionary<Mesh, Mesh>();
        foreach (var root in scene.GetRootGameObjects())
        foreach (var group in root.GetComponentsInChildren<LODGroup>(true))
        {
            // The SDK can remove the UdonSharp proxy before the world build.
            if (group.name != "Thunder coachwork") continue;
            var panel = group.transform.Find("Truck cockpit controls/Instrument cluster");
            if (!panel) continue;
            var filter = panel.GetComponent<MeshFilter>();
            if (!filter || !filter.sharedMesh || filter.sharedMesh.name == "Thunder cab readout") continue;
            var print = filter.sharedMesh;
            if (!faces.TryGetValue(print, out var face))
                faces.Add(print, face = Bake(print, ThunderCabinSetup.CollectGlyphs(panel), panel));
            filter.sharedMesh = face;
        }
    }

    static Mesh Bake(Mesh print, MeshRenderer[] glyphs, Transform panel)
    {
        var positions = new List<Vector3>(print.vertices);
        var uv = new List<Vector2>(print.uv);
        var thresholds = new List<Vector2>(print.uv2);
        var colours = new List<Color32>(print.colors32);
        var segments = new List<Vector3>(new Vector3[positions.Count]);
        var indices = new List<int>(print.triangles);
        for (int slot = 0; slot < 18; slot++)
        {
            var seen = new Dictionary<(Vector3, Vector3, Vector3, Vector2, Vector2, Vector2), int>();
            for (int glyph = 0; glyph < 13; glyph++)
            {
                var renderer = glyphs[slot * 13 + glyph];
                if (!renderer) continue;
                // Work in panel space so distant trucks have identical sub-millimetre details.
                var local = Matrix4x4.identity;
                for (var t = renderer.transform; t != panel; t = t.parent)
                    local = Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale) * local;
                var part = renderer.GetComponent<MeshFilter>().sharedMesh;
                var points = part.vertices;
                for (int i = 0; i < points.Length; i++) points[i] = local.MultiplyPoint3x4(points[i]);
                var coords = part.uv;
                var triangles = part.triangles;
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                    var key = (points[a], points[b], points[c], coords[a], coords[b], coords[c]);
                    if (!seen.TryGetValue(key, out int start))
                    {
                        start = positions.Count;
                        seen.Add(key, start);
                        for (int k = 0; k < 3; k++)
                        {
                            int v = triangles[i + k];
                            indices.Add(positions.Count);
                            positions.Add(points[v]);
                            uv.Add(coords[v]);
                            thresholds.Add(Vector2.zero);
                            colours.Add(new Color32(0, 0, 0, 0));
                            segments.Add(new Vector3(slot + 1, 0, 0));
                        }
                    }
                    // Two bytes keep all 13 bits exact with half-precision mesh UVs.
                    var s = segments[start];
                    int bits = 1 << glyph;
                    s.y = (int)s.y | (bits & 255);
                    s.z = (int)s.z | (bits >> 8);
                    segments[start] = segments[start + 1] = segments[start + 2] = s;
                }
            }
        }
        var result = new Mesh { name = "Thunder cab readout" };
        result.SetVertices(positions);
        result.SetUVs(0, uv);
        result.SetUVs(1, thresholds);
        result.SetUVs(2, segments);
        result.SetColors(colours);
        result.SetTriangles(indices, 0);
        return result;
    }
}
