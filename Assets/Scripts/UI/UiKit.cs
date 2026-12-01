using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace Ashfall
{
    /// <summary>Palette, fonts, sprite loading and element builders shared by the HUD and every menu.</summary>
    public static class UiKit
    {
        public const int UiLayer = 5;

        public static readonly Color Gold = new Color32(0xC9, 0xA4, 0x5C, 0xFF);
        public static readonly Color GoldBright = new Color32(0xEE, 0xD2, 0x96, 0xFF);
        public static readonly Color Bone = new Color32(0xE6, 0xDF, 0xD0, 0xFF);
        public static readonly Color Muted = new Color32(0x9A, 0x91, 0x7F, 0xFF);
        public static readonly Color Health = new Color32(0x8E, 0x1F, 0x17, 0xFF);
        public static readonly Color Stamina = new Color32(0x5E, 0x7F, 0x3A, 0xFF);
        public static readonly Color Ghost = new Color(0.93f, 0.86f, 0.56f, 0.95f);
        public static readonly Color Panel = new Color(10f / 255f, 9f / 255f, 8f / 255f, 0.82f);
        public static readonly Color DimRed = new Color(0.66f, 0.22f, 0.17f, 1f);
        public static readonly Color Ember = new Color(0.95f, 0.66f, 0.28f, 1f);
        public static readonly Color Clear = new Color(0f, 0f, 0f, 0f);

        static readonly string[] SerifNames = { "Cochin", "Baskerville", "Palatino", "Georgia", "Times New Roman" };
        static readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();
        static Font serif;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            serif = null;
            sprites.Clear();
        }

        // ------------------------------------------------------------ resources
        public static Font Serif
        {
            get
            {
                if (serif == null)
                {
                    try { serif = Font.CreateDynamicFontFromOSFont(SerifNames, 32); }
                    catch (Exception) { serif = null; }
                    if (serif == null) serif = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                }
                return serif;
            }
        }

        // 9-slice borders in texture pixels; they must match SourceArt/scripts/gen_ui.py.
        static float BorderFor(string name)
        {
            switch (name)
            {
                case "panel_frame": return 40f;
                case "slot": return 20f;
                case "slot_selected": return 24f;
                case "bar_frame": return 4f;
                case "key_cap": return 14f;
                default: return 0f;
            }
        }

        /// <summary>Loads Resources/UI/name as a sprite; null when the texture is missing so callers can fall back to flat colour.</summary>
        public static Sprite GetSprite(string name)
        {
            Sprite s;
            if (sprites.TryGetValue(name, out s) && s != null) return s;
            var tex = Resources.Load<Texture2D>("UI/" + name);
            if (tex == null) return null;
            tex.wrapMode = TextureWrapMode.Clamp;
            // The textures import with mip chains; lean towards the sharp level when the canvas is scaled down.
            tex.mipMapBias = -0.6f;
            float b = BorderFor(name);
            s = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
            s.name = name;
            sprites[name] = s;
            return s;
        }

        // ------------------------------------------------------------ layout
        public static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = UiLayer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        public static RectTransform Place(RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
        {
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
            return rt;
        }

        /// <summary>Top-left anchored placement with y measured downwards, as on a page.</summary>
        public static RectTransform TL(RectTransform rt, float x, float y, float width, float height)
        {
            return Place(rt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, -y), new Vector2(width, height));
        }

        public static RectTransform Stretch(RectTransform rt, float left = 0f, float bottom = 0f, float right = 0f, float top = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
            return rt;
        }

        // ------------------------------------------------------------ elements
        public static Image Img(string name, Transform parent, Sprite sprite, Color color)
        {
            var rt = Rect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        /// <summary>An image whose colours live in the texture; falls back to a flat tint when the art is missing.</summary>
        public static Image Baked(string name, Transform parent, string sprite, Color fallback)
        {
            var s = GetSprite(sprite);
            var img = Img(name, parent, s, s != null ? Color.white : fallback);
            if (s != null && BorderFor(sprite) > 0f) img.type = Image.Type.Sliced;
            return img;
        }

        public static Image PanelFrame(string name, Transform parent)
        {
            return Baked(name, parent, "panel_frame", Panel);
        }

        public static Image Line(string name, Transform parent, Color color)
        {
            return Img(name, parent, null, color);
        }

        /// <summary>Ornamental rule drawn at its native 16:1 aspect.</summary>
        public static Image Divider(string name, Transform parent, float width)
        {
            var s = GetSprite("divider");
            var img = Img(name, parent, s, s != null ? Color.white : new Color(Gold.r, Gold.g, Gold.b, 0.5f));
            img.rectTransform.sizeDelta = s != null ? new Vector2(width, width / 16f) : new Vector2(width, 1.5f);
            return img;
        }

        public static Text Label(string name, Transform parent, string text, int size, Color color,
            TextAnchor anchor = TextAnchor.MiddleLeft, FontStyle style = FontStyle.Normal)
        {
            var rt = Rect(name, parent);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = Serif;
            t.fontSize = size;
            t.fontStyle = style;
            t.color = color;
            t.alignment = anchor;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.supportRichText = false;
            t.raycastTarget = false;
            t.text = text ?? "";
            return t;
        }

        public static Text Wrapped(Text t, float lineSpacing = 1.1f)
        {
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            t.lineSpacing = lineSpacing;
            return t;
        }

        public static void AddShadow(Graphic g, float distance = 1.5f, float alpha = 0.8f)
        {
            var s = g.gameObject.AddComponent<Shadow>();
            s.effectColor = new Color(0f, 0f, 0f, alpha);
            s.effectDistance = new Vector2(distance, -distance);
        }

        /// <summary>Invisible raycast target so a row or slot can take pointer events.</summary>
        public static Image HitArea(RectTransform rt)
        {
            var img = rt.gameObject.AddComponent<Image>();
            img.color = Clear;
            img.raycastTarget = true;
            img.canvasRenderer.cullTransparentMesh = false;
            return img;
        }

        /// <summary>A key hint box; returns the label so the caller can swap the glyph for a gamepad.</summary>
        public static Text KeyCap(string name, Transform parent, string key, float height)
        {
            var cap = Baked(name, parent, "key_cap", new Color(0.06f, 0.055f, 0.05f, 0.88f));
            cap.rectTransform.sizeDelta = new Vector2(Mathf.Max(height, 16f + key.Length * height * 0.36f), height);
            var label = Label("Key", cap.transform, key, Mathf.RoundToInt(height * 0.56f), Bone, TextAnchor.MiddleCenter);
            Stretch(label.rectTransform, 0f, 2f, 0f, 0f);
            return label;
        }

        // ------------------------------------------------------------ text
        /// <summary>Upper-cases and letter-spaces a heading: "Ashen Moor" becomes "A S H E N   M O O R".</summary>
        public static string Spaced(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string u = s.Trim().ToUpperInvariant();
            var sb = new StringBuilder(u.Length * 2 + 4);
            for (int i = 0; i < u.Length; i++)
            {
                char c = u[i];
                if (c == ' ')
                {
                    sb.Append("   ");
                    continue;
                }
                sb.Append(c);
                if (i < u.Length - 1 && u[i + 1] != ' ') sb.Append(' ');
            }
            return sb.ToString();
        }

        /// <summary>Initials shown on a slot when an item has no icon art yet.</summary>
        public static string Abbrev(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            var sb = new StringBuilder(3);
            bool start = true;
            for (int i = 0; i < name.Length && sb.Length < 2; i++)
            {
                char c = name[i];
                if (c == ' ' || c == '-') { start = true; continue; }
                if (start && char.IsLetter(c)) sb.Append(char.ToUpperInvariant(c));
                start = false;
            }
            return sb.ToString();
        }

        /// <summary>"[E] Equip" on keyboard, "(A) Equip" on a gamepad.</summary>
        public static string Hint(string key, string button, string action)
        {
            return (GameInput.UsingGamepad ? "(" + button + ") " : "[" + key + "] ") + action;
        }

        public static string TypeName(ItemType type)
        {
            switch (type)
            {
                case ItemType.Weapon: return "Weapon";
                case ItemType.Shield: return "Shield";
                case ItemType.Consumable: return "Consumable";
                case ItemType.Talisman: return "Talisman";
                case ItemType.Key: return "Key Item";
                default: return "Material";
            }
        }

        public static float Smooth(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }
    }

    /// <summary>Framed bar with an optional delayed "ghost" segment that drains after damage.</summary>
    public class UiBar
    {
        public readonly RectTransform root;
        readonly RectTransform fillRt, ghostRt;
        readonly Image fillImage;
        float shown = -1f, shownGhost = -1f, ghost, last = -1f, delay, width = -1f;

        public UiBar(string name, Transform parent, float height, Color fillColor, bool withGhost)
        {
            root = UiKit.Rect(name, parent);
            root.sizeDelta = new Vector2(200f, height);
            var frame = UiKit.Baked("Frame", root, "bar_frame", new Color(0.025f, 0.02f, 0.02f, 0.8f));
            UiKit.Stretch(frame.rectTransform);
            var inner = UiKit.Rect("Inner", root);
            float inset = height < 10f ? 1f : 2f;
            UiKit.Stretch(inner, inset, inset, inset, inset);
            if (withGhost)
            {
                var g = UiKit.Img("Ghost", inner, UiKit.GetSprite("bar_ghost"), UiKit.Ghost);
                ghostRt = g.rectTransform;
                Span(ghostRt, 0f);
            }
            fillImage = UiKit.Img("Fill", inner, UiKit.GetSprite("bar_fill"), fillColor);
            fillRt = fillImage.rectTransform;
            Span(fillRt, 0f);
        }

        static void Span(RectTransform rt, float v)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = new Vector2(v, 1f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        public Color FillColor
        {
            get { return fillImage.color; }
            set { if (fillImage.color != value) fillImage.color = value; }
        }

        public void SetWidth(float w)
        {
            if (Mathf.Abs(w - width) < 0.5f) return;
            width = w;
            root.sizeDelta = new Vector2(w, root.sizeDelta.y);
        }

        public void Snap(float value)
        {
            value = Mathf.Clamp01(value);
            last = ghost = value;
            delay = 0f;
            Apply(value);
        }

        public void Set(float value, float dt)
        {
            value = Mathf.Clamp01(value);
            if (last < 0f) { Snap(value); return; }
            if (value < last - 0.0005f) delay = 0.6f;
            last = value;
            if (ghost < value) ghost = value;
            else if (ghost > value)
            {
                if (delay > 0f) delay -= dt;
                else ghost = Mathf.MoveTowards(ghost, value, dt * Mathf.Max(0.22f, (ghost - value) * 2.4f));
            }
            Apply(value);
        }

        void Apply(float value)
        {
            if (Mathf.Abs(value - shown) > 0.0004f || (value <= 0f && shown > 0f))
            {
                shown = value;
                fillRt.anchorMax = new Vector2(value, 1f);
            }
            if (ghostRt != null && (Mathf.Abs(ghost - shownGhost) > 0.0004f || (ghost <= 0f && shownGhost > 0f)))
            {
                shownGhost = ghost;
                ghostRt.anchorMax = new Vector2(ghost, 1f);
            }
        }
    }

    /// <summary>Item slot used by the hotbar, the bag grid and the equipment column.</summary>
    public class UiItemSlot
    {
        public readonly RectTransform root;
        public readonly Image frame;
        readonly Image icon;
        readonly Text abbrev, count, mark;
        ItemDef shownDef;
        int shownCount;
        bool shownShowCount, shownEquipped, shownDim, initialised;

        public UiItemSlot(string name, Transform parent, float size, bool raycast)
        {
            frame = UiKit.Baked(name, parent, "slot", new Color(0.055f, 0.05f, 0.043f, 0.74f));
            frame.raycastTarget = raycast;
            root = frame.rectTransform;
            root.sizeDelta = new Vector2(size, size);
            float pad = Mathf.Round(size * 0.13f);
            icon = UiKit.Img("Icon", root, null, Color.white);
            icon.preserveAspect = true;
            icon.enabled = false;
            UiKit.Stretch(icon.rectTransform, pad, pad, pad, pad);
            abbrev = UiKit.Label("Abbrev", root, "", Mathf.RoundToInt(size * 0.25f), UiKit.Muted, TextAnchor.MiddleCenter);
            UiKit.Stretch(abbrev.rectTransform);
            count = UiKit.Label("Count", root, "", Mathf.Max(13, Mathf.RoundToInt(size * 0.21f)), UiKit.Bone, TextAnchor.LowerRight);
            UiKit.Stretch(count.rectTransform, 4f, 3f, 8f, 4f);
            UiKit.AddShadow(count, 1f, 0.9f);
            mark = UiKit.Label("Equipped", root, "E", Mathf.Max(12, Mathf.RoundToInt(size * 0.18f)), UiKit.Gold, TextAnchor.UpperLeft, FontStyle.Bold);
            UiKit.Stretch(mark.rectTransform, 8f, 4f, 4f, 4f);
            mark.enabled = false;
        }

        public void Set(ItemDef def, int amount, bool showCount, bool equipped, bool dim = false)
        {
            if (initialised && def == shownDef && amount == shownCount && showCount == shownShowCount && equipped == shownEquipped && dim == shownDim) return;
            initialised = true;
            shownDef = def;
            shownCount = amount;
            shownShowCount = showCount;
            shownEquipped = equipped;
            shownDim = dim;

            Sprite art = def != null ? def.Icon : null;
            if (def == null)
            {
                icon.enabled = false;
                abbrev.text = "";
            }
            else if (art != null)
            {
                icon.sprite = art;
                icon.enabled = true;
                abbrev.text = "";
            }
            else
            {
                icon.sprite = UiKit.GetSprite("icon_placeholder");
                icon.enabled = icon.sprite != null;
                abbrev.text = UiKit.Abbrev(def.name);
            }
            icon.color = dim ? new Color(1f, 1f, 1f, 0.35f) : Color.white;
            abbrev.color = dim ? new Color(UiKit.Muted.r, UiKit.Muted.g, UiKit.Muted.b, 0.5f) : UiKit.Muted;
            count.text = def != null && showCount ? amount.ToString() : "";
            count.color = amount > 0 ? UiKit.Bone : UiKit.DimRed;
            mark.enabled = equipped && def != null;
        }
    }

    /// <summary>Vertical list of selectable rows driven by both the pointer and the Menu* input flags.</summary>
    public class UiMenuList
    {
        class Row
        {
            public RectTransform rt;
            public Text label, value;
            public Image wash;
            public Color valueColor;
            public float glow, shownGlow = -1f;
        }

        public readonly RectTransform root;
        public Action<int> Confirmed;
        public Action<int> Highlighted;
        readonly List<Row> rows = new List<Row>();
        readonly float width, rowHeight;
        readonly int fontSize;
        int selected;

        public int Selected { get { return selected; } }
        public int Count { get { return rows.Count; } }

        public UiMenuList(string name, Transform parent, float width, float rowHeight, int fontSize)
        {
            this.width = width;
            this.rowHeight = rowHeight;
            this.fontSize = fontSize;
            root = UiKit.Rect(name, parent);
            root.sizeDelta = new Vector2(width, 0f);
        }

        public int Add(string label)
        {
            int index = rows.Count;
            var r = new Row();
            r.rt = UiKit.Rect("Row" + index, root);
            UiKit.TL(r.rt, 0f, index * rowHeight, width, rowHeight);
            UiKit.HitArea(r.rt);
            r.wash = UiKit.Img("Wash", r.rt, UiKit.GetSprite("row_highlight"), UiKit.Clear);
            UiKit.Stretch(r.wash.rectTransform, 0f, 3f, 0f, 3f);
            r.label = UiKit.Label("Label", r.rt, label, fontSize, UiKit.Bone, TextAnchor.MiddleLeft);
            UiKit.Stretch(r.label.rectTransform, 24f, 0f, 16f, 0f);
            r.value = UiKit.Label("Value", r.rt, "", fontSize, UiKit.Bone, TextAnchor.MiddleRight);
            UiKit.Stretch(r.value.rectTransform, 24f, 0f, 18f, 0f);
            r.valueColor = UiKit.Bone;
            var spot = r.rt.gameObject.AddComponent<UiHotspot>();
            spot.index = index;
            spot.Entered = OnEnter;
            spot.Clicked = OnClick;
            rows.Add(r);
            root.sizeDelta = new Vector2(width, rows.Count * rowHeight);
            return index;
        }

        void OnEnter(int index) { Select(index); }

        void OnClick(int index, bool alternate)
        {
            Select(index);
            if (!alternate && Confirmed != null) Confirmed(index);
        }

        public void Select(int index)
        {
            if (rows.Count == 0) return;
            index = Mathf.Clamp(index, 0, rows.Count - 1);
            if (index == selected) return;
            selected = index;
            if (Highlighted != null) Highlighted(index);
        }

        public void Move(int direction)
        {
            int n = rows.Count;
            if (n == 0) return;
            Select(((selected + direction) % n + n) % n);
        }

        public void SetLabel(int index, string text)
        {
            if (index >= 0 && index < rows.Count) rows[index].label.text = text ?? "";
        }

        public void SetValue(int index, string text, Color color)
        {
            if (index < 0 || index >= rows.Count) return;
            var r = rows[index];
            r.value.text = text ?? "";
            r.valueColor = color;
            r.value.color = color;
        }

        public void Tick(float dt)
        {
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                r.glow = Mathf.MoveTowards(r.glow, i == selected ? 1f : 0f, dt * 9f);
                if (Mathf.Abs(r.glow - r.shownGlow) < 0.001f) continue;
                r.shownGlow = r.glow;
                float washAlpha = r.wash.sprite != null ? 0.85f : 0.16f;
                r.wash.color = new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, r.glow * washAlpha);
                r.label.color = Color.Lerp(new Color(UiKit.Bone.r, UiKit.Bone.g, UiKit.Bone.b, 0.78f), UiKit.GoldBright, r.glow);
            }
        }
    }

    /// <summary>Base for the full-screen menus. GameHud owns pausing and the cursor; screens only draw and take input.</summary>
    public abstract class UiScreen
    {
        protected GameHud hud;
        public RectTransform root;
        protected CanvasGroup group;
        float fade;
        int openFrame;
        bool shownGamepad;

        public bool IsOpen { get; private set; }
        public virtual bool PausesGame { get { return true; } }

        public void Build(GameHud owner, Transform parent, string name)
        {
            hud = owner;
            root = UiKit.Rect(name, parent);
            UiKit.Stretch(root);
            group = root.gameObject.AddComponent<CanvasGroup>();
            OnBuild();
            root.gameObject.SetActive(false);
        }

        public void Open()
        {
            IsOpen = true;
            fade = 0f;
            group.alpha = 0f;
            openFrame = Time.frameCount;
            shownGamepad = GameInput.UsingGamepad;
            root.gameObject.SetActive(true);
            OnOpen();
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            OnClose();
            root.gameObject.SetActive(false);
        }

        public void Tick(float dt)
        {
            if (!IsOpen) return;
            if (fade < 1f)
            {
                fade = Mathf.MoveTowards(fade, 1f, dt * 7f);
                group.alpha = UiKit.Smooth(fade);
            }
            if (shownGamepad != GameInput.UsingGamepad)
            {
                shownGamepad = GameInput.UsingGamepad;
                OnDeviceChanged();
            }
            // The press that opened the screen is still set this frame; do not let it act twice.
            if (Time.frameCount > openFrame) HandleInput();
            if (!IsOpen) return;
            OnTick(dt);
        }

        protected Image Backdrop(float alpha)
        {
            var img = UiKit.Img("Backdrop", root, null, new Color(0f, 0f, 0f, alpha));
            img.raycastTarget = true;
            UiKit.Stretch(img.rectTransform);
            return img;
        }

        protected abstract void OnBuild();
        protected virtual void OnOpen() { }
        protected virtual void OnClose() { }
        protected virtual void OnDeviceChanged() { }
        protected virtual void OnTick(float dt) { }
        protected abstract void HandleInput();
    }
}
