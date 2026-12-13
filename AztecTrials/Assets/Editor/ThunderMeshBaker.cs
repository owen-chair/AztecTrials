using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>Update the existing mesh sub-assets in place after exporting the editable Blender file.</summary>
public static class ThunderMeshBaker
{
    internal const string Author = "Assets/Editor/Thunder Authoring/Thunder.fbx";
    internal const string Library = "Assets/Models/AztecThunder/Thunder Geometry.asset";
    private static readonly string[] LinkNames = { "Lower", "Upper", "Sleeve", "Rod", "Spring" };

    [MenuItem("Aztec Trials/Rebake Thunder meshes from FBX")]
    public static void Rebuild()
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Author);
        if (!model) throw new InvalidOperationException("The Thunder authoring FBX is missing.");
        var source = model.GetComponentsInChildren<MeshFilter>(true).ToDictionary(f => f.name);
        var chassis = AssetDatabase.LoadAssetAtPath<GameObject>(AztecTruckSetup.Prefab).GetComponentInChildren<AztecTruck>(true);
        var basis = AuthorToChassis(model.transform);
        var output = new Dictionary<Mesh, Mesh>();
        var additions = new List<Mesh>();

        try
        {
            var rigidMeshes = chassis.GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh)
                .Where(m => m && AssetDatabase.GetAssetPath(m) == Library).Distinct();
            foreach (var target in rigidMeshes)
            {
                var key = AssetDatabase.IsMainAsset(target) ? "L0_Body" : target.name;
                output.Add(target, ConvertMesh(source[key], basis, true));
            }

            foreach (var skin in chassis.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (AssetDatabase.GetAssetPath(skin.sharedMesh) != Library) continue;
                output.Add(skin.sharedMesh, BakeLinks(skin, source, basis));
            }

            // The first cabin bake precedes fitting the new renderers to the prefab.
            var libraryMeshes = AssetDatabase.LoadAllAssetsAtPath(Library).OfType<Mesh>().ToDictionary(m => m.name);
            foreach (var key in new[] { "L0_Interior", "L1_Interior", "L2_Interior", "L0_GrappleSlider", "L0_GunnerFireCap", "L0_GunnerSightCap", "L0_Barrel", "L1_Barrel", "L2_Barrel", "L1_TreadWheel" })
            {
                libraryMeshes.TryGetValue(key, out var target);
                if (target && output.ContainsKey(target)) continue;
                if (!target)
                {
                    target = new Mesh { name = key };
                    additions.Add(target);
                }
                output.Add(target, ConvertMesh(source[key], basis, true));
            }

            // Resolve every part before updating any asset. The GUIDs and file IDs remain stable.
            foreach (var pair in output)
            {
                pair.Value.name = pair.Key.name;
                ReplaceGeometry(pair.Key, pair.Value);
                EditorUtility.SetDirty(pair.Key);
            }
            foreach (var mesh in additions) AssetDatabase.AddObjectToAsset(mesh, Library);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(Library, ImportAssetOptions.ForceUpdate);
            FitDistanceLods(source, basis);
            Debug.Log($"Rebaked {output.Count} Thunder meshes from the Blender export.");
        }
        finally
        {
            foreach (var mesh in output.Values) Object.DestroyImmediate(mesh);
            foreach (var mesh in additions)
                if (!AssetDatabase.Contains(mesh)) Object.DestroyImmediate(mesh);
        }
    }

    private static void ReplaceGeometry(Mesh target, Mesh source)
    {
        // Rebuild the native vertex buffers as well as the serialized submesh descriptors.
        // CopySerialized can leave an existing skinned mesh with its old vertex count.
        target.Clear(false);
        target.indexFormat = source.indexFormat;
        target.vertices = source.vertices;
        target.normals = source.normals;
        target.tangents = source.tangents;
        target.colors32 = source.colors32;
        target.uv = source.uv;
        target.bindposes = source.bindposes;
        if (source.boneWeights.Length > 0) target.boneWeights = source.boneWeights;
        target.subMeshCount = source.subMeshCount;
        for (int i = 0; i < source.subMeshCount; i++)
            target.SetIndices(source.GetIndices(i), source.GetTopology(i), i, false);
        if (target.name.EndsWith("_Wheel", StringComparison.Ordinal) || target.name == "L1_TreadWheel")
            WeldPaintedWheel(target);
        target.bounds = source.bounds;
    }

    internal static Matrix4x4 AuthorToChassis(Transform model)
    {
        var guides = model.GetComponentsInChildren<Transform>(true)
            .Where(t => t.name.StartsWith("Guide_", StringComparison.Ordinal)).ToDictionary(t => t.name);
        Vector3 origin = guides["Guide_ZERO"].position;
        var frame = Matrix4x4.identity;
        frame.SetColumn(0, guides["Guide_X"].position - origin);
        frame.SetColumn(1, guides["Guide_Y"].position - origin);
        frame.SetColumn(2, guides["Guide_Z"].position - origin);
        frame.SetColumn(3, new Vector4(origin.x, origin.y, origin.z, 1f));
        if (Mathf.Abs(frame.determinant) < .00001f) throw new InvalidOperationException("Invalid metre guides in Thunder.fbx.");
        return frame.inverse;
    }

    private static Mesh ConvertMesh(MeshFilter source, Matrix4x4 basis, bool relativeToPivot)
    {
        var toChassis = basis * source.transform.localToWorldMatrix;
        var toNormal = toChassis.inverse.transpose;
        var pivot = relativeToPivot ? toChassis.MultiplyPoint3x4(Vector3.zero) : Vector3.zero;
        var mesh = Object.Instantiate(source.sharedMesh);
        mesh.vertices = mesh.vertices.Select(v => toChassis.MultiplyPoint3x4(v) - pivot).ToArray();
        mesh.normals = mesh.normals.Select(n => toNormal.MultiplyVector(n).normalized).ToArray();
        if (toChassis.determinant < 0f)
        {
            var indices = mesh.triangles;
            for (int i = 0; i < indices.Length; i += 3)
            {
                int first = indices[i];
                indices[i] = indices[i + 1];
                indices[i + 1] = first;
            }
            mesh.triangles = indices;
        }
        mesh.RecalculateBounds();
        return mesh;
    }

    private static void WeldPaintedWheel(Mesh wheel)
    {
        // Imported lightmap UV seams split the rim and lug vertices even after
        // the bake strips UV1. Match all four attributes read by the wheel shader.
        if (wheel.subMeshCount != 1 || wheel.GetTopology(0) != MeshTopology.Triangles) return;
        int channels = wheel.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Tangent) ? 5 : 4;
        if (wheel.vertexAttributeCount != channels || wheel.blendShapeCount != 0) return;
        var positions = wheel.vertices;
        var normals = wheel.normals;
        var uvs = wheel.uv;
        var colours = wheel.colors32;
        int count = positions.Length;
        if (normals.Length != count || uvs.Length != count || colours.Length != count) return;

        var unique = new Dictionary<(Vector3, Vector3, Vector2, Color32), int>(count);
        var remap = new int[count];
        for (int i = 0; i < count; i++)
        {
            var key = (positions[i], normals[i], uvs[i], colours[i]);
            if (!unique.TryGetValue(key, out int index))
            {
                index = unique.Count;
                unique.Add(key, index);
                positions[index] = positions[i];
                normals[index] = normals[i];
                uvs[index] = uvs[i];
                colours[index] = colours[i];
            }
            remap[i] = index;
        }

        var triangles = wheel.triangles;
        for (int i = 0; i < triangles.Length; i++) triangles[i] = remap[triangles[i]];
        wheel.Clear(false);
        wheel.SetVertices(positions, 0, unique.Count);
        wheel.SetNormals(normals, 0, unique.Count);
        wheel.SetUVs(0, uvs, 0, unique.Count);
        wheel.SetColors(colours, 0, unique.Count);
        wheel.SetTriangles(triangles, 0, false);
    }

    // Wheel geometry lasts longer than small body details. Both native groups
    // measure from the same chassis-space point, even as their wheels articulate.
    private static void FitDistanceLods(Dictionary<string, MeshFilter> source, Matrix4x4 basis)
    {
        var root = PrefabUtility.LoadPrefabContents(AztecTruckSetup.Prefab);
        try
        {
            var truck = root.GetComponentInChildren<AztecTruck>(true);
            var body = truck.GetComponentsInChildren<LODGroup>(true).Single(g => g.name == "Thunder coachwork");
            var wheelRoot = body.transform.Find("Wheel tread LOD");
            if (!wheelRoot)
            {
                wheelRoot = new GameObject("Wheel tread LOD").transform;
                wheelRoot.SetParent(body.transform, false);
            }
            var wheels = wheelRoot.GetComponent<LODGroup>();
            if (!wheels) wheels = wheelRoot.gameObject.AddComponent<LODGroup>();
            var fieldWheel = AssetDatabase.LoadAllAssetsAtPath(Library).OfType<Mesh>().Single(m => m.name == "L1_TreadWheel");
            var names = new[] { "L0_Wheel", "L1_TreadWheel", "L1_Wheel", "L2_Wheel" };
            var tyres = new Renderer[names.Length][];
            for (int level = 0; level < names.Length; level++)
            {
                tyres[level] = new Renderer[4];
                for (int i = 0; i < 4; i++)
                {
                    var hub = truck.wheelHubs[i];
                    var wheel = hub.Find(names[level]);
                    if (!wheel && level == 1)
                    {
                        wheel = Object.Instantiate(hub.Find("L1_Wheel"), hub, false);
                        wheel.name = names[level];
                    }
                    if (level == 1) wheel.GetComponent<MeshFilter>().sharedMesh = fieldWheel;
                    tyres[level][i] = wheel.GetComponent<MeshRenderer>();
                }
            }
            var levels = body.GetLODs();
            var wheelSet = new HashSet<Renderer>(tyres.SelectMany(level => level));
            Vector3 center = body.localReferencePoint;
            // At 60-degree vertical FOV and LOD bias 2 this reference size
            // produces relative screen height 3 / distance in metres.
            const float size = 1.7320508f;
            const float last = .012f * size / 5.768759f;
            var bodyHeights = new[]{3f / 3.5f, 3f / 15f, last};
            for (int i = 0; i < levels.Length; i++)
            {
                levels[i].renderers = levels[i].renderers.Where(r => !wheelSet.Contains(r)).ToArray();
                levels[i].screenRelativeTransitionHeight = bodyHeights[i];
            }
            body.SetLODs(levels);
            var wheelHeights = new[]{3f / 5f, 3f / 7.5f, 3f / 15f, last};
            wheels.SetLODs(tyres.Select((rs,i) => new LOD(wheelHeights[i], rs)).ToArray());
            body.localReferencePoint = wheels.localReferencePoint = center;
            body.size = wheels.size = size;
            foreach (var skin in truck.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!skin.sharedMesh || AssetDatabase.GetAssetPath(skin.sharedMesh) != Library) continue;
                if (!skin.bones.Contains(truck.transform)) skin.bones = skin.bones.Append(truck.transform).ToArray();
                string prefix = skin.sharedMesh.name.Substring(0, 2);
                var bounds = skin.localBounds;
                var fixedGear = source[prefix + "_FixedGear"];
                var toChassis = basis * fixedGear.transform.localToWorldMatrix;
                foreach (var v in fixedGear.sharedMesh.vertices) bounds.Encapsulate(toChassis.MultiplyPoint3x4(v));
                skin.localBounds = bounds;
            }
            PrefabUtility.SaveAsPrefabAsset(root, AztecTruckSetup.Prefab);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void AddFixedGear(MeshFilter source, Matrix4x4 basis, int chassisBone,
                                     List<CombineInstance> parts, List<BoneWeight> weights)
    {
        var gear = ConvertMesh(source, basis, false);
        parts.Add(new CombineInstance { mesh = gear });
        var weight = new BoneWeight { boneIndex0 = chassisBone, weight0 = 1f };
        for (int i = 0; i < gear.vertexCount; i++) weights.Add(weight);
    }

    // At distant LOD the hub-travel transforms still follow the networked wheel
    // stroke. Blend the four light coilovers between those hubs and the chassis,
    // so distant suspension needs no additional Udon transform updates.
    private static Mesh BakeDistantCoils(SkinnedMeshRenderer skin, Dictionary<string, MeshFilter> source, Matrix4x4 basis)
    {
        var truck = skin.GetComponentInParent<AztecTruck>(true);
        var bones = skin.bones;
        if (!truck || bones.Length != 5 || bones[0] != truck.transform)
            throw new InvalidOperationException("Invalid far suspension chassis binding.");
        var parts = new List<CombineInstance>();
        var weights = new List<BoneWeight>();
        try
        {
            for (int wheel = 0; wheel < 4; wheel++)
            {
                var hub = truck.travelPivots[wheel];
                if (bones[wheel + 1] != hub) throw new InvalidOperationException("Invalid far suspension hub order.");
                int arm = wheel * 3;
                var hubRest = truck.transform.InverseTransformPoint(hub.position);
                var armRoot = truck.suspensionFixedPins[arm];
                var armEnd = hubRest + truck.suspensionHubPins[arm];
                var top = truck.suspensionFixedPins[arm + 2];
                var foot = hubRest + truck.suspensionHubPins[arm + 2];
                float lever = Mathf.InverseLerp(armRoot.x, armEnd.x, foot.x);
                foot.y = Mathf.Lerp(armRoot.y, armEnd.y, lever);
                var span = foot - top;
                if (span.sqrMagnitude < .01f) throw new InvalidOperationException("Invalid far shock span.");
                var part = ConvertMesh(source["L2_Spring" + wheel], basis, false);
                parts.Add(new CombineInstance { mesh = part });
                foreach (var vertex in part.vertices)
                {
                    float along = Mathf.Clamp01(Vector3.Dot(vertex - top, span) / span.sqrMagnitude);
                    float hubWeight = along * lever;
                    // Unity expects the strongest influence first.
                    var weight = hubWeight <= .5f
                        ? new BoneWeight { boneIndex0 = 0, weight0 = 1f - hubWeight, boneIndex1 = wheel + 1, weight1 = hubWeight }
                        : new BoneWeight { boneIndex0 = wheel + 1, weight0 = hubWeight, boneIndex1 = 0, weight1 = 1f - hubWeight };
                    weights.Add(weight);
                }
            }
            AddFixedGear(source["L2_FixedGear"], basis, 0, parts, weights);
            var result = new Mesh();
            result.CombineMeshes(parts.ToArray(), true, false);
            result.boneWeights = weights.ToArray();
            result.bindposes = bones.Select(b => b.worldToLocalMatrix * skin.transform.localToWorldMatrix).ToArray();
            result.RecalculateBounds();
            return result;
        }
        finally
        {
            foreach (var part in parts) Object.DestroyImmediate(part.mesh);
        }
    }

    private static Mesh BakeLinks(SkinnedMeshRenderer skin, Dictionary<string, MeshFilter> source, Matrix4x4 basis)
    {
        string level = skin.sharedMesh.name.Split('_')[0];
        if (level == "L2") return BakeDistantCoils(skin, source, basis);
        var parts = new List<CombineInstance>();
        var weights = new List<BoneWeight>();
        try
        {
            for (int wheel = 0; wheel < 4; wheel++)
            {
                for (int link = 0; link < LinkNames.Length; link++)
                {
                    var part = ConvertMesh(source[$"{level}_{LinkNames[link]}{wheel}"], basis, false);
                    parts.Add(new CombineInstance { mesh = part });
                    var weight = new BoneWeight { boneIndex0 = wheel * LinkNames.Length + link, weight0 = 1f };
                    for (int i = 0; i < part.vertexCount; i++) weights.Add(weight);
                }
            }
            var chassis = skin.GetComponentInParent<AztecTruck>(true).transform;
            var bones = skin.bones;
            if (bones.Length == 20) bones = bones.Append(chassis).ToArray();
            if (bones.Length != 21 || bones[20] != chassis) throw new InvalidOperationException("Invalid suspension chassis bone.");
            AddFixedGear(source[level + "_FixedGear"], basis, 20, parts, weights);
            var result = new Mesh();
            result.CombineMeshes(parts.ToArray(), true, false);
            result.boneWeights = weights.ToArray();
            result.bindposes = bones.Select(b => b.worldToLocalMatrix * skin.transform.localToWorldMatrix).ToArray();
            result.RecalculateBounds();
            return result;
        }
        finally
        {
            foreach (var part in parts) Object.DestroyImmediate(part.mesh);
        }
    }
}
