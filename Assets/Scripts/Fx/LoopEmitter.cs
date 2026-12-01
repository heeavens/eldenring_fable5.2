using UnityEngine;

namespace Ashfall
{
    /// <summary>Looping positional sound (wayfires, braziers, torches). The clip is loaded from Resources/Audio.</summary>
    public class LoopEmitter : MonoBehaviour
    {
        public string clipId = "fire_loop";
        public float volume = 0.6f;
        public float maxDistance = 22f;
        public float minDistance = 2f;

        AudioSource source;

        void OnEnable()
        {
            if (source == null) source = CreateSource();

            AudioClip clip = string.IsNullOrEmpty(clipId) ? null : Resources.Load<AudioClip>("Audio/" + clipId);
            if (clip == null) return;

            float near = Mathf.Max(0.1f, minDistance);
            float far = Mathf.Max(near + 0.5f, maxDistance);
            source.clip = clip;
            source.volume = Mathf.Clamp01(volume);
            source.minDistance = near;
            source.maxDistance = far;
            source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, BuildRolloff(near / far));
            // Random phase so neighbouring emitters never play in step.
            if (clip.samples > 1) source.timeSamples = Random.Range(0, clip.samples);
            source.Play();
        }

        void OnDisable()
        {
            if (source != null) source.Stop();
        }

        AudioSource CreateSource()
        {
            var created = gameObject.AddComponent<AudioSource>();
            created.playOnAwake = false;
            created.loop = true;
            created.spatialBlend = 1f;
            created.dopplerLevel = 0f;
            created.priority = 160;
            created.rolloffMode = AudioRolloffMode.Custom;
            return created;
        }

        /// <summary>
        /// Inverse-distance falloff that actually reaches silence at maxDistance. The built-in logarithmic
        /// mode only stops attenuating there, which would leave every fire faintly audible across the map.
        /// The curve's time axis is distance divided by maxDistance.
        /// </summary>
        static AnimationCurve BuildRolloff(float nearFraction)
        {
            const int Steps = 10;
            float m = Mathf.Clamp(nearFraction, 0.01f, 0.9f);
            var curve = new AnimationCurve();
            curve.AddKey(0f, 1f);
            for (int i = 0; i <= Steps; i++)
            {
                float x = m * Mathf.Pow(1f / m, i / (float)Steps);
                float t = (x - m) / (1f - m);
                curve.AddKey(x, (m / x) * (1f - t * t));
            }
            for (int i = 0; i < curve.length; i++) curve.SmoothTangents(i, 0f);
            return curve;
        }
    }
}
