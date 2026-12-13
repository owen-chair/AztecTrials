using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.SDK3.Rendering;
using UnityEngine.UI;
using VRC.SDK3.UdonNetworkCalling;
using VRC.Udon.Common;
using VRC.Udon.Common.Interfaces;
using Station = VRC.SDK3.Components.VRCStation;

// One chassis, four wheel queries and one owner. All distances are metres and all forces are newtons.
[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class AztecTruck : UdonSharpBehaviour
{
    [Header("Handling")]
    [Tooltip("Centre of mass in local metres from the chassis pivot. Positive Z is towards the nose.")]
    public Vector3 massCentre = new Vector3(0f, .62f, -.07f);
    [Tooltip("Ride spring frequency in Hz. The progressive bump stop supports deep compression.")]
    [Range(1f, 4f)] public float suspensionHz = 1.28f;
    [Tooltip("Compression damping ratio at the ride spring rate.")]
    [Range(.2f, 1.3f)] public float dampingRatio = .57f;
    [Tooltip("Extension damping ratio at the current spring rate, including the bump stop.")]
    [Range(.3f, 1.5f)] public float reboundDampingRatio = .88f;
    [Tooltip("Fully extended mount-to-hub distance in metres.")]
    [Range(.12f, .6f)] public float extension = .41f;
    [Range(.5f, 2.5f)] public float tyreGrip = 1.64f;
    [Range(5f, 70f)] public float steeringDegrees = 44f;
    [Tooltip("Seconds from centre to full lock on a keyboard. Analogue controls follow the player's input directly.")]
    [Range(.06f, .5f)] public float keyboardLockTime = .20f;
    [Tooltip("Maximum sustained torque across both axles in N m. Limits the low gears.")]
    [Range(1200f, 9000f)] public float firstGearTorque = 8230f;
    [Range(35f, 350f)] public float enginePowerKW = 198f;
    [Tooltip("Effective engine and flywheel inertia in kg m^2 during a revved clutch engagement.")]
    [Range(0f, .3f)] public float flywheelInertia = .26f;
    [Tooltip("Requested full service-brake deceleration in g before tyre grip limits.")]
    [Range(.3f, 2f)] public float brakeDecelerationG = 1.08f;
    [Tooltip("Front axle share of the hydraulic service brake force. The handbrake operates the rear axle.")]
    [Range(.5f, .85f)] public float frontBrakeBias = .66f;
    [Tooltip("Viscous differential capacity as a fraction of peak torque per rear wheel. Zero gives an open differential.")]
    [Range(0f, .75f)] public float differentialBias = .32f;
    [Tooltip("Maximum caliper torque at each rear wheel, in N m.")]
    [Min(0f)] public float handbrakeTorque = 3160f;
    [Tooltip("Optional rear lateral grip reduction while the handbrake actually locks a moving wheel. Zero gives unassisted sliding.")]
    [Range(0f, 1f)] public float handbrakeSlide = 0f;
    [Tooltip("World-space air velocity in m/s.")] public Vector3 windVelocity;
    [Min(0f), Tooltip("Air density in kg/m^3.")] public float airDensity = 1.225f;
    [Min(0f), Tooltip("Drag coefficient times reference area in m^2.")] public float dragArea = 2.7f;
    [Min(0f), Tooltip("Downforce coefficient times reference area in m^2.")] public float downforceArea = .12f;
    [Header("Chassis and tyres (FL, FR, RL, RR)")]
    public Rigidbody body;
    public Transform[] wheelHubs;
    [Header("Truck visual rig")]
    public Transform[] travelPivots, steeringPivots;
    public Transform[] suspensionLinks;
    public Vector3[] suspensionFixedPins, suspensionHubPins;
    public float[] suspensionBindLengths;
    public Transform turretRing, turretPedestal;
    private Vector3 _turretMount;
    public GameObject stowedHook;
    private float[] _drawnTravel = { -1f, -1f, -1f, -1f };
    public float[] radii = { .625f, .625f, .625f, .625f };
    public Vector3[] mounts;
    public Collider[] EntityColliders;
    public LayerMask roadLayers = 133121;
    [Header("Stations and driving controls")]
    public Station[] seats;
    public GameObject cockpit, pilotDisplay, gunnerDisplay, boardingControls;
    public Transform controlsRoot;
    public float handWheelDegrees = 450f, gripThreshold = .75f;
    public bool stickSteering;
    public Animator instruments;
    public Text speedText, gearText, lateralGText, forwardGText;
    public Transform gMarker, ammoBar;
    [Header("Chassis instrument cluster")]
    public AudioSource switchSound;
    public MeshRenderer instrumentFace, distantInstrumentFace;
    public MeshRenderer[] instrumentGlyphs;
    public Transform speedDigits, accelerationDot, cabinWheel;
    public Transform handbrakeLever, resetMount, resetCap, modeMount, modeCap;
    public timestarttrigger courseClockStart;
    public FINISHED courseClockFinish;

    public AudioSource engine, horn, resupplySound, explosion, smallCrash, mediumCrash, bigCrash, waterSound, waterOutside, underwater;
    public ParticleSystem waterSpray;
    public AudioSource[] skidRoad, skidGrass;
    public ParticleSystem[] skidDust, grassDust;
    [Header("Thunder equipment")]
    public Transform gunPivot, muzzle, hookPivot, hookLaunch, hook, hookTip, ropeBase;
    public LineRenderer cable;
    public AudioSource spoolUp, spoolDown, launchSound, attachSound, reelSound;
    public LayerMask hookLayers, shotLayers;
    public GameObject grappleIndicator, grappleSight;
    [Header("Aztec course bindings (same indices on every client)")]
    public Transform RespawnPoint;
    public Transform[] courseMarks;
    public AztecTruck[] trucks;
    public Collider[] movingAnchors;
    public GrappleHookAttachmentScript[] anchorCallbacks;
    public int truckIndex;
    [Header("Replication")]
    [Range(.065f, .18f)] public float snapshotInterval = .08f;
    [Range(.07f, .25f)] public float interpolationDelay = .114f;
    public bool collectNetworkCounters;
    [System.NonSerialized] public int serializationsRequested, serializationsSent, serializedBytes, lastSerializedBytes, contactCount;
    [System.NonSerialized] public bool Piloting, Passenger, Occupied, IsOwner;
    public bool InVehicle { get { return Piloting || Passenger; } }
    public int MySeat { get { return _seat; } }
    public bool Unavailable { get { return _wreck || Time.time < _protectedUntil; } }

    // Snapshots are captured at actual serialization, not at the request. Positions retain full precision across the Aztec course.
    [UdonSynced] private Vector3 netPosition, netVelocity, netSpin;
    [UdonSynced] private Quaternion netRotation = Quaternion.identity;
    [UdonSynced] private int[] netState = new int[19];
    private int netTime, netWriter, netEpoch, netDriver = -1, netWreckTime;
    private byte netGear = 1, netFlags, netPower;
    private ushort netFuel = 18000, netHealth = 10000;
    private short netMark = -1;
    private int netWheelTravel, netTread;
    private ushort netSteer, netTyreSlip;
    private int _stationGunner = -1, _stationChangeTime;
    private bool _sawStationChange, _acceptedPacket;
    private int _lastPacketWriter, _lastPacketEpoch, _lastPacketTime;
    private short _mark = -1;
    private Vector3[] _positions = new Vector3[4], _velocities = new Vector3[4], _spins = new Vector3[4];
    private Quaternion[] _rotations = new Quaternion[4];
    private Vector4[] _wheelFrames = new Vector4[4];
    private Vector4 _remoteWheelTravel, _remoteTread;
    private Vector4[] _treadFrames = new Vector4[4], _skidFrames = new Vector4[4];
    private int[] _contactMasks = new int[4];
    private float[] _rackFrames = new float[4];
    private Vector4 _remoteSkid;
    private int _remoteContactMask;
    private int[] _stamps = new int[4];
    private int _history, _head, _epoch, _driver = -1, _writer = -1, _wreckAt;
    private bool _sentPending, _parked, _wreck, _ready, _snapDirty, _hasTravelRig, _hasSuspensionRig;
    private float _nextSend, _nextCosmetic, _nextHUD, _settle, _nextSupport, _protectedUntil, _lastImpact;
    private Vector3 _home, _handedVelocity, _handedSpin, _parkPosition, _lastVelocity, _accel;
    private Quaternion _homeRotation;
    private VRCPlayerApi _me;
    private int _seat = -1, _pendingSeat = -1, _gear = 1, _respawnRevision;
    private float _confirmUntil, _throttle, _brake, _handbrake, _steer, _rpm, _fuel = 1800f, _health = 1000f;
    private bool _stickUp, _stickDown, _vr;
    private readonly float[] _gearSpeeds = { 9f, 0f, 13f, 22f, 32f, 43f, 55f, 66f };
    private float[] _loadShare = new float[4], _load = new float[4], _hubTravel = new float[4], _roll = new float[4], _rollingSpeed = new float[4], _skid = new float[4];
    // Tread speed is radius * angular speed in m/s. I/rÂ² is the equivalent rotating mass.
    // All four Thunder tyres have the same rolling radius and effective inertia.
    private const float FrontRotatingMass = 18f, RearRotatingMass = 18f;
    private float[] _treadSpeed = new float[4];
    private float[] _lateralSlip = new float[4];
    private float[] _sliding = new float[4], _driveAtTread = new float[4];
    private bool[] _spinReady = new bool[4];
    private Vector3[] _lastContactNormal = new Vector3[4];
    private float[] _lastContactLength = new float[4];
    private float _rearInverseInertia, _wheelbase, _trackRatio, _centreLock;
    private const float AckermannShare = .78f;
    private float[] _roadAngle = new float[2];
    private Vector3[] _steeredWheel = new Vector3[2];
    private Transform[] _supports = new Transform[4];
    private Collider[] _surfaces = new Collider[4];
    private Vector3[] _previousSurfacePoint = new Vector3[4], _previousSurfaceLocal = new Vector3[4];
    private RaycastHit[] _hits = new RaycastHit[8];
    private float _freeCrankSpeed;
    private int _supplyZones, _waterZones;
    private float _nextSupply, _nextBoarding;
    private bool _inWater;
    // Initialization and authority
    private void Start()
    {
        if (!HasRequiredBindings())
        {
            Debug.LogError("[AztecTruck] Invalid chassis, wheel, equipment or station binding on " + gameObject.name + ". Run Validate truck migration.");
            if (body) body.isKinematic = true;
            enabled = false;
            return;
        }
        for (int i = 0; i < seats.Length; i++)
            _seatRest[i] = seats[i].stationEnterPlayerLocation.localPosition;
        _me = Networking.LocalPlayer;
        _entryHighlights[0] = FindEntryHighlight("Driver door/Highlight");
        _entryHighlights[1] = FindEntryHighlight("Passenger door/Highlight");
        _entryHighlights[2] = FindEntryHighlight("Pickup bed/Highlight");
        _hasPeers = VRCPlayerApi.GetPlayerCount() > 1;
        _home = body.position;
        _homeRotation = body.rotation;
        extension = Mathf.Max(.01f, extension);
        body.centerOfMass = massCentre;
        // Principal moments (kg m^2) for the wide axles and short, sprung chassis. The collider
        // hull omits the wheels and supplies a poor approximation to their roll inertia.
        body.inertiaTensorRotation = Quaternion.identity;
        body.inertiaTensor = body.mass * new Vector3(1.95f, 2.31f, .79f);
        float rear = .5f * (mounts[2].z + mounts[3].z), front = .5f * (mounts[0].z + mounts[1].z);
        _wheelbase = Mathf.Max(.1f, front - rear);
        _trackRatio = .5f * Mathf.Abs(mounts[1].x - mounts[0].x) / _wheelbase;
        float fullLock = Mathf.Tan(steeringDegrees * Mathf.Deg2Rad);
        _centreLock = Mathf.Atan2(fullLock, 1f + AckermannShare * _trackRatio * fullLock) * Mathf.Rad2Deg;
        float frontShare = Mathf.Clamp((massCentre.z - rear) / Mathf.Max(.1f, front - rear), .18f, .82f);
        for (int i = 0; i < 4; i++)
        {
            radii[i] = Mathf.Max(.025f, radii[i]);
            _loadShare[i] = .5f * (i < 2 ? frontShare : 1f - frontShare);
            _hubTravel[i] = extension;
        }
        _rearInverseInertia = (1f / (radii[2] * radii[2]) + 1f / (radii[3] * radii[3])) / RearRotatingMass;
        if (trucks == null) trucks = new AztecTruck[0];
        if (movingAnchors == null) movingAnchors = new Collider[0];
        _hasTravelRig = HasTransforms(travelPivots, 4) && HasTransforms(steeringPivots, 2);
        _hasSuspensionRig = _hasTravelRig && HasTransforms(suspensionLinks, 20) &&
            suspensionFixedPins != null && suspensionFixedPins.Length >= 12 &&
            suspensionHubPins != null && suspensionHubPins.Length >= 12 &&
            suspensionBindLengths != null && suspensionBindLengths.Length >= 12;
        if (_hasSuspensionRig)
            for (int i = 0; i < 12; i++) if (!(suspensionBindLengths[i] > .0001f)) _hasSuspensionRig = false;
        BindEngineAudio();
        _turretMount = transform.InverseTransformPoint(gunPivot.position);
        _gunBind = Quaternion.Inverse(muzzle.rotation) * gunPivot.rotation;
        FindCannon();
        if (_towSources.Length != trucks.Length) _towSources = new AztecTruck[trucks.Length];
        _hookBind = Quaternion.Inverse(hookLaunch.rotation) * hookPivot.rotation;
        if (grappleSight)
        {
            float authoredDistance = Vector3.Distance(grappleSight.transform.position, hookLaunch.position);
            _driverSightScalePerMetre = grappleSight.transform.localScale / Mathf.Max(1f, authoredDistance);
        }
        for (int i = 0; i < 4; i++) _wheelBind[i] = Quaternion.Inverse(transform.rotation) * wheelHubs[i].rotation;
        InitialiseCluster();
        if (cabinWheel)
        {
            _cabinWheelBind = cabinWheel.localRotation;
            // ThunderCabinSetup mounts every seat-only renderer under the steering wheel's parent.
            if (cabinWheel.parent) _cabinVisuals = cabinWheel.parent.gameObject;
        }
        BindCabinExterior();
        FindGrappleSlide();
        FindGunnerControls();
        if (handbrakeLever) _leverBind = handbrakeLever.localRotation;
        if (resetCap) _resetRest = resetCap.localPosition;
        if (modeCap) { _modeRest = modeCap.localPosition; _modeBind = modeCap.localRotation; }
        _ready = true;
        if (hook) { _hookHome = hook.localPosition; _hookHomeRot = hook.localRotation; }
        ShowHook(0);
        ClearInputs();
        RestoreAuthority();
        PresentHullDamage(_wreck ? 1000f : _health);
        SetCabin();
        if (_seatRiders[1] != 0) RecordGunner(_seatRiders[1] - 1);
        if (Utilities.IsValid(_me))
            for (int i = 0; i < _seatRiders.Length; i++)
                if (_seatRiders[i] == _me.playerId + 1) { EnterLocal(i); break; }
    }

    private bool HasTransforms(Transform[] parts, int count)
    {
        if (parts == null || parts.Length < count) return false;
        for (int i = 0; i < count; i++) if (!parts[i]) return false;
        return true;
    }

    private bool HasRequiredBindings()
    {
        if (!body || !instruments || !gunPivot || !muzzle || !hookLaunch || !hookPivot || !ropeBase || !hook || !hookTip || !cable ||
            mounts == null || mounts.Length != 4 || radii == null || radii.Length != 4 ||
            wheelHubs == null || wheelHubs.Length != 4 || seats == null || seats.Length != 7) return false;
        for (int i = 0; i < wheelHubs.Length; i++) if (!wheelHubs[i]) return false;
        for (int i = 0; i < seats.Length; i++)
            if (!seats[i] || !seats[i].stationEnterPlayerLocation || !seats[i].stationEnterPlayerLocation.parent ||
                !seats[i].stationExitPlayerLocation) return false;
        return true;
    }

    private GameObject FindEntryHighlight(string path)
    {
        if (!boardingControls) return null;
        Transform highlight = boardingControls.transform.Find(path);
        return highlight ? highlight.gameObject : null;
    }

    private void RestoreAuthority()
    {
        ConfigureAuthority(Networking.IsOwner(gameObject));
        // Initial manual sync can arrive before Start, or while a course gate has disabled this car.
        if (!IsOwner) OnDeserialization();
    }

    private void ConfigureAuthority(bool owner)
    {
        bool inheritWheels = owner && !_wreck && _history > 0;
        IsOwner = owner;
        CancelCabinControls();
        _lastCabinSample = -1f;
        body.isKinematic = !owner || _wreck;
        if (owner && !_wreck)
        {
            if (_history > 0) { body.velocity = _handedVelocity; body.angularVelocity = _handedSpin; }
            body.WakeUp();
        }
        _history = 0;
        _writer = -1;
        _restDrawn = _remoteSettled = false;
        StopSkids();
        _sentPending = false;
        _parked = false;
        _settle = 0f;
        InvalidateContacts();
        if (inheritWheels)
        {
            for (int i = 0; i < 4; i++) { _treadSpeed[i] = _remoteTread[i]; _spinReady[i] = true; }
        }
        _snapDirty = owner;
        instruments.SetBool("owner", owner);
    }

    // Stations and ownership. Only the gunner station lives on the controller object.
    // The two door targets are role-specific. All approaches to the bed share one entry.
    public void _BoardDriver() { BoardSeat(0); }
    public void _BoardGunner() { BoardSeat(1); }
    public void _BoardBed()
    {
        if (!_ready || InVehicle || _wreck || _pendingSeat >= 0 || !Utilities.IsValid(_me)) return;
        _bedApproach = transform.InverseTransformPoint(_me.GetPosition());
        _bedAttempts = 0;
        TryNextBedSeat();
    }

    // Native enter/exit events are local notifications for each observed occupant.
    // The plus-one representation makes the initial zero entries empty for every slot.
    private int[] _seatRiders = new int[7];
    private int _bedAttempts;
    private Vector3 _bedApproach;
    private VRCPlayerApi[] _bedPlayers = new VRCPlayerApi[0];

    private int GetBedPlayers()
    {
        int count = VRCPlayerApi.GetPlayerCount();
        if (_bedPlayers.Length < count) _bedPlayers = new VRCPlayerApi[count];
        VRCPlayerApi.GetPlayers(_bedPlayers);
        return count;
    }

    private void TryNextBedSeat()
    {
        int count = GetBedPlayers();
        int nearest = -1;
        float best = float.MaxValue;
        for (int i = 2; i < seats.Length; i++)
        {
            if ((_bedAttempts & (1 << i)) != 0) continue;
            if (BedSeatTaken(i, count)) continue;
            Vector3 delta = transform.InverseTransformPoint(seats[i].stationEnterPlayerLocation.position) - _bedApproach;
            float distance = delta.x * delta.x + delta.z * delta.z;
            if (distance >= best) continue;
            best = distance;
            nearest = i;
        }
        if (nearest < 0) { _bedAttempts = 0; return; }
        _bedAttempts |= 1 << nearest;
        BoardSeat(nearest);
    }

    private bool BedSeatTaken(int index, int count)
    {
        if (_seatRiders[index] != 0) return true;
        // A late join may not have seen an existing rider enter.
        // Standing spots have no seat-fit message. A rider pinned at the native
        // entrance also reserves that spot while a joining client's fit arrives.
        Vector3 anchor = seats[index].stationEnterPlayerLocation.position;
        for (int i = 0; i < count; i++)
        {
            VRCPlayerApi player = _bedPlayers[i];
            if (!Utilities.IsValid(player) || player.isLocal) continue;
            if (_fitRevision[index] > 0 && _fitActor[index] == player.playerId + 1 &&
                SeatFitWitness(index, player, 0f, 0f)) return true;
            float age = Time.realtimeSinceStartup - Networking.SimulationTime(player);
            float lag = Mathf.Clamp((IsOwner ? 0f : interpolationDelay) - age, -.35f, .25f);
            if (SeatFitDistance(player.GetPosition(), anchor, lag) < .22f * .22f) return true;
        }
        return false;
    }

    // Hover is local. Several faces or VR pointers can refer to the same bed outline.
    private GameObject[] _entryHighlights = new GameObject[3];
    private int[] _entryPointers = new int[3];
    public void _HoverDriverDoor() { ChangeEntryHover(0, 1); }
    public void _LeaveDriverDoor() { ChangeEntryHover(0, -1); }
    public void _HoverPassengerDoor() { ChangeEntryHover(1, 1); }
    public void _LeavePassengerDoor() { ChangeEntryHover(1, -1); }
    public void _HoverBed() { ChangeEntryHover(2, 1); }
    public void _LeaveBed() { ChangeEntryHover(2, -1); }

    private void ChangeEntryHover(int region, int delta)
    {
        if (!_ready || !boardingControls || !boardingControls.activeInHierarchy) return;
        _entryPointers[region] = Mathf.Max(0, _entryPointers[region] + delta);
        RefreshEntryHighlight(region);
    }

    private void RefreshEntryHighlight(int region)
    {
        bool show = _entryPointers[region] > 0;
        if (show && region == 0) show = !Occupied;
        if (show && region == 1) show = _stationGunner < 0;
        if (show && region == 2)
        {
            int count = GetBedPlayers();
            show = false;
            for (int i = 2; i < seats.Length; i++)
                if (!BedSeatTaken(i, count)) { show = true; break; }
        }
        if (_entryHighlights[region] && _entryHighlights[region].activeSelf != show) _entryHighlights[region].SetActive(show);
    }

    private void SetBoardingVisible(bool visible)
    {
        if (!boardingControls || boardingControls.activeSelf == visible) return;
        if (!visible)
        {
            _bedAttempts = 0;
            _pendingSeat = -1;
            for (int i = 0; i < _entryHighlights.Length; i++)
            {
                _entryPointers[i] = 0;
                RefreshEntryHighlight(i);
            }
        }
        boardingControls.SetActive(visible);
    }

    // Avatar contact. The authored entrance is a nominal player root 40 cm below
    // the cushion or deck. Standing stations place the native player root on the deck.
    private const float NominalSeatDrop = .40f;
    public const float CabSeatLift = .035f;
    private Vector3[] _seatRest = new Vector3[7];
    private bool _fittingSeat, _fitHasSkeleton, _cabDepthSet;
    private float _fitStarted, _nextFitSample;
    private int _stableFitSamples;
    private Vector2 _appliedFit, _targetFit, _lastFitCheck;
    private bool _fitDrift;
    private float _nextFitCheck;

    // VRChat exposes standing eye height in metres. Two avatars with the same
    // eye height can have different reaches, so fit against the limbs used
    // to author the wheel and pedals. Sample only on boarding or avatar swap.
    private float _riderScaleDue, _previousRiderHeight;
    private bool _resumeManualScaling;

    private float RiderLimbLength(HumanBodyBones start, HumanBodyBones middle, HumanBodyBones end, float height)
    {
        Vector3 a = _me.GetBonePosition(start);
        Vector3 b = _me.GetBonePosition(middle);
        Vector3 c = _me.GetBonePosition(end);
        if (!MeasurableLimb(a, b, height) || !MeasurableLimb(b, c, height)) return 0f;
        return Vector3.Distance(a, b) + Vector3.Distance(b, c);
    }

    private void FitRiderScale()
    {
        _riderScaleDue = 0f;
        float height = _me.GetAvatarEyeHeightAsMeters();
        if (!(height >= .01f && height <= 10000f)) return;

        float leftLeg = RiderLimbLength(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, height);
        float rightLeg = RiderLimbLength(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, height);
        float leftArm = RiderLimbLength(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, height);
        float rightArm = RiderLimbLength(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, height);
        float leg = leftLeg > 0f && rightLeg > 0f ? (leftLeg + rightLeg) * .5f : Mathf.Max(leftLeg, rightLeg);
        float arm = leftArm > 0f && rightArm > 0f ? (leftArm + rightArm) * .5f : Mathf.Max(leftArm, rightArm);

        // Hip-to-ankle and shoulder-to-wrist lengths on the calibrated rig.
        // Weight pedal reach more heavily because both soles rest on fixed pads.
        float ratio = 0f, weight = 0f;
        if (leg > 0f) { ratio += 2f * leg / .754f; weight += 2f; }
        if (arm > 0f) { ratio += arm / .527f; weight += 1f; }
        // The dashboard clears a level sightline at chassis Y = 1.90 m. In
        // the native client, the limb-only fit can seat the tracked eyes lower.
        float minimum = _seat < 2 ? 1.66f : 1.40f;
        Vector3 leftEye = _me.GetBonePosition(HumanBodyBones.LeftEye);
        Vector3 rightEye = _me.GetBonePosition(HumanBodyBones.RightEye);
        Vector3 leftHip = _me.GetBonePosition(HumanBodyBones.LeftUpperLeg);
        Vector3 rightHip = _me.GetBonePosition(HumanBodyBones.RightUpperLeg);
        if (leftEye != Vector3.zero && rightEye != Vector3.zero && leftHip != Vector3.zero && rightHip != Vector3.zero)
        {
            float hipToEyes = ((leftEye + rightEye - leftHip - rightHip) * .5f).magnitude;
            // About 0.76 m on the seated reference and in the preferred headset shot.
            if (hipToEyes > .25f * height && hipToEyes < .80f * height)
            {
                float torsoFit = hipToEyes / .765f;
                ratio += torsoFit;
                weight += 1f;
                if (_seat < 2) minimum = Mathf.Clamp(height / torsoFit, minimum, 1.90f);
            }
        }
        float target = weight > 0f ? height * weight / ratio : 1.60f;
        // The roof crest is 1.48 m above the bed in both standing lanes. Some
        // rigs track lower than their configured eye height even when upright.
        if (!seats[_seat].seated)
        {
            const float lookoutEye = 1.56f;
            minimum = lookoutEye;
            Vector3 head = _me.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).position;
            float rise = Vector3.Dot(head - _me.GetPosition(), seats[_seat].stationEnterPlayerLocation.up);
            if (rise > .70f * height && rise < 1.25f * height)
                minimum = Mathf.Clamp(height * lookoutEye / rise, lookoutEye, 1.90f);
        }
        target = Mathf.Clamp(target, minimum, 1.90f);
        bool resize = Mathf.Abs(height - target) > .012f;
        if (!resize && _seat >= 2) return;

        // Size the cab rider once before pose-space capture. A subsequent
        // resize can reset the seated leg IK while leaving the station occupied.
        _previousRiderHeight = height;
        _resumeManualScaling = _me.GetManualAvatarScalingAllowed();
        if (_resumeManualScaling) _me.SetManualAvatarScalingAllowed(false);
        if (resize) _me.SetAvatarEyeHeightByMeters(target);
    }

    private void ReleaseRiderScale(bool sameAvatar)
    {
        _riderScaleDue = 0f;
        float height = _previousRiderHeight;
        if (height <= 0f) return;
        _previousRiderHeight = 0f;
        if (!Utilities.IsValid(_me)) return;
        if (sameAvatar && Mathf.Abs(_me.GetAvatarEyeHeightAsMeters() - height) > .001f)
            _me.SetAvatarEyeHeightByMeters(height);
        if (_resumeManualScaling) _me.SetManualAvatarScalingAllowed(true);
        _resumeManualScaling = false;
    }

    private void RestoreSeatRoot(int index)
    {
        seats[index].stationEnterPlayerLocation.localPosition = _seatRest[index];
    }

    private void PlaceSeatRoot(int index, float up, float forward)
    {
        Transform entry = seats[index].stationEnterPlayerLocation;
        Vector3 rest = entry.parent.TransformPoint(_seatRest[index]);
        entry.position = rest + entry.up * (NominalSeatDrop + up) + entry.forward * forward;
    }

    private void BeginSeatFit(bool newRiderOrScale)
    {
        // An upright station uses VRChat's standing origin at the rider's soles.
        if (!seats[_seat].seated) { _fittingSeat = false; return; }
        if (newRiderOrScale) _cabDepthSet = false;
        _fitHasSkeleton = false;
        _fittingSeat = true;
        _fitDrift = false;
        _fitStarted = Time.time;
        _nextFitSample = Time.time + .30f;
        _stableFitSamples = 0;
        _targetFit = _appliedFit;
    }

    public override void OnAvatarChanged(VRCPlayerApi player)
    {
        if (!_ready || _seat < 0 || !Utilities.IsValid(player) || !player.isLocal) return;
        // Capture the new avatar's persisted height once it has loaded.
        ReleaseRiderScale(false);
        _riderScaleDue = Time.time + .75f;
        BeginSeatFit(true);
    }

    public override void OnAvatarEyeHeightChanged(VRCPlayerApi player, float previousHeight)
    {
        if (_ready && _seat >= 0 && Utilities.IsValid(player) && player.isLocal) BeginSeatFit(true);
    }

    private bool MeasurableLimb(Vector3 joint, Vector3 nextJoint, float height)
    {
        if (joint == Vector3.zero || nextJoint == Vector3.zero) return false;
        float length = Vector3.Distance(joint, nextJoint);
        return length > .045f * height && length < .65f * height;
    }

    private Vector2 MeasureSeatFit(int index, out bool hasSkeleton)
    {
        float height = _me.GetAvatarEyeHeightAsMeters();
        if (!(height >= .1f && height <= 10f)) height = 1.6f;
        Vector3 left = _me.GetBonePosition(HumanBodyBones.LeftUpperLeg);
        Vector3 right = _me.GetBonePosition(HumanBodyBones.RightUpperLeg);
        Vector3 lk = _me.GetBonePosition(HumanBodyBones.LeftLowerLeg);
        Vector3 rk = _me.GetBonePosition(HumanBodyBones.RightLowerLeg);
        bool hasLeft = MeasurableLimb(left, lk, height), hasRight = MeasurableLimb(right, rk, height);
        Vector3 joint;
        float flesh;
        if (hasLeft || hasRight)
        {
            // Upper-leg origins are at the hip sockets. The sitting surface is
            // below them by approximately the radius of the proximal thigh.
            joint = hasLeft && hasRight ? (left + right) * .5f : (hasLeft ? left : right);
            float thigh = hasLeft ? Vector3.Distance(left, lk) : Vector3.Distance(right, rk);
            if (hasLeft && hasRight) thigh = (thigh + Vector3.Distance(right, rk)) * .5f;
            // Chair and floor poses expose different parts of the seated thigh.
            flesh = (index < 2 ? .15f : .07f) * thigh;
            if (index < 2 && hasLeft && hasRight)
            {
                // Bent driving legs lift the underside of the thighs. Keep the
                // pelvis supported; a single lifted leg still leaves the other on the pan.
                Vector3 up = seats[index].stationEnterPlayerLocation.up;
                float rise = Mathf.Min(Vector3.Dot((lk - left).normalized, up),
                    Vector3.Dot((rk - right).normalized, up));
                flesh -= .088f * thigh * Mathf.InverseLerp(.10f, .56f, rise);
            }
        }
        else
        {
            joint = _me.GetBonePosition(HumanBodyBones.Hips);
            // The central hips bone typically sits higher than the leg sockets.
            flesh = .09f * height;
        }
        Vector3 relative = Quaternion.Inverse(seats[index].stationEnterPlayerLocation.rotation) * (joint - _me.GetPosition());
        hasSkeleton = joint != Vector3.zero && relative.sqrMagnitude < 2.25f * height * height;
        float forward = hasSkeleton ? Mathf.Clamp(-relative.z, -3f, 3f) : 0f;
        // Board against the backrest once. A later height correction must leave
        // the cab rider's chosen fore/aft lean or playspace adjustment intact.
        if (index < 2 && _cabDepthSet) forward = _appliedFit.y;
        // Include the extra sight line in the shared fit, once, even without leg tracking.
        float upOffset = hasSkeleton ? flesh - relative.y : -.25f * height;
        if (index < 2) upOffset += CabSeatLift;
        return new Vector2(Mathf.Clamp(upOffset, -6f, 6f), forward);
    }

    private void CheckSeatContact()
    {
        if (_fittingSeat) { FitLocalSeat(); return; }
        if (Time.time < _nextFitCheck) return;
        _nextFitCheck = Time.time + 1.5f;
        // A late-loading rig or a new sitting pose can change the contact even
        // without an eye-height event. Let brief leans pass without moving the seat.
        bool hasSkeleton;
        Vector2 measured = MeasureSeatFit(_seat, out hasSkeleton);
        Vector2 drift = measured - _appliedFit;
        float verticalTolerance = _seat < 2 ? .018f : .035f;
        bool needsFirstCabFit = _seat < 2 && !_cabDepthSet;
        bool displaced = hasSkeleton && (needsFirstCabFit || Mathf.Abs(drift.x) > verticalTolerance || Mathf.Abs(drift.y) > .055f);
        if (displaced && _fitDrift && (measured - _lastFitCheck).sqrMagnitude < .0016f)
        {
            BeginSeatFit(false);
            return;
        }
        _lastFitCheck = measured;
        _fitDrift = displaced;
    }

    private void FitLocalSeat()
    {
        float now = Time.time;
        if (now >= _nextFitSample)
        {
            _nextFitSample = now + .18f;
            Vector2 sampled = MeasureSeatFit(_seat, out _fitHasSkeleton);
            // Allow tracking and the seating animation to settle. Only use the
            // eye-height estimate once the client has had time to load the rig.
            if (_fitHasSkeleton || now - _fitStarted >= 1.0f)
            {
                _stableFitSamples = _fitHasSkeleton && (sampled - _targetFit).sqrMagnitude < .000064f ? _stableFitSamples + 1 : 0;
                _targetFit = sampled;
            }
        }
        // Use an absolute root-relative measurement. Moving the entrance twice
        // before the next IK pass must never double the correction.
        _appliedFit = Vector2.MoveTowards(_appliedFit, _targetFit, 1.25f * Time.deltaTime);
        PlaceSeatRoot(_seat, _appliedFit.x, _appliedFit.y);
        float age = now - _fitStarted;
        // The shared cab animation holds its initial pose while native seated pose
        // space is sampled, then adjusts its body offset through the station.
        float settleAfter = _seat < 2 && !_cabDepthSet ? 3.75f : 1.2f;
        bool settled = age >= settleAfter && _stableFitSamples >= 3 && (_appliedFit - _targetFit).sqrMagnitude <= .000001f;
        if (!settled && age < 5f) return;
        _fittingSeat = false;
        if (_seat < 2 && _fitHasSkeleton) _cabDepthSet = true;
        _nextFitCheck = now + 1.5f;
        SeatFitChanged(_seat, _appliedFit.x, _appliedFit.y);
    }

    // The seated player's fitted root is separate from chassis snapshots. A fit is
    // advertised once it settles, then replayed by the occupant when someone joins.
    private const int FitSeats = 7;
    private int _fitLocal = -1, _fitSession, _fitSequence;
    private bool _fitHadSession, _fitPublishQueued, _fitRetryQueued;
    private Vector2 _fitLocalOffset;

    // Actor keys use playerId + 1 so zero is an unused slot. Sequence zero is a
    // retired session. Keep the fence after exit to reject delayed advertisements.
    private int[] _fitActor = new int[FitSeats], _fitBirth = new int[FitSeats], _fitRevision = new int[FitSeats];
    private int[] _fitWaitActor = new int[FitSeats], _fitWaitBirth = new int[FitSeats], _fitWaitRevision = new int[FitSeats];
    private Vector2[] _fitWaitOffset = new Vector2[FitSeats];
    private float[] _fitWaitUntil = new float[FitSeats];
    // One terminal session per sender, shared by all seats on this truck. A late
    // release or advertisement can arrive after the same player has changed roles.
    private VRC.SDK3.Data.DataDictionary _fitEnded = new VRC.SDK3.Data.DataDictionary();

    private bool SeatFitInRange(float up, float forward)
    {
        // This positive comparison also rejects NaN and infinity.
        return Mathf.Abs(up) <= 6f && Mathf.Abs(forward) <= 3f;
    }

    private void SeatFitEntered(int index)
    {
        if (index < 0 || index >= FitSeats || !Utilities.IsValid(_me) || _fitLocal == index) return;
        if (_fitLocal >= 0) SeatFitLeft(_fitLocal);
        int now = Networking.GetServerTimeInMilliseconds();
        _fitSession = _fitHadSession && now - _fitSession <= 0 ? _fitSession + 1 : now;
        _fitHadSession = true;
        _fitLocal = index;
        _fitSequence = 0;
        _fitLocalOffset = Vector2.zero;
        _fitWaitActor[index] = 0;
        _fitActor[index] = _me.playerId + 1;
        _fitBirth[index] = _fitSession;
        _fitRevision[index] = 0;
        RestoreSeatRoot(index);
    }

    private void SeatFitChanged(int index, float up, float forward)
    {
        if (index != _fitLocal || index < 0 || _seat != index || !SeatFitInRange(up, forward)) return;
        Vector2 next = new Vector2(up, forward);
        if (_fitSequence > 0 && (_fitLocalOffset - next).sqrMagnitude < .000001f) return;
        _fitLocalOffset = next;
        _fitSequence++;
        if (_hasPeers) QueueSeatFitPublish(.15f);
    }

    private void QueueSeatFitPublish(float delay)
    {
        if (_fitPublishQueued) return;
        _fitPublishQueued = true;
        SendCustomEventDelayedSeconds(nameof(_PublishSeatFit), delay);
    }

    public void _PublishSeatFit()
    {
        _fitPublishQueued = false;
        if (!_hasPeers || _fitLocal < 0 || _seat != _fitLocal || _fitSequence == 0) return;
        SendCustomNetworkEvent(NetworkEventTarget.Others, nameof(ReceiveSeatFit), _fitLocal, _fitSession,
            _fitSequence, Networking.GetServerTimeInMilliseconds(), true, _fitLocalOffset.x, _fitLocalOffset.y);
    }

    private void SeatFitLeft(int index)
    {
        if (index < 0 || index != _fitLocal) return;
        if (_hasPeers && _fitSequence > 0)
            SendCustomNetworkEvent(NetworkEventTarget.Others, nameof(ReceiveSeatFit), index, _fitSession,
                _fitSequence + 1, Networking.GetServerTimeInMilliseconds(), false, 0f, 0f);
        _fitLocal = -1;
        _fitRevision[index] = 0;
        RestoreSeatRoot(index);
    }

    private void SeatFitJoined(VRCPlayerApi player)
    {
        if (Utilities.IsValid(player) && !player.isLocal && _fitLocal >= 0 && _fitSequence > 0)
            QueueSeatFitPublish(.8f);
    }

    private void SeatFitPlayerLeft(VRCPlayerApi player)
    {
        if (player == null) return;
        int actor = player.playerId + 1;
        _fitEnded.Remove(actor);
        for (int i = 0; i < FitSeats; i++) {
            if (_fitWaitActor[i] == actor) _fitWaitActor[i] = 0;
            if (_fitActor[i] != actor || _fitRevision[i] == 0 || i == _fitLocal) continue;
            _fitRevision[i] = 0;
            RestoreSeatRoot(i);
        }
    }

    private bool NewSeatFit(int actor, int birth, int revision, int oldActor, int oldBirth, int oldRevision)
    {
        if (oldActor == 0) return true;
        int delta = birth - oldBirth;
        if (delta != 0) return delta > 0;
        // Server-millisecond ties between different clients have a deterministic order.
        if (actor != oldActor) return actor > oldActor;
        return oldRevision > 0 && revision > oldRevision;
    }

    [NetworkCallable(maxEventsPerSecond: 8)]
    public void ReceiveSeatFit(int index, int birth, int revision, int sentAt, bool seated, float up, float forward)
    {
        VRCPlayerApi player = NetworkCalling.CallingPlayer;
        if (!Utilities.IsValid(player) || player.isLocal) return;
        ReadRemoteSeatFit(player, index, birth, revision, sentAt, seated, up, forward, Networking.GetServerTimeInMilliseconds());
    }

    private void ReadRemoteSeatFit(VRCPlayerApi player, int index, int birth, int revision, int sentAt,
        bool seated, float up, float forward, int now)
    {
        if (index < 0 || index >= FitSeats || !seats[index].seated || revision <= 0 || !SeatFitInRange(up, forward)) return;
        int age = now - sentAt;
        if (age < -1500 || sentAt - birth < -10) return;
        int actor = player.playerId + 1;
        if (!seated) {
            bool active = _fitActor[index] == actor && _fitBirth[index] == birth && _fitRevision[index] > 0;
            bool pending = _fitWaitActor[index] == actor && _fitWaitBirth[index] == birth;
            if ((active && revision <= _fitRevision[index]) || (pending && revision <= _fitWaitRevision[index])) return;
            if (age > 30000 && !active && !pending) return;
            EndSeatFit(actor, birth);
            for (int i = 0; i < FitSeats; i++) {
                if (_fitWaitActor[i] == actor && birth - _fitWaitBirth[i] >= 0) _fitWaitActor[i] = 0;
                if (_fitActor[i] != actor || _fitRevision[i] == 0 || birth - _fitBirth[i] < 0) continue;
                _fitRevision[i] = 0;
                if (i != _fitLocal && i != _seat) RestoreSeatRoot(i);
            }
            return;
        }
        if (age > 30000 || index == _fitLocal || index == _seat || SeatFitEnded(actor, birth)) return;
        if (!NewSeatFit(actor, birth, revision, _fitActor[index], _fitBirth[index], _fitRevision[index])) return;
        if (!NewSeatFit(actor, birth, revision, _fitWaitActor[index], _fitWaitBirth[index], _fitWaitRevision[index]) &&
            (_fitWaitActor[index] == actor || !SeatFitWitness(index, player, up, forward))) return;
        _fitWaitActor[index] = actor;
        _fitWaitBirth[index] = birth;
        _fitWaitRevision[index] = revision;
        _fitWaitOffset[index] = new Vector2(up, forward);
        _fitWaitUntil[index] = Time.time + 8f;
        if (!TrySeatFit(index, player)) QueueSeatFitRetry();
    }

    private bool SeatFitEnded(int actor, int birth)
    {
        VRC.SDK3.Data.DataToken ended;
        return _fitEnded.TryGetValue(actor, out ended) && birth - ended.Int <= 0;
    }

    private void EndSeatFit(int actor, int birth)
    {
        if (!SeatFitEnded(actor, birth)) _fitEnded.SetValue(actor, birth);
    }

    private float SeatFitDistance(Vector3 position, Vector3 root, float lag)
    {
        Vector3 delta = position - root;
        Vector3 timedDelta = delta - CablePointVelocity(root) * lag;
        return Mathf.Min(delta.sqrMagnitude, timedDelta.sqrMagnitude);
    }

    private bool SeatFitWitness(int i, VRCPlayerApi player, float up, float forward)
    {
        if (!_ready || _pendingSeat == i) return false;
        int id = player.playerId;
        if (i == 0) return _driver == id;
        if (i == 1) return _stationGunner == id;
        if (_driver == id || _stationGunner == id) return false;

        if (_seatRiders[i] != 0) return _seatRiders[i] == id + 1;
        // An observer joining after a rider was seated may have missed the native event. Match the rendered avatar root
        // in all three axes. The fit moves along this station's own facing axis.
        Transform entry = seats[i].stationEnterPlayerLocation;
        Vector3 rest = entry.parent.TransformPoint(_seatRest[i]);
        Vector3 proposed = rest + entry.up * (NominalSeatDrop + up) + entry.forward * forward;
        Vector3 position = player.GetPosition();
        // The SDK may already have attached the player to our rendered chassis.
        // Otherwise compare at the SDK's player sample time. Use the same time
        // for every candidate so a different bed row cannot pick its own lag.
        float playerDelay = Time.realtimeSinceStartup - Networking.SimulationTime(player);
        float lag = Mathf.Clamp((IsOwner ? 0f : interpolationDelay) - playerDelay, -.35f, .25f);
        const float tolerance = .42f;
        return SeatFitDistance(position, entry.position, lag) <= tolerance * tolerance ||
            SeatFitDistance(position, rest, lag) <= tolerance * tolerance ||
            SeatFitDistance(position, proposed, lag) <= tolerance * tolerance;
    }

    private bool TrySeatFit(int i, VRCPlayerApi player)
    {
        if (i == _fitLocal || i == _seat) { _fitWaitActor[i] = 0; return true; }
        if (SeatFitEnded(_fitWaitActor[i], _fitWaitBirth[i])) { _fitWaitActor[i] = 0; return true; }
        if (!SeatFitWitness(i, player, _fitWaitOffset[i].x, _fitWaitOffset[i].y)) return false;
        // A player can occupy only one station on this chassis. A delayed packet
        // addressed to the previous chair cannot outlive a later confirmed move.
        int actor = _fitWaitActor[i], birth = _fitWaitBirth[i];
        for (int j = 0; j < FitSeats; j++) {
            if (j == i || _fitActor[j] != actor) continue;
            if (birth - _fitBirth[j] <= 0) { _fitWaitActor[i] = 0; return true; }
        }
        for (int j = 0; j < FitSeats; j++) {
            if (j == i || _fitActor[j] != actor || _fitRevision[j] == 0 || j == _fitLocal) continue;
            EndSeatFit(actor, _fitBirth[j]);
            _fitRevision[j] = 0;
            RestoreSeatRoot(j);
        }
        if (_fitActor[i] != 0 && _fitRevision[i] > 0 && _fitActor[i] != actor)
            EndSeatFit(_fitActor[i], _fitBirth[i]);
        _fitActor[i] = _fitWaitActor[i];
        _fitBirth[i] = _fitWaitBirth[i];
        _fitRevision[i] = _fitWaitRevision[i];
        _fitWaitActor[i] = 0;
        PlaceSeatRoot(i, _fitWaitOffset[i].x, _fitWaitOffset[i].y);
        return true;
    }

    private void QueueSeatFitRetry()
    {
        if (_fitRetryQueued) return;
        _fitRetryQueued = true;
        SendCustomEventDelayedSeconds(nameof(_RetrySeatFit), .3f);
    }

    public void _RetrySeatFit()
    {
        _fitRetryQueued = false;
        bool pending = false;
        for (int i = 0; i < FitSeats; i++) {
            if (_fitWaitActor[i] == 0) continue;
            VRCPlayerApi player = VRCPlayerApi.GetPlayerById(_fitWaitActor[i] - 1);
            if (!Utilities.IsValid(player) || Time.time >= _fitWaitUntil[i]) { _fitWaitActor[i] = 0; continue; }
            if (!TrySeatFit(i, player)) pending = true;
        }
        if (pending) QueueSeatFitRetry();
    }

    private void BoardSeat(int index)
    {
        if (!_ready || InVehicle || _pendingSeat >= 0 || _wreck || !Utilities.IsValid(_me)) return;
        if (_seatRiders[index] != 0 || (index == 0 && Occupied) || (index == 1 && _stationGunner >= 0)) return;
        _pendingSeat = index; _confirmUntil = Time.time + 1.0f;
        seats[index].UseStation(_me);
    }
    public override void OnStationEntered(VRCPlayerApi player) { StationEntered(1, player); }
    public override void OnStationExited(VRCPlayerApi player) { StationExited(1, player); }

    public void StationEntered(int index, VRCPlayerApi player)
    {
        if (index < 0 || index >= _seatRiders.Length || !Utilities.IsValid(player)) return;
        _seatRiders[index] = player.playerId + 1;
        if (!_ready) return;
        if (index == 1) RecordGunner(player.playerId);
        if (player.isLocal)
        {
            _me = player;
            EnterLocal(index);
        }
    }

    public void StationExited(int index, VRCPlayerApi player)
    {
        if (index < 0 || index >= _seatRiders.Length || !Utilities.IsValid(player)) return;
        if (_seatRiders[index] == player.playerId + 1) _seatRiders[index] = 0;
        if (!_ready) return;
        if (index == 1 && _stationGunner == player.playerId) RecordGunner(-1);
        if (player.isLocal && _seat == index) LeaveLocal();
    }

    private void RecordGunner(int id)
    {
        _sawStationChange = true; _stationChangeTime = Networking.GetServerTimeInMilliseconds();
        if (_stationGunner == id) return;
        _stationGunner = id;
        if (IsOwner) RenewLease();
    }
    public override void PostLateUpdate()
    {
        if (!_ready || (_pendingSeat < 0 && _seat < 0) || !Utilities.IsValid(_me)) return;
        if (_seat >= 0 && _riderScaleDue > 0f && Time.time >= _riderScaleDue) FitRiderScale();
        if (_seat >= 0 && seats[_seat].seated) CheckSeatContact();
        if (Piloting && _showCabin) UpdateDriverAim(false);
        else if (_seat == 1) PresentGunnerSight();
        if (_pendingSeat < 0 || Time.time <= _confirmUntil) return;
        int requested = _pendingSeat;
        _pendingSeat = -1;
        // The SDK can reject a simultaneous request. Try a different bed station
        // only while the player is still at the original interaction.
        if (requested >= 2 && _bedAttempts != 0 && !_wreck && boardingControls && boardingControls.activeInHierarchy &&
            (transform.InverseTransformPoint(_me.GetPosition()) - _bedApproach).sqrMagnitude < .25f)
            TryNextBedSeat();
        else _bedAttempts = 0;
    }
    private void EnterLocal(int index)
    {
        if (_seat == index) return;
        if (_seat >= 0) LeaveLocal();
        _seat = index; _pendingSeat = -1; _bedAttempts = 0;
        SeatFitEntered(index);
        _appliedFit = new Vector2(-NominalSeatDrop, 0f);
        BeginSeatFit(true);
        _riderScaleDue = Time.time + .55f;
        Piloting = index == 0; Passenger = index > 0; _vr = _me.IsUserInVR();
        ClearInputs(); _requireRelease = _hookNeedsRelease = true; _nextIntent = 0f;
        if (Piloting)
        {
            if (!Networking.IsOwner(gameObject)) Networking.SetOwner(_me, gameObject);
            if (!Networking.IsOwner(gameObject)) { ExitStation(); return; }
            if (!IsOwner) ConfigureAuthority(true);
            SetDriver(_me.playerId);
            if (courseClockStart && courseClockStart.drivingGuide) courseClockStart.drivingGuide.localDriver = this;
            ApplyDrivingPreference();
            Wake();
        }
        if (index == 1) _sightVisible = _me.GetPlayerTag(SightPreference) != "off";
        SetCabin();
    }
    // Cache visual leaves once. The wheel, sight, barrel and suspension pivots
    // also carry gameplay attachments, so their transforms must stay active.
    private Renderer[] _cabinExterior = new Renderer[28];
    private int _cabinExteriorCount;
    private bool _cabinExteriorHidden;
    private void CacheCabinExterior(Transform parent, string childName)
    {
        if (!parent) return;
        var child = parent.Find(childName);
        if (!child) return;
        var renderer = child.GetComponent<Renderer>();
        if (renderer) _cabinExterior[_cabinExteriorCount++] = renderer;
    }
    private void BindCabinExterior()
    {
        if (!_cabinVisuals) return;
        var coachwork = _cabinVisuals.transform.parent;
        for (int i = 0; i < 4; i++) CacheCabinExterior(wheelHubs[i], "L1_TreadWheel");
        for (int level = 0; level < 3; level++)
        {
            string prefix = "L" + level + "_";
            for (int i = 0; i < 4; i++) CacheCabinExterior(wheelHubs[i], prefix + "Wheel");
            CacheCabinExterior(coachwork, "Suspension L" + level);
            CacheCabinExterior(turretRing, prefix + "Yaw");
            CacheCabinExterior(turretPedestal, prefix + "Pedestal");
            CacheCabinExterior(gunPivot, prefix + "Elevation");
        }
    }
    private void SetCabin()
    {
        // _seat is confirmed for this client. Chassis ownership and remote occupants do not select its view.
        _showCabin = !_wreck && (_seat == 0 || _seat == 1);
        if (_cabinExteriorHidden != _showCabin)
        {
            _cabinExteriorHidden = _showCabin;
            for (int i = 0; i < _cabinExteriorCount; i++)
                _cabinExterior[i].forceRenderingOff = _showCabin;
            _restDrawn = false;
            _nextCosmetic = 0f;
            for (int i = 0; i < 4; i++) _drawnTravel[i] = -1f;
        }
        if (_cabinVisuals && _cabinVisuals.activeSelf != _showCabin)
        {
            _cabinVisuals.SetActive(_showCabin);
            if (_showCabin) _restDrawn = false;
        }
        _nextHUD = 0f;
        if (cockpit) cockpit.SetActive(InVehicle);
        if (pilotDisplay) pilotDisplay.SetActive(Piloting);
        if (gunnerDisplay) gunnerDisplay.SetActive(_seat == 1);
        SetBoardingVisible(!InVehicle && !_wreck);
        if (!Piloting || !_showCabin) SetDriverSight(false);
        if (!_showCabin || _seat != 1) SetGunnerSight(false);
        instruments.SetBool("insidevehicle", InVehicle); instruments.SetBool("insidesounds", InVehicle);
        instruments.SetBool("piloting", Piloting); instruments.SetBool("passenger", Passenger);
    }
    private void SetDriver(int id)
    {
        _driver = id; Occupied = id >= 0; instruments.SetBool("occupied", Occupied);
        _snapDirty = true;
    }
    private void LeaveLocal()
    {
        if (Piloting && IsOwner) { SetDriver(-1); _reeling = false; if (_hookState == Flying) StowHook(); }
        if (_seat == 1) SendIntent(false, true);
        if (_seat >= 0) ReleaseRiderScale(true);
        _fittingSeat = false;
        if (_seat >= 0)
        {
            if (Utilities.IsValid(_me) && _seatRiders[_seat] == _me.playerId + 1) _seatRiders[_seat] = 0;
            SeatFitLeft(_seat);
        }
        if (Piloting && courseClockStart && courseClockStart.drivingGuide && courseClockStart.drivingGuide.localDriver == this)
            courseClockStart.drivingGuide.localDriver = null;
        Piloting = Passenger = false; _seat = _pendingSeat = -1; ClearInputs(); SetCabin();
    }
    public bool ExitStation()
    {
        int i = _seat;
        if (!_ready || i < 0 || !Utilities.IsValid(_me)) return false;
        if (_seatRiders[i] == _me.playerId + 1) seats[i].ExitStation(_me);
        if (_seat == i) LeaveLocal();
        return true;
    }
    public override void OnPlayerRespawn(VRCPlayerApi player)
    {
        if (!_ready || !Utilities.IsValid(player) || !player.isLocal) return;
        _pendingSeat = -1;
        _bedAttempts = 0;
        // Respawn detaches the native station. Either callback can arrive first.
        if (_seat >= 0) LeaveLocal();
        if (_stationGunner == player.playerId) RecordGunner(-1);
    }
    public override void InputJump(bool value, UdonInputEventArgs args)
    {
        if (value && InVehicle && _vr && !Input.GetKey(KeyCode.Space)) ExitStation();
    }
    public override void InputGrab(bool value, UdonInputEventArgs args)
    {
        if (!_vr || !_showCabin) return;
        int hand = args.handType == HandType.LEFT ? 0 : 1;
        _grabReported[hand] = true;
        _handGrab[hand] = value;
        if (_seat != 1) return;
        if (!value)
        {
            _stickNeedsOpen[hand] = false;
            if (_stickHand == hand + 1) SetStickHand(0, Time.unscaledTime);
            return;
        }
        if (_stickHand != 0 || _stickNeedsOpen[hand] || !_gunnerStick ||
            _stationGunner != _me.playerId || _me.isSuspended) return;
        // Grab then Use can arrive in the same frame. Record which was pressed first.
        var pose = _me.GetTrackingData(hand == 0 ? VRCPlayerApi.TrackingDataType.LeftHand : VRCPlayerApi.TrackingDataType.RightHand);
        if (ValidTrackedPose(pose) && GripDistanceSquared(pose) <= StickGrabRadius * StickGrabRadius)
            SetStickHand(hand + 1, Time.unscaledTime);
    }
    public override void InputUse(bool value, UdonInputEventArgs args)
    {
        if (!_vr || !_showCabin) return;
        int hand = args.handType == HandType.LEFT ? 0 : 1;
        _useReported[hand] = true;
        _handUse[hand] = value;
    }
    public override bool OnOwnershipRequest(VRCPlayerApi requestingPlayer, VRCPlayerApi requestedOwner)
    {
        return !Occupied || (Utilities.IsValid(requestedOwner) && requestedOwner.playerId == _driver);
    }
    public override void OnOwnershipTransferred(VRCPlayerApi player)
    {
        if (!_ready) return;
        bool owner = Utilities.IsValid(player) && player.isLocal;
        if (!owner && Piloting) ExitStation();
        ClearInputs(_seat == 1);
        _held = _sentHeld = false; _requireRelease = _hookNeedsRelease = true; _reeling = false;
        _liveRounds = 0; ConfigureAuthority(owner);
        if (owner)
        {
            _epoch = Mathf.Max(_epoch, netEpoch) + 1;
            SetDriver(Piloting ? _me.playerId : -1);
            RenewLease();
            if (_hookState == Flying) StowHook();
            _previousAnchorValid = false;
        }
    }
    public override void OnPlayerLeft(VRCPlayerApi player)
    {
        _hasPeers = VRCPlayerApi.GetPlayerCount() > 1;
        if (!_ready || player == null) return;
        for (int i = 0; i < _seatRiders.Length; i++)
            if (_seatRiders[i] == player.playerId + 1) _seatRiders[i] = 0;
        SeatFitPlayerLeft(player);
        if (player.playerId == _stationGunner) RecordGunner(-1);
        if (player.playerId == _driver) { SetDriver(-1); ClearInputs(_seat == 1); _reeling = false; }
    }

    // Input, gear selection and the hand wheel. Sample hardware on render ticks.
    private bool[] _down = new bool[2], _latched = new bool[2], _grip = new bool[2];
    // Once VRChat reports a remapped action for a hand it owns both its press and release.
    private bool[] _grabReported = new bool[2], _handGrab = new bool[2];
    private bool[] _useReported = new bool[2], _handUse = new bool[2];
    private float HandGrip(int hand)
    {
        if (_grabReported[hand]) return _handGrab[hand] ? 1f : 0f;
        return Input.GetAxisRaw(hand == 0 ? "Oculus_CrossPlatform_PrimaryHandTrigger" : "Oculus_CrossPlatform_SecondaryHandTrigger");
    }
    private bool HandUse(int hand, float threshold)
    {
        if (_useReported[hand]) return _handUse[hand];
        return Input.GetAxisRaw(hand == 0 ? "Oculus_CrossPlatform_PrimaryIndexTrigger" : "Oculus_CrossPlatform_SecondaryIndexTrigger") > threshold;
    }
    private int[] _releases = new int[2];
    private float[] _lastGrip = new float[2];
    private int _wheelHands;
    private float _keySteer, _wheelAngle, _wheelSampleTime, _wheelLastHandDistance;
    private Vector3 _wheelLastHandLine;
    private Quaternion _wheelLastRotationL, _wheelLastRotationR, _wheelGripInverseL, _wheelGripInverseR;
    private float _acceleratorPedal, _brakePedal, _shiftWait;
    private bool _matchForwardGear, _manualGears;
    public const string CabinModePreference = "Aztec.Truck.Transmission";
    private bool _leverHeld, _leftGripNeedsRelease, _buttonNeedsRelease, _buttonHalfway;
    private int _buttonSource, _pressedButton;
    private float _buttonStart, _lastCabinSample = -1f;
    private const int RightingButton = 1, TransmissionButton = 2;
    private const float CabinHoldSeconds = 2f;
    private Vector3 _resetRest, _modeRest;
    private Quaternion _leverBind, _modeBind, _cabinWheelBind;
    private float _shownHandbrake = -1f, _shownWheelAngle = float.MaxValue;
    // The cab-only slide shares the hook's replicated state. Only the seated driver
    // samples grips. The carriage origin is the centre of the red ball at OFF.
    private Transform _slideGuide, _slideKnob;
    private Vector3 _slideRun, _slideStartHand, _slideLastHand;
    private float _slideInvRun2, _slideRadius2, _slideApproach2, _slidePendingUntil, _slideStartValue, _slideValue;
    private int _slideRequest;
    private bool _slideDragging, _slideCommit, _slideClaimed, _slideGripDown;

    private void FindGrappleSlide()
    {
        if (!cabinWheel) return;
        // Resolve from the instance's existing cab binding, including old scene
        // overrides of the Udon variable table. This lookup runs once per truck.
        _slideGuide = cabinWheel.parent.Find("Grapple slide");
        if (!_slideGuide) return;
        Transform knob = _slideGuide.Find("Carriage");
        Transform stop = _slideGuide.Find("ON");
        if (!knob || !stop) return;
        SphereCollider grab = knob.GetComponent<SphereCollider>();
        if (!grab || grab.radius <= 0f) return;
        _slideRun = stop.localPosition;
        float run2 = _slideRun.sqrMagnitude;
        if (run2 < .0001f) return;
        _slideKnob = knob;
        _slideInvRun2 = 1f / run2;
        // VR reports the controller grip origin, several cm from the fingers.
        float reach = grab.radius + .032f;
        _slideRadius2 = reach * reach;
        _slideApproach2 = (reach + .035f) * (reach + .035f);
    }

    private bool GrappleActive()
    {
        return _hookState == Flying || _hookState == Attached;
    }

    private void PoseGrappleSlide(float value)
    {
        if (_slideValue == value || !_slideKnob) return;
        _slideValue = value;
        _slideKnob.localPosition = _slideRun * value;
    }

    private void CancelGrappleSlide()
    {
        _slidePendingUntil = 0f;
        _slideRequest = 0;
        _slideDragging = false;
        // Keep the claiming hand reserved until its grip opens.
        PoseGrappleSlide(GrappleActive() ? 1f : 0f);
    }

    private bool ValidTrackedPose(VRCPlayerApi.TrackingData hand)
    {
        Quaternion q = hand.rotation;
        float norm = q.x*q.x + q.y*q.y + q.z*q.z + q.w*q.w;
        return norm > .9f && norm < 1.1f && hand.position.sqrMagnitude > .000001f;
    }

    private void GrabSlide(VRCPlayerApi.TrackingData pose, bool pressed)
    {
        // Allow a slightly early squeeze only when it began next to the knob.
        // A grip already steering or braking cannot sweep through and grab it.
        float now = Time.unscaledTime;
        float until = pressed ? now + .12f : _slidePendingUntil;
        _slidePendingUntil = 0f;
        if (!_slideGripDown || now > until || _leverHeld || _leftGripNeedsRelease || !ValidTrackedPose(pose)) return;
        Vector3 local = _slideGuide.InverseTransformPoint(pose.position);
        Vector3 offset = local - _slideKnob.localPosition;
        float distance2 = offset.sqrMagnitude;
        if (!(distance2 <= _slideApproach2)) return;
        // The transmission switch is just 7 cm below the lower stop.
        if ((_slideValue < .5f && offset.y < -.043f) || _buttonSource == 1 || TouchedButton(pose, 1) != 0) return;
        if (distance2 > _slideRadius2)
        {
            if (!_grip[0]) _slidePendingUntil = until;
            return;
        }
        _slideClaimed = _slideDragging = true;
        _slideStartHand = _slideLastHand = local;
        _slideStartValue = _slideValue;
        _down[0] = _latched[0] = _grip[0] = false;
        _releases[0] = 0;
        _lastGrip[0] = -1f;
        ResetHaptic(1, .30f);
    }

    private void ReadGrappleSlide(VRCPlayerApi.TrackingData pose, float grip)
    {
        if (!_slideKnob) return;
        bool pressed = !_slideGripDown && grip > gripThreshold;
        _slideGripDown = pressed || (_slideGripDown && grip > gripThreshold * .7f);
        if (!_slideClaimed)
        {
            if (pressed || _slidePendingUntil > 0f) GrabSlide(pose, pressed);
            return;
        }
        if (!_slideGripDown)
        {
            CancelGrappleSlide();
            _slideClaimed = false;
            return;
        }
        if (!_slideDragging) return;
        Vector3 local = _slideGuide.InverseTransformPoint(pose.position);
        Vector3 delta = local - _slideStartHand;
        float along = Vector3.Dot(delta, _slideRun) * _slideInvRun2;
        float raw = _slideStartValue + along;
        // Validate the whole sample before it can enter a detent. Missing,
        // discontinuous or off-guide tracking cancels until the hand opens.
        // At 20–30 fps a deliberate 12 cm throw can arrive in one frame.
        float maxStep = Mathf.Clamp(.012f + 3.3f * Time.unscaledDeltaTime, .035f, .135f);
        if (!ValidTrackedPose(pose) || !((local - _slideLastHand).sqrMagnitude <= maxStep * maxStep)
            || !((delta - along * _slideRun).sqrMagnitude <= .075f * .075f)
            || !(raw >= -.55f && raw <= 1.55f))
        {
            CancelGrappleSlide();
            return;
        }
        _slideLastHand = local;
        float value = Mathf.Clamp01(raw);
        if (Mathf.Abs(along) < .055f) value = _slideStartValue;
        PoseGrappleSlide(value);
        if (GrappleActive()) { if (value <= .12f) _slideRequest = -1; }
        else if (value >= .88f) _slideRequest = 1;
    }

    private void ClearInputs(bool keepPassengerGrip = false)
    {
        if (!keepPassengerGrip) ReleaseGunnerControls();
        _throttle = _brake = _handbrake = _keySteer = _steer = _wheelAngle = _freeCrankSpeed = 0f;
        _acceleratorPedal = _brakePedal = _shiftWait = 0f;
        _matchForwardGear = true;
        CancelCabinControls();
        _lastCabinSample = -1f;
        _stickUp = _stickDown = false;
        _wheelHands = 0;
        for (int i = 0; i < 2; i++)
        {
            _down[i] = _latched[i] = _grip[i] = false; _lastGrip[i] = -1f; _releases[i] = 0;
            if (!keepPassengerGrip) _grabReported[i] = _handGrab[i] = _useReported[i] = _handUse[i] = false;
        }
    }
    private void CancelCabinControls()
    {
        CancelGrappleSlide();
        _slideGripDown = true;
        _leverHeld = false;
        _leftGripNeedsRelease = true;
        _buttonSource = 0;
        _buttonNeedsRelease = true;
        ShowPressedButton(0);
    }

    // The left squeeze belongs to the control where it began. A grip used on
    // the lever cannot also latch the steering wheel when the moving hand leaves it.
    private void ReadLeftGrip(Vector3 handPosition, float grip)
    {
        if (_leftGripNeedsRelease && grip < gripThreshold * .7f)
        {
            _leftGripNeedsRelease = false;
            _leverHeld = false;
        }
        if (handbrakeLever && (_leverHeld || (!_leftGripNeedsRelease && !_down[0] && grip > gripThreshold)))
        {
            Vector3 start = new Vector3(0f, .041f, .170f);
            Vector3 span = new Vector3(0f, .037f, .099f);
            Vector3 delta = handbrakeLever.InverseTransformPoint(handPosition) - start;
            float t = Mathf.Clamp01(Vector3.Dot(delta, span) / span.sqrMagnitude);
            float distance2 = (delta - span * t).sqrMagnitude;
            if (_leverHeld) _leverHeld = distance2 <= .28f * .28f;
            else if (distance2 <= .095f * .095f)
            {
                _leverHeld = _leftGripNeedsRelease = true;
                _latched[0] = _grip[0] = _down[0] = false;
                _lastGrip[0] = -1f;
                _releases[0] = 0;
                _me.PlayHapticEventInHand(VRC_Pickup.PickupHand.Left, .055f, .38f, 55f);
            }
        }
        if (!_leftGripNeedsRelease) ReadGrip(0, grip);
        if (_leverHeld) _handbrake = 1f;
    }

    // Local +Z points out of the dashboard. Include a short reach from the tracked
    // grip towards the fingertip. The rear of the switch bank cannot be pressed.
    private bool TouchingButton(Transform mount, VRCPlayerApi.TrackingData hand, bool alreadyTouching)
    {
        if (!mount) return false;
        Vector3 p = mount.InverseTransformPoint(hand.position);
        float depth = alreadyTouching ? .042f : .028f;
        if (p.z < -depth || p.z > .095f) return false;
        Vector3 direction = mount.InverseTransformDirection(hand.rotation * Vector3.forward);
        if (direction.z < -.05f) p += direction * Mathf.Clamp(-p.z / direction.z, 0f, .065f);
        float radius = alreadyTouching ? .048f : .036f;
        return p.z >= -depth && p.z <= (alreadyTouching ? .024f : .012f) && p.x * p.x + p.y * p.y <= radius * radius;
    }

    private bool LookingAtButton(Transform mount, VRCPlayerApi.TrackingData head)
    {
        if (!mount) return false;
        Vector3 p = mount.InverseTransformPoint(head.position);
        Vector3 direction = mount.InverseTransformDirection(head.rotation * Vector3.forward);
        if (direction.z >= -.05f || p.z <= 0f) return false;
        p -= direction * (p.z / direction.z);
        return p.x * p.x + p.y * p.y <= .035f * .035f;
    }

    private int TouchedButton(VRCPlayerApi.TrackingData hand, int source)
    {
        if (TouchingButton(resetMount, hand, _buttonSource == source && _pressedButton == RightingButton)) return RightingButton;
        if (TouchingButton(modeMount, hand, _buttonSource == source && _pressedButton == TransmissionButton)) return TransmissionButton;
        return 0;
    }

    private void ShowPressedButton(int button)
    {
        if (_pressedButton == button) return;
        _pressedButton = button;
        if (resetCap) resetCap.localPosition = _resetRest + (button == RightingButton ? Vector3.back * .007f : Vector3.zero);
        if (modeCap) modeCap.localPosition = _modeRest + (button == TransmissionButton ? Vector3.back * .007f : Vector3.zero);
        if (IsOwner) _snapDirty = true;
    }

    private void ResetHaptic(int source, float strength)
    {
        if (source == 1 || source == 2)
            _me.PlayHapticEventInHand(source == 1 ? VRC_Pickup.PickupHand.Left : VRC_Pickup.PickupHand.Right, .065f, strength, 65f);
    }

    private void HoldCabinButton(int button, int source, float now)
    {
        if (!Piloting || !IsOwner || _wreck) { CancelCabinControls(); return; }
        bool changed = button != _pressedButton || source != _buttonSource;
        ShowPressedButton(button);
        if (button == 0) { _buttonSource = 0; _buttonNeedsRelease = false; return; }
        if (_buttonNeedsRelease) return;
        if (changed)
        {
            _buttonSource = source;
            _buttonStart = now;
            _buttonHalfway = false;
            ResetHaptic(source, .2f);
        }
        float age = now - _buttonStart;
        if (age >= CabinHoldSeconds)
        {
            _buttonNeedsRelease = true;
            ResetHaptic(source, .7f);
            if (switchSound) switchSound.Play();
            if (button == RightingButton) RightTruck();
            else
            {
                SetTransmissionMode(!_manualGears);
                _me.SetPlayerTag(CabinModePreference, _manualGears ? "manual" : "auto");
                if (courseClockStart && courseClockStart.drivingGuide) courseClockStart.drivingGuide.RefreshPreference();
            }
        }
        else if (age >= CabinHoldSeconds * .5f && !_buttonHalfway)
        {
            _buttonHalfway = true;
            ResetHaptic(source, .38f);
        }
    }
    public void ApplyDrivingPreference()
    {
        if (Piloting && IsOwner && Utilities.IsValid(_me)) SetTransmissionMode(_me.GetPlayerTag(CabinModePreference) == "manual");
    }

    private void SetTransmissionMode(bool manual)
    {
        if (_manualGears == manual) return;
        _manualGears = manual;
        if (modeCap) modeCap.localRotation = _modeBind * Quaternion.Euler(0f, 0f, manual ? 180f : 0f);
        if (!IsOwner) return;
        _snapDirty = true;
        _freeCrankSpeed = _shiftWait = 0f;
        _matchForwardGear = true;
        if (manual && body.velocity.sqrMagnitude < .015f) EngageGear(1, false);
    }

    private void ReadGrip(int hand, float value)
    {
        bool pressed = value > gripThreshold;
        if (pressed != _down[hand])
        {
            if (pressed)
            {
                if (Time.time - _lastGrip[hand] < .25f) { _latched[hand] = true; _releases[hand] = 0; }
                _lastGrip[hand] = Time.time;
            }
            else if (++_releases[hand] > 1) _latched[hand] = false;
            _down[hand] = pressed;
        }
        bool holding = pressed || _latched[hand];
        if (holding != _grip[hand]) _me.PlayHapticEventInHand(hand == 0 ? VRC_Pickup.PickupHand.Left : VRC_Pickup.PickupHand.Right, .05f, .222f, 35f);
        _grip[hand] = holding;
    }
    // Called locally on a seat/mode change, never from the per-wheel simulation.
    private void EngageGear(int next, bool manualShift)
    {
        if (next == _gear) return;
        // Capture actual free revs once. The clutch sheds this angular momentum as it couples.
        _freeCrankSpeed = manualShift && _gear == 1 ? _rpm * RedlineRadPerSecond : 0f;
        _gear = next;
        _snapDirty = true;
    }
    private void SampleInput()
    {
        float x = (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow) ? 1f : 0f)
                - (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow) ? 1f : 0f);
        _acceleratorPedal = Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow) ? 1f : 0f;
        _brakePedal = (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) ? 1f : 0f;
        _handbrake = Input.GetKey(KeyCode.Space) ? 1f : 0f;
        // Ease binary keys over a short throw. The physical wheel and stick already supply
        // intermediate positions, so neither needs an additional input ramp.
        float keyRate = (x == 0f || x * _keySteer < 0f ? 1.5f : 1f) / Mathf.Max(.06f, keyboardLockTime);
        _keySteer = Mathf.MoveTowards(_keySteer, x, keyRate * Time.deltaTime);
        float stickY = Input.GetAxisRaw("Oculus_CrossPlatform_SecondaryThumbstickVertical");
        bool up = stickY > .7f, down = stickY < -.7f;
        if (_manualGears)
        {
            if (Input.GetKeyDown(KeyCode.E) || (up && !_stickUp)) EngageGear(Mathf.Min(_gear + 1, _gearSpeeds.Length - 1), true);
            if (Input.GetKeyDown(KeyCode.Q) || (down && !_stickDown)) EngageGear(Mathf.Max(_gear - 1, 0), true);
        }
        _stickUp = up; _stickDown = down;
        if (Input.GetKeyDown(KeyCode.H)) SoundHorn();
        float rightTrigger = Input.GetAxisRaw("Oculus_CrossPlatform_SecondaryIndexTrigger");
        _acceleratorPedal = Mathf.Max(_acceleratorPedal, rightTrigger);
        _brakePedal = Mathf.Max(_brakePedal, Input.GetAxisRaw("Oculus_CrossPlatform_PrimaryIndexTrigger"));
        float cabinTime = Time.unscaledTime;
        if (_lastCabinSample >= 0f && cabinTime - _lastCabinSample > .5f) CancelCabinControls();
        _lastCabinSample = cabinTime;
        int source = Input.GetKey(KeyCode.T) ? 3 : 0;
        int button = source == 3 ? RightingButton : 0;
        bool modeChord = Input.GetKey(KeyCode.JoystickButton9) &&
            Input.GetAxisRaw("Oculus_CrossPlatform_PrimaryThumbstickVertical") < -.7f;
        if (button == 0 && (Input.GetKey(KeyCode.M) || modeChord))
        {
            button = TransmissionButton;
            source = modeChord ? 6 : 5;
        }
        if (_vr)
        {
            if (!Utilities.IsValid(_me) || _me.isSuspended)
            {
                ClearInputs();
                return;
            }
            VRCPlayerApi.TrackingData left = _me.GetTrackingData(VRCPlayerApi.TrackingDataType.LeftHand);
            VRCPlayerApi.TrackingData right = _me.GetTrackingData(VRCPlayerApi.TrackingDataType.RightHand);
            float leftGrip = HandGrip(0), rightGrip = HandGrip(1);
            ReadGrappleSlide(left, leftGrip);
            if (!_slideClaimed && _slidePendingUntil == 0f) ReadLeftGrip(left.position, leftGrip);
            ReadGrip(1, rightGrip);
            int leftButton = _leverHeld || _slideClaimed ? 0 : TouchedButton(left, 1);
            int rightButton = TouchedButton(right, 2);
            if (rightButton != 0 && (_buttonSource == 2 || leftButton == 0)) { button = rightButton; source = 2; }
            else if (leftButton != 0) { button = leftButton; source = 1; }
            HoldCabinButton(button, source, cabinTime);
            if (!stickSteering)
            {
                if (_grip[0] || _grip[1]) _steer = Mathf.Clamp(_keySteer - ReadVRSteering(left, right), -1f, 1f);
                else
                {
                    _wheelHands = 0;
                    _steer = Mathf.MoveTowards(_steer, _keySteer, 3.5f * Time.deltaTime);
                }
                return;
            }
        }
        else
        {
            if (button == 0 && Input.GetMouseButton(0))
            {
                VRCPlayerApi.TrackingData head = _me.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
                if (LookingAtButton(resetMount, head)) button = RightingButton;
                else if (LookingAtButton(modeMount, head)) button = TransmissionButton;
                if (button != 0) source = 4;
            }
            HoldCabinButton(button, source, cabinTime);
        }
        float stick = Input.GetAxisRaw("Oculus_CrossPlatform_SecondaryThumbstickHorizontal");
        _steer = Mathf.Clamp(_keySteer + stick, -1f, 1f);
    }

    private float ReadVRSteering(VRCPlayerApi.TrackingData left, VRCPlayerApi.TrackingData right)
    {
        if (!Utilities.IsValid(_me) || _me.isSuspended || !(_grip[0] || _grip[1]))
        {
            _wheelHands = 0;
            _wheelLastHandDistance = 0f;
            return 0f;
        }

        int hands = (_grip[0] ? 1 : 0) | (_grip[1] ? 2 : 0);
        float limit = Mathf.Max(1f, Mathf.Abs(handWheelDegrees));
        Vector3 axis = Vector3.forward;
        Quaternion controlsInverse = Quaternion.Inverse(controlsRoot ? controlsRoot.rotation : transform.rotation);
        Quaternion leftRotation = Quaternion.identity;
        Quaternion rightRotation = Quaternion.identity;
        Vector3 leftPosition = Vector3.zero;
        Vector3 rightPosition = Vector3.zero;
        if (_grip[0])
        {
            leftRotation = controlsInverse * left.rotation;
            leftPosition = left.position;
        }
        if (_grip[1])
        {
            rightRotation = controlsInverse * right.rotation;
            rightPosition = right.position;
        }

        // Work in the car's frame: car motion and common hand translation must
        // not steer. The directed left-to-right line keeps its sign
        // even when the hands pass 180 degrees or cross over the top of the wheel.
        Vector3 handLine = Vector3.zero;
        float handDistance = 0f;
        if (hands == 3)
        {
            handLine = Vector3.ProjectOnPlane(controlsInverse * (rightPosition - leftPosition), axis);
            handDistance = handLine.magnitude;
        }

        bool sameGrip = hands == _wheelHands && Time.time - _wheelSampleTime <= 0.25f;
        if (!sameGrip)
        {
            _wheelGripInverseL = Quaternion.Inverse(leftRotation);
            _wheelGripInverseR = Quaternion.Inverse(rightRotation);
        }
        // Measure wrist orientation against a fixed grip pose. Summing the axle
        // component of successive 3D rotations would drift after pitch/yaw loops.
        leftRotation = leftRotation * _wheelGripInverseL;
        rightRotation = rightRotation * _wheelGripInverseR;

        if (_wheelHands == 0)
        {
            _wheelAngle = -_steer * limit;
        }
        else if (sameGrip)
        {
            // Blend deltas, not absolute angles, so changing grip spacing cannot
            // recenter the wheel. Ignore the line when nearly coincident/edge-on.
            const float fullDistance = .2f;
            float positionWeight = Mathf.Clamp01((Mathf.Min(handDistance, _wheelLastHandDistance)
                - fullDistance * 0.5f) / (fullDistance * 0.5f));
            float positionDelta = 0f;
            if (positionWeight > 0f)
            {
                positionDelta = Vector3.SignedAngle(_wheelLastHandLine, handLine, axis);
                // A line can flip if the hands pass through each other between
                // samples. Rebase it instead of treating that as half a turn.
                if (Mathf.Abs(positionDelta) > 90f) { positionWeight = 0f; }
            }
            float twistDelta = 0f;
            if (positionWeight < 1f)
            {
                if (_grip[0]) { twistDelta += WheelTwistDelta(_wheelLastRotationL, leftRotation, axis); }
                if (_grip[1]) { twistDelta += WheelTwistDelta(_wheelLastRotationR, rightRotation, axis); }
                twistDelta /= ((_grip[0] ? 1 : 0) + (_grip[1] ? 1 : 0));
            }
            _wheelAngle += Mathf.Lerp(twistDelta, positionDelta, positionWeight);
        }
        // Grip changes and tracking gaps only rebase the samples. Both hands own
        // the same angle, so releasing either hand cannot halve or jump the input.
        // Clamp the accumulator too: reversing at full lock responds immediately.
        _wheelAngle = Mathf.Clamp(_wheelAngle, -limit, limit);
        _wheelHands = hands;
        _wheelLastRotationL = leftRotation;
        _wheelLastRotationR = rightRotation;
        _wheelLastHandLine = handLine;
        _wheelLastHandDistance = handDistance;
        _wheelSampleTime = Time.time;
        return _wheelAngle / limit;
    }

    private float WheelTwistDelta(Quaternion previous, Quaternion current, Vector3 axis)
    {
        // Unwrap the change in twist relative to the grip pose. Quaternion signs
        // and +/-180 wrap are equivalent. A half-turn exactly perpendicular to
        // the axle has no defined twist; ignore that sample instead of flipping.
        float previousAxis = previous.x * axis.x + previous.y * axis.y + previous.z * axis.z;
        float currentAxis = current.x * axis.x + current.y * axis.y + current.z * axis.z;
        if (previousAxis * previousAxis + previous.w * previous.w < 0.000001f ||
            currentAxis * currentAxis + current.w * current.w < 0.000001f) { return 0f; }
        float previousAngle = 2f * Mathf.Atan2(previousAxis, previous.w) * Mathf.Rad2Deg;
        float currentAngle = 2f * Mathf.Atan2(currentAxis, current.w) * Mathf.Rad2Deg;
        float angle = Mathf.DeltaAngle(previousAngle, currentAngle);
        return Mathf.Abs(angle) <= 90f ? angle : 0f;
    }


    // Authoritative physics at the world timestep. A wheel has one massless contact patch.
    // Each wheel has independent rotational inertia. Its unsprung vertical mass is omitted.
    private const float RedlineRadPerSecond = 680f; // about 6,500 rpm
    private const float IdleFraction = .08f;
    private const float SlippingClutchTorque = 200f; // N m at the crank
    private float _driveTorque, _turnAngle, _omega, _gravity;
    private Quaternion _chassisRotation;
    private Vector3 _gravityVector;
    private Vector3 _chassisPosition, _up, _front;
    private void FixedUpdate()
    {
        if (!_ready) return;
        if (!IsOwner) { FollowSnapshots(); return; }
        if (_wreck)
        {
            if (TimeSince(_wreckAt) >= WreckDuration) RespawnAt(RespawnPoint);
            return;
        }
        if (_hookState != Stowed) StepGrapple(Time.fixedDeltaTime);
        if (_inboundCount > 0) StepIncomingTows();
        if (_liveRounds > 0) AdvanceRounds();
        if (_parked)
        {
            if (body.IsSleeping() && (body.position - _parkPosition).sqrMagnitude < .0004f)
            {
                if (Time.time < _nextSupport) return;
                _nextSupport = Time.time + .22f;
                bool moved = false;
                for (int i = 0; i < 4; i++)
                {
                    if (_load[i] <= 0f) continue;
                    Transform support = _supports[i];
                    if (!support || !_surfaces[i] || !_surfaces[i].enabled || !support.gameObject.activeInHierarchy ||
                        (support.TransformPoint(_previousSurfaceLocal[i]) - _previousSurfacePoint[i]).sqrMagnitude > .0004f) moved = true;
                }
                if (!moved) return;
            }
            Wake();
        }
        // Some course voids count the fall, then rely on the vehicle's out-of-world recovery.
        if (body.position.y < -1000f) { RespawnAt(RespawnPoint); return; }
        float dt = Time.fixedDeltaTime;
        Vector3 velocity = body.velocity;
        if (!Sane(velocity, 500f) || !Sane(body.position, 100000f) || !Sane(body.angularVelocity, 150f))
        { RespawnAt(RespawnPoint); return; }
        float speed = velocity.magnitude;
        // The interpolated render Transform can still describe the previous frame during a
        // teleport or a second physics tick. Use the native body pose for every force lever arm.
        _chassisPosition = body.position; _chassisRotation = body.rotation;
        _up = _chassisRotation * Vector3.up; _front = _chassisRotation * Vector3.forward;
        _gravityVector = Physics.gravity; _gravity = _gravityVector.magnitude;
        float forwardSpeed = Vector3.Dot(velocity, _front);
        _turnAngle = SteeringAngle(forwardSpeed, Vector3.Dot(velocity, _chassisRotation * Vector3.right));
        SetRoadAngles(_turnAngle);
        _steeredWheel[0] = Quaternion.AngleAxis(_roadAngle[0], _up) * _front;
        _steeredWheel[1] = Quaternion.AngleAxis(_roadAngle[1], _up) * _front;
        _omega = 2f * Mathf.PI * suspensionHz;
        DriveTorque(dt, forwardSpeed);
        DistributeAxleTorque(dt);
        contactCount = 0;
        float serviceBrakePerSide = .5f * _brake * brakeDecelerationG * body.mass * _gravity;
        for (int i = 0; i < 4; i++)
        {
            float brakeForce = serviceBrakePerSide * (i < 2 ? frontBrakeBias : 1f - frontBrakeBias);
            if (i >= 2 && _handbrake > 0f) brakeForce = Mathf.Max(brakeForce, _handbrake * handbrakeTorque / radii[i]);
            if (!Occupied) brakeForce = Mathf.Max(brakeForce, brakeDecelerationG * _loadShare[i] * body.mass * _gravity);
            SimulateWheel(i, dt, brakeForce);
        }
        // A resting inverted chassis is supported by native body colliders, with all tyre sweeps away
        // from the ground. Let PhysX sleep instead of waking it with imperceptible drag forces.
        if (!body.IsSleeping()) ApplyAir(velocity);
        _accel = Vector3.Lerp(_accel, (velocity - _lastVelocity) / dt, .22f);
        _lastVelocity = velocity;
        _handedVelocity = velocity; _handedSpin = body.angularVelocity;
        // A stationary roof can also sleep through native body contact. Airborne vehicles cannot qualify at an apex.
        bool resting = !Occupied && speed < .09f && body.angularVelocity.sqrMagnitude < .012f &&
                       (contactCount >= 2 || body.IsSleeping());
        _settle = resting ? _settle + dt : 0f;
        if (_settle > 1.25f)
        {
            _parked = true; _parkPosition = body.position; body.Sleep(); _snapDirty = true;
            StopSkids();
        }
    }
    private float SteeringAngle(float forwardSpeed, float side)
    {
        // tan(delta) = wheelbase / radius, and vÂ² / radius is the lateral acceleration.
        // Leave steering for the working front slip angle as well as the geometric turn.
        float lateralBudget = .84f * tyreGrip * _gravity;
        float lockAngle = Mathf.Atan2(_wheelbase * lateralBudget, forwardSpeed * forwardSpeed) * Mathf.Rad2Deg
                          + 6.5f;
        // Countersteer towards the actual direction of travel when the tail steps out.
        // A rear brake turn can also use more lock. Neither changes the chassis directly.
        if (forwardSpeed < 0f) side = -side;
        float drift = Mathf.Max(0f, Mathf.Sign(_steer) * side - .12f * Mathf.Abs(forwardSpeed));
        lockAngle += Mathf.Min(22f, drift * 2.6f) + 6f * _handbrake;
        float rack = _steer * (1f + .25f * (1f - Mathf.Abs(_steer)));
        return rack * Mathf.Min(_centreLock, lockAngle);
    }
    private void SetRoadAngles(float centre)
    {
        // Both wheels turn around a common rear-axle centre at full Ackermann. Partial
        // correction retains the loaded outside front's authority in a fast corner.
        float tangent = Mathf.Tan(centre * Mathf.Deg2Rad);
        float split = AckermannShare * _trackRatio * tangent;
        _roadAngle[0] = Mathf.Atan2(tangent, 1f + split) * Mathf.Rad2Deg;
        _roadAngle[1] = Mathf.Atan2(tangent, 1f - split) * Mathf.Rad2Deg;
    }
    private void AutomaticPedalsAndGears(float dt, float roadSpeed, float axleSpeed)
    {
        // Speeds are signed metres/second along the road. A small band absorbs
        // suspension/solver motion at rest without requiring a second pedal press.
        const float stopped = .10f, pedalDeadzone = .025f;
        bool forward = _acceleratorPedal > pedalDeadzone, reverse = _brakePedal > pedalDeadzone;
        _throttle = _brake = 0f;
        _shiftWait = Mathf.Max(0f, _shiftWait - dt);
        if (reverse)
        {
            if (forward || roadSpeed > stopped || (contactCount == 0 && _gear != 0)) _brake = _brakePedal;
            else
            {
                EngageGear(0, false);
                _throttle = _brakePedal;
                return;
            }
        }
        else if (forward)
        {
            if (roadSpeed < -stopped || (contactCount == 0 && _gear == 0)) _brake = _acceleratorPedal;
            else
            {
                if (_gear == 0) { EngageGear(2, false); _matchForwardGear = true; }
                _throttle = _acceleratorPedal;
            }
        }
        if (_gear == 0) return;

        // Each ratio's road-speed ceiling corresponds to the same crank redline.
        // Part throttle shifts earlier. At full pedal the upshift precedes the .93 limiter.
        float upFraction = Mathf.Lerp(.66f, .92f, _throttle);
        float speed = Mathf.Max(0f, roadSpeed);
        if (_matchForwardGear || _gear == 1)
        {
            int suitable = 2;
            while (suitable < _gearSpeeds.Length - 1 && speed >= upFraction * _gearSpeeds[suitable]) suitable++;
            EngageGear(suitable, false);
            _matchForwardGear = false;
            _shiftWait = .25f;
        }
        if (contactCount == 0 || _shiftWait > 0f) return;
        // A little driven-wheel slip can advance a shift. A spinning or locked
        // tyre cannot walk the gearbox through its ratios independently of travel.
        float shiftSpeed = Mathf.Clamp(axleSpeed, speed, speed * 1.05f + .20f);
        int next = _gear;
        if (_throttle > pedalDeadzone && _gear < _gearSpeeds.Length - 1 && shiftSpeed >= upFraction * _gearSpeeds[_gear]) next++;
        else if (_gear > 2 && speed < Mathf.Lerp(.44f, .76f, _throttle) * _gearSpeeds[_gear - 1]) next--;
        if (next != _gear)
        {
            EngageGear(next, false);
            _shiftWait = .32f;
        }
    }

    private void DriveTorque(float dt, float forwardSpeed)
    {
        float radius = .5f * (radii[2] + radii[3]);
        int wheels = 0;
        float axleSpeed = 0f, patchSpeed = 0f;
        for (int i = 0; i < 4; i++)
        {
            if (!_spinReady[i]) continue;
            axleSpeed += _treadSpeed[i];
            patchSpeed += _load[i] > 0f ? _rollingSpeed[i] : forwardSpeed;
            wheels++;
        }
        axleSpeed = wheels > 0 ? axleSpeed / wheels : forwardSpeed;
        float roadSpeed = wheels > 0 ? patchSpeed / wheels : forwardSpeed;
        if (Piloting)
        {
            if (_manualGears) { _throttle = _acceleratorPedal; _brake = _brakePedal; }
            else AutomaticPedalsAndGears(dt, roadSpeed, axleSpeed);
        }
        float rearSpeed = Mathf.Max(0f, _gear == 0 ? -axleSpeed : axleSpeed);
        float top = _gearSpeeds[_gear];
        // In gear the axle sets RPM while the clutch is engaged. During a slipping
        // launch the crank can run faster. Neutral lets the driver rev freely.
        float target = _gear == 1 ? _throttle : Mathf.Clamp01(Mathf.Max(rearSpeed / top, _freeCrankSpeed / RedlineRadPerSecond));
        _rpm = Mathf.MoveTowards(_rpm, Occupied ? Mathf.Max(IdleFraction, target) : 0f, dt * (target > _rpm ? 3.4f : 1.5f));
        _driveTorque = 0f;
        if (!Piloting || _gear == 1 || _fuel <= 0f) return;

        // The ratios put each gear's road-speed limit at the same crank redline.
        // Torque builds from idle, plateaus in the midrange, then falls as P / omega.
        float ratio = RedlineRadPerSecond * radius / top;
        float coupledSpeed = (rearSpeed / top) * RedlineRadPerSecond;
        float crankSpeed = Mathf.Max(coupledSpeed, _freeCrankSpeed);
        float revFraction = crankSpeed / RedlineRadPerSecond;
        float filling = Mathf.SmoothStep(.56f, 1f, Mathf.InverseLerp(IdleFraction, .50f, revFraction));
        float engineTorque = filling * enginePowerKW * 1000f / Mathf.Max(.84f * RedlineRadPerSecond, crankSpeed);
        float axleTorque = _throttle * Mathf.Min(firstGearTorque, engineTorque * ratio);
        float limiter = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.93f * top, top, rearSpeed));
        axleTorque *= limiter;

        // During a neutral drop the slipping clutch transmits the flywheel's finite
        // angular momentum I * deltaOmega (N m s). Its holding torque limits the rate.
        // Once shaft speeds match there is no further stored torque.
        float lockSpeed = Mathf.Max(coupledSpeed, IdleFraction * RedlineRadPerSecond); // clutch unloads at idle
        if (_freeCrankSpeed > 0f && flywheelInertia > 0f)
        {
            float motor = axleTorque / ratio;
            float excessSpeed = Mathf.Max(0f, _freeCrankSpeed - lockSpeed);
            float transmitted = Mathf.Min(SlippingClutchTorque, motor + flywheelInertia * excessSpeed / dt);
            _freeCrankSpeed = Mathf.Min(RedlineRadPerSecond, _freeCrankSpeed + (motor - transmitted) * dt / flywheelInertia);
            axleTorque = transmitted * ratio;
            // A spinning wheel can briefly outrun the slipping clutch. Preserve the
            // remaining flywheel momentum until the rolling vehicle catches the crank.
            if (_gear == 0) roadSpeed = -roadSpeed;
            if (_freeCrankSpeed <= Mathf.Max(IdleFraction * RedlineRadPerSecond, roadSpeed * ratio / radius) + .01f)
                _freeCrankSpeed = 0f;
        }
        // The power map gives net driving torque. On a closed throttle or fuel cut, engine
        // friction takes torque out of the coupled axle. The clutch unloads at idle.
        float overrun = Mathf.InverseLerp(IdleFraction, 1f, coupledSpeed / RedlineRadPerSecond);
        float fuelCut = 1f - Mathf.Min(1f, 8f * _throttle) * limiter;
        float dragTorque = .12f * enginePowerKW * 1000f / RedlineRadPerSecond;
        axleTorque -= fuelCut * overrun * dragTorque * ratio;
        _driveTorque = _gear == 0 ? -axleTorque : axleTorque;
        _fuel = Mathf.Max(0f, _fuel - dt * (0.16f + 1.84f * _throttle));
    }
    private void DistributeAxleTorque(float dt)
    {
        // Thunder drives all four equal-radius tyres. A rear-biased fixed split keeps
        // the front axle available to steer under power. Each axle retains the implicit LSD.
        for (int axle = 0; axle < 2; axle++)
        {
            int l = 2 * axle, r = l + 1;
            float share = axle == 0 ? .42f : .58f;
            float half = .5f * share * _driveTorque, transfer = 0f;
            if (_spinReady[l] && _spinReady[r])
            {
                float delta = _treadSpeed[r] / radii[r] - _treadSpeed[l] / radii[l];
                float maximum = .5f * share * firstGearTorque * differentialBias;
                transfer = Mathf.Clamp(18f * delta / (1f + 18f * dt * _rearInverseInertia), -maximum, maximum);
            }
            _driveAtTread[l] = (half + transfer) / radii[l];
            _driveAtTread[r] = (half - transfer) / radii[r];
        }
    }
    private void LoseWheel(int i)
    {
        _load[i] = _skid[i] = _sliding[i] = _lateralSlip[i] = 0f; _lastContactLength[i] = extension; _hubTravel[i] = extension; _surfaces[i] = null; _supports[i] = null;
    }
    private void InvalidateContacts()
    {
        contactCount = 0;
        for (int i = 0; i < 4; i++) { LoseWheel(i); _spinReady[i] = false; _treadSpeed[i] = _rollingSpeed[i] = 0f; }
        _lastVelocity = body.velocity; _accel = Vector3.zero;
    }
    private void FreeWheel(int i, float dt, float wheelBrake)
    {
        _skid[i] = _sliding[i] = 0f;
        if (!_spinReady[i])
        {
            _treadSpeed[i] = Vector3.Dot(_lastVelocity, _front);
            _spinReady[i] = true;
        }
        float step = dt / (i < 2 ? FrontRotatingMass : RearRotatingMass);
        _treadSpeed[i] = Mathf.MoveTowards(_treadSpeed[i] + _driveAtTread[i] * step, 0f, wheelBrake * step);
    }
    private bool FindWheelContact(int i, Vector3 axle, out RaycastHit hit, out float length)
    {
        Vector3 mount = _chassisPosition + _chassisRotation * mounts[i];
        float radius = radii[i];
        // The tread is centred on the spin pivot at all four hubs. Use the
        // shoulder-to-shoulder contact band when the full-radius sweep meets a ledge.
        const float halfWidth = .170f;
        length = extension;
        hit = new RaycastHit();
        float sole = radius;
        for (int pass = 0; pass < 2; pass++)
        {
            // Initial overlaps have no usable contact point. Start the narrow retry higher
            // to recover from bottoming. Native hull colliders resolve deeper penetration.
            float headroom = pass == 0 ? .12f : .12f + radius;
            Vector3 origin = mount + _up * (headroom + sole);
            int n = Physics.SphereCastNonAlloc(origin, sole, -_up, _hits, headroom + radius + extension,
                                               roadLayers, QueryTriggerInteraction.Ignore);
            float rejected = extension;
            for (int j = 0; j < n; j++)
            {
                RaycastHit candidate = _hits[j];
                if (candidate.rigidbody == body) continue;
                if (candidate.distance <= .00001f) { rejected = -float.MaxValue; continue; }
                if (Vector3.Dot(candidate.normal, _up) < .42f) continue;
                float at = candidate.distance - headroom - radius;
                if (at >= length) continue;
                if (pass == 0 && Mathf.Abs(Vector3.Dot(candidate.point - mount, axle)) > halfWidth)
                {
                    rejected = Mathf.Min(rejected, at);
                    continue;
                }
                length = at; hit = candidate;
            }
            if (rejected >= length) break;
            sole = halfWidth;
        }
        return length < extension;
    }
    private void SimulateWheel(int i, float dt, float wheelBrake)
    {
        Vector3 heading = i < 2 ? _steeredWheel[i] : _front;
        Vector3 axle = Vector3.Cross(_up, heading);
        RaycastHit hit;
        float length;
        if (!FindWheelContact(i, axle, out hit, out length))
        {
            LoseWheel(i);
            FreeWheel(i, dt, wheelBrake);
            return;
        }
        Vector3 point = hit.point, normal = hit.normal;
        float cosine = Vector3.Dot(normal, _up);
        Collider surface = hit.collider;
        Transform support = surface.transform;
        Vector3 surfaceVelocity = Vector3.zero;
        Rigidbody other = hit.rigidbody;
        bool same = _surfaces[i] == surface;
        // Aztec's original Thunder reads the final digit of the contacted collider on a surface change.
        int surfaceShift = i * 4;
        if (!same)
        {
            string surfaceName = surface.gameObject.name;
            int digit = surfaceName.Length > 0 ? surfaceName[surfaceName.Length - 1] - '0' : 0;
            int kind = digit >= 0 && digit <= 9 ? digit : 0;
            _surfaceTypes = (_surfaceTypes & ~(15 << surfaceShift)) | (kind << surfaceShift);
        }
        int material = (_surfaceTypes >> surfaceShift) & 15;
        // PhysX reports the velocity at this exact patch, including the angular
        // motion of kinematic roads driven by MoveRotation.
        if (other) surfaceVelocity = other.GetPointVelocity(point);
        else if (same)
        {
            // Older animated scenery without a body only supplies successive poses.
            Vector3 displacement = support.TransformPoint(_previousSurfaceLocal[i]) - _previousSurfacePoint[i];
            if (displacement.sqrMagnitude < 2.25f) surfaceVelocity = displacement / dt;
        }
        bool wasSupported = _load[i] > 0f;
        _supports[i] = support; _surfaces[i] = surface;
        _previousSurfaceLocal[i] = support.InverseTransformPoint(point); _previousSurfacePoint[i] = point;
        Vector3 relative = body.GetPointVelocity(point) - surfaceVelocity;
        float sprungMass = _loadShare[i] * body.mass;
        float compression = extension - length;
        // k = m*w^2 [N/m]. The long ride spring lets the outside wheels take a set in
        // corners. A quadratic bump rubber progressively supports the last part of the stroke.
        float designWeight = sprungMass * _gravity;
        const float bumpStiffness = 11.5f;
        float stroke = Mathf.Min(compression, extension + .06f);
        float bump = Mathf.Max(0f, stroke / extension - .59f);
        float spring = sprungMass * _omega * _omega * (stroke + extension * bumpStiffness * bump * bump);
        float shaftSpeed = -Vector3.Dot(relative, normal) / cosine;
        // The sweep normal rotates as the tread rolls around an edge. Its current
        // slope only applies to part of this tick. On a continuous plane, including
        // a pitched landing, the full relative point velocity is the shaft velocity.
        if (wasSupported && shaftSpeed > 0f && cosine < .999f &&
            Vector3.Dot(_lastContactNormal[i], normal) < .99995f)
        {
            float measured = Mathf.Max(0f, (_lastContactLength[i] - length) / dt);
            float vertical = Mathf.Max(0f, -Vector3.Dot(relative, _up));
            float arcRise = radii[i] * (1f - cosine);
            shaftSpeed = Mathf.Min(shaftSpeed, Mathf.Min(measured, vertical + arcRise / dt));
        }
        _lastContactLength[i] = length;
        _lastContactNormal[i] = normal;
        // The compression valve opens on sharp hits. Force still rises with shaft speed,
        // while rebound follows the spring rate as the loaded bump stop releases.
        float dampingSpeed;
        if (shaftSpeed >= 0f)
            dampingSpeed = dampingRatio * (shaftSpeed - .5f * Mathf.Max(0f, shaftSpeed - 1.05f));
        else
            dampingSpeed = reboundDampingRatio * Mathf.Sqrt(1f + 2f * bumpStiffness * bump) * shaftSpeed;
        float damping = 2f * sprungMass * _omega * dampingSpeed;
        float load = Mathf.Clamp((spring + damping) / cosine, 0f, 10f * designWeight);
        _load[i] = load; _hubTravel[i] = Mathf.Clamp(length, 0f, extension);
        if (load <= 0f) { _lateralSlip[i] = 0f; FreeWheel(i, dt, wheelBrake); return; }
        contactCount++;

        // The tyre rolls in its wheel plane. Its intersection with the surface is
        // the contact tangent even when an oblique bank pitches one wheel first.
        // The strut-facing contact test keeps axle and normal safely nonparallel.
        Vector3 along = Vector3.Cross(axle, normal).normalized;
        Vector3 across = Vector3.Cross(normal, along);
        float u = Vector3.Dot(relative, along), v = Vector3.Dot(relative, across);
        _rollingSpeed[i] = u;
        if (!_spinReady[i]) { _treadSpeed[i] = u; _spinReady[i] = true; }
        float limit = tyreGrip * load;
        if (material == 1)
        {
            limit *= .85f;
            _treadSpeed[i] /= 1f + .0187f * dt;
        }
        else if (material == 2) limit *= .2f;
        float brake = i < 2 ? _brake : Mathf.Max(_brake, _handbrake);
        float hold = Mathf.Max(brake, Occupied ? 0f : 1f);
        float stopTime = Mathf.Max(dt, .045f);
        // Force demand opposes patch slip. At tiny velocities the mass/time cap prevents a brake
        // impulse from reversing a wheel. Static friction counters projected gravity at a held stop.
        float gravAlong = Vector3.Dot(_gravityVector, along);
        float gravAcross = Vector3.Dot(_gravityVector, across);
        float quiet = Mathf.Clamp01(1f - Mathf.Abs(u) / .45f);
        float rolling = .018f * load;
        float brakeLimit = rolling + wheelBrake;
        float drive = _driveAtTread[i];
        float wheelMass = i < 2 ? FrontRotatingMass : RearRotatingMass;
        float brakeDemand = sprungMass * (u / stopTime + gravAlong * quiet * hold) + wheelMass * _treadSpeed[i] / stopTime + drive;
        float signedBrake = Mathf.Clamp(brakeDemand, -brakeLimit, brakeLimit);
        float absU = Mathf.Abs(u);
        float treadSlip = _treadSpeed[i] - u; // m/s, signed in the steered contact frame
        // Fx = longitudinal stiffness * slip ratio. Solve for the end-of-step slip
        // including tyre reaction and chassis acceleration. Near rest use the rolling
        // constraint directly, so a change of direction does not divide by road speed.
        const float longitudinalStiffness = 29f; // d(Fx/Fz) per unit slip
        float slipSpeed = Mathf.Max(0f, absU - 1f);
        float compliance = wheelMass * slipSpeed / (dt * longitudinalStiffness * load);
        float fx = (drive - signedBrake + wheelMass * treadSlip / dt) / (1f + wheelMass / sprungMass + compliance);
        float stiffness = i < 2 ? 14.5f : 15.5f; // cornering stiffness / normal load, per radian
        float lateralGain = Mathf.Min(stiffness * load / Mathf.Max(1f, absU), sprungMass / Mathf.Max(2f * dt, .035f));
        // The sidewall takes up lateral load over a short rolling distance. Unload
        // immediately as slip falls or reverses, and keep parking grip at walking speed.
        float previousSlip = _lateralSlip[i];
        if (previousSlip * v < 0f) previousSlip = 0f;
        float slip = v;
        if (absU > 1f && Mathf.Abs(v) > Mathf.Abs(previousSlip))
        {
            float distance = absU * dt;
            float relaxationLength = .9f * radii[i] * Mathf.Clamp01((absU - 1f) / 3f);
            slip = Mathf.Lerp(previousSlip, v, distance / (distance + relaxationLength));
        }
        _lateralSlip[i] = slip;
        float fy = -slip * lateralGain - sprungMass * gravAcross * quiet * Mathf.Clamp01(1f - Mathf.Abs(v));
        // A single friction ellipse allocates the available load to BOTH tyre directions.
        // Lateral capacity rises sublinearly with load. This lets the outside tyre
        // scrub before a sharp turn trips the chassis over its contact patch.
        float excessLoad = Mathf.Max(0f, load / Mathf.Max(.001f, designWeight) - 1f);
        float latRatio = Mathf.Max(.68f, 1f / (1f + (i < 2 ? .36f : 0.24f) * excessLoad));
        if (i >= 2 && _handbrake > 0f && handbrakeSlide > 0f)
        {
            float lockFraction = Mathf.Clamp01((absU - Mathf.Sign(u) * _treadSpeed[i]) / Mathf.Max(2f, absU));
            latRatio *= 1f - handbrakeSlide * _handbrake * lockFraction;
        }
        // Combined tread sliding reduces peak grip gently over a short rolling distance.
        float reference = Mathf.Max(3f, Mathf.Max(absU, Mathf.Abs(_treadSpeed[i])));
        float slipSquared = v * v + treadSlip * treadSlip;
        float referenceSquared = reference * reference;
        if (slipSquared > .0324f * referenceSquared || _sliding[i] > .0001f)
        {
            // Loss begins at 18% slip and reaches 12% at 58% slip.
            float fraction = Mathf.InverseLerp(.0324f, .3364f, slipSquared / referenceSquared);
            float target = Mathf.SmoothStep(0f, 1f, fraction);
            float distance = reference * dt;
            _sliding[i] += (target - _sliding[i]) * (distance / (.42f + distance));
            limit *= 1f - .12f * _sliding[i];
        }
        float wanted = Mathf.Sqrt(fx * fx + fy * fy / Mathf.Max(.0025f, latRatio * latRatio));
        // Linear adhesion through ordinary driving, then a smooth shoulder into the
        // friction ellipse. The slope is one at the join and reaches zero at full grip.
        float demand = wanted / Mathf.Max(.001f, limit);
        float scale = 1f;
        if (demand > .78f)
        {
            float shoulder = Mathf.Max(0f, 1.22f - demand);
            float delivered = 1f - shoulder * shoulder / .88f;
            scale = delivered / demand;
        }
        Vector3 force = normal * load + (along * fx + across * fy) * scale;
        body.AddForceAtPosition(force, point, ForceMode.Force);
        if (other && !other.isKinematic) other.AddForceAtPosition(-force, point, ForceMode.Force);
        // Reaction torque = -Fx*r. Solve the brake against the residual rotation
        // so a held pad can lock a wheel but cannot spin it backwards.
        float freeTread = _treadSpeed[i] + (drive - fx * scale) * dt / wheelMass;
        _treadSpeed[i] = Mathf.MoveTowards(freeTread, 0f, brakeLimit * dt / wheelMass);
        float sideScrub = Mathf.Abs(v) - .145f * absU;
        float spinScrub = Mathf.Abs(_treadSpeed[i] - u) - .085f * absU;
        float rubbing = Mathf.Max(sideScrub, spinScrub);
        float severity = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.65f, 4.2f, rubbing));
        float loadWeight = Mathf.Clamp01(load / (.60f * designWeight));
        severity *= loadWeight * Mathf.Clamp01(demand * scale / .76f);
        _skid[i] += (severity - _skid[i]) * (dt / (dt + (severity > _skid[i] ? .12f : .17f)));
    }
    private void ApplyAir(Vector3 velocity)
    {
        // Air-relative speed in m/s. Cd*A is m^2. Drag always removes energy relative to the air.
        Vector3 air = velocity - windVelocity;
        float squared = air.sqrMagnitude;
        if (squared < .0001f) return;
        float speed = Mathf.Sqrt(squared);
        Vector3 force = -.5f * airDensity * dragArea * speed * air;
        // Symmetric underslung foil, effective area Cl*A. Dynamic pressure uses only fore/aft
        // velocity. Lift is perpendicular to flow, zero for crossflow, and applied at the mass centre.
        float axial = Vector3.Dot(air, _front);
        Vector3 liftDirection = -_up + air * (Vector3.Dot(_up, air) / squared);
        force += .5f * airDensity * downforceArea * axial * axial * liftDirection;
        body.AddForce(force, ForceMode.Force);
    }
    private void Wake()
    {
        _settle = 0f;
        if (!IsOwner || !body || _wreck) return;
        if (_parked) { _parked = false; _restDrawn = false; _snapDirty = true; InvalidateContacts(); }
        body.WakeUp();
    }


    // Networking. Manual snapshots are the only movement stream. Millisecond differences below
    // wrap naturally across the signed server clock boundary (all sample intervals are short).
    private float TimeSince(int stamp) { return (Networking.GetServerTimeInMilliseconds() - stamp) * .001f; }
    private bool _hasPeers;
    private float _requestAt;
    private void Publish()
    {
        if (!_hasPeers || Time.time < _nextSend || ((_parked || _wreck) && !_snapDirty)) return;
        if ((_sentPending && Time.time - _requestAt < 1.4f) || Networking.IsClogged) return;
        _sentPending = true; _requestAt = Time.time; _nextSend = Time.time + snapshotInterval;
        if (collectNetworkCounters) serializationsRequested++;
        RequestSerialization();
    }
    public override void OnPreSerialization()
    {
        if (!_ready || !IsOwner || !Utilities.IsValid(_me)) return;
        netTime = Networking.GetServerTimeInMilliseconds(); netWriter = _me.playerId; netEpoch = _epoch;
        netPosition = body.position; netRotation = body.rotation;
        netVelocity = _parked || _wreck ? Vector3.zero : body.velocity;
        netSpin = _parked || _wreck ? Vector3.zero : body.angularVelocity;
        WriteEquipment();
        // Eight gear values leave five bits for a persistent respawn revision.
        // Passengers can distinguish a pad teleport from a handoff or a righting manoeuvre.
        netDriver = _driver; netGear = (byte)((_respawnRevision << 3) | _gear); netMark = _mark;
        netPower = (byte)Mathf.RoundToInt(255f * _rpm);
        // Cockpit wheel and physical centre rack need different angles during a slide.
        int handWheel = Mathf.RoundToInt(127f * _steer) + 128;
        int rack = Mathf.RoundToInt(127f * _turnAngle / steeringDegrees) + 128;
        netSteer = (ushort)(handWheel | (rack << 8));
        netFlags = (byte)((_parked ? 1 : 0) | (_wreck ? 2 : 0) | (contactCount > 0 ? 4 : 0) | (_brake > .05f ? 8 : 0) | (_handbrake > .05f ? 16 : 0)
            | (_pressedButton == RightingButton ? 32 : 0) | (_manualGears ? 64 : 0) | (_pressedButton == TransmissionButton ? 128 : 0));
        // One byte per wheel records the hub position through its full stroke.
        int travel = 0, tyres = 0, treads = 0;
        for (int i = 0; i < 4; i++)
        {
            int shift = 8 * i;
            travel |= Mathf.RoundToInt(255f * Mathf.Clamp01(_hubTravel[i] / extension)) << shift;
            // Each nibble is 0 in air or 1..15 for loaded tread from silent to full skid.
            int slip = !_wreck && _load[i] > 0f ? 1 + (_parked ? 0 : Mathf.RoundToInt(14f * _skid[i])) : 0;
            tyres |= slip << (4 * i);
            int speed = _parked || _wreck ? 0 : Mathf.Clamp(Mathf.RoundToInt(_treadSpeed[i] * 1.6f), -127, 127);
            treads |= (speed + 128) << shift;
        }
        netWheelTravel = travel; netTyreSlip = (ushort)tyres; netTread = treads;
        netWreckTime = _wreckAt;
        netHealth = (ushort)Mathf.RoundToInt(_health * 10f);
        netFuel = (ushort)Mathf.RoundToInt(_fuel * 10f);
        PackSnapshot();
        _snapDirty = false;
    }
    // One native integer array avoids a per-field wire header for every flag and small resource.
    // Preserve full signed player IDs, server clocks and generations, including millisecond wrap.
    private void PackSnapshot()
    {
        netState[0] = netTime; netState[1] = netWriter; netState[2] = netEpoch; netState[3] = netDriver;
        netState[4] = netWreckTime; netState[5] = netWheelTravel; netState[6] = netTread;
        netState[7] = netFuel | (netHealth << 16);
        netState[8] = netSteer | (netTyreSlip << 16);
        netState[9] = netGear | (netFlags << 8) | (netPower << 16) | (netEquipment << 24);
        netState[10] = (netMark & 65535) | (netAnchorSlot << 16);
        netState[11] = netLease; netState[12] = netGunner; netState[13] = netGunAim; netState[14] = netHookAim;
        netState[15] = netHookStamp; netState[16] = netAmmo | (netCableLength << 16);
        netState[17] = netCooldown; netState[18] = (netCooldownSlot & 65535) | (_surfaceTypes << 16);
    }
    private void UnpackSnapshot()
    {
        netTime = netState[0]; netWriter = netState[1]; netEpoch = netState[2]; netDriver = netState[3];
        netWreckTime = netState[4]; netWheelTravel = netState[5]; netTread = netState[6];
        netFuel = (ushort)(netState[7] & 65535); netHealth = (ushort)((netState[7] >> 16) & 65535);
        netSteer = (ushort)(netState[8] & 65535); netTyreSlip = (ushort)((netState[8] >> 16) & 65535);
        netGear = (byte)(netState[9] & 255); netFlags = (byte)((netState[9] >> 8) & 255);
        netPower = (byte)((netState[9] >> 16) & 255); netEquipment = (byte)((netState[9] >> 24) & 255);
        netMark = (short)((netState[10] << 16) >> 16); netAnchorSlot = (short)(netState[10] >> 16);
        netLease = netState[11]; netGunner = netState[12]; netGunAim = netState[13]; netHookAim = netState[14];
        netHookStamp = netState[15]; netAmmo = (ushort)(netState[16] & 65535); netCableLength = (ushort)((netState[16] >> 16) & 65535);
        netCooldown = netState[17]; netCooldownSlot = (short)((netState[18] << 16) >> 16);
        _surfaceTypes = (netState[18] >> 16) & 65535;
    }
    public override void OnPostSerialization(SerializationResult result)
    {
        _sentPending = false;
        if (!result.success) { _snapDirty = true; _nextSend = Time.time + .16f; }
        else if (collectNetworkCounters) { serializationsSent++; lastSerializedBytes = result.byteCount; serializedBytes += result.byteCount; }
    }
    public override void OnPlayerJoined(VRCPlayerApi player)
    {
        _hasPeers = VRCPlayerApi.GetPlayerCount() > 1;
        SeatFitJoined(player);
        if (IsOwner) { _sentPending = false; _snapDirty = true; }
    }
    private bool Sane(Vector3 v, float maximum) { return v.sqrMagnitude <= maximum * maximum; }
    public override void OnDeserialization()
    {
        if (!_ready || IsOwner || netState == null || netState.Length != 19) return;
        UnpackSnapshot();
        VRCPlayerApi owner = Networking.GetOwner(gameObject);
        if (!Utilities.IsValid(owner) || netWriter != owner.playerId || !Sane(netPosition, 100000f) ||
            !Sane(netVelocity, 500f) || !Sane(netSpin, 150f)) return;
        float q = Quaternion.Dot(netRotation, netRotation);
        if (!(q > .95f && q < 1.05f)) return;
        // Pose history is discarded on hide/handoff. Keep an independent ordering
        // fence so replaying an obsolete generation cannot restore old equipment or chassis state.
        int stampAdvance = netTime - _lastPacketTime;
        if (_acceptedPacket && netWriter == _lastPacketWriter &&
            (netEpoch - _lastPacketEpoch < 0 || (netEpoch == _lastPacketEpoch && (stampAdvance < 0 || (stampAdvance == 0 && _history > 0))))) return;
        int respawnRevision = netGear >> 3;
        _respawnRevision = respawnRevision;
        _acceptedPacket = true;
        _lastPacketTime = netTime; _lastPacketEpoch = netEpoch; _lastPacketWriter = netWriter;
        bool discontinuity = _history == 0 || netWriter != _writer || netEpoch != _epoch;
        bool newWreck = (netFlags & 2) != 0;
        bool wreckChanged = newWreck != _wreck;
        if (!newWreck && _wreck) instruments.SetBool("dead", false);
        _wreck = newWreck; _wreckAt = netWreckTime;
        if (wreckChanged) SetCabin();
        _parked = (netFlags & 1) != 0;
        SetDriver(netDriver);
        ReadEquipment(netTime, !discontinuity && !newWreck);
        _gear = Mathf.Min(netGear & 7, _gearSpeeds.Length - 1);
        _steer = ((netSteer & 255) - 128) / 127f; _rpm = netPower / 255f;
        _throttle = (netEquipment >> 5) / 7f; _brake = (netFlags & 8) != 0 ? 1f : 0f; _handbrake = (netFlags & 16) != 0 ? 1f : 0f;
        SetTransmissionMode((netFlags & 64) != 0);
        ShowPressedButton((netFlags & 32) != 0 ? RightingButton : (netFlags & 128) != 0 ? TransmissionButton : 0);

        _fuel = netFuel * .1f; _health = netHealth * .1f;
        PresentHullDamage(_wreck ? 1000f : _health);
        // Display the same horizontal G measurement from velocity history on observers.
        // Never differentiate across a teleport, handoff or long packet gap.
        int sampleMs = netTime - _stamps[_head];
        if (discontinuity || _parked || sampleMs <= 0 || sampleMs > 300) _accel = Vector3.zero;
        else _accel = Vector3.Lerp(_accel, (netVelocity - _velocities[_head]) * (1000f / sampleMs),
            Mathf.Clamp01(sampleMs * .009f));
        _epoch = netEpoch; _writer = netWriter;
        _mark = netMark;
        RespawnPoint = courseMarks != null && _mark >= 0 && _mark < courseMarks.Length ? courseMarks[_mark] : null;
        if (discontinuity)
        {
            _history = 0; body.position = netPosition; body.rotation = netRotation;
            _remoteOffset = Vector3.zero; _remoteTurn = Quaternion.identity;
        }
        else if (!_parked && netTime - _stamps[_head] > 240)
        {
            // Reconnect to a delayed stream without jumping from the end of capped extrapolation.
            // For an actual respawn the epoch branch above snaps immediately.
            Vector3 projected = netPosition - netVelocity * Mathf.Clamp(interpolationDelay - TimeSince(netTime), 0f, interpolationDelay);
            _remoteOffset = Vector3.ClampMagnitude(body.position - projected, 8f);
            _remoteTurn = body.rotation * Quaternion.Inverse(netRotation);
        }
        // The buggy effects simulate in world space. Start them at the received wreck pose.
        if (newWreck && wreckChanged) ShowWreck(netWreckTime);
        _head = (_head + 1) % 4;
        _positions[_head] = netPosition; _rotations[_head] = netRotation; _velocities[_head] = netVelocity;
        _wheelFrames[_head] = new Vector4(netWheelTravel & 255, (netWheelTravel >> 8) & 255,
            (netWheelTravel >> 16) & 255, (netWheelTravel >> 24) & 255) * (extension / 255f);
        Vector4 skid = Vector4.zero, tread = Vector4.zero;
        int contactMask = 0;
        for (int i = 0; i < 4; i++)
        {
            int sample = (netTyreSlip >> (4 * i)) & 15;
            if (sample != 0) contactMask |= 1 << i;
            skid[i] = Mathf.Max(0, sample - 1) / 14f;
            tread[i] = (((netTread >> (8 * i)) & 255) - 128) * .625f;
        }
        _skidFrames[_head] = skid; _treadFrames[_head] = tread; _contactMasks[_head] = contactMask;
        _rackFrames[_head] = (((netSteer >> 8) & 255) - 128) * (steeringDegrees / 127f);
        if (discontinuity)
        {
            _remoteWheelTravel = _wheelFrames[_head]; _remoteTread = tread;
            _remoteSkid = skid; SetRemoteContacts(contactMask); SetRoadAngles(_rackFrames[_head]);
        }
        if (_parked) _restDrawn = false;
        _spins[_head] = netSpin; _stamps[_head] = netTime; _history = Mathf.Min(4, _history + 1);
        _handedVelocity = netVelocity; _handedSpin = netSpin; _remoteSettled = false;
    }
    private void SetRemoteContacts(int mask)
    {
        _remoteContactMask = mask;
        contactCount = (mask & 1) + ((mask >> 1) & 1) + ((mask >> 2) & 1) + ((mask >> 3) & 1);
    }
    private Vector3 _remoteOffset;
    private Quaternion _remoteTurn = Quaternion.identity;
    private bool _remoteSettled;
    private void FollowSnapshots()
    {
        if (_history == 0 || _remoteSettled) return;
        int target = Networking.GetServerTimeInMilliseconds() - Mathf.RoundToInt(interpolationDelay * 1000f);
        int newer = _head;
        Vector3 position = _positions[newer]; Quaternion rotation = _rotations[newer];
        Vector4 wheelTravel = _wheelFrames[newer], tread = _treadFrames[newer], skid = _skidFrames[newer];
        float rack = _rackFrames[newer];
        int contactMask = _contactMasks[newer];
        float extra = Mathf.Clamp((target - _stamps[newer]) * .001f, 0f, .16f);
        if (target - _stamps[newer] >= 0)
        {
            position += _velocities[newer] * extra;
            skid *= 1f - Mathf.InverseLerp(160f, 420f, target - _stamps[newer]);
            Vector3 spin = _spins[newer];
            if (spin.sqrMagnitude > .0001f) rotation = Quaternion.AngleAxis(spin.magnitude * extra * Mathf.Rad2Deg, spin.normalized) * rotation;
            if (_parked || _wreck) { _remoteSettled = true; _remoteOffset = Vector3.zero; _remoteTurn = Quaternion.identity; }
        }
        else
        {
            for (int i = 1; i < _history; i++)
            {
                int older = (newer + 3) % 4;
                float f = Mathf.Clamp01((float)(target - _stamps[older]) / Mathf.Max(1, _stamps[newer] - _stamps[older]));
                position = Vector3.Lerp(_positions[older], _positions[newer], f);
                rotation = Quaternion.Slerp(_rotations[older], _rotations[newer], f);
                wheelTravel = Vector4.Lerp(_wheelFrames[older], _wheelFrames[newer], f);
                tread = Vector4.Lerp(_treadFrames[older], _treadFrames[newer], f);
                skid = Vector4.Lerp(_skidFrames[older], _skidFrames[newer], f);
                rack = Mathf.Lerp(_rackFrames[older], _rackFrames[newer], f);
                contactMask = _contactMasks[f < .5f ? older : newer];
                if (target - _stamps[older] >= 0) break;
                newer = older;
            }
        }
        _remoteWheelTravel = wheelTravel; _remoteTread = tread;
        SetRemoteContacts(contactMask); _remoteSkid = skid; SetRoadAngles(rack);
        float decay = Mathf.Exp(-14f * Time.fixedDeltaTime);
        _remoteOffset *= decay; _remoteTurn = Quaternion.Slerp(Quaternion.identity, _remoteTurn, decay);
        body.MovePosition(position + _remoteOffset); body.MoveRotation(_remoteTurn * rotation);
    }

    // World interactions, collisions and discontinuous movement
    private void OnCollisionEnter(Collision hit)
    {
        if (!_ready || !IsOwner || _wreck) return;
        Wake();
        if (Time.time < _lastImpact || hit.impulse.sqrMagnitude < .0001f) return;
        Rigidbody other = hit.rigidbody;
        float speed = 0f;
        for (int i = 0; i < hit.contactCount; i++)
        {
            ContactPoint contact = hit.GetContact(i);
            if (contact.separation > .025f) continue;
            // On this chassis callback the normal points into the chassis, and the
            // reported relative linear velocity is positive along it during approach.
            Vector3 closing = hit.relativeVelocity;
            if (other && other.isKinematic)
            {
                // The centre of a rotating road can be stationary while its rim is moving.
                // Use our incoming velocity from FixedUpdate, before the collision impulse.
                closing = other.GetPointVelocity(contact.point) - _handedVelocity
                    - Vector3.Cross(_handedSpin, contact.point - body.worldCenterOfMass);
            }
            speed = Mathf.Max(speed, Vector3.Dot(closing, contact.normal));
        }
        if (speed > 1f)
        {
            _lastImpact = Time.time + .25f;
            if (speed >= 2f)
            {
                // Quarter-metres/second gives all listeners the same impact and gain in one byte.
                byte impactSpeed = (byte)Mathf.FloorToInt(Mathf.Min(255f, speed * 4f));
                SendCustomNetworkEvent(NetworkEventTarget.All, nameof(ImpactSound), impactSpeed);
            }
            if (speed > 10f && !Unavailable)
            {
                float damage = 1000f * Mathf.InverseLerp(10f, 100f, speed);
                ApplyDamage(damage);
            }
        }
    }
    [NetworkCallable] public void ImpactSound(byte impactSpeed)
    {
        if (impactSpeed < 8) return;
        float closingSpeed = impactSpeed * .25f;
        AudioSource sound = closingSpeed >= 25f ? bigCrash : closingSpeed >= 8f ? mediumCrash : smallCrash;
        if (!sound || !sound.clip) return;
        float strength = Mathf.Sqrt(Mathf.InverseLerp(2f, 36f, closingSpeed));
        sound.PlayOneShot(sound.clip, Mathf.Lerp(.22f, 1f, strength));
    }
    private void SoundHorn() { SendCustomNetworkEvent(NetworkEventTarget.All, nameof(PlayHorn)); }
    [NetworkCallable] public void PlayHorn() { if (horn) horn.Play(); }
    public void Wreck() { if (IsOwner && !Unavailable) ApplyDamage(1000f); }
    public void ReceiveWorldDamage(float amount) { if (IsOwner && !Unavailable && amount > 0f) ApplyDamage(Mathf.Min(amount, 100000f)); }
    private void ApplyDamage(float damage)
    {
        _health = Mathf.Max(0, _health - damage);
        _snapDirty = true;
        if (_health > 0f)
        {
            PresentHullDamage(_health);
            return;
        }
        if (_wreck) return;
        _wreck = true; _wreckAt = Networking.GetServerTimeInMilliseconds();
        PresentHullDamage(1000f);
        _epoch++; body.velocity = Vector3.zero; body.angularVelocity = Vector3.zero; body.isKinematic = true;
        ResetEquipment(true);
        ShowWreck(_wreckAt);
        _snapDirty = true;
    }
    private const float WreckDuration = 10f;
    private void ShowWreck(int stamp)
    {
        if (InVehicle && courseClockStart) courseClockStart.RecordWreck();
        ShowPressedButton(0);
        if (handbrakeLever) { handbrakeLever.localRotation = _leverBind; _shownHandbrake = 0f; }
        float age = Mathf.Max(0f, TimeSince(stamp));
        instruments.SetBool("dead", true);
        if (explosion && age < 1f) explosion.Play();
        if (age <= Time.deltaTime)
        {
            instruments.SetTrigger("explode");
        }
        else
        {
            // A late observer can still see the last smoke dissipate. Sample the same
            // wreck clock as the owner before resuming the surviving particles.
            instruments.Play("Explode.Explode", instruments.GetLayerIndex("Explode"), Mathf.Clamp01(age / WreckDuration));
            instruments.Update(0f);
            Transform burst = instruments.transform.Find("SGV_Effects/Effects/Explosion");
            if (burst)
            {
                foreach (ParticleSystem p in burst.GetComponentsInChildren<ParticleSystem>(true))
                {
                    var settings = p.main;
                    if (age < settings.duration + settings.startLifetime.constantMax)
                    {
                        p.Simulate(age, false, true, true);
                        if (age < settings.duration || p.particleCount > 0) p.Play(false);
                    }
                    else p.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
            }
        }
        PresentHullDamage(1000f);
        if (engine) engine.gameObject.SetActive(false);
        if (underwater) underwater.Stop();
        if (InVehicle) ExitStation();
        StopSkids();
    }
    private void RightTruck()
    {
        if (!IsOwner || _wreck) return;
        if (Piloting && courseClockStart) courseClockStart.RecordRecovery();
        body.rotation = Quaternion.Euler(0f, body.rotation.eulerAngles.y, 0f);
        ResetEquipment(false);
        _epoch++; _snapDirty = true; _steer = _keySteer = _wheelAngle = 0f; _wheelHands = 0;
        InvalidateContacts(); Wake();
    }
    public void RespawnAt(Transform mark)
    {
        if (!_ready || !Networking.IsOwner(gameObject)) return;
        if (!IsOwner) ConfigureAuthority(true);
        RespawnPoint = mark;
        _mark = -1;
        if (mark && courseMarks != null)
            for (int i = 0; i < courseMarks.Length; i++) if (courseMarks[i] == mark) { _mark = (short)i; break; }
        body.isKinematic = false;
        body.velocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        Vector3 position = mark ? mark.position : _home;
        Quaternion rotation = mark ? mark.rotation : _homeRotation;
        _respawnRevision = (_respawnRevision + 1) & 31;
        ResetEquipment(true);
        transform.SetPositionAndRotation(position, rotation);
        body.position = position; body.rotation = rotation;
        _epoch++; _snapDirty = true; _wreck = false; _protectedUntil = Time.time + 2.5f;
        _fuel = 1800f; _health = 1000f; _gear = 1; _rpm = 0f; _waterZones = _supplyZones = _fuelZones = _repairZones = _ammoZones = 0;
        PresentHullDamage(_health);
        _inWater = false; if (underwater) underwater.Stop(); instruments.SetBool("dead", false); instruments.SetBool("underwater", false);
        _pendingSeat = -1; ClearInputs(); InvalidateContacts(); StopSkids(); Wake(); SetCabin();
    }
    public void RequestRespawn(Transform mark)
    {
        if (!_ready || Occupied || !mark || courseMarks == null || !Utilities.IsValid(_me)) return;
        for (int i = 0; i < courseMarks.Length; i++)
            if (mark == courseMarks[i]) { SendCustomNetworkEvent(NetworkEventTarget.Owner, nameof(ResetAtPad), i, _epoch); return; }
    }
    [NetworkCallable] public void ResetAtPad(int index, int epoch)
    {
        if (_ready && IsOwner && !Occupied && epoch == _epoch && courseMarks != null &&
            index >= 0 && index < courseMarks.Length && courseMarks[index]) RespawnAt(courseMarks[index]);
    }
    public void _ResetEmpty()
    {
        if (!_ready || Occupied) return;
        SendCustomNetworkEvent(NetworkEventTarget.Owner, nameof(ResetHome), _epoch);
    }
    [NetworkCallable] public void ResetHome(int epoch)
    {
        if (IsOwner && !Occupied && epoch == _epoch) RespawnAt(RespawnPoint);
    }
    public void MoveThroughTemple(Vector3 position, Quaternion rotation, Quaternion frame)
    {
        if (!IsOwner || !Piloting || _wreck) return;
        Vector3 velocity = frame * body.velocity, spin = frame * body.angularVelocity;
        ResetEquipment(false);
        transform.SetPositionAndRotation(position, rotation);
        body.position = position; body.rotation = rotation; body.velocity = velocity; body.angularVelocity = spin;
        _epoch++; _snapDirty = true; InvalidateContacts(); Wake();
    }
    // Native supply zones can carry a refuel, repair or rearm child. An unmarked zone supplies all three.
    private int _fuelZones, _repairZones, _ammoZones;
    private void SupplyZone(Collider c, int delta)
    {
        int mask = c.transform.Find("refuel") ? 1 : c.transform.Find("rearm") ? 2 : c.transform.Find("repair") ? 4 : 7;
        if ((mask & 1) != 0) _fuelZones = Mathf.Max(0, _fuelZones + delta);
        if ((mask & 2) != 0) _ammoZones = Mathf.Max(0, _ammoZones + delta);
        if ((mask & 4) != 0) _repairZones = Mathf.Max(0, _repairZones + delta);
        if (_supplyZones == 0 && delta > 0) _nextSupply = Time.time + 1f;
        _supplyZones = Mathf.Max(0, _supplyZones + delta);
    }
    private void OnTriggerEnter(Collider c)
    {
        if (!_ready || !c) return;
        if (c.gameObject.layer == 27) SupplyZone(c, 1);
        if (c.gameObject.layer == 4 && ++_waterZones == 1)
        {
            _inWater = true; instruments.SetBool("underwater", true);
            if (_handedVelocity.sqrMagnitude > 49f) { AudioSource s = InVehicle ? waterSound : waterOutside; if (s) s.Play(); if (waterSpray) waterSpray.Play(); }
        }
    }
    private void OnTriggerExit(Collider c)
    {
        if (!c || !_ready) return;
        if (c.gameObject.layer == 27) SupplyZone(c, -1);
        if (c.gameObject.layer == 4)
        {
            _waterZones = Mathf.Max(0, _waterZones - 1); _inWater = _waterZones > 0; instruments.SetBool("underwater", _inWater);
        }
    }
    private void OnParticleCollision(GameObject source)
    {
        if (!IsOwner || Unavailable || !source || source.transform.IsChildOf(transform)) return;
        float damage = 10f;
        for (int i = 0; i < source.transform.childCount; i++)
        {
            string marker = source.transform.GetChild(i).name;
            if (marker.StartsWith("resupply") || marker.StartsWith("refuel") || marker.StartsWith("rearm") || marker.StartsWith("repair"))
            {
                bool all = marker.StartsWith("resupply");
                if (all || marker.StartsWith("refuel")) _fuel = Mathf.Min(1800f, _fuel + 72f);
                if (all || marker.StartsWith("repair")) _health = Mathf.Min(1000f, _health + 1000f / 30f);
                if ((all || marker.StartsWith("rearm")) && _gunPhase == 0) _ammo = FullAmmo;
                PresentHullDamage(_health); if (resupplySound) resupplySound.Play(); _snapDirty = true; return;
            }
            if (marker.StartsWith("d:")) { float n; if (float.TryParse(marker.Substring(2), out n)) damage = n; break; }
        }
        ReceiveWorldDamage(damage);
    }
    private void Update()
    {
        if (!_ready) return;
        if (!Utilities.IsValid(_me))
        {
            _me = Networking.LocalPlayer;
            if (!Utilities.IsValid(_me)) return;
        }
        if (InVehicle && Input.GetKeyDown(KeyCode.Return)) ExitStation();
        if (Piloting && IsOwner && !_wreck)
        {
            if (_me.isSuspended)
            {
                ClearInputs(); _hookNeedsRelease = true;
                if (_reeling) { _reeling = false; _snapDirty = true; }
            }
            else { SampleInput(); DriverGrappleInput(); }
        }
        if (_seat == 1 && !_wreck) GunnerInput();
        if (!InVehicle && Time.time >= _nextBoarding)
        {
            _nextBoarding = Time.time + .5f;
            bool near = !_wreck && Utilities.IsValid(_me) && (_me.GetPosition() - body.position).sqrMagnitude < 225f;
            SetBoardingVisible(near);
            if (near)
                for (int i = 0; i < _entryPointers.Length; i++)
                    if (_entryPointers[i] > 0) RefreshEntryHighlight(i);
        }
        if (!IsOwner) return;
        if (_gunTimed || _held) StepGun();
        if (!_wreck && Occupied && _supplyZones > 0 && Time.time >= _nextSupply)
        {
            _nextSupply = Time.time + 1f;
            bool changed = (_fuelZones > 0 && _fuel < 1800f) || (_repairZones > 0 && _health < 1000f) || (_ammoZones > 0 && _gunPhase == 0 && _ammo < FullAmmo);
            if (changed)
            {
                if (_fuelZones > 0) _fuel = Mathf.Min(1800f, _fuel + 72f);
                if (_repairZones > 0) _health = Mathf.Min(1000f, _health + 1000f / 30f);
                if (_ammoZones > 0 && _gunPhase == 0) _ammo = FullAmmo;
                PresentHullDamage(_health); if (resupplySound) resupplySound.Play(); _snapDirty = true;
            }
        }
        Publish();
    }
    private void OnDisable()
    {
        if (!_ready) return;
        if (InVehicle) ExitStation();
        SetBoardingVisible(false);
        _pendingSeat = -1; ClearInputs(); ResetEquipment(false); StopSkids();
        _sentPending = false; _history = 0;
    }
    private void OnEnable()
    {
        if (!_ready) return;
        RestoreAuthority(); PresentHullDamage(_wreck ? 1000f : _health); SetCabin();
    }
    // The build step folds repeated segments into the printed instrument face.
    // A standalone, unprocessed truck can still use its original glyph renderers.
    private const int GlyphStride = 13, DashGlyph = 12;
    private int[] _visibleGlyph = new int[18];
    private Vector4[] _digitMasks = new Vector4[5];
    private int _digitMasksId;
    private bool _packedFace, _digitsChanged;
    private int _shownSeconds = -2, _shownSpeed = -1, _shownFuel = -1, _shownHull = -1, _shownG = -1;
    private int _rpmSegments = -1, _fuelSegments = -1, _hullSegments = -1;
    private int _levelsId;
    private MaterialPropertyBlock _levels;
    private GameObject _cabinVisuals;
    private bool _showCabin, _hasCluster;
    private void InitialiseCluster()
    {
        if (distantInstrumentFace) distantInstrumentFace.enabled = false;
        _hasCluster = instrumentFace && speedDigits && accelerationDot && instrumentGlyphs != null &&
            instrumentGlyphs.Length == _visibleGlyph.Length * GlyphStride;
        if (!_hasCluster) return;
        for (int i = 0; i < _visibleGlyph.Length; i++) _visibleGlyph[i] = -1;
        _levels = new MaterialPropertyBlock();
        _levelsId = VRCShader.PropertyToID("_UdonKhepriLevels");
        MeshFilter face = instrumentFace.GetComponent<MeshFilter>();
        _packedFace = face && face.sharedMesh && face.sharedMesh.name == "Thunder cab readout";
        if (_packedFace) _digitMasksId = VRCShader.PropertyToID("_UdonKhepriDigits");
    }

    private void Digit(int slot, int glyph)
    {
        int previous = _visibleGlyph[slot];
        if (previous == glyph) return;
        if (_packedFace)
        {
            int row = slot / 4;
            Vector4 masks = _digitMasks[row];
            masks[slot % 4] = glyph < 0 ? 0 : 1 << glyph;
            _digitMasks[row] = masks;
            _digitsChanged = true;
        }
        else
        {
            int offset = slot * GlyphStride;
            if (previous >= 0 && instrumentGlyphs[offset + previous]) instrumentGlyphs[offset + previous].enabled = false;
            if (glyph >= 0 && instrumentGlyphs[offset + glyph]) instrumentGlyphs[offset + glyph].enabled = true;
        }
        _visibleGlyph[slot] = glyph;
    }
    private void ThreeDigits(int slot, int value)
    {
        Digit(slot, value >= 100 ? value / 100 : -1);
        Digit(slot + 1, value >= 10 ? (value / 10) % 10 : -1);
        Digit(slot + 2, value % 10);
    }
    private void ClockDigits(int seconds)
    {
        if (seconds == _shownSeconds) return;
        _shownSeconds = seconds;
        if (seconds < 0)
        {
            for (int i = 4; i < 10; i++) Digit(i, DashGlyph);
            return;
        }
        Digit(4, seconds / 36000); Digit(5, (seconds / 3600) % 10);
        Digit(6, (seconds / 600) % 6); Digit(7, (seconds / 60) % 10);
        Digit(8, (seconds / 10) % 6); Digit(9, seconds % 10);
    }

    private void PresentCluster()
    {
        if (!_hasCluster)
        {
            PresentLegacyGauges();
            return;
        }
        _nextHUD = Time.time + .05f;
        // Aztec records the locally participating player's course time.
        int seconds = -1;
        if (courseClockStart && courseClockStart.m_HasStarted)
        {
            float elapsed = courseClockFinish && courseClockFinish.m_CompletionTime >= 0f
                ? courseClockFinish.m_CompletionTime
                : (Networking.GetServerTimeInMilliseconds() - courseClockStart.startMilliseconds) * .001f;
            seconds = Mathf.Clamp(Mathf.FloorToInt(elapsed), 0, 359999);
        }
        ClockDigits(seconds);
        Digit(0, _gear == 0 ? 10 : (_gear == 1 ? 11 : _gear - 1));
        int speed = Mathf.Clamp(Mathf.RoundToInt((IsOwner ? body.velocity : _handedVelocity).magnitude * 3.6f), 0, 999);
        if (speed != _shownSpeed)
        {
            // Keep one- and two-digit speeds optically centred in the same bay.
            int missing = speed < 10 ? 2 : (speed < 100 ? 1 : 0);
            if (_packedFace)
            {
                Vector4 tail = _digitMasks[4];
                tail.z = -missing * 37f;
                _digitMasks[4] = tail;
            }
            else speedDigits.localPosition = Vector3.left * (missing * 37f);
            ThreeDigits(1, speed); _shownSpeed = speed;
        }
        int fuel = Mathf.Clamp(Mathf.RoundToInt(_fuel / 18f), 0, 100);
        int hull = Mathf.Clamp(Mathf.RoundToInt(_health / 10f), 0, 100);
        if (fuel != _shownFuel) { ThreeDigits(10, fuel); _shownFuel = fuel; }
        if (hull != _shownHull) { ThreeDigits(13, hull); _shownHull = hull; }
        int tach = Mathf.RoundToInt(Mathf.Clamp01(_rpm) * 16f);
        int fuelBar = Mathf.RoundToInt(fuel * .10f), hullBar = Mathf.RoundToInt(hull * .10f);
        Vector3 g = _parked ? Vector3.zero : transform.InverseTransformDirection(_accel) / 9.81f;
        int tenths = Mathf.Clamp(Mathf.RoundToInt(Mathf.Sqrt(g.x * g.x + g.z * g.z) * 10f), 0, 99);
        if (tenths != _shownG) { Digit(16, tenths / 10); Digit(17, tenths % 10); _shownG = tenths; }
        if (_digitsChanged || tach != _rpmSegments || fuelBar != _fuelSegments || hullBar != _hullSegments)
        {
            if (_digitsChanged)
            {
                _levels.SetVectorArray(_digitMasksId, _digitMasks);
                _digitsChanged = false;
            }
            _levels.SetVector(_levelsId, new Vector4(tach / 16f, fuelBar / 10f, hullBar / 10f, 0f));
            instrumentFace.SetPropertyBlock(_levels);
            _rpmSegments = tach; _fuelSegments = fuelBar; _hullSegments = hullBar;
        }
        Vector3 dot = new Vector3(243f + 19f * Mathf.Clamp(g.x, -1f, 1f),
            -119f + 14f * Mathf.Clamp(g.z, -1f, 1f), -1.6f);
        if ((accelerationDot.localPosition - dot).sqrMagnitude > .15f) accelerationDot.localPosition = dot;
    }

    private int _legacyShownSpeed = -1, _shownGear = -1, _shownLateralG = -1, _shownForwardG = -1;
    private void PresentLegacyGauges()
    {
        _nextHUD = Time.time + .12f;
        int speed = Mathf.RoundToInt(_handedVelocity.magnitude * 3.6f);
        if (speedText && speed != _legacyShownSpeed) { _legacyShownSpeed = speed; speedText.text = speed.ToString(); }
        if (gearText && _gear != _shownGear) { _shownGear = _gear; gearText.text = _gear == 0 ? "R" : _gear == 1 ? "N" : (_gear - 1).ToString(); }
        Vector3 g = transform.InverseTransformDirection(_accel) / 9.81f;
        if (gMarker) gMarker.localPosition = new Vector3(-Mathf.Clamp(g.z, -4f, 4f), 0f, Mathf.Clamp(g.x, -4f, 4f)) * 2.5f;
        int lateral = Mathf.RoundToInt(10f * Mathf.Abs(g.x)), forward = Mathf.RoundToInt(10f * Mathf.Abs(g.z));
        if (lateralGText && lateral != _shownLateralG) { _shownLateralG = lateral; lateralGText.text = (.1f * lateral).ToString("F1"); }
        if (forwardGText && forward != _shownForwardG) { _shownForwardG = forward; forwardGText.text = (.1f * forward).ToString("F1"); }
    }

    private bool _restDrawn;
    private AudioSource _cruiseVoice, _engineVoice, _fadingVoice;
    private AudioSource[] _gearVoices = new AudioSource[6];
    private float _enginePeakVolume, _engineMixTime, _engineRevs, _engineLoad;
    private float _engineFadeTime, _incomingGain, _outgoingGain, _voiceGain, _tailGain;
    private int _soundGear = -1;
    private bool _engineRunning, _pullArmed;

    private void BindEngineAudio()
    {
        if (!engine) return;
        _enginePeakVolume = engine.volume;
        Transform cruise = engine.transform.Find("Cruise");
        if (!cruise) return;
        _cruiseVoice = cruise.GetComponent<AudioSource>();
        for (int i = 0; i < _gearVoices.Length; i++)
        {
            Transform take = engine.transform.Find("Gear " + (i + 1));
            if (take) _gearVoices[i] = take.GetComponent<AudioSource>();
        }
    }

    private const float EngineFade = .14f;
    private const float CabinEngineGain = 2.8f;

    private void ChangeEngineVoice(AudioSource next, float pitch)
    {
        if (_engineVoice == next) return;
        bool resume = _fadingVoice == next && next.isPlaying;
        if (_fadingVoice && !resume) _fadingVoice.Stop();
        _fadingVoice = _engineVoice;
        _outgoingGain = _voiceGain;
        _engineVoice = next;
        _incomingGain = resume ? _tailGain : 0f;
        _engineFadeTime = Time.time;
        if (!resume)
        {
            next.pitch = pitch;
            next.volume = 0f;
            next.Play();
        }
    }

    private void PresentEngine()
    {
        float now = Time.time;
        float elapsed = Mathf.Clamp(now - _engineMixTime, 0f, .25f);
        _engineMixTime = now;
        if (!engine) return;
        bool running = Occupied && _fuel > 0f && !_wreck;
        if (engine.gameObject.activeSelf != running) engine.gameObject.SetActive(running);
        if (!running)
        {
            _engineVoice = _fadingVoice = null;
            _engineRunning = false;
            _voiceGain = _tailGain = 0f;
            _soundGear = -1;
            return;
        }

        float revs = Mathf.InverseLerp(IdleFraction, 1f, _rpm);
        float response = 1f - Mathf.Exp(-elapsed * 9f);
        _engineRevs = _engineRunning ? Mathf.Lerp(_engineRevs, revs, response) : revs;
        _engineLoad = _engineRunning ? Mathf.Lerp(_engineLoad, _throttle, response) : _throttle;
        _engineRunning = true;

        // Each real forward gear gets one recorded pull per pedal opening. Continuous loops
        // take over before the clip ends, and cover neutral, overrun and sustained speed.
        bool changedGear = _gear != _soundGear;
        if (changedGear || _throttle < .18f) _pullArmed = true;
        _soundGear = _gear;
        bool idle = _engineRevs < (_engineVoice == engine ? .16f : .10f);
        AudioSource desired = idle || !_cruiseVoice ? engine : _cruiseVoice;
        if (_gear >= 2 && _gear - 2 < _gearVoices.Length)
        {
            AudioSource take = _gearVoices[_gear - 2];
            if (take && _pullArmed && _throttle > .45f)
            {
                desired = take;
                _pullArmed = false;
            }
            else if (take && _engineVoice == take && _engineLoad > .22f && take.isPlaying
                && take.clip.length - take.time > take.pitch * (EngineFade + .04f))
            {
                desired = take;
            }
        }

        // All in-cabin takes were edited to the same 110 Hz reference. Pitch follows the
        // live crank continuously, including when a gear is skipped or the driver lifts.
        float pulse = Mathf.Lerp(55f, 151f, _engineRevs);
        ChangeEngineVoice(desired, pulse / (desired == engine ? 56f : 110f));
        float mix = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((now - _engineFadeTime) / EngineFade));
        _voiceGain = Mathf.Lerp(_incomingGain, 1f, mix);
        _tailGain = _outgoingGain * (1f - mix);
        float volume = _enginePeakVolume * Mathf.Clamp01(_rpm / IdleFraction)
            * (.60f + .12f * _engineRevs + .26f * _engineLoad);
        if (_showCabin) volume *= CabinEngineGain;
        _engineVoice.pitch = pulse / (_engineVoice == engine ? 56f : 110f);
        _engineVoice.volume = volume * _voiceGain;
        if (_fadingVoice)
        {
            if (mix < 1f)
            {
                _fadingVoice.pitch = pulse / (_fadingVoice == engine ? 56f : 110f);
                _fadingVoice.volume = volume * _tailGain;
            }
            else
            {
                _fadingVoice.Stop();
                _fadingVoice = null;
            }
        }
    }

    private bool[] _skidPlaying = new bool[4];
    private float[] _skidGain = new float[4];
    private int _revsId = Animator.StringToHash("revs"), _steerId = Animator.StringToHash("steering");
    private int _brakeId = Animator.StringToHash("brake");
    private int _healthId = Animator.StringToHash("health");
    private float _hullAnimationValue = -1f;

    // Health animates the engine leak. A wreck has its own effect, so it uses the
    // clear end of this curve. Parked cars can take damage and repair while asleep.
    private void PresentHullDamage(float remainingHull)
    {
        if (_hullAnimationValue == remainingHull) return;
        _hullAnimationValue = remainingHull;
        instruments.SetFloat(_healthId, remainingHull / 1000f);
    }
    private void LateUpdate()
    {
        if (!_ready) return;
        if ((Occupied || _engineRunning) && Time.time - _engineMixTime >= .016f) PresentEngine();
        if (_hasCannon && _animateUntil > 0f)
        {
            AnimateCannon();
            if (Time.time >= _animateUntil) _animateUntil = 0f;
        }
        if (_wreck) return;
        PresentEquipment();
        if (_showCabin && Time.time >= _nextHUD) PresentCluster();
        bool still = _parked && !Piloting;
        if (still && _restDrawn) return;
        float now = Time.time;
        if (!InVehicle && now < _nextCosmetic) return;
        float elapsed = Mathf.Min(.25f, Mathf.Max(Time.deltaTime, now - _lastDraw));
        _lastDraw = now; _restDrawn = still && (IsOwner || _remoteSettled);
        bool distant = !InVehicle && Utilities.IsValid(_me) && (_me.GetPosition() - body.position).sqrMagnitude > 10000f;
        _nextCosmetic = now + (distant ? .12f : .026f);
        if (_showCabin && handbrakeLever && Mathf.Abs(_handbrake - _shownHandbrake) > .001f)
        {
            handbrakeLever.localRotation = _leverBind * Quaternion.Euler(-27f * _handbrake, 0f, 0f);
            _shownHandbrake = _handbrake;
        }
        float wheelAngle = -_steer * handWheelDegrees;
        if (_showCabin && cabinWheel && Mathf.Abs(wheelAngle - _shownWheelAngle) > .05f)
        {
            cabinWheel.localRotation = _cabinWheelBind * Quaternion.Euler(0f, 0f, wheelAngle);
            _shownWheelAngle = wheelAngle;
        }
        // Normalize the total loop gain as additional wheels join a slide.
        float strengthSum = 0f, strongest = 0f;
        for (int i = 0; i < 4; i++)
        {
            float strength = IsOwner ? _skid[i] : _remoteSkid[i];
            strengthSum += strength; strongest = Mathf.Max(strongest, strength);
        }
        float mix = .34f / Mathf.Sqrt(Mathf.Max(1f, strengthSum / Mathf.Max(.01f, strongest)));
        for (int i = 0; i < 4; i++)
        {
            float tread = IsOwner ? _treadSpeed[i] : _remoteTread[i];
            _roll[i] = Mathf.Repeat(_roll[i] + tread * elapsed * Mathf.Rad2Deg / radii[i], 360f);
            float travel = IsOwner || _history == 0 ? _hubTravel[i] : _remoteWheelTravel[i];
            Quaternion spin = Quaternion.Euler(_roll[i], 0f, 0f);
            Vector3 hub = mounts[i] - Vector3.up * travel;
            Quaternion steer = Quaternion.Euler(0f, i < 2 ? _roadAngle[i] : 0f, 0f);
            if (_hasTravelRig)
            {
                travelPivots[i].localPosition = hub;
                if (i < 2) steeringPivots[i].localRotation = steer;
                wheelHubs[i].localRotation = spin;
                if (_hasSuspensionRig && !_showCabin && (!distant || still) && Mathf.Abs(travel - _drawnTravel[i]) > .001f)
                {
                    _drawnTravel[i] = travel;
                    PoseSuspension(i, hub);
                }
            }
            else wheelHubs[i].SetPositionAndRotation(transform.TransformPoint(hub), transform.rotation * steer * spin * _wheelBind[i]);
            bool loaded = IsOwner ? _load[i] > 0f : (_remoteContactMask & (1 << i)) != 0;
            float slip = IsOwner ? _skid[i] : _remoteSkid[i];
            PresentSkid(i, loaded && !still && !distant, slip, mix, elapsed);
        }
        instruments.SetFloat(_steerId, .5f + .5f * _steer);
        instruments.SetFloat(_revsId, _rpm);
        instruments.SetFloat(_brakeId, _brake);
        instruments.SetFloat("throttle", _throttle);
        instruments.SetFloat("handbrake", _handbrake);
        instruments.SetFloat("fuel", _fuel / 1800f);
        instruments.SetBool("grounded", IsOwner ? contactCount > 0 : _remoteContactMask != 0);
        if (underwater && (_inWater && InVehicle) != underwater.isPlaying)
        { if (_inWater && InVehicle) underwater.Play(); else underwater.Stop(); }
    }
    private Quaternion[] _wheelBind = new Quaternion[4];
    private float _lastDraw;
    private int _surfaceTypes;
    private int[] _lastSkidMaterial = new int[4];
    private float[] _dustRemainder = new float[4];
    private void PresentSkid(int i, bool loaded, float slip, float mix, float elapsed)
    {
        int material = (_surfaceTypes >> (i * 4)) & 15;
        if (_skidPlaying[i] && _lastSkidMaterial[i] != material)
        {
            AudioSource previous = SkidSource(i, _lastSkidMaterial[i]);
            if (previous) { previous.Stop(); previous.gameObject.SetActive(false); }
            _skidPlaying[i] = false;
        }
        bool play = loaded && material < 2 && slip >= (_skidPlaying[i] ? .18f : .38f);
        if (!play && !_skidPlaying[i]) { _dustRemainder[i] = 0f; return; }
        ParticleSystem[] emitters = material == 1 ? grassDust : skidDust;
        ParticleSystem dust = emitters != null && i < emitters.Length ? emitters[i] : null;
        if (play && dust)
        {
            // Emit from the authored tyre smoke pool. Accumulate fractions so the rate is independent of cosmetic LOD.
            _dustRemainder[i] += 18f * Mathf.InverseLerp(.30f, 1f, slip) * elapsed;
            int count = Mathf.Min(4, (int)_dustRemainder[i]);
            if (count > 0) { dust.Emit(count); _dustRemainder[i] -= (int)_dustRemainder[i]; }
        }
        else _dustRemainder[i] = 0f;
        _lastSkidMaterial[i] = material;
        AudioSource source = SkidSource(i, material);
        if (!source) { _skidPlaying[i] = false; return; }
        if (play != _skidPlaying[i])
        {
            if (play && !source.clip) return;
            _skidPlaying[i] = play;
            _skidGain[i] = 0f;
            if (!play)
            {
                source.Stop();
                source.gameObject.SetActive(false);
                return;
            }
            source.gameObject.SetActive(true);
            source.volume = 0f;
            // Separate the loop phases when several tyres break loose together.
            source.time = i * .23f * source.clip.length;
            source.Play();
        }
        float scrub = Mathf.InverseLerp(.18f, 1f, slip);
        source.pitch = Mathf.Lerp(.90f, 1.09f, scrub);
        _skidGain[i] += (mix * scrub * scrub - _skidGain[i]) * elapsed / (.035f + elapsed);
        source.volume = _skidGain[i];
    }
    // The owner and observers both use the displayed hub. Arms and coils span the measured
    // endpoints. The damper body and sliding rod keep their original lengths.
    private void PoseSuspension(int wheel, Vector3 hub)
    {
        int link = wheel * 5;
        for (int part = 0; part < 3; part++)
        {
            int pin = wheel * 3 + part;
            Vector3 upper = suspensionFixedPins[pin], lower = hub + suspensionHubPins[pin];
            if (part == 2)
            {
                // The coilover foot follows its mounting point on the lower wishbone.
                int armPin = wheel * 3;
                Vector3 armRoot = suspensionFixedPins[armPin];
                Vector3 armEnd = hub + suspensionHubPins[armPin];
                float lever = Mathf.InverseLerp(armRoot.x, armEnd.x, lower.x);
                if (lever < 1f) lower.y = Mathf.Lerp(armRoot.y, armEnd.y, lever);
            }
            Vector3 delta = lower - upper;
            float length = Mathf.Max(.001f, delta.magnitude);
            Vector3 up = delta / length;
            Quaternion rotation = Quaternion.LookRotation(Vector3.forward - up * up.z, up);
            Vector3 stretch = new Vector3(1f, length / suspensionBindLengths[pin], 1f);
            Transform joint = suspensionLinks[link + part];
            joint.localPosition = upper;
            joint.localRotation = rotation;
            if (part < 2) joint.localScale = stretch;
            else
            {
                Transform rod = suspensionLinks[link + 3], spring = suspensionLinks[link + 4];
                rod.localPosition = lower; rod.localRotation = rotation;
                spring.localPosition = upper; spring.localRotation = rotation; spring.localScale = stretch;
            }
        }
    }

    private AudioSource SkidSource(int wheel, int surface)
    {
        AudioSource[] sources = surface == 1 ? skidGrass : skidRoad;
        return sources != null && wheel < sources.Length ? sources[wheel] : null;
    }

    private void StopSkids()
    {
        for (int i = 0; i < 4; i++) { PresentSkid(i, false, 0f, 0f, 0f); _skid[i] = 0f; }
        _remoteContactMask = 0; _remoteSkid = Vector4.zero;
    }

    // Gunner requests and turret. A lease changes on station edges, resets and authority handoff.
    private const int FullAmmo = 5, ShotIntervalMs = 350, ReloadMs = 2400;
    private const float CannonCrateRadius = 1f, CannonHullDamage = 50f;
    private const float GameRoundSpeed = 200f;
    private int _gunReadyAt;
    private bool _gunTimed;
    private int _ammo = FullAmmo, _lease, _lastIntentStamp, _gunAim = 512 << 12, _predictedAim = 512 << 12, _lastAimSent = -1;
    private byte _gunPhase;
    private bool _held, _requireRelease = true, _sentHeld, _haveIntent;
    private float _nextIntent, _lastIntentAt;
    private Quaternion _gunBind, _hookBind;
    private int PackAim(Vector3 direction)
    {
        if (direction.sqrMagnitude < .00001f) return 0;
        Vector3 d = transform.InverseTransformDirection(direction.normalized);
        int yaw = Mathf.RoundToInt(Mathf.Repeat(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 360f) * (4096f / 360f)) & 4095;
        int pitch = Mathf.RoundToInt((Mathf.Asin(Mathf.Clamp(-d.y, -1f, 1f)) * Mathf.Rad2Deg + 90f) * (1023f / 180f));
        return yaw | (Mathf.Clamp(pitch, 0, 1023) << 12);
    }
    private Quaternion Aim(int value)
    {
        float yaw = (value & 4095) * (360f / 4096f);
        float pitch = ((value >> 12) & 1023) * (180f / 1023f) - 90f;
        return Quaternion.Euler(Mathf.Clamp(pitch, -89.9f, 89.9f), yaw, 0f);
    }
    private void RenewLease()
    {
        _lease++; _haveIntent = false; _held = false; _requireRelease = true;
        _lastAimSent = -1; _sentHeld = false;
        _snapDirty = true; _nextIntent = 0f;
    }
    private const string SightPreference = "AztecTruck.GunnerCrosshair";
    private Transform _gunnerStick, _fireCap, _sightSwitch, _sightCap, _gunnerSight;
    private Vector3 _fireCapRest, _crosshairScale;
    private float _crosshairDistance, _shownSightDepth, _lookDepth, _nextLookRange, _sightHoldStart, _lastGunnerSample;
    private int _stickHand, _sightPressHand;
    private const float StickGrabRadius = .105f, StickTrackingGrace = .20f;
    private float _lastStickTracked;
    private bool[] _stickNeedsOpen = new bool[2];
    private bool _fireCapDown, _sightVisible = true, _sightNeedsRelease;

    private void FindGunnerControls()
    {
        if (!cabinWheel) return;
        Transform cab = cabinWheel.parent;
        _gunnerStick = cab.Find("Passenger stick");
        _fireCap = cab.Find("Passenger fire cap");
        _sightSwitch = cab.Find("Passenger sight switch");
        _sightCap = cab.Find("Passenger sight switch/Cap");
        _gunnerSight = cab.Find("Passenger crosshair");
        if (_fireCap) _fireCapRest = _fireCap.localPosition;
        if (_gunnerSight && grappleSight && hookLaunch)
        {
            _crosshairScale = _gunnerSight.localScale;
            _crosshairDistance = Mathf.Max(1f, Vector3.Distance(grappleSight.transform.position, hookLaunch.position));
        }
    }

    private void SetFireCap(bool down)
    {
        if (down == _fireCapDown) return;
        _fireCapDown = down;
        if (_fireCap) _fireCap.localPosition = _fireCapRest + Vector3.down * (down ? .004f : 0f);
    }

    private void ReleaseGunnerControls()
    {
        _stickHand = 0;
        _stickNeedsOpen[0] = _stickNeedsOpen[1] = _requireRelease = true;
        _sightNeedsRelease = true;
        _sightPressHand = 0;
        _lastGunnerSample = -1f;
        _nextLookRange = _lookDepth = 0f;
        if (_sightCap) _sightCap.localPosition = Vector3.zero;
        SetFireCap(false);
    }

    private void SetGunnerSight(bool visible)
    {
        if (_gunnerSight && _gunnerSight.gameObject.activeSelf != visible)
            _gunnerSight.gameObject.SetActive(visible);
    }

    private void PresentGunnerSight()
    {
        if (!_gunnerSight) return;
        bool show = _showCabin && _seat == 1 && _sightVisible && !_me.isSuspended && _stationGunner == _me.playerId;
        if (!show) { SetGunnerSight(false); return; }
        var head = _me.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
        if (!ValidTrackedPose(head)) { SetGunnerSight(false); return; }
        float depth = _lookDepth > 0f ? Mathf.Clamp(_lookDepth, 1.5f, _crosshairDistance) : _crosshairDistance;
        _gunnerSight.SetPositionAndRotation(head.position + head.rotation * Vector3.forward * depth, head.rotation);
        if (depth != _shownSightDepth)
        {
            _shownSightDepth = depth;
            _gunnerSight.localScale = _crosshairScale * (depth / _crosshairDistance);
        }
        SetGunnerSight(true);
    }

    private void HoldSightSwitch(int hand, float now)
    {
        if (_sightPressHand != hand)
        {
            _sightPressHand = hand;
            _sightHoldStart = now;
            if (_sightCap) _sightCap.localPosition = hand == 0 ? Vector3.zero : Vector3.back * .004f;
            if (hand != 0 && !_sightNeedsRelease) ResetHaptic(hand, .2f);
        }
        if (hand == 0) { _sightNeedsRelease = false; return; }
        if (_sightNeedsRelease || now - _sightHoldStart < CabinHoldSeconds) return;
        _sightNeedsRelease = true;
        _sightVisible = !_sightVisible;
        _me.SetPlayerTag(SightPreference, _sightVisible ? "on" : "off");
        ResetHaptic(hand, .7f);
        if (switchSound) switchSound.Play();
    }

    private float GripDistanceSquared(VRCPlayerApi.TrackingData hand)
    {
        Vector3 delta = _gunnerStick.InverseTransformPoint(hand.position);
        delta.y -= Mathf.Clamp(delta.y, -.055f, .055f);
        return delta.sqrMagnitude;
    }

    private void SetStickHand(int hand, float now)
    {
        _stickHand = hand;
        _requireRelease = hand == 0 || HandUse(hand - 1, .45f);
        if (hand == 0) return;
        _lastStickTracked = now;
        ResetHaptic(hand, .24f);
    }

    private bool ReadGunnerStick(float now)
    {
        var left = _me.GetTrackingData(VRCPlayerApi.TrackingDataType.LeftHand);
        var right = _me.GetTrackingData(VRCPlayerApi.TrackingDataType.RightHand);
        bool leftTracked = ValidTrackedPose(left), rightTracked = ValidTrackedPose(right);
        float leftGrip = HandGrip(0), rightGrip = HandGrip(1);
        float release = gripThreshold * .65f;
        if (leftGrip <= release) _stickNeedsOpen[0] = false;
        if (rightGrip <= release) _stickNeedsOpen[1] = false;
        int oldHand = _stickHand;
        if (oldHand != 0)
        {
            if ((oldHand == 1 ? leftGrip : rightGrip) <= release) SetStickHand(0, now);
            else if (oldHand == 1 ? leftTracked : rightTracked) _lastStickTracked = now;
            else if (now - _lastStickTracked >= StickTrackingGrace)
            {
                _stickNeedsOpen[oldHand - 1] = true;
                SetStickHand(0, now);
            }
        }
        // Proximity acquires the grip. Its matching release ends it, even on a moving truck.
        if (_stickHand == 0 && _gunnerStick)
        {
            float leftDistance = leftTracked && !_stickNeedsOpen[0] && leftGrip > gripThreshold ? GripDistanceSquared(left) : float.MaxValue;
            float rightDistance = rightTracked && !_stickNeedsOpen[1] && rightGrip > gripThreshold ? GripDistanceSquared(right) : float.MaxValue;
            if (Mathf.Min(leftDistance, rightDistance) <= StickGrabRadius * StickGrabRadius)
                SetStickHand(leftDistance <= rightDistance ? 1 : 2, now);
        }

        bool leftTouch = _stickHand != 1 && leftTracked && TouchingButton(_sightSwitch, left, _sightPressHand == 1);
        bool rightTouch = _stickHand != 2 && rightTracked && TouchingButton(_sightSwitch, right, _sightPressHand == 2);
        int switchHand = rightTouch && (!leftTouch || _sightPressHand == 2) ? 2 : leftTouch ? 1 : 0;
        HoldSightSwitch(switchHand, now);
        if (_stickHand == 0) return false;
        bool pressed = HandUse(_stickHand - 1, _fireCapDown || _requireRelease ? .45f : .75f);
        if (!(_stickHand == 1 ? leftTracked : rightTracked))
        {
            // A brief optical dropout can happen below the dash while the buttons still work.
            // Only continue an existing press. Grip or trigger release takes effect immediately.
            if (pressed && !_fireCapDown) _requireRelease = true;
            return _fireCapDown && pressed && !_requireRelease;
        }
        return GunnerTrigger(pressed);
    }

    private bool GunnerTrigger(bool pressed)
    {
        if (!pressed) _requireRelease = false;
        return pressed && !_requireRelease;
    }

    private void GunnerInput()
    {
        var head = _me.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
        float now = Time.unscaledTime;
        bool unavailable = _stationGunner != _me.playerId || _me.isSuspended;
        if (unavailable || !ValidTrackedPose(head))
        {
            if (_sentHeld) SendIntent(false, false);
            if (_lastGunnerSample >= 0f && (unavailable || now - _lastGunnerSample >= StickTrackingGrace)) ReleaseGunnerControls();
            else { _requireRelease = true; SetFireCap(false); }
            return;
        }
        if (_lastGunnerSample >= 0f && now - _lastGunnerSample > .5f) ReleaseGunnerControls();
        _lastGunnerSample = now;
        Vector3 forward = head.rotation * Vector3.forward;
        if (now >= _nextLookRange)
        {
            _nextLookRange = now + .10f;
            RaycastHit hit;
            _lookDepth = Sweep(head.position, forward * 1000f, 0f, shotLayers, out hit) ? hit.distance : 0f;
        }
        // The passenger sits below and beside the turret. Converge on the point under
        // the sight for nearby targets. An unobstructed view points along head forward.
        Vector3 aim = _lookDepth > 0f ? head.position + forward * _lookDepth - gunPivot.position : forward;
        _predictedAim = PackAim(aim);

        bool fire;
        if (_vr) fire = ReadGunnerStick(now);
        else
        {
            HoldSightSwitch(Input.GetMouseButton(0) && LookingAtButton(_sightSwitch, head) ? 4 : 0, now);
            fire = GunnerTrigger(Input.GetKey(KeyCode.Space) || Input.GetAxisRaw("Oculus_CrossPlatform_SecondaryIndexTrigger") > .75f);
        }
        SetFireCap(fire);
        SendIntent(fire, false);
    }
    private void SendIntent(bool down, bool leaving)
    {
        if (!Utilities.IsValid(_me) || _stationGunner != _me.playerId) return;
        bool edge = _sentHeld != down;
        if (!leaving && ((!edge && Time.time < _nextIntent) || (!edge && !down && _predictedAim == _lastAimSent))) return;
        int stamp = Networking.GetServerTimeInMilliseconds();
        _nextIntent = Time.time + .12f; _sentHeld = down; _lastAimSent = _predictedAim;
        if (IsOwner) AcceptIntent(_predictedAim, down, stamp);
        else SendCustomNetworkEvent(NetworkEventTarget.Owner, nameof(GunnerCommand), _writer, _epoch, _lease, stamp, _predictedAim, down);
    }
    [NetworkCallable(12)]
    public void GunnerCommand(int writer, int epoch, int lease, int stamp, int aim, bool down)
    {
        VRCPlayerApi sender = NetworkCalling.CallingPlayer;
        if (!IsOwner || _wreck || !Utilities.IsValid(_me) || writer != _me.playerId || epoch != _epoch || lease != _lease || !Utilities.IsValid(sender) ||
            sender.playerId != _stationGunner || sender.isSuspended || aim < 0 || aim > 4194303) return;
        float age = TimeSince(stamp);
        if (age < -.15f || age > .65f || (_haveIntent && stamp - _lastIntentStamp <= 0)) return;
        AcceptIntent(aim, down, stamp);
    }
    private void AcceptIntent(int aim, bool down, int stamp)
    {
        if (_gunAim != aim || down != _held) _snapDirty = true;
        _gunAim = aim; _held = down; _lastIntentAt = Time.time; _lastIntentStamp = stamp; _haveIntent = true;
    }
    private void StepGun()
    {
        if (Time.time - _lastIntentAt > .65f || _stationGunner < 0 || _wreck) _held = false;
        int now = Networking.GetServerTimeInMilliseconds();
        if (_gunTimed && now - _gunReadyAt < 0) return;
        // Carry a small frame overshoot across held shots without ever firing a catch-up burst.
        int cadence = _gunTimed && now - _gunReadyAt < 45 ? _gunReadyAt : now;
        _gunTimed = false;
        if (_gunPhase == 1)
        {
            _ammo = FullAmmo; _gunPhase = 0; _reloadHeard = false; _snapDirty = true;
        }
        if (!_held) return;
        PoseGun(_gunAim);
        _ammo--;
        _gunTimed = true; _gunPhase = (byte)(_ammo == 0 ? 1 : 0);
        _gunReadyAt = (_ammo == 0 ? now + ReloadMs : cadence + ShotIntervalMs);
        FireRound(now); _snapDirty = true;
    }

    // Fixed-size owner-side pool for swept rounds, including long misses across the course.
    private Vector3[] _roundPos = new Vector3[32], _roundVelocity = new Vector3[32];
    private float[] _roundTime = new float[32], _roundEnd = new float[32];
    private int[] _roundStamp = new int[32];
    private RaycastHit[] _equipmentHits = new RaycastHit[16];
    private Collider[] _muzzleOverlaps = new Collider[8];
    private Collider[] _crateOverlaps = new Collider[16];
    private int _liveRounds, _roundCursor;
    private bool Sweep(Vector3 origin, Vector3 delta, float radius, int layers, out RaycastHit hit)
    {
        hit = new RaycastHit(); float distance = delta.magnitude;
        if (distance < .0001f) return false;
        Vector3 direction = delta / distance;
        int n = radius > 0f ? Physics.SphereCastNonAlloc(origin, radius, direction, _equipmentHits, distance, layers, QueryTriggerInteraction.Ignore)
            : Physics.RaycastNonAlloc(origin, direction, _equipmentHits, distance, layers, QueryTriggerInteraction.Ignore);
        float nearest = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            RaycastHit h = _equipmentHits[i];
            if (!h.collider || h.rigidbody == body || h.collider.transform.IsChildOf(transform) || h.distance >= nearest) continue;
            hit = h; nearest = h.distance;
        }
        return nearest < float.MaxValue;
    }
    private void FireRound(int stamp)
    {
        Vector3 origin = muzzle.position;
        Vector2 spread = Random.insideUnitCircle * .003f;
        Vector3 direction = muzzle.rotation * new Vector3(spread.x, spread.y, 1f).normalized;
        Vector3 velocity = direction * GameRoundSpeed;
        ShowDischarge(stamp,origin,velocity);
        if (_hasPeers) SendCustomNetworkEvent(NetworkEventTarget.Others,nameof(CannonDischarge),stamp,origin,velocity);
        Wake();
        body.AddForceAtPosition(-muzzle.forward * (body.mass * .25f),origin,ForceMode.Impulse);
        RaycastHit h;
        if (Sweep(gunPivot.position, origin - gunPivot.position, 0f, shotLayers, out h)) { RoundContact(stamp,h.point,h.normal,h.collider); return; }
        int count = Physics.OverlapSphereNonAlloc(origin, .017f, _muzzleOverlaps, shotLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider c = _muzzleOverlaps[i];
            if (c && c.attachedRigidbody != body && !c.transform.IsChildOf(transform)) { RoundContact(stamp,origin,-direction,c); return; }
        }
        if (_liveRounds >= _roundPos.Length) return;
        int slot = _liveRounds++;
        _roundStamp[slot] = stamp; _roundPos[slot] = origin; _roundVelocity[slot] = velocity;
        _roundTime[slot] = Time.time; _roundEnd[slot] = Time.time + 7.8f;
    }
    private void AdvanceRounds()
    {
        int count = Mathf.Min(20, _liveRounds);
        for (int n = 0; n < count && _liveRounds > 0; n++)
        {
            if (_roundCursor >= _liveRounds) _roundCursor = 0;
            int i = _roundCursor;
            float end = Mathf.Min(Time.time, _roundEnd[i]), dt = end - _roundTime[i];
            if (dt <= 0f) { _roundCursor++; continue; }
            Vector3 delta = (_roundVelocity[i] + .5f * dt * Physics.gravity) * dt;
            RaycastHit h;
            bool hit = Sweep(_roundPos[i], delta, 0f, shotLayers, out h);
            if (hit) RoundContact(_roundStamp[i],h.point,h.normal,h.collider);
            if (hit || end >= _roundEnd[i])
            {
                int last = --_liveRounds;
                _roundStamp[i] = _roundStamp[last];
                _roundPos[i] = _roundPos[last]; _roundVelocity[i] = _roundVelocity[last];
                _roundTime[i] = _roundTime[last]; _roundEnd[i] = _roundEnd[last];
            }
            else
            {
                _roundPos[i] += delta; _roundVelocity[i] += Physics.gravity * dt; _roundTime[i] = end; _roundCursor++;
            }
        }
    }
    private void HitTarget(Collider target)
    {
        BreakableEntity full = target.GetComponentInParent<BreakableEntity>();
        if (full) { full.TruckRoundHit(); return; }
        AztecTruck other = target.GetComponentInParent<AztecTruck>();
        if (other && other != this)
            other.SendCustomNetworkEvent(NetworkEventTarget.Owner, nameof(TruckRound), truckIndex, other.Generation);
    }
    public int Generation { get { return _epoch; } }
    [NetworkCallable(30)] public void TruckRound(int source, int epoch)
    {
        if (!_ready || !IsOwner || epoch != _epoch || source < 0 || source >= trucks.Length || !trucks[source]) return;
        VRCPlayerApi caller = NetworkCalling.CallingPlayer;
        if (Utilities.IsValid(caller) && Networking.IsOwner(caller, trucks[source].gameObject)) ReceiveWorldDamage(CannonHullDamage);
    }

    private void BreakNearbyCrates(Vector3 point)
    {
        int count;
        while (true)
        {
            count = Physics.OverlapSphereNonAlloc(point, CannonCrateRadius, _crateOverlaps, shotLayers, QueryTriggerInteraction.Ignore);
            if (count < _crateOverlaps.Length) break;
            _crateOverlaps = new Collider[count * 2];
        }
        for (int i = 0; i < count; i++)
        {
            Collider surface = _crateOverlaps[i];
            if (!surface || !surface.enabled) continue;
            BreakableEntity_Lite crate = surface.GetComponentInParent<BreakableEntity_Lite>();
            if (crate && (surface.ClosestPoint(point) - point).sqrMagnitude < CannonCrateRadius * CannonCrateRadius)
                crate.TruckRoundHit();
        }
    }


    // Winch and cable. Static anchors are world points. A moving anchor is an editor-assigned
    // collider slot plus a point in that collider's local frame, including the zipline carriage.
    private const byte Stowed = 0, Flying = 1, Attached = 2, Retracting = 3;
    public const float HookRange = 25f;
    private const float HookSpeed = 150f, HookRadius = .06f;
    private byte _hookState;
    private bool _winchRunning;
    private float _contactSoundUntil;
    private Vector3 _contactSoundPoint;
    private int _hookStamp, _hookAim = 512 << 12, _anchorSlot = -1, _cooldownSlot = -1, _cooldownUntil;
    private float _length, _nextHookInput, _nextHookAim;
    private Vector3 _driverSightScalePerMetre;
    private bool _sideChord;
    private bool _hookNeedsRelease = true, _reeling, _previousAnchorValid;
    private Vector3 _hookStart, _launchVelocity, _tip, _anchor, _previousAnchor, _hookHome;
    private Quaternion _hookHomeRot;
    private Collider _anchorCollider;
    private bool _watchAnchor;
    private int _towedRevision;
    public int SpawnRevision { get { return _respawnRevision; } }
    public bool Wrecked { get { return _wreck; } }
    private AztecTruck _towedTruck;
    private Rigidbody _anchorBody;
    private GrappleHookAttachmentScript _callback;
    private AztecTruck[] _towSources = new AztecTruck[0];
    private int _inboundCount;
    private void SetDriverSight(bool visible)
    {
        if (grappleSight && grappleSight.activeSelf != visible) grappleSight.SetActive(visible);
    }

    private Vector3 HookLaunchVelocity()
    {
        return hookLaunch.forward * HookSpeed + body.GetPointVelocity(hookLaunch.position);
    }

    // Take the target under the local pointer, then aim the bumper attachment at that point.
    // Both the launch frame and the late-tracked view use the same solution.
    private bool UpdateDriverAim(bool launching)
    {
        var head = _me.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
        var pose = _vr ? _me.GetTrackingData(VRCPlayerApi.TrackingDataType.RightHand) : head;
        if (_me.isSuspended || !ValidTrackedPose(pose) || !ValidTrackedPose(head))
        {
            SetDriverSight(false);
            return false;
        }
        // The same wrist-to-pointer rotation as the project's right-hand pointing controls.
        Vector3 forward = (_vr ? pose.rotation * Quaternion.Euler(0f, 60f, 0f) : pose.rotation) * Vector3.forward;
        Vector3 origin = hookLaunch.position;
        float distance = HookRange + Vector3.Distance(origin, pose.position);
        RaycastHit hit;
        Vector3 target = Sweep(pose.position, forward * distance, 0f, hookLayers, out hit)
            ? hit.point : pose.position + forward * distance;
        Vector3 delta = target - origin;
        if (delta.sqrMagnitude < .0001f) { SetDriverSight(false); return false; }
        int aim = PackAim(delta);
        hookPivot.rotation = transform.rotation * Aim(aim) * _hookBind;
        if (launching || Time.time >= _nextHookAim)
        {
            _nextHookAim = Time.time + .12f;
            if (aim != _hookAim) { _hookAim = aim; _snapDirty = true; }
        }
        if (!launching && grappleSight)
        {
            // Cable length is measured from the fairlead behind the launch point.
            // Preview the same swept path and inherited chassis velocity as the flying hook.
            Vector3 toBase = ropeBase.position - origin;
            float along = Vector3.Dot(toBase, hookLaunch.forward);
            float travel = along + Mathf.Sqrt(Mathf.Max(0f, HookRange * HookRange - toBase.sqrMagnitude + along * along));
            Vector3 path = HookLaunchVelocity() * (travel / HookSpeed);
            Vector3 mark = Sweep(origin, path, HookRadius, hookLayers, out hit) ? hit.point : origin + path;
            var sight = grappleSight.transform;
            sight.SetPositionAndRotation(mark, head.rotation);
            sight.localScale = _driverSightScalePerMetre * Vector3.Distance(head.position, mark);
            SetDriverSight(true);
        }
        return true;
    }

    private void DriverGrappleInput()
    {
        float y = Input.GetAxisRaw("Oculus_CrossPlatform_PrimaryThumbstickVertical");
        float x = Input.GetAxisRaw("Oculus_CrossPlatform_PrimaryThumbstickHorizontal");
        bool chord = y > .62f && Mathf.Abs(y) > Mathf.Abs(x);
        bool trigger = HandUse(0, .75f);
        bool side = Mathf.Abs(x) > .7f && Mathf.Abs(x) > Mathf.Abs(y);
        bool lever = y < -.62f && !side;
        if (lever && trigger) _handbrake = 1f;
        if (side && trigger && !_sideChord) { if (x < 0f) SoundHorn(); else RightTruck(); }
        _sideChord = side && trigger;
        if (chord || side || lever) _brakePedal = Input.GetKey(KeyCode.S) ? 1f : 0f;
        bool down = Input.GetKey(KeyCode.G) || (chord && trigger);
        if (_slideRequest != 0)
        {
            bool active = _slideRequest > 0;
            _slideRequest = 0;
            _hookNeedsRelease = down;
            _slideCommit = true;
            bool accepted = RequestGrapple(active);
            _slideCommit = false;
            if (accepted)
            {
                _slideStartValue = active ? 1f : 0f;
                PoseGrappleSlide(_slideStartValue);
                _slideStartHand = _slideLastHand;
                ResetHaptic(1, .45f);
            }
            else CancelGrappleSlide();
            return;
        }
        if (!down) { _hookNeedsRelease = false; return; }
        if (_hookNeedsRelease || Time.time < _nextHookInput) return;
        _hookNeedsRelease = true;
        _ToggleGrapple();
    }
    // Local cockpit input. All physical and resource decisions remain with the seated driver.
    public void _ToggleGrapple()
    {
        RequestGrapple(_hookState == Stowed);
    }

    private bool RequestGrapple(bool active)
    {
        if (!Piloting || !IsOwner || _wreck || Time.time < _nextHookInput) return false;
        if (active ? _hookState != Stowed : !GrappleActive()) return false;
        if (active && !UpdateDriverAim(true)) return false;
        _nextHookInput = Time.time + .5f;
        if (!active) { BeginRetraction(); return true; }
        _hookStart = _tip = hookLaunch.position;
        _launchVelocity = HookLaunchVelocity();
        _hookStamp = Networking.GetServerTimeInMilliseconds(); _hookState = Flying; ShowHook(Flying);
        _snapDirty = true;
        return true;
    }
    private Vector3 AnchorWorld()
    {
        return _anchorSlot >= 0 && _anchorCollider ? _anchorCollider.transform.TransformPoint(_anchor) : _anchor;
    }
    private void BindAnchor(int slot, Collider c)
    {
        UnbindAnchor();
        _anchorSlot = slot; _anchorCollider = c; _watchAnchor = c != null;
        if (!c) return;
        _anchorBody = c.attachedRigidbody;
        _callback = slot >= 0 && anchorCallbacks != null && slot < anchorCallbacks.Length ? anchorCallbacks[slot] : null;
        if (_callback) _callback.TruckAttached(this);
        if (_anchorBody) _towedTruck = _anchorBody.GetComponent<AztecTruck>();
        if (_towedTruck && _towedTruck != this) { _towedRevision = _towedTruck.SpawnRevision; _towedTruck.RegisterTow(this, true); }
    }
    private void UnbindAnchor()
    {
        if (_towedTruck) _towedTruck.RegisterTow(this, false);
        if (_callback) _callback.TruckDetached(this);
        _anchorSlot = -1; _towedTruck = null; _anchorBody = null; _callback = null; _anchorCollider = null; _watchAnchor = false; _previousAnchorValid = false;
    }
    private void BeginRetraction()
    {
        if (_hookState == Stowed || _hookState == Retracting) return;
        if (_hookState == Attached && (_anchorSlot < 0 || _anchorCollider)) _tip = AnchorWorld();
        if (_hookState == Attached) PlayHookContact(launchSound, _tip);
        UnbindAnchor(); _hookStart = _tip; _reeling = false; _hookState = Retracting;
        _hookStamp = Networking.GetServerTimeInMilliseconds(); ShowHook(Retracting); _snapDirty = true;
    }
    private void StowHook()
    {
        UnbindAnchor(); _hookState = Stowed; _reeling = false; _length = 0f; _snapDirty = true; ShowHook(Stowed);
    }
    private void StepGrapple(float dt)
    {
        if (_hookState == Stowed) return;
        if (_hookState == Retracting)
        {
            _tip = Vector3.MoveTowards(_tip, ropeBase.position, HookSpeed * dt);
            if ((_tip - ropeBase.position).sqrMagnitude < .01f) StowHook();
            return;
        }
        if (_hookState == Flying)
        {
            RaycastHit h; Vector3 delta = _launchVelocity * dt;
            if (Sweep(_tip, delta, HookRadius, hookLayers, out h) && (h.point - ropeBase.position).sqrMagnitude <= HookRange * HookRange)
            {
                int slot = -1;
                for (int i = 0; i < movingAnchors.Length; i++) if (movingAnchors[i] == h.collider) { slot = i; break; }
                if ((slot >= 0 && slot == _cooldownSlot && Networking.GetServerTimeInMilliseconds() - _cooldownUntil < 0) ||
                    (h.rigidbody && slot < 0)) { BeginRetraction(); return; }
                _hookState = Attached; _tip = h.point; _hookStamp = Networking.GetServerTimeInMilliseconds();
                _anchor = slot >= 0 ? h.collider.transform.InverseTransformPoint(_tip) : _tip;
                _length = Mathf.Clamp(Vector3.Distance(ropeBase.position, _tip), .5f, HookRange);
                BindAnchor(slot, h.collider); _reeling = Piloting; ShowHook(Attached); _snapDirty = true;
                PlayHookContact(attachSound, _tip);
            }
            else
            {
                _tip += delta;
                if ((_tip - ropeBase.position).sqrMagnitude >= HookRange * HookRange || TimeSince(_hookStamp) > .35f) BeginRetraction();
            }
            return;
        }
        if (_towedTruck && (_towedTruck.Wrecked || _towedTruck.SpawnRevision != _towedRevision)) { BeginRetraction(); return; }
        if ((_watchAnchor || _anchorSlot >= 0) && (!_anchorCollider || !_anchorCollider.enabled || !_anchorCollider.gameObject.activeInHierarchy)) { BeginRetraction(); return; }
        if (_anchorSlot < 0 && !_watchAnchor)
        {
            // A new owner inherits a world point. Reacquire static support once in its local physics scene.
            int n = Physics.OverlapSphereNonAlloc(_anchor, .12f, _muzzleOverlaps, hookLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (_muzzleOverlaps[i] && !_muzzleOverlaps[i].attachedRigidbody)
            { _anchorCollider = _muzzleOverlaps[i]; _watchAnchor = true; break; }
            if (!_watchAnchor) { BeginRetraction(); return; }
        }
        if (_callback && _callback.m_MaxAttachmentSeconds > 0f && TimeSince(_hookStamp) >= _callback.m_MaxAttachmentSeconds)
        {
            _cooldownSlot = _anchorSlot; _cooldownUntil = Networking.GetServerTimeInMilliseconds() + Mathf.RoundToInt(1000f * _callback.m_GrappleCooldownSeconds);
            _callback.TruckTimedOut(this); BeginRetraction(); return;
        }
        Vector3 p = AnchorWorld(), root = ropeBase.position, deltaToAnchor = p - root;
        if (deltaToAnchor.sqrMagnitude > 60f * 60f) { BeginRetraction(); return; }
        if (_reeling && Piloting && _length > 1.25f)
        { _length = Mathf.Max(1.25f, _length - 5f * dt); _snapDirty = true; }
        Vector3 targetVelocity = _previousAnchorValid ? Vector3.ClampMagnitude((p - _previousAnchor) / dt, 85f) : Vector3.zero;
        if (_towedTruck) targetVelocity = _towedTruck.CablePointVelocity(p);
        else if (_anchorBody && !_anchorBody.isKinematic) targetVelocity = _anchorBody.GetPointVelocity(p);
        _previousAnchor = p; _previousAnchorValid = true;
        Vector3 force = CableForce(deltaToAnchor, targetVelocity - body.GetPointVelocity(root), _length, body.mass);
        if (force.sqrMagnitude < 1f) return;
        if (_parked) Wake();
        body.AddForceAtPosition(force, root, ForceMode.Force);
        if (!_towedTruck && _anchorBody && !_anchorBody.isKinematic && Networking.IsOwner(_anchorBody.gameObject))
            _anchorBody.AddForceAtPosition(-force, p, ForceMode.Force);
    }
    private Vector3 CableForce(Vector3 delta, Vector3 relative, float rest, float mass)
    {
        float distance = delta.magnitude;
        if (distance <= rest || distance < .02f) return Vector3.zero;
        Vector3 axis = delta / distance;
        return axis * mass * Mathf.Clamp(16f * (distance - rest) + 5.5f * Vector3.Dot(relative, axis), 0f, 24f);
    }
    public Vector3 CablePointVelocity(Vector3 p)
    {
        return IsOwner && !body.isKinematic ? body.GetPointVelocity(p) : _handedVelocity + Vector3.Cross(_handedSpin, p - body.worldCenterOfMass);
    }
    public void RegisterTow(AztecTruck source, bool add)
    {
        int i = source.truckIndex;
        if (trucks != null && _towSources.Length != trucks.Length) _towSources = new AztecTruck[trucks.Length];
        if (i < 0 || i >= _towSources.Length) return;
        if (add && !_towSources[i]) { _towSources[i] = source; _inboundCount++; }
        if (!add && _towSources[i] == source) { _towSources[i] = null; _inboundCount--; }
    }
    public Vector3 TowAnchor { get { return AnchorWorld(); } }
    // Called by the towed chassis on its own physics tick. Neither chassis takes the other's ownership.
    public Vector3 TowReaction(AztecTruck target, Vector3 point, Vector3 pointVelocity)
    {
        if (_hookState != Attached || _towedTruck != target || !_anchorCollider || !_anchorCollider.enabled) return Vector3.zero;
        Vector3 root = ropeBase.position;
        return -CableForce(point - root, pointVelocity - CablePointVelocity(root), _length, body.mass);
    }
    private void StepIncomingTows()
    {
        for (int i = 0; i < _towSources.Length; i++)
        {
            AztecTruck source = _towSources[i];
            if (!source) continue;
            Vector3 point = source.TowAnchor;
            Vector3 force = source.TowReaction(this, point, body.GetPointVelocity(point));
            if (force.sqrMagnitude < 1f) continue;
            if (_parked) Wake();
            body.AddForceAtPosition(force, point, ForceMode.Force);
        }
    }
    private bool _slideHookOn;
    // Both contact sources share an emitter. The old launchSound prefab binding is the release clip.
    private void PlayHookContact(AudioSource sound, Vector3 point)
    {
        if (!sound || !sound.clip || !attachSound) return;
        _contactSoundPoint = point;
        _contactSoundUntil = Mathf.Max(_contactSoundUntil, Time.time + sound.clip.length);
        attachSound.transform.position = point;
        sound.Play();
    }
    private void SetWinchRunning(bool running)
    {
        if (running == _winchRunning) return;
        _winchRunning = running;
        if (!reelSound) return;
        if (running) reelSound.Play();
        else reelSound.Stop();
    }
    private void ShowHook(byte state)
    {
        bool on = state == Flying || state == Attached;
        if (_slideHookOn != on)
        {
            _slideHookOn = on;
            if (!_slideCommit) CancelGrappleSlide();
        }
        bool active = state != Stowed;
        if (stowedHook) stowedHook.SetActive(!active);
        if (hook.gameObject.activeSelf != active) hook.gameObject.SetActive(active);
        if (grappleIndicator) grappleIndicator.SetActive(state == Attached);
        if (!active)
        {
            cable.enabled = false;
            SetWinchRunning(false);
            hook.localPosition = _hookHome; hook.localRotation = _hookHomeRot;
        }
    }


    // Equipment shares the chassis writer, sequence and server timestamp. Empty cable packets
    // carry an empty array. Flying carries origin/velocity, attached carries just one anchor.
    private int netLease, netGunner = -1, netGunAim = 512 << 12, netHookAim = 512 << 12, netHookStamp, netCooldown;
    private short netAnchorSlot = -1, netCooldownSlot = -1;
    private ushort netAmmo = FullAmmo, netCableLength;
    private byte netEquipment;
    [UdonSynced] private Vector3[] netPoints = new Vector3[0];
    private Vector3[] _emptyPoints = new Vector3[0], _onePoint = new Vector3[1], _twoPoints = new Vector3[2];
    private int _shownGun = -1, _shownHook = -1;
    private float _nextEquipmentDraw;
    private void WriteEquipment()
    {
        netLease = _lease; netGunner = _stationGunner; netGunAim = _gunAim; netHookAim = _hookAim;
        netHookStamp = _hookStamp; netAnchorSlot = (short)_anchorSlot; netCooldown = _cooldownUntil; netCooldownSlot = (short)_cooldownSlot;
        int delay = _gunTimed ? Mathf.Clamp(_gunReadyAt - netTime,0,8191) : 0;
        netAmmo = (ushort)(_ammo | (delay << 3)); netCableLength = (ushort)Mathf.RoundToInt(100f * _length);
        // The upper three bits of the existing byte carry engine load for listeners.
        netEquipment = (byte)(_gunPhase | (_hookState << 2) | (_reeling ? 16 : 0) | (Mathf.RoundToInt(Mathf.Clamp01(_throttle) * 7f) << 5));
        if (_hookState == Flying) { _twoPoints[0] = _hookStart; _twoPoints[1] = _launchVelocity; netPoints = _twoPoints; }
        else if (_hookState != Stowed) { _onePoint[0] = _hookState == Attached ? _anchor : _hookStart; netPoints = _onePoint; }
        else netPoints = _emptyPoints;
    }
    private void ReadEquipment(int stamp, bool playContacts)
    {
        // While our native passenger station is occupied locally, an in-flight snapshot
        // from before the owner's station callback must not take the stick away.
        if (_seat == 1 && Utilities.IsValid(_me) && _seatRiders[1] == _me.playerId + 1)
            _stationGunner = _me.playerId;
        else if (!_sawStationChange || stamp - _stationChangeTime >= 0) _stationGunner = netGunner;
        if (_lease != netLease || netEpoch != _epoch)
        {
            _requireRelease = true; _lastAimSent = -1; _sentHeld = false;
            _nextIntent = 0f;
        }
        _lease = netLease; _ammo = Mathf.Min(netAmmo & 7, FullAmmo); _gunPhase = (byte)(netEquipment & 1);
        _gunReadyAt = stamp + (netAmmo >> 3); _gunTimed = _gunPhase == 1 || (netAmmo >> 3) != 0;
        _gunAim = netGunAim; _hookAim = netHookAim; _length = netCableLength * .01f;
        byte state = (byte)((netEquipment >> 2) & 3);
        if (state != Stowed && (netPoints == null || netPoints.Length < (state == Flying ? 2 : 1))) state = Stowed;
        if (state == Attached && (netAnchorSlot < -1 || netAnchorSlot >= movingAnchors.Length)) state = Stowed;
        byte previousState = _hookState;
        bool changed = state != previousState || netHookStamp != _hookStamp || netAnchorSlot != _anchorSlot;
        if (_callback && netCooldown != _cooldownUntil && netCooldownSlot == _anchorSlot) _callback.TruckTimedOut(this);
        _cooldownUntil = netCooldown; _cooldownSlot = netCooldownSlot;
        if (changed) UnbindAnchor();
        _hookState = state; _hookStamp = netHookStamp; _reeling = (netEquipment & 16) != 0;
        if (state == Attached)
        {
            _anchor = netPoints[0];
            if (changed) BindAnchor(netAnchorSlot, netAnchorSlot >= 0 ? movingAnchors[netAnchorSlot] : null);
        }
        else if (state != Stowed)
        {
            _hookStart = netPoints[0]; if (state == Flying) _launchVelocity = netPoints[1];
        }
        if (changed) ShowHook(state);
        if (playContacts && state != previousState && TimeSince(netHookStamp) < .65f)
        {
            if (state == Attached && (_anchorSlot < 0 || _anchorCollider))
                PlayHookContact(attachSound, AnchorWorld());
            // A short return can finish between two snapshots.
            else if (previousState == Attached && (state == Retracting || state == Stowed))
                PlayHookContact(launchSound, state == Retracting ? _hookStart : _tip);
        }
    }
    private void ResetEquipment(bool replenish)
    {
        CancelGrappleSlide();
        if (_hookState != Stowed) StowHook();
        if (_contactSoundUntil > Time.time)
        {
            if (attachSound) attachSound.Stop();
            if (launchSound) launchSound.Stop();
            _contactSoundUntil = 0f;
        }
        if (IsOwner) RenewLease();
        _requireRelease = _hookNeedsRelease = true; _held = false; _liveRounds = 0;
        _reeling = false; _shownGun = _shownHook = -1;
        if (replenish) { _gunPhase = 0; _gunTimed = _reloadHeard = false; _ammo = FullAmmo; _cooldownSlot = -1; _cooldownUntil = 0; }
        DrawMagazine();
    }
    // The original full depression range includes straight down. The roof pedestal extends
    // only as far as the fixed barrel needs to clear the cab. Aim and muzzle share this pose.
    private void PoseGun(int aim)
    {
        Quaternion elevation = Aim(aim);
        if (turretRing && turretPedestal)
        {
            Vector3 direction = elevation * Vector3.forward;
            float down = Mathf.Max(0f, -direction.y);
            float reach = Mathf.Min(1.259f, 1.00f / Mathf.Max(.001f, Mathf.Abs(direction.x)));
            reach = Mathf.Min(reach, (direction.z >= 0f ? .69f : .64f) / Mathf.Max(.001f, Mathf.Abs(direction.z)));
            float lift = Mathf.Max(0f, Mathf.Max(reach * down - .260f, 1.259f * down - .756f));
            if (direction.y > 0f)
                lift = Mathf.Max(lift, .305f * direction.y + .125f * Mathf.Sqrt(Mathf.Max(0f, 1f - direction.y * direction.y)) - .27f);
            Vector3 mount = _turretMount + Vector3.up * lift;
            turretRing.localPosition = mount;
            turretRing.localRotation = Quaternion.Euler(0f, (aim & 4095) * (360f / 4096f), 0f);
            turretPedestal.localScale = new Vector3(1f, .038f + lift, 1f);
            gunPivot.position = transform.TransformPoint(mount);
        }
        gunPivot.rotation = transform.rotation * elevation * _gunBind;
    }

    private const int TracerCount = 8, ImpactVoiceCount = 5;
    private Transform _barrelSlide;
    private AudioSource _cannonReport, _reloadSound;
    private AudioSource[] _nearBlast = new AudioSource[ImpactVoiceCount], _farBlast = new AudioSource[ImpactVoiceCount];
    private Vector3[] _voicePoint = new Vector3[ImpactVoiceCount];
    private float[] _voiceUntil = new float[ImpactVoiceCount];
    private int _nextVoice, _nextTrace, _nextStrike, _pageId, _shownPage = -1;
    private MeshRenderer _muzzleFlash;
    private ParticleSystem _haze, _impactFlash, _fragments, _impactDust;
    private Renderer _magazineScreen;
    private MaterialPropertyBlock _magazinePage;
    private LineRenderer[] _traces = new LineRenderer[TracerCount];
    private int[] _traceStamp = new int[TracerCount], _impactStamp = new int[32];
    private bool[] _traceStopped = new bool[TracerCount], _impactSeen = new bool[32];
    private float[] _traceStart = new float[TracerCount], _traceUntil = new float[TracerCount];
    private Vector3[] _traceOrigin = new Vector3[TracerCount], _traceSpeed = new Vector3[TracerCount], _traceHit = new Vector3[TracerCount];
    private Vector3[] _strikePoint = new Vector3[32];
    private float _lastDischarge = -10f, _animateUntil;
    private bool _reloadHeard, _hasCannon;

    private void FindCannon()
    {
        Transform bank = transform.Find("Cannon effects");
        if (!bank || !cabinWheel) return;
        _barrelSlide = gunPivot.Find("Barrel slide");
        _magazineScreen = cabinWheel.parent.Find("Magazine display").GetComponent<Renderer>();
        _magazinePage = new MaterialPropertyBlock();
        _pageId = VRCShader.PropertyToID("_UdonCannonPage");
        _cannonReport = gunPivot.Find("Cannon report").GetComponent<AudioSource>();
        _reloadSound = gunPivot.Find("Magazine reload").GetComponent<AudioSource>();
        _muzzleFlash = _barrelSlide.Find("Flash at tip").GetComponent<MeshRenderer>();
        _haze = bank.Find("Muzzle haze").GetComponent<ParticleSystem>();
        _impactFlash = bank.Find("Impact flash").GetComponent<ParticleSystem>();
        _fragments = bank.Find("Fragments").GetComponent<ParticleSystem>();
        _impactDust = bank.Find("Dust").GetComponent<ParticleSystem>();
        Transform voices = bank.Find("Impacts"), traces = bank.Find("Tracers");
        for (int i = 0; i < ImpactVoiceCount; i++)
        {
            Transform slot = voices.GetChild(i);
            _nearBlast[i] = slot.Find("Near").GetComponent<AudioSource>();
            _farBlast[i] = slot.Find("Far").GetComponent<AudioSource>();
        }
        for (int i = 0; i < TracerCount; i++) _traces[i] = traces.GetChild(i).GetComponent<LineRenderer>();
        _hasCannon = true;
    }

    private void DrawMagazine()
    {
        if (!_hasCannon) return;
        bool loading = _gunPhase == 1;
        float elapsed = loading ? ReloadMs * .001f + TimeSince(_gunReadyAt) : 0f;
        if (!loading) _reloadHeard = false;
        else if (!_reloadHeard && elapsed >= .38f)
        {
            _reloadHeard = true;
            if (elapsed < 1.05f) _reloadSound.Play();
        }
        if (!_showCabin) return;
        int page = loading ? 5 + Mathf.Clamp((int)(elapsed * (3000f / ReloadMs)),0,2) : Mathf.Clamp(_ammo - 1,0,4);
        if (page == _shownPage) return;
        _magazinePage.SetFloat(_pageId,page);
        _magazineScreen.SetPropertyBlock(_magazinePage);
        _shownPage = page;
    }

    private void Puff(ParticleSystem ps, Vector3 point, Quaternion direction, int count)
    {
        ps.transform.SetPositionAndRotation(point,direction);
        ps.Emit(count);
    }

    [NetworkCallable(8)]
    public void CannonDischarge(int stamp, Vector3 origin, Vector3 velocity)
    {
        VRCPlayerApi caller = NetworkCalling.CallingPlayer;
        if (!_ready || !Utilities.IsValid(caller) || !Networking.IsOwner(caller,gameObject) ||
            TimeSince(stamp) > 1.5f || TimeSince(stamp) < -.2f) return;
        ShowDischarge(stamp,origin,velocity);
    }

    private void ShowDischarge(int stamp, Vector3 origin, Vector3 velocity)
    {
        if (!_hasCannon) return;
        int slot = _nextTrace;
        _nextTrace = (slot + 1) % TracerCount;
        _traceStamp[slot] = stamp; _traceOrigin[slot] = origin; _traceSpeed[slot] = velocity;
        _traceStart[slot] = Time.time; _traceUntil[slot] = Time.time + 1.5f; _traceStopped[slot] = false;
        _traces[slot].SetPosition(0,origin);
        _traces[slot].SetPosition(1,origin + velocity * .006f); _traces[slot].enabled = true;
        // Separate network events may arrive out of order.
        for (int i=0; i<_impactStamp.Length; i++)
            if (_impactSeen[i] && _impactStamp[i]==stamp) { StopTrace(slot,_strikePoint[i]); break; }
        Quaternion aim = Quaternion.LookRotation(velocity);
        _muzzleFlash.transform.localScale = Vector3.one;
        _muzzleFlash.enabled = true;
        Puff(_haze,origin,aim,2);
        _cannonReport.PlayOneShot(_cannonReport.clip);
        if (_seat == 1 && _stickHand != 0 && Utilities.IsValid(_me))
            _me.PlayHapticEventInHand(_stickHand == 1 ? VRC_Pickup.PickupHand.Left : VRC_Pickup.PickupHand.Right,.085f,.58f,58f);
        _lastDischarge = Time.time;
        _animateUntil = Mathf.Max(_animateUntil,_traceUntil[slot] + .25f);
    }

    private void StopTrace(int slot, Vector3 point)
    {
        _traceStopped[slot] = true; _traceHit[slot] = point;
        _traceUntil[slot] = Time.time + .045f;
    }

    private void AnimateCannon()
    {
        float now = Time.time;
        float age = now - _lastDischarge;
        // Fast take-up and a damped return to battery; the receiver, aiming datum and sight stay fixed.
        float travel = age < .032f ? Mathf.Clamp01(age / .032f) : 1f - Mathf.SmoothStep(0f,1f,(age-.032f)/.18f);
        if (_barrelSlide.localPosition.z != -travel * .095f) _barrelSlide.localPosition = Vector3.back * (.095f * travel);
        if (_muzzleFlash.enabled)
        {
            float burn = Mathf.Clamp01(1f - age / .085f);
            _muzzleFlash.transform.localScale = new Vector3(.48f + .52f*burn,.48f + .52f*burn,burn);
            if (burn == 0f) _muzzleFlash.enabled = false;
        }
        for (int i=0;i<TracerCount;i++)
        {
            if (!_traces[i].enabled) continue;
            if (now >= _traceUntil[i]) { _traces[i].enabled=false; continue; }
            float flight = Mathf.Max(.006f,now - _traceStart[i]);
            Vector3 head = _traceStopped[i] ? _traceHit[i] : _traceOrigin[i] + _traceSpeed[i]*flight + Physics.gravity*(.5f*flight*flight);
            Vector3 delta = head - _traceOrigin[i];
            float streak = Mathf.Min(delta.magnitude, 2.8f);
            if (_traceStopped[i]) streak *= Mathf.Clamp01((_traceUntil[i]-now)/.045f);
            _traces[i].SetPosition(0,head - delta.normalized * streak);
            _traces[i].SetPosition(1,head);
        }
        // Spatial tails stay at the contact point while their truck drives away.
        for (int i=0;i<ImpactVoiceCount;i++)
            if (now < _voiceUntil[i]) _nearBlast[i].transform.parent.position = _voicePoint[i];
    }

    private void RoundContact(int stamp, Vector3 point, Vector3 normal, Collider target)
    {
        HitTarget(target);
        BreakNearbyCrates(point);
        ShowStrike(stamp,point,normal);
        if (_hasPeers) SendCustomNetworkEvent(NetworkEventTarget.Others,nameof(CannonStrike),stamp,point,normal);
    }

    [NetworkCallable(8)]
    public void CannonStrike(int stamp, Vector3 point, Vector3 normal)
    {
        VRCPlayerApi caller = NetworkCalling.CallingPlayer;
        if (!_ready || !Utilities.IsValid(caller) || !Networking.IsOwner(caller,gameObject) ||
            TimeSince(stamp) > 9f || TimeSince(stamp) < -.2f) return;
        ShowStrike(stamp,point,normal);
    }

    private void ShowStrike(int stamp, Vector3 point, Vector3 normal)
    {
        if (!_hasCannon) return;
        for (int i=0;i<_impactStamp.Length;i++)
            if (_impactSeen[i] && _impactStamp[i]==stamp) return;
        _impactSeen[_nextStrike]=true; _impactStamp[_nextStrike]=stamp; _strikePoint[_nextStrike]=point;
        _nextStrike=(_nextStrike+1)%_impactStamp.Length;
        for (int i=0;i<TracerCount;i++)
            if (_traces[i].enabled && _traceStamp[i]==stamp) { StopTrace(i,point); break; }
        bool seated = InVehicle;
        if (trucks != null)
        {
            for (int i=0;i<trucks.Length;i++)
            {
                AztecTruck vehicle = trucks[i];
                if (!vehicle) continue;
                if (vehicle.InVehicle) seated = true;
                if (vehicle.IsOwner) vehicle._RockAtImpact(point);
            }
        }
        if (!Utilities.IsValid(_me)) return;
        var head = _me.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
        if (!seated) PushPlayerAtImpact(point, head);
        float earDistance = Vector3.Distance(point,head.position);
        if (earDistance > 155f) return;
        Quaternion facing = Quaternion.LookRotation(normal.sqrMagnitude > .1f ? normal : Vector3.up);
        Vector3 surface = point + normal * .035f;
        Puff(_impactFlash,surface,facing,2);
        if (earDistance < 85f) Puff(_fragments,surface,facing,earDistance < 36f ? 16 : 6);
        Puff(_impactDust,surface,facing,earDistance < 45f ? 5 : 2);
        int voice = _nextVoice; _nextVoice = (voice + 1) % ImpactVoiceCount;
        _voicePoint[voice]=point; _voiceUntil[voice]=Time.time+2.1f;
        _nearBlast[voice].transform.parent.position=point;
        float mix = Mathf.SmoothStep(0,1,Mathf.InverseLerp(5f,25f,earDistance));
        _nearBlast[voice].Stop(); _farBlast[voice].Stop();
        if (mix < 1f) _nearBlast[voice].PlayOneShot(_nearBlast[voice].clip,Mathf.Sqrt(1f-mix));
        if (mix > 0f) _farBlast[voice].PlayOneShot(_farBlast[voice].clip,Mathf.Sqrt(mix));
        _animateUntil = Mathf.Max(_animateUntil,_voiceUntil[voice]+.02f);
    }

    private const float PlayerKnockbackMetres = 1.5f, PlayerKnockbackAirTime = .40f;
    private const float PlayerFullImpactRadius = 1f, PlayerImpactRadius = 3.6f;

    private void PushPlayerAtImpact(Vector3 point, VRCPlayerApi.TrackingData head)
    {
        Vector3 feet = _me.GetPosition();
        Vector3 spine = ValidTrackedPose(head) ? head.position - feet : Vector3.up * _me.GetAvatarEyeHeightAsMeters();
        float along = Mathf.Clamp01(Vector3.Dot(point - feet, spine) / Mathf.Max(.0001f, spine.sqrMagnitude));
        Vector3 away = feet + spine * along - point;
        float distance = away.magnitude;
        if (distance >= PlayerImpactRadius) return;

        Vector3 side = Vector3.ProjectOnPlane(away, Vector3.up);
        // A centred hit has no radial direction. Carry the player away from the firing truck.
        if (side.sqrMagnitude < .0025f) side = Vector3.ProjectOnPlane(feet - muzzle.position, Vector3.up);
        if (side.sqrMagnitude < .0001f) side = Vector3.ProjectOnPlane(_me.GetRotation() * Vector3.back, Vector3.up);
        float strength = 1f - Mathf.InverseLerp(PlayerFullImpactRadius, PlayerImpactRadius, distance);
        // The first movement step uses the launch velocity before gravity is applied.
        float lift = -.5f * Physics.gravity.y * _me.GetGravityStrength() * (PlayerKnockbackAirTime - Time.fixedDeltaTime);
        Vector3 velocity = _me.GetVelocity();
        if (_me.IsPlayerGrounded()) velocity.y = Mathf.Max(0f, velocity.y);
        _me.SetVelocity(velocity + (side.normalized * (PlayerKnockbackMetres / PlayerKnockbackAirTime) + Vector3.up * lift) * strength);
    }

    public void _RockAtImpact(Vector3 point)
    {
        if (!IsOwner || _wreck) return;
        Vector3 centre = body.worldCenterOfMass;
        Vector3 offset = point - centre;
        float distance = offset.magnitude;
        if (distance >= 6.5f) return;
        float strength = 1f - distance / 6.5f;
        Vector3 arm = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(offset,transform.up),1.25f);
        Vector3 push = (transform.up*.78f - offset.normalized*.42f) * strength;
        Wake(); body.AddForceAtPosition(body.mass*push,centre+arm,ForceMode.Impulse);
    }


    private void PresentEquipment()
    {
        if (Time.time < _contactSoundUntil)
        {
            if (_hookState == Attached && (_anchorSlot < 0 || _anchorCollider)) _contactSoundPoint = AnchorWorld();
            attachSound.transform.position = _contactSoundPoint;
        }
        DrawMagazine();
        int aim = _seat == 1 ? _predictedAim : _gunAim;
        if (_shownGun == aim && _shownHook == _hookAim && _hookState == Stowed) return;
        if (_hookState == Stowed && !InVehicle && Time.time < _nextEquipmentDraw) return;
        _nextEquipmentDraw = Time.time + (Utilities.IsValid(_me) && (_me.GetPosition() - body.position).sqrMagnitude > 10000f ? .12f : .035f);
        if (aim != _shownGun)
        {
            _shownGun = aim; PoseGun(aim);
        }
        if (_shownHook != _hookAim)
        {
            _shownHook = _hookAim;
            if (!Piloting) hookPivot.rotation = transform.rotation * Aim(_hookAim) * _hookBind;
        }
        if (_hookState == Stowed) return;
        if (_hookState == Attached)
        {
            if (_anchorSlot >= 0 && (!_anchorCollider || !_anchorCollider.enabled || !_anchorCollider.gameObject.activeInHierarchy))
            {
                cable.enabled = false;
                hook.gameObject.SetActive(false);
                SetWinchRunning(false);
                return;
            }
            _tip = AnchorWorld();
        }
        else if (!IsOwner)
        {
            float age = Mathf.Clamp(TimeSince(_hookStamp), 0f, .4f);
            _tip = _hookState == Flying ? _hookStart + _launchVelocity * age : Vector3.MoveTowards(_hookStart, ropeBase.position, HookSpeed * age);
        }
        if (!hook.gameObject.activeSelf) hook.gameObject.SetActive(true);
        Vector3 outlet = ropeBase.position;
        Vector3 span = _tip - outlet;
        Vector3 direction = _hookState == Flying ? _launchVelocity : span;
        Quaternion rotation = direction.sqrMagnitude > .0001f ? Quaternion.LookRotation(direction, transform.up) : hookLaunch.rotation;
        hook.SetPositionAndRotation(_tip, rotation);
        Vector3 eye = hookTip.position;
        cable.SetPosition(0, outlet);
        cable.SetPosition(1, Vector3.Dot(eye - outlet, span) > 0f ? eye : outlet);
        if (!cable.enabled) cable.enabled = true;
        SetWinchRunning(_hookState == Retracting || (_hookState == Attached && _reeling && _length > 1.25f));
    }

}
