using System.Collections.Generic;
using Ashfall;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

// Shared scene scaffolding: lighting, post-processing volume, systems and the player rig.
public static partial class SceneBuilder
{
    public const string SettingsDir = "Assets/Settings/";

    public static T Load<T>(string path) where T : Object { return AssetDatabase.LoadAssetAtPath<T>(path); }

    public static GameObject Spawn(string prefabPath, Vector3 pos, float yaw, Transform parent = null)
    {
        var prefab = Load<GameObject>(prefabPath);
        if (prefab == null) { Debug.LogWarning("Missing prefab " + prefabPath); return null; }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        if (parent != null) go.transform.SetParent(parent, true);
        return go;
    }

    static Material FxMaterial(string name, Texture2D tex, bool additive)
    {
        string path = AssetPipeline.MaterialRoot + "/" + name + ".mat";
        var m = Load<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("Ashfall/Particle"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.shader = Shader.Find("Ashfall/Particle");
        m.SetTexture("_MainTex", tex);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
        m.SetFloat("_Intensity", additive ? 2.2f : 1f);
        m.renderQueue = 3000;
        EditorUtility.SetDirty(m);
        return m;
    }

    public static Texture2D Vfx(string name) { return Load<Texture2D>("Assets/Art/Textures/vfx/" + name + ".png"); }
    public static Material FxAdditive() { return FxMaterial("Fx_Additive", Vfx("vfx_soft"), true); }
    public static Material FxAlpha() { return FxMaterial("Fx_Alpha", Vfx("vfx_smoke"), false); }
    public static Material FxFlame() { return FxMaterial("Fx_Flame", Vfx("vfx_flame"), true); }

    public static VolumeProfile BuildProfile(string name, bool interior)
    {
        string path = SettingsDir + name + ".asset";
        AssetDatabase.DeleteAsset(path);
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, path);
        if (!interior)
        {
            var env = VolumeProfileFactory.CreateVolumeComponent<VisualEnvironment>(profile, false, false);
            env.skyType.Override((int)SkyType.PhysicallyBased);
            env.skyAmbientMode.Override(SkyAmbientMode.Dynamic);
            env.cloudType.Override((int)CloudType.CloudLayer);
            var sky = VolumeProfileFactory.CreateVolumeComponent<PhysicallyBasedSky>(profile, false, false);
            sky.groundTint.Override(new Color(0.16f, 0.15f, 0.13f));
            var clouds = VolumeProfileFactory.CreateVolumeComponent<CloudLayer>(profile, false, false);
            clouds.opacity.Override(0.6f);
            clouds.layerA.opacityR.Override(0.9f);
            clouds.layerA.opacityG.Override(0.6f);
            clouds.layerA.opacityB.Override(0.4f);
            clouds.layerA.altitude.Override(2400f);
            var fog = VolumeProfileFactory.CreateVolumeComponent<Fog>(profile, false, false);
            fog.enabled.Override(true);
            fog.meanFreePath.Override(420f);
            fog.baseHeight.Override(8f);
            fog.maximumHeight.Override(120f);
            fog.albedo.Override(new Color(0.78f, 0.76f, 0.72f));
            fog.enableVolumetricFog.Override(true);
            fog.depthExtent.Override(90f);
            fog.anisotropy.Override(0.55f);
            fog.globalLightProbeDimmer.Override(0.8f);
            var shadows = VolumeProfileFactory.CreateVolumeComponent<HDShadowSettings>(profile, false, false);
            shadows.maxShadowDistance.Override(160f);
            shadows.cascadeShadowSplitCount.Override(4);
            var exposure = VolumeProfileFactory.CreateVolumeComponent<Exposure>(profile, false, false);
            exposure.mode.Override(ExposureMode.Automatic);
            exposure.limitMin.Override(6.5f);
            exposure.limitMax.Override(14f);
            exposure.compensation.Override(0.35f);
            exposure.adaptationSpeedDarkToLight.Override(2.2f);
            exposure.adaptationSpeedLightToDark.Override(1.2f);
        }
        if (interior)
        {
            // Local override for the keep: sky light barely reaches inside, fire carries the scene.
            var ind = VolumeProfileFactory.CreateVolumeComponent<IndirectLightingController>(profile, false, false);
            ind.indirectDiffuseLightingMultiplier.Override(0.12f);
            ind.reflectionLightingMultiplier.Override(0.3f);
            var ifog = VolumeProfileFactory.CreateVolumeComponent<Fog>(profile, false, false);
            ifog.enabled.Override(true);
            ifog.meanFreePath.Override(160f);
            ifog.globalLightProbeDimmer.Override(0.5f);
            ifog.baseHeight.Override(300f);
            ifog.maximumHeight.Override(400f);
            ifog.enableVolumetricFog.Override(true);
            ifog.albedo.Override(new Color(0.8f, 0.72f, 0.62f));
            var iexp = VolumeProfileFactory.CreateVolumeComponent<Exposure>(profile, false, false);
            iexp.limitMin.Override(5.2f);
            iexp.limitMax.Override(7.6f);
            iexp.compensation.Override(0f);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }
        var tone = VolumeProfileFactory.CreateVolumeComponent<Tonemapping>(profile, false, false);
        tone.mode.Override(TonemappingMode.ACES);
        var bloom = VolumeProfileFactory.CreateVolumeComponent<Bloom>(profile, false, false);
        bloom.intensity.Override(0.22f);
        bloom.threshold.Override(1.1f);
        bloom.scatter.Override(0.7f);
        var vignette = VolumeProfileFactory.CreateVolumeComponent<Vignette>(profile, false, false);
        vignette.intensity.Override(0.26f);
        vignette.smoothness.Override(0.45f);
        var blur = VolumeProfileFactory.CreateVolumeComponent<MotionBlur>(profile, false, false);
        blur.intensity.Override(0.35f);
        blur.maximumVelocity.Override(160f);
        var ao = VolumeProfileFactory.CreateVolumeComponent<ScreenSpaceAmbientOcclusion>(profile, false, false);
        ao.intensity.Override(1.4f);
        ao.radius.Override(1.6f);
        var ssr = VolumeProfileFactory.CreateVolumeComponent<ScreenSpaceReflection>(profile, false, false);
        ssr.enabled.Override(true);
        var contact = VolumeProfileFactory.CreateVolumeComponent<ContactShadows>(profile, false, false);
        contact.enable.Override(true);
        contact.length.Override(0.12f);
        var grade = VolumeProfileFactory.CreateVolumeComponent<ColorAdjustments>(profile, false, false);
        grade.contrast.Override(14f);
        grade.saturation.Override(-12f);
        grade.colorFilter.Override(new Color(1f, 0.97f, 0.93f));
        var split = VolumeProfileFactory.CreateVolumeComponent<SplitToning>(profile, false, false);
        split.shadows.Override(new Color(0.42f, 0.5f, 0.55f));
        split.highlights.Override(new Color(0.6f, 0.52f, 0.4f));
        split.balance.Override(-10f);
        var grain = VolumeProfileFactory.CreateVolumeComponent<FilmGrain>(profile, false, false);
        grain.intensity.Override(0.18f);
        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();
        return profile;
    }

    public static Light BuildSun(float elevation, float azimuth, float lux)
    {
        var go = new GameObject("Sun");
        go.transform.rotation = Quaternion.Euler(elevation, azimuth, 0f);
        var light = go.AddComponent<Light>();
        light.type = LightType.Directional;
        light.shadows = LightShadows.Soft;
        var hd = go.AddComponent<HDAdditionalLightData>();
        light.lightUnit = LightUnit.Lux;
        light.intensity = lux;
        light.color = new Color(1f, 0.96f, 0.9f);
        hd.EnableShadows(true);
        hd.SetShadowResolutionLevel(2);
        hd.affectsVolumetric = true;
        hd.volumetricDimmer = 1.2f;
        hd.angularDiameter = 1.2f;
        return light;
    }

    public static Light PointLight(Transform parent, Vector3 localPos, Color color, float lumen, float range, bool shadows)
    {
        var go = new GameObject("Light");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        var light = go.AddComponent<Light>();
        light.type = LightType.Point;
        var hd = go.AddComponent<HDAdditionalLightData>();
        light.lightUnit = LightUnit.Lumen;
        light.intensity = lumen;
        light.color = color;
        light.range = range;
        light.shadows = shadows ? LightShadows.Soft : LightShadows.None;
        hd.EnableShadows(shadows);
        hd.affectsVolumetric = true;
        hd.fadeDistance = 70f;
        hd.shadowFadeDistance = 35f;
        return light;
    }

    public static GameObject BuildGlobalVolume(VolumeProfile profile)
    {
        var go = new GameObject("Global Volume");
        var v = go.AddComponent<Volume>();
        v.isGlobal = true;
        v.sharedProfile = profile;
        return go;
    }

    /// <summary>Player, camera, managers and UI. Returns the player.</summary>
    public static PlayerController BuildSystems(Vector3 start, float yaw)
    {
        var systems = new GameObject("Systems");
        var gm = systems.AddComponent<GameManager>();
        systems.AddComponent<GameHud>();
        systems.AddComponent<AudioManager>();
        systems.AddComponent<KillPlane>();
        var wind = systems.AddComponent<WindController>();
        wind.strength = 0.22f;
        var fx = systems.AddComponent<FxManager>();
        fx.additive = FxAdditive();
        fx.alpha = FxAlpha();
        fx.softTex = Vfx("vfx_soft");
        fx.smokeTex = Vfx("vfx_smoke");
        fx.streakTex = Vfx("vfx_streak");

        var playerGo = Spawn("Assets/Prefabs/Player.prefab", start, yaw);
        var player = playerGo.GetComponent<PlayerController>();
        gm.player = player;
        var startPoint = new GameObject("StartPoint");
        startPoint.transform.SetPositionAndRotation(start, Quaternion.Euler(0, yaw, 0));
        gm.startPoint = startPoint.transform;

        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 4000f;
        var hdCam = camGo.AddComponent<HDAdditionalCameraData>();
        hdCam.antialiasing = HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing;
        // Local volumes live on the trigger layer so they stay out of physics queries and the navmesh.
        hdCam.volumeLayerMask = (1 << Layers.Default) | (1 << Layers.Interact);
        camGo.AddComponent<AudioListener>();
        var tpc = camGo.AddComponent<ThirdPersonCamera>();
        tpc.player = player;
        camGo.transform.position = start + new Vector3(0, 2.2f, -4f);
        return player;
    }

    public static HorseController BuildHorse(Vector3 pos, float yaw)
    {
        var go = Spawn("Assets/Prefabs/Horse.prefab", pos, yaw);
        if (go == null) return null;
        var horse = go.GetComponent<HorseController>();
        var gm = Object.FindAnyObjectByType<GameManager>();
        if (gm != null) gm.horse = horse;
        return horse;
    }

    public static string BuildTestArena()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        BuildSun(32f, 215f, 60000f);
        BuildGlobalVolume(BuildProfile("Volume_Outdoor", false));
        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Ground";
        ground.transform.localScale = new Vector3(12, 1, 12);
        var defs = new Dictionary<string, AssetPipeline.MaterialDef>();
        var mat = Load<Material>(AssetPipeline.MaterialRoot + "/Env_Cobble.mat");
        if (mat != null) ground.GetComponent<Renderer>().sharedMaterial = mat;
        BuildSystems(new Vector3(0, 0.05f, 0), 0f);
        BuildHorse(new Vector3(5, 0.05f, 3), 200f);
        Spawn("Assets/Prefabs/Enemy_Soldier.prefab", new Vector3(-2, 0.05f, 9), 180f);
        Spawn("Assets/Prefabs/Enemy_Guard.prefab", new Vector3(3, 0.05f, 12), 180f);
        Spawn("Assets/Prefabs/Boss_Warden.prefab", new Vector3(-10, 0.05f, 14), 150f);
        EditorSceneManager.SaveScene(scene, "Assets/Scenes/TestArena.unity");
        return "test arena saved";
    }
}
