using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Build the sandy gallery's bronze sconces into the existing visibility sectors.
// The original lamp anchors still drive the masonry bake.
internal static class AztecPassageTorches
{
    const string MeshPath = AztecBoulderTunnel.Folder + "/Sanctuary torch phases.asset";
    internal const string RootName = "Sanctuary fixtures";
    // About 29 m for a tunnel fixture at 90 degrees vertical FOV and 2x LOD bias.
    internal const float CullScreenHeight = .06f;

    internal static Matrix4x4 TunnelMount(BoulderTunnelRoute route, BoulderTunnelRoute.Niche[] niches,
        SandyPassageLight.Face[] shaftFaces, Transform marker)
    {
        float s = route.Project(marker.position, out float offset);
        var nook = niches.OrderBy(n => Mathf.Abs(n.station - s)).First();
        float station = nook.station;
        int side = offset < 0 ? -1 : 1;
        float backing = side * (BoulderTunnelRoute.HalfWidth + nook.Depth(side));
        var face = -side * route.At(station).right;
        // Centre the 1.59 m torch between the sill and lintel, including flame sway.
        var point = route.Point(station, backing, 2.01f);
        // The first sector also owns the two lower elevator landing lamps, before
        // the first masonry bay. Keep those at their own shaft sockets.
        if ((marker.position - point).sqrMagnitude > 2.25f)
            return ShaftMount(marker, shaftFaces);
        return Mount(point, face, .60f);
    }

    internal static Matrix4x4 ShaftMount(Transform marker, SandyPassageLight.Face[] faces)
    {
        var facing = Vector3.ProjectOnPlane(marker.forward, Vector3.up).normalized;
        var at = marker.position;
        var backing = faces.Where(f => Vector3.Dot(f.n, facing) > .94f)
            .OrderBy(f => (f.Closest(at) - at).sqrMagnitude).First();
        var point = backing.Closest(at);
        if ((point - at).sqrMagnitude > 1f)
            throw new InvalidOperationException("No shaft socket backing at " + at);
        return Mount(point, backing.n, .67f);
    }

    static Matrix4x4 Mount(Vector3 point, Vector3 normal, float scale)
    {
        var face = Vector3.ProjectOnPlane(normal, Vector3.up).normalized;
        return Matrix4x4.TRS(point - face * .002f, Quaternion.LookRotation(face), Vector3.one * scale);
    }

    internal static SandyPassageLight.Face[] ShaftFaces(MeshFilter shaft)
    {
        var vertices = shaft.sharedMesh.vertices.Select(shaft.transform.TransformPoint).ToArray();
        var indices = shaft.sharedMesh.triangles;
        var faces = new List<SandyPassageLight.Face>();
        for (int i = 0; i < indices.Length; i += 3)
        {
            var face = new SandyPassageLight.Face(vertices[indices[i]], vertices[indices[i+1]], vertices[indices[i+2]]);
            if (Mathf.Abs(face.n.y) < .1f && face.n.sqrMagnitude > .99f) faces.Add(face);
        }
        return faces.ToArray();
    }

    const int PhaseCount = 4;

    // Share four phases across the entire passage so identical visible fixtures
    // can instance together and adjacent flames can flicker independently.
    static Mesh[,] TorchMeshes(Mesh model, Mesh reduced)
    {
        var stored = AssetDatabase.LoadAllAssetsAtPath(MeshPath).OfType<Mesh>().ToDictionary(m => m.name);
        var sources = new[]{model, reduced};
        var meshes = new Mesh[PhaseCount, sources.Length];
        for (int phase = 0; phase < PhaseCount; phase++)
        for (int level = 0; level < sources.Length; level++)
        {
            var batch = new SandyPassageStone.Batch();
            SandyPassageStone.AddTorch(batch, Matrix4x4.identity, sources[level], phase);
            var mesh = batch.Finish("Torch " + phase + " LOD" + level, Matrix4x4.identity);
            // Shader displacement is applied after Unity calculates the mesh bounds.
            var bounds = mesh.bounds;
            bounds.Expand(new Vector3(.45f, .21f, .39f));
            mesh.bounds = bounds;
            if (stored.TryGetValue(mesh.name, out var prior)) mesh = AztecJungleCourse.UpdateMesh(prior, mesh);
            else
            {
                if (stored.Count == 0) AssetDatabase.CreateAsset(mesh, MeshPath);
                else AssetDatabase.AddObjectToAsset(mesh, MeshPath);
                stored.Add(mesh.name, mesh);
            }
            meshes[phase, level] = mesh;
        }
        return meshes;
    }

    [MenuItem("Tools/Environment/Boulder tunnel/Rebuild tunnel and elevator torches")]
    public static void Rebuild()
    {
        var scene = SceneManager.GetActiveScene();
        if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path != "Assets/Scenes/VRCDefaultWorldScene.unity")
            throw new InvalidOperationException("Open the Aztec world in Edit mode to fit the torches.");

        var temple = scene.GetRootGameObjects().Single(g => g.name == "TempleInside").transform;
        var tunnel = temple.Find("boulder tunnel/boulderTunnel");
        var route = AztecBoulderTunnel.Survey(temple, tunnel);
        var niches = route.niches.SelectMany(n => n).ToArray();
        var shaft = temple.Find("temple inside initial/shaft");
        var shaftFaces = ShaftFaces(shaft.GetComponent<MeshFilter>());
        var material = AssetDatabase.LoadAssetAtPath<Material>(AztecSandyTunnels.Folder + "/Bronze brands.mat");
        var model = AssetDatabase.LoadAssetAtPath<Mesh>(AztecSandyTunnels.Folder + "/Sanctuary wall torch.asset");
        if (!model || !material || !material.IsKeywordEnabled("_SURFACE_BRAND"))
            throw new InvalidOperationException("Missing sandy gallery torch or its flame material.");
        var reduced = AztecSandyTunnels.SimplifyBrand(model);
        var groups = tunnel.parent.Cast<Transform>().Where(t => t.name.StartsWith("torches_", StringComparison.Ordinal))
            .OrderBy(t => t.name).Concat(new[]{shaft.parent.Find("torches")}).ToArray();
        try
        {
            var meshes = TorchMeshes(model, reduced);
            int phase = 0;
            foreach (var group in groups)
            {
                bool elevator = group.parent == shaft.parent;
                var markers = group.Cast<Transform>().Where(t => t.name.StartsWith("TorchNookPrefab", StringComparison.Ordinal)).ToArray();
                if (markers.Length == 0) throw new InvalidOperationException("No torch anchors in " + group.name);
                var poses = markers.Select(marker => elevator ? ShaftMount(marker, shaftFaces) :
                    TunnelMount(route, niches, shaftFaces, marker)).ToArray();
                Install(group, elevator ? "Elevator" : group.name, poses, material, meshes,
                    markers[0].Find("torch_prefab").gameObject.layer, phase);
                phase += poses.Length;
                foreach (var marker in markers)
                {
                    Retire(marker.Find("torch_prefab").gameObject);
                    Retire(marker.Find("vfx_Flames_01").gameObject);
                }
            }
        }
        finally { Object.DestroyImmediate(reduced); }
        AssetDatabase.SaveAssets();
        SceneView.RepaintAll();
    }

    static void Retire(GameObject visual)
    {
        if (!visual.activeSelf && visual.CompareTag("EditorOnly")) return;
        Undo.RecordObject(visual, "Replace torch visual");
        visual.SetActive(false);
        visual.tag = "EditorOnly";
        PrefabUtility.RecordPrefabInstancePropertyModifications(visual);
        EditorSceneManager.MarkSceneDirty(visual.scene);
    }

    static void Install(Transform owner, string sector, Matrix4x4[] poses, Material material,
        Mesh[,] meshes, int layer, int firstPhase)
    {
        string name = RootName + " " + sector;
        string prefabPath = AztecBoulderTunnel.Folder + "/" + name + ".prefab";
        var root = new GameObject(name) { layer = layer };
        try
        {
            var parentScale = owner.lossyScale;
            for (int i = 0; i < poses.Length; i++)
            {
                var pose = poses[i];
                var torch = new GameObject("Torch " + (i + 1).ToString("D2")) { layer = layer };
                torch.transform.SetParent(root.transform, false);
                torch.transform.localPosition = owner.InverseTransformPoint(pose.GetColumn(3));
                torch.transform.localRotation = Quaternion.Inverse(owner.rotation) * pose.rotation;
                float size = pose.lossyScale.y;
                torch.transform.localScale = new Vector3(size / parentScale.x, size / parentScale.y, size / parentScale.z);
                var levels = new LOD[2];
                for (int level = 0; level < levels.Length; level++)
                {
                    var child = new GameObject(level == 0 ? "Bronze torch" : "Distant flame") { layer = layer };
                    child.transform.SetParent(torch.transform, false);
                    child.AddComponent<MeshFilter>().sharedMesh = meshes[(firstPhase + i) % PhaseCount, level];
                    var renderer = child.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = material;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                    renderer.lightProbeUsage = LightProbeUsage.Off;
                    renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                    renderer.scaleInLightmap = 0;
                    renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                    levels[level] = new LOD(level == 0 ? .09f : CullScreenHeight, new Renderer[]{renderer});
                }
                var lod = torch.AddComponent<LODGroup>();
                lod.SetLODs(levels);
                lod.RecalculateBounds();
            }
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath, out bool saved);
            if (!saved) throw new InvalidOperationException("Could not save " + prefabPath);
        }
        finally { Object.DestroyImmediate(root); }
        if (owner.Find(name)) return;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, owner);
        Undo.RegisterCreatedObjectUndo(instance, "Install sanctuary torches");
        EditorSceneManager.MarkSceneDirty(owner.gameObject.scene);
    }
}
