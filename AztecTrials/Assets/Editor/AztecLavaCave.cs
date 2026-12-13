using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

internal static partial class AztecLavaCave
{
    const string Source = "Assets/Models/azec/cave/";
    const string Folder = Source + "Lava Cave/";
    const string Trees = "Assets/Models/azec/trees/";

    [MenuItem("Tools/Environment/Rebuild Lava Cave")]
    public static void Rebuild()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Rebuild the lava cave in Edit Mode.");
        var scene = SceneManager.GetActiveScene();
        var temple = scene.GetRootGameObjects().Single(g => g.name == "TempleInside");
        var room = temple.transform.Find("jumpRoom");
        if (!room) throw new InvalidOperationException("The lava cave is missing from the open world.");
        var cave = room.Find("cave"); var island = room.Find("cave_midrock"); var lava = room.Find("lava");
        var shader = Shader.Find("Aztec/Lava cave stone");
        var texture = RockLayers();
        if (!shader || !texture) throw new InvalidOperationException("Missing the vertex-light shader or cave rock.");
        if (!AssetDatabase.IsValidFolder(Folder.TrimEnd('/'))) AssetDatabase.CreateFolder(Source.TrimEnd('/'), "Lava Cave");

        var gallery = BuildRock(cave, island, lava, out var shellMesh, out var middleMesh);
        var mat = AssetDatabase.LoadAssetAtPath<Material>(Folder + "Cavern basalt.mat");
        if (!mat) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, Folder + "Cavern basalt.mat"); }
        mat.shader = shader;
        mat.mainTexture = texture;
        EditorUtility.SetDirty(mat);
        Install(cave, Save(shellMesh), mat, true);
        Install(island, Save(middleMesh), mat, true);
        AztecCaveLavaBaker.BakeOpenScene();
        Plant(room, gallery);
        Moonlight(room.Find("Cenote canopy"), cave.GetComponent<MeshCollider>());

        var torches = room.Find("torches");
        if (torches) Object.DestroyImmediate(torches.gameObject);
        var oldBakeLights = room.Find("spots");
        if (oldBakeLights) oldBakeLights.gameObject.SetActive(false);
        EditorSceneManager.MarkSceneDirty(scene);
        AssetDatabase.SaveAssets();
    }

    static AztecLavaCaveStone BuildRock(Transform cave, Transform island, Transform lava, out Mesh shellMesh, out Mesh middleMesh)
    {
        var caveSource = SourceMesh("cave");
        var islandSource = SourceMesh("cave_midrock");
        var temporary = new List<GameObject>();
        shellMesh = null;
        middleMesh = null;
        try
        {
            var liquid = SamplingCollider(lava, lava.GetComponent<MeshFilter>().sharedMesh, temporary);
            var shell = SamplingCollider(cave, caveSource, temporary);
            var rock = SamplingCollider(island, islandSource, temporary);
            Physics.SyncTransforms();
            var water = AztecLavaCaveStone.LavaSamples(liquid, shell, rock, liquid.bounds.center.y);
            var gallery = new AztecLavaCaveStone(cave, water);
            var middle = new AztecLavaCaveStone(island, water);
            gallery.Shape(caveSource, false);
            middle.Shape(islandSource, true);
            shellMesh = gallery.Mesh("Skylit cavern", rock);
            shell.sharedMesh = shellMesh;
            Physics.SyncTransforms();
            middleMesh = middle.Mesh("Middle landing", shell);
            return gallery;
        }
        catch
        {
            if (shellMesh) Object.DestroyImmediate(shellMesh);
            if (middleMesh) Object.DestroyImmediate(middleMesh);
            throw;
        }
        finally { foreach (var g in temporary) Object.DestroyImmediate(g); }
    }

    static Mesh SourceMesh(string name) =>
        AssetDatabase.LoadAllAssetsAtPath(Source + name + ".fbx").OfType<Mesh>().Single();

    static Texture2DArray RockLayers()
    {
        const string path = Folder + "Basalt layers.png";
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (!importer) throw new InvalidOperationException("Missing the packed basalt texture at " + path);
        var settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        if (settings.textureShape != TextureImporterShape.Texture2DArray || settings.flipbookColumns != 3 ||
            settings.flipbookRows != 1 || settings.npotScale != TextureImporterNPOTScale.None)
        {
            settings.textureShape = TextureImporterShape.Texture2DArray;
            settings.flipbookColumns = 3;
            settings.flipbookRows = 1;
            settings.npotScale = TextureImporterNPOTScale.None;
            importer.SetTextureSettings(settings);
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.mipmapEnabled = true;
            importer.alphaSource = TextureImporterAlphaSource.None;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2DArray>(path);
    }

    static MeshCollider SamplingCollider(Transform parent, Mesh mesh, List<GameObject> cleanup)
    {
        var g = new GameObject("Lava bake sampling") {hideFlags = HideFlags.HideAndDontSave};
        cleanup.Add(g);
        g.transform.SetParent(parent, false);
        var c = g.AddComponent<MeshCollider>();
        c.sharedMesh = mesh;
        return c;
    }
    static Mesh Save(Mesh fresh)
    {
        var path = Folder + fresh.name + ".asset";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing) return AztecJungleCourse.UpdateMesh(existing, fresh);
        AssetDatabase.CreateAsset(fresh, path);
        return fresh;
    }
    static void Install(Transform target, Mesh mesh, Material material, bool solid)
    {
        // LightingData stores the imported renderers' file IDs and rebinds their old atlas on
        // scene load. Keep the driving collider on its authored transform and give the baked
        // surface its own renderer, as on the boulder tunnel.
        if (solid)
        {
            var old = target.GetComponent<MeshRenderer>();
            if (old) Undo.DestroyObjectImmediate(old);
            var oldFilter = target.GetComponent<MeshFilter>();
            if (oldFilter) Undo.DestroyObjectImmediate(oldFilter);
            var col = target.GetComponent<MeshCollider>();
            col.sharedMesh = null; col.sharedMesh = mesh;
            PrefabUtility.RecordPrefabInstancePropertyModifications(col);
            target = Child(target, "Vertex-lit rock");
            target.gameObject.layer = col.gameObject.layer;
        }
        var f = target.GetComponent<MeshFilter>();
        if (!f) f = target.gameObject.AddComponent<MeshFilter>();
        var r = target.GetComponent<MeshRenderer>();
        if (!r) r = target.gameObject.AddComponent<MeshRenderer>();
        f.sharedMesh = mesh; r.sharedMaterial = material;
        r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
        r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        r.scaleInLightmap = 0; r.lightmapIndex = -1; r.realtimeLightmapIndex = -1;
        r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        var flags = GameObjectUtility.GetStaticEditorFlags(target.gameObject);
        GameObjectUtility.SetStaticEditorFlags(target.gameObject, flags & ~(StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic));
        PrefabUtility.RecordPrefabInstancePropertyModifications(target.gameObject);
        PrefabUtility.RecordPrefabInstancePropertyModifications(f); PrefabUtility.RecordPrefabInstancePropertyModifications(r);
    }

    static Transform Child(Transform parent, string name)
    {
        var t = parent.Find(name);
        if (!t) { t = new GameObject(name).transform; t.SetParent(parent, false); }
        return t;
    }
    static void Plant(Transform room, AztecLavaCaveStone shell)
    {
        // Keep the plant mesh close to its pivot for the mobile vertex path.
        var grove = Child(room, "Cenote canopy");
        grove.position = AztecLavaCaveStone.Eye;
        var tree = AssetDatabase.LoadAssetAtPath<GameObject>(Trees + "tree1/tree_lod0.prefab");
        var dayCanopy = tree.GetComponentInChildren<MeshRenderer>(true).sharedMaterial;
        var nightCanopy = MoonMaterial("Cenote night canopy", dayCanopy.shader.name, dayCanopy);
        var foot = new Vector3(-.102f, 0, -.139f);
        float[] positions = { 13, 62, 119, 167, 230, 311 };
        float[] sizes = { 8.6f, 4.8f, 7.8f, 5.6f, 7.6f, 5.9f };
        for (int i = 0; i < positions.Length; i++)
        {
            var name = "Rim tree " + (i + 1);
            var t = grove.Find(name);
            if (!t) t = ((GameObject)PrefabUtility.InstantiatePrefab(tree, grove)).transform;
            var p = shell.Soil(positions[i], 2.7f + i % 3);
            var inward = Vector3.ProjectOnPlane(AztecLavaCaveStone.Eye - p, Vector3.up).normalized;
            t.name = name;
            t.rotation = Quaternion.AngleAxis(8 + i % 4, Vector3.Cross(Vector3.up, inward)) * Quaternion.Euler(0, 75*i+19, 0);
            t.localScale = new Vector3(sizes[i]*1.10f, sizes[i], sizes[i]*1.04f);
            t.position = p - t.rotation * Vector3.Scale(foot, t.localScale) - Vector3.up * .22f;
            PrefabUtility.RecordPrefabInstancePropertyModifications(t);
            PrefabUtility.RecordPrefabInstancePropertyModifications(t.gameObject);
            foreach (var renderer in t.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (renderer.sharedMaterial == nightCanopy) continue;
                renderer.sharedMaterial = nightCanopy;
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            }
        }

        string[] forms = {"Lip fern", "Trailing pepper", "Fern understory", "Pepper understory"};
        var prefabs = forms.Select(s => AssetDatabase.LoadAssetAtPath<GameObject>(Trees+"riverbank/"+s+".prefab")).ToArray();
        var meshes = prefabs.Select(p => p.GetComponent<MeshFilter>().sharedMesh).ToArray();
        var dayFringe = prefabs[0].GetComponent<MeshRenderer>().sharedMaterial;
        var material = MoonMaterial("Cenote night understory", dayFringe.shader.name, dayFringe);
        var leaves = new List<CombineInstance>();
        var random = new System.Random(419);
        float Between(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
        // Unequal runs of fronds leave stretches of naked, fractured rock between clusters.
        foreach (float centre in new float[]{8,36,62,83,111,133,162,201,224,246,275,303,339})
        {
            int count = random.Next(3, 6);
            for (int i=0;i<count;i++)
            {
                bool fringe = i%3!=2;
                int kind = fringe ? random.Next(0,2) : random.Next(2,4);
                float angle = centre + i*Between(1.4f,3.9f)-3;
                var p = shell.Soil(angle, fringe ? Between(.0f,.26f) : Between(.75f,2.55f));
                p.y -= .12f;
                var inward = Vector3.ProjectOnPlane(AztecLavaCaveStone.Eye-p,Vector3.up);
                var rotation = Quaternion.AngleAxis(Between(-22,22),Vector3.up) * Quaternion.LookRotation(inward) * prefabs[kind].transform.rotation;
                float size = fringe ? Between(1.43f,2.18f) : Between(1.05f,1.65f);
                leaves.Add(new CombineInstance{mesh=meshes[kind],transform=Matrix4x4.TRS(p-grove.position,rotation,new Vector3(size*1.27f,size,size))});
            }
        }
        var combined = new Mesh{name="Cenote ferns"};
        combined.CombineMeshes(leaves.ToArray(),true,true);
        Install(Child(grove,"Fern and pepper fringe"),Save(combined),material,false);
    }
}

