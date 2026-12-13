using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

internal static class TempleBakeContext
{
    internal static readonly string[] PartNames = {
        "TempleDoorBtn", "temple_uvmapped_merged_door_btn_base",
        "temple_uvmapped_merged_doortrim", "innertop", "temple_uvmapped_merged_door"
    };
    internal static readonly string[] Models = {
        "temple_uvmapped_merged_door_btn", "temple_uvmapped_merged_door_btn_base",
        "temple_uvmapped_merged_doortrim", "innertop", "temple_uvmapped_merged_door"
    };

    internal static Mesh Original(int part) => AssetDatabase.LoadAllAssetsAtPath(
        "Assets/Models/azec/temple/" + Models[part] + ".fbx").OfType<Mesh>().Single();

    static void Write(BinaryWriter data, Vector3 p)
    {
        data.Write(p.x); data.Write(p.y); data.Write(p.z);
    }

    internal static void Capture(MeshFilter body, Light[] lights)
    {
        var dir = Path.GetFullPath("../ArtSource/TempleExterior");
        var frame = Matrix4x4.TRS(body.transform.position, body.transform.rotation, Vector3.one).inverse;
        using (var data = new BinaryWriter(File.Create(Path.Combine(dir, "Portal guide.bin"))))
        {
            data.Write(0x31475054); data.Write(PartNames.Length);
            for (int i = 0; i < PartNames.Length; i++)
            {
                var part = body.transform.parent.Find(PartNames[i]);
                if (!part) throw new InvalidDataException("Missing exterior temple part " + PartNames[i]);
                var original = Original(i);
                var matrix = frame * part.localToWorldMatrix;
                var points = original.vertices;
                var normals = original.normals;
                data.Write(points.Length);
                foreach (var vertex in points) Write(data, matrix.MultiplyPoint3x4(vertex));
                foreach (var n in normals) Write(data, matrix.inverse.transpose.MultiplyVector(n).normalized);
                var ids=original.triangles;
                data.Write(ids.Length);
                foreach(var id in ids) data.Write(id);
            }
        }

        // The temple is baked against the stationary opaque canyon in its light paths.
        // Detailed foliage cards have transparent holes and must not bake as solid rectangles.
        var temple = body.GetComponent<Renderer>().bounds;
        var groups = UnityEngine.Object.FindObjectsOfType<LODGroup>();
        var alternate = new HashSet<Renderer>();
        foreach(var group in groups)
        {
            var lods=group.GetLODs();
            if(lods.Length<2) continue;
            var nearest=new HashSet<Renderer>(lods[0].renderers);
            foreach(var lod in lods.Skip(1))
                foreach(var r in lod.renderers)
                    if(r && !nearest.Contains(r)) alternate.Add(r);
        }
        var faces = new List<Vector3>();
        var names = new List<string>();
        foreach(var r in UnityEngine.Object.FindObjectsOfType<MeshRenderer>())
        {
            if(!r.enabled || r.gameObject.scene!=body.gameObject.scene || r.transform.IsChildOf(body.transform.parent)
                || alternate.Contains(r) || r.shadowCastingMode==ShadowCastingMode.Off || !r.gameObject.isStatic) continue;
            var box=r.bounds;
            if(box.max.y<temple.min.y-7 || !InLightPath(box, temple, lights)) continue;
            var filter=r.GetComponent<MeshFilter>();
            if(!filter || !filter.sharedMesh) continue;
            var mesh=filter.sharedMesh;
            var mats=r.sharedMaterials;
            var matrix=frame*r.transform.localToWorldMatrix;
            int count=faces.Count;
            using(var access=UnityEditor.MeshUtility.AcquireReadOnlyMeshData(mesh))
            using(var vertices=new NativeArray<Vector3>(mesh.vertexCount,Allocator.Temp))
            {
                var source=access[0];
                source.GetVertices(vertices);
                for(int s=0;s<source.subMeshCount && s<mats.Length;s++)
                {
                    var mat=mats[s];
                    if(!mat || mat.renderQueue>2449 || mat.GetTag("RenderType",false,"Opaque")!="Opaque")continue;
                    var desc=source.GetSubMesh(s);
                    if(desc.topology!=MeshTopology.Triangles)continue;
                    using(var indices=new NativeArray<int>(desc.indexCount,Allocator.Temp))
                    {
                        source.GetIndices(indices,s);
                        for(int j=0;j<indices.Length;j++) faces.Add(matrix.MultiplyPoint3x4(vertices[indices[j]]));
                    }
                }
            }
            if(faces.Count>count)names.Add(r.name+" "+((faces.Count-count)/3));
        }
        using(var data=new BinaryWriter(File.Create(Path.Combine(dir,"Canyon shadow casters.bin"))))
        {
            data.Write(0x31534354); data.Write(faces.Count/3);
            foreach(var p in faces) Write(data,p);
        }
        var log=Path.Combine(Application.dataPath,"../Library/TempleWeatheringReview");
        if(Directory.Exists(log))File.WriteAllLines(Path.Combine(log,"shadow-casters.txt"),names);
    }

    static bool InLightPath(Bounds box,Bounds temple,Light[] lights)
    {
        if(temple.SqrDistance(box.ClosestPoint(temple.center))<25*25)return true;
        foreach(var light in lights)
        {
            var start=temple.center;
            var step=light.type==LightType.Directional ? -light.transform.forward*550 : light.transform.position-start;
            var t=Mathf.Clamp01(Vector3.Dot(box.center-start,step)/Mathf.Max(.01f,step.sqrMagnitude));
            var radius=temple.extents.magnitude*(light.type==LightType.Directional?1:1-t)+4;
            if(box.SqrDistance(start+step*t)<radius*radius)return true;
        }
        return false;
    }
}