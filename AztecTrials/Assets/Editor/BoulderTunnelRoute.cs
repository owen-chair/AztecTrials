using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// All survey dimensions are metres, measured on the placed temple in world space.
internal sealed class BoulderTunnelRoute
{
    internal const float HalfWidth = 3.016f;
    internal const float Height = 4.834f;
    internal const float CrownInset = .16f;
    internal const float NicheHalf = .88f;
    internal const float Sill = 1.06f;
    internal const float Lintel = 2.90f;
    internal readonly float[] stations;
    internal readonly float chuteCapHeight;
    internal readonly float chuteStart, chuteEnd, chuteLeft, chuteRight;
    internal readonly Niche[][] niches;
    readonly Vector3[] centres, directions;
    readonly Door entrance, exit;
    readonly Vector3 chamberBounce;
    readonly List<Lamp> lamps = new List<Lamp>();
    internal float Length => stations[stations.Length - 1];

    internal struct Frame
    {
        public Vector3 centre, right, forward;
    }

    struct Door
    {
        public Vector3 left, right, topLeft, topRight;
        public Vector3 At(float x, float h)
        {
            float u = (x + HalfWidth) / (2 * HalfWidth);
            return Vector3.LerpUnclamped(Vector3.LerpUnclamped(left, right, u),
                Vector3.LerpUnclamped(topLeft, topRight, u), h / Height);
        }
    }

    internal struct Niche
    {
        public float station, leftDepth, rightDepth;
        public float Depth(int side) => side < 0 ? leftDepth : rightDepth;
    }

    struct Lamp
    {
        public Vector3 position, bounce;
        public float station, offset;
        public Vector3 colour;
    }

    static Vector3 Flat(Vector3 p) => new Vector3(p.x, 0, p.z);
    static Vector3 World(Transform t, Vector3 p) => t.TransformPoint(p);
    static Vector3Int Key(Vector3 p) => Vector3Int.RoundToInt(p * 200f);

    internal BoulderTunnelRoute(Mesh source, Transform tunnel, MeshFilter shaft, MeshFilter chamber)
    {
        var vertices = source.vertices.Select(v => World(tunnel, v)).ToArray();
        var indices = source.triangles;
        float floor = vertices.Min(v => v.y);
        var widths = new Dictionary<Vector3Int, Vector3>();
        for (int i = 0; i < indices.Length; i += 3)
        {
            if (vertices[indices[i]].y > floor + .025f || vertices[indices[i + 1]].y > floor + .025f ||
                vertices[indices[i + 2]].y > floor + .025f) continue;
            for (int j = 0; j < 3; j++)
            {
                var a = vertices[indices[i + j]];
                var b = vertices[indices[i + (j + 1) % 3]];
                if (Mathf.Abs(Vector3.Distance(a, b) - 2 * HalfWidth) > .20f) continue;
                var centre = (a + b) * .5f;
                widths[Key(centre)] = centre;
            }
        }
        var remaining = widths.Values.ToList();
        if (remaining.Count < 3) throw new InvalidOperationException("Missing tunnel floor survey.");
        var ordered = new List<Vector3>();
        var previous = shaft.GetComponent<Renderer>().bounds.center;
        while (remaining.Count > 0)
        {
            int next = 0;
            for (int j = 1; j < remaining.Count; j++)
                if ((remaining[j] - previous).sqrMagnitude < (remaining[next] - previous).sqrMagnitude) next = j;
            previous = remaining[next];
            remaining.RemoveAt(next);
            ordered.Add(previous);
        }
        centres = ordered.ToArray();
        stations = new float[centres.Length];
        directions = new Vector3[centres.Length];
        for (int i = 0; i < centres.Length; i++)
        {
            if (i > 0) stations[i] = stations[i - 1] + Vector3.Distance(centres[i - 1], centres[i]);
            directions[i] = Flat(centres[Math.Min(i + 1, centres.Length - 1)] - centres[Math.Max(0, i - 1)]).normalized;
        }
        entrance = ReadDoor(shaft, 0);
        exit = ReadDoor(chamber, Length);
        chamberBounce = exit.At(0, 1.45f) + directions[directions.Length - 1] * 3.2f;

        foreach (Transform group in tunnel.parent)
        {
            if (!group.name.StartsWith("torches_", StringComparison.Ordinal)) continue;
            foreach (Transform torch in group)
            {
                var flame = torch.GetComponentsInChildren<Light>(true).FirstOrDefault(l => l.type == LightType.Point);
                if (!flame) continue;
                var p = flame.transform.position;
                float s = Project(p, out float offset);
                var f = At(s);
                var bounce = p - f.right * (Mathf.Sign(offset) * .95f);
                var c = flame.color.linear;
                lamps.Add(new Lamp
                {
                    position = p,
                    bounce = bounce,
                    station = s,
                    offset = offset,
                    colour = new Vector3(c.r, c.g, c.b) * (flame.intensity / 4.61f)
                });
            }
        }
        if (lamps.Count == 0) throw new InvalidOperationException("No tunnel torch fixtures were found.");
        lamps.Sort((a, b) => a.station.CompareTo(b.station));
        niches = new Niche[centres.Length - 1][];
        for (int i = 0; i < niches.Length; i++)
            niches[i] = new[] { FindNiche(i, .32f), FindNiche(i, .68f) };

        // The boulder spawns in this vertical shaft. Its crown belongs to the
        // chase, even though most of it is out of sight from the driving lane.
        var corners = vertices.Where(v => v.y > floor + Height + 2f)
            .GroupBy(Key).Select(g => g.First()).ToArray();
        if (corners.Length != 4) throw new InvalidOperationException("The boulder chute needs four crown corners.");
        var measured = corners.Select(p =>
        {
            float s = Project(p, out float d);
            return new { p, s, d };
        }).OrderBy(v => v.s).ToArray();
        var near = measured.Take(2).OrderBy(v => v.d).ToArray();
        var far = measured.Skip(2).OrderBy(v => v.d).ToArray();
        chuteStart = (near[0].s + near[1].s) * .5f;
        chuteEnd = (far[0].s + far[1].s) * .5f;
        chuteLeft = (near[0].d + far[0].d) * .5f;
        chuteRight = (near[1].d + far[1].d) * .5f;
        var spawner = tunnel.gameObject.scene.GetRootGameObjects()
            .SelectMany(g => g.GetComponentsInChildren<NetworkedBoulderSpawner>(true))
            .Single(g => g.m_SpawnPoint && g.m_SpawnPoint.IsChildOf(tunnel.parent));
        var sphere = spawner.m_BoulderPool.First(b => b && b.m_Colliders.OfType<SphereCollider>().Any())
            .m_Colliders.OfType<SphereCollider>().First();
        var scale = sphere.transform.lossyScale;
        float clearance = sphere.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z)) + .10f;
        var spawn = spawner.m_SpawnPoint.position;
        float drop = Project(spawn, out float lateral);
        chuteStart = Mathf.Min(chuteStart, drop - clearance);
        chuteEnd = Mathf.Max(chuteEnd, drop + clearance);
        // The small inward bevel along the gallery crown must also clear the sphere.
        float crownScale = 1f - CrownInset / HalfWidth;
        chuteLeft = Mathf.Min(chuteLeft, (lateral - clearance) / crownScale);
        chuteRight = Mathf.Max(chuteRight, (lateral + clearance) / crownScale);
        chuteCapHeight = Mathf.Max(corners.Max(p => p.y), spawn.y + clearance);
    }

    Door ReadDoor(MeshFilter neighbour, float s)
    {
        var frame = At(s);
        var vertices = neighbour.sharedMesh.vertices.Select(neighbour.transform.TransformPoint).ToArray();
        Vector3 Corner(float side, float y)
        {
            var expected = frame.centre + frame.right * (side * HalfWidth) + Vector3.up * y;
            var hit = vertices.OrderBy(p => (p - expected).sqrMagnitude).First();
            if (Vector3.Distance(hit, expected) > .7f)
                throw new InvalidOperationException("Could not fit the opening on " + neighbour.name);
            return hit;
        }
        return new Door { left = Corner(-1, 0), right = Corner(1, 0), topLeft = Corner(-1, Height), topRight = Corner(1, Height) };
    }

    internal Frame At(float s)
    {
        int i = Array.BinarySearch(stations, s);
        if (i < 0) i = ~i - 1;
        i = Mathf.Clamp(i, 0, centres.Length - 2);
        float span = stations[i + 1] - stations[i];
        float u = Mathf.Clamp01((s - stations[i]) / span);
        float u2 = u * u, u3 = u2 * u;
        Vector3 a = centres[i], b = centres[i + 1], ta = directions[i] * span, tb = directions[i + 1] * span;
        var centre = (2 * u3 - 3 * u2 + 1) * a + (u3 - 2 * u2 + u) * ta + (3 * u2 - 2 * u3) * b + (u3 - u2) * tb;
        var forward = Flat((6 * u - 6 * u2) * (b - a) + (3 * u2 - 4 * u + 1) * ta + (3 * u2 - 2 * u) * tb).normalized;
        return new Frame { centre = centre, forward = forward, right = Vector3.Cross(Vector3.up, forward) };
    }

    internal Vector3 Point(float s, float x, float h)
    {
        var frame = At(s);
        var p = frame.centre + frame.right * x + Vector3.up * h;
        float fromEnd = Mathf.Min(s, Length - s);
        if (fromEnd >= 3f) return p;
        var door = s < Length * .5f ? entrance : exit;
        var end = s < Length * .5f ? At(0) : At(Length);
        float advance = s < Length * .5f ? s : s - Length;
        return Vector3.Lerp(door.At(x, h) + end.forward * advance, p,
            Mathf.SmoothStep(0, 1, Mathf.Clamp01(fromEnd / 3f)));
    }

    internal float Project(Vector3 p, out float offset)
    {
        float best = float.PositiveInfinity, station = 0;
        for (int i = 0; i < centres.Length - 1; i++)
        {
            var edge = Flat(centres[i + 1] - centres[i]);
            float t = Mathf.Clamp01(Vector3.Dot(Flat(p - centres[i]), edge) / edge.sqrMagnitude);
            float d = Flat(p - centres[i] - edge * t).sqrMagnitude;
            if (d >= best) continue;
            best = d;
            station = Mathf.Lerp(stations[i], stations[i + 1], t);
        }
        // One correction in the curved frame puts the recess at its luminaire.
        var f = At(station);
        station = Mathf.Clamp(station + Vector3.Dot(p - f.centre, f.forward), 0, Length);
        f = At(station);
        offset = Vector3.Dot(p - f.centre, f.right);
        return station;
    }

    Niche FindNiche(int bay, float fraction)
    {
        float expected = Mathf.Lerp(stations[bay], stations[bay + 1], fraction);
        var near = lamps.Where(l => Mathf.Abs(l.station - expected) < 2.5f).ToArray();
        float depth(int side)
        {
            var matching = near.Where(l => l.offset * side > 0).Select(l => Mathf.Abs(l.offset) - HalfWidth + .30f);
            return Mathf.Clamp(matching.DefaultIfEmpty(.63f).Max(), .60f, 1.15f);
        }
        return new Niche
        {
            station = near.Length > 0 ? near.Average(l => l.station) : expected,
            leftDepth = depth(-1),
            rightDepth = depth(1)
        };
    }

    internal Color32 BakedLight(Vector3 p, Vector3 normal, float station, float occlusion,
        Vector4 horizon = default, Vector3 along = default, Vector3 inward = default)
    {
        var energy = new Vector3(.036f, .030f, .024f);
        foreach (var lamp in lamps)
        {
            if (lamp.station < station - 15) continue;
            if (lamp.station > station + 15) break;
            var ray = lamp.bounce - p;
            float distance = ray.magnitude;
            float face = Mathf.Max(0, Vector3.Dot(normal, ray) / Mathf.Max(.1f, distance));
            float atten = Mathf.Clamp01(1f - distance * distance / 225f);
            float direct = atten * atten * (.09f + .91f * face) / (1f + .26f * distance * distance);
            float hearth = 1f / (1f + 1.6f * (lamp.position - p).sqrMagnitude);
            if (horizon != Vector4.zero)
            {
                // Compare the apparent height of this torch with the crest of
                // the neighbouring stones. A broad penumbra suits the flame.
                float x = Vector3.Dot(ray, along), y = -ray.y;
                float span = x*x + y*y;
                float crest = ((x >= 0 ? horizon.x : horizon.z)*x*x +
                    (y >= 0 ? horizon.y : horizon.w)*y*y) / Mathf.Max(.0001f,span);
                float elevation = Vector3.Dot(ray,inward) / Mathf.Sqrt(Mathf.Max(.0001f,span));
                float shade = Mathf.Clamp01((crest-elevation)*2.8f) * Mathf.Clamp01(crest*3f);
                direct *= 1f - .72f*shade;
            }
            energy += lamp.colour * (1.38f * direct + .30f * hearth);
        }
        float fromThreshold = Mathf.Min(station, Length - station);
        float transition = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(fromThreshold / 13f));
        energy *= occlusion * Mathf.Lerp(.07f, 1f, transition);
        // The pale gallery across the pit returns a little light to the last carved stones.
        // Keep the takeoff edge legible from the landing, including the downward lip of its sill.
        float fromChamber = Length - station;
        if (fromChamber < 8f)
        {
            float reach = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(1f - fromChamber / 8f));
            float facing = Mathf.Clamp01(Vector3.Dot(normal, (chamberBounce - p).normalized));
            energy += new Vector3(.030f, .025f, .019f) * (reach * occlusion * (.25f + .75f * facing));
        }
        // Square-root encoding keeps shadow gradients in an eight-bit colour.
        return (Color32)new Color(Mathf.Sqrt(energy.x * .5f), Mathf.Sqrt(energy.y * .5f),
            Mathf.Sqrt(energy.z * .5f), 1);
    }
}
