using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ashfall
{
    public enum ItemType { Weapon, Shield, Consumable, Talisman, Key, Material }

    public class ItemDef
    {
        public string id, name, description;
        public ItemType type;
        public int maxStack = 1;
        public float damage, poiseDamage = 14f, staminaMult = 1f;
        public float guardStability, guardAbsorb = 1f;
        public string model;
        public float bladeLength = 1f;
        public string effect;
        public float power;
        Sprite icon;
        bool iconLoaded;

        public Sprite Icon
        {
            get
            {
                if (!iconLoaded)
                {
                    icon = Resources.Load<Sprite>("Icons/" + id);
                    iconLoaded = true;
                }
                return icon;
            }
        }
    }

    public static class ItemDatabase
    {
        static readonly Dictionary<string, ItemDef> items = new Dictionary<string, ItemDef>();
        public const string Flask = "flask_ember";

        static ItemDatabase()
        {
            Add(new ItemDef { id = "sword_long", name = "Pilgrim's Longsword", type = ItemType.Weapon, damage = 112, model = "Sword_Long", bladeLength = 1.0f,
                description = "A plain, honest blade carried the length of the Ashen Road. Its edge has outlasted three scabbards." });
            Add(new ItemDef { id = "sword_wayfarer", name = "Wayfarer's Blade", type = ItemType.Weapon, damage = 96, staminaMult = 0.8f, model = "Sword_Wayfarer", bladeLength = 0.9f,
                description = "Short and broad, favoured by road-wardens. Lighter in the hand, and so costs less breath to swing." });
            Add(new ItemDef { id = "sword_estoc", name = "Varrow Estoc", type = ItemType.Weapon, damage = 128, poiseDamage = 18f, staminaMult = 1.1f, model = "Sword_Estoc", bladeLength = 1.15f,
                description = "An edgeless thrusting sword from the armoury of Caer Varrow, made to find the gaps in plate." });
            Add(new ItemDef { id = "sword_cinder", name = "Cinderbrand", type = ItemType.Weapon, damage = 420, poiseDamage = 46f, staminaMult = 0.75f, model = "Sword_Cinder", bladeLength = 1.1f, effect = "cinder",
                description = "Quenched in the last wayfire of the old kingdom, this blade never cooled. Every cut leaves a spray of living embers, and the Warden remembers the heat." });
            Add(new ItemDef { id = "shield_heater", name = "Pilgrim's Heater", type = ItemType.Shield, guardStability = 0.58f, guardAbsorb = 1f, model = "Shield_Heater",
                description = "Linden boards under green-painted linen. Turns aside a blow entirely, if the arm behind it holds." });
            Add(new ItemDef { id = "shield_round", name = "Levy Round Shield", type = ItemType.Shield, guardStability = 0.42f, guardAbsorb = 0.86f, model = "Shield_Round",
                description = "Issued by the hundred to Varrow's levies. Sturdy enough, though some of each blow bites through." });
            Add(new ItemDef { id = "shield_kite", name = "Oathguard Kite Shield", type = ItemType.Shield, guardStability = 0.72f, guardAbsorb = 1f, model = "Shield_Kite",
                description = "A tall iron-bound shield borne by the Warden's sworn guard. Heavy, and all but unshakeable." });
            Add(new ItemDef { id = Flask, name = "Emberdraught", type = ItemType.Consumable, effect = "flask", power = 0.5f,
                description = "A flask of banked embers steeped in spirit. Restores vigour. Refilled wherever a wayfire burns." });
            Add(new ItemDef { id = "herb_moorwort", name = "Moorwort", type = ItemType.Consumable, maxStack = 10, effect = "heal", power = 0.18f,
                description = "A bitter moorland leaf. Chewed, it closes shallow wounds." });
            Add(new ItemDef { id = "tonic_gale", name = "Gale Tonic", type = ItemType.Consumable, maxStack = 5, effect = "stamina", power = 45f,
                description = "Sharp green spirit that quickens the breath. Stamina returns faster for a short while." });
            Add(new ItemDef { id = "ember_shard", name = "Ember Shard", type = ItemType.Consumable, maxStack = 20, effect = "embers", power = 800f,
                description = "A cinder that never cooled. Crush it to claim the embers within." });
            Add(new ItemDef { id = "charm_vigor", name = "Hearthstone Charm", type = ItemType.Talisman, effect = "vigor", power = 0.12f,
                description = "A river stone that stays warm to the touch. Raises maximum health." });
            Add(new ItemDef { id = "charm_wind", name = "Kestrel Feather", type = ItemType.Talisman, effect = "endurance", power = 0.15f,
                description = "Feather of a moorland kestrel, bound in red thread. Raises maximum stamina." });
            Add(new ItemDef { id = "key_gate", name = "Warden's Key", type = ItemType.Key,
                description = "A heavy iron key, its bow worked into a crown of thorns. It opens the inner door of Caer Varrow." });
            Add(new ItemDef { id = "mat_iron", name = "Iron Scrap", type = ItemType.Material, maxStack = 99,
                description = "Broken links and bent rivets. A smith could make use of it." });
            Add(new ItemDef { id = "mat_coin", name = "Old Varrow Mark", type = ItemType.Material, maxStack = 99,
                description = "A coin stamped with the Warden's crown. No one is left to honour it." });
            Add(new ItemDef { id = "boss_sigil", name = "Oathbound Sigil", type = ItemType.Key,
                description = "The Warden's seal, still warm. Proof that an oath can end." });
        }

        static void Add(ItemDef def) { items[def.id] = def; }

        public static ItemDef Get(string id)
        {
            ItemDef d;
            return id != null && items.TryGetValue(id, out d) ? d : null;
        }

        public static IEnumerable<ItemDef> All { get { return items.Values; } }
    }

    public class ItemStack
    {
        public ItemDef def;
        public int count;
    }

    public class Inventory
    {
        public const int Columns = 6, Rows = 5, SlotCount = Columns * Rows;
        public readonly ItemStack[] slots = new ItemStack[SlotCount];
        public string weaponId = "sword_long";
        public string shieldId = "shield_heater";
        public readonly string[] talismans = new string[2];
        public int flaskCharges = 4, flaskMax = 4;
        public int quickIndex;
        public event Action Changed;

        public void NotifyChanged() { if (Changed != null) Changed(); }

        public int Count(string id)
        {
            int n = 0;
            foreach (var s in slots) if (s != null && s.def.id == id) n += s.count;
            return n;
        }

        public bool Add(string id, int count = 1)
        {
            var def = ItemDatabase.Get(id);
            if (def == null) return false;
            for (int i = 0; i < SlotCount && count > 0; i++)
            {
                var s = slots[i];
                if (s == null || s.def != def || s.count >= def.maxStack) continue;
                int add = Mathf.Min(count, def.maxStack - s.count);
                s.count += add;
                count -= add;
            }
            for (int i = 0; i < SlotCount && count > 0; i++)
            {
                if (slots[i] != null) continue;
                int add = Mathf.Min(count, def.maxStack);
                slots[i] = new ItemStack { def = def, count = add };
                count -= add;
            }
            NotifyChanged();
            return count == 0;
        }

        public bool Remove(string id, int count = 1)
        {
            if (Count(id) < count) return false;
            for (int i = SlotCount - 1; i >= 0 && count > 0; i--)
            {
                var s = slots[i];
                if (s == null || s.def.id != id) continue;
                int take = Mathf.Min(count, s.count);
                s.count -= take;
                count -= take;
                if (s.count == 0) slots[i] = null;
            }
            NotifyChanged();
            return true;
        }

        public void Swap(int a, int b)
        {
            var t = slots[a];
            slots[a] = slots[b];
            slots[b] = t;
            NotifyChanged();
        }

        public bool IsEquipped(string id)
        {
            return weaponId == id || shieldId == id || talismans[0] == id || talismans[1] == id;
        }

        /// <summary>Equips or unequips the item; returns a short status line for the UI.</summary>
        public string ToggleEquip(ItemDef def)
        {
            switch (def.type)
            {
                case ItemType.Weapon: weaponId = def.id; break;
                case ItemType.Shield: shieldId = shieldId == def.id ? null : def.id; break;
                case ItemType.Talisman:
                    if (talismans[0] == def.id) talismans[0] = null;
                    else if (talismans[1] == def.id) talismans[1] = null;
                    else if (talismans[0] == null) talismans[0] = def.id;
                    else talismans[1] = def.id;
                    break;
                default: return null;
            }
            NotifyChanged();
            return IsEquipped(def.id) ? def.name + " equipped" : def.name + " removed";
        }

        /// <summary>Quick-use list: the flask first, then every consumable stack in bag order.</summary>
        public List<ItemDef> QuickItems()
        {
            var list = new List<ItemDef> { ItemDatabase.Get(ItemDatabase.Flask) };
            foreach (var s in slots)
                if (s != null && s.def.type == ItemType.Consumable && !list.Contains(s.def)) list.Add(s.def);
            return list;
        }

        public ItemDef CurrentQuick()
        {
            var q = QuickItems();
            quickIndex = Mathf.Clamp(quickIndex, 0, q.Count - 1);
            return q[quickIndex];
        }

        public void CycleQuick(int dir)
        {
            int n = QuickItems().Count;
            quickIndex = ((quickIndex + dir) % n + n) % n;
            NotifyChanged();
        }

        public int QuickCount(ItemDef def)
        {
            return def.id == ItemDatabase.Flask ? flaskCharges : Count(def.id);
        }

        public float TalismanBonus(string effect)
        {
            float total = 0f;
            foreach (var id in talismans)
            {
                var d = ItemDatabase.Get(id);
                if (d != null && d.effect == effect) total += d.power;
            }
            return total;
        }
    }
}
