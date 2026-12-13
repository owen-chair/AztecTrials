using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

// The scene copy used by Play Mode and the world export gets independent collision.
// Artists can continue to move or reimport the original terrain normally.
internal sealed class AztecDrivingGround : IProcessSceneWithReport
{
    internal const string RootName = "Course driving collision";
    private const string World = "Assets/Scenes/VRCDefaultWorldScene.unity";
    private static readonly string[] Roads =
    {
        "start hill/split1_1", "start hill/split2_1", "start hill/split3_1", "start hill/split4_1", "start hill/split5_1",
        "temple canyon/temple/temple_uvmapped_merged",
        "TempleInside/temple inside initial/shaft",
        "TempleInside/boulder tunnel/boulderTunnel",
        "TempleInside/boulder tunnel exit/boulderTunnelExit",
        "TempleInside/boulder tunnel exit/sandFloor_1",
        "TempleInside/crushing walls room/sandFloor_crushingWalls_1",
        "TempleInside/jumpRoomConnector/sandFloor_jumpRoomConnector_1",
        "TempleInside/jumpRoom/cave", "TempleInside/jumpRoom/cave_midrock",
        "TempleInside/fireRoomConnector/fireRoomConnector_sandFloor_1"
    };

    // Before the SDK processes the scene's Udon programs.
    public int callbackOrder => -100;

    public void OnProcessScene(Scene scene, BuildReport report)
    {
        var roots = scene.GetRootGameObjects();
        // VRChat also processes a temporary copy of the world under a different asset path.
        if (scene.path != World && !(roots.Any(r => r.name == "start hill") && roots.Any(r => r.name == "TempleInside"))) return;
        if (roots.Any(r => r.name == RootName)) return;

        var roads = FindRoads(scene);
        if (roads.Length == 0) return;
        var ground = new GameObject(RootName);
        SceneManager.MoveGameObjectToScene(ground, scene);
        var poses = new Dictionary<Transform, Transform>();
        foreach (var source in roads)
        {
            var target = CopyPose(source.transform, ground.transform, poses).gameObject;
            target.layer = source.gameObject.layer;
            target.tag = source.gameObject.tag;
            var copy = target.AddComponent<MeshCollider>();
            EditorUtility.CopySerialized(source, copy);
            // Keep authored references valid while PhysX uses the independent copy.
            source.enabled = false;
        }
    }

    internal static MeshCollider[] FindRoads(Scene scene)
    {
        var roots = scene.GetRootGameObjects();
        var roads = new List<MeshCollider>(Roads.Length);
        for (int i = 0; i < Roads.Length; i++)
        {
            string path = Roads[i];
            int slash = path.IndexOf('/');
            string rootName = path.Substring(0, slash);
            var root = roots.FirstOrDefault(r => r.name == rootName);
            var part = root ? root.transform.Find(path.Substring(slash + 1)) : null;
            var road = part ? part.GetComponent<MeshCollider>() : null;
            if (!road || !road.enabled || !road.sharedMesh || road.isTrigger || road.attachedRigidbody ||
                part.GetComponentInParent<UdonSharp.UdonSharpBehaviour>(true) || part.GetComponentInParent<Animator>(true) ||
                part.GetComponentInParent<Animation>(true))
            {
                Debug.LogWarning("Permanent road collision skipped at " + path + ". Check the terrain path and collider setup.");
                continue;
            }
            roads.Add(road);
        }
        return roads.ToArray();
    }

    // Copy the transform chain so rotated or non-uniformly scaled imports keep their exact frame.
    private static Transform CopyPose(Transform source, Transform ground, Dictionary<Transform, Transform> poses)
    {
        if (!source) return ground;
        if (poses.TryGetValue(source, out var existing)) return existing;
        var parent = CopyPose(source.parent, ground, poses);
        var copy = new GameObject(source.name).transform;
        copy.SetParent(parent, false);
        copy.localPosition = source.localPosition;
        copy.localRotation = source.localRotation;
        copy.localScale = source.localScale;
        poses.Add(source, copy);
        return copy;
    }
}
