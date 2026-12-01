using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ashfall
{
    /// <summary>
    /// Shared body for the player and every enemy: stats, root-motion movement, action clips with
    /// hit windows, blocking, poise and death.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public abstract class CombatActor : MonoBehaviour, IHittable
    {
        public static readonly List<CombatActor> All = new List<CombatActor>();

        [Header("Identity")]
        public Faction faction = Faction.Enemy;
        public string displayName = "";

        [Header("Stats")]
        public float maxHealth = 100f;
        public float maxStamina = 100f;
        public float maxPoise = 30f;
        public float staminaRegen = 36f;
        public float staminaDelay = 0.85f;
        public float defense = 0f;
        public float weaponDamage = 30f;
        public float guardStability = 0.5f;
        public float guardAbsorb = 1f;
        public bool hasShield = true;

        [Header("Runtime")]
        public float health;
        public float stamina;
        public float poise;
        public bool isDead;
        public bool blocking;
        public bool invulnerable;
        public bool hyperArmor;

        [NonSerialized] public Animator animator;
        [NonSerialized] public CharacterController controller;
        [NonSerialized] public WeaponHitbox weapon;
        [NonSerialized] public Transform weaponSocket, shieldSocket, chestBone, headBone;

        public string ActionName { get; private set; }
        public float ActionTime { get; private set; }
        public bool InAction { get; private set; }
        public ClipInfo ActionClip { get; private set; }
        public float DamageMultiplier { get; set; }
        public float PoiseDamage { get; set; }
        public bool ActionHeavy { get; set; }
        public bool ActionCritical { get; set; }

        public event Action<CombatActor, DamageInfo> Damaged;
        public event Action<CombatActor> Died;

        protected bool rootMotion = true;
        protected Vector3 knockback;
        protected float verticalVelocity;
        protected float staminaTimer;
        protected float poiseTimer;
        protected float actionSpeed = 1f;
        protected float hitPause;
        protected string locomotionState = "Loco";
        bool hitWindowOpen;
        bool aoeDone;
        float parriedTimer;

        public bool IsParried { get { return parriedTimer > 0f; } }
        public Vector3 Center { get { return transform.position + Vector3.up * (controller != null ? controller.height * 0.55f * transform.lossyScale.y : 1f); } }

        protected virtual void Awake()
        {
            animator = GetComponent<Animator>();
            controller = GetComponent<CharacterController>();
            weapon = GetComponent<WeaponHitbox>();
            weaponSocket = TransformUtil.FindDeep(transform, "Weapon.R");
            shieldSocket = TransformUtil.FindDeep(transform, "Shield.L");
            chestBone = TransformUtil.FindDeep(transform, "UpperChest");
            headBone = TransformUtil.FindDeep(transform, "Head");
            health = maxHealth;
            stamina = maxStamina;
            poise = maxPoise;
            DamageMultiplier = 1f;
            if (animator != null) animator.applyRootMotion = true;
        }

        protected virtual void OnEnable() { All.Add(this); }
        protected virtual void OnDisable() { All.Remove(this); }

        // ------------------------------------------------------------ actions
        public void PlayAction(string clip, float fade = 0.08f, float speed = 1f)
        {
            ActionClip = AnimMeta.Get(clip);
            ActionName = clip;
            ActionTime = 0f;
            InAction = true;
            actionSpeed = speed;
            hitWindowOpen = false;
            aoeDone = false;
            if (weapon != null) weapon.End();
            animator.speed = speed;
            animator.CrossFadeInFixedTime(clip, fade, 0, 0f);
        }

        public void EndAction(float fade = 0.18f)
        {
            if (!InAction) return;
            InAction = false;
            ActionName = null;
            hyperArmor = false;
            invulnerable = false;
            if (weapon != null) weapon.End();
            animator.speed = 1f;
            if (!isDead) animator.CrossFadeInFixedTime(locomotionState, fade, 0);
            OnActionEnded();
        }

        protected virtual void OnActionEnded() { }
        protected virtual void OnActionFinishedNaturally() { EndAction(); }

        protected void SetLocomotionState(string state, float fade = 0.2f)
        {
            if (locomotionState == state) return;
            locomotionState = state;
            if (!InAction && !isDead) animator.CrossFadeInFixedTime(state, fade, 0);
        }

        protected virtual void Update()
        {
            float dt = Time.deltaTime;
            if (hitPause > 0f)
            {
                hitPause -= Time.unscaledDeltaTime;
                if (hitPause <= 0f) animator.speed = InAction ? actionSpeed : 1f;
            }
            if (parriedTimer > 0f) parriedTimer -= dt;
            if (InAction && hitPause <= 0f)
            {
                ActionTime += dt * actionSpeed;
                UpdateActionWindows();
                if (ActionTime >= ActionClip.length - 0.02f && !ActionClip.loop) OnActionFinishedNaturally();
            }
            if (!isDead)
            {
                staminaTimer -= dt;
                if (staminaTimer <= 0f && stamina < maxStamina)
                    stamina = Mathf.Min(maxStamina, stamina + staminaRegen * (blocking ? 0.35f : 1f) * dt);
                poiseTimer -= dt;
                if (poiseTimer <= 0f) poise = maxPoise;
            }
        }

        void UpdateActionWindows()
        {
            var c = ActionClip;
            if (c.iframes != null && c.iframes.Length == 2)
                invulnerable = ActionTime >= c.iframes[0] && ActionTime <= c.iframes[1];
            if (!c.HasHit || weapon == null) return;
            bool open = ActionTime >= c.hit[0] && ActionTime <= c.hit[1];
            if (open && !hitWindowOpen)
            {
                weapon.Begin(new DamageInfo
                {
                    amount = weaponDamage * DamageMultiplier,
                    poise = PoiseDamage,
                    staminaDamage = weaponDamage * DamageMultiplier * 0.55f,
                    source = this,
                    heavy = ActionHeavy,
                    critical = ActionCritical
                });
                Sfx.Play(ActionHeavy ? "swing_heavy" : "swing", transform.position, 0.8f);
            }
            else if (!open && hitWindowOpen) weapon.End();
            hitWindowOpen = open;
            if (c.aoe && !aoeDone && ActionTime >= c.hit[0] + 0.03f)
            {
                aoeDone = true;
                OnAreaImpact();
            }
        }

        protected virtual void OnAreaImpact() { }

        // ------------------------------------------------------------ movement
        protected virtual void OnAnimatorMove()
        {
            if (controller == null || !controller.enabled) return;
            float dt = Time.deltaTime;
            Vector3 delta = rootMotion ? animator.deltaPosition : Vector3.zero;
            delta.y = 0f;
            delta = AdjustRootMotion(delta);
            if (knockback.sqrMagnitude > 0.0004f)
            {
                delta += knockback * dt;
                knockback = Vector3.Lerp(knockback, Vector3.zero, 8f * dt);
            }
            if (controller.isGrounded && verticalVelocity < 0f) verticalVelocity = -6f;
            else verticalVelocity += Physics.gravity.y * 1.6f * dt;
            delta.y = verticalVelocity * dt;
            controller.Move(delta);
        }

        protected virtual Vector3 AdjustRootMotion(Vector3 delta) { return delta; }

        public void FaceTowards(Vector3 worldPoint, float maxDegrees)
        {
            Vector3 dir = TransformUtil.Flat(worldPoint - transform.position);
            if (dir.sqrMagnitude < 0.0001f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), maxDegrees);
        }

        // ------------------------------------------------------------ stats
        public bool UseStamina(float amount)
        {
            if (stamina <= 0f) return false;
            stamina = Mathf.Max(-10f, stamina - amount);
            staminaTimer = staminaDelay;
            return true;
        }

        public void Heal(float amount)
        {
            if (isDead) return;
            health = Mathf.Min(maxHealth, health + amount);
        }

        public void HitPause(float seconds)
        {
            hitPause = seconds;
            animator.speed = 0.02f;
        }

        public void AddKnockback(Vector3 velocity) { knockback += velocity; }

        public virtual void OnHitLanded(IHittable victim, DamageInfo info)
        {
            HitPause(info.heavy ? 0.09f : 0.055f);
        }

        /// <summary>Called on the attacker when the victim parried the blow.</summary>
        public virtual void OnParried(CombatActor by)
        {
            parriedTimer = 2.4f;
            poise = maxPoise;
            PlayAction(ReactionClip("Stagger"), 0.05f);
        }

        /// <summary>Opens the actor to a critical hit, as after a parry or a broken stance.</summary>
        public void SetVulnerable(float seconds) { parriedTimer = Mathf.Max(parriedTimer, seconds); }

        protected virtual string ReactionClip(string kind) { return kind; }
        protected virtual bool InParryWindow() { return false; }

        // ------------------------------------------------------------ damage
        public virtual bool Hit(DamageInfo info)
        {
            if (isDead || invulnerable) return false;
            if (info.source != null && info.source.faction == faction) return false;
            Vector3 toSource = info.source != null ? TransformUtil.Flat(info.source.transform.position - transform.position).normalized : -info.direction;
            bool fromFront = Vector3.Dot(transform.forward, toSource) > 0.25f;

            if (fromFront && !info.unblockable && InParryWindow() && info.source != null)
            {
                Fx.Spawn("parry", info.point, toSource);
                Sfx.Play("parry", info.point);
                info.source.OnParried(this);
                return true;
            }
            if (blocking && fromFront && !info.unblockable && hasShield)
            {
                float cost = info.staminaDamage * (1f - guardStability) * (info.heavy ? 1.5f : 1f);
                stamina -= cost;
                staminaTimer = staminaDelay;
                float chip = info.amount * (1f - guardAbsorb);
                health -= chip;
                Fx.Spawn("block", info.point, toSource);
                Sfx.Play("block", info.point);
                if (stamina <= 0f)
                {
                    stamina = 0f;
                    blocking = false;
                    PlayAction(ReactionClip("Stagger"), 0.05f);
                    Sfx.Play("guard_break", info.point);
                }
                else
                {
                    AddKnockback(-toSource * (info.heavy ? 3.2f : 1.6f));
                    OnBlockedHit(info);
                }
                if (Damaged != null) Damaged(this, info);
                if (health <= 0f) Die(info);
                return true;
            }

            float dmg = info.amount * (1f - defense) * (info.critical ? 2.6f : 1f);
            health -= dmg;
            poise -= info.poise;
            poiseTimer = 4.5f;
            Fx.Spawn(info.critical ? "crit" : "hit", info.point, toSource);
            Sfx.Play(info.heavy || info.critical ? "hit_heavy" : "hit", info.point);
            if (Damaged != null) Damaged(this, info);
            if (health <= 0f)
            {
                Die(info);
                return true;
            }
            bool broken = poise <= 0f;
            if (broken) poise = maxPoise;
            OnHitReaction(info, broken, toSource);
            return true;
        }

        protected virtual void OnBlockedHit(DamageInfo info) { }

        protected virtual void OnHitReaction(DamageInfo info, bool poiseBroken, Vector3 toSource)
        {
            if (poiseBroken)
            {
                PlayAction(ReactionClip("Stagger"), 0.06f);
                AddKnockback(-toSource * 2.5f);
            }
            else if (!hyperArmor)
            {
                PlayAction(ReactionClip("Hit_React"), 0.05f);
                AddKnockback(-toSource * 1.2f);
            }
        }

        protected virtual void Die(DamageInfo info)
        {
            if (isDead) return;
            isDead = true;
            health = 0f;
            blocking = false;
            InAction = false;
            hyperArmor = invulnerable = false;
            if (weapon != null) weapon.End();
            animator.speed = 1f;
            animator.CrossFadeInFixedTime(ReactionClip("Death"), 0.08f, 0, 0f);
            Sfx.Play("death", transform.position);
            if (Died != null) Died(this);
        }

        public virtual void Revive()
        {
            isDead = false;
            health = maxHealth;
            stamina = maxStamina;
            poise = maxPoise;
            InAction = false;
            blocking = invulnerable = hyperArmor = false;
            knockback = Vector3.zero;
            animator.speed = 1f;
            animator.Play(locomotionState, 0, 0f);
        }

        public void Teleport(Vector3 position, Quaternion rotation)
        {
            bool was = controller.enabled;
            controller.enabled = false;
            transform.SetPositionAndRotation(position, rotation);
            controller.enabled = was;
            verticalVelocity = 0f;
            knockback = Vector3.zero;
        }
    }
}
