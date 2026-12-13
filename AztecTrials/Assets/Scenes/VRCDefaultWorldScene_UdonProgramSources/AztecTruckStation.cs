using UdonSharp;
using VRC.SDKBase;

// VRChat delivers occupancy events on the station's own GameObject.
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class AztecTruckStation : UdonSharpBehaviour
{
    public AztecTruck truck;
    public int seatIndex;

    public override void OnStationEntered(VRCPlayerApi player)
    {
        if (truck) truck.StationEntered(seatIndex, player);
    }

    public override void OnStationExited(VRCPlayerApi player)
    {
        if (truck) truck.StationExited(seatIndex, player);
    }
}
