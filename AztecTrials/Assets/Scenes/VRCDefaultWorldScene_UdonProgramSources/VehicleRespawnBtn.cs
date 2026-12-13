
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon;

public class VehicleRespawnBtn : UdonSharpBehaviour
{
    [Header("Respawn Points")]
    [Tooltip("A random unoccupied point will be chosen per vehicle.")]
    public Transform[] m_RespawnPoints;

    [Header("Vehicles")]
    [Tooltip("Vehicles that this button respawns.")]
    public AztecTruck[] m_Vehicles;

    [Header("Occupancy Check")]
    [Tooltip("How close another AztecTruck must be to count a respawn point as occupied.")]
    public float m_OccupiedCheckRadius = 5f;

    [Tooltip("Layers to consider when checking whether a respawn point is occupied.")]
    public LayerMask m_OccupiedCheckLayers = ~0;

    [Header("Behavior")]
    [Tooltip("Seconds to ignore repeated presses.")]
    public float m_ButtonCooldownSeconds = 0.5f;

    private float _lastPressTime;
    private VRCPlayerApi _localPlayer;

    private void Start()
    {
        _localPlayer = Networking.LocalPlayer;
    }

    public override void Interact()
    {
        if (_localPlayer == null) { _localPlayer = Networking.LocalPlayer; }
        if (_localPlayer == null) { return; }

        if (Time.time - _lastPressTime < m_ButtonCooldownSeconds) { return; }
        _lastPressTime = Time.time;

        if (m_RespawnPoints == null || m_RespawnPoints.Length == 0) { return; }
        if (m_Vehicles == null || m_Vehicles.Length == 0) { return; }

        for (int v = 0; v < m_Vehicles.Length; v++)
        {
            AztecTruck entity = m_Vehicles[v];
            if (entity == null) { continue; }

            // A staffed driver's seat reserves its truck.
            if (entity.Occupied) { continue; }

            Transform chosen = _PickRespawnPoint(entity);
            if (chosen == null) { continue; }

            entity.RequestRespawn(chosen);

            // Successfully respawned one vehicle; stop.
            return;
        }
    }

    private Transform _PickRespawnPoint(AztecTruck ignoreEntity)
    {
        int len = m_RespawnPoints != null ? m_RespawnPoints.Length : 0;
        if (len <= 0) { return null; }

        bool[] tried = new bool[len];
        int triedCount = 0;
        Transform firstNonNull = null;

        while (triedCount < len)
        {
            int i = Random.Range(0, len);
            if (tried[i]) { continue; }
            tried[i] = true;
            triedCount++;

            Transform p = m_RespawnPoints[i];
            if (p == null) { continue; }
            if (firstNonNull == null) { firstNonNull = p; }

            if (_IsRespawnPointOccupied(p, ignoreEntity)) { continue; }
            return p;
        }

        // Fallback: first non-null point even if occupied.
        return firstNonNull;
    }

    private bool _IsRespawnPointOccupied(Transform point, AztecTruck ignoreEntity)
    {
        if (point == null) { return true; }
        float r = Mathf.Max(0.01f, m_OccupiedCheckRadius);

        Collider[] hits = Physics.OverlapSphere(point.position, r, m_OccupiedCheckLayers, QueryTriggerInteraction.Ignore);
        if (hits == null || hits.Length == 0) { return false; }

        for (int i = 0; i < hits.Length; i++)
        {
            Collider c = hits[i];
            if (c == null) { continue; }

            AztecTruck e = c.GetComponentInParent<AztecTruck>();
            if (e != null && e != ignoreEntity)
            {
                return true;
            }
        }

        return false;
    }
}
