using System;
using System.Collections.Generic;
using UnityEngine;

// An editor-only, two-sided ray bake. Only the stationary architecture participates:
// a crusher parked across a corridor must not cast a permanent shadow.
internal sealed class SandyPassageLight
{
    internal struct Face
    {
        internal Vector3 a, b, c, n;
        internal bool smooth;
        internal Face(Vector3 a, Vector3 b, Vector3 c)
        {
            this.a = a; this.b = b; this.c = c; smooth = false;
            n = Vector3.Cross(b - a, c - a).normalized;
        }
        internal Vector3 Center => (a + b + c) / 3;
        internal Vector3 Closest(Vector3 p)
        {
            Vector3 ab = b - a, ac = c - a, ap = p - a;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0 && d2 <= 0) return a;
            Vector3 bp = p - b;
            float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0 && d4 <= d3) return b;
            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0 && d1 >= 0 && d3 <= 0) return a + ab * (d1 / (d1 - d3));
            Vector3 cp = p - c;
            float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0 && d5 <= d6) return c;
            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0 && d2 >= 0 && d6 <= 0) return a + ac * (d2 / (d2 - d6));
            float va = d3 * d6 - d5 * d4;
            if (va <= 0 && d4 >= d3 && d5 >= d6) return b + (c - b) * ((d4-d3) / (d4-d3+d5-d6));
            return a + (ab * vb + ac * vc) / (va + vb + vc);
        }
    }

    internal struct Lamp
    {
        internal Matrix4x4 pose;
        internal Vector3 hot, bounce, facing;
        internal bool hasBounce;
    }
    struct Node { internal Bounds bounds; internal int start, count, left, right; }
    readonly List<Node> nodes = new List<Node>();
    readonly Face[] faces;
    readonly List<Lamp> lights = new List<Lamp>();
    readonly Dictionary<(Vector3Int point,Vector3Int normal),Vector2> cache =
        new Dictionary<(Vector3Int,Vector3Int),Vector2>();
    // Shared with the moving stones, whose five baked light samples are mixed in the vertex shader.
    internal static readonly Vector4 Ambient = new Vector4(.016f, .014f, .0115f, 0);
    internal static readonly Vector4 Fire = new Vector4(.80f, .535f, .31f, 0);
    static readonly Vector2[] Hemisphere = {
        Vector2.right, Vector2.left, Vector2.up, Vector2.down,
        new Vector2(.7071f,.7071f), new Vector2(-.7071f,.7071f),
        new Vector2(.7071f,-.7071f), new Vector2(-.7071f,-.7071f)
    };

    internal SandyPassageLight(List<Face> all)
    {
        faces = all.ToArray();
        Build(0, faces.Length);
    }
    int Build(int start, int count)
    {
        int index = nodes.Count; nodes.Add(default);
        var b = new Bounds(faces[start].a, Vector3.zero);
        for (int i=start; i<start+count; i++) { b.Encapsulate(faces[i].a); b.Encapsulate(faces[i].b); b.Encapsulate(faces[i].c); }
        b.Expand(.008f);
        var node = new Node {bounds=b, start=start, count=count};
        if (count > 10)
        {
            Vector3 s=b.size; int axis=s.y>s.x && s.y>s.z ? 1 : s.x>s.z ? 0 : 2;
            Array.Sort(faces, start, count, Comparer<Face>.Create((x,y)=>x.Center[axis].CompareTo(y.Center[axis])));
            int half=count/2;
            node.count=0; node.left=Build(start,half); node.right=Build(start+half,count-half);
        }
        nodes[index]=node; return index;
    }
    bool Trace(int i, Ray ray, ref float limit, bool first)
    {
        var node=nodes[i];
        if (!node.bounds.IntersectRay(ray,out float entry) || entry>limit) return false;
        if (node.count==0)
        {
            bool left=Trace(node.left,ray,ref limit,first);
            if (left && first) return true;
            return Trace(node.right,ray,ref limit,first) || left;
        }
        bool hit=false;
        for (int j=node.start;j<node.start+node.count;j++)
        {
            var f=faces[j]; Vector3 ab=f.b-f.a, ac=f.c-f.a, h=Vector3.Cross(ray.direction,ac);
            float det=Vector3.Dot(ab,h);
            if (Mathf.Abs(det)<.000001f) continue;
            float inv=1/det; Vector3 s=ray.origin-f.a;
            float u=inv*Vector3.Dot(s,h); if (u<0 || u>1) continue;
            Vector3 q=Vector3.Cross(s,ab); float v=inv*Vector3.Dot(ray.direction,q);
            if (v<0 || u+v>1) continue;
            float t=inv*Vector3.Dot(ac,q);
            if (t<=.008f || t>=limit) continue;
            limit=t; hit=true; if (first) return true;
        }
        return hit;
    }
    internal void AddLamp(ref Lamp lamp)
    {
        // Reflected sand light is broad and low. Locate the actual floor on ramps too.
        Vector3 origin=lamp.hot+lamp.facing*.58f;
        float drop=15;
        lamp.hasBounce=Trace(0,new Ray(origin,Vector3.down),ref drop,false);
        lamp.bounce=origin+Vector3.down*(drop-.22f);
        lights.Add(lamp);
    }
    bool Visible(Vector3 from, Vector3 to)
    {
        Vector3 d=to-from;float length=d.magnitude;
        if (length<.11f) return true;
        float limit=length-.045f;
        return !Trace(0,new Ray(from,d/length),ref limit,true);
    }
    static float Falloff(float d2,float reach,float rolloff)
    {
        float fade=Mathf.Clamp01(1-d2/(reach*reach));
        return fade*fade/(1+rolloff*d2);
    }
    internal Vector2 Sample(Vector3 p, Vector3 n)
    {
        var key=(Vector3Int.RoundToInt(p*14),Vector3Int.RoundToInt(n*12));
        if (cache.TryGetValue(key,out var value)) return value;
        Vector3 from=p+n*.045f;
        Vector3 tangent=Vector3.Cross(Mathf.Abs(n.y)<.8f?Vector3.up:Vector3.right,n).normalized;
        Vector3 side=Vector3.Cross(n,tangent);
        float access=0;
        foreach (var sampleDir in Hemisphere)
        {
            Vector3 around=tangent*sampleDir.x+side*sampleDir.y;
            float dist=4f;
            Trace(0,new Ray(from,(n*.56f+around).normalized),ref dist,false);
            access+=(.62f*Fade(0,1.3f,dist)+.38f*Fade(0,4f,dist))/Hemisphere.Length;
        }
        float direct=0;
        const float reach=19f, bounceReach=12f;
        foreach (var lamp in lights)
        {
            Vector3 delta=lamp.hot-p; float d2=delta.sqrMagnitude;
            if (d2>reach*reach) continue;
            float face=Mathf.Max(0,Vector3.Dot(n,delta)/Mathf.Sqrt(Mathf.Max(.01f,d2)));
            if (face>0)
            {
                Vector3 spread=Vector3.Cross(Vector3.up,lamp.facing)*.105f;
                float visible=(Visible(from,lamp.hot+Vector3.up*.27f+spread)? .34f:0)
                    +(Visible(from,lamp.hot-spread)? .33f:0)
                    +(Visible(from,lamp.hot-Vector3.up*.18f)? .33f:0);
                direct+=1.48f*visible*face*Falloff(d2,reach,.20f);
            }
            if (!lamp.hasBounce) continue;
            Vector3 reflected=lamp.bounce-p; float r2=reflected.sqrMagnitude;
            float facing=Mathf.Clamp01(Vector3.Dot(n,reflected)/Mathf.Sqrt(Mathf.Max(.02f,r2)));
            if (r2<bounceReach*bounceReach && Visible(from,lamp.bounce))
                direct+=.15f*(.12f+.88f*facing)*access*Falloff(r2,bounceReach,.15f);
        }
        value=new Vector2(.14f+.86f*access*access,direct);
        // Distance down the actual fall, including its vertical run. The short pools
        // at either end die away around the lip before they can light the shaft.
        var offset=p-new Vector3(369.8f,1.2f,3206.9f);
        float along=.80f*Vector3.Dot(offset,AztecLavaCaveStone.Run)-.60f*offset.y;
        float sideOffset=Mathf.Abs(Vector3.Dot(offset,AztecLavaCaveStone.Across));
        float zone=Fade(-11,-4,along)*(1-Fade(32,43,along))*(1-Fade(5.0f,8.5f,sideOffset));
        if(zone>0)
        {
            float shaft=Fade(-1.5f,5.5f,along)*(1-Fade(24,34,along));
            value.x*=Mathf.Lerp(1,Mathf.Lerp(.34f,.017f,shaft),zone);
            value.y*=Mathf.Lerp(1,Mathf.Lerp(.25f,.004f,shaft),zone);
        }
        cache.Add(key,value);return value;
    }
    static float Fade(float a,float b,float x)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,x));
    internal static Color Tone(Vector2 light,float finish)
    {
        float ambient=light.x;float fire=light.y;
        return new Color(Mathf.Sqrt(Ambient.x*ambient+Fire.x*fire)*finish,
            Mathf.Sqrt(Ambient.y*ambient+Fire.y*fire)*finish,Mathf.Sqrt(Ambient.z*ambient+Fire.z*fire)*finish,1);
    }
}
