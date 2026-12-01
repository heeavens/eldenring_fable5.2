using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

// One-time project configuration: switches the project to HDRP and tunes pipeline features.
public static class ProjectSetup
{
    const string HdrpAssetPath = "Assets/Settings/HDRP_Asset.asset";

    public static string EnsureHdrp()
    {
        foreach (var legacy in new[] { "Assets/TutorialInfo", "Assets/Readme.asset" })
            AssetDatabase.DeleteAsset(legacy);
        if (AssetDatabase.IsValidFolder("Assets/Settings") && AssetDatabase.LoadAssetAtPath<HDRenderPipelineAsset>(HdrpAssetPath) == null)
        {
            foreach (var guid in AssetDatabase.FindAssets("", new[] { "Assets/Settings" }))
                AssetDatabase.DeleteAsset(AssetDatabase.GUIDToAssetPath(guid));
        }
        if (!AssetDatabase.IsValidFolder("Assets/Settings")) AssetDatabase.CreateFolder("Assets", "Settings");

        var asset = AssetDatabase.LoadAssetAtPath<HDRenderPipelineAsset>(HdrpAssetPath);
        if (asset == null)
        {
            asset = ScriptableObject.CreateInstance<HDRenderPipelineAsset>();
            AssetDatabase.CreateAsset(asset, HdrpAssetPath);
        }
        GraphicsSettings.defaultRenderPipeline = asset;
        int current = QualitySettings.GetQualityLevel();
        for (int i = 0; i < QualitySettings.names.Length; i++)
        {
            QualitySettings.SetQualityLevel(i, false);
            QualitySettings.renderPipeline = asset;
        }
        QualitySettings.SetQualityLevel(current, false);
        AssetDatabase.SaveAssets();
        return "HDRP asset assigned: " + (GraphicsSettings.defaultRenderPipeline != null);
    }

    public static string DumpProperties(string assetPath, string outFile, int maxDepth)
    {
        var obj = AssetDatabase.LoadMainAssetAtPath(assetPath);
        if (obj == null) return "not found: " + assetPath;
        var so = new SerializedObject(obj);
        var it = so.GetIterator();
        var sb = new StringBuilder();
        while (it.Next(true))
        {
            if (it.depth > maxDepth) continue;
            sb.AppendLine(it.propertyPath + " : " + it.propertyType + ValueOf(it));
        }
        File.WriteAllText(outFile, sb.ToString());
        return "wrote " + outFile;
    }

    static string ValueOf(SerializedProperty p)
    {
        switch (p.propertyType)
        {
            case SerializedPropertyType.Boolean: return " = " + p.boolValue;
            case SerializedPropertyType.Integer: return " = " + p.intValue;
            case SerializedPropertyType.Float: return " = " + p.floatValue;
            case SerializedPropertyType.Enum: return " = " + p.intValue;
            default: return "";
        }
    }

    public static string SetProperties(string assetPath, string[] paths, string[] values)
    {
        var obj = AssetDatabase.LoadMainAssetAtPath(assetPath);
        if (obj == null) return "not found: " + assetPath;
        var so = new SerializedObject(obj);
        var sb = new StringBuilder();
        for (int i = 0; i < paths.Length; i++)
        {
            var p = so.FindProperty(paths[i]);
            if (p == null) { sb.AppendLine("MISSING " + paths[i]); continue; }
            switch (p.propertyType)
            {
                case SerializedPropertyType.Boolean: p.boolValue = values[i] == "true" || values[i] == "1"; break;
                case SerializedPropertyType.Integer:
                case SerializedPropertyType.Enum: p.intValue = int.Parse(values[i]); break;
                case SerializedPropertyType.Float: p.floatValue = float.Parse(values[i], System.Globalization.CultureInfo.InvariantCulture); break;
                default: sb.AppendLine("UNSUPPORTED " + paths[i] + " " + p.propertyType); break;
            }
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(obj);
        AssetDatabase.SaveAssets();
        return sb.Length == 0 ? "ok" : sb.ToString();
    }
}
