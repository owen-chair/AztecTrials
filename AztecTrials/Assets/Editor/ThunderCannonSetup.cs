using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using VRC.SDK3.Components;

/// <summary>Author the passenger's flush magazine display and the pooled audio/visual effects on the shared truck.</summary>
internal static class ThunderCannonSetup
{
    internal const string Folder = "Assets/Models/AztecThunder/Cannon/";
    internal const int VoiceCount = 5, TracerCount = 8;

    static T Asset<T>(string name) where T : UnityEngine.Object
    {
        var asset = AssetDatabase.LoadAssetAtPath<T>(Folder + name);
        return asset ? asset : throw new InvalidOperationException("Missing cannon asset " + name);
    }

    static Transform Child(Transform parent, string name)
    {
        var t = parent.Find(name);
        if (!t)
        {
            t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.gameObject.layer = parent.gameObject.layer;
        }
        return t;
    }

    static T Part<T>(Transform t) where T : Component
    {
        var component = t.GetComponent<T>();
        return component ? component : t.gameObject.AddComponent<T>();
    }

    static Material MaterialFor(string file, string shader)
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(Folder + file);
        if (!material)
        {
            material = new Material(Asset<Shader>(shader));
            AssetDatabase.CreateAsset(material, Folder + file);
        }
        return material;
    }

    static AudioSource Voice(Transform parent, string name, string file, float volume, float reach)
    {
        var voice = Part<AudioSource>(Child(parent, name));
        voice.clip = Asset<AudioClip>(file + ".wav");
        voice.playOnAwake = voice.loop = false;
        voice.spatialBlend = 1; voice.dopplerLevel = 0;
        voice.rolloffMode = AudioRolloffMode.Custom;
        voice.minDistance = 5; voice.maxDistance = reach;
        voice.SetCustomCurve(AudioSourceCurveType.CustomRolloff, new AnimationCurve(
            new Keyframe(0,1), new Keyframe(5f/reach,1), new Keyframe(.34f,.32f),
            new Keyframe(.72f,.09f), new Keyframe(1,0)));
        var spatial = Part<VRCSpatialAudioSource>(voice.transform);
        spatial.EnableSpatialization = true;
        spatial.UseAudioSourceVolumeCurve = true;
        spatial.Gain = 0; spatial.Near = 1; spatial.Far = reach;
        voice.volume = volume;
        return voice;
    }

    static void ImportClips()
    {
        foreach (string name in new[] { "autocannon", "reload", "explosion_near", "explosion_distant" })
        {
            var importer = (AudioImporter)AssetImporter.GetAtPath(Folder + name + ".wav");
            var settings = importer.defaultSampleSettings;
            if (importer.forceToMono && settings.compressionFormat == AudioCompressionFormat.ADPCM) continue;
            importer.forceToMono = true;
            settings.loadType = AudioClipLoadType.DecompressOnLoad;
            settings.compressionFormat = AudioCompressionFormat.ADPCM;
            settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            importer.defaultSampleSettings = settings;
            importer.SaveAndReimport();
        }
    }

    static void RenderSettings(Renderer r)
    {
        r.receiveShadows = false;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.lightProbeUsage = LightProbeUsage.Off;
        r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
    }

    static Mesh FlashMesh()
    {
        string path = Folder + "Muzzle flash.asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (mesh) return mesh;
        // Three intersecting ribbons share a bright throat and taper down the firing axis.
        var vertices = new System.Collections.Generic.List<Vector3>();
        var uv = new System.Collections.Generic.List<Vector2>();
        var colours = new System.Collections.Generic.List<Color>();
        var indices = new System.Collections.Generic.List<int>();
        for (int face = 0; face < 3; face++)
        {
            Vector3 across = Quaternion.AngleAxis(face * 60f, Vector3.forward) * Vector3.right;
            int start = vertices.Count;
            float length = .35f + face * .045f;
            for (int row = 0; row < 4; row++)
            {
                float z = row == 0 ? -.012f : row == 1 ? .060f : row == 2 ? .160f : length;
                float width = row == 0 ? .026f : row == 1 ? .071f : row == 2 ? .050f : .005f;
                float along = row == 0 ? .27f : row == 1 ? .44f : row == 2 ? .60f : .96f;
                var color = row < 2 ? new Color(1,.79f,.37f,.91f) : new Color(1,.35f,.045f,.72f);
                vertices.Add(Vector3.forward*z - across*width); vertices.Add(Vector3.forward*z + across*width);
                uv.Add(new Vector2(0,along)); uv.Add(new Vector2(1,along));
                colours.Add(color); colours.Add(color);
                if (row==0) continue;
                int n=start+row*2; indices.Add(n-2); indices.Add(n); indices.Add(n-1);
                indices.Add(n-1); indices.Add(n); indices.Add(n+1);
            }
        }
        mesh = new Mesh { name = "Muzzle flash" };
        mesh.SetVertices(vertices); mesh.SetUVs(0,uv); mesh.SetColors(colours); mesh.SetTriangles(indices,0);
        mesh.RecalculateBounds(); AssetDatabase.CreateAsset(mesh,path);
        return mesh;
    }


    static void Burst(Transform bank, string name, Material mat, Vector2 life, Vector2 speed,
        Vector2 size, float cone, Color dark, Color light, bool smoke, bool streak, int budget)
    {
        var ps = Part<ParticleSystem>(Child(bank,name));
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false; main.loop = false; main.duration = 2;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        main.maxParticles = budget;
        main.startLifetime = new ParticleSystem.MinMaxCurve(life.x,life.y);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x,speed.y);
        main.startSize = new ParticleSystem.MinMaxCurve(size.x,size.y);
        main.startColor = new ParticleSystem.MinMaxGradient(dark,light);
        main.startRotation = smoke ? new ParticleSystem.MinMaxCurve(-3.14f,3.14f) : new ParticleSystem.MinMaxCurve(0);
        main.gravityModifier = smoke ? -.075f : streak ? .8f : 0;
        var emission = ps.emission; emission.enabled = false;
        var shape = ps.shape; shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = cone; shape.radius = smoke ? .11f : .025f; shape.rotation = Vector3.zero;
        var sizeOver = ps.sizeOverLifetime; sizeOver.enabled = true;
        sizeOver.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0,smoke ? .43f : 1,1,smoke ? 1.7f : .32f));
        var col = ps.colorOverLifetime; col.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(Color.white,0), new GradientColorKey(Color.white,1) },
            new[] { new GradientAlphaKey(1,0), new GradientAlphaKey(smoke ? .72f : 1,.32f), new GradientAlphaKey(0,1) });
        col.color = gradient;
        if (smoke)
        {
            var texture = ps.textureSheetAnimation; texture.enabled = true; texture.numTilesX = 4; texture.numTilesY = 1;
            texture.startFrame = new ParticleSystem.MinMaxCurve(0,.749f); texture.frameOverTime = 0;
            var spin = ps.rotationOverLifetime; spin.enabled = true; spin.z = new ParticleSystem.MinMaxCurve(-.8f,.8f);
        }
        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = streak ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
        r.velocityScale = streak ? .039f : 0; r.lengthScale = 1.5f; r.sharedMaterial = mat;
        RenderSettings(r);
    }

    internal static void Fit(AztecTruck t)
    {
        ImportClips();
        var bank = Child(t.transform,"Cannon effects");
        var hot = MaterialFor("Cannon light.mat","Cannon light.shader");
        var smoke = Asset<Material>("Engine plume.mat");
        Color amber = new Color(1,.39f,.08f), gold = new Color(1,.8f,.37f);
        Burst(bank,"Impact flash",hot,new Vector2(.07f,.14f),new Vector2(.2f,1.5f),new Vector2(.65f,1.05f),52,amber,gold,false,false,8);
        Burst(bank,"Fragments",hot,new Vector2(.16f,.46f),new Vector2(3.2f,8.8f),new Vector2(.025f,.049f),67,amber,gold,false,true,48);
        Burst(bank,"Dust",smoke,new Vector2(.56f,1.1f),new Vector2(.75f,2.9f),new Vector2(.58f,1.05f),54,
            new Color(.28f,.245f,.21f,.80f),new Color(.65f,.57f,.46f,.80f),true,false,32);
        Burst(bank,"Muzzle haze",smoke,new Vector2(.21f,.44f),new Vector2(.55f,1.45f),new Vector2(.21f,.36f),25,
            new Color(.38f,.36f,.33f,.55f),new Color(.66f,.62f,.54f,.54f),true,false,8);

        var slide = Child(t.gunPivot,"Barrel slide");
        var tip = Child(slide,"Flash at tip");
        tip.SetPositionAndRotation(t.muzzle.position,t.muzzle.rotation);
        Part<MeshFilter>(tip).sharedMesh = FlashMesh();
        var flash = Part<MeshRenderer>(tip);
        flash.sharedMaterial = hot; RenderSettings(flash); flash.enabled = false;
        var group = t.GetComponentsInChildren<LODGroup>(true).Single(g=>g.name=="Thunder coachwork");
        var lods = group.GetLODs();
        var meshes = AssetDatabase.LoadAllAssetsAtPath(ThunderMeshBaker.Library).OfType<Mesh>().ToDictionary(m=>m.name);
        for (int n=0;n<lods.Length;n++)
        {
            var receiver = t.gunPivot.Find($"L{n}_Elevation").GetComponent<MeshRenderer>();
            string key = $"L{n}_Barrel";
            var tr = Child(slide,key);
            tr.localPosition = receiver.transform.localPosition;
            tr.localRotation = receiver.transform.localRotation;
            Part<MeshFilter>(tr).sharedMesh = meshes[key];
            var barrel = Part<MeshRenderer>(tr);
            barrel.sharedMaterial = receiver.sharedMaterial;
            barrel.shadowCastingMode = receiver.shadowCastingMode;
            barrel.lightProbeUsage = receiver.lightProbeUsage;
            barrel.probeAnchor = receiver.probeAnchor;
            if (!lods[n].renderers.Contains(barrel)) lods[n].renderers = lods[n].renderers.Append(barrel).ToArray();
        }
        group.SetLODs(lods);
        // Keep inherited attachment paths for scene overrides. Retire the particle collision and continuous audio.
        var old = t.gunPivot.Find("Gunparticles_SideGun");
        if (old) old.gameObject.SetActive(false);
        if (t.ammoBar) t.ammoBar.gameObject.SetActive(false);

        Voice(t.gunPivot,"Cannon report","autocannon",.82f,135);
        Voice(t.gunPivot,"Magazine reload","reload",.76f,28);
        var voices = Child(bank,"Impacts");
        for(int n=0;n<VoiceCount;n++)
        {
            var slot = Child(voices,n.ToString());
            Voice(slot,"Near","explosion_near",.88f,110);
            Voice(slot,"Far","explosion_distant",.89f,155);
        }
        var traces = Child(bank,"Tracers");
        for(int n=0;n<TracerCount;n++)
        {
            var line = Part<LineRenderer>(Child(traces,n.ToString()));
            line.useWorldSpace = true; line.positionCount = 2;
            line.alignment = LineAlignment.View; line.textureMode = LineTextureMode.Stretch;
            line.startWidth = .048f; line.endWidth = .085f;
            line.startColor = new Color(1,.27f,.035f,.57f); line.endColor = gold;
            line.sharedMaterial = hot; RenderSettings(line); line.enabled=false;
        }

        var screen = Child(t.cabinWheel.parent,"Magazine display");
        screen.localPosition = new Vector3(-.1085f,1.3918f,.499f);
        screen.localRotation = Quaternion.Euler(90,0,0);
        screen.localScale = new Vector3(.164f,.096f,1);
        Part<MeshFilter>(screen).sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
        var face = Part<MeshRenderer>(screen);
        var lcd = MaterialFor("Magazine screen.mat","Magazine.shader");
        lcd.mainTexture = Asset<Texture2D>("Magazine pages.png");
        EditorUtility.SetDirty(lcd); face.sharedMaterial=lcd; RenderSettings(face);
    }
}
