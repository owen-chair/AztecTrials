using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;
using VRC.Udon;

// Keep built copies hidden even if the stone was enabled for inspection in the Editor.
public class CheckpointShortcutBoxBuild : IProcessSceneWithReport
{
    public int callbackOrder => -1;

    public void OnProcessScene(Scene scene, BuildReport report)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (UdonBehaviour behaviour in root.GetComponentsInChildren<UdonBehaviour>(true))
            {
                // VRChat can strip the UdonSharp proxy before processing the scene.
                if (behaviour.publicVariables.TryGetVariableValue(nameof(CheckpointShortcutPanel.m_CheckpointShortcutBox), out GameObject box) && box != null)
                {
                    box.SetActive(false);
                }
            }
        }
    }
}
