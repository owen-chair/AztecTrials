using System;
using UnityEditor;
using UnityEngine;

// Offline irradiance for the smooth inner room. The Udon plane still controls
// how much of this open-door solution is visible as the slab moves.
internal static class AztecDoorLightBake
{
    const int Size = 256;
    const string Path = "Assets/Models/azec/temple/Temple room sunlight.asset";

    static Vector2 Pack(Vector2 uv)
    {
        if (uv.y < .8f) return new Vector2(uv.x, uv.y * .48f);
        if (uv.x < .217f) return (uv - new Vector2(.022f, .809f)) * 3.36f + new Vector2(.015f, .393f);
        return (uv - new Vector2(.228f, .809f)) * 1.78f + new Vector2(.655f, .393f);
    }

    [MenuItem("Tools/Aztec/Exterior/Bake upper temple doorway light")]
    internal static void Bake()
    {
        var room = GameObject.Find("temple canyon/temple/innertop");
        var controller = UnityEngine.Object.FindObjectOfType<doorspillcontroller>(true);
        if (!room || !controller || EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Open the Aztec world in Edit Mode.");
        var source = new SerializedObject(controller).FindProperty("m_BakedLightTransform");
        var sun = ((Transform)source.objectReferenceValue).forward;
        var mesh = room.GetComponent<MeshFilter>().sharedMesh;
        var mat = room.GetComponent<MeshRenderer>().sharedMaterial;
        if (!mat.HasProperty("_RoomLight") || mesh.vertexCount != 30)
            throw new InvalidOperationException("Expected the smooth innertop FBX and door spill material.");

        var pos = mesh.vertices;
        var uv = mesh.uv2;
        for (int i = 0; i < pos.Length; ++i)
        {
            pos[i] = room.transform.TransformPoint(pos[i]);
            uv[i] = Pack(uv[i]) * Size;
        }

        // Bottom inside corners of the two jambs on the original room mesh.
        var sill = (pos[3] + pos[17]) * .5f;
        var right = (pos[17] - pos[3]).normalized;
        var into = (pos[27] - pos[26]).normalized;
        float halfWidth = Vector3.Distance(pos[3], pos[17]) * .5f;
        float height = pos[0].y - sill.y;
        float travel = Vector3.Dot(sun, into);
        if (travel <= 0f || sun.y >= 0f) throw new InvalidOperationException("Sun does not enter the doorway.");

        Color Irradiance(Vector3 delta, Vector3 normal)
        {
            float z = Mathf.Max(0, Vector3.Dot(into, delta));
            float x = Vector3.Dot(delta, right);
            // Back-project onto the door. Widen the penumbra with distance and
            // allow for the thickness of the outer jamb and lintel.
            var hit = delta - sun * ((z + .46f) / travel);
            float margin = Mathf.Min(halfWidth - Mathf.Abs(Vector3.Dot(hit, right)), height - hit.y);
            float blur = .36f + .11f * z;
            float direct = Mathf.SmoothStep(0, 1, .5f + margin / (2 * blur)) *
                Mathf.Max(0, Vector3.Dot(normal, -sun));
            // Warm diffuse bounce from the threshold fades into the deep room.
            float bounce = .095f * Mathf.Exp(-z * .12f - x*x / (38 + z*2)) *
                Mathf.Lerp(.18f, 1f, Mathf.Clamp01(normal.y));
            float energy = Mathf.Max(.00035f, direct * .96f + bounce);
            // Store square-root linear light to retain the lowest shadow levels.
            return new Color(Mathf.Sqrt(energy), Mathf.Sqrt(energy * .72f), Mathf.Sqrt(energy * .455f), 1);
        }

        var pixels = new Color32[Size * Size];
        int[] indices = mesh.triangles;
        for (int i = 0; i < indices.Length; i += 3)
        {
            int a = indices[i], b = indices[i+1], c = indices[i+2];
            var ab = uv[b] - uv[a];
            var ac = uv[c] - uv[a];
            float det = ab.x * ac.y - ac.x * ab.y;
            if (Mathf.Abs(det) < .01f) throw new InvalidOperationException("Degenerate room UVs.");
            var normal = Vector3.Cross(pos[b]-pos[a], pos[c]-pos[a]).normalized;
            if (Vector3.Dot(normal, room.GetComponent<Renderer>().bounds.center - pos[a]) < 0) normal = -normal;
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                var p = new Vector2(x + .5f, y + .5f) - uv[a];
                float u = (p.x * ac.y - p.y * ac.x) / det;
                float v = (p.y * ab.x - p.x * ab.y) / det;
                if (u < 0 || v < 0 || u + v > 1) continue;
                var world = pos[a] + (pos[b] - pos[a]) * u + (pos[c] - pos[a]) * v;
                pixels[y*Size+x] = Irradiance(world - sill, normal);
            }
        }

        // Two texels of padding for bilinear filtering at chart boundaries.
        for (int pass = 0; pass < 2; pass++)
        {
            var copy = (Color32[])pixels.Clone();
            for (int i = Size; i < pixels.Length-Size; i++)
                if (copy[i].a == 0)
                    pixels[i] = copy[i-1].a != 0 ? copy[i-1] : copy[i+1].a != 0 ? copy[i+1] :
                        copy[i-Size].a != 0 ? copy[i-Size] : copy[i+Size];
        }

        var map = AssetDatabase.LoadAssetAtPath<Texture2D>(Path);
        if (!map)
        {
            map = new Texture2D(Size, Size, TextureFormat.RGB24, false, true) {
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            AssetDatabase.CreateAsset(map, Path);
        }
        map.SetPixels32(pixels);
        map.Apply(false);
        EditorUtility.SetDirty(map);
        AssetDatabase.SaveAssetIfDirty(map);
        mat.SetTexture("_RoomLight", map);
        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssetIfDirty(mat);
    }
}
