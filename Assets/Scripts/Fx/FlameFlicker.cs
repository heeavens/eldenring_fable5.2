using UnityEngine;

namespace Ashfall
{
    /// <summary>Organic intensity and position jitter for fire-lit point lights.</summary>
    public class FlameFlicker : MonoBehaviour
    {
        public Light target;
        public float amount = 0.25f;
        public float speed = 7f;
        public float sway = 0.04f;
        float baseIntensity;
        Vector3 basePos;
        float seed;

        void Awake()
        {
            if (target == null) target = GetComponent<Light>();
            if (target != null) baseIntensity = target.intensity;
            basePos = transform.localPosition;
            seed = Random.value * 100f;
        }

        void Update()
        {
            if (target == null) return;
            float t = Time.time * speed + seed;
            float n = Mathf.PerlinNoise(t, seed) * 0.7f + Mathf.PerlinNoise(t * 2.7f, seed + 3f) * 0.3f;
            target.intensity = baseIntensity * (1f - amount + n * amount * 2f);
            transform.localPosition = basePos + new Vector3(Mathf.PerlinNoise(t * 0.6f, 1f) - 0.5f, Mathf.PerlinNoise(2f, t * 0.6f) - 0.5f, Mathf.PerlinNoise(t * 0.6f, 5f) - 0.5f) * sway;
        }
    }
}
