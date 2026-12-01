using System.Collections;
using UnityEngine;

namespace Ashfall
{
    /// <summary>Rest site: checkpoint, flask refill, enemy reset and levelling.</summary>
    public class Wayfire : Interactable
    {
        public string siteName = "Wayfire";
        public bool lit;
        public GameObject flame;
        public Transform spawn;

        public override string Prompt { get { return lit ? "Rest at the wayfire" : "Kindle the wayfire"; } }
        public Vector3 SpawnPoint { get { return spawn != null ? spawn.position : transform.position + transform.forward * 1.7f; } }
        public Quaternion SpawnRotation { get { return Quaternion.LookRotation(TransformUtil.Flat(transform.position - SpawnPoint).normalized); } }

        void Start() { if (flame != null) flame.SetActive(lit); }

        public override void Interact(PlayerController player)
        {
            if (!lit)
            {
                lit = true;
                if (flame != null) flame.SetActive(true);
                Sfx.Play("kindle", transform.position);
                Fx.Spawn("embers", transform.position + Vector3.up * 0.5f, Vector3.up);
                GameUI.Banner("WAYFIRE KINDLED", siteName, new Color(0.95f, 0.66f, 0.28f), 3.2f);
            }
            GameManager.Instance.Rest(this);
            player.FaceTowards(transform.position, 360f);
            player.SetResting(true);
            if (GameUI.Hud != null) GameUI.Hud.OpenRest(this);
        }

        /// <summary>Called by the rest menu when the player stands up.</summary>
        public void Leave()
        {
            var p = PlayerController.Instance;
            if (p != null) p.SetResting(false);
        }
    }
}
