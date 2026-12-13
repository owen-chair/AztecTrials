using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using LightReader = PlantMaterialShadeTool.LightmapTextureReader;

// Fit openings offline. Only the packed strips, one small profile atlas and
// their shared material are needed by the forest visibility sectors at runtime.
internal sealed class AztecJungleSunbeams
{
    const string MaterialFile = AztecJungleCourse.Folder + "Evening sunbeams.mat";
    const string MeshFile = AztecJungleCourse.Folder + "Evening sunbeams.asset";
    const string Profiles = AztecJungleCourse.Folder + "Canopy openings.asset";
    const string ChildName = "Evening sunbeams";
    const float Tile = AztecJungleForest.Tile;
    // Keep the bright core at its measured scale. Trim the low-energy halo
    // from the geometry and profile together to avoid blending empty pixels.
    const float ProfileWidth = .8f;
    const float ProfileLength = .9f;
    readonly AztecJunglePath path = new AztecJunglePath();
    readonly Vector3 sun, horizontal, across, rise;
    readonly List<Patch> candidates = new List<Patch>();

    struct Patch
    {
        public Vector3 target;
        public float station, length, width, height, strength, score;
    }

    [MenuItem("Tools/Environment/Jungle river/Canopy shadows/5. Fit sunbeams")]
    internal static void Fit()
    {
        var scene = SceneManager.GetActiveScene();
        if (scene.path != AztecRoadLightExport.World || EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Fit sunbeams in the open Aztec world in Edit mode.");
        var forest = scene.GetRootGameObjects().Single(go => go.name == "start hill").transform.Find(AztecJungleForest.Root);
        if (!forest || PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(forest) != AztecJungleCourse.Prefab)
            throw new InvalidOperationException("Install the jungle river before fitting sunbeams.");
        var roads = AztecRoadLightExport.Surfaces(scene).Take(4).ToArray();
        var fit = new AztecJungleSunbeams(roads[0].sharedMaterial.GetVector("_RoadSun"));
        foreach (var road in roads) fit.SurveyRoad(road);
        fit.SurveyLeaves(forest, roads[0].sharedMaterial);
        fit.Bake();
    }

    AztecJungleSunbeams(Vector3 direction)
    {
        sun = direction.normalized;
        if (sun.y <= .05f || sun.y >= .99f)
            throw new InvalidDataException("Apply the evening road lighting before fitting sunbeams.");
        horizontal = Vector3.ProjectOnPlane(sun, Vector3.up).normalized;
        across = Vector3.Cross(sun, Vector3.up).normalized;
        rise = Vector3.Cross(across, sun);
    }

    void SurveyRoad(MeshRenderer surface)
    {
        var source = new AztecJungleTerrain.Source(surface.transform, surface.GetComponent<MeshFilter>().sharedMesh);
        var chart = new AztecJungleTerrain.GroundChart(new[] { source });
        var material = surface.sharedMaterial;
        var map = material.GetVector("_RoadMapST");
        using var light = new LightReader((Texture2D)material.GetTexture("_RoadCanopy"));
        float Sunlight(Vector3 p) => light.GetPixelBilinear(p.x * map.x + map.z, p.z * map.y + map.w).r;
        for (float s = 42; s < path.Length - 55; s += .75f)
        {
            for (float right = -3; right < 14; right += .75f)
            {
                var sample = path.At(s, -right, 0);
                if (!chart.Sample(sample.x, sample.z, out var ground) || ground.n.y < .72f) continue;
                Consider(ground.p, s, right, Sunlight, false);
            }
        }
    }

    void SurveyLeaves(Transform forest, Material material)
    {
        var map = material.GetVector("_CanopyMapST");
        var height = material.GetVector("_CanopyHeight");
        using var depth = new LightReader((Texture2D)material.GetTexture("_EveningCanopy"));
        float Sunlight(Vector3 p) => depth.CanopySunlight(p, map, height);
        var leaves = AssetDatabase.LoadAllAssetsAtPath(AztecRiverbankImport.MeshAsset).OfType<Mesh>()
            .Where(m => m.name.EndsWith(" Leaves", StringComparison.Ordinal)).ToDictionary(m => m, m => m.vertices);
        for (int i = 0; i * Tile < path.Length; i++)
        {
            var area = forest.Find(AztecJungleForest.Area(i));
            foreach (var filter in area.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!filter.sharedMesh || !leaves.TryGetValue(filter.sharedMesh, out var vertices)) continue;
                var renderer = filter.GetComponent<MeshRenderer>();
                if (!renderer || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                var centre = renderer.bounds.center;
                float nearest = float.PositiveInfinity, station = 0;
                for (float s = i * Tile - 12; s < (i + 1) * Tile + 12; s += 2)
                {
                    float distance = (path.At(s, 0, centre.y) - centre).sqrMagnitude;
                    if (distance >= nearest) continue;
                    nearest = distance;
                    station = s;
                }
                if (station < 42 || station > path.Length - 55 || nearest > 22 * 22) continue;
                var lane = path.At(station, 0, 0);
                var right = path.At(station, -1, 0) - lane;
                var matrix = filter.transform.localToWorldMatrix;
                // Anchor to the sunlit tips of actual clumps on the far shoulder.
                for (int j = 0; j < vertices.Length; j += 4)
                {
                    var tip = matrix.MultiplyPoint3x4(vertices[j]);
                    if (tip.y < centre.y) continue;
                    float offset = Vector3.Dot(right, tip - lane);
                    if (offset > 7 && offset < 20) Consider(tip, station, offset, Sunlight, true);
                }
            }
        }
    }

    void Consider(Vector3 target, float station, float right, Func<Vector3, float> light, bool foliage)
    {
        float peak = light(target);
        if (peak < (foliage ? .56f : .43f)) return;
        var forward = path.Forward(station);
        float crossing = forward.x * sun.z - forward.y * sun.x;
        if (crossing < .5f) return;

        // Reject open sky and isolated bright texels. Measure the contiguous
        // sunlit footprint against the surrounding shade in two directions.
        Vector3 slope = foliage ? rise : horizontal;
        float Pair(Vector3 span) => .5f * (light(target - span) + light(target + span));
        float centre = .5f * peak + .25f * (Pair(across * .65f) + Pair(slope * (foliage ? .34f : 1.1f)));
        float surround = .5f * (Pair(across * 6) + Pair(slope * (foliage ? 2.9f : 8)));
        if (centre < .37f || centre - surround < .21f) return;
        float Radius(Vector3 step)
        {
            float reach = 0;
            for (int side = -1; side <= 1; side += 2)
                for (int i = 1; i <= 12; i++)
                {
                    if (light(target + step * (i * side)) < centre * .56f) break;
                    reach += .5f;
                }
            return (reach + .5f) * step.magnitude;
        }
        float width = Radius(across * .46f);
        // A long patch on flat dirt is the projection of a much thinner shaft.
        float height = Radius(slope * (foliage ? .25f : .75f)) * (foliage ? 1 : sun.y);
        if (height < .28f || width < .44f) return;
        float length = ProfileLength * Mathf.Clamp((right + 19) / crossing, 17, 43);
        candidates.Add(new Patch {
            target = target, station = station, length = length,
            width = ProfileWidth * Mathf.Clamp(.44f + 1.05f * width, .85f, 2.85f),
            height = ProfileWidth * Mathf.Clamp(.46f + 1.15f * height, .85f, 2.25f),
            strength = Mathf.Clamp01(centre * 1.16f),
            score = centre - .44f * surround + .07f * Mathf.Min(height, 1.5f) + (foliage ? 0 : .19f)
        });
    }

    void Bake()
    {
        var selected = new List<Patch>();
        foreach (var patch in candidates.OrderByDescending(p => p.score))
        {
            // One strip carries the entire bundle of small streaks through a gap.
            if (selected.Any(p => Mathf.Abs(p.station - patch.station) < 16 ||
                Vector3.ProjectOnPlane(p.target - patch.target, sun).sqrMagnitude < 12 * 12)) continue;
            selected.Add(patch);
        }
        if (selected.Count == 0) throw new InvalidDataException("No sunlit openings found on the river.");
        var shader = Shader.Find("Aztec/Jungle Sunbeams");
        if (!shader || ShaderUtil.ShaderHasError(shader)) throw new InvalidDataException("Sunbeam shader unavailable.");
        var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialFile);
        if (!material)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, MaterialFile);
        }
        material.mainTexture = BakeProfiles();
        material.SetVector("_Sun", sun);
        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssetIfDirty(material);

        if (!AssetDatabase.LoadMainAssetAtPath(MeshFile))
            AssetDatabase.CreateAsset(new Mesh { name = ChildName }, MeshFile);
        var meshes = SectorMeshes();
        foreach (var group in selected.GroupBy(p => Mathf.FloorToInt(p.station / Tile)))
        {
            string name = AztecJungleForest.Area(group.Key);
            var mesh = Pack(name, group);
            if (meshes.TryGetValue(name, out var old)) AztecJungleCourse.UpdateMesh(old, mesh);
            else AssetDatabase.AddObjectToAsset(mesh, MeshFile);
            meshes.Remove(name);
        }
        foreach (var retired in meshes.Values) UnityEngine.Object.DestroyImmediate(retired, true);
        AssetDatabase.SaveAssetIfDirty(new GUID(AssetDatabase.AssetPathToGUID(MeshFile)));
        // Updating the existing mesh assets in place is sufficient unless a
        // sector gained or lost its last opening. Avoid repacking the forest.
        if (NeedsInstall(material)) Install();
        SceneView.RepaintAll();
        Debug.Log($"Fitted {selected.Count} sunbeams to the river canopy.");
    }

    static bool NeedsInstall(Material material)
    {
        var meshes = SectorMeshes();
        var forest = AssetDatabase.LoadAssetAtPath<GameObject>(AztecJungleCourse.Prefab);
        foreach (Transform area in forest.transform)
        {
            var child = area.Find(ChildName);
            if (!meshes.TryGetValue(area.name, out var mesh))
            {
                if (child) return true;
                continue;
            }
            if (!child || !child.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh != mesh ||
                !child.TryGetComponent<MeshRenderer>(out var renderer) || renderer.sharedMaterial != material)
                return true;
        }
        return false;
    }

    static void Install()
    {
        var prefab = PrefabUtility.LoadPrefabContents(AztecJungleCourse.Prefab);
        try
        {
            Attach(prefab.transform);
            if (!PrefabUtility.SaveAsPrefabAsset(prefab, AztecJungleCourse.Prefab))
                throw new IOException("Unable to save sunbeams on the jungle river.");
        }
        finally { PrefabUtility.UnloadPrefabContents(prefab); }
    }

    Mesh Pack(string name, IEnumerable<Patch> patches)
    {
        var positions = new List<Vector3>();
        var strips = new List<Vector4>();
        var openings = new List<Vector3>();
        var indices = new List<int>();
        var bounds = new Bounds(patches.First().target, Vector3.zero);
        foreach (var patch in patches)
        {
            int first = positions.Count;
            int profile = Mathf.FloorToInt(patch.station * 1.7f) % 8;
            bounds.Encapsulate(patch.target);
            bounds.Encapsulate(patch.target + patch.length * sun);
            for (int corner = 0; corner < 4; corner++)
            {
                positions.Add(patch.target);
                strips.Add(new Vector4((corner & 1) * 2 - 1, corner / 2, patch.length, profile));
                openings.Add(new Vector3(patch.width, patch.height, patch.strength));
            }
            indices.AddRange(new[] { first, first + 2, first + 1, first + 1, first + 2, first + 3 });
        }
        var mesh = new Mesh { name = name };
        mesh.SetVertices(positions);
        mesh.SetUVs(0, strips);
        mesh.SetUVs(1, openings);
        mesh.SetTriangles(indices, 0);
        bounds.Expand(6);
        mesh.bounds = bounds;
        var submesh = mesh.GetSubMesh(0);
        submesh.bounds = bounds;
        mesh.SetSubMesh(0, submesh, UnityEngine.Rendering.MeshUpdateFlags.DontRecalculateBounds);
        return mesh;
    }

    static Dictionary<string, Mesh> SectorMeshes() => AssetDatabase.LoadAllAssetsAtPath(MeshFile)
        .OfType<Mesh>().Where(m => AssetDatabase.IsSubAsset(m)).ToDictionary(m => m.name);

    internal static void Attach(Transform root)
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialFile);
        if (!material) return;
        var meshes = SectorMeshes();
        foreach (Transform area in root)
        {
            var child = area.Find(ChildName);
            if (!meshes.TryGetValue(area.name, out var mesh))
            {
                if (child) UnityEngine.Object.DestroyImmediate(child.gameObject);
                continue;
            }
            if (!child) child = AztecJungleForest.Child(area, ChildName);
            if (!child.TryGetComponent<MeshFilter>(out var filter)) filter = child.gameObject.AddComponent<MeshFilter>();
            if (!child.TryGetComponent<MeshRenderer>(out var renderer)) renderer = child.gameObject.AddComponent<MeshRenderer>();
            filter.sharedMesh = mesh;
            renderer.sharedMaterial = material;
            AztecJungleForest.Cheap(renderer);
        }
    }

    // Several broken bands of light plus a soft penumbra, all in one R8 lookup.
    static Texture2D BakeProfiles()
    {
        const int width = 128, rows = 48, variants = 8;
        var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(Profiles);
        if (!texture)
        {
            texture = new Texture2D(width, rows * variants, TextureFormat.R8, true, true);
            AssetDatabase.CreateAsset(texture, Profiles);
        }
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;
        var pixels = new byte[width * rows * variants];
        float Smooth(float x) => Mathf.SmoothStep(0, 1, x);
        for (int profile = 0; profile < variants; profile++)
        for (int y = 0; y < rows; y++)
        for (int x = 0; x < width; x++)
        {
            float along = y / (rows - 1f);
            float offset = 2f * x / (width - 1) - 1;
            float seed = 3.71f * profile + .23f;
            float u = offset * ProfileWidth * (.88f + .31f * along * ProfileLength);
            float wide = Mathf.PerlinNoise(4.2f * u + 27, seed);
            float streaks = Mathf.PerlinNoise(15 * u + 48, seed + .13f * along);
            float air = Mathf.PerlinNoise(2 * u + seed, 5.3f * along + seed);
            float density = .09f + 1.7f * wide * wide + .62f * streaks * streaks;
            float envelope = Mathf.Exp(-3.25f * u * u) * Smooth((1 - Mathf.Abs(offset)) * 5);
            float ends = Smooth(along * 7 * ProfileLength) * Smooth((1 - along) * 5);
            float light = density * envelope * ends * (.58f + .8f * air);
            pixels[(profile * rows + y) * width + x] = (byte)Mathf.RoundToInt(255 * Mathf.Clamp01(light));
        }
        texture.SetPixelData(pixels, 0);
        texture.Apply(true);
        EditorUtility.SetDirty(texture);
        AssetDatabase.SaveAssetIfDirty(texture);
        return texture;
    }
}
