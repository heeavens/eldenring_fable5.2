using System.Collections;
using UnityEngine;

namespace Ashfall
{
    /// <summary>The Oathbound Warden: dormant until the arena is entered, two phases, area slams.</summary>
    public class BossAI : EnemyAI
    {
        public string title = "Varrow, the Oathbound Warden";
        public float phaseTwoAt = 0.5f;
        public float slamRadius = 5.5f;
        public GameObject phaseTwoEffects;
        public BossArena arena;

        public bool PhaseTwo { get; private set; }
        public bool Risen { get; private set; }
        float baseDamage;
        bool roaring;

        protected override void Awake()
        {
            base.Awake();
            baseDamage = weaponDamage;
            if (phaseTwoEffects == null)
            {
                var fx = TransformUtil.FindDeep(transform, "PhaseTwoFx");
                if (fx != null) phaseTwoEffects = fx.gameObject;
            }
            respawns = false;
            EnterDormant();
        }

        void EnterDormant()
        {
            state = State.Dormant;
            Risen = false;
            PhaseTwo = false;
            invulnerable = true;
            hyperArmor = true;
            weaponDamage = baseDamage;
            locomotionState = "Boss_Kneel";
            if (animator != null && animator.runtimeAnimatorController != null) animator.Play("Boss_Kneel", 0, 0f);
            if (phaseTwoEffects != null) phaseTwoEffects.SetActive(false);
        }

        protected override string ReactionClip(string kind)
        {
            return "Boss_" + kind;
        }

        public void Rise()
        {
            if (Risen || isDead) return;
            Risen = true;
            locomotionState = "Loco";
            PlayAction("Boss_Rise", 0.25f);
            Sfx.Play("boss_rise", transform.position);
        }

        public void BeginFight()
        {
            invulnerable = false;
            state = State.Combat;
            attackCooldown = 0.6f;
            GameUI.Boss(this, title);
        }

        public override void ResetToHome()
        {
            if (isDead) return;
            StopAllCoroutines();
            controller.enabled = true;
            Teleport(home, homeRot);
            Revive();
            roaring = false;
            EnterDormant();
            GameUI.Boss(null, null);
            if (arena != null) arena.ResetArena();
        }

        protected override void Combat(PlayerController p, float dist, float dt)
        {
            invulnerable = roaring;
            if (!PhaseTwo && health <= maxHealth * phaseTwoAt && !roaring && !(InAction && ActionClip.HasHit && ActionTime < ActionClip.hit[1]))
            {
                StartCoroutine(PhaseShift());
                return;
            }
            base.Combat(p, dist, dt);
        }

        IEnumerator PhaseShift()
        {
            roaring = true;
            PhaseTwo = true;
            invulnerable = true;
            PlayAction("Boss_Roar", 0.2f);
            Sfx.Play("boss_roar", transform.position);
            yield return new WaitForSeconds(0.9f);
            if (ThirdPersonCamera.Instance != null) ThirdPersonCamera.Instance.Shake(1f);
            Fx.Spawn("shockwave", transform.position, Vector3.up);
            if (phaseTwoEffects != null) phaseTwoEffects.SetActive(true);
            if (Player != null && Vector3.Distance(Player.transform.position, transform.position) < 6f)
                Player.AddKnockback(TransformUtil.Flat(Player.transform.position - transform.position).normalized * 9f);
            weaponDamage = baseDamage * 1.2f;
            aggression = Mathf.Min(1f, aggression + 0.3f);
            yield return new WaitForSeconds(1.6f);
            roaring = false;
            invulnerable = false;
        }

        protected override void OnActionEnded()
        {
            base.OnActionEnded();
            if (PhaseTwo) attackCooldown *= 0.6f;
            hyperArmor = true;
        }

        protected override void OnHitReaction(DamageInfo info, bool poiseBroken, Vector3 toSource)
        {
            // The Warden never flinches; only a broken stance or a riposte staggers him.
            if (poiseBroken || info.critical)
            {
                PlayAction("Boss_Stagger", 0.08f);
                SetVulnerable(2.6f);
                Sfx.Play("guard_break", transform.position);
            }
            if (state != State.Dormant) state = State.Combat;
        }

        public override void OnParried(CombatActor by)
        {
            // Too heavy to be turned aside by a shield.
        }

        protected override void OnAreaImpact()
        {
            Vector3 centre = weapon != null ? weapon.Tip : transform.position + transform.forward * 3f;
            Vector3 ground;
            if (TransformUtil.GroundAt(centre, out ground, 3f, 12f)) centre = ground;
            Fx.Spawn("shockwave", centre, Vector3.up);
            Sfx.Play("slam", centre);
            if (ThirdPersonCamera.Instance != null) ThirdPersonCamera.Instance.Shake(0.9f);
            var p = Player;
            if (p == null || p.isDead) return;
            float d = Vector3.Distance(p.transform.position, centre);
            float radius = slamRadius * (PhaseTwo ? 1.25f : 1f);
            if (d > radius) return;
            p.Hit(new DamageInfo
            {
                amount = weaponDamage * 1.1f * Mathf.Lerp(1f, 0.5f, d / radius),
                poise = 60f,
                staminaDamage = 70f,
                point = p.Center,
                direction = (p.transform.position - centre).normalized,
                source = this,
                heavy = true
            });
        }

        protected override void OnDefeated()
        {
            GameUI.Boss(null, null);
            if (phaseTwoEffects != null) phaseTwoEffects.SetActive(false);
            StartCoroutine(Victory());
        }

        IEnumerator Victory()
        {
            Time.timeScale = 0.35f;
            yield return new WaitForSecondsRealtime(1.4f);
            Time.timeScale = 1f;
            yield return new WaitForSeconds(1.2f);
            GameUI.Banner("WARDEN VANQUISHED", "The oath is ended", new Color(0.93f, 0.76f, 0.36f), 5.5f);
            Sfx.Play("victory", transform.position);
            Pickup.Spawn("boss_sigil", 1, transform.position + transform.forward * 1.5f + Vector3.up * 0.5f);
            if (arena != null) arena.OnBossDefeated();
        }
    }
}
