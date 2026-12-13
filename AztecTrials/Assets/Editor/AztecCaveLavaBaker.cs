using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

internal static class AztecCaveLavaBaker
{
    const string Folder = "Assets/Textures/Lava/";
    const string SkinPath = Folder + "Folded basalt.png";
    const string MaterialPath = "Assets/Models/azec/cave/lava.mat";
    const string Inlet = "Lava inlet", Outlet = "Lava outlet";

    [MenuItem("Tools/Environment/Bake Cave Lava Flow")]
    static void BakeMenu() => Debug.Log(BakeOpenScene());

    internal static string BakeOpenScene()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Bake cave lava in Edit Mode.");
        var temple = SceneManager.GetActiveScene().GetRootGameObjects().FirstOrDefault(t => t.name == "TempleInside");
        var room = temple ? temple.transform.Find("jumpRoom") : null;
        if (!room) throw new InvalidOperationException("Open the AztecTrials world containing the lava cave.");
        var lava = room.Find("lava");
        var liquid = lava ? lava.GetComponent<MeshFilter>() : null;
        var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        var shader = Shader.Find("Aztec/Molten basalt");
        if (!liquid || !liquid.sharedMesh || !mat || !shader || !File.Exists(SkinPath) ||
            liquid.GetComponent<MeshRenderer>().sharedMaterial != mat)
            throw new InvalidOperationException("Missing cave lava mesh, assigned material, shader or folded basalt tile.");
        var cave = RenderedRock(room, "cave");
        var midrock = RenderedRock(room, "cave_midrock");
        var old = lava.GetComponent<RiverFlowBaker.RiverFlowBakerComponent>();
        var originalInlet = old && old.UseManualEndpoints ? old.ManualStartPointWorld :
            lava.TransformPoint(new Vector3(-5.8120093f, -.5816254f, -10.060791f));
        var originalOutlet = old && old.UseManualEndpoints ? old.ManualEndPointWorld :
            lava.TransformPoint(new Vector3(-3.1067162f, -.5945016f, -10.875022f));
        var start = lava.Find(Inlet);
        var end = lava.Find(Outlet);
        var field = new AztecLavaFlowField(liquid, cave, midrock, start ? start.position : originalInlet, end ? end.position : originalOutlet);
        var flow = WriteMap("Cave current.png", field.Width, field.Height, field.Flow);
        var chart = WriteMap("Cave stream coordinates.png", field.Width, field.Height, field.Coordinates);
        var skin = Import(SkinPath, true);
        if (mat.shader != shader)
        {
            // Drop the river's saved samplers and keywords as part of the one-time migration.
            var clean = new Material(shader) { name = mat.name };
            try { EditorUtility.CopySerialized(clean, mat); }
            finally { Object.DestroyImmediate(clean); }
        }
        mat.SetTexture("_Current", flow);
        mat.SetTexture("_StreamChart", chart);
        mat.SetTexture("_Basalt", skin);
        mat.SetVector("_Field", new Vector4(field.Min.x, field.Min.y, 1f / field.Size.x, 1f / field.Size.y));
        mat.SetVector("_ChartSize", new Vector4(field.ChartSize.x, field.ChartSize.y, 0, 0));
        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssetIfDirty(mat);

        if (!start) Anchor(lava, Inlet, originalInlet);
        if (!end) Anchor(lava, Outlet, originalOutlet);
        if (old) Undo.DestroyObjectImmediate(old);
        var legacy = room.Find("flow adjustments");
        if (legacy && !legacy.gameObject.activeSelf && !legacy.CompareTag("EditorOnly"))
        {
            Undo.RecordObject(legacy.gameObject, "Retire legacy lava bake guides");
            legacy.gameObject.tag = "EditorOnly";
            PrefabUtility.RecordPrefabInstancePropertyModifications(legacy.gameObject);
            EditorSceneManager.MarkSceneDirty(room.gameObject.scene);
        }
        return "Cave lava baked. " + field.Report;
    }

    static MeshFilter RenderedRock(Transform room, string name)
    {
        var rock = room.Find(name + "/Vertex-lit rock");
        var filter = rock ? rock.GetComponent<MeshFilter>() : null;
        if (!filter || !filter.sharedMesh) throw new InvalidOperationException("Missing rendered cave rock: " + name);
        return filter;
    }

    static void Anchor(Transform parent, string name, Vector3 world)
    {
        var anchor = new GameObject(name) { tag = "EditorOnly" };
        Undo.RegisterCreatedObjectUndo(anchor, "Create lava flow anchor");
        anchor.transform.SetParent(parent, false);
        anchor.transform.position = world;
        EditorSceneManager.MarkSceneDirty(parent.gameObject.scene);
    }

    static Texture2D WriteMap(string name, int width, int height, Color32[] colors)
    {
        string path = Folder + name;
        var scratch = new Texture2D(width, height, TextureFormat.RGBA32, false, true);
        try
        {
            scratch.SetPixels32(colors);
            scratch.Apply(false);
            var bytes = scratch.EncodeToPNG();
            if (!File.Exists(path) || !File.ReadAllBytes(path).SequenceEqual(bytes))
            {
                File.WriteAllBytes(path, bytes);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            }
        }
        finally { Object.DestroyImmediate(scratch); }
        return Import(path, false);
    }

    static Texture2D Import(string path, bool tile)
    {
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        if (!imp) throw new InvalidOperationException("Cannot import " + path);
        imp.textureType = TextureImporterType.Default;
        imp.sRGBTexture = false;
        imp.isReadable = false;
        imp.alphaSource = TextureImporterAlphaSource.FromInput;
        imp.alphaIsTransparency = false;
        imp.mipmapEnabled = tile;
        imp.maxTextureSize = tile ? 1024 : 512;
        imp.streamingMipmaps = false;
        imp.npotScale = TextureImporterNPOTScale.None;
        imp.wrapMode = tile ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
        imp.filterMode = tile ? FilterMode.Trilinear : FilterMode.Bilinear;
        imp.anisoLevel = tile ? 2 : 1;
        imp.textureCompression = tile ? TextureImporterCompression.CompressedHQ : TextureImporterCompression.Uncompressed;
        var android = imp.GetPlatformTextureSettings("Android");
        android.name = "Android";
        android.overridden = true;
        android.format = tile ? TextureImporterFormat.ASTC_6x6 : TextureImporterFormat.RGBA32;
        android.maxTextureSize = imp.maxTextureSize;
        imp.SetPlatformTextureSettings(android);
        if (AssetDatabase.WriteImportSettingsIfDirty(path))
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
}
