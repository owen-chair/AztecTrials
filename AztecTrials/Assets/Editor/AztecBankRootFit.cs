using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Fit the crowns to the finished, triangulated shoulder. The low points of
// hanging ferns and vines are leaf tips and must remain free to overhang it.
internal sealed class AztecBankRootFit
{
    const float Contact = .045f;
    readonly AztecJungleTerrain.GroundChart ground;
    readonly AztecJungleTerrain.GroundChart road;
    readonly Dictionary<Mesh, Vector3[]> sockets = new Dictionary<Mesh, Vector3[]>();
    readonly Dictionary<Mesh, AztecRiverbankPatch.Outline> outlines = AztecRiverbankLods.DistanceMeshes();
    readonly List<Vector3> roots = new List<Vector3>();
    static readonly float[] Steps = { .30f, .65f, 1.10f, 1.65f, 2.30f, 3.10f };

    internal AztecBankRootFit(Transform hill, Transform forest)
    {
        var surfaces = new List<AztecJungleTerrain.Source>();
        for (int i = 1; i <= 5; i++)
        {
            var name = AztecJungleTerrain.DriveMeshName(i);
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(AztecJungleCourse.Folder + name + ".asset");
            surfaces.Add(new AztecJungleTerrain.Source(hill.Find("split" + i + "_1"), mesh));
        }
        road = new AztecJungleTerrain.GroundChart(surfaces);
        var floors = forest.GetComponentsInChildren<MeshFilter>(true).Where(f => f.name == "Forest floor");
        var stone = hill.Find("rocks").GetComponentsInChildren<LODGroup>(true)
            .Where(g => g.transform.parent && g.transform.parent.name == "Limestone escarpment")
            .SelectMany(g => g.GetLODs().Take(1).SelectMany(l => l.renderers))
            .Where(r => r && r.sharedMaterial && r.sharedMaterial.name == "Weathered escarpment")
            .Select(r => r.GetComponent<MeshFilter>());
        foreach (var f in floors.Concat(stone).Where(f => f && f.sharedMesh))
            surfaces.Add(new AztecJungleTerrain.Source(f.transform, f.sharedMesh));
        ground = new AztecJungleTerrain.GroundChart(surfaces);
    }

    Vector3[] Sockets(Mesh mesh)
    {
        if (sockets.TryGetValue(mesh, out var points)) return points;
        var positions = mesh.vertices;
        var uv = mesh.uv;
        var anchors = new HashSet<Vector3>();
        // Centre of the basal row of each photographed spray in build_banks.py.
        // Each colony can have several crowns offset from its object pivot.
        const float baseV = 1f - (896 + 312 - 10) / 2048f;
        for (int i = 0; i < uv.Length; i++)
            if (Mathf.Abs(uv[i].y - baseV) < .0001f &&
                Mathf.Abs(Mathf.Repeat(uv[i].x * 4f, 1f) - .5f) < .0001f)
                anchors.Add(positions[i]);
        if (mesh.name == "Lip fern Leaves")
        {
            anchors.Add(new Vector3(-.83f, .12f, .045f));
            anchors.Add(new Vector3(.08f, .26f, .045f));
            anchors.Add(new Vector3(1.02f, .32f, .045f));
        }
        else if (mesh.name == "Trailing pepper Leaves")
            foreach (float x in new[] { -.91f, -.42f, .09f, .55f, .94f })
                anchors.Add(new Vector3(x, .47f, .045f));
        if (anchors.Count == 0) throw new InvalidDataException("No basal leaf sockets on " + mesh.name);
        return sockets[mesh] = anchors.ToArray();
    }

    static bool BankClump(Mesh mesh) =>
        mesh && (mesh.name == "Lip fern Leaves" || mesh.name == "Trailing pepper Leaves" ||
                 mesh.name == "Fern understory Leaves" || mesh.name == "Pepper understory Leaves");

    static Vector2 AwayFromLane(Vector3 position)
    {
        var p = new Vector2(position.x, position.z);
        Vector2 nearest = default;
        float best = float.PositiveInfinity;
        void Follow(Vector2[] route)
        {
            for (int i = 1; i < route.Length; i++)
            {
                var a = route[i - 1];
                var ab = route[i] - a;
                var delta = p - (a + ab * Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude));
                if (delta.sqrMagnitude >= best) continue;
                best = delta.sqrMagnitude;
                nearest = delta;
            }
        }
        Follow(AztecJunglePath.Knots);
        Follow(AztecJungleTerrain.ClimbCentreline);
        return nearest;
    }

    float GapAboveBank(Vector3 shift)
    {
        float gap = float.NegativeInfinity;
        foreach (var root in roots)
        {
            var p = root + shift;
            if (!ground.Sample(p.x, p.z, out var surface)) return float.PositiveInfinity;
            gap = Mathf.Max(gap, p.y - surface.p.y);
        }
        return gap;
    }

    Vector3 Offset(MeshFilter plant, Matrix4x4 toScene)
    {
        if (!BankClump(plant.sharedMesh) || !outlines.ContainsKey(plant.sharedMesh) ||
            plant.name.StartsWith("Ridge understory", StringComparison.Ordinal)) return Vector3.zero;
        var transform = toScene * plant.transform.localToWorldMatrix;
        var origin = transform.MultiplyPoint3x4(Vector3.zero);
        if (!road.Sample(origin.x, origin.z, out _)) return Vector3.zero;
        var inland = AwayFromLane(origin);
        if (inland.sqrMagnitude > 43f * 43f) return Vector3.zero;
        roots.Clear();
        foreach (var p in Sockets(plant.sharedMesh)) roots.Add(transform.MultiplyPoint3x4(p));
        // The first bend of a hanging stem should follow the shoulder. Leave the
        // entire outer half free. These supports sit below the natural leaf arch.
        if (plant.sharedMesh.name == "Lip fern Leaves" || plant.sharedMesh.name == "Trailing pepper Leaves")
            foreach (float x in new[] { -.72f, 0f, .72f })
                roots.Add(transform.MultiplyPoint3x4(new Vector3(x, -.24f, -.27f)));
        float gap = GapAboveBank(Vector3.zero);
        if (float.IsInfinity(gap) || gap <= Contact) return Vector3.zero;

        // Prefer a short move up the bank to dropping an overhang into the
        // driving lane. Keep the original elevation when the shelf supports it.
        var outward = new Vector3(inland.x, 0, inland.y).normalized;
        Vector3 best = Vector3.down * (gap + Contact);
        float cost = -best.y;
        for (int fan = -1; fan <= 1; fan++)
        {
            var dir = Quaternion.AngleAxis(fan * 38f, Vector3.up) * outward;
            foreach (float step in Steps)
            {
                if (step * .55f >= cost) break;
                var shift = dir * step;
                float drop = Mathf.Max(0, GapAboveBank(shift) + Contact);
                float candidate = drop + step * .55f;
                if (candidate >= cost) continue;
                cost = candidate;
                best = shift + Vector3.down * drop;
            }
        }
        return best;
    }

    internal int Fit(Transform patchRoot, Matrix4x4 toScene, bool sceneOverrides)
    {
        var changed = new HashSet<LODGroup>();
        int count = 0;
        foreach (var f in patchRoot.GetComponentsInChildren<MeshFilter>(false))
        {
            if (!f.sharedMesh || !outlines.ContainsKey(f.sharedMesh) || !f.GetComponent<MeshRenderer>().enabled) continue;
            var offset = Offset(f, toScene);
            if (offset == Vector3.zero) continue;
            var t = f.transform;
            if (sceneOverrides) Undo.RecordObject(t, "Ground bank foliage");
            t.position += toScene.inverse.MultiplyVector(offset);
            if (PrefabUtility.IsPartOfPrefabInstance(t)) PrefabUtility.RecordPrefabInstancePropertyModifications(t);
            var group = t.GetComponentInParent<LODGroup>();
            if (group) changed.Add(group);
            count++;
        }
        foreach (var g in changed) RefitOutline(g, sceneOverrides);
        return count;
    }

    void RefitOutline(LODGroup group, bool sceneOverrides)
    {
        var levels = group.GetLODs();
        if ((levels.Length != 2 && !AztecBankFronds.HasMid(levels)) || levels[levels.Length - 1].renderers.Length != 1) return;
        var far = levels[levels.Length - 1].renderers[0];
        if (!far || far.name != "Distant leaves") return;
        AztecBankFronds.Refresh(group);
        var filter = far.GetComponent<MeshFilter>();
        var old = filter.sharedMesh;
        var packed = new AztecRiverbankPatch();
        foreach (var r in levels[0].renderers)
        {
            if (!r || !r.enabled || !r.gameObject.activeSelf) continue;
            var card = outlines[r.GetComponent<MeshFilter>().sharedMesh];
            packed.Add(card, far.worldToLocalMatrix * r.localToWorldMatrix, r.localToWorldMatrix,
                r.sharedMaterial.GetColor("_Color"));
        }
        var mesh = packed.CreateMesh();
        var prefabFilter = sceneOverrides ? PrefabUtility.GetCorrespondingObjectFromSource(filter) : null;
        if (prefabFilter && old == prefabFilter.sharedMesh)
        {
            mesh.name = "Fitted " + old.name;
            Undo.RecordObject(filter, "Ground bank distance foliage");
            filter.sharedMesh = AztecJungleCourse.SaveMesh(mesh);
            PrefabUtility.RecordPrefabInstancePropertyModifications(filter);
        }
        else
        {
            mesh.name = old.name;
            AztecJungleCourse.UpdateMesh(old, mesh);
        }
        if (AssetDatabase.GetAssetPath(filter.sharedMesh) != AztecJungleCourse.Details)
            AssetDatabase.SaveAssetIfDirty(filter.sharedMesh);
    }
}
