using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Face = SandyPassageLight.Face;

// Unwrap entire runs of vertical masonry. The two ends of a shared survey edge
// have the same course coordinates even where the FBX twists on a steep grade.
internal sealed class SandyWallCourses
{
    internal sealed class Surface
    {
        internal readonly Face face;
        internal readonly Vector3 along, up;
        internal readonly List<(Vector2 a, Vector2 b)> borders = new List<(Vector2, Vector2)>();
        readonly Vector2 uvAtA;
        readonly Vector3 alongGradient, upGradient;
        readonly Vector3 na, nb, nc;
        readonly Vector2 ab, ac;
        readonly float inverseArea;

        internal Surface(Face f, Vector2 a, Vector2 b, Vector2 c, Vector3 n0, Vector3 n1, Vector3 n2)
        {
            face = f;
            uvAtA = a;
            na = n0; nb = n1; nc = n2;
            ab = b - a; ac = c - a;
            float area = Cross(ab, ac);
            if (area <= .000001f) throw new InvalidOperationException("Folded sandstone chart at " + f.Center);
            inverseArea = 1 / area;
            var edgeB = f.b - f.a;
            var edgeC = f.c - f.a;
            along = (edgeB * ac.y - edgeC * ab.y) * inverseArea;
            up = (edgeC * ab.x - edgeB * ac.x) * inverseArea;
            var dual = Vector3.Cross(up, f.n);
            float scale = 1 / Vector3.Dot(along, dual);
            alongGradient = dual * scale;
            upGradient = Vector3.Cross(f.n, along) * scale;
        }
        static float Cross(Vector2 a, Vector2 b) => a.x*b.y - a.y*b.x;
        internal Vector2 Plan(Vector3 p) => uvAtA + new Vector2(
            Vector3.Dot(p - face.a, alongGradient), Vector3.Dot(p - face.a, upGradient));
        internal Vector3 Point(Vector2 uv) => face.a + along*(uv.x-uvAtA.x) + up*(uv.y-uvAtA.y);
        internal Vector3 Normal(Vector2 uv)
        {
            var delta = uv - uvAtA;
            return (na + (nb-na)*(Cross(delta, ac)*inverseArea) + (nc-na)*(Cross(ab, delta)*inverseArea)).normalized;
        }
        internal float Relief(Vector2 uv, float sliceDistance)
        {
            float limit = Mathf.Min(.10f, sliceDistance);
            foreach (var edge in borders)
            {
                var dir = edge.b-edge.a;
                float t = Mathf.Clamp01(Vector2.Dot(uv-edge.a,dir)/Mathf.Max(1e-8f,dir.sqrMagnitude));
                limit = Mathf.Min(limit, Vector2.Distance(uv,edge.a+t*dir));
            }
            return Mathf.SmoothStep(0, 1, limit/.10f);
        }
    }

    internal readonly Dictionary<Face,Surface> surfaces = new Dictionary<Face,Surface>();
    static readonly Vector3 Origin = new Vector3(400,0,3240);
    static Vector3Int Key(Vector3 p) => Vector3Int.RoundToInt(p*500);
    static (Vector3Int,Vector3Int) Edge(Vector3 a, Vector3 b)
    {
        var x=Key(a); var y=Key(b);
        return (x.x!=y.x ? x.x<y.x : x.y!=y.y ? x.y<y.y : x.z<y.z) ? (x,y) : (y,x);
    }
    static Vector3[] Vertices(Face f) => new[]{f.a,f.b,f.c};
    static Vector3 Tangent(Face f) => Vector3.Cross(Vector3.up,f.n).normalized;

    internal SandyWallCourses(List<Face> faces)
    {
        var edges = new Dictionary<(Vector3Int,Vector3Int),List<int>>();
        for(int i=0;i<faces.Count;i++)
        {
            var p=Vertices(faces[i]);
            for(int k=0;k<3;k++)
            {
                var edge=Edge(p[k],p[(k+1)%3]);
                if(!edges.TryGetValue(edge,out var row)) edges[edge]=row=new List<int>(2);
                row.Add(i);
            }
        }
        bool Adjacent(int i,int j) => faces[i].smooth==faces[j].smooth && Vector3.Dot(faces[i].n,faces[j].n)>.52f;
        var seen=new bool[faces.Count];
        for(int start=0;start<faces.Count;start++)
        {
            if(seen[start])continue;
            var run=new List<int>{start}; seen[start]=true;
            for(int at=0;at<run.Count;at++)
            {
                int i=run[at]; var p=Vertices(faces[i]);
                for(int k=0;k<3;k++)
                    foreach(int j in edges[Edge(p[k],p[(k+1)%3])])
                        if(!seen[j]&&Adjacent(i,j)){seen[j]=true;run.Add(j);}
            }
            var normals=new Dictionary<Vector3Int,Vector3>();
            var courses=new Dictionary<Vector3Int,float>();
            foreach(int i in run)
            {
                var f=faces[i]; var p=Vertices(f);
                var tangent=Tangent(f);
                int seed=Array.FindIndex(p,v=>courses.ContainsKey(Key(v)));
                if(seed<0)seed=0;
                var key=Key(p[seed]);
                if(!courses.TryGetValue(key,out float u)) u=Vector3.Dot(p[seed]-Origin,tangent)+.73f;
                for(int k=0;k<3;k++)
                {
                    key=Key(p[k]);
                    if(!courses.ContainsKey(key))courses[key]=u+Vector3.Dot(p[k]-p[seed],tangent);
                    normals.TryGetValue(key,out var sum);
                    normals[key]=sum+f.n*Vector3.Angle(p[(k+1)%3]-p[k],p[(k+2)%3]-p[k]);
                }
            }
            foreach(int i in run)
            {
                var f=faces[i]; var p=Vertices(f);
                Vector2 UV(Vector3 w)
                {
                    if(!f.smooth)return new Vector2(courses[Key(w)],w.y+.21f);
                    // One grain projection across the roof and the steeply pitched soffit.
                    var delta=w-Origin;
                    return new Vector2(Vector3.Dot(delta,AztecLavaCaveStone.Across),
                        Vector3.Dot(delta,AztecLavaCaveStone.Run)-.60f*delta.y);
                }
                var a=UV(f.a);var b=UV(f.b);var c=UV(f.c);
                float area=(b.x-a.x)*(c.y-a.y)-(c.x-a.x)*(b.y-a.y);
                if(f.smooth && area<0){a.x=-a.x;b.x=-b.x;c.x=-c.x;area=-area;}
                if(area<=.000001f)
                {
                    // Edge-on returns on the top or bottom of a masonry pocket.
                    var axis=Vector3.ProjectOnPlane(Vector3.right,f.n);
                    if(axis.sqrMagnitude<.01f)axis=Vector3.ProjectOnPlane(Vector3.forward,f.n);
                    axis.Normalize();var vertical=Vector3.Cross(f.n,axis);
                    Vector2 Local(Vector3 v)=>new Vector2(Vector3.Dot(v-f.a,axis),Vector3.Dot(v-f.a,vertical));
                    a=Vector2.zero;b=Local(f.b);c=Local(f.c);
                }
                var s=new Surface(f,a,b,c,normals[Key(f.a)].normalized,normals[Key(f.b)].normalized,normals[Key(f.c)].normalized);
                for(int k=0;k<3;k++)
                {
                    var a0=p[k];var b0=p[(k+1)%3];
                    if(!edges[Edge(a0,b0)].Exists(j=>j!=i&&Adjacent(i,j)))s.borders.Add((s.Plan(a0),s.Plan(b0)));
                }
                surfaces.Add(f,s);
            }
        }
    }
}
