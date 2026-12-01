using System.Collections;
using UnityEngine;

namespace Ashfall
{
    public class LockedDoor : Interactable
    {
        public Gate gate;
        public string keyItem = "key_gate";
        public string label = "the inner door";
        public override bool Available { get { return gate != null && !gate.open; } }

        public override string Prompt
        {
            get
            {
                if (string.IsNullOrEmpty(keyItem)) return "Open " + label;
                var p = PlayerController.Instance;
                bool has = p != null && p.inventory.Count(keyItem) > 0;
                return has ? "Unlock " + label : label.Substring(0, 1).ToUpper() + label.Substring(1) + " is locked";
            }
        }

        public override void Interact(PlayerController player)
        {
            if (!string.IsNullOrEmpty(keyItem) && player.inventory.Count(keyItem) == 0)
            {
                GameUI.Toast("Locked. A heavy key is needed.");
                Sfx.Play("locked", transform.position);
                return;
            }
            gate.SetOpen(true);
        }
    }
}
