using System.Collections.Generic;
using UnityEngine;

namespace Ashfall
{
    /// <summary>
    /// Owns every sound in the game. Registers itself as the Sfx handler, so gameplay only calls
    /// Sfx.Play(id, position, volume); clips are loaded on demand from Resources/Audio.
    /// Also runs the music crossfade ("boss_music" / "boss_music_stop") and the outdoor/indoor ambience blend.
    /// </summary>
    [DisallowMultipleComponent]
    public class AudioManager : MonoBehaviour
    {
        /// <summary>0 = open moor, 1 = indoors. Any code may set it; the manager eases towards it.</summary>
        public static float InteriorBlend;

        [Header("Mix")]
        [Range(0f, 1f)] public float masterVolume = 1f;
        [Range(0f, 1f)] public float sfxVolume = 1f;
        [Range(0f, 1f)] public float exploreMusicVolume = 0.22f;
        [Range(0f, 1f)] public float bossMusicVolume = 0.32f;
        [Range(0f, 1f)] public float windVolume = 0.35f;
        [Range(0f, 1f)] public float interiorVolume = 0.4f;
        [Tooltip("How much of the wind is still heard indoors.")]
        [Range(0f, 1f)] public float windIndoorScale = 0.25f;

        [Header("Voices")]
        public int poolSize = 20;
        public float minDistance = 2.5f;
        public float maxDistance = 45f;
        [Range(0f, 0.2f)] public float pitchJitter = 0.06f;

        [Header("Fades (seconds)")]
        public float musicFadeSeconds = 2f;
        public float interiorFadeSeconds = 1.5f;

        const string Folder = "Audio/";
        const int MaxVariations = 4;
        const float DefaultInterval = 0.02f;
        const float ListenerRetrySeconds = 1f;

        // Stingers and interface sounds: heard at full level wherever the camera is.
        static readonly HashSet<string> FlatIds = new HashSet<string>
        {
            "pickup", "level_up", "victory", "death_toll", "locked", "whistle"
        };

        static readonly Dictionary<string, float> BaseVolume = new Dictionary<string, float>
        {
            { "swing", 0.5f }, { "swing_heavy", 0.6f },
            { "hit", 0.85f }, { "hit_heavy", 1f },
            { "block", 0.85f }, { "parry", 0.9f }, { "guard_break", 1f },
            { "step", 1f }, { "roll", 0.7f }, { "drink", 0.6f },
            { "pickup", 0.5f }, { "level_up", 0.7f }, { "kindle", 0.8f },
            { "chest", 0.7f }, { "break", 0.85f }, { "gate", 0.9f }, { "locked", 0.6f },
            { "death", 0.85f }, { "death_toll", 0.8f }, { "alert", 0.7f }, { "victory", 0.8f },
            { "boss_rise", 1f }, { "boss_roar", 1f }, { "slam", 1f },
            { "whistle", 0.5f }, { "whinny", 0.8f }, { "hoof", 0.8f }, { "mount", 0.6f }
        };

        // Shortest gap between two plays of the same id, so overlapping hitboxes cannot machine-gun a sound.
        static readonly Dictionary<string, float> MinInterval = new Dictionary<string, float>
        {
            { "step", 0.08f }, { "hoof", 0.06f },
            { "hit", 0.03f }, { "hit_heavy", 0.03f }, { "swing", 0.05f }, { "swing_heavy", 0.05f },
            { "block", 0.05f }, { "parry", 0.08f }, { "guard_break", 0.2f },
            { "roll", 0.2f }, { "drink", 0.3f }, { "pickup", 0.08f }, { "level_up", 0.3f },
            { "kindle", 0.5f }, { "chest", 0.3f }, { "break", 0.05f }, { "gate", 0.5f }, { "locked", 0.25f },
            { "death", 0.05f }, { "death_toll", 2f }, { "alert", 0.15f }, { "victory", 2f },
            { "boss_rise", 1f }, { "boss_roar", 1f }, { "slam", 0.1f },
            { "whistle", 0.3f }, { "whinny", 0.5f }, { "mount", 0.3f }
        };

        class ClipSet
        {
            public AudioClip[] clips;
            public int last = -1;
        }

        readonly Dictionary<string, ClipSet> sets = new Dictionary<string, ClipSet>();
        readonly Dictionary<string, float> lastPlayed = new Dictionary<string, float>();

        AudioSource[] pool;
        float[] startedAt;
        int cursor;

        AudioSource exploreMusic, bossMusic, wind, interior;
        bool exploreStarted, explorePaused, bossPlaying, interiorPlaying;
        float bossMix, bossTarget, interiorMix;

        Transform listener;
        float nextListenerCheck;
        System.Action<string, Vector3, float> handler;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            InteriorBlend = 0f;
        }

        void Awake()
        {
            BuildPool();
            exploreMusic = CreateLoop("Music Explore", 0);
            bossMusic = CreateLoop("Music Boss", 0);
            wind = CreateLoop("Ambience Wind", 8);
            interior = CreateLoop("Ambience Interior", 8);
            handler = Play;
            Sfx.Handler = handler;
        }

        void OnDestroy()
        {
            if (Sfx.Handler == handler) Sfx.Handler = null;
        }

        void Start()
        {
            ResolveListener();
            interiorMix = Mathf.Clamp01(InteriorBlend);

            exploreMusic.clip = LoadClip("music_explore");
            wind.clip = LoadClip("amb_wind");
            interior.clip = LoadClip("amb_interior");
            // Loaded and decoded up front so the fight does not open on a hitch.
            bossMusic.clip = LoadClip("music_boss");
            if (bossMusic.clip != null) bossMusic.clip.LoadAudioData();

            ApplyLoopVolumes();
            if (exploreMusic.clip != null)
            {
                exploreMusic.Play();
                exploreStarted = true;
            }
            if (wind.clip != null) wind.Play();
        }

        void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            bossMix = Mathf.MoveTowards(bossMix, bossTarget, dt / Mathf.Max(0.05f, musicFadeSeconds));
            interiorMix = Mathf.MoveTowards(interiorMix, Mathf.Clamp01(InteriorBlend), dt / Mathf.Max(0.05f, interiorFadeSeconds));
            ApplyLoopVolumes();

            if (listener == null && Time.unscaledTime >= nextListenerCheck) ResolveListener();
        }

        // ------------------------------------------------------------ one-shots
        /// <summary>Handler behind Sfx.Play. Unknown ids are ignored.</summary>
        public void Play(string id, Vector3 position, float volume)
        {
            if (string.IsNullOrEmpty(id)) return;
            if (id == "boss_music") { bossTarget = 1f; return; }
            if (id == "boss_music_stop") { bossTarget = 0f; return; }

            float now = Time.unscaledTime;
            float last;
            if (lastPlayed.TryGetValue(id, out last) && now - last < IntervalFor(id)) return;

            bool flat = FlatIds.Contains(id);
            float gain = Mathf.Clamp01(volume) * BaseVolumeFor(id) * sfxVolume * masterVolume;
            if (!flat) gain *= RangeFade(position);
            if (gain <= 0.0005f) return;

            AudioClip clip = NextClip(id);
            if (clip == null) return;
            lastPlayed[id] = now;

            AudioSource voice = NextVoice();
            voice.transform.position = position;
            voice.clip = clip;
            voice.spatialBlend = flat ? 0f : 1f;
            voice.volume = Mathf.Clamp01(gain);
            // Tonal stingers stay in tune; everything physical gets a little variation.
            voice.pitch = flat ? 1f : 1f + Random.Range(-pitchJitter, pitchJitter);
            voice.Play();
        }

        static float BaseVolumeFor(string id)
        {
            float v;
            return BaseVolume.TryGetValue(id, out v) ? v : 0.8f;
        }

        static float IntervalFor(string id)
        {
            float v;
            return MinInterval.TryGetValue(id, out v) ? v : DefaultInterval;
        }

        /// <summary>
        /// Logarithmic rolloff never reaches silence on its own, so one-shots are faded out over the last
        /// stretch before maxDistance and skipped entirely beyond it.
        /// </summary>
        float RangeFade(Vector3 position)
        {
            if (listener == null) return 1f;
            float distance = Vector3.Distance(listener.position, position);
            return 1f - Mathf.InverseLerp(maxDistance * 0.7f, maxDistance, distance);
        }

        AudioClip NextClip(string id)
        {
            ClipSet set;
            if (!sets.TryGetValue(id, out set))
            {
                // Misses are cached as null, so an unknown id costs its lookups only once.
                set = LoadSet(id);
                sets[id] = set;
            }
            if (set == null) return null;

            int count = set.clips.Length;
            int pick = 0;
            if (count > 1)
            {
                if (set.last < 0)
                {
                    pick = Random.Range(0, count);
                }
                else
                {
                    // Draw from the others only: never the same variation twice in a row.
                    pick = Random.Range(0, count - 1);
                    if (pick >= set.last) pick++;
                }
            }
            set.last = pick;
            return set.clips[pick];
        }

        static ClipSet LoadSet(string id)
        {
            var found = new List<AudioClip>(MaxVariations + 1);
            AudioClip single = LoadClip(id);
            if (single != null) found.Add(single);
            for (int i = 1; i <= MaxVariations; i++)
            {
                AudioClip variation = LoadClip(id + "_" + i);
                if (variation != null) found.Add(variation);
            }
            if (found.Count == 0) return null;
            return new ClipSet { clips = found.ToArray() };
        }

        static AudioClip LoadClip(string name)
        {
            return Resources.Load<AudioClip>(Folder + name);
        }

        // ------------------------------------------------------------ voices
        void BuildPool()
        {
            int count = Mathf.Max(4, poolSize);
            pool = new AudioSource[count];
            startedAt = new float[count];
            for (int i = 0; i < count; i++)
            {
                var go = new GameObject("Sfx Voice " + i);
                go.transform.SetParent(transform, false);
                var source = go.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.loop = false;
                source.spatialBlend = 1f;
                source.rolloffMode = AudioRolloffMode.Logarithmic;
                source.minDistance = minDistance;
                source.maxDistance = maxDistance;
                source.dopplerLevel = 0f;
                pool[i] = source;
            }
        }

        AudioSource NextVoice()
        {
            int count = pool.Length;
            int chosen = -1;
            for (int i = 0; i < count; i++)
            {
                int k = (cursor + i) % count;
                if (!pool[k].isPlaying) { chosen = k; break; }
            }
            if (chosen < 0)
            {
                // Everything is busy: steal the voice that has been sounding longest.
                chosen = 0;
                for (int i = 1; i < count; i++)
                    if (startedAt[i] < startedAt[chosen]) chosen = i;
                pool[chosen].Stop();
            }
            cursor = (chosen + 1) % count;
            startedAt[chosen] = Time.unscaledTime;
            return pool[chosen];
        }

        AudioSource CreateLoop(string label, int priority)
        {
            var go = new GameObject(label);
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 0f;
            source.priority = priority;
            source.dopplerLevel = 0f;
            source.volume = 0f;
            return source;
        }

        // ------------------------------------------------------------ music and ambience
        void ApplyLoopVolumes()
        {
            // Equal-power between the two pieces so the handover does not dip.
            float angle = bossMix * Mathf.PI * 0.5f;
            exploreMusic.volume = exploreMusicVolume * Mathf.Cos(angle) * masterVolume;
            bossMusic.volume = bossMusicVolume * Mathf.Sin(angle) * masterVolume;
            wind.volume = windVolume * Mathf.Lerp(1f, windIndoorScale, interiorMix) * masterVolume;
            interior.volume = interiorVolume * interiorMix * masterVolume;

            // The boss piece always enters from its first bar; the exploration piece resumes where it left off.
            SetPlaying(bossMusic, ref bossPlaying, bossMix > 0.001f);
            SetPlaying(interior, ref interiorPlaying, interiorMix > 0.001f);

            bool pauseExplore = bossMix >= 0.999f;
            if (exploreStarted && pauseExplore != explorePaused)
            {
                explorePaused = pauseExplore;
                if (pauseExplore) exploreMusic.Pause();
                else exploreMusic.UnPause();
            }
        }

        static void SetPlaying(AudioSource source, ref bool playing, bool wanted)
        {
            if (wanted == playing || source.clip == null) return;
            playing = wanted;
            if (wanted) source.Play();
            else source.Stop();
        }

        // ------------------------------------------------------------ listener
        /// <summary>
        /// 3D sound needs exactly one AudioListener. Use the scene's if there is one; otherwise put one on the
        /// main camera, retrying until a camera exists.
        /// </summary>
        void ResolveListener()
        {
            nextListenerCheck = Time.unscaledTime + ListenerRetrySeconds;
            AudioListener found = FindAnyObjectByType<AudioListener>();
            if (found == null)
            {
                Camera cam = Camera.main;
                if (cam == null) return;
                found = cam.gameObject.AddComponent<AudioListener>();
            }
            listener = found.transform;
        }
    }
}
