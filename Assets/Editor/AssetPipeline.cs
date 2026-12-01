using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

// Import rules for Blender exports and Poly Haven texture sets, plus the HDRP material library.
public class AssetPipeline : AssetPostprocessor
{
    const string TextureRoot = "Assets/Art/Textures";
    const string ModelRoot = "Assets/Art/Models";
    public const string MaterialRoot = "Assets/Art/Materials";

    [Serializable] class ClipMeta { public string name; public float length; public bool loop; }
    [Serializable] class ClipMetaFile { public ClipMeta[] clips; }

    void OnPreprocessTexture()
    {
        if (assetPath.StartsWith("Assets/Resources/Icons"))
        {
            var icon = (TextureImporter)assetImporter;
            icon.textureType = TextureImporterType.Sprite;
            icon.spriteImportMode = SpriteImportMode.Single;
            icon.mipmapEnabled = false;
            icon.alphaIsTransparency = true;
            return;
        }
        if (!assetPath.StartsWith(TextureRoot)) return;
        var ti = (TextureImporter)assetImporter;
        string file = Path.GetFileNameWithoutExtension(assetPath);
        ti.anisoLevel = 8;
        ti.mipmapEnabled = true;
        ti.maxTextureSize = 2048;
        if (file.EndsWith("_nor"))
        {
            ti.textureType = TextureImporterType.NormalMap;
        }
        else if (file.EndsWith("_mask"))
        {
            ti.sRGBTexture = false;
        }
        else if (assetPath.EndsWith(".png"))
        {
            ti.alphaIsTransparency = true;
            ti.mipMapsPreserveCoverage = true;
            ti.alphaTestReferenceValue = 0.4f;
        }
    }

    void OnPreprocessModel()
    {
        if (!assetPath.StartsWith(ModelRoot)) return;
        var mi = (ModelImporter)assetImporter;
        mi.importCameras = false;
        mi.importLights = false;
        mi.importBlendShapes = false;
        mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        // Name by material, not by the first texture, so library remapping finds a stable key.
        mi.materialName = ModelImporterMaterialName.BasedOnMaterialName;
        mi.materialSearch = ModelImporterMaterialSearch.Local;
        bool character = assetPath.Contains("/Characters/") || assetPath.Contains("/Creatures/");
        if (character)
        {
            mi.animationType = ModelImporterAnimationType.Generic;
            // Keep the file root so animation-only files share transform paths with the meshes.
            mi.preserveHierarchy = true;
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            mi.motionNodeName = "Armature/Root";
            mi.optimizeGameObjects = false;
            mi.importAnimation = assetPath.Contains("_Anims");
            mi.animationCompression = ModelImporterAnimationCompression.KeyframeReduction;
            mi.animationRotationError = 0.2f;
            mi.animationPositionError = 0.2f;
        }
        else
        {
            mi.animationType = ModelImporterAnimationType.None;
            mi.importAnimation = false;
        }
    }

    void OnPreprocessAnimation()
    {
        if (!assetPath.StartsWith(ModelRoot) || !assetPath.Contains("_Anims")) return;
        var mi = (ModelImporter)assetImporter;
        var loops = new HashSet<string>();
        string metaName = assetPath.Contains("Horse") ? "anim_meta_horse" : "anim_meta";
        string metaPath = "Assets/Resources/" + metaName + ".json";
        if (File.Exists(metaPath))
        {
            var meta = JsonUtility.FromJson<ClipMetaFile>(File.ReadAllText(metaPath));
            foreach (var c in meta.clips) if (c.loop) loops.Add(c.name);
        }
        var clips = mi.defaultClipAnimations;
        foreach (var c in clips)
        {
            int bar = c.name.LastIndexOf('|');
            if (bar >= 0) c.name = c.name.Substring(bar + 1);
            c.loopTime = loops.Contains(c.name);
            c.loopPose = false;
            c.lockRootRotation = true;
            c.keepOriginalOrientation = true;
            c.lockRootHeightY = true;
            c.keepOriginalPositionY = true;
            c.lockRootPositionXZ = false;
            c.keepOriginalPositionXZ = true;
        }
        mi.clipAnimations = clips;
    }

    // ---------------------------------------------------------------- material library
    [Serializable]
    public class MaterialDef
    {
        public string name;
        public string set = "";
        public float[] tint = { 1, 1, 1 };
        public float size = 0;            // metres covered by one tile; 0 = from the texture set
        public float metallic = -1;       // -1 = from mask map
        public float smoothMin = 0, smoothMax = 1;
        public float normalScale = 1;
        public bool doubleSided;
        public int normalMode = 1;        // double-sided normals: 0 flip, 1 mirror, 2 none
        public float alphaClip = 0;
        public float[] emissive;          // linear rgb, already multiplied by intensity
        public bool triplanar;
        public bool noTextures;
        public bool wind;                 // use the wind-animated Lit variant
        public float windHeight = 1f, windAmount = 1f, windFlutter = 0f, windBase = 0f;
    }
    [Serializable] class MaterialFile { public MaterialDef[] materials; }
    [Serializable] public class SetDef { public string name; public float size; public bool alpha; public bool tiling; }
    [Serializable] class SetFile { public SetDef[] sets; }

    static Dictionary<string, SetDef> LoadSets()
    {
        var result = new Dictionary<string, SetDef>();
        if (!Directory.Exists(TextureRoot)) return result;
        foreach (var path in Directory.GetFiles(TextureRoot, "sets*.json"))
            foreach (var s in JsonUtility.FromJson<SetFile>(File.ReadAllText(path)).sets) result[s.name] = s;
        return result;
    }

    static Dictionary<string, MaterialDef> LoadDefs()
    {
        var result = new Dictionary<string, MaterialDef>();
        foreach (var file in Directory.GetFiles("Assets/Art", "materials*.json"))
            foreach (var d in JsonUtility.FromJson<MaterialFile>(File.ReadAllText(file)).materials) result[d.name] = d;
        return result;
    }

    static Texture2D Tex(string set, string suffix)
    {
        foreach (var ext in new[] { ".png", ".jpg" })
        {
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(TextureRoot + "/" + set + "/" + set + suffix + ext);
            if (t != null) return t;
        }
        return null;
    }

    public static Material GetOrCreate(string name, Dictionary<string, MaterialDef> defs, Dictionary<string, SetDef> sets)
    {
        if (!AssetDatabase.IsValidFolder(MaterialRoot))
        {
            Directory.CreateDirectory(MaterialRoot);
            AssetDatabase.Refresh();
        }
        string path = MaterialRoot + "/" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        bool created = mat == null;
        if (created) mat = new Material(Shader.Find("HDRP/Lit"));
        MaterialDef def;
        if (!defs.TryGetValue(name, out def))
        {
            def = new MaterialDef { name = name, set = sets.ContainsKey(name) ? name : "" };
            if (sets.ContainsKey(name) && sets[name].alpha) { def.alphaClip = 0.4f; def.doubleSided = true; }
        }
        var wanted = Shader.Find(def.wind ? "Ashfall/LitWind" : "HDRP/Lit");
        if (wanted != null && mat.shader != wanted) mat.shader = wanted;
        Apply(mat, def, sets);
        if (created) AssetDatabase.CreateAsset(mat, path);
        else EditorUtility.SetDirty(mat);
        return mat;
    }

    static void Apply(Material mat, MaterialDef def, Dictionary<string, SetDef> sets)
    {
        var tint = new Color(def.tint[0], def.tint[1], def.tint[2], 1);
        mat.SetColor("_BaseColor", tint);
        SetDef set;
        sets.TryGetValue(def.set ?? "", out set);
        Texture2D diff = null, nor = null, mask = null;
        if (!string.IsNullOrEmpty(def.set))
        {
            diff = def.noTextures ? null : Tex(def.set, "_diff");
            nor = Tex(def.set, "_nor");
            mask = Tex(def.set, "_mask");
        }
        mat.SetTexture("_BaseColorMap", diff);
        mat.SetTexture("_NormalMap", nor);
        mat.SetTexture("_MaskMap", mask);
        mat.SetFloat("_NormalScale", def.normalScale);
        float size = def.size > 0 ? def.size : (set != null && set.tiling ? set.size : 1f);
        float tiling = 1f / Mathf.Max(0.01f, size);
        mat.SetTextureScale("_BaseColorMap", new Vector2(tiling, tiling));
        mat.SetFloat("_TexWorldScale", tiling);
        mat.SetFloat("_UVBase", def.triplanar ? 5 : 0);
        if (mask != null)
        {
            mat.SetFloat("_Metallic", def.metallic >= 0 ? def.metallic : 1f);
            mat.SetFloat("_MetallicRemapMin", def.metallic >= 0 ? def.metallic : 0f);
            mat.SetFloat("_MetallicRemapMax", def.metallic >= 0 ? def.metallic : 1f);
            mat.SetFloat("_SmoothnessRemapMin", def.smoothMin);
            mat.SetFloat("_SmoothnessRemapMax", def.smoothMax);
        }
        else
        {
            mat.SetFloat("_Metallic", Mathf.Max(0, def.metallic));
            mat.SetFloat("_Smoothness", def.smoothMax < 1 ? def.smoothMax : 0.35f);
        }
        mat.SetFloat("_DoubleSidedEnable", def.doubleSided ? 1 : 0);
        mat.SetFloat("_DoubleSidedNormalMode", def.normalMode);
        mat.SetFloat("_AlphaCutoffEnable", def.alphaClip > 0 ? 1 : 0);
        mat.SetFloat("_AlphaCutoff", def.alphaClip);
        if (def.emissive != null && def.emissive.Length == 3)
        {
            mat.SetColor("_EmissiveColor", new Color(def.emissive[0], def.emissive[1], def.emissive[2], 1));
            mat.SetFloat("_EmissiveExposureWeight", 0.6f);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
        }
        else
        {
            mat.SetColor("_EmissiveColor", Color.black);
        }
        mat.enableInstancing = true;
        if (def.wind)
        {
            mat.SetFloat("_WindBase", def.windBase);
            mat.SetFloat("_WindHeight", def.windHeight);
            mat.SetFloat("_WindAmount", def.windAmount);
            mat.SetFloat("_WindFlutter", def.windFlutter);
        }
        HDMaterial.ValidateMaterial(mat);
    }

    public static string BuildMaterials()
    {
        var defs = LoadDefs();
        var sets = LoadSets();
        foreach (var d in defs.Values) GetOrCreate(d.name, defs, sets);
        AssetDatabase.SaveAssets();
        return "materials: " + defs.Count + " defs, " + sets.Count + " texture sets";
    }

    // Points every embedded FBX material at the library material of the same name.
    public static string RemapModels(string folder)
    {
        var defs = LoadDefs();
        var sets = LoadSets();
        int count = 0;
        var missing = new HashSet<string>();
        foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { folder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var mi = AssetImporter.GetAtPath(path) as ModelImporter;
            if (mi == null) continue;
            bool changed = false;
            var map = mi.GetExternalObjectMap();
            // Source names come from the file itself; embedded sub-assets can be renamed by the pipeline.
            var prop = typeof(ModelImporter).GetProperty("sourceMaterials", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            var sources = prop != null ? prop.GetValue(mi, null) as AssetImporter.SourceAssetIdentifier[] : null;
            if (sources == null) continue;
            foreach (var id in sources)
            {
                if (string.IsNullOrEmpty(id.name)) continue;
                if (!defs.ContainsKey(id.name) && !sets.ContainsKey(id.name)) missing.Add(id.name);
                var lib = GetOrCreate(id.name, defs, sets);
                UnityEngine.Object current;
                if (map.TryGetValue(id, out current) && current == lib) continue;
                mi.AddRemap(id, lib);
                changed = true;
            }
            if (changed)
            {
                mi.SaveAndReimport();
                count++;
            }
        }
        AssetDatabase.SaveAssets();
        return "remapped " + count + " models" + (missing.Count > 0 ? "; undefined: " + string.Join(",", missing.ToArray()) : "");
    }
}
