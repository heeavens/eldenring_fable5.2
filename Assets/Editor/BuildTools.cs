using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

// Command-line entry points: Unity -batchmode -projectPath <project> -executeMethod BuildTools.BuildMac -quit
public static class BuildTools
{
    const string ScenePath = "Assets/Scenes/AshenMoor.unity";

    public static void BuildMac()
    {
        string resultPath = Path.GetFullPath("Logs/build_result.txt");
        File.WriteAllText(resultPath, "RUNNING " + DateTime.Now);
        try { ShowcaseAssets.BuildCinderSword(); RenderCinderPreview(); }
        catch (Exception e) { Debug.LogWarning("Cinder preview failed: " + e.Message); }

        var opts = new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = Path.GetFullPath("Builds/AshfallVigil.app"),
            target = BuildTarget.StandaloneOSX,
            options = BuildOptions.None
        };
        var report = BuildPipeline.BuildPlayer(opts);
        var s = report.summary;
        File.WriteAllText(resultPath, s.result + " | errors=" + s.totalErrors + " | size=" + (s.totalSize / 1048576) + " MB | time=" + s.totalTime);
        EditorApplication.Exit(s.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? 0 : 1);
    }

    // Unity clears Temp on exit, so command-line results go to Logs.
    public static void PreviewOnly()
    {
        ShowcaseAssets.BuildCinderSword();
        RenderCinderPreview();
        EditorApplication.Exit(0);
    }

    /// <summary>Renders the Cinderbrand against the moor so its glow can be checked without opening the editor.</summary>
    public static void RenderCinderPreview()
    {
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var prefab = Resources.Load<GameObject>("Props/Sword_Cinder");
        var sword = UnityEngine.Object.Instantiate(prefab, new Vector3(512f, 61.2f, 552f), Quaternion.Euler(0f, 0f, -35f));
        var camGo = new GameObject("PreviewCamera");
        camGo.transform.position = new Vector3(512.25f, 61.55f, 550.9f);
        camGo.transform.LookAt(new Vector3(512.15f, 61.5f, 552f));
        var cam = camGo.AddComponent<Camera>();
        cam.fieldOfView = 40f;
        cam.nearClipPlane = 0.05f;
        camGo.AddComponent<HDAdditionalCameraData>();
        var rt = new RenderTexture(960, 540, 24, RenderTextureFormat.ARGB32);
        cam.targetTexture = rt;
        for (int i = 0; i < 8; i++) cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        tex.Apply();
        RenderTexture.active = null;
        File.WriteAllBytes(Path.GetFullPath("Logs/cinder_preview.png"), tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(sword);
        UnityEngine.Object.DestroyImmediate(camGo);
        rt.Release();
    }
}
