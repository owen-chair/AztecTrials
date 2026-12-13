using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// The two ends have one ground surface across the river, its shoulders and the woods.
// All distances below are in metres. The interior rows can be coarse. The boundary rows
// use every intersection of the original triangles, so the render and collision edges agree.
internal sealed partial class AztecJungleTerrain
{
    internal const float CampCut = 4.5f;
    const float ShelfZ = 717f;
    const float CampBack = -95f;
    internal static readonly float[] ForestDepths = { 10, 21, 29, 38, 51, 69, 91, 118 };
    internal float ApproachStart { get; private set; }
    internal static float CampStation(float s, float d = 0)
    {
        float curve = 1.3f * Mathf.Sin(d * .18f) + 2.7f * Ramp(10, 42, Mathf.Abs(d));
        return s - (9 - curve * Ramp(CampCut, 10, s)) * (1 - Ramp(10, 25, s));
    }
    float ShelfStation => path.Length + ShelfZ - (AztecJunglePath.ApronZ - 1);

    sealed class Section
    {
        readonly int axis;
        internal readonly Vertex[] points;
        internal float Min => points[0].p[axis];
        internal float Max => points[points.Length - 1].p[axis];
        internal Section(IEnumerable<Vertex> nodes, int axis)
        {
            this.axis = axis;
            points = nodes.OrderBy(v => v.p[axis]).GroupBy(v => Mathf.RoundToInt(v.p[axis] * 10000))
                .Select(g => g.OrderByDescending(v => v.p.y).First()).ToArray();
            if (points.Length < 2)
                throw new System.InvalidOperationException("The terrain cut misses the original river.");
        }
        internal Vertex At(float coordinate)
        {
            int lo = 0, hi = points.Length - 1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) / 2;
                if (coordinate < points[mid].p[axis]) hi = mid;
                else lo = mid;
            }
            return Vertex.Between(points[lo], points[hi], Mathf.InverseLerp(points[lo].p[axis], points[hi].p[axis], coordinate));
        }
    }

    // Query the upper surface of the original triangulation, including on overhanging
    // root banks. An actual source triangle supplies the texture and lightmap coordinates.
    internal sealed class GroundChart
    {
        const float Bin = 8;
        struct Face { public Vertex a, b, c; public float det; }
        readonly Dictionary<Vector2Int, List<Face>> bins = new Dictionary<Vector2Int, List<Face>>();
        static int Cell(float v) => Mathf.FloorToInt(v / Bin);
        internal GroundChart(IEnumerable<Source> parts)
        {
            foreach (var part in parts)
                for (int i = 0; i < part.indices.Length; i += 3)
                {
                    var a = part.v[part.indices[i]];
                    var b = part.v[part.indices[i + 1]];
                    var c = part.v[part.indices[i + 2]];
                    var ab = b.p - a.p;
                    var ac = c.p - a.p;
                    float det = ab.x * ac.z - ab.z * ac.x;
                    if (Mathf.Abs(det) < .000001f) continue;
                    var face = new Face { a = a, b = b, c = c, det = det };
                    var min = Vector3.Min(a.p, Vector3.Min(b.p, c.p));
                    var max = Vector3.Max(a.p, Vector3.Max(b.p, c.p));
                    for (int z = Cell(min.z); z <= Cell(max.z); z++)
                        for (int x = Cell(min.x); x <= Cell(max.x); x++)
                        {
                            var key = new Vector2Int(x, z);
                            if (!bins.TryGetValue(key, out var faces))
                                bins.Add(key, faces = new List<Face>());
                            faces.Add(face);
                        }
                }
        }
        internal bool Sample(float x, float z, out Vertex vertex)
        {
            vertex = default;
            if (!bins.TryGetValue(new Vector2Int(Cell(x), Cell(z)), out var faces)) return false;
            float top = float.NegativeInfinity;
            foreach (var f in faces)
            {
                float dx = x - f.a.p.x, dz = z - f.a.p.z;
                var ab = f.b.p - f.a.p;
                var ac = f.c.p - f.a.p;
                float u = (dx * ac.z - dz * ac.x) / f.det;
                float v = (ab.x * dz - ab.z * dx) / f.det;
                if (u < -.00001f || v < -.00001f || u + v > 1.00001f) continue;
                float y = f.a.p.y + u * ab.y + v * ac.y;
                if (y <= top) continue;
                top = y;
                float sum = u + v;
                vertex = Vertex.Between(f.a, Vertex.Between(f.b, f.c, sum > 0 ? v / sum : 0), sum);
            }
            return !float.IsNegativeInfinity(top);
        }
        // Each imported half of the river occupies a separate lightmap chart. For a
        // sample just outside a half, extend its edge illumination instead of sampling
        // the unused atlas between the halves.
        internal float Nearest(float x, float z, ref Vertex value)
        {
            if (Sample(x, z, out var inside)) { value = inside; return 0; }
            var p = new Vector2(x, z);
            var closest = value;
            float best = Bin * Bin;
            for (int j = Cell(z) - 1; j <= Cell(z) + 1; j++)
                for (int i = Cell(x) - 1; i <= Cell(x) + 1; i++)
                    if (bins.TryGetValue(new Vector2Int(i, j), out var faces))
                        foreach (var face in faces)
                        {
                            Test(face.a, face.b);
                            Test(face.b, face.c);
                            Test(face.c, face.a);
                        }
            value = closest;
            return Mathf.Sqrt(best);
            void Test(Vertex a, Vertex b)
            {
                var start = new Vector2(a.p.x, a.p.z);
                var dir = new Vector2(b.p.x, b.p.z) - start;
                float t = Mathf.Clamp01(Vector2.Dot(p - start, dir) / Mathf.Max(.000001f, dir.sqrMagnitude));
                float distance = (p - start - dir * t).sqrMagnitude;
                if (distance >= best) return;
                best = distance;
                closest = Vertex.Between(a, b, t);
            }
        }
    }

    GroundChart riverChart, shelfChart, firstChart, secondChart, finishedGround;
    internal bool GroundAt(Vector3 p, out float height)
    {
        if (finishedGround == null)
        {
            var reaches = new List<Source>();
            for (int i = 0; i < land.Length; i++)
            {
                var mesh = UnityEditor.AssetDatabase.LoadAssetAtPath<Mesh>(AztecJungleCourse.Folder + "River reach " + (i + 1) + ".asset");
                if (!mesh) throw new System.InvalidOperationException("Bake the river before fitting the bank trees.");
                reaches.Add(new Source(source[i].t, mesh));
            }
            finishedGround = new GroundChart(reaches);
        }
        bool found = finishedGround.Sample(p.x, p.z, out var hit);
        height = hit.p.y;
        return found;
    }
    Section camp, approach, shelf;
    AztecJunglePath.Reach last;
    void SurveyBanks()
    {
        last = path.reaches.Last();
        // Both cuts cross continuous bank tops, away from the folded lips of the source scan.
        const float approachX = -196f;
        ApproachStart = last.Along(approachX);
        var lower = source.Take(2).ToArray();
        camp = new Section(Intersections(source[0], path.reaches[0].from + CampCut), 2);
        approach = new Section(lower.SelectMany(m => Intersections(m, approachX)), 2);
        shelf = new Section(Intersections(source[3], ShelfZ, 2), 0);
        riverChart = new GroundChart(lower);
        firstChart = new GroundChart(new[] { source[0] });
        secondChart = new GroundChart(new[] { source[1] });
        shelfChart = new GroundChart(new[] { source[3] });
    }

    static float Ramp(float a, float b, float x) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, x));
    static float Variation(Vector3 p) => Mathf.PerlinNoise(.059f * p.x, .043f * p.z);
    static float SourceX(AztecJunglePath.Reach r, float s) =>
        Mathf.LerpUnclamped(r.from, r.to, (s - r.start) / (r.end - r.start));
    float Side(float s, float nativeX, float nativeZ) => (nativeZ - AztecJunglePath.Centre(nativeX)) * path.Width(s);

    float Woodland(float s, float d)
    {
        float noise = Mathf.PerlinNoise(.025f * s + 17, d * .035f + 123);
        float rise = Ramp(18, 58, Mathf.Abs(d));
        float y = 69.2f + path.Lift(s) + rise * (6.5f + 6.5f * noise)
            + Ramp(42, 98, Mathf.Abs(d)) * (3.5f + 9f * Mathf.PerlinNoise(s * .012f, 2.11f));
        var p = path.At(s, d, y);
        float skyline = AztecJunglePath.VistaCeiling(p, 4, false) - 6.8f;
        float valley = Ramp(631, 694, p.z) * (1 - Ramp(-325, -270, p.x));
        return Mathf.Lerp(Mathf.Min(y, skyline), Mathf.Min(y, skyline, 54 + 3 * noise), valley);
    }

    float CutEarth(float s, float d, Section section, float nativeX)
    {
        float edge = d < 0 ? section.Min : section.Max;
        float distance = Mathf.Abs(Side(s, nativeX, edge));
        int i = 1;
        while (i < ForestDepths.Length - 1 && ForestDepths[i] < distance) i++;
        // The dirt strip on each side of the cut passes through the end of the native
        // bank. Its two surrounding coarse forest vertices share that bank-top height.
        float dist = Mathf.Abs(d);
        float y = Woodland(s, d);
        float influence = Ramp(ForestDepths[Mathf.Max(0, i - 2)], ForestDepths[i - 1], dist)
            * (1 - Ramp(ForestDepths[i], ForestDepths[Mathf.Min(i + 1, ForestDepths.Length - 1)], dist));
        return Mathf.Lerp(y, section.At(edge).p.y + path.Lift(s), influence);
    }
    internal float ForestMeshHeight(float s, float d)
    {
        float baseY = Woodland(s, d);
        float campBlend = 1 - Ramp(CampCut, CampCut + 16, s);
        if (campBlend > 0)
            return Mathf.Lerp(baseY, CutEarth(CampCut, d, camp, camp.points[0].p.x), campBlend);
        float join = Ramp(ApproachStart - 17, ApproachStart, s);
        return join > 0 ? Mathf.Lerp(baseY, CutEarth(ApproachStart, d, approach, approach.points[0].p.x), join) : baseY;
    }
    internal float ForestHeight(float s, float d)
    {
        if (s < CampCut) return CampVertex(s, d).p.y;
        if (s > ApproachStart) return LookoutVertex(s, d).p.y;
        return ForestMeshHeight(s, d);
    }

    // At camp the native riverbed is a wide clearing. Start the woodland at its outer
    // rim so the forest floor cannot cut through the much lower ground beside the tents.
    internal void FitCampSkirt(float s, int side, float sectorEnd, float[] widths, float[] heights)
    {
        float fit = 1 - Ramp(sectorEnd - 20, sectorEnd, s);
        if (fit <= 0) return;
        float x = SourceX(path.reaches[0], s);
        var rim = new Section(Intersections(source[0], x), 2);
        var vertex = side < 0 ? rim.points[0] : rim.points[rim.points.Length - 1];
        float overlap = Ramp(CampCut, CampCut + 5, s);
        float distance = Mathf.Abs(Side(s, x, vertex.p.z)) - 1.2f * overlap;
        float start = widths[0];
        if (distance <= start) return;

        distance = Mathf.Lerp(start, distance, fit);
        int next = 1;
        while (next < widths.Length - 1 && widths[next] < distance + .5f) next++;
        float end = widths[next];
        distance = Mathf.Min(distance, end - .5f);
        float d = side * distance;
        var p = path.At(CampStation(s, d), d, 0);
        float ground = GroundAt(p, out var nativeHeight) ? nativeHeight : vertex.p.y + path.Lift(s);
        float innerY = Mathf.Lerp(heights[0], ground - .18f * overlap, fit);
        for (int i = 0; i < next; i++)
        {
            float t = Mathf.InverseLerp(start, end, widths[i]);
            widths[i] = Mathf.Lerp(distance, end, t);
            heights[i] = Mathf.Lerp(innerY, heights[next], t);
        }
    }

    // Outside a native chart the visible material is world-tiled leaf litter. Extend
    // the unused mud coordinates at their native metre scale as well (never a clamped UV strip).
    Vertex Extend(Vertex v, float x, float z)
    {
        var delta = new Vector2(x - v.p.x, z - v.p.z) / 300f;
        v.uv += delta;
        v.p.x = x;
        v.p.z = z;
        return v;
    }
    Vertex NativeBank(float s, float d)
    {
        float x = SourceX(last, s);
        float z = AztecJunglePath.Centre(x) + d / path.Width(s);
        if (riverChart.Sample(x, z, out var v)) return v;
        return Extend(approach.At(z), x, z);
    }
    Vertex AtCut(float s, float d, Section profile, AztecJunglePath.Reach reach)
    {
        float x = profile.points[0].p.x;
        float z = AztecJunglePath.Centre(x) + d / path.Width(s);
        var v = profile.At(z);
        bool outside = z < profile.Min - .0002f || z > profile.Max + .0002f;
        if (outside) v = Extend(v, x, z);
        v = Project(reach, v);
        v.p = path.At(CampStation(s, d), d, outside ? CutEarth(s, d, profile, x) : v.p.y);
        if (outside) { v.litter = 1; v.shade = Variation(v.p); }
        return v;
    }
    Vertex CampVertex(float s, float d)
    {
        var v = AtCut(CampCut, d, camp, path.reaches[0]);
        var p = path.At(CampStation(s, d), d, v.p.y);
        float beyond = CampCut - s;
        float rolling = 75.1f + 2.4f * Mathf.PerlinNoise(p.x * .035f, p.z * .035f)
            + 2 * Ramp(30, 76, beyond);
        p.y = Mathf.Lerp(p.y, rolling, Ramp(0, 18, beyond));
        v.p = p;
        // Continue the native chart behind the crest for the first few metres.
        v.uv.x -= beyond / 300;
        v.apronUv = v.uv;
        v.litter = Mathf.Max(v.litter, Ramp(0, 6.5f, beyond));
        v.shade = Variation(p) + 1.6f * (1 - Ramp(8, 40, beyond)) * (1 - Ramp(38, 62, Mathf.Abs(d)));
        return v;
    }
    // Turn the eastern arm of the old fork back into a continuous raised bank.
    // Its relief fades out before the untouched seam with the cliff climb.
    internal static float EastToe(float z) => Mathf.Lerp(-236, -246, Ramp(685, 723, z)) + 1.15f * Mathf.Sin((z - 678) * .19f);
    static float Ridge(float x, float z)
    {
        float d = x - EastToe(z);
        return Ramp(668, 695, z) * (1 - Ramp(718, 726, z))
             * Ramp(0, 5.8f, d) * (1 - Ramp(22, 40, d));
    }
    static Vertex ShelfBank(Vertex v)
    {
        float x = v.p.x, z = v.p.z;
        float ridge = Ridge(x, z);
        v.apronUv = v.uv;
        v.apronLight = v.lm;
        if (ridge <= 0) return v;
        v.p.y += 3.2f * ridge;
        var gradient = new Vector3(Ridge(x + .1f, z) - Ridge(x - .1f, z), 0,
            Ridge(x, z + .1f) - Ridge(x, z - .1f)) * 16;
        v.n = (v.n - v.n.y * gradient).normalized;
        v.litter = ridge * .88f;
        v.shade = Variation(v.p) + .9f * ridge;
        return v;
    }
    Vertex LookoutVertex(float s, float d)
    {
        var p = path.At(s, d, 0);
        float x = SourceX(last, s);
        float nativeZ = AztecJunglePath.Centre(x) + d / path.Width(s);
        bool found = riverChart.Sample(x, nativeZ, out var v);
        if (!found) v = Extend(approach.At(nativeZ), x, nativeZ);

        float outskirts = Ramp(21, 34, Mathf.Abs(d));
        float approachFade = Ramp(ApproachStart, ApproachStart + 12, s);
        float wild = found ? outskirts : 1;
        float up = Woodland(s, d);
        // Keep both roadside crests until the soil has risen to meet them farther out.
        if (Mathf.Abs(d) < 56)
            up = Mathf.Max(up, 75.0f + path.Lift(s) - .75f * Ramp(32, 55, Mathf.Abs(d)));
        float y = Mathf.Lerp(v.p.y + path.Lift(s), up, wild);
        var cut = AtCut(ApproachStart, d, approach, last);
        y = Mathf.Lerp(cut.p.y, y, approachFade);
        wild = Mathf.Lerp(cut.litter, wild, approachFade);

        var north = shelf.At(p.x);
        if (!shelfChart.Sample(p.x, p.z, out var native))
            native = Extend(north, p.x, p.z);
        float join = Ramp(ShelfStation - 39, ShelfStation, s);
        float northY = north.p.y;
        // Ease the woodland skirt down into the exposed western rock, with no hard shelf.
        if (p.x < shelf.Min)
            northY -= Mathf.Min(22, (shelf.Min - p.x) * .4f);
        y = Mathf.Lerp(y, northY, join);
        // End the former eastbound lane in a planted shoulder. Only the last metres
        // use the native plateau lightmap on that side; its discarded road cast is never extended.
        float east = Ramp(-236, -215, p.x);
        float ridge = Ridge(p.x, p.z);
        v.p = new Vector3(p.x, y + 3.2f * ridge, p.z);
        v.apronUv = native.uv;
        v.apronLight = native.lm;
        v.apronBlend = Ramp(ShelfStation - 13, ShelfStation, s);
        v.litter = wild * (1 - Mathf.Lerp(join, Ramp(ShelfStation - 6, ShelfStation, s), east));
        v.litter = Mathf.Max(v.litter, .88f * ridge);
        v.shade = Variation(v.p) + .9f * ridge;
        v.color = Color32.Lerp(v.color, native.color, v.apronBlend);
        if (s < ShelfStation - 17)
        {
            v.apronUv = v.uv;
            v.apronLight = v.lm;
            if (x > -142 && x < -109)
            {
                var a = v;
                var b = v;
                float da = firstChart.Nearest(x, nativeZ, ref a);
                float db = secondChart.Nearest(x, nativeZ, ref b);
                v.lm = a.lm;
                v.apronLight = b.lm;
                v.apronBlend = Ramp(-3, 3, da - db);
            }
        }
        return v;
    }

    sealed class Station
    {
        internal readonly List<Vertex> vertices = new List<Vertex>();
        internal readonly List<float> widths = new List<float>();
        internal readonly List<Vector3> normals = new List<Vector3>();
        internal bool native;
        internal void Add(float d, Vertex v)
        {
            widths.Add(d);
            vertices.Add(v);
            normals.Add(Vector3.zero);
        }
    }
    struct Corner
    {
        internal Station row;
        internal int at;
        internal Corner(Station row, int at) { this.row = row; this.at = at; }
        internal Vertex Value => row.vertices[at];
    }
    static void Loft(Surface dst, List<Station> rows)
    {
        var faces = new List<Corner>();
        void Triangle(Corner a, Corner b, Corner c)
        {
            var n = Vector3.Cross(b.Value.p - a.Value.p, c.Value.p - a.Value.p);
            if (n.y <= 0 || n.sqrMagnitude < 1e-12f)
                throw new System.InvalidOperationException("Folded river bank at " + a.Value.p);
            faces.Add(a);
            faces.Add(b);
            faces.Add(c);
            a.row.normals[a.at] += n;
            b.row.normals[b.at] += n;
            c.row.normals[c.at] += n;
        }
        for (int k = 1; k < rows.Count; k++)
        {
            var a = rows[k - 1];
            var b = rows[k];
            int i = 0, j = 0;
            while (i + 1 < a.vertices.Count || j + 1 < b.vertices.Count)
            {
                if (j + 1 == b.vertices.Count || (i + 1 < a.vertices.Count && a.widths[i + 1] <= b.widths[j + 1]))
                {
                    Triangle(new Corner(a, i), new Corner(a, i + 1), new Corner(b, j));
                    i++;
                }
                else
                {
                    Triangle(new Corner(a, i), new Corner(b, j + 1), new Corner(b, j));
                    j++;
                }
            }
        }
        foreach (var row in rows.Where(r => !r.native))
            for (int i = 0; i < row.vertices.Count; i++)
            {
                var v = row.vertices[i];
                v.n = row.normals[i].normalized;
                row.vertices[i] = v;
            }
        for (int i = 0; i < faces.Count; i += 3)
            dst.Add(faces[i].Value, faces[i + 1].Value, faces[i + 2].Value);
    }
    Station CutRow(float s, Section profile, AztecJunglePath.Reach reach)
    {
        float x = profile.points[0].p.x;
        float left = Side(s, x, profile.Min), right = Side(s, x, profile.Max);
        var widths = ForestDepths.SelectMany(d => new[] { -d, d }).Where(d => d < left || d > right)
            .Concat(profile.points.Select(v => Side(s, x, v.p.z))).OrderBy(d => d);
        var row = new Station { native = true };
        foreach (float d in widths) row.Add(d, AtCut(s, d, profile, reach));
        return row;
    }
    static IEnumerable<float> Widths(float min, float max)
    {
        yield return min;
        for (int d = -156; d < 157; d++)
            if (d > min + .25f && d < max - .25f && d % (Mathf.Abs(d) < 25 ? 2 : Mathf.Abs(d) < 42 ? 3 : 8) == 0)
                yield return d;
        yield return max;
    }
    void BuildCampBank()
    {
        var rows = new List<Station>();
        foreach (float s in new[] { CampBack, -72, -53, -38, -25, -16, -10, -6, -3, 0, 2.5f })
        {
            var row = new Station();
            foreach (float d in Widths(-118, 118)) row.Add(d, CampVertex(s, d));
            rows.Add(row);
        }
        rows.Add(CutRow(CampCut, camp, path.reaches[0]));
        Loft(land[0], rows);
    }
    void BuildLookout()
    {
        var rows = new List<Station> { CutRow(ApproachStart, approach, last) };
        int count = Mathf.CeilToInt((ShelfStation - ApproachStart) / 2.5f);
        for (int k = 1; k < count; k++)
        {
            float s = Mathf.Lerp(ApproachStart, ShelfStation, (float)k / count);
            float edge = Ramp(ShelfStation - 56, ShelfStation, s);
            float centreX = path.At(s, 0, 0).x;
            float min = Mathf.Lerp(-118, centreX - shelf.Max, edge);
            float max = Mathf.Lerp(118, centreX - shelf.Min, edge);
            var row = new Station();
            foreach (float d in Widths(min, max)) row.Add(d, LookoutVertex(s, d));
            rows.Add(row);
        }
        var north = new Station { native = true };
        float axis = path.At(ShelfStation, 0, 0).x;
        foreach (var original in shelf.points.Reverse())
        {
            var v = ShelfBank(original);
            v.apronBlend = 1;
            north.Add(axis - v.p.x, v);
        }
        rows.Add(north);
        Loft(land[3], rows);
    }
}

