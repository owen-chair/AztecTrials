using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon;

public class FailureTrigger : UdonSharpBehaviour
{
    [Header("Respawn Points")]
    [Tooltip("4 respawn points (or more). A random one will be chosen each time.")]
    public Transform[] m_RespawnPoints;

    [Header("Behavior")]
    [Tooltip("Seconds to ignore repeated triggers (per trigger volume).")]
    public float m_CooldownSeconds = 0.5f;

    [Tooltip("How close another AztecTruck must be to count a respawn point as occupied.")]
    public float m_OccupiedCheckRadius = 5f;

    [Tooltip("Layers to consider when checking whether a respawn point is occupied.")]
    public LayerMask m_OccupiedCheckLayers = ~0;

    private float _lastTriggerTime;

    public void OnTriggerEnter(Collider other)
    {
        if (other == null) return;
        if (m_RespawnPoints == null || m_RespawnPoints.Length == 0) return;
        if (Time.time - _lastTriggerTime < m_CooldownSeconds) return;

        AztecTruck entity = other.GetComponentInParent<AztecTruck>();
        if (!entity || !entity.IsOwner) return;

        Transform chosen = _PickRespawnPoint(entity);
        if (chosen == null) return;

        _lastTriggerTime = Time.time;

        entity.RespawnAt(chosen);
    }

    private Transform _PickRespawnPoint(AztecTruck ignoreEntity)
    {
        // Try to find a non-null, unoccupied point. If all are occupied, fall back to the first non-null.
        int len = m_RespawnPoints != null ? m_RespawnPoints.Length : 0;
        if (len <= 0) return null;

        bool[] tried = new bool[len];
        int triedCount = 0;
        Transform firstNonNull = null;

        while (triedCount < len)
        {
            int i = Random.Range(0, len);
            if (tried[i]) continue;
            tried[i] = true;
            triedCount++;

            Transform p = m_RespawnPoints[i];
            if (p == null) continue;
            if (firstNonNull == null) firstNonNull = p;

            if (!_IsRespawnPointOccupied(p, ignoreEntity))
                return p;
        }

        return firstNonNull;
    }

    private bool _IsRespawnPointOccupied(Transform point, AztecTruck ignoreEntity)
    {
        if (point == null) return true;
        float r = Mathf.Max(0.01f, m_OccupiedCheckRadius);

        Collider[] hits = Physics.OverlapSphere(point.position, r, m_OccupiedCheckLayers, QueryTriggerInteraction.Ignore);
        if (hits == null || hits.Length == 0) return false;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider c = hits[i];
            if (c == null) continue;

            AztecTruck e = c.GetComponentInParent<AztecTruck>();
            if (e != null && e != ignoreEntity)
                return true;
        }

        return false;
    }
}
