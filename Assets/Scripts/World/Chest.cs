using System.Collections;
using UnityEngine;

namespace Ashfall
{
    public class Chest : Interactable
    {
        public string[] items = { "ember_shard" };
        public int[] counts = { 1 };
        public Transform lid;
        public float openAngle = -70f;
        public bool opened;

        public override string Prompt { get { return "Open chest"; } }
        public override bool Available { get { return !opened; } }

        public override void Interact(PlayerController player)
        {
            opened = true;
            Sfx.Play("chest", transform.position);
            StartCoroutine(Open(player));
        }

        IEnumerator Open(PlayerController player)
        {
            float t = 0f;
            Quaternion from = lid != null ? lid.localRotation : Quaternion.identity;
            Quaternion to = from * Quaternion.Euler(openAngle, 0f, 0f);
            while (t < 1f)
            {
                t += Time.deltaTime * 1.6f;
                if (lid != null) lid.localRotation = Quaternion.Slerp(from, to, Mathf.SmoothStep(0f, 1f, t));
                yield return null;
            }
            for (int i = 0; i < items.Length; i++)
            {
                var d = ItemDatabase.Get(items[i]);
                int c = i < counts.Length ? counts[i] : 1;
                if (d == null) continue;
                player.inventory.Add(items[i], c);
                GameUI.Toast(d.name + (c > 1 ? " x" + c : ""), d.Icon);
                yield return new WaitForSeconds(0.35f);
            }
        }
    }
}
