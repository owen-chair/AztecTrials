using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Authoring only. The four river reaches and the original hill share one height
// profile so UV splits, material borders and collider boundaries agree.
internal sealed partial class AztecJungleTerrain
{
    const string ClimbMesh = "Hill climb";
    internal static string DriveMeshName(int part) => part == 5 ? ClimbMesh : "River reach " + part;

    // Earth rises to the surveyed outlet at the foot of each rock wall. The
    // small fall points along the way out, with a feather into the existing dirt.
    readonly struct ShoulderRamp
    {
        readonly Vector2 centre, halfSize, slope;
        readonly float outletHeight;

        internal ShoulderRamp(float x, float z, float halfWidth, float halfDepth,
            float outletHeight, float slopeX, float slopeZ)
        {
            centre = new Vector2(x, z);
            halfSize = new Vector2(halfWidth, halfDepth);
            slope = new Vector2(slopeX, slopeZ);
            this.outletHeight = outletHeight;
        }

        internal float Lift(Vector3 p)
        {
            var offset = new Vector2(p.x, p.z) - centre;
            var outside = new Vector2(Mathf.Max(0, Mathf.Abs(offset.x) - halfSize.x),
                                      Mathf.Max(0, Mathf.Abs(offset.y) - halfSize.y));
            const float feather = 6.5f;
            if (outside.sqrMagnitude >= feather * feather) return 0;
            float rise = outletHeight + Vector2.Dot(slope, offset) - p.y;
            return Mathf.Clamp(rise, 0, 5.4f) * (1 - Ramp(0, feather, outside.magnitude));
        }
    }

    static readonly ShoulderRamp[] hillExits = {
        new ShoulderRamp(-244.5f, 790,   7.5f, 4,     80.45f,  .019f,  .073f),
        new ShoulderRamp(-240.5f, 798.5f,4.5f, 2.5f,  69.5f,  -.062f, -.029f),
        new ShoulderRamp(-207.5f, 787,   8.5f, 7,     87.9f,  -.044f, -.052f),
        new ShoulderRamp(-199,    779.5f,2,    1.5f,  89.7f,   .04f,  -.035f),
        new ShoulderRamp(-195.5f, 740.5f,4.5f, 3.5f,  80.6f,   .065f, -.027f),
        new ShoulderRamp(-135,    805.5f,7,   10.5f, 106.3f,  -.031f, -.063f),
        new ShoulderRamp(-123.5f, 797.5f,4.5f, 4.5f, 112f,    -.027f, -.065f),
        new ShoulderRamp(-103.5f, 743,   3.5f, 1,    100.2f,   .045f, -.045f),
        new ShoulderRamp(-91,     743,   2,    1,    100.2f,   .04f,  -.035f),
        new ShoulderRamp(-89,     747,   4,    2,    105.8f,   .042f, -.065f),
        new ShoulderRamp(-77,     808,   2.5f, 4,    124.6f,  -.04f,  -.045f),
        new ShoulderRamp(-75.5f,  744,   2.5f, 1,    111f,     .04f,  -.035f)
    };

    static float FillHillHollows(ref Vector3 vertex)
    {
        float rise = 0;
        foreach (var exit in hillExits) rise = Mathf.Max(rise, exit.Lift(vertex));
        vertex.y += rise;
        return Ramp(0, .18f, rise);
    }

    // Follow the dirt between the cliff and the boulders, then run out onto
    // the original zipline landing. Coordinates are world X/Z in metres.
    internal static readonly Vector2[] ClimbCentreline = {
        new Vector2(-251,713), new Vector2(-258,726), new Vector2(-262,738),
        new Vector2(-256,747), new Vector2(-235,752), new Vector2(-225,762),
        new Vector2(-202,767), new Vector2(-150,767), new Vector2(-141,775),
        new Vector2(-86,775), new Vector2(-75,783), new Vector2(-65,784),
        new Vector2(-54,795), new Vector2(-35,799), new Vector2(-29,850)
    };

    sealed class DrivingProfile
    {
        const float Step = 2f, Cell = 24f, HillShoulder = 42f;
        static readonly Vector2[] hillAxes = {
            Vector2.right, new Vector2(.8660254f,.5f), new Vector2(.5f,.8660254f),
            Vector2.up, new Vector2(-.5f,.8660254f), new Vector2(-.8660254f,.5f)
        };
        static readonly float[] hillRadii = { 4f, 8f, 13f };
        readonly List<Vector2> centre = new List<Vector2>();
        readonly Dictionary<Vector2Int, List<int>> segments = new Dictionary<Vector2Int, List<int>>();
        readonly float[] along, height, camber;
        readonly float hillStart;
        readonly GroundChart ground;
        static Vector2 XZ(Vector3 v) => new Vector2(v.x, v.z);
        static int Bin(float v) => Mathf.FloorToInt(v / Cell);

        internal DrivingProfile(AztecJunglePath path, GroundChart ground)
        {
            this.ground = ground;
            for (float s = 0; s < path.Length; s += Step) centre.Add(XZ(path.At(s, 0, 0)));
            if (Vector2.Distance(centre[centre.Count - 1], XZ(path.At(path.Length, 0, 0))) > .01f)
                centre.Add(XZ(path.At(path.Length, 0, 0)));
            int joint = centre.Count - 1;
            foreach (var knot in ClimbCentreline)
            {
                var start = centre[centre.Count - 1];
                int steps = Mathf.CeilToInt(Vector2.Distance(start, knot) / Step);
                for (int j = 1; j <= steps; j++) centre.Add(Vector2.Lerp(start, knot, (float)j / steps));
            }
            // Round the survey corners so the crossfall turns progressively.
            var surveyed = centre.ToArray();
            for (int i = joint; i < centre.Count - 2; i++)
                centre[i] = (surveyed[i - 2] + 2 * surveyed[i - 1] + 3 * surveyed[i] + 2 * surveyed[i + 1] + surveyed[i + 2]) / 9f;

            along = new float[centre.Count];
            height = new float[centre.Count];
            camber = new float[centre.Count];
            var bed = new float[centre.Count];
            var bank = new float[centre.Count];
            var samples = new float[5];
            for (int i = 0; i < centre.Count; i++)
            {
                if (i > 0)
                {
                    along[i] = along[i - 1] + Vector2.Distance(centre[i - 1], centre[i]);
                    IndexSegment(i - 1, i >= joint ? HillShoulder : 15f);
                }
                var direction = (centre[Mathf.Min(i + 1, centre.Count - 1)] - centre[Mathf.Max(0, i - 1)]).normalized;
                var across = new Vector2(-direction.y, direction.x);
                int count = 0;
                float first = 0, last = 0, firstD = 0, lastD = 0;
                for (int d = -4; d <= 4; d += 2)
                {
                    var p = centre[i] + d * across;
                    if (!ground.Sample(p.x, p.y, out var v)) continue;
                    if (count == 0)
                    {
                        first = v.p.y;
                        firstD = d;
                    }
                    last = v.p.y;
                    lastD = d;
                    samples[count++] = last;
                }
                if (count == 0) throw new InvalidOperationException("Driving line misses the ground at " + centre[i]);
                Array.Sort(samples, 0, count);
                bed[i] = samples[count / 2];
                float limit = i < joint ? .085f : .15f;
                bank[i] = Mathf.Clamp((last - first) / Mathf.Max(1, lastD - firstD), -limit, limit);
            }
            hillStart = along[joint];
            for (int i = 0; i < centre.Count; i++)
            {
                // Keep the broad relief and a little of the shorter washboard.
                // A single deep rut under a wheel cannot pull the whole road down.
                height[i] = Mathf.Lerp(Filtered(bed, i, 8f), Filtered(bed, i, 2.8f), .16f);
                camber[i] = Filtered(bank, i, 7f);
            }
        }
        void IndexSegment(int i, float reach)
        {
            var low = Vector2.Min(centre[i], centre[i + 1]) - Vector2.one * reach;
            var high = Vector2.Max(centre[i], centre[i + 1]) + Vector2.one * reach;
            for (int x = Bin(low.x); x <= Bin(high.x); x++)
                for (int z = Bin(low.y); z <= Bin(high.y); z++)
                {
                    var key = new Vector2Int(x, z);
                    if (!segments.TryGetValue(key, out var list))
                    {
                        list = new List<int>();
                        segments.Add(key, list);
                    }
                    list.Add(i);
                }
        }
        float Filtered(float[] values, int i, float metres)
        {
            int radius = Mathf.CeilToInt(3 * metres / Step) + 2;
            float sum = 0, total = 0;
            for (int j = Mathf.Max(0, i - radius); j <= Mathf.Min(centre.Count - 1, i + radius); j++)
            {
                float dx = (along[j] - along[i]) / metres;
                float w = Mathf.Exp(-.5f * dx * dx);
                sum += w * values[j];
                total += w;
            }
            return sum / total;
        }

        float HillHeight(Vector2 p, float original)
        {
            // Opposite samples reproduce a constant uphill grade exactly. Round off
            // successive rock shelves in every direction, including between bends.
            // In a hollow, the higher surrounding ground contributes a little more.
            float correction = 0, weights = 1;
            foreach (float radius in hillRadii)
                foreach (var axis in hillAxes)
                {
                    var offset = radius * axis;
                    if (!ground.Sample(p.x + offset.x, p.y + offset.y, out var a) ||
                        !ground.Sample(p.x - offset.x, p.y - offset.y, out var b)) continue;
                    float rise = (a.p.y + b.p.y) * .5f - original;
                    float grade = Mathf.Abs(a.p.y - b.p.y) / (2 * radius);
                    // A sample across the cliff edge cannot drag the road off the shelf.
                    float w = (1 - Ramp(.78f, 1.45f, grade)) * (1 - Ramp(4, 9, Mathf.Abs(rise)));
                    correction += w * (rise + .18f * Mathf.Max(0, rise));
                    weights += w;
                }
            return original + correction / weights;
        }

        internal float Grade(ref Vector3 vertex)
        {
            var p = XZ(vertex);
            if (!segments.TryGetValue(new Vector2Int(Bin(p.x), Bin(p.y)), out var nearby)) return 0;
            float best = HillShoulder * HillShoulder, across = 0, fraction = 0;
            int index = -1;
            foreach (int j in nearby)
            {
                var edge = centre[j + 1] - centre[j];
                float t = Mathf.Clamp01(Vector2.Dot(p - centre[j], edge) / edge.sqrMagnitude);
                var delta = p - (centre[j] + edge * t);
                if (delta.sqrMagnitude >= best) continue;
                best = delta.sqrMagnitude;
                index = j;
                fraction = t;
                across = (edge.x * delta.y - edge.y * delta.x) / edge.magnitude;
            }
            if (index < 0) return 0;
            float s = Mathf.Lerp(along[index], along[index + 1], fraction);
            float hill = Ramp(hillStart + 34, hillStart + 75, s);
            float end = along[along.Length - 1], distance = Mathf.Sqrt(best);
            float fit = Ramp(39, 57, s) * (1 - Ramp(end - 15, end - 3, s))
                * (1 - Ramp(Mathf.Lerp(8, 22, hill), Mathf.Lerp(15, HillShoulder, hill), distance));
            if (fit <= 0) return 0;
            float y = Mathf.Lerp(height[index], height[index + 1], fraction)
                + across * Mathf.Lerp(camber[index], camber[index + 1], fraction);
            // A shallow trough and a few centimetres of irregular dirt remain in the wheel tracks.
            y += (1 - hill) * .0014f * Mathf.Min(across * across, 64);
            if (hill > 0)
            {
                float hillside = HillHeight(p, vertex.y);
                // Fill the wider shoulders. Keep the outer rock supports at their
                // authored height where grading would otherwise cut into them.
                if (hillside < vertex.y)
                    hillside = Mathf.Lerp(hillside, vertex.y, Ramp(12, 28, distance));
                y = Mathf.Lerp(y, hillside, hill);
            }
            y += .16f * (Mathf.PerlinNoise(p.x * .11f, p.y * .11f) - .5f);
            float excess = vertex.y - y;
            // Leave the overhanging bank lips and the exposed cliff faces intact.
            fit *= 1 - Ramp(7.5f, 11.5f, distance) * (1 - hill) * Ramp(1.7f, 3.5f, excess);
            vertex.y = Mathf.Lerp(vertex.y, y, fit);
            return fit;
        }
    }

    void BakeDrivingSurface()
    {
        var meshes = land.Select((strip, i) => strip.Mesh(DriveMeshName(i + 1))).ToList();
        var climb = UnityEngine.Object.Instantiate(source[4].mesh);
        climb.name = ClimbMesh;
        meshes.Add(climb);
        var originals = meshes.Select((mesh, i) => new Source(source[i].t, mesh)).ToArray();
        var profile = new DrivingProfile(path, new GroundChart(originals));
        var normalSums = new Dictionary<Vector3Int, Vector3>();
        var blend = new float[meshes.Count][];
        Vector3Int SeamKey(Vector3 p) => Vector3Int.RoundToInt(500 * p);
        for (int k = 0; k < meshes.Count; k++)
        {
            var src = originals[k];
            var mesh = meshes[k];
            var local = mesh.vertices;
            var graded = new Vector3[local.Length];
            blend[k] = new float[local.Length];
            for (int i = 0; i < local.Length; i++)
            {
                graded[i] = src.v[i].p;
                blend[k][i] = profile.Grade(ref graded[i]);
                if (k == 4) blend[k][i] = Mathf.Max(blend[k][i], FillHillHollows(ref graded[i]));
                if (blend[k][i] > 0) local[i] = src.t.InverseTransformPoint(graded[i]);
            }
            mesh.vertices = local;
            mesh.RecalculateBounds();
            for (int j = 0; j < src.indices.Length; j += 3)
            {
                int a = src.indices[j], b = src.indices[j + 1], c = src.indices[j + 2];
                if (blend[k][a] + blend[k][b] + blend[k][c] <= 0) continue;
                var faceNormal = Vector3.Cross(graded[b] - graded[a], graded[c] - graded[a]);
                var originalNormal = Vector3.Cross(src.v[b].p - src.v[a].p, src.v[c].p - src.v[a].p);
                if (Vector3.Dot(originalNormal, src.v[a].n + src.v[b].n + src.v[c].n) < 0)
                    faceNormal = -faceNormal;
                for (int v = j; v < j + 3; v++)
                {
                    var key = SeamKey(src.v[src.indices[v]].p);
                    normalSums.TryGetValue(key, out var sum);
                    normalSums[key] = sum + faceNormal;
                }
            }
        }
        // Average in world space so split lightmap vertices and adjoining reaches
        // get the same shading despite their different local transforms.
        for (int k = 0; k < meshes.Count; k++)
        {
            var mesh = meshes[k];
            var src = originals[k];
            var normals = mesh.normals;
            var tangents = mesh.tangents;
            var toLocal = src.t.localToWorldMatrix.transpose;
            for (int i = 0; i < normals.Length; i++)
            {
                if (blend[k][i] <= 0 || !normalSums.TryGetValue(SeamKey(src.v[i].p), out var n) || n.sqrMagnitude < 1e-10f) continue;
                var world = Vector3.Lerp(src.v[i].n, n.normalized, blend[k][i]).normalized;
                normals[i] = toLocal.MultiplyVector(world).normalized;
                if (tangents.Length != normals.Length) continue;
                Vector3 tangent = Vector3.ProjectOnPlane((Vector3)tangents[i], normals[i]).normalized;
                if (tangent.sqrMagnitude > .5f) tangents[i] = new Vector4(tangent.x, tangent.y, tangent.z, tangents[i].w);
            }
            mesh.normals = normals;
            if (tangents.Length > 0) mesh.tangents = tangents;
            AztecJungleCourse.SaveMesh(mesh);
        }
    }
}

