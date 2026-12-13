using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

// World metres throughout the bake. The imported objects keep their transforms and collider owners.
internal sealed partial class AztecLavaCaveStone
{
    internal static readonly Vector3 Spring = new Vector3(334.63f, -25.245f, 3241.70f);
    internal static readonly Vector3 Run = new Vector3(-1, 0, 1).normalized;
    internal static readonly Vector3 Across = new Vector3(Run.z, 0, -Run.x);
    internal static readonly Vector3 Island = new Vector3(187, 0, 3216);
    internal static readonly Vector3 Exit = new Vector3(-.921f, 0, .390f).normalized;
    static readonly Vector3 Approach = new Vector3(-.969f,0,.247f).normalized;
    internal static readonly Vector3 Eye = new Vector3(240, 0, 3237);
    const float RadiusX = 30.5f, RadiusZ = 14.7f;
    const int Cuts = 24;
    readonly Vector2[] polygon = new Vector2[Cuts];
    readonly Dictionary<Vector3Int, Vector3> edge = new Dictionary<Vector3Int, Vector3>();
    readonly Transform owner;
    readonly List<Vector3> points = new List<Vector3>();
    readonly List<Vector3> normalSums = new List<Vector3>();
    readonly List<Vector2> uv = new List<Vector2>();
    readonly List<int> indices = new List<int>();
    // Preserve soft light around ridges while giving each projection its own texture coordinates.
    readonly Dictionary<(Vector3Int, int, int), int> vertices = new Dictionary<(Vector3Int, int, int), int>();
    readonly Dictionary<Vector3Int, Vector3> normals = new Dictionary<Vector3Int, Vector3>();
    readonly List<int> faceGroups = new List<int>();
    readonly List<float> faceTones = new List<float> { 1 };
    readonly List<Vector3> ring = new List<Vector3>();
    readonly Vector3[] lavaPoints;
    MeshCollider probe;
    static Vector3Int Key(Vector3 p) => Vector3Int.RoundToInt(p * 512);
    static float Smooth(float a, float b, float v) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, v));
    static float Noise(float x, float y) => Mathf.PerlinNoise(x, y) * 2 - 1;
    internal static Vector3 Radial(float a) => new Vector3(Mathf.Cos(a) * RadiusX, 0, Mathf.Sin(a) * RadiusZ);
    static Vector2 Relative(Vector3 p) => new Vector2((p.x - Eye.x) / RadiusX, (p.z - Eye.z) / RadiusZ);
    static float Azimuth(Vector3 p) { var q = Relative(p); return Mathf.Atan2(q.y, q.x); }
    static Vector3 Out(Vector3 p) => Vector3.ProjectOnPlane(p - Eye, Vector3.up).normalized;

    internal AztecLavaCaveStone(Transform owner, Vector3[] lavaPoints)
    {
        this.owner = owner;
        this.lavaPoints = lavaPoints;
        for (int i = 0; i < Cuts; i++)
        {
            var p = Eye + Radial(2 * Mathf.PI * i / Cuts);
            polygon[i] = new Vector2(p.x, p.z);
        }
    }

    // Sample only water that is exposed to the chamber. A buried lava plane must not turn
    // the interiors of the solid rock shelves red. Built once in the editor, never per frame.
    internal static Vector3[] LavaSamples(MeshCollider lava, MeshCollider cave, MeshCollider island, float level)
    {
        var pts = new List<Vector3>();
        var b = cave.bounds;
        for (float x = Mathf.Ceil(b.min.x / 4) * 4; x <= b.max.x; x += 4)
        for (float z = Mathf.Ceil(b.min.z / 4) * 4; z <= b.max.z; z += 4)
        {
            var down = new Ray(new Vector3(x, level + 2, z), Vector3.down);
            if (!lava.Raycast(down, out _, 5)) continue;
            var belowRoof = new Ray(new Vector3(x, -15, z), Vector3.down);
            if (cave.Raycast(belowRoof, out _, -15 - level) || island.Raycast(belowRoof, out _, -15 - level)) continue;
            pts.Add(new Vector3(x, level, z));
        }
        if (pts.Count < 20) throw new InvalidOperationException("No exposed pools found in the lava cave.");
        return pts.ToArray();
    }

    internal void Shape(Mesh original, bool island)
    {
        var p = original.vertices.Select(owner.TransformPoint).ToArray();
        var ix = original.triangles;
        var averaged = new Dictionary<Vector3Int, Vector3>();
        for (int i = 0; i < ix.Length; i += 3)
        {
            var n = Vector3.Cross(p[ix[i+1]] - p[ix[i]], p[ix[i+2]] - p[ix[i]]);
            for (int j = 0; j < 3; j++) { var k = Key(p[ix[i+j]]); averaged.TryGetValue(k, out var prior); averaged[k] = prior + n; }
        }
        for (int i = 0; i < p.Length; i++)
        {
            var v = p[i];
            if (island)
            {
                float s = Vector3.Dot(v - Island, Exit);
                float incoming = Vector3.Dot(v-Island,-Approach);
                float shoulder = Mathf.Clamp(s-3.8f,0,11);
                float crown = -28.79f + .035f * (v.y + 28) + .10f * Noise(v.x * .12f, v.z * .12f)
                    + .0135f * shoulder*shoulder - 1.15f * Smooth(6, 14, incoming);
                float top = Smooth(-39.3f, -34.4f, v.y);
                v -= Approach * (1.85f*top*Smooth(7,14,incoming));
                v += Exit*(1.25f*top*Smooth(8,13,s));
                var radial=Vector3.ProjectOnPlane(v-Island,Vector3.up).normalized;
                float beds=.44f*Mathf.Sin((v.y+v.x*.12f+v.z*.034f)*1.3f)+.32f*Noise(v.x*.26f,v.z*.26f);
                v += radial*(beds*Smooth(-44,-40,v.y)*(1-Smooth(-35,-31,v.y)));
                v.y = Mathf.Lerp(v.y, crown, top);
            }
            else
            {
                var n = averaged[Key(v)].normalized;
                float s = Vector3.Dot(v - Spring, Run), d = Vector3.Dot(v - Spring, Across);
                float lip = (1 - Smooth(2, 12, Mathf.Abs(s - 29.7f))) * (1 - Smooth(6, 17, Mathf.Abs(d))) * Smooth(-37, -31, v.y);
                v -= 3.1f * lip * Run;
                // Ease the downward break immediately before the middle jump so a truck
                // leaves wheels-first. No extra obstacle or change to the adjacent jumps.
                float approach=Vector3.Dot(v-Island,Approach);
                float across=Vector3.Dot(v-Island,new Vector3(Approach.z,0,-Approach.x));
                float toe=Smooth(-40,-30,approach)*(1-Smooth(-29,-24,approach))*(1-Smooth(4,11,Mathf.Abs(across)))
                    *Smooth(-30,-24,v.y)*(1-Smooth(-18,-15,v.y));
                v+=(Vector3.up*.85f+Approach*.55f)*toe;
                // The existing far bank rises almost vertically out of the lava here. Fold a
                // short strip of its surface toward the island, with a downslope for the tyres.
                float shore=Vector3.Dot(v-Island,Exit);
                float lane=Vector3.Dot(v-Island,new Vector3(Exit.z,0,-Exit.x));
                float catchment=Smooth(17,24,shore)*(1-Smooth(40,52,shore))*(1-Smooth(6.0f,13,Mathf.Abs(lane)))
                    *Smooth(-46,-40.5f,v.y)*(1-Smooth(-24,-18,v.y));
                float grade=-31.55f-.13f*Mathf.Clamp(shore-24,0,18)+.095f*Noise(v.x*.2f,v.z*.2f);
                v.y=Mathf.Lerp(v.y,grade,catchment);
                v-=Exit*(2.15f*catchment*(1-Smooth(32,45,shore)));
                // Buttresses and bedding planes break up the old inflated tube. Protect the portals
                // and keep wheel contact smooth on all the existing driving shelves.
                float ends = Smooth(152, 176, v.x) * (1 - Smooth(307, 326, v.x));
                float rock = (.92f * Noise(v.x * .10f + v.y * .025f, v.z * .095f)
                    + .35f * Mathf.Sin(v.y * 1.13f + v.x * .115f + v.z * .064f)) * ends;
                v += n * rock * (1 - Smooth(.23f, .72f, n.y));
                // Broad diagonal breaks in the host rock carry through the exposed beds.
                // Fade out before either portal, the running surfaces and the lava shore.
                float wall = Smooth(157,181,v.x)*(1-Smooth(287,307,v.x))
                    *(1-Smooth(.21f,.61f,n.y))*Smooth(-35,-21,v.y);
                float shear = v.y*.135f + v.x*.055f - v.z*.038f
                    + .64f*Noise(v.x*.038f,v.z*.036f);
                float step = Mathf.PingPong(shear, 1.9f);
                v += n * wall * (1.9f*Noise(v.x*.049f + v.y*.027f, v.z*.055f)
                    + .98f*step - .50f*Smooth(.83f,1.05f,step));
            }
            p[i] = v;
        }
        for (int i = 0; i < ix.Length; i += 3)
        {
            var a = p[ix[i]]; var b = p[ix[i+1]]; var c = p[ix[i+2]];
            if (!island && Mathf.Min(a.y, b.y, c.y) > -16 && Mathf.Max(a.x,b.x,c.x)>Eye.x-RadiusX
                && Mathf.Min(a.x,b.x,c.x)<Eye.x+RadiusX && Mathf.Max(a.z,b.z,c.z)>Eye.z-RadiusZ
                && Mathf.Min(a.z,b.z,c.z)<Eye.z+RadiusZ) Cut(a,b,c);
            else if (!island && (Mathf.Min(a.x,b.x,c.x)<155 || Mathf.Max(a.x,b.x,c.x)>300))
                MouthFace(Warp(a),Warp(b),Warp(c),NearMouth((a+b+c)/3));
            else Face(Warp(a), Warp(b), Warp(c));
        }
        if (!island) { Collar(); ReturnOpenings(p,ix); Roots(119, 4); Roots(16, 3); }
    }

    // Convex polygon subtraction, in projection. Split only faces crossing the aperture;
    // the discarded part supplies the exact sewing line for the exposed rock lip.
    static float Side(Vector2 p, Vector2 q, Vector3 v) => (q.x-p.x)*(v.z-p.y) - (q.y-p.y)*(v.x-p.x);
    void Cut(Vector3 a, Vector3 b, Vector3 c)
    {
        // Clipping introduces extra vertices on edges of otherwise untouched rock faces.
        // Interpolate the already-shaped source triangle so both sides of every edge still coincide.
        var wa=Warp(a);var wb=Warp(b);var wc=Warp(c);
        var ab=b-a;var ac=c-a;var cross=Vector3.Cross(ab,ac);float area=cross.sqrMagnitude;
        if(area<.0000001f)return;
        Vector3 Surface(Vector3 p)
        {
            var ap=p-a;
            float u=Vector3.Dot(Vector3.Cross(ap,ac),cross)/area;
            float v=Vector3.Dot(Vector3.Cross(ab,ap),cross)/area;
            return wa+u*(wb-wa)+v*(wc-wa);
        }
        for (int i=0; i<Cuts; i++)
        {
            var u=polygon[i]; var v=polygon[(i+1)%Cuts];
            if (Mathf.Max(Side(u,v,a),Side(u,v,b),Side(u,v,c)) < -.0002f) { Face(Warp(a),Warp(b),Warp(c)); return; }
        }
        var kept = new List<Vector3>{a,b,c};
        for (int i=0; i<Cuts && kept.Count>0; i++)
        {
            var u=polygon[i]; var v=polygon[(i+1)%Cuts];
            var inside=new List<Vector3>(); var outside=new List<Vector3>();
            var prev=kept[kept.Count-1]; float pd=Side(u,v,prev);
            foreach(var point in kept)
            {
                float d=Side(u,v,point);
                if ((d>=0)!=(pd>=0))
                {
                    var cut=Vector3.LerpUnclamped(prev,point,pd/(pd-d));
                    inside.Add(cut); outside.Add(cut);
                }
                (d>=0?inside:outside).Add(point); prev=point; pd=d;
            }
            for(int j=1;j+1<outside.Count;j++) Face(Surface(outside[0]),Surface(outside[j]),Surface(outside[j+1]));
            kept=inside;
        }
        for(int j=0;j<kept.Count;j++)
        {
            var x=kept[j];var y=kept[(j+1)%kept.Count];
            for(int k=0;k<Cuts;k++)
            {
                var u=polygon[k];var v=polygon[(k+1)%Cuts];
                if(Mathf.Abs(Side(u,v,x))>.004f || Mathf.Abs(Side(u,v,y))>.004f || (x-y).sqrMagnitude<.000001f)continue;
                edge[Key(x)]=Surface(x);edge[Key(y)]=Surface(y); break;
            }
        }
    }

    static Vector3 Warp(Vector3 p)
    {
        if(p.y < -14) return p;
        var q=Relative(p);float a=Mathf.Atan2(q.y,q.x);
        float zone=(1-Smooth(.05f,.58f,Mathf.Abs(q.magnitude-1))) * Smooth(-14,-6,p.y);
        float scallops=2.17f*Mathf.Sin(3*a+.45f)+1.28f*Mathf.Sin(5*a+1.1f)+.79f*Mathf.Sin(9*a-.2f);
        return p+Out(p)*(scallops*zone);
    }
    static float Fold(float a) => .57f*Mathf.Sin(3*a+.8f) + .32f*Mathf.Sin(7*a+1.2f) + .19f*Mathf.Sin(11*a);
    static Vector3 Layer(Vector3 basePoint, int level)
    {
        float a=Azimuth(basePoint), f=Fold(a); var up=Vector3.up;var o=Out(basePoint);
        float shelf=Mathf.Max(0,Mathf.Sin(3*a-.5f)+.68f*Mathf.Sin(7*a+1.2f)) * 1.46f;
        switch(level)
        {
            case 0:return basePoint;
            case 1:return basePoint+o*(-.50f+.53f*f-shelf*.56f)+up*(.48f+.16f*f);
            case 2:return basePoint+o*(1.14f+1.15f*f)+up*(1.12f+.25f*f);
            case 3:return basePoint+o*(.48f+.8f*f)+up*(2.4f+.6f*f);
            case 4:return basePoint+o*(-.23f+.89f*f-shelf)+up*(3.12f+.91f*f);
            default:return basePoint+o*(13f+2.3f*f)+up*(3.88f+.86f*f);
        }
    }
    void Collar()
    {
        var ordered=edge.OrderBy(pair=>Azimuth((Vector3)pair.Key/512)).Select(pair=>pair.Value).ToArray();
        foreach(var p in ordered)
        {
            if(ring.Count==0 || (p-ring[ring.Count-1]).sqrMagnitude>.00001f)ring.Add(p);
        }
        if(ring.Count<24)throw new InvalidOperationException("Incomplete skylight cut ("+ring.Count+" rim vertices).");
        for(int i=0;i<ring.Count;i++)
        {
            var a=ring[i];var b=ring[(i+1)%ring.Count];
            for(int j=0;j<5;j++)
            {
                var x=Layer(a,j);var y=Layer(b,j);var u=Layer(a,j+1);var v=Layer(b,j+1);
                var normal=j==4?Vector3.up:-Out((a+b)*.5f);
                Quad(x,y,v,u,normal);
            }
        }
    }

    float RimSegment(float rad,out Vector3 x,out Vector3 y)
    {
        if(rad>Mathf.PI)rad-=2*Mathf.PI;
        int next=ring.FindIndex(p=>Azimuth(p)>=rad);if(next<0)next=0;
        x=ring[(next+ring.Count-1)%ring.Count];y=ring[next];
        float ax=Azimuth(x), ay=Azimuth(y);if(ay<=ax)ay+=2*Mathf.PI;if(rad<ax)rad+=2*Mathf.PI;
        return Mathf.InverseLerp(ax,ay,rad);
    }
    internal Vector3 Soil(float angle, float offset)
    {
        // Interpolate the actual collar triangle strip (including clipping-generated vertices).
        float t=RimSegment(angle*Mathf.Deg2Rad,out var x,out var y);
        var a=Vector3.Lerp(Layer(x,4),Layer(y,4),t);
        var b=Vector3.Lerp(Layer(x,5),Layer(y,5),t);
        return Vector3.Lerp(a,b,Mathf.Clamp01(offset/Mathf.Max(.1f,Vector3.ProjectOnPlane(b-a,Vector3.up).magnitude)));
    }

    void Roots(float angle, int strands)
    {
        // Roots follow the soil shelf, curl over its nose and stop in the cool upper shaft.
        for (int j = 0; j < strands; j++)
        {
            float a = angle + (j-1)*1.35f;
            var lip = Soil(a, 0);
            var inward = -Out(lip);
            var sideways = Vector3.Cross(Vector3.up,inward);
            float sway = Mathf.Sin(a+j)*.28f;
            var path = new[] { Soil(angle,3.7f), Soil(a,1.2f)+Vector3.up*.09f, lip+Vector3.up*.10f,
                lip+inward*.65f-Vector3.up*.25f, lip+inward*1.03f-Vector3.up*1.23f+sideways*sway,
                lip+inward*1.08f-Vector3.up*(2.2f+.63f*j)+sideways*(.29f+sway) };
            var previous = new Vector3[5];
            for (int k=0;k<path.Length;k++)
            {
                var direction=(path[Mathf.Min(path.Length-1,k+1)]-path[Mathf.Max(0,k-1)]).normalized;
                var u=Vector3.Cross(direction,sideways).normalized;var v=Vector3.Cross(direction,u);
                float radius=Mathf.Lerp(.16f,.024f,k/(path.Length-1f));
                var next=new Vector3[5];
                for(int i=0;i<5;i++)
                {
                    float turn=i*2*Mathf.PI/5;
                    next[i]=path[k]+radius*(u*Mathf.Cos(turn)+v*Mathf.Sin(turn));
                }
                if(k>0) for(int i=0;i<5;i++) {int l=(i+1)%5; Quad(previous[i],previous[l],next[l],next[i],next[i]-path[k]);}
                previous=next;
            }
        }
    }

    void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Vector3 preferred,int group=0)
    {
        if(Vector3.Dot(Vector3.Cross(b-a,c-a),preferred)<0){Face(a,c,b,group);Face(a,d,c,group);}
        else{Face(a,b,c,group);Face(a,c,d,group);}
    }
    void Face(Vector3 a,Vector3 b,Vector3 c,int group=0)
    {
        var n=Vector3.Cross(b-a,c-a);
        if(n.sqrMagnitude<.0000001f)return;
        var abs=new Vector3(Mathf.Abs(n.x),Mathf.Abs(n.y),Mathf.Abs(n.z));
        int projection=abs.y>=abs.x && abs.y>=abs.z?1:abs.x>abs.z?0:2;
        var centre=(a+b+c)/3;
        var mouth=NearMouth(centre);
        if(projection!=1 && mouth.Influence(mouth.Local(centre))>.12f)
            projection=Mathf.Abs(Vector3.Dot(n,mouth.outward))>Mathf.Abs(Vector3.Dot(n,Across))?3:4;
        // The smooth lower panel opposite the sandy takeoff straddles the X/Z
        // projection threshold. Carry the neighbouring wall's X/Y grain across it.
        if (group == 0 && projection == 0 && n.x < 0 && n.z > 0 && centre.y < -32 && OnSandyBank(centre))
            projection = 2;
        int ia=Vertex(a,n,projection,group),ib=Vertex(b,n,projection,group),ic=Vertex(c,n,projection,group);
        if(ia==ib||ib==ic||ic==ia)return;
        indices.Add(ia);indices.Add(ib);indices.Add(ic);
    }
    int Vertex(Vector3 p,Vector3 normal,int axis,int group)
    {
        var k=Key(p);var key=(k,axis,group);
        normals.TryGetValue(k,out var sum);normals[k]=sum+normal;
        if(!vertices.TryGetValue(key,out int i))
        {
            i=points.Count;vertices.Add(key,i);points.Add(p);normalSums.Add(normal);faceGroups.Add(group);
            var uvp=axis==1?new Vector2(p.x,p.z):new Vector2(axis==0?p.z:p.x,p.y);
            if(axis>=3)
            {
                var local=NearMouth(p).Local(p);
                uvp=new Vector2(axis==3?local.x:local.z,p.y);
            }
            var density=axis==1?new Vector2(.141f,.141f):new Vector2(.126f,.184f);
            uv.Add(Vector2.Scale(uvp, group==0 ? density : new Vector2(.113f,.107f)));
        }
        else normalSums[i]+=normal;
        return i;
    }
    static float Aperture(Vector3 projected)
    {
        var q=Relative(projected);
        return 1-Smooth(.78f,1.14f,q.magnitude);
    }
    // Fixed, paired samples keep soft shadows stable across texture seams and between bakes.
    static Vector2[] Disc(int pairs)
    {
        var samples = new Vector2[2 * pairs + 1];
        for (int i = 0; i < pairs; i++)
        {
            float angle = i * 2.39996323f;
            float radius = Mathf.Sqrt((i + .65f) / (pairs + .35f));
            var point = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
            samples[2*i + 1] = point;
            samples[2*i + 2] = -point;
        }
        return samples;
    }

    static readonly Vector2[] AreaSamples = Disc(14);
    static readonly Vector2[] HemiSamples = Disc(24);
    static readonly Vector2[] MoonSamples = Disc(4);
    readonly Dictionary<Vector2Int,Vector3> poolGrid = new Dictionary<Vector2Int,Vector3>();
    MeshCollider otherRock;

    bool Blocked(Vector3 origin, Vector3 direction, float distance)
    {
        var ray = new Ray(origin, direction);
        return probe.Raycast(ray, out _, distance) || (otherRock && otherRock.Raycast(ray, out _, distance));
    }

    // Near hits close small joints; more distant hits describe the shelter of overlapping beds.
    float AmbientVisibility(Vector3 origin, Vector3 n)
    {
        var tangent = Vector3.Cross(n, Mathf.Abs(n.y) > .85f ? Vector3.forward : Vector3.up).normalized;
        var bitangent = Vector3.Cross(n, tangent);
        float occlusion = 0;
        foreach (var s in HemiSamples)
        {
            var ray = new Ray(origin, tangent*s.x + bitangent*s.y + n*Mathf.Sqrt(1-s.sqrMagnitude));
            float distance = 10;
            if (probe.Raycast(ray, out var hit, distance)) distance = hit.distance;
            if (otherRock && otherRock.Raycast(ray, out hit, distance)) distance = hit.distance;
            occlusion += .43f*(1-Smooth(.03f,1.45f,distance)) + .57f*(1-Smooth(.20f,10,distance));
        }
        return Mathf.Pow(Mathf.Clamp01(1-occlusion/HemiSamples.Length), 2.4f);
    }

    Vector3 PoolAt(Vector2 target)
    {
        var key = Vector2Int.RoundToInt(target * .5f);
        if (poolGrid.TryGetValue(key, out var water)) return water;
        float best = float.MaxValue;
        foreach (var sample in lavaPoints)
        {
            float dx = sample.x-key.x*2, dz = sample.z-key.y*2, d = dx*dx+dz*dz;
            if (d < best) { best = d; water = sample; }
        }
        poolGrid.Add(key, water);
        return water;
    }

    float PoolLight(Vector3 origin, Vector3 n, float height)
    {
        float radius = Mathf.Clamp(5 + .45f*height, 5, 19);
        float sum = 0;
        var centre = new Vector2(origin.x,origin.z);
        foreach (var s in AreaSamples)
        {
            var target = centre + s*radius;
            var water = PoolAt(target);
            // Sample continuously inside each exposed 4 m lava cell. Only the shoreline
            // clamps to an edge, so moving across the grid does not shift a whole shadow.
            var offset = target-new Vector2(water.x,water.z);
            water.x += Mathf.Clamp(offset.x,-2,2);
            water.z += Mathf.Clamp(offset.y,-2,2);
            float missing = (target-new Vector2(water.x,water.z)).sqrMagnitude;
            var delta = water-origin;
            float distance = Mathf.Max(.04f,delta.magnitude);
            var direction = delta/distance;
            float facing = Mathf.Max(0,Vector3.Dot(n,direction));
            if (facing <= 0 || (distance > .12f && Blocked(origin,direction,distance-.10f))) continue;
            sum += facing*Mathf.Exp(-.066f*Mathf.Max(0,distance-3))/(1+.026f*missing);
        }
        return sum/AreaSamples.Length;
    }

    float AreaSample(Vector3 origin, Vector3 n, Vector3 target, float area, bool sky)
    {
        var delta = target-origin;
        float distance = Mathf.Max(.08f,delta.magnitude);
        var direction = delta/distance;
        float facing = Mathf.Max(0,Vector3.Dot(n,direction));
        if (sky) facing *= Mathf.Max(0,direction.y);
        if (facing <= 0 || Blocked(origin,direction,Mathf.Max(.01f,distance-.07f))) return 0;
        return facing*area/(area+delta.sqrMagnitude);
    }

    // The first bank faces away from the skylight. Only rock on the landing that
    // actually receives sky light can bounce it onto the sides of the buttresses.
    readonly Vector3[] bouncePoints = new Vector3[AreaSamples.Length];
    readonly Vector3[] bounceNormals = new Vector3[AreaSamples.Length];
    readonly float[] bounceRadiance = new float[AreaSamples.Length];

    void SampleLandingBounce()
    {
        for (int i=0; i<AreaSamples.Length; i++)
        {
            var s = AreaSamples[i];
            var above = Eye+new Vector3(48+8*s.x,-13,14+2*s.x+6*s.y);
            if (!probe.Raycast(new Ray(above,Vector3.down),out var hit,22) || hit.normal.y < .32f) continue;
            var point = hit.point+hit.normal*.09f;
            bouncePoints[i] = point;
            bounceNormals[i] = hit.normal;
            float sky = 0;
            foreach (var a in AreaSamples)
            {
                var window = Eye+new Vector3(a.x*RadiusX,3.7f,a.y*RadiusZ);
                sky += AreaSample(point,hit.normal,window,RadiusX*RadiusZ,true);
            }
            bounceRadiance[i] = 2.45f*sky/AreaSamples.Length;
        }
    }

    float LandingBounce(Vector3 origin, Vector3 n)
    {
        float sum=0;
        for (int i=0; i<bouncePoints.Length; i++)
        {
            if (bounceRadiance[i] <= 0) continue;
            float facing = Mathf.Max(0,Vector3.Dot(bounceNormals[i],(origin-bouncePoints[i]).normalized));
            sum += bounceRadiance[i]*facing*AreaSample(origin,n,bouncePoints[i],235,false);
        }
        return sum/AreaSamples.Length;
    }

    // Measure the open angle towards the chamber. A projecting shoulder sees more
    // of that arc than the groove immediately behind it, even on the same broad wall.
    float ChamberHorizon(Vector3 origin, Vector3 n)
    {
        var along = Vector3.ProjectOnPlane(Eye-origin,Vector3.up).normalized;
        var across = Vector3.Cross(Vector3.up,along);
        float sum = 0;
        foreach (var s in AreaSamples)
        {
            var direction = (along+.68f*s.x*across+(.31f+.48f*s.y)*Vector3.up).normalized;
            float facing = Mathf.Max(0,Vector3.Dot(n,direction));
            if (facing <= 0) continue;
            var ray = new Ray(origin,direction);
            float reach = 15;
            if (probe.Raycast(ray,out var hit,reach)) reach = hit.distance;
            sum += facing*Smooth(.20f,15,reach);
        }
        return sum/AreaSamples.Length;
    }

    static readonly Vector3 BankTangent = new Vector3(.8f,0,.6f);
    static readonly Vector3 BankOut = new Vector3(.6f,0,-.8f);
    static readonly Vector3 BankCentre = new Vector3(298,0,3270);

    // Read the actual horizontal section of the wall. On these broad basalt faces the
    // hemispherical AO is nearly identical at the nose and the sheltered return. The
    // horizon in the direction of the chamber captures the shadow across each buttress.
    float BankDepth(Vector3 station, float offset, float fallback)
    {
        var from = station+offset*BankTangent+17*BankOut;
        return probe.Raycast(new Ray(from,-BankOut),out var hit,40) ? 17-hit.distance : fallback;
    }

    float BankExposure(Vector3 p, Vector3 n)
    {
        float s = Vector3.Dot(p-BankCentre,BankTangent);
        float span = Smooth(-26,-21,s)*(1-Smooth(18,24,s))*Smooth(-32,-28,p.y)*(1-Smooth(-15,-10,p.y));
        if (span <= 0) return 1;
        float depth = Vector3.Dot(p-BankCentre,BankOut);
        if (depth < -11 || depth > 12) return 1;
        var station = BankCentre+s*BankTangent+p.y*Vector3.up;
        float front = BankDepth(station,0,depth);
        float receiver = (1-Smooth(.7f,2.8f,Mathf.Abs(depth-front)))*(1-Smooth(.61f,.91f,n.y));
        if (receiver <= 0) return 1;
        float before = BankDepth(station,-2,front), after = BankDepth(station,2,front);
        float shoulder = BankDepth(station,-5,front), next = BankDepth(station,5,front);
        float distant = BankDepth(station,-10,front);
        float slope = .72f*(after-before)/4+.28f*(next-shoulder)/10;
        float skyline = Mathf.Max((before-front)/2,(shoulder-front)/5,(distant-front)/10);
        float openArc = 1-Smooth(.23f,.91f,skyline);
        float raised = Smooth(-.8f,1.6f,front-(shoulder+next)*.5f);
        float facing = Smooth(-.08f,.53f,slope);
        // A convex return can still reflect the landing at grazing incidence.
        // Keep that soft edge on the exposed nose and let it die into the groove.
        float exposure = .09f+openArc*1.95f*facing+raised*(1.75f-.85f*facing);
        return Mathf.Lerp(1,exposure,span*receiver);
    }

    float VaultTransmission(Vector3 origin, Vector3 n)
    {
        float height = Smooth(-23,-7,origin.y);
        float underside = 1-Smooth(-.70f,-.06f,n.y);
        if (height <= 0 && underside <= 0) return 1;
        float overhead = 0, open = 0;
        foreach (var s in MoonSamples)
        {
            var up = new Vector3(.32f*s.x,1,.32f*s.y).normalized;
            var ray = new Ray(origin,up);
            if (probe.Raycast(ray,out var hit,48))
                overhead += 1-Smooth(.38f,5.0f,hit.distance);
            else open++;
        }
        overhead /= MoonSamples.Length;
        float openTop = open/MoonSamples.Length*Smooth(.18f,.85f,n.y);
        float roof = Mathf.Max(height*Mathf.Lerp(.30f,1,Mathf.Max(underside,overhead)),
            underside*Smooth(-29,-13,origin.y));
        float access = 1-roof*(1-openTop);
        return .016f+.984f*access*access;
    }

    float CentralLight(Vector3 origin, Vector3 n)
    {
        float sum = 0;
        float vault = Smooth(-20,-4,origin.y)*(1-Smooth(-.28f,.60f,n.y));
        float scatterStrength = .91f*Mathf.Lerp(1,.10f,vault);
        foreach (var s in AreaSamples)
        {
            var rim = Eye+new Vector3(s.x*RadiusX,3.7f,s.y*RadiusZ);
            var scatter = Eye+new Vector3(3+s.x*21,-14+3*s.y,-5+s.y*10);
            sum += 2.45f*AreaSample(origin,n,rim,RadiusX*RadiusZ,true)
                + scatterStrength*AreaSample(origin,n,scatter,1180,false);
        }
        return sum/AreaSamples.Length;
    }

    float DirectMoon(Vector3 origin, Vector3 n)
    {
        var moon = AztecLavaCave.MoonDir;
        float height = Mathf.Max(0,3.7f-origin.y);
        var across = Vector3.Cross(Vector3.up,moon).normalized;
        var up = Vector3.Cross(moon,across);
        float sum = 0;
        foreach (var s in MoonSamples)
        {
            var dir = (moon+.032f*(across*s.x+up*s.y)).normalized;
            float aperture = Aperture(origin+dir*(height/dir.y));
            if (aperture <= 0 || Blocked(origin,dir,90)) continue;
            sum += aperture*Mathf.Max(0,Vector3.Dot(n,dir));
        }
        return sum/MoonSamples.Length;
    }

    Color32 Light(Vector3 p, Vector3 n, float tone)
    {
        var origin = p + n*.075f;
        float ao = AmbientVisibility(origin,n);
        float inward = Mathf.Min(p.x-WestMouth.x,Spring.x-p.x);
        float centre = Smooth(5,49,inward);
        float high = Smooth(-28,-10,p.y);
        float soffit = (1-Smooth(-.74f,-.12f,n.y))*Smooth(-36,-25,p.y);
        float endRoof = (1-centre)*Mathf.Max(high,soffit);
        float height = Mathf.Max(0,p.y-lavaPoints[0].y);

        float key = centre > 0 ? CentralLight(origin,n)*centre : 0;
        float shelf = Smooth(259,281,p.x)*(1-Smooth(304,325,p.x))
            * (1-Smooth(-17,-5,p.y))*(1-.93f*MouthInfluence(p));
        if (shelf > 0)
        {
            float horizon = ChamberHorizon(origin,n);
            float reflectedSky = LandingBounce(origin,n);
            key += shelf*40*reflectedSky*(.68f+1.9f*horizon)*BankExposure(p,n);
        }
        float moon = DirectMoon(origin,n);
        // The upper, outside face of the lip sees the entire sky above the cave.
        float rimSky = Smooth(-.6f,2.1f,p.y)*Smooth(.08f,.72f,n.y)*(1-Smooth(1.12f,1.48f,Relative(p).magnitude));
        float vault = VaultTransmission(origin,n);
        float shelter = Mathf.Lerp(1,.025f,endRoof)*vault;
        float ambient = (.0008f+.016f*centre)*shelter*ao;
        float skylight = (key+rimSky)*shelter*Mathf.Lerp(.10f,1,ao);
        var value = new Vector3(.56f,.85f,1)*ambient + new Vector3(.40f,.72f,1.17f)*skylight;
        float landing = AztecLavaCave.MoonPool(p)*Mathf.Max(0,n.y);
        value += (new Vector3(.43f,.68f,1.02f) + new Vector3(1.02f,1.60f,2.32f)*landing)
            * (moon*Mathf.Lerp(.42f,1,ao)*Mathf.Lerp(vault,1,Smooth(.42f,.90f,n.y)));
        value *= AztecLavaCave.MoonlightIntensity;

        // A trace of diffuse bounce reveals the overhead strata. Recesses receive less
        // bounce, and the exposed lip already receives light directly from the opening.
        float ceilingBounce = (1-vault)*soffit*ao*Mathf.Lerp(.012f,.020f,centre);
        value += new Vector3(.83f,.90f,1f)*ceilingBounce;

        float heat = PoolLight(origin,n,height);
        float reach = Mathf.Exp(-.123f*Mathf.Max(0,height-10.5f));
        float endAttenuation = Mathf.Lerp(1,Mathf.Lerp(.32f,1,centre),Smooth(4,17,height));
        float strength = heat*reach*endAttenuation*shelter*Mathf.Lerp(.25f,1,ao);
        var water = PoolAt(new Vector2(p.x,p.z));
        float distance = Vector3.Distance(water,p);
        var toGlow = (water+Vector3.up*6-p).normalized;
        // Light reflected off the channel has already fallen off with distance. It can
        // still graze the low exit walls after the direct view of the lava disappears.
        float bounce = Mathf.Exp(-.057f*distance)*reach*shelter*ao
            * (.40f+.90f*Mathf.Max(0,Vector3.Dot(n,toGlow)));
        value += new Vector3(14.6f,.66f+3.94f*Mathf.Sqrt(heat),.082f*heat)*strength
            + new Vector3(.84f,.24f,.066f)*bounce;

        // Sand in the threshold is already in the albedo. The cave side is lit by the
        // same sources as the other basalt, including directly beside the tunnel jambs.
        float strata = .95f+.05f*Mathf.Sin(p.y*1.06f+p.x*.079f+1.8f*Noise(p.x*.061f,p.z*.052f));
        float weather = .62f*Noise(p.x*.133f+p.y*.015f,p.z*.15f)+.38f*Noise(p.x*.049f,p.z*.071f);
        value = Vector3.Scale(value,Vector3.one+new Vector3(.22f,.15f,.07f)*weather)
            * (strata*Mathf.Lerp(1,tone,.70f));
        float peak = Mathf.Max(value.x,value.y,value.z);
        int exposure = Mathf.Clamp(Mathf.CeilToInt((peak-2)*255/6),0,255);
        float range = 2+6f*exposure/255;
        return new Color(Mathf.Sqrt(Mathf.Clamp01(value.x/range)),Mathf.Sqrt(Mathf.Clamp01(value.y/range)),
            Mathf.Sqrt(Mathf.Clamp01(value.z/range)),1-exposure/255f);
    }
    Mesh Geometry(string name)
    {
        var m=new Mesh{name=name,indexFormat=points.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};
        m.SetVertices(points.Select(owner.InverseTransformPoint).ToList());m.SetUVs(0,uv);m.SetTriangles(indices,0);m.RecalculateBounds();
        return m;
    }

    // Thin lava flows cool in beds. Break up long plain walls with irregular, dipping shelves
    // whose backs are fitted to the actual rock. All exposed faces remain well above the course.
    void Bedding(float x, float z, int side, float y, float width, float scale, float phase)
    {
        const int columns=11, layers=6;
        var surface=new Vector3[columns,layers];var valid=new bool[columns,layers];
        float[] elevation={1.0f,.61f,.35f,-.03f,-.63f,-1.10f};
        float[] nose={-1.0f,.53f,.90f,.86f,.35f,-1.0f};
        var facing=Vector3.back*side;
        for(int i=0;i<columns;i++)
        {
            float s=i/(columns-1f), xx=x+(s-.5f)*width;
            float weight=Mathf.Pow(Mathf.Max(0,Mathf.Sin(Mathf.PI*s)),.62f);
            float fold=.38f*Mathf.Sin(phase+s*6.1f)+.24f*Mathf.Sin(phase*.6f+s*17);
            float bed=y+2.5f*(s-.5f)*Mathf.Cos(phase)+fold*1.1f;
            for(int j=0;j<layers;j++)
            {
                float station=xx+weight*.44f*Mathf.Sin(phase+i*1.3f+j*.72f);
                float h=bed+elevation[j]*(.3f+weight*scale)*(1+.32f*fold);
                var origin=new Vector3(station,h,z);
                if(!probe.Raycast(new Ray(origin,-facing),out var hit,77) || hit.distance<4)continue;
                float relief=weight*(2.9f+scale*.46f+1.1f*fold);
                surface[i,j]=hit.point+facing*(nose[j]*relief-.55f);
                valid[i,j]=true;
            }
        }
        for(int i=0;i+1<columns;i++)for(int j=0;j+1<layers;j++)
            if(valid[i,j]&&valid[i+1,j]&&valid[i+1,j+1]&&valid[i,j+1])
                Quad(surface[i,j],surface[i+1,j],surface[i+1,j+1],surface[i,j+1],
                    j<2?facing+Vector3.up:j>3?facing-Vector3.up:facing);
    }

    internal Mesh Mesh(string name, MeshCollider shadowCaster)
    {
        otherRock = shadowCaster;
        var g=new GameObject("Cave vertex bake"){hideFlags=HideFlags.HideAndDontSave};
        g.transform.SetParent(owner,false);
        Mesh m=null;
        try
        {
            probe=g.AddComponent<MeshCollider>();m=Geometry(name);probe.sharedMesh=m;Physics.SyncTransforms();
            if(ring.Count>0)
            {
                FracturedWalls();
                FracturedRim();
                Bedding(309,3258,1,-7.5f,35,2.6f,1.0f);
                Bedding(325,3267,1,-12.4f,27,2.0f,4.4f);
            }
            probe.sharedMesh=null;UnityEngine.Object.DestroyImmediate(m);m=null;
            return CrustMesh(name);
        }
        catch{if(m)UnityEngine.Object.DestroyImmediate(m);throw;}
        finally{UnityEngine.Object.DestroyImmediate(g);probe=null;otherRock=null;}
    }
}

