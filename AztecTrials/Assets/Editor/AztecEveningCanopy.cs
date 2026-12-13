using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

internal static class AztecEveningCanopy
{
    internal const string Atlas = AztecJungleCourse.Folder + "Evening canopy.png";
    internal const string Plateau = "Assets/Materials/temple outside material/TempleDirtTerrainMEsh.mat";
    const string Horizon = AztecRiverbankImport.Trees + "dense billboards/crapbillboard.mat";
    [Serializable] internal sealed class Projection { public Vector4 mapST, height; }

    // Keep registration with the texture so rebuilding plant prefabs on a fresh
    // checkout does not depend on the local export directory.
    internal static void Bind(Material material)
    {
        var importer = AssetImporter.GetAtPath(Atlas);
        if (!importer || string.IsNullOrEmpty(importer.userData)) return;
        var projection = JsonUtility.FromJson<Projection>(importer.userData);
        if (projection == null || projection.mapST.x <= 0 || projection.height.y <= 0)
            throw new InvalidDataException("Invalid outdoor canopy projection on " + Atlas);
        material.SetTexture("_EveningCanopy", AssetDatabase.LoadAssetAtPath<Texture2D>(Atlas));
        material.SetVector("_CanopyMapST", projection.mapST);
        material.SetVector("_CanopyHeight", projection.height);
        var sun = new Vector3(projection.height.z, 1, projection.height.w).normalized;
        if (material.HasProperty("_LightDir")) material.SetVector("_LightDir", sun);
        if (material.HasProperty("_RoadSun")) material.SetVector("_RoadSun", sun);
        if (material.shader.name == "Aztec/Jungle Tree Canopy" || material.shader.name == "Aztec/Riverbank Foliage")
            material.EnableKeyword("EVENING_CANOPY");
    }

    [MenuItem("Tools/Environment/Jungle river/Canopy shadows/4. Apply finished outdoor canopy")]
    internal static void Apply()
    {
        var scene = SceneManager.GetActiveScene();
        if (scene.path != AztecRoadLightExport.World || EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Open the Aztec world in Edit Mode.");
        var file = AztecRoadLightExport.Work + "Outdoor/built.json";
        if (!File.Exists(file) || !File.Exists(Atlas))
            throw new FileNotFoundException("Generate the outdoor map with ArtSource/Riverbank/evening_canopy.py.");
        AssetDatabase.ImportAsset(Atlas, ImportAssetOptions.ForceSynchronousImport);
        var importer = (TextureImporter)AssetImporter.GetAtPath(Atlas);
        importer.userData = File.ReadAllText(file);
        importer.sRGBTexture = false;
        importer.alphaSource = TextureImporterAlphaSource.FromInput;
        importer.alphaIsTransparency = false;
        importer.mipmapEnabled = true;
        importer.isReadable = false;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.filterMode = FilterMode.Trilinear;
        importer.maxTextureSize = 1024;
        foreach (var platform in new[] { "Standalone", "Android" }) {
            var settings = importer.GetPlatformTextureSettings(platform);
            settings.overridden = true;
            settings.maxTextureSize = importer.maxTextureSize;
            settings.format = platform == "Android" ? TextureImporterFormat.ASTC_6x6 : TextureImporterFormat.BC7;
            importer.SetPlatformTextureSettings(settings);
        }
        importer.SaveAndReimport();

        var plateau = AssetDatabase.LoadAssetAtPath<Material>(Plateau);
        var ground = AssetDatabase.LoadAssetAtPath<Material>(AztecRoadLighting.GroundMaterial);
        plateau.shader = ground.shader;
        plateau.DisableKeyword("_TEMPLE_GROUND_SKY");
        plateau.DisableKeyword("_SPECULARHIGHLIGHTS_OFF");
        AztecRoadLighting.SetSurface(plateau, 4);
        plateau.SetTexture("_RootsTex", ground.GetTexture("_RootsTex"));
        plateau.SetFloat("_RootsTriplanarTiling", .15f);
        plateau.SetFloat("_RootStartAngle", 45);
        plateau.SetFloat("_RootFullAngle", 80);
        plateau.SetVector("_RoadSun", ground.GetVector("_RoadSun"));
        AztecJungleCourse.Soil();
        var horizon = AssetDatabase.LoadAssetAtPath<Material>(Horizon);
        horizon.shader = Shader.Find("Aztec/Forest Interior");
        horizon.EnableKeyword("FOREST_HORIZON");
        horizon.SetFloat("_Cutoff", .5f);
        var materials = new System.Collections.Generic.HashSet<Material>();
        foreach (var root in scene.GetRootGameObjects())
        foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true)) {
            foreach (var m in r.sharedMaterials) {
                if (!m || !m.HasProperty("_EveningCanopy")) continue;
                if (AssetDatabase.GetAssetPath(m).Contains("/Lava Cave/")) continue;
                if (materials.Add(m) && AssetDatabase.IsMainAsset(m)) {
                    Bind(m);
                    EditorUtility.SetDirty(m);
                    AssetDatabase.SaveAssetIfDirty(m);
                }
            }
            if (UsesCustomLighting(r) && ExcludeFromBake(r)) EditorSceneManager.MarkSceneDirty(scene);
        }
        SceneView.RepaintAll();
    }

    internal static bool UsesCustomLighting(Renderer renderer)
    {
        var materials = renderer.sharedMaterials;
        if (materials.Length == 0) return false;
        foreach (var material in materials)
            if (!material || !material.HasProperty("_EveningCanopy")) return false;
        return true;
    }

    internal static bool ExcludeFromBake(MeshRenderer renderer)
    {
        var go = renderer.gameObject;
        var flags = GameObjectUtility.GetStaticEditorFlags(go);
        if ((flags & StaticEditorFlags.ContributeGI) == 0) return false;
        GameObjectUtility.SetStaticEditorFlags(go, flags & ~StaticEditorFlags.ContributeGI);
        PrefabUtility.RecordPrefabInstancePropertyModifications(go);
        return true;
    }
}
