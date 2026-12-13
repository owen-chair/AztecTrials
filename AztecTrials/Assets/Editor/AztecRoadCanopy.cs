using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

// A staggered row on each bank. Only the crowns meet above the channel.
// The nested placements use the same instanced materials and LOD meshes as Tree 1.
internal static class AztecRoadCanopy
{
    const string Folder = AztecRiverbankImport.Trees + "tree1/";
    const string GroupName = "Road canopy";
    // Centre of the buttresses at soil level in ArtSource/Tree1/crown.py.
    static readonly Vector3 Foot = new Vector3(-.102f, 0, -.139f);

    internal static void Fit(Transform root, AztecJunglePath path, AztecJungleTerrain terrain)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "tree_lod0.prefab");
        var shade = AssetDatabase.LoadAssetAtPath<Material>(Folder + "tree_leaves_lod0_material_shade.mat");
        if (!prefab || !shade) throw new InvalidOperationException("Missing the Tree 1 roadside canopy assets.");
        var near = prefab.GetComponent<LODGroup>().GetLODs()[0].renderers[0];
        var sunlight = near.sharedMaterial;
        var nearMesh = near.GetComponent<MeshFilter>().sharedMesh;
        var vertices = nearMesh.vertices;
        var buriedRim = vertices.Where(v => v.y < -.14f).ToArray();
        var crown = vertices.Where(v => v.y > .40f).ToArray();

        var retained = new HashSet<Transform>();
        var feet = new List<Vector3>();
        var lane = new List<Vector3>();
        for (float s = 0; s <= path.Length; s += 2)
        {
            lane.Add(path.At(s, -7, 0));
            lane.Add(path.At(s, 0, 0));
            lane.Add(path.At(s, 7, 0));
        }
        var random = new System.Random(53812);
        float Range(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
        for (int side = -1; side <= 1; side += 2)
        {
            int ordinal = 0;
            for (float s = side < 0 ? 67 : 79; s < path.Length - 55; s += Range(17.2f, 24.5f))
            {
                ordinal++;
                if (!BankFoot(path, terrain, lane, feet, s, side, Range(4.5f, 7.8f), out var foot, out float offset)) continue;
                var centre = path.At(s, 0, foot.y);
                var inward = (Quaternion.AngleAxis(Range(-22, 22), Vector3.up) * (centre - foot)).normalized;
                float lean = Range(10, 21);
                float height = Range(15.0f, 19.0f);
                float reach = offset + Range(5.0f, 9.0f);
                float radius = .91f * Mathf.Clamp((reach - 1.18f * height * Mathf.Sin(lean * Mathf.Deg2Rad))
                    / (.89f * Mathf.Cos(lean * Mathf.Deg2Rad)), 16f, 30f);
                var scale = new Vector3(radius, height, radius * Range(.92f, 1.08f));
                var rotation = Quaternion.AngleAxis(lean, Vector3.Cross(Vector3.up, inward)) * Quaternion.Euler(0, Range(0, 360), 0);
                var origin = foot - rotation * Vector3.Scale(Foot, scale);
                float sink = 0;
                foreach (var v in buriedRim)
                {
                    var p = origin + rotation * Vector3.Scale(v, scale);
                    if (terrain.GroundAt(p, out float soil))
                        sink = Mathf.Max(sink, p.y - soil + .24f);
                }
                origin.y -= sink;
                // A wide, leaning crown can put its lowest spray several metres below
                // its fork. Grow the bole as needed while keeping the planted foot fixed.
                float headroom = ClearanceHeight(path, terrain, s);
                float up = (rotation * Vector3.up).y;
                float stretch = 0;
                foreach (var v in crown)
                {
                    float y = origin.y + (rotation * Vector3.Scale(v, scale)).y;
                    stretch = Mathf.Max(stretch, (headroom - y) / (up * v.y));
                }
                scale.y += stretch;
                // Include the lean and full crown when protecting the original western vista.
                if (origin.y + 2.12f * scale.y > AztecJunglePath.VistaCeiling(origin, radius * 1.35f + scale.y * .55f)) continue;
                feet.Add(new Vector3(foot.x, 0, foot.z));
                int sector = Mathf.FloorToInt(s / AztecJungleForest.Tile);
                var area = root.Find(AztecJungleForest.Area(sector));
                if (!area) throw new InvalidOperationException("Missing bank sector " + sector);
                var grove = area.Find(GroupName);
                if (!grove) grove = AztecJungleForest.Child(area, GroupName);
                var name = (side < 0 ? "Right bank " : "Left bank ") + ordinal.ToString("D2");
                var tree = grove.Find(name);
                if (!tree) tree = ((GameObject)PrefabUtility.InstantiatePrefab(prefab, grove)).transform;
                tree.name = name;
                tree.localPosition = origin;
                tree.localRotation = rotation;
                tree.localScale = scale;
                PrefabUtility.RecordPrefabInstancePropertyModifications(tree.gameObject);
                PrefabUtility.RecordPrefabInstancePropertyModifications(tree);
                retained.Add(tree);

                var lod = tree.GetComponent<LODGroup>();
                var levels = lod.GetLODs();
                levels[0].screenRelativeTransitionHeight = .78f;
                levels[1].screenRelativeTransitionHeight = .23f;
                lod.SetLODs(levels);
                // SetLODs recalculates the bounds. Size the transitions to the leafy
                // half of the tree's height, independent of its spread over the road.
                lod.size = .55f * nearMesh.bounds.size.y * scale.y / Mathf.Max(scale.y, Mathf.Max(scale.x, scale.z));
                PrefabUtility.RecordPrefabInstancePropertyModifications(lod);
                var material = random.NextDouble() < .28 ? shade : sunlight;
                for (int i = 0; i < levels.Length; i++)
                    foreach (var renderer in levels[i].renderers)
                    {
                        renderer.sharedMaterial = material;
                        PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                    }
            }
        }
        foreach (Transform area in root)
        {
            var grove = area.Find(GroupName);
            if (!grove) continue;
            foreach (var retired in grove.Cast<Transform>().Where(t => !retained.Contains(t)).ToArray())
                UnityEngine.Object.DestroyImmediate(retired.gameObject);
            if (grove.childCount == 0) UnityEngine.Object.DestroyImmediate(grove.gameObject);
        }
    }

    static float ClearanceHeight(AztecJunglePath path, AztecJungleTerrain terrain, float station)
    {
        float highest = float.NegativeInfinity;
        for (int along = -20; along <= 20; along += 5)
            for (int across = -7; across <= 7; across += 7)
                if (terrain.GroundAt(path.At(station + along, across, 0), out float road))
                    highest = Mathf.Max(highest, road);
        return highest + 6.8f;
    }

    static bool BankFoot(AztecJunglePath path, AztecJungleTerrain terrain, List<Vector3> lane,
        List<Vector3> planted, float s, int side,
        float setback, out Vector3 foot, out float offset)
    {
        // Survey the actual rebuilt river triangles. The gravel width changes on both
        // sides at bends, so a fixed offset would occasionally put roots in the lane.
        float crest = 74.3f + path.Lift(s);
        for (float d = 6; d < 42; d += .7f)
        {
            var lip = path.At(s, side * d, 0);
            if (!terrain.GroundAt(lip, out float y) || y < crest) continue;
            offset = d + setback;
            var point = path.At(s, side * offset, 0);
            // At the tightest bend a bank section can project back towards another
            // part of the channel. Give the buttresses room there too.
            if (lane.Any(edge => (edge - point).sqrMagnitude < 11 * 11) ||
                planted.Any(other => (other - point).sqrMagnitude < 12 * 12)) continue;
            if (!terrain.GroundAt(point, out float soil)) soil = terrain.ForestHeight(s, side * offset);
            if (soil < crest - 1) continue;
            // Some native banks have an undercut beneath the lip. Seat the whole
            // buttress inside the shelf, including its two shoulders around bends.
            var inward = (path.At(s, 0, 0) - point).normalized;
            var tangent = Vector3.Cross(inward, Vector3.up);
            bool supported = true;
            for (int shoulder = -1; shoulder <= 1; shoulder++)
            {
                var toe = point + inward * (shoulder == 0 ? 7.6f : 5.6f) + tangent * (shoulder * 4.2f);
                if (terrain.GroundAt(toe, out float rim) && rim < soil - 1.1f) { supported = false; break; }
            }
            if (!supported) continue;
            foot = point;
            foot.y = soil - .26f;
            return true;
        }
        foot = default;
        offset = 0;
        return false;
    }
}
