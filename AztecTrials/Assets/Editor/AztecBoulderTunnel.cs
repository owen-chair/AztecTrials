using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

internal static class AztecBoulderTunnel
{
    const string Temple = "Assets/Models/azec/temple";
    internal const string Folder = Temple + "/Boulder Tunnel";
    const string MeshFile = Folder + "/Tunnel lining.asset";
    const string PrefabFile = Folder + "/Boulder tunnel lining.prefab";
    const string MaterialFile = Folder + "/Torchlit sandstone.mat";
    const string RootName = "Boulder tunnel lining";

    [MenuItem("Tools/Environment/Boulder tunnel/Rebuild stonework and vertex lighting")]
    public static void Rebuild()
    {
        var scene = SceneManager.GetActiveScene();
        if (EditorApplication.isPlaying || scene.path != "Assets/Scenes/VRCDefaultWorldScene.unity")
            throw new InvalidOperationException("Open the Aztec world in Edit mode to rebuild its tunnel.");

        var temple = scene.GetRootGameObjects().Single(g => g.name == "TempleInside").transform;
        var tunnel = temple.Find("boulder tunnel/boulderTunnel");
        var route = Survey(temple, tunnel);
        var lining = new BoulderTunnelMasonry(route, tunnel);

        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder(Temple, "Boulder Tunnel");
        var shader = Shader.Find("Aztec/Tunnel vertex-lit sandstone");
        if (!shader || ShaderUtil.ShaderHasError(shader)) throw new InvalidOperationException("Tunnel stone shader failed to compile.");
        var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialFile);
        if (!material)
        {
            material = new Material(shader) { name = "Torchlit sandstone" };
            AssetDatabase.CreateAsset(material, MaterialFile);
        }
        material.shader = shader;
        material.mainTexture = BoulderTunnelAtlas.Bake();
        EditorUtility.SetDirty(material);

        var existing = AssetDatabase.LoadAllAssetsAtPath(MeshFile).OfType<Mesh>().ToDictionary(m => m.name);
        existing.TryGetValue(lining.collider.name, out var collision);
        bool sameShape = collision && collision.vertexCount == lining.collider.vertexCount &&
            collision.vertices.SequenceEqual(lining.collider.vertices) &&
            collision.triangles.SequenceEqual(lining.collider.triangles);
        if (sameShape) Object.DestroyImmediate(lining.collider);
        else collision = Store(lining.collider, existing);
        var prefabRoot = new GameObject(RootName);
        try
        {
            for (int i = 0; i < lining.sections.Count; i++)
            {
                var mesh = Store(lining.sections[i], existing);
                var frame = lining.frames[i];
                var child = new GameObject(mesh.name);
                child.layer = tunnel.gameObject.layer;
                child.transform.SetParent(prefabRoot.transform, false);
                child.transform.localPosition = tunnel.InverseTransformPoint(frame.GetColumn(3));
                child.transform.localRotation = Quaternion.Inverse(tunnel.rotation) * frame.rotation;
                var scale = tunnel.lossyScale;
                child.transform.localScale = new Vector3(1 / scale.x, 1 / scale.y, 1 / scale.z);
                var closeMesh = Store(lining.detailedSections[i], existing);
                var closeRenderer = AddStoneRenderer(child, closeMesh, material, closeMesh.name);
                var distant = lining.distantSections[i];
                var originalRenderer = AddStoneRenderer(child, mesh, material, distant ? mesh.name + " carved" : null);
                var levels = new List<LOD> {
                    new LOD(.90f, new Renderer[] { closeRenderer }),
                    new LOD(distant ? .66f : 0f, new Renderer[] { originalRenderer })
                };
                if (distant)
                {
                    var farMesh = Store(distant, existing);
                    var farRenderer = AddStoneRenderer(child, farMesh, material, farMesh.name);
                    levels.Add(new LOD(0f, new Renderer[] { farRenderer }));
                }
                var group = child.AddComponent<LODGroup>();
                group.SetLODs(levels.ToArray());
                group.RecalculateBounds();
            }
            prefabRoot.layer = tunnel.gameObject.layer;
            PrefabUtility.SaveAsPrefabAsset(prefabRoot, PrefabFile, out bool saved);
            if (!saved) throw new InvalidOperationException("Could not save the tunnel lining prefab.");
        }
        finally { Object.DestroyImmediate(prefabRoot); }

        var previousRenderer = tunnel.GetComponent<MeshRenderer>();
        var previousFilter = tunnel.GetComponent<MeshFilter>();
        var collider = tunnel.GetComponent<MeshCollider>();
        bool installPrefab = !tunnel.Find(RootName);
        bool replaceCollider = collider.sharedMesh != collision;
        bool sceneChanged = previousRenderer || previousFilter || replaceCollider || installPrefab;
        if (previousRenderer) Undo.DestroyObjectImmediate(previousRenderer);
        if (previousFilter) Undo.DestroyObjectImmediate(previousFilter);
        if (replaceCollider) Undo.RecordObject(collider, "Fit boulder tunnel collision");
        // Recook an edited physical mesh in the open scene. A purely visual
        // rebuild can keep the live collider and its stored asset as they are.
        if (!sameShape || replaceCollider)
        {
            collider.sharedMesh = null;
            collider.sharedMesh = collision;
        }
        if (replaceCollider) PrefabUtility.RecordPrefabInstancePropertyModifications(collider);
        if (installPrefab)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFile);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, tunnel);
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one;
            Undo.RegisterCreatedObjectUndo(instance, "Install boulder tunnel lining");
        }
        BoulderTunnelCrates.Bake(route, tunnel.parent.Find("Breakables"));
        AssetDatabase.SaveAssets();
        Physics.SyncTransforms();
        if (sceneChanged) EditorSceneManager.MarkSceneDirty(scene);
        SceneView.RepaintAll();
    }

    internal static BoulderTunnelRoute Survey(Transform temple, Transform tunnel)
    {
        var shaft = temple.Find("temple inside initial/shaft").GetComponent<MeshFilter>();
        var chamber = temple.Find("boulder tunnel exit/boulderTunnelExit").GetComponent<MeshFilter>();
        var survey = AssetDatabase.LoadAllAssetsAtPath(Temple + "/boulderTunnel.fbx").OfType<Mesh>().Single();
        return new BoulderTunnelRoute(survey, tunnel, shaft, chamber);
    }

    static MeshRenderer AddStoneRenderer(GameObject parent, Mesh mesh, Material material, string name = null)
    {
        var go = parent;
        if (name != null)
        {
            go = new GameObject(name);
            go.layer = parent.layer;
            go.transform.SetParent(parent.transform, false);
        }
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        renderer.scaleInLightmap = 0;
        renderer.lightmapIndex = -1;
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.OccludeeStatic);
        return renderer;
    }

    static Mesh Store(Mesh mesh, Dictionary<string, Mesh> existing)
    {
        if (existing.TryGetValue(mesh.name, out var prior)) return AztecJungleCourse.UpdateMesh(prior, mesh);
        if (!AssetDatabase.LoadMainAssetAtPath(MeshFile)) AssetDatabase.CreateAsset(mesh, MeshFile);
        else AssetDatabase.AddObjectToAsset(mesh, MeshFile);
        existing.Add(mesh.name, mesh);
        return mesh;
    }
}
