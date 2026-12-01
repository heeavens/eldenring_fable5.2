using UnityEngine;

namespace Ashfall
{
    /// <summary>Burst effects emitted from a handful of shared particle systems; registers the Fx facade.</summary>
    public class FxManager : MonoBehaviour
    {
        public Material additive;
        public Material alpha;
        public Texture2D softTex, smokeTex, streakTex;

        ParticleSystem sparks, flash, dust, motes, splinters;

        void Awake()
        {
            Fx.Handler = Spawn;
            sparks = Make("Sparks", additive, streakTex, 400, 1.6f, true, 0.6f);
            flash = Make("Flash", additive, softTex, 40, 0f, false, 0f);
            dust = Make("Dust", alpha, smokeTex, 300, -0.05f, false, 1.5f);
            motes = Make("Motes", additive, softTex, 400, -0.25f, false, 0.8f);
            splinters = Make("Splinters", alpha, streakTex, 200, 1.4f, true, 0.4f);
        }

        ParticleSystem Make(string name, Material baseMat, Texture2D tex, int max, float gravity, bool stretch, float drag)
        {
            var go = new GameObject("Fx_" + name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = max;
            main.gravityModifier = gravity;
            main.startLifetime = 1f;
            main.startSpeed = 0f;
            var em = ps.emission;
            em.enabled = false;
            var sh = ps.shape;
            sh.enabled = false;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.08f), new GradientAlphaKey(0.7f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, name == "Dust" ? AnimationCurve.EaseInOut(0f, 0.45f, 1f, 1.6f) : AnimationCurve.EaseInOut(0f, 1f, 1f, 0.25f));
            if (drag > 0f)
            {
                var lim = ps.limitVelocityOverLifetime;
                lim.enabled = true;
                lim.drag = drag;
                lim.limit = 100f;
            }
            if (name == "Motes")
            {
                var noise = ps.noise;
                noise.enabled = true;
                noise.strength = 0.6f;
                noise.frequency = 0.7f;
            }
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = stretch ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            if (stretch) { r.velocityScale = 0.06f; r.lengthScale = 1.2f; }
            if (baseMat != null)
            {
                var m = new Material(baseMat);
                m.mainTexture = tex;
                m.SetTexture("_MainTex", tex);
                r.sharedMaterial = m;
            }
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play();
            return ps;
        }

        static void Burst(ParticleSystem ps, Vector3 pos, Vector3 dir, int count, float speedMin, float speedMax, float spread,
            float sizeMin, float sizeMax, float lifeMin, float lifeMax, Color color, float posJitter = 0.05f)
        {
            if (ps == null) return;
            var p = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                Vector3 v = Vector3.Slerp(dir.sqrMagnitude > 0.01f ? dir.normalized : Vector3.up, Random.onUnitSphere, spread);
                p.position = pos + Random.insideUnitSphere * posJitter;
                p.velocity = v * Random.Range(speedMin, speedMax);
                p.startSize = Random.Range(sizeMin, sizeMax);
                p.startLifetime = Random.Range(lifeMin, lifeMax);
                p.startColor = color * Random.Range(0.75f, 1f);
                p.rotation = Random.Range(0f, 360f);
                ps.Emit(p, 1);
            }
        }

        void Spawn(string id, Vector3 pos, Vector3 dir)
        {
            Color ember = new Color(1f, 0.55f, 0.16f, 1f);
            switch (id)
            {
                case "hit":
                    Burst(sparks, pos, dir, 14, 2.5f, 7f, 0.55f, 0.03f, 0.07f, 0.15f, 0.4f, ember);
                    Burst(flash, pos, Vector3.zero, 1, 0f, 0f, 0f, 0.5f, 0.7f, 0.08f, 0.12f, new Color(1f, 0.8f, 0.55f, 0.7f), 0f);
                    Burst(dust, pos, dir, 2, 0.3f, 1f, 0.8f, 0.3f, 0.5f, 0.4f, 0.7f, new Color(0.25f, 0.06f, 0.05f, 0.5f));
                    break;
                case "crit":
                    Burst(sparks, pos, dir, 44, 3f, 11f, 0.7f, 0.04f, 0.09f, 0.25f, 0.6f, new Color(1f, 0.7f, 0.25f, 1f));
                    Burst(flash, pos, Vector3.zero, 2, 0f, 0f, 0f, 1.2f, 1.6f, 0.12f, 0.18f, new Color(1f, 0.85f, 0.6f, 0.9f), 0f);
                    Burst(dust, pos, dir, 5, 0.5f, 2f, 0.8f, 0.4f, 0.7f, 0.5f, 0.9f, new Color(0.25f, 0.06f, 0.05f, 0.55f));
                    break;
                case "cinder":
                    Burst(sparks, pos, dir, 34, 3f, 9f, 0.75f, 0.035f, 0.08f, 0.25f, 0.6f, new Color(1f, 0.5f, 0.12f, 1f));
                    Burst(motes, pos, Vector3.up, 26, 0.6f, 2.6f, 0.7f, 0.04f, 0.1f, 0.7f, 1.6f, ember, 0.2f);
                    Burst(flash, pos, Vector3.zero, 1, 0f, 0f, 0f, 1.1f, 1.5f, 0.1f, 0.16f, new Color(1f, 0.45f, 0.1f, 0.9f), 0f);
                    break;
                case "cinder_heavy":
                    Burst(sparks, pos, dir, 70, 4f, 13f, 0.8f, 0.04f, 0.1f, 0.3f, 0.8f, new Color(1f, 0.55f, 0.15f, 1f));
                    Burst(motes, pos, Vector3.up, 60, 0.8f, 3.5f, 0.8f, 0.05f, 0.12f, 0.9f, 2.2f, ember, 0.35f);
                    Burst(flash, pos, Vector3.zero, 2, 0f, 0f, 0f, 2.2f, 3f, 0.12f, 0.2f, new Color(1f, 0.5f, 0.12f, 1f), 0f);
                    break;
                case "block":
                    Burst(sparks, pos, dir, 10, 2f, 6f, 0.7f, 0.025f, 0.05f, 0.12f, 0.3f, new Color(1f, 0.9f, 0.75f, 1f));
                    Burst(flash, pos, Vector3.zero, 1, 0f, 0f, 0f, 0.4f, 0.55f, 0.06f, 0.1f, new Color(1f, 1f, 1f, 0.5f), 0f);
                    Burst(dust, pos, dir, 2, 0.3f, 0.8f, 0.9f, 0.25f, 0.4f, 0.3f, 0.5f, new Color(0.5f, 0.42f, 0.32f, 0.35f));
                    break;
                case "parry":
                    Burst(sparks, pos, dir, 30, 4f, 12f, 0.8f, 0.03f, 0.07f, 0.2f, 0.5f, new Color(0.8f, 0.92f, 1f, 1f));
                    Burst(flash, pos, Vector3.zero, 2, 0f, 0f, 0f, 1.4f, 1.9f, 0.1f, 0.16f, new Color(0.85f, 0.95f, 1f, 0.9f), 0f);
                    break;
                case "heal":
                    Burst(motes, pos, Vector3.up, 26, 0.3f, 1.2f, 0.5f, 0.04f, 0.09f, 0.8f, 1.6f, new Color(0.95f, 0.8f, 0.35f, 1f), 0.6f);
                    break;
                case "embers":
                    Burst(motes, pos, Vector3.up, 34, 0.4f, 2.2f, 0.6f, 0.03f, 0.08f, 0.9f, 2.2f, ember, 0.5f);
                    break;
                case "dust":
                    Burst(dust, pos + Vector3.up * 0.1f, Vector3.up, 3, 0.2f, 0.8f, 0.8f, 0.5f, 0.9f, 0.8f, 1.5f, new Color(0.42f, 0.36f, 0.28f, 0.3f), 0.3f);
                    break;
                case "wood":
                    Burst(splinters, pos, dir + Vector3.up, 22, 2f, 6f, 0.8f, 0.08f, 0.2f, 0.5f, 1.1f, new Color(0.36f, 0.24f, 0.13f, 1f), 0.3f);
                    Burst(dust, pos, Vector3.up, 6, 0.4f, 1.5f, 0.9f, 0.6f, 1.1f, 0.8f, 1.4f, new Color(0.45f, 0.38f, 0.3f, 0.4f), 0.3f);
                    break;
                case "shockwave":
                    for (int i = 0; i < 36; i++)
                    {
                        Vector3 radial = Quaternion.Euler(0f, i * 10f, 0f) * Vector3.forward;
                        Burst(dust, pos + radial * 0.8f + Vector3.up * 0.2f, radial + Vector3.up * 0.15f, 1, 5f, 9f, 0.1f, 1.1f, 1.9f, 0.9f, 1.6f, new Color(0.4f, 0.34f, 0.27f, 0.45f), 0.1f);
                    }
                    Burst(sparks, pos + Vector3.up * 0.2f, Vector3.up, 46, 3f, 10f, 0.8f, 0.04f, 0.09f, 0.3f, 0.8f, ember);
                    Burst(flash, pos + Vector3.up * 0.4f, Vector3.zero, 2, 0f, 0f, 0f, 3f, 4f, 0.12f, 0.2f, new Color(1f, 0.7f, 0.4f, 0.8f), 0f);
                    break;
            }
        }
    }
}
