using UnityEngine;

namespace Ashfall
{
    /// <summary>Summonable mount: comes when whistled, four gaits with root motion, banking and slope alignment.</summary>
    [RequireComponent(typeof(CharacterController))]
    public class HorseController : MonoBehaviour
    {
        public enum State { Idle, Coming, Ridden }

        public string horseName = "Cinder";
        public Animator animator;
        public Transform model;
        public Transform seat;
        public float walkSpeed = 1.8f, trotSpeed = 4.4f, canterSpeed = 7.6f, gallopSpeed = 12.2f;
        public float mountSide = 0.72f;

        public State state = State.Idle;
        public float Speed { get; private set; }
        public float Bank { get; private set; }
        public bool HasRider { get { return rider != null; } }

        CharacterController controller;
        PlayerController rider;
        float speedParam;
        float verticalVelocity;
        float turnRate;
        float pitch;
        float haltTimer;
        float stepPhase;
        Vector3 lastPos;

        void Awake()
        {
            controller = GetComponent<CharacterController>();
            lastPos = transform.position;
        }

        public Vector3 MountPoint
        {
            get
            {
                Vector3 p = transform.position - transform.right * mountSide;
                Vector3 ground;
                return TransformUtil.GroundAt(p, out ground, 2f, 6f) ? ground : p;
            }
        }

        public void SetRider(PlayerController p)
        {
            rider = p;
            state = State.Ridden;
        }

        public void ClearRider()
        {
            rider = null;
            state = State.Idle;
        }

        public void Dismiss() { ClearRider(); }

        public void WarpTo(Vector3 position, Quaternion rotation)
        {
            Vector3 ground;
            if (TransformUtil.GroundAt(position, out ground, 3f, 12f)) position = ground + Vector3.up * 0.1f;
            controller.enabled = false;
            transform.SetPositionAndRotation(position, rotation);
            controller.enabled = true;
            state = State.Idle;
            speedParam = 0f;
            verticalVelocity = 0f;
            lastPos = position;
        }
        public void Halt() { haltTimer = 0.6f; }

        public void Summon(PlayerController p)
        {
            if (state == State.Ridden) return;
            float d = Vector3.Distance(transform.position, p.transform.position);
            Sfx.Play("whistle", p.transform.position);
            if (d < 5f) return;
            if (d > 28f)
            {
                // Arrive from behind the camera so the horse gallops into view rather than popping in.
                var cam = ThirdPersonCamera.Instance != null ? ThirdPersonCamera.Instance.transform : p.transform;
                Vector3 back = -TransformUtil.Flat(cam.forward).normalized;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 probe = p.transform.position + Quaternion.Euler(0f, i * 40f - 140f, 0f) * back * 24f;
                    Vector3 ground;
                    if (!TransformUtil.GroundAt(probe, out ground, 40f, 120f)) continue;
                    if (Mathf.Abs(ground.y - p.transform.position.y) > 9f) continue;
                    controller.enabled = false;
                    transform.SetPositionAndRotation(ground + Vector3.up * 0.1f, Quaternion.LookRotation(TransformUtil.Flat(p.transform.position - ground)));
                    controller.enabled = true;
                    break;
                }
            }
            state = State.Coming;
            Sfx.Play("whinny", transform.position);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            float target = 0f;
            Vector3 wish = Vector3.zero;
            haltTimer -= dt;

            if (state == State.Ridden && rider != null && !GameUI.MenuOpen)
            {
                var cam = ThirdPersonCamera.Instance != null ? ThirdPersonCamera.Instance.transform : transform;
                Vector3 f = TransformUtil.Flat(cam.forward).normalized, r = TransformUtil.Flat(cam.right).normalized;
                wish = f * GameInput.Move.y + r * GameInput.Move.x;
                float mag = Mathf.Clamp01(GameInput.Move.magnitude);
                if (mag > 0.1f && haltTimer <= 0f)
                {
                    bool sprint = GameInput.SprintHeld && rider.stamina > 0f;
                    target = sprint ? gallopSpeed : mag < 0.6f ? walkSpeed : (speedParam > trotSpeed + 0.5f || mag > 0.95f ? canterSpeed : trotSpeed);
                    if (sprint) rider.UseStamina(5f * dt);
                }
            }
            else if (state == State.Coming)
            {
                var p = PlayerController.Instance;
                if (p == null || p.IsMounted) state = State.Idle;
                else
                {
                    Vector3 to = TransformUtil.Flat(p.transform.position - transform.position);
                    float d = to.magnitude;
                    wish = to;
                    target = d > 14f ? gallopSpeed : d > 7f ? canterSpeed : d > 3.2f ? trotSpeed : 0f;
                    if (d < 3.2f) state = State.Idle;
                }
            }

            float before = transform.eulerAngles.y;
            if (wish.sqrMagnitude > 0.01f && target > 0f)
            {
                float turn = Mathf.Lerp(170f, 78f, Mathf.InverseLerp(walkSpeed, gallopSpeed, speedParam));
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(wish.normalized), turn * dt);
                // Slow into sharp turns so the horse does not skate sideways.
                float facing = Vector3.Dot(transform.forward, wish.normalized);
                if (facing < 0.3f) target = Mathf.Min(target, trotSpeed);
            }
            float delta = Mathf.DeltaAngle(before, transform.eulerAngles.y);
            turnRate = Mathf.Lerp(turnRate, dt > 0f ? delta / dt : 0f, 1f - Mathf.Exp(-8f * dt));
            speedParam = Mathf.MoveTowards(speedParam, target, (target > speedParam ? 5.5f : 9f) * dt);
            animator.SetFloat("Speed", speedParam);

            Speed = TransformUtil.Flat(transform.position - lastPos).magnitude / Mathf.Max(dt, 0.0001f);
            lastPos = transform.position;
            Bank = Mathf.Lerp(Bank, Mathf.Clamp(turnRate * 0.09f, -1f, 1f) * Mathf.InverseLerp(2f, gallopSpeed, Speed) * 16f, 1f - Mathf.Exp(-6f * dt));
            AlignToGround(dt);
            if (Speed > 1f)
            {
                float stride = Mathf.Lerp(0.9f, 1.6f, Speed / gallopSpeed);
                stepPhase += Speed * dt / stride;
                if (stepPhase >= 1f)
                {
                    stepPhase -= 1f;
                    Sfx.Play("hoof", transform.position, Mathf.Lerp(0.35f, 0.9f, Speed / gallopSpeed));
                    if (Speed > canterSpeed * 0.8f) Fx.Spawn("dust", transform.position - transform.forward * 0.8f, Vector3.up);
                }
            }
        }

        void AlignToGround(float dt)
        {
            if (model == null) return;
            Vector3 front, back;
            float want = 0f;
            if (TransformUtil.GroundAt(transform.position + transform.forward * 0.9f, out front, 2f, 5f) &&
                TransformUtil.GroundAt(transform.position - transform.forward * 0.9f, out back, 2f, 5f))
                want = Mathf.Clamp(-Mathf.Atan2(front.y - back.y, 1.8f) * Mathf.Rad2Deg, -24f, 24f);
            pitch = Mathf.Lerp(pitch, want, 1f - Mathf.Exp(-6f * dt));
            model.localRotation = Quaternion.Euler(pitch, 0f, -Bank);
        }

        /// <summary>Root motion forwarded from the model's Animator.</summary>
        public void ApplyRootMotion(Vector3 delta)
        {
            if (!controller.enabled) return;
            float dt = Time.deltaTime;
            delta.y = 0f;
            if (controller.isGrounded && verticalVelocity < 0f) verticalVelocity = -6f;
            else verticalVelocity += Physics.gravity.y * 1.6f * dt;
            delta.y = verticalVelocity * dt;
            controller.Move(delta);
        }
    }
}
