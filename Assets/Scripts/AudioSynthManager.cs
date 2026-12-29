using UnityEngine;

namespace Emberstep
{
    /// <summary>
    /// Synthesized audio floor for greatsword combat sandbox (AudioClip.Create with 5 ms fade envelopes):
    /// light metallic slash, heavy circular wind-up & whoosh, deep sub-bass + anvil heavy ground impact,
    /// dummy thwack/crunch, dodge roll cloth whoosh, ambient courtyard breeze, and UI click.
    /// </summary>
    public class AudioSynthManager : MonoBehaviour
    {
        public static AudioSynthManager Instance { get; private set; }

        public static float MusicVolume { get; private set; } = 0.72f;
        public static float SfxVolume { get; private set; } = 0.88f;

        const float AmbientBaseGain = 0.20f;
        const float PauseDuckLinear = 0.5012f; // -6 dB

        AudioSource _ambientSource;
        AudioSource _sfxSource;

        AudioClip _ambientClip;
        AudioClip _uiClickClip;
        AudioClip _lightSwingClip;
        AudioClip _heavyWindupClip;
        AudioClip _heavySwingClip;
        AudioClip _heavyImpactClip;
        AudioClip _dummyLightClip;
        AudioClip _dummyHeavyClip;
        AudioClip _dodgeRollClip;

        bool _isPaused;

        public AudioSource AmbientSource => _ambientSource;
        public AudioSource SfxSource => _sfxSource;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            _ambientSource = gameObject.AddComponent<AudioSource>();
            _ambientSource.loop = true;
            _ambientSource.spatialBlend = 0f;
            _ambientSource.playOnAwake = false;

            _sfxSource = gameObject.AddComponent<AudioSource>();
            _sfxSource.loop = false;
            _sfxSource.spatialBlend = 0f;
            _sfxSource.playOnAwake = false;

            _ambientClip = SynthCourtyardAmbient();
            _uiClickClip = SynthUiClick();
            _lightSwingClip = SynthLightSwing();
            _heavyWindupClip = SynthHeavyWindup();
            _heavySwingClip = SynthHeavySwingWhoosh();
            _heavyImpactClip = SynthHeavyGroundImpact();
            _dummyLightClip = SynthDummyHit(false);
            _dummyHeavyClip = SynthDummyHit(true);
            _dodgeRollClip = SynthDodgeRoll();

            _ambientSource.clip = _ambientClip;
            ApplyVolumes();
            _ambientSource.Play();
        }

        void Start()
        {
            if (GameLoop.Instance != null)
                GameLoop.Instance.StateChanged += OnStateChanged;
        }

        void OnDestroy()
        {
            if (GameLoop.Instance != null)
                GameLoop.Instance.StateChanged -= OnStateChanged;
            if (Instance == this) Instance = null;
        }

        public static void SetMusicVolume(float normalized)
        {
            MusicVolume = Mathf.Clamp01(normalized);
            Instance?.ApplyVolumes();
        }

        public static void SetSfxVolume(float normalized)
        {
            SfxVolume = Mathf.Clamp01(normalized);
            Instance?.ApplyVolumes();
        }

        void ApplyVolumes()
        {
            float duck = _isPaused ? PauseDuckLinear : 1f;
            if (_ambientSource != null) _ambientSource.volume = AmbientBaseGain * MusicVolume * duck;
            if (_sfxSource != null) _sfxSource.volume = SfxVolume;
        }

        void OnStateChanged(RunState state)
        {
            _isPaused = state == RunState.Paused;
            ApplyVolumes();
        }

        public void PlayLightSwing() => PlayClip(_lightSwingClip, 0.85f, 0.94f, 1.08f);
        public void PlayHeavyWindup() => PlayClip(_heavyWindupClip, 0.55f, 0.96f, 1.03f);
        public void PlayHeavySwingWhoosh() => PlayClip(_heavySwingClip, 0.95f, 0.94f, 1.02f);
        public void PlayHeavyGroundImpact() => PlayClip(_heavyImpactClip, 1.0f, 0.95f, 1.03f);
        public void PlayDummyImpact(bool heavy) => PlayClip(heavy ? _dummyHeavyClip : _dummyLightClip, heavy ? 0.95f : 0.78f, 0.93f, 1.07f);
        public void PlayDodgeRoll() => PlayClip(_dodgeRollClip, 0.65f, 0.94f, 1.08f);
        public void PlayUiClick() => PlayClip(_uiClickClip, 0.75f, 0.97f, 1.04f);

        void PlayClip(AudioClip clip, float gain, float pitchMin, float pitchMax)
        {
            if (_sfxSource == null || clip == null) return;
            _sfxSource.pitch = Random.Range(pitchMin, pitchMax);
            _sfxSource.PlayOneShot(clip, SfxVolume * gain);
        }

        // Crisp steel-sliced air whoosh + high metallic edge shimmer
        static AudioClip SynthLightSwing()
        {
            const int rate = 44100;
            const float dur = 0.19f;
            int n = Mathf.RoundToInt(rate * dur);
            float[] data = new float[n];
            var rng = new System.Random(101);
            float lp = 0f, hp = 0f, phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                float alpha = Mathf.Lerp(0.18f, 0.45f, Mathf.Sin(t * Mathf.PI));
                lp = lp + alpha * (white - lp);
                hp = lp - hp * 0.65f;
                float airEnv = Mathf.Sin(t * Mathf.PI) * Mathf.Exp(-t * 2.2f);
                float ringFreq = Mathf.Lerp(1480f, 920f, t);
                phase += 2f * Mathf.PI * ringFreq / rate;
                float ring = Mathf.Sin(phase) * Mathf.Exp(-t * 9f) * 0.22f;
                data[i] = Mathf.Clamp((hp * airEnv * 0.75f + ring) * Fade(i, n, rate), -1f, 1f);
            }
            return MakeClip("Synth_LightSwing", data, rate);
        }

        // Heavy slab lifted behind the back
        static AudioClip SynthHeavyWindup()
        {
            const int rate = 44100;
            const float dur = 0.22f;
            int n = Mathf.RoundToInt(rate * dur);
            float[] data = new float[n];
            var rng = new System.Random(202);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.90f + white * 0.10f;
                float rise = t * t;
                data[i] = Mathf.Clamp(lp * rise * 0.65f * Fade(i, n, rate), -1f, 1f);
            }
            return MakeClip("Synth_HeavyWindup", data, rate);
        }

        // Wide circular overhead air-tear roar
        static AudioClip SynthHeavySwingWhoosh()
        {
            const int rate = 44100;
            const float dur = 0.28f;
            int n = Mathf.RoundToInt(rate * dur);
            float[] data = new float[n];
            var rng = new System.Random(303);
            float lp = 0f, phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.78f + white * 0.22f;
                float freq = Mathf.Lerp(260f, 95f, t);
                phase += 2f * Mathf.PI * freq / rate;
                float roar = Mathf.Sin(phase) * 0.35f + lp * 0.9f;
                float env = Mathf.Sin(t * Mathf.PI);
                data[i] = Mathf.Clamp(roar * env * 0.85f * Fade(i, n, rate), -1f, 1f);
            }
            return MakeClip("Synth_HeavyWhoosh", data, rate);
        }

        // DEEP heavy greatsword ground slam: sub-bass drop + heavy iron anvil clang + stone crack crunch
        static AudioClip SynthHeavyGroundImpact()
        {
            const int rate = 44100;
            const float dur = 0.58f;
            int n = Mathf.RoundToInt(rate * dur);
            float[] data = new float[n];
            var rng = new System.Random(404);
            float subPhase = 0f, clang1 = 0f, clang2 = 0f, lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                // Deep sub-bass body punch (118 Hz -> 34 Hz)
                float subFreq = Mathf.Lerp(118f, 34f, Mathf.Pow(t, 0.35f));
                subPhase += 2f * Mathf.PI * subFreq / rate;
                float sub = Mathf.Sin(subPhase) * Mathf.Exp(-t * 4.8f) * 0.88f;

                // Heavy iron Dragonslayer resonant metallic clang
                clang1 += 2f * Mathf.PI * 310f / rate;
                clang2 += 2f * Mathf.PI * 742f / rate;
                float metal = (Mathf.Sin(clang1) * 0.30f + Mathf.Sin(clang2) * 0.16f) * Mathf.Exp(-t * 6.5f);

                // Initial stone-crack transient crunch
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.65f + white * 0.35f;
                float crunch = lp * Mathf.Exp(-t * 22f) * 0.85f;

                // Soft saturation so the impact feels huge without harsh clipping
                float mixed = (sub + metal + crunch) * Fade(i, n, rate);
                data[i] = Mathf.Clamp((float)System.Math.Tanh(mixed * 1.45), -1f, 1f);
            }
            return MakeClip("Synth_HeavyImpact", data, rate);
        }

        static AudioClip SynthDummyHit(bool heavy)
        {
            const int rate = 44100;
            float dur = heavy ? 0.34f : 0.14f;
            int n = Mathf.RoundToInt(rate * dur);
            float[] data = new float[n];
            var rng = new System.Random(heavy ? 505 : 506);
            float phase = 0f, lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                float f = heavy ? Mathf.Lerp(190f, 52f, t) : Mathf.Lerp(320f, 140f, t);
                phase += 2f * Mathf.PI * f / rate;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.7f + white * 0.3f;
                float body = Mathf.Sin(phase) * Mathf.Exp(-t * (heavy ? 6f : 12f)) * (heavy ? 0.78f : 0.55f);
                float straw = lp * Mathf.Exp(-t * (heavy ? 14f : 24f)) * 0.5f;
                data[i] = Mathf.Clamp((body + straw) * Fade(i, n, rate), -1f, 1f);
            }
            return MakeClip(heavy ? "Synth_DummyHeavy" : "Synth_DummyLight", data, rate);
        }

        static AudioClip SynthDodgeRoll()
        {
            const int rate = 44100;
            const float dur = 0.22f;
            int n = Mathf.RoundToInt(rate * dur);
            float[] data = new float[n];
            var rng = new System.Random(606);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.82f + white * 0.18f;
                float env = Mathf.Sin(t * Mathf.PI) * 0.6f;
                data[i] = Mathf.Clamp(lp * env * Fade(i, n, rate), -1f, 1f);
            }
            return MakeClip("Synth_DodgeRoll", data, rate);
        }

        static AudioClip SynthCourtyardAmbient()
        {
            const int rate = 22050;
            const float dur = 7.0f;
            int n = Mathf.RoundToInt(rate * dur);
            float[] data = new float[n];
            var rng = new System.Random(707);
            float brown = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                brown = Mathf.Clamp(brown * 0.965f + white * 0.035f, -1f, 1f);
                float breeze = brown * (0.45f + 0.2f * Mathf.Sin(2f * Mathf.PI * t));
                float chime = Mathf.Sin(2f * Mathf.PI * 528f * (i / (float)rate)) * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Mathf.PI * t)), 6f) * 0.04f;
                data[i] = Mathf.Clamp((breeze + chime) * Fade(i, n, rate), -1f, 1f);
            }
            return MakeClip("Synth_CourtyardAmbient", data, rate);
        }

        static AudioClip SynthUiClick()
        {
            const int rate = 44100;
            const float dur = 0.022f;
            int n = Mathf.RoundToInt(rate * dur);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                float s = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(780f, 360f, t) * (i / (float)rate));
                data[i] = s * (1f - t) * 0.45f * Fade(i, n, rate);
            }
            return MakeClip("Synth_UiClick", data, rate);
        }

        static float Fade(int sample, int total, int rate)
        {
            int f = Mathf.Max(1, Mathf.RoundToInt(rate * 0.005f));
            return Mathf.Min(Mathf.Clamp01(sample / (float)f), Mathf.Clamp01((total - 1 - sample) / (float)f));
        }

        static AudioClip MakeClip(string name, float[] data, int rate)
        {
            var clip = AudioClip.Create(name, data.Length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
