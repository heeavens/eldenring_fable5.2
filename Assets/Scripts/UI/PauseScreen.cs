using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Ashfall
{
    /// <summary>Pause menu: resume, graphics settings, showcase teleports, a static controls reference, quit.</summary>
    public class PauseScreen : UiScreen
    {
        // Action, binding pairs. These mirror GameInput.Poll; change both together.
        static readonly string[] KeyboardRows =
        {
            "Move", "W  A  S  D",
            "Look", "Mouse",
            "Roll (backstep when standing still)", "Space, tap",
            "Sprint", "Space, hold",
            "Light attack", "Left Mouse",
            "Heavy attack", "Shift + Left Mouse  /  F",
            "Guard", "Right Mouse",
            "Parry", "Left Ctrl",
            "Lock on", "Q  /  Middle Mouse",
            "Crouch", "C",
            "Interact, mount, dismount", "E",
            "Use item", "R",
            "Cycle items", "Z  /  X  /  Wheel",
            "Whistle for horse", "V",
            "Inventory", "Tab",
            "Pause", "Esc"
        };

        static readonly string[] MountedRows =
        {
            "Strike right", "Left Mouse",
            "Strike left", "Right Mouse",
            "Gallop", "Space, hold"
        };

        static readonly string[] GamepadRows =
        {
            "Move", "Left Stick",
            "Look", "Right Stick",
            "Light attack", "RB",
            "Heavy attack", "RT",
            "Guard", "LB",
            "Parry", "LT",
            "Roll, hold to sprint", "B",
            "Interact", "A",
            "Use item", "X",
            "Whistle for horse", "Y",
            "Lock on", "R3",
            "Crouch", "L3",
            "Cycle items", "D-pad Left  /  Right",
            "Inventory", "View",
            "Pause", "Menu"
        };

        static readonly string[] ShowcaseRows =
        {
            "Teleport to a location", "1 - 8"
        };

        static readonly string[] SettingDescriptions =
        {
            "Window size in pixels. In fullscreen the game renders at this size and stretches it to the monitor.",
            "Fullscreen fills the monitor the window is on.",
            "Renders fewer pixels and upscales them with FSR. Lower this first if a large monitor makes the game stutter.",
            "Medium drops screen-space reflections and contact shadows. Low also drops ambient occlusion, volumetric fog and some grass.",
            "Caps the frame rate. 60 keeps a laptop cooler and quieter.",
            "Back to the pause menu."
        };

        enum Page { Main, Settings, Teleport, Controls }

        RectTransform mainPanel, controlsPanel, settingsPanel, teleportPanel;
        UiMenuList list, settingsList, teleportList;
        Text timeValue, mainFooter, controlsFooter, settingsFooter, settingsHint, teleportFooter;
        Page page;
        int shownSeconds = -1;

        // ------------------------------------------------------------ build
        protected override void OnBuild()
        {
            Backdrop(0.62f);
            BuildMain();
            BuildSettings();
            BuildTeleport();
            BuildControls();
        }

        void BuildMain()
        {
            var panel = UiKit.PanelFrame("Panel", root);
            mainPanel = panel.rectTransform;
            UiKit.Place(mainPanel, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 20f), new Vector2(520f, 582f));

            var title = UiKit.Label("Title", mainPanel, UiKit.Spaced("Paused"), 36, UiKit.Gold, TextAnchor.MiddleCenter);
            UiKit.TL(title.rectTransform, 0f, 36f, 520f, 52f);
            var rule = UiKit.Divider("Rule", mainPanel, 380f);
            rule.rectTransform.anchorMin = rule.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            rule.rectTransform.anchoredPosition = new Vector2(0f, -108f);

            list = new UiMenuList("Options", mainPanel, 400f, 56f, 26);
            UiKit.TL(list.root, 60f, 140f, 400f, 280f);
            list.Add("Resume");
            list.Add("Settings");
            list.Add("Teleport");
            list.Add("Controls");
            list.Add("Quit to Desktop");
            list.Confirmed = Activate;

            var line = UiKit.Line("Line", mainPanel, new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.25f));
            UiKit.TL(line.rectTransform, 84f, 444f, 352f, 1f);
            var timeLabel = UiKit.Label("TimeLabel", mainPanel, "Time on the road", 18, UiKit.Muted, TextAnchor.MiddleLeft);
            UiKit.TL(timeLabel.rectTransform, 84f, 456f, 220f, 30f);
            timeValue = UiKit.Label("TimeValue", mainPanel, "", 18, UiKit.Bone, TextAnchor.MiddleRight);
            UiKit.TL(timeValue.rectTransform, 236f, 456f, 200f, 30f);

            mainFooter = UiKit.Label("Footer", mainPanel, "", 17, UiKit.Muted, TextAnchor.MiddleCenter);
            UiKit.TL(mainFooter.rectTransform, 0f, 524f, 520f, 26f);
        }

        RectTransform SubPanel(string name, string heading, float width, float height)
        {
            var panel = UiKit.PanelFrame(name, root);
            var rt = panel.rectTransform;
            UiKit.Place(rt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 10f), new Vector2(width, height));
            var title = UiKit.Label("Title", rt, UiKit.Spaced(heading), 34, UiKit.Gold, TextAnchor.MiddleCenter);
            UiKit.TL(title.rectTransform, 0f, 32f, width, 50f);
            var rule = UiKit.Divider("Rule", rt, Mathf.Min(420f, width - 120f));
            rule.rectTransform.anchorMin = rule.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            rule.rectTransform.anchoredPosition = new Vector2(0f, -100f);
            return rt;
        }

        void BuildSettings()
        {
            const float width = 760f, height = 620f;
            settingsPanel = SubPanel("Settings", "Settings", width, height);
            settingsList = new UiMenuList("Options", settingsPanel, 640f, 56f, 24);
            UiKit.TL(settingsList.root, 60f, 128f, 640f, 336f);
            settingsList.Add("Resolution");
            settingsList.Add("Display Mode");
            settingsList.Add("Render Scale");
            settingsList.Add("Graphics Quality");
            settingsList.Add("Frame Limit");
            settingsList.Add("Back");
            settingsList.Confirmed = i => ChangeSetting(i, 1);
            settingsList.Highlighted = i => DrawSettingHint();

            settingsHint = UiKit.Label("Hint", settingsPanel, "", 18, UiKit.Muted, TextAnchor.UpperCenter);
            settingsHint.horizontalOverflow = HorizontalWrapMode.Wrap;
            UiKit.TL(settingsHint.rectTransform, 70f, 486f, width - 140f, 64f);

            settingsFooter = UiKit.Label("Footer", settingsPanel, "", 17, UiKit.Muted, TextAnchor.MiddleCenter);
            UiKit.TL(settingsFooter.rectTransform, 0f, height - 52f, width, 26f);
        }

        void BuildTeleport()
        {
            int n = Showcase.Destinations.Length;
            float width = 620f, height = 128f + (n + 1) * 50f + 90f;
            teleportPanel = SubPanel("Teleport", "Teleport", width, height);
            teleportList = new UiMenuList("Places", teleportPanel, 500f, 50f, 23);
            UiKit.TL(teleportList.root, 60f, 128f, 500f, (n + 1) * 50f);
            for (int i = 0; i < n; i++)
            {
                teleportList.Add(Showcase.Destinations[i].name);
                teleportList.SetValue(i, (i + 1).ToString(), UiKit.Muted);
            }
            teleportList.Add("Back");
            teleportList.Confirmed = ChooseTeleport;

            teleportFooter = UiKit.Label("Footer", teleportPanel, "", 17, UiKit.Muted, TextAnchor.MiddleCenter);
            UiKit.TL(teleportFooter.rectTransform, 0f, height - 56f, width, 26f);
        }

        void BuildControls()
        {
            var panel = UiKit.PanelFrame("Controls", root);
            controlsPanel = panel.rectTransform;
            UiKit.Place(controlsPanel, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1320f, 810f));
            // A click anywhere on the sheet goes back, as Cancel does.
            panel.raycastTarget = true;
            var spot = panel.gameObject.AddComponent<UiHotspot>();
            spot.Clicked = OnControlsClicked;

            var title = UiKit.Label("Title", controlsPanel, UiKit.Spaced("Controls"), 34, UiKit.Gold, TextAnchor.MiddleCenter);
            UiKit.TL(title.rectTransform, 0f, 32f, 1320f, 50f);
            var rule = UiKit.Divider("Rule", controlsPanel, 420f);
            rule.rectTransform.anchorMin = rule.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            rule.rectTransform.anchoredPosition = new Vector2(0f, -100f);

            float y = Column(controlsPanel, 60f, 128f, "Keyboard & Mouse", KeyboardRows);
            Column(controlsPanel, 60f, y + 8f, "Mounted", MountedRows);
            float right = Column(controlsPanel, 690f, 128f, "Gamepad", GamepadRows);
            Column(controlsPanel, 690f, right + 8f, "Showcase", ShowcaseRows);

            controlsFooter = UiKit.Label("Footer", controlsPanel, "", 17, UiKit.Muted, TextAnchor.MiddleCenter);
            UiKit.TL(controlsFooter.rectTransform, 0f, 760f, 1320f, 26f);
        }

        static float Column(Transform parent, float x, float y, string header, string[] rows)
        {
            const float width = 570f, rowHeight = 28f;
            var head = UiKit.Label(header, parent, UiKit.Spaced(header), 15, UiKit.Gold, TextAnchor.MiddleLeft);
            UiKit.TL(head.rectTransform, x, y, width, 26f);
            var line = UiKit.Line(header + "Rule", parent, new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.3f));
            UiKit.TL(line.rectTransform, x, y + 30f, width, 1f);
            y += 38f;
            for (int i = 0; i + 1 < rows.Length; i += 2)
            {
                var action = UiKit.Label("Action", parent, rows[i], 19, UiKit.Muted, TextAnchor.MiddleLeft);
                UiKit.TL(action.rectTransform, x, y, 340f, rowHeight);
                var binding = UiKit.Label("Binding", parent, rows[i + 1], 19, UiKit.Bone, TextAnchor.MiddleRight);
                UiKit.TL(binding.rectTransform, x + 250f, y, width - 250f, rowHeight);
                y += rowHeight;
            }
            return y;
        }

        // ------------------------------------------------------------ flow
        protected override void OnOpen()
        {
            list.Select(0);
            shownSeconds = -1;
            ShowPage(Page.Main);
        }

        protected override void OnDeviceChanged() { DrawFooters(); }

        protected override void HandleInput()
        {
            var pad = Gamepad.current;
            bool start = pad != null && pad.startButton.wasPressedThisFrame;
            if (start)
            {
                hud.CloseMenus();
                return;
            }
            switch (page)
            {
                case Page.Controls:
                    if (GameInput.MenuCancel || GameInput.MenuConfirm) ShowPage(Page.Main);
                    return;
                case Page.Settings:
                    if (GameInput.MenuCancel) { ShowPage(Page.Main); return; }
                    if (GameInput.MenuUp) settingsList.Move(-1);
                    if (GameInput.MenuDown) settingsList.Move(1);
                    if (GameInput.MenuLeft) ChangeSetting(settingsList.Selected, -1);
                    if (GameInput.MenuRight) ChangeSetting(settingsList.Selected, 1);
                    if (GameInput.MenuConfirm) ChangeSetting(settingsList.Selected, 1);
                    return;
                case Page.Teleport:
                    if (GameInput.MenuCancel) { ShowPage(Page.Main); return; }
                    if (GameInput.MenuUp) teleportList.Move(-1);
                    if (GameInput.MenuDown) teleportList.Move(1);
                    if (GameInput.MenuConfirm) ChooseTeleport(teleportList.Selected);
                    return;
            }
            if (GameInput.MenuCancel)
            {
                hud.CloseMenus();
                return;
            }
            if (GameInput.MenuUp) list.Move(-1);
            if (GameInput.MenuDown) list.Move(1);
            if (GameInput.MenuConfirm) Activate(list.Selected);
        }

        protected override void OnTick(float dt)
        {
            list.Tick(dt);
            settingsList.Tick(dt);
            teleportList.Tick(dt);
            var gm = GameManager.Instance;
            int seconds = gm != null ? Mathf.FloorToInt(gm.PlayTime) : 0;
            if (seconds == shownSeconds) return;
            shownSeconds = seconds;
            int h = seconds / 3600, m = seconds / 60 % 60, s = seconds % 60;
            timeValue.text = h + ":" + m.ToString("00") + ":" + s.ToString("00");
        }

        void ShowPage(Page next)
        {
            page = next;
            mainPanel.gameObject.SetActive(next == Page.Main);
            settingsPanel.gameObject.SetActive(next == Page.Settings);
            teleportPanel.gameObject.SetActive(next == Page.Teleport);
            controlsPanel.gameObject.SetActive(next == Page.Controls);
            if (next == Page.Settings)
            {
                GraphicsOptions.RefreshDisplay();
                settingsList.Select(0);
                DrawSettings();
            }
            if (next == Page.Teleport) teleportList.Select(0);
            DrawFooters();
        }

        void OnControlsClicked(int index, bool alternate)
        {
            if (IsOpen && page == Page.Controls) ShowPage(Page.Main);
        }

        void Activate(int index)
        {
            if (!IsOpen || page != Page.Main) return;
            switch (index)
            {
                case 0: hud.CloseMenus(); break;
                case 1: ShowPage(Page.Settings); break;
                case 2: ShowPage(Page.Teleport); break;
                case 3: ShowPage(Page.Controls); break;
                case 4: Quit(); break;
            }
        }

        void ChangeSetting(int index, int dir)
        {
            if (!IsOpen || page != Page.Settings) return;
            switch (index)
            {
                case 0: GraphicsOptions.StepResolution(dir); break;
                case 1: GraphicsOptions.StepMode(dir); break;
                case 2: GraphicsOptions.StepScale(dir); break;
                case 3: GraphicsOptions.StepQuality(dir); break;
                case 4: GraphicsOptions.StepFrameLimit(dir); break;
                default:
                    if (dir > 0) ShowPage(Page.Main);
                    return;
            }
            PlayerPrefs.Save();
            DrawSettings();
        }

        void DrawSettings()
        {
            Color v = UiKit.GoldBright;
            settingsList.SetValue(0, "<  " + GraphicsOptions.ResolutionName + "  >", v);
            settingsList.SetValue(1, "<  " + GraphicsOptions.ModeNames[GraphicsOptions.ModeIndex] + "  >", v);
            settingsList.SetValue(2, "<  " + GraphicsOptions.RenderScales[GraphicsOptions.ScaleIndex] + "%  >", v);
            settingsList.SetValue(3, "<  " + GraphicsOptions.QualityNames[GraphicsOptions.QualityIndex] + "  >", v);
            settingsList.SetValue(4, "<  " + GraphicsOptions.FrameLimitName + "  >", v);
            DrawSettingHint();
        }

        void DrawSettingHint()
        {
            int i = settingsList.Selected;
            settingsHint.text = i >= 0 && i < SettingDescriptions.Length ? SettingDescriptions[i] : "";
        }

        void ChooseTeleport(int index)
        {
            if (!IsOpen || page != Page.Teleport) return;
            if (index >= Showcase.Destinations.Length)
            {
                ShowPage(Page.Main);
                return;
            }
            hud.CloseMenus();
            Showcase.Request(index);
        }

        void Quit()
        {
            // Closing first restores time scale and the cursor; in the editor that is all Quit does.
            hud.CloseMenus();
#if !UNITY_EDITOR
            Application.Quit();
#endif
        }

        void DrawFooters()
        {
            if (mainFooter != null)
                mainFooter.text = UiKit.Hint("E", "A", "Choose") + "        " + UiKit.Hint("Esc", "B", "Resume");
            if (controlsFooter != null)
                controlsFooter.text = UiKit.Hint("Esc", "B", "Back");
            if (settingsFooter != null)
                settingsFooter.text = UiKit.Hint("A / D", "D-pad", "Change") + "        " + UiKit.Hint("Esc", "B", "Back");
            if (teleportFooter != null)
                teleportFooter.text = UiKit.Hint("E", "A", "Travel") + (GameInput.UsingGamepad ? "" : "        [1 - 8] Travel from anywhere") + "        " + UiKit.Hint("Esc", "B", "Back");
        }
    }
}
