using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using UdonSharpEditor;

// Author and install native scene geometry. VRChat runs the existing occlusion manager
// and ordinary LODGroups; there is no procedural generation or Update on the client.
internal static class AztecJungleCourse
{
    internal const string Folder = "Assets/Models/azec/lower terrain/Jungle River/";
    internal const string Prefab = Folder + "Jungle river reaches.prefab";
    internal const string Details = Folder + "Forest meshes.asset";
    static Dictionary<string, Mesh> details;
    static readonly HashSet<string> used = new HashSet<string>();

    internal static Mesh SaveMesh(Mesh m)
    {
        var path = Folder + m.name + ".asset";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (!existing)
        {
            AssetDatabase.CreateAsset(m, path);
            return m;
        }
        return UpdateMesh(existing, m);
    }
    internal static Mesh SaveDetail(Mesh m)
    {
        used.Add(m.name);
        if (details.TryGetValue(m.name, out var old))
            return UpdateMesh(old, m);
        if (!AssetDatabase.LoadMainAssetAtPath(Details))
            AssetDatabase.CreateAsset(new Mesh { name = "Forest meshes" }, Details);
        AssetDatabase.AddObjectToAsset(m, Details);
        details.Add(m.name, m);
        return m;
    }

    // Update the mesh through Unity's mesh API. CopySerialized can leave a loaded
    // renderer drawing the previous index buffer even after the scene is reopened.
    internal static Mesh UpdateMesh(Mesh asset, Mesh generated)
    {
        var writable = Mesh.AllocateWritableMeshData(1);
        try
        {
            using (var readable = Mesh.AcquireReadOnlyMeshData(generated))
            {
                var source = readable[0];
                var dest = writable[0];
                dest.SetVertexBufferParams(source.vertexCount, generated.GetVertexAttributes());
                for (int stream = 0; stream < source.vertexBufferCount; stream++)
                    dest.GetVertexData<byte>(stream).CopyFrom(source.GetVertexData<byte>(stream));

                if (source.indexFormat == IndexFormat.UInt16)
                {
                    var indices = source.GetIndexData<ushort>();
                    dest.SetIndexBufferParams(indices.Length, IndexFormat.UInt16);
                    dest.GetIndexData<ushort>().CopyFrom(indices);
                }
                else
                {
                    var indices = source.GetIndexData<uint>();
                    dest.SetIndexBufferParams(indices.Length, IndexFormat.UInt32);
                    dest.GetIndexData<uint>().CopyFrom(indices);
                }
                dest.subMeshCount = source.subMeshCount;
                for (int i = 0; i < source.subMeshCount; i++)
                    dest.SetSubMesh(i, source.GetSubMesh(i), MeshUpdateFlags.DontRecalculateBounds);
            }
        }
        catch
        {
            writable.Dispose();
            throw;
        }
        Mesh.ApplyAndDisposeWritableMeshData(writable, asset, MeshUpdateFlags.DontRecalculateBounds);
        asset.bounds = generated.bounds;
        asset.UploadMeshData(false);
        EditorUtility.SetDirty(asset);
        UnityEngine.Object.DestroyImmediate(generated);
        return asset;
    }
    internal static Material Soil()
    {
        const string file = Folder + "Forest soil.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(file);
        if (!mat)
        {
            mat = new Material(Shader.Find(AztecRoadLighting.GroundShader)) { name = "Forest soil" };
            AssetDatabase.CreateAsset(mat, file);
        }
        var mud = AssetDatabase.LoadAssetAtPath<Material>(AztecRoadLighting.GroundMaterial);
        mat.shader = mud.shader;
        AztecRoadLighting.SetSurface(mat, 3);
        mat.SetTexture("_RootsTex", mud.GetTexture("_RootsTex"));
        mat.SetVector("_RoadSun", mud.GetVector("_RoadSun"));
        AztecEveningCanopy.Bind(mat);
        EditorUtility.SetDirty(mat);
        return mat;
    }
    static Transform Hill()
    {
        var s = SceneManager.GetActiveScene();
        if (s.path != "Assets/Scenes/VRCDefaultWorldScene.unity" || EditorApplication.isPlaying)
            throw new InvalidOperationException("Open the Aztec world in Edit mode.");
        return s.GetRootGameObjects().Single(x => x.name == "start hill").transform;
    }
    [MenuItem("Tools/Environment/Jungle river/Rebuild river and forest assets")]
    public static void Bake() => BakeRiver(false);

    [MenuItem("Tools/Environment/Jungle river/Refit camp and lookout banks")]
    public static void RefitBanks() => BakeRiver(true);

    [MenuItem("Tools/Environment/Jungle river/Seat overhanging foliage on the banks")]
    public static void RefitBankFoliage()
    {
        var hill = Hill();
        var forest = hill.Find(AztecJungleForest.Root);
        if (!forest) throw new InvalidOperationException("Install the jungle river before seating its foliage.");
        var fit = new AztecBankRootFit(hill, forest);
        var contents = PrefabUtility.LoadPrefabContents(Prefab);
        int planted;
        try
        {
            var frame = forest.localToWorldMatrix * contents.transform.worldToLocalMatrix;
            planted = fit.Fit(contents.transform, frame, false);
            if (planted > 0 && !PrefabUtility.SaveAsPrefabAsset(contents, Prefab))
                throw new IOException("Unable to save the rooted riverbank planting.");
        }
        finally { PrefabUtility.UnloadPrefabContents(contents); }
        AssetDatabase.SaveAssetIfDirty(new GUID(AssetDatabase.AssetPathToGUID(Details)));

        // Hand-placed hill plants and a few entrance overrides live in the scene.
        int local = fit.Fit(forest, Matrix4x4.identity, true);
        foreach (var owner in new[] { "objects/plant spam", "rocks/rock group 3/Zipline shoulder planting" })
        {
            var t = hill.Find(owner);
            if (t) local += fit.Fit(t, Matrix4x4.identity, true);
        }
        if (planted > 0) AztecClimbPlanting.RefitRiverOutlines(hill);
        if (local > 0) EditorSceneManager.MarkSceneDirty(hill.gameObject.scene);
        SceneView.RepaintAll();
        Debug.Log($"Seated {planted} riverbank clumps and {local} local plantings.");
    }

    [MenuItem("Tools/Environment/Jungle river/Refit driving surface")]
    public static void RefitDrivingSurface()
    {
        var hill = Hill();
        new AztecJungleTerrain(hill, new AztecJunglePath()).Bake();
        AssetDatabase.SaveAssets();
        InstallDrivingSurfaces(hill);
        Physics.SyncTransforms();
        if (hill.Find(AztecJungleForest.Root)) RefitBankFoliage();
        EditorSceneManager.MarkSceneDirty(hill.gameObject.scene);
        SceneView.RepaintAll();
    }

    [MenuItem("Tools/Environment/Jungle river/Refit forest interior")]
    public static void RefitForestInterior()
    {
        var hill = Hill();
        var path = new AztecJunglePath();
        FitForestPrefab(path, new AztecJungleTerrain(hill, path));
        AssetDatabase.SaveAssets();
        Install();
        SceneView.RepaintAll();
    }

    static void FitForestPrefab(AztecJunglePath path, AztecJungleTerrain terrain)
    {
        var contents = PrefabUtility.LoadPrefabContents(Prefab);
        try
        {
            AztecForestInterior.Fit(contents.transform, path, terrain);
            if (!PrefabUtility.SaveAsPrefabAsset(contents, Prefab))
                throw new IOException("Unable to save the forest interior.");
        }
        finally { PrefabUtility.UnloadPrefabContents(contents); }
    }

    static void BakeRiver(bool endsOnly)
    {
        var hill = Hill();
        var path = new AztecJunglePath();
        if (!AssetDatabase.IsValidFolder(Folder.TrimEnd('/')))
            AssetDatabase.CreateFolder("Assets/Models/azec/lower terrain", "Jungle River");
        foreach (int section in new[] { 1, 4 })
        {
            var apron = AztecRoadLighting.Surface(section, true);
            apron.CopyPropertiesFromMaterial(AztecRoadLighting.Surface(section));
            AztecRoadLighting.SetSurface(apron, 1);
            EditorUtility.SetDirty(apron);
        }
        var surface = new AztecJungleTerrain(hill, path);
        surface.Bake();
        var root = new GameObject(AztecJungleForest.Root);
        try
        {
            used.Clear();
            details = AssetDatabase.LoadAllAssetsAtPath(Details).OfType<Mesh>().ToDictionary(m => m.name);
            var art = new AztecJungleForest(root.transform, path, surface, endsOnly);
            art.StampBanks(hill.Find("objects/plant spam"));
            art.Grow();
            new AztecBankRootFit(hill, root.transform).Fit(root.transform, Matrix4x4.identity, false);
            var original = hill.Find("jungle ambience");
            if (original)
            {
                var sound = UnityEngine.Object.Instantiate(original.gameObject, root.transform);
                sound.name = "Lower river ambience";
                sound.transform.position = path.At(path.Length * .26f, 0, 61);
                var spatial = sound.GetComponent<VRC.SDK3.Components.VRCSpatialAudioSource>();
                if (spatial)
                {
                    spatial.Near = 95;
                    spatial.Far = 625;
                }
                sound.GetComponent<AudioSource>().maxDistance = 625;
            }
            MakeGuards(root.transform, path, surface);
            if (endsOnly)
            {
                SaveBankAreas(art);
                FitForestPrefab(path, surface);
            }
            else
            {
                AztecForestInterior.Fit(root.transform, path, surface);
                if (!PrefabUtility.SaveAsPrefabAsset(root, Prefab))
                    throw new IOException("Unable to save the jungle route prefab.");
            }
            foreach (var e in details.Where(p => !used.Contains(p.Key)).ToArray())
                if (!AssetDatabase.IsMainAsset(e.Value) && (!endsOnly || art.OwnsDetail(e.Key)))
                    UnityEngine.Object.DestroyImmediate(e.Value, true);
            AssetDatabase.SaveAssets();
        }
        finally { UnityEngine.Object.DestroyImmediate(root); details = null; }
    }
    // Keep the existing visibility roots and the shade painter's work on the rest of
    // the route when an edit only touches the two ends.
    static void SaveBankAreas(AztecJungleForest art)
    {
        var contents = PrefabUtility.LoadPrefabContents(Prefab);
        try
        {
            foreach (var from in art.EditedAreas)
            {
                var to = contents.transform.Find(from.name);
                if (!to) throw new IOException("Missing forest area " + from.name);
                foreach (var old in Children(to)) UnityEngine.Object.DestroyImmediate(old.gameObject);
                foreach (var child in Children(from))
                {
                    child.SetParent(null, true);
                    SceneManager.MoveGameObjectToScene(child.gameObject, contents.scene);
                    child.SetParent(to, true);
                }
            }
            if (!PrefabUtility.SaveAsPrefabAsset(contents, Prefab))
                throw new IOException("Unable to save the refitted river banks.");
        }
        finally { PrefabUtility.UnloadPrefabContents(contents); }
    }
    static void MakeGuards(Transform root, AztecJunglePath path, AztecJungleTerrain terrain)
    {
        var verts = new List<Vector3>();
        var tris = new List<int>();
        var originals = Enumerable.Range(1, 2).Select(i =>
        {
            var src = GameObject.Find("start hill/split" + i + "_1").transform;
            var copy = new GameObject("Source bank sampler");
            copy.transform.SetPositionAndRotation(src.position, src.rotation);
            copy.transform.localScale = src.lossyScale;
            var c = copy.AddComponent<MeshCollider>();
            c.sharedMesh = AssetDatabase.LoadAllAssetsAtPath("Assets/Models/azec/lower terrain/split/split" + i + ".fbx").OfType<Mesh>().Single();
            return c;
        }).ToArray();
        try
        {
            Physics.SyncTransforms();
            foreach (var r in path.reaches)
            {
                int steps = Mathf.CeilToInt((r.end - r.start) / 3);
                foreach (int side in new[] { -1, 1 })
                {
                    for (int j = 0; j <= steps; j++)
                    {
                        float t = (float)j / steps, x = Mathf.Lerp(r.from, r.to, t);
                        float width = 16;
                        bool found = false;
                        for (int d = 5; d <= 52; d++)
                        {
                            var ray = new Ray(new Vector3(x, 102, AztecJunglePath.Centre(x) + side * d), Vector3.down);
                            if (originals.Any(o => o.Raycast(ray, out var hit, 50) && hit.point.y >= 74.45f))
                            {
                                width = d;
                                found = true;
                                break;
                            }
                        }
                        if (!found)
                            width = x < -230 ? 39 : 20;
                        var p = terrain.Project(r, new Vector3(x, 72, AztecJunglePath.Centre(x) + side * (width + 4)));
                        int k = verts.Count;
                        verts.Add(p - Vector3.up * 3);
                        verts.Add(p + Vector3.up * 10);
                        if (j > 0)
                        {
                            if (side == 1)
                                tris.AddRange(new[] { k - 2, k - 1, k, k, k - 1, k + 1 });
                            else
                                tris.AddRange(new[] { k, k - 1, k - 2, k + 1, k - 1, k });
                        }
                    }
                }
            }
            // Behind the starting camp the river disappears into scrub. Keep wheels on the
            // authored ground until a future reach moves this head of the river upstream.
            int cap = verts.Count;
            foreach (float d in new[] { -49f, 49f })
            {
                verts.Add(path.At(AztecJungleTerrain.CampStation(AztecJungleTerrain.CampCut) - 2, d, 63));
                verts.Add(path.At(AztecJungleTerrain.CampStation(AztecJungleTerrain.CampCut) - 2, d, 83));
            }
            tris.AddRange(new[] { cap, cap + 1, cap + 2, cap + 2, cap + 1, cap + 3 });
            var mesh = new Mesh { name = "Bank boundaries" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            var guard = AztecJungleForest.Child(root, "Bank boundaries");
            guard.gameObject.AddComponent<MeshCollider>().sharedMesh = SaveDetail(mesh);
        }
        finally { foreach (var o in originals) UnityEngine.Object.DestroyImmediate(o.gameObject); }
    }
    public static Vector3 CampPosition(AztecJunglePath p, Vector3 v) => p.At(0, 0, 0) + p.Rotation(0) * (v - new Vector3(-289, 0, 625));
    static void MoveCamp(Transform t, Vector3 origin, Vector3 destination, Quaternion delta)
    {
        if (!t)
            return;
        Undo.RecordObject(t, "Relocate river camp");
        t.SetPositionAndRotation(destination + delta * (t.position - origin), delta * t.rotation);
        PrefabUtility.RecordPrefabInstancePropertyModifications(t);
    }
    static void RegisterCamp(Transform hill, Scene scene, AztecJunglePath path)
    {
        var marker = hill.Find("Camp survey origin");
        if (!marker)
        {
            marker = AztecJungleForest.Child(hill, "Camp survey origin");
            marker.SetPositionAndRotation(new Vector3(-289, 0, 625), Quaternion.identity);
            Undo.RegisterCreatedObjectUndo(marker.gameObject, "Register river camp");
        }
        var destination = path.At(0, 0, 0);
        var rotation = path.Rotation(0);
        var delta = rotation * Quaternion.Inverse(marker.rotation);
        if (Vector3.Distance(marker.position, destination) < .001f && Quaternion.Angle(rotation, marker.rotation) < .001f)
            return;
        var objects = scene.GetRootGameObjects().Where(o => o.name.StartsWith("ST-Thunder_Main", StringComparison.Ordinal)).Select(o => o.transform).ToList();
        objects.AddRange(new[]{hill.Find("objects/large/tree spawn group"),GameObject.Find("World/VRCWorld").transform,
            hill.Find("respawn"),hill.Find("timestarttrigger"),GameObject.Find("World/light probes/LightProbes")?.transform});
        foreach (var t in objects)
            MoveCamp(t, marker.position, destination, delta);
        Undo.RecordObject(marker, "Register river camp");
        marker.SetPositionAndRotation(destination, rotation);
    }
    static void KeepFootPlanting(Transform[] old, Transform upper)
    {
        var edge = AztecJungleForest.Child(upper, "Cliff-foot understory");
        foreach (var group in old)
            foreach (var f in group.GetComponentsInChildren<MeshFilter>(true))
            {
                var p = f.transform.position;
                var r = f.GetComponent<MeshRenderer>();
                if (!r || !f.sharedMesh || AssetDatabase.GetAssetPath(f.sharedMesh) != AztecRiverbankImport.MeshAsset ||
                    p.x < -300 || p.x > -214 || p.z < AztecJunglePath.ApronZ || p.z > 785)
                    continue;
                var t = AztecJungleForest.Child(edge, f.name);
                t.position = p;
                t.rotation = f.transform.rotation;
                // Preserve mirrored placements and the exact authored dimensions.
                var scale = f.transform.lossyScale;
                var inherited = t.lossyScale;
                t.localScale = new Vector3(scale.x / inherited.x, scale.y / inherited.y, scale.z / inherited.z);
                t.gameObject.AddComponent<MeshFilter>().sharedMesh = f.sharedMesh;
                var copy = t.gameObject.AddComponent<MeshRenderer>();
                EditorUtility.CopySerialized(r, copy);
            }
    }
    static void Changed(UnityEngine.Object o)
    {
        EditorUtility.SetDirty(o);
        PrefabUtility.RecordPrefabInstancePropertyModifications(o);
    }
    static void Remove(Transform t)
    {
        Undo.DestroyObjectImmediate(t.gameObject);
    }
    static Transform[] Children(Transform t) => t.Cast<Transform>().ToArray();
    static void StripLinks(ref int[] sources, ref int[] targets)
    {
        if (sources == null || targets == null)
            return;
        bool Obsolete(int i) => (i >= 1 && i <= 6) || (i >= 21 && i <= 25);
        var a = sources;
        var b = targets;
        var keep = Enumerable.Range(0, Math.Min(a.Length, b.Length)).Where(i => !Obsolete(a[i]) && !Obsolete(b[i])).ToArray();
        sources = keep.Select(i => a[i]).ToArray();
        targets = keep.Select(i => b[i]).ToArray();
    }
    static void InstallDrivingSurfaces(Transform hill)
    {
        for (int i = 1; i <= 5; i++)
        {
            var t = hill.Find("split" + i + "_1");
            var filter = t.GetComponent<MeshFilter>();
            var collider = t.GetComponent<MeshCollider>();
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(Folder + AztecJungleTerrain.DriveMeshName(i) + ".asset");
            if (!mesh)
                throw new InvalidOperationException("Missing driving surface for " + t.name);
            Undo.RecordObjects(new UnityEngine.Object[] { filter, collider }, "Install driving surface");
            filter.sharedMesh = mesh;
            collider.sharedMesh = null;
            collider.sharedMesh = mesh;
            Changed(filter);
            Changed(collider);
            var renderer = t.GetComponent<MeshRenderer>();
            var dirt = AztecRoadLighting.Surface(i);
            var materials = mesh.subMeshCount == 2 ? new[] { dirt, AztecRoadLighting.Surface(i, true) } : new[] { dirt };
            if (!renderer.sharedMaterials.SequenceEqual(materials))
            {
                Undo.RecordObject(renderer, "Fit section canopy lighting");
                renderer.sharedMaterials = materials;
                Changed(renderer);
            }
        }
    }

    [MenuItem("Tools/Environment/Jungle river/Install in open world")]
    public static void Install()
    {
        var hill = Hill();
        var path = new AztecJunglePath();
        var scene = hill.gameObject.scene;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
        if (!prefab)
            throw new InvalidOperationException("Bake the river assets first.");
        var mgr = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<OcclusionManager>(true)).Single();
        var installed = hill.Find(AztecJungleForest.Root);
        bool first = !installed;
        if (first)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            installed = instance.transform;
            installed.SetParent(hill, true);
            Undo.RegisterCreatedObjectUndo(instance, "Install jungle river");
            var grove = hill.Find("objects/large");
            var camp = grove.Find("tree spawn group/tents etc");
            foreach (var group in Children(grove).Take(3))
                foreach (var t in Children(group))
                {
                    if (t == camp)
                        continue;
                    if (t.position.z >= AztecJunglePath.ApronZ && t.position.z < 785 && t.position.x >= -300 && t.position.x <= -214)
                        Undo.SetTransformParent(t, hill.Find("rocks/rock group 2"), "Keep lookout planting");
                    else if (group != camp.parent || t.position.x >= -220 || t.position.z >= 669)
                        Remove(t);
                }
            // The distant cliffs, their trees, the upper road and the canyon panorama keep their original placement.
            foreach (var t in Children(hill.Find("tree billboards")))
                if (t.name.StartsWith("Sprite") || t.position.z < 720)
                    Remove(t);
            foreach (var t in Children(hill.Find("rocks/rock group 1")))
                if (t.position.y < 108)
                    Remove(t);
            foreach (var t in Children(hill.Find("othercolliders")))
                if (t.position.z < AztecJunglePath.ApronZ)
                    Remove(t);
        }
        RegisterCamp(hill, scene, path);
        var metric = GameObject.Find("GenericMetrics/Jungle_Corner1");
        if (metric)
        {
            var t = metric.transform;
            Undo.RecordObject(t, "Move jungle corner trigger");
            var f = path.Forward(291);
            t.SetPositionAndRotation(path.At(291, 0, 70 + path.Lift(291)), Quaternion.LookRotation(new Vector3(f.x, 0, f.y)));
        }
        InstallDrivingSurfaces(hill);
        var sectors = Children(installed).Where(t => t.name.StartsWith("Forest ", StringComparison.Ordinal)).OrderBy(t => t.name).ToArray();
        Undo.RecordObject(mgr, "Update river visibility bounds");
        var roots = mgr.m_AreaRoots.ToList();
        var distances = mgr.m_AreaDisableDistances.ToList();
        var centres = mgr.m_AreaBoundsCenter.ToList();
        var extents = mgr.m_AreaBoundsExtents.ToList();
        if (first)
        {
            var old = Children(hill.Find("objects/plant spam")).Take(6).ToArray();
            KeepFootPlanting(old, hill.Find("objects/plant spam/seventh group"));
            for (int i = 0; i < 6; i++)
            {
                int at = roots.IndexOf(old[i].gameObject);
                if (at < 0)
                    throw new InvalidOperationException("Missing bank visibility area");
                roots[at] = sectors[i].gameObject;
                distances[at] = 100;
                Remove(old[i]);
            }
        }
        foreach (var area in sectors)
            if (!roots.Contains(area.gameObject))
            {
                roots.Add(area.gameObject);
                distances.Add(100);
                centres.Add(Vector3.zero);
                extents.Add(Vector3.zero);
            }
        for (int i = 0; i < roots.Count; i++)
        {
            var g = roots[i];
            if (!g)
                continue;
            if (!(g.transform == hill || g.transform.IsChildOf(hill)))
                continue;
            var rr = g.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled && r.gameObject.activeSelf && r.bounds.size.sqrMagnitude > 0).ToArray();
            if (rr.Length == 0)
            {
                if (i >= 10 && i <= 12)
                {
                    centres[i] = path.At(20, 0, 74);
                    extents[i] = Vector3.one;
                }
                continue;
            }
            var b = rr[0].bounds;
            foreach (var r in rr)
                b.Encapsulate(r.bounds);
            centres[i] = b.center;
            extents[i] = b.extents + Vector3.one * 1.2f;
        }
        mgr.m_AreaRoots = roots.ToArray();
        mgr.m_AreaDisableDistances = distances.ToArray();
        mgr.m_AreaBoundsCenter = centres.ToArray();
        mgr.m_AreaBoundsExtents = extents.ToArray();
        StripLinks(ref mgr.m_AlwaysDisableLinkSourceAreaIndices, ref mgr.m_AlwaysDisableLinkTargetAreaIndices);
        StripLinks(ref mgr.m_AlwaysDisplayLinkSourceAreaIndices, ref mgr.m_AlwaysDisplayLinkTargetAreaIndices);
        Changed(mgr);
        UdonSharpEditorUtility.CopyProxyToUdon(mgr);
        Physics.SyncTransforms();
        EditorSceneManager.MarkSceneDirty(scene);
    }
}
