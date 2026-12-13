using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;
using Face=SandyPassageLight.Face;
using Lamp=SandyPassageLight.Lamp;

internal static class AztecSandyTunnels
{
    internal const string Folder="Assets/Models/azec/temple/Sandy Galleries";
    const string ShaderName="Aztec/Moving quarry stone";
    // These are the existing gameplay/occlusion owners, listed in driving order.
    static readonly string[][] Areas={
        new[]{"boulder tunnel exit","boulderTunnelExit","sandFloor_1","Boulder antechamber"},
        new[]{"crushing walls room","crushingwallsroom","sandFloor_crushingWalls_1","Press passage"},
        new[]{"jumpRoomConnector","walls_jumpRoomConnector","sandFloor_jumpRoomConnector_1","Sandy descent"},
        new[]{"fireRoomConnector","fireRoomConnector_walls","fireRoomConnector_sandFloor_1","Finish gallery"}
    };
    sealed class Area
    {
        internal Transform owner;
        internal MeshFilter wall,floor;
        internal List<Face> stone,sand;
        internal string name;
        internal readonly List<Transform> anchors=new List<Transform>();
        internal readonly List<Lamp> lamps=new List<Lamp>();
    }
    static T Asset<T>(string name) where T:Object
    {
        var a=AssetDatabase.LoadAssetAtPath<T>(Folder+"/"+name);
        if(!a)throw new InvalidOperationException("Missing sandy passage asset: "+name);
        return a;
    }
    static List<Face> Survey(MeshFilter f,bool lining=false)
    {
        if(!f||!f.sharedMesh)throw new InvalidOperationException("Missing passage survey mesh.");
        var mesh=f.sharedMesh;var p=mesh.vertices;var frame=f.transform.localToWorldMatrix;
        for(int i=0;i<p.Length;i++)p[i]=frame.MultiplyPoint3x4(p[i]);
        var faces=new List<Face>();
        for(int sub=0;sub<mesh.subMeshCount;sub++)
        {
            var tr=mesh.GetTriangles(sub);
            var slot=new List<Face>(tr.Length/3);
            for(int i=0;i<tr.Length;i+=3)
            {
                var face=new Face(p[tr[i]],p[tr[i+1]],p[tr[i+2]]);
                if(face.n.sqrMagnitude>.8f)slot.Add(face);
            }
            // The FBXs preserve the original smooth ceiling slot, including its steep returns.
            bool ceiling=lining && slot.Count(s=>s.n.y<-.12f)>slot.Count*.5f;
            foreach(var original in slot)
            {
                var face=original;face.smooth=ceiling || (lining && Mathf.Abs(face.n.y)>.15f);
                faces.Add(face);
            }
        }
        return faces;
    }
    static Lamp FitLamp(Transform marker,List<Face> walls,Vector3 flame)
    {
        var source=marker.GetComponentInChildren<Light>(true);
        if(!source)throw new InvalidOperationException("Missing torch placement light on "+marker.name);
        Vector3 at=source.transform.position,hint=Vector3.ProjectOnPlane(at-marker.position,Vector3.up).normalized;
        float best=float.MaxValue;Vector3 point=default,normal=default;
        foreach(var f in walls)
        {
            if(Mathf.Abs(f.n.y)>.25f)continue;
            var p=f.Closest(at);float d=(p-at).sqrMagnitude+.045f*(1-Vector3.Dot(f.n,hint));
            if(d>=best)continue;best=d;point=p;normal=f.n;
        }
        if(best>9)throw new InvalidOperationException("No masonry mounting face by "+marker.name+" at "+at);
        // The imported bracket begins on its local Z=0 plane. Its collars, flame
        // and metalwork all come from one ground sconce in Pyramid's spawn.
        Vector3 front=Vector3.ProjectOnPlane(normal,Vector3.up).normalized;
        var pose=Matrix4x4.TRS(point+front*.047f,Quaternion.LookRotation(front),Vector3.one*.67f);
        return new Lamp{pose=pose,hot=pose.MultiplyPoint3x4(flame),facing=front};
    }
    internal static Mesh SimplifyBrand(Mesh model)
    {
        var vertices=model.vertices;var uv=model.uv;var uv2=model.uv2;var colors=model.colors32;
        var clusters=new Dictionary<(Vector3Int,int),List<int>>();
        for(int i=0;i<vertices.Length;i++)
        {
            bool flame=uv2[i].y>1.5f;bool core=flame && colors[i].b>105;
            var key=(Vector3Int.RoundToInt(Vector3.Scale(vertices[i],new Vector3(5,3.8f,5))),flame?(core?2:1):0);
            if(!clusters.TryGetValue(key,out var list))clusters[key]=list=new List<int>();list.Add(i);
        }
        var pos=new List<Vector3>();var coords=new List<Vector2>();var flags=new List<Vector2>();var ink=new List<Color32>();
        var map=new int[vertices.Length];
        foreach(var cluster in clusters.Values)
        {
            Vector3 p=Vector3.zero;Vector2 a=Vector2.zero,b=Vector2.zero;Color colour=Color.clear;
            foreach(int i in cluster){map[i]=pos.Count;p+=vertices[i];a+=uv[i];b+=uv2[i];colour+=(Color)colors[i];}
            float inv=1f/cluster.Count;pos.Add(p*inv);coords.Add(a*inv);flags.Add(b*inv);ink.Add(colour*inv);
        }
        var inds=new List<int>();var seen=new HashSet<(int,int,int)>();
        var source=model.triangles;
        for(int i=0;i<source.Length;i+=3)
        {
            int a=map[source[i]],b=map[source[i+1]],c=map[source[i+2]];
            if(a==b||a==c||b==c)continue;
            var cyclic=a<=b&&a<=c?(a,b,c):b<=c?(b,c,a):(c,a,b);
            if(seen.Add(cyclic)){inds.Add(a);inds.Add(b);inds.Add(c);}
        }
        var m=new Mesh{name="Distant sanctuary torch"};m.SetVertices(pos);m.SetUVs(0,coords);m.SetUVs(1,flags);
        m.SetColors(ink);m.SetTriangles(inds,0);return m;
    }
    [MenuItem("Tools/Environment/Sandy tunnels/Rebuild masonry, torches and vertex lighting")]
    public static void Rebuild()
    {
        var scene=SceneManager.GetActiveScene();
        if(EditorApplication.isPlayingOrWillChangePlaymode||scene.path!="Assets/Scenes/VRCDefaultWorldScene.unity")
            throw new InvalidOperationException("Open the Aztec world in Edit mode to bake its sandy passages.");
        var temple=scene.GetRootGameObjects().Single(g=>g.name=="TempleInside").transform;
        var stone=Asset<Material>("Dressed sandstone.mat");var sand=Asset<Material>("Windblown sand.mat");
        var bronze=Asset<Material>("Bronze brands.mat");var torch=Asset<Mesh>("Sanctuary wall torch.asset");
        var shader=Shader.Find(ShaderName);
        if(!shader||ShaderUtil.ShaderHasError(shader)||ShaderUtil.ShaderHasError(stone.shader))
            throw new InvalidOperationException("The quarry shaders must compile before baking.");
        var areas=new List<Area>();var allStone=new List<Face>();var allFaces=new List<Face>();
        foreach(var spec in Areas)
        {
            var t=temple.Find(spec[0]);
            var area=new Area{owner=t,wall=t.Find(spec[1]).GetComponent<MeshFilter>(),
                floor=t.Find(spec[2]).GetComponent<MeshFilter>(),name=spec[3]};
            area.stone=Survey(area.wall,true);area.sand=Survey(area.floor);allStone.AddRange(area.stone);
            allFaces.AddRange(area.stone);allFaces.AddRange(area.sand);
            area.anchors.AddRange(t.Cast<Transform>().Where(c=>c.name.StartsWith("Torch_Sandy",StringComparison.Ordinal)));
            areas.Add(area);
        }
        var profiles=torch.uv2;var positions=torch.vertices;
        var hot=positions.Where((v,i)=>profiles[i].y>1.5f).ToArray();
        var flame=new Vector3(hot.Average(p=>p.x),hot.Min(p=>p.y)+.20f,hot.Average(p=>p.z));
        var light=new SandyPassageLight(allFaces);
        foreach(var a in areas)foreach(var marker in a.anchors)
        {
            var fit=FitLamp(marker,allStone,flame);light.AddLamp(ref fit);a.lamps.Add(fit);
        }
        var distantTorch=SimplifyBrand(torch);
        try
        {
            int number=0;
            var courses=new SandyWallCourses(allStone);
            foreach(var a in areas)
            {
                var masonry=new SandyPassageStone(light);
                var mouth=SandyPassageMouth.For(a.owner.name,a.stone);
                masonry.Walls(a.stone,courses,mouth);
                masonry.Sand(a.sand);
                foreach(var l in a.lamps)
                {
                    masonry.Torch(l,torch,number);masonry.Torch(l,distantTorch,number,true);number++;
                }
                Install(a.owner,a.name,masonry,stone,sand,bronze,a.wall.gameObject.layer,false);
                RetireSurface(a.wall);RetireSurface(a.floor);
                foreach(var marker in a.anchors)
                {
                    if(!marker.gameObject.activeSelf && marker.CompareTag("EditorOnly"))continue;
                    marker.gameObject.SetActive(false);marker.gameObject.tag="EditorOnly";
                    PrefabUtility.RecordPrefabInstancePropertyModifications(marker.gameObject);
                }
            }
            var presses=areas[1].owner.GetComponentsInChildren<TimeSyncdMovingPlatform>(true)
                .Where(w=>w.transform.parent==areas[1].owner).OrderBy(w=>w.name).ToArray();
            if(presses.Length!=5)throw new InvalidOperationException("Expected five independent crushing walls.");
            var pressGrain=SandyPassageStone.CrusherGrain(stone.mainTexture);
            foreach(var press in presses)
            {
                var t=press.transform;var target=press.m_EndTarget;
                if(!target)throw new InvalidOperationException("Missing crusher target: "+t.name);
                var filter=t.GetComponent<MeshFilter>();Vector3 travel=target.position-t.position;
                var matFile=Folder+"/"+t.name+" torchlight.mat";
                var mat=AssetDatabase.LoadAssetAtPath<Material>(matFile);
                if(!mat){mat=new Material(shader);AssetDatabase.CreateAsset(mat,matFile);}
                mat.mainTexture=pressGrain;mat.SetVector("_Rest",t.position);
                mat.SetVector("_Projection",travel/Mathf.Max(.0001f,travel.sqrMagnitude));
                mat.SetVector("_Ambient",SandyPassageLight.Ambient);mat.SetVector("_Torch",SandyPassageLight.Fire);
                EditorUtility.SetDirty(mat);AssetDatabase.SaveAssetIfDirty(mat);
                var masonry=new SandyPassageStone(light);
                var box=t.GetComponent<BoxCollider>();
                if(!box)throw new InvalidOperationException("Missing press collision envelope: "+t.name);
                masonry.Crusher(box,travel);
                Install(t,t.name+" stone",masonry,mat,sand,bronze,t.gameObject.layer,true);
                RetireSurface(filter);
            }
        }
        finally{Object.DestroyImmediate(distantTorch);}
        SceneView.RepaintAll();
    }
    static void RetireSurface(MeshFilter f)
    {
        var r=f.GetComponent<MeshRenderer>();if(!r)return;
        var flags=GameObjectUtility.GetStaticEditorFlags(f.gameObject);
        if(!r.enabled && r.sharedMaterials.Length==0 && (flags&(StaticEditorFlags.ContributeGI|StaticEditorFlags.BatchingStatic))==0)return;
        r.enabled=false;r.sharedMaterials=Array.Empty<Material>();
        r.scaleInLightmap=0;r.lightmapIndex=-1;r.realtimeLightmapIndex=-1;
        GameObjectUtility.SetStaticEditorFlags(f.gameObject,flags&~(StaticEditorFlags.ContributeGI|StaticEditorFlags.BatchingStatic));
        PrefabUtility.RecordPrefabInstancePropertyModifications(r);PrefabUtility.RecordPrefabInstancePropertyModifications(f.gameObject);
    }
    static void Install(Transform owner,string name,SandyPassageStone art,Material stone,Material sand,Material bronze,int layer,bool moving)
    {
        string meshPath=Folder+"/"+name+".asset", prefabPath=Folder+"/"+name+".prefab";
        var stored=AssetDatabase.LoadAllAssetsAtPath(meshPath).OfType<Mesh>().ToDictionary(m=>m.name);
        var root=new GameObject(name){layer=layer};
        try
        {
            foreach(var pair in art.sections)
            {
                var s=pair.Value;
                if(s.cut.positions.Count+s.sand.positions.Count+s.brands.positions.Count==0)continue;
                var p=s.cut.positions.Count>0?s.cut.positions:s.sand.positions.Count>0?s.sand.positions:s.brands.positions;
                var bounds=new Bounds(p[0],Vector3.zero);foreach(var v in p)bounds.Encapsulate(v);
                Vector3 center=moving?owner.position:bounds.center;
                Quaternion rot=moving?owner.rotation:Quaternion.identity;
                var frame=Matrix4x4.TRS(center,rot,Vector3.one).inverse;
                var section=new GameObject(name+" bay "+pair.Key){layer=layer};
                section.transform.SetParent(root.transform,false);
                section.transform.localPosition=moving?Vector3.zero:owner.InverseTransformPoint(center);
                if(!moving)section.transform.localRotation=Quaternion.Inverse(owner.rotation);
                var near=new List<Renderer>();var far=new List<Renderer>();
                MeshRenderer Add(SandyPassageStone.Batch batch,Material mat,string suffix)
                {
                    string key=section.name+" "+suffix;
                    var mesh=batch.Finish(key,frame,moving);
                    if(stored.TryGetValue(key,out var old))mesh=AztecJungleCourse.UpdateMesh(old,mesh);
                    else if(!AssetDatabase.LoadMainAssetAtPath(meshPath))AssetDatabase.CreateAsset(mesh,meshPath);
                    else AssetDatabase.AddObjectToAsset(mesh,meshPath);
                    var go=new GameObject(key){layer=layer};go.transform.SetParent(section.transform,false);
                    go.AddComponent<MeshFilter>().sharedMesh=mesh;
                    var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=mat;r.shadowCastingMode=ShadowCastingMode.Off;
                    r.receiveShadows=false;r.lightProbeUsage=LightProbeUsage.Off;r.reflectionProbeUsage=ReflectionProbeUsage.Off;
                    r.scaleInLightmap=0;r.lightmapIndex=-1;r.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
                    if(!moving)GameObjectUtility.SetStaticEditorFlags(go,StaticEditorFlags.OccludeeStatic);
                    return r;
                }
                if(s.cut.positions.Count>0){near.Add(Add(s.cut,stone,"cut blocks"));far.Add(Add(s.distant,stone,"distant joints"));}
                if(s.brands.positions.Count>0){near.Add(Add(s.brands,bronze,"torches"));far.Add(Add(s.distantBrands,bronze,"distant torches"));}
                if(s.sand.positions.Count>0)Add(s.sand,sand,"sand");
                if(near.Count==0)continue;
                var group=section.AddComponent<LODGroup>();
                group.SetLODs(new[]{new LOD(.56f,near.ToArray()),new LOD(0,far.ToArray())});
                group.RecalculateBounds();
                // Use a consistent metric across a narrow elbow and a long moving ram.
                group.size=Mathf.Clamp(group.size,8,15);
            }
            AssetDatabase.SaveAssetIfDirty(AssetDatabase.LoadMainAssetAtPath(meshPath));
            PrefabUtility.SaveAsPrefabAsset(root,prefabPath,out bool saved);
            if(!saved)throw new InvalidOperationException("Could not save "+prefabPath);
        }
        finally{Object.DestroyImmediate(root);}
        var instance=owner.Find(name);
        bool created=!instance;
        if(created)
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            instance=((GameObject)PrefabUtility.InstantiatePrefab(prefab,owner)).transform;
            Undo.RegisterCreatedObjectUndo(instance.gameObject,"Install sandy passage stonework");
        }
        var scale=owner.lossyScale;
        var requiredScale=new Vector3(1/scale.x,1/scale.y,1/scale.z);
        if(!created && instance.localPosition==Vector3.zero && instance.localRotation==Quaternion.identity &&
            instance.localScale==requiredScale)return;
        instance.localPosition=Vector3.zero;instance.localRotation=Quaternion.identity;
        instance.localScale=requiredScale;
        PrefabUtility.RecordPrefabInstancePropertyModifications(instance);
        EditorSceneManager.MarkSceneDirty(owner.gameObject.scene);
    }
}
