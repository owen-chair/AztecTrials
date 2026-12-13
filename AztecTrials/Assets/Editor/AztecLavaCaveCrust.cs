using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

// Split the host rock at the actual edges of each flow. The underside of a lip and its
// upper face receive separate baked light. Splitting just at the breaks leaves flat areas cheap.
internal sealed partial class AztecLavaCaveStone
{
    static readonly float[] FlowElevations = { -42.0f, -35.8f, -28.3f, -21.6f, -12.4f, -5.2f };
    static readonly float[] BreakHeights = { -1.75f, -.67f, .18f, 1.74f };
    static readonly float[] BreakDepths = { 0, -.51f, 1.49f, 0 };
    static readonly float[] Boundaries = FlowElevations.SelectMany(y => BreakHeights.Select(offset => y + offset)).ToArray();
    static readonly Vector3 SandInterior = Spring - Run * 56;
    static readonly Vector3 WestMouth = new Vector3(122, 0, 3245);
    static readonly Vector3 IslandApproach = new Vector3(218,0,3208.6f);

    // The continuous host wall across from the sandy launch, down to the lava.
    static bool OnSandyBank(Vector3 p) => Mathf.Abs(p.x - 313) < 5.5f &&
        Mathf.Abs(p.z - 3225) < 4.8f && p.y > -49 && p.y < -17;

    static float DistanceToLine(Vector3 p, Vector3 a, Vector3 b)
    {
        p.y = 0; a.y = 0; b.y = 0;
        var span = b - a;
        return (p - a - span * Mathf.Clamp01(Vector3.Dot(p - a, span) / span.sqrMagnitude)).magnitude;
    }

    static float ChamberMask(Vector3 p)
    {
        float sand = DistanceToLine(p, Spring, SandInterior);
        var west = new Vector2(p.x - WestMouth.x, p.z - WestMouth.z);
        return Smooth(15, 27, sand) * Smooth(13, 25, west.magnitude);
    }

    static float BedHeight(Vector3 p)
    {
        float x = p.x - 225, z = p.z - 3235;
        return p.y + .061f*x - .087f*z + 1.93f*Mathf.Sin(.074f*x + .051f*z)
            + 2.62f * Noise(p.x*.037f + p.y*.011f, p.z*.041f);
    }

    static float DriveLineDistance(Vector3 p)
    {
        return Mathf.Min(DistanceToLine(p, Spring, Spring+Run*52),
            DistanceToLine(p, new Vector3(274,0,3209.4f), IslandApproach),
            DistanceToLine(p, IslandApproach, Island), DistanceToLine(p, Island, Island+Exit*52));
    }

    HashSet<Vector3Int> FixedRock(bool island)
    {
        // Freeze whole source triangles under the wheels and across the sand portal.
        // An edge can cross the protected strip even when both original endpoints miss it.
        var fixedPoints = new HashSet<Vector3Int>();
        for (int j=0; j<indices.Count; j+=3)
        {
            if (faceGroups[indices[j]] != 0) continue;
            var a=points[indices[j]]; var b=points[indices[j+1]]; var c=points[indices[j+2]];
            var centre=(a+b+c)/3;
            float high=Mathf.Max(a.y,b.y,c.y);
            bool protect=island && high > -32.5f;
            if (!island)
            {
                float radius=Mathf.Max(Vector3.ProjectOnPlane(a-centre,Vector3.up).magnitude,
                    Vector3.ProjectOnPlane(b-centre,Vector3.up).magnitude,Vector3.ProjectOnPlane(c-centre,Vector3.up).magnitude);
                protect=DistanceToLine(centre,Spring,SandInterior) < 14.5f+radius ||
                    (high > -39.7f && Mathf.Min(a.y,b.y,c.y) < -17 && DriveLineDistance(centre) < 5.9f+radius);
            }
            if (protect) { fixedPoints.Add(Key(a)); fixedPoints.Add(Key(b)); fixedPoints.Add(Key(c)); }
        }
        return fixedPoints;
    }

    static float ReliefWeight(Vector3 p, Vector3 n, bool island)
    {
        float weight = ChamberMask(p) * Smooth(-48, -42, p.y) * (1-Smooth(-6, -.8f, p.y));
        weight *= (1 - Smooth(.20f, .67f, n.y)) * (.42f + .58f*Smooth(-1, -.54f, n.y));
        if (weight <= 0) return 0;
        if (island)
            return weight * .77f * (1 - Smooth(-35.5f, -31.2f, p.y));

        // Keep the whole truck envelope clear on the run-ins, both airborne lines and the
        // receiving shores. Rock below the wheel line and high on the vault is free to break.
        float vehicleHeight = Smooth(-42,-39,p.y) * (1-Smooth(-18,-15,p.y));
        return weight * (1 - vehicleHeight*(1-Smooth(7.8f,13,DriveLineDistance(p))));
    }

    struct RockPoint
    {
        public Vector3 position, pushNormal, lightNormal;
        public Vector2 uv;
        public float height, weight;

        public static RockPoint At(RockPoint a, RockPoint b, float height)
        {
            // Always interpolate in the same direction on the two sides of a shared edge.
            if (a.height > b.height) { var swap=a; a=b; b=swap; }
            float t=(height-a.height)/(b.height-a.height);
            return new RockPoint {
                position=Vector3.LerpUnclamped(a.position,b.position,t),
                pushNormal=Vector3.LerpUnclamped(a.pushNormal,b.pushNormal,t),
                lightNormal=Vector3.LerpUnclamped(a.lightNormal,b.lightNormal,t),
                uv=Vector2.LerpUnclamped(a.uv,b.uv,t),
                height=height, weight=Mathf.LerpUnclamped(a.weight,b.weight,t)
            };
        }

        public Vector3 Surface()
        {
            if (weight <= 0) return position;
            for (int i=0;i<FlowElevations.Length;i++)
            {
                float d=height-FlowElevations[i];
                if(d<=BreakHeights[0] || d>=BreakHeights[BreakHeights.Length-1]) continue;
                int end=1;
                while(BreakHeights[end]<d) end++;
                float t=Mathf.InverseLerp(BreakHeights[end-1],BreakHeights[end],d);
                float profile=Mathf.Lerp(BreakDepths[end-1],BreakDepths[end],t);
                // Lava lobes pinch out and recur along each flow. Unequal breaks prevent a
                // stack of identical rings tracing the circumference of the room.
                float lobe=Noise(position.x*.052f + 7.39f*i,position.z*.051f - i*1.83f)
                    + .44f*Mathf.Sin(position.x*.081f + position.z*.057f + i*2.7f);
                float depth=.08f+1.85f*Smooth(-.58f,.62f,lobe);
                return position + pushNormal.normalized * (weight*profile*depth);
            }
            return position;
        }
    }

    // Average the lighting normals at coincident texture and bedding seams. A shallow
    // change of slope gets a soft highlight, while the two sides of a deep fold stay distinct.
    static void SoftenLightingSeams(List<Vector3> positions, List<Vector3> normals)
    {
        var shared = new Dictionary<Vector3Int,List<int>>();
        for (int i=0; i<positions.Count; i++)
        {
            var key = Key(positions[i]);
            if (!shared.TryGetValue(key,out var copies)) shared.Add(key,copies=new List<int>());
            copies.Add(i);
        }
        var original = normals.ToArray();
        foreach (var copies in shared.Values)
        {
            if (copies.Count < 2) continue;
            foreach (int i in copies)
            {
                var n = original[i];
                Vector3 sum = Vector3.zero;
                foreach (int j in copies)
                    sum += original[j]*Smooth(-.10f,.65f,Vector3.Dot(n,original[j]));
                if (sum.sqrMagnitude > .001f) normals[i] = Vector3.Lerp(n,sum.normalized,.68f).normalized;
            }
        }
    }

    // Write the complete visible shell as one submesh. Texture seams and hard breaks have
    // their own vertices; shared physics positions stay coincident across both.
    Mesh CrustMesh(string name)
    {
        bool island=ring.Count==0;
        var fixedPoints=FixedRock(island);
        var input=new RockPoint[points.Count];
        for(int i=0;i<input.Length;i++)
        {
            var p=points[i]; var smooth=normals[Key(p)].normalized; var facet=normalSums[i].normalized;
            bool host=faceGroups[i]==0;
            input[i]=new RockPoint {
                position=p, pushNormal=smooth, lightNormal=(host?smooth*.86f+facet*.14f:smooth*.08f+facet*.92f).normalized,
                uv=uv[i], height=BedHeight(p), weight=host&&!fixedPoints.Contains(Key(p))?ReliefWeight(p,smooth,island):0
            };
        }
        // Where a bed tapers into flat rock, the relieved triangle gets cut at
        // every bed height. Remember its shared edges so the flat neighbour
        // can receive exactly the same texture and baked-light samples.
        var cutEdges = new HashSet<(Vector3Int, Vector3Int)>();
        for (int i = 0; !island && i < indices.Count; i += 3)
        {
            if (faceGroups[indices[i]] != 0 ||
                input[indices[i]].weight + input[indices[i+1]].weight + input[indices[i+2]].weight <= .001f) continue;
            for (int k = 0; k < 3; k++)
            {
                var a = input[indices[i+k]].position;
                var b = input[indices[i+(k+1)%3]].position;
                if (OnSandyBank((a + b) * .5f)) cutEdges.Add((Key(a), Key(b)));
            }
        }
        var positions=new List<Vector3>(points.Count);
        var tex=new List<Vector3>(points.Count);
        var hint=new List<Vector3>(points.Count);
        var areas=new List<Vector3>(points.Count);
        var shapeMix=new List<float>(points.Count);
        var pigments=new List<float>(points.Count);
        var tris=new List<int>(indices.Count);
        var map=new Dictionary<(Vector3Int,Vector2Int,int,int),int>();
        int Add(RockPoint p, Vector3 pos, Vector3 area, int group, int band, int slice)
        {
            var uv0=p.uv;
            if(slice==2)
            {
                var local=new CaveMouth(true).Local(p.position);
                uv0=new Vector2(Mathf.Clamp01((local.x+5.5f)/11),Mathf.Clamp01((local.z+.75f)/5.35f));
            }
            else if(slice==1)
            {
                // Let the smaller folds follow dipping, sheared strata across projections.
                float drift=Noise(p.position.x*.039f+p.position.y*.024f,p.position.z*.041f);
                uv0=new Vector2(uv0.x*.65f+.23f*Mathf.Sin(p.position.z*.086f+p.position.x*.043f)+.18f*drift,
                    uv0.y*.58f + .079f*(p.height-p.position.y) + .11f*Mathf.Sin(p.position.x*.18f)+.22f*drift);
            }
            int normalGroup=group!=0?-group:(p.weight>.03f?band+1:0);
            var key=(Key(pos),Vector2Int.RoundToInt(uv0*8192),normalGroup,slice);
            if(map.TryGetValue(key,out int index)) { areas[index]+=area; return index; }
            index=positions.Count;map.Add(key,index);positions.Add(pos);
            tex.Add(new Vector3(uv0.x,uv0.y,slice));hint.Add(p.lightNormal);
            areas.Add(area);shapeMix.Add(Mathf.Clamp01(p.weight*1.25f)*.94f);pigments.Add(faceTones[group]);
            return index;
        }
        void Triangle(RockPoint a, RockPoint b, RockPoint c, int group, int band)
        {
            var pa=a.Surface();var pb=b.Surface();var pc=c.Surface();
            var cross=Vector3.Cross(pb-pa,pc-pa);
            if(cross.sqrMagnitude<.000001f) return;
            var centre=(a.position+b.position+c.position)/3;
            var sourceNormal=(a.lightNormal+b.lightNormal+c.lightNormal).normalized;
            bool unbrokenPlate=sourceNormal.y<.65f && centre.y<1.2f;
            // The newly exposed thin fracture faces show coarse basalt between ropes of
            // frozen lava. The worn crowns use the coarse exposed basalt.
            bool fracture=band>0 && band%BreakHeights.Length==2 && a.weight+b.weight+c.weight>.30f;
            if (fracture && OnSandyBank(centre) && Mathf.Min(a.weight,b.weight,c.weight) < .02f)
                fracture = false; // The exposed fracture pinches out at the smooth bank.
            int slice=group==rampCrownGroup?2:unbrokenPlate&&!fracture?1:0;
            int ia=Add(a,pa,cross,group,band,slice);
            int ib=Add(b,pb,cross,group,band,slice);
            int ic=Add(c,pc,cross,group,band,slice);
            if(ia==ib||ib==ic||ic==ia) return;
            tris.Add(ia);tris.Add(ib);tris.Add(ic);
        }

        // Intersect successive horizontal (locally dipping) bands with each source triangle.
        // Both half-polygons reuse exactly the same new edge. No tessellation shader runs in play.
        var remaining=new List<RockPoint>(8);var below=new List<RockPoint>(8);var above=new List<RockPoint>(8);
        void Fan(List<RockPoint> poly,int group,int band)
        {
            for(int k=1;k+1<poly.Count;k++) Triangle(poly[0],poly[k],poly[k+1],group,band);
        }
        void BankEdge(RockPoint a, RockPoint b)
        {
            remaining.Add(a);
            if (!OnSandyBank((a.position+b.position)*.5f)) return;
            var ends = (Key(a.position),Key(b.position));
            if (!cutEdges.Contains(ends) && !cutEdges.Contains((ends.Item2,ends.Item1))) return;
            float low = Mathf.Min(a.height,b.height), high = Mathf.Max(a.height,b.height);
            for (int k=0; k<Boundaries.Length; k++)
            {
                float cut = Boundaries[a.height < b.height ? k : Boundaries.Length-1-k];
                if (cut > low+.0001f && cut < high-.0001f) remaining.Add(RockPoint.At(a,b,cut));
            }
        }
        for(int i=0;i<indices.Count;i+=3)
        {
            int j=indices[i],group=faceGroups[j];
            var a=input[j];var b=input[indices[i+1]];var c=input[indices[i+2]];
            if(a.weight+b.weight+c.weight<=.001f)
            {
                remaining.Clear();
                if (group==0 && cutEdges.Count>0)
                {
                    BankEdge(a,b); BankEdge(b,c); BankEdge(c,a);
                }
                if (remaining.Count<=3) Triangle(a,b,c,group,-1);
                else
                {
                    // A fan on the original plane adds samples only to edges the
                    // neighbour already split. The other edges stay conforming.
                    var middle = new RockPoint {
                        position=(a.position+b.position+c.position)/3, uv=(a.uv+b.uv+c.uv)/3,
                        height=(a.height+b.height+c.height)/3, lightNormal=(a.lightNormal+b.lightNormal+c.lightNormal).normalized
                    };
                    for (int k=0; k<remaining.Count; k++)
                        Triangle(middle,remaining[k],remaining[(k+1)%remaining.Count],group,-1);
                }
                continue;
            }
            float min=Mathf.Min(a.height,b.height,c.height),max=Mathf.Max(a.height,b.height,c.height);
            remaining.Clear();remaining.Add(a);remaining.Add(b);remaining.Add(c);
            int band=0;
            for(;band<Boundaries.Length;band++)
            {
                float cut=Boundaries[band];
                if(cut<=min+.0001f) continue;
                if(cut>=max-.0001f) break;
                below.Clear();above.Clear();
                var prev=remaining[remaining.Count-1];
                foreach(var v in remaining)
                {
                    if((prev.height<cut && v.height>cut)||(prev.height>cut && v.height<cut))
                    {
                        var edge=RockPoint.At(prev,v,cut);below.Add(edge);above.Add(edge);
                    }
                    if(v.height<=cut) below.Add(v);
                    if(v.height>=cut) above.Add(v);
                    prev=v;
                }
                Fan(below,group,band);
                var swap=remaining;remaining=above;above=swap;
                if(remaining.Count<3) break;
            }
            Fan(remaining,group,band);
        }

        var lightNormals=new List<Vector3>(positions.Count);
        for(int i=0;i<positions.Count;i++)
            lightNormals.Add(Vector3.Lerp(hint[i],areas[i].normalized,shapeMix[i]).normalized);
        SoftenLightingSeams(positions,lightNormals);
        if(!island) tris=RefineMoonPool(positions,tex,lightNormals,pigments,tris);
        var mesh=new Mesh { name=name,indexFormat=positions.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16 };
        try
        {
            mesh.SetVertices(positions.Select(owner.InverseTransformPoint).ToList());
            mesh.SetUVs(0,tex);mesh.SetTriangles(tris,0);mesh.RecalculateBounds();
            probe.sharedMesh=mesh;Physics.SyncTransforms();
            var colors=new List<Color32>(positions.Count);
            bool previousBackfaces = Physics.queriesHitBackfaces;
            try
            {
                // The relief has open backs embedded in the host. Both sides block a bake ray.
                Physics.queriesHitBackfaces = true;
                SampleLandingBounce();
                for(int i=0;i<positions.Count;i++)
                    colors.Add(Light(positions[i],lightNormals[i],pigments[i]));
            }
            finally { Physics.queriesHitBackfaces = previousBackfaces; }
            mesh.SetColors(colors);
            return mesh;
        }
        catch { probe.sharedMesh=null;UnityEngine.Object.DestroyImmediate(mesh);throw; }
    }
}

