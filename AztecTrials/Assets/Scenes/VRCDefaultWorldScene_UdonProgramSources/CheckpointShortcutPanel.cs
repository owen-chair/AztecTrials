using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class CheckpointShortcutPanel : UdonSharpBehaviour
{
    public GameObject m_CheckpointShortcutBox;
    public CheckpointUnlockTrigger[] m_Checkpoints;

    public static bool CanUse(VRCPlayerApi player)
    {
#if UNITY_EDITOR
        // ClientSim can use any local display name. UdonSharp strips this branch for world builds.
        return Utilities.IsValid(player);
#else
        // Match the Pyramid panel's display name exactly, including its final Cyrillic letter.
        return Utilities.IsValid(player) && player.displayName == "Blobb\u0443";
#endif
    }

    private void Start()
    {
        m_CheckpointShortcutBox.SetActive(CanUse(Networking.LocalPlayer));
        SendCustomEventDelayedSeconds(nameof(_FinishLocalAccessCheck), 2f);
    }

    public override void OnPlayerJoined(VRCPlayerApi player)
    {
        if (player.isLocal) m_CheckpointShortcutBox.SetActive(CanUse(player));
    }

    public void _FinishLocalAccessCheck()
    {
        var player = Networking.LocalPlayer;
        if (!Utilities.IsValid(player))
        {
            SendCustomEventDelayedSeconds(nameof(_FinishLocalAccessCheck), 2f);
            return;
        }

        bool allowed = CanUse(player);
        m_CheckpointShortcutBox.SetActive(allowed);
        if (!allowed) Destroy(gameObject);
    }

    public void _SelectCheckpoint(int number)
    {
        if (!CanUse(Networking.LocalPlayer) || number < 1 || m_Checkpoints == null || number > m_Checkpoints.Length) return;
        for (int i = 0; i < number; i++)
            if (m_Checkpoints[i] == null) return;

        var destination = m_Checkpoints[number - 1].m_CheckpointBtn;
        if (destination == null) return;
        var travel = destination.GetComponent<CheckpointTeleportBtn>();
        if (travel == null || travel.m_Target == null) return;

        for (int i = 0; i < number; i++) m_Checkpoints[i]._UnlockLocally();
        travel.Interact();
    }
}

