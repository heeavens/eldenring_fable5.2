using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Ashfall
{
    /// <summary>
    /// The whole in-game UI, built procedurally in Awake: drop this component on an empty GameObject.
    /// Runs after GameManager so the Menu* flags it reads were polled this frame.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class GameHud : MonoBehaviour, IGameUI
    {
        public static GameHud Instance { get; private set; }

        const float CompassWidth = 520f;
        const float CompassPxPerDegree = 3.2f;
        const float ToastLife = 3.5f;
        const float ToastStep = 50f;
        const int MaxToasts = 5;
        const float LowHealthThreshold = 0.35f;

        class ToastView
        {
            public RectTransform rt;
            public CanvasGroup group;
            public Image icon;
            public Text text;
            public float age, y;
        }

        static readonly string[] CompassNames = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
        static readonly Color BossRed = new Color(0.60f, 0.12f, 0.08f, 1f);
        static readonly Color BossRedPhaseTwo = new Color(0.80f, 0.27f, 0.08f, 1f);

        Canvas canvas;
        RectTransform canvasRt;
        CanvasGroup hudGroup;
        float hudAlpha = 1f;
        bool hudVisible = true;

        // vitals
        UiBar healthBar, staminaBar;
        Text levelText, flaskText;
        Image flaskIcon;
        int shownLevel = -1, shownFlask = -1, shownFlaskMax = -1;

        // compass
        RawImage compassStrip;
        readonly Text[] compassLabels = new Text[8];
        float shownYaw = float.MaxValue;

        // embers
        Text emberText;
        float emberValue, emberPulse, shownEmberPulse = -1f;
        int shownEmbers = -1;

        // hotbar
        UiItemSlot shieldSlot, weaponSlot, quickSlot, prevSlot, nextSlot;
        Text quickKey, prevKey, nextKey, quickName;
        ItemDef shownQuick;
        Inventory trackedInventory;
        bool hotbarDirty = true, hotbarGamepad;
        float hotbarPoll, quickPulse, shownQuickPulse = -1f, quickNameTimer;

        // prompt
        RectTransform promptCapRt;
        CanvasGroup promptGroup;
        Image promptCap;
        Text promptKey, promptText;
        string promptString = "";
        bool promptWanted, promptDirty, promptGamepad;
        float promptAlpha;

        // boss
        RectTransform bossRoot, bossPhaseMark;
        CanvasGroup bossGroup;
        UiBar bossBar;
        Text bossTitle, bossDamage;
        CombatActor boss;
        BossAI bossAi;
        float bossAlpha, bossRatio, bossLastHealth, bossAccum, bossAccumTimer;
        bool bossPhaseTwoShown;

        // lock-on
        Image reticle;
        RectTransform targetPlate;
        UiBar targetBar;
        Text targetName;
        CombatActor lockTarget, shownLock;
        bool lockShown, targetBarShown;
        float lockPulse;

        // overlays
        Image lowVignette, flashVignette, fadeImage;
        bool hasVignette;
        float flash, lowHealth, shownFlash = -1f, shownLow = -1f;
        float fadeAlpha, fadeFrom, fadeTo, fadeTime, fadeDuration;

        RectTransform bannerRoot, bannerContent;
        CanvasGroup bannerGroup;
        Text bannerTitle, bannerSub;
        Image bannerRule;
        float bannerTime, bannerDuration;
        bool bannerActive;

        RectTransform areaRoot;
        CanvasGroup areaGroup;
        Text areaText;
        float areaTime;
        bool areaActive;

        // toasts
        RectTransform toastRoot;
        readonly List<ToastView> toastPool = new List<ToastView>();
        readonly List<ToastView> toastActive = new List<ToastView>();
        float toastBaseY = -300f;

        // menus
        InventoryScreen inventoryScreen;
        RestScreen restScreen;
        PauseScreen pauseScreen;
        UiScreen current;

        /// <summary>Bumped whenever the tracked inventory raises Changed; screens compare it to know when to redraw.</summary>
        public int InventoryVersion { get; private set; }
        public Canvas Canvas { get { return canvas; } }
        public bool AnyMenuOpen { get { return current != null; } }
        public bool HudVisible { get { return hudVisible; } }

        // ------------------------------------------------------------ lifecycle
        void Awake()
        {
            Instance = this;
            GameUI.Hud = this;
            BuildCanvas();
            BuildHud();
            BuildOverlays();
            BuildMenus();
            BuildToasts();
            PlaceToastLayer(false);
        }

        void OnDestroy()
        {
            if (trackedInventory != null) trackedInventory.Changed -= OnInventoryChanged;
            trackedInventory = null;
            if (current != null && current.PausesGame) Time.timeScale = 1f;
            current = null;
            if (ReferenceEquals(GameUI.Hud, this)) GameUI.Hud = null;
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            float udt = Time.unscaledDeltaTime;
            var gm = GameManager.Instance;
            var player = PlayerController.Instance;
            if (player == null && gm != null) player = gm.player;
            TrackInventory(player);

            // The rest menu does not stop time, so the player can still be killed while it is open.
            if (current != null && current == restScreen && player != null && player.isDead) CloseMenus();
            if (current != null) current.Tick(udt);

            UpdateHudVisibility(udt);
            UpdateVitals(player, gm, dt, udt);
            UpdateCompass();
            UpdateEmbers(gm, udt);
            UpdateHotbar(udt);
            UpdatePrompt(udt);
            UpdateBoss(dt, udt);
            UpdateVignettes(dt);
            UpdateBanner(dt);
            UpdateAreaTitle(dt);
            UpdateFade(dt);
            UpdateToasts(udt);
        }

        void LateUpdate()
        {
            UpdateLock(Time.deltaTime, Time.unscaledDeltaTime);
        }

        // ------------------------------------------------------------ construction
        void BuildCanvas()
        {
            var go = new GameObject("AshfallCanvas", typeof(RectTransform));
            go.layer = UiKit.UiLayer;
            go.transform.SetParent(transform, false);
            canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            canvasRt = (RectTransform)go.transform;

            if (EventSystem.current == null && FindAnyObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem");
                es.transform.SetParent(transform, false);
                var system = es.AddComponent<EventSystem>();
                // Menus are driven from GameInput; uGUI navigation would only fight it.
                system.sendNavigationEvents = false;
                es.AddComponent<InputSystemUIInputModule>();
            }
        }

        void BuildHud()
        {
            var hud = UiKit.Rect("Hud", canvasRt);
            UiKit.Stretch(hud);
            hudGroup = hud.gameObject.AddComponent<CanvasGroup>();
            hudGroup.interactable = false;
            hudGroup.blocksRaycasts = false;
            BuildLock(hud);
            BuildVitals(hud);
            BuildCompass(hud);
            BuildEmbers(hud);
            BuildBoss(hud);
            BuildHotbar(hud);
            BuildPrompt(hud);
        }

        void BuildVitals(RectTransform hud)
        {
            var emblem = UiKit.Baked("LevelEmblem", hud, "diamond", new Color(0.04f, 0.035f, 0.03f, 0.9f));
            UiKit.TL(emblem.rectTransform, 26f, 22f, 94f, 94f);
            levelText = UiKit.Label("Level", emblem.transform, "1", 30, UiKit.Gold, TextAnchor.MiddleCenter);
            UiKit.Stretch(levelText.rectTransform, 0f, 2f, 0f, 0f);

            healthBar = new UiBar("Health", hud, 20f, UiKit.Health, true);
            UiKit.TL(healthBar.root, 128f, 40f, 231f, 20f);
            staminaBar = new UiBar("Stamina", hud, 12f, UiKit.Stamina, false);
            UiKit.TL(staminaBar.root, 128f, 65f, 182f, 12f);

            var flaskDef = ItemDatabase.Get(ItemDatabase.Flask);
            Sprite flaskArt = flaskDef != null ? flaskDef.Icon : null;
            if (flaskArt == null) flaskArt = UiKit.GetSprite("flask");
            flaskIcon = UiKit.Img("FlaskIcon", hud, flaskArt, Color.white);
            flaskIcon.preserveAspect = true;
            flaskIcon.enabled = flaskArt != null;
            UiKit.TL(flaskIcon.rectTransform, 128f, 84f, 30f, 30f);
            flaskText = UiKit.Label("FlaskCharges", hud, "", 22, UiKit.Bone, TextAnchor.MiddleLeft);
            UiKit.TL(flaskText.rectTransform, 164f, 84f, 140f, 30f);
            UiKit.AddShadow(flaskText);
        }

        void BuildCompass(RectTransform hud)
        {
            var root = UiKit.Rect("Compass", hud);
            UiKit.Place(root, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -18f), new Vector2(CompassWidth, 48f));
            var maskRt = UiKit.Rect("Mask", root);
            UiKit.Stretch(maskRt);
            var mask = maskRt.gameObject.AddComponent<RectMask2D>();
            mask.softness = new Vector2Int(96, 0);

            var baseline = UiKit.Line("Baseline", maskRt, new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.32f));
            var brt = baseline.rectTransform;
            brt.anchorMin = new Vector2(0f, 0f);
            brt.anchorMax = new Vector2(1f, 0f);
            brt.pivot = new Vector2(0.5f, 0f);
            brt.anchoredPosition = new Vector2(0f, 5f);
            brt.sizeDelta = new Vector2(0f, 1f);

            var tex = Resources.Load<Texture2D>("UI/compass_strip");
            if (tex != null)
            {
                tex.wrapMode = TextureWrapMode.Repeat;
                var stripRt = UiKit.Rect("Ticks", maskRt);
                compassStrip = stripRt.gameObject.AddComponent<RawImage>();
                compassStrip.texture = tex;
                compassStrip.color = new Color(UiKit.Bone.r, UiKit.Bone.g, UiKit.Bone.b, 0.6f);
                compassStrip.raycastTarget = false;
                stripRt.anchorMin = new Vector2(0f, 0f);
                stripRt.anchorMax = new Vector2(1f, 0f);
                stripRt.pivot = new Vector2(0.5f, 0f);
                stripRt.anchoredPosition = new Vector2(0f, 6f);
                stripRt.sizeDelta = new Vector2(0f, 14f);
            }

            for (int i = 0; i < 8; i++)
            {
                bool cardinal = i % 2 == 0;
                Color c = i == 0 ? UiKit.Gold : (cardinal ? UiKit.Bone : UiKit.Muted);
                var label = UiKit.Label(CompassNames[i], maskRt, CompassNames[i], cardinal ? 22 : 13, c, TextAnchor.MiddleCenter);
                UiKit.Place(label.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, cardinal ? 0f : -7f), new Vector2(60f, 26f));
                UiKit.AddShadow(label, 1f, 0.7f);
                compassLabels[i] = label;
            }

            var needle = UiKit.Img("Needle", root, UiKit.GetSprite("pointer"), UiKit.Gold);
            UiKit.Place(needle.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0.5f), new Vector2(0f, -3f),
                needle.sprite != null ? new Vector2(14f, 14f) : new Vector2(2f, 10f));
            if (needle.sprite != null) needle.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 180f);
        }

        void BuildEmbers(RectTransform hud)
        {
            var plate = UiKit.Baked("Embers", hud, "toast_bg", UiKit.Clear);
            UiKit.Place(plate.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -22f), new Vector2(250f, 48f));
            var glyph = UiKit.Img("Glyph", plate.transform, UiKit.GetSprite("ember"), UiKit.Ember);
            if (glyph.sprite != null) glyph.color = Color.white;
            UiKit.Place(glyph.rectTransform, new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(104f, 1f),
                glyph.sprite != null ? new Vector2(30f, 30f) : new Vector2(10f, 10f));
            if (glyph.sprite == null) glyph.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            emberText = UiKit.Label("Count", plate.transform, "0", 28, UiKit.Bone, TextAnchor.MiddleRight);
            UiKit.Place(emberText.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-20f, 0f), new Vector2(120f, 40f));
            UiKit.AddShadow(emberText);
        }

        void BuildBoss(RectTransform hud)
        {
            bossRoot = UiKit.Rect("BossBar", hud);
            UiKit.Place(bossRoot, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 250f), new Vector2(1000f, 62f));
            bossGroup = bossRoot.gameObject.AddComponent<CanvasGroup>();
            bossGroup.alpha = 0f;

            bossTitle = UiKit.Label("Title", bossRoot, "", 26, UiKit.Bone, TextAnchor.LowerLeft);
            UiKit.Place(bossTitle.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(4f, 22f), new Vector2(780f, 36f));
            UiKit.AddShadow(bossTitle);
            bossDamage = UiKit.Label("Damage", bossRoot, "", 22, UiKit.Bone, TextAnchor.LowerRight);
            UiKit.Place(bossDamage.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-4f, 22f), new Vector2(200f, 32f));
            UiKit.AddShadow(bossDamage);

            bossBar = new UiBar("Bar", bossRoot, 16f, BossRed, true);
            UiKit.Place(bossBar.root, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(1000f, 16f));
            var mark = UiKit.Line("PhaseMark", bossBar.root, new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.85f));
            bossPhaseMark = mark.rectTransform;
            UiKit.Place(bossPhaseMark, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(2f, 24f));
            bossRoot.gameObject.SetActive(false);
        }

        void BuildHotbar(RectTransform hud)
        {
            var bar = UiKit.Rect("Hotbar", hud);
            UiKit.Place(bar, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 26f), new Vector2(480f, 170f));

            shieldSlot = HotSlot("LeftHand", bar, -178f, 72f);
            prevSlot = HotSlot("PreviousItem", bar, -98f, 46f);
            quickSlot = HotSlot("QuickItem", bar, 0f, 96f);
            nextSlot = HotSlot("NextItem", bar, 98f, 46f);
            weaponSlot = HotSlot("RightHand", bar, 178f, 72f);

            quickKey = HotKey("UseKey", bar, 0f, "R");
            prevKey = HotKey("PreviousKey", bar, -98f, "Z");
            nextKey = HotKey("NextKey", bar, 98f, "X");
            HandCaption(bar, -178f, "Left");
            HandCaption(bar, 178f, "Right");

            quickName = UiKit.Label("QuickName", bar, "", 17, UiKit.Bone, TextAnchor.LowerCenter);
            UiKit.Place(quickName.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 134f), new Vector2(420f, 24f));
            UiKit.AddShadow(quickName);
            quickName.color = UiKit.Clear;
        }

        static UiItemSlot HotSlot(string name, RectTransform bar, float x, float size)
        {
            var slot = new UiItemSlot(name, bar, size, false);
            UiKit.Place(slot.root, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(x, 32f), new Vector2(size, size));
            return slot;
        }

        static Text HotKey(string name, RectTransform bar, float x, string key)
        {
            var label = UiKit.KeyCap(name, bar, key, 24f);
            var cap = (RectTransform)label.transform.parent;
            cap.anchorMin = cap.anchorMax = new Vector2(0.5f, 0f);
            cap.pivot = new Vector2(0.5f, 0f);
            cap.anchoredPosition = new Vector2(x, 2f);
            return label;
        }

        static void HandCaption(RectTransform bar, float x, string caption)
        {
            var t = UiKit.Label(caption + "Caption", bar, UiKit.Spaced(caption), 12, UiKit.Muted, TextAnchor.MiddleCenter);
            UiKit.Place(t.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(x, 6f), new Vector2(120f, 18f));
            UiKit.AddShadow(t, 1f, 0.7f);
        }

        void BuildPrompt(RectTransform hud)
        {
            var root = UiKit.Rect("Prompt", hud);
            UiKit.Place(root, new Vector2(0.5f, 0f), new Vector2(0.5f, 0.5f), new Vector2(0f, 214f), new Vector2(720f, 60f));
            promptGroup = root.gameObject.AddComponent<CanvasGroup>();
            promptGroup.alpha = 0f;
            var shade = UiKit.Baked("Shade", root, "banner_bg", UiKit.Clear);
            if (shade.sprite != null) shade.color = new Color(1f, 1f, 1f, 0.8f);
            UiKit.Stretch(shade.rectTransform);

            promptKey = UiKit.KeyCap("Key", root, "E", 34f);
            promptCapRt = (RectTransform)promptKey.transform.parent;
            promptCap = promptCapRt.GetComponent<Image>();
            promptCapRt.anchorMin = promptCapRt.anchorMax = new Vector2(0.5f, 0.5f);
            promptCapRt.pivot = new Vector2(0f, 0.5f);
            promptText = UiKit.Label("Text", root, "", 24, UiKit.Bone, TextAnchor.MiddleLeft);
            UiKit.Place(promptText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(400f, 40f));
            UiKit.AddShadow(promptText);
            root.gameObject.SetActive(false);
        }

        void BuildLock(RectTransform hud)
        {
            var art = UiKit.GetSprite("reticle");
            reticle = UiKit.Img("LockReticle", hud, art, new Color(UiKit.Bone.r, UiKit.Bone.g, UiKit.Bone.b, 0.95f));
            UiKit.Place(reticle.rectTransform, Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero, art != null ? new Vector2(54f, 54f) : new Vector2(9f, 9f));
            if (art == null) reticle.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            reticle.gameObject.SetActive(false);

            targetPlate = UiKit.Rect("LockTargetBar", hud);
            UiKit.Place(targetPlate, Vector2.zero, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(150f, 34f));
            targetBar = new UiBar("Bar", targetPlate, 8f, UiKit.Health, true);
            UiKit.Place(targetBar.root, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(150f, 8f));
            targetName = UiKit.Label("Name", targetPlate, "", 16, UiKit.Bone, TextAnchor.LowerCenter);
            UiKit.Place(targetName.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 11f), new Vector2(320f, 22f));
            UiKit.AddShadow(targetName, 1f, 0.85f);
            targetPlate.gameObject.SetActive(false);
        }

        void BuildOverlays()
        {
            var vig = UiKit.GetSprite("vignette");
            hasVignette = vig != null;
            lowVignette = UiKit.Img("LowHealthVignette", canvasRt, vig, UiKit.Clear);
            UiKit.Stretch(lowVignette.rectTransform);
            lowVignette.enabled = false;
            flashVignette = UiKit.Img("DamageFlash", canvasRt, vig, UiKit.Clear);
            UiKit.Stretch(flashVignette.rectTransform);
            flashVignette.enabled = false;

            // Area title: upper middle, quieter than a banner.
            areaRoot = UiKit.Rect("AreaTitle", canvasRt);
            UiKit.Place(areaRoot, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -250f), new Vector2(1200f, 150f));
            areaGroup = areaRoot.gameObject.AddComponent<CanvasGroup>();
            areaGroup.interactable = false;
            areaGroup.blocksRaycasts = false;
            var areaShade = UiKit.Baked("Shade", areaRoot, "banner_bg", UiKit.Clear);
            if (areaShade.sprite != null) areaShade.color = new Color(1f, 1f, 1f, 0.6f);
            UiKit.Stretch(areaShade.rectTransform);
            areaText = UiKit.Label("Name", areaRoot, "", 44, UiKit.Bone, TextAnchor.MiddleCenter);
            UiKit.Place(areaText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 14f), new Vector2(1200f, 60f));
            UiKit.AddShadow(areaText, 2f, 0.85f);
            var areaRule = UiKit.Divider("Rule", areaRoot, 512f);
            areaRule.rectTransform.anchoredPosition = new Vector2(0f, -30f);
            areaRoot.gameObject.SetActive(false);

            // Banner: a full-width band for deaths, victories and kindled fires.
            bannerRoot = UiKit.Rect("Banner", canvasRt);
            bannerRoot.anchorMin = new Vector2(0f, 0.5f);
            bannerRoot.anchorMax = new Vector2(1f, 0.5f);
            bannerRoot.pivot = new Vector2(0.5f, 0.5f);
            bannerRoot.anchoredPosition = new Vector2(0f, 70f);
            bannerRoot.sizeDelta = new Vector2(0f, 260f);
            bannerGroup = bannerRoot.gameObject.AddComponent<CanvasGroup>();
            bannerGroup.interactable = false;
            bannerGroup.blocksRaycasts = false;
            var bannerShade = UiKit.Baked("Shade", bannerRoot, "banner_bg", new Color(0f, 0f, 0f, 0.55f));
            UiKit.Stretch(bannerShade.rectTransform);
            bannerContent = UiKit.Rect("Content", bannerRoot);
            UiKit.Stretch(bannerContent);
            bannerTitle = UiKit.Label("Title", bannerContent, "", 64, UiKit.Bone, TextAnchor.MiddleCenter);
            UiKit.Place(bannerTitle.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1800f, 90f));
            UiKit.AddShadow(bannerTitle, 2.5f, 0.9f);
            bannerRule = UiKit.Divider("Rule", bannerContent, 640f);
            bannerRule.rectTransform.anchoredPosition = new Vector2(0f, -30f);
            bannerSub = UiKit.Label("Subtitle", bannerContent, "", 26, new Color(UiKit.Bone.r, UiKit.Bone.g, UiKit.Bone.b, 0.9f), TextAnchor.MiddleCenter);
            UiKit.Place(bannerSub.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -66f), new Vector2(1500f, 40f));
            UiKit.AddShadow(bannerSub);
            bannerRoot.gameObject.SetActive(false);

            fadeImage = UiKit.Img("ScreenFade", canvasRt, null, UiKit.Clear);
            UiKit.Stretch(fadeImage.rectTransform);
            fadeImage.enabled = false;
        }

        void BuildMenus()
        {
            var menus = UiKit.Rect("Menus", canvasRt);
            UiKit.Stretch(menus);
            inventoryScreen = new InventoryScreen();
            inventoryScreen.Build(this, menus, "Inventory");
            restScreen = new RestScreen();
            restScreen.Build(this, menus, "Rest");
            pauseScreen = new PauseScreen();
            pauseScreen.Build(this, menus, "Pause");
        }

        void BuildToasts()
        {
            toastRoot = UiKit.Rect("Toasts", canvasRt);
            UiKit.Place(toastRoot, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, toastBaseY), new Vector2(440f, 10f));
            var cg = toastRoot.gameObject.AddComponent<CanvasGroup>();
            cg.interactable = false;
            cg.blocksRaycasts = false;
            for (int i = 0; i < MaxToasts; i++)
            {
                var v = new ToastView();
                v.rt = UiKit.Rect("Toast" + i, toastRoot);
                UiKit.Place(v.rt, new Vector2(1f, 1f), new Vector2(1f, 1f), Vector2.zero, new Vector2(440f, 44f));
                v.group = v.rt.gameObject.AddComponent<CanvasGroup>();
                var plate = UiKit.Baked("Plate", v.rt, "toast_bg", new Color(UiKit.Panel.r, UiKit.Panel.g, UiKit.Panel.b, 0.7f));
                UiKit.Stretch(plate.rectTransform);
                v.icon = UiKit.Img("Icon", v.rt, null, Color.white);
                v.icon.preserveAspect = true;
                UiKit.Place(v.icon.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-14f, 1f), new Vector2(32f, 32f));
                v.text = UiKit.Label("Text", v.rt, "", 21, UiKit.Bone, TextAnchor.MiddleRight);
                UiKit.Place(v.text.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-20f, 1f), new Vector2(380f, 40f));
                v.rt.gameObject.SetActive(false);
                toastPool.Add(v);
            }
        }

        // ------------------------------------------------------------ IGameUI
        public void SetPrompt(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                promptWanted = false;
                return;
            }
            promptWanted = true;
            if (!string.Equals(text, promptString))
            {
                promptString = text;
                promptDirty = true;
            }
        }

        public void Toast(string text, Sprite icon)
        {
            if (string.IsNullOrEmpty(text) || toastRoot == null) return;
            ToastView v;
            if (toastPool.Count > 0)
            {
                v = toastPool[toastPool.Count - 1];
                toastPool.RemoveAt(toastPool.Count - 1);
            }
            else if (toastActive.Count > 0)
            {
                v = toastActive[0];
                toastActive.RemoveAt(0);
            }
            else return;

            v.text.text = text;
            v.icon.sprite = icon;
            v.icon.enabled = icon != null;
            v.text.rectTransform.anchoredPosition = new Vector2(icon != null ? -56f : -20f, 1f);
            v.age = 0f;
            v.y = -toastActive.Count * ToastStep - 16f;
            v.group.alpha = 0f;
            v.rt.anchoredPosition = new Vector2(30f, v.y);
            v.rt.gameObject.SetActive(true);
            v.rt.SetAsLastSibling();
            toastActive.Add(v);
        }

        public void Banner(string title, string subtitle, Color color, float seconds)
        {
            bool hasTitle = !string.IsNullOrEmpty(title);
            bool hasSub = !string.IsNullOrEmpty(subtitle);
            if (!hasTitle && !hasSub) return;
            color.a = 1f;
            if (hasTitle)
            {
                bannerTitle.text = UiKit.Spaced(title);
                bannerTitle.fontSize = 64;
                bannerSub.text = hasSub ? subtitle : "";
            }
            else
            {
                // A name on its own, such as a boss introduction: set in sentence case, no rule.
                bannerTitle.text = subtitle;
                bannerTitle.fontSize = 46;
                bannerSub.text = "";
            }
            bool both = hasTitle && hasSub;
            bannerTitle.color = color;
            bannerTitle.rectTransform.anchoredPosition = new Vector2(0f, both ? 26f : 0f);
            bannerRule.enabled = both;
            bannerSub.enabled = both;
            bannerTime = 0f;
            bannerDuration = Mathf.Max(1.5f, seconds);
            bannerActive = true;
            bannerGroup.alpha = 0f;
            bannerRoot.gameObject.SetActive(true);
        }

        public void AreaTitle(string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            areaText.text = UiKit.Spaced(name);
            areaTime = 0f;
            areaActive = true;
            areaGroup.alpha = 0f;
            areaRoot.gameObject.SetActive(true);
        }

        public void SetBoss(CombatActor newBoss, string title)
        {
            if (newBoss == null)
            {
                // A slain boss empties the bar while it fades; a reset boss just fades.
                if (boss != null && boss.isDead) bossRatio = 0f;
                boss = null;
                bossAi = null;
                return;
            }
            boss = newBoss;
            bossAi = newBoss as BossAI;
            string shown = title;
            if (string.IsNullOrEmpty(shown)) shown = bossAi != null ? bossAi.title : newBoss.displayName;
            bossTitle.text = shown ?? "";
            bossTitle.color = UiKit.Bone;
            bossDamage.text = "";
            bossAccum = 0f;
            bossAccumTimer = 0f;
            float max = Mathf.Max(1f, newBoss.maxHealth);
            bossLastHealth = Mathf.Clamp(newBoss.health, 0f, max);
            bossRatio = bossLastHealth / max;
            bossBar.Snap(bossRatio);
            bossBar.FillColor = BossRed;
            bossPhaseTwoShown = false;
            bool mark = bossAi != null && bossAi.phaseTwoAt > 0.02f && bossAi.phaseTwoAt < 0.98f;
            bossPhaseMark.gameObject.SetActive(mark);
            if (mark)
            {
                bossPhaseMark.anchorMin = bossPhaseMark.anchorMax = new Vector2(bossAi.phaseTwoAt, 0.5f);
                bossPhaseMark.anchoredPosition = Vector2.zero;
            }
        }

        public void SetLockTarget(CombatActor target)
        {
            lockTarget = target;
        }

        public void FadeScreen(float alpha, float seconds)
        {
            alpha = Mathf.Clamp01(alpha);
            fadeFrom = fadeAlpha;
            fadeTo = alpha;
            fadeTime = 0f;
            fadeDuration = seconds;
            if (seconds <= 0f)
            {
                fadeAlpha = alpha;
                ApplyFade();
            }
        }

        public void DamageFlash(float strength)
        {
            flash = Mathf.Max(flash, Mathf.Clamp01(strength));
        }

        public void OpenInventory() { OpenScreen(inventoryScreen); }

        public void OpenRest(Wayfire wayfire)
        {
            if (wayfire == null || restScreen == null) return;
            if (current != null) CloseMenus();
            restScreen.Wayfire = wayfire;
            OpenScreen(restScreen);
        }

        public void OpenPause() { OpenScreen(pauseScreen); }

        public void CloseMenus()
        {
            if (current == null) return;
            var screen = current;
            current = null;
            screen.Close();
            if (screen.PausesGame) SetGamePaused(false);
            else GameManager.SetCursor(false);
            PlaceToastLayer(false);
        }

        /// <summary>Hides or shows the gameplay HUD (bars, compass, hotbar) for cinematics; menus and banners are unaffected.</summary>
        public void SetHudVisible(bool visible)
        {
            hudVisible = visible;
        }

        void OpenScreen(UiScreen screen)
        {
            if (screen == null || current == screen) return;
            if (current != null) CloseMenus();
            current = screen;
            if (screen.PausesGame) SetGamePaused(true);
            else GameManager.SetCursor(true);
            PlaceToastLayer(true);
            screen.Open();
        }

        // Toasts sit under the screen fade while playing, but must stay readable over an open menu.
        void PlaceToastLayer(bool aboveMenus)
        {
            if (toastRoot == null || fadeImage == null) return;
            if (aboveMenus)
            {
                toastRoot.SetAsLastSibling();
                return;
            }
            int fadeIndex = fadeImage.transform.GetSiblingIndex();
            if (toastRoot.GetSiblingIndex() > fadeIndex) toastRoot.SetSiblingIndex(fadeIndex);
        }

        static void SetGamePaused(bool paused)
        {
            var gm = GameManager.Instance;
            if (gm != null)
            {
                gm.SetPaused(paused);
                return;
            }
            Time.timeScale = paused ? 0f : 1f;
            GameManager.SetCursor(paused);
        }

        // ------------------------------------------------------------ per-frame
        void TrackInventory(PlayerController player)
        {
            Inventory inv = player != null ? player.inventory : null;
            if (inv == trackedInventory) return;
            if (trackedInventory != null) trackedInventory.Changed -= OnInventoryChanged;
            trackedInventory = inv;
            if (inv != null) inv.Changed += OnInventoryChanged;
            OnInventoryChanged();
        }

        void OnInventoryChanged()
        {
            InventoryVersion++;
            hotbarDirty = true;
        }

        void UpdateHudVisibility(float udt)
        {
            float target = hudVisible ? 1f : 0f;
            if (Mathf.Approximately(hudAlpha, target)) return;
            hudAlpha = Mathf.MoveTowards(hudAlpha, target, udt * 3f);
            hudGroup.alpha = hudAlpha;
        }

        void UpdateVitals(PlayerController player, GameManager gm, float dt, float udt)
        {
            float lowTarget = 0f;
            if (player != null)
            {
                float maxHealth = Mathf.Max(1f, player.maxHealth);
                float maxStamina = Mathf.Max(1f, player.maxStamina);
                healthBar.SetWidth(Mathf.Clamp(maxHealth * 0.55f, 180f, 620f));
                staminaBar.SetWidth(Mathf.Clamp(maxStamina * 1.9f, 150f, 620f));
                float ratio = Mathf.Clamp01(player.health / maxHealth);
                healthBar.Set(ratio, dt);
                staminaBar.Set(Mathf.Clamp01(player.stamina / maxStamina), dt);
                if (!player.isDead && ratio < LowHealthThreshold) lowTarget = 1f - ratio / LowHealthThreshold;
            }
            lowHealth = Mathf.MoveTowards(lowHealth, lowTarget, udt * 1.4f);

            int level = gm != null ? gm.level : 1;
            if (level != shownLevel)
            {
                shownLevel = level;
                levelText.text = level.ToString();
                levelText.fontSize = level > 99 ? 24 : 30;
            }

            var inv = trackedInventory;
            int charges = inv != null ? inv.flaskCharges : 0;
            int max = inv != null ? inv.flaskMax : 0;
            if (charges != shownFlask || max != shownFlaskMax)
            {
                shownFlask = charges;
                shownFlaskMax = max;
                flaskText.text = inv != null ? charges + " / " + max : "";
                flaskText.color = charges > 0 ? UiKit.Bone : UiKit.DimRed;
                flaskIcon.color = charges > 0 ? Color.white : new Color(1f, 1f, 1f, 0.4f);
                hotbarDirty = true;
            }
        }

        void UpdateCompass()
        {
            float yaw;
            var orbit = ThirdPersonCamera.Instance;
            if (orbit != null) yaw = orbit.Yaw;
            else
            {
                var cam = Camera.main;
                yaw = cam != null ? cam.transform.eulerAngles.y : 0f;
            }
            yaw = Mathf.Repeat(yaw, 360f);
            if (Mathf.Abs(Mathf.DeltaAngle(yaw, shownYaw)) < 0.02f) return;
            shownYaw = yaw;

            float span = CompassWidth / (360f * CompassPxPerDegree);
            if (compassStrip != null) compassStrip.uvRect = new Rect(yaw / 360f - span * 0.5f, 0f, span, 1f);
            float limit = CompassWidth * 0.5f + 24f;
            for (int i = 0; i < 8; i++)
            {
                var label = compassLabels[i];
                float x = Mathf.DeltaAngle(yaw, i * 45f) * CompassPxPerDegree;
                bool visible = Mathf.Abs(x) < limit;
                if (label.enabled != visible) label.enabled = visible;
                if (visible)
                {
                    var rt = label.rectTransform;
                    rt.anchoredPosition = new Vector2(x, rt.anchoredPosition.y);
                }
            }
        }

        void UpdateEmbers(GameManager gm, float udt)
        {
            int target = gm != null ? gm.embers : 0;
            if (shownEmbers < 0)
            {
                emberValue = target;
                shownEmbers = target;
                emberText.text = target.ToString();
            }
            else if (shownEmbers != target)
            {
                float gap = Mathf.Abs(target - emberValue);
                emberValue = Mathf.MoveTowards(emberValue, target, Mathf.Max(60f, gap * 5f) * udt);
                int v = Mathf.RoundToInt(emberValue);
                if (v != shownEmbers)
                {
                    if (v > shownEmbers) emberPulse = 1f;
                    shownEmbers = v;
                    emberText.text = v.ToString();
                }
            }
            emberPulse = Mathf.MoveTowards(emberPulse, 0f, udt * 3f);
            if (Mathf.Abs(emberPulse - shownEmberPulse) > 0.001f)
            {
                shownEmberPulse = emberPulse;
                float s = 1f + 0.1f * emberPulse;
                emberText.rectTransform.localScale = new Vector3(s, s, 1f);
                emberText.color = Color.Lerp(UiKit.Bone, UiKit.Ember, emberPulse * 0.8f);
            }
        }

        void UpdateHotbar(float udt)
        {
            // Changed covers almost everything; the slow poll catches fields written without a notify.
            hotbarPoll -= udt;
            if (hotbarPoll <= 0f)
            {
                hotbarPoll = 0.25f;
                hotbarDirty = true;
            }
            bool pad = GameInput.UsingGamepad;
            if (pad != hotbarGamepad)
            {
                hotbarGamepad = pad;
                quickKey.text = pad ? "X" : "R";
                prevKey.text = pad ? "<" : "Z";
                nextKey.text = pad ? ">" : "X";
            }
            if (hotbarDirty)
            {
                hotbarDirty = false;
                RefreshHotbar();
            }

            quickPulse = Mathf.MoveTowards(quickPulse, 0f, udt * 4f);
            if (Mathf.Abs(quickPulse - shownQuickPulse) > 0.001f)
            {
                shownQuickPulse = quickPulse;
                float s = 1f + 0.1f * quickPulse;
                quickSlot.root.localScale = new Vector3(s, s, 1f);
            }
            if (quickNameTimer > 0f)
            {
                quickNameTimer -= udt;
                float a = Mathf.Clamp01(quickNameTimer / 0.5f);
                quickName.color = new Color(UiKit.Bone.r, UiKit.Bone.g, UiKit.Bone.b, a);
            }
        }

        void RefreshHotbar()
        {
            var inv = trackedInventory;
            if (inv == null)
            {
                shieldSlot.Set(null, 0, false, false);
                weaponSlot.Set(null, 0, false, false);
                quickSlot.Set(null, 0, false, false);
                prevSlot.Set(null, 0, false, false);
                nextSlot.Set(null, 0, false, false);
                return;
            }
            shieldSlot.Set(ItemDatabase.Get(inv.shieldId), 0, false, false);
            weaponSlot.Set(ItemDatabase.Get(inv.weaponId), 0, false, false);

            var quick = inv.QuickItems();
            int n = quick != null ? quick.Count : 0;
            if (n == 0)
            {
                quickSlot.Set(null, 0, false, false);
                prevSlot.Set(null, 0, false, false);
                nextSlot.Set(null, 0, false, false);
                return;
            }
            int index = Mathf.Clamp(inv.quickIndex, 0, n - 1);
            ItemDef now = quick[index];
            int held = now != null ? inv.QuickCount(now) : 0;
            quickSlot.Set(now, held, now != null, false, held <= 0);
            ItemDef next = n > 1 ? quick[(index + 1) % n] : null;
            ItemDef prev = n > 2 ? quick[(index - 1 + n) % n] : null;
            nextSlot.Set(next, 0, false, false, true);
            prevSlot.Set(prev, 0, false, false, true);

            if (now != shownQuick)
            {
                if (shownQuick != null)
                {
                    quickPulse = 1f;
                    quickName.text = now != null ? now.name : "";
                    quickNameTimer = 2.2f;
                }
                shownQuick = now;
            }
        }

        void UpdatePrompt(float udt)
        {
            bool pad = GameInput.UsingGamepad;
            if (pad != promptGamepad)
            {
                promptGamepad = pad;
                promptDirty = true;
            }
            bool show = promptWanted && current == null;
            float target = show ? 1f : 0f;
            if (promptAlpha <= 0f && !show) return;

            var root = promptGroup.gameObject;
            if (!root.activeSelf) root.SetActive(true);
            if (promptDirty && show)
            {
                promptDirty = false;
                LayoutPrompt(pad);
            }
            promptAlpha = Mathf.MoveTowards(promptAlpha, target, udt * 6f);
            promptGroup.alpha = promptAlpha;
            if (promptAlpha <= 0f) root.SetActive(false);
        }

        void LayoutPrompt(bool pad)
        {
            promptKey.text = pad ? "(A)" : "E";
            promptKey.color = pad ? UiKit.Gold : UiKit.Bone;
            promptCap.enabled = !pad;
            promptText.text = promptString;
            float capWidth = pad ? 46f : 34f;
            float textWidth = Mathf.Min(promptText.preferredWidth, 900f);
            float total = capWidth + 12f + textWidth;
            promptCapRt.sizeDelta = new Vector2(capWidth, 34f);
            promptCapRt.anchoredPosition = new Vector2(-total * 0.5f, 0f);
            var rt = promptText.rectTransform;
            rt.sizeDelta = new Vector2(textWidth + 8f, 40f);
            rt.anchoredPosition = new Vector2(-total * 0.5f + capWidth + 12f, 0f);
        }

        void UpdateBoss(float dt, float udt)
        {
            bool alive = boss != null && !boss.isDead;
            if (boss != null)
            {
                float max = Mathf.Max(1f, boss.maxHealth);
                float hp = Mathf.Clamp(boss.health, 0f, max);
                if (hp < bossLastHealth - 0.01f)
                {
                    bossAccum += bossLastHealth - hp;
                    bossAccumTimer = 2.4f;
                    bossDamage.text = Mathf.RoundToInt(bossAccum).ToString();
                }
                bossLastHealth = hp;
                bossRatio = hp / max;

                if (bossAi != null && bossAi.PhaseTwo != bossPhaseTwoShown)
                {
                    bossPhaseTwoShown = bossAi.PhaseTwo;
                    bossBar.FillColor = bossPhaseTwoShown ? BossRedPhaseTwo : BossRed;
                    bossTitle.color = bossPhaseTwoShown ? UiKit.GoldBright : UiKit.Bone;
                    bossPhaseMark.gameObject.SetActive(!bossPhaseTwoShown);
                }
            }
            if (bossAccumTimer > 0f)
            {
                bossAccumTimer -= dt;
                if (bossAccumTimer <= 0f)
                {
                    bossAccum = 0f;
                    bossDamage.text = "";
                }
            }

            float target = alive ? 1f : 0f;
            if (bossAlpha <= 0f && !alive) return;
            if (!bossRoot.gameObject.activeSelf) bossRoot.gameObject.SetActive(true);
            bossBar.Set(bossRatio, dt);
            bossAlpha = Mathf.MoveTowards(bossAlpha, target, udt * (alive ? 2.2f : 0.9f));
            bossGroup.alpha = bossAlpha;
            if (bossAlpha <= 0f) bossRoot.gameObject.SetActive(false);
        }

        void UpdateLock(float dt, float udt)
        {
            var player = PlayerController.Instance;
            CombatActor target = player != null ? player.lockTarget : lockTarget;
            bool show = target != null && !target.isDead && target.gameObject.activeInHierarchy;
            Camera cam = null;
            Vector3 centre = Vector3.zero;
            if (show)
            {
                cam = Camera.main;
                show = cam != null;
            }
            if (show)
            {
                centre = cam.WorldToScreenPoint(target.Center);
                show = centre.z > 0.1f;
            }
            if (!show)
            {
                if (lockShown)
                {
                    lockShown = false;
                    reticle.gameObject.SetActive(false);
                }
                if (targetBarShown)
                {
                    targetBarShown = false;
                    targetPlate.gameObject.SetActive(false);
                }
                shownLock = null;
                return;
            }

            float toCanvas = canvas != null && canvas.scaleFactor > 0.0001f ? 1f / canvas.scaleFactor : 1f;
            if (!lockShown)
            {
                lockShown = true;
                reticle.gameObject.SetActive(true);
            }
            bool changed = target != shownLock;
            if (changed) lockPulse = 1f;
            lockPulse = Mathf.MoveTowards(lockPulse, 0f, udt * 5f);
            float scale = 1f + 0.7f * lockPulse * lockPulse;
            var rrt = reticle.rectTransform;
            rrt.anchoredPosition = new Vector2(centre.x * toCanvas, centre.y * toCanvas);
            rrt.localScale = new Vector3(scale, scale, 1f);

            // The boss already has its own bar; a second one over its head would only be noise.
            bool wantBar = target != boss;
            if (wantBar)
            {
                float height = (target.controller != null ? target.controller.height : 1.8f) * target.transform.lossyScale.y + 0.32f;
                Vector3 head = cam.WorldToScreenPoint(target.transform.position + Vector3.up * height);
                wantBar = head.z > 0.1f;
                if (wantBar)
                {
                    targetPlate.anchoredPosition = new Vector2(head.x * toCanvas, head.y * toCanvas);
                    float ratio = target.maxHealth > 0f ? target.health / target.maxHealth : 0f;
                    if (changed || !targetBarShown)
                    {
                        targetBar.Snap(ratio);
                        targetName.text = target.displayName ?? "";
                    }
                    else targetBar.Set(ratio, dt);
                }
            }
            if (wantBar != targetBarShown)
            {
                targetBarShown = wantBar;
                targetPlate.gameObject.SetActive(wantBar);
            }
            shownLock = target;
        }

        void UpdateVignettes(float dt)
        {
            flash = Mathf.MoveTowards(flash, 0f, dt * 1.7f);
            if (!hasVignette) return;
            if (Mathf.Abs(flash - shownFlash) > 0.002f)
            {
                shownFlash = flash;
                flashVignette.enabled = flash > 0.003f;
                flashVignette.color = new Color(0.62f, 0.05f, 0.03f, 0.85f * flash);
            }
            float low = lowHealth > 0.001f ? lowHealth * (0.5f + 0.2f * Mathf.Sin(Time.unscaledTime * 2.3f)) : 0f;
            if (Mathf.Abs(low - shownLow) > 0.002f)
            {
                shownLow = low;
                lowVignette.enabled = low > 0.003f;
                lowVignette.color = new Color(0.45f, 0.03f, 0.02f, low);
            }
        }

        void UpdateBanner(float dt)
        {
            if (!bannerActive) return;
            bannerTime += dt;
            if (bannerTime >= bannerDuration)
            {
                bannerActive = false;
                bannerRoot.gameObject.SetActive(false);
                return;
            }
            float fadeOut = Mathf.Min(1.1f, bannerDuration * 0.35f);
            float a = Mathf.Min(UiKit.Smooth(bannerTime / 0.7f), UiKit.Smooth((bannerDuration - bannerTime) / fadeOut));
            bannerGroup.alpha = a;
            float settle = 1f - Mathf.Pow(1f - Mathf.Clamp01(bannerTime / 1.6f), 3f);
            float scale = Mathf.Lerp(0.92f, 1f, settle) + 0.025f * (bannerTime / bannerDuration);
            bannerContent.localScale = new Vector3(scale, scale, 1f);
        }

        void UpdateAreaTitle(float dt)
        {
            if (!areaActive) return;
            const float duration = 4f;
            areaTime += dt;
            if (areaTime >= duration)
            {
                areaActive = false;
                areaRoot.gameObject.SetActive(false);
                return;
            }
            areaGroup.alpha = Mathf.Min(UiKit.Smooth(areaTime / 0.9f), UiKit.Smooth((duration - areaTime) / 1.1f));
        }

        void UpdateFade(float dt)
        {
            if (Mathf.Approximately(fadeAlpha, fadeTo)) return;
            fadeTime += dt;
            float k = fadeDuration > 0f ? Mathf.Clamp01(fadeTime / fadeDuration) : 1f;
            fadeAlpha = k >= 1f ? fadeTo : Mathf.Lerp(fadeFrom, fadeTo, UiKit.Smooth(k));
            ApplyFade();
        }

        void ApplyFade()
        {
            fadeImage.enabled = fadeAlpha > 0.002f;
            fadeImage.color = new Color(0f, 0f, 0f, fadeAlpha);
        }

        void UpdateToasts(float udt)
        {
            // Sit beside the action while playing; move up out of the way of an open menu.
            float wantBase = current != null ? -84f : -300f;
            if (!Mathf.Approximately(toastBaseY, wantBase))
            {
                toastBaseY = Mathf.MoveTowards(toastBaseY, wantBase, udt * 900f);
                toastRoot.anchoredPosition = new Vector2(-24f, toastBaseY);
            }
            if (toastActive.Count == 0) return;
            float follow = 1f - Mathf.Exp(-12f * udt);
            for (int i = toastActive.Count - 1; i >= 0; i--)
            {
                var v = toastActive[i];
                v.age += udt;
                if (v.age >= ToastLife)
                {
                    v.rt.gameObject.SetActive(false);
                    toastActive.RemoveAt(i);
                    toastPool.Add(v);
                    continue;
                }
                float enter = Mathf.Clamp01(v.age / 0.25f);
                v.y = Mathf.Lerp(v.y, -i * ToastStep, follow);
                v.group.alpha = Mathf.Min(enter, Mathf.Clamp01((ToastLife - v.age) / 0.6f));
                v.rt.anchoredPosition = new Vector2((1f - UiKit.Smooth(enter)) * 30f, v.y);
            }
        }
    }
}
