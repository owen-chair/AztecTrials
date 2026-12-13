using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

internal static class AztecRiverbankImport
{
    internal const string Trees = "Assets/Models/azec/trees/";
    internal const string Art = Trees + "riverbank/";
    internal const string MeshAsset = Art + "Riverbank Meshes.asset";
    internal static readonly string[] Prefabs =
    {
        "fern01/fern01_lod0", "tree pack/plant1_lod0", "tree pack/plant2_lod0",
        "tree pack/plant3_lod0", "tree pack/plant4_lod0", "bush1/bush1",
        "riverbank/Lip fern", "riverbank/Trailing pepper",
        "riverbank/Pepper understory", "riverbank/Fern understory"
    };

    internal static readonly string[] Forms =
    {
        "Bank fern", "Xiat canes", "Aroid colony", "Bromeliad", "River thicket", "Pepper scrub",
        "Lip fern", "Trailing pepper", "Pepper understory", "Fern understory"
    };

    [MenuItem("Tools/Environment/Import Riverbank Plants")]
    public static void Import()
    {
        var source = Path.Combine(Application.dataPath, "../Temp/RiverbankAuthoring");
        var bundle = JsonUtility.FromJson<AztecFoliageImport.Bundle>(File.ReadAllText(Path.Combine(source, "meshes.json")));
        if (bundle?.meshes == null || bundle.meshes.Length != Forms.Length * 2)
            throw new InvalidDataException("Generate the bank plants with ArtSource/Riverbank/build_banks.py first.");
        for (int i = 0; i < Forms.Length; i++)
            if (bundle.meshes[i * 2].name != Forms[i] + " Leaves" || bundle.meshes[i * 2 + 1].name != Forms[i] + " Distance")
                throw new InvalidDataException("Unexpected riverbank mesh at " + Forms[i]);

        var shader = AssetDatabase.LoadAssetAtPath<Shader>(Art + "Bank Foliage.shader");
        if (!shader || ShaderUtil.ShaderHasError(shader)) throw new InvalidDataException("Riverbank shader failed to import.");
        var atlas = AztecFoliageImport.ImportAtlas(source, Art + "Bank Foliage.png", true);
        var directions = AztecFoliageImport.ImportAtlas(source, Art + "Bank Leaf Directions.png", false);
        var sun = AztecFoliageImport.ConfigureMaterial(Art + "Bank Leaves.mat", shader, atlas, directions, new Color(1f, .95f, .77f));
        var shade = AztecFoliageImport.ConfigureMaterial(Art + "Bank Leaves_shade.mat", shader, atlas, directions, new Color(.72f, .77f, .65f));
        var distant = AztecFoliageImport.ConfigureMaterial(Art + "Distant Bank.mat", shader, atlas, directions, Color.white);
        distant.EnableKeyword("BANK_PATCH");
        EditorUtility.SetDirty(distant);
        var meshes = AztecFoliageImport.ImportMeshes(MeshAsset, bundle);

        for (int i = 0; i < Prefabs.Length; i++)
        {
            string path = Trees + Prefabs[i] + ".prefab";
            bool existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!existing && i < 6) throw new FileNotFoundException(path);
            var root = existing ? PrefabUtility.LoadPrefabContents(path)
                : new GameObject(Forms[i], typeof(MeshRenderer), typeof(MeshFilter));
            if (!existing) root.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            try
            {
                var filter = root.GetComponent<MeshFilter>();
                var renderer = root.GetComponent<MeshRenderer>();
                if (!filter || !renderer) throw new InvalidDataException("Missing bank plant renderer on " + path);
                filter.sharedMesh = meshes[2 * i];
                renderer.sharedMaterial = sun;
                renderer.receiveShadows = false;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                var flags = GameObjectUtility.GetStaticEditorFlags(root);
                GameObjectUtility.SetStaticEditorFlags(root, flags & ~(StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI));
                if (!PrefabUtility.SaveAsPrefabAsset(root, path)) throw new IOException(path);
            }
            finally
            {
                if (existing) PrefabUtility.UnloadPrefabContents(root);
                else UnityEngine.Object.DestroyImmediate(root);
            }
        }
        AssetDatabase.SaveAssets();

        // Migrate only the six plant meshes and their original palette. Artists can still
        // choose a different material or rerun the Plant Material Shade Tool at any time.
        var near = new HashSet<Mesh>(meshes.Where((m, i) => i % 2 == 0));
        for (int s = 0; s < SceneManager.sceneCount; s++)
        {
            var scene = SceneManager.GetSceneAt(s);
            if (!scene.isLoaded) continue;
            foreach (var root in scene.GetRootGameObjects())
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var f = r.GetComponent<MeshFilter>();
                if (!f || !near.Contains(f.sharedMesh) || !r.sharedMaterial) continue;
                string name = r.sharedMaterial.name;
                string family = name.EndsWith("_shade", StringComparison.Ordinal) ? name.Substring(0, name.Length - 6) : name;
                if (family != "fern01_lod0_material" && family != "palmleaf01" && family != "bush1_2" && family != "bush1_1") continue;
                Undo.RecordObject(r, "Migrate riverbank shade");
                r.sharedMaterial = family == name ? sun : shade;
                PrefabUtility.RecordPrefabInstancePropertyModifications(r);
                EditorSceneManager.MarkSceneDirty(scene);
            }
        }
    }
}

