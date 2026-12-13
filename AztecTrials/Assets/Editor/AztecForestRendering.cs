using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Runs on the Play Mode / export copy. The source population stays editable
// and keeps its original material references for the canopy and shade tools.
internal static class AztecForestRendering
{
    internal static void Prepare(GameObject[] roots, Dictionary<Mesh, AztecRiverbankPatch.Outline> outlines)
    {
        var hill = roots.FirstOrDefault(r => r.name == "start hill");
        var river = hill ? hill.transform.Find(AztecJungleForest.Root) : null;
        if (!river) return;

        foreach (var group in river.GetComponentsInChildren<LODGroup>(true))
            FitGroup(group, outlines);

        var fronds = new AztecBankFronds(AssetDatabase.LoadAssetAtPath<Material>(AztecRiverbankImport.Art + "Bank Leaves.mat"));
        foreach (var group in river.GetComponentsInChildren<LODGroup>(true))
        {
            var levels = group.GetLODs();
            if (levels.Length != 2 || levels[1].renderers.Length != 1) continue;
            var card = levels[1].renderers[0];
            if (!card || card.name != "Distant leaves" || !card.enabled) continue;
            var mesh = fronds.Pack(group);
            if (mesh) fronds.Insert(group, mesh);
        }
        OrderCutouts(roots);

        // Only unique meshes. Static batching preserves per-patch culling,
        // native LODs and the independent OcclusionManager switches. Packed
        // plant axes are already in world space in UV2-4. Repeated plant and
        // tree meshes keep GPU instancing instead of duplicating their data.
        var mirrored = new Dictionary<Mesh, Mesh>();
        var unique = new List<GameObject>();
        foreach (var r in river.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (!r.enabled || r.isPartOfStaticBatch) continue;
            if (r.localToWorldMatrix.determinant < 0 && r.transform.childCount == 0 &&
                r.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh && outlines.ContainsKey(f.sharedMesh))
            {
                MirrorPlant(f, mirrored);
                continue;
            }
            if (r.name == "Forest interior") AddThicketLevel(r, unique);
            else if (r.name != AztecBankFronds.Label && r.name != "Distant leaves" && r.name != "Forest floor" && !r.name.StartsWith("Grove ")) continue;
            unique.Add(r.gameObject);
        }
        if (unique.Count > 1) StaticBatchingUtility.Combine(unique.ToArray(), river.gameObject);
    }

    // Alternate bends mirror the planting stamp. Mixing positive and
    // negative transforms breaks instanced draws even with two-sided leaves.
    // After packing the distance views, reflect each shared leaf mesh once.
    static void MirrorPlant(MeshFilter filter, Dictionary<Mesh, Mesh> cache)
    {
        var mesh = filter.sharedMesh;
        if (!cache.TryGetValue(mesh, out var flipped))
        {
            var p = mesh.vertices;
            var n = mesh.normals;
            var t = mesh.triangles;
            for (int i = 0; i < p.Length; ++i)
            {
                p[i].x = -p[i].x;
                n[i].x = -n[i].x;
            }
            for (int i = 0; i < t.Length; i += 3)
                (t[i], t[i + 1]) = (t[i + 1], t[i]);
            flipped = new Mesh { name = mesh.name + " mirrored", vertices = p, normals = n,
                                 uv = mesh.uv, colors32 = mesh.colors32, triangles = t };
            cache.Add(mesh, flipped);
        }
        var scale = filter.transform.localScale;
        scale.x = -scale.x;
        filter.transform.localScale = scale;
        filter.sharedMesh = flipped;
    }

    // Separate opaque cutout queues keep depth sorting from interleaving
    // the light and shade variants repeatedly. Near plants precede the skyline.
    static void OrderCutouts(GameObject[] roots)
    {
        const string trees = AztecRiverbankImport.Trees;
        const string bank = AztecRiverbankImport.Art;
        var palette = new Dictionary<Material, Material>();
        void Order(string file, int queue)
        {
            var source = AssetDatabase.LoadAssetAtPath<Material>(file + ".mat");
            if (source) palette.Add(source, new Material(source) { name = source.name, renderQueue = queue });
        }
        Order(bank + "Bank Leaves", 2451);
        Order(bank + "Bank Leaves_shade", 2452);
        Order(trees + "tree1/tree_leaves_lod0_material", 2453);
        Order(trees + "tree1/tree_leaves_lod0_material_shade", 2454);
        Order(trees + "palm1/Palm Canopy", 2455);
        Order(trees + "palm1/Palm Canopy_shade", 2456);
        Order(bank + "Distant Bank", 2457);
        Order(AztecJungleCourse.Folder + "Forest interior", 2458);
        foreach (var root in roots)
        {
            if (root.name != "start hill" && root.name != "temple canyon") continue;
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var source = renderer.sharedMaterial;
                if (source && palette.TryGetValue(source, out var sorted)) renderer.sharedMaterial = sorted;
            }
        }
    }

    // At 90 degrees vertical FOV and the project's LOD bias of 2, the
    // transition height is world diameter / distance. Unity still adjusts
    // for the player's actual projection and quality settings.
    static void FitGroup(LODGroup group, Dictionary<Mesh, AztecRiverbankPatch.Outline> outlines)
    {
        var levels = group.GetLODs();
        if (levels.Length == 0 || levels[0].renderers.Length == 0) return;
        var first = levels[0].renderers[0];
        if (!first || !first.sharedMaterial) return;
        var s = group.transform.lossyScale;
        float diameter = group.size * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
        if (levels.Length == 2 && levels[1].renderers.Length == 1 &&
            levels[1].renderers[0] && levels[1].renderers[0].name == "Distant leaves")
        {
            SplitLip(group, levels, outlines, diameter);
            return;
        }

        void Limit(int i, float metres)
        {
            float ceiling = i == 0 ? .99f : .95f * levels[i - 1].screenRelativeTransitionHeight;
            float threshold = Mathf.Min(ceiling, diameter / metres);
            levels[i].screenRelativeTransitionHeight = Mathf.Max(levels[i].screenRelativeTransitionHeight, threshold);
        }

        if (levels.Length == 1 && group.name.StartsWith("Grove "))
        {
            // These wide strips fill the view straight down the first bend.
            Limit(0, 600f);
        }
        else if (first.sharedMaterial.shader.name == "Aztec/Jungle Tree Canopy")
        {
            if (first.sharedMaterial.IsKeywordEnabled("PALM_CROWN_VIEWS"))
            {
                if (levels.Length != 4) return;
                Limit(0, 46f);
                Limit(1, 75f);
                Limit(2, 108f);
            }
            else
            {
                // Background trees start at the bough mesh. Keep the
                // additional close branch level on roadside trees intact.
                if (levels.Length != 3 && levels.Length != 4) return;
                Limit(levels.Length - 3, 82f);
                Limit(levels.Length - 2, 136f);
            }
        }
        else return;
        SetLevels(group, levels);
    }

    static void SetLevels(LODGroup group, LOD[] levels)
    {
        var size = group.size;
        var pivot = group.localReferencePoint;
        group.SetLODs(levels);
        group.localReferencePoint = pivot;
        group.size = size;
    }

    static MeshRenderer AddLayer(Transform parent, string name, Mesh mesh, Renderer source)
    {
        var t = AztecJungleForest.Child(parent, name);
        t.gameObject.layer = source.gameObject.layer;
        t.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = t.gameObject.AddComponent<MeshRenderer>();
        r.sharedMaterial = source.sharedMaterial;
        AztecJungleForest.Cheap(r);
        return r;
    }

    static void AddThicketLevel(MeshRenderer r, List<GameObject> unique)
    {
        if (r.GetComponent<LODGroup>() || !r.TryGetComponent<MeshFilter>(out var filter)) return;
        var mesh = AztecForestInterior.DistantThicket(filter.sharedMesh);
        if (!mesh) return;
        var far = AddLayer(r.transform, "Thicket profile", mesh, r);
        unique.Add(far.gameObject);
        var lod = r.gameObject.AddComponent<LODGroup>();
        lod.SetLODs(new[] { new LOD(.5f, new Renderer[] { r }), new LOD(0, new Renderer[] { far }) });
        lod.localReferencePoint = Vector3.zero;
        lod.size = .5f * 108f;
    }

    // Trailing plants can be 10+ metres closer than the patch centre.
    // Retain their 3D fronds and the nearest understory without promoting
    // the entire hillside. Each plant still has exactly one distant card.
    static bool IsLip(Renderer plant) => plant && (plant.name == "Lip fern" || plant.name == "Trailing pepper");

    static void SplitLip(LODGroup group, LOD[] levels,
        Dictionary<Mesh, AztecRiverbankPatch.Outline> outlines, float diameter)
    {
        var far = levels[1].renderers[0];
        var filter = far.GetComponent<MeshFilter>();
        if (!filter || !filter.sharedMesh || AssetDatabase.GetAssetPath(filter.sharedMesh) != AztecJungleCourse.Details) return;
        var front = levels[0].renderers.Where(IsLip).ToArray();
        if (front.Length == 0) return;
        var centre = front.Aggregate(Vector3.zero, (v, r) => v + r.bounds.center) / front.Length;
        var bank = new List<Renderer>();
        var lip = new List<Renderer>();
        var rearCards = new AztecRiverbankPatch();
        var lipCards = new AztecRiverbankPatch();
        var toLocal = group.transform.worldToLocalMatrix;
        foreach (var plant in levels[0].renderers)
        {
            if (!plant || plant.transform.parent != group.transform || !plant.sharedMaterial ||
                !plant.TryGetComponent<MeshFilter>(out var f) || !f.sharedMesh ||
                !outlines.TryGetValue(f.sharedMesh, out var outline)) return;
            bool understory = plant.name == "Fern understory" || plant.name == "Pepper understory";
            bool edge = IsLip(plant) || (understory && (plant.bounds.center - centre).sqrMagnitude < 8f * 8f);
            (edge ? lip : bank).Add(plant);
            var world = plant.transform.localToWorldMatrix;
            (edge ? lipCards : rearCards).Add(outline, toLocal * world, world, plant.sharedMaterial.GetColor("_Color"));
        }
        if (bank.Count == 0) return;
        filter.sharedMesh = rearCards.CreateMesh();
        levels[0].renderers = bank.ToArray();
        // Release the old group before binding renderers to the new one.
        SetLevels(group, levels);
        var edgeRoot = AztecJungleForest.Child(group.transform, "Bank edge");
        edgeRoot.gameObject.layer = group.gameObject.layer;
        foreach (var r in lip) r.transform.SetParent(edgeRoot, false);
        var edgeCards = AddLayer(edgeRoot, "Distant leaves", lipCards.CreateMesh(), far);
        var lod = edgeRoot.gameObject.AddComponent<LODGroup>();
        float transition = Mathf.Min(levels[0].screenRelativeTransitionHeight, diameter / 25f);
        lod.SetLODs(new[] { new LOD(transition, lip.ToArray()),
                             new LOD(levels[1].screenRelativeTransitionHeight, new Renderer[] { edgeCards }) });
        lod.localReferencePoint = edgeRoot.InverseTransformPoint(centre);
        lod.size = group.size;
    }
}
