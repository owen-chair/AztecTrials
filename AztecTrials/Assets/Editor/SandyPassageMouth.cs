using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Face = SandyPassageLight.Face;

// Fit each transition to the existing threshold. The boulder gallery meets an open shaft;
// the two cave lips have a short return, and one is cut obliquely from sill to crown.
internal sealed class SandyPassageMouth
{
    readonly Vector3 origin,inward;
    readonly float seamLimit,crownHeight,crownDepth;
    readonly List<(Vector3 a,Vector3 b,Vector3 normal)> cut;
    const float Setback=.95f;

    SandyPassageMouth(Vector3 origin,Vector3 inward)
    {
        this.origin=origin;this.inward=inward;
    }
    SandyPassageMouth(Vector3 origin,Vector3 inward,float seamLimit,List<Face> faces):this(origin,inward)
    {
        this.seamLimit=seamLimit;
        cut=OpenEdges(faces);
        var across=Vector3.Cross(Vector3.up,inward);
        float depth=0,height=0,width=0;
        foreach(var edge in cut)
        {
            if(Mathf.Min(edge.a.y,edge.b.y)<origin.y+2.5f)continue;
            float span=Mathf.Abs(Vector3.Dot(edge.b-edge.a,across));
            var middle=(edge.a+edge.b)*.5f;
            depth+=span*Depth(middle);height+=span*(middle.y-origin.y);width+=span;
        }
        if(width<1)throw new InvalidOperationException("Missing sandstone crown at "+origin);
        crownDepth=depth/width;crownHeight=height/width;
    }
    internal static SandyPassageMouth For(string area,List<Face> faces)
    {
        if(area=="jumpRoomConnector")
            return new SandyPassageMouth(AztecLavaCaveStone.Spring,-AztecLavaCaveStone.Run,.18f,faces);
        if(area=="fireRoomConnector")
            return new SandyPassageMouth(new Vector3(124.604f,-29.566f,3242.98f),AztecLavaCaveStone.Run,7.2f,faces);
        if(area!="boulder tunnel exit")return null;

        // The top edge of the pit's east wall is also the last paving edge of the carved tunnel.
        float bottom=faces.Min(f=>Mathf.Min(f.a.y,f.b.y,f.c.y));
        var pitWall=faces.Where(f=>f.n.x<-.9f && Mathf.Min(f.a.y,f.b.y,f.c.y)<bottom+.1f).ToArray();
        if(pitWall.Length==0)throw new InvalidOperationException("Missing pit wall below the carved gallery.");
        var normal=Vector3.ProjectOnPlane(pitWall[0].n,Vector3.up).normalized;
        var across=Vector3.Cross(Vector3.up,normal);
        var points=pitWall.SelectMany(f=>new[]{f.a,f.b,f.c}).ToArray();
        float top=points.Max(p=>p.y);
        var rim=points.Where(p=>p.y>=top-.025f).OrderBy(p=>Vector3.Dot(p,across)).ToArray();
        var left=rim.First();var right=rim.Last();
        if(Vector3.Distance(left,right)<1)throw new InvalidOperationException("Missing pit threshold span.");
        return new SandyPassageMouth((left+right)*.5f,normal);
    }
    float Depth(Vector3 p)=>Vector3.Dot(p-origin,inward);
    internal Vector2 Grade(Vector3 p,Vector2 light)
    {
        float depth=Depth(p),height=p.y-origin.y;
        bool pit=cut==null;
        float travel=pit?11f:8.2f;
        if(depth>=travel+crownDepth)return light;
        float sill=pit?0:crownDepth*Mathf.Clamp01(height/crownHeight);
        float open=Mathf.SmoothStep(0,1,Mathf.Clamp01((depth-sill)/travel));
        // Only the top of the pit sees either hall. Its deep lining loses that bounce
        // independently of the light on the landing across the gap.
        float shaft=1;
        if(pit && height<0)
        {
            float below=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(-9f,0,height));
            shaft-=.95f*below*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(6f,9f,depth)));
        }
        float ambientAtLip=pit ? .09f : .065f;
        float torchAtLip=pit ? .035f : .08f;
        return new Vector2(light.x*Mathf.Lerp(ambientAtLip,1,open)*shaft,
            light.y*Mathf.Lerp(torchAtLip,1,open)*shaft);
    }
    internal Vector3 SetBack(Vector3 p)
    {
        if(cut==null)return p;
        float fade=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(seamLimit+1,seamLimit+6,Depth(p)));
        return p+inward*(Setback*fade);
    }
    List<(Vector3 a,Vector3 b,Vector3 normal)> OpenEdges(List<Face> faces)
    {
        var edges=new Dictionary<(Vector3Int,Vector3Int),(int count,Vector3 a,Vector3 b,Vector3 n)>();
        void Add(Vector3 a,Vector3 b,Vector3 n)
        {
            if(Mathf.Max(Depth(a),Depth(b))>seamLimit+.1f)return;
            var x=Vector3Int.RoundToInt(a*500);var y=Vector3Int.RoundToInt(b*500);
            var key=(x.x!=y.x?x.x<y.x:x.y!=y.y?x.y<y.y:x.z<y.z)?(x,y):(y,x);
            edges.TryGetValue(key,out var old);edges[key]=(old.count+1,a,b,n);
        }
        foreach(var f in faces){Add(f.a,f.b,f.n);Add(f.b,f.c,f.n);Add(f.c,f.a,f.n);}
        return edges.Values.Where(e=>e.count==1 && Mathf.Max(e.a.y,e.b.y)>=origin.y+.12f)
            .Select(e=>(e.a,e.b,e.n)).ToList();
    }
    internal void CloseReveal(Func<Vector3,SandyPassageStone.Section> section,Func<Vector3,Vector3,float,Color> lightAt)
    {
        if(cut==null)return;
        Vector3 Outside(Vector3 p)
        {
            var v=p-origin;
            return AztecLavaCaveStone.Across*(Vector3.Dot(v,AztecLavaCaveStone.Across)/3.3f)+
                Vector3.up*Mathf.SmoothStep(0,1,Mathf.InverseLerp(2.5f,4.4f,v.y));
        }
        foreach(var edge in cut)
        {
            var a=edge.a;var b=edge.b;var bay=section((a+b)*.5f);
            var frontA=a+Outside(a)*.11f;var frontB=b+Outside(b)*.11f;
            var endA=SetBack(a);var endB=SetBack(b);
            foreach(var mesh in new[]{bay.cut,bay.distant})
            {
                int V(Vector3 p,float finish)=>mesh.Vertex(p,new Vector2(Depth(p)*.33f,
                    (p.y-origin.y)*.30f),Vector2.right,lightAt(p,edge.normal,finish));
                void Strip(int k,int l,int m,int n)
                {
                    mesh.Tri(k,l,n);mesh.Tri(k,n,m);mesh.Tri(k,n,l);mesh.Tri(k,m,n);
                }
                // Sample the same bake as the adjacent wall independently at both jambs.
                Strip(V(frontA,.67f),V(frontB,.67f),V(endA,1),V(endB,1));
                Strip(V(endA,.67f),V(endB,.67f),V(endA+Outside(a)*1.15f,.50f),V(endB+Outside(b)*1.15f,.50f));
            }
        }
    }
}
