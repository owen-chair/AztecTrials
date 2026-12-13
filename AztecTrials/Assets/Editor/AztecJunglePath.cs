using System;
using System.Collections.Generic;
using UnityEngine;

// Coordinates are in the playable world's X/Z plane. The last tangent meets the
// existing climb. Prepend knots at the camp end to grow the river away from the cliff.
internal sealed class AztecJunglePath
{
    // The river arrives from the landward side of the original lookout apron.
    internal const float ApronZ = 704f;
    internal const float ApproachAlignment = 204f;
    internal const float LaneX = -248f;
    internal const float ApronWest = -280f;
    internal const float ApronEast = -215f;
    internal static readonly Vector2[] Knots = {
        new Vector2(55,-399), new Vector2(19,-331), new Vector2(-17,-263),
        new Vector2(-65,-199), new Vector2(-88,-131), new Vector2(-86,-70),
        new Vector2(-118,-9), new Vector2(-168,54), new Vector2(-178,133),
        new Vector2(-208,203), new Vector2(-257,261), new Vector2(-282,340),
        new Vector2(-292,422), new Vector2(-321,484), new Vector2(-322,513),
        new Vector2(-316,536), new Vector2(-306,549), new Vector2(-291,558),
        new Vector2(-272,564), new Vector2(-256,575), new Vector2(-247,594),
        new Vector2(-240,617), new Vector2(-233,643), new Vector2(-235,662),
        new Vector2(-244,681), new Vector2(LaneX,690), new Vector2(LaneX,697),
        new Vector2(LaneX,ApronZ-1)
    };
    internal readonly struct Reach
    {
        public readonly float start, end, from, to;
        public Reach(float a, float b, float x, float y)
        {
            start = a;
            end = b;
            from = x;
            to = y;
        }
        public float Along(float x) => start + (x - from) * (end - start) / (to - from);
        public bool Contains(float x) => x >= Mathf.Min(from, to) - .001f && x <= Mathf.Max(from, to) + .001f;
    }
    readonly List<Vector2> points = new List<Vector2>();
    readonly List<float> distances = new List<float>();
    internal readonly List<Reach> reaches = new List<Reach>();
    internal float Length => distances[distances.Count - 1];

    internal AztecJunglePath()
    {
        points.Add(Knots[0]);
        distances.Add(0);
        for (int k = 0; k < Knots.Length - 1; k++)
        {
            Vector2 a = k == 0 ? 2 * Knots[0] - Knots[1] : Knots[k - 1], b = Knots[k], c = Knots[k + 1];
            Vector2 d = k + 2 < Knots.Length ? Knots[k + 2] : 2 * c - b;
            int count = Mathf.CeilToInt(Vector2.Distance(b, c));
            for (int j = 1; j <= count; j++)
            {
                float t = (float)j / count;
                var p = .5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (-a + 3 * b - 3 * c + d) * t * t * t);
                distances.Add(Length + Vector2.Distance(p, points[points.Count - 1]));
                points.Add(p);
            }
        }
        const float firstStart = -289, far = -80, near = -218;
        float length = far - firstStart;
        reaches.Add(new Reach(0, length, firstStart, far));
        int repeat = Mathf.Max(1, Mathf.RoundToInt((Length - length) / (far - near)));
        for (int k = 0; k < repeat; k++)
            reaches.Add(new Reach(Mathf.Lerp(length, Length, (float)k / repeat),
            Mathf.Lerp(length, Length, (k + 1f) / repeat), k % 2 == 0 ? far : near, k % 2 == 0 ? near : far));
    }

    Vector2 Sample(float s)
    {
        int last = points.Count - 1;
        if (s <= 0)
            return points[0] + (points[1] - points[0]).normalized * s;
        if (s >= Length)
            return points[last] + (points[last] - points[last - 1]).normalized * (s - Length);
        int i = distances.BinarySearch(s);
        if (i >= 0)
            return points[i];
        i = ~i;
        return Vector2.Lerp(points[i - 1], points[i], Mathf.InverseLerp(distances[i - 1], distances[i], s));
    }
    internal Vector2 Forward(float s) => (Sample(s + .55f) - Sample(s - .55f)).normalized;
    internal Quaternion Rotation(float s)
    {
        var f = Forward(s);
        return Quaternion.FromToRotation(Vector3.right, new Vector3(f.x, 0, f.y));
    }
    internal Vector3 At(float s, float side, float y)
    {
        var f = Forward(s);
        // Parallel survey sections on the final approach keep the far bank from
        // folding back across the channel on the inside of the last bend.
        var across = new Vector2(-f.y, f.x);
        float straight = Mathf.SmoothStep(0, 1, (s - Length + ApproachAlignment) / 75);
        var p = Sample(s) + Vector2.Lerp(across, Vector2.left, straight) * side;
        return new Vector3(p.x, y, p.y);
    }
    internal float Lift(float s) => Mathf.SmoothStep(0, 1, (s - 79) / 95) * Mathf.SmoothStep(0, 1, (Length - s) / 62) *
        (3.4f * Mathf.Sin(s * .009f) + 1.32f * Mathf.Sin(s * .029f) - 6f * Mathf.SmoothStep(0, 1, (s - Length + 210) / 82));

    // The original eye-height view opens west-southwest over the foothills.
    // Constrain new growth by its crown envelope, including off-axis crowns overhanging the view.
    internal static float VistaCeiling(Vector3 p, float radius, bool excludeRock = true)
    {
        if (excludeRock && p.x - radius < -266 && p.x + radius > -328 && p.z + radius > 674 && p.z - radius < 805)
            return 58;
        var sun = new Vector2(-.98887f, -.1488f);
        var delta = new Vector2(p.x + 242f, p.z - 751f);
        float along = Vector2.Dot(delta, sun);
        if (along < -radius - 4)
            return 1000;
        float across = Mathf.Abs(delta.x * sun.y - delta.y * sun.x) - radius;
        float half = Mathf.Max(8, Mathf.Max(0, along) * .72f);
        float blend = Mathf.SmoothStep(0, 1, (across - half) / (12 + .20f * Mathf.Max(0, along)));
        // The painted hills continue below eye level. Let the forest floor and trees
        // descend into the valley rather than making a new horizontal skyline.
        float fall = Mathf.Max(0, along - 24) * .105f;
        float relief = 1.5f * Mathf.PerlinNoise(p.x * .019f, p.z * .017f);
        return Mathf.Lerp(74.1f - fall - relief, 125f, blend);
    }
    static readonly Vector2[] channel ={
        new Vector2(-289,625),new Vector2(-232,625),new Vector2(-220,625),new Vector2(-202,612),
        new Vector2(-189,606.5f),new Vector2(-165,606),new Vector2(-150,611),new Vector2(-129,620),
        new Vector2(-107,626),new Vector2(-88,628),new Vector2(-80,627)
    };
    internal static float Centre(float x)
    {
        for (int i = 1; i < channel.Length; i++)
            if (x <= channel[i].x)
                return Mathf.Lerp(channel[i - 1].y, channel[i].y, Mathf.InverseLerp(channel[i - 1].x, channel[i].x, x));
        return channel[channel.Length - 1].y;
    }
    internal float Width(float s) => 1 + Mathf.SmoothStep(0, 1, (s - 83) / 115) * (.095f * Mathf.Sin(s * .013f) + .065f * Mathf.Sin(s * .036f));
    internal Vector3 Map(Reach r, Vector3 original)
    {
        float s = r.Along(original.x);
        return At(s, (original.z - Centre(original.x)) * Width(s), original.y + Lift(s));
    }
}
