using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

internal static class BoulderTunnelCrates
{
    const string MeshFile = AztecBoulderTunnel.Folder + "/Tunnel crate lighting.asset";
    const string MatFile = AztecBoulderTunnel.Folder + "/Torchlit crate timber.mat";

    [MenuItem("Tools/Environment/Boulder tunnel/Bake crate lighting")]
    internal static void Bake()
    {
        var scene = SceneManager.GetActiveScene();
        if (EditorApplication.isPlaying || scene.path != "Assets/Scenes/VRCDefaultWorldScene.unity")
            throw new InvalidOperationException("Open the Aztec world in Edit mode to bake the tunnel crates.");
        var temple = scene.GetRootGameObjects().Single(g => g.name == "TempleInside").transform;
        var tunnel = temple.Find("boulder tunnel/boulderTunnel");
        Bake(AztecBoulderTunnel.Survey(temple, tunnel), tunnel.parent.Find("Breakables"));
        AssetDatabase.SaveAssets();
        SceneView.RepaintAll();
    }

    internal static void Bake(BoulderTunnelRoute route, Transform stacks)
    {
        var filters = stacks.GetComponentsInChildren<BreakableEntity_Lite>(true)
            .SelectMany(box => box.UnbrokenObject.GetComponentsInChildren<MeshFilter>(true)).ToArray();
        if (filters.Length == 0) return;
        // Read the prefab so a rebake always starts with the original UVs and geometry.
        var timber = PrefabUtility.GetCorrespondingObjectFromSource(filters[0].GetComponent<MeshRenderer>()).sharedMaterial;
        var mat = AssetDatabase.LoadAssetAtPath<Material>(MatFile);
        if (!mat)
        {
            mat = new Material(Shader.Find("Aztec/Tunnel vertex-lit sandstone"));
            AssetDatabase.CreateAsset(mat, MatFile);
        }
        mat.mainTexture = timber.mainTexture;
        mat.SetFloat("_DirectUV", 1f);
        mat.EnableKeyword("_DIRECT_UV");
        EditorUtility.SetDirty(mat);
        if (!AssetDatabase.LoadMainAssetAtPath(MeshFile))
            AssetDatabase.CreateAsset(new Mesh { name = "Tunnel crate lighting" }, MeshFile);
        var saved = AssetDatabase.LoadAllAssetsAtPath(MeshFile).OfType<Mesh>().ToDictionary(m => m.name);

        bool changed = false;
        foreach (var filter in filters)
        {
            var source = PrefabUtility.GetCorrespondingObjectFromSource(filter).sharedMesh;
            var id = GlobalObjectId.GetGlobalObjectIdSlow(filter);
            var baked = LightFaces(route, filter, source, filters);
            baked.name = "Crate " + id.targetPrefabId + "-" + id.targetObjectId;
            if (saved.TryGetValue(baked.name, out var existing))
                baked = AztecJungleCourse.UpdateMesh(existing, baked);
            else
                AssetDatabase.AddObjectToAsset(baked, MeshFile);
            var renderer = filter.GetComponent<MeshRenderer>();
            if (filter.sharedMesh != baked)
            {
                Undo.RecordObject(filter, "Bake crate colours");
                filter.sharedMesh = baked;
                changed = true;
                PrefabUtility.RecordPrefabInstancePropertyModifications(filter);
            }
            if (renderer.sharedMaterial != mat || renderer.scaleInLightmap != 0)
            {
                Undo.RecordObject(renderer, "Apply baked timber");
                renderer.sharedMaterial = mat;
                renderer.scaleInLightmap = 0;
                changed = true;
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            }
            var flags = GameObjectUtility.GetStaticEditorFlags(filter.gameObject);
            if ((flags & StaticEditorFlags.ContributeGI) != 0)
            {
                Undo.RecordObject(filter.gameObject, "Exclude baked crate from GI");
                GameObjectUtility.SetStaticEditorFlags(filter.gameObject, flags & ~StaticEditorFlags.ContributeGI);
                changed = true;
                PrefabUtility.RecordPrefabInstancePropertyModifications(filter.gameObject);
            }
        }
        // The crate prefab also contains a disabled renderer on its script object
        // and a wood-chip emitter with an unlit particle material.
        foreach (var r in stacks.GetComponentsInChildren<Renderer>(true))
        {
            if (r.lightProbeUsage == LightProbeUsage.Off && r.reflectionProbeUsage == ReflectionProbeUsage.Off) continue;
            Undo.RecordObject(r, "Remove tunnel crate probe sampling");
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            changed = true;
            PrefabUtility.RecordPrefabInstancePropertyModifications(r);
        }
        if (changed) EditorSceneManager.MarkSceneDirty(stacks.gameObject.scene);
    }

    static Mesh LightFaces(BoulderTunnelRoute route, MeshFilter filter, Mesh source, MeshFilter[] boxes)
    {
        var placed = filter.transform;
        var neighbours = boxes.Where(other => other != filter &&
            (other.transform.position - placed.position).sqrMagnitude < 16f)
            .Select(other => (other.transform, bounds: PrefabUtility.GetCorrespondingObjectFromSource(other).sharedMesh.bounds))
            .ToArray();
        var points = source.vertices.ToList();
        var normals = source.normals.ToList();
        var uv = source.uv.ToList();
        var split = new Dictionary<(int, int), int>();
        int Midpoint(int a, int b)
        {
            var edge = a < b ? (a, b) : (b, a);
            if (split.TryGetValue(edge, out int index)) return index;
            index = points.Count;
            split.Add(edge, index);
            points.Add((points[a] + points[b]) * .5f);
            uv.Add((uv[a] + uv[b]) * .5f);
            normals.Add((normals[a] + normals[b]).normalized);
            return index;
        }

        // A sample at the face centre and on each edge resolves the torch pools
        // on the original six flat faces. Keep the hard edges and UV islands.
        var faces = new List<int>();
        var original = source.triangles;
        for (int j = 0; j < original.Length; j += 3)
        {
            int a = original[j], b = original[j + 1], c = original[j + 2];
            int ab = Midpoint(a, b), bc = Midpoint(b, c), ca = Midpoint(c, a);
            faces.AddRange(new[] { a, ab, ca, ab, b, bc, ca, bc, c, ab, bc, ca });
        }
        var colours = new Color32[points.Count];
        var normalTransform = placed.worldToLocalMatrix.transpose;
        for (int i = 0; i < points.Count; i++)
        {
            var point = placed.TransformPoint(points[i]);
            var normal = normalTransform.MultiplyVector(normals[i]).normalized;
            float s = route.Project(point, out _);
            float height = point.y - route.At(s).centre.y;
            float clearance = Mathf.Clamp01(height / .65f);
            foreach (var other in neighbours)
            {
                // Use the oriented box so rotated stacks only shade actual contacts.
                var local = other.transform.InverseTransformPoint(point);
                var nearest = other.bounds.ClosestPoint(local);
                float distance = other.transform.TransformVector(nearest - local).magnitude;
                clearance = Mathf.Min(clearance, distance / .35f);
            }
            float contact = Mathf.Lerp(.73f, 1f, Mathf.SmoothStep(0f, 1f, clearance));
            colours[i] = route.BakedLight(point, normal, s, contact);
        }
        var mesh = new Mesh();
        mesh.SetVertices(points);
        mesh.SetUVs(0, uv);
        mesh.colors32 = colours;
        mesh.SetTriangles(faces, 0);
        return mesh;
    }
}
