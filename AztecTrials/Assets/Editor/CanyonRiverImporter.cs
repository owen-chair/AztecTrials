using System;
using System.IO;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;

// Geometry, contact field and both materials use the same metre-based bake in ArtSource/CanyonRiver.
[ScriptedImporter(6, "canyonriver", 215)]
public sealed class CanyonRiverImporter : ScriptedImporter
{
    internal const string Folder = "Assets/Models/azec/Canyon Rapids/";
    internal const string FilePath = Folder + "Canyon river.canyonriver";
    internal const string WaterMesh = "River surface";
    internal const string WaterMaterial = "Canyon whitewater";

    static T Dependency<T>(AssetImportContext ctx, string path) where T : UnityEngine.Object
    {
        ctx.DependsOnSourceAsset(path);
        var asset = AssetDatabase.LoadAssetAtPath<T>(path);
        if (!asset) throw new InvalidDataException("Missing river source " + path);
        return asset;
    }

    public override void OnImportAsset(AssetImportContext ctx)
    {
        var water = new Material(Dependency<Shader>(ctx, Folder + "Canyon Rapids.shader")) { name = WaterMaterial };
        water.SetTexture("_RiverField", Dependency<Texture2D>(ctx, Folder + "Current and breakers.png"));
        water.SetTexture("_Detail", Dependency<Texture2D>(ctx, Folder + "Whitewater detail.png"));
        var shore = new Material(Dependency<Shader>(ctx, Folder + "River Stone and Leaves.shader")) { name = "Wet limestone and riverside leaves" };
        var stone = Dependency<Texture2D>(ctx, "Assets/Models/azec/Canyon Escarpments/Weathered limestone.png");
        shore.SetTexture("_Stone", stone);
        water.SetTexture("_Stone", stone);
        shore.SetTexture("_Leaves", Dependency<Texture2D>(ctx, "Assets/Models/azec/trees/riverbank/Bank Foliage.png"));
        ctx.DependsOnArtifact(AztecEveningCanopy.Atlas);
        AztecEveningCanopy.Bind(shore);
        ctx.AddObjectToAsset("water-material", water);
        ctx.AddObjectToAsset("shore-material", shore);
        var root = new GameObject("Canyon river margins");
        using (var data = new BinaryReader(File.OpenRead(ctx.assetPath)))
        {
            if (data.ReadUInt32() != 0x31445052) throw new InvalidDataException("Unknown river bake");
            var surface = ReadMesh(data, WaterMesh);
            var bounds = surface.bounds;
            bounds.Expand(new Vector3(0,.35f,0)); // Local bounds include the animated water against exposed rock.
            surface.bounds = bounds;
            ctx.AddObjectToAsset("surface", surface);
            int count = data.ReadInt32();
            if (count < 1 || count > 256) throw new InvalidDataException("Invalid bank patch count");
            for (int i = 0; i < count; i++)
            {
                int id = data.ReadInt32();
                var patch = new GameObject("Riverbank " + id.ToString("00"));
                patch.transform.SetParent(root.transform, false);
                patch.transform.localPosition = new Vector3(data.ReadSingle(), data.ReadSingle(), data.ReadSingle());
                var lods = new LOD[3];
                // Distant whitewater still needs the rock silhouettes that break up its surface.
                var thresholds = new[] { .88f, .42f, 0f };
                for (int level = 0; level < lods.Length; level++)
                {
                    string key = "Bank " + id + " LOD " + level;
                    var mesh = ReadMesh(data, key);
                    ctx.AddObjectToAsset(key, mesh);
                    var child = new GameObject("LOD " + level);
                    child.transform.SetParent(patch.transform, false);
                    child.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var renderer = child.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = shore;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                    renderer.lightProbeUsage = LightProbeUsage.Off;
                    renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                    lods[level] = new LOD(thresholds[level], new Renderer[] { renderer });
                }
                var group = patch.AddComponent<LODGroup>();
                group.SetLODs(lods);
                group.RecalculateBounds();
                group.size = Mathf.Min(20f, group.size);
            }
            if (data.BaseStream.Position != data.BaseStream.Length) throw new InvalidDataException("Unexpected trailing river data");
        }
        ctx.AddObjectToAsset("river-margins", root);
        ctx.SetMainObject(root);
    }

    static Mesh ReadMesh(BinaryReader data, string name)
    {
        int n = data.ReadInt32();
        int count = data.ReadInt32();
        if (n < 3 || n > 65535 || count < 3 || count % 3 != 0) throw new InvalidDataException("Invalid " + name);
        var vertices = new Vector3[n];
        var uv = new Vector2[n];
        var metres = new Vector2[n];
        var colors = new Color32[n];
        var indices = new int[count];
        for (int i = 0; i < n; i++) vertices[i] = new Vector3(data.ReadSingle(), data.ReadSingle(), data.ReadSingle());
        for (int i = 0; i < n; i++)
        {
            uv[i] = new Vector2(data.ReadSingle(), data.ReadSingle());
            metres[i] = new Vector2(data.ReadSingle(), data.ReadSingle());
        }
        for (int i = 0; i < n; i++) colors[i] = new Color32(data.ReadByte(), data.ReadByte(), data.ReadByte(), data.ReadByte());
        for (int i = 0; i < count; i++)
        {
            indices[i] = data.ReadUInt16();
            if (indices[i] >= n) throw new InvalidDataException("Invalid index in " + name);
        }
        return new Mesh { name = name, vertices = vertices, uv = uv, uv3 = metres, colors32 = colors, triangles = indices };
    }
}
