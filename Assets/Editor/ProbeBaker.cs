using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Adaptive Probe Volume setup and bake for the castle and its approach.
public static class ProbeBaker
{
    public static string Setup()
    {
        var go = GameObject.Find("Probe Volume");
        if (go == null) go = new GameObject("Probe Volume");
        go.transform.position = new Vector3(512f, 82f, 730f);
        var pv = go.GetComponent<ProbeVolume>();
        if (pv == null) pv = go.AddComponent<ProbeVolume>();
        pv.mode = ProbeVolume.Mode.Local;
        pv.size = new Vector3(176f, 76f, 270f);
        var sun = GameObject.Find("Sun");
        if (sun != null) sun.GetComponent<Light>().lightmapBakeType = LightmapBakeType.Mixed;

        const string path = "Assets/Settings/Lighting_Moor.lighting";
        var ls = AssetDatabase.LoadAssetAtPath<LightingSettings>(path);
        if (ls == null)
        {
            ls = new LightingSettings();
            AssetDatabase.CreateAsset(ls, path);
        }
        ls.lightmapper = LightingSettings.Lightmapper.ProgressiveGPU;
        ls.bakedGI = true;
        ls.realtimeGI = false;
        ls.mixedBakeMode = MixedLightingMode.IndirectOnly;
        ls.directSampleCount = 16;
        ls.indirectSampleCount = 96;
        ls.environmentSampleCount = 96;
        ls.maxBounces = 2;
        ls.lightProbeSampleCountMultiplier = 2f;
        EditorUtility.SetDirty(ls);
        Lightmapping.lightingSettings = ls;
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();
        return "probe volume ready";
    }

    public static string Bake()
    {
        if (AdaptiveProbeVolumes.isRunning) return "already running";
        bool started = AdaptiveProbeVolumes.BakeAsync();
        return "bake started=" + started;
    }

    public static string Status()
    {
        return "running=" + AdaptiveProbeVolumes.isRunning + " lightmapping=" + Lightmapping.isRunning + " progress=" + Lightmapping.buildProgress.ToString("0.00");
    }
}
