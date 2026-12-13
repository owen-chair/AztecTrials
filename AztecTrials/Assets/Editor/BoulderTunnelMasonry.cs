using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

// A continuous lining measured along the corridor. Each torch has a real reveal.
// The roof opening, end collars and collision are built from the same sections.
internal sealed partial class BoulderTunnelMasonry
{
    const float W = BoulderTunnelRoute.HalfWidth, H = BoulderTunnelRoute.Height;
    const float Sill = BoulderTunnelRoute.Sill, Lintel = BoulderTunnelRoute.Lintel, Half = BoulderTunnelRoute.NicheHalf;
    internal const int BaysPerSection = 4;
    readonly BoulderTunnelRoute route;
    readonly List<float> ribs = new List<float>();
    readonly Buffer collision = new Buffer();
    Buffer visible;
    bool collisionPass;
    bool detailedPass;
    internal readonly List<Mesh> sections = new List<Mesh>();
    internal readonly List<Mesh> detailedSections = new List<Mesh>();
    internal readonly List<Mesh> distantSections = new List<Mesh>();
    internal readonly List<Matrix4x4> frames = new List<Matrix4x4>();
    internal Mesh collider;

    struct Corner
    {
        public Vector3 point;
        public Vector2 uv;
        public float station;
    }

    sealed class Buffer
    {
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<Color32> colours = new List<Color32>();
        readonly Dictionary<(Vector3, Vector2, Color32), int> skin = new Dictionary<(Vector3, Vector2, Color32), int>();
        readonly Dictionary<Vector3Int, int> weld = new Dictionary<Vector3Int, int>();
        public readonly List<int> indices = new List<int>();

        public int Skin(Corner v, Color32 colour)
        {
            var key = (v.point, v.uv, colour);
            if (skin.TryGetValue(key, out var i)) return i;
            i = vertices.Count;
            skin.Add(key, i);
            vertices.Add(v.point);
            uv.Add(v.uv);
            colours.Add(colour);
            return i;
        }

        public int Physical(Vector3 point)
        {
            var key = Vector3Int.RoundToInt(point * 1000f);
            if (weld.TryGetValue(key, out var i)) return i;
            i = vertices.Count;
            weld.Add(key, i);
            vertices.Add(point);
            return i;
        }

        public Mesh Finish(string name, Matrix4x4 toLocal)
        {
            var mesh = new Mesh { name = name, indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(vertices.Select(toLocal.MultiplyPoint3x4).ToArray());
            if (uv.Count != 0)
            {
                mesh.SetUVs(0, uv);
                mesh.SetColors(colours);
            }
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    internal BoulderTunnelMasonry(BoulderTunnelRoute route, Transform collisionRoot)
    {
        this.route = route;
        for (int i = 3; i < route.stations.Length - 1; i += 4) ribs.Add(route.stations[i]);
        ribs.Add(.70f);
        ribs.Add(route.Length - .70f);
        ribs.Sort();
        var carving = new BoulderNookCarving();
        for (int first = 0; first < route.niches.Length; first += BaysPerSection)
        {
            int end = Math.Min(first + BaysPerSection, route.niches.Length);
            visible = new Buffer();
            for (int bay = first; bay < end; bay++) Bay(bay);
            if (first == 0) Collar(false);
            if (end == route.niches.Length) Collar(true);
            var f = route.At((route.stations[first] + route.stations[end]) * .5f);
            var localToWorld = Matrix4x4.TRS(f.centre, Quaternion.LookRotation(f.forward), Vector3.one);
            frames.Add(localToWorld);
            string section = "Stonework " + (sections.Count + 1).ToString("00");
            sections.Add(visible.Finish(section, localToWorld.inverse));

            visible = new Buffer();
            walls.Clear();
            detailedPass = true;
            for (int bay = first; bay < end; bay++) Bay(bay);
            if (first == 0) Collar(false);
            if (end == route.niches.Length) Collar(true);
            foreach (var wall in walls) AddCarving(wall, carving);
            detailedSections.Add(visible.Finish(section + " relief", localToWorld.inverse));
            detailedPass = false;
            Mesh distant = null;
            if (first > 0 && end < route.niches.Length)
            {
                visible = new Buffer();
                for (int bay = first; bay < end; bay++) DistantBay(bay);
                distant = visible.Finish(section + " distant", localToWorld.inverse);
            }
            distantSections.Add(distant);
        }
        collisionPass = true;
        for (int bay = 0; bay < route.niches.Length; bay++) CollisionBay(bay);
        collider = collision.Finish("Tunnel lining", collisionRoot.worldToLocalMatrix);
    }

    static readonly Vector3 Roof = Vector3.down, Floor = Vector3.up;
    Corner Raw(float s, Vector3 point, float u, float v) => new Corner { station = s, point = point, uv = new Vector2(u, v) };

    float Rib(float station)
    {
        foreach (float s in ribs)
        {
            if (s < station - .40f) continue;
            if (s > station + .40f) break;
            return 1f - Mathf.InverseLerp(.21f, .40f, Mathf.Abs(station - s));
        }
        return 0;
    }

    Corner Stone(float station, float x, float h, float u, float v)
    {
        float rib = Rib(station);
        float haunch = Mathf.InverseLerp(H - .32f, H, h) * Mathf.Clamp01(Mathf.Min(station, route.Length - station));
        x *= 1f - (.13f * rib + BoulderTunnelRoute.CrownInset * haunch) / W;
        h -= .15f * rib * Mathf.InverseLerp(Lintel, H, h);
        return Raw(station, route.Point(station, x, h), u, v);
    }

    Vector3 Facing(float s, Vector3 normal)
    {
        var f = route.At(s);
        return (f.right * normal.x + Vector3.up * normal.y + f.forward * normal.z).normalized;
    }

    void Face(Corner a, Corner b, Corner c, Corner d, Vector3 inward, float ao = 1f, bool physical = true)
    {
        var normal = Facing((a.station + c.station) * .5f, inward);
        if (Vector3.Dot(Vector3.Cross(b.point - a.point, c.point - a.point), normal) < 0)
            (b, d) = (d, b);
        if (chart != null) { chart.Add(a, b, c); chart.Add(a, c, d); }
        int Index(Corner v) => visible.Skin(v, route.BakedLight(v.point, Facing(v.station, inward), v.station, ao));
        static void Triangles(List<int> indices, int aa, int bb, int cc, int dd)
        {
            indices.Add(aa); indices.Add(bb); indices.Add(cc);
            indices.Add(aa); indices.Add(cc); indices.Add(dd);
        }
        if (!collisionPass) Triangles(visible.indices, Index(a), Index(b), Index(c), Index(d));
        else if (physical)
            Triangles(collision.indices, collision.Physical(a.point), collision.Physical(b.point),
                collision.Physical(c.point), collision.Physical(d.point));
    }

    void Triangle(Corner a, Corner b, Corner c, Vector3 inward, float ao = 1f)
    {
        if (Vector3.Dot(Vector3.Cross(b.point - a.point, c.point - a.point), Facing(a.station, inward)) < 0)
            (b, c) = (c, b);
        chart?.Add(a, b, c);
        foreach (var v in new[] { a, b, c })
        {
            if (collisionPass) collision.indices.Add(collision.Physical(v.point));
            else visible.indices.Add(visible.Skin(v, route.BakedLight(v.point, Facing(v.station, inward), v.station, ao)));
        }
    }

    void JoinRows(List<float> lower, List<float> upper, Func<float, Corner> bottom,
        Func<float, Corner> top, Vector3 normal)
    {
        // Stitch rows with different vertex densities. Extra samples beside an
        // opening do not need to continue across the entire ceiling or floor.
        int i = 0, j = 0;
        while (i + 1 < lower.Count || j + 1 < upper.Count)
        {
            float a = i + 1 < lower.Count ? lower[i + 1] : float.PositiveInfinity;
            float b = j + 1 < upper.Count ? upper[j + 1] : float.PositiveInfinity;
            var foot = bottom(lower[i]);
            var head = top(upper[j]);
            if (Mathf.Abs(a - b) < .001f)
            {
                Face(foot, bottom(a), top(b), head, normal);
                i++; j++;
            }
            else if (a < b)
            {
                Triangle(foot, bottom(a), head, normal);
                i++;
            }
            else
            {
                Triangle(foot, top(b), head, normal);
                j++;
            }
        }
    }

    static float WallU(float station, float start, float end, BoulderTunnelRoute.Niche[] niches)
    {
        // Preserve the alignment of the two carved frames in the stone atlas.
        float first = niches[0].station, second = niches[1].station;
        float a = start, b = first - Half, u = 0, v = .287f;
        if (station > b) { a = b; b = first + Half; u = v; v = .353f; }
        if (station > b) { a = b; b = second - Half; u = v; v = .648f; }
        if (station > b) { a = b; b = second + Half; u = v; v = .716f; }
        if (station > b) { a = b; b = end; u = v; v = 1f; }
        return Mathf.Lerp(u, v, Mathf.InverseLerp(a, b, station));
    }

    // Each tier already has a cut at both torch stations. Wrap the tile chart
    // at those shared edges so the paving lines up through every LOD change.
    Func<float, float, Corner> Paving(int bay, float spanStart)
    {
        var niches = route.niches[bay];
        float first = niches[0].station, second = niches[1].station;
        float from = spanStart < first ? route.stations[bay] : spanStart < second ? first : second;
        float to = spanStart < first ? first : spanStart < second ? second : route.stations[bay + 1];
        return (s, x) =>
        {
            var uv = BoulderTunnelAtlas.PavingUV(Mathf.InverseLerp(from, to, s), (x + W) / (2f * W));
            return Stone(s, x, 0, uv.x, uv.y);
        };
    }
    Corner Ceiling(float s, float x) => Stone(s, x, H, .77f + s / 12f, .60f + .034f * x);
    Corner Wall(float s, float x, float h, float u) => Stone(s, x, h, u, Mathf.Lerp(.796f, .999f, h / H));

    void Bay(int bay)
    {
        float start = route.stations[bay], end = route.stations[bay + 1];
        var niches = route.niches[bay];
        var backbone = new SortedSet<float>{start,end,niches[0].station,niches[1].station,
            (niches[0].station+niches[1].station)*.5f};
        void AddWithin(float s) { if (s > start + .006f && s < end - .006f) backbone.Add(s); }
        foreach (float s in ribs)
            foreach (float d in new[] { -.40f, -.21f, .21f, .40f }) AddWithin(s + d);
        AddWithin(route.chuteStart); AddWithin(route.chuteEnd);
        // A halfway sample between a fixture and a dark bay boundary preserves
        // its pool of light on a long run without subdividing the recesses.
        AddWithin((start + niches[0].station) * .5f);
        AddWithin((end + niches[1].station) * .5f);
        var spans = backbone.ToList();
        foreach (var n in niches) { backbone.Add(n.station - Half); backbone.Add(n.station + Half); }
        var fine = backbone.ToList();
        for (int side = -1; side <= 1; side += 2)
        {
            if (detailedPass) { chart = new WallChart(side); walls.Add(chart); }
            Vector3 normal = new Vector3(-side, 0, 0);
            Corner Edge(float s, float h) => Wall(s, side * W, h, WallU(s, start, end, niches));
            JoinRows(spans, fine, s => Edge(s, 0), s => Edge(s, Sill), normal);
            for (int i = 0; i + 1 < fine.Count; i++)
            {
                float a = fine[i], b = fine[i + 1];
                if (niches.Any(n => Mathf.Abs((a + b) * .5f - n.station) < Half)) continue;
                Face(Edge(a, Sill), Edge(b, Sill), Edge(b, Lintel), Edge(a, Lintel), normal);
            }
            JoinRows(fine, spans, s => Edge(s, Lintel), s => Edge(s, H - .32f), normal);
            JoinRows(spans, spans, s => Edge(s, H - .32f), s => Edge(s, H), new Vector3(-side, -.47f, 0));
            chart = null;
            foreach (var n in niches) Recess(n, side);
        }

        bool chuteBay = start < route.chuteStart && end > route.chuteEnd;
        var plain = new List<float> { -W, 0, W };
        var opening = new List<float> { -W, route.chuteLeft, 0, route.chuteRight, W };
        for (int i = 0; i + 1 < spans.Count; i++)
        {
            float a = spans[i], b = spans[i + 1];
            var paving = Paving(bay, a);
            if (detailedPass) BakeSlab(a, b, paving, Floor);
            else JoinRows(plain, plain, x => paving(a, x), x => paving(b, x), Floor);
            if (detailedPass && !chuteBay)
            {
                BakeSlab(a, b, Ceiling, Roof);
                continue;
            }
            if (chuteBay && a >= route.chuteStart && b <= route.chuteEnd)
            {
                foreach (var pair in new[] { (opening[0], opening[1]), (opening[3], opening[4]) })
                    Face(Ceiling(a, pair.Item1), Ceiling(a, pair.Item2), Ceiling(b, pair.Item2), Ceiling(b, pair.Item1), Roof);
            }
            else
            {
                var near = chuteBay && a == route.chuteEnd ? opening : plain;
                var far = chuteBay && b == route.chuteStart ? opening : plain;
                JoinRows(near, far, x => Ceiling(a, x), x => Ceiling(b, x), Roof);
            }
        }
        if (chuteBay) Chute(spans);
    }

    void BakeSlab(float a, float b, Func<float, float, Corner> surface, Vector3 normal)
    {
        // The wall follows the chord between a and b. Its top and foot must
        // share that exact edge, even when the interior samples follow a bend.
        int steps = Mathf.CeilToInt((b - a) / 2f);
        var edge = new List<float> { a, b };
        var interior = new List<float>(steps + 1) { a };
        for (int i = 1; i < steps; i++) interior.Add(Mathf.Lerp(a, b, i / (float)steps));
        interior.Add(b);
        const int across = 4;
        for (int j = 0; j < across; j++)
        {
            float x = Mathf.Lerp(-W, W, j / (float)across);
            float y = Mathf.Lerp(-W, W, (j + 1) / (float)across);
            JoinRows(j == 0 ? edge : interior, j + 1 == across ? edge : interior,
                s => surface(s, x), s => surface(s, y), normal);
        }
    }

    void CollisionBay(int bay)
    {
        // Support the exact openings and rib edges, omitting texture and
        // irradiance samples from the mesh cooked by PhysX.
        float start = route.stations[bay], end = route.stations[bay + 1];
        var n = route.niches[bay];
        bool hasChute = start < route.chuteStart && end > route.chuteEnd;
        var cuts = new SortedSet<float> { start, end };
        foreach (var pocket in n) { cuts.Add(pocket.station - Half); cuts.Add(pocket.station + Half); }
        foreach (float rib in ribs)
            foreach (float d in new[] { -.40f, -.21f, .21f, .40f })
                if (rib + d > start && rib + d < end) cuts.Add(rib + d);
        if (hasChute) { cuts.Add(route.chuteStart); cuts.Add(route.chuteEnd); }
        var spans = cuts.ToList();
        var solid = new List<float> { 0, H - .32f, H };
        var jamb = new List<float> { 0, Sill, Lintel, H - .32f, H };
        var completeWidth = new List<float> { -W, W };
        var roofOpening = new List<float> { -W, route.chuteLeft, 0, route.chuteRight, W };
        bool AtPocket(float s) => n.Any(p => Mathf.Abs(Mathf.Abs(p.station - s) - Half) < .001f);
        for (int i = 0; i + 1 < spans.Count; i++)
        {
            float a = spans[i], b = spans[i + 1];
            bool opening = n.Any(p => Mathf.Abs((a + b) * .5f - p.station) < Half);
            foreach (int side in new[] { -1, 1 })
            {
                Corner Left(float y) => Stone(a, side * W, y, 0, 0);
                Corner Right(float y) => Stone(b, side * W, y, 0, 0);
                var normal = new Vector3(-side, 0, 0);
                if (opening)
                {
                    Face(Left(0), Right(0), Right(Sill), Left(Sill), normal);
                    Face(Left(Lintel), Right(Lintel), Right(H - .32f), Left(H - .32f), normal);
                    Face(Left(H - .32f), Right(H - .32f), Right(H), Left(H), normal);
                }
                else JoinRows(AtPocket(a) ? jamb : solid, AtPocket(b) ? jamb : solid, Left, Right, normal);
            }
            Corner Ground(float s, float x) => Stone(s, x, 0, 0, 0);
            Face(Ground(a, -W), Ground(a, W), Ground(b, W), Ground(b, -W), Floor);
            if (hasChute && a >= route.chuteStart && b <= route.chuteEnd)
            {
                Face(Ceiling(a, -W), Ceiling(a, route.chuteLeft), Ceiling(b, route.chuteLeft), Ceiling(b, -W), Roof);
                Face(Ceiling(a, route.chuteRight), Ceiling(a, W), Ceiling(b, W), Ceiling(b, route.chuteRight), Roof);
            }
            else JoinRows(hasChute && a == route.chuteEnd ? roofOpening : completeWidth,
                hasChute && b == route.chuteStart ? roofOpening : completeWidth, x => Ceiling(a, x), x => Ceiling(b, x), Roof);
        }
        foreach (var niche in n) foreach (int side in new[] { -1, 1 }) Recess(niche, side);
        if (hasChute) Chute(spans);
    }

    void DistantBay(int bay)
    {
        // The atlas already depicts each carved frame at this distance. Keep
        // the curve and the distinct torch pools in a single opaque draw.
        float start = route.stations[bay], end = route.stations[bay + 1];
        var n = route.niches[bay];
        var spans = new[] { start, n[0].station, (n[0].station + n[1].station) * .5f, n[1].station, end };
        for (int i = 0; i + 1 < spans.Length; i++)
        {
            float a = spans[i], b = spans[i + 1];
            var paving = Paving(bay, a);
            foreach (int side in new[] { -1, 1 })
            {
                float au = WallU(a, start, end, n), bu = WallU(b, start, end, n);
                Face(Wall(a, side * W, 0, au), Wall(b, side * W, 0, bu),
                    Wall(b, side * W, H - .32f, bu), Wall(a, side * W, H - .32f, au), new Vector3(-side, 0, 0), 1, false);
                Face(Wall(a, side * W, H - .32f, au), Wall(b, side * W, H - .32f, bu),
                    Wall(b, side * W, H, bu), Wall(a, side * W, H, au), new Vector3(-side, -.47f, 0), 1, false);
                Face(paving(a, 0), paving(b, 0), paving(b, side * W), paving(a, side * W), Floor, 1, false);
                Face(Ceiling(a, 0), Ceiling(b, 0), Ceiling(b, side * W), Ceiling(a, side * W), Roof, 1, false);
            }
        }
    }

    void Recess(BoulderTunnelRoute.Niche niche, int side)
    {
        float s = niche.station, depth = niche.Depth(side);
        // A splayed reveal and a sheltered flat back for the sconce.
        Corner[] Ring(float inset, float opening, float bottom, float top)
        {
            float x = side * (W + inset);
            return new[]{Stone(s-opening,x,bottom,.40f,.57f),Stone(s,x,bottom,.50f,.57f),
                Stone(s+opening,x,bottom,.60f,.57f),Stone(s+opening,x,top,.60f,.69f),
                Stone(s,x,top,.50f,.69f),Stone(s-opening,x,top,.40f,.69f)};
        }
        var lip = Ring(0, Half, Sill, Lintel);
        var back = Ring(depth, Half - .065f, Sill + .065f, Lintel - .065f);
        var axes = new[] { Floor, Floor, Vector3.back, Roof, Roof, Vector3.forward };
        var front = new Vector3(-side, 0, 0);
        if (collisionPass)
        {
            var corners = new[] { 0, 2, 3, 5 };
            for (int i = 0; i < corners.Length; i++)
            {
                int a = corners[i], b = corners[(i + 1) % corners.Length];
                Face(lip[a], lip[b], back[b], back[a], axes[a]);
            }
            Face(back[0], back[2], back[3], back[5], front);
            return;
        }
        void Return(Corner a, Corner b, Corner c, Corner d, Vector3 normal, float ao, float uvDepth)
        {
            // Turn the UV down each reveal. A collapsed strip would smear the stone.
            a.uv = new Vector2(.39f, .61f); b.uv = new Vector2(.39f + Vector3.Distance(a.point, b.point) * .07f, .61f);
            c.uv = b.uv + Vector2.up * uvDepth; d.uv = a.uv + Vector2.up * uvDepth;
            a.uv = BoulderTunnelAtlas.RecessUV(a.uv); b.uv = BoulderTunnelAtlas.RecessUV(b.uv);
            c.uv = BoulderTunnelAtlas.RecessUV(c.uv); d.uv = BoulderTunnelAtlas.RecessUV(d.uv);
            Face(a, b, c, d, normal, ao);
        }
        for (int i = 0; i < lip.Length; i++)
        {
            int j = (i + 1) % lip.Length;
            Return(lip[i], lip[j], back[j], back[i], (axes[i] + front * .12f).normalized, .82f, depth * .075f);
        }
        // Both visible versions of the socket use the same original return
        // and back-wall artwork, now packed away from the smooth floor chart.
        for (int i = 0; i < back.Length; i++) back[i].uv = BoulderTunnelAtlas.RecessUV(back[i].uv);
        Face(back[0], back[1], back[4], back[5], front, .72f);
        Face(back[1], back[2], back[3], back[4], front, .72f);
    }

    void Chute(List<float> cuts)
    {
        float a = route.chuteStart, b = route.chuteEnd, l = route.chuteLeft, r = route.chuteRight;
        Corner Wall(float s, float x, float h, float u)
        {
            var point = Stone(s, x, H, 0, 0).point;
            point.y = Mathf.Lerp(point.y, route.chuteCapHeight, h);
            return Raw(s, point, u, .25f + h * .38f);
        }
        void Panel(float aS, float ax, float bS, float bx, Vector3 inward)
        {
            float length = Vector3.Distance(Stone(aS, ax, H, 0, 0).point, Stone(bS, bx, H, 0, 0).point);
            Face(Wall(aS, ax, 0, 0), Wall(bS, bx, 0, length * .10f), Wall(bS, bx, 1, length * .10f), Wall(aS, ax, 1, 0), inward, .75f);
        }
        var sides = new List<float> { a };
        foreach (float s in cuts.Where(s => s > a + .001f && s < b - .001f)) sides.Add(s);
        sides.Add(b);
        for (int i = 0; i < sides.Count - 1; i++)
        {
            float lo = sides[i], hi = sides[i + 1];
            Panel(lo, l, hi, l, Vector3.right);
            Panel(lo, r, hi, r, Vector3.left);
        }
        foreach (float s in new[] { a, b })
        {
            var inward = s == a ? Vector3.forward : Vector3.back;
            Panel(s, l, s, 0, inward); Panel(s, 0, s, r, inward);
        }
        Corner Cap(float s, float x)
        {
            var v = Wall(s, x, 1, 0);
            v.uv = new Vector2(.45f + x * .06f, .48f + (s - a) * .045f);
            return v;
        }
        var centre = Cap((a + b) * .5f, (l + r) * .5f);
        var ring = sides.Select(s => Cap(s, l)).ToList();
        ring.Add(Cap(b, 0));
        for (int i = sides.Count - 1; i >= 0; i--) ring.Add(Cap(sides[i], r));
        ring.Add(Cap(a, 0));
        for (int i = 0; i < ring.Count; i++) Triangle(centre, ring[i], ring[(i + 1) % ring.Count], Roof, .56f);
    }

    void Collar(bool atExit)
    {
        float end = atExit ? route.Length : 0;
        float outwards = atExit ? 1 : -1;
        Corner CollarStone(float dist, float x, float h, float u, float v)
        {
            float width = x * (1f + .28f * dist / W);
            float lift = .24f * dist * Mathf.InverseLerp(H - .32f, H, h);
            return Stone(end + dist * outwards, width, h + lift, u, v);
        }
        // A flared return sits behind the receiving masonry. The exit threshold
        // turns down the pit lip and leaves the boulder's drop entirely open.
        for (int side = -1; side <= 1; side += 2)
        {
            var cuts = new[] { 0f, Sill, Lintel, H - .32f, H };
            for (int i = 0; i < cuts.Length - 1; i++)
            {
                float lo = cuts[i], hi = cuts[i + 1];
                Corner J(float dist, float h, float u) => CollarStone(dist, side * W, h, u, .47f + h * .032f);
                Face(J(0, lo, .40f), J(0, hi, .40f), J(.38f, hi, .43f), J(.38f, lo, .43f),
                    new Vector3(-side, 0, 0), .86f, false);
            }
        }
        var widths = new[] { -W, 0f, W };
        for (int i = 0; i < widths.Length - 1; i++)
        {
            Corner Lid(float dist, float x) => CollarStone(dist, x, H, .60f + x * .05f, .55f + dist * .05f);
            Face(Lid(0, widths[i]), Lid(0, widths[i + 1]), Lid(.38f, widths[i + 1]), Lid(.38f, widths[i]), Roof, .86f, false);
        }
        for (int i = -1; i < 1; i++)
        {
            Corner Lip(float x, bool lower) => Raw(end, route.Point(end + (lower ? (atExit ? -.015f : -.24f) : 0), x, lower ? (atExit ? -.3f : -.06f) : 0),
                .45f + x * .05f, lower ? .51f : .54f);
            Face(Lip(i * W, false), Lip((i + 1) * W, false), Lip((i + 1) * W, true), Lip(i * W, true), atExit ? Vector3.forward : Floor, .86f, false);
        }
    }
}
