using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UdonSharpEditor;
using UdonSharp;
using VRC.Udon;
using VRC.SDK3.Components;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using StationTracking = VRC.SDKBase.VRC_AnimatorTrackingControl;

public static class AztecTruckSetup
{
    public const string Prefab = "Assets/prefabs/Aztec Truck.prefab";
    public static T[] InScene<T>() where T : Component =>
        SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();

    // Sibling indices disambiguate identically named colliders, including the three Thunder hull boxes.
    static string SortKey(Component c)
    {
        string key = "";
        for (var t = c.transform; t; t = t.parent) key = t.GetSiblingIndex().ToString("D5") + "/" + key;
        return key + Array.IndexOf(c.GetComponents<Component>(), c).ToString("D3");
    }
    static bool IsMoving(Collider c) =>
        c.attachedRigidbody || c.GetComponentInParent<GrappleHookAttachmentScript>(true) ||
        c.GetComponentInParent<BreakableEntity>(true) || c.GetComponentInParent<BreakableEntity_Lite>(true) ||
        c.GetComponentInParent<TimeSyncdMovingPlatform>(true) || c.GetComponentInParent<TimeSyncRotatingPivot>(true) ||
        c.GetComponentInParent<Animator>(true) || c.GetComponentInParent<Animation>(true) ||
        c.GetComponentInParent<Boulder>(true) || c.GetComponentInParent<LocalBoulderRunOnce>(true) || c.GetComponentInParent<NetworkedChaseBoulder>(true);

    [MenuItem("Aztec Trials/Rebind truck scene targets")]
    public static void BindScene()
    {
        var trucks = InScene<AztecTruck>().OrderBy(SortKey, StringComparer.Ordinal).ToArray();
        if (trucks.Length == 0) throw new InvalidOperationException("No scene trucks.");
        var marks = InScene<VehicleRespawnBtn>().SelectMany(x=>x.m_RespawnPoints ?? Array.Empty<Transform>())
            .Concat(InScene<FailureTrigger>().SelectMany(x=>x.m_RespawnPoints ?? Array.Empty<Transform>()))
            .Where(x=>x).Distinct().OrderBy(SortKey, StringComparer.Ordinal).ToArray();
        var anchors = InScene<Collider>().Where(c=>!c.isTrigger && ((1 << c.gameObject.layer) & trucks[0].hookLayers.value) != 0 && IsMoving(c))
            .OrderBy(SortKey, StringComparer.Ordinal).ToArray();
        if (anchors.Length > short.MaxValue) throw new InvalidOperationException("Too many moving cable targets.");
        var callbacks = anchors.Select(c=>c.GetComponentInParent<GrappleHookAttachmentScript>(true)).ToArray();
        for (int i=0; i<trucks.Length; i++)
        {
            var t=trucks[i]; t.truckIndex=i; t.trucks=trucks; t.courseMarks=marks; t.movingAnchors=anchors; t.anchorCallbacks=callbacks;
            EditorUtility.SetDirty(t); PrefabUtility.RecordPrefabInstancePropertyModifications(t);
            UdonSharpEditorUtility.CopyProxyToUdon(t);
        }
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
    }

    // Entry point for a separate Unity -batchmode -executeMethod process.
    public static void ValidateWorld()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/VRCDefaultWorldScene.unity");
        Validate();
    }

    [MenuItem("Aztec Trials/Validate truck migration")]
    public static void Validate()
    {
        var trucks=InScene<AztecTruck>();
        Require(trucks.Length == 4, "Expected four Thunder trucks.");
        foreach (var t in trucks)
        {
            Require(t.body && t.body.gameObject == t.gameObject && t.body.constraints == RigidbodyConstraints.None && t.instruments && t.gunPivot && t.muzzle && t.hookPivot && t.hookLaunch && t.hook && t.ropeBase && t.cable, t.name+" mechanical bindings");
            var root = PrefabUtility.GetOutermostPrefabInstanceRoot(t);
            Require(root && PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(root) == Prefab, "Unexpected prefab source.");
            Require(root.GetComponentsInChildren<AztecTruck>(true).Length == 1 && !root.GetComponentInChildren<VRCObjectSync>(true), "Competing vehicle controllers.");
            ValidateStations(t, root);
            Require(t.wheelHubs?.Length==4 && t.wheelHubs.All(w=>w) && t.mounts?.Length==4 && t.radii?.Length==4 && t.radii.All(r=>r>.45f) && t.skidDust?.Length==4 && t.skidDust.All(p=>p) && t.grassDust?.Length==4 && t.grassDust.All(p=>p) && t.skidGrass?.Length==4 && t.skidGrass.All(s=>s) && t.skidRoad?.Length==4 && t.skidRoad.All(s=>s), "Wheel geometry.");
            Require(t.trucks?.Length==4 && t.truckIndex>=0 && t.truckIndex<t.trucks.Length && t.trucks[t.truckIndex]==t && t.movingAnchors!=null && t.movingAnchors.All(c=>c) && t.anchorCallbacks?.Length==t.movingAnchors.Length && t.anchorCallbacks.Any(c=>c is zipline_hook_collider) && t.courseMarks?.Length>0 && t.courseMarks.All(mark=>mark),"Missing scene bindings.");
            var entries = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            foreach (var button in root.GetComponentsInChildren<Button>(true))
            {
                if (button.onClick.GetPersistentEventCount() != 1 ||
                    button.onClick.GetPersistentTarget(0) != UdonSharpEditorUtility.GetBackingUdonBehaviour(t)) continue;
                var argument = new SerializedObject(button).FindProperty("m_OnClick.m_PersistentCalls.m_Calls.Array.data[0].m_Arguments.m_StringArgument");
                Require(button.onClick.GetPersistentMethodName(0) == "SendCustomEvent" && argument != null &&
                    typeof(AztecTruck).GetMethod(argument.stringValue) != null && entries.Add(argument.stringValue),
                    "Invalid truck button on " + button.name);
            }
            Require(entries.SetEquals(new[] { "_ResetEmpty" }), "Missing empty-truck reset or obsolete boarding button.");
            ValidateBoarding(t);
        }
        ValidateDrivingGround(trucks);
        ValidateCabPose(trucks[0]);
        foreach (var b in InScene<VehicleRespawnBtn>()) Require(b.m_Vehicles?.Length>0 && b.m_Vehicles.All(t=>t),"Reset button truck list.");
        foreach (var p in InScene<CheckpointUnlockTrigger>()) Require(p.m_Vehicles!=null && p.m_Vehicles.All(t=>t),"Checkpoint truck list.");
        foreach (var z in InScene<zipline_hook_collider>()) Require(z.m_GrappleObjects?.Length==4 && z.m_GrappleObjects.All(t=>t),"Zipline truck list.");
        foreach (var s in InScene<NetworkedBoulderSpawner>()) Require(s.m_TargetVehicles!=null && s.m_TargetVehicles.All(t=>t),"Chase boulder truck list.");
        Debug.Log("Aztec truck validation passed: four chassis, 28 stations, "+trucks[0].movingAnchors.Length+" moving collider slots, "+trucks[0].courseMarks.Length+" spawn marks.");
    }
    private static void ValidateDrivingGround(AztecTruck[] trucks)
    {
        var roads = AztecDrivingGround.FindRoads(SceneManager.GetActiveScene());
        Physics.SyncTransforms();
        foreach (var truck in trucks)
        {
            var hits = Physics.RaycastAll(truck.body.position + Vector3.up, Vector3.down, 5f, truck.roadLayers, QueryTriggerInteraction.Ignore);
            Require(hits.Any(hit => roads.Any(road => road == hit.collider)),
                "Truck spawn has no permanent ground below " + truck.transform.parent.name);
        }
    }

    private static void ValidateStations(AztecTruck truck, GameObject root)
    {
        var seats = truck.seats;
        Require(seats?.Length == 7 && seats.Distinct().Count() == seats.Length &&
            seats.All(s => s && s.stationEnterPlayerLocation && s.stationEnterPlayerLocation.parent && s.stationExitPlayerLocation) &&
            seats[1].gameObject == truck.gameObject, "Invalid station anchors on " + root.name);

        Require(root.GetComponentsInChildren<UdonBehaviour>(true).Length == seats.Length &&
            root.GetComponentsInChildren<UdonSharpBehaviour>(true).Length == seats.Length, "Unexpected behaviours on " + root.name);
        for (int i = 0; i < seats.Length; i++)
        {
            UdonSharpBehaviour listener = truck;
            if (i != 1)
            {
                var relay = seats[i].GetComponent<AztecTruckStation>();
                Require(relay && relay.truck == truck && relay.seatIndex == i, "Invalid station relay on " + seats[i].name);
                listener = relay;
            }
            var udon = UdonSharpEditorUtility.GetBackingUdonBehaviour(listener);
            var program = udon ? udon.programSource as UdonSharpProgramAsset : null;
            Require(udon && udon.gameObject == seats[i].gameObject && program && program.SerializedProgramAsset &&
                udon.ProgramId == program.SerializedProgramAsset.GetInstanceID() && program.SerializedProgramAsset.RetrieveProgram() != null, "Missing compiled station program on " + seats[i].name);
        }
    }

    private static void ValidateCabPose(AztecTruck truck)
    {
        var control = truck.seats[0].animatorController as UnityEditor.Animations.AnimatorController;
        Require(control && truck.seats[0].seated && truck.seats[1].seated &&
            truck.seats[1].animatorController == control, "The cab seats need a shared seated controller.");
        var states = control.layers[0].stateMachine.states.Select(s => s.state).ToArray();
        var behaviours = states.SelectMany(state => state.behaviours).ToArray();
        Require(behaviours.All(b => b), "Missing VRChat station animator behaviour.");
        var poseSpaces = behaviours.OfType<VRC.SDKBase.VRC_AnimatorTemporaryPoseSpace>().ToArray();
        Require(poseSpaces.Any(p => p.enterPoseSpace) && poseSpaces.Any(p => !p.enterPoseSpace),
            "Cab seats must capture the native viewpoint on entry and release it on exit.");
        const StationTracking.TrackingType animated = StationTracking.TrackingType.Animation;
        const StationTracking.TrackingType tracked = StationTracking.TrackingType.Tracking;
        Require(control.parameters.Any(p => p.name == "VRMode" && p.type == AnimatorControllerParameterType.Int),
            "The seated controller must distinguish desktop and headset tracking.");
        var capture = states.SingleOrDefault(state => state.behaviours
            .OfType<VRC.SDKBase.VRC_AnimatorTemporaryPoseSpace>().Any(p => p.enterPoseSpace));
        Require(capture, "Missing cab viewpoint capture state.");
        AnimationClip desktopPose = null;
        for (int mode = 0; mode <= 1; mode++)
        {
            var branch = capture.transitions.SingleOrDefault(t => t.conditions.Any(c => c.parameter == "VRMode" &&
                c.mode == UnityEditor.Animations.AnimatorConditionMode.Equals && c.threshold == mode));
            var state = branch ? branch.destinationState : null;
            var clip = state ? state.motion as AnimationClip : null;
            Require(clip && clip.isHumanMotion && clip != desktopPose && state.behaviours.OfType<StationTracking>().Any(b =>
                b.trackingHead == tracked && b.trackingLeftHand == tracked && b.trackingRightHand == tracked &&
                b.trackingHip == animated && b.trackingLeftFoot == animated && b.trackingRightFoot == animated),
                "Each tracking mode needs its own pedal pose with tracked head and hands and animated hips and feet.");
            if (mode == 0) desktopPose = clip;
        }
        Require(states.Any(state => state.behaviours.OfType<VRC.SDKBase.VRC_AnimatorTemporaryPoseSpace>().Any(p => !p.enterPoseSpace) &&
            state.behaviours.OfType<StationTracking>().Any(b => b.trackingHead == tracked && b.trackingHip == tracked &&
                b.trackingLeftFoot == tracked && b.trackingRightFoot == tracked)),
            "Exiting the cab must restore headset and lower-body tracking.");
    }

    private static void ValidateBoarding(AztecTruck truck)
    {
        Require(truck.boardingControls, "Missing boarding controls on " + truck.name);
        var boarding = truck.boardingControls.transform;
        var udon = UdonSharpEditorUtility.GetBackingUdonBehaviour(truck);
        string[] areas = { "Driver door", "Passenger door", "Pickup bed" };
        string[] hover = { "DriverDoor", "PassengerDoor", "Bed" };
        string[] board = { "_BoardDriver", "_BoardGunner", "_BoardBed" };
        var types = new[] { EventTriggerType.PointerEnter, EventTriggerType.PointerExit, EventTriggerType.PointerClick };
        Require(boarding.childCount == areas.Length && !boarding.GetComponentInChildren<Button>(true), "Unexpected boarding UI.");
        for (int i = 0; i < areas.Length; i++)
        {
            var area = boarding.Find(areas[i]);
            var glow = area ? area.Find("Highlight") : null;
            Require(glow && !glow.gameObject.activeSelf && glow.GetComponent<MeshFilter>() && glow.GetComponent<MeshFilter>().sharedMesh &&
                glow.GetComponent<MeshRenderer>() && glow.GetComponent<MeshRenderer>().sharedMaterial, "Missing local highlight for " + areas[i]);
            var surfaces = area.GetComponentsInChildren<VRCUiShape>(true);
            Require(surfaces.Length == (i == 2 ? 4 : 1), "Invalid entry surfaces for " + areas[i]);
            string[] events = { "_Hover" + hover[i], "_Leave" + hover[i], board[i] };
            foreach (var face in surfaces)
            {
                var colliders = face.GetComponents<Collider>();
                var trigger = face.GetComponentInChildren<EventTrigger>(true);
                // On a RectTransform, the SDK adds or resizes a box to the canvas rectangle at runtime.
                Require(!(face.transform is RectTransform) && colliders.Length == 1 && colliders[0].isTrigger &&
                    (i == 2 ? colliders[0] is BoxCollider : colliders[0] is MeshCollider door && door.convex && door.sharedMesh) &&
                    face.GetComponentInParent<GraphicRaycaster>(true) &&
                    trigger && trigger.GetComponent<Graphic>() && trigger.GetComponent<Graphic>().raycastTarget && trigger.triggers.Count == types.Length,
                    "Invalid boarding pointer target on " + face.name);
                var entries = new SerializedObject(trigger).FindProperty("m_Delegates");
                for (int j = 0; j < types.Length; j++)
                {
                    var action = trigger.triggers[j];
                    var arg = entries.GetArrayElementAtIndex(j).FindPropertyRelative("callback.m_PersistentCalls.m_Calls.Array.data[0].m_Arguments.m_StringArgument");
                    Require(action.eventID == types[j] && action.callback.GetPersistentEventCount() == 1 &&
                        action.callback.GetPersistentTarget(0) == udon && action.callback.GetPersistentMethodName(0) == "SendCustomEvent" &&
                        arg != null && arg.stringValue == events[j] && typeof(AztecTruck).GetMethod(events[j]) != null,
                        "Broken boarding event on " + face.name);
                }
            }
        }
    }
    private static void Require(bool value,string message) { if (!value) throw new InvalidOperationException(message); }
}
