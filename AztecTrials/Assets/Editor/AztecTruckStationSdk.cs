using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

// A Worlds project needs the native avatar state behaviours to author a custom
// VRCStation. The client provides them at runtime. Restore the official assembly
// locally so opening the project and rebuilding the world resolve the same types.
internal sealed class AztecTruckStationSdk : AssetPostprocessor
{
    const string Package = "com.vrchat.avatars-3.10.4.zip";
    const string ArchiveSha256 = "6cb00b0c23cfac2bff244b641142763d158875ff85cc3f64e9ea76464677c7bf";
    const string AssemblyGuid = "67cc4cb7839cd3741b63733d5adf0442";
    const string Destination = "Assets/Models/AztecThunder/Station SDK";
    const string Plugin = "Runtime/VRCSDK/Plugins/VRCSDK3A.dll";
    const string CabController = "Assets/Models/AztecThunder/Driver pedal stance.controller";

    static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved,
        string[] movedFrom, bool didDomainReload)
    {
        if (!didDomainReload && Array.IndexOf(imported, CabController) < 0 &&
            Array.IndexOf(imported, Destination + "/VRCSDK3A.dll") < 0) return;
        EditorApplication.delayCall -= RestoreCached;
        EditorApplication.delayCall += RestoreCached;
    }

    static bool Installed()
    {
        string path = AssetDatabase.GUIDToAssetPath(AssemblyGuid);
        return !string.IsNullOrEmpty(path) && AssetImporter.GetAtPath(path) is PluginImporter;
    }

    static void RestoreCached()
    {
        if (Installed())
        {
            RestoreStationLinks();
            return;
        }
        string cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "VRChatCreatorCompanion", "Repos", "com.vrchat.avatars", Package);
        if (File.Exists(cache)) Restore(cache);
        else Debug.LogWarning("The truck seats need the VRChat avatar animator assembly. Choose Aztec Trials > Truck > Import station SDK from ZIP and select " + Package + ".");
    }

    static void RestoreStationLinks()
    {
        // Unity can open a station controller before the SDK imports on a fresh
        // checkout. It keeps the behaviour subassets but drops their state links.
        var graph = AssetDatabase.LoadAssetAtPath<AnimatorController>(CabController);
        if (!graph || graph.layers.Length == 0) return;
        var behaviours = AssetDatabase.LoadAllAssetsAtPath(CabController).OfType<StateMachineBehaviour>().ToArray();
        bool changed = false;
        foreach (var child in graph.layers[0].stateMachine.states)
        {
            var state = child.state;
            var current = state.behaviours;
            var owned = behaviours.Where(b => b.name == state.name &&
                (b is VRC.SDKBase.VRC_AnimatorTrackingControl || b is VRC.SDKBase.VRC_AnimatorTemporaryPoseSpace))
                .OrderBy(b => b is VRC.SDKBase.VRC_AnimatorTrackingControl ? 0 : 1).ToArray();
            if (owned.Length == 0 || (current.All(b => b) && owned.All(b => current.Contains(b)))) continue;
            state.behaviours = owned.Concat(current.Where(b => b && !owned.Contains(b))).ToArray();
            EditorUtility.SetDirty(state);
            changed = true;
        }
        if (!changed) return;
        EditorUtility.SetDirty(graph);
        AssetDatabase.SaveAssetIfDirty(graph);
    }

    [MenuItem("Aztec Trials/Truck/Import station SDK from ZIP")]
    static void ChooseArchive()
    {
        if (Installed()) return;
        string archive = EditorUtility.OpenFilePanel("Select " + Package, "", "zip");
        if (archive.Length > 0) Restore(archive);
    }

    static void Restore(string path)
    {
        try
        {
            using (var stream = File.OpenRead(path))
            using (var hash = SHA256.Create())
            {
                string digest = BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "");
                if (!digest.Equals(ArchiveSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Select the official " + Package + " archive.");
                stream.Position = 0;
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
                {
                    // Place the importer and licence before the assembly. Existing
                    // identical files are safe to reuse after an interrupted import.
                    Directory.CreateDirectory(Destination);
                    foreach (string member in new[] { Plugin + ".meta", "license.txt.meta", "license.txt", Plugin })
                        InstallMember(archive, member);
                }
            }
            AssetDatabase.Refresh();
        }
        catch (Exception e)
        {
            Debug.LogError("Could not restore the truck station SDK. " + e.Message);
        }
    }

    static void InstallMember(ZipArchive archive, string member)
    {
        var entry = archive.GetEntry(member);
        if (entry == null) throw new InvalidDataException("Missing " + member);
        string target = Path.Combine(Destination, Path.GetFileName(member));
        string staged = Path.Combine("Temp", "truck-station-" + Guid.NewGuid().ToString("N"));
        try
        {
            entry.ExtractToFile(staged);
            if (File.Exists(target))
            {
                if (!File.ReadAllBytes(target).SequenceEqual(File.ReadAllBytes(staged)))
                    throw new IOException("A different file already exists at " + target);
            }
            else File.Move(staged, target);
        }
        finally
        {
            if (File.Exists(staged)) File.Delete(staged);
        }
    }
}
