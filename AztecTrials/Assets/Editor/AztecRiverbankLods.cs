using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Build transient native LODs in the ClientSim/export copy. The editable population
// stays directly available to the terrain light baker, shade tool and occlusion manager.
internal sealed class AztecRiverbankLods : IProcessSceneWithReport
{
    public int callbackOrder => -95;
    private const int MaxPlants = 100;
    private const float MaxSpan = 43f;

    public void OnProcessScene(Scene scene, BuildReport report)
    {
        var roots = scene.GetRootGameObjects();
        if (!roots.Any(t => t.name == "start hill") || !roots.Any(t => t.name == "TempleInside")) return;
        var distances = DistanceMeshes();
        var distantMaterial = AssetDatabase.LoadAssetAtPath<Material>(AztecRiverbankImport.Art + "Distant Bank.mat");
        if (!distantMaterial || distances.Count == 0) return;
        var lit = AssetDatabase.LoadAssetAtPath<Material>(AztecRiverbankImport.Art + "Bank Leaves.mat");
        var shaded = AssetDatabase.LoadAssetAtPath<Material>(AztecRiverbankImport.Art + "Bank Leaves_shade.mat");
        var hill = roots.First(r => r.name == "start hill");
        var river = hill.transform.Find(AztecJungleForest.Root);
        AztecBankFronds.RemovePreview(river);
        var assigned = new HashSet<Renderer>(roots.SelectMany(root => root.GetComponentsInChildren<LODGroup>(true))
            .SelectMany(group => group.GetLODs()).SelectMany(tier => tier.renderers));
        var switches = new HashSet<Transform>();
        foreach (var manager in roots.SelectMany(root => root.GetComponentsInChildren<OcclusionManager>(true)))
            if (manager.m_AreaRoots != null)
                foreach (var area in manager.m_AreaRoots)
                    if (area) switches.Add(area.transform);

        var byParent = new Dictionary<Transform, List<MeshRenderer>>();
        foreach (var root in roots)
        {
            if (root.name != "start hill" && root.name != "temple canyon") continue;
            foreach (var f in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!f.sharedMesh || !distances.ContainsKey(f.sharedMesh)) continue;
                var r = f.GetComponent<MeshRenderer>();
                if (!r || !r.enabled || !r.sharedMaterial || (r.sharedMaterial != lit && r.sharedMaterial != shaded) ||
                    assigned.Contains(r) ||
                    !f.transform.parent || f.GetComponentInParent<LODGroup>(true)) continue;
                var owner = f.transform.parent;
                for (var t = owner; t; t = t.parent)
                {
                    if (!t.gameObject.activeSelf || switches.Contains(t)) { owner = t; break; }
                }
                if (!byParent.TryGetValue(owner, out var list)) byParent.Add(owner, list = new List<MeshRenderer>());
                list.Add(r);
            }
        }
        var shoulderMeshes = new Dictionary<Mesh, Mesh>();
        RefitRiverPatches(river);
        var fronds = new AztecBankFronds(lit);

        foreach (var group in byParent)
        {
            var farObjects = new List<GameObject>();
            foreach (var bank in group.Value.GroupBy(r => AtClimbEntrance(r.bounds.center)))
            {
                var plants = bank.ToList();
                Partition(group.Key, plants, distances, distantMaterial, farObjects, bank.Key);
                if (!bank.Key) continue;
                foreach (var r in plants) FitShoulderMesh(r, shoulderMeshes);
            }
            // Standalone hillside plants have no authored group in the scene.
            if (group.Key == hill.transform || group.Key.IsChildOf(hill.transform))
            {
                foreach (var card in farObjects.ToArray())
                {
                    var patch = card.transform.parent.GetComponent<LODGroup>();
                    var mesh = fronds.Pack(patch);
                    if (mesh) farObjects.Add(fronds.Insert(patch, mesh).gameObject);
                }
            }
            if (farObjects.Count > 1)
                StaticBatchingUtility.Combine(farObjects.ToArray(), group.Key.gameObject);
        }

        AztecForestRendering.Prepare(roots, distances);
    }

    internal static Dictionary<Mesh, AztecRiverbankPatch.Outline> DistanceMeshes()
    {
        var distances = new Dictionary<Mesh, AztecRiverbankPatch.Outline>();
        var meshes = AssetDatabase.LoadAllAssetsAtPath(AztecRiverbankImport.MeshAsset).OfType<Mesh>().ToDictionary(m => m.name);
        for (int i = 0; i < AztecRiverbankImport.Forms.Length; i++)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AztecRiverbankImport.Trees + AztecRiverbankImport.Prefabs[i] + ".prefab");
            var near = prefab ? prefab.GetComponent<MeshFilter>() : null;
            if (near && near.sharedMesh && AssetDatabase.GetAssetPath(near.sharedMesh) == AztecRiverbankImport.MeshAsset && meshes.TryGetValue(AztecRiverbankImport.Forms[i] + " Distance", out var far))
                distances.Add(near.sharedMesh, new AztecRiverbankPatch.Outline(far));
        }
        return distances;
    }

    // The first bend looks back across both sides of the river. Small patches
    // let the opposite bank switch to its directional atlas independently.
    private static bool AtClimbEntrance(Vector3 p)
    {
        float x = (p.x + 253f) / 43f, z = (p.z - 709f) / 57f;
        return p.y < 96f && x * x + z * z < 1f;
    }

    private static bool OnLowerApproach(Vector3 p) =>
        p.y < 99f && p.z > 525f && p.z < 771f && p.x > -332f && p.x < -175f;

    private static void FitShoulderMesh(Renderer plant, Dictionary<Mesh, Mesh> cache)
    {
        var filter = plant.GetComponent<MeshFilter>();
        var full = filter.sharedMesh;
        if (!cache.TryGetValue(full, out var compact))
            cache.Add(full, compact = AztecRiverbankPatch.ShoulderMesh(full));
        if (compact != full) filter.sharedMesh = compact;
    }

    private static void RefitRiverPatches(Transform reaches)
    {
        if (!reaches) return;
        foreach (var group in reaches.GetComponentsInChildren<LODGroup>(true))
        {
            if (!OnLowerApproach(group.transform.position)) continue;
            var tiers = group.GetLODs();
            if (tiers.Length != 2 || tiers[1].renderers.Length != 1) continue;
            var far = tiers[1].renderers[0];
            if (!far || far.name != "Distant leaves") continue;
            // The final bank is backed by a separate, continuous forest. Only
            // foreground fronds need the close mesh, and their distant outlines
            // can disappear into that forest behind the next bend, beyond about 110 metres at desktop FOV.
            Vector3 scale = group.transform.lossyScale;
            float size = group.size;
            Vector3 reference = group.localReferencePoint;
            float worldSize = size * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
            tiers[0].screenRelativeTransitionHeight = group.name.StartsWith("Lip ") ? .50f : .64f;
            tiers[1].screenRelativeTransitionHeight = Mathf.Clamp(worldSize / (72f + .18f * far.bounds.size.magnitude), .04f, .35f);
            group.SetLODs(tiers);
            // SetLODs recalculates the native envelope. Restore the scale and
            // pivot authored on the river patch for the intended switch distances.
            group.localReferencePoint = reference;
            group.size = size;
        }
    }

    private static void Partition(Transform parent, List<MeshRenderer> plants, Dictionary<Mesh, AztecRiverbankPatch.Outline> distances, Material material, List<GameObject> farObjects, bool entrance)
    {
        Bounds centres = new Bounds(plants[0].bounds.center, Vector3.zero);
        foreach (var r in plants) centres.Encapsulate(r.bounds.center);
        Vector3 size = centres.size;
        int axis = size.x > size.z ? 0 : 2;
        if (size.y > size[axis]) axis = 1;
        if (plants.Count > 1 && (plants.Count > MaxPlants || size[axis] > (entrance ? 20f : MaxSpan)))
        {
            plants.Sort((a, b) => a.bounds.center[axis].CompareTo(b.bounds.center[axis]));
            int half = plants.Count / 2;
            Partition(parent, plants.GetRange(0, half), distances, material, farObjects, entrance);
            Partition(parent, plants.GetRange(half, plants.Count - half), distances, material, farObjects, entrance);
            return;
        }
        Assemble(parent, plants, centres, distances, material, farObjects, entrance);
    }

    // Neighbouring fronds often cover the same silhouette from across the river.
    // Keep the dominant outline and all isolated plants in the distance tier.
    private static List<MeshRenderer> SpacedOutlines(List<MeshRenderer> plants)
    {
        var visible = new List<MeshRenderer>();
        foreach (var plant in plants.OrderByDescending(r => r.bounds.size.sqrMagnitude))
        {
            var bounds = plant.bounds;
            bool covered = visible.Any(other =>
            {
                var larger = other.bounds;
                var d = bounds.center - larger.center;
                float reach = .92f * Mathf.Min(larger.extents.x, larger.extents.z);
                return Mathf.Abs(d.y) < .8f * larger.extents.y && d.x * d.x + d.z * d.z < reach * reach;
            });
            if (!covered) visible.Add(plant);
        }
        return visible;
    }

    private static void Assemble(Transform parent, List<MeshRenderer> plants, Bounds centres, Dictionary<Mesh, AztecRiverbankPatch.Outline> distances, Material material, List<GameObject> farObjects, bool entrance)
    {
        var holder = new GameObject(entrance ? "Hill entrance foliage LOD" : "Riverbank LOD patch").transform;
        holder.SetParent(parent, false);
        holder.localPosition = parent.InverseTransformPoint(centres.center);
        holder.gameObject.layer = plants[0].gameObject.layer;
        var packed = new AztecRiverbankPatch();
        float largest = 0f;
        foreach (var r in plants) largest = Mathf.Max(largest, r.bounds.size.magnitude);
        var distantPlants = entrance ? SpacedOutlines(plants) : plants;
        foreach (var r in distantPlants)
        {
            var mesh = r.GetComponent<MeshFilter>().sharedMesh;
            var local = holder.worldToLocalMatrix * r.transform.localToWorldMatrix;
            packed.Add(distances[mesh], local, r.transform.localToWorldMatrix, r.sharedMaterial.GetColor("_Color"));
        }
        var child = new GameObject("Distant leaves", typeof(MeshFilter), typeof(MeshRenderer));
        child.layer = holder.gameObject.layer;
        child.transform.SetParent(holder, false);
        child.GetComponent<MeshFilter>().sharedMesh = packed.CreateMesh();
        farObjects.Add(child);
        var far = child.GetComponent<MeshRenderer>();
        far.sharedMaterial = material;
        far.shadowCastingMode = ShadowCastingMode.Off;
        far.receiveShadows = false;
        far.lightProbeUsage = LightProbeUsage.Off;
        far.reflectionProbeUsage = ReflectionProbeUsage.Off;
        far.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        far.allowOcclusionWhenDynamic = plants[0].allowOcclusionWhenDynamic;
        var group = holder.gameObject.AddComponent<LODGroup>();
        group.fadeMode = LODFadeMode.None;
        group.localReferencePoint = Vector3.zero;
        var scale = holder.lossyScale;
        float maxScale = Mathf.Max(Mathf.Abs(scale.x), Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
        // Keep the detailed leaves of the front bank in view from a truck.
        float switchRange = entrance ? 21f + .40f * largest + .37f * centres.size.magnitude
                                     : 12f + .47f * largest + .36f * centres.size.magnitude;
        // The final river reaches already have a continuous forest behind their low plants.
        // Cull only these small foreground outlines once their patch is seen from a distance.
        float farCutoff = entrance || OnLowerApproach(centres.center) ? .35f * switchRange / (46f + .5f * centres.size.magnitude) : 0f;
        group.SetLODs(new[] { new LOD(.60f, plants.Cast<Renderer>().ToArray()), new LOD(farCutoff, new Renderer[] { far }) });
        group.size = .35f * switchRange / Mathf.Max(.00001f, maxScale);
    }
}
