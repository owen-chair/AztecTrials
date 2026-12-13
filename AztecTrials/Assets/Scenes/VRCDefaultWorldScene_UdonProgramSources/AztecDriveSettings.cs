using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class AztecDriveSettings : UdonSharpBehaviour
{
    public timestarttrigger clock;
    [System.NonSerialized] public AztecTruck localDriver;
    public TMP_Text platformTitle, steeringHelp, automaticLabel, manualLabel;
    public TMP_Text grappleHelp, gunnerHelp;
    public TMP_Text[] automaticBindings, manualBindings;
    public UnityEngine.UI.Button automaticButton, manualButton;
    private bool manualMode;
    private bool _platformDrawn, _showingVR;

    private void Start()
    {
        RefreshPlatform();
        ShowSelection();
    }

    public override void OnPlayerJoined(VRCPlayerApi player)
    {
        if (Utilities.IsValid(player) && player.isLocal) RefreshPlatform();
    }

    private void OnEnable() { RefreshPlatform(); }

    public override void OnPlayerRespawn(VRCPlayerApi player)
    {
        if (clock && Utilities.IsValid(player) && player.isLocal) clock.RecordRespawn();
    }

    public void RefreshPreference()
    {
        VRCPlayerApi player = Networking.LocalPlayer;
        if (!Utilities.IsValid(player)) return;
        manualMode = player.GetPlayerTag(AztecTruck.CabinModePreference) == "manual";
        ShowSelection();
    }

    private void RefreshPlatform()
    {
        VRCPlayerApi player = Networking.LocalPlayer;
        if (!Utilities.IsValid(player)) return;
        RefreshPreference();
        bool vr = player.IsUserInVR();
        if (_platformDrawn && _showingVR == vr) return;
        _platformDrawn = true;
        _showingVR = vr;
        platformTitle.text = vr ? "VR controls" : "Desktop controls";
        steeringHelp.text = vr ? "Grip the wheel to steer. Hold the silver console button for 2 s to switch mode."
                               : "Steer with A / D or arrows. Hold M for 2 s to switch mode.";
        grappleHelp.text = vr ? "Driver: point with your right hand and slide GRAPPLE with your left."
                              : "Driver: look to aim. Press G to launch or release the grapple.";
        gunnerHelp.text = vr ? "Gunner: look to aim. Grip the stick and trigger to fire. Hold CROSSHAIR for 2 s."
                             : "Gunner: look to aim. Space fires. Hold CROSSHAIR for 2 s.";
        string accelerate = vr ? "Right trigger" : "W / Up arrow";
        string brake = vr ? "Left trigger" : "S / Down arrow";
        string handbrake = vr ? "Left grip on lever" : "Space";
        string reset = vr ? "Hold RESET (2 s)" : "Hold T (2 s)";
        automaticBindings[0].text = accelerate;
        automaticBindings[1].text = brake;
        automaticBindings[2].text = "Keep brake held";
        automaticBindings[3].text = handbrake;
        automaticBindings[4].text = reset;
        manualBindings[0].text = accelerate;
        manualBindings[1].text = brake;
        manualBindings[2].text = vr ? "Right stick up/down" : "E / Q";
        manualBindings[3].text = handbrake;
        manualBindings[4].text = reset;
    }

    public void SelectAutomatic() { SetManualMode(false); }
    public void SelectManual() { SetManualMode(true); }

    public void SetManualMode(bool manual)
    {
        VRCPlayerApi player = Networking.LocalPlayer;
        if (!Utilities.IsValid(player)) return;
        player.SetPlayerTag(AztecTruck.CabinModePreference, manual ? "manual" : "auto");
        manualMode = manual;
        if (localDriver) localDriver.ApplyDrivingPreference();
        ShowSelection();
    }

    private void ShowSelection()
    {
        PaintChoice(automaticButton, automaticLabel, !manualMode, "Auto selected", "Select auto");
        PaintChoice(manualButton, manualLabel, manualMode, "Manual selected", "Select manual");
    }

    private void PaintChoice(UnityEngine.UI.Button button, TMP_Text label, bool selected, string current, string action)
    {
        button.interactable = !selected;
        button.image.color = selected ? new Color32(230, 186, 112, 255) : new Color32(51, 70, 72, 255);
        label.color = selected ? new Color32(18, 31, 34, 255) : new Color32(251, 245, 226, 255);
        label.text = selected ? current : action;
    }
}
