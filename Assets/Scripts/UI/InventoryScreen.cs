using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Ashfall
{
    /// <summary>Bag grid, item detail and equipment column. Confirm equips, the alternate action moves a stack.</summary>
    public class InventoryScreen : UiScreen
    {
        const float SlotSize = 92f;
        const float SlotStep = 100f;
        const int StatRows = 5;

        static readonly string[] EquipCaptions = { "Right Hand", "Left Hand", "Talisman I", "Talisman II" };
        static readonly string[] AttributeNames = { "Level", "Vigor", "Endurance", "Strength", "Max Health", "Max Stamina", "Attack", "Embers" };

        readonly UiItemSlot[] slots = new UiItemSlot[Inventory.SlotCount];
        readonly UiItemSlot[] equipSlots = new UiItemSlot[4];
        readonly Text[] equipNames = new Text[4];
        readonly Text[] statLabels = new Text[StatRows];
        readonly Text[] statValues = new Text[StatRows];
        readonly Text[] attributeValues = new Text[8];

        RectTransform cursor, moveMark;
        Image cursorImage;
        UiItemSlot detailSlot;
        Text detailName, detailType, detailBody, detailHint, statusText, footer;
        Image detailRule;

        int selected;
        int moveFrom = -1;
        int shownVersion = -1;
        int shownEmbers = -1;
        bool dirty = true;
        float statusTimer;
        Vector2 cursorPos;

        // ------------------------------------------------------------ build
        protected override void OnBuild()
        {
            Backdrop(0.6f);
            var frame = UiKit.Rect("Frame", root);
            UiKit.Place(frame, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1568f, 770f));

            var title = UiKit.Label("Title", frame, UiKit.Spaced("Inventory"), 38, UiKit.Gold, TextAnchor.MiddleLeft);
            UiKit.TL(title.rectTransform, 6f, 0f, 700f, 52f);
            var rule = UiKit.Line("TitleRule", frame, new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.35f));
            UiKit.TL(rule.rectTransform, 0f, 60f, 1568f, 1.5f);

            BuildGrid(frame);
            BuildDetail(frame);
            BuildEquipment(frame);

            footer = UiKit.Label("Footer", frame, "", 18, UiKit.Muted, TextAnchor.MiddleCenter);
            UiKit.TL(footer.rectTransform, 0f, 734f, 1568f, 30f);
        }

        void BuildGrid(RectTransform frame)
        {
            var panel = UiKit.PanelFrame("Bag", frame);
            UiKit.TL(panel.rectTransform, 0f, 78f, 648f, 644f);
            var header = UiKit.Label("Header", panel.transform, UiKit.Spaced("Pack"), 17, UiKit.Muted, TextAnchor.MiddleLeft);
            UiKit.TL(header.rectTransform, 32f, 24f, 300f, 26f);

            var grid = UiKit.Rect("Grid", panel.transform);
            UiKit.TL(grid, 28f, 62f, 592f, 492f);
            for (int i = 0; i < Inventory.SlotCount; i++)
            {
                int col = i % Inventory.Columns, row = i / Inventory.Columns;
                var slot = new UiItemSlot("Slot" + i, grid, SlotSize, true);
                UiKit.TL(slot.root, col * SlotStep, row * SlotStep, SlotSize, SlotSize);
                var spot = slot.root.gameObject.AddComponent<UiHotspot>();
                spot.index = i;
                spot.Entered = OnSlotEntered;
                spot.Clicked = OnSlotClicked;
                slots[i] = slot;
            }

            var mark = UiKit.Baked("MoveMark", grid, "slot_selected", new Color(UiKit.Bone.r, UiKit.Bone.g, UiKit.Bone.b, 0.2f));
            mark.color = new Color(UiKit.Bone.r, UiKit.Bone.g, UiKit.Bone.b, mark.sprite != null ? 0.55f : 0.14f);
            moveMark = mark.rectTransform;
            UiKit.Place(moveMark, new Vector2(0f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(SlotSize + 6f, SlotSize + 6f));
            moveMark.gameObject.SetActive(false);

            cursorImage = UiKit.Baked("Cursor", grid, "slot_selected", new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.25f));
            cursor = cursorImage.rectTransform;
            UiKit.Place(cursor, new Vector2(0f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(SlotSize + 10f, SlotSize + 10f));

            statusText = UiKit.Label("Status", panel.transform, "", 18, UiKit.Muted, TextAnchor.MiddleLeft);
            UiKit.TL(statusText.rectTransform, 32f, 580f, 584f, 30f);
        }

        void BuildDetail(RectTransform frame)
        {
            var panel = UiKit.PanelFrame("Detail", frame);
            UiKit.TL(panel.rectTransform, 668f, 78f, 460f, 644f);

            detailSlot = new UiItemSlot("Preview", panel.transform, 112f, false);
            UiKit.TL(detailSlot.root, 32f, 34f, 112f, 112f);
            detailName = UiKit.Label("Name", panel.transform, "", 27, UiKit.Gold, TextAnchor.UpperLeft);
            UiKit.Wrapped(detailName, 0.95f);
            UiKit.TL(detailName.rectTransform, 160f, 36f, 272f, 72f);
            detailType = UiKit.Label("Type", panel.transform, "", 17, UiKit.Muted, TextAnchor.UpperLeft);
            UiKit.TL(detailType.rectTransform, 160f, 112f, 272f, 26f);

            detailRule = UiKit.Divider("Rule", panel.transform, 396f);
            detailRule.rectTransform.anchorMin = detailRule.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            detailRule.rectTransform.anchoredPosition = new Vector2(0f, -176f);

            detailBody = UiKit.Label("Description", panel.transform, "", 20, UiKit.Bone, TextAnchor.UpperLeft);
            UiKit.Wrapped(detailBody, 1.15f);
            UiKit.TL(detailBody.rectTransform, 34f, 204f, 392f, 170f);

            for (int i = 0; i < StatRows; i++)
            {
                float y = 388f + i * 34f;
                var line = UiKit.Line("StatRule" + i, panel.transform, new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.14f));
                UiKit.TL(line.rectTransform, 34f, y + 32f, 392f, 1f);
                statLabels[i] = UiKit.Label("StatLabel" + i, panel.transform, "", 18, UiKit.Muted, TextAnchor.MiddleLeft);
                UiKit.TL(statLabels[i].rectTransform, 34f, y, 220f, 32f);
                statValues[i] = UiKit.Label("StatValue" + i, panel.transform, "", 18, UiKit.Bone, TextAnchor.MiddleRight);
                UiKit.TL(statValues[i].rectTransform, 150f, y, 276f, 32f);
            }

            detailHint = UiKit.Label("Hint", panel.transform, "", 18, UiKit.Gold, TextAnchor.MiddleLeft);
            UiKit.TL(detailHint.rectTransform, 34f, 580f, 392f, 30f);
        }

        void BuildEquipment(RectTransform frame)
        {
            var panel = UiKit.PanelFrame("Equipment", frame);
            UiKit.TL(panel.rectTransform, 1148f, 78f, 420f, 644f);
            var header = UiKit.Label("Header", panel.transform, UiKit.Spaced("Equipment"), 17, UiKit.Muted, TextAnchor.MiddleLeft);
            UiKit.TL(header.rectTransform, 32f, 24f, 340f, 26f);

            for (int i = 0; i < 4; i++)
            {
                float y = 60f + i * 74f;
                equipSlots[i] = new UiItemSlot("Equip" + i, panel.transform, 64f, false);
                UiKit.TL(equipSlots[i].root, 32f, y, 64f, 64f);
                var caption = UiKit.Label("Caption" + i, panel.transform, UiKit.Spaced(EquipCaptions[i]), 13, UiKit.Muted, TextAnchor.MiddleLeft);
                UiKit.TL(caption.rectTransform, 110f, y + 6f, 280f, 20f);
                equipNames[i] = UiKit.Label("Name" + i, panel.transform, "", 20, UiKit.Bone, TextAnchor.MiddleLeft);
                UiKit.TL(equipNames[i].rectTransform, 110f, y + 28f, 280f, 30f);
            }

            var rule = UiKit.Divider("Rule", panel.transform, 356f);
            rule.rectTransform.anchorMin = rule.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            rule.rectTransform.anchoredPosition = new Vector2(0f, -374f);

            var attrHeader = UiKit.Label("AttributesHeader", panel.transform, UiKit.Spaced("Attributes"), 17, UiKit.Muted, TextAnchor.MiddleLeft);
            UiKit.TL(attrHeader.rectTransform, 32f, 392f, 340f, 26f);
            for (int i = 0; i < AttributeNames.Length; i++)
            {
                float y = 424f + i * 24f;
                var label = UiKit.Label("Attr" + i, panel.transform, AttributeNames[i], 17, i < 4 ? UiKit.Bone : UiKit.Muted, TextAnchor.MiddleLeft);
                UiKit.TL(label.rectTransform, 34f, y, 220f, 24f);
                attributeValues[i] = UiKit.Label("AttrValue" + i, panel.transform, "", 17, i == 0 ? UiKit.Gold : UiKit.Bone, TextAnchor.MiddleRight);
                UiKit.TL(attributeValues[i].rectTransform, 200f, y, 186f, 24f);
            }
        }

        // ------------------------------------------------------------ flow
        protected override void OnOpen()
        {
            moveFrom = -1;
            statusTimer = 0f;
            statusText.text = "";
            selected = Mathf.Clamp(selected, 0, Inventory.SlotCount - 1);
            cursorPos = SlotCentre(selected);
            cursor.anchoredPosition = cursorPos;
            dirty = true;
            Refresh();
        }

        protected override void OnDeviceChanged() { dirty = true; }

        protected override void HandleInput()
        {
            var keyboard = Keyboard.current;
            var pad = Gamepad.current;
            // GameInput clears InventoryPressed while a menu is open, so the toggle keys are read directly.
            bool toggle = keyboard != null && (keyboard.tabKey.wasPressedThisFrame || keyboard.iKey.wasPressedThisFrame);
            if (pad != null && pad.selectButton.wasPressedThisFrame) toggle = true;

            if (GameInput.MenuCancel)
            {
                if (moveFrom >= 0)
                {
                    moveFrom = -1;
                    SetStatus("", 0f);
                    dirty = true;
                }
                else hud.CloseMenus();
                return;
            }
            if (toggle)
            {
                hud.CloseMenus();
                return;
            }

            int col = selected % Inventory.Columns, row = selected / Inventory.Columns;
            if (GameInput.MenuLeft) col = (col + Inventory.Columns - 1) % Inventory.Columns;
            if (GameInput.MenuRight) col = (col + 1) % Inventory.Columns;
            if (GameInput.MenuUp) row = (row + Inventory.Rows - 1) % Inventory.Rows;
            if (GameInput.MenuDown) row = (row + 1) % Inventory.Rows;
            Select(row * Inventory.Columns + col);

            if (GameInput.MenuConfirm) Confirm();
            else if (GameInput.MenuAlt) Alternate();
        }

        protected override void OnTick(float dt)
        {
            if (hud.InventoryVersion != shownVersion) dirty = true;
            var gm = GameManager.Instance;
            if (gm != null && gm.embers != shownEmbers) dirty = true;
            if (dirty) Refresh();

            cursorPos = Vector2.Lerp(cursorPos, SlotCentre(selected), 1f - Mathf.Exp(-28f * dt));
            cursor.anchoredPosition = cursorPos;
            float pulse = 0.82f + 0.18f * Mathf.Sin(Time.unscaledTime * 4.2f);
            Color c = moveFrom >= 0 ? UiKit.Bone : Color.white;
            if (cursorImage.sprite == null) c = new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.3f);
            c.a *= pulse;
            cursorImage.color = c;

            if (statusTimer > 0f)
            {
                statusTimer -= dt;
                if (statusTimer <= 0f && moveFrom < 0) statusText.text = "";
            }
        }

        static Vector2 SlotCentre(int index)
        {
            int col = index % Inventory.Columns, row = index / Inventory.Columns;
            return new Vector2(col * SlotStep + SlotSize * 0.5f, -(row * SlotStep + SlotSize * 0.5f));
        }

        static Inventory Bag()
        {
            var p = PlayerController.Instance;
            return p != null ? p.inventory : null;
        }

        void Select(int index)
        {
            index = Mathf.Clamp(index, 0, Inventory.SlotCount - 1);
            if (index == selected) return;
            selected = index;
            dirty = true;
        }

        void OnSlotEntered(int index)
        {
            if (IsOpen) Select(index);
        }

        void OnSlotClicked(int index, bool alternate)
        {
            if (!IsOpen) return;
            Select(index);
            if (alternate) Alternate();
            else Confirm();
        }

        void Confirm()
        {
            var inv = Bag();
            if (inv == null) return;
            if (moveFrom >= 0)
            {
                int from = moveFrom;
                moveFrom = -1;
                if (from != selected) inv.Swap(from, selected);
                SetStatus("", 0f);
                dirty = true;
                return;
            }
            var stack = inv.slots[selected];
            if (stack == null || stack.def == null) return;
            string line = inv.ToggleEquip(stack.def);
            if (line != null)
            {
                hud.Toast(line, stack.def.Icon);
                SetStatus(line, 2.5f);
            }
            else SetStatus(stack.def.name + " cannot be equipped", 2f);
            dirty = true;
        }

        void Alternate()
        {
            var inv = Bag();
            if (inv == null) return;
            if (moveFrom >= 0)
            {
                moveFrom = -1;
                SetStatus("", 0f);
            }
            else if (inv.slots[selected] != null)
            {
                moveFrom = selected;
                SetStatus("Moving " + inv.slots[selected].def.name + " — choose a slot", 0f);
            }
            dirty = true;
        }

        void SetStatus(string text, float seconds)
        {
            statusText.text = text;
            statusTimer = seconds;
        }

        // ------------------------------------------------------------ drawing
        void Refresh()
        {
            dirty = false;
            shownVersion = hud.InventoryVersion;
            var inv = Bag();
            var gm = GameManager.Instance;
            var player = PlayerController.Instance;
            if (inv == null) moveFrom = -1;

            for (int i = 0; i < slots.Length; i++)
            {
                var stack = inv != null ? inv.slots[i] : null;
                if (stack != null && stack.def != null) slots[i].Set(stack.def, stack.count, stack.count > 1, inv.IsEquipped(stack.def.id));
                else slots[i].Set(null, 0, false, false);
            }

            moveMark.gameObject.SetActive(moveFrom >= 0);
            if (moveFrom >= 0) moveMark.anchoredPosition = SlotCentre(moveFrom);

            DrawEquip(0, inv != null ? ItemDatabase.Get(inv.weaponId) : null);
            DrawEquip(1, inv != null ? ItemDatabase.Get(inv.shieldId) : null);
            DrawEquip(2, inv != null ? ItemDatabase.Get(inv.talismans[0]) : null);
            DrawEquip(3, inv != null ? ItemDatabase.Get(inv.talismans[1]) : null);

            shownEmbers = gm != null ? gm.embers : -1;
            attributeValues[0].text = gm != null ? gm.level.ToString() : "—";
            attributeValues[1].text = gm != null ? gm.vigor.ToString() : "—";
            attributeValues[2].text = gm != null ? gm.endurance.ToString() : "—";
            attributeValues[3].text = gm != null ? gm.strength.ToString() : "—";
            attributeValues[4].text = player != null ? Mathf.RoundToInt(player.maxHealth).ToString() : "—";
            attributeValues[5].text = player != null ? Mathf.RoundToInt(player.maxStamina).ToString() : "—";
            attributeValues[6].text = player != null ? Mathf.RoundToInt(player.weaponDamage).ToString() : "—";
            attributeValues[7].text = gm != null ? gm.embers.ToString() : "—";

            DrawDetail(inv, gm);
            DrawFooter();
        }

        void DrawEquip(int index, ItemDef def)
        {
            equipSlots[index].Set(def, 0, false, false);
            equipNames[index].text = def != null ? def.name : "Empty";
            equipNames[index].color = def != null ? UiKit.Bone : new Color(UiKit.Muted.r, UiKit.Muted.g, UiKit.Muted.b, 0.6f);
        }

        void DrawDetail(Inventory inv, GameManager gm)
        {
            var stack = inv != null ? inv.slots[selected] : null;
            ItemDef def = stack != null ? stack.def : null;
            for (int i = 0; i < StatRows; i++)
            {
                statLabels[i].text = "";
                statValues[i].text = "";
            }
            if (def == null)
            {
                detailSlot.Set(null, 0, false, false);
                detailName.text = "";
                detailType.text = "Empty slot";
                detailBody.text = "";
                detailHint.text = "";
                detailRule.enabled = false;
                return;
            }

            bool equipped = inv.IsEquipped(def.id);
            detailRule.enabled = true;
            detailSlot.Set(def, stack.count, stack.count > 1, equipped);
            detailName.text = def.name ?? "";
            detailType.text = UiKit.TypeName(def.type) + (equipped ? "  ·  Equipped" : "");
            detailBody.text = def.description ?? "";

            int row = 0;
            switch (def.type)
            {
                case ItemType.Weapon:
                    Stat(ref row, "Damage", Whole(def.damage));
                    if (gm != null) Stat(ref row, "Attack at Strength " + gm.strength, Whole(def.damage * gm.DamageScaleFor(gm.strength)));
                    Stat(ref row, "Stance damage", Whole(def.poiseDamage));
                    Stat(ref row, "Stamina cost", "×" + def.staminaMult.ToString("0.0#", CultureInfo.InvariantCulture));
                    Stat(ref row, "Reach", def.bladeLength.ToString("0.00", CultureInfo.InvariantCulture) + " m");
                    detailHint.text = equipped ? "In hand" : UiKit.Hint("E", "A", "Equip");
                    break;
                case ItemType.Shield:
                    Stat(ref row, "Guard stability", Percent(def.guardStability));
                    Stat(ref row, "Damage absorbed", Percent(def.guardAbsorb));
                    detailHint.text = UiKit.Hint("E", "A", equipped ? "Remove" : "Equip");
                    break;
                case ItemType.Talisman:
                    Stat(ref row, "Effect", EffectLine(def));
                    detailHint.text = UiKit.Hint("E", "A", equipped ? "Remove" : "Equip");
                    break;
                case ItemType.Consumable:
                    Stat(ref row, "Effect", EffectLine(def));
                    if (def.id == ItemDatabase.Flask) Stat(ref row, "Charges", inv.flaskCharges + " / " + inv.flaskMax);
                    else Stat(ref row, "Held", inv.Count(def.id).ToString());
                    detailHint.text = UiKit.Hint("R", "X", "Use from the quick slot");
                    break;
                default:
                    Stat(ref row, "Held", inv.Count(def.id).ToString());
                    detailHint.text = "";
                    break;
            }
        }

        void Stat(ref int row, string label, string value)
        {
            if (row >= StatRows) return;
            statLabels[row].text = label;
            statValues[row].text = value;
            row++;
        }

        static string Whole(float v) { return Mathf.RoundToInt(v).ToString(); }
        static string Percent(float v) { return Mathf.RoundToInt(v * 100f) + "%"; }

        static string EffectLine(ItemDef def)
        {
            switch (def.effect)
            {
                case "flask": return "Restores " + Percent(def.power) + " of max health";
                case "heal": return "Restores " + Percent(def.power) + " of max health";
                case "stamina": return "Refills stamina, quickens it for " + Whole(def.power) + "s";
                case "embers": return "Grants " + Whole(def.power) + " embers";
                case "vigor": return "+" + Percent(def.power) + " maximum health";
                case "endurance": return "+" + Percent(def.power) + " maximum stamina";
                default: return "—";
            }
        }

        void DrawFooter()
        {
            if (moveFrom >= 0)
                footer.text = UiKit.Hint("E", "A", "Place") + "        " + UiKit.Hint("Esc", "B", "Cancel move");
            else
                footer.text = UiKit.Hint("E", "A", "Equip / Remove") + "        " + UiKit.Hint("R", "X", "Move") + "        " +
                    UiKit.Hint("Tab", "View", "Close");
        }
    }
}
