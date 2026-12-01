using System.Collections;
using UnityEngine;

namespace Ashfall
{
    /// <summary>Quick travel between hand-picked spots, bound to the number keys and the pause menu, for recording footage.</summary>
    public static class Showcase
    {
        public struct Destination
        {
            public string name;
            public Vector3 position;
            public float yaw;
            public bool bringHorse;
            public bool grantKey;
        }

        public static readonly Destination[] Destinations =
        {
            new Destination { name = "Pilgrim's Rest", position = new Vector3(512f, 26.5f, 144f), yaw = 0f, bringHorse = true },
            new Destination { name = "Varrow Causeway", position = new Vector3(512f, 59.8f, 556f), yaw = 0f, bringHorse = true },
            new Destination { name = "Outer Bailey", position = new Vector3(512f, 60f, 646f), yaw = 0f },
            new Destination { name = "Bailey Rampart", position = new Vector3(466f, 73f, 643f), yaw = 70f },
            new Destination { name = "Keep Steps", position = new Vector3(512f, 63.6f, 706f), yaw = 0f },
            new Destination { name = "Oathguard Captain", position = new Vector3(512f, 64f, 750f), yaw = 0f },
            new Destination { name = "Warden's Door", position = new Vector3(512f, 64f, 769f), yaw = 0f, grantKey = true },
            new Destination { name = "Warden's Hall (boss)", position = new Vector3(512f, 64f, 776.5f), yaw = 0f }
        };

        public static bool Busy { get; private set; }

        public static bool CanTeleport
        {
            get
            {
                var gm = GameManager.Instance;
                var p = PlayerController.Instance;
                return !Busy && gm != null && p != null && !p.isDead && !gm.Respawning && !GameManager.Cinematic;
            }
        }

        public static void Request(int index)
        {
            if (index < 0 || index >= Destinations.Length || !CanTeleport) return;
            GameManager.Instance.StartCoroutine(Travel(Destinations[index]));
        }

        static IEnumerator Travel(Destination d)
        {
            Busy = true;
            var gm = GameManager.Instance;
            var player = PlayerController.Instance;
            GameUI.Fade(1f, 0.2f);
            yield return new WaitForSecondsRealtime(0.25f);

            // Leaving a boss fight puts the Warden back to sleep, the same as dying would.
            var boss = Object.FindObjectOfType<BossAI>();
            if (boss != null && boss.Risen && !boss.isDead)
            {
                boss.ResetToHome();
                GameUI.Boss(null, null);
            }

            Vector3 pos = d.position;
            RaycastHit hit;
            if (Physics.Raycast(pos + Vector3.up * 2f, Vector3.down, out hit, 10f, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                pos = hit.point + Vector3.up * 0.05f;
            var rot = Quaternion.Euler(0f, d.yaw, 0f);
            player.WarpTo(pos, rot);

            if (gm.horse != null && !gm.horse.HasRider && d.bringHorse)
                gm.horse.WarpTo(pos + rot * new Vector3(3f, 0f, 1.5f), rot);

            if (d.grantKey && player.inventory.Count("key_gate") == 0)
            {
                player.inventory.Add("key_gate");
                var key = ItemDatabase.Get("key_gate");
                GameUI.Toast(key.name + " added", key.Icon);
            }

            if (ThirdPersonCamera.Instance != null) ThirdPersonCamera.Instance.SnapBehind();
            yield return null;
            GameUI.Fade(0f, 0.45f);
            GameUI.Toast(d.name);
            Busy = false;
        }
    }
}
