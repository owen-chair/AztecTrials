using System;
using System.Collections.Generic;
using UnityEngine;

// Author in metres, with +Z along the rope. Each part is one painted, vertex-lit mesh per LOD.
internal sealed class CablewayMesh
{
    readonly List<Vector3> vertices = new List<Vector3>();
    readonly List<Vector2> uv = new List<Vector2>();
    readonly List<Color32> colors = new List<Color32>();
    readonly List<int> indices = new List<int>();
    readonly Vector3 sun;
    bool distant;
    static readonly Color32 Wood = C(168,132,93), End = C(128,103,73), Iron = C(86,96,91),
        Dark = C(60,67,64), Bolt = C(176,176,151), Paint = C(199,146,51), Edge = C(229,175,71),
        Foot = C(144,134,108), Wire = C(107,118,109);
    static Color32 C(byte r,byte g,byte b) => new Color32(r,g,b,255);
    static Vector3 P(float x,float y,float z) => new Vector3(x,y,z);
    internal CablewayMesh(Vector3 localSun) { sun=localSun.normalized; }

    int Vertex(Vector3 p,Vector2 tex,Color32 color,Vector3 n,float shade)
    {
        float lit=(.64f+.30f*Mathf.Max(0,Vector3.Dot(n,sun))+.10f*n.y)*shade;
        colors.Add(C((byte)Mathf.Clamp(color.r*lit,0,255),(byte)Mathf.Clamp(color.g*lit,0,255),(byte)Mathf.Clamp(color.b*lit,0,255)));
        uv.Add(tex);vertices.Add(p);return vertices.Count-1;
    }
    void Triangle(int a,int b,int c,Vector3 facing)
    {
        if(Vector3.Dot(Vector3.Cross(vertices[b]-vertices[a],vertices[c]-vertices[a]),facing)<0){int tmp=b;b=c;c=tmp;}
        indices.Add(a);indices.Add(b);indices.Add(c);
    }
    // Flat caps, continuous texture and shared cross sections along each face of a sweep.
    void Sweep(Vector3[][] rings,Vector3[] centres,Color32 color,bool wood,bool round=false,bool capEnds=true)
    {
        int count=rings[0].Length, length=rings.Length;
        bool rope=color.Equals(Wire);
        float l=wood?.018f:rope?.815f:.523f, r=wood?.474f:rope?.981f:.785f;
        int last=length-1;
        int stripStart=vertices.Count;
        if(distant||round)
        {
            float v=0;
            for(int k=0;k<length;k++)
            {
                if(k>0)v+=(centres[k]-centres[k-1]).magnitude*(wood?.23f:rope?.72f:1.25f);
                for(int j=0;j<=count;j++){
                    var point=rings[k][j%count];
                    int i=Vertex(point,new Vector2(Mathf.Lerp(l,r,(float)j/count),v),color,(point-centres[k]).normalized,1);
                    if(k==0||j==0)continue;
                    var normal=((point+rings[k][j-1])*.5f-centres[k]).normalized;
                    int a=i-count-2,b=i-count-1;
                    Triangle(a,b,i,normal);Triangle(a,i,i-1,normal);
                }
            }
        }
        else for(int side=0;side<count;side++)
        {
            int next=(side+1)%count, a=-1,b=-1;
            float v=side*.187f;
            for(int k=0;k<length;k++)
            {
                if(k>0) v+=(centres[k]-centres[k-1]).magnitude*(wood?.23f:1.25f);
                Vector3 outward=((rings[k][side]+rings[k][next])*.5f-centres[k]).normalized;
                int c=Vertex(rings[k][side],new Vector2(l,v),color,outward,1);
                int d=Vertex(rings[k][next],new Vector2(r,v),color,outward,1);
                if(k>0){Triangle(a,b,d,outward);Triangle(a,d,c,outward);}
                a=c;b=d;
            }
        }
        if(!capEnds)return;
        for(int k=0;k<2;k++)
        {
            int row=k==0?0:last;
            Vector3 outward=(centres[row]-centres[k==0?1:last-1]).normalized;
            if(distant){
                int ring=stripStart+row*(count+1);
                for(int j=1;j<count-1;j++)Triangle(ring,ring+j,ring+j+1,outward);
                continue;
            }
            int first=vertices.Count;
            for(int j=0;j<count;j++)
            {
                float angle=2*Mathf.PI*j/count;
                Vertex(rings[row][j],new Vector2((l+r)*.5f+Mathf.Cos(angle)*(r-l)*.47f,.5f+.46f*Mathf.Sin(angle)),color,outward,1);
            }
            for(int j=1;j<count-1;j++) Triangle(first,first+j,first+j+1,outward);
        }
    }
    static Vector2[] Section(float w,float d,float bevel)
    {
        w*=.5f;d*=.5f;
        if(bevel<=0) return new[]{new Vector2(-w,-d),new Vector2(w,-d),new Vector2(w,d),new Vector2(-w,d)};
        float b=Mathf.Min(bevel,Mathf.Min(w,d)*.65f);
        return new[]{new Vector2(-w+b,-d),new Vector2(w-b,-d),new Vector2(w,-d+b),new Vector2(w,d-b),
            new Vector2(w-b,d),new Vector2(-w+b,d),new Vector2(-w,d-b),new Vector2(-w,-d+b)};
    }
    void Beam(Vector3 a,Vector3 b,float width,float depth,Color32 color,float bevel=0,bool wood=false,bool capEnds=true)
    {
        var axis=(b-a).normalized;
        Vector3 x=Vector3.ProjectOnPlane(Mathf.Abs(axis.x)<.82f?Vector3.right:Vector3.forward,axis).normalized;
        Vector3 z=Vector3.Cross(axis,x).normalized;
        var profile=Section(width,depth,bevel);
        var bottom=new Vector3[profile.Length];var top=new Vector3[profile.Length];
        for(int i=0;i<profile.Length;i++){Vector3 v=x*profile[i].x+z*profile[i].y;bottom[i]=a+v;top[i]=b+v;}
        Sweep(new[]{bottom,top},new[]{a,b},color,wood,false,capEnds);
    }
    void Rod(Vector3 a,Vector3 b,float radius,Color32 color,int sides=8,bool capEnds=true)
    {
        Vector3 axis=(b-a).normalized;
        Vector3 u=Vector3.Cross(axis,Mathf.Abs(axis.y)>.85f?Vector3.right:Vector3.up).normalized;
        Vector3 v=Vector3.Cross(axis,u);
        var bottom=new Vector3[sides];var top=new Vector3[sides];
        for(int i=0;i<sides;i++){
            float theta=2f*Mathf.PI*i/sides;
            var offset=radius*(u*Mathf.Cos(theta)+v*Mathf.Sin(theta));bottom[i]=a+offset;top[i]=b+offset;
        }
        Sweep(new[]{bottom,top},new[]{a,b},color,false,true,capEnds);
    }
    void BoltOnX(Vector3 p,float side,float radius)
    {
        Rod(p,p+Vector3.right*(side*radius*.48f),radius,Bolt,6);
    }
    void Footing(Vector3 foot,Vector3 head,bool detailed)
    {
        var leg=(head-foot).normalized;
        Beam(foot-Vector3.up*.35f,foot+Vector3.up*.30f,1.16f,1.22f,Foot,detailed?.12f:0);
        Beam(foot+leg*.19f,foot+leg*1.16f,.83f,.84f,Iron,detailed?.05f:0);
        if(detailed) Beam(foot+leg*.94f,foot+leg*1.08f,.89f,.90f,Dark);
    }

    internal void Gantry(float[] ground,bool near)
    {
        distant=!near;
        // Rear bent carries the cable dead-end. Both road-facing portals stay open below their knees.
        float bevel=near?.065f:0;
        for(int row=0;row<2;row++)
        {
            float z=row==0?-5.9f:.50f, footZ=row==0?-7.15f:1.25f;
            for(int i=0;i<2;i++)
            {
                float side=i==0?-1:1;
                var foot=P(side*5.02f,ground[row*2+i],footZ);
                var top=P(side*3.67f,1.36f,z);
                Beam(foot,top,.69f,.74f,Wood,bevel,true,false);
                Footing(foot,top,near);
                Beam(Vector3.Lerp(foot,top,.77f),P(side*2.04f,1.22f,z),.35f,.38f,End,near?.035f:0,true,false);
                if(near){
                    Vector3 collar=Vector3.Lerp(foot,top,.91f),axis=(top-foot).normalized;
                    Beam(collar-axis*.24f,collar+axis*.24f,.76f,.81f,Iron,.025f);
                    BoltOnX(collar+Vector3.right*(side*.385f),side,.105f);
                }
            }
            Beam(P(-4.21f,1.39f,z),P(4.21f,1.39f,z),.83f,.76f,Wood,bevel,true);
            if(near){
                for(int i=0;i<2;i++){
                    float side=i==0?-1:1;
                    Beam(P(side*3.45f,1.39f,z),P(side*3.92f,1.39f,z),.89f,.82f,Dark,.032f);
                }
            }
        }
        for(int i=0;i<2;i++)
        {
            float side=i==0?-1:1;
            Beam(P(side*3.69f,.95f,-6.35f),P(side*3.69f,.95f,1.01f),.42f,.56f,Wood,bevel,true);
            // A diagonal side brace leaves the full vehicle passage open.
            Beam(P(side*4.57f,Mathf.Lerp(ground[i],1.36f,.39f),-6.68f),
                 P(side*3.77f,.58f,.45f),.30f,.32f,End,near?.03f:0,true,false);
        }
        // Cable saddle and lock-off drum under the rear lintel.
        for(int i=0;i<2;i++){
            float x=i==0?-.51f:.51f;
            Beam(P(x,-.28f,-5.9f),P(x,1.20f,-5.9f),.13f,.72f,Iron,near?.04f:0);
        }
        Rod(P(-.58f,.05f,-5.9f),P(.58f,.05f,-5.9f),.39f,Dark,near?12:6);
        if(near){
            for(int i=0;i<2;i++){
                float x=i==0?-.39f:.39f;
                Rod(P(x-.07f,.05f,-5.9f),P(x+.07f,.05f,-5.9f),.52f,Paint,10);
                BoltOnX(P(i==0?-.575f:.575f,.05f,-5.9f),i==0?-1:1,.16f);
            }
        }
    }

    // The original checkpoint switches shared a gantry leg. Give them a mount at their existing positions.
    internal void CheckpointPost(Vector3 lowerPanel,Vector3 forward,float floor,bool near)
    {
        var back=lowerPanel-forward*.23f;
        var side=Vector3.Cross(Vector3.up,forward).normalized;
        Beam(P(back.x,floor-.17f,back.z),back+Vector3.up*1.15f,.32f,.32f,Wood,near?.025f:0,true);
        foreach(float lift in new[]{0f,.90f}){
            var bracket=lowerPanel+Vector3.up*lift-forward*.12f;
            Beam(bracket-side*.65f,bracket+side*.65f,.13f,.13f,Dark);
        }
    }

    internal void Terminal(Vector3 cableDirection,bool near)
    {
        distant=!near;
        Beam(P(0,0,-.13f),P(0,0,.11f),1.22f,1.48f,Iron,near?.16f:.10f);
        Rod(-cableDirection*.64f,cableDirection*.04f,.20f,Dark,near?10:6);
        if(near){
            Rod(-cableDirection*.61f,-cableDirection*.44f,.24f,Paint,10);
            foreach(float x in new[]{-.44f,.44f})
                foreach(float y in new[]{-.53f,.53f})
                    Rod(P(x,y,-.13f),P(x,y,-.217f),.092f,Bolt,6);
        }
    }

    internal void Span(Vector3 end)
    {
        distant=true;
        Vector3 slope=end.normalized;
        Rod(-slope*5.93f,end,.082f,Wire,8);
    }

    void Cheek(float x,Vector2[] yz,float thickness,Color32 color)
    {
        var a=new Vector3[yz.Length];var b=new Vector3[yz.Length];
        var center=Vector3.zero;
        for(int i=0;i<yz.Length;i++){
            a[i]=P(x-thickness*.5f,yz[i].x,yz[i].y);b[i]=a[i]+Vector3.right*thickness;center+=a[i];
        }
        center/=yz.Length;
        Sweep(new[]{a,b},new[]{center,center+Vector3.right*thickness},color,false);
    }
    void Forging(bool near)
    {
        var curve=new[]{P(.16f,1.06f,0),P(.12f,.67f,0),P(-.23f,.42f,0),P(-.45f,.13f,0),P(-.45f,-.19f,0),
            P(-.26f,-.43f,0),P(.02f,-.50f,0),P(.30f,-.39f,0),P(.48f,-.13f,0),P(.53f,.13f,0),P(.48f,.33f,0)};
        var radius=new[]{.14f,.17f,.18f,.18f,.18f,.17f,.16f,.14f,.115f,.082f,.028f};
        int sides=near?8:4;var rings=new Vector3[curve.Length][];
        for(int j=0;j<curve.Length;j++){
            Vector3 axis=(curve[Math.Min(j+1,curve.Length-1)]-curve[Math.Max(0,j-1)]).normalized;
            Vector3 across=Vector3.Cross(axis,Vector3.forward);
            var ring=new Vector3[sides];rings[j]=ring;
            for(int i=0;i<sides;i++){
                float theta=2*Mathf.PI*i/sides;
                ring[i]=curve[j]+radius[j]*(Mathf.Cos(theta)*across+Mathf.Sin(theta)*Vector3.forward*.88f);
            }
        }
        Sweep(rings,curve,Paint,false,true);
        if(near) Beam(P(.12f,.65f,0),P(.48f,.25f,0),.055f,.09f,Bolt,.012f);
    }
    internal void Carriage(float wireHeight,bool near)
    {
        distant=!near;
        float y=wireHeight;
        foreach(float side in new[]{-1f,1f}){
            Vector2[] outline={new Vector2(y-.68f,-.41f),new Vector2(y-.16f,-.89f),new Vector2(y+.36f,-.89f),
                new Vector2(y+.57f,-.66f),new Vector2(y+.57f,.66f),new Vector2(y+.36f,.89f),
                new Vector2(y-.16f,.89f),new Vector2(y-.68f,.41f)};
            Cheek(side*.235f,outline,.09f,Iron);
            if(near){
                Vector2[] panel={new Vector2(y-.27f,-.67f),new Vector2(y+.06f,-.75f),new Vector2(y+.14f,-.64f),
                    new Vector2(y+.14f,.64f),new Vector2(y+.03f,.73f),new Vector2(y-.27f,.56f)};
                Cheek(side*.288f,panel,.018f,Paint);
            }
        }
        foreach(float z in new[]{-.52f,.52f}){
            Rod(P(-.19f,y+.284f,z),P(.19f,y+.284f,z),.264f,Dark,near?12:6,false);
            if(near)foreach(float s in new[]{-1f,1f}) BoltOnX(P(s*.281f,y+.28f,z),s,.118f);
        }
        Beam(P(0,y-.54f,0),P(.13f,1.05f,0),.19f,.23f,Dark,near?.035f:0);
        Rod(P(-.32f,y-.47f,0),P(.32f,y-.47f,0),.15f,Bolt,near?10:6);
        Rod(P(.14f,.94f,0),P(.14f,1.31f,0),.205f,Edge,near?9:6);
        Forging(near);
    }

    internal Mesh Finish(string name, Matrix4x4 toLocal)
    {
        for(int i=0;i<vertices.Count;i++)vertices[i]=toLocal.MultiplyPoint3x4(vertices[i]);
        if(toLocal.determinant<0)for(int i=0;i<indices.Count;i+=3){int a=indices[i];indices[i]=indices[i+1];indices[i+1]=a;}
        var mesh=new Mesh{name=name};
        mesh.SetVertices(vertices);mesh.SetUVs(0,uv);mesh.SetColors(colors);mesh.SetTriangles(indices,0);mesh.RecalculateBounds();
        return mesh;
    }
}
