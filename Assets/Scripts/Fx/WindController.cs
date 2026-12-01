using UnityEngine;

namespace Ashfall
{
    /// <summary>Feeds global wind and the player/mount position to the LitWind shader.</summary>
    [ExecuteAlways]
    public class WindController : MonoBehaviour
    {
        public Vector2 direction = new Vector2(0.8f, 0.6f);
        public float strength = 0.22f;
        public float speed = 1f;
        public float gustAmount = 0.5f;
        static readonly int WindId = Shader.PropertyToID("_AshfallWind");
        static readonly int InteractorId = Shader.PropertyToID("_AshfallInteractor");

        void Update()
        {
            float gust = 1f + (Mathf.PerlinNoise(Time.time * 0.11f, 7.7f) - 0.5f) * 2f * gustAmount;
            Vector2 d = direction.normalized;
            Shader.SetGlobalVector(WindId, new Vector4(d.x, d.y, strength * gust, speed));
            Vector4 interactor = new Vector4(0f, -9999f, 0f, 1f);
            var p = Application.isPlaying ? PlayerController.Instance : null;
            if (p != null)
            {
                bool mounted = p.mode == PlayerController.Mode.Mounted && p.mount != null;
                Vector3 pos = mounted ? p.mount.transform.position : p.transform.position;
                interactor = new Vector4(pos.x, pos.y + 0.3f, pos.z, mounted ? 1.9f : 1.1f);
            }
            Shader.SetGlobalVector(InteractorId, interactor);
        }
    }
}
