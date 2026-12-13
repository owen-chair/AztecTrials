using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEngine.Rendering;

internal sealed partial class AztecJungleTerrain
{
    internal struct Vertex
    {
        public Vector3 p, n;
        public Vector2 uv, lm, apronUv, apronLight; public float apronBlend, litter, shade;
        public Color32 color;
        public static Vertex Between(Vertex a, Vertex b, float t) => new Vertex
        {
            p = Vector3.Lerp(a.p, b.p, t),
            n = Vector3.Lerp(a.n, b.n, t).normalized,
            uv = Vector2.Lerp(a.uv, b.uv, t),
            lm = Vector2.Lerp(a.lm, b.lm, t),
            color = Color32.Lerp(a.color, b.color, t),
            apronUv = Vector2.Lerp(a.apronUv, b.apronUv, t),
            apronLight = Vector2.Lerp(a.apronLight, b.apronLight, t),
            apronBlend = Mathf.Lerp(a.apronBlend, b.apronBlend, t),
            litter = Mathf.Lerp(a.litter, b.litter, t), shade = Mathf.Lerp(a.shade, b.shade, t)
        };
    }
    internal sealed class Source
    {
        public Vertex[] v; public int[] indices;
        public readonly Mesh mesh;
        public Transform t; public Vector4 st;
        public Source(Transform t, int number) : this(t, AssetDatabase.LoadAllAssetsAtPath(
            "Assets/Models/azec/lower terrain/split/split" + number + ".fbx").OfType<Mesh>().Single()) { }
        public Source(Transform t, Mesh mesh)
        {
            this.mesh = mesh;
            this.t = t;
            st = t.GetComponent<Renderer>().lightmapScaleOffset;
            // Keep the legacy chart channels well-defined on a freshly placed, unbaked road.
            if (Mathf.Abs(st.x) < 1e-6f || Mathf.Abs(st.y) < 1e-6f) st = new Vector4(1, 1, 0, 0);
            var pts = mesh.vertices;
            var uv = mesh.uv;
            var lm = mesh.uv2;
            var norms = mesh.normals;
            var col = mesh.colors32;
            var normalMatrix = t.localToWorldMatrix.inverse.transpose;
            v = new Vertex[pts.Length];
            indices = mesh.triangles;
            for (int i = 0; i < v.Length; i++)
            {
                Vector2 baseUV = uv.Length == v.Length ? uv[i] : Vector2.zero;
                Vector2 chart = lm.Length == v.Length ? lm[i] : baseUV;
                v[i] = new Vertex
                {
                    p = t.TransformPoint(pts[i]),
                    n = norms.Length == v.Length ? normalMatrix.MultiplyVector(norms[i]).normalized : Vector3.up,
                    uv = baseUV,
                    lm = new Vector2(chart.x * st.x + st.z, chart.y * st.y + st.w),
                    color = col.Length == v.Length ? col[i] : (Color32)Color.white
                };
            }
        }
    }
    sealed class Surface
    {
        readonly List<Vector3> positions = new List<Vector3>(), normals = new List<Vector3>();
        readonly List<Vector2> texture = new List<Vector2>(), lightmap = new List<Vector2>();
        readonly List<Color32> colors = new List<Color32>(); readonly List<int> tris = new List<int>();
        readonly Dictionary<Vertex, int> map = new Dictionary<Vertex, int>();
        readonly List<Vector4> apronUV = new List<Vector4>();
        readonly List<Vector3> apronLight = new List<Vector3>();
        readonly List<int> transition = new List<int>();
        readonly Source target;
        public Surface(Source dest)
        {
            target = dest;
        }
        int Index(Vertex v)
        {
            if (map.TryGetValue(v, out var i))
                return i;
            i = positions.Count;
            map.Add(v, i);
            positions.Add(target.t.InverseTransformPoint(v.p));
            normals.Add(target.t.localToWorldMatrix.transpose.MultiplyVector(v.n).normalized);
            texture.Add(v.uv);
            lightmap.Add(new Vector2((v.lm.x - target.st.z) / target.st.x, (v.lm.y - target.st.w) / target.st.y));
            colors.Add(v.color);
            apronUV.Add(new Vector4(v.apronUv.x, v.apronUv.y, v.litter, v.shade));
            apronLight.Add(new Vector3((v.apronLight.x - target.st.z) / target.st.x,
                (v.apronLight.y - target.st.w) / target.st.y, v.apronBlend));
            return i;
        }
        public void Add(Vertex a, Vertex b, Vertex c)
        {
            if (Vector3.Cross(b.p - a.p, c.p - a.p).sqrMagnitude < 1e-10f)
                return;
            var face = a.apronBlend > 0 || b.apronBlend > 0 || c.apronBlend > 0 || a.litter > 0 || b.litter > 0 || c.litter > 0 ? transition : tris;
            face.Add(Index(a));
            face.Add(Index(b));
            face.Add(Index(c));
        }
        public Mesh Mesh(string name)
        {
            var m = new Mesh { name = name, indexFormat = positions.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(positions);
            m.SetNormals(normals);
            m.SetUVs(0, texture);
            m.SetUVs(1, lightmap);
            m.SetColors(colors);
            m.subMeshCount = transition.Count == 0 ? 1 : 2;
            m.SetTriangles(tris, 0);
            if (transition.Count > 0)
            {
                m.SetUVs(2, apronUV);
                m.SetUVs(3, apronLight);
                m.SetTriangles(transition, 1);
            }
            return m;
        }
    }
    readonly AztecJunglePath path;
    readonly Source[] source;
    readonly Surface[] land;
    internal AztecJungleTerrain(Transform hill, AztecJunglePath path)
    {
        this.path = path;
        source = Enumerable.Range(1, 5).Select(i => new Source(hill.Find("split" + i + "_1"), i)).ToArray();
        land = source.Take(4).Select(s => new Surface(s)).ToArray();
        SurveyBanks();
    }
    static IEnumerable<Vertex> Intersections(Source source, float x, int axis = 0)
    {
        var v = source.v;
        var ids = source.indices;
        for (int i = 0; i < ids.Length; i += 3)
            for (int j = 0; j < 3; j++)
            {
                var a = v[ids[i + j]];
                var b = v[ids[i + (j + 1) % 3]];
                if ((a.p[axis] < x) == (b.p[axis] < x))
                    continue;
                var node = Vertex.Between(a, b, (x - a.p[axis]) / (b.p[axis] - a.p[axis]));
                node.p[axis] = x;
                yield return node;
            }
    }
    static List<Vertex> Clip(List<Vertex> polygon, int axis, float limit, bool greater)
    {
        var result = new List<Vertex>(5);
        if (polygon.Count == 0)
            return result;
        var a = polygon[polygon.Count - 1];
        bool inside = (a.p[axis] >= limit) == greater;
        foreach (var b in polygon)
        {
            bool next = (b.p[axis] >= limit) == greater;
            if (next != inside)
            {
                var p = Vertex.Between(a, b, (limit - a.p[axis]) / (b.p[axis] - a.p[axis]));
                p.p[axis] = limit;
                result.Add(p);
            }
            if (next)
                result.Add(b);
            a = b;
            inside = next;
        }
        return result;
    }
    Vector3 MapBank(AztecJunglePath.Reach reach, Vector3 p)
    {
        float s = reach.Along(p.x);
        float side = (p.z - AztecJunglePath.Centre(p.x)) * path.Width(s);
        return path.At(CampStation(s, side), side, p.y + path.Lift(s));
    }
    internal Vector3 Project(AztecJunglePath.Reach reach, Vector3 p)
    {
        float s = reach.Along(p.x);
        var q = MapBank(reach, p);
        if (s > ApproachStart)
        {
            float side = (p.z - AztecJunglePath.Centre(p.x)) * path.Width(s);
            var surface = LookoutVertex(s, side);
            var native = NativeBank(s, side);
            q.y = surface.p.y + p.y - native.p.y;
        }
        return q;
    }
    Vertex Project(AztecJunglePath.Reach reach, Vertex v)
    {
        float s = reach.Along(v.p.x);
        v.p = MapBank(reach, v.p);
        if (reach.to < reach.from)
            v.n.x = -v.n.x;
        v.n = path.Rotation(s) * v.n;
        v.apronUv = v.uv;
        v.apronLight = v.lm;
        if (s < 24)
        {
            float side = Vector3.Distance(path.At(CampStation(s), 0, v.p.y), v.p);
            float mouth = (1 - Ramp(14, 24, s)) * (1 - Ramp(38, 62, side));
            v.litter = .74f * mouth * Ramp(70.8f, 74.75f, v.p.y);
            v.shade = Variation(v.p) + 1.6f * mouth;
        }
        return v;
    }
    static void Fan(Surface target, List<Vertex> q, bool reverse)
    {
        for (int i = 2; i < q.Count; i++)
            if (reverse)
                target.Add(q[0], q[i], q[i - 1]);
            else
                target.Add(q[0], q[i - 1], q[i]);
    }
    internal void Bake()
    {
        foreach (var reach in path.reaches)
        {
            for (int part = 0; part < 4; part++)
            {
                float s0 = Mathf.Max(reach.start, part * path.Length / 4), s1 = Mathf.Min(reach.end, (part + 1) * path.Length / 4);
                s0 = Mathf.Max(s0, CampCut);
                s1 = Mathf.Min(s1, ApproachStart);
                if (s1 <= s0 + .001f)
                    continue;
                float a = Mathf.Lerp(reach.from, reach.to, Mathf.InverseLerp(reach.start, reach.end, s0));
                float b = Mathf.Lerp(reach.from, reach.to, Mathf.InverseLerp(reach.start, reach.end, s1));
                foreach (var src in source.Take(2))
                {
                    for (int j = 0; j < src.indices.Length; j += 3)
                    {
                        var q = new List<Vertex> { src.v[src.indices[j]], src.v[src.indices[j + 1]], src.v[src.indices[j + 2]] };
                        q = Clip(Clip(q, 0, Mathf.Min(a, b), true), 0, Mathf.Max(a, b), false);
                        for (int k = 0; k < q.Count; k++)
                            q[k] = Project(reach, q[k]);
                        Fan(land[part], q, reach.to < reach.from);
                    }
                }
            }
        }
        BuildCampBank();
        BuildLookout();
        var shelf = source[3];
        for (int j = 0; j < shelf.indices.Length; j += 3)
        {
            var q = new List<Vertex> { shelf.v[shelf.indices[j]], shelf.v[shelf.indices[j + 1]], shelf.v[shelf.indices[j + 2]] };
            var above = Clip(q, 2, ShelfZ, true);
            for (int k = 0; k < above.Count; k++) above[k] = ShelfBank(above[k]);
            Fan(land[3], above, false);
        }
        BakeDrivingSurface();
        finishedGround = null;
    }
}
