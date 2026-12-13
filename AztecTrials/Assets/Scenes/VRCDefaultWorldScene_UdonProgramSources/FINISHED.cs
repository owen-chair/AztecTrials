using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FINISHED : UdonSharpBehaviour
{
    public timestarttrigger m_TimeStartTrigger;
    public CheckpointUnlockTrigger[] checkpoints;
    public SubmitTimeBtn panel;
    public float m_CompletionTime = -1f;
    [System.NonSerialized] public int elapsedMilliseconds;
    [System.NonSerialized] public bool qualified;
    private int _finishCount;

    // The final boulder's existing waypoint enables this object for the local rider.
    private void OnEnable() { TryLatchNow(); }

    public void TryLatchNow()
    {
        if (elapsedMilliseconds > 0 || !m_TimeStartTrigger || !m_TimeStartTrigger.m_HasStarted) return;
        int elapsed = Networking.GetServerTimeInMilliseconds() - m_TimeStartTrigger.startMilliseconds;
        if (elapsed <= 0) return;
        _finishCount = ReachedCheckpoints();
        elapsedMilliseconds = elapsed;
        m_CompletionTime = elapsed * .001f;
        m_TimeStartTrigger.finished = true;
        qualified = checkpoints != null && checkpoints.Length > 0 &&
            _finishCount == checkpoints.Length && m_TimeStartTrigger.timedCheckpoints == checkpoints.Length;
        if (panel) panel.RefreshTime();
    }

    public int ReachedCheckpoints()
    {
        if (elapsedMilliseconds > 0) return _finishCount;
        int reached = 0;
        for (int i = 0; checkpoints != null && i < checkpoints.Length; i++)
            if (checkpoints[i] && checkpoints[i]._unlocked) reached++;
        return reached;
    }
}
