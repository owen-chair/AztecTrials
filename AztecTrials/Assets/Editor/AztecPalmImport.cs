using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

internal static class AztecPalmImport
{
    private const string Trees = "Assets/Models/azec/trees/";
    private const string Art = Trees + "palm1/";
    private const int LevelCount = 4;
    private const int PalmCount = 5;
    private static readonly float[] ScreenHeights = { .48f, .24f, .095f, 0f };

    [MenuItem("Tools/Environment/Import Palms")]
    public static void Import()
    {
        var source = Path.Combine(Application.dataPath, "../Temp/PalmAuthoring");
        var bundle = JsonUtility.FromJson<AztecFoliageImport.Bundle>(File.ReadAllText(Path.Combine(source, "meshes.json")));
        if (bundle?.meshes == null || bundle.meshes.Length != PalmCount * LevelCount)
            throw new InvalidDataException("Expected the five four-level palms from ArtSource/Palms/build_palms.py.");
        var shader = AssetDatabase.LoadAssetAtPath<Shader>(Trees + "tree1/Tree 1 Canopy.shader");
        if (!shader || ShaderUtil.ShaderHasError(shader)) throw new InvalidDataException("The canopy shader failed to import.");

        var atlas = AztecFoliageImport.ImportAtlas(source, Art + "Palm Atlas.png", true);
        var normals = AztecFoliageImport.ImportAtlas(source, Art + "Palm Crown Normals.png", false);
        var sun = AztecFoliageImport.ConfigureMaterial(Art + "Palm Canopy.mat", shader, atlas, normals, new Color(1f,.93f,.72f), true);
        AztecFoliageImport.ConfigureMaterial(Art + "Palm Canopy_shade.mat", shader, atlas, normals, new Color(.76f,.69f,.53f), true);

        var envelopes = new Bounds[PalmCount];
        for (int palm = 0; palm < PalmCount; palm++)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(palm));
            if (!prefab) throw new FileNotFoundException(PrefabPath(palm));
            var detailed = bundle.meshes[palm * LevelCount];
            // The four imported variants have a mesh on their original FBX-oriented root.
            // Keeping that renderer at LOD0 preserves prefab and scene references to it.
            var rootSpace = prefab.GetComponent<MeshRenderer>() ? Quaternion.Inverse(prefab.transform.localRotation) : Quaternion.identity;
            envelopes[palm] = FitNearMesh(detailed, rootSpace);
        }

        var meshes = AztecFoliageImport.ImportMeshes(Art + "Palm Meshes.asset", bundle);
        for (int palm = 0; palm < PalmCount; palm++) UpdatePrefab(palm, envelopes[palm], meshes, sun);
        AssetDatabase.SaveAssets();
    }

    private static string PrefabPath(int palm) => palm == 0 ? Art + "palm_lod0.prefab" : Trees + "tree pack/palm" + (palm + 1) + "_lod0.prefab";

    private static Bounds FitNearMesh(AztecFoliageImport.Shape shape, Quaternion rootSpace)
    {
        var bounds = new Bounds(new Vector3(shape.positions[0], shape.positions[1], shape.positions[2]), Vector3.zero);
        for (int i = 0; i < shape.positions.Length; i += 3)
        {
            var p = new Vector3(shape.positions[i], shape.positions[i + 1], shape.positions[i + 2]);
            bounds.Encapsulate(p);
            p = rootSpace * p;
            var n = rootSpace * new Vector3(shape.normals[i], shape.normals[i + 1], shape.normals[i + 2]);
            shape.positions[i] = p.x;
            shape.positions[i + 1] = p.y;
            shape.positions[i + 2] = p.z;
            shape.normals[i] = n.x;
            shape.normals[i + 1] = n.y;
            shape.normals[i + 2] = n.z;
        }
        return bounds;
    }

    private static void UpdatePrefab(int palm, Bounds envelope, Mesh[] meshes, Material material)
    {
        string path = PrefabPath(palm);
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            if (palm == 0)
            {
                foreach (string oldVisual in new[] { "palm_leaves_01", "palm_trunk_01_lod0" })
                {
                    var child = root.transform.Find(oldVisual);
                    if (child) UnityEngine.Object.DestroyImmediate(child.gameObject);
                }
            }

            var group = root.GetComponent<LODGroup>();
            if (!group) group = root.AddComponent<LODGroup>();
            var upright = Quaternion.Inverse(root.transform.localRotation);
            var levels = new LOD[LevelCount];
            for (int i = 0; i < LevelCount; i++)
            {
                var mesh = meshes[palm * LevelCount + i];
                var renderer = i == 0 ? root.GetComponent<MeshRenderer>() : null;
                if (!renderer)
                {
                    var childName = "Palm " + (palm + 1) + " LOD " + i;
                    var child = root.transform.Find(childName);
                    if (!child && i == 0) child = root.transform.Find(mesh.name);
                    if (!child)
                    {
                        child = new GameObject(childName, typeof(MeshFilter), typeof(MeshRenderer)).transform;
                        child.SetParent(root.transform, false);
                    }
                    child.name = childName;
                    child.gameObject.layer = root.layer;
                    child.localRotation = upright;
                    renderer = child.GetComponent<MeshRenderer>();
                }
                var go = renderer.gameObject;
                var flags = go == root ? GameObjectUtility.GetStaticEditorFlags(go) : StaticEditorFlags.OccludeeStatic;
                GameObjectUtility.SetStaticEditorFlags(go, flags & ~(StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI));
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                renderer.sharedMaterials = new[] { material };
                renderer.shadowCastingMode = i == 0 ? ShadowCastingMode.On : ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.receiveGI = ReceiveGI.LightProbes;
                renderer.scaleInLightmap = 0f;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                levels[i] = new LOD(ScreenHeights[i], new Renderer[] { renderer });
            }
            group.fadeMode = LODFadeMode.None;
            group.SetLODs(levels);
            group.localReferencePoint = upright * envelope.center;
            group.size = Mathf.Max(envelope.size.x, Mathf.Max(envelope.size.y, envelope.size.z));
            if (!PrefabUtility.SaveAsPrefabAsset(root, path)) throw new IOException(path);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }
}

