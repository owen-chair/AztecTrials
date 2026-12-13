using UnityEngine;

internal sealed partial class AztecLavaCaveStone
{
    // These outcrops grow from the chamber mesh. Sample across the gallery for every
    // corner so each side and cap actually returns into the wall, including on bends.
    static readonly float[] AlongBlock = { -.55f, -.47f, -.22f, .22f, .48f, .56f, .43f, -.43f };
    static readonly float[] BlockDepth = { -.29f, .48f, .94f, 1.0f, .57f, -.28f, -.67f, -.67f };

    int Facet(float pigment)
    {
        faceTones.Add(pigment);
        return faceTones.Count - 1;
    }

    bool WallPoint(float station, float y, int side, out Vector3 surface)
    {
        float centre = Mathf.Lerp(3211, 3250, Mathf.InverseLerp(155, 303, station));
        var origin = new Vector3(station, y, centre);
        if (probe.Raycast(new Ray(origin, side * Vector3.forward), out var hit, 85) && hit.distance > 4)
        {
            surface = hit.point;
            return true;
        }
        surface = default;
        return false;
    }

    void FracturedWalls()
    {
        // The north faces rise out of the channel. The south shelf carries the driving line:
        // its upper outcrops die back into the host rock well above a truck.
        Flow(178, 211,  1, -45.4f, -17.5f, 6.6f, 4.1f, 41);
        Flow(202, 266,  1, -45.1f, -12.5f, 8.3f, 4.6f, 17);
        Flow(259, 300,  1, -44.8f, -19.2f, 4.9f, 3.6f, 67);
        Flow(162, 209, -1, -45.2f, -14.2f, 5.7f, 5.3f, 89);
        BrokenBed(202, 246, -1, -11.5f, 9.5f, 4.4f, 29);
        BrokenBed(249, 298, -1, -10.2f, 7.8f, 3.6f, 53);
        // A second exposed flow forms the escarpment beneath that same driving shelf.
        BrokenBed(211, 259, -1, -36.5f, 8.5f, 4.5f, 127);
        BrokenBed(257, 296, -1, -34.9f, 7.6f, 3.7f, 139);
        // Older broken beds above the columns are shorter, wider and less deeply jointed.
        Flow(174, 214,  1, -19.0f, -7.0f, 3.6f, 7.8f, 103);
        Flow(224, 277,  1, -14.3f, -4.8f, 4.4f, 8.8f, 71);
    }

    // Tabular fractures run across the other wall at a shallow dip. The front is split
    // at oblique joints, with a recessed underside and an irregular break along the top.
    void BrokenBed(float start, float end, int side, float elevation, float thickness, float depth, int seed)
    {
        var random=new System.Random(seed);
        float Range(float a,float b)=>Mathf.Lerp(a,b,(float)random.NextDouble());
        var inward=Vector3.back*side;
        float dip=Range(-.135f,.13f), phase=Range(0,6);
        float[] weights={0,.28f,.68f,1};
        float[] levels={.57f,.38f,.06f,-.27f,-.48f,-.63f};
        float[] ledge={-.40f,.56f,.90f,1.05f,.58f,-.48f};
        for(float left=start;left<end;)
        {
            float w=Mathf.Min(Range(7.1f,15.8f),end-left);
            if(w<1.0f)break;
            float centre=left+w*.5f;
            float skew=Range(-2.6f,2.7f);
            float breakHeight=Range(-1,1);
            float taper=.60f+.40f*Mathf.Sin((centre-start)*Mathf.PI/(end-start));
            var p=new Vector3[weights.Length,levels.Length];
            bool valid=true;
            for(int i=0;i<weights.Length&&valid;i++)
            for(int j=0;j<levels.Length;j++)
            {
                float u=weights[i];
                float x=left+u*w+skew*levels[j]+.31f*Mathf.Sin(i*2.1f+j*.91f+phase);
                float trend=elevation+(x-(start+end)*.5f)*dip+1.4f*Mathf.Sin(x*.15f+phase);
                float y=trend+breakHeight+.57f*Mathf.Sin(phase+x*.44f+levels[j])+levels[j]*thickness*taper;
                if(!WallPoint(x,y,side,out var foot)){valid=false;break;}
                float shape=.63f+.34f*Mathf.Sin(u*Mathf.PI)+.21f*Mathf.Sin(x*.23f+phase);
                float strength=Smooth(start-1,start+5,x)*(1-Smooth(end-5,end+1,x));
                p[i,j]=foot+inward*(ledge[j]*depth*shape*strength-.34f);
            }
            left+=w;
            if(!valid)continue;
            float grain=Range(.87f,1.13f);
            for(int j=0;j+1<levels.Length;j++)
            {
                var normal=inward+(j==0?Vector3.up:j>=3?Vector3.down:Vector3.zero);
                int group=Facet(grain*(j==3?.73f:1));
                for(int i=0;i+1<weights.Length;i++)
                    Quad(p[i,j],p[i+1,j],p[i+1,j+1],p[i,j+1],normal,group);
            }
            for(int i=0;i<weights.Length;i+=weights.Length-1)
            {
                var endNormal=(i==0?-1:1)*Vector3.right;
                for(int j=0;j+1<levels.Length;j++)
                    Quad(p[i,j],p[i,j+1],p[i,j+1]-inward*(depth+1),p[i,j]-inward*(depth+1),endNormal,Facet(grain*.75f));
            }
        }
    }

    void Flow(float start, float end, int side, float floor, float crest, float relief, float width, int seed)
    {
        var random = new System.Random(seed);
        float Range(float low, float high) => Mathf.Lerp(low, high, (float)random.NextDouble());
        float phase = Range(0, 6);
        var inward = side * Vector3.back;
        for (float edge = start; edge < end;)
        {
            float w = Mathf.Min(width * Range(.62f, 1.49f), end - edge);
            if (w < 1) break;
            float centre = edge + w * .5f;
            edge += w;
            float u = (centre - start) / (end - start);
            float group = Mathf.Pow(Mathf.Sin(u * Mathf.PI), .72f);
            float fold = .5f + .5f * Mathf.Sin(phase + centre * .17f);
            float top = Mathf.Min(-3.3f, crest + 2.5f * Mathf.Sin(phase + u * 4.7f) + Range(-2.4f, 2.5f));
            float baseY = floor + (floor < -40 ? 0 : 1.25f * Mathf.Sin(centre * .13f + phase));
            float depth = relief * (.24f + .76f * group) * (.72f + .34f * fold) * Range(.80f, 1.20f);
            float lean = (top - baseY) * (.08f * Mathf.Cos(phase) + .075f * (u - .5f)) + Range(-.44f, .44f);
            float split = Range(.37f, .63f);
            float slope = Range(-.32f, .33f);
            float grain = Range(.78f, 1.13f);
            bool northBank = side > 0 && floor < -40;
            // Intact columns stand beside snapped stumps and recessed seams. A few
            // project over the channel where the lava has cut behind their lower ends.
            float broken = northBank ? Smooth(-.25f,.55f,Noise(centre*.127f,seed+.67f)) : 0;
            top -= broken * (top-baseY)*.48f;
            float elbow = northBank ? w*(.15f+.34f*broken)*Mathf.Sin(centre*.32f+phase) : 0;
            float hollowness = northBank ? Smooth(.05f,.68f,Noise(centre*.075f,seed+3.9f)) : 0;
            float[] levels = { 0, .17f, split - .039f, split, .83f, 1 };
            float[] breadth = { 1.10f, 1.12f, 1.00f, .96f, .99f, .83f };
            float[] depths = { floor < -40 ? .88f : -.15f, .88f, 1.07f, .93f, 1.0f, .76f };
            int count = AlongBlock.Length;
            var rings = new Vector3[levels.Length, count];
            var valid = true;
            for (int j = 0; j < levels.Length && valid; j++)
            for (int i = 0; i < count; i++)
            {
                float t = levels[j];
                float shoulder = Mathf.Sin(Mathf.PI*t);
                float x = centre + lean*t + elbow*shoulder + AlongBlock[i]*w*(breadth[j]+broken*.22f*(1-2*t));
                float head = top + slope * (x - centre) +
                    .86f * Mathf.Sin(phase + i * 1.42f + centre * .071f);
                float y = Mathf.Lerp(baseY, head, t);
                if (!WallPoint(x, y, side, out var host)) { valid = false; break; }
                float cut = BlockDepth[i] * depth * depths[j] - .38f;
                if(northBank && i < 6)
                    cut += depth*(.58f*broken*shoulder - .93f*hollowness*(1-Smooth(.05f,.61f,t)));
                if (i >= 6) cut = -2.3f - depth * .44f;
                if (floor > -40 && j == 0) cut = -1.65f;
                rings[j,i] = host + inward * cut;
                // Here a horizontal ray can meet the receiving bank before the back wall.
                // Discard the whole formation if its bounding footprint enters the vehicle lane.
                var offset = rings[j,i] - Island;
                float along = Vector3.Dot(offset, Exit);
                float lateral = Vector3.Dot(offset, new Vector3(Exit.z,0,-Exit.x));
                if (along > 3 && along < 58 && Mathf.Abs(lateral) < 11.5f && y < -17)
                {
                    valid = false;
                    break;
                }
            }
            if (!valid) continue;
            for (int i = 0; i < count; i++)
            {
                int next = (i + 1) % count;
                if (i == 6) continue; // Both corners are buried along this entire back edge.
                float flank = grain * Range(.81f, 1.12f);
                var across = inward * ((BlockDepth[i] + BlockDepth[next]) * .5f)
                    + Vector3.right * ((AlongBlock[i] + AlongBlock[next]) * .95f);
                int lower = Facet(flank), cleft = Facet(flank*.67f), upper = Facet(flank*1.04f);
                for (int j = 0; j + 1 < levels.Length; j++)
                {
                    int groupId = j < 2 ? lower : j == 2 ? cleft : upper;
                    Quad(rings[j,i], rings[j,next], rings[j+1,next], rings[j+1,i], across, groupId);
                }
            }
            int last = levels.Length - 1;
            // Fan to an irregular high point at the back rather than a level, sawn-off cap.
            var ridge = Vector3.Lerp(rings[last,7], rings[last,6], .43f);
            ridge += inward * (depth * .53f) + Vector3.up * Range(.48f,1.22f);
            for (int i=0; i<count; i++)
            {
                var a = rings[last,i]; var b = rings[last,(i+1)%count];
                if (Vector3.Cross(b-a,ridge-a).y<0) Face(a,ridge,b,Facet(grain*1.14f));
                else Face(a,b,ridge,Facet(grain*1.14f));
            }
        }
    }

    // The shaft exposes the ends of broken roof beds. Each run follows the exact sewn lip;
    // the buried ends, slant fractures and varying underside lengths prevent a trim-ring silhouette.
    void FracturedRim()
    {
        var seed = new System.Random(83);
        float Range(float low, float high) => Mathf.Lerp(low, high, (float)seed.NextDouble());
        float[] starts={-173,-109,-40,37,99};
        float[] spans={45,38,43,34,48};
        for (int arc=0; arc<5; arc++)
        {
            float start=starts[arc], span=spans[arc];
            for(float position=0; position<span-.5f;)
            {
                float width=Mathf.Min(Range(6,13), span-position);
                float end=position+width;
                float mass=Mathf.Sin((position+width*.5f)*Mathf.PI/span);
                float lip=(.64f+1.72f*mass)*Range(.82f,1.18f);
                float drop=(.90f+1.64f*mass)*Range(.70f,1.32f);
                var row=new Vector3[3,5];
                for(int s=0;s<3;s++)
                {
                    float t=s*.5f;
                    float degrees=Mathf.Lerp(start+position,start+end,t);
                    float along=RimSegment(degrees*Mathf.Deg2Rad,out var low,out var high);
                    var rock=Vector3.Lerp(low,high,along);
                    var outside=Out(rock);
                    float step=s==1?1f:Range(.46f,.86f);
                    row[s,0]=Layer(rock,3)+outside*1.05f;
                    row[s,1]=Layer(rock,2)-outside*(lip*step)+Vector3.up*.15f;
                    row[s,2]=rock-outside*((lip+.54f)*step)-Vector3.up*(drop*.36f);
                    row[s,3]=rock+outside*(.25f*step)-Vector3.up*(drop*step);
                    row[s,4]=rock+outside*2.8f-Vector3.up*(drop*.21f);
                }
                float grain=Range(.82f,1.07f);
                for(int i=0;i<2;i++)
                for(int j=0;j<4;j++)
                {
                    var normal=-Out(row[i,1]);
                    if(j==0)normal+=Vector3.up;
                    if(j>=2)normal+=Vector3.down*1.7f;
                    Quad(row[i,j],row[i+1,j],row[i+1,j+1],row[i,j+1],normal,Facet(grain*(j==2?.78f:1.03f)));
                }
                for(int s=0;s<3;s+=2)
                {
                    var cap=(s==0?-1:1)*(row[2,2]-row[0,2]).normalized;
                    for(int j=1;j<4;j++)
                    {
                        var a=row[s,0];var b=row[s,j];var c=row[s,j+1];
                        if(Vector3.Dot(Vector3.Cross(b-a,c-a),cap)<0) Face(a,c,b,Facet(grain*.84f));
                        else Face(a,b,c,Facet(grain*.84f));
                    }
                }
                position=end;
            }
        }
    }

}

