using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Fit the approach to the same dirt centreline that grades the road. All work
// happens in the editor. The foliage uses the regular forest material and LODs.
internal sealed class AztecClimbPlanting
{
    const string GroveName = "Zipline shoulder planting";
    const string EntranceName = "Hill entrance ";
    const float ClearHalfWidth = 7.4f;
    readonly Vector2[] route = AztecJungleTerrain.ClimbCentreline;
    readonly MeshCollider[] soil, stone;
    readonly Transform oldPlants, grove;
    readonly RockTop[][] crowns;
    readonly GameObject[] herbs;
    readonly HashSet<Transform> retained = new HashSet<Transform>();
    readonly Material shade;
    readonly float[] at;

    [MenuItem("Tools/Aztec/Exterior/Refit zipline approach planting")]
    public static void Refit() => Refit(false);

    [MenuItem("Tools/Aztec/Exterior/Refit hill entrance planting")]
    public static void RefitEntrance() => Refit(true);

    static void Refit(bool entranceOnly)
    {
        var scene = SceneManager.GetActiveScene();
        if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path != "Assets/Scenes/VRCDefaultWorldScene.unity")
            throw new InvalidOperationException("Open the Aztec world in Edit mode.");
        var hill = scene.GetRootGameObjects().Single(o => o.name == "start hill").transform;
        Physics.SyncTransforms();
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(entranceOnly ? "Fit hill entrance planting" : "Fit zipline approach planting");
        var fit = new AztecClimbPlanting(hill);
        if (!entranceOnly)
        {
            fit.ClearDrivingLine();
            fit.PlantRockFeet();
            fit.PlantSkyline();
        }
        fit.GroundEntrancePlants(hill);
        RefitRiverOutlines(hill);
        fit.PlantEntranceBanks();
        foreach (var t in fit.grove.Cast<Transform>().ToArray())
        {
            bool seam = t.name.StartsWith("Inner seam ") || t.name.StartsWith("Outer seam ");
            bool superseded = seam && OnEntranceBank(new Vector2(t.position.x, t.position.z), 6f);
            if (superseded || (!fit.retained.Contains(t) && (!entranceOnly || t.name.StartsWith(EntranceName))))
                Undo.DestroyObjectImmediate(t.gameObject);
        }
        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(scene);
        SceneView.RepaintAll();
    }

    AztecClimbPlanting(Transform hill)
    {
        soil = new[] { "split5_1", "split4_1" }.Select(s => hill.Find(s).GetComponent<MeshCollider>()).ToArray();
        stone = hill.GetComponentsInChildren<Transform>(true).Where(t => t.name == "Limestone escarpment")
            .SelectMany(t => t.GetComponentsInChildren<MeshCollider>(true)).ToArray();
        if (soil.Any(c => !c) || stone.Length == 0)
            throw new InvalidOperationException("Install the climb and its escarpments before fitting plants.");
        var banks = new[] { "rock group 2", "rock group 3" }
            .SelectMany(group => hill.Find("rocks/" + group + "/Limestone escarpment").GetComponentsInChildren<LODGroup>(true)).ToArray();
        crowns = Enumerable.Range(0, 3).Select(level => banks.Select(g => new RockTop(
            g.GetLODs()[level].renderers[0].GetComponent<MeshFilter>())).ToArray()).ToArray();
        oldPlants = hill.Find("objects/plant spam");
        var area = hill.Find("rocks/rock group 3");
        grove = area.Find(GroveName);
        if (!grove)
        {
            grove = new GameObject(GroveName).transform;
            Undo.RegisterCreatedObjectUndo(grove.gameObject, GroveName);
            grove.position = new Vector3(-134, 110, 760);
            grove.SetParent(area, true);
        }
        herbs = new[] { "riverbank/Lip fern", "riverbank/Trailing pepper", "riverbank/Pepper understory",
            "riverbank/Fern understory", "tree pack/plant2_lod0", "tree pack/plant3_lod0",
            "tree pack/plant1_lod0" }.Select(Source).ToArray();
        shade = AssetDatabase.LoadAssetAtPath<Material>(AztecRiverbankImport.Art + "Bank Leaves_shade.mat");
        at = new float[route.Length];
        for (int i = 1; i < at.Length; i++) at[i] = at[i - 1] + Vector2.Distance(route[i - 1], route[i]);
    }

    static GameObject Source(string name)
    {
        var go = AssetDatabase.LoadAssetAtPath<GameObject>(AztecRiverbankImport.Trees + name + ".prefab");
        if (!go) throw new InvalidOperationException("Missing climb plant " + name);
        return go;
    }

    static float Height(MeshCollider[] ground, Vector2 p)
    {
        var ray = new Ray(new Vector3(p.x, 265, p.y), Vector3.down);
        float y = float.NegativeInfinity;
        foreach (var c in ground)
        {
            var b = c.bounds;
            if (p.x < b.min.x || p.x > b.max.x || p.y < b.min.z || p.y > b.max.z) continue;
            if (c.Raycast(ray, out var hit, 265)) y = Mathf.Max(y, hit.point.y);
        }
        return y;
    }

    // Collision follows the closed middle mesh. A rendered cap can sit a little
    // lower on a sloping shelf, so test the actual three triangle surfaces too.
    sealed class RockTop
    {
        readonly Bounds bounds;
        readonly Vector3[] v;
        readonly int[] indices;
        internal RockTop(MeshFilter filter)
        {
            bounds = filter.GetComponent<MeshRenderer>().bounds;
            var mesh = filter.sharedMesh;
            v = mesh.vertices.Select(filter.transform.TransformPoint).ToArray();
            indices = mesh.triangles;
        }
        internal float HeightAt(Vector2 p)
        {
            float top = float.NegativeInfinity;
            if (p.x < bounds.min.x || p.x > bounds.max.x || p.y < bounds.min.z || p.y > bounds.max.z) return top;
            for (int i = 0; i < indices.Length; i += 3)
            {
                var a = v[indices[i]]; var b = v[indices[i + 1]] - a; var c = v[indices[i + 2]] - a;
                float den = b.x * c.z - b.z * c.x;
                if (den >= -.00001f) continue;
                float x = p.x - a.x, z = p.y - a.z;
                float u = (x * c.z - z * c.x) / den, w = (b.x * z - b.z * x) / den;
                if (u >= 0 && w >= 0 && u + w <= 1) top = Mathf.Max(top, a.y + u * b.y + w * c.y);
            }
            return top;
        }
    }

    float PlantingHeight(Vector2 p)
    {
        float earth = Height(soil, p);
        float y = Mathf.Max(earth, Height(stone, p));
        foreach (var level in crowns)
        {
            float support = float.NegativeInfinity;
            foreach (var section in level) support = Mathf.Max(support, section.HeightAt(p));
            // The ridge hides the downhill slope. Where that slope was culled,
            // the closed terrain collider still supplies the real planting grade.
            if (!float.IsNegativeInfinity(support)) y = Mathf.Min(y, Mathf.Max(earth, support));
        }
        return y;
    }

    struct CrossSection
    {
        public Vector2 centre, normal;
        public CrossSection(Vector2 c, Vector2 along)
        {
            centre = c;
            normal = new Vector2(along.y, -along.x).normalized;
        }
    }

    CrossSection Nearest(Vector2 p, out float distance)
    {
        distance = float.PositiveInfinity;
        CrossSection section = default;
        for (int i = 1; i < route.Length; i++)
        {
            var d = route[i] - route[i - 1];
            var c = route[i - 1] + d * Mathf.Clamp01(Vector2.Dot(p - route[i - 1], d) / d.sqrMagnitude);
            float gap = Vector2.Distance(p, c);
            if (gap >= distance) continue;
            distance = gap;
            section = new CrossSection(c, d);
        }
        return section;
    }

    CrossSection At(float s)
    {
        int i = 1;
        while (i < at.Length - 1 && at[i] < s) i++;
        var a = route[i - 1];
        var b = route[i];
        return new CrossSection(Vector2.Lerp(a, b, Mathf.InverseLerp(at[i - 1], at[i], s)), b - a);
    }

    // Find the actual toe of the first rising rock, even on the cross-sloped bends.
    // The last exposed dirt sample is a stable planting site under an overhanging wall.
    bool RockFoot(CrossSection section, float side, out Vector3 foot, out float width)
    {
        foot = default;
        width = 0;
        var dir = section.normal * side;
        float lastGrade = Height(soil, section.centre);
        for (float d = 4; d <= 36; d += .60f)
        {
            var p = section.centre + dir * d;
            float dirt = Height(soil, p);
            float grade = float.IsNegativeInfinity(dirt) ? lastGrade : dirt;
            float cliff = Height(stone, p);
            if (cliff > grade + .7f && !float.IsNegativeInfinity(grade) && width > 0) return true;
            if (float.IsNegativeInfinity(dirt)) continue;
            lastGrade = dirt;
            foot = new Vector3(p.x, dirt, p.y);
            width = d;
        }
        return false;
    }

    void ClearDrivingLine()
    {
        foreach (var f in oldPlants.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!f.sharedMesh || AssetDatabase.GetAssetPath(f.sharedMesh) != AztecRiverbankImport.MeshAsset) continue;
            var r = f.GetComponent<MeshRenderer>();
            if (!r || !r.enabled) continue;
            var b = r.bounds;
            var p = new Vector2(b.center.x, b.center.z);
            var section = Nearest(p, out var distance);
            if (distance > 34) continue;
            float grade = Height(soil, p);
            if (float.IsNegativeInfinity(grade)) grade = Height(soil, section.centre);
            if (float.IsNegativeInfinity(grade) || b.min.y > grade + 5 || b.max.y < grade - .75f) continue;
            float radius = Mathf.Abs(section.normal.x) * b.extents.x + Mathf.Abs(section.normal.y) * b.extents.z;
            if (distance - radius >= ClearHalfWidth)
            {
                float side = Mathf.Sign(Vector2.Dot(p - section.centre, section.normal));
                if (!RockFoot(section, side, out _, out var seam) || distance >= seam - 2.65f) continue;
            }
            Undo.RecordObject(r, "Clear the zipline driving line");
            r.enabled = false;
            PrefabUtility.RecordPrefabInstancePropertyModifications(r);
        }
    }

    Transform Place(GameObject source, string name, Vector3 position, Quaternion orientation, Vector3 scale)
    {
        var t = grove.Find(name);
        if (t && PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject) != source)
        {
            Undo.DestroyObjectImmediate(t.gameObject);
            t = null;
        }
        if (!t)
        {
            t = ((GameObject)PrefabUtility.InstantiatePrefab(source, grove)).transform;
            Undo.RegisterCreatedObjectUndo(t.gameObject, "Plant climb shoulder");
            t.name = name;
            PrefabUtility.RecordPrefabInstancePropertyModifications(t.gameObject);
        }
        Undo.RecordObject(t, "Fit climb planting");
        t.SetPositionAndRotation(position, orientation * source.transform.localRotation);
        var parentScale = grove.lossyScale;
        t.localScale = new Vector3(scale.x / parentScale.x, scale.y / parentScale.y, scale.z / parentScale.z);
        PrefabUtility.RecordPrefabInstancePropertyModifications(t);
        retained.Add(t);
        return t;
    }

    void Herb(int kind, string name, Vector3 foot, float yaw, float scale, bool shaded, Vector3 up = default)
    {
        var source = herbs[kind];
        var rotation = Quaternion.Euler(0, yaw, 0);
        if (up != default) rotation = Quaternion.FromToRotation(Vector3.up, up) * rotation;
        var t = Place(source, name, foot, rotation, Vector3.one * scale);
        var renderer = t.GetComponent<MeshRenderer>();
        var mat = shaded ? shade : source.GetComponent<MeshRenderer>().sharedMaterial;
        if (renderer.sharedMaterial == mat) return;
        Undo.RecordObject(renderer, "Shade bank leaves");
        renderer.sharedMaterial = mat;
        PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
    }

    void PlantRockFeet()
    {
        var rng = new System.Random(11781);
        float Range(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());
        for (int side = -1; side <= 1; side += 2)
        {
            int n = 0;
            for (float s = side < 0 ? 25 : 32; s < at[at.Length - 1] - 3; s += Range(1.9f, 3.6f))
            {
                n++;
                var section = At(s);
                if (!RockFoot(section, side, out var p, out float width) || width < ClearHalfWidth + 2.5f) continue;
                // Irregular groups with short gaps show where the limestone actually meets the soil.
                float pocket = Mathf.PerlinNoise(s * .072f, side + 6.3f);
                if (pocket < .30f || (pocket < .51f && n % 3 == 0)) continue;
                float size = Range(.8f, 1.48f);
                var inward = -section.normal * side;
                var ground = new Vector2(p.x, p.z) + inward * Range(.12f, 1.18f);
                Nearest(ground, out float clearance);
                if (clearance < ClearHalfWidth + 2.65f * size) continue;
                float y = Height(soil, ground);
                if (float.IsNegativeInfinity(y)) continue;
                int form = rng.Next(3) == 0 ? 2 : 3;
                float yaw = Mathf.Atan2(inward.x, inward.y) * Mathf.Rad2Deg + Range(-45,45);
                Herb(form, (side < 0 ? "Inner seam " : "Outer seam ") + n, new Vector3(ground.x, y - .10f, ground.y),
                    yaw, size, side < 0 ? n % 4 != 0 : n % 4 == 1);
            }
        }
    }

    // The river and hill are separate graded meshes. Include the joining apron
    // when setting a plant back from the driving line on the first bend.
    Vector2 EntranceLane(Vector2 p)
    {
        var closest = Nearest(p, out _).centre;
        var knots = AztecJunglePath.Knots;
        for (int i = knots.Length - 3; i < knots.Length; i++)
        {
            var a = knots[i];
            var b = i + 1 < knots.Length ? knots[i + 1] : route[0];
            var ab = b - a;
            var point = Vector2.Lerp(a, b, Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            if ((point - p).sqrMagnitude < (closest - p).sqrMagnitude) closest = point;
        }
        return closest;
    }

    // Pockets follow the actual toes of the two banks. Their unequal lengths
    // leave small openings between the fronds, especially on the valley side.
    static readonly Vector2[] EntrancePockets = {
        new Vector2(-235.1f,701.8f), new Vector2(-238.9f,711.0f),
        new Vector2(-241.1f,718.1f), new Vector2(-244.1f,725.0f),
        new Vector2(-245.8f,731.3f), new Vector2(-245.6f,737.3f),
        new Vector2(-260.1f,701.4f), new Vector2(-264.6f,714.7f),
        new Vector2(-268.6f,721.3f), new Vector2(-271.2f,729.1f),
        new Vector2(-275.3f,740.0f),
        new Vector2(-260.3f,691.8f), new Vector2(-265.3f,697.0f),
        new Vector2(-262.6f,707.6f), new Vector2(-266.2f,709.9f)
    };

    static bool OnEntranceBank(Vector2 p, float radius) =>
        EntrancePockets.Any(site => (site - p).sqrMagnitude < radius * radius);

    void GroundEntrancePlants(Transform hill)
    {
        var reaches = hill.Find("Jungle river reaches");
        var existing = oldPlants.GetComponentsInChildren<MeshFilter>(true).AsEnumerable();
        if (reaches) existing = existing.Concat(reaches.GetComponentsInChildren<MeshFilter>(true));
        foreach (var f in existing)
        {
            var t = f.transform;
            var p = new Vector2(t.position.x, t.position.z);
            if (!OnEntranceBank(p, 8f)) continue;
            if (!f.sharedMesh || AssetDatabase.GetAssetPath(f.sharedMesh) != AztecRiverbankImport.MeshAsset) continue;
            var renderer = f.GetComponent<MeshRenderer>();
            if (!renderer || !renderer.enabled) continue;
            float y = PlantingHeight(p);
            if (float.IsNegativeInfinity(y)) continue;
            if (renderer.bounds.max.y < y - .15f || OnEntranceBank(p, 3.1f))
            {
                Undo.RecordObject(renderer, "Retire buried or overlapping entrance foliage");
                renderer.enabled = false;
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            }
            else if (t.position.y > y + .45f)
            {
                Undo.RecordObject(t, "Ground entrance foliage");
                t.position = new Vector3(p.x, y - .09f, p.y);
                PrefabUtility.RecordPrefabInstancePropertyModifications(t);
            }
        }
    }

    // Existing river patches have prebuilt far meshes in their prefab. Regenerate
    // the five edited patches from the same enabled plants as the close view.
    internal static void RefitRiverOutlines(Transform hill)
    {
        var reaches = hill.Find("Jungle river reaches");
        if (!reaches) return;
        var forms = AztecRiverbankLods.DistanceMeshes();
        foreach (var group in reaches.GetComponentsInChildren<LODGroup>(true))
        {
            var tiers = group.GetLODs();
            if ((tiers.Length != 2 && !AztecBankFronds.HasMid(tiers)) || tiers[tiers.Length - 1].renderers.Length != 1) continue;
            var far = tiers[tiers.Length - 1].renderers[0];
            if (!far || far.name != "Distant leaves") continue;
            var plants = tiers[0].renderers;
            if (!plants.Any(r => r && OnEntranceBank(new Vector2(r.transform.position.x, r.transform.position.z), 8f) &&
                (!r.enabled || (PrefabUtility.GetCorrespondingObjectFromSource(r.transform) is Transform original &&
                 (r.transform.localPosition - original.localPosition).sqrMagnitude > .0001f)))) continue;
            var filter = far.GetComponent<MeshFilter>();
            var source = PrefabUtility.GetCorrespondingObjectFromSource(filter);
            if (!source || !source.sharedMesh) continue;
            var packed = new AztecRiverbankPatch();
            int alive = 0;
            foreach (var r in plants)
            {
                if (!r || !r.enabled || !r.gameObject.activeSelf) continue;
                var m = r.GetComponent<MeshFilter>().sharedMesh;
                if (!m || !forms.TryGetValue(m, out var card))
                    throw new InvalidOperationException("Missing riverbank outline for " + r.name);
                packed.Add(card,
                    far.worldToLocalMatrix * r.localToWorldMatrix, r.localToWorldMatrix, r.sharedMaterial.GetColor("_Color"));
                alive++;
            }
            Undo.RecordObject(far, "Fit hill entrance distance foliage");
            far.enabled = alive > 0;
            PrefabUtility.RecordPrefabInstancePropertyModifications(far);
            AztecBankFronds.Refresh(group);
            if (alive == 0) continue;
            var mesh = packed.CreateMesh();
            mesh.name = "Hill entrance " + source.sharedMesh.name;
            Undo.RecordObject(filter, "Fit hill entrance distance foliage");
            filter.sharedMesh = AztecJungleCourse.SaveMesh(mesh);
            PrefabUtility.RecordPrefabInstancePropertyModifications(filter);
            AssetDatabase.SaveAssetIfDirty(filter.sharedMesh);
        }
    }

    void PlantEntranceBanks()
    {
        var random = new System.Random(17361);
        float Range(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
        for (int i = 0; i < EntrancePockets.Length; i++)
        {
            var anchor = EntrancePockets[i];
            var outwards = (anchor - EntranceLane(anchor)).normalized;
            var along = new Vector2(-outwards.y, outwards.x);
            int count = i % 5 == 0 ? 5 : i % 4 == 1 ? 3 : 4;
            for (int j = 0; j < count; j++)
            {
                bool back = j == 0, lip = j >= 2;
                float across = back ? Range(1.3f, 3.3f) : lip ? Range(-2.2f, -.8f) : Range(-.4f, 1.1f);
                var p = anchor + outwards * across + along * ((j % 2 == 0 ? -1 : 1) * Range(.6f, 2.8f));
                Vector2 lane = EntranceLane(p);
                Vector2 outward = (p - lane).normalized;
                float scale = back ? Range(1.27f, 1.67f) : Range(.95f, 1.33f);
                // Allow for the actual spread of a mature fern, including its offset pivot.
                p = lane + outward * Mathf.Max(Vector2.Distance(p, lane), ClearHalfWidth + 3.1f * scale);
                float y = PlantingHeight(p);
                float inside = PlantingHeight(p - .9f * outward);
                float outside = PlantingHeight(p + .9f * outward);
                if (float.IsNegativeInfinity(y) || float.IsNegativeInfinity(inside) || float.IsNegativeInfinity(outside)) continue;
                // The hanging forms need a real lip. Low aroids and rosettes
                // sit on flatter sand without most of their leaves disappearing underground.
                int kind = 3; // Fern understory between the tall back and low edge.
                if (back) kind = i % 3 == 1 ? 6 : 2;
                if (lip && outside - inside > .65f) kind = j % 2;
                else if (lip && j == 2) kind = i % 3 == 0 ? 4 : 5;
                else if (lip) kind = i % 2 == 0 ? 2 : 3;
                float yaw = Mathf.Atan2(-outward.x, -outward.y) * Mathf.Rad2Deg + Range(-40, 40);
                if (!lip) yaw += Range(-110, 110);
                float slope = Mathf.Clamp((outside - inside) / 1.8f, -.42f, .42f);
                var up = new Vector3(-outward.x * slope, 1, -outward.y * slope).normalized;
                Herb(kind, EntranceName + (i + 1) + "." + (j + 1), new Vector3(p.x, y - .09f, p.y),
                    yaw, scale, back ? (i + j) % 4 != 0 : (i + j) % 4 == 1, up);
            }
        }
    }

    // Surveyed groups along the outer ridge. The last two columns are height in metres
    // and species (broadleaf, fan palm, distant broadleaf, feather palm).
    static readonly Vector4[] CrownSites = {
        new Vector4(-220,736,12,2), new Vector4(-213,730,16,0), new Vector4(-199,743,15,1),
        new Vector4(-186,740,21,0), new Vector4(-178,745,12,2),
        new Vector4(-163,744,16,0), new Vector4(-155,737,23,2), new Vector4(-148,747,20,3),
        new Vector4(-141,745,24,0), new Vector4(-132,742,17,2), new Vector4(-127,739,22,0),
        new Vector4(-110,746,13,0), new Vector4(-102,738,21,2), new Vector4(-91,746,17,3),
        new Vector4(-80,743,18,0), new Vector4(-68,751,13,2), new Vector4(-53,760,16,0),
        new Vector4(-44,758,10,2), new Vector4(-32,781,15,1)
    };

    void PlantSkyline()
    {
        var trees = new[] { Source("tree1/tree_lod1"), Source("tree pack/palm3_lod0"),
            Source("tree1/tree_lod2 1"), Source("palm1/palm_lod0") };
        var rng = new System.Random(2904);
        for (int i = 0; i < CrownSites.Length; i++)
        {
            var s = CrownSites[i];
            var site = new Vector2(s.x, s.y);
            float surface = PlantingHeight(site);
            if (float.IsNegativeInfinity(surface)) continue;
            int kind = (int)s.w;
            var source = trees[kind];
            var group = source.GetComponent<LODGroup>();
            var near = group.GetLODs()[0].renderers[0].GetComponent<MeshFilter>();
            // Measure in the planted orientation. The palm variants have different import axes.
            var toRoot = Matrix4x4.Rotate(source.transform.localRotation) * source.transform.worldToLocalMatrix * near.transform.localToWorldMatrix;
            var body = near.sharedMesh.vertices.Select(p => toRoot.MultiplyPoint3x4(p)).ToArray();
            float bottom = body.Min(p => p.y), height = body.Max(p => p.y) - bottom;
            var feet = body.Where(p => p.y < bottom + .075f * height).ToArray();
            bool palm = kind == 1 || kind == 3;
            var foot = palm ? feet.Aggregate(Vector3.zero,(a,b) => a+b) / feet.Length : new Vector3(-.102f,0,-.139f);
            float scale = s.z / height;
            var rotation = Quaternion.Euler(0, (i * 137 + 23) % 360, 0);
            var pos = new Vector3(site.x, surface - .45f, site.y) - rotation * (foot * scale);
            var tree = Place(source, "Ridge crown " + (i+1), pos, rotation, Vector3.one * scale);
            var lod = tree.GetComponent<LODGroup>();
            Undo.RecordObject(lod, "Set ridge tree distances");
            lod.size = group.size * (kind == 1 ? .27f : .57f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(lod);
            // A lower tier of pepper and ferns gives parallax under the crowns.
            for (int j = 0; j < 3; j++)
            {
                float a = (float)rng.NextDouble() * 2 * Mathf.PI;
                float r = 1.7f + (float)rng.NextDouble() * 3.1f;
                var root = site + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                float ground = PlantingHeight(root);
                if (Mathf.Abs(ground - surface) > 3.7f) continue;
                Herb(j == 2 ? 3 : 2, "Ridge understory " + i + "." + j,
                    new Vector3(root.x, ground - .19f, root.y), a * Mathf.Rad2Deg, 1.4f + .22f * j, i % 3 != 0);
            }
        }
    }
}
