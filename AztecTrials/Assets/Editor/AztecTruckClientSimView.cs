using UnityEditor;
using UnityEngine;
using VRC.SDK3.ClientSim;
using VRC.SDKBase;

// ClientSim seats its tracking camera but leaves the utility avatar in its
// standing pose. When the truck fits that avatar's hips, the two eyes disagree.
[InitializeOnLoad]
internal static class AztecTruckClientSimView
{
    // Chassis-local metres, inside the clear band between the dash hood and header.
    // The stock simulator omits the station animation. In the two registered
    // headset photos the preferred eyes are about .755 m above the hip sockets
    // and .025 m forward of their midpoint.
    const float CabEyeAboveHip = .755f, CabEyeAheadOfHip = .025f;

    static ClientSimPlayer player;
    static IClientSimStation station;
    static Transform chassis, head, lookPivot, entry;
    static bool inCab;
    static Vector3 originalPivot;
    static Transform leftHip, rightHip;

    static AztecTruckClientSimView()
    {
        EditorApplication.update += Update;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
        AssemblyReloadEvents.beforeAssemblyReload += Release;
    }

    static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingPlayMode || state == PlayModeStateChange.EnteredEditMode) Release();
    }

    static void Release()
    {
        if (lookPivot) lookPivot.localPosition = originalPivot;
        lookPivot = null;
        chassis = null;
        station = null;
        player = null;
    }

    static void Update()
    {
        if (!EditorApplication.isPlaying || !Application.isPlaying) return;
        if (!player)
        {
            var local = Networking.LocalPlayer;
            if (!Utilities.IsValid(local)) return;
            player = local.GetClientSimPlayer();
            if (!player) return;
        }

        var current = player.GetStationHandler()?.GetCurrentStation();
        if (!ReferenceEquals(current, station))
        {
            if (lookPivot) lookPivot.localPosition = originalPivot;
            lookPivot = null;
            station = current;
            if (current != null) BindSeat(current);
        }
        if (!lookPivot || !head || !chassis) return;

        // This desktop pivot also carries the SDK hand rays and audio.
        Transform parent = lookPivot.parent;
        Vector3 previousLift = parent.TransformVector(lookPivot.localPosition - originalPivot);
        Vector3 stock = chassis.InverseTransformPoint(head.position - previousLift);
        if (!inCab && (!leftHip || !rightHip)) return;
        Vector3 hips = leftHip && rightHip
            ? chassis.InverseTransformPoint((leftHip.position + rightHip.position) * .5f)
            : new Vector3(0f, 1.225f + AztecTruck.CabSeatLift, .150f);
        Vector3 forward = chassis.InverseTransformDirection(entry.forward);
        Vector3 correction = Vector3.Project(hips + forward * CabEyeAheadOfHip - stock, forward);
        float eyeY = hips.y + CabEyeAboveHip;
        correction.y = (inCab ? Mathf.Clamp(eyeY, 1.970f + AztecTruck.CabSeatLift,
            1.990f + AztecTruck.CabSeatLift) : eyeY) - stock.y;
        Vector3 lift = chassis.TransformVector(correction);
        Vector3 desiredPivot = originalPivot + parent.InverseTransformVector(lift);
        if ((lookPivot.localPosition - desiredPivot).sqrMagnitude > 1e-8f)
            lookPivot.localPosition = desiredPivot;
    }

    static void BindSeat(IClientSimStation current)
    {
        var seat = current.GetStation();
        var truck = seat ? seat.GetComponentInParent<AztecTruck>() : null;
        if (!truck || !seat.seated || truck.seats == null) return;
        int index = System.Array.IndexOf(truck.seats, seat);
        if (index < 0) return;
        if (!(player.GetTrackingProvider() is ClientSimDesktopTrackingProvider desktop)) return;
        head = desktop.GetTrackingTransform(VRCPlayerApi.TrackingDataType.Head);
        // The desktop rig has an independent yaw pivot between its origin and head.
        if (!head || !head.parent || head.parent == desktop.transform ||
            !head.parent.IsChildOf(desktop.transform)) return;
        lookPivot = head.parent;
        originalPivot = lookPivot.localPosition;
        chassis = truck.transform;
        entry = seat.stationEnterPlayerLocation;
        inCab = index < 2;
        var avatar = player.GetAvatarDataProvider();
        leftHip = avatar?.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
        rightHip = avatar?.GetBoneTransform(HumanBodyBones.RightUpperLeg);
    }
}
