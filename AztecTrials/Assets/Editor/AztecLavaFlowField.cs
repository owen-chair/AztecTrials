using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Editor-only, horizontal finite-volume flow through the exposed part of the lava mesh.
internal sealed class AztecLavaFlowField
{
    internal readonly int Width, Height;
    internal readonly Vector2 Min, Size;
    internal readonly Color32[] Flow, Coordinates;
    internal Vector2 ChartSize { get; private set; }
    internal string Report { get; private set; }

    readonly float dx, dz;
    readonly bool[] wet;
    readonly int[] steps;

    struct Shore
    {
        public Vector2 start, edge;
        public float invLengthSquared;
    }

    static Vector2 XZ(Vector3 p) => new Vector2(p.x, p.z);
    Vector2 Point(int i) => Min + new Vector2((i % Width + .5f) * dx, (i / Width + .5f) * dz);
    static Vector3[] WorldVertices(MeshFilter f)
    {
        var vertices = f.sharedMesh.vertices;
        var matrix = f.transform.localToWorldMatrix;
        for (int i = 0; i < vertices.Length; i++) vertices[i] = matrix.MultiplyPoint3x4(vertices[i]);
        return vertices;
    }

    internal AztecLavaFlowField(MeshFilter liquid, MeshFilter shell, MeshFilter midrock, Vector3 inlet, Vector3 outlet)
    {
        var vertices = WorldVertices(liquid);
        var bounds = new Bounds(vertices[0], Vector3.zero);
        foreach (var p in vertices) bounds.Encapsulate(p);
        if (bounds.size.y > .1f) throw new InvalidOperationException("Cave lava requires a level liquid surface.");
        Min = XZ(bounds.min) - Vector2.one * 3f;
        Size = XZ(bounds.size) + Vector2.one * 6f;
        Width = Size.x >= Size.y ? 512 : Mathf.Max(16, Mathf.ClosestPowerOfTwo(Mathf.RoundToInt(512 * Size.x / Size.y)));
        Height = Size.y >= Size.x ? 512 : Mathf.Max(16, Mathf.ClosestPowerOfTwo(Mathf.RoundToInt(512 * Size.y / Size.x)));
        dx = Size.x / Width;
        dz = Size.y / Height;
        wet = new bool[Width * Height];
        steps = new[] { -1, 1, -Width, Width };
        Flow = new Color32[wet.Length];
        Coordinates = new Color32[wet.Length];

        RasterLiquid(vertices, liquid.sharedMesh.triangles);
        var island = CutShore(midrock, bounds.center.y);
        ClipToShore(CutShore(shell, bounds.center.y), true);
        ClipToShore(island, false);
        BuildCurrent(XZ(inlet), XZ(outlet), island);
    }

    static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
    void RasterLiquid(Vector3[] verts, int[] indices)
    {
        for (int t = 0; t < indices.Length; t += 3)
        {
            var a = XZ(verts[indices[t]]);
            var b = XZ(verts[indices[t + 1]]);
            var c = XZ(verts[indices[t + 2]]);
            float area = Cross(b - a, c - a);
            if (Mathf.Abs(area) < 1e-7f) continue;
            var lo = Vector2.Min(a, Vector2.Min(b, c)) - Min;
            var hi = Vector2.Max(a, Vector2.Max(b, c)) - Min;
            int left = Mathf.Max(1, Mathf.FloorToInt(lo.x / dx)), right = Mathf.Min(Width - 2, Mathf.CeilToInt(hi.x / dx));
            int bottom = Mathf.Max(1, Mathf.FloorToInt(lo.y / dz)), top = Mathf.Min(Height - 2, Mathf.CeilToInt(hi.y / dz));
            for (int z = bottom; z <= top; z++)
            for (int x = left; x <= right; x++)
            {
                int i = z * Width + x;
                var p = Point(i);
                if (Cross(b - a, p - a) * area >= 0 && Cross(c - b, p - b) * area >= 0 && Cross(a - c, p - c) * area >= 0)
                    wet[i] = true;
            }
        }
    }

    static List<Shore> CutShore(MeshFilter rock, float height)
    {
        var vertices = WorldVertices(rock);
        var triangles = rock.sharedMesh.triangles;
        var cuts = new List<Shore>();
        var ends = new Vector2[2];
        for (int t = 0; t < triangles.Length; t += 3)
        {
            int count = 0;
            for (int k = 0; k < 3; k++)
            {
                var a = vertices[triangles[t + k]];
                var b = vertices[triangles[t + (k + 1) % 3]];
                if ((a.y > height) == (b.y > height)) continue;
                ends[count++] = XZ(Vector3.LerpUnclamped(a, b, (height - a.y) / (b.y - a.y)));
            }
            var edge = ends[1] - ends[0];
            if (count != 2 || edge.sqrMagnitude < 1e-9f) continue;
            var v = vertices[triangles[t]];
            var normal = XZ(Vector3.Cross(vertices[triangles[t + 1]] - v, vertices[triangles[t + 2]] - v));
            // Orient each intersection so that liquid lies on its left.
            bool reverse = Cross(edge, normal) < 0;
            cuts.Add(new Shore { start = ends[reverse ? 1 : 0], edge = reverse ? -edge : edge, invLengthSquared = 1f / edge.sqrMagnitude });
        }
        if (cuts.Count == 0) throw new InvalidOperationException("No lava-level shoreline on " + rock.name);
        return cuts;
    }

    // Winding measures the complete waterline. The cave's open decorative folds
    // contribute their subtended angle; an isolated facet cannot project a wall
    // from its tip across metres of unobstructed lava.
    void ClipToShore(List<Shore> shore, bool keepInside)
    {
        for (int i = 0; i < wet.Length; i++)
        {
            if (!wet[i]) continue;
            var p = Point(i);
            double angle = 0;
            foreach (var s in shore)
            {
                var a = s.start - p;
                angle += Math.Atan2(Cross(a, s.edge), Vector2.Dot(a, a + s.edge));
            }
            wet[i] = keepInside ? angle > Math.PI : angle > -Math.PI;
        }
    }

    List<int> MainChannel()
    {
        var visited = new bool[wet.Length];
        var largest = new List<int>();
        for (int start = 0; start < wet.Length; start++)
        {
            if (!wet[start] || visited[start]) continue;
            var component = new List<int> { start };
            visited[start] = true;
            for (int j = 0; j < component.Count; j++)
            foreach (int step in steps)
            {
                int n = component[j] + step;
                if (!wet[n] || visited[n]) continue;
                visited[n] = true;
                component.Add(n);
            }
            if (component.Count > largest.Count) largest = component;
        }
        if (largest.Count < 16) throw new InvalidOperationException("No connected lava channel found at the surface elevation.");
        largest.Sort();
        return largest;
    }

    int Mouth(List<int> channel, Vector2 anchor)
    {
        int best = channel[0];
        float shortest = float.MaxValue;
        foreach (int i in channel)
        {
            float d = (Point(i) - anchor).sqrMagnitude;
            if (d >= shortest) continue;
            best = i;
            shortest = d;
        }
        if (shortest > 12f * 12f) throw new InvalidOperationException("Move the lava inlet/outlet within 12 metres of the main channel.");
        return best;
    }

    // Open the outward-facing grid faces across each mouth. Prescribing pressure
    // on these faces lets even the last visible row move through the opening.
    void OpenMouth(List<int> channel, Vector2 anchor, sbyte port, sbyte[] xPorts, sbyte[] zPorts)
    {
        var outward = Vector2.zero;
        foreach (int i in channel)
        {
            var back = anchor - Point(i);
            if (back.sqrMagnitude < 24f * 24f) outward += back;
        }
        outward.Normalize();
        int count = 0;
        foreach (int i in channel)
        {
            if ((Point(i) - anchor).sqrMagnitude > 12f * 12f) continue;
            foreach (int step in steps)
            {
                if (wet[i + step]) continue;
                bool xFace = Mathf.Abs(step) == 1;
                float facing = (step > 0 ? 1 : -1) * (xFace ? outward.x : outward.y);
                if (facing < .20f) continue;
                (xFace ? xPorts : zPorts)[step < 0 ? i : i + step] = port;
                count++;
            }
        }
        if (count == 0) throw new InvalidOperationException("No open perimeter faces at lava mouth " + anchor);
    }

    // Cell-centred finite volumes. Ports are half a cell away and the rest of
    // the waterline is impermeable. Solve the symmetric system with PCG.
    int Solve(List<int> channel, Vector2 inlet, Vector2 outlet, sbyte[] xPorts, sbyte[] zPorts, double[] pressure)
    {
        var diag = new double[wet.Length];
        var residual = new double[wet.Length];
        var direction = new double[wet.Length];
        var product = new double[wet.Length];
        double wx = dz / dx, wz = dx / dz;
        var axis = outlet - inlet;
        foreach (int i in channel)
        {
            var p = Point(i);
            pressure[i] = 1 - Mathf.Clamp01(Vector2.Dot(p - inlet, axis) / axis.sqrMagnitude);
            diag[i] = (wet[i - 1] ? wx : 0) + (wet[i + 1] ? wx : 0) +
                      (wet[i - Width] ? wz : 0) + (wet[i + Width] ? wz : 0) +
                      2 * wx * (Math.Abs(xPorts[i]) + Math.Abs(xPorts[i + 1])) +
                      2 * wz * (Math.Abs(zPorts[i]) + Math.Abs(zPorts[i + Width]));
            residual[i] = 2 * wx * ((xPorts[i] > 0 ? 1 : 0) + (xPorts[i + 1] > 0 ? 1 : 0)) +
                          2 * wz * ((zPorts[i] > 0 ? 1 : 0) + (zPorts[i + Width] > 0 ? 1 : 0));
        }
        double Apply(int i, double[] v) => diag[i] * v[i] -
            wx * ((wet[i - 1] ? v[i - 1] : 0) + (wet[i + 1] ? v[i + 1] : 0)) -
            wz * ((wet[i - Width] ? v[i - Width] : 0) + (wet[i + Width] ? v[i + Width] : 0));
        double rho = 0;
        foreach (int i in channel)
        {
            residual[i] -= Apply(i, pressure);
            direction[i] = residual[i] / diag[i];
            rho += residual[i] * direction[i];
        }
        double tolerance = Math.Max(1e-18, rho * 1e-10);
        int iteration = 0;
        while (rho > tolerance && iteration < 2400)
        {
            double curvature = 0;
            foreach (int i in channel)
            {
                product[i] = Apply(i, direction);
                curvature += direction[i] * product[i];
            }
            if (curvature <= 0) throw new InvalidOperationException("Invalid lava pressure system.");
            double alpha = rho / curvature, next = 0;
            foreach (int i in channel)
            {
                pressure[i] += alpha * direction[i];
                residual[i] -= alpha * product[i];
                next += residual[i] * residual[i] / diag[i];
            }
            double beta = next / rho;
            foreach (int i in channel) direction[i] = residual[i] / diag[i] + beta * direction[i];
            rho = next;
            iteration++;
        }
        if (rho > tolerance) throw new InvalidOperationException("The lava pressure solve did not converge.");
        return iteration;
    }

    float[] BankDistance()
    {
        var distance = new float[wet.Length];
        for (int i = 0; i < wet.Length; i++) distance[i] = wet[i] ? 10000 : 0;
        float diagonal = Mathf.Sqrt(dx * dx + dz * dz);
        for (int pass = 0; pass < 2; pass++)
        {
            int step = pass == 0 ? 1 : -1;
            for (int j = 0; j < wet.Length; j++)
            {
                int i = step == 1 ? j : wet.Length - 1 - j;
                if (!wet[i]) continue;
                int row = i - step * Width;
                float axial = Mathf.Min(distance[i - step] + dx, distance[row] + dz);
                float corner = Mathf.Min(distance[row - 1], distance[row + 1]) + diagonal;
                distance[i] = Mathf.Min(distance[i], Mathf.Min(axial, corner));
            }
        }
        return distance;
    }

    // Each value is the signed volume crossing the west or south face of a cell.
    Vector2[] FaceFlux(bool[] through, double[] pressure, sbyte[] xPorts, sbyte[] zPorts)
    {
        var flux = new Vector2[wet.Length];
        float Across(int low, int high, sbyte port, double weight)
        {
            if (through[low] && through[high]) return (float)(weight * (pressure[low] - pressure[high]));
            if (port == 0) return 0;
            double boundary = port > 0 ? 1 : 0;
            return (float)(2 * weight * (through[low] ? pressure[low] - boundary : boundary - pressure[high]));
        }
        for (int i = Width + 1; i < wet.Length; i++)
        {
            flux[i].x = Across(i - 1, i, xPorts[i], dz / dx);
            flux[i].y = Across(i - Width, i, zPorts[i], dx / dz);
        }
        return flux;
    }

    // Integrate the conservative face flux on shared grid corners. Going around
    // a wet cell gives zero net change, including at the mouths and around the
    // island. Both branches therefore share the same transverse coordinate.
    float[] StreamFunction(bool[] through, Vector2[] flux, int seed)
    {
        var stream = new float[wet.Length];
        var seen = new bool[wet.Length];
        var queue = new Queue<int>();
        queue.Enqueue(seed);
        seen[seed] = true;
        while (queue.Count > 0)
        {
            int i = queue.Dequeue();
            void Visit(int n, float change)
            {
                if (seen[n]) return;
                stream[n] = stream[i] + change;
                seen[n] = true;
                queue.Enqueue(n);
            }
            if (through[i] || through[i - Width]) Visit(i + 1, -flux[i].y);
            if (through[i - 1] || through[i - 1 - Width]) Visit(i - 1, flux[i - 1].y);
            if (through[i] || through[i - 1]) Visit(i + Width, flux[i].x);
            if (through[i - Width] || through[i - Width - 1]) Visit(i - Width, -flux[i - Width].x);
        }
        return stream;
    }

    // Only the upstream shoulder and downstream shelter accumulate adhered crust.
    // Measure their size from the actual rock cut and orient them in the local current.
    float[] IslandDeposit(List<Shore> shore, List<int> channel, Vector2[] current)
    {
        var center = Vector2.zero;
        float perimeter = 0;
        foreach (var s in shore)
        {
            float length = s.edge.magnitude;
            center += (s.start + .5f * s.edge) * length;
            perimeter += length;
        }
        center /= perimeter;
        float radius = Mathf.Sqrt(shore.Max(s => (s.start - center).sqrMagnitude));
        var axis = Vector2.zero;
        foreach (int i in channel)
        {
            float distance = (Point(i) - center).magnitude;
            if (distance > radius && distance < 1.8f * radius) axis += current[i];
        }
        axis.Normalize();
        float nose = Mathf.Clamp(.34f * radius, 2.5f, 6f);
        float wake = Mathf.Clamp(.54f * radius, 4f, 9f);
        var weight = new float[wet.Length];
        foreach (int i in channel)
        {
            var p = Point(i);
            var radial = p - center;
            if (radial.sqrMagnitude > (radius + wake) * (radius + wake)) continue;
            float facing = Vector2.Dot(radial.normalized, axis);
            float cap = Ramp(.65f, .96f, Mathf.Abs(facing));
            if (cap == 0) continue;
            float reach = facing < 0 ? nose : wake;
            float nearest = reach * reach;
            foreach (var s in shore)
            {
                var offset = p - s.start;
                var delta = offset - s.edge * Mathf.Clamp01(Vector2.Dot(offset, s.edge) * s.invLengthSquared);
                nearest = Mathf.Min(nearest, delta.sqrMagnitude);
            }
            weight[i] = cap * (1 - Ramp(.12f, 1, Mathf.Sqrt(nearest) / reach));
        }
        return weight;
    }

    // Extend the displacement of one chart into dry and disconnected texels.
    // Relax nearest-neighbour ties so bilinear samples at rocky margins stay continuous.
    void ExtendDisplacement(Vector2[] displacement, bool[] through, List<int> channel)
    {
        var reached = (bool[])through.Clone();
        var queue = new Queue<int>(channel);
        while (queue.Count > 0)
        {
            int i = queue.Dequeue();
            foreach (int step in steps)
            {
                int n = i + step;
                if (n < 0 || n >= wet.Length || reached[n] || Mathf.Abs(n % Width - i % Width) > 1) continue;
                displacement[n] = displacement[i];
                reached[n] = true;
                queue.Enqueue(n);
            }
        }
        float wx = dz * dz / (2 * (dx * dx + dz * dz)), wz = .5f - wx;
        for (int pass = 0; pass < 48; pass++)
        for (int z = 1; z < Height - 1; z++)
        for (int x = 1 + ((pass + z) & 1); x < Width - 1; x += 2)
        {
            int i = z * Width + x;
            if (!through[i]) displacement[i] = wx * (displacement[i-1] + displacement[i+1]) +
                                               wz * (displacement[i-Width] + displacement[i+Width]);
        }
    }

    void BuildCurrent(Vector2 inlet, Vector2 outlet, List<Shore> island)
    {
        var channel = MainChannel();
        inlet = Point(Mouth(channel, inlet));
        outlet = Point(Mouth(channel, outlet));
        if ((inlet - outlet).sqrMagnitude < 100f) throw new InvalidOperationException("The lava inlet and outlet overlap.");
        var through = new bool[wet.Length];
        foreach (int i in channel) through[i] = true;
        var xPorts = new sbyte[wet.Length];
        var zPorts = new sbyte[wet.Length];
        OpenMouth(channel, inlet, 1, xPorts, zPorts);
        OpenMouth(channel, outlet, -1, xPorts, zPorts);
        var pressure = new double[wet.Length];
        int iterations = Solve(channel, inlet, outlet, xPorts, zPorts, pressure);
        var flux = FaceFlux(through, pressure, xPorts, zPorts);
        var stream = StreamFunction(through, flux, channel[0]);
        var current = new Vector2[wet.Length];
        foreach (int i in channel)
            current[i] = new Vector2((flux[i].x + flux[i + 1].x) / (2 * dz),
                                      (flux[i].y + flux[i + Width].y) / (2 * dx));
        var magnitudes = channel.Select(i => current[i].magnitude).OrderBy(v => v).ToArray();
        float typical = Mathf.Max(1e-6f, magnitudes[magnitudes.Length / 2]);
        float swift = Mathf.Max(typical, magnitudes[magnitudes.Length * 9 / 10]);
        var bank = BankDistance();
        var deposit = IslandDeposit(island, channel, current);
        var downstream = (outlet - inlet).normalized;
        var cross = new Vector2(-downstream.y, downstream.x);
        Vector2 BaseChart(int i)
        {
            var offset = Point(i) - inlet;
            return new Vector2(Vector2.Dot(offset, downstream), Vector2.Dot(offset, cross));
        }
        var chart = new Vector2[wet.Length];
        for (int i = 0; i < Flow.Length; i++) Flow[i] = new Color32(128, 128, 255, Byte(bank[i] / 14f));
        foreach (int i in channel)
        {
            float streamCenter = .25f * (stream[i] + stream[i+1] + stream[i+Width] + stream[i+Width+1]);
            var hydraulic = new Vector2((float)(1 - pressure[i]), streamCenter) / typical;
            chart[i] = .70f * (hydraulic - BaseChart(i));

            float speed = Mathf.Clamp01(current[i].magnitude / swift) * Mathf.Lerp(.25f, 1, Ramp(0, 5, bank[i]));
            float attached = (1 - Ramp(.05f, .31f, speed)) * (1 - Ramp(1.5f, 5.5f, bank[i]));
            var velocity = current[i].normalized * (speed * (1 - .86f * deposit[i]));
            Flow[i] = new Color32((byte)Mathf.RoundToInt(128 + 127 * velocity.x),
                                  (byte)Mathf.RoundToInt(128 + 127 * velocity.y),
                                  Byte(Mathf.Max(attached, deposit[i])), Byte(bank[i] / 14f));
        }
        ExtendDisplacement(chart, through, channel);
        var lo = Vector2.one * float.MaxValue;
        var hi = -lo;
        for (int i = 0; i < chart.Length; i++)
        {
            chart[i] += BaseChart(i);
            lo = Vector2.Min(lo, chart[i]);
            hi = Vector2.Max(hi, chart[i]);
        }
        ChartSize = hi - lo;
        for (int i = 0; i < chart.Length; i++)
        {
            int u = Mathf.RoundToInt(65535 * Mathf.InverseLerp(lo.x, hi.x, chart[i].x));
            int v = Mathf.RoundToInt(65535 * Mathf.InverseLerp(lo.y, hi.y, chart[i].y));
            Coordinates[i] = new Color32((byte)(u >> 8), (byte)(u & 255), (byte)(v >> 8), (byte)(v & 255));
        }
        Report = $"{Width}x{Height}, {channel.Count}/{wet.Count(w => w)} connected wet cells, " +
                 $"{iterations} pressure iterations, inlet XZ {inlet:F1}, outlet XZ {outlet:F1}.";
    }

    static float Ramp(float low, float high, float x) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(low, high, x));

    static byte Byte(float value) => (byte)Mathf.RoundToInt(255 * Mathf.Clamp01(value));
}
