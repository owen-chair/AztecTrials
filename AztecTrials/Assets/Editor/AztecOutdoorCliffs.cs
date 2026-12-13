using System;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

public static class AztecOutdoorCliffs
{
    static readonly string[] Paths = {
        "temple canyon/rock cliffs/rock cliffs/rock cliffs temple side",
        "temple canyon/rock cliffs/rock cliffs/rock cliffs path side",
        "start hill/rocks/rock group 2",
        "start hill/rocks/rock group 3"
    };

    [MenuItem("Tools/Aztec/Exterior/Install canyon escarpments")]
    public static void Rebuild()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Install in Edit Mode.");
        var scene=SceneManager.GetActiveScene();
        if(scene.path!="Assets/Scenes/VRCDefaultWorldScene.unity")throw new InvalidOperationException("Open the Aztec world scene first.");
        var parents=Paths.Select(p=>{
            int slash=p.IndexOf('/');
            var r=scene.GetRootGameObjects().Single(o=>o.name==p.Substring(0,slash));
            return r.transform.Find(p.Substring(slash+1));
        }).ToArray();
        var prefabs=EscarpmentImporter.Sectors.Select(n=>AssetDatabase.LoadAssetAtPath<GameObject>(EscarpmentImporter.Folder+n+".escarpment")).ToArray();
        if(parents.Any(p=>!p)||prefabs.Any(p=>!p||!p.GetComponentInChildren<LODGroup>()))throw new InvalidOperationException("Missing canyon parent or imported cliff mesh.");
        Undo.IncrementCurrentGroup();
        int undo=Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Install canyon escarpments");
        for(int i=0;i<parents.Length;i++)
        {
            var parent=parents[i];
            var existing=parent.Find("Limestone escarpment");
            if(existing && PrefabUtility.GetCorrespondingObjectFromSource(existing.gameObject)!=prefabs[i])
                throw new InvalidOperationException("Unexpected cliff object at "+Paths[i]);
            if(!existing)
            {
                var go=(GameObject)PrefabUtility.InstantiatePrefab(prefabs[i],scene);
                Undo.RegisterCreatedObjectUndo(go,"Install cliff");
                go.name="Limestone escarpment";
                go.transform.position=EscarpmentImporter.Origins[i];
                go.transform.SetParent(parent,true);
                PrefabUtility.RecordPrefabInstancePropertyModifications(go);
                PrefabUtility.RecordPrefabInstancePropertyModifications(go.transform);
            }
            foreach(var f in parent.GetComponentsInChildren<MeshFilter>(true))
            {
                if(!f.sharedMesh || !AssetDatabase.GetAssetPath(f.sharedMesh).StartsWith("Assets/Models/Other/RockPack1/",StringComparison.Ordinal))continue;
                var renderer=f.GetComponent<MeshRenderer>();
                if(renderer && renderer.enabled)
                {
                    Undo.RecordObject(renderer,"Retire blockout renderer");renderer.enabled=false;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                }
                foreach(var c in f.GetComponents<Collider>().Where(c=>c.enabled))
                {
                    Undo.RecordObject(c,"Retire blockout collider");c.enabled=false;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(c);
                }
            }
        }
        AztecClimbPlanting.Refit();
        Undo.CollapseUndoOperations(undo);
        EditorSceneManager.MarkSceneDirty(scene);
    }
}