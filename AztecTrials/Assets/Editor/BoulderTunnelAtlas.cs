using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Pack the original wall and niche paintings, smooth vault, and floor into one atlas.
internal static class BoulderTunnelAtlas
{
    const string Atlas = AztecBoulderTunnel.Folder + "/Carved and worn sandstone.png";
    const string Wall = "Assets/Models/azec/temple/walltexture_a.png";
    const string Sand = "Assets/Models/azec/temple/smoothsand.png";
    const string Quarry = "Assets/Models/Finish Tablet/Quarried sandstone.png";
    const int Size = 1024, WallRows = 440;

    // The six reveal faces use the old atlas at full texel density. Transpose
    // its island into the bottom quarter; negative V marks already-packed UVs.
    internal static Vector2 RecessUV(Vector2 uv) => new Vector2(2f * uv.y - 1f, .375f - uv.x);

    // The nook artwork ends before column 408. Leave space around each island
    // for filtering and the lower mip levels. Negative V selects packed UVs.
    const int PavingLeft = 464, PavingRight = 1008, PavingBottom = 12, PavingTop = 244;
    internal static Vector2 PavingUV(float along, float across) => new Vector2(
        Mathf.Lerp(PavingLeft, PavingRight, along) / Size, -Mathf.Lerp(PavingBottom, PavingTop, across) / Size);

    internal static Texture2D Bake()
    {
        Texture2D wall = null, sand = null, quarry = null, packed = null;
        try
        {
            wall = Read(Wall); sand = Read(Sand); quarry = Read(Quarry);
            if (wall.width != Size || wall.height != Size * 2 || quarry.width != Size || quarry.height != Size)
                throw new InvalidDataException("The source sandstone charts changed size.");
            var original = wall.GetPixels32();
            var sandGrain = sand.GetPixels32();
            var quarryGrain = quarry.GetPixels32();
            var pixels = new Color32[Size * Size];
            // The lower-right island of the quarry chart is plain weathered stone.
            // Mirror its sampling at the ends, so the travel direction wraps without a seam.
            int Fold(int i)
            {
                i %= Size;
                return 4 + (i < 512 ? i : Size - 1 - i) * 503 / 511;
            }
            for (int y = 0; y < Size - WallRows; y++)
            {
                float v = .476f - ((y+.5f)/Size - .267f)/1.16f;
                float lane = Mathf.Clamp01(1f - Mathf.Abs(v - .355f) / .094f);
                lane = Mathf.SmoothStep(0,1,lane);
                for (int x = 0; x < Size; x++)
                {
                    if (y < 256)
                    {
                        pixels[y*Size+x] = original[(Size+x)*Size + 384+y];
                        continue;
                    }
                    int sx = x * sand.width / Size, sy = (y * 6) % sand.height;
                    float grain = sandGrain[sy * sand.width + sx].r - 95f;
                    float broad = quarryGrain[Fold(4*y+73) * Size + 512 + Fold(x+2*y)].r - 133f;
                    float fine = quarryGrain[Fold(13*y+319) * Size + 512 + Fold(3*x+y)].r - 133f;
                    float stone = broad * .32f + fine * .19f + grain * Mathf.Lerp(.51f,.34f,lane);
                    pixels[y*Size+x] = new Color32(Tone(89f+lane*4f+stone),Tone(66f+lane*3f+stone*.80f),Tone(44f+lane*2f+stone*.59f),255);
                }
            }
            Array.Copy(original, (wall.height-WallRows)*Size, pixels, (Size-WallRows)*Size, WallRows*Size);
            PaintPaving(pixels);
            packed = new Texture2D(Size,Size,TextureFormat.RGB24,false,true);
            packed.SetPixels32(pixels);packed.Apply();
            var png = packed.EncodeToPNG();
            if (!File.Exists(Atlas) || !File.ReadAllBytes(Atlas).SequenceEqual(png))
            {
                File.WriteAllBytes(Atlas,png);
                AssetDatabase.ImportAsset(Atlas,ImportAssetOptions.ForceSynchronousImport);
            }
            var importer = (TextureImporter)AssetImporter.GetAtPath(Atlas);
            var android = importer.GetPlatformTextureSettings("Android");
            if (importer.isReadable || !importer.mipmapEnabled || !importer.sRGBTexture ||
                importer.anisoLevel!=2 || importer.wrapMode!=TextureWrapMode.Repeat ||
                !android.overridden || android.format!=TextureImporterFormat.ASTC_5x5)
            {
                importer.isReadable=false; importer.mipmapEnabled=true; importer.sRGBTexture=true;
                importer.alphaSource=TextureImporterAlphaSource.None; importer.wrapMode=TextureWrapMode.Repeat;
                importer.filterMode=FilterMode.Trilinear; importer.anisoLevel=2; importer.maxTextureSize=Size;
                android.name="Android"; android.overridden=true; android.maxTextureSize=Size;
                android.format=TextureImporterFormat.ASTC_5x5;
                importer.SetPlatformTextureSettings(android);
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(Atlas);
        }
        finally
        {
            foreach (var texture in new[]{wall,sand,quarry,packed})
                if(texture) UnityEngine.Object.DestroyImmediate(texture);
        }
    }

    static byte Tone(float value) => (byte)Mathf.Clamp(Mathf.RoundToInt(value),0,255);

    // One nine-metre course. Stagger the cross joints and occasionally change
    // the course width so the floor reads as fitted flags along the corridor.
    // Rectangles extending past 9 wrap onto the start of the chart.
    static readonly Rect[] Flags =
    {
        Rect.MinMaxRect(8.10f, 0f, 11.10f, 1.84f), Rect.MinMaxRect(2.10f, 0f, 4.90f, 2.22f),
        Rect.MinMaxRect(4.90f, 0f, 8.10f, 1.84f), Rect.MinMaxRect(2.10f, 2.22f, 3.85f, 4.05f),
        Rect.MinMaxRect(3.85f, 2.22f, 4.90f, 3.72f), Rect.MinMaxRect(4.90f, 1.84f, 6.10f, 3.72f),
        Rect.MinMaxRect(6.10f, 1.84f, 8.60f, 4.05f), Rect.MinMaxRect(8.60f, 1.84f, 11.10f, 4.05f),
        Rect.MinMaxRect(7.60f, 4.05f, 10.55f, 6f), Rect.MinMaxRect(1.55f, 4.05f, 3.85f, 6f),
        Rect.MinMaxRect(3.85f, 3.72f, 6.10f, 6f), Rect.MinMaxRect(6.10f, 4.05f, 7.60f, 6f)
    };

    static void PaintPaving(Color32[] pixels)
    {
        for (int y = 0; y < 256; y++)
        for (int x = 448; x < Size; x++)
        {
            // Supersample the worn bevels and continue the pattern into the gutter.
            Vector3 colour = Vector3.zero;
            for (int sy = 0; sy < 2; sy++)
            for (int sx = 0; sx < 2; sx++)
            {
                float along = 9f * (x + .25f + .5f * sx - PavingLeft) / (PavingRight - PavingLeft);
                float across = 6f * (y + .25f + .5f * sy - PavingBottom) / (PavingTop - PavingBottom);
                colour += FlagColour(pixels, along, across);
            }
            colour *= .25f;
            pixels[y * Size + x] = new Color32(Tone(colour.x), Tone(colour.y), Tone(colour.z), 255);
        }
    }

    static Vector3 FlagColour(Color32[] pixels, float along, float across)
    {
        float phase = 2f * Mathf.PI * along / 9f;
        float s = along + .011f * Mathf.Sin(phase * 3f + across * 4.6f) + .004f * Mathf.Sin(phase * 11f - across * 9f);
        float t = Mathf.Clamp(across + .009f * Mathf.Sin(phase * 5f - across) + .003f * Mathf.Sin(phase * 16f), .001f, 5.999f);
        var joint = new Vector3(44f, 34f, 25f);
        for (int i = 0; i < Flags.Length; i++)
        {
            Rect slab = Flags[i];
            float u = Mathf.Repeat(s - slab.xMin, 9f), v = t - slab.yMin;
            if (u >= slab.width || v < 0 || v >= slab.height) continue;
            float dx = Mathf.Min(u, slab.width - u), dy = Mathf.Min(v, slab.height - v);
            float chip = .025f + .015f * ((i + (u > dx ? 2 : 0) + (v > dy ? 1 : 0)) % 4);
            float edge = Mathf.Min(Mathf.Min(dx, dy), .707f * (dx + dy - chip));
            float face = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.006f, .032f, edge));
            float bevel = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.027f, .059f, edge));

            // Sample the weathered quarry grain already baked for the ceiling.
            // Coordinates are local to each stone, including stones across the UV wrap.
            int gx = (i * 153 + Mathf.FloorToInt(81f * u + (i % 2 == 0 ? 35f : -47f) * v)) & (Size - 1);
            int gy = 277 + Mathf.FloorToInt(Mathf.PingPong(i * 53f + 39f * v + 8f * u, 267f));
            float grain = (pixels[gy * Size + gx].r - 90f) * .85f;
            float tone = grain + (i * 7 % 13 - 6) * .9f;
            tone += bevel * ((dx < dy ? u < slab.width * .5f : v < slab.height * .5f) ? 6f : -5f);
            var stone = new Vector3(79f + tone, 60f + tone * .80f, 42f + tone * .63f);
            return Vector3.Lerp(joint, stone, face);
        }
        return joint;
    }

    static Texture2D Read(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var texture = new Texture2D(2,2,TextureFormat.RGBA32,false,true);
        if (texture.LoadImage(bytes)) return texture;
        UnityEngine.Object.DestroyImmediate(texture);
        throw new InvalidDataException("Could not read " + path);
    }
}
