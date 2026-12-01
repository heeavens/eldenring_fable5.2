using System.Collections;
using UnityEngine;

namespace Ashfall
{
    /// <summary>Seals the hall, plays the Warden's awakening, and reopens when he falls or the player dies.</summary>
    public class BossArena : MonoBehaviour
    {
        public BossAI boss;
        public Gate[] seals;
        public Gate[] rewards;
        public Transform[] shots;
        public float[] shotSeconds = { 2.6f, 3.4f };
        bool started;

        void Awake()
        {
            if (boss != null && boss.arena == null) boss.arena = this;
        }

        void OnTriggerEnter(Collider other)
        {
            if (started || boss == null || boss.isDead) return;
            if (other.GetComponentInParent<PlayerController>() == null) return;
            started = true;
            StartCoroutine(Intro());
        }

        IEnumerator Intro()
        {
            foreach (var g in seals) if (g != null) g.SetOpen(false);
            var cam = ThirdPersonCamera.Instance;
            var player = PlayerController.Instance;
            player.SetLock(null);
            GameManager.Cinematic = true;
            if (GameHud.Instance != null) GameHud.Instance.SetHudVisible(false);
            yield return new WaitForSeconds(0.4f);
            boss.Rise();
            for (int i = 0; i < shots.Length; i++)
            {
                if (cam != null && shots[i] != null) cam.SetCinematic(true, shots[i].position, shots[i].rotation, 38f);
                yield return new WaitForSeconds(i < shotSeconds.Length ? shotSeconds[i] : 2.5f);
            }
            if (cam != null) cam.SetCinematic(false, Vector3.zero, Quaternion.identity, 40f);
            GameManager.Cinematic = false;
            if (GameHud.Instance != null) GameHud.Instance.SetHudVisible(true);
            GameUI.Banner("", boss.title, new Color(0.85f, 0.82f, 0.74f), 3.2f);
            boss.BeginFight();
            Sfx.Play("boss_music", transform.position);
        }

        public void ResetArena()
        {
            StopAllCoroutines();
            started = false;
            GameManager.Cinematic = false;
            if (GameHud.Instance != null) GameHud.Instance.SetHudVisible(true);
            foreach (var g in seals) if (g != null) g.SetOpen(true);
            if (ThirdPersonCamera.Instance != null) ThirdPersonCamera.Instance.SetCinematic(false, Vector3.zero, Quaternion.identity, 40f);
            Sfx.Play("boss_music_stop", transform.position);
        }

        public void OnBossDefeated()
        {
            foreach (var g in seals) if (g != null) g.SetOpen(true);
            foreach (var g in rewards) if (g != null) g.SetOpen(true);
            Sfx.Play("boss_music_stop", transform.position);
        }
    }
}
