using System;
using System.Collections.Generic;
using UnityEngine;

// The source cave and the two tunnels meet on welded opening edges. Move the cave
// ends of those edges to form the exposures, then return the rock to each original seam.
internal sealed partial class AztecLavaCaveStone
{
    readonly struct CaveMouth
    {
        public readonly bool launch;
        readonly Vector3 origin;
        public readonly Vector3 outward;

        public CaveMouth(bool launch)
        {
            this.launch = launch;
            origin = launch ? Spring : new Vector3(124.604f, -29.566f, 3242.98f);
            outward = launch ? Run : -Run;
        }

        // Across the opening, above the sill, and out into the gallery, all in metres.
        public Vector3 Local(Vector3 p)
        {
            var delta = p - origin;
            return new Vector3(Vector3.Dot(delta, Across), delta.y, Vector3.Dot(delta, outward));
        }

        public float Influence(Vector3 q)
        {
            return (1 - Smooth(10, 21, Mathf.Abs(q.x))) * (1 - Smooth(8, 17, Mathf.Abs(q.y - 2)))
                * (1 - Smooth(8, 18, Mathf.Abs(q.z)));
        }

        public bool OnSeam(Vector3 p)
        {
            var q = Local(p);
            return Mathf.Abs(q.x) < 3.63f && q.y > -.23f && q.y < 4.92f
                && q.z > (launch ? -.16f : -7.2f) && q.z < .19f;
        }

        // The leading lip of a flow falls back sharply into the seam beneath it.
        static float Bed(float h, float depth)
        {
            if (h < -1.42f || h > 2.20f) return 0;
            if (h < -.50f) return Mathf.Lerp(0, -.36f*depth, Mathf.InverseLerp(-1.42f,-.50f,h));
            if (h < .04f) return Mathf.Lerp(-.36f*depth, depth, Mathf.InverseLerp(-.50f,.04f,h));
            return depth * (1 - Mathf.InverseLerp(.04f,2.20f,h));
        }

        public Vector3 Front(Vector3 point)
        {
            var q = Local(point);
            float influence = Influence(q);
            if (influence <= 0) return point;
            float x=q.x, y=q.y, ax=Mathf.Abs(x);
            float seed = launch ? 1.4f : 5.1f;
            float dip = -.105f*x + .36f*Mathf.Sin(.43f*x+seed) + .15f*Mathf.Sin(.93f*x-seed);
            float h = y + dip;
            float joint = Noise(.142f*x+seed, .11f*y+seed);
            // The large beds cross the surround sideways and die out at different places.
            float relief = .38f + .58f*joint +
                Bed(h+6.6f,1.15f+.39f*Mathf.Sin(.27f*x)) +
                Bed(h+2.95f,1.41f+.63f*Mathf.Cos(.34f*x+seed)) +
                Bed(h-1.55f,1.40f+.81f*Mathf.Sin(.25f*x-seed)) +
                Bed(h-5.28f,1.85f+.63f*Mathf.Cos(.35f*x+seed)) +
                Bed(h-10.1f,1.24f+.70f*Mathf.Sin(.22f*x));
            float sill = 1-Smooth(.13f,2.14f,Mathf.Abs(y));
            float brow = 1-Smooth(.48f,2.70f,Mathf.Abs(y-4.55f));
            float core = 1-Smooth(3.30f,9.75f,ax);
            float nose = 4.04f - .33f*Smooth(1.25f,2.85f,ax) - .65f*Smooth(2.75f,4.45f,ax)
                + .18f*Mathf.Sin(x*1.35f+.2f)*Smooth(1.6f,3.2f,ax);
            float browDepth = (launch ? 2.90f : 2.55f) + .58f*Mathf.Sin(.61f*x+seed) - .11f*x;
            relief = Mathf.Lerp(relief, browDepth, core*brow);
            if (launch) relief = Mathf.Lerp(relief, nose, core*sill);

            // Widen the foot and chip the upper corners. The central headroom increases
            // towards the gallery. The existing masonry can still be seen inside the reveal.
            float halfway = Mathf.Clamp01(y/4.55f);
            float side = Mathf.Clamp(x/3.3f,-1,1);
            float flare = side*(.39f+.95f*(1-halfway)+.28f*Mathf.Sin(y*1.07f+seed+.60f*x))
                *(1-Smooth(5.5f,12.0f,ax));
            float crown = .89f+.39f*Mathf.Sin(.97f*x+seed) - 1.47f*Smooth(1.5f,3.6f,ax+.27f*x);
            float lift = brow*core*crown;
            if (launch) lift += sill*core*(.98f - .25f*Smooth(1.72f,3.5f,ax));
            if (!launch)
            {
                // The far sill is already part of the descending landing and the sand floor.
                float aboveRoad=Smooth(.05f,1.80f,y+.15f*Mathf.Max(0,q.z));
                influence *= Mathf.Lerp(aboveRoad,1,Smooth(3.4f,7.2f,ax));
            }
            return point + influence*(outward*relief + Across*flare + Vector3.up*lift);
        }

        public float SplitLength(Vector3 a, Vector3 b)
        {
            // Test the entire edge so a coarse source face cannot jump over the opening.
            Vector3 metric = new Vector3(1f/16, 1f/13, 1f/13);
            var u = Vector3.Scale(Local(a)-Vector3.up*2,metric);
            var v = Vector3.Scale(Local(b)-Vector3.up*2,metric)-u;
            float t = Mathf.Clamp01(-Vector3.Dot(u,v)/Mathf.Max(1e-8f,v.sqrMagnitude));
            float radius = (u+t*v).magnitude;
            if (radius > 1.5f) return 0;
            float target = Mathf.Lerp(1.03f,4.30f,Smooth(.30f,1.12f,radius));
            float length = (a-b).sqrMagnitude;
            return length > target*target ? length : 0;
        }
    }

    static CaveMouth NearMouth(Vector3 p) => new CaveMouth(p.x > 232);
    static float MouthInfluence(Vector3 p)
    {
        var mouth = NearMouth(p);
        return mouth.Influence(mouth.Local(p));
    }

    void MouthFace(Vector3 a, Vector3 b, Vector3 c, CaveMouth mouth)
    {
        float ab=mouth.SplitLength(a,b), bc=mouth.SplitLength(b,c), ca=mouth.SplitLength(c,a);
        float longest=Mathf.Max(ab,bc,ca);
        if (longest==0)
        {
            Face(mouth.Front(a),mouth.Front(b),mouth.Front(c));
            return;
        }
        if (ab==longest) { var m=(a+b)*.5f; MouthFace(a,m,c,mouth); MouthFace(m,b,c,mouth); }
        else if (bc==longest) { var m=(b+c)*.5f; MouthFace(b,m,a,mouth); MouthFace(m,c,a,mouth); }
        else { var m=(c+a)*.5f; MouthFace(c,m,b,mouth); MouthFace(m,a,b,mouth); }
    }

    // All four sides share the corner path, including at the takeoff. There are no
    // overlapping skirts or hidden vertical faces running up through the driving surface.
    static Vector3 RevealPoint(CaveMouth mouth, Vector3 seam, float t)
    {
        var q=mouth.Local(seam);
        float lateral=q.x-(mouth.launch?.16f:0);
        float side=Mathf.Clamp(lateral/3.30f,-1,1);
        float roof=Smooth(2.65f,4.40f,q.y);
        float aboveSill=Smooth(.05f,.95f,q.y);
        float chip=1-Mathf.Abs(Mathf.Sin(1.30f+lateral*1.21f+q.y*.77f));
        float corner=roof*Smooth(1.33f,3.25f,Mathf.Abs(lateral+.24f));
        if(t<0)
        {
            // Bury the broken back edge in the real masonry. Its irregular line hides the
            // rectangular end of the FBX without needing to replace the tunnel or its lighting.
            float reach=aboveSill*(1.25f+1.48f*chip+.48f*Mathf.Sin(lateral*.78f+q.y));
            return seam-mouth.outward*reach+aboveSill*(Across*(side*.22f)+Vector3.up*(roof*.21f));
        }
        var throat=seam-mouth.outward*(aboveSill*(.28f+.33f*chip))
            -Across*(side*aboveSill*(.17f+.22f*chip+.53f*corner))
            -Vector3.up*(roof*(.13f+.24f*chip)+.75f*corner);
        var point=Vector3.Lerp(throat,mouth.Front(seam),t);
        float bow=4*t*(1-t);
        float midwall=Smooth(.10f,1.45f,q.y)*(1-Smooth(3.0f,4.4f,q.y));
        point+=Across*(side*bow*(.20f+.19f*Mathf.Sin(1.7f*q.y))*midwall);
        point.y+=bow*roof*(.14f+.13f*Mathf.Sin(q.x*1.36f));
        if(mouth.launch)
        {
            float deck=1-Smooth(.05f,1.3f,q.y);
            // Ease into the lift at the sand seam, then carry a consistent uphill tangent to the lip.
            point.y-=bow*deck*(.055f+.050f*(1-side*side));
        }
        return point;
    }

    static readonly float[] RevealRows = {-1, 0, .18f, .43f, .72f, 1};
    int rampCrownGroup = -1;

    void ReturnEdge(Vector3 a, Vector3 b, CaveMouth mouth, int group, Vector3 facing)
    {
        if(mouth.SplitLength(a,b)>0)
        {
            var m=(a+b)*.5f;
            ReturnEdge(a,m,mouth,group,facing);
            ReturnEdge(m,b,mouth,group,facing);
            return;
        }
        var lastA=RevealPoint(mouth,a,RevealRows[0]); var lastB=RevealPoint(mouth,b,RevealRows[0]);
        for(int i=1; i<RevealRows.Length; i++)
        {
            var nextA=RevealPoint(mouth,a,RevealRows[i]);
            var nextB=RevealPoint(mouth,b,RevealRows[i]);
            Quad(lastA,lastB,nextB,nextA,facing,group);
            lastA=nextA;lastB=nextB;
        }
    }

    void ReturnOpenings(Vector3[] source, int[] triangles)
    {
        // Internal edges occur twice, including across the FBX's UV splits.
        var border=new Dictionary<(Vector3Int,Vector3Int),(Vector3 a,Vector3 b)>();
        for(int f=0;f<triangles.Length;f+=3)
        for(int j=0;j<3;j++)
        {
            var a=source[triangles[f+j]]; var b=source[triangles[f+(j+1)%3]];
            var mouth=NearMouth(a);
            if(!mouth.OnSeam(a)||!mouth.OnSeam(b))continue;
            var ka=Key(a);var kb=Key(b);
            bool first=ka.x!=kb.x?ka.x<kb.x:ka.y!=kb.y?ka.y<kb.y:ka.z<kb.z;
            var key=first?(ka,kb):(kb,ka);
            if(!border.Remove(key))border.Add(key,(a,b));
        }
        rampCrownGroup=Facet(1);
        int flank=Facet(.95f), soffit=Facet(.90f);
        int launches=0,exits=0;
        foreach(var pair in border.Values)
        {
            var mouth=NearMouth(pair.a);
            var a=mouth.Local(pair.a);var b=mouth.Local(pair.b);
            bool horizontal=Mathf.Abs(a.x-b.x)>.075f;
            bool floor=horizontal && (a.y+b.y)*.5f<1;
            var facing=horizontal?(floor?Vector3.up:Vector3.down):-Mathf.Sign(a.x+b.x)*Across;
            int group=floor&&mouth.launch?rampCrownGroup:horizontal?soffit:flank;
            ReturnEdge(pair.a,pair.b,mouth,group,facing);
            if(mouth.launch) launches++;else exits++;
        }
        if(launches<8||exits<8)throw new InvalidOperationException("Missing an original lava cave opening.");
    }
}

