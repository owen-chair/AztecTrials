using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;

[ScriptedImporter(8, "templecourses", 230)]
public sealed class TempleCoursesImporter : ScriptedImporter
{
    public override void OnImportAsset(AssetImportContext ctx)
    {
        ctx.DependsOnArtifact(AztecTempleMasonry.Art);
        var finish = AssetDatabase.LoadAllAssetsAtPath(AztecTempleMasonry.Art).OfType<Material>().Single();
        var root = new GameObject("Individual masonry");
        ctx.AddObjectToAsset("courses", root);
        ctx.SetMainObject(root);
        var foundationPlants=System.Array.Empty<Vector3>();
        using (var data = new BinaryReader(File.OpenRead(ctx.assetPath)))
        {
            if (data.ReadUInt32() != 0x31304354) throw new InvalidDataException("Unexpected course bake.");
            var count = data.ReadInt32();
            if (count < 1 || count > 150) throw new InvalidDataException("Unexpected number of temple wall sections.");
            for (int i=0; i<count; i++)
            {
                var id = data.ReadInt32();
                var name = "Stone courses " + id;
                var mesh = TempleMasonryImporter.ReadMesh(data, name);
                ctx.AddObjectToAsset("relief-" + id, mesh);
                var section = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer), typeof(LODGroup));
                section.transform.SetParent(root.transform, false);
                section.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = section.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = finish;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                var lod = section.GetComponent<LODGroup>();
                // At distance the full temple shell already carries the matching relief bake.
                lod.SetLODs(new[] {new LOD(.60f, new Renderer[] {renderer})});
                lod.localReferencePoint = mesh.bounds.center;
                lod.size = 10f / 37.82353f;
            }
            if (data.BaseStream.Position < data.BaseStream.Length) AddDoor(ctx, data, finish.shader);
            if (data.BaseStream.Position < data.BaseStream.Length)
            {
                if (data.ReadUInt32() != 0x31544E45) throw new InvalidDataException("Invalid portal bake");
                for (int i=0;i<4;i++)
                {
                    var part=TempleMasonryImporter.ReadMesh(data,TempleBakeContext.Models[i]+" sandstone");
                    ctx.AddObjectToAsset("portal-"+TempleBakeContext.Models[i],part);
                }
                var interior=new Material(finish){name="Sandstone inside the doorway"};
                interior.EnableKeyword("_TEMPLE_REVEAL");
                ctx.AddObjectToAsset("portal-interior",interior);
            }
            if (data.BaseStream.Position < data.BaseStream.Length)
            {
                if(data.ReadUInt32()!=0x4E524546)throw new InvalidDataException("Invalid foundation plants");
                int roots=data.ReadInt32();
                if(roots<0||roots>64)throw new InvalidDataException("Invalid foundation plant count");
                foundationPlants=new Vector3[roots];
                for(int i=0;i<roots;i++)foundationPlants[i]=new Vector3(data.ReadSingle(),data.ReadSingle(),data.ReadSingle());
            }
            if (data.BaseStream.Position != data.BaseStream.Length) throw new InvalidDataException("Trailing course data.");
        }
        AddLedgePlants(ctx,root,foundationPlants);
    }

    static void AddLedgePlants(AssetImportContext ctx,GameObject root,Vector3[] ground)
    {
        const string bank="Assets/Models/azec/trees/riverbank/";
        string[] species={bank+"Lip fern.prefab",bank+"Trailing pepper.prefab"};
        const string shade=bank+"Bank Leaves_shade.mat";
        foreach (var path in species) ctx.DependsOnArtifact(path);
        ctx.DependsOnArtifact(shade);
        var source=species.Select(AssetDatabase.LoadAssetAtPath<GameObject>).ToArray();
        // Roots sit in exposed horizontal beds or in the rubble accumulated directly below.
        Vector3[] anchors={new Vector3(14.40f,43.72f,-12.45f),new Vector3(13.55f,46.02f,-12.15f),
            new Vector3(17.6f,34.56f,-14.3f),new Vector3(23.60f,32.75f,-20.2f),
            new Vector3(26.2f,23.54f,20.5f),new Vector3(28.45f,16.59f,27.35f),
            new Vector3(-24.4f,8.64f,31.7f),new Vector3(-16.2f,34.55f,15.5f),
            new Vector3(33.6f,8.6f,-14.8f),new Vector3(29.4f,16.6f,11.0f),new Vector3(12.5f,24.8f,27.3f)};
        float[] sizes={1.17f,.79f,.72f,1.28f,.92f,.68f,1.1f,.76f,1.08f,.82f,.86f};
        float[] yaw={-65,87,110,-34,168,-109,11,134,164,72,-30};
        // Root the existing plants on stone shared by both LODs when a fractured lip moves.
        var support=AssetDatabase.LoadAllAssetsAtPath(AztecTempleMasonry.Art).OfType<Mesh>().Single(m=>m.name=="Distant terraces");
        var supportVertices=support.vertices;
        var scale=new Vector3(37.82353f,2.0060267f,37.82353f);
        for(int i=0;i<supportVertices.Length;i++)supportVertices[i]=Vector3.Scale(supportVertices[i],scale);
        var supportTriangles=support.triangles;
        var patch = new GameObject("Plants in broken joints", typeof(LODGroup));
        patch.transform.SetParent(root.transform, false);
        // Plant sockets are measured in metres. Cancel the non-uniform scale of the temple FBX.
        patch.transform.localScale = new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z);
        var material = AssetDatabase.LoadAssetAtPath<Material>(shade);
        var renderers = new Renderer[anchors.Length + ground.Length];
        for (int i = 0; i < renderers.Length; i++)
        {
            var plant = source[i % source.Length];
            bool onStone = i < anchors.Length;
            var origin = onStone ? anchors[i] : ground[i - anchors.Length];
            if (onStone) origin.y = TopOfStone(origin, supportVertices, supportTriangles) - .065f;
            float angle = onStone ? yaw[i] : (i * 137f) % 360;
            float size = onStone ? sizes[i] : 1.16f + .20f * (i % 4);
            var instance = new GameObject(plant.name + " " + (i + 1), typeof(MeshFilter), typeof(MeshRenderer));
            instance.transform.SetParent(patch.transform, false);
            instance.transform.localPosition = origin;
            instance.transform.localRotation = Quaternion.Euler(0, angle, 0) * plant.transform.localRotation;
            instance.transform.localScale = Vector3.one * size;
            instance.GetComponent<MeshFilter>().sharedMesh = plant.GetComponent<MeshFilter>().sharedMesh;
            var renderer = instance.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderers[i] = renderer;
        }
        var lod = patch.GetComponent<LODGroup>();
        lod.SetLODs(new[] { new LOD(.056f, renderers) });
        lod.RecalculateBounds();
        lod.size = 13f;
    }

    static float TopOfStone(Vector3 anchor,Vector3[] vertices,int[] indices)
    {
        float top=float.NegativeInfinity;
        for(int i=0;i<indices.Length;i+=3)
        {
            var a=vertices[indices[i]];
            var b=vertices[indices[i+1]]-a;
            var c=vertices[indices[i+2]]-a;
            var normal=Vector3.Cross(b,c);
            if(normal.y<=Mathf.Max(.00001f,.18f*normal.magnitude))continue;
            var d=anchor-a;
            float u=(d.z*c.x-d.x*c.z)/normal.y;
            float v=(b.z*d.x-b.x*d.z)/normal.y;
            if(u>=0 && v>=0 && u+v<=1)top=Mathf.Max(top,a.y+u*b.y+v*c.y);
        }
        if(float.IsNegativeInfinity(top))throw new InvalidDataException("No ledge under temple plant at "+anchor);
        return top;
    }

    // Follow the inset stepped diamond in the original 768px seal artwork.
    // Bake the soft falloff here so the headset only samples one R8 texture.
    static Texture2D SealGlow()
    {
        const int size = 256;
        var contour = new Vector2[] {
            new(384,187), new(414,214), new(414,248), new(423,256),
            new(459,256), new(460,288), new(468,296), new(500,296),
            new(500,331), new(510,341), new(544,341), new(570,369)
        };
        var pixels = new byte[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float u = (x + .5f) * 768 / size;
            float v = 768 - (y + .5f) * 768 / size;
            var p = new Vector2(384 + Mathf.Abs(u - 384), 369 - Mathf.Abs(v - 369));
            float d2 = float.MaxValue;
            for (int j = 1; j < contour.Length; j++)
            {
                var delta = p - contour[j-1];
                var segment = contour[j] - contour[j-1];
                float t = Mathf.Clamp01(Vector2.Dot(delta, segment) / segment.sqrMagnitude);
                d2 = Mathf.Min(d2, (delta - t * segment).sqrMagnitude);
            }
            float core = Mathf.SmoothStep(1, 0, (Mathf.Sqrt(d2) - 4f) / 6f);
            pixels[y * size + x] = (byte)Mathf.RoundToInt(255 * (.76f * core + .24f * Mathf.Exp(-d2 / 740f)));
        }
        var mask = new Texture2D(size, size, TextureFormat.R8, true, true) {
            name = "Door switch inlay", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear
        };
        mask.SetPixelData(pixels, 0);
        mask.Apply(true, true);
        return mask;
    }

    static void AddDoor(AssetImportContext ctx, BinaryReader data, Shader shader)
    {
        const string sourcePath = "Assets/Models/azec/temple/temple_uvmapped_merged_door.fbx";
        const string sealPath = AztecTempleMasonry.Folder + "Temple door seal.jpg";
        ctx.DependsOnArtifact(sourcePath);
        ctx.DependsOnSourceAsset(sealPath);
        var original = AssetDatabase.LoadAllAssetsAtPath(sourcePath).OfType<Mesh>().Single();
        var seal = Object.Instantiate(original);
        seal.name = "Carved door slab";
        var finish = new Material(shader) { name = "Carved door sandstone", mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(sealPath) };
        if (!finish.mainTexture) throw new InvalidDataException("Missing temple seal artwork.");
        finish.EnableKeyword("_TEMPLE_SLAB");
        var glow = SealGlow();
        ctx.AddObjectToAsset("sealGlow", glow);
        finish.SetTexture("_Mineral", glow);
        var corners = new Color[4];
        for (int i=0; i<corners.Length; i++)
            corners[i] = new Color(data.ReadSingle(),data.ReadSingle(),data.ReadSingle());
        var bounds=seal.bounds;
        var points=seal.vertices;
        var normals=seal.normals;
        var uv=new Vector2[points.Length];
        var colors=new Color32[points.Length];
        for (int i=0; i<points.Length; i++)
        {
            float u=Mathf.InverseLerp(bounds.min.z,bounds.max.z,points[i].z);
            float v=Mathf.InverseLerp(bounds.min.y,bounds.max.y,points[i].y);
            bool front=normals[i].x>.85f;
            uv[i]=front?new Vector2(u,v):new Vector2(.02f+.018f*u,.10f+.76f*v);
            var c=Color.Lerp(Color.Lerp(corners[0],corners[1],u),Color.Lerp(corners[2],corners[3],u),v);
            if (!front) c*=.84f;
            c.a=1;
            colors[i]=c;
        }
        seal.uv=uv;
        seal.colors32=colors;
        ctx.AddObjectToAsset("slab",seal);
        ctx.AddObjectToAsset("sealFinish",finish);
    }
}
