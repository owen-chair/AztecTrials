using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

// World-side attachment notifications. Only registered trucks can operate this carriage.
public class GrappleHookAttachmentScript : UdonSharpBehaviour
{
    public AztecTruck[] m_GrappleObjects;
    public float m_MaxAttachmentSeconds = 10f, m_GrappleCooldownSeconds = 5f;
    public bool m_IsGrappleAttached;
    private int _attachedMask;
    public virtual void OnAttach() { }
    public virtual void OnDetach() { }
    public virtual void TruckTimedOut(AztecTruck truck) { }
    public void TruckAttached(AztecTruck truck)
    {
        for (int i = 0; i < m_GrappleObjects.Length; i++)
        {
            if (m_GrappleObjects[i] != truck) continue;
            _attachedMask |= 1 << i;
            if (!m_IsGrappleAttached) { m_IsGrappleAttached = true; OnAttach(); }
            return;
        }
    }
    public void TruckDetached(AztecTruck truck)
    {
        for (int i = 0; i < m_GrappleObjects.Length; i++)
        {
            if (m_GrappleObjects[i] != truck) continue;
            _attachedMask &= ~(1 << i);
            if (_attachedMask == 0 && m_IsGrappleAttached) { m_IsGrappleAttached = false; OnDetach(); }
            return;
        }
    }
}
