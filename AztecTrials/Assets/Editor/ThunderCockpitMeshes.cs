using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Update the meshes in place so the truck keeps every mesh GUID and local file ID.</summary>
public static class ThunderCockpitMeshes
{
    public const string Library = ThunderCabinSetup.Folder + "Control mechanisms.asset";
    static readonly string[] Names = { "Castings", "Instrument housing", "Handwheel", "ResetButton", "ModeButton", "Brake foot", "Handbrake" };

    [Serializable] sealed class Exchange { public int version; public Group[] groups; }
    [Serializable] sealed class Group { public string name; public float[] v, n, uv; public int[] c, tri; }

    [MenuItem("Aztec Trials/Rebake cockpit mechanisms...")]
    static void PickExport()
    {
        string file = EditorUtility.OpenFilePanel("Choose the cockpit JSON written by export_cockpit.py", "", "json");
        if (!string.IsNullOrEmpty(file)) Rebuild(file);
    }

    public static int Rebuild(string exportFile, string library = Library)
    {
        var source = JsonUtility.FromJson<Exchange>(File.ReadAllText(exportFile));
        if (source == null || source.version != 1 || source.groups == null || source.groups.Length != Names.Length)
            throw new InvalidDataException("Expected a version 1 cockpit export with all seven assemblies.");
        var groups = source.groups.ToDictionary(g => g.name);
        var current = AssetDatabase.LoadAllAssetsAtPath(library).OfType<Mesh>().ToDictionary(m => m.name);
        var changed = new Dictionary<Mesh, Mesh>();
        var temporary = new List<Mesh>();
        try {
            foreach (string name in Names) {
                if (!groups.TryGetValue(name, out var group)) throw new InvalidDataException("Missing assembly " + name);
                string assetName = name == "Castings" ? "Control mechanisms" : name;
                if (!current.TryGetValue(assetName, out var target))
                    throw new InvalidDataException("Missing original subasset " + assetName + " in " + library);
                var candidate = new Mesh { name = assetName };
                temporary.Add(candidate);
                ReadGeometry(candidate, group);
                if (!Equivalent(target, candidate)) changed.Add(target, candidate);
            }
            foreach (var pair in changed) {
                Undo.RegisterCompleteObjectUndo(pair.Key, "Rebake " + pair.Key.name);
                var target=pair.Key;
                var sourceMesh=pair.Value;
                // Replace Unity's live graphics buffers as well as the serialized
                // native mesh. The existing subasset and its file ID stay in place.
                target.Clear(false);
                target.indexFormat=sourceMesh.indexFormat;
                target.vertices=sourceMesh.vertices;
                target.normals=sourceMesh.normals;
                target.uv=sourceMesh.uv;
                target.colors32=sourceMesh.colors32;
                target.triangles=sourceMesh.triangles;
                target.bounds=sourceMesh.bounds;
                EditorUtility.SetDirty(target);
            }
            if (changed.Count > 0) {
                AssetDatabase.SaveAssetIfDirty(AssetDatabase.GUIDFromAssetPath(library));
                AssetDatabase.ImportAsset(library,ImportAssetOptions.ForceUpdate);
            }
            Debug.Log("Cockpit rebake verified seven meshes, updated " + changed.Count + " in " + library);
            return changed.Count;
        } finally {
            foreach (var mesh in temporary) UnityEngine.Object.DestroyImmediate(mesh);
        }
    }

    static void ReadGeometry(Mesh mesh, Group g)
    {
        int count = g.v == null ? 0 : g.v.Length / 3;
        if (count == 0 || g.v.Length != 3*count || g.n?.Length != 3*count || g.uv?.Length != 2*count
            || g.c?.Length != 4*count || g.tri == null || g.tri.Length == 0 || g.tri.Length % 3 != 0
            || g.tri.Any(i => i < 0 || i >= count) || g.c.Any(c => c < 0 || c > 255)
            || g.v.Concat(g.n).Concat(g.uv).Any(f => float.IsNaN(f) || float.IsInfinity(f)))
            throw new InvalidDataException("Malformed vertex data in " + g.name);
        var bind = Quaternion.identity;
        if (g.name == "Handwheel") bind = ThunderCabinSetup.WheelAxis;
        if (g.name == "ResetButton" || g.name == "ModeButton") bind = ThunderCabinSetup.ButtonAxis;
        var local = Quaternion.Inverse(bind);
        var vertices = new Vector3[count];
        var normals = new Vector3[count];
        var uv = new Vector2[count];
        var colors = new Color32[count];
        for (int i=0; i<count; ++i) {
            vertices[i] = local * new Vector3(g.v[i*3], g.v[i*3+1], g.v[i*3+2]);
            normals[i] = local * new Vector3(g.n[i*3], g.n[i*3+1], g.n[i*3+2]);
            uv[i] = new Vector2(g.uv[i*2], g.uv[i*2+1]);
            colors[i] = new Color32((byte)g.c[i*4], (byte)g.c[i*4+1], (byte)g.c[i*4+2], (byte)g.c[i*4+3]);
        }
        if (count > 65535) mesh.indexFormat = IndexFormat.UInt32;
        mesh.vertices = vertices;
        mesh.normals = normals;
        mesh.uv = uv;
        mesh.colors32 = colors;
        mesh.triangles = g.tri;
        mesh.RecalculateBounds();
    }

    static bool Equivalent(Mesh a, Mesh b)
    {
        if (a.subMeshCount != 1 || a.vertexCount != b.vertexCount || !a.triangles.SequenceEqual(b.triangles)
            || !a.uv.SequenceEqual(b.uv) || !a.colors32.SequenceEqual(b.colors32)) return false;
        var av = a.vertices;
        var bv = b.vertices;
        var an = a.normals;
        var bn = b.normals;
        if (an.Length != bn.Length) return false;
        for (int i=0; i<av.Length; ++i) {
            // UV and topology are exact. Blender's custom-normal encoding can move a
            // decoded normal by about 0.025 degrees without any artist edit.
            if ((av[i]-bv[i]).sqrMagnitude > 1e-12f || (an[i]-bn[i]).sqrMagnitude > 2.5e-7f) return false;
        }
        return true;
    }
}
