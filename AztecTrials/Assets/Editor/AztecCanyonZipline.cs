using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UdonSharpEditor;

public static class AztecCanyonZipline
{
    internal const string Folder="Assets/Models/azec/other/zipline/";
    const string MainMeshName="Cableway meshes";
    const string Library=Folder+MainMeshName+".asset";
    static readonly Vector3 EveningLight=new Vector3(-.79f,.46f,-.30f).normalized;

    static Transform Child(Transform parent,string name)
    {
        var child=parent.Find(name);
        if(!child){child=new GameObject(name).transform;child.SetParent(parent,false);}
        return child;
    }
    static T Need<T>(GameObject go) where T:Component
        => go.TryGetComponent<T>(out var component) ? component : go.AddComponent<T>();
    static void Saved(UnityEngine.Object obj)
    {
        EditorUtility.SetDirty(obj);
        if(PrefabUtility.IsPartOfPrefabInstance(obj))PrefabUtility.RecordPrefabInstancePropertyModifications(obj);
    }
    static Material Finish(string file,string shaderPath)
    {
        string path=Folder+file+".mat";
        var shader=AssetDatabase.LoadAssetAtPath<Shader>(shaderPath);
        if(!shader)throw new InvalidOperationException("Missing "+shaderPath);
        var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!mat){mat=new Material(shader){name=file};AssetDatabase.CreateAsset(mat,path);}
        if(mat.shader!=shader)mat.shader=shader;
        return mat;
    }
    static Mesh Store(Mesh mesh,Dictionary<string,Mesh> existing)
    {
        string key=mesh.name;
        if(key=="Gantry near")mesh.name=MainMeshName;
        if(existing.TryGetValue(key,out var saved)){
            EditorUtility.CopySerialized(mesh,saved);UnityEngine.Object.DestroyImmediate(mesh);EditorUtility.SetDirty(saved);return saved;
        }
        if(existing.Count==0)AssetDatabase.CreateAsset(mesh,Library);
        else AssetDatabase.AddObjectToAsset(mesh,Library);
        existing.Add(key,mesh);
        return mesh;
    }
    static MeshRenderer Draw(Transform where,Mesh mesh,Material mat)
    {
        var mf=Need<MeshFilter>(where.gameObject);mf.sharedMesh=mesh;
        var r=Need<MeshRenderer>(where.gameObject);r.sharedMaterial=mat;r.enabled=true;
        r.lightmapIndex=-1;r.realtimeLightmapIndex=-1;
        r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;
        r.lightProbeUsage=LightProbeUsage.Off;r.reflectionProbeUsage=ReflectionProbeUsage.Off;
        r.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
        Saved(mf);Saved(r);return r;
    }
    static void Levels(Transform parent,Mesh close,Mesh far,Material paint,float transition)
    {
        var detailed=Draw(parent,close,paint);
        var reduced=Child(parent,"Distance mesh");
        reduced.localPosition=Vector3.zero;reduced.localRotation=Quaternion.identity;reduced.localScale=Vector3.one;
        reduced.gameObject.layer=parent.gameObject.layer;
        var distant=Draw(reduced,far,paint);
        var g=Need<LODGroup>(parent.gameObject);
        g.fadeMode=LODFadeMode.None;
        g.SetLODs(new[]{new LOD(transition,new Renderer[]{detailed}),new LOD(.002f,new Renderer[]{distant})});
        g.RecalculateBounds();Saved(g);
    }

    static float Floor(Transform zip,Vector3 point)
    {
        // Footings are fitted to the existing walkable stone. Ignore cargo, carriage and vehicles.
        var hits=Physics.RaycastAll(point+Vector3.up*.8f,Vector3.down,32f,~0,QueryTriggerInteraction.Ignore);
        float highest=float.NegativeInfinity;
        foreach(var hit in hits){
            var c=hit.collider;
            if(!c||c.attachedRigidbody||c.transform.IsChildOf(zip)||hit.normal.y<.22f||hit.point.y>point.y-.30f)continue;
            highest=Mathf.Max(highest,hit.point.y);
        }
        return highest-point.y;
    }
    internal static float[] FootLevels(Transform zip,Vector3 origin,Quaternion rotation)
    {
        var positions=new[]{new Vector2(-5.02f,-7.15f),new Vector2(5.02f,-7.15f),new Vector2(-5.02f,1.25f),new Vector2(5.02f,1.25f)};
        return positions.Select(p=>Floor(zip,origin+rotation*new Vector3(p.x,0,p.y))).ToArray();
    }
    // Fit the end socket to the rendered masonry. The temple has separate, simpler gameplay collision.
    static Vector3 LandingFace(Transform zip,Vector3 end,Vector3 direction,out Vector3 normal)
    {
        var ray=new Ray(end-direction*7f,direction);
        float nearest=23f;normal=Vector3.zero;
        foreach(var filter in AztecTruckSetup.InScene<MeshFilter>()){
            var r=filter.GetComponent<MeshRenderer>();
            if(!r||!r.enabled||!r.gameObject.activeInHierarchy||filter.transform.IsChildOf(zip)||!filter.sharedMesh||
               !r.bounds.IntersectRay(ray,out var entry)||entry>nearest)continue;
            using(var data=MeshUtility.AcquireReadOnlyMeshData(filter.sharedMesh)){
                var source=data[0];
                using(var points=new NativeArray<Vector3>(source.vertexCount,Allocator.Temp)){
                    source.GetVertices(points);
                    var matrix=filter.transform.localToWorldMatrix;
                    var world=new Vector3[points.Length];
                    for(int i=0;i<points.Length;i++)world[i]=matrix.MultiplyPoint3x4(points[i]);
                    for(int sub=0;sub<source.subMeshCount;sub++){
                        var desc=source.GetSubMesh(sub);
                        if(desc.topology!=MeshTopology.Triangles)continue;
                        using(var ix=new NativeArray<int>(desc.indexCount,Allocator.Temp)){
                            source.GetIndices(ix,sub);
                            for(int i=0;i<ix.Length;i+=3){
                                Vector3 a=world[ix[i]],ab=world[ix[i+1]]-a,ac=world[ix[i+2]]-a;
                                var p=Vector3.Cross(direction,ac);float det=Vector3.Dot(ab,p);
                                if(Mathf.Abs(det)<.00001f)continue;
                                var delta=ray.origin-a;var q=Vector3.Cross(delta,ab);
                                float u=Vector3.Dot(delta,p)/det,v=Vector3.Dot(direction,q)/det;
                                if(u<0||v<0||u+v>1)continue;
                                float t=Vector3.Dot(ac,q)/det;
                                if(t<0||t>=nearest)continue;
                                var n=Vector3.Cross(ab,ac).normalized;if(Mathf.Abs(n.y)>.8f)continue;
                                nearest=t;normal=Vector3.Dot(n,direction)>0?-n:n;
                            }
                        }
                    }
                }
            }
        }
        if(normal==Vector3.zero)throw new InvalidOperationException("Missing landing face at the end of the canyon cable.");
        return ray.GetPoint(nearest);
    }
    static Mesh Diamond()
    {
        var mesh=new Mesh{name="Hook acquisition diamond"};
        var v=new Vector3[8];var uv=new Vector2[8];var ix=new int[24];
        var tips=new[]{Vector3.up,Vector3.right,Vector3.down,Vector3.left};
        for(int i=0;i<4;i++){
            int a=i*2,b=(a+2)%8,k=i*6;
            v[a]=tips[i];v[a+1]=tips[i]*.83f;uv[a]=Vector2.zero;uv[a+1]=Vector2.right;
            ix[k]=a;ix[k+1]=b;ix[k+2]=b+1;ix[k+3]=a;ix[k+4]=b+1;ix[k+5]=a+1;
        }
        mesh.vertices=v;mesh.uv=uv;mesh.triangles=ix;mesh.bounds=new Bounds(Vector3.zero,Vector3.one*2.4f);
        return mesh;
    }

    [MenuItem("Tools/Aztec/Exterior/Rebuild canyon zipline")]
    public static void Rebuild()
    {
        if(Application.isPlaying)throw new InvalidOperationException("Rebuild the zipline in Edit Mode.");
        var hook=AztecTruckSetup.InScene<zipline_hook_collider>().Single();
        var anchor=hook.GetComponent<BoxCollider>();
        var carriage=hook.transform.parent;
        var route=carriage.parent;
        var zip=route.parent;
        var end=hook.m_ZiplineEndPositionObject.transform;
        var tower=zip.Find("ziplinepole");var cable=zip.Find("Cylinder (5)");
        if(!tower||!cable||!anchor)throw new InvalidOperationException("Incomplete canyon zipline.");
        var start=carriage.position;var stop=end.position;
        var rotation=Quaternion.LookRotation(Vector3.ProjectOnPlane(stop-start,Vector3.up),Vector3.up);
        var catchPoint=anchor.transform.TransformPoint(anchor.center);
        var light=Quaternion.Inverse(rotation)*EveningLight;
        var finish=Finish("Cableway hardware","Assets/Models/Expedition Camp/Camp Vertex Colour.shader");
        var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(Folder+"Cableway finish.png");
        if(!texture)throw new InvalidOperationException("Missing cableway finish");
        finish.mainTexture=texture;EditorUtility.SetDirty(finish);
        // NativeFormatImporter may give the main mesh the file's display name on import.
        var primary=AssetDatabase.LoadMainAssetAtPath(Library) as Mesh;
        var library=AssetDatabase.LoadAllAssetsAtPath(Library).OfType<Mesh>().Where(m=>m!=primary).ToDictionary(m=>m.name);
        if(primary)library.Add("Gantry near",primary);
        Mesh Build(string label,Transform mount,Vector3 origin,Action<CablewayMesh> draw){
            var m=new CablewayMesh(light);draw(m);
            return Store(m.Finish(label,mount.worldToLocalMatrix*Matrix4x4.TRS(origin,rotation,Vector3.one)),library);
        }
        Physics.SyncTransforms();
        float[] feet=FootLevels(zip,start,rotation);
        if(feet.Any(f=>float.IsInfinity(f)))throw new InvalidOperationException("Missing ground under the zipline gantry.");
        var buttons=zip.gameObject.scene.GetRootGameObjects().FirstOrDefault(go=>go.name=="VehicleRespawnBtns");
        var button=buttons?buttons.transform.Find("ziplineBtn"):null;
        var filter=button?button.GetComponent<MeshFilter>():null;
        var panel=filter&&filter.sharedMesh?button.TransformPoint(filter.sharedMesh.bounds.center):start;
        float postFloor=button?Floor(zip,new Vector3(panel.x,start.y,panel.z)):float.NegativeInfinity;
        void Gantry(CablewayMesh m,bool near){
            m.Gantry(feet,near);
            if(button&&!float.IsInfinity(postFloor))
                m.CheckpointPost(Quaternion.Inverse(rotation)*(panel-start),
                    Quaternion.Inverse(rotation)*button.forward,postFloor,near);
        }
        Levels(tower,Build("Gantry near",tower,start,m=>Gantry(m,true)),
                     Build("Gantry far",tower,start,m=>Gantry(m,false)),finish,.18f);
        float neck=start.y-catchPoint.y;
        Levels(carriage,Build("Trolley near",carriage,catchPoint,m=>m.Carriage(neck,true)),
                        Build("Trolley far",carriage,catchPoint,m=>m.Carriage(neck,false)),finish,.10f);
        var direction=(stop-start).normalized;
        var wall=LandingFace(zip,stop,direction,out var normal);
        Draw(cable,Build("Track rope",cable,start,m=>m.Span(Quaternion.Inverse(rotation)*(wall-start))),finish);
        // The original hidden FBX copy is a destination transform. The visible receiver is fixed ashore.
        var ghost=end.GetComponent<MeshRenderer>();var guide=end.GetComponent<MeshFilter>();
        if(ghost&&!ghost.enabled&&guide){guide.sharedMesh=null;ghost.sharedMaterials=Array.Empty<Material>();Saved(ghost);Saved(guide);}
        var terminal=Child(zip,"Landing cable saddle");
        var wallRotation=Quaternion.LookRotation(-normal,Vector3.up);
        terminal.SetPositionAndRotation(wall,wallRotation);terminal.localScale=Vector3.one;
        var wallDirection=Quaternion.Inverse(wallRotation)*direction;
        Mesh Socket(string label,bool near){
            var art=new CablewayMesh(Quaternion.Inverse(wallRotation)*EveningLight);art.Terminal(wallDirection,near);
            return Store(art.Finish(label,Matrix4x4.identity),library);
        }
        Levels(terminal,Socket("Landing near",true),Socket("Landing far",false),finish,.14f);

        var sight=Child(hook.transform,"Driver hook diamond");
        sight.localPosition=anchor.center;sight.localRotation=Quaternion.identity;sight.localScale=Vector3.one;
        var cue=Draw(sight,Store(Diamond(),library),Finish("Hook sight",Folder+"Hook sight.shader"));
        cue.allowOcclusionWhenDynamic=false;cue.enabled=false;Saved(cue);
        var snd=Need<AudioSource>(sight.gameObject);
        snd.clip=AssetDatabase.LoadAssetAtPath<AudioClip>(Folder+"Hook acquired.wav");
        if(!snd.clip)throw new InvalidOperationException("Missing hook acquisition tone.");
        snd.spatialBlend=0;snd.spatialize=false;snd.dopplerLevel=0;snd.volume=.44f;snd.loop=false;snd.playOnAwake=false;
        Saved(snd);
        hook.driverDiamond=cue;hook.acquisitionTone=snd;
        UdonSharpEditorUtility.CopyProxyToUdon(hook);
        Saved(hook);Saved(UdonSharpEditorUtility.GetBackingUdonBehaviour(hook));
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(zip.gameObject.scene);
    }
}
