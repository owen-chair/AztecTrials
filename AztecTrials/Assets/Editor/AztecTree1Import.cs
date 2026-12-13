using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

internal static class AztecTree1Import
{
    private const string Folder = "Assets/Models/azec/trees/tree1/";
    private const string Geometry = Folder + "Tree 1 Branches.asset";
    private const string Atlas = Folder + "Tree 1 Atlas.png";
    private const string LightMat = Folder + "tree_leaves_lod0_material.mat";
    private const string ShadeMat = Folder + "tree_leaves_lod0_material_shade.mat";
    private static readonly float[] Heights = { .60f, .27f, .13f, 0f };

    [MenuItem("Tools/Environment/Import Tree 1")]
    public static void Import()
    {
        var source = Path.Combine(Application.dataPath, "../Temp/Tree1Authoring");
        var input = JsonUtility.FromJson<AztecFoliageImport.Bundle>(File.ReadAllText(Path.Combine(source, "meshes.json")));
        if (input?.meshes == null || input.meshes.Length != 4)
            throw new InvalidDataException("Expected the four tree meshes from ArtSource/Tree1/build_tree.py.");

        var shader = AssetDatabase.LoadAssetAtPath<Shader>(Folder + "Tree 1 Canopy.shader");
        if (!shader || ShaderUtil.ShaderHasError(shader))
            throw new InvalidOperationException("The tree canopy shader must compile before updating the prefabs.");
        var surface = AztecFoliageImport.ImportAtlas(source, Atlas, true);
        AztecFoliageImport.ImportAtlas(source, AztecFoliageImport.BarkDetail, false);
        var normals = AztecFoliageImport.ImportAtlas(source, Folder + "Tree 1 Crown Normals.png", false);
        var originalShade = Folder + "tree_leaves_lod1_material 1.mat";
        if (!AssetDatabase.LoadAssetAtPath<Material>(ShadeMat) && AssetDatabase.LoadAssetAtPath<Material>(originalShade))
        {
            var error = AssetDatabase.MoveAsset(originalShade, ShadeMat);
            if (!string.IsNullOrEmpty(error)) throw new IOException(error);
        }

        var lit = AztecFoliageImport.ConfigureMaterial(LightMat, shader, surface, normals, new Color(1f, .9030398f, .6509433f));
        var shade = AztecFoliageImport.ConfigureMaterial(ShadeMat, shader, surface, normals, new Color(.76f, .69f, .51f));
        var meshes = AztecFoliageImport.ImportMeshes(Geometry, input);
        UpdatePrefab("tree_lod0", meshes, lit, 0, 0f);
        UpdatePrefab("tree_lod1", meshes, lit, 1, 0f);
        UpdatePrefab("tree_lod2", meshes, lit, 2, 0f);
        UpdatePrefab("tree_lod2 1", meshes, shade, 2, 0f);
        UpdatePrefab("tree_lod_012_bb", meshes, lit, 0, .075758174f);
        AssetDatabase.SaveAssets();
    }

    private static void UpdatePrefab(string name, Mesh[] meshes, Material material, int first, float lastHeight)
    {
        string path = Folder + name + ".prefab";
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var group = root.GetComponent<LODGroup>();
            if (!group) group = root.AddComponent<LODGroup>();
            // Old standalone prefabs and the assembled family contain only historical
            // visual children. Keep the placement root and any unrelated author additions.
            foreach (var t in root.transform.Cast<Transform>().ToArray())
                if (t.name.StartsWith("tree1_", StringComparison.Ordinal) || t.name.StartsWith("tree_lod", StringComparison.Ordinal))
                    UnityEngine.Object.DestroyImmediate(t.gameObject);
            var levels = new List<LOD>();
            for (int i = first; i < meshes.Length; ++i)
            {
                string childName = meshes[i].name;
                var child = root.transform.Find(childName);
                if (!child)
                {
                    child = new GameObject(childName, typeof(MeshFilter), typeof(MeshRenderer)).transform;
                    child.SetParent(root.transform, false);
                }
                child.gameObject.layer = root.layer;
                // The view atlas needs each instance's original object space, including on Quest.
                var flags = StaticEditorFlags.OccludeeStatic;
                GameObjectUtility.SetStaticEditorFlags(child.gameObject, flags);
                child.GetComponent<MeshFilter>().sharedMesh = meshes[i];
                var renderer = child.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = i == 0 ? ShadowCastingMode.On : ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.receiveGI = ReceiveGI.LightProbes;
                renderer.scaleInLightmap = 0f;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                levels.Add(new LOD(i == meshes.Length - 1 ? lastHeight : Heights[i], new Renderer[] { renderer }));
            }
            group.fadeMode = LODFadeMode.None;
            group.SetLODs(levels.ToArray());
            group.localReferencePoint = new Vector3(-.055134416f, .89231277f, -.080506206f);
            group.size = 2.287762f;
            if (!PrefabUtility.SaveAsPrefabAsset(root, path)) throw new IOException(path);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }
}

