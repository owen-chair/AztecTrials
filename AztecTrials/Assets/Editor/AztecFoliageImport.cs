using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

internal static class AztecFoliageImport
{
    internal const string BarkDetail = AztecRiverbankImport.Trees + "tree1/Bark grain.png";
    [Serializable] internal class Bundle { public Shape[] meshes; }
    [Serializable] internal class Shape
    {
        public string name;
        public float[] positions;
        public float[] normals;
        public float[] uv;
        public int[] rgb;
        public int[] indices;
        public float[] crownFrame;
    }

    internal static Texture2D ImportAtlas(string source, string path, bool albedo)
    {
        File.Copy(Path.Combine(source, Path.GetFileName(path)), path, true);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Default;
        importer.sRGBTexture = albedo;
        importer.alphaSource = albedo ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
        importer.alphaIsTransparency = albedo;
        bool bark = path == BarkDetail;
        importer.maxTextureSize = albedo || bark ? 1024 : 512;
        importer.wrapMode = bark ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
        importer.filterMode = FilterMode.Trilinear;
        importer.anisoLevel = bark ? 4 : 1;
        importer.mipmapEnabled = true;
        importer.mipMapsPreserveCoverage = albedo;
        importer.alphaTestReferenceValue = .39f;
        importer.isReadable = false;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
        if (bark)
        {
            var desktop = importer.GetPlatformTextureSettings("Standalone");
            desktop.overridden = true;
            desktop.maxTextureSize = importer.maxTextureSize;
            desktop.format = TextureImporterFormat.BC5;
            importer.SetPlatformTextureSettings(desktop);
        }
        var mobile = importer.GetPlatformTextureSettings("Android");
        mobile.overridden = true;
        mobile.maxTextureSize = importer.maxTextureSize;
        mobile.format = TextureImporterFormat.ASTC_6x6;
        importer.SetPlatformTextureSettings(mobile);
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    internal static void BindBark(Material material)
    {
        if (!material.HasProperty("_BarkDetail")) return;
        var grain = AssetDatabase.LoadAssetAtPath<Texture2D>(BarkDetail);
        if (!grain) throw new FileNotFoundException("Import Tree 1 to generate the shared bark grain.", BarkDetail);
        material.SetTexture("_BarkDetail", grain);
        bool palm = material.IsKeywordEnabled("PALM_CROWN_VIEWS");
        const float trunkUWidth = .875f * 508f / 2048f;
        var grainSettings = palm
            ? new Vector4(2048f / 244f, 6 * 1024f / 372f, 0, 1.35f)
            : new Vector4(5 / trunkUWidth, 4.5f * 2048f / 508f, 1.65f, 0);
        material.SetVector("_BarkGrain", grainSettings);
    }

    internal static Material ConfigureMaterial(string path, Shader shader, Texture texture, Texture normals, Color tint, bool palmViews = false)
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!material)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        // Clear the former shader's serialized samplers as well as its keywords. The
        // descriptor already references this material, so its GUID is kept intact.
        var clean = new Material(shader) { name = Path.GetFileNameWithoutExtension(path), enableInstancing = true };
        clean.SetTexture("_MainTex", texture);
        clean.SetTexture("_CrownNormals", normals);
        clean.SetColor("_Color", tint);
        clean.SetFloat("_Cutoff", .39f);
        clean.doubleSidedGI = true;
        if (palmViews) clean.EnableKeyword("PALM_CROWN_VIEWS");
        BindBark(clean);
        AztecEveningCanopy.Bind(clean);
        EditorUtility.CopySerialized(clean, material);
        UnityEngine.Object.DestroyImmediate(clean);
        EditorUtility.SetDirty(material);
        return material;
    }

    internal static Mesh[] ImportMeshes(string geometry, Bundle input)
    {
        var existing = AssetDatabase.LoadAllAssetsAtPath(geometry).OfType<Mesh>().ToDictionary(m => m.name);
        // Unity names the main object after the asset file. Match it by role so
        // repeated imports retain its file ID and every existing child mesh.
        var main = AssetDatabase.LoadMainAssetAtPath(geometry);
        if (main is Mesh mainMesh) existing[input.meshes[0].name] = mainMesh;
        else if (main) throw new InvalidDataException(geometry + " already contains a different asset type.");
        var meshes = new List<Mesh>();
        foreach (var shape in input.meshes)
        {
            int count = shape.positions.Length / 3;
            if (count == 0 || shape.uv.Length != count * 2 || shape.normals.Length != count * 3 || shape.rgb.Length != count * 3 ||
                shape.indices.Length % 3 != 0 || shape.indices.Any(i => i < 0 || i >= count))
                throw new InvalidDataException(shape.name);
            var pos = new Vector3[count];
            var normals = new Vector3[count];
            var uv = new Vector2[count];
            var colors = new Color32[count];
            for (int i = 0; i < count; ++i)
            {
                int j = 3 * i;
                pos[i] = new Vector3(shape.positions[j], shape.positions[j + 1], shape.positions[j + 2]);
                normals[i] = new Vector3(shape.normals[j], shape.normals[j + 1], shape.normals[j + 2]);
                uv[i] = new Vector2(shape.uv[i * 2], shape.uv[i * 2 + 1]);
                colors[i] = new Color32((byte)shape.rgb[j], (byte)shape.rgb[j + 1], (byte)shape.rgb[j + 2], 255);
            }
            bool create = !existing.TryGetValue(shape.name, out var mesh);
            if (create) mesh = new Mesh { name = shape.name };
            mesh.Clear(false);
            mesh.vertices = pos;
            mesh.normals = normals;
            mesh.uv = uv;
            mesh.colors32 = colors;
            mesh.SetTriangles(shape.indices, 0, true);
            if (shape.crownFrame != null && shape.crownFrame.Length != 0)
            {
                // Supply the crown pivot and diameter in original tree space to the distant card.
                if (shape.crownFrame.Length != 4 || shape.crownFrame[3] <= 0)
                    throw new InvalidDataException(shape.name + " crown frame");
                var frame = new Vector4(shape.crownFrame[0], shape.crownFrame[1], shape.crownFrame[2], shape.crownFrame[3]);
                var frames = new List<Vector4>(count);
                for (int i = 0; i < count; ++i) frames.Add(uv[i].x > 1.5f ? frame : Vector4.zero);
                mesh.SetUVs(1, frames);
                var bounds = mesh.bounds;
                bounds.Encapsulate(new Bounds(new Vector3(frame.x, frame.y, frame.z), Vector3.one * frame.w));
                mesh.bounds = bounds;
            }
            mesh.Optimize();
            if (create)
            {
                if (meshes.Count == 0) AssetDatabase.CreateAsset(mesh, geometry);
                else AssetDatabase.AddObjectToAsset(mesh, geometry);
            }
            EditorUtility.SetDirty(mesh);
            meshes.Add(mesh);
        }
        return meshes.ToArray();
    }
}
