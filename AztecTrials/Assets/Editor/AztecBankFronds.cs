using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Intermediate bank LOD. The tiny atlas views are only useful beyond this range.
// Reuse the actual frond UVs, bend, orientation and light/shade assignment.
internal sealed class AztecBankFronds
{
    internal const string Label = "Bank fronds";
    readonly Material leaves;
    readonly Color baseTint;
    readonly Dictionary<Mesh, Form> forms = new Dictionary<Mesh, Form>();

    internal AztecBankFronds(Material material)
    {
        leaves = material;
        baseTint = material.GetColor("_Color");
    }

    sealed class Form
    {
        internal readonly Vector3[] p, normals;
        internal readonly Vector2[] uv;
        internal readonly Color32[] colors;
        internal readonly int[][] strips;

        internal Form(Mesh mesh)
        {
            p = mesh.vertices;
            normals = mesh.normals;
            uv = mesh.uv;
            colors = mesh.colors32;
            var parent = Enumerable.Range(0, p.Length).ToArray();
            int Root(int i) { while (i != parent[i]) i = parent[i]; return i; }
            var triangles = mesh.triangles;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int root = Root(triangles[i]);
                parent[Root(triangles[i+1])] = root;
                parent[Root(triangles[i+2])] = root;
            }

            // One connected island per blade. Ignore the thin tube stems and
            // keep the outside samples of the base, bend and tip.
            var blades = new List<int[]>();
            foreach (var island in Enumerable.Range(0, p.Length).GroupBy(Root))
            {
                var rows = island.GroupBy(i => uv[i].y).OrderBy(g => g.Key)
                    .Select(g => g.OrderBy(i => uv[i].x).ToArray()).ToArray();
                if (rows.Length < 2 || rows.Any(row => row.Length < 2 || row.Length > 5 ||
                    uv[row.Last()].x - uv[row.First()].x < .0001f)) continue;
                var samples = rows.Length > 3 || island.Count() >= 9
                    ? new[] { 0, rows.Length / 2, rows.Length - 1 } : new[] { 0, rows.Length - 1 };
                blades.Add(samples.SelectMany(j => new[] { rows[j].First(), rows[j].Last() }).ToArray());
            }
            int limit = mesh.name.StartsWith("Trailing pepper") ? 13 : 7;
            strips = blades.OrderByDescending(b => (p[b[0]] - p[b.Last()]).sqrMagnitude).Take(limit).ToArray();
            if (strips.Length == 0) throw new System.InvalidOperationException("No leaf strips in " + mesh.name);
        }
    }

    internal Mesh Pack(LODGroup group)
    {
        var pos = new List<Vector3>();
        var normal = new List<Vector3>();
        var uv = new List<Vector2>();
        var color = new List<Color32>();
        var tri = new List<int>();
        var toLocal = group.transform.worldToLocalMatrix;
        foreach (var r in group.GetLODs()[0].renderers)
        {
            if (!r || !r.enabled || !r.gameObject.activeSelf) continue;
            var mesh = r.GetComponent<MeshFilter>().sharedMesh;
            if (!forms.TryGetValue(mesh, out var form)) forms.Add(mesh, form = new Form(mesh));
            var local = toLocal * r.localToWorldMatrix;
            var n = local.inverse.transpose;
            var tint = r.sharedMaterial.GetColor("_Color");
            var ratio = new Color(tint.r/baseTint.r, tint.g/baseTint.g, tint.b/baseTint.b, 1);
            foreach (var strip in form.strips)
            {
                int start = pos.Count;
                foreach (int i in strip)
                {
                    pos.Add(local.MultiplyPoint3x4(form.p[i]));
                    normal.Add(n.MultiplyVector(form.normals[i]).normalized);
                    uv.Add(form.uv[i]);
                    color.Add((Color)form.colors[i] * ratio);
                }
                for (int k = start; k + 3 < pos.Count; k += 2)
                {
                    tri.Add(k); tri.Add(k+1); tri.Add(k+3);
                    tri.Add(k); tri.Add(k+3); tri.Add(k+2);
                }
            }
        }
        if (pos.Count == 0) return null;
        var result = new Mesh { name = group.name + " fronds" };
        result.SetVertices(pos);
        result.SetNormals(normal);
        result.SetUVs(0, uv);
        result.SetColors(color);
        result.SetTriangles(tri, 0);
        return result;
    }

    internal MeshRenderer Insert(LODGroup group, Mesh mesh)
    {
        var levels = group.GetLODs();
        var source = levels[1].renderers[0];
        var child = AztecJungleForest.Child(group.transform, Label);
        child.gameObject.layer = source.gameObject.layer;
        child.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mid = child.gameObject.AddComponent<MeshRenderer>();
        mid.sharedMaterial = leaves;
        AztecJungleForest.Cheap(mid);
        mid.allowOcclusionWhenDynamic = source.allowOcclusionWhenDynamic;
        var s = group.transform.lossyScale;
        float diameter = group.size * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
        float near = levels[0].screenRelativeTransitionHeight;
        float far = levels[1].screenRelativeTransitionHeight;
        // Extend silhouette detail by about 18 m at 90 degrees and LOD bias 2.
        float cut = Mathf.Clamp(diameter / (diameter / near + 18f), far + .001f, near - .001f);
        Set(group, new[] { levels[0], new LOD(cut, new Renderer[] { mid }), levels[1] });
        return mid;
    }

    internal static bool HasMid(LOD[] levels) => levels.Length == 3 && levels[1].renderers.Length == 1 &&
        levels[1].renderers[0] && levels[1].renderers[0].name == Label;

    // Keep the authored view in sync with the existing shade and grounding tools.
    internal static void Refresh(LODGroup group)
    {
        var levels = group.GetLODs();
        if (!HasMid(levels)) return;
        var renderer = levels[1].renderers[0];
        var filter = renderer.GetComponent<MeshFilter>();
        var mesh = new AztecBankFronds(renderer.sharedMaterial).Pack(group);
        renderer.enabled = mesh != null;
        if (!mesh) return;
        var source = PrefabUtility.GetCorrespondingObjectFromSource(filter);
        if (source && source.sharedMesh == filter.sharedMesh)
        {
            mesh.name = "Fitted fronds " + levels[2].renderers[0].GetComponent<MeshFilter>().sharedMesh.name.Replace('/', '-');
            Undo.RecordObject(filter, "Fit bank fronds");
            filter.sharedMesh = AztecJungleCourse.SaveMesh(mesh);
            PrefabUtility.RecordPrefabInstancePropertyModifications(filter);
        }
        else
        {
            Undo.RegisterCompleteObjectUndo(filter.sharedMesh, "Update bank fronds");
            AztecJungleCourse.UpdateMesh(filter.sharedMesh, mesh);
        }
        AssetDatabase.SaveAssetIfDirty(filter.sharedMesh);
    }

    // Regenerate on the export copy after the lip and back bank are split.
    internal static void RemovePreview(Transform river)
    {
        if (!river) return;
        foreach (var group in river.GetComponentsInChildren<LODGroup>(true))
        {
            var levels = group.GetLODs();
            if (!HasMid(levels)) continue;
            Set(group, new[] { levels[0], levels[2] });
            Object.DestroyImmediate(levels[1].renderers[0].gameObject);
        }
    }

    static void Set(LODGroup group, LOD[] levels)
    {
        var size = group.size;
        var pivot = group.localReferencePoint;
        group.SetLODs(levels);
        group.localReferencePoint = pivot;
        group.size = size;
    }
}
