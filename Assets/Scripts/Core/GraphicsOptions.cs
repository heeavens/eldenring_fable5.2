using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Ashfall
{
    /// <summary>Display and quality options shown in the pause menu. Window size and mode persist through Unity's own
    /// screen preferences; the rest is stored in PlayerPrefs.</summary>
    public static class GraphicsOptions
    {
        public static readonly string[] ModeNames = { "Windowed", "Fullscreen" };
        public static readonly int[] RenderScales = { 100, 85, 75, 67, 50 };
        public static readonly string[] QualityNames = { "High", "Medium", "Low" };
        public static readonly int[] FrameLimits = { 30, 60, 120, -1 };

        static readonly FrameSettingsField[] MediumOff = { FrameSettingsField.SSR, FrameSettingsField.TransparentSSR, FrameSettingsField.ContactShadows };
        static readonly FrameSettingsField[] LowOff =
        {
            FrameSettingsField.SSR, FrameSettingsField.TransparentSSR, FrameSettingsField.ContactShadows,
            FrameSettingsField.SSAO, FrameSettingsField.Volumetrics
        };

        public static List<Vector2Int> Resolutions { get; private set; }
        public static int ResolutionIndex, ModeIndex, ScaleIndex, QualityIndex, FrameIndex;

        static float scalePercent = 100f;
        static Terrain tunedTerrain;
        static float baseDetailDistance, baseDetailDensity;

        public static string ResolutionName
        {
            get
            {
                if (Resolutions == null || ResolutionIndex < 0 || ResolutionIndex >= Resolutions.Count) return Screen.width + " x " + Screen.height;
                var r = Resolutions[ResolutionIndex];
                return r.x + " x " + r.y;
            }
        }

        public static string FrameLimitName { get { int f = FrameLimits[FrameIndex]; return f > 0 ? f + " FPS" : "Unlimited"; } }

        /// <summary>Reads saved options and applies everything except the window, which Unity restores itself.</summary>
        public static void Load()
        {
            ScaleIndex = Mathf.Clamp(PlayerPrefs.GetInt("gfx.scale", 0), 0, RenderScales.Length - 1);
            QualityIndex = Mathf.Clamp(PlayerPrefs.GetInt("gfx.quality", 0), 0, QualityNames.Length - 1);
            FrameIndex = Mathf.Clamp(PlayerPrefs.GetInt("gfx.fps", 2), 0, FrameLimits.Length - 1);
            DynamicResolutionHandler.SetDynamicResScaler(() => scalePercent, DynamicResScalePolicyType.ReturnsPercentage);
            ApplyScale();
            ApplyQuality();
            ApplyFrameLimit();
        }

        /// <summary>Rebuilds the resolution list from the current display and selects the current window size.</summary>
        public static void RefreshDisplay()
        {
            var list = new List<Vector2Int>();
            int maxW = Mathf.Max(Display.main.systemWidth, Screen.currentResolution.width);
            int maxH = Mathf.Max(Display.main.systemHeight, Screen.currentResolution.height);
            foreach (var r in Screen.resolutions) AddUnique(list, r.width, r.height);
            int[] presets = { 1280, 720, 1600, 900, 1920, 1080, 2560, 1440, 3200, 1800, 3840, 2160 };
            for (int i = 0; i + 1 < presets.Length; i += 2)
                if (presets[i] <= maxW && presets[i + 1] <= maxH) AddUnique(list, presets[i], presets[i + 1]);
            AddUnique(list, Screen.width, Screen.height);
            list.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
            Resolutions = list;
            ResolutionIndex = list.IndexOf(new Vector2Int(Screen.width, Screen.height));
            ModeIndex = Screen.fullScreenMode == FullScreenMode.Windowed ? 0 : 1;
        }

        static void AddUnique(List<Vector2Int> list, int w, int h)
        {
            if (w < 640 || h < 360) return;
            var v = new Vector2Int(w, h);
            if (!list.Contains(v)) list.Add(v);
        }

        public static void StepResolution(int dir)
        {
            if (Resolutions == null) RefreshDisplay();
            ResolutionIndex = Wrap(ResolutionIndex + dir, Resolutions.Count);
            ApplyDisplay();
        }

        public static void StepMode(int dir)
        {
            if (Resolutions == null) RefreshDisplay();
            ModeIndex = Wrap(ModeIndex + dir, ModeNames.Length);
            ApplyDisplay();
        }

        public static void StepScale(int dir)
        {
            // The list runs from sharpest to fastest, so "next" means a lower percentage.
            ScaleIndex = Wrap(ScaleIndex + dir, RenderScales.Length);
            PlayerPrefs.SetInt("gfx.scale", ScaleIndex);
            ApplyScale();
        }

        public static void StepQuality(int dir)
        {
            QualityIndex = Wrap(QualityIndex + dir, QualityNames.Length);
            PlayerPrefs.SetInt("gfx.quality", QualityIndex);
            ApplyQuality();
        }

        public static void StepFrameLimit(int dir)
        {
            FrameIndex = Wrap(FrameIndex + dir, FrameLimits.Length);
            PlayerPrefs.SetInt("gfx.fps", FrameIndex);
            ApplyFrameLimit();
        }

        static int Wrap(int i, int n) { return n <= 0 ? 0 : ((i % n) + n) % n; }

        static void ApplyDisplay()
        {
            var r = Resolutions[Mathf.Clamp(ResolutionIndex, 0, Resolutions.Count - 1)];
            Screen.SetResolution(r.x, r.y, ModeIndex == 0 ? FullScreenMode.Windowed : FullScreenMode.FullScreenWindow);
        }

        static void ApplyScale()
        {
            scalePercent = RenderScales[ScaleIndex];
            var cam = Camera.main;
            if (cam == null) return;
            var hd = cam.GetComponent<HDAdditionalCameraData>();
            if (hd != null) hd.allowDynamicResolution = true;
        }

        static void ApplyFrameLimit()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = FrameLimits[FrameIndex];
        }

        static void ApplyQuality()
        {
            var cam = Camera.main;
            var hd = cam != null ? cam.GetComponent<HDAdditionalCameraData>() : null;
            if (hd != null)
            {
                var off = QualityIndex == 2 ? LowOff : QualityIndex == 1 ? MediumOff : new FrameSettingsField[0];
                hd.customRenderingSettings = true;
                foreach (var field in LowOff)
                {
                    // Only switched-off features are overridden, so High keeps the project defaults.
                    bool disable = System.Array.IndexOf(off, field) >= 0;
                    hd.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)field] = disable;
                    if (disable) hd.renderingPathCustomFrameSettings.SetEnabled(field, false);
                }
            }

            var terrain = Terrain.activeTerrain;
            if (terrain != null)
            {
                if (tunedTerrain != terrain)
                {
                    tunedTerrain = terrain;
                    baseDetailDistance = terrain.detailObjectDistance;
                    baseDetailDensity = terrain.detailObjectDensity;
                }
                terrain.detailObjectDistance = baseDetailDistance * (QualityIndex == 0 ? 1f : QualityIndex == 1 ? 0.75f : 0.5f);
                terrain.detailObjectDensity = baseDetailDensity * (QualityIndex == 2 ? 0.6f : 1f);
            }
        }
    }
}
