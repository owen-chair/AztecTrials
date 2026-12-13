using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Surface = SandyWallCourses.Surface;
using Face = SandyPassageLight.Face;

internal sealed partial class SandyPassageStone
{
    internal sealed class Batch
    {
        internal readonly List<Vector3> positions = new List<Vector3>();
        readonly List<Vector2> grain = new List<Vector2>(), dressing = new List<Vector2>();
        readonly List<Vector2> path12 = new List<Vector2>(), path34 = new List<Vector2>();
        readonly List<Color32> colours = new List<Color32>();
        readonly List<int> triangles = new List<int>();
        readonly Dictionary<(Vector3Int,Vector2Int,Vector2Int,Color32,Vector2,Vector2),int> shared =
            new Dictionary<(Vector3Int,Vector2Int,Vector2Int,Color32,Vector2,Vector2),int>();

        internal int Vertex(Vector3 p,Vector2 uv,Vector2 uv2,Color32 light, Vector2 a=default,Vector2 b=default)
        {
            var key=(Vector3Int.RoundToInt(p*900),Vector2Int.RoundToInt(uv*2400),
                Vector2Int.RoundToInt(uv2*1500),light,a,b);
            if (shared.TryGetValue(key,out int i)) return i;
            i=positions.Count;shared.Add(key,i);positions.Add(p);grain.Add(uv);dressing.Add(uv2);
            colours.Add(light);path12.Add(a);path34.Add(b);return i;
        }
        internal void Tri(int a,int b,int c)
        {
            if (a==b||a==c||b==c || Vector3.Cross(positions[b]-positions[a],positions[c]-positions[a]).sqrMagnitude<1e-10f) return;
            triangles.Add(a);triangles.Add(b);triangles.Add(c);
        }
        internal Mesh Finish(string name, Matrix4x4 toLocal,bool stroke=false)
        {
            var m=new Mesh{name=name,indexFormat=positions.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};
            m.SetVertices(positions.Select(toLocal.MultiplyPoint3x4).ToList());m.SetUVs(0,grain);m.SetUVs(1,dressing);
            if (stroke){m.SetUVs(2,path12);m.SetUVs(3,path34);}
            m.SetColors(colours);m.SetTriangles(triangles,0,true);return m;
        }
    }
    internal sealed class Section
    {
        internal readonly Batch cut=new Batch(),distant=new Batch(),sand=new Batch(),brands=new Batch(),distantBrands=new Batch();
    }
    // These are the actual seams of the three stones in each course on the Pyramid
    // atlas's lower-left island (4 px gutters and a 504 px usable island).
    static readonly float[,] Joints={
        {7/504f,165/504f,337/504f},{88/504f,261/504f,426/504f},
        {22/504f,201/504f,364/504f},{94/504f,244/504f,416/504f}
    };
    static int Mod(int a,int n) => (a%n+n)%n;
    const float Slice=14f, Width=5.38f, Height=3.13f;
    readonly SandyPassageLight light;
    internal readonly SortedDictionary<int,Section> sections=new SortedDictionary<int,Section>();
    internal SandyPassageStone(SandyPassageLight light){this.light=light;}
    Section At(int i)
    {
        if (!sections.TryGetValue(i,out var s)) sections[i]=s=new Section();
        return s;
    }
    // Clip in the original face plane. In particular, an FBX triangulation edge
    // through the middle of a block can never turn into a mortar joint.
    static List<Vector2> Clip(List<Vector2> input,Vector2 normal,float offset)
    {
        var output=new List<Vector2>(input.Count+1);if(input.Count==0)return output;
        var a=input[input.Count-1];float da=Vector2.Dot(a,normal)-offset;
        foreach(var b in input)
        {
            float db=Vector2.Dot(b,normal)-offset;
            if ((da>=0)!=(db>=0)) output.Add(Vector2.LerpUnclamped(a,b,da/(da-db)));
            if(db>=0)output.Add(b);
            a=b;da=db;
        }
        return output;
    }
    enum Skin { Cut, Distant, Ceiling, Back }
    SandyPassageMouth mouth;
    Color LightAt(Vector3 p,Vector3 n,float finish)
    {
        var sample=light.Sample(p,n);
        if(mouth!=null)sample=mouth.Grade(p,sample);
        return SandyPassageLight.Tone(sample,finish);
    }
    int Index(Batch mesh,Surface s,Vector2 p,float height,Vector3 bevelNormal,float finish,Skin skin)
    {
        Vector3 point=s.Point(p);
        Vector3 n=s.Normal(p);
        Vector3 litNormal=(n+bevelNormal-s.face.n).normalized;
        if(skin==Skin.Back)
            point-=n*.012f;
        else if(skin!=Skin.Ceiling)
        {
            float toSlice=Mathf.Abs(point.x-Mathf.Round(point.x/Slice)*Slice);
            point+=n*((.009f+height)*s.Relief(p,toSlice));
        }
        if(mouth!=null)point=mouth.SetBack(point);
        var uv=skin==Skin.Ceiling?p*.26f:new Vector2(p.x/Width,p.y/Height);
        bool mortarTexture=skin==Skin.Distant;
        var colour=LightAt(point,litNormal,finish);
        return mesh.Vertex(point,uv,mortarTexture?Vector2.zero:Vector2.right,colour);
    }
    static float Cross(Vector2 a,Vector2 b)=>a.x*b.y-a.y*b.x;
    struct Vertex
    {
        internal Vector2 p;internal float h;
        internal Vertex(Vector2 p,float h){this.p=p;this.h=h;}
    }
    void Polygon(Batch batch,Surface s,List<Vector2> boundary,Vertex[] shape,Vector3 n,float finish,Skin skin=Skin.Cut)
    {
        var poly=new List<Vertex>(shape);
        for(int j=0;j<boundary.Count && poly.Count>=3;j++)
        {
            var a=boundary[j];Vector2 edge=boundary[(j+1)%boundary.Count]-a;
            if(edge.sqrMagnitude<1e-10f)continue;
            var prev=poly[poly.Count-1];float dp=Cross(edge,prev.p-a);
            var next=new List<Vertex>(poly.Count+1);
            foreach(var b in poly)
            {
                float d=Cross(edge,b.p-a);
                if((dp>=0)!=(d>=0))
                {
                    float t=dp/(dp-d);
                    next.Add(new Vertex(Vector2.LerpUnclamped(prev.p,b.p,t),Mathf.LerpUnclamped(prev.h,b.h,t)));
                }
                if(d>=0)next.Add(b);prev=b;dp=d;
            }
            poly=next;
        }
        if(poly.Count<3)return;
        int a0=Index(batch,s,poly[0].p,poly[0].h,n,finish,skin),a1=Index(batch,s,poly[1].p,poly[1].h,n,finish,skin);
        for(int j=2;j<poly.Count;j++){int a2=Index(batch,s,poly[j].p,poly[j].h,n,finish,skin);batch.Tri(a0,a1,a2);a1=a2;}
    }
    static float Hash(int col,int row)
    {
        uint h=unchecked((uint)(col*73856093 ^ row*19349663));
        h^=h>>16;h*=0x7feb352du;h^=h>>15;return (h&65535)/65535f;
    }
    static float Joint(int col,int row,float width) =>
        (Mathf.FloorToInt(col/3f)+Joints[Mod(row,4),Mod(col,3)])*width;
    void Block(Batch target,Surface s,List<Vector2> boundary,int col,int row)
    {
        float l=Joint(col,row,Width),r=Joint(col+1,row,Width);
        float b=row*Height*.25f,t=(row+1)*Height*.25f;
        float seed=Hash(col,row), bevel=.023f+.016f*seed, depth=.022f+.035f*Hash(col+1,row-1);
        float chip=.026f+.080f*seed, opposite=.022f+.052f*Hash(col,row+1);
        var outer=new[]{new Vector2(l,b),new Vector2(r,b),new Vector2(r,b),new Vector2(r,t),
            new Vector2(r,t),new Vector2(l,t),new Vector2(l,t),new Vector2(l,b)};
        var top=new[]{new Vector2(l+chip+bevel,b+bevel),new Vector2(r-opposite-bevel,b+bevel),
            new Vector2(r-bevel,b+opposite+bevel),new Vector2(r-bevel,t-chip-bevel),
            new Vector2(r-chip-bevel,t-bevel),new Vector2(l+opposite+bevel,t-bevel),
            new Vector2(l+bevel,t-opposite-bevel),new Vector2(l+bevel,b+chip+bevel)};
        var face=new Vertex[8];
        for(int i=0;i<8;i++)
        {
            int j=(i+1)%8;face[i]=new Vertex(top[i],depth);
            Vector2 outward=((outer[i]+outer[j])-(top[i]+top[j])).normalized;
            var normal=(s.face.n*.83f+(s.along.normalized*outward.x+s.up.normalized*outward.y)*.55f).normalized;
            Polygon(target,s,boundary,new[]{new Vertex(outer[i],0),new Vertex(outer[j],0),new Vertex(top[j],depth),face[i]},normal,.78f);
        }
        Polygon(target,s,boundary,face,s.face.n,.99f+.024f*(seed-.5f));
    }
    void Grid(Batch batch,Surface s,List<Vector2> polygon,float step,Skin skin)
    {
        float minX=polygon.Min(p=>p.x),maxX=polygon.Max(p=>p.x),minY=polygon.Min(p=>p.y),maxY=polygon.Max(p=>p.y);
        float h=skin==Skin.Distant?.024f:0;
        for(int j=Mathf.FloorToInt(minY/step);j<=Mathf.FloorToInt(maxY/step);j++)
            for(int i=Mathf.FloorToInt(minX/step);i<=Mathf.FloorToInt(maxX/step);i++)
            {
                float x=i*step,y=j*step;
                Polygon(batch,s,polygon,new[]{new Vertex(new Vector2(x,y),h),new Vertex(new Vector2(x+step,y),h),
                    new Vertex(new Vector2(x+step,y+step),h),new Vertex(new Vector2(x,y+step),h)},s.face.n,1,skin);
            }
    }
    void Dress(Surface s,List<Vector2> polygon,Section section)
    {
        if(s.face.smooth)
        {
            Grid(section.cut,s,polygon,1.15f,Skin.Ceiling);
            Grid(section.distant,s,polygon,2.15f,Skin.Ceiling);
            return;
        }
        float minX=polygon.Min(p=>p.x),maxX=polygon.Max(p=>p.x),minY=polygon.Min(p=>p.y),maxY=polygon.Max(p=>p.y);
        for(int row=Mathf.FloorToInt(minY*4/Height);row<=Mathf.FloorToInt(maxY*4/Height);row++)
            for(int col=Mathf.FloorToInt(minX/Width)*3-1;col<=Mathf.FloorToInt(maxX/Width)*3+2;col++)
                if(Joint(col+1,row,Width)>minX&&Joint(col,row,Width)<maxX)Block(section.cut,s,polygon,col,row);
        Grid(section.distant,s,polygon,1.75f,Skin.Distant);

        // The underlay seals T-junctions but sits entirely behind both finishes.
        foreach(var batch in new[]{section.cut,section.distant})
        {
            int a=Index(batch,s,polygon[0],0,s.face.n,.73f,Skin.Back);
            int b=Index(batch,s,polygon[1],0,s.face.n,.73f,Skin.Back);
            for(int i=2;i<polygon.Count;i++)
            {
                int c=Index(batch,s,polygon[i],0,s.face.n,.73f,Skin.Back);batch.Tri(a,b,c);b=c;
            }
        }
    }
    internal void Walls(List<Face> faces,SandyWallCourses charts,SandyPassageMouth portal)
    {
        mouth=portal;
        foreach(var f in faces)
        {
            var s=charts.surfaces[f];
            var poly=new List<Vector2>{s.Plan(f.a),s.Plan(f.b),s.Plan(f.c)};
            int first=Mathf.FloorToInt(Mathf.Min(f.a.x,f.b.x,f.c.x)/Slice);
            int last=Mathf.FloorToInt(Mathf.Max(f.a.x,f.b.x,f.c.x)/Slice);
            var dir=new Vector2(s.along.x,s.up.x);
            // Relative to the first vertex; shallow planes retain enough precision at world Z=3200.
            float origin=f.a.x-Vector2.Dot(dir,poly[0]);
            for(int i=first;i<=last;i++)
            {
                var part=first==last?poly:Clip(poly,dir,i*Slice-origin);
                if(i!=last)part=Clip(part,-dir,origin-(i+1)*Slice);
                if(part.Count>=3)Dress(s,part,At(i));
            }
        }
        if(portal!=null)portal.CloseReveal(p=>At(Mathf.FloorToInt(p.x/Slice)),LightAt);
    }
    internal void Sand(List<Face> faces)
    {
        var normals=new Dictionary<Vector3Int,Vector3>();
        Vector3Int Key(Vector3 p)=>Vector3Int.RoundToInt(p*500);
        void Accumulate(Vector3 p, Vector3 q, Vector3 r,Vector3 n)
        {
            var key=Key(p);normals.TryGetValue(key,out var sum);
            normals[key]=sum+n*Vector3.Angle(q-p,r-p);
        }
        foreach(var f in faces){Accumulate(f.a,f.b,f.c,f.n);Accumulate(f.b,f.c,f.a,f.n);Accumulate(f.c,f.a,f.b,f.n);}
        foreach(var f in faces)
        {
            var batch=At(Mathf.FloorToInt(f.Center.x/Slice)).sand;
            Pave(batch,f.a,f.b,f.c,normals[Key(f.a)].normalized,normals[Key(f.b)].normalized,normals[Key(f.c)].normalized,0);
        }
    }
    void Pave(Batch mesh,Vector3 a,Vector3 b,Vector3 c,Vector3 na,Vector3 nb,Vector3 nc,int depth)
    {
        float ab=(b-a).sqrMagnitude,bc=(c-b).sqrMagnitude,ca=(a-c).sqrMagnitude;
        if(depth<8 && Mathf.Max(ab,bc,ca)>4)
        {
            if(bc>=ab&&bc>=ca){var mid=(b+c)*.5f;var nm=(nb+nc).normalized;Pave(mesh,b,mid,a,nb,nm,na,depth+1);Pave(mesh,mid,c,a,nm,nc,na,depth+1);}
            else if(ca>=ab){var mid=(c+a)*.5f;var nm=(nc+na).normalized;Pave(mesh,c,mid,b,nc,nm,nb,depth+1);Pave(mesh,mid,a,b,nm,na,nb,depth+1);}
            else{var mid=(a+b)*.5f;var nm=(na+nb).normalized;Pave(mesh,a,mid,c,na,nm,nc,depth+1);Pave(mesh,mid,b,c,nm,nb,nc,depth+1);}
            return;
        }
        int IndexAt(Vector3 p,Vector3 n)
        {
            // Continuous sand grain through the junctions, including the steep chute.
            var uv=new Vector2((p.x-400)*.18f+(p.z-3240)*.072f,(p.z-3240)*.20f+p.y*.155f);
            var colour=LightAt(p,n,1.035f);
            colour.b*=.96f;
            return mesh.Vertex(p,uv,new Vector2(.54f,-.38f),colour);
        }
        mesh.Tri(IndexAt(a,na),IndexAt(b,nb),IndexAt(c,nc));
    }
    internal void Torch(SandyPassageLight.Lamp lamp,Mesh model,int number,bool distant=false)
    {
        var section=At(Mathf.FloorToInt(lamp.hot.x/Slice));
        var mesh=distant?section.distantBrands:section.brands;
        AddTorch(mesh,lamp.pose,model,number);
    }
    internal static void AddTorch(Batch mesh,Matrix4x4 pose,Mesh model,int number)
    {
        var pos=model.vertices;var uv=model.uv;var data=model.uv2;var colour=model.colors32;var ids=new int[pos.Length];
        for(int i=0;i<pos.Length;i++)
        {
            var a=uv[i];if(data[i].y>1.5f)a.y+=Mathf.Repeat(number*.618034f,1);
            ids[i]=mesh.Vertex(pose.MultiplyPoint3x4(pos[i]),a,data[i],colour[i]);
        }
        var tr=model.triangles;for(int i=0;i<tr.Length;i+=3)mesh.Tri(ids[tr[i]],ids[tr[i+1]],ids[tr[i+2]]);
    }
}
