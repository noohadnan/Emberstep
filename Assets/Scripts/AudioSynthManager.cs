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
        ElementAudio _elements;

        AudioClip _ambientClip, _ignition, _fireBurst;
        AudioClip _uiClickClip;
        AudioClip _lightSwingClip;
        AudioClip _heavyWindupClip;
        AudioClip _heavySwingClip;
        AudioClip _heavyImpactClip;
        AudioClip _dummyLightClip;
        AudioClip _dummyHeavyClip;
        AudioClip _dodgeRollClip;
        AudioClip _parryClip, _blockClip, _guardBreakClip, _perilClip, _glintClip, _focusClip, _artClip, _healClip, _swapClip, _hurtClip, _deniedClip, _fellClip;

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
            _ignition = FireSound(true);
            _fireBurst = FireSound(false);
            _elements = new ElementAudio(gameObject);
            _uiClickClip = SynthUiClick();
            _lightSwingClip = SynthLightSwing();
            _heavyWindupClip = SynthHeavyWindup();
            _heavySwingClip = SynthHeavySwingWhoosh();
            _heavyImpactClip = SynthHeavyGroundImpact();
            _dummyLightClip = SynthDummyHit(false);
            _dummyHeavyClip = SynthDummyHit(true);
            _dodgeRollClip = SynthDodgeRoll();
            _parryClip = SynthStrike("Parry", 0.62f, 601, new[] { 2310f, 3480f, 5120f, 1160f }, 7f, 0.45f, 60f, 0.985f);
            _blockClip = SynthStrike("Block", 0.24f, 602, new[] { 620f, 1130f, 310f }, 15f, 0.55f, 30f, 0.95f);
            _guardBreakClip = SynthStrike("GuardBreak", 0.80f, 603, new[] { 98f, 415f, 890f, 1720f }, 5f, 0.70f, 9f, 0.72f);
            _perilClip = SynthStrike("Peril", 0.55f, 604, new[] { 392f, 415f, 784f }, 3.5f, 0.05f, 20f, 1.12f);
            _glintClip = SynthStrike("Glint", 0.16f, 605, new[] { 3200f, 4790f }, 12f, 0.04f, 40f, 1.05f);
            _focusClip = SynthStrike("Focus", 0.50f, 606, new[] { 880f, 1320f, 220f }, 4f, 0.25f, 6f, 0.60f);
            _artClip = SynthStrike("Art", 0.60f, 607, new[] { 146f, 293f, 440f }, 4f, 0.55f, 5f, 1.45f);
            _healClip = SynthStrike("Heal", 0.55f, 608, new[] { 523f, 784f, 1046f }, 4.5f, 0.06f, 14f, 1.10f);
            _swapClip = SynthStrike("Swap", 0.20f, 609, new[] { 1480f, 2210f }, 14f, 0.45f, 22f, 1.15f);
            _hurtClip = SynthStrike("Hurt", 0.26f, 610, new[] { 150f, 92f }, 9f, 0.65f, 18f, 0.65f);
            _deniedClip = SynthStrike("Denied", 0.14f, 611, new[] { 196f, 185f }, 9f, 0.08f, 30f, 0.90f);
            _fellClip = SynthStrike("Fell", 1.30f, 612, new[] { 110f, 164f, 220f, 55f }, 3f, 0.25f, 7f, 0.85f);

            _ambientSource.clip = _ambientClip;
            ApplyVolumes();
            _ambientSource.Play();
        }

        void Start()
        {
            if (GameLoop.Instance != null)
            {
                GameLoop.Instance.StateChanged += OnStateChanged;
                GameLoop.Instance.Moment += OnMoment;
                GameLoop.Instance.SandboxReset += _elements.Stop;
            }
        }

        void OnDestroy()
        {
            if (GameLoop.Instance != null)
            {
                GameLoop.Instance.StateChanged -= OnStateChanged;
                GameLoop.Instance.Moment -= OnMoment;
                if (_elements != null) GameLoop.Instance.SandboxReset -= _elements.Stop;
            }
            _elements?.Dispose();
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
            _elements.Pause(_isPaused);
            ApplyVolumes();
        }

        internal void PlayTerrain(ElementAudio.Cue cue, float gain = 1f) => _elements.Play(cue, SfxVolume * gain);
        internal void PlayLightning(int beat, bool dash)
        {
            // Discharge cracks on release and rolls out on its last pulse. Stormstep gets
            // a full thunderclap even if the player only presses R once.
            if (dash)
            {
                if (beat == 8) _elements.Play(ElementAudio.Cue.Thunder, SfxVolume * .86f, .84f);
                else if (beat == 1) _elements.Play(ElementAudio.Cue.Thunder, SfxVolume * .78f);
                else if (beat == 4 || beat == 6) _elements.Play(ElementAudio.Cue.Bolt, SfxVolume * .36f, 1.12f);
                else _elements.Play(ElementAudio.Cue.Arc, SfxVolume * .47f, 1.48f - beat * .055f);
            }
            else if (beat == 1) _elements.Play(ElementAudio.Cue.Bolt, SfxVolume * .71f, .94f);
            else if (beat == 5 && !_elements.ThunderPlaying)
                _elements.Play(ElementAudio.Cue.Thunder, SfxVolume * .65f, 1.08f);
            else _elements.Play(ElementAudio.Cue.Arc, SfxVolume * .39f);
        }

        internal void PlayIce() => PlayTerrain(ElementAudio.Cue.Ice, .72f);

        public void PlayDrawRing() => PlayClip(_glintClip, .48f, .72f, .83f);
        public void PlayFireBurst() => PlayClip(_fireBurst, 0.95f, 0.97f, 1.03f);
        public void PlayLightSwing() => PlayClip(_lightSwingClip, 0.85f, 0.94f, 1.08f);
        public void PlayHeavyWindup() => PlayClip(_heavyWindupClip, 0.55f, 0.96f, 1.03f);
        public void PlayHeavySwingWhoosh() => PlayClip(_heavySwingClip, 0.95f, 0.94f, 1.02f);
        public void PlayHeavyGroundImpact() => PlayClip(_heavyImpactClip, 1.0f, 0.95f, 1.03f);
        public void PlayBodyImpact(bool heavy) => PlayClip(_hurtClip, heavy ? 0.95f : 0.65f, heavy ? 0.78f : 0.98f, heavy ? 0.88f : 1.15f);
        public void PlaySurfaceImpact(bool wood) => PlayClip(wood ? _dummyLightClip : _blockClip, 0.56f, 0.84f, 1.12f);
        public void PlayDummyImpact(bool heavy) => PlayClip(heavy ? _dummyHeavyClip : _dummyLightClip, heavy ? 0.95f : 0.78f, 0.93f, 1.07f);
        public void PlayDodgeRoll() => PlayClip(_dodgeRollClip, 0.65f, 0.94f, 1.08f);
        public void PlayUiClick() => PlayClip(_uiClickClip, 0.75f, 0.97f, 1.04f);

        void OnMoment(CombatMoment moment, Vector3 pos)
        {
            switch (moment)
            {
                case CombatMoment.Tidefall: PlayTerrain(ElementAudio.Cue.Swell, .74f); break;
                case CombatMoment.Faultline: PlayTerrain(ElementAudio.Cue.Split, .84f); break;
                case CombatMoment.Sunfall: PlayClip(_ignition, 0.72f, 1f, 1f); break;
                case CombatMoment.Parry: PlayClip(_parryClip, 1.0f, 0.97f, 1.05f); break;
                case CombatMoment.Block: PlayClip(_blockClip, 0.75f, 0.92f, 1.06f); break;
                case CombatMoment.GuardBreak: PlayClip(_guardBreakClip, 1.0f, 0.97f, 1.03f); break;
                case CombatMoment.Peril: PlayClip(_perilClip, 0.85f, 1f, 1f); break;
                case CombatMoment.Glint: PlayClip(_glintClip, 0.40f, 0.98f, 1.02f); break;
                case CombatMoment.PerfectDodge: PlayClip(_focusClip, 0.80f, 1f, 1f); break;
                case CombatMoment.Art: case CombatMoment.Finisher: PlayClip(_artClip, 0.95f, 0.98f, 1.02f); break;
                case CombatMoment.Heal: PlayClip(_healClip, 0.80f, 1f, 1f); break;
                case CombatMoment.Swap: PlayClip(_swapClip, 0.65f, 0.97f, 1.04f); break;
                case CombatMoment.Hurt: PlayClip(_hurtClip, 0.95f, 0.93f, 1.06f); break;
                case CombatMoment.Denied: PlayClip(_deniedClip, 0.55f, 1f, 1f); break;
                case CombatMoment.HeroFell: case CombatMoment.DuelistFell: PlayClip(_fellClip, 1.0f, 1f, 1f); break;
            }
        }

        // Ringing partials over a noise transient; bend is the pitch ratio reached by the end of the sound
        static AudioClip SynthStrike(string name, float dur, int seed, float[] partials, float ringDecay, float noise, float noiseDecay, float bend)
        {
            const int rate = 44100;
            int n = Mathf.RoundToInt(rate * dur);
            float[] data = new float[n];
            var phase = new float[partials.Length];
            var rng = new System.Random(seed);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n, tone = 0f;
                for (int k = 0; k < partials.Length; k++)
                {
                    phase[k] += 2f * Mathf.PI * partials[k] * Mathf.Lerp(1f, bend, t) / rate;
                    tone += Mathf.Sin(phase[k]) * Mathf.Exp(-t * ringDecay * (1f + 0.35f * k)) / (1f + 0.6f * k);
                }
                lp = lp * 0.5f + (float)(rng.NextDouble() * 2.0 - 1.0) * 0.5f;
                data[i] = (float)System.Math.Tanh((tone * 0.42f + lp * noise * Mathf.Exp(-t * noiseDecay)) * 1.3f) * 0.85f * Fade(i, n, rate);
            }
            return MakeClip("Synth_" + name, data, rate);
        }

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
        // A narrowing intake of air and the low pressure wave of a fireball breaking apart.
        internal void PlayElement(Element element)
        {
            switch (element)
            {
                case Element.Lightning: PlayTerrain(ElementAudio.Cue.Charge, .65f); break;
                case Element.Water: PlayTerrain(ElementAudio.Cue.Lash); break;
                case Element.Earth: PlayTerrain(ElementAudio.Cue.Wall, .86f); break;
                default: PlayFireBurst(); break;
            }
        }

        static AudioClip FireSound(bool charge)
        {
            const int rate = 44100;
            var data = new float[charge ? 21200 : 57000];
            var random = new System.Random(charge ? 724 : 725);
            float bass = 0f, flame = 0f, phase = 0f, crackle = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / data.Length;
                float air = (float)random.NextDouble() * 2f - 1f;
                bass += (air - bass) * 0.019f;
                flame += (air - flame) * (charge ? 0.035f + 0.12f * t : 0.15f);
                phase += (2f * Mathf.PI / rate) * (charge ? 44f + 130f * t * t : 38f + 105f * Mathf.Exp(-t * 25f));
                if (random.NextDouble() < 0.0015) crackle = 0.58f;
                crackle *= 0.978f;
                float wave = charge ? (bass * 3f + flame + 0.16f * Mathf.Sin(phase)) * t * t
                    : 0.84f * Mathf.Sin(phase) * Mathf.Exp(-t * 10f) + (3.8f * bass + 0.7f * flame + air * crackle) * Mathf.Exp(-t * 3.5f);
                data[i] = (float)System.Math.Tanh(wave) * Fade(i, data.Length, rate);
            }
            return MakeClip(charge ? "Ignition" : "FireBurst", data, rate);
        }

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
