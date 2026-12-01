using System.Collections;
using UnityEngine;

namespace Ashfall
{
    public class Pickup : Interactable
    {
        public string itemId = "herb_moorwort";
        public int count = 1;

        public override string Prompt
        {
            get
            {
                var d = ItemDatabase.Get(itemId);
                return "Take " + (d != null ? d.name : itemId) + (count > 1 ? " x" + count : "");
            }
        }

        public static Pickup Spawn(string id, int count, Vector3 position)
        {
            var prefab = Resources.Load<GameObject>("Prefabs/Pickup");
            var go = prefab != null ? Instantiate(prefab, position, Quaternion.identity) : new GameObject("Pickup");
            go.transform.position = position;
            var p = go.GetComponent<Pickup>();
            if (p == null) p = go.AddComponent<Pickup>();
            p.itemId = id;
            p.count = count;
            return p;
        }

        public override void Interact(PlayerController player)
        {
            var d = ItemDatabase.Get(itemId);
            if (d == null) { Destroy(gameObject); return; }
            if (!player.inventory.Add(itemId, count))
            {
                GameUI.Toast("Pack is full");
                return;
            }
            GameUI.Toast(d.name + (count > 1 ? " x" + count : ""), d.Icon);
            Sfx.Play("pickup", transform.position);
            Destroy(gameObject);
        }
    }
}
