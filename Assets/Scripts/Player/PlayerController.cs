using System.Collections;
using UnityEngine;

namespace Ashfall
{
    /// <summary>Third-person player: stamina-driven melee, dodge, guard, lock-on, items and riding.</summary>
    public class PlayerController : CombatActor
    {
        public static PlayerController Instance { get; private set; }
        public enum Mode { Ground, Mounting, Mounted, Dismounting, Resting }

        public Inventory inventory = new Inventory();
        public CombatActor lockTarget;
        public bool crouching;
        public Mode mode = Mode.Ground;
        public HorseController mount;
        public Vector3 weaponEuler = Vector3.zero;
        public Vector3 shieldEuler = new Vector3(0f, 180f, 0f);

        public bool Sprinting { get; private set; }
        public float Noise { get { return crouching ? 0.4f : (Sprinting ? 1.5f : 1f); } }
        public bool IsMounted { get { return mode == Mode.Mounted || mode == Mode.Mounting || mode == Mode.Dismounting; } }
        public float PlanarSpeed { get; private set; }

        static readonly string[] Combo = { "Attack_L1", "Attack_L2", "Attack_L3" };
        static readonly float[] ComboMult = { 1.0f, 1.05f, 1.3f };

        string buffered;
        float bufferTimer;
        int comboStep;
        float comboResetTimer;
        float chainTime, moveTime, turnTime;
        float speedParam, speedVel;
        Vector2 strafeParam;
        float guardWeight;
        bool sprintLocked;
        bool itemApplied;
        ItemDef pendingItem;
        float tonicTimer;
        float baseRegen;
        float switchCooldown;
        float lostSightTimer;
        float stepPhase;
        Vector3 lastPos;
        GameObject weaponModel, shieldModel;
        Interactable focus;

        protected override void Awake()
        {
            base.Awake();
            Instance = this;
            faction = Faction.Player;
            baseRegen = staminaRegen;
            inventory.Changed += OnInventoryChanged;
        }

        void Start()
        {
            EquipVisuals();
            lastPos = transform.position;
        }

        void OnInventoryChanged()
        {
            EquipVisuals();
            if (GameManager.Instance != null) GameManager.Instance.ApplyStats(false);
        }

        public void EquipVisuals()
        {
            Attach(ref weaponModel, ItemDatabase.Get(inventory.weaponId), weaponSocket, weaponEuler);
            Attach(ref shieldModel, ItemDatabase.Get(inventory.shieldId), shieldSocket, shieldEuler);
            var w = ItemDatabase.Get(inventory.weaponId);
            if (weapon != null)
            {
                weapon.socket = weaponSocket;
                weapon.length = w != null ? w.bladeLength : 0.6f;
            }
        }

        static void Attach(ref GameObject current, ItemDef def, Transform socket, Vector3 euler)
        {
            string wanted = def != null ? def.model : null;
            if (current != null && current.name == wanted) return;
            if (current != null) Destroy(current);
            current = null;
            if (wanted == null || socket == null) return;
            var prefab = Resources.Load<GameObject>("Props/" + wanted);
            if (prefab == null) return;
            current = Instantiate(prefab, socket);
            current.name = wanted;
            current.transform.localPosition = Vector3.zero;
            current.transform.localRotation = Quaternion.Euler(euler);
            current.transform.localScale = Vector3.one;
            TransformUtil.SetLayerRecursive(current, Layers.NoCamera);
            foreach (var c in current.GetComponentsInChildren<Collider>()) Destroy(c);
        }

        // ------------------------------------------------------------ frame
        protected override void Update()
        {
            if (!isDead && !GameUI.MenuOpen)
            {
                UpdateBuffer();
                if (mode == Mode.Ground) UpdateGround();
                else if (mode == Mode.Mounted) UpdateMounted();
                UpdateLockOn();
                UpdateInteraction();
                UpdateQuickCycle();
            }
            else if (GameUI.MenuOpen)
            {
                blocking = false;
                animator.SetFloat("Speed", 0f, 0.1f, Time.deltaTime);
            }
            if (tonicTimer > 0f)
            {
                tonicTimer -= Time.deltaTime;
                staminaRegen = baseRegen * 1.5f;
            }
            else staminaRegen = baseRegen;
            guardWeight = Mathf.MoveTowards(guardWeight, blocking && !InAction ? 1f : 0f, Time.deltaTime * 9f);
            animator.SetLayerWeight(1, guardWeight);
            PlanarSpeed = TransformUtil.Flat(transform.position - lastPos).magnitude / Mathf.Max(Time.deltaTime, 0.0001f);
            lastPos = transform.position;
            UpdateFootsteps();
            base.Update();
        }

        void UpdateBuffer()
        {
            if (GameInput.LightPressed) Buffer("light");
            if (GameInput.HeavyPressed) Buffer("heavy");
            if (GameInput.RollTap) Buffer("roll");
            if (GameInput.ParryPressed) Buffer("parry");
            if (GameInput.UsePressed) Buffer("use");
            if (bufferTimer > 0f)
            {
                bufferTimer -= Time.deltaTime;
                if (bufferTimer <= 0f) buffered = null;
            }
        }

        void Buffer(string action)
        {
            buffered = action;
            bufferTimer = 0.4f;
        }

        Vector3 WishDirection(out float magnitude)
        {
            var cam = ThirdPersonCamera.Instance != null ? ThirdPersonCamera.Instance.transform : transform;
            Vector3 f = TransformUtil.Flat(cam.forward).normalized;
            Vector3 r = TransformUtil.Flat(cam.right).normalized;
            Vector3 wish = f * GameInput.Move.y + r * GameInput.Move.x;
            magnitude = Mathf.Clamp01(GameInput.Move.magnitude);
            return wish.sqrMagnitude > 0.001f ? wish.normalized : Vector3.zero;
        }

        void UpdateGround()
        {
            float dt = Time.deltaTime;
            float mag;
            Vector3 wish = WishDirection(out mag);

            if (InAction)
            {
                Sprinting = false;
                if (ActionTime < turnTime)
                {
                    if (lockTarget != null) FaceTowards(lockTarget.transform.position, 540f * dt);
                    else if (mag > 0.2f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(wish), 420f * dt);
                }
                if (ActionName == "Drink" && !itemApplied && ActionTime > 0.6f) ApplyItem();
                if (buffered != null && ActionTime >= chainTime) TryStartBuffered(wish, mag);
                else if (ActionTime >= moveTime && mag > 0.3f) EndAction(0.2f);
                return;
            }

            comboResetTimer -= dt;
            if (comboResetTimer <= 0f) comboStep = 0;
            if (GameInput.CrouchPressed) crouching = !crouching;
            blocking = GameInput.BlockHeld && hasShield && stamina > 0f;
            if (!GameInput.SprintHeld) sprintLocked = false;
            Sprinting = GameInput.SprintHeld && mag > 0.5f && !sprintLocked && !blocking;
            if (Sprinting)
            {
                crouching = false;
                UseStamina(11f * dt);
                if (stamina <= 0f) { Sprinting = false; sprintLocked = true; }
            }

            bool locked = lockTarget != null && !Sprinting;
            float target = mag < 0.08f ? 0f : crouching ? 1.25f : Sprinting ? 6.2f : (blocking || mag < 0.6f) ? 1.3f : 3.7f;
            if (crouching)
            {
                SetLocomotionState("Crouch");
                speedParam = Mathf.SmoothDamp(speedParam, target, ref speedVel, 0.12f);
                animator.SetFloat("CrouchSpeed", speedParam);
                if (mag > 0.08f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(wish), 420f * dt);
            }
            else if (locked)
            {
                SetLocomotionState("Strafe");
                FaceTowards(lockTarget.transform.position, 720f * dt);
                Vector3 local = transform.InverseTransformDirection(wish) * mag * (blocking ? 0.55f : 1f);
                strafeParam = Vector2.MoveTowards(strafeParam, new Vector2(local.x, local.z), dt * 6f);
                animator.SetFloat("MoveX", strafeParam.x);
                animator.SetFloat("MoveZ", strafeParam.y);
                speedParam = strafeParam.magnitude * 3.1f;
            }
            else
            {
                SetLocomotionState("Loco");
                if (mag > 0.08f)
                {
                    // Pivot first, then run: root motion follows the facing, so a sharp change of direction
                    // at full speed would swing the character through a wide arc.
                    float align = Mathf.Clamp01((Vector3.Dot(transform.forward, wish) + 0.25f) / 1.05f);
                    target *= Mathf.Lerp(0.12f, 1f, align * align);
                    float turn = Mathf.Lerp(900f, 540f, Mathf.InverseLerp(1.3f, 6.2f, speedParam));
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(wish), turn * dt);
                }
                speedParam = Mathf.SmoothDamp(speedParam, target, ref speedVel, target > speedParam ? 0.16f : 0.07f);
                animator.SetFloat("Speed", speedParam);
                strafeParam = Vector2.zero;
            }
            if (buffered != null) TryStartBuffered(wish, mag);
        }

        void StartAction(string clip, float cost, float chainAt, float moveAt, float turnFor, float speed = 1f)
        {
            UseStamina(cost);
            PlayAction(clip, 0.07f, speed);
            chainTime = chainAt;
            moveTime = moveAt;
            turnTime = turnFor;
            DamageMultiplier = 1f;
            ActionHeavy = false;
            ActionCritical = false;
            hyperArmor = false;
            blocking = false;
            buffered = null;
        }

        void TryStartBuffered(Vector3 wish, float mag)
        {
            string action = buffered;
            var w = ItemDatabase.Get(inventory.weaponId);
            float costMult = w != null ? w.staminaMult : 1f;
            float basePoise = w != null ? w.poiseDamage : 10f;
            if (action == "use") { UseQuickItem(); return; }
            if (stamina <= 0f) return;
            switch (action)
            {
                case "roll":
                    crouching = false;
                    if (mag > 0.2f)
                    {
                        transform.rotation = Quaternion.LookRotation(wish);
                        StartAction("Roll", 17f, 0.6f, 0.68f, 0f);
                        Sfx.Play("roll", transform.position, 0.7f);
                    }
                    else StartAction("Backstep", 9f, 0.42f, 0.46f, 0f);
                    comboStep = 0;
                    break;
                case "light":
                {
                    crouching = false;
                    bool running = Sprinting || speedParam > 5f;
                    CombatActor riposte = FindRiposteTarget();
                    string clip = running ? "Attack_Run" : Combo[comboStep];
                    var info = AnimMeta.Get(clip);
                    float hitEnd = info.HasHit ? info.hit[1] : 0.4f;
                    StartAction(clip, 15f * costMult, hitEnd + 0.1f, info.length * 0.78f, info.HasHit ? info.hit[0] : 0.2f);
                    DamageMultiplier = running ? 1.15f : ComboMult[comboStep];
                    PoiseDamage = basePoise * (comboStep == 2 ? 1.6f : 1f);
                    if (riposte != null)
                    {
                        ActionCritical = true;
                        FaceTowards(riposte.transform.position, 360f);
                    }
                    comboStep = running ? 0 : (comboStep + 1) % Combo.Length;
                    comboResetTimer = info.length + 0.35f;
                    break;
                }
                case "heavy":
                {
                    crouching = false;
                    var info = AnimMeta.Get("Attack_Heavy");
                    StartAction("Attack_Heavy", 28f * costMult, info.hit[1] + 0.15f, info.length * 0.8f, info.hit[0]);
                    DamageMultiplier = 1.8f;
                    PoiseDamage = basePoise * 2.4f;
                    ActionHeavy = true;
                    hyperArmor = true;
                    comboStep = 0;
                    break;
                }
                case "parry":
                    if (hasShield) StartAction("Parry", 8f, 0.55f, 0.6f, 0.1f);
                    else buffered = null;
                    break;
            }
        }

        CombatActor FindRiposteTarget()
        {
            foreach (var a in All)
            {
                if (a.faction == faction || a.isDead || !a.IsParried) continue;
                Vector3 to = a.transform.position - transform.position;
                if (to.magnitude < 3f && Vector3.Dot(transform.forward, to.normalized) > 0.2f) return a;
            }
            return null;
        }

        protected override bool InParryWindow()
        {
            if (!InAction || ActionName != "Parry") return false;
            var p = ActionClip.parry;
            return p != null && p.Length == 2 && ActionTime >= p[0] && ActionTime <= p[1];
        }

        protected override void OnActionFinishedNaturally()
        {
            if (mode == Mode.Mounting)
            {
                mode = Mode.Mounted;
                locomotionState = "Ride_Idle";
                EndAction(0.12f);
                if (mount != null) mount.SetRider(this);
                return;
            }
            if (mode == Mode.Dismounting)
            {
                FinishDismount();
                return;
            }
            base.OnActionFinishedNaturally();
        }

        // ------------------------------------------------------------ items
        void UpdateQuickCycle()
        {
            if (GameInput.NextItemPressed) inventory.CycleQuick(1);
            if (GameInput.PrevItemPressed) inventory.CycleQuick(-1);
        }

        void UseQuickItem()
        {
            buffered = null;
            var def = inventory.CurrentQuick();
            if (inventory.QuickCount(def) <= 0)
            {
                GameUI.Toast(def.name + " is empty", def.Icon);
                return;
            }
            pendingItem = def;
            itemApplied = false;
            if (mode == Mode.Mounted) { ApplyItem(); return; }
            if (InAction) return;
            StartAction("Drink", 0f, 1.25f, 1.3f, 0f);
        }

        void ApplyItem()
        {
            itemApplied = true;
            var def = pendingItem;
            if (def == null) return;
            if (def.id == ItemDatabase.Flask)
            {
                if (inventory.flaskCharges <= 0) return;
                inventory.flaskCharges--;
                Heal(maxHealth * def.power + 60f);
            }
            else
            {
                if (!inventory.Remove(def.id)) return;
                if (def.effect == "heal") Heal(maxHealth * def.power);
                else if (def.effect == "stamina") { tonicTimer = def.power; stamina = maxStamina; }
                else if (def.effect == "embers")
                {
                    GameManager.Instance.AddEmbers(Mathf.RoundToInt(def.power));
                    GameUI.Toast("+" + Mathf.RoundToInt(def.power) + " embers", def.Icon);
                }
            }
            Fx.Spawn(def.effect == "embers" ? "embers" : "heal", Center, Vector3.up);
            Sfx.Play("drink", transform.position);
            inventory.NotifyChanged();
        }

        // ------------------------------------------------------------ interaction
        void UpdateInteraction()
        {
            focus = null;
            if (mode == Mode.Ground && !InAction)
            {
                float best = float.MaxValue;
                foreach (var it in Interactable.All)
                {
                    if (!it.Available) continue;
                    float d = Vector3.Distance(it.Point, transform.position);
                    if (d < it.radius && d < best) { best = d; focus = it; }
                }
            }
            GameUI.Prompt(focus != null ? focus.Prompt : (mode == Mode.Mounted ? "Dismount" : null));
            if (GameInput.InteractPressed && focus != null) focus.Interact(this);
            if (GameInput.WhistlePressed && mode == Mode.Ground && GameManager.Instance.horse != null)
                GameManager.Instance.horse.Summon(this);
        }

        // ------------------------------------------------------------ lock-on
        void UpdateLockOn()
        {
            switchCooldown -= Time.deltaTime;
            if (GameInput.LockPressed)
            {
                if (lockTarget != null) SetLock(null);
                else
                {
                    SetLock(FindLockTarget(null, 0));
                    if (lockTarget == null && ThirdPersonCamera.Instance != null) ThirdPersonCamera.Instance.SnapBehind();
                }
            }
            if (lockTarget == null) return;
            float dist = Vector3.Distance(lockTarget.transform.position, transform.position);
            if (lockTarget.isDead || dist > 34f)
            {
                SetLock(lockTarget.isDead ? FindLockTarget(lockTarget, 0) : null);
                return;
            }
            bool blocked = Physics.Linecast(Center, lockTarget.Center, Layers.WorldMask, QueryTriggerInteraction.Ignore);
            lostSightTimer = blocked ? lostSightTimer + Time.deltaTime : 0f;
            if (lostSightTimer > 2.5f) { SetLock(null); return; }
            if (switchCooldown <= 0f && Mathf.Abs(GameInput.Look.x) > 7f)
            {
                var next = FindLockTarget(lockTarget, GameInput.Look.x > 0 ? 1 : -1);
                if (next != null) SetLock(next);
                switchCooldown = 0.45f;
            }
        }

        public void SetLock(CombatActor target)
        {
            lockTarget = target;
            lostSightTimer = 0f;
            GameUI.LockTarget(target);
        }

        CombatActor FindLockTarget(CombatActor exclude, int side)
        {
            var cam = Camera.main;
            if (cam == null) return null;
            CombatActor best = null;
            float bestScore = float.MaxValue;
            float refX = exclude != null && !exclude.isDead ? cam.WorldToViewportPoint(exclude.Center).x : 0.5f;
            foreach (var a in All)
            {
                if (a == this || a == exclude || a.isDead || a.faction == faction) continue;
                float d = Vector3.Distance(a.transform.position, transform.position);
                if (d > 28f) continue;
                Vector3 vp = cam.WorldToViewportPoint(a.Center);
                if (vp.z <= 0f || vp.x < 0.02f || vp.x > 0.98f || vp.y < 0.02f || vp.y > 0.98f) continue;
                if (side > 0 && vp.x <= refX) continue;
                if (side < 0 && vp.x >= refX) continue;
                if (Physics.Linecast(cam.transform.position, a.Center, Layers.WorldMask, QueryTriggerInteraction.Ignore)) continue;
                float score = side != 0 ? Mathf.Abs(vp.x - refX) : Vector2.Distance(new Vector2(vp.x, vp.y), new Vector2(0.5f, 0.5f)) + d * 0.012f;
                if (score < bestScore) { bestScore = score; best = a; }
            }
            return best;
        }

        // ------------------------------------------------------------ riding
        public void BeginMount(HorseController horse)
        {
            if (mode != Mode.Ground || InAction || isDead) return;
            mount = horse;
            mode = Mode.Mounting;
            blocking = crouching = false;
            Sprinting = false;
            StartCoroutine(MountRoutine());
        }

        IEnumerator MountRoutine()
        {
            controller.enabled = false;
            Vector3 from = transform.position;
            Quaternion fromRot = transform.rotation;
            float t = 0f;
            animator.SetFloat("Speed", 1.5f);
            while (t < 1f)
            {
                t += Time.deltaTime / 0.28f;
                transform.position = Vector3.Lerp(from, mount.MountPoint, t);
                transform.rotation = Quaternion.Slerp(fromRot, mount.transform.rotation, t);
                yield return null;
            }
            transform.SetParent(mount.seat, false);
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
            rootMotion = false;
            PlayAction("Mount", 0.05f);
            Sfx.Play("mount", transform.position);
        }

        void UpdateMounted()
        {
            if (mount == null) return;
            if (InAction) return;
            if (GameInput.InteractPressed) { BeginDismount(); return; }
            if (stamina <= 0f) return;
            if (GameInput.LightPressed || GameInput.AttackLeftPressed)
            {
                string clip = GameInput.LightPressed ? "Ride_Attack_R" : "Ride_Attack_L";
                UseStamina(14f);
                PlayAction(clip, 0.08f);
                DamageMultiplier = 1f + Mathf.Clamp01(mount.Speed / 12f) * 0.7f;
                PoiseDamage = 22f + mount.Speed;
                ActionHeavy = mount.Speed > 8f;
                ActionCritical = false;
            }
        }

        public void BeginDismount()
        {
            if (mode != Mode.Mounted) return;
            mode = Mode.Dismounting;
            mount.ClearRider();
            PlayAction("Dismount", 0.08f);
        }

        void FinishDismount()
        {
            Vector3 point = mount != null ? mount.MountPoint : transform.position;
            Quaternion rot = mount != null ? Quaternion.LookRotation(TransformUtil.Flat(mount.transform.forward)) : transform.rotation;
            transform.SetParent(null, true);
            transform.localScale = Vector3.one;
            transform.SetPositionAndRotation(point, rot);
            controller.enabled = true;
            rootMotion = true;
            mode = Mode.Ground;
            locomotionState = "Loco";
            speedParam = 0f;
            mount = null;
            InActionReset();
            animator.Play("Loco", 0, 0f);
        }

        void InActionReset()
        {
            EndAction(0f);
        }

        void ForceOffMount()
        {
            if (!IsMounted) return;
            StopAllCoroutines();
            if (mount != null) mount.ClearRider();
            FinishDismount();
        }

        // ------------------------------------------------------------ reactions
        public override void OnHitLanded(IHittable victim, DamageInfo info)
        {
            base.OnHitLanded(victim, info);
            if (ThirdPersonCamera.Instance != null) ThirdPersonCamera.Instance.Shake(info.heavy || info.critical ? 0.5f : 0.22f);
            var w = ItemDatabase.Get(inventory.weaponId);
            if (w != null && w.effect == "cinder")
            {
                Vector3 outward = TransformUtil.Flat(info.point - transform.position).normalized + Vector3.up * 0.4f;
                Fx.Spawn(info.heavy || info.critical ? "cinder_heavy" : "cinder", info.point, outward);
            }
        }

        protected override void OnHitReaction(DamageInfo info, bool poiseBroken, Vector3 toSource)
        {
            if (ThirdPersonCamera.Instance != null) ThirdPersonCamera.Instance.Shake(info.heavy ? 0.7f : 0.4f);
            GameUI.DamageFlash(Mathf.Clamp01(info.amount / (maxHealth * 0.3f)));
            crouching = false;
            if (IsMounted)
            {
                if (!poiseBroken && !info.heavy) return;
                ForceOffMount();
                poiseBroken = true;
            }
            base.OnHitReaction(info, poiseBroken || info.heavy, toSource);
            chainTime = moveTime = 99f;
        }

        protected override void OnBlockedHit(DamageInfo info)
        {
            if (ThirdPersonCamera.Instance != null) ThirdPersonCamera.Instance.Shake(0.25f);
        }

        protected override void Die(DamageInfo info)
        {
            ForceOffMount();
            SetLock(null);
            GameUI.Prompt(null);
            base.Die(info);
            GameUI.DamageFlash(1f);
            GameManager.Instance.OnPlayerDied();
        }

        public void Respawn(Vector3 position, Quaternion rotation)
        {
            ForceOffMount();
            crouching = false;
            comboStep = 0;
            buffered = null;
            locomotionState = "Loco";
            Teleport(position, rotation);
            Revive();
            lastPos = position;
        }

        /// <summary>Moves the player instantly, leaving the saddle and any lock-on behind.</summary>
        public void WarpTo(Vector3 position, Quaternion rotation)
        {
            ForceOffMount();
            SetLock(null);
            crouching = false;
            comboStep = 0;
            buffered = null;
            locomotionState = "Loco";
            Teleport(position, rotation);
            lastPos = position;
        }

        public void SetResting(bool resting)
        {
            mode = resting ? Mode.Resting : Mode.Ground;
            blocking = false;
            if (resting)
            {
                SetLock(null);
                locomotionState = "Kneel_Idle";
                PlayAction("Kneel_Down", 0.15f);
                chainTime = moveTime = 99f;
            }
            else
            {
                locomotionState = "Loco";
                PlayAction("Kneel_Up", 0.1f);
                chainTime = moveTime = 99f;
            }
        }

        void UpdateFootsteps()
        {
            if (isDead || IsMounted || InAction || !controller.enabled || !controller.isGrounded) return;
            if (PlanarSpeed < 0.6f) return;
            float stride = Mathf.Lerp(0.75f, 1.9f, Mathf.InverseLerp(1.2f, 6.5f, PlanarSpeed));
            stepPhase += PlanarSpeed * Time.deltaTime / stride;
            if (stepPhase >= 1f)
            {
                stepPhase -= 1f;
                Sfx.Play("step", transform.position, crouching ? 0.15f : Mathf.Lerp(0.3f, 0.6f, PlanarSpeed / 6f));
            }
        }
    }
}
