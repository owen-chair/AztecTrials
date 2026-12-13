using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Random = System.Random;

// The editable source stamp records the approved lip dressing and its shade-baker
// assignments. Only one plant mesh and two shared palette materials per species.
internal sealed class AztecJungleForest
{
    const string Trees = AztecRiverbankImport.Trees;
    const string Stamp = "Assets/Editor/Jungle Bank Planting.tsv";
    internal const float Tile = 70f;
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    readonly AztecJunglePath path; readonly AztecJungleTerrain terrain;
    readonly Transform root; readonly Transform[] areas;
    internal readonly HashSet<Transform> EditedAreas;
    readonly Random rand = new Random(32485);
    readonly Material sun, shade, earth, far;
    readonly AztecBankFronds fronds;
    readonly Mesh[] leaves;
    readonly AztecRiverbankPatch.Outline[] outlines;
    readonly Dictionary<string, List<MeshRenderer>> patches = new Dictionary<string, List<MeshRenderer>>();
    readonly Dictionary<Mesh, int> species = new Dictionary<Mesh, int>();
    readonly Dictionary<GameObject, float> treeHeights = new Dictionary<GameObject, float>();
    readonly GameObject[] trees;
    internal const string Root = "Jungle river reaches";
    internal static string Area(int i) => "Forest " + (i + 1).ToString("D2");
    float R(float a, float b) => Mathf.Lerp(a, b, (float)rand.NextDouble());
    Transform AreaAt(float s) => areas[Mathf.Clamp(Mathf.FloorToInt(s / Tile), 0, areas.Length - 1)];
    internal AztecJungleForest(Transform root, AztecJunglePath path, AztecJungleTerrain surface, bool endsOnly)
    {
        this.root = root;
        this.path = path;
        terrain = surface;
        var meshes = AssetDatabase.LoadAllAssetsAtPath(AztecRiverbankImport.MeshAsset).OfType<Mesh>().ToDictionary(m => m.name);
        leaves = AztecRiverbankImport.Prefabs.Select(n => AssetDatabase.LoadAssetAtPath<GameObject>(Trees + n + ".prefab").GetComponent<MeshFilter>().sharedMesh).ToArray();
        outlines = AztecRiverbankImport.Forms.Select(n => new AztecRiverbankPatch.Outline(meshes[n + " Distance"])).ToArray();
        for (int i = 0; i < leaves.Length; i++)
            species.Add(leaves[i], i);
        sun = Mat("Bank Leaves");
        fronds = new AztecBankFronds(sun);
        shade = Mat("Bank Leaves_shade");
        far = Mat("Distant Bank");
        earth = AztecJungleCourse.Soil();
        trees = new[] { "tree1/tree_lod1", "palm1/palm_lod0", "tree pack/palm2_lod0", "tree pack/palm3_lod0", "tree pack/palm4_lod0", "tree pack/palm5_lod0" }
            .Select(p => AssetDatabase.LoadAssetAtPath<GameObject>(Trees + p + ".prefab")).ToArray();
        foreach (var t in trees)
        {
            var tmp = UnityEngine.Object.Instantiate(t);
            tmp.transform.position = Vector3.zero;
            tmp.transform.localScale = Vector3.one;
            var rr = tmp.GetComponent<LODGroup>().GetLODs()[0].renderers;
            Bounds b = rr[0].bounds;
            foreach (var r in rr)
                b.Encapsulate(r.bounds);
            treeHeights[t] = b.size.y;
            UnityEngine.Object.DestroyImmediate(tmp);
        }
        areas = Enumerable.Range(0, Mathf.CeilToInt(path.Length / Tile)).Select(i => Child(root, Area(i))).ToArray();
        EditedAreas = new HashSet<Transform>(areas.Where((a,i) => !endsOnly || i == 0 || (i + 1) * Tile >= path.Length - AztecJunglePath.ApproachAlignment));
    }
    internal bool OwnsDetail(string name)
    {
        for (int i = 0; i < areas.Length; i++)
            if (EditedAreas.Contains(areas[i]) &&
                (name == "Forest floor " + i || name.StartsWith(areas[i].name + " ", StringComparison.Ordinal)))
                return true;
        return false;
    }
    static Material Mat(string n) => AssetDatabase.LoadAssetAtPath<Material>(AztecRiverbankImport.Art + n + ".mat");
    static Dictionary<Mesh, GameObject> plantingSources;
    internal static GameObject PlantSource(GameObject instance)
    {
        var f = instance.GetComponent<MeshFilter>();
        if (!f || !f.sharedMesh || AssetDatabase.GetAssetPath(f.sharedMesh) != AztecRiverbankImport.MeshAsset)
            return null;
        if (plantingSources == null)
        {
            plantingSources = new Dictionary<Mesh, GameObject>();
            foreach (var n in AztecRiverbankImport.Prefabs)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Trees + n + ".prefab");
                if (prefab)
                    plantingSources[prefab.GetComponent<MeshFilter>().sharedMesh] = prefab;
            }
        }
        return plantingSources.TryGetValue(f.sharedMesh, out var result) ? result : null;
    }
    internal static void SyncShading(Transform selected)
    {
        var groups = selected.GetComponentsInChildren<LODGroup>(true).Concat(selected.GetComponentsInParent<LODGroup>(true)).Distinct();
        var counts = new Dictionary<Mesh, int>();
        var all = AssetDatabase.LoadAllAssetsAtPath(AztecRiverbankImport.MeshAsset).OfType<Mesh>().ToDictionary(m => m.name);
        for (int i = 0; i < AztecRiverbankImport.Prefabs.Length; i++)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Trees + AztecRiverbankImport.Prefabs[i] + ".prefab");
            if (prefab && all.TryGetValue(AztecRiverbankImport.Forms[i] + " Distance", out var farMesh))
                counts[prefab.GetComponent<MeshFilter>().sharedMesh] = farMesh.vertexCount;
        }
        foreach (var group in groups)
        {
            var levels = group.GetLODs();
            if ((levels.Length != 2 && !AztecBankFronds.HasMid(levels)) || levels[levels.Length - 1].renderers.Length != 1)
                continue;
            var distant = levels[levels.Length - 1].renderers[0];
            if (!distant || distant.name != "Distant leaves")
                continue;
            var mesh = distant.GetComponent<MeshFilter>().sharedMesh;
            if (!mesh || AssetDatabase.GetAssetPath(mesh) != AztecJungleCourse.Details)
                continue;
            var colors = mesh.colors32;
            int index = 0;
            bool changed = false;
            foreach (var r in levels[0].renderers)
            {
                if (!r || !r.sharedMaterial || !counts.TryGetValue(r.GetComponent<MeshFilter>().sharedMesh, out int count) || index + count > colors.Length)
                    break;
                Color32 tint = r.sharedMaterial.GetColor("_Color");
                for (int j = 0; j < count; j++, index++)
                {
                    if (!colors[index].Equals(tint))
                        changed = true;
                    colors[index] = tint;
                }
            }
            if (changed && index == colors.Length)
            {
                AztecBankFronds.Refresh(group);
                Undo.RegisterCompleteObjectUndo(mesh, "Update distant jungle shade");
                mesh.colors32 = colors;
                EditorUtility.SetDirty(mesh);
                AssetDatabase.SaveAssetIfDirty(mesh);
            }
        }
    }
    internal static Transform Child(Transform p, string name)
    {
        var t = new GameObject(name).transform;
        t.SetParent(p, false);
        return t;
    }
    internal static void Cheap(Renderer r)
    {
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.lightProbeUsage = LightProbeUsage.Off;
        r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
    }
    void AddLeaf(float s, int sign, int kind, Vector3 position, Quaternion rotation, Vector3 scale, bool dark, string patch = null)
    {
        var box = leaves[kind].bounds;
        var transform = Matrix4x4.TRS(position, rotation, scale);
        float top = position.y, radius = 0;
        for (int corner = 0; corner < 8; corner++)
        {
            var v = transform.MultiplyPoint3x4(box.center + Vector3.Scale(box.extents, new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1)));
            top = Mathf.Max(top, v.y);
            radius = Mathf.Max(radius, new Vector2(v.x - position.x, v.z - position.z).magnitude);
        }
        if (top > AztecJunglePath.VistaCeiling(position, radius))
            return;
        var holder = AreaAt(s);
        if (!EditedAreas.Contains(holder)) return;
        string name = patch ?? ((sign < 0 ? "South " : "North ") + Mathf.FloorToInt(s / 18));
        string key = holder.name + "/" + name;
        if (!patches.TryGetValue(key, out var list))
        {
            list = new List<MeshRenderer>();
            patches.Add(key, list);
        }
        var plant = new GameObject(AztecRiverbankImport.Forms[kind], typeof(MeshFilter), typeof(MeshRenderer)).transform;
        plant.SetParent(holder, false);
        plant.SetPositionAndRotation(position, rotation);
        plant.localScale = scale;
        plant.GetComponent<MeshFilter>().sharedMesh = leaves[kind];
        var rr = plant.GetComponent<MeshRenderer>();
        rr.sharedMaterial = dark ? shade : sun;
        Cheap(rr);
        list.Add(rr);
    }
    internal void StampBanks(Transform original)
    {
        if (!File.Exists(Stamp))
        {
            var rows = new List<string>();
            foreach (var f in original.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!f.sharedMesh || !species.TryGetValue(f.sharedMesh, out int kind))
                    continue;
                var t = f.transform;
                var p = t.position;
                if (p.x < -290 || p.x > -79 || p.z > Mathf.Lerp(677, 654, Mathf.InverseLerp(-245, -90, p.x)) || p.z < 573)
                    continue;
                var q = t.rotation;
                var sc = t.lossyScale;
                var v = new[] { p.x, p.y, p.z, q.x, q.y, q.z, q.w, sc.x, sc.y, sc.z };
                rows.Add(kind + "\t" + (f.GetComponent<MeshRenderer>().sharedMaterial == shade ? "1" : "0") + "\t" + string.Join("\t", v.Select(x => x.ToString("R", Inv))));
            }
            if (rows.Count < 200)
                throw new InvalidDataException("Insufficient authored riverbank planting to form a stamp");
            File.WriteAllLines(Stamp, rows);
        }
        var samples = File.ReadAllLines(Stamp).Select(line => line.Split('\t').Select(n => float.Parse(n, Inv)).ToArray()).ToArray();
        foreach (var reach in path.reaches)
            foreach (var a in samples)
            {
                var p = new Vector3(a[2], a[3], a[4]);
                if (!reach.Contains(p.x))
                    continue;
                var q = new Quaternion(a[5], a[6], a[7], a[8]);
                var scale = new Vector3(a[9], a[10], a[11]);
                if (reach.to < reach.from)
                {
                    var forward = q * Vector3.forward;
                    var up = q * Vector3.up;
                    forward.x *= -1;
                    up.x *= -1;
                    q = Quaternion.LookRotation(forward, up);
                    scale.x *= -1;
                }
                float s = reach.Along(p.x);
                AddLeaf(s, p.z < AztecJunglePath.Centre(p.x) ? -1 : 1, (int)a[0], terrain.Project(reach, p), path.Rotation(s) * q, scale, a[1] > .5f);
            }
    }
    // A bank-top understorey, an uneven canopy behind it, then a higher wooded ridge.
    // The same surface function positions the planted stems and the ground beneath them.
    float Floor(float s, float d)
    {
        return terrain.ForestHeight(s, d);
    }
    void Tree(float s, float d, int type, float height, bool dark)
    {
        var prefab = trees[type];
        var p = path.At(AztecJungleTerrain.CampStation(s, d), d, Floor(s, d) - .55f);
        if (s >= AztecJungleTerrain.CampCut && s < terrain.ApproachStart && Mathf.Abs(d) < 36)
            p.y = Mathf.Max(p.y, 74.1f + path.Lift(s));
        if (type == 0)
            height *= 1.12f + .18f * Mathf.PerlinNoise(s * .009f, d * .014f);
        float limit = AztecJunglePath.VistaCeiling(p, height * .8f) - p.y;
        if (limit < 8)
            return;
        height = Mathf.Min(limit * .96f, height);
        var t = ((GameObject)PrefabUtility.InstantiatePrefab(prefab, AreaAt(s))).transform;
        t.position = p;
        t.rotation = Quaternion.Euler(R(-4, 4), R(0, 360), R(-4, 4)) * prefab.transform.rotation;
        float h = height / treeHeights[prefab];
        float width = R(.87f, 1.17f);
        t.localScale = new Vector3(width, 1, width) * h;
        var group = t.GetComponent<LODGroup>();
        var levels = group.GetLODs();
        var m = AssetDatabase.LoadAssetAtPath<Material>(type == 0 ? Trees + "tree1/tree_leaves_lod0_material" + (dark ? "_shade" : "") + ".mat" : Trees + "palm1/Palm Canopy" + (dark ? "_shade" : "") + ".mat");
        foreach (var lvl in levels)
            foreach (var rr in lvl.renderers)
            {
                rr.sharedMaterial = m;
                Cheap(rr);
            }
        // Near and middle boles stay volumetric. Only the outer canopy needs crown cards.
        if (type == 0)
        {
            levels[0].screenRelativeTransitionHeight = .12f;
            levels[1].screenRelativeTransitionHeight = .048f;
        }
        else
        {
            levels[0].screenRelativeTransitionHeight = .34f;
            levels[1].screenRelativeTransitionHeight = .15f;
            levels[2].screenRelativeTransitionHeight = .055f;
        }
        levels[levels.Length - 1].screenRelativeTransitionHeight = .019f;
        group.SetLODs(levels);
    }
    void LowerGrowth(float s, float d)
    {
        int k = rand.Next(4) == 0 ? 2 : rand.Next(2) == 0 ? 8 : 9;
        var mesh = leaves[k];
        float w = R(5, 9), h = R(3, 5.7f);
        var dims = mesh.bounds.size;
        var sc = new Vector3(w / Mathf.Max(.02f, dims.x), w / Mathf.Max(.02f, dims.y), h / Mathf.Max(.02f, dims.z));
        float y = s >= AztecJungleTerrain.CampCut && s < terrain.ApproachStart && Mathf.Abs(d) < 34 ? Mathf.Max(Floor(s, d), 74f + path.Lift(s)) : Floor(s, d);
        AddLeaf(s, d < 0 ? -1 : 1, k, path.At(AztecJungleTerrain.CampStation(s, d), d, y - .32f), Quaternion.Euler(0, R(0, 360), 0) * Quaternion.Euler(-90, 0, 0), sc, rand.NextDouble() < .78);
    }
    internal void Grow()
    {
        for (int side = -1; side <= 1; side += 2)
        {
            for (int band = 0; band < 3; band++)
            {
                for (float s = -48 + R(-12, 5); s < path.Length - 20; s += band == 0 ? R(13, 23) : band == 1 ? R(11, 20) : R(15, 26))
                {
                    float margin = s < 85 ? 42 : 24;
                    float d = margin + (band == 0 ? R(0, 7) : band == 1 ? R(12, 29) : R(33, 64));
                    int kind = rand.NextDouble() < (band == 0 ? .44 : .24) ? rand.Next(1, 6) : 0;
                    Tree(s, d * side, kind, band == 0 ? R(11, 19) : band == 1 ? R(15, 26) : R(18, 31), band != 0 || rand.NextDouble() < .55);
                }
            }
            for (float s = -37; s < path.Length - 16; s += R(3.4f, 6.5f))
            {
                float margin = s < 83 ? 39 : 23;
                LowerGrowth(s, side * (margin + R(0, 11)));
                LowerGrowth(s + R(-3, 3), side * (margin + R(13, 29)));
            }
        }
        // Close the view from camp into the jungle behind the beginning of the track.
        for (int i = 0; i < 26; i++)
        {
            float s = R(-72, -24);
            Tree(s, R(-47, 47), rand.NextDouble() < .38 ? rand.Next(1, 6) : 0, R(11, 24), i % 4 != 0);
        }
        for (int i = 0; i < 48; i++)
            LowerGrowth(R(-53, -8), R(-48, 48));
        PlantEnds();
        for (int i = 0; i < areas.Length; i++)
            Ground(i);
        foreach (var p in patches)
            FinishPatch(p.Key, p.Value);
        var socket = Child(root, "Upstream extension");
        socket.position = path.At(0, 0, 70.65f);
        var f = path.Forward(0);
        socket.rotation = Quaternion.LookRotation(new Vector3(-f.x, 0, -f.y));
    }
    void GroundPlant(float s, int side, Vector3 p, int kind, float width, float height, float yaw, bool dark)
    {
        if (!terrain.GroundAt(p, out float surface)) return;
        var size = leaves[kind].bounds.size;
        var scale = new Vector3(width / size.x, width / size.y, height / size.z);
        p.y = surface - .13f;
        AddLeaf(s, side, kind, p, Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(-90, 0, 0), scale, dark,
            "Lip " + Mathf.FloorToInt(p.x / 12) + " " + Mathf.FloorToInt(p.z / 12));
    }
    void PlantEnds()
    {
        // Break the back of the camp into low overlapping fern/pepper crowns, following
        // the restored crest. The centre of the camp and the lookout walking line stay open.
        for (int band = 0; band < 3; band++)
            for (float d = -39 + R(-2, 2); d < 49; d += R(2.8f, 4.5f))
            {
                float at = -5.2f - 5.4f * band + 1.4f * Mathf.Sin(d * .23f) + R(-1.1f, 1.1f);
                int kind = band == 0 ? (rand.Next(3) == 0 ? 7 : 6) : (rand.Next(3) == 0 ? 2 : 9);
                GroundPlant(0, d < 0 ? -1 : 1, path.At(at, d, 0), kind, R(4.2f, 6.8f),
                    band == 0 ? R(1.8f, 2.7f) : R(2.9f, 4.6f), R(0, 360), rand.Next(4) != 0);
            }
        // Occupy the former road on the inland shoulder. Keep the western outlook open.
        for (int band = 0; band < 3; band++)
            for (float z = 686 + R(-1, 1); z < 728; z += R(2.9f, 4.4f))
            {
                float x = AztecJungleTerrain.EastToe(z) + 4.3f + band * 4.8f + R(-1, 1);
                int kind = band == 0 ? (rand.Next(3) == 0 ? 7 : 6) : (rand.Next(3) == 0 ? 2 : 8);
                GroundPlant(path.Length - 1, -1, new Vector3(x, 0, z), kind, R(4.1f, 6.5f),
                    band == 0 ? R(1.7f, 2.5f) : R(2.6f, 4f), R(0, 360), rand.Next(3) != 0);
            }
    }
    void Ground(int i)
    {
        var verts = new List<Vector3>();
        var cols = new List<Color32>();
        var uv = new List<Vector2>();
        var tris = new List<int>();
        float start = Mathf.Max(i * Tile, AztecJungleTerrain.CampCut);
        float end = Mathf.Min((i + 1) * Tile, terrain.ApproachStart);
        if (end <= start || !EditedAreas.Contains(areas[i]))
            return;
        int count = Mathf.CeilToInt((end - start) / (i == 0 ? 2.5f : 7));
        var depths = AztecJungleTerrain.ForestDepths;
        var widths = new float[depths.Length];
        var heights = new float[depths.Length];
        for (int sign = -1; sign <= 1; sign += 2)
        {
            int first = verts.Count;
            for (int k = 0; k <= count; k++)
            {
                float s = Mathf.Lerp(start, end, (float)k / count);
                for (int j = 0; j < depths.Length; j++)
                {
                    widths[j] = depths[j];
                    heights[j] = terrain.ForestMeshHeight(s, sign * depths[j]);
                }
                if (i == 0) terrain.FitCampSkirt(s, sign, end, widths, heights);
                for (int j = 0; j < depths.Length; j++)
                {
                    float d = sign * widths[j];
                    var p = path.At(AztecJungleTerrain.CampStation(s, d), d, heights[j]);
                    verts.Add(p);
                    float n = Mathf.PerlinNoise(.059f * p.x, .043f * p.z);
                    cols.Add(Color.Lerp(new Color(.14f, .133f, .066f), new Color(.32f, .30f, .145f), n));
                    uv.Add(new Vector2(p.x, p.z) * .16f);
                    if (k > 0 && j > 0)
                    {
                        int c = verts.Count - 1, a = c - depths.Length - 1, b = a + 1, h = c - 1;
                        if (sign > 0)
                            tris.AddRange(new[] { a, b, c, a, c, h });
                        else
                            tris.AddRange(new[] { a, c, b, a, h, c });
                    }
                }
            }
        }
        var mesh = new Mesh { name = "Forest floor " + i };
        mesh.SetVertices(verts);
        mesh.SetColors(cols);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        var t = Child(areas[i], "Forest floor");
        t.gameObject.AddComponent<MeshFilter>().sharedMesh = AztecJungleCourse.SaveDetail(mesh);
        var rr = t.gameObject.AddComponent<MeshRenderer>();
        rr.sharedMaterial = earth;
        Cheap(rr);
    }
    void FinishPatch(string key, List<MeshRenderer> plants)
    {
        var centre = plants.Aggregate(Vector3.zero, (p, r) => p + r.bounds.center) / plants.Count;
        var holder = Child(plants[0].transform.parent, key.Substring(key.IndexOf('/') + 1));
        holder.position = centre;
        var packed = new AztecRiverbankPatch();
        Bounds envelope = plants[0].bounds;
        foreach (var r in plants)
        {
            r.transform.SetParent(holder, true);
            envelope.Encapsulate(r.bounds);
            var mesh = r.GetComponent<MeshFilter>().sharedMesh;
            packed.Add(outlines[species[mesh]], holder.worldToLocalMatrix * r.localToWorldMatrix, r.localToWorldMatrix, r.sharedMaterial.GetColor("_Color"));
        }
        var child = Child(holder, "Distant leaves");
        var combined = packed.CreateMesh();
        combined.name = key.Replace('/', ' ');
        child.gameObject.AddComponent<MeshFilter>().sharedMesh = AztecJungleCourse.SaveDetail(combined);
        var farRenderer = child.gameObject.AddComponent<MeshRenderer>();
        farRenderer.sharedMaterial = far;
        Cheap(farRenderer);
        var lod = holder.gameObject.AddComponent<LODGroup>();
        lod.SetLODs(new[] { new LOD(holder.name.StartsWith("Lip ") ? .32f : .60f, plants.Cast<Renderer>().ToArray()), new LOD(holder.name.StartsWith("Lip ") ? .026f : .046f, new Renderer[] { farRenderer }) });
        lod.localReferencePoint = Vector3.zero;
        lod.size = .35f * (15 + .30f * envelope.size.magnitude);
        var meshMid = fronds.Pack(lod);
        if (!meshMid) return;
        meshMid.name = combined.name + " fronds";
        fronds.Insert(lod, AztecJungleCourse.SaveDetail(meshMid));
    }
}
