using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class AztecCanyonRapids
{
    [MenuItem("Tools/Aztec/Exterior/Install canyon river rapids")]
    public static void Install()
    {
        var scene = SceneManager.GetActiveScene();
        if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path != "Assets/Scenes/VRCDefaultWorldScene.unity")
            throw new InvalidOperationException("Open the Aztec world in Edit Mode.");
        var canyon = scene.GetRootGameObjects().Single(o => o.name == "temple canyon").transform;
        var parent = canyon.Find("river parent");
        var surface = parent.Find("river");
        var meshFilter = surface.GetComponent<MeshFilter>();
        var waterRenderer = surface.GetComponent<MeshRenderer>();
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CanyonRiverImporter.FilePath);
        var assets = AssetDatabase.LoadAllAssetsAtPath(CanyonRiverImporter.FilePath);
        var mesh = assets.OfType<Mesh>().Single(m => m.name == CanyonRiverImporter.WaterMesh);
        var mat = assets.OfType<Material>().Single(m => m.name == CanyonRiverImporter.WaterMaterial);
        var banks = parent.Find("Canyon river margins");
        if (!prefab || !meshFilter || !waterRenderer || (banks && PrefabUtility.GetCorrespondingObjectFromSource(banks.gameObject) != prefab))
            throw new InvalidOperationException("Unexpected canyon river hierarchy");
        var rockRenderers = parent.Cast<Transform>().Where(r => r.name.StartsWith("Rock_", StringComparison.Ordinal))
            .Select(r => r.GetComponent<MeshRenderer>()).ToArray();
        if (rockRenderers.Length != 7 || rockRenderers.Any(r => !r || !r.GetComponent<MeshCollider>()))
            throw new InvalidOperationException("River outcrop guides have changed. Update their shoreline bake.");
        // These particular old clumps were scaled for the rock pack. Upper canyon planting is independent.
        var plants = canyon.Find("plant spam");
        string[] oldClumps = { "plant1s/plant1_lod0 (12)", "plant3s/plant3_lod0 (26)", "plant3s/plant3_lod0 (27)",
            "fern01s/fern01_lod0 (194)", "fern01s/fern01_lod0 (195)", "fern01s/fern01_lod0 (196)", "fern01s/fern01_lod0 (197)",
            "plant4s/plant4_lod0 (69)", "plant4s/plant4_lod0 (70)" };
        var oldLeaves = oldClumps.Select(path => plants.Find(path)).Where(t => t).Select(t => t.GetComponent<MeshRenderer>()).Where(r => r);
        var retired = rockRenderers.Concat(oldLeaves).Where(r => r.enabled).ToArray();
        if (banks && meshFilter.sharedMesh == mesh && waterRenderer.sharedMaterial == mat && retired.Length == 0)
            return;

        Undo.IncrementCurrentGroup();
        int undo = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Install canyon river rapids");
        if (meshFilter.sharedMesh != mesh)
        {
            Undo.RecordObject(meshFilter, "Fit river ribbon");
            meshFilter.sharedMesh = mesh;
            PrefabUtility.RecordPrefabInstancePropertyModifications(meshFilter);
        }
        if (waterRenderer.sharedMaterial != mat)
        {
            Undo.RecordObject(waterRenderer, "Install opaque rapids");
            waterRenderer.sharedMaterial = mat;
            waterRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            waterRenderer.receiveShadows = false;
            waterRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            waterRenderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            PrefabUtility.RecordPrefabInstancePropertyModifications(waterRenderer);
        }
        // Use the original seven colliders. Their rock surface above the water is present in every LOD.
        foreach (var renderer in retired)
        {
            Undo.RecordObject(renderer, "Replace riverbank visual");
            renderer.enabled = false;
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
        }
        if (!banks)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            Undo.RegisterCreatedObjectUndo(go, "Plant canyon river margins");
            go.transform.SetParent(parent, true);
            go.name = "Canyon river margins";
            PrefabUtility.RecordPrefabInstancePropertyModifications(go);
            PrefabUtility.RecordPrefabInstancePropertyModifications(go.transform);
        }
        Undo.CollapseUndoOperations(undo);
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save the canyon river.");
        SceneView.RepaintAll();
    }
}
