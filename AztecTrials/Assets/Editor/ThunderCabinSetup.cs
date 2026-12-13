using System;
using System.Collections.Generic;
using System.Linq;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>Mount the shared Pyramid instrument print, control castings and mechanisms in the truck.</summary>
public static class ThunderCabinSetup
{
    public const string Folder = "Assets/Models/AztecThunder/Khepri/";
    const string World = "Assets/Scenes/VRCDefaultWorldScene.unity";
    const string CabinName = "Truck cockpit controls";
    const int GlyphStride = 13;
    static readonly Vector3 WheelCentre = new Vector3(.510f,1.5395f,.6002f);
    static readonly Vector3 DisplayCentre = new Vector3(.510f,1.770f,.8530f);
    public static Quaternion WheelAxis => Quaternion.LookRotation(new Vector3(0,-.34202f,.93969f), Vector3.up);
    // The donor meshes still export in this frame before the console guides place them.
    public static Quaternion ButtonAxis => Quaternion.LookRotation(new Vector3(0,.39f,-1), Vector3.up);

    static T Load<T>(string name) where T : Object
    {
        var a=AssetDatabase.LoadAssetAtPath<T>(Folder+name);
        if(!a)throw new InvalidOperationException("Missing cockpit asset "+name);
        return a;
    }
    static Dictionary<string,Mesh> Meshes(string name) =>
        AssetDatabase.LoadAllAssetsAtPath(Folder+name).OfType<Mesh>().ToDictionary(m=>m.name);
    static LODGroup Coachwork(AztecTruck t) => t.GetComponentsInChildren<LODGroup>(true)
        .Single(g => g.name == "Thunder coachwork");
    static bool OriginalRim(Renderer r) => r.transform.parent && r.transform.parent.name == "Steering rim"
        && (r.name == "L0_Handwheel" || r.name == "L1_Handwheel");
    static Transform Node(Transform parent,string name)
    {
        var child=parent.Find(name);
        if(!child){
            child=new GameObject(name).transform;
            child.gameObject.layer=parent.gameObject.layer;
            child.SetParent(parent,false);
        }
        return child;
    }
    static Transform Mount(AztecTruck t,Transform parent,string name,Vector3 position,Quaternion rotation)
    {
        var tr=Node(parent,name);
        tr.SetPositionAndRotation(t.transform.TransformPoint(position),t.transform.rotation*rotation);
        tr.localScale=Vector3.one;
        return tr;
    }
    static MeshRenderer Draw(Transform tr,Mesh mesh,Material material,bool visible)
    {
        var filter=tr.GetComponent<MeshFilter>();
        if(!filter)filter=tr.gameObject.AddComponent<MeshFilter>();
        filter.sharedMesh=mesh;
        var r=tr.GetComponent<MeshRenderer>();
        if(!r)r=tr.gameObject.AddComponent<MeshRenderer>();
        r.sharedMaterial=material;r.enabled=visible;
        r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;
        r.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
        r.lightProbeUsage=LightProbeUsage.Off;r.reflectionProbeUsage=ReflectionProbeUsage.Off;
        return r;
    }
    static Vector3 OnPrint(float x,float y,float z)=>new Vector3(x-512f,192f-y,z);
    static readonly float[] ClockX={526,569,636,679,756,799};
    static void Slots(Action<int,string,float,float,float,string> assign)
    {
        const string digits="0123456789";
        assign(0,"Gear",146,252,93,"123456RN");
        for(int i=0;i<3;i++)assign(1+i,"Speed "+i,363+74*i,252,93,digits);
        for(int i=0;i<6;i++)assign(4+i,"Clock "+i,ClockX[i],149,43,(i==2||i==4?"012345":digits)+"-");
        for(int i=0;i<3;i++){
            assign(10+i,"Fuel "+i,865+25*i,224,27,i==0?"1":digits);
            assign(13+i,"Hull "+i,865+25*i,268,27,i==0?"1":digits);
        }
        assign(16,"G units",837,311,30,digits);assign(17,"G tenths",879,311,30,digits);
    }
    static int Glyph(char c)=>c=='R'?10:c=='N'?11:c=='-'?12:c-'0';
    static string Key(char c)=>c=='-'?"Dash":c.ToString();

    // These guides are exported with the same console surface as the cutouts and
    // the static switch bezels. All gameplay hit tests use the moving mounts.
    internal static void FitConsole(AztecTruck truck, Transform container)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(ThunderMeshBaker.Author);
        if (!model) throw new InvalidOperationException("Missing console mounting guides in " + ThunderMeshBaker.Author);
        var toChassis = ThunderMeshBaker.AuthorToChassis(model.transform);
        var guides = model.GetComponentsInChildren<Transform>(true)
            .Where(g => g.name.StartsWith("Guide_Console", StringComparison.Ordinal))
            .ToDictionary(g => g.name, g => toChassis.MultiplyPoint3x4(g.position));
        var reset = guides["Guide_ConsoleReset"];
        var face = Quaternion.LookRotation(guides["Guide_ConsoleNormal"] - reset, guides["Guide_ConsoleUp"] - reset);
        var brake = guides["Guide_ConsoleBrake"];
        var lever = Quaternion.LookRotation(guides["Guide_ConsoleBrakeNose"] - brake, Vector3.up);
        Mount(truck, container, "Dashboard reset", reset, face);
        Mount(truck, container, "Transmission selector", guides["Guide_ConsoleMode"], face);
        Mount(truck, container, "Brake foot", brake, lever);
        Mount(truck, container, "Handbrake lever", brake, lever);

        Vector3 off = guides["Guide_ConsoleSlideOff"];
        var slide = Mount(truck, container, "Grapple slide", off, Quaternion.identity);
        var knob = Node(slide, "Carriage");
        knob.localPosition = Vector3.zero;
        knob.localRotation = Quaternion.identity;
        Node(slide, "ON").localPosition = guides["Guide_ConsoleSlideOn"] - off;
        var grab = knob.GetComponent<SphereCollider>();
        if (!grab) grab = knob.gameObject.AddComponent<SphereCollider>();
        grab.center = Vector3.zero;
        grab.radius = Vector3.Distance(off, guides["Guide_ConsoleSlideRadius"]) + .012f;
        grab.isTrigger = true;
        // The controller tests this sphere against the tracked grip. Keep it
        // out of the chassis compound collider and the world's trigger events.
        grab.enabled = false;

        Mount(truck, container, "Passenger stick", guides["Guide_ConsoleGunnerGrip"], Quaternion.identity);
        Mount(truck, container, "Passenger fire cap", guides["Guide_ConsoleGunnerFire"], Quaternion.identity);
        var sightSwitch = Mount(truck, container, "Passenger sight switch", guides["Guide_ConsoleGunnerSight"],
            Quaternion.LookRotation(Vector3.up, Vector3.forward));
        var switchCap = Node(sightSwitch, "Cap");
        switchCap.localPosition = Vector3.zero;
        switchCap.rotation = truck.transform.rotation;

        // Both sights use the four strokes already authored for the grapple.
        var driver = truck.grappleSight.GetComponent<MeshRenderer>();
        const string sightFolder = "Assets/Models/AztecThunder/Truck Sight";
        var ink = AssetDatabase.LoadAssetAtPath<Material>(sightFolder + ".mat");
        if (!ink)
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(sightFolder + ".shader");
            if (!shader) throw new InvalidOperationException("Truck sight shader unavailable.");
            ink = new Material(shader);
            AssetDatabase.CreateAsset(ink, sightFolder + ".mat");
        }
        driver.sharedMaterial = ink;
        var sight = Mount(truck, container, "Passenger crosshair", Vector3.zero, Quaternion.identity);
        sight.gameObject.layer = driver.gameObject.layer;
        var worldScale = driver.transform.lossyScale;
        var parentScale = sight.parent.lossyScale;
        sight.localScale = new Vector3(worldScale.x / parentScale.x, worldScale.y / parentScale.y, worldScale.z / parentScale.z);
        Draw(sight, driver.GetComponent<MeshFilter>().sharedMesh, ink, true).allowOcclusionWhenDynamic = false;
        sight.gameObject.SetActive(false);


    }

    static void Build(AztecTruck t)
    {
        var instrument=Meshes("Instrument meshes.asset");
        var controls=Meshes("Control mechanisms.asset");
        var material=Load<Material>("Workshop finish.mat");
        var bodyFinish=AssetDatabase.LoadAssetAtPath<Material>("Assets/Models/AztecThunder/Thunder Finish.mat");
        if(!bodyFinish)throw new InvalidOperationException("Missing truck cockpit finish.");
        var screen=Load<Material>("Lime instruments.mat");
        var group=Coachwork(t);
        var container=Mount(t,group.transform,CabinName,Vector3.zero,Quaternion.identity);
        FitConsole(t,container);
        var list=new List<Renderer>();
        MeshRenderer Part(Transform tr,string key,Material finish=null){
            var label=Draw(tr,controls[key],finish ? finish : material,true);
            label.lightProbeUsage=LightProbeUsage.BlendProbes;
            label.reflectionProbeUsage=ReflectionProbeUsage.Simple;
            list.Add(label);return label;
        }
        Part(Mount(t,container,"Cast controls",new Vector3(.510f,1.520f,.8259f),Quaternion.identity),"Control mechanisms");
        var housing=Part(Mount(t,container,"Instrument housing",DisplayCentre,Quaternion.identity),"Instrument housing",bodyFinish);
        Part(container.Find("Brake foot"),"Brake foot");
        Part(container.Find("Handbrake lever"),"Handbrake");
        Part(Mount(t,container,"Steering wheel",WheelCentre,WheelAxis),"Handwheel",bodyFinish);
        var reset=container.Find("Dashboard reset");
        var selector=container.Find("Transmission selector");
        Part(Node(reset,"Cap"),"ResetButton");Part(Node(selector,"Cap"),"ModeButton");

        var click=selector.GetComponent<AudioSource>();
        if(!click)click=selector.gameObject.AddComponent<AudioSource>();
        click.clip=Load<AudioClip>("MenuSelect.wav");
        click.playOnAwake=false;click.volume=.2f;click.loop=false;click.spatialBlend=1f;click.dopplerLevel=0;
        click.minDistance=5f;click.maxDistance=20f;click.rolloffMode=AudioRolloffMode.Linear;click.spread=15f;

        var face=Mount(t,container,"Instrument cluster",DisplayCentre,Quaternion.Euler(22,0,0));
        face.localScale=Vector3.one*.00043f;
        Draw(face,instrument["Instrument meshes"],screen,true);
        var print=Mount(t,container,"Distance instruments",DisplayCentre,Quaternion.Euler(22,0,0));
        print.localScale=face.localScale;
        Draw(print,instrument["Distance instruments"],Load<Material>("Distance instruments.mat"),false);
        var speed=Node(face,"Speed");
        var dot=Node(face,"G marker");dot.localPosition=OnPrint(755,311,-1.6f);
        Draw(dot,instrument["Accelerometer dot"],screen,true);
        Slots((slot,name,x,y,h,chars)=>{
            var tr=Node(slot>=1&&slot<=3?speed:face,name);tr.localPosition=OnPrint(x,y,-1.4f);
            tr.localScale=new Vector3(h*.53f,h*.5f,1);
            foreach(char c in chars)Draw(Node(tr,Key(c)),instrument[Key(c)],screen,false);
        });
        // The local cab occupant sees the live face. Mechanical details follow the body LOD.
        var levels=group.GetLODs();
        for(int i=0;i<levels.Length;i++){
            var keep=levels[i].renderers.Where(r=>r&&!r.transform.IsChildOf(container)
                &&!OriginalRim(r)).ToList();
            if(i==0)keep.AddRange(list);
            if(i==1)keep.Add(housing);
            levels[i].renderers=keep.ToArray();
        }
        group.SetLODs(levels);
        FitInteriorTrim(t);
        foreach(var old in t.GetComponentsInChildren<MeshRenderer>(true).Where(OriginalRim))
            old.gameObject.SetActive(false);
        foreach(string path in new[]{"Gauges","StickDisplayCanvas"}){
            var old=t.cockpit.transform.Find(path);if(old)old.gameObject.SetActive(false);
        }
    }
    internal static void FitInteriorTrim(AztecTruck t)
    {
        var group = Coachwork(t);
        var container = group.transform.Find(CabinName);
        var levels = group.GetLODs();
        var meshes = AssetDatabase.LoadAllAssetsAtPath(ThunderMeshBaker.Library).OfType<Mesh>().ToDictionary(m => m.name);
        for (int i = 0; i < levels.Length; i++)
        {
            string name = $"L{i}_Interior";
            var exterior = levels[i].renderers.Single(r => r && r.name == $"L{i}_Body");
            var part = Mount(t, container, name, Vector3.zero, Quaternion.identity);
            var trim = Draw(part, meshes[name], exterior.sharedMaterial, true);
            trim.lightProbeUsage = exterior.lightProbeUsage;
            trim.probeAnchor = exterior.probeAnchor;
            trim.receiveShadows = exterior.receiveShadows;
            trim.reflectionProbeUsage = exterior.reflectionProbeUsage;
            if (!levels[i].renderers.Contains(trim))
                levels[i].renderers = levels[i].renderers.Concat(new Renderer[] { trim }).ToArray();
        }
        if (!container.Find("Passenger sight switch/Cap")) FitConsole(t, container);
        var knob = container.Find("Grapple slide/Carriage");
        var body = levels[0].renderers.Single(r => r && r.name == "L0_Body");
        var knobRenderer = Draw(knob, meshes["L0_GrappleSlider"], body.sharedMaterial, true);
        knobRenderer.lightProbeUsage = LightProbeUsage.BlendProbes;
        knobRenderer.probeAnchor = body.probeAnchor;
        knobRenderer.reflectionProbeUsage = ReflectionProbeUsage.Simple;
        for (int i = 0; i < levels.Length; i++)
            if (!levels[i].renderers.Contains(knobRenderer))
                levels[i].renderers = levels[i].renderers.Concat(new Renderer[] { knobRenderer }).ToArray();
        foreach (var part in new[] { ("Passenger fire cap", "L0_GunnerFireCap"), ("Passenger sight switch/Cap", "L0_GunnerSightCap") })
        {
            var cap = Draw(container.Find(part.Item1), meshes[part.Item2], body.sharedMaterial, true);
            cap.lightProbeUsage = LightProbeUsage.BlendProbes;
            cap.probeAnchor = body.probeAnchor;
            for (int i = 0; i < levels.Length; i++)
                if (!levels[i].renderers.Contains(cap))
                    levels[i].renderers = levels[i].renderers.Concat(new Renderer[] { cap }).ToArray();
        }
        group.SetLODs(levels);
        ThunderCannonSetup.Fit(t);
        container.gameObject.SetActive(false);
    }
    internal static MeshRenderer[] CollectGlyphs(Transform face)
    {
        var glyphs=new MeshRenderer[18*GlyphStride];
        var speed=face.Find("Speed");
        Slots((slot,name,x,y,h,chars)=>{
            var parent=slot>=1&&slot<=3?speed:face;
            foreach(char c in chars)
                glyphs[slot*GlyphStride+Glyph(c)]=parent.Find(name+"/"+Key(c)).GetComponent<MeshRenderer>();
        });
        return glyphs;
    }
    static void Bind(AztecTruck t, FINISHED finish)
    {
        var container=Coachwork(t).transform.Find(CabinName);
        if(!container)throw new InvalidOperationException("Missing fitted cabin in "+t);
        var face=container.Find("Instrument cluster");
        t.instrumentFace=face.GetComponent<MeshRenderer>();
        t.distantInstrumentFace=container.Find("Distance instruments").GetComponent<MeshRenderer>();
        t.speedDigits=face.Find("Speed");t.accelerationDot=face.Find("G marker");
        t.instrumentGlyphs=CollectGlyphs(face);
        t.cabinWheel=container.Find("Steering wheel");
        t.handbrakeLever=container.Find("Handbrake lever");
        t.resetMount=container.Find("Dashboard reset");t.resetCap=t.resetMount.Find("Cap");
        t.modeMount=container.Find("Transmission selector");t.modeCap=t.modeMount.Find("Cap");
        t.switchSound=t.modeMount.GetComponent<AudioSource>();
        t.courseClockFinish=finish;t.courseClockStart=finish?finish.m_TimeStartTrigger:null;
        UdonSharpEditorUtility.CopyProxyToUdon(t);
        var vm=UdonSharpEditorUtility.GetBackingUdonBehaviour(t);
        ((ISerializationCallbackReceiver)vm).OnBeforeSerialize();
        EditorUtility.SetDirty(t);EditorUtility.SetDirty(vm);
        if(PrefabUtility.IsPartOfPrefabInstance(t)){
            PrefabUtility.RecordPrefabInstancePropertyModifications(t);
            PrefabUtility.RecordPrefabInstancePropertyModifications(vm);
        }
    }

    [MenuItem("Aztec Trials/Rebuild cabin controls")]
    static void ApplyInEditor()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var active=SceneManager.GetActiveScene();
        var world=SceneManager.GetSceneByPath(World);
        bool alreadyListed=world.IsValid();
        bool alreadyLoaded=alreadyListed && world.isLoaded;
        if(alreadyLoaded && world.isDirty) {
            EditorUtility.DisplayDialog("Rebuild cabin controls",
                "Save the Aztec world scene before rebuilding its truck bindings.", "OK");
            return;
        }
        try {
            if(!alreadyLoaded)world=EditorSceneManager.OpenScene(World,OpenSceneMode.Additive);
            ApplyTo(world);
        } finally {
            if(active.IsValid() && active.isLoaded)SceneManager.SetActiveScene(active);
            if(!alreadyLoaded && world.IsValid() && world.isLoaded)EditorSceneManager.CloseScene(world,!alreadyListed);
        }
    }

    // Headless project validation starts in the production scene.
    public static void Apply() => ApplyTo(EditorSceneManager.OpenScene(World));

    static void ApplyTo(Scene scene)
    {
        var root=PrefabUtility.LoadPrefabContents(AztecTruckSetup.Prefab);
        try {
            var truck=root.GetComponentInChildren<AztecTruck>(true);
            Build(truck);Bind(truck,null);
            PrefabUtility.SaveAsPrefabAsset(root,AztecTruckSetup.Prefab,out bool saved);
            if(!saved)throw new InvalidOperationException("Could not save cabin setup.");
        }finally{PrefabUtility.UnloadPrefabContents(root);}
        var roots=scene.GetRootGameObjects();
        var finish=roots.SelectMany(r=>r.GetComponentsInChildren<FINISHED>(true)).Single(x=>x.m_TimeStartTrigger);
        var trucks=roots.SelectMany(r=>r.GetComponentsInChildren<AztecTruck>(true))
            .Where(t=>PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t)==AztecTruckSetup.Prefab).ToArray();
        if(trucks.Length!=4)throw new InvalidOperationException("Expected four target trucks, got "+trucks.Length);
        foreach(var truck in trucks)Bind(truck,finish);
        EditorSceneManager.MarkSceneDirty(scene);
        if(!EditorSceneManager.SaveScene(scene))throw new InvalidOperationException("Could not save scene cabin bindings.");
        AssetDatabase.SaveAssets();
    }
}

