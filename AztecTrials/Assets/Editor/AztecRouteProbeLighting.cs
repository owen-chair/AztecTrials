using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// The road and the rooms use custom baked shaders. Unity's GI bake can't see
// their lighting. Author the diffuse probes from the same sources in Edit mode.
internal static class AztecRouteProbeLighting
{
    [MenuItem("Tools/Environment/Refresh vehicle probe lighting")]
    internal static void Refresh()
    {
        var scene = SceneManager.GetActiveScene();
        var data = Lightmapping.lightingDataAsset;
        if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path != AztecRoadLightExport.World ||
            !data || LightmapSettings.lightmaps.Length != 0)
            throw new InvalidOperationException("Open the probe-only Aztec world in Edit mode.");
        var asset = AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(data)).OfType<LightProbes>().Single();
        var live = LightmapSettings.lightProbes;
        var groups = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<LightProbeGroup>(true));
        var positions = asset.positions;
        var points = groups.SelectMany(g => g.probePositions.Select(g.transform.TransformPoint)).ToArray();
        // Tetrahedralisation nudges coplanar points by up to a couple of centimetres.
        if (!live || !live.positions.SequenceEqual(positions) || points.Length != positions.Length ||
            positions.Any(v => !points.Any(p => (p - v).sqrMagnitude < .025f * .025f)))
            throw new InvalidOperationException("Rebuild the probe topology first. This command only updates existing samples.");
        var coefficients = Illuminate(scene, positions);
        Undo.RecordObject(asset, "Refresh vehicle probes");
        asset.bakedProbes = coefficients;
        if (live != asset) live.bakedProbes = coefficients;
        EditorUtility.SetDirty(asset);
        AssetDatabase.SaveAssetIfDirty(asset);
        SceneView.RepaintAll();
    }

    // Filter the fine canopy pattern to a car-sized patch so motion between
    // neighbouring samples reads as passing through pools of shade.
    sealed class RoadSection
    {
        readonly MeshCollider ground;
        readonly Vector4 registration;
        readonly Texture2D map;

        internal RoadSection(MeshRenderer road)
        {
            ground = road.GetComponent<MeshCollider>();
            var material = road.sharedMaterial;
            registration = material.GetVector("_RoadMapST");
            var source = material.GetTexture("_RoadCanopy");
            if (!source) throw new InvalidOperationException("Missing canopy on " + road.name);
            const int n = 256;
            var target = RenderTexture.GetTemporary(n, n, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var previous = RenderTexture.active;
            try
            {
                Graphics.Blit(source, target);
                RenderTexture.active = target;
                map = new Texture2D(n, n, TextureFormat.RGBA32, false, true) { wrapMode = TextureWrapMode.Clamp };
                map.ReadPixels(new Rect(0, 0, n, n), 0, 0);
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
            }
        }

        internal void Release() => Object.DestroyImmediate(map);

        internal bool Sample(Vector3 p, Vector3 sun, out float light)
        {
            light = 0;
            var ray = new Ray(new Vector3(p.x, 220, p.z), Vector3.down);
            if (!ground.Raycast(ray, out var hit, 200)) return false;
            float h = Mathf.Clamp(p.y - hit.point.y, 0, 5);
            // Project down the same low-angle light ray to the ground shadow.
            var at = p - sun * (h / sun.y);
            float Sun(Vector3 v) => map.GetPixelBilinear(v.x * registration.x + registration.z,
                v.z * registration.y + registration.w).r;
            light = .35f * Sun(p) + .35f * Sun(at) + .30f * Sun((p + at) * .5f);
            return true;
        }
    }

    static float Fade(float a, float b, float x) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, x));

    static SphericalHarmonicsL2 Outside(Vector3 p, Vector3 sun, List<RoadSection> sections)
    {
        float visible = .64f;
        foreach (var section in sections)
            if (section.Sample(p, sun, out var coverage)) { visible = coverage; break; }

        // The enclosed room at the cable landing has its own masked doorway.
        // Keep the threshold warm but leave a low fill behind the door.
        float room = Fade(1024, 1031, p.z) * Fade(1057, 1050, p.z) *
                     Fade(0, 8, p.x) * Fade(34, 26, p.x) * Fade(165, 168, p.y) * Fade(180, 174, p.y);
        float fill = 1 - .90f * room;
        float key = (.135f + 1.08f * visible) * (1 - room);
        var sh = new SphericalHarmonicsL2();
        sh.AddAmbientLight(new Color(.245f, .25f, .23f) * (fill * (1 + .23f * visible)));
        sh.AddDirectionalLight(Vector3.up, new Color(.69f, .80f, .94f), .27f * fill);
        sh.AddDirectionalLight(sun, new Color(1, .75f, .49f), key);
        sh.AddDirectionalLight(Vector3.down, new Color(.94f, .49f, .26f), .029f * fill);
        return sh;
    }

    static SphericalHarmonicsL2 Tunnel(Vector3 p, Vector3[] flames)
    {
        bool sandstone = p.z > 3120 && p.x < 580;
        var fire = sandstone ? (Color)SandyPassageLight.Fire : new Color(1, .44f, .18f);
        var sh = new SphericalHarmonicsL2();
        var ambient = sandstone ? (Color)SandyPassageLight.Ambient : new Color(.036f, .030f, .024f);
        var drop = p - new Vector3(369.8f, 1.2f, 3206.9f);
        float along = .80f * Vector3.Dot(drop, AztecLavaCaveStone.Run) - .60f * drop.y;
        float shaft = Fade(-1.5f, 5.5f, along) * Fade(34, 24, along) *
                      Fade(9, 5, Mathf.Abs(Vector3.Dot(drop, AztecLavaCaveStone.Across)));
        float bounce = 0;
        foreach (var source in flames)
        {
            var delta = source - p;
            float d2 = delta.sqrMagnitude;
            if (d2 > 19 * 19 || d2 < .0001f) continue;
            float reach = 1 - d2 / (19 * 19);
            float energy = reach * reach / (1 + .19f * d2);
            sh.AddDirectionalLight(delta.normalized, fire, .73f * energy);
            bounce += .15f * energy;
        }
        sh.AddAmbientLight(ambient * 1.5f + fire * bounce);
        return sh * (1 - .925f * shaft);
    }

    static SphericalHarmonicsL2 Cavern(Vector3 p, Vector3[] pools)
    {
        var sh = new SphericalHarmonicsL2();
        var opening = AztecLavaCaveStone.Eye - p;
        float moon = Mathf.Exp(-.00043f * (opening.x * opening.x + 1.8f * opening.z * opening.z));
        var pool = pools[0];
        foreach (var point in pools)
            if ((point - p).sqrMagnitude < (pool - p).sqrMagnitude) pool = point;
        float reach = Mathf.Exp(-.085f * Mathf.Max(0, Vector3.Distance(p, pool) - 6));
        float inside = Fade(121, 148, p.x) * Fade(342, 314, p.x);
        var heat = new Color(1, .27f, .054f) * (reach * inside);
        sh.AddAmbientLight(new Color(.027f, .031f, .044f) + heat * .17f);
        sh.AddDirectionalLight(opening.normalized, new Color(.43f, .68f, 1), .035f + .32f * moon);
        sh.AddDirectionalLight((pool - p).normalized, heat, 1.15f);
        return sh;
    }

    static Vector3[] ExposedLava(Transform room)
    {
        // Use the cave bake's exposed pools, excluding the buried lava plane.
        var temporary = new GameObject("Pool samples") { hideFlags = HideFlags.HideAndDontSave };
        try
        {
            var lava = room.Find("lava");
            temporary.transform.SetParent(lava, false);
            var liquid = temporary.AddComponent<MeshCollider>();
            liquid.sharedMesh = lava.GetComponent<MeshFilter>().sharedMesh;
            Physics.SyncTransforms();
            return AztecLavaCaveStone.LavaSamples(liquid, room.Find("cave").GetComponent<MeshCollider>(),
                room.Find("cave_midrock").GetComponent<MeshCollider>(), liquid.bounds.center.y);
        }
        finally { Object.DestroyImmediate(temporary); }
    }

    internal static SphericalHarmonicsL2[] Illuminate(Scene scene, Vector3[] positions)
    {
        var temple = scene.GetRootGameObjects().Single(r => r.name == "TempleInside").transform;
        var flames = temple.GetComponentsInChildren<Transform>(true)
            .Where(t => t.name == "Distant flame" || t.name.StartsWith("Torch_Sandy", StringComparison.Ordinal))
            .Select(t => t.name == "Distant flame" ? t.GetComponent<Renderer>().bounds.center :
                t.GetComponentInChildren<Light>(true).transform.position).ToArray();
        var pools = ExposedLava(temple.Find("jumpRoom"));
        var roads = AztecRoadLightExport.Surfaces(scene);
        Vector3 sun = roads[0].sharedMaterial.GetVector("_RoadSun");
        var sections = new List<RoadSection>();
        try
        {
            foreach (var r in roads) if (r.GetComponent<MeshCollider>()) sections.Add(new RoadSection(r));
            var values = new SphericalHarmonicsL2[positions.Length];
            for (int i = 0; i < positions.Length; i++)
            {
                var p = positions[i];
                if (p.z < 1500) values[i] = Outside(p, sun.normalized, sections);
                else if (p.x > 126 && p.x < 340 && p.z > 3180) values[i] = Cavern(p, pools);
                else values[i] = Tunnel(p, flames);
            }
            return values;
        }
        finally { foreach (var section in sections) section.Release(); }
    }
}
