using System;
using System.Collections.Generic;
using UnityEngine;

// One traced bay from walltexture_a. XY is in original atlas pixels (top left origin),
// Z is the stone's projection in metres. Both sides and every bay reuse this template.
internal sealed class BoulderNookCarving
{
    internal struct Vertex
    {
        internal Vector3 point, normal;
        internal Vector2 uv;
        internal Vector4 horizon;
        internal float exposure;
    }

    internal readonly List<Vertex> vertices = new List<Vertex>();
    internal readonly List<int> triangles = new List<int>();
    readonly Dictionary<(Vector3, Vector3, Vector2, float), int> shared = new Dictionary<(Vector3, Vector3, Vector2, float), int>();
    const float PixelWidth = .026f, PixelHeight = .01163f;
    const float Bed = -.008f;
    const int AtlasWidth = 1024, WallRows = 420;
    bool second, mirror;

    internal static Vector2 AtlasUV(Vector3 p) => new Vector2(p.x / AtlasWidth, 1f - p.y / 2048f);
    static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
    static Vector3 Metric(Vector3 p) => new Vector3(p.x * PixelWidth, p.y * PixelHeight, p.z);

    internal BoulderNookCarving()
    {
        Nook(false);
        Nook(true);
        second = false;
        Shoulders();
        BakeContact();
    }

    void Nook(bool other)
    {
        second = other;
        // Trace the joints in the two dressed uprights. Their stops and the sill
        // meet the four actual edges of the open recess in the backing mesh.
        Pier(274.0f, 293.1f, new[]{10,43,65,113,137,168,210,251,273,311,352,401,416});
        Pier(362.4f, 380.7f, new[]{11,48,91,114,139,166,209,261,276,312,352,400,416});
        Block(294.0f,15.2f,361.2f,110.4f,Bed,.055f,.019f);
        Block(294.0f,114.6f,361.0f,151.0f,Bed,.071f,.016f);
        Block(293.9f,152.3f,361.4f,167.9f,Bed,.130f,.024f);

        // Different crests on the two plaques, over a shared reversed fret.
        mirror = other;
        Glyph(.055f,.095f, 297,51, 310,51, 310,56, 301,56, 301,66, 307,66, 307,60, 311,60, 311,71, 297,71);
        Glyph(.055f,.107f, 337,52, 359,52, 359,57, 352,57, 352,99, 341,99, 341,94, 347,94, 347,57, 337,57);
        Glyph(.055f,.092f, 315,53, 335,53, 335,56, 326,56, 326,64, 321,64, 321,57, 315,57);
        Glyph(.055f,.100f, 317,65, 323,65, 323,67, 337,67, 337,72, 331,72, 331,77, 327,77, 327,72, 317,72);
        Glyph(.055f,.084f, 301,76, 306,76, 306,86, 313,86, 313,82, 318,82, 318,91, 301,91);
        Glyph(.055f,.088f, 320,81, 336,81, 336,85, 333,85, 333,89, 329,89, 329,85, 320,85);
        Glyph(.055f,.087f, 299,23, 305,23, 305,37, 311,37, 311,42, 299,42);
        Glyph(.055f,.093f, 346,23, 358,23, 358,29, 353,29, 353,42, 358,42, 358,47, 346,47);
        mirror = false;
        if (other)
        {
            Glyph(.071f,.109f, 300,118, 342,118, 342,123, 308,123, 308,135, 302,135, 302,123, 300,123);
            Glyph(.071f,.101f, 313,137, 342,137, 342,143, 313,143);
            Glyph(.071f,.105f, 345,117, 354,117, 354,145, 349,145, 349,126, 345,126);
        }
        else
        {
            Glyph(.071f,.110f, 303,123, 308,123, 308,132, 320,132, 320,118, 333,118, 333,132, 337,132, 337,138, 302,138, 302,132, 303,132);
            Glyph(.071f,.107f, 338,119, 355,119, 355,124, 350,124, 350,136, 345,136, 345,124, 338,124);
        }

        // A broad shelf and its narrower, stepped course underneath.
        Block(292.8f,327.6f,362.1f,336.4f,Bed,.178f,.025f);
        Block(294.0f,336.8f,320.2f,350.0f,Bed,.112f,.016f);
        Block(321.2f,336.8f,344.4f,350.0f,Bed,.124f,.017f);
        Block(345.2f,336.8f,361.0f,350.0f,Bed,.110f,.016f);
        Block(294.0f,352.5f,360.9f,415.5f,Bed,.044f,.017f);
        Glyph(.044f,.087f, 306,372, 315,368, 342,368, 342,374, 315,374, 315,398, 309,398, 309,380, 306,380);
        Glyph(.044f,.083f, 318,378, 338,378, 338,385, 318,385);
        Glyph(.044f,.080f, 341,376, 349,376, 349,394, 342,394, 342,387, 341,387);
    }

    void Pier(float left, float right, int[] courses)
    {
        for (int i = 1; i < courses.Length; i++)
        {
            float depth = .086f + .010f * ((i + (second ? 1 : 0)) % 4);
            Block(left, courses[i-1] + .62f, right, courses[i] - .63f, Bed, depth, .018f);
        }
    }

    void Shoulders()
    {
        // The nearest field stones in each course taper back to the painted
        // masonry. The horizontal extents are measured from the original joints.
        int[][] joints = {
            new[]{253,434,625,781}, new[]{249,434,593,786}, new[]{253,434,597,784},
            new[]{244,403,630,778}, new[]{247,402,600,782}, new[]{229,434,625,780}
        };
        int[][] courses = {
            new[]{115,165,209,269,305,352,400}, new[]{115,165,213,269,305,351,400},
            new[]{115,165,213,269,306,351,400}, new[]{115,165,214,269,305,352,400}
        };
        int[] beside = {272,383,643,754};
        for (int row = 0; row < joints.Length; row++)
            for (int wing = 0; wing < beside.Length; wing++)
            {
                float end = joints[row][wing], jamb = beside[wing];
                Block(Mathf.Min(end,jamb)+.65f, courses[wing][row]+.7f, Mathf.Max(end,jamb)-.65f,
                    courses[wing][row+1]-.7f, Bed,.037f,.012f, jamb > end ? 1 : -1);
            }
        foreach (var span in new[]{new Vector2(222,272),new Vector2(383,438),new Vector2(597,643),new Vector2(754,799)})
        {
            int taper = span.x < 300 || span.x > 500 && span.x < 650 ? 1 : -1;
            Block(span.x,64.5f,span.y,71.0f,Bed,.047f,.012f,taper);
            Block(span.x,102.4f,span.y,112.1f,Bed,.055f,.015f,taper);
        }
    }

    // Invert the registration used by the original two UV openings.
    Vector2 Register(float x, float y)
    {
        if (mirror) x = 655.36f - x;
        if (second)
        {
            const float a=293.888f, b=361.472f, c=663.552f, d=733.184f;
            x = x < a ? x + c - a : x > b ? x + d - b : Mathf.Lerp(c, d, (x-a)/(b-a));
        }
        return new Vector2(x,y);
    }

    void Block(float l, float t, float r, float b, float bed, float top, float bevel, int taper = 0)
    {
        // One chipped arris breaks the silhouette while leaving the other
        // three corners square. The chip follows the block, including its bevel.
        float chipX = Mathf.Min((r-l)*.14f,1.65f), chipY = Mathf.Min((b-t)*.18f,2.7f);
        var shape = top >= .11f || (int)t % 4 == 0 && taper == 0
            ? new[]{Register(l,t),Register(r-chipX,t),Register(r,t+chipY),Register(r,b),Register(l,b)}
            : new[]{Register(l,t+.4f),Register(r,t),Register(r,b-.3f),Register(l,b)};
        Stone(shape,bed,top,bevel,taper);
    }

    void Glyph(float bed, float top, params float[] coords)
    {
        var shape = new Vector2[coords.Length/2];
        for (int i = 0; i < shape.Length; i++) shape[i] = Register(coords[2*i], coords[2*i+1]);
        if (mirror) Array.Reverse(shape);
        Stone(shape,bed-.002f,top,.009f);
    }

    // A ring connects each footprint to its inset face. Taller stones get a
    // straight return below their bevel; the small cuts need only one ring.
    void Stone(Vector2[] shape, float bed, float top, float bevel, int taper = 0)
    {
        var low = shape[0];
        var high = shape[0];
        foreach (var p in shape) { low = Vector2.Min(low,p); high = Vector2.Max(high,p); }
        int n=shape.Length;
        var lip=new Vector3[n];
        var foot=new Vector3[n];
        var cap=new Vector3[n];
        bool straight = top-bed>.121f;
        for (int i=0;i<n;i++)
        {
            var at = shape[i];
            var incoming = (Vector2)Metric(at - shape[(i+n-1)%n]);
            var outgoing = (Vector2)Metric(shape[(i+1)%n]-at);
            var a = new Vector2(-incoming.y,incoming.x).normalized;
            var b = new Vector2(-outgoing.y,outgoing.x).normalized;
            var offset = (a+b)*(bevel/Mathf.Max(.15f,1+Vector2.Dot(a,b)));
            foot[i]=new Vector3(at.x,at.y,bed);
            lip[i]=new Vector3(at.x,at.y,straight ? top-bevel : bed);
            float reach = taper < 0 ? (high.x-at.x)/(high.x-low.x) : (at.x-low.x)/(high.x-low.x);
            float projection = taper == 0 ? top : Mathf.Lerp(.003f,top,reach);
            cap[i]=new Vector3(at.x + offset.x/PixelWidth,at.y + offset.y/PixelHeight,projection);
        }
        var edges = new Vector3[n];
        for (int i=0;i<n;i++)
            edges[i]=Vector3.Cross(Metric(lip[(i+1)%n]-lip[i]),Metric(cap[i]-lip[i])).normalized;
        for (int i=0;i<n;i++)
        {
            int j=(i+1)%n;
            if (straight) Strip(foot[i],foot[j],lip[j],lip[i],true,Vector3.zero,Vector3.zero);
            Strip(lip[i],lip[j],cap[j],cap[i],false,
                (edges[(i+n-1)%n]+edges[i]).normalized,(edges[i]+edges[j]).normalized);
        }
        Cap(cap);
    }

    int Add(Vector3 point, Vector3 normal, Vector2 uv, float exposure)
    {
        var key=(point,normal,uv,exposure);
        if (shared.TryGetValue(key,out int index)) return index;
        index=vertices.Count;
        vertices.Add(new Vertex{point=point,normal=normal,uv=uv,exposure=exposure});
        shared.Add(key,index);
        return index;
    }

    void Strip(Vector3 a, Vector3 b, Vector3 c, Vector3 d, bool upright, Vector3 normalA, Vector3 normalB)
    {
        Vector2 ua=AtlasUV(a),ub=AtlasUV(b),uc=AtlasUV(c),ud=AtlasUV(d);
        if (upright)
        {
            // Fold the stone's own edge texels onto its return. This retains
            // the painted patina and gives even a square lip usable UV area.
            Vector2 edge=(Vector2)Metric(b-a);
            Vector2 intoFace=new Vector2(-edge.y,edge.x).normalized*Mathf.Min(.055f,(d.z-a.z)*.5f);
            var across=new Vector3(intoFace.x/PixelWidth,intoFace.y/PixelHeight,0);
            ud=AtlasUV(a+across); uc=AtlasUV(b+across);
            normalA=normalB=Vector3.Cross(Metric(b-a),Metric(d-a)).normalized;
        }
        float foot=upright ? .73f : .86f;
        int ia=Add(a,normalA,ua,foot),ib=Add(b,normalB,ub,foot);
        int ic=Add(c,upright ? normalB : Vector3.forward,uc,upright ? .98f : 1f);
        int id=Add(d,upright ? normalA : Vector3.forward,ud,upright ? .98f : 1f);
        triangles.Add(ia);triangles.Add(ib);triangles.Add(ic);
        triangles.Add(ia);triangles.Add(ic);triangles.Add(id);
    }

    void Cap(Vector3[] ring)
    {
        // Ear clipping preserves the empty notches of the stepped glyphs.
        var order=new List<int>(ring.Length);
        var indices=new int[ring.Length];
        for (int i=0;i<ring.Length;i++)
        {
            order.Add(i);
            indices[i]=Add(ring[i],Vector3.forward,AtlasUV(ring[i]),1);
        }
        while (order.Count>3)
        {
            bool clipped=false;
            for (int j=0;j<order.Count;j++)
            {
                int a=order[(j+order.Count-1)%order.Count],b=order[j],c=order[(j+1)%order.Count];
                Vector2 p=ring[a],q=ring[b],r=ring[c];
                if (Cross(q-p,r-p)<=.001f) continue;
                bool occupied=false;
                foreach (int k in order)
                {
                    if (k==a || k==b || k==c) continue;
                    Vector2 h=ring[k];
                    if (Cross(q-p,h-p)>=-.001f && Cross(r-q,h-q)>=-.001f && Cross(p-r,h-r)>=-.001f)
                    { occupied=true;break; }
                }
                if (occupied) continue;
                triangles.Add(indices[a]);triangles.Add(indices[b]);triangles.Add(indices[c]);
                order.RemoveAt(j);clipped=true;break;
            }
            if (!clipped) throw new InvalidOperationException("Invalid carved outline at "+ring[0]);
        }
        foreach (int i in order) triangles.Add(indices[i]);
    }

    void BakeContact()
    {
        // Raster the actual bevels once. Probe their height horizon on eight
        // sides at several lengths, so joints and undercuts receive less fill.
        var height=new float[AtlasWidth*WallRows];
        for (int i=0;i<triangles.Count;i+=3)
        {
            Vector3 a=vertices[triangles[i]].point,b=vertices[triangles[i+1]].point,c=vertices[triangles[i+2]].point;
            float area=Cross(b-a,c-a);
            if (area<.001f) continue;
            int x0=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.x,b.x,c.x))),x1=Mathf.Min(AtlasWidth-1,Mathf.CeilToInt(Mathf.Max(a.x,b.x,c.x)));
            int y0=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.y,b.y,c.y))),y1=Mathf.Min(WallRows-1,Mathf.CeilToInt(Mathf.Max(a.y,b.y,c.y)));
            for (int y=y0;y<=y1;y++) for (int x=x0;x<=x1;x++)
            {
                var p=new Vector2(x,y)-(Vector2)a;
                float u=Cross(p,c-a)/area,v=Cross(b-a,p)/area;
                if (u<0 || v<0 || u+v>1) continue;
                int row=y*AtlasWidth+x;
                height[row]=Mathf.Max(height[row],a.z+u*(b.z-a.z)+v*(c.z-a.z));
            }
        }
        float[] lengths={.035f,.080f,.16f,.30f,.52f};
        for (int i=0;i<vertices.Count;i++)
        {
            var v=vertices[i];
            float horizons=0;
            for (int j=0;j<8;j++)
            {
                float angle=j*Mathf.PI*.25f;
                float xDir=Mathf.Cos(angle)/PixelWidth,yDir=Mathf.Sin(angle)/PixelHeight,slope=0;
                foreach (float len in lengths)
                {
                    int x=Mathf.Clamp(Mathf.RoundToInt(v.point.x+xDir*len),0,AtlasWidth-1);
                    int y=Mathf.Clamp(Mathf.RoundToInt(v.point.y+yDir*len),0,WallRows-1);
                    slope=Mathf.Max(slope,(height[y*AtlasWidth+x]-v.point.z-.008f)/len);
                }
                horizons+=slope/Mathf.Sqrt(1f+slope*slope);
                if (j%2==0) v.horizon[j/2]=slope;
            }
            v.exposure*=1f-.62f*horizons/8f;
            vertices[i]=v;
        }
    }
}
