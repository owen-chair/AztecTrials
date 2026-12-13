using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Follow the existing woodland floor around the river. Contours of the distance
// field avoid folded corners at tight bends and close naturally behind the tents.
internal sealed class AztecForestInterior
{
    const string MeshFile = AztecJungleCourse.Folder + "Forest interior meshes.asset";
    const string MatFile = AztecJungleCourse.Folder + "Forest interior.mat";
    const string Atlas = AztecJungleCourse.Folder + "Forest interior.png";
    const string FarRoot = "Distant jungle";
    const string NearName = "Forest interior";
    const float Grid = 7f;
    const int FarSpan = 3;
    enum Band { Thicket, Grove, BackTrees }
    readonly AztecJunglePath path;
    readonly AztecJungleTerrain terrain;
    readonly List<Vector2> line = new List<Vector2>();
    readonly List<float> stations = new List<float>();
    readonly Transform root;
    readonly Batch[] near, far;
    readonly Vector2 minimum, maximum;
    readonly Dictionary<string, Mesh> existing;
    readonly Material material;

    struct Site
    {
        internal float along, lateral, margin;
        internal Vector2 outward;
    }
    struct LeafVertex
    {
        internal Vector3 p, n;
        internal Vector2 uv;
        internal Color32 color;
    }

    sealed class Batch
    {
        internal readonly Vector3 centre;
        readonly List<Vector3> points = new List<Vector3>(), normals = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<Color32> colors = new List<Color32>();
        readonly List<int> indices = new List<int>();
        internal Batch(Vector3 centre) { this.centre = centre; }
        internal int Add(LeafVertex v)
        {
            int i = points.Count;
            points.Add(v.p - centre); normals.Add(v.n); uv.Add(v.uv); colors.Add(v.color);
            return i;
        }
        internal void Tri(int a, int b, int c) { indices.Add(a); indices.Add(b); indices.Add(c); }
        internal int Row(LeafVertex[] row)
        {
            int first = points.Count;
            foreach (var v in row) Add(v);
            return first;
        }
        internal Mesh Mesh(string name)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(points); mesh.SetNormals(normals); mesh.SetUVs(0, uv);
            mesh.SetColors(colors); mesh.SetTriangles(indices, 0);
            return mesh;
        }
    }

    internal static void Fit(Transform root, AztecJunglePath path, AztecJungleTerrain terrain)
    {
        var woods = new AztecForestInterior(root, path, terrain);
        woods.Contour(Band.Thicket);
        woods.Contour(Band.Grove);
        woods.Contour(Band.BackTrees);
        woods.PlantPatches();
        woods.PlantCanopyTrees();
        woods.Install();
        AztecRoadCanopy.Fit(root, path, terrain);
        AztecJungleSunbeams.Attach(root);
    }

    AztecForestInterior(Transform root, AztecJunglePath path, AztecJungleTerrain terrain)
    {
        this.root = root; this.path = path; this.terrain = terrain;
        int count = Mathf.CeilToInt(path.Length / 7f);
        // Carry the survey beyond the old cliff road so the back line cannot close across it.
        for (int i = 0; i <= count; i++) SurveyNode(path.Length * i / count);
        SurveyNode(path.Length + 145);
        minimum = new Vector2(line.Min(p => p.x) - 184, line[0].y - 156);
        maximum = new Vector2(line.Max(p => p.x) + 184, AztecJunglePath.ApronZ + 58);
        int sectors = Mathf.CeilToInt(path.Length / AztecJungleForest.Tile);
        near = Enumerable.Range(0, sectors).Select(i => new Batch(path.At((i + .5f) * AztecJungleForest.Tile, 0, 75))).ToArray();
        far = Enumerable.Range(0, (sectors + FarSpan - 1) / FarSpan)
            .Select(i => new Batch(near[Mathf.Min(near.Length - 1, i * FarSpan + 1)].centre)).ToArray();
        material = LoadMaterial();
        if (!AssetDatabase.LoadMainAssetAtPath(MeshFile))
            AssetDatabase.CreateAsset(new Mesh { name = "Forest interior meshes" }, MeshFile);
        existing = AssetDatabase.LoadAllAssetsAtPath(MeshFile).OfType<Mesh>()
            .Where(m => !AssetDatabase.IsMainAsset(m)).ToDictionary(m => m.name);
    }

    void SurveyNode(float station)
    {
        Vector3 p = path.At(station, 0, 0);
        line.Add(new Vector2(p.x, p.z));
        stations.Add(station);
    }

    static float Ease(float a, float b, float v) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, v));
    static float Noise(Vector2 p, float frequency, float seed) =>
        Mathf.PerlinNoise(p.x * frequency + seed, p.y * frequency + 53.7f + 2.1f * seed);
    static float EndFade(float z) => 1 - Ease(AztecJunglePath.ApronZ + 14, AztecJunglePath.ApronZ + 55, z);
    static Vector3 World(Vector2 p, float y) => new Vector3(p.x, y, p.y);

    Site Locate(Vector2 p)
    {
        float best = float.PositiveInfinity, nearestT = 0;
        int span = 0;
        Vector2 nearest = line[0];
        for (int i = 1; i < line.Count; i++)
        {
            Vector2 d = line[i] - line[i - 1];
            float t = Mathf.Clamp01(Vector2.Dot(p - line[i - 1], d) / d.sqrMagnitude);
            Vector2 hit = line[i - 1] + t * d;
            float sq = (p - hit).sqrMagnitude;
            if (sq >= best) continue;
            span = i; nearestT = t; nearest = hit; best = sq;
        }
        Vector2 tangent = (line[span] - line[span - 1]).normalized;
        Vector2 offset = p - nearest;
        float s = Mathf.Lerp(stations[span - 1], stations[span], nearestT);
        float lateral = offset.y * tangent.x - offset.x * tangent.y;
        float distance = Mathf.Sqrt(best);
        if (span == 1 && nearestT == 0)
        {
            s = Vector2.Dot(offset, tangent);
            // The tents need more space to either side than behind the last row.
            distance = new Vector2(lateral, 1.65f * s).magnitude;
        }
        return new Site { along = s, lateral = lateral, outward = offset.normalized,
            margin = distance - Mathf.Lerp(43, 23, Ease(61, 131, s)) };
    }

    float Floor(Site site) => terrain.ForestHeight(Mathf.Clamp(site.along, -94, path.Length + 13), site.lateral);
    int Sector(float s) => Mathf.Clamp(Mathf.FloorToInt(s / AztecJungleForest.Tile), 0, near.Length - 1);

    // March a triangulated grid. An edge ID is shared by its two cells, which lets
    // the texture run along each contour by arc length through bends and sector seams.
    void Contour(Band band)
    {
        int nx = Mathf.CeilToInt((maximum.x - minimum.x) / Grid) + 1;
        int nz = Mathf.CeilToInt((maximum.y - minimum.y) / Grid) + 1;
        var values = new float[nx * nz];
        Vector2 Point(int k) => minimum + Grid * new Vector2(k % nx, k / nx);
        for (int k = 0; k < values.Length; k++)
        {
            Vector2 p = Point(k);
            float wave = Noise(p, .034f, 7) - .5f;
            float bend = Noise(p, .014f, 83) - .5f;
            float depth = band == Band.Thicket ? 28 + 13 * wave + 7 * bend :
                band == Band.Grove ? 41 + 15 * bend + 9 * wave : 73 + 18 * bend + 9 * wave;
            values[k] = Locate(p).margin - depth;
        }
        var positions = new Dictionary<long, Vector2>();
        var links = new Dictionary<long, List<long>>();
        long Crossing(int a, int b)
        {
            if (a > b) { int tmp = a; a = b; b = tmp; }
            long key = ((long)a << 32) | (uint)b;
            if (!positions.ContainsKey(key))
            {
                positions.Add(key, Vector2.LerpUnclamped(Point(a), Point(b), values[a] / (values[a] - values[b])));
                links.Add(key, new List<long>(2));
            }
            return key;
        }
        void Face(int a, int b, int c)
        {
            bool va = values[a] < 0, vb = values[b] < 0, vc = values[c] < 0;
            if (va == vb && vb == vc) return;
            long first, second;
            if (va == vb) { first = Crossing(b,c); second = Crossing(c,a); }
            else if (vb == vc) { first = Crossing(a,b); second = Crossing(a,c); }
            else { first = Crossing(b,a); second = Crossing(b,c); }
            links[first].Add(second); links[second].Add(first);
        }
        for (int z = 1; z < nz; z++)
            for (int x = 1; x < nx; x++)
            {
                int d = z * nx + x, a = d - nx - 1;
                Face(a, a + 1, d); Face(a, d, d - 1);
            }
        var visited = new HashSet<long>();
        foreach (long start in links.Keys.OrderBy(k => links[k].Count).ThenBy(k => k))
        {
            if (visited.Contains(start)) continue;
            var chain = new List<Vector2>();
            long current = start, previous = -1;
            while (visited.Add(current))
            {
                var p = positions[current];
                if (chain.Count == 0 || (p-chain[chain.Count-1]).sqrMagnitude > 3 || links[current].Count == 1)
                    chain.Add(p);
                var adjacent = links[current];
                long next = adjacent[0] != previous ? adjacent[0] : adjacent.Count > 1 ? adjacent[1] : -1;
                previous = current; current = next;
                if (current < 0) break;
                if (current == start) { chain.Add(positions[start]); break; }
            }
            if (chain.Count > 1) DrawContour(chain, band);
        }
    }

    // From the inner roots over the crowns and into their backside. The second
    // shoulder physically recedes from the first; both eyes see the same fixed geometry.
    static readonly float[] offsetShape = { -1, -.63f, -.27f, .04f, .44f, .88f, 1.13f };
    static readonly float[] heightShape = { -.25f, .2f, .68f, 1, .91f, .57f, -.23f };
    static readonly float[] textureShape = { 0, .17f, .61f, .99f, .89f, .65f, .015f };

    static float ForestCeiling(Vector2 p, float padding)
    {
        float cap = AztecJunglePath.VistaCeiling(World(p, 74), padding);
        // From the lookout the valley is visible well below the horizon. Sink the
        // distant skirt underneath that view as well as keeping the sun itself clear.
        return cap - 110 * (1 - Ease(80, 112, cap));
    }

    LeafVertex[] Profile(Vector2 p, Vector2 outward, float u, Band band)
    {
        var site = Locate(p);
        float floor = Floor(site), n = Noise(p, .060f, 41), broad = Noise(p, .019f, 11);
        bool thicket = band == Band.Thicket;
        float height = thicket ? 3.6f + 5.7f * n + 3.2f * broad : 16.5f + 11.5f * broad + 6.5f * n;
        float depth = thicket ? 4.3f + 4.8f * broad : 9 + 11 * n;
        if (band == Band.BackTrees)
        {
            height = 8 + 6 * broad + 4 * n;
            depth = 5 + 6 * n;
        }
        var row = new LeafVertex[offsetShape.Length];
        for (int i = 0; i < offsetShape.Length; i++)
        {
            Vector2 q = p + outward * (depth * offsetShape[i]);
            float baseY = Mathf.Lerp(floor, Floor(Locate(q)), .64f);
            float top = Mathf.Min(baseY + height, ForestCeiling(q, 2.8f) - .5f);
            baseY = Mathf.Min(baseY, top - 2.4f);
            float y = baseY + (top - baseY) * heightShape[i];
            if (i == 0 || i == offsetShape.Length - 1) y = Mathf.Min(y, baseY - 4);
            y = Mathf.Lerp(baseY - 4.5f, y, EndFade(q.y));
            var normal = (Vector3.up * (.6f + .58f * Mathf.Max(0,heightShape[i]))
                + World(outward, 0) * Mathf.Clamp(offsetShape[i] * 1.8f, -1, 1)).normalized;
            float shade = Mathf.Lerp(.55f, .98f, Mathf.Clamp01(heightShape[i] + .08f + .24f * n));
            if (band == Band.BackTrees) shade *= .87f;
            var tint = thicket ? new Color(shade, shade, .87f * shade) : new Color(.83f * shade, .94f * shade, .99f * shade);
            float v = thicket ? Mathf.Lerp(495, 325, textureShape[i]) : Mathf.Lerp(312, 5, textureShape[i]);
            row[i] = new LeafVertex { p = World(q, y), n = normal, color = tint, uv = new Vector2(u, 1 - v / 1024f) };
        }
        return row;
    }

    Vector2 FaceDirection(List<Vector2> chain, int i)
    {
        // Use the curve's own tangent when a far contour passes between two
        // bends. The nearest section of the road can change abruptly there.
        bool closed = chain[0] == chain[chain.Count-1];
        int last = chain.Count-1;
        int j = closed ? (i-2+last)%last : Mathf.Max(0,i-2);
        int k = closed ? (i+2)%last : Mathf.Min(last,i+2);
        Vector2 t = (chain[k]-chain[j]).normalized;
        var outside = new Vector2(-t.y,t.x);
        return Vector2.Dot(outside, Locate(chain[i]).outward) < 0 ? -outside : outside;
    }

    void DrawContour(List<Vector2> chain, Band band)
    {
        float span = band == Band.Thicket ? 23 : band == Band.Grove ? 69 : 57, length = 0;
        for (int i = 1; i < chain.Count; i++) length += Vector2.Distance(chain[i - 1], chain[i]);
        if (chain[0] == chain[chain.Count - 1])
            span = length / Mathf.Max(1, Mathf.RoundToInt(length / span));
        float u = band == Band.Grove ? .31f : .62f;
        var last = Profile(chain[0], FaceDirection(chain, 0), u, band);
        Batch previous = null;
        int a = 0;
        for (int i = 1; i < chain.Count; i++)
        {
            float step = Vector2.Distance(chain[i - 1], chain[i]);
            if (step < .005f) continue;
            u += step / span;
            int sector = Sector(Locate((chain[i] + chain[i - 1]) * .5f).along);
            Batch batch = band == Band.Thicket ? near[sector] : far[sector / FarSpan];
            if (batch != previous) a = batch.Row(last);
            var row = Profile(chain[i], FaceDirection(chain, i), u, band);
            int b = batch.Row(row);
            for (int k = 1; k < row.Length; k++)
            {
                batch.Tri(a+k-1, b+k-1, a+k); batch.Tri(a+k, b+k-1, b+k);
            }
            previous = batch; last = row; a = b;
        }
    }

    static float Range(System.Random rng, float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());
    void PlantPatches()
    {
        const float spacing = 6.25f;
        for (int z = Mathf.FloorToInt(minimum.y / spacing); z <= Mathf.CeilToInt(maximum.y / spacing); z++)
            for (int x = Mathf.FloorToInt(minimum.x / spacing); x <= Mathf.CeilToInt(maximum.x / spacing); x++)
            {
                var rng = new System.Random(unchecked(x * 73856093 ^ z * 19349663 ^ 61357));
                var p = spacing * new Vector2(x + Range(rng,.05f,.95f), z + Range(rng,.05f,.95f));
                var s = Locate(p);
                if (s.margin < -4 || s.margin > 41 || EndFade(p.y) < .5f) continue;
                float setback=Ease(4,34,s.margin);
                if (s.margin>22 && rng.NextDouble()<.43) continue;
                float soil = Floor(s);
                int kind = rng.Next(4);
                float height = Range(rng,1.45f,2.8f)+setback*Range(rng,1.8f,4.2f);
                float radius = Range(rng,2.8f,4.1f)+2.1f*setback;
                if (soil + height > ForestCeiling(p, radius + 2)) continue;
                int count = rng.Next(3,6);
                float start = Range(rng,0,2*Mathf.PI);
                var batch = near[Sector(s.along)];
                float pigment = Range(rng,.64f,.95f);
                bool blades = s.margin < Range(rng,8,20);
                if (blades) count = rng.Next(4,7);
                for (int i = 0; i < count; i++)
                {
                    float yaw = start + (i + Range(rng,-.24f,.24f)) * 2*Mathf.PI / count;
                    var outwards = new Vector3(Mathf.Cos(yaw),0,Mathf.Sin(yaw));
                    float reach = radius * Range(rng,.7f,1.25f);
                    float rise = height * Range(rng,.67f,1.12f);
                    var origin = World(p,soil-.59f) + outwards * Range(rng,0,.7f);
                    if (blades)
                    {
                        Blade(batch,kind,origin,outwards,reach*Range(rng,.43f,.73f),rise,pigment);
                        continue;
                    }
                    Spray(batch,kind,origin,outwards,reach,rise,pigment,rng.Next(2)==0);
                }
            }
    }

    static void Blade(Batch batch,int kind,Vector3 root,Vector3 radial,float reach,float height,float tint)
    {
        var side=Vector3.Cross(Vector3.up,radial);
        float width=reach*(kind==1 ? .22f : kind==2 ? .25f : .35f);
        float lift=kind==0 || kind==3 ? .69f : .37f;
        var socket=root+radial*(.18f*reach)+Vector3.up*(lift*height);
        int Point(float u,float v,float along,float high,float fold)
        {
            float x=u*2-1;
            float light=tint*(.76f+.22f*v);
            var normal=(Vector3.up*.76f-radial*(.51f-.63f*v)+side*x*.43f).normalized;
            return batch.Add(new LeafVertex {
                p=Vector3.Lerp(root,socket,Mathf.Clamp01(v*3))+radial*(reach*along)+Vector3.up*(height*high-Mathf.Abs(x)*width*fold)+side*(width*x),
                n=normal,color=new Color(light,light,light*.94f),
                uv=new Vector2((260+192*kind+v*183)/1024,(450+(1-u)*63)/1024f)
            });
        }
        int a=Point(0,0,0,0,.05f), b=Point(1,0,0,0,.05f);
        int c=Point(0,.5f,.52f,.43f,.38f),d=Point(.5f,.5f,.46f,.46f,0),e=Point(1,.5f,.52f,.43f,.38f);
        float tip=kind==1 ? .12f : kind==3 ? .19f : .32f;
        int h=Point(.5f,1,1,tip,0);
        batch.Tri(a,c,d);batch.Tri(a,d,b);batch.Tri(b,d,e);
        batch.Tri(c,h,d);batch.Tri(d,h,e);
    }

    // A spray has a raised midrib and spreads and bends away from the woody centre.
    // Alternating aspect, elevation and yaw give the patch depth from side or above.
    static void Spray(Batch batch,int kind,Vector3 root,Vector3 radial,float reach,float height,float shade,bool flip)
    {
        Vector3 side = Vector3.Cross(Vector3.up,radial);
        int Vertex(float across,float along,float h,float width,float u,float v)
        {
            var normal = (Vector3.up*(.52f+.42f*v) + radial*(.70f-.29f*v) + side*across*.46f).normalized;
            float value = shade * Mathf.Lerp(.57f,1,v);
            return batch.Add(new LeafVertex { p = root + radial*(along*reach) + Vector3.up*(h*height) + side*(across*width*reach),
                n=normal, color=new Color(value,value*.99f,value*.91f),
                uv=new Vector2((260 + kind*192 + (flip ? 1-u : u)*183)/1024f, (231+v*211)/1024f) });
        }
        int a=Vertex(-1,.06f,0,.48f,0,0), b=Vertex(1,.06f,0,.48f,1,0);
        int c=Vertex(-1,.51f,.60f,.74f,0,.48f), d=Vertex(0,.40f,.79f,0,.5f,.48f), e=Vertex(1,.51f,.60f,.74f,1,.48f);
        // Soft fern tips return toward the litter; upright aroids and palm
        // fans carry their blades higher. This also opens pockets between plants.
        float tip = kind==1 ? .42f : kind==0 ? .61f : .84f;
        int f=Vertex(-1,1,tip,.69f,0,1), g=Vertex(1,1,tip,.69f,1,1);
        batch.Tri(a,c,d); batch.Tri(a,d,b); batch.Tri(b,d,e);
        batch.Tri(c,f,d); batch.Tri(d,f,g); batch.Tri(d,g,e);
    }

    void PlantCanopyTrees()
    {
        // The rear and forward halves of each broadleaf tree come from the actual
        // Tree 1 LOD bake. Separate and gently bow them so the branches move
        // across one another as the player rounds a bend. No camera-facing script.
        const float spacing = 22;
        for (int z = Mathf.FloorToInt(minimum.y / spacing); z <= Mathf.CeilToInt(maximum.y / spacing); z++)
            for (int x = Mathf.FloorToInt(minimum.x / spacing); x <= Mathf.CeilToInt(maximum.x / spacing); x++)
            {
                var rng = new System.Random(unchecked(197*x ^ 907*z ^ 72316));
                var p = spacing*new Vector2(x+Range(rng,.08f,.92f),z+Range(rng,.08f,.92f));
                var site = Locate(p);
                if (site.margin < 22 || site.margin > 75 || EndFade(p.y) < .7f) continue;
                float root = Floor(site)-.45f, height = Range(rng,12,23);
                float width = height * Range(rng,.86f,1.12f);
                if (root+height > ForestCeiling(p,width*.56f)) continue;
                var outwards = Quaternion.Euler(0, Range(rng,-24,24), 0) * World(site.outward,0);
                var across = Vector3.Cross(Vector3.up,outwards);
                int variant = rng.Next(2);
                float tint = Range(rng,.79f,1);
                var batch = far[Sector(site.along)/FarSpan];
                for (int layer=0; layer<2; layer++)
                {
                    int tile = variant*2 + layer;
                    int x0 = 4+tile*256;
                    var anchor = World(p,root) - outwards*(width*(layer==0 ? -.09f : .19f));
                    int Vertex(float u,float v)
                    {
                        float curve=1-Mathf.Abs(u*2-1);
                        float shade=tint*Mathf.Lerp(.53f,1,v)*(layer==0 ? .84f : 1);
                        return batch.Add(new LeafVertex {
                            p=anchor+across*((u-.5f)*width)+Vector3.up*(v*height)-outwards*(curve*.16f*width),
                            n=outwards,
                            color=new Color(shade,shade,shade,0),
                            uv=new Vector2((x0+247*u)/1024,(4+215*v)/1024)
                        });
                    }
                    int a=Vertex(0,0),b=Vertex(.5f,0),c=Vertex(1,0);
                    int d=Vertex(0,1),e=Vertex(.5f,1),f=Vertex(1,1);
                    batch.Tri(a,d,b); batch.Tri(b,d,e); batch.Tri(b,e,c); batch.Tri(c,e,f);
                }
            }
    }

    // Profiles hold the continuous thicket silhouette. Separate raised
    // sprays in front of it use the lower half of the same atlas. Beyond
    // the next reach keep the profile, including both sides of each crest.
    internal static Mesh DistantThicket(Mesh source)
    {
        if (!source || AssetDatabase.GetAssetPath(source) != MeshFile || source.subMeshCount != 1) return null;
        var uv = source.uv;
        var indices = source.triangles;
        var retained = new List<int>();
        var remap = new int[uv.Length];
        for (int i = 0; i < uv.Length; ++i)
        {
            bool profile = uv[i].y > .51f; // contour starts at row 529, sprays end at 513
            remap[i] = profile ? retained.Count : -1;
            if (profile) retained.Add(i);
        }
        if (retained.Count == 0 || retained.Count == uv.Length) return null;
        var triangles = new List<int>();
        for (int i = 0; i < indices.Length; i += 3)
        {
            int a = remap[indices[i]], b = remap[indices[i+1]], c = remap[indices[i+2]];
            if (a < 0 && b < 0 && c < 0) continue;
            if (a < 0 || b < 0 || c < 0) return null;
            triangles.Add(a); triangles.Add(b); triangles.Add(c);
        }
        var points = source.vertices;
        var normals = source.normals;
        var colors = source.colors32;
        return new Mesh {
            name = source.name + " distant thicket",
            vertices = retained.Select(i => points[i]).ToArray(),
            normals = retained.Select(i => normals[i]).ToArray(),
            uv = retained.Select(i => uv[i]).ToArray(),
            colors32 = retained.Select(i => colors[i]).ToArray(),
            triangles = triangles.ToArray()
        };
    }

    static Material LoadMaterial()
    {
        var shader = Shader.Find("Aztec/Forest Interior");
        var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(Atlas);
        if (!shader || ShaderUtil.ShaderHasError(shader) || !texture)
            throw new InvalidOperationException("Forest interior shader or atlas did not import.");
        var importer = (TextureImporter)AssetImporter.GetAtPath(Atlas);
        var android = importer.GetPlatformTextureSettings("Android");
        if (importer.wrapModeU != TextureWrapMode.Repeat || importer.wrapModeV != TextureWrapMode.Clamp ||
            !importer.alphaIsTransparency || !importer.mipMapsPreserveCoverage || !importer.mipmapEnabled ||
            importer.maxTextureSize > 1024 || !android.overridden || android.maxTextureSize > 1024 || android.format != TextureImporterFormat.ASTC_6x6)
        {
            importer.wrapModeU=TextureWrapMode.Repeat; importer.wrapModeV=TextureWrapMode.Clamp;
            importer.mipmapEnabled=true; importer.alphaIsTransparency=true; importer.mipMapsPreserveCoverage=true;
            importer.alphaTestReferenceValue=.39f; importer.anisoLevel=2; importer.sRGBTexture=true;
            importer.maxTextureSize=Math.Min(1024, importer.maxTextureSize);
            android.overridden=true; android.maxTextureSize=1024; android.format=TextureImporterFormat.ASTC_6x6;
            importer.SetPlatformTextureSettings(android); importer.SaveAndReimport();
            texture=AssetDatabase.LoadAssetAtPath<Texture2D>(Atlas);
        }
        var mat = AssetDatabase.LoadAssetAtPath<Material>(MatFile);
        if (!mat) { mat=new Material(shader); AssetDatabase.CreateAsset(mat,MatFile); }
        mat.shader=shader; mat.mainTexture=texture; mat.enableInstancing=true;
        AztecEveningCanopy.Bind(mat);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    void Place(Transform holder,string childName,string meshName,Batch batch,bool distant)
    {
        var child = holder.Find(childName);
        if (!child) child=AztecJungleForest.Child(holder,childName);
        child.localPosition=batch.centre;
        if (!child.TryGetComponent<MeshFilter>(out var filter)) filter = child.gameObject.AddComponent<MeshFilter>();
        if (!child.TryGetComponent<MeshRenderer>(out var renderer)) renderer = child.gameObject.AddComponent<MeshRenderer>();
        var mesh=batch.Mesh(meshName);
        if (existing.TryGetValue(meshName,out var old))
        {
            mesh=AztecJungleCourse.UpdateMesh(old,mesh);
            existing.Remove(meshName);
        }
        else AssetDatabase.AddObjectToAsset(mesh,MeshFile);
        filter.sharedMesh=mesh; renderer.sharedMaterial=material;
        AztecJungleForest.Cheap(renderer);
        if (!distant) return;
        if (!child.TryGetComponent<LODGroup>(out var lod)) lod = child.gameObject.AddComponent<LODGroup>();
        lod.SetLODs(new[]{new LOD(.047f,new Renderer[]{renderer})});
        lod.localReferencePoint=mesh.bounds.center; lod.size=53;
    }

    void Install()
    {
        for (int i=0; i<near.Length; i++)
        {
            string area=AztecJungleForest.Area(i);
            var holder=root.Find(area);
            if (!holder) throw new InvalidOperationException("Missing river visibility area "+area);
            Place(holder,NearName,area+" understory",near[i],false);
        }
        var skyline=root.Find(FarRoot);
        if (!skyline) skyline=AztecJungleForest.Child(root,FarRoot);
        for (int i=0; i<far.Length; i++)
        {
            string name="Grove "+(i+1).ToString("D2");
            Place(skyline,name,name,far[i],true);
        }
        // This asset exclusively owns the generated forest meshes. Retire their
        // renderer and mesh together when a generated layer or reach is removed.
        if (existing.Count == 0) return;
        var retired = new HashSet<Mesh>(existing.Values);
        foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
            if (filter.sharedMesh && retired.Contains(filter.sharedMesh))
                UnityEngine.Object.DestroyImmediate(filter.gameObject);
        foreach (var mesh in retired)
            UnityEngine.Object.DestroyImmediate(mesh, true);
    }
}
