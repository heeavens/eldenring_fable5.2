using UnityEngine;
using UnityEngine.UI;

namespace Ashfall
{
    /// <summary>Wayfire menu: level up or leave. Time keeps running, so it sits to one side of the kneeling player.</summary>
    public class RestScreen : UiScreen
    {
        static readonly string[] AttributeIds = { "vigor", "endurance", "strength" };
        static readonly string[] AttributeNames = { "Vigor", "Endurance", "Strength" };
        static readonly string[] AttributeNotes =
        {
            "Vigor hardens the body. Raises maximum health.",
            "Endurance deepens the breath. Raises maximum stamina.",
            "Strength steadies the arm. Raises the damage of every blow."
        };
        static readonly string[] MainNotes =
        {
            "Feed embers to the fire and be made stronger.",
            "Rise, and return to the road."
        };
        static readonly string[] PairNames = { "Level", "Max Health", "Max Stamina", "Attack", "Cost", "Embers held" };
        const string Arrow = "  »  ";

        public Wayfire Wayfire;
        public override bool PausesGame { get { return false; } }

        Text title, status, footer, mainNote, mainEmbers, mainCost, levelNote;
        RectTransform mainView, levelView;
        UiMenuList mainList, levelList;
        readonly Text[] pairValues = new Text[6];
        bool levelOpen;
        float statusTimer;
        int shownEmbers = -1, shownLevel = -1;

        // ------------------------------------------------------------ build
        protected override void OnBuild()
        {
            Backdrop(0.26f);
            var panel = UiKit.PanelFrame("Panel", root);
            UiKit.Place(panel.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(110f, 10f), new Vector2(580f, 660f));
            var p = panel.transform;

            var caption = UiKit.Label("Caption", p, UiKit.Spaced("Wayfire"), 15, UiKit.Muted, TextAnchor.MiddleCenter);
            UiKit.TL(caption.rectTransform, 0f, 30f, 580f, 22f);
            title = UiKit.Label("Title", p, "", 32, UiKit.Gold, TextAnchor.MiddleCenter);
            title.horizontalOverflow = HorizontalWrapMode.Wrap;
            title.verticalOverflow = VerticalWrapMode.Truncate;
            title.resizeTextForBestFit = true;
            title.resizeTextMinSize = 16;
            title.resizeTextMaxSize = 32;
            UiKit.TL(title.rectTransform, 40f, 54f, 500f, 54f);
            var rule = UiKit.Divider("Rule", p, 420f);
            rule.rectTransform.anchorMin = rule.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            rule.rectTransform.anchoredPosition = new Vector2(0f, -128f);

            BuildMain(p);
            BuildLevel(p);

            status = UiKit.Label("Status", p, "", 18, UiKit.Gold, TextAnchor.MiddleCenter);
            UiKit.TL(status.rectTransform, 0f, 584f, 580f, 28f);
            footer = UiKit.Label("Footer", p, "", 17, UiKit.Muted, TextAnchor.MiddleCenter);
            UiKit.TL(footer.rectTransform, 0f, 614f, 580f, 26f);
        }

        void BuildMain(Transform panel)
        {
            mainView = UiKit.Rect("Main", panel);
            UiKit.TL(mainView, 0f, 150f, 580f, 430f);
            mainList = new UiMenuList("Options", mainView, 460f, 54f, 26);
            UiKit.TL(mainList.root, 60f, 10f, 460f, 108f);
            mainList.Add("Level Up");
            mainList.Add("Leave");
            mainList.Confirmed = ActivateMain;
            mainList.Highlighted = OnMainHighlighted;

            mainNote = UiKit.Label("Note", mainView, MainNotes[0], 18, UiKit.Muted, TextAnchor.UpperLeft);
            UiKit.Wrapped(mainNote);
            UiKit.TL(mainNote.rectTransform, 84f, 140f, 430f, 70f);

            var line = UiKit.Line("Rule", mainView, new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.25f));
            UiKit.TL(line.rectTransform, 84f, 236f, 412f, 1f);
            mainEmbers = Pair(mainView, "Embers held", 250f);
            mainCost = Pair(mainView, "Next level", 282f);
        }

        void BuildLevel(Transform panel)
        {
            levelView = UiKit.Rect("LevelUp", panel);
            UiKit.TL(levelView, 0f, 150f, 580f, 430f);
            var header = UiKit.Label("Header", levelView, UiKit.Spaced("Level Up"), 16, UiKit.Muted, TextAnchor.MiddleLeft);
            UiKit.TL(header.rectTransform, 84f, 0f, 400f, 24f);

            levelList = new UiMenuList("Attributes", levelView, 460f, 46f, 23);
            UiKit.TL(levelList.root, 60f, 30f, 460f, 138f);
            for (int i = 0; i < AttributeNames.Length; i++) levelList.Add(AttributeNames[i]);
            levelList.Confirmed = Raise;
            levelList.Highlighted = OnLevelHighlighted;

            var line = UiKit.Line("Rule", levelView, new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.25f));
            UiKit.TL(line.rectTransform, 84f, 180f, 412f, 1f);
            for (int i = 0; i < 4; i++) pairValues[i] = Pair(levelView, PairNames[i], 190f + i * 30f);
            var line2 = UiKit.Line("Rule2", levelView, new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.25f));
            UiKit.TL(line2.rectTransform, 84f, 316f, 412f, 1f);
            pairValues[4] = Pair(levelView, PairNames[4], 324f);
            pairValues[5] = Pair(levelView, PairNames[5], 354f);

            levelNote = UiKit.Label("Note", levelView, "", 17, UiKit.Muted, TextAnchor.UpperLeft);
            UiKit.Wrapped(levelNote);
            UiKit.TL(levelNote.rectTransform, 84f, 392f, 430f, 42f);
        }

        static Text Pair(Transform parent, string label, float y)
        {
            var l = UiKit.Label(label, parent, label, 19, UiKit.Muted, TextAnchor.MiddleLeft);
            UiKit.TL(l.rectTransform, 84f, y, 240f, 30f);
            var v = UiKit.Label(label + "Value", parent, "", 19, UiKit.Bone, TextAnchor.MiddleRight);
            UiKit.TL(v.rectTransform, 236f, y, 262f, 30f);
            return v;
        }

        // ------------------------------------------------------------ flow
        protected override void OnOpen()
        {
            title.text = UiKit.Spaced(Wayfire != null ? Wayfire.siteName : "Wayfire");
            status.text = "";
            statusTimer = 0f;
            mainList.Select(0);
            ShowMain();
        }

        protected override void OnClose()
        {
            var site = Wayfire;
            Wayfire = null;
            var player = PlayerController.Instance;
            // Standing up plays an animation; a player killed at the fire must not be made to stand.
            if (site != null && (player == null || !player.isDead)) site.Leave();
        }

        protected override void OnDeviceChanged() { DrawFooter(); }

        protected override void HandleInput()
        {
            if (levelOpen)
            {
                if (GameInput.MenuCancel) { ShowMain(); return; }
                if (GameInput.MenuUp) levelList.Move(-1);
                if (GameInput.MenuDown) levelList.Move(1);
                if (GameInput.MenuConfirm) Raise(levelList.Selected);
                return;
            }
            if (GameInput.MenuCancel) { hud.CloseMenus(); return; }
            if (GameInput.MenuUp) mainList.Move(-1);
            if (GameInput.MenuDown) mainList.Move(1);
            if (GameInput.MenuConfirm) ActivateMain(mainList.Selected);
        }

        protected override void OnTick(float dt)
        {
            mainList.Tick(dt);
            levelList.Tick(dt);
            var gm = GameManager.Instance;
            if (gm != null && (gm.embers != shownEmbers || gm.level != shownLevel)) Redraw();
            if (statusTimer > 0f)
            {
                statusTimer -= dt;
                Color c = status.color;
                c.a = Mathf.Clamp01(statusTimer / 0.5f);
                status.color = c;
                if (statusTimer <= 0f) status.text = "";
            }
        }

        void ShowMain()
        {
            levelOpen = false;
            mainView.gameObject.SetActive(true);
            levelView.gameObject.SetActive(false);
            Redraw();
            DrawFooter();
        }

        void ShowLevel()
        {
            levelOpen = true;
            mainView.gameObject.SetActive(false);
            levelView.gameObject.SetActive(true);
            Redraw();
            DrawFooter();
        }

        void ActivateMain(int index)
        {
            if (!IsOpen) return;
            if (index == 0) ShowLevel();
            else hud.CloseMenus();
        }

        void OnMainHighlighted(int index)
        {
            if (index >= 0 && index < MainNotes.Length) mainNote.text = MainNotes[index];
        }

        void OnLevelHighlighted(int index) { Redraw(); }

        void Raise(int index)
        {
            if (!IsOpen || !levelOpen || index < 0 || index >= AttributeIds.Length) return;
            var gm = GameManager.Instance;
            // TryLevel plays its sound at the player's position, so it needs one.
            if (gm == null || gm.player == null) return;
            if (gm.embers < gm.LevelCost)
            {
                SetStatus("Not enough embers", UiKit.DimRed);
                return;
            }
            if (gm.TryLevel(AttributeIds[index]))
                SetStatus(AttributeNames[index] + " raised to " + gm.Attribute(AttributeIds[index]), UiKit.GoldBright);
            Redraw();
        }

        void SetStatus(string text, Color color)
        {
            status.text = text;
            status.color = color;
            statusTimer = 2.6f;
        }

        // ------------------------------------------------------------ drawing
        void Redraw()
        {
            var gm = GameManager.Instance;
            if (gm == null)
            {
                mainEmbers.text = "—";
                mainCost.text = "—";
                for (int i = 0; i < pairValues.Length; i++) pairValues[i].text = "—";
                return;
            }
            shownEmbers = gm.embers;
            shownLevel = gm.level;
            int cost = gm.LevelCost;
            bool afford = gm.embers >= cost;
            Color costColor = afford ? UiKit.Bone : UiKit.DimRed;

            mainEmbers.text = gm.embers.ToString();
            mainCost.text = cost + " embers";
            mainCost.color = costColor;
            if (!levelOpen) return;

            int pick = levelList.Selected;
            int[] values = { gm.vigor, gm.endurance, gm.strength };
            for (int i = 0; i < 3; i++)
            {
                bool on = i == pick;
                levelList.SetValue(i, on ? values[i] + Arrow + (values[i] + 1) : values[i].ToString(), on ? UiKit.GoldBright : UiKit.Bone);
            }

            var player = PlayerController.Instance;
            if (player == null) player = gm.player;
            Inventory inv = player != null ? player.inventory : null;
            float healthBonus = 1f + (inv != null ? inv.TalismanBonus("vigor") : 0f);
            float staminaBonus = 1f + (inv != null ? inv.TalismanBonus("endurance") : 0f);
            ItemDef weapon = inv != null ? ItemDatabase.Get(inv.weaponId) : null;
            float baseDamage = weapon != null ? weapon.damage : 40f;

            Preview(0, gm.level, gm.level + 1, true);
            Preview(1, gm.MaxHealthFor(gm.vigor) * healthBonus, gm.MaxHealthFor(gm.vigor + 1) * healthBonus, pick == 0);
            Preview(2, gm.MaxStaminaFor(gm.endurance) * staminaBonus, gm.MaxStaminaFor(gm.endurance + 1) * staminaBonus, pick == 1);
            Preview(3, baseDamage * gm.DamageScaleFor(gm.strength), baseDamage * gm.DamageScaleFor(gm.strength + 1), pick == 2);
            pairValues[4].text = cost.ToString();
            pairValues[4].color = costColor;
            pairValues[5].text = gm.embers.ToString();
            levelNote.text = AttributeNotes[Mathf.Clamp(pick, 0, AttributeNotes.Length - 1)];
        }

        void Preview(int row, float now, float next, bool changes)
        {
            string a = Mathf.RoundToInt(now).ToString();
            pairValues[row].text = changes ? a + Arrow + Mathf.RoundToInt(next) : a;
            pairValues[row].color = changes ? UiKit.GoldBright : UiKit.Bone;
        }

        void DrawFooter()
        {
            if (footer == null) return;
            footer.text = levelOpen
                ? UiKit.Hint("E", "A", "Raise") + "        " + UiKit.Hint("Esc", "B", "Back")
                : UiKit.Hint("E", "A", "Choose") + "        " + UiKit.Hint("Esc", "B", "Leave");
        }
    }
}
