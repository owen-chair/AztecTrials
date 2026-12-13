using UdonSharp;
using UnityEngine;

[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class CheckpointShortcutButton : UdonSharpBehaviour
{
    public CheckpointShortcutPanel m_Panel;
    [Min(1)] public int m_CheckpointNumber = 1;

    public override void Interact()
    {
        if (m_Panel != null) m_Panel._SelectCheckpoint(m_CheckpointNumber);
    }
}

