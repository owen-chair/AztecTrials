using TMPro;
using UdonSharp;
using UnityEngine;

[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class SpawnCheckpointBoard : UdonSharpBehaviour
{
    public CheckpointUnlockTrigger[] checkpoints;
    public GameObject[] destinations;
    public GameObject emptyNotice;
    public TMP_Text progress;

    private void OnEnable() { Refresh(); }

    public void Refresh()
    {
        int unlocked = 0;
        for (int i = 0; i < checkpoints.Length; i++)
        {
            bool reached = checkpoints[i] && checkpoints[i]._unlocked;
            if (reached) unlocked++;
            destinations[i].SetActive(reached);
        }
        emptyNotice.SetActive(unlocked == 0);
        progress.text = unlocked + " unlocked";
    }
}
