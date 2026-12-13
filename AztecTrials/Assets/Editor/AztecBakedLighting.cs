using System.Linq;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

// Keep the lamp rig for the offline bakes. Neither the vertex colours nor
// the custom light probes require Light components in the playable world.
internal sealed class AztecBakedLighting : IProcessSceneWithReport
{
    public int callbackOrder => -90;

    public void OnProcessScene(Scene scene, BuildReport report)
    {
        // VRChat can export a temporary copy under a different scene path.
        var roots = scene.GetRootGameObjects();
        if (!roots.Any(r => r.name == "start hill") || !roots.Any(r => r.name == "TempleInside")) return;
        foreach (var root in roots)
            foreach (var light in root.GetComponentsInChildren<Light>(true))
                Object.DestroyImmediate(light);
    }
}
