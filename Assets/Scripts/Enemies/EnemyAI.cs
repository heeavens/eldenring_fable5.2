using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Ashfall
{
    /// <summary>Melee enemy brain: perception, pathing, circling, guarded approach and telegraphed attacks.</summary>
    public class EnemyAI : CombatActor
    {
        public static readonly List<EnemyAI> Registry = new List<EnemyAI>();

        [Serializable]
        public class Move
        {
            public string clip = "Attack_L1";
            public float minRange = 0f, maxRange = 2.6f;
            public float damage = 1f, poise = 20f, speed = 1f, weight = 1f, cooldown = 0f;
            public bool heavy, unblockable;
            public string followUp = "";
            [NonSerialized] public float readyAt;
        }

        public enum State { Idle, Chase, Combat, Return, Dormant }

        [Header("AI")]
        public Move[] moves = new Move[0];
        public float sightRange = 22f;
        public float sightAngle = 150f;
        public float hearRange = 6f;
        public float leash = 48f;
        public float engageRange = 7f;
        public float preferredRange = 2.3f;
        public float runSpeed = 3.7f;
        public float walkSpeed = 1.3f;
        [Range(0f, 1f)] public float aggression = 0.5f;
        [Range(0f, 1f)] public float blockChance = 0.3f;
        public bool canStrafe = true;
        public float turnSpeed = 320f;
        public float trackSpeed = 200f;

        [Header("Rewards")]
        public int embers = 140;
        public string[] loot = new string[0];
        [Range(0f, 1f)] public float lootChance = 0.35f;
        public bool respawns = true;
        public string weaponModel = "", shieldModel = "";

        public State state = State.Idle;
        protected Vector3 home;
        protected Quaternion homeRot;
        protected Move lastMove;
        protected float attackCooldown = 1f;
        protected float speedParam;
        NavMeshPath path;
        int corner;
        float repathTimer;
        float decisionTimer;
        int strafeDir = 1;
        Vector2 strafeParam;
        float corpseTimer;
        bool rewarded;
        protected PlayerController Player { get { return PlayerController.Instance; } }

        protected override void Awake()
        {
            base.Awake();
            faction = Faction.Enemy;
            home = transform.position;
            homeRot = transform.rotation;
            path = new NavMeshPath();
            Registry.Add(this);
            AttachProp(weaponModel, weaponSocket, Quaternion.identity);
            AttachProp(shieldModel, shieldSocket, Quaternion.Euler(0f, 180f, 0f));
            if (weapon != null) weapon.socket = weaponSocket;
        }

        protected virtual void OnDestroy() { Registry.Remove(this); }

        void AttachProp(string model, Transform socket, Quaternion rotation)
        {
            if (string.IsNullOrEmpty(model) || socket == null) return;
            var prefab = Resources.Load<GameObject>("Props/" + model);
            if (prefab == null) return;
            var go = Instantiate(prefab, socket);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = rotation;
            go.transform.localScale = Vector3.one;
            foreach (var c in go.GetComponentsInChildren<Collider>()) Destroy(c);
        }

        public static void ResetAll()
        {
            foreach (var e in Registry) if (e != null) e.ResetToHome();
        }

        public virtual void ResetToHome()
        {
            if (isDead && !respawns) return;
            gameObject.SetActive(true);
            controller.enabled = true;
            Teleport(home, homeRot);
            Revive();
            rewarded = false;
            corpseTimer = 0f;
            state = State.Idle;
            attackCooldown = 1f;
            speedParam = 0f;
        }

        // ------------------------------------------------------------ brain
        protected override void Update()
        {
            base.Update();
            if (isDead)
            {
                corpseTimer += Time.deltaTime;
                if (corpseTimer > 1.2f && controller.enabled) controller.enabled = false;
                return;
            }
            var p = Player;
            if (p == null) return;
            float dt = Time.deltaTime;
            if (animator.layerCount > 1)
                animator.SetLayerWeight(1, Mathf.MoveTowards(animator.GetLayerWeight(1), blocking && !InAction ? 1f : 0f, dt * 8f));
            float dist = Vector3.Distance(p.transform.position, transform.position);
            bool playerAlive = !p.isDead;

            switch (state)
            {
                case State.Dormant:
                    Idle(dt);
                    break;
                case State.Idle:
                    Idle(dt);
                    if (playerAlive && CanSee(p, dist)) Alert(true);
                    break;
                case State.Chase:
                    if (!playerAlive || Vector3.Distance(transform.position, home) > leash) { state = State.Return; break; }
                    if (InAction) break;
                    blocking = false;
                    MoveTowards(p.transform.position, dist > 5f ? runSpeed : walkSpeed, dt);
                    if (dist < engageRange) { state = State.Combat; decisionTimer = 0f; }
                    break;
                case State.Combat:
                    if (!playerAlive) { state = State.Return; blocking = false; break; }
                    Combat(p, dist, dt);
                    break;
                case State.Return:
                    blocking = false;
                    if (InAction) break;
                    if (playerAlive && CanSee(p, dist) && Vector3.Distance(p.transform.position, home) < leash * 0.7f) { state = State.Chase; break; }
                    MoveTowards(home, walkSpeed, dt);
                    Heal(maxHealth * 0.15f * dt);
                    if (Vector3.Distance(transform.position, home) < 0.8f)
                    {
                        state = State.Idle;
                        transform.rotation = homeRot;
                    }
                    break;
            }
        }

        void Idle(float dt)
        {
            if (InAction) return;
            SetLocomotionState("Loco");
            speedParam = Mathf.MoveTowards(speedParam, 0f, dt * 6f);
            animator.SetFloat("Speed", speedParam);
        }

        protected bool CanSee(PlayerController p, float dist)
        {
            float noise = p.Noise;
            if (dist < hearRange * noise) return true;
            if (dist > sightRange * Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(noise))) return false;
            Vector3 to = (p.Center - Center).normalized;
            if (Vector3.Angle(transform.forward, to) > sightAngle * 0.5f) return false;
            return !Physics.Linecast(Center, p.Center, Layers.WorldMask, QueryTriggerInteraction.Ignore);
        }

        public void Alert(bool spread)
        {
            if (isDead || state == State.Chase || state == State.Combat || state == State.Dormant) return;
            state = State.Chase;
            Sfx.Play("alert", transform.position, 0.7f);
            if (!spread) return;
            foreach (var e in Registry)
                if (e != this && e != null && Vector3.Distance(e.transform.position, transform.position) < 14f) e.Alert(false);
        }

        protected virtual void Combat(PlayerController p, float dist, float dt)
        {
            if (InAction)
            {
                if (ActionClip.HasHit && ActionTime < ActionClip.hit[0] * 0.85f) FaceTowards(p.transform.position, trackSpeed * dt);
                return;
            }
            if (dist > engageRange * 1.6f) { state = State.Chase; blocking = false; return; }
            attackCooldown -= dt;
            if (attackCooldown <= 0f)
            {
                var move = ChooseMove(dist);
                if (move != null) { StartMove(move); return; }
                blocking = false;
                MoveTowards(p.transform.position, dist > 4.5f ? runSpeed : walkSpeed, dt);
                return;
            }
            Circle(p, dist, dt);
        }

        void Circle(PlayerController p, float dist, float dt)
        {
            decisionTimer -= dt;
            if (decisionTimer <= 0f)
            {
                decisionTimer = UnityEngine.Random.Range(1.0f, 2.4f);
                strafeDir = UnityEngine.Random.value < 0.5f ? -1 : 1;
                blocking = hasShield && UnityEngine.Random.value < blockChance;
            }
            FaceTowards(p.transform.position, turnSpeed * dt);
            if (!canStrafe)
            {
                SetLocomotionState("Loco");
                float want = dist > preferredRange + 1.5f ? walkSpeed : 0f;
                speedParam = Mathf.MoveTowards(speedParam, want, dt * 4f);
                animator.SetFloat("Speed", speedParam);
                return;
            }
            SetLocomotionState("Strafe");
            float z = dist > preferredRange + 0.8f ? 0.55f : (dist < preferredRange - 0.5f ? -0.6f : 0f);
            Vector2 want2 = new Vector2(strafeDir * 0.6f, z) * (blocking ? 0.6f : 1f);
            strafeParam = Vector2.MoveTowards(strafeParam, want2, dt * 3f);
            animator.SetFloat("MoveX", strafeParam.x);
            animator.SetFloat("MoveZ", strafeParam.y);
        }

        protected Move ChooseMove(float dist)
        {
            float total = 0f;
            foreach (var m in moves)
                if (dist >= m.minRange && dist <= m.maxRange && Time.time >= m.readyAt) total += m.weight;
            if (total <= 0f) return null;
            float r = UnityEngine.Random.value * total;
            foreach (var m in moves)
            {
                if (dist < m.minRange || dist > m.maxRange || Time.time < m.readyAt) continue;
                r -= m.weight;
                if (r <= 0f) return m;
            }
            return null;
        }

        protected void StartMove(Move m)
        {
            lastMove = m;
            m.readyAt = Time.time + m.cooldown;
            blocking = false;
            if (Player != null) FaceTowards(Player.transform.position, 60f);
            PlayAction(m.clip, 0.12f, m.speed);
            DamageMultiplier = m.damage;
            PoiseDamage = m.poise;
            ActionHeavy = m.heavy;
            hyperArmor = m.heavy;
            strafeParam = Vector2.zero;
            speedParam = 0f;
        }

        protected Move FindMove(string clip)
        {
            foreach (var m in moves) if (m.clip == clip) return m;
            return null;
        }

        protected override void OnActionFinishedNaturally()
        {
            if (lastMove != null && ActionName == lastMove.clip && !string.IsNullOrEmpty(lastMove.followUp) && Player != null && !Player.isDead)
            {
                float dist = Vector3.Distance(Player.transform.position, transform.position);
                var next = FindMove(lastMove.followUp);
                if (next != null && dist < next.maxRange + 1f && UnityEngine.Random.value < 0.4f + aggression * 0.5f)
                {
                    StartMove(next);
                    return;
                }
            }
            base.OnActionFinishedNaturally();
        }

        protected override void OnActionEnded()
        {
            attackCooldown = UnityEngine.Random.Range(0.7f, 2.0f) * (1.4f - aggression);
        }

        protected void MoveTowards(Vector3 target, float speed, float dt)
        {
            SetLocomotionState("Loco");
            repathTimer -= dt;
            if (repathTimer <= 0f)
            {
                repathTimer = 0.45f;
                corner = 1;
                NavMeshHit a, b;
                if (!NavMesh.SamplePosition(transform.position, out a, 2.5f, NavMesh.AllAreas) ||
                    !NavMesh.SamplePosition(target, out b, 3f, NavMesh.AllAreas) ||
                    !NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, path))
                    path.ClearCorners();
            }
            Vector3 aim = target;
            var corners = path.corners;
            if (corners != null && corners.Length > 1)
            {
                while (corner < corners.Length - 1 && TransformUtil.Flat(corners[corner] - transform.position).magnitude < 0.7f) corner++;
                aim = corners[Mathf.Min(corner, corners.Length - 1)];
            }
            Vector3 dir = TransformUtil.Flat(aim - transform.position);
            if (dir.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), turnSpeed * dt);
            float facing = dir.sqrMagnitude > 0.01f ? Mathf.Clamp01(Vector3.Dot(transform.forward, dir.normalized)) : 0f;
            speedParam = Mathf.MoveTowards(speedParam, speed * Mathf.Lerp(0.3f, 1f, facing), dt * 6f);
            animator.SetFloat("Speed", speedParam);
        }

        // ------------------------------------------------------------ reactions
        public override bool Hit(DamageInfo info)
        {
            bool result = base.Hit(info);
            if (result && !isDead && (state == State.Idle || state == State.Return)) Alert(true);
            return result;
        }

        protected override void OnHitReaction(DamageInfo info, bool poiseBroken, Vector3 toSource)
        {
            base.OnHitReaction(info, poiseBroken || info.critical, toSource);
            if (state != State.Dormant) state = State.Combat;
            attackCooldown = Mathf.Max(attackCooldown, 0.4f);
        }

        protected override void Die(DamageInfo info)
        {
            base.Die(info);
            corpseTimer = 0f;
            blocking = false;
            if (Player != null && Player.lockTarget == this) Player.SetLock(null);
            if (rewarded) return;
            rewarded = true;
            if (GameManager.Instance != null) GameManager.Instance.AddEmbers(embers);
            GameUI.Toast("+" + embers + " embers");
            Fx.Spawn("embers", Center, Vector3.up);
            if (loot.Length > 0 && UnityEngine.Random.value < lootChance)
                Pickup.Spawn(loot[UnityEngine.Random.Range(0, loot.Length)], 1, transform.position + Vector3.up * 0.4f);
            OnDefeated();
        }

        protected virtual void OnDefeated() { }
    }
}
