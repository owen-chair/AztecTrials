using Miner28.UdonUtils.Network;
using UdonSharp;
using UnityEngine;
using VRC.SDK3.UdonNetworkCalling;
using VRC.SDKBase;
using VRC.Udon.Common;
using VRC.Udon.Common.Interfaces;

// Keep this trigger/spawner outside locally culled roots so its owner can receive
// requests anywhere in the world. Retain the base for existing manager references.
[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class NetworkedBoulderSpawner : NetworkInterface
{
    [Header("Trigger")]
    [Tooltip("Trigger collider that detects the locally piloted Sacc vehicle.")]
    public Collider m_TriggerCollider;

    [Header("Scheduling")]
    [Min(0f)]
    [Tooltip("Network-time delay between the pilot entering and the boulder spawning.")]
    public float m_SpawnDelay = 3f;

    [Min(0f)]
    [Tooltip("Seconds from trigger activation before another activation is allowed.")]
    public float m_Cooldown = 10f;

    [Header("Spawn")]
    [Tooltip("World-space spawn pose. Uses this component's transform when unassigned.")]
    public Transform m_SpawnPoint;

    [Tooltip("Preallocated boulder pool. Every client must have the same ordering.")]
    public NetworkedChaseBoulder[] m_BoulderPool;

    [Tooltip("Scene vehicle registry. Every client must have the same ordering.")]
    public AztecTruck[] m_TargetVehicles;

    // Retain every slot, not just the latest spawn: several chases can overlap.
    // All arrays are non-null so manual serialization also works before Start.
    [UdonSynced] private long[] _spawnIdentifiers = new long[0];
    [UdonSynced] private double[] _spawnTimes = new double[0];
    [UdonSynced] private int[] _spawnTargets = new int[0];
    [UdonSynced] private Vector3[] _spawnPositions = new Vector3[0];
    [UdonSynced] private Quaternion[] _spawnRotations = new Quaternion[0];
    [UdonSynced] private long _lastAcceptedSpawnIdentifier = -1L;
    [UdonSynced] private double _cooldownEndTime;

    private int _nextPoolSearchIndex;
    private bool _serializationFailed;
    private bool _serializationRetryScheduled;
    private bool _applyingSpawnState;
    private AztecTruck _localPilotVehicleInside;
    private int _localPilotColliderCount;
    private bool _localEntryHandled;

    private void Start()
    {
        if (m_TriggerCollider == null) { m_TriggerCollider = GetComponent<Collider>(); }
        if (m_TriggerCollider == null || !m_TriggerCollider.isTrigger)
        {
            Debug.LogWarning("[NetworkedBoulderSpawner] A trigger collider is required on " + gameObject.name + ".");
        }
        if (m_BoulderPool == null || m_BoulderPool.Length == 0)
        {
            Debug.LogWarning("[NetworkedBoulderSpawner] The boulder pool is empty on " + gameObject.name + ".");
        }
        if (m_TargetVehicles == null || m_TargetVehicles.Length == 0)
        {
            Debug.LogWarning("[NetworkedBoulderSpawner] The target vehicle registry is empty on " + gameObject.name + ".");
        }
        ApplySpawnState();
    }

    private void OnEnable()
    {
        _localPilotVehicleInside = null;
        _localPilotColliderCount = 0;
        _localEntryHandled = false;
        _serializationRetryScheduled = false;
        ApplySpawnState();
        if (Networking.IsOwner(gameObject) && _lastAcceptedSpawnIdentifier >= 0L)
        {
            RequestSerialization();
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other == null) { return; }
        if (m_TriggerCollider != null && !m_TriggerCollider.enabled) { return; }
        AztecTruck entity = other.GetComponentInParent<AztecTruck>();
        if (entity == null || !entity.Piloting) { return; }

        if (entity == _localPilotVehicleInside)
        {
            _localPilotColliderCount++;
        }
        else
        {
            _localPilotVehicleInside = entity;
            _localPilotColliderCount = 1;
            _localEntryHandled = false;
        }
        if (_localEntryHandled) { return; }

        int targetIndex = FindTargetVehicleIndex(entity);
        if (targetIndex < 0)
        {
            Debug.LogWarning("[NetworkedBoulderSpawner] The entering vehicle is not registered on " + gameObject.name + ".");
            return;
        }
        if (!Utilities.IsValid(Networking.LocalPlayer) || !Utilities.IsValid(Networking.GetOwner(gameObject))) { return; }

        _localEntryHandled = true;
        // Native owner events avoid the custom caller's per-player startup/queue.
        // Only this object's owner chooses a slot and publishes the shared state.
        SendCustomNetworkEvent(NetworkEventTarget.Owner, nameof(RequestSpawn), targetIndex);
    }

    private void OnTriggerExit(Collider other)
    {
        if (other == null) { return; }
        AztecTruck entity = other.GetComponentInParent<AztecTruck>();
        if (entity == null || entity != _localPilotVehicleInside) { return; }
        _localPilotColliderCount--;
        if (_localPilotColliderCount > 0) { return; }
        _localPilotColliderCount = 0;
        _localPilotVehicleInside = null;
        _localEntryHandled = false;
    }

    [NetworkCallable]
    public void RequestSpawn(int targetVehicleIndex)
    {
        if (!Networking.IsOwner(gameObject) || !IsTargetIndexValid(targetVehicleIndex)) { return; }
        VRCPlayerApi requester = NetworkCalling.CallingPlayer;
        if (!Utilities.IsValid(requester)) { return; }
        double serverTime = Networking.GetServerTimeInSeconds();
        if (!IsFinite(serverTime)) { return; }
        if (_lastAcceptedSpawnIdentifier >= 0L && serverTime < _cooldownEndTime) { return; }
        if (!EnsureStateStorage()) { return; }

        int slot = FindFreePoolSlot(serverTime);
        if (slot < 0)
        {
            Debug.LogWarning("[NetworkedBoulderSpawner] No free boulders in pool on " + gameObject.name + ".");
            return;
        }
        double spawnTime = serverTime + (double)GetSpawnDelay();
        if (!IsFinite(spawnTime)) { return; }
        long spawnIdentifier = CreateSpawnIdentifier(spawnTime, requester.playerId);
        if (spawnIdentifier == _lastAcceptedSpawnIdentifier) { spawnIdentifier++; }
        Transform spawnPoint = m_SpawnPoint != null ? m_SpawnPoint : transform;

        _spawnTimes[slot] = spawnTime;
        _spawnIdentifiers[slot] = spawnIdentifier;
        _spawnTargets[slot] = targetVehicleIndex;
        _spawnPositions[slot] = spawnPoint.position;
        _spawnRotations[slot] = spawnPoint.rotation;
        _lastAcceptedSpawnIdentifier = spawnIdentifier;
        _cooldownEndTime = serverTime + (double)GetCooldown();
        _nextPoolSearchIndex = (slot + 1) % m_BoulderPool.Length;

        ApplySpawnState();
        RequestSerialization();
    }

    public override void OnDeserialization()
    {
        ApplySpawnState();
    }

    public override void OnOwnershipTransferred(VRCPlayerApi player)
    {
        // Continue the replicated cooldown and reservations after an owner leaves.
        ApplySpawnState();
        if (Utilities.IsValid(player) && player.isLocal && _lastAcceptedSpawnIdentifier >= 0L)
        {
            RequestSerialization();
        }
    }

    public override void OnPostSerialization(SerializationResult result)
    {
        _serializationFailed = !result.success;
        if (_serializationFailed && !_serializationRetryScheduled && Networking.IsOwner(gameObject))
        {
            _serializationRetryScheduled = true;
            SendCustomEventDelayedSeconds(nameof(RetrySpawnSerialization), 1f);
        }
    }

    public void RetrySpawnSerialization()
    {
        _serializationRetryScheduled = false;
        if (_serializationFailed && Networking.IsOwner(gameObject)) { RequestSerialization(); }
    }

    public void FinishSpawn(int slot, long identifier)
    {
        if (!Networking.IsOwner(gameObject) || !HasValidStateStorage()) { return; }
        if (slot < 0 || slot >= _spawnIdentifiers.Length ||
            _spawnIdentifiers[slot] != identifier || _spawnTargets[slot] < 0) { return; }
        // Keep the ID as a tombstone so a late join cannot replay a chase that
        // already finished on the owner, even before its maximum lifetime.
        _spawnTargets[slot] = -1;
        RequestSerialization();
    }

    private bool HasValidStateStorage()
    {
        if (m_BoulderPool == null || m_BoulderPool.Length == 0) { return false; }
        int count = m_BoulderPool.Length;
        return _spawnIdentifiers != null && _spawnIdentifiers.Length == count &&
            _spawnTimes != null && _spawnTimes.Length == count &&
            _spawnTargets != null && _spawnTargets.Length == count &&
            _spawnPositions != null && _spawnPositions.Length == count &&
            _spawnRotations != null && _spawnRotations.Length == count;
    }

    private bool EnsureStateStorage()
    {
        if (HasValidStateStorage()) { return true; }
        if (m_BoulderPool == null || m_BoulderPool.Length == 0) { return false; }
        int count = m_BoulderPool.Length;
        _spawnIdentifiers = new long[count];
        _spawnTimes = new double[count];
        _spawnTargets = new int[count];
        _spawnPositions = new Vector3[count];
        _spawnRotations = new Quaternion[count];
        for (int i = 0; i < count; i++) { _spawnIdentifiers[i] = -1L; }
        return true;
    }

    private void ApplySpawnState()
    {
        if (_applyingSpawnState) { return; }
        // Assign fields directly even on inactive pooled UdonBehaviours. They can
        // pull the retained state when their room enables, without a network request.
        if (m_BoulderPool != null)
        {
            for (int i = 0; i < m_BoulderPool.Length; i++)
            {
                if (m_BoulderPool[i] == null) { continue; }
                m_BoulderPool[i].SpawnStateSource = this;
                m_BoulderPool[i].SpawnStateSlot = i;
            }
        }
        if (!HasValidStateStorage()) { return; }
        double now = Networking.GetServerTimeInSeconds();
        if (!IsFinite(now)) { return; }
        _applyingSpawnState = true;
        for (int i = 0; i < m_BoulderPool.Length; i++)
        {
            NetworkedChaseBoulder boulder = m_BoulderPool[i];
            long identifier = _spawnIdentifiers[i];
            if (boulder == null || identifier < 0L) { continue; }
            if (_spawnTargets[i] < 0)
            {
                boulder.CancelScheduledChase(identifier);
                continue;
            }
            if (!IsTargetIndexValid(_spawnTargets[i])) { continue; }
            if (!IsFinite(_spawnTimes[i]) || now >= _spawnTimes[i] + GetSlotLifetime(i)) { continue; }
            // Completed chases keep their IDs. Repeated snapshots must not restart them.
            if (boulder.GetSpawnIdentifier() == identifier)
            {
                if (!boulder.IsBusy()) { FinishSpawn(i, identifier); }
                continue;
            }
            if (!boulder.gameObject.activeSelf) { boulder.gameObject.SetActive(true); }
            boulder.ScheduleChase(_spawnTimes[i], identifier, m_TargetVehicles[_spawnTargets[i]],
                _spawnPositions[i], _spawnRotations[i]);
        }
        _applyingSpawnState = false;
    }

    public void RestoreSpawnState()
    {
        ApplySpawnState();
    }

    private int FindFreePoolSlot(double now)
    {
        for (int offset = 0; offset < m_BoulderPool.Length; offset++)
        {
            int i = (_nextPoolSearchIndex + offset) % m_BoulderPool.Length;
            NetworkedChaseBoulder boulder = m_BoulderPool[i];
            if (boulder == null) { continue; }
            if (_spawnIdentifiers[i] < 0L || _spawnTargets[i] < 0 ||
                now >= _spawnTimes[i] + GetSlotLifetime(i)) { return i; }
            if (boulder.GetSpawnIdentifier() == _spawnIdentifiers[i] && !boulder.IsBusy()) { return i; }
        }
        return -1;
    }

    private double GetSlotLifetime(int slot)
    {
        float lifetime = m_BoulderPool[slot].m_MaximumLifetime;
        return IsFinite(lifetime) && lifetime > 0f ? (double)lifetime : 0.01d;
    }

    private int FindTargetVehicleIndex(AztecTruck targetEntity)
    {
        if (targetEntity == null || m_TargetVehicles == null) { return -1; }
        for (int i = 0; i < m_TargetVehicles.Length; i++)
        {
            if (m_TargetVehicles[i] == targetEntity) { return i; }
        }
        return -1;
    }

    private bool IsTargetIndexValid(int targetIndex)
    {
        return m_TargetVehicles != null && targetIndex >= 0 &&
            targetIndex < m_TargetVehicles.Length && m_TargetVehicles[targetIndex] != null;
    }

    private static long CreateSpawnIdentifier(double spawnTime, int playerId)
    {
        double value = spawnTime * 1000d;
        long milliseconds = (long)value;
        if (value < 0d && (double)milliseconds != value) { milliseconds--; }
        return ((milliseconds & 0x007FFFFFFFFFFFFFL) << 8) | (long)(playerId & 0xFF);
    }

    private float GetSpawnDelay()
    {
        return IsFinite(m_SpawnDelay) ? Mathf.Max(0f, m_SpawnDelay) : 0f;
    }

    private float GetCooldown()
    {
        return IsFinite(m_Cooldown) ? Mathf.Max(0f, m_Cooldown) : 0f;
    }

    private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
    private static bool IsFinite(double value) { return !double.IsNaN(value) && !double.IsInfinity(value); }
}
