using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

internal static class AztecRoadLighting
{
    internal const string GroundShader = "Aztec/Jungle Road Ground";
    internal const string HillMaterial = AztecJungleCourse.Folder + "Hill dirt.mat";
    internal const string GroundMaterial = "Assets/Models/azec/lower terrain/TempleDirtTerrainMEsh.mat";
    const string OriginalHill = "Assets/Materials/Environment/Stylized_Dry_Mud_001/drycrackedmud.mat";
    static readonly string[] Modes = { "_ROAD_SPLAT", "_ROAD_APRON", "_ROAD_MUD", "_ROAD_FOREST", "_ROAD_PLATEAU" };

    internal static void SetSurface(Material material, int mode)
    {
        material.SetFloat("_Road", mode);
        for (int i=0; i<Modes.Length; i++)
            if (i==mode) material.EnableKeyword(Modes[i]); else material.DisableKeyword(Modes[i]);
    }

    [MenuItem("Tools/Environment/Jungle river/Canopy shadows/2. Apply finished road map")]
    public static void Apply()
    {
        var scene = SceneManager.GetActiveScene();
        if (scene.path != AztecRoadLightExport.World || EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Open the Aztec world in Edit Mode before assigning the road map.");
        var file = AztecRoadLightExport.Work+"built.json";
        if (!File.Exists(file) || !File.Exists(AztecRoadLightExport.Map) || !File.Exists(AztecRoadLightExport.Detail))
            throw new FileNotFoundException("Render the exported canopy with ArtSource/Riverbank/road_light.py first.");
        var registration = JsonUtility.FromJson<AztecRoadLightExport.Registration>(File.ReadAllText(file));
        var surfaces = AztecRoadLightExport.Surfaces(scene);
        if (registration.sections?.Length != surfaces.Length || registration.sun.y < .05f)
            throw new InvalidDataException("Re-export and render the current terrain sections.");
        var shader = Shader.Find(GroundShader);
        if (!shader || ShaderUtil.ShaderHasError(shader)) throw new InvalidOperationException("Road ground shader unavailable.");

        var maps = new Texture2D[surfaces.Length];
        for (int index = 0; index < surfaces.Length; index++) {
            var bounds = surfaces[index].bounds;
            var rect = registration.sections[index];
            string path = AztecRoadLightExport.SectionMap(index + 1);
            if (!File.Exists(path) || rect.x > bounds.min.x || rect.y > bounds.min.z ||
                rect.z < bounds.max.x || rect.w < bounds.max.z)
                throw new InvalidDataException("Missing or stale canopy projection for " + surfaces[index].name);
            maps[index] = ImportMask(path, true);
        }
        var detail = ImportMask(AztecRoadLightExport.Detail, false);
        for (int index = 0; index < surfaces.Length; index++)
            ApplySection(surfaces[index], index + 1, shader, maps[index], detail, registration.sections[index], registration.sun);
        SceneView.RepaintAll();
    }

    static Texture2D ImportMask(string path, bool worldMap)
    {
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Default;
        importer.sRGBTexture = false;
        importer.isReadable = false;
        importer.alphaSource = TextureImporterAlphaSource.None;
        importer.mipmapEnabled = true;
        importer.filterMode = FilterMode.Trilinear;
        importer.anisoLevel = 2;
        importer.wrapMode = worldMap ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
        importer.maxTextureSize = worldMap ? 1024 : 512;
        foreach (var target in new[] { "Standalone", "Android" }) {
            var settings = importer.GetPlatformTextureSettings(target);
            settings.overridden = true;
            settings.maxTextureSize = importer.maxTextureSize;
            settings.format = target=="Android" ? TextureImporterFormat.ASTC_6x6 :
                (worldMap ? TextureImporterFormat.BC5 : TextureImporterFormat.BC4);
            importer.SetPlatformTextureSettings(settings);
        }
        importer.SaveAndReimport();
        var mask = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (!mask || mask.width != importer.maxTextureSize || mask.height != importer.maxTextureSize)
            throw new InvalidDataException("Unexpected canopy resolution for " + path);
        return mask;
    }

    internal static Material Surface(int section, bool apron = false)
    {
        string name = apron ? "River apron" : "River dirt";
        string path = section switch {
            1 => apron ? AztecJungleCourse.Folder + "River apron.mat" : GroundMaterial,
            5 => HillMaterial,
            6 => AztecEveningCanopy.Plateau,
            _ => AztecJungleCourse.Folder + name + " " + section + ".mat"
        };
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material) return material;
        var template = AssetDatabase.LoadAssetAtPath<Material>(section == 5 ? OriginalHill : GroundMaterial);
        if (!template || section == 6) throw new FileNotFoundException("Missing ground material", path);
        material = new Material(template) { name = Path.GetFileNameWithoutExtension(path) };
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    static void ApplySection(MeshRenderer road, int section, Shader shader, Texture2D map, Texture2D detail,
        Vector4 bounds, Vector3 sun)
    {
        var materials = road.sharedMaterials;
        bool changed = AztecEveningCanopy.ExcludeFromBake(road);
        float scaleX = 1 / (bounds.z - bounds.x);
        float scaleZ = 1 / (bounds.w - bounds.y);
        var registration = new Vector4(scaleX, scaleZ, -bounds.x * scaleX, -bounds.y * scaleZ);
        for (int slot = 0; slot < materials.Length; slot++) {
            var material = Surface(section, slot == 1);
            material.shader = shader;
            SetSurface(material, section switch { 5 => 2, 6 => 4, _ => slot });
            material.SetTexture("_RoadCanopy", map);
            material.SetTexture("_LeafPenumbra", detail);
            material.SetVector("_RoadMapST", registration);
            material.SetVector("_RoadSun", sun);
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            changed |= materials[slot] != material;
            materials[slot] = material;
        }
        var serialized = new SerializedObject(road);
        var scale = serialized.FindProperty("m_ScaleInLightmap");
        if (!changed && scale.floatValue == 0) return;
        Undo.RecordObject(road, "Assign ground canopy lighting");
        scale.floatValue = 0;
        serialized.ApplyModifiedProperties();
        road.sharedMaterials = materials;
        PrefabUtility.RecordPrefabInstancePropertyModifications(road);
        EditorSceneManager.MarkSceneDirty(road.gameObject.scene);
    }
}
