using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class AztecTempleMasonry
{
    internal const string BodyModel = "Assets/Models/azec/temple/temple_uvmapped_merged.fbx";
    internal const string Folder = "Assets/Models/azec/temple/Weathered exterior/";
    internal const string Art = Folder + "Canyon temple.templestone";
    const string BodyPath = "temple canyon/temple/temple_uvmapped_merged";
    internal const string Courses = Folder + "Temple courses.templecourses";

    static MeshFilter Body()
    {
        var scene = SceneManager.GetActiveScene();
        if (scene.path != "Assets/Scenes/VRCDefaultWorldScene.unity" || EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Open the Aztec world in Edit Mode.");
        var go = GameObject.Find(BodyPath);
        if (!go || !go.GetComponent<MeshCollider>() || !go.GetComponent<MeshFilter>())
            throw new InvalidOperationException("Missing exterior temple or its driving collider.");
        return go.GetComponent<MeshFilter>();
    }

    [MenuItem("Tools/Aztec/Exterior/Install weathered temple")]
    public static void Install()
    {
        var filter = Body();
        var r = filter.GetComponent<MeshRenderer>();
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(Art);
        var art = AssetDatabase.LoadAllAssetsAtPath(Art);
        var mat = art.OfType<Material>().Single();
        var distant = art.OfType<Mesh>().Single(m => m.name == "Distant terraces");
        if (!mesh || !mat || !mat.shader || !mat.mainTexture || AssetDatabase.GetAssetPath(filter.GetComponent<MeshCollider>().sharedMesh) != BodyModel)
            throw new InvalidDataException("Incomplete exterior temple art.");
        var child = filter.transform.Find("Distant temple masonry");
        var group = filter.GetComponent<LODGroup>();
        var courses = AssetDatabase.LoadAssetAtPath<GameObject>(Courses);
        if (!courses) throw new InvalidDataException("Missing individual temple courses.");
        var courseArt = AssetDatabase.LoadAllAssetsAtPath(Courses);
        var sealMaterial = courseArt.OfType<Material>().Single(m => m.name == "Carved door sandstone");
        var facing = filter.transform.Find("Individual masonry");
        if (group && child && facing &&
            child.GetComponent<MeshFilter>().sharedMesh == distant && filter.sharedMesh == mesh &&
            r.sharedMaterials.Length == 1 && r.sharedMaterial == mat && group.GetLODs().Length == 2)
        {
            if (FitPortal(filter.transform.parent, courseArt, mat, sealMaterial)) SaveTemple(filter);
            return;
        }
        Undo.RecordObjects(new UnityEngine.Object[] { filter, r }, "Weather exterior temple");
        filter.sharedMesh = mesh;
        r.sharedMaterials = new[] { mat };
        var so = new SerializedObject(r);
        // Its evening light is in the mesh. Keep its ability to cast shadows on adjacent ground.
        so.FindProperty("m_ScaleInLightmap").floatValue = 0;
        so.ApplyModifiedProperties();
        PrefabUtility.RecordPrefabInstancePropertyModifications(filter);
        PrefabUtility.RecordPrefabInstancePropertyModifications(r);
        if (!child)
        {
            var go = new GameObject("Distant temple masonry", typeof(MeshFilter), typeof(MeshRenderer));
            Undo.RegisterCreatedObjectUndo(go, "Fit distant temple masonry");
            go.transform.SetParent(filter.transform, false);
            go.layer = filter.gameObject.layer;
            child = go.transform;
        }
        var farFilter = child.GetComponent<MeshFilter>();
        var farRenderer = child.GetComponent<MeshRenderer>();
        farFilter.sharedMesh = distant;
        farRenderer.sharedMaterial = mat;
        farRenderer.shadowCastingMode = r.shadowCastingMode;
        farRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        farRenderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        if (!facing)
        {
            var stones = (GameObject)PrefabUtility.InstantiatePrefab(courses, filter.transform);
            stones.name = "Individual masonry";
            Undo.RegisterCreatedObjectUndo(stones, "Fit individual masonry");
        }
        if (!group) group = Undo.AddComponent<LODGroup>(filter.gameObject);
        group.SetLODs(new[] { new LOD(.54f, new Renderer[] { r }), new LOD(0f, new Renderer[] { farRenderer }) });
        group.localReferencePoint = mesh.bounds.center;
        // The imported root scales the horizontal axes nearly 19 times more than Y.
        group.size = 28f / Mathf.Max(filter.transform.lossyScale.x, filter.transform.lossyScale.z);
        FitPortal(filter.transform.parent, courseArt, mat, sealMaterial);
        SaveTemple(filter);
    }

    static bool FitPortal(Transform temple, UnityEngine.Object[] assets, Material limestone, Material seal)
    {
        bool changed = RestoreDoorSurface(temple, "innertop", "smoothstone_doorlight.mat");
        changed |= RestoreDoorSurface(temple, "temple_uvmapped_merged_door", "smoothstone probelight.mat");
        // The switch, plinth and outer jamb are part of the weathered facade.
        for(int i=0;i<3;i++)
        {
            var part=temple.Find(TempleBakeContext.PartNames[i]);
            if (!part) throw new InvalidDataException("Missing temple entrance part "+TempleBakeContext.PartNames[i]);
            var mf=part.GetComponent<MeshFilter>();
            var renderer=part.GetComponent<MeshRenderer>();
            var mesh=assets.OfType<Mesh>().Single(m=>m.name==TempleBakeContext.Models[i]+" sandstone");
            var material=i==0 ? seal : limestone;
            if (mf.sharedMesh==mesh && renderer.sharedMaterial==material) continue;
            Undo.RecordObjects(new UnityEngine.Object[]{mf,renderer},"Fit temple entrance limestone");
            mf.sharedMesh=mesh;
            renderer.sharedMaterial=material;
            renderer.lightProbeUsage=UnityEngine.Rendering.LightProbeUsage.Off;
            renderer.reflectionProbeUsage=UnityEngine.Rendering.ReflectionProbeUsage.Off;
            renderer.lightmapIndex=-1;
            var properties=new SerializedObject(renderer);
            properties.FindProperty("m_ScaleInLightmap").floatValue=0;
            properties.ApplyModifiedProperties();
            PrefabUtility.RecordPrefabInstancePropertyModifications(mf);
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            changed=true;
        }
        return changed;
    }

    // Older exterior installs overrode the two FBXs used by the moving sunlight effect.
    // Reverting their mesh overrides restores the authored texture UVs and the private room map's UVs.
    static bool RestoreDoorSurface(Transform temple, string partName, string materialName)
    {
        var part = temple.Find(partName);
        if (!part) throw new InvalidDataException("Missing temple doorway part " + partName);
        var filter = part.GetComponent<MeshFilter>();
        var renderer = part.GetComponent<MeshRenderer>();
        bool replacedMesh = AssetDatabase.GetAssetPath(filter.sharedMesh) == Courses;
        bool replacedMaterial = AssetDatabase.GetAssetPath(renderer.sharedMaterial) == Courses;
        if (!replacedMesh && !replacedMaterial) return false;

        var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Models/azec/temple/" + materialName);
        if (!material || !PrefabUtility.GetCorrespondingObjectFromSource(filter))
            throw new InvalidDataException("Cannot resolve original doorway assets for " + partName);
        if (replacedMesh)
        {
            var mesh = new SerializedObject(filter).FindProperty("m_Mesh");
            PrefabUtility.RevertPropertyOverride(mesh, InteractionMode.AutomatedAction);
        }
        if (replacedMaterial)
        {
            Undo.RecordObject(renderer, "Restore temple doorway lighting");
            renderer.sharedMaterial = material;
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
        }
        return true;
    }

    static void SaveTemple(MeshFilter filter)
    {
        EditorSceneManager.MarkSceneDirty(filter.gameObject.scene);
        if (!EditorSceneManager.SaveScene(filter.gameObject.scene)) throw new IOException("Could not save the exterior temple.");
        SceneView.RepaintAll();
    }

    [Serializable] sealed class BakeLamp
    {
        public string name, type;
        public Vector3 position, forward, linearColor;
        public float range, intensity, outerAngle, innerAngle;
    }
    [Serializable] sealed class BakeRig { public BakeLamp[] lamps; }

    [MenuItem("Tools/Aztec/Exterior/Capture temple bake lights")]
    public static void CaptureLights()
    {
        var shell = Body();
        var t = shell.transform;
        var bounds = shell.GetComponent<Renderer>().bounds;
        var lamps = UnityEngine.Object.FindObjectsOfType<Light>().Where(l =>
            l.gameObject.scene == shell.gameObject.scene && l.isActiveAndEnabled && l.bakingOutput.isBaked && l.intensity > 0 &&
            (l.cullingMask & (1 << shell.gameObject.layer)) != 0 && l.lightmapBakeType != LightmapBakeType.Realtime &&
            (l.type == LightType.Directional || bounds.SqrDistance(l.transform.position) <= l.range * l.range)).ToArray();
        var rig = new BakeRig { lamps = lamps.OrderBy(l => GlobalObjectId.GetGlobalObjectIdSlow(l).ToString()).Select(l => {
            var rgb = l.color.linear;
            return new BakeLamp { name=l.name, type=l.type.ToString(), position=t.InverseTransformDirection(l.transform.position-t.position),
                forward=t.InverseTransformDirection(l.transform.forward), linearColor=new Vector3(rgb.r,rgb.g,rgb.b),
                range=l.range, intensity=l.intensity, outerAngle=l.spotAngle, innerAngle=l.innerSpotAngle };
        }).ToArray() };
        File.WriteAllText(Path.GetFullPath("../ArtSource/TempleExterior/Scene lights.json"), JsonUtility.ToJson(rig,true));
        TempleBakeContext.Capture(shell,lamps);
    }

    // Captures the authored model frame and its original baked evening light for the offline art bake.
    [MenuItem("Tools/Aztec/Exterior/Export original temple masonry guide")]
    public static void ExportGuide()
    {
        var filter = Body();
        var r = filter.GetComponent<MeshRenderer>();
        var m = filter.GetComponent<MeshCollider>().sharedMesh;
        if (filter.sharedMesh != m || AssetDatabase.GetAssetPath(m) != BodyModel ||
            r.lightmapIndex < 0 || r.lightmapIndex >= LightmapSettings.lightmaps.Length)
            throw new InvalidOperationException("The guide must be captured with the original exterior model and its baked lightmap.");
        string dir = Path.GetFullPath("../ArtSource/TempleExterior");
        Directory.CreateDirectory(dir);
        var light = LightmapSettings.lightmaps[r.lightmapIndex].lightmapColor;
        var uv = m.uv;var uv2 = m.uv2;var p = m.vertices;
        var st = r.lightmapScaleOffset;
        using (var b = new BinaryWriter(File.Create(Path.Combine(dir, "Shell guide.bin"))))
        {
            b.Write(p.Length); b.Write(m.subMeshCount);
            foreach (var v in p) { b.Write(v.x); b.Write(v.y); b.Write(v.z); }
            foreach (var t in uv) { b.Write(t.x); b.Write(t.y); }
            foreach (var t in uv2) { b.Write(t.x); b.Write(t.y); }
            for (int s=0; s<m.subMeshCount; s++)
            {
                var ix=m.GetTriangles(s); b.Write(ix.Length); foreach(var i in ix) b.Write(i);
            }
        }
        // Export UV-aligned linear irradiance. The source EXR contains full HDR linear light.
        File.WriteAllText(Path.Combine(dir,"Lightmap source.tmp"), AssetDatabase.GetAssetPath(light) + "\n" +
            string.Join(" ", new[]{st.x,st.y,st.z,st.w}.Select(x=>x.ToString("R",System.Globalization.CultureInfo.InvariantCulture))));
    }
}
