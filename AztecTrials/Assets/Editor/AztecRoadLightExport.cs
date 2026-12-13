using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

// Export placed geometry and the original cutout UVs. The offline renderer uses
// the first LOD once per instance, independent of the current Scene camera.
internal static class AztecRoadLightExport
{
    internal const string Work = "Library/RoadCanopy/";
    internal const string Map = AztecJungleCourse.Folder + "Road canopy.png";
    internal const string Detail = AztecJungleCourse.Folder + "Leaf penumbra.png";
    internal const string World = "Assets/Scenes/VRCDefaultWorldScene.unity";

    internal static string SectionMap(int section) => section == 1 ? Map : AztecJungleCourse.Folder + "Road canopy " + section + ".png";

    internal static MeshRenderer[] Surfaces(Scene scene)
    {
        var roots = scene.GetRootGameObjects();
        var hill = roots.Single(root => root.name == "start hill").transform;
        var canyon = roots.Single(root => root.name == "temple canyon").transform;
        return Enumerable.Range(1, 5).Select(section => hill.Find("split" + section + "_1"))
            .Append(canyon.Find("rockplateau")).Select(surface => surface.GetComponent<MeshRenderer>()).ToArray();
    }

    [Serializable]
    internal class Registration
    {
        public Vector4[] sections;
        public Vector3 sun;
        public string[] luminanceMasks;
    }

    [MenuItem("Tools/Environment/Jungle river/Canopy shadows/1. Export placed canopy")]
    public static void Export() => Export(false);

    [MenuItem("Tools/Environment/Jungle river/Canopy shadows/3. Export outdoor foliage and terrain")]
    public static void ExportEvening() => Export(true);

    static void Export(bool evening)
    {
        var scene = SceneManager.GetActiveScene();
        if (scene.path != World || EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Open the Aztec world in Edit Mode before exporting its canopy.");
        var roads = Surfaces(scene);
        var roots = roads.Select(road => road.transform.root).Distinct().ToArray();
        var bounds = roads.First().bounds;
        foreach (var road in roads) bounds.Encapsulate(road.bounds);
        // The disc in the outdoor panorama is 18.6 degrees above the horizon at
        // longitude 26.8 degrees in texture space. Use its authored skybox rotation.
        var sky = RenderSettings.skybox;
        var rotation = sky && sky.HasProperty("_Rotation") ? sky.GetFloat("_Rotation") : 162f;
        var panoramaSun = Quaternion.AngleAxis(-(26.8f+rotation), Vector3.up) *
                          new Vector3(Mathf.Cos(18.6f*Mathf.Deg2Rad), Mathf.Sin(18.6f*Mathf.Deg2Rad), 0);
        var registration = new Registration {
            sections = roads.Select(road => road.bounds).Select(area =>
                new Vector4(area.min.x, area.min.z, area.max.x, area.max.z)).ToArray(),
            sun = RenderSettings.sun && RenderSettings.sun.isActiveAndEnabled ? -RenderSettings.sun.transform.forward :
                panoramaSun
        };
        if (registration.sun.y < .05f) throw new InvalidOperationException("The outdoor sun must be above the horizon.");
        var lowerLods = new HashSet<Renderer>();
        foreach (var group in roots.SelectMany(root => root.GetComponentsInChildren<LODGroup>(false))) {
            var levels = group.GetLODs();
            if (levels.Length > 1) lowerLods.UnionWith(levels.Skip(1).SelectMany(l => l.renderers).Except(levels[0].renderers));
        }
        var batches = new Dictionary<(Mesh mesh, int sub, string alpha, float cutoff, bool road), List<Matrix4x4>>();
        var physicalTree = AssetDatabase.LoadAssetAtPath<Mesh>(AztecRiverbankImport.Trees + "tree1/Tree 1 Branches.asset");
        bounds.Expand(250f);
        foreach (var r in roots.SelectMany(root => root.GetComponentsInChildren<MeshRenderer>(false))) {
            if (!r.enabled || lowerLods.Contains(r) || !bounds.Intersects(r.bounds)) continue;
            var mesh = r.GetComponent<MeshFilter>()?.sharedMesh;
            if (!mesh) continue;
            bool receiver = roads.Contains(r);
            var asset = AssetDatabase.GetAssetPath(mesh);
            bool canopy = asset.StartsWith(AztecRiverbankImport.Trees, StringComparison.Ordinal);
            bool rock = asset.EndsWith(".escarpment", StringComparison.OrdinalIgnoreCase) ||
                asset.StartsWith("Assets/Models/Other/RockPack1/model imports/", StringComparison.Ordinal);
            bool camp = asset.StartsWith("Assets/Models/Expedition Camp/", StringComparison.Ordinal) && r.bounds.size.sqrMagnitude > 2.25f;
            bool forestFloor = r.name == "Forest floor";
            bool masonry = r.sharedMaterial && r.sharedMaterial.shader.name == "Aztec/Weathered Temple Sandstone";
            if (!(receiver || canopy || rock || camp || forestFloor || masonry)) continue;
            if (physicalTree && canopy && r.sharedMaterial && r.sharedMaterial.shader.name == "Aztec/Jungle Tree Canopy"
                && mesh.name.StartsWith("Tree 1 ", StringComparison.Ordinal)) {
                // Some groves start at an impostor LOD. Cast the matching physical crown.
                mesh = physicalTree;
            }
            var materials = r.sharedMaterials;
            for (int i = 0; i < Mathf.Min(mesh.subMeshCount, materials.Length); i++) {
                var m = materials[i];
                if (!m || mesh.GetTopology(i) != MeshTopology.Triangles) continue;
                // Distance impostors and the painted jungle horizon are scenery, not physical occluders.
                if (m.IsKeywordEnabled("BANK_PATCH") || m.IsKeywordEnabled("BANK_SINGLE") ||
                    m.name == "Distant Bank" || m.name == "Forest interior") continue;
                string mask = "";
                float cutoff = 0;
                if (m.GetTag("RenderType", false) == "TransparentCutout" || canopy) {
                    if (!m.HasProperty("_MainTex") || !m.GetTexture("_MainTex")) continue;
                    mask = AssetDatabase.GetAssetPath(m.GetTexture("_MainTex"));
                    cutoff = m.HasProperty("_Cutoff") ? m.GetFloat("_Cutoff") : .4f;
                }
                var key = (mesh, i, mask, cutoff, receiver);
                if (!batches.TryGetValue(key, out var instances)) batches.Add(key, instances = new List<Matrix4x4>());
                instances.Add(r.localToWorldMatrix);
            }
        }
        if (!roads.All(r => batches.Keys.Any(k => k.road && k.mesh == r.GetComponent<MeshFilter>().sharedMesh)) ||
            !batches.Keys.Any(k => k.alpha.Length > 0))
            throw new InvalidDataException("The road surfaces or the cutout canopy are missing.");
        var work = evening ? Work + "Outdoor/" : Work;
        Directory.CreateDirectory(work);
        using (var writer = new BinaryWriter(File.Create(work+"geometry.bin"))) {
            writer.Write(Encoding.ASCII.GetBytes("RDC1"));
            writer.Write(batches.Count);
            foreach (var batch in batches) {
                var k = batch.Key;
                var vertices = k.mesh.vertices;
                var uv = k.mesh.uv;
                // Some distant crown shaders encode camera-facing quads beyond U=1.5.
                // Only exported physical leaf cards have UVs in the leaf atlas.
                var indices = k.mesh.GetTriangles(k.sub);
                if (k.alpha.Length > 0 && uv.Any(p => p.x > 1.5f))
                    indices = Enumerable.Range(0, indices.Length / 3)
                        .Where(t => uv[indices[3*t]].x <= 1.5f && uv[indices[3*t+1]].x <= 1.5f && uv[indices[3*t+2]].x <= 1.5f)
                        .SelectMany(t => new[]{indices[3*t], indices[3*t+1], indices[3*t+2]}).ToArray();
                var name = Encoding.UTF8.GetBytes(k.alpha);
                writer.Write(name.Length); writer.Write(name);
                writer.Write(k.cutoff); writer.Write(k.road ? 1 : 0);
                writer.Write(vertices.Length); writer.Write(indices.Length); writer.Write(batch.Value.Count);
                for (int j=0; j<vertices.Length; j++) {
                    var p=vertices[j]; var t=uv.Length==vertices.Length ? uv[j] : Vector2.zero;
                    writer.Write(p.x); writer.Write(p.y); writer.Write(p.z); writer.Write(t.x); writer.Write(t.y);
                }
                foreach (int index in indices) writer.Write(index);
                foreach (var matrix in batch.Value)
                    for (int row=0; row<3; row++) for (int col=0; col<4; col++) writer.Write(matrix[row,col]);
            }
        }
        registration.luminanceMasks = batches.Keys.Select(k => k.alpha).Where(s => s.Length > 0).Distinct()
            .Where(s => AssetImporter.GetAtPath(s) is TextureImporter texture && texture.alphaSource == TextureImporterAlphaSource.FromGrayScale).ToArray();
        File.WriteAllText(work+"scene.json", JsonUtility.ToJson(registration,true));
        Debug.Log("Exported " + batches.Values.Sum(list => list.Count) + " terrain and canopy placements to " + work);
    }
}
