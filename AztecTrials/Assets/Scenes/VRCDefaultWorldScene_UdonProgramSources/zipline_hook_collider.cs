using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

// A single timestamped carriage trip is shared by all cables and late joiners.
[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class zipline_hook_collider : GrappleHookAttachmentScript
{
    public Vector3 m_ZiplineEndPosition, m_ZiplineStartPosition;
    public GameObject m_ParentObject, m_ZiplineEndPositionObject;
    public AudioSource m_ZiplineAudioSource;
    public bool m_IsZiplineMoving;
    public float m_ZiplineSpeed = 5f;
    public MeshRenderer driverDiamond;
    public AudioSource acquisitionTone;
    [UdonSynced] private float startDistance;
    [UdonSynced] private int tripStamp;
    [UdonSynced] private bool outbound;
    private float _span;
    private bool _ready;
    private AztecTruck _indicatedDriver;
    private float _nextCueCheck;

    private void Start()
    {
        m_ParentObject = transform.parent.gameObject;
        m_ZiplineStartPosition = m_ParentObject.transform.position;
        if (m_ZiplineEndPositionObject) m_ZiplineEndPosition = m_ZiplineEndPositionObject.transform.position;
        _span = Vector3.Distance(m_ZiplineStartPosition, m_ZiplineEndPosition);
        _ready = true; PresentTrip();
        if (Networking.IsOwner(gameObject) && m_IsGrappleAttached != outbound) ChangeDirection(m_IsGrappleAttached, false);
    }
    public override void OnAttach() { ChangeDirection(true, false); }
    public override void OnDetach() { ChangeDirection(false, false); }
    public override void TruckTimedOut(AztecTruck truck) { ChangeDirection(m_IsGrappleAttached, true); }
    public override void OnOwnershipTransferred(VRCPlayerApi player)
    {
        if (_ready && Utilities.IsValid(player) && player.isLocal && outbound != m_IsGrappleAttached)
            ChangeDirection(m_IsGrappleAttached, false);
    }
    private float DistanceNow()
    {
        float elapsed = Mathf.Max(0f, (Networking.GetServerTimeInMilliseconds() - tripStamp) * .001f);
        return Mathf.Clamp(startDistance + (outbound ? 1f : -1f) * elapsed * m_ZiplineSpeed, 0f, _span);
    }
    private void ChangeDirection(bool forward, bool reset)
    {
        if (!_ready || !Networking.IsOwner(gameObject)) return;
        startDistance = reset ? 0f : DistanceNow();
        tripStamp = Networking.GetServerTimeInMilliseconds(); outbound = forward;
        PresentTrip(); RequestSerialization();
    }
    public override void OnDeserialization() { if (_ready) PresentTrip(); }
    private void FixedUpdate()
    {
        if (m_IsZiplineMoving) PresentTrip();
        if (Time.time < _nextCueCheck) return;
        _nextCueCheck = Time.time + .12f;
        CheckDriverCue();
    }

    private void CheckDriverCue()
    {
        if (!driverDiamond) return;
        AztecTruck nearby = null;
        if (m_GrappleObjects != null)
        {
            for (int i = 0; i < m_GrappleObjects.Length; i++)
            {
                var truck = m_GrappleObjects[i];
                if (!truck || !truck.Piloting || truck.Wrecked || !truck.ropeBase) continue;
                // Re-arm beyond the catch radius so suspension travel cannot chatter the cue.
                float range = AztecTruck.HookRange + (truck == _indicatedDriver ? 3f : 0f);
                if ((driverDiamond.transform.position - truck.ropeBase.position).sqrMagnitude <= range * range)
                    nearby = truck;
                break;
            }
        }
        if (nearby == _indicatedDriver) return;
        _indicatedDriver = nearby;
        driverDiamond.enabled = nearby != null;
        if (acquisitionTone)
        {
            if (nearby) acquisitionTone.Play();
            else if (acquisitionTone.isPlaying) acquisitionTone.Stop();
        }
    }

    private void OnDisable()
    {
        _indicatedDriver = null;
        if (driverDiamond) driverDiamond.enabled = false;
        if (acquisitionTone) acquisitionTone.Stop();
    }
    private void PresentTrip()
    {
        float distance = DistanceNow();
        m_ParentObject.transform.position = Vector3.Lerp(m_ZiplineStartPosition, m_ZiplineEndPosition, distance / Mathf.Max(.001f, _span));
        m_IsZiplineMoving = outbound ? distance < _span : distance > 0f;
        if (m_ZiplineAudioSource && m_IsZiplineMoving != m_ZiplineAudioSource.isPlaying)
        { if (m_IsZiplineMoving) m_ZiplineAudioSource.Play(); else m_ZiplineAudioSource.Stop(); }
    }
}
