using System;
using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;

[ScriptedImporter(6, "escarpment", 210)]
public sealed class EscarpmentImporter : ScriptedImporter
{
    internal const string Folder = "Assets/Models/azec/Canyon Escarpments/";
    internal static readonly string[] Sectors = { "Temple bank", "Zipline bank", "Lower ascent", "Upper ascent" };
    internal static readonly Vector3[] Origins = {
        new Vector3(50,120,1140), new Vector3(100,120,1080), new Vector3(-200,110,810), new Vector3(-100,120,795)
    };

    public override void OnImportAsset(AssetImportContext ctx)
    {
        var name = Path.GetFileNameWithoutExtension(ctx.assetPath);
        int sector = Array.IndexOf(Sectors, name);
        if (sector < 0) throw new InvalidDataException("Unknown exterior cliff sector " + name);
        var materialPath = Folder + "Weathered escarpment.mat";
        ctx.DependsOnSourceAsset(materialPath);
        var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if (!material) throw new FileNotFoundException("Missing escarpment material", materialPath);
        var root = new GameObject(name);
        var river = sector < 2 ? new CanyonRiverStages(ctx) : null;
        using (var data = new BinaryReader(File.OpenRead(ctx.assetPath)))
        {
            int version = data.ReadInt32();
            if (version < 3 || version > 5) throw new InvalidDataException("Unsupported cliff bake.");
            var plants = version >= 4 ? LoadRimPlants(ctx) : null;
            int count = data.ReadInt32();
            for (int i = 0; i < count; i++) ReadSectorTile(ctx, data, material, root.transform, Origins[sector], plants, version, river);
            if (data.BaseStream.Position != data.BaseStream.Length) throw new InvalidDataException("Unexpected cliff data.");
        }
        ctx.AddObjectToAsset("escarpment", root);
        ctx.SetMainObject(root);
    }

    static void ReadSectorTile(AssetImportContext ctx, BinaryReader data, Material mat, Transform root, Vector3 origin, GameObject[] plants, int version, CanyonRiverStages river)
    {
        string key = data.ReadInt32() + "_" + data.ReadInt32();
        var tile = new GameObject("Rock face " + key);
        tile.transform.SetParent(root, false);
        tile.transform.localPosition = ReadVector(data) - origin;
        var lods = new LOD[3];
        var thresholds = new[] { .70f, .32f, 0f };
        for (int level = 0; level < lods.Length; level++)
        {
            var mesh = ReadMesh(data, key + " LOD " + level, out int collisionIndices);
            river?.Apply(mesh, origin + tile.transform.localPosition);
            ctx.AddObjectToAsset(mesh.name, mesh);
            var child = new GameObject("LOD " + level);
            child.transform.SetParent(tile.transform, false);
            GameObjectUtility.SetStaticEditorFlags(child, StaticEditorFlags.BatchingStatic);
            child.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = child.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = mat;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            lods[level] = new LOD(thresholds[level], new Renderer[] { renderer });
            if (level == 1)
            {
                if (version == 5) ReadClimbCollision(ctx, tile, data);
                else AddCollision(ctx, tile, mesh, data, collisionIndices);
            }
        }
        if (plants != null) AddRimPlants(ctx, data, tile, plants, lods);
        var group = tile.AddComponent<LODGroup>();
        group.SetLODs(lods);
        group.RecalculateBounds();
        group.size = Mathf.Min(group.size, 50f);
    }

    static GameObject[] LoadRimPlants(AssetImportContext ctx)
    {
        const string folder = AztecRiverbankImport.Art;
        var names = new[] { "Lip fern", "Trailing pepper", "Pepper understory" };
        var plants = new GameObject[names.Length];
        ctx.DependsOnSourceAsset(AztecRiverbankImport.MeshAsset);
        for (int i = 0; i < names.Length; i++)
        {
            string path = folder + names[i] + ".prefab";
            ctx.DependsOnSourceAsset(path);
            plants[i] = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!plants[i] || !plants[i].TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh
                || !plants[i].TryGetComponent<MeshRenderer>(out var renderer) || !renderer.sharedMaterial)
                throw new InvalidDataException("Missing riverbank plant " + path);
        }
        return plants;
    }

    static void AddRimPlants(AssetImportContext ctx, BinaryReader data, GameObject tile, GameObject[] plants, LOD[] lods)
    {
        int count = data.ReadInt32();
        if (count == 0) return;
        if (count < 0 || count > 4096) throw new InvalidDataException("Invalid rim plant count");
        var near = new List<CombineInstance>(count);
        var middle = new List<CombineInstance>();
        for (int i = 0; i < count; i++)
        {
            var foot = ReadVector(data);
            float yaw = data.ReadSingle();
            float size = data.ReadSingle();
            int kind = data.ReadInt32();
            if (kind < 0 || kind >= plants.Length) throw new InvalidDataException("Unknown rim plant");
            var source = plants[kind];
            var rotation = Quaternion.Euler(0, yaw, 0) * source.transform.localRotation;
            var instance = new CombineInstance {
                mesh = source.GetComponent<MeshFilter>().sharedMesh,
                transform = Matrix4x4.TRS(foot, rotation, new Vector3(size * 1.16f, size, size))
            };
            near.Add(instance);
            if (i % 3 == 0) middle.Add(instance);
        }
        var material = plants[0].GetComponent<MeshRenderer>().sharedMaterial;
        for (int level = 0; level < 2; level++)
        {
            var instances = level == 0 ? near : middle;
            var mesh = new Mesh { name = tile.name + " planted lip " + level };
            int vertices = 0;
            foreach (var instance in instances) vertices += instance.mesh.vertexCount;
            if (vertices > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.CombineMeshes(instances.ToArray(), true, true);
            ctx.AddObjectToAsset(mesh.name, mesh);
            var leaves = new GameObject("Overhanging ferns " + level);
            leaves.transform.SetParent(tile.transform, false);
            GameObjectUtility.SetStaticEditorFlags(leaves, StaticEditorFlags.BatchingStatic);
            leaves.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = leaves.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            lods[level].renderers = new Renderer[] { lods[level].renderers[0], renderer };
        }
    }

    static Vector3 ReadVector(BinaryReader data) => new Vector3(data.ReadSingle(),data.ReadSingle(),data.ReadSingle());

    static Mesh ReadMesh(BinaryReader data, string name, out int collisionIndices)
    {
        int vertices = data.ReadInt32(), indices = data.ReadInt32();
        collisionIndices = data.ReadInt32();
        if (vertices < 3 || vertices > 1000000 || indices < 3 || indices % 3 != 0 || collisionIndices < 3 || collisionIndices>indices || collisionIndices%3!=0)
            throw new InvalidDataException("Invalid cliff mesh " + name);
        var pos = new Vector3[vertices];
        var normals = new Vector3[vertices];
        var colors = new Color32[vertices];
        var triangles = new int[indices];
        for (int i=0; i<vertices; i++) pos[i] = ReadVector(data);
        for (int i=0; i<vertices; i++) normals[i] = ReadVector(data);
        for (int i=0; i<vertices; i++) colors[i] = new Color32(data.ReadByte(),data.ReadByte(),data.ReadByte(),data.ReadByte());
        for (int i=0; i<indices; i++)
        {
            int vertex = data.ReadInt32();
            if ((uint)vertex >= (uint)vertices) throw new InvalidDataException("Invalid triangle in cliff mesh " + name);
            triangles[i] = vertex;
        }
        var mesh = new Mesh { name = name, indexFormat = vertices > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        mesh.vertices = pos;
        mesh.normals = normals;
        mesh.colors32 = colors;
        mesh.triangles = triangles;
        return mesh;
    }

    // The climb has a one-sided visible escarpment and a separate, closed collision hull.
    static void ReadClimbCollision(AssetImportContext ctx, GameObject tile, BinaryReader data)
    {
        int vertexCount = data.ReadInt32(), indexCount = data.ReadInt32();
        if (vertexCount < 3 || vertexCount > 1000000 || indexCount < 3 || indexCount % 3 != 0)
            throw new InvalidDataException("Invalid climb collider " + tile.name);
        var positions = new Vector3[vertexCount];
        for (int i = 0; i < positions.Length; i++) positions[i] = ReadVector(data);
        var indices = new int[indexCount];
        for (int i = 0; i < indices.Length; i++) indices[i] = data.ReadInt32();
        var hull = new Mesh { name = tile.name + " collision 0",
            indexFormat = vertexCount > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        hull.vertices = positions;
        hull.triangles = indices;
        ctx.AddObjectToAsset(hull.name, hull);
        tile.AddComponent<MeshCollider>().sharedMesh = hull;
    }

    static void AddCollision(AssetImportContext ctx, GameObject tile, Mesh mesh, BinaryReader data, int rockIndexCount)
    {
        int specialCount = data.ReadInt32();
        if (specialCount == 0 && rockIndexCount==mesh.GetIndexCount(0))
        {
            tile.AddComponent<MeshCollider>().sharedMesh = mesh;
            return;
        }
        // Two faces on the zipline bank use the world's Default2 physics layer.
        // Keep that distinction at the physical surface, independent of the visual LOD.
        var indices = mesh.triangles;
        var special = new bool[rockIndexCount / 3];
        for (int i=0; i<specialCount; i++) special[data.ReadInt32()] = true;
        var sets = new[] { new List<int>(), new List<int>() };
        for (int t=0; t<special.Length; t++)
        {
            var set = sets[special[t] ? 1 : 0];
            for(int j=0; j<3; j++) set.Add(indices[t*3+j]);
        }
        for (int set=0; set<sets.Length; set++)
        {
            if (sets[set].Count == 0) continue;
            // Trim vertices to the collision triangles. Hanging plants have no collision.
            var source=mesh.vertices;
            var used=new Dictionary<int,int>();
            var verts=new List<Vector3>();
            var triangles=sets[set];
            for (int i=0; i<triangles.Count; i++)
            {
                int original=triangles[i];
                if (!used.TryGetValue(original,out int local))
                {
                    local=verts.Count;
                    used.Add(original,local);
                    verts.Add(source[original]);
                }
                triangles[i]=local;
            }
            var shape = new Mesh { name=tile.name + " collision " + set, indexFormat=mesh.indexFormat };
            shape.SetVertices(verts);
            shape.SetTriangles(triangles,0);
            ctx.AddObjectToAsset(shape.name,shape);
            var child = new GameObject("Collision " + (set==0 ? "Default" : "Default2"));
            child.transform.SetParent(tile.transform,false);
            child.layer = set==0 ? 0 : LayerMask.NameToLayer("Default2");
            child.AddComponent<MeshCollider>().sharedMesh=shape;
        }
    }
}
