using System.Collections;
using UnityEngine;

namespace Ashfall
{
    /// <summary>Embers dropped on death; reclaimed by returning to the spot.</summary>
    public class EmberRemnant : Interactable
    {
        public int amount;
        public override string Prompt { get { return "Reclaim " + amount + " embers"; } }

        public static EmberRemnant Create(Vector3 position, int amount)
        {
            var prefab = Resources.Load<GameObject>("Prefabs/EmberRemnant");
            Vector3 ground;
            TransformUtil.GroundAt(position, out ground, 2f, 60f);
            var go = prefab != null ? Instantiate(prefab, ground + Vector3.up * 0.2f, Quaternion.identity) : new GameObject("EmberRemnant");
            var r = go.GetComponent<EmberRemnant>();
            if (r == null) r = go.AddComponent<EmberRemnant>();
            r.amount = amount;
            return r;
        }

        public override void Interact(PlayerController player)
        {
            GameManager.Instance.AddEmbers(amount);
            GameUI.Banner("EMBERS RECLAIMED", "", new Color(0.95f, 0.66f, 0.28f), 2.4f);
            Sfx.Play("pickup", transform.position);
            Fx.Spawn("embers", transform.position, Vector3.up);
            Destroy(gameObject);
        }
    }
}
