using UnityEngine;

namespace Ashfall
{
    /// <summary>Orbit camera with collision, lock-on framing, mounted banking and a cinematic override.</summary>
    [RequireComponent(typeof(Camera))]
    public class ThirdPersonCamera : MonoBehaviour
    {
        public static ThirdPersonCamera Instance { get; private set; }

        public PlayerController player;
        public float distance = 4.3f;
        public float pivotHeight = 1.55f;
        public float shoulder = 0.42f;
        public float baseFov = 56f;

        public float Yaw { get; private set; }
        public float Pitch { get; private set; }

        Camera cam;
        Vector3 pivot;
        float currentDistance;
        float trauma;
        float roll;
        float fov;
        bool cinematic;
        Vector3 cinePos;
        Quaternion cineRot = Quaternion.identity;
        float cineFov = 40f;
        float cineBlend;
        bool initialised;

        void Awake()
        {
            Instance = this;
            cam = GetComponent<Camera>();
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 4000f;
            fov = baseFov;
            currentDistance = distance;
            Pitch = 12f;
        }

        public void Shake(float amount) { trauma = Mathf.Clamp01(trauma + amount); }

        public void SnapBehind()
        {
            if (player == null) return;
            Yaw = player.transform.eulerAngles.y;
            Pitch = 12f;
            pivot = PivotTarget();
        }

        public void SetCinematic(bool on, Vector3 position, Quaternion rotation, float fieldOfView)
        {
            cinematic = on;
            if (on)
            {
                cinePos = position;
                cineRot = rotation;
                cineFov = fieldOfView;
            }
        }

        Vector3 PivotTarget()
        {
            float h = player.IsMounted ? 1.25f : (player.crouching ? 1.2f : pivotHeight);
            return player.transform.position + Vector3.up * h;
        }

        void LateUpdate()
        {
            if (player == null) return;
            float dt = Time.unscaledDeltaTime;
            if (!initialised)
            {
                initialised = true;
                SnapBehind();
            }
            pivot = Vector3.Lerp(pivot, PivotTarget(), 1f - Mathf.Exp(-16f * dt));

            var target = player.lockTarget;
            float mountSpeed = player.mode == PlayerController.Mode.Mounted && player.mount != null ? player.mount.Speed : 0f;
            if (target != null)
            {
                Vector3 to = target.Center - pivot;
                float wantYaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                float wantPitch = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(to.normalized.y, -1f, 1f)) * Mathf.Rad2Deg + 16f, -12f, 50f);
                float k = 1f - Mathf.Exp(-8f * dt);
                Yaw = Mathf.LerpAngle(Yaw, wantYaw, k);
                Pitch = Mathf.Lerp(Pitch, wantPitch, k);
            }
            else if (!GameUI.MenuOpen)
            {
                Yaw += GameInput.Look.x;
                Pitch = Mathf.Clamp(Pitch - GameInput.Look.y, -40f, 72f);
                if (mountSpeed > 3f && GameInput.Look.sqrMagnitude < 0.01f)
                    Yaw = Mathf.LerpAngle(Yaw, player.mount.transform.eulerAngles.y, 1f - Mathf.Exp(-1.2f * dt));
            }

            float want = distance;
            float side = shoulder;
            if (player.IsMounted) { want = 6.4f + mountSpeed * 0.12f; side = 0f; }
            else if (player.Sprinting) want += 0.5f;
            if (target != null) want += 0.7f + Mathf.Clamp(target.transform.lossyScale.y - 1f, 0f, 2f) * 2.2f;

            Quaternion rot = Quaternion.Euler(Pitch, Yaw, 0f);
            Vector3 origin = pivot + rot * new Vector3(side, 0.15f, 0f);
            Vector3 dir = rot * Vector3.back;
            float allowed = want;
            RaycastHit hit;
            if (Physics.SphereCast(origin, 0.24f, dir, out hit, want, Layers.CameraBlockMask, QueryTriggerInteraction.Ignore))
                allowed = Mathf.Max(0.5f, hit.distance - 0.05f);
            currentDistance = allowed < currentDistance ? allowed : Mathf.Lerp(currentDistance, allowed, 1f - Mathf.Exp(-4f * dt));

            Vector3 pos = origin + dir * currentDistance;
            float wantFov = baseFov + (player.Sprinting ? 5f : 0f) + Mathf.Min(16f, mountSpeed * 1.3f);
            fov = Mathf.Lerp(fov, wantFov, 1f - Mathf.Exp(-3f * dt));
            float wantRoll = player.mode == PlayerController.Mode.Mounted && player.mount != null ? -player.mount.Bank * 0.45f : 0f;
            roll = Mathf.Lerp(roll, wantRoll, 1f - Mathf.Exp(-4f * dt));

            trauma = Mathf.Max(0f, trauma - dt * 1.6f);
            float s = trauma * trauma;
            float tt = Time.unscaledTime * 28f;
            Vector3 shakeEuler = new Vector3(Mathf.PerlinNoise(tt, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, tt) - 0.5f, Mathf.PerlinNoise(tt, tt) - 0.5f) * (s * 5f);
            Quaternion gameRot = rot * Quaternion.Euler(shakeEuler.x, shakeEuler.y, roll + shakeEuler.z);

            cineBlend = Mathf.MoveTowards(cineBlend, cinematic ? 1f : 0f, dt * (cinematic ? 4f : 1.4f));
            float e = cineBlend * cineBlend * (3f - 2f * cineBlend);
            transform.SetPositionAndRotation(Vector3.Lerp(pos, cinePos, e), Quaternion.Slerp(gameRot, cineRot, e));
            cam.fieldOfView = Mathf.Lerp(fov, cineFov, e);
        }
    }
}
