using UnityEngine;

// Shared colour and dampness bake for the close courses and distant temple shell.
internal static class CanyonEveningBake
{
    static float Ramp(float a, float b, float x)
    {
        float t = Mathf.InverseLerp(a, b, x);
        return t * t * (3f - 2f * t);
    }

    static byte Byte(float n) => (byte)Mathf.Clamp(Mathf.RoundToInt(n), 0, 255);

    static Color32 Modulate(Color32 rgb, Vector3 gain) =>
        new Color32(Byte(rgb.r * gain.x), Byte(rgb.g * gain.y), Byte(rgb.b * gain.z), rgb.a);

    // Both the distant facing and individual close stones use the same guide
    // frame, in metres. Red in the bake is a reliable indicator of direct light.
    internal static Color32 Sandstone(Vector3 vertex, Vector4 finish, Color32 rgb)
    {
        Vector3 p = Vector3.Scale(vertex, new Vector3(37.82353f,2.0060267f,37.82353f));
        float x = p.x, y = p.y, z = p.z;
        float direct = Ramp(89, 151, rgb.r);
        float baseDamp = 1 - Ramp(-.5f, 10, y);
        float stair = (x > 23.8f && y < 34.7f) ? 1 - Ramp(3f, 6.3f, Mathf.Abs(z)) : 0;
        float ledge = Mathf.Min(Mathf.Min(Mathf.Abs(y-8.64f), Mathf.Abs(y-16.60f)),
                               Mathf.Min(Mathf.Abs(y-24.83f), Mathf.Abs(y-34.57f)));
        float lip = 1 - Ramp(0, 3.1f, ledge);
        float vein = Mathf.PerlinNoise(20.7f + .151f * (x+z), 4.1f + .056f * y);
        float runoff = Mathf.PerlinNoise(17.1f + .41f * (x-z), 10.8f + .051f * y);
        float rain = Ramp(.35f, .83f, .61f * vein + .39f * runoff);
        float damp = .16f + rain * (.39f + .18f * lip) + .23f * lip + .32f * baseDamp
                   + .23f * finish.w + .12f * (1 - direct);
        damp = Mathf.Clamp01(damp * (1 - .73f * stair));
        // Rebalance the existing square-root encoded linear irradiance. Keep
        // occluded joints, carved trim, and shaded return faces distinct.
        var shade = new Vector3(.78f,.806f,.865f);
        var gain = Vector3.Lerp(shade, new Vector3(.977f,.852f,.756f), direct);
        gain *= .89f + .11f * Ramp(1, 38, y) + .087f * (vein-.5f);
        gain *= 1 - .16f * damp - .06f * Ramp(.6f, 1, finish.w);
        if (finish.z > 4.5f) gain *= .94f + .08f * stair;
        if (finish.z > 1.5f && finish.z < 2.5f) gain *= 1.048f;
        var result = Modulate(rgb, gain);
        result.a = Byte(255 * damp);
        return result;
    }
}
