using UnityEngine;

namespace Emberstep
{
    /// <summary>Vocal sounds a demon can make during a night siege.</summary>
    public enum DemonCry { Rise, Growl, Attack, Hurt, Death, Howl }

    /// <summary>
    /// Procedural sound engine for the seven-night siege.
    /// Generates a quiet castle-town night wind/drone, layered taiko combat pulses, a conch horn,
    /// a bronze temple bell, and throaty demon cries with three variations each, spread across frames
    /// to avoid stalls. Follows AudioSynthManager volumes and ducks ambience while paused.
    /// </summary>
    public class SiegeAudio : MonoBehaviour
    {
        public static SiegeAudio Instance { get; private set; }

        const int CryKinds = 6;
        const int VariationsPerCry = 3;
        const int PoolSize = 12;
        const int MaxSimultaneousPerCry = 2;
        const float CryWindowSeconds = 0.12f;
        const float PauseDuckLinear = 0.5012f; // matches AudioSynthManager (-6 dB)
        const float WindDroneGain = 0.34f;
        const float TaikoSlowGain = 0.42f;
        const float TaikoFastGain = 0.36f;

        struct CrySlot
        {
            public AudioSource source;
            public float startTime;
            public float baseGain;
        }

        AudioSource _windDroneSource;
        AudioSource _taikoSlowSource;
        AudioSource _taikoFastSource;
        AudioSource _cueSource;
        CrySlot[] _cryPool;

        AudioClip _windDroneClip;
        AudioClip _taikoSlowClip;
        AudioClip _taikoFastClip;
        AudioClip _hornClip;
        AudioClip _bellClip;
        AudioClip[,] _cryClips;
        int[] _lastVariant;
        float[,] _recentStarts;

        float _targetNight;
        float _night;
        float _targetIntensity;
        float _intensity;
        int _synthStep;
        uint _rng = 0xA341316Cu;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Instance = null;
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;

            _cryClips = new AudioClip[CryKinds, VariationsPerCry];
            _lastVariant = new int[CryKinds];
            for (int i = 0; i < CryKinds; i++) _lastVariant[i] = -1;
            _recentStarts = new float[CryKinds, MaxSimultaneousPerCry];
            for (int k = 0; k < CryKinds; k++)
            {
                for (int s = 0; s < MaxSimultaneousPerCry; s++) _recentStarts[k, s] = -10f;
            }

            _windDroneSource = Create2DSource(true);
            _taikoSlowSource = Create2DSource(true);
            _taikoFastSource = Create2DSource(true);
            _cueSource = Create2DSource(false);

            _cryPool = new CrySlot[PoolSize];
            for (int i = 0; i < PoolSize; i++)
            {
                var go = new GameObject("SiegeCry_" + i);
                go.transform.SetParent(transform, false);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = false;
                src.spatialBlend = 1f;
                src.rolloffMode = AudioRolloffMode.Logarithmic;
                src.minDistance = 4f;
                src.maxDistance = 55f;
                src.dopplerLevel = 0f;
                _cryPool[i] = new CrySlot { source = src, startTime = -10f, baseGain = 0f };
            }

            ApplyVolumes();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            BuildNextClip();

            float dt = Time.unscaledDeltaTime;
            float blend = 1f - Mathf.Exp(-3.5f * dt);
            _night = Mathf.Lerp(_night, _targetNight, blend);
            _intensity = Mathf.Lerp(_intensity, _targetIntensity, blend);
            if (_targetNight == 0f && _night < 0.001f) _night = 0f;
            if (_targetIntensity == 0f && _intensity < 0.001f) _intensity = 0f;

            ApplyVolumes();
        }

        /// <summary>Sets night ambience level (0 = day and silent, 1 = full night).</summary>
        public void SetNight(float amount)
        {
            _targetNight = Mathf.Clamp01(amount);
            if (_targetNight == 0f && _night < 0.005f) _night = 0f;
            ApplyVolumes();
        }

        /// <summary>Sets combat intensity for the taiko pulse (0 = calm, 1 = desperate fight).</summary>
        public void SetIntensity(float amount)
        {
            _targetIntensity = Mathf.Clamp01(amount);
            ApplyVolumes();
        }

        /// <summary>Plays a distant conch shell horn (horagai).</summary>
        public void PlayNightHorn()
        {
            if (_hornClip == null) _hornClip = SynthNightHorn();
            if (_cueSource == null) return;
            _cueSource.pitch = 1f;
            _cueSource.PlayOneShot(_hornClip, AudioSynthManager.SfxVolume * 0.9f);
        }

        /// <summary>Plays a large bronze temple bell (bonsho) with a long decay.</summary>
        public void PlayDawnBell()
        {
            if (_bellClip == null) _bellClip = SynthDawnBell();
            if (_cueSource == null) return;
            _cueSource.pitch = 1f;
            _cueSource.PlayOneShot(_bellClip, AudioSynthManager.SfxVolume * 0.95f);
        }

        /// <summary>Plays a 3D demon cry from the fixed 12-source pool. Larger size makes it deeper.</summary>
        public void PlayCry(DemonCry cry, Vector3 position, float size = 1f)
        {
            int kind = (int)cry;
            if ((uint)kind >= CryKinds || _cryPool == null) return;

            float now = Time.unscaledTime;
            int openSlot = -1;
            for (int s = 0; s < MaxSimultaneousPerCry; s++)
            {
                if (now - _recentStarts[kind, s] >= CryWindowSeconds)
                {
                    openSlot = s;
                    break;
                }
            }
            if (openSlot < 0) return;

            int variant = PickVariant(cry, kind);
            AudioClip clip = EnsureCryClip(cry, variant);
            if (clip == null) return;

            float gain = GetCryGain(cry);
            int poolIdx = AcquirePoolSlot(now);
            CrySlot slot = _cryPool[poolIdx];
            AudioSource src = slot.source;
            if (src == null) return;

            float clampedSize = Mathf.Clamp(size, 0.4f, 3f);
            float basePitch = Mathf.Pow(1f / clampedSize, 0.55f);
            float jitter = 0.95f + NextFloat() * 0.10f;

            src.Stop();
            src.transform.position = position;
            src.clip = clip;
            src.pitch = Mathf.Clamp(basePitch * jitter, 0.45f, 1.65f);
            src.volume = AudioSynthManager.SfxVolume * gain;
            src.Play();

            slot.startTime = now;
            slot.baseGain = gain;
            _cryPool[poolIdx] = slot;
            _recentStarts[kind, openSlot] = now;
        }

        AudioSource Create2DSource(bool loop)
        {
            var src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = loop;
            src.spatialBlend = 0f;
            src.volume = 0f;
            return src;
        }

        void BuildNextClip()
        {
            // One clip per frame so startup never stalls.
            if (_synthStep == 0)
            {
                if (_windDroneClip == null) _windDroneClip = SynthNightWindAndDrone();
                AssignLoop(_windDroneSource, _windDroneClip);
            }
            else if (_synthStep == 1)
            {
                if (_taikoSlowClip == null) _taikoSlowClip = SynthTaikoSlow();
                AssignLoop(_taikoSlowSource, _taikoSlowClip);
            }
            else if (_synthStep == 2)
            {
                if (_taikoFastClip == null) _taikoFastClip = SynthTaikoFast();
                AssignLoop(_taikoFastSource, _taikoFastClip);
            }
            else if (_synthStep == 3)
            {
                if (_hornClip == null) _hornClip = SynthNightHorn();
            }
            else if (_synthStep == 4)
            {
                if (_bellClip == null) _bellClip = SynthDawnBell();
            }
            else
            {
                int cryIndex = _synthStep - 5;
                int totalCries = CryKinds * VariationsPerCry;
                if (cryIndex >= totalCries) return;
                int kind = cryIndex / VariationsPerCry;
                int variant = cryIndex % VariationsPerCry;
                EnsureCryClip((DemonCry)kind, variant);
            }

            _synthStep++;
        }

        void AssignLoop(AudioSource src, AudioClip clip)
        {
            if (src == null || clip == null) return;
            src.clip = clip;
            if (!src.isPlaying) src.Play();
        }

        void ApplyVolumes()
        {
            bool paused = (GameLoop.Instance != null && GameLoop.Instance.State == RunState.Paused)
                          || Time.timeScale <= 0.0001f;
            float duck = paused ? PauseDuckLinear : 1f;
            float musicVol = AudioSynthManager.MusicVolume;
            float sfxVol = AudioSynthManager.SfxVolume;

            float slowLayer = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.55f, _intensity));
            float fastLayer = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 1.0f, _intensity));

            if (_windDroneSource != null)
            {
                _windDroneSource.volume = _night * WindDroneGain * musicVol * duck;
            }
            if (_taikoSlowSource != null)
            {
                _taikoSlowSource.volume = _night * slowLayer * TaikoSlowGain * musicVol * duck;
            }
            if (_taikoFastSource != null)
            {
                _taikoFastSource.volume = _night * fastLayer * TaikoFastGain * musicVol * duck;
            }
            if (_cueSource != null)
            {
                _cueSource.volume = sfxVol;
            }
            if (_cryPool != null)
            {
                for (int i = 0; i < _cryPool.Length; i++)
                {
                    if (_cryPool[i].source != null && _cryPool[i].source.isPlaying)
                    {
                        _cryPool[i].source.volume = sfxVol * _cryPool[i].baseGain;
                    }
                }
            }
        }

        int PickVariant(DemonCry cry, int kind)
        {
            int last = _lastVariant[kind];
            int pick = (int)(NextFloat() * VariationsPerCry) % VariationsPerCry;
            if (pick == last) pick = (pick + 1) % VariationsPerCry;
            _lastVariant[kind] = pick;
            return pick;
        }

        AudioClip EnsureCryClip(DemonCry cry, int variant)
        {
            int kind = (int)cry;
            AudioClip clip = _cryClips[kind, variant];
            if (clip == null)
            {
                clip = SynthDemonCry(cry, variant);
                _cryClips[kind, variant] = clip;
            }
            return clip;
        }

        int AcquirePoolSlot(float now)
        {
            for (int i = 0; i < _cryPool.Length; i++)
            {
                if (_cryPool[i].source != null && !_cryPool[i].source.isPlaying) return i;
            }

            Vector3 ear = Camera.main != null ? Camera.main.transform.position : transform.position;
            int best = 0;
            float worstScore = float.PositiveInfinity;
            float oldest = float.PositiveInfinity;

            for (int i = 0; i < _cryPool.Length; i++)
            {
                CrySlot slot = _cryPool[i];
                float dist = Vector3.Distance(ear, slot.source.transform.position);
                float score = slot.baseGain / Mathf.Max(1f, dist);
                if (score < worstScore - 0.0001f || (Mathf.Abs(score - worstScore) <= 0.0001f && slot.startTime < oldest))
                {
                    worstScore = score;
                    oldest = slot.startTime;
                    best = i;
                }
            }

            return best;
        }

        static float GetCryGain(DemonCry cry)
        {
            switch (cry)
            {
                case DemonCry.Rise: return 0.80f;
                case DemonCry.Growl: return 0.65f;
                case DemonCry.Attack: return 0.85f;
                case DemonCry.Hurt: return 0.72f;
                case DemonCry.Death: return 0.90f;
                case DemonCry.Howl: return 0.88f;
                default: return 0.75f;
            }
        }

        // Low cold castle-town wind and haunting drone with equal-power loop seam crossfade.
        static AudioClip SynthNightWindAndDrone()
        {
            const int rate = 22050;
            const float dur = 4.0f;
            const float fadeSec = 0.45f;
            int n = Mathf.RoundToInt(rate * dur);
            int fadeN = Mathf.RoundToInt(rate * fadeSec);
            int rawN = n + fadeN;
            float[] raw = new float[rawN];
            var rng = new System.Random(8101);

            float lp1 = 0f, lp2 = 0f, bp = 0f;
            float p1 = 0f, p2 = 0f, p3 = 0f;

            // Integer cycles over 4.0 s keep tonal components continuous across the loop boundary.
            const float fRoot = 55f;   // A1 (220 cycles)
            const float fFifth = 82.5f; // E2 (330 cycles)
            const float fAir = 165f;   // E3 (660 cycles)

            for (int i = 0; i < rawN; i++)
            {
                float t = i / (float)rate;
                float gust = 0.58f + 0.27f * Mathf.Sin(2f * Mathf.PI * 0.25f * t)
                                   + 0.15f * Mathf.Sin(2f * Mathf.PI * 0.50f * t + 1.1f);

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp1 = lp1 + (0.045f + 0.03f * gust) * (white - lp1);
                lp2 = lp2 + 0.018f * (white - lp2);
                bp = bp * 0.94f + (lp1 - lp2) * 0.35f;
                float wind = (lp2 * 1.1f + bp * 0.95f) * gust;

                p1 += 2f * Mathf.PI * fRoot / rate;
                p2 += 2f * Mathf.PI * fFifth / rate;
                p3 += 2f * Mathf.PI * fAir / rate;
                float sway = 0.85f + 0.15f * Mathf.Sin(2f * Mathf.PI * 0.25f * t + 0.4f);
                float drone = (Mathf.Sin(p1) * 0.34f + Mathf.Sin(p2) * 0.20f + Mathf.Sin(p3) * 0.06f) * sway;

                raw[i] = Mathf.Clamp((float)System.Math.Tanh((wind * 0.85f + drone * 0.65f) * 1.1f), -1f, 1f);
            }

            return BuildSeamlessLoop("Siege_NightWindDrone", raw, n, fadeN, rate);
        }

        // Slow, heavy odaiko pulse (4 s seamless loop).
        static AudioClip SynthTaikoSlow()
        {
            const int rate = 22050;
            const float dur = 4.0f;
            const float fadeSec = 0.25f;
            int n = Mathf.RoundToInt(rate * dur);
            int fadeN = Mathf.RoundToInt(rate * fadeSec);
            float[] buf = new float[n + fadeN];

            AddTaikoHit(buf, rate, 0.00f, 1.00f, 82f, 44f, 4.2f, 9101);
            AddTaikoHit(buf, rate, 0.36f, 0.42f, 90f, 50f, 5.4f, 9102);
            AddTaikoHit(buf, rate, 2.00f, 0.92f, 78f, 43f, 4.4f, 9103);
            AddTaikoHit(buf, rate, 2.38f, 0.38f, 88f, 49f, 5.6f, 9104);

            for (int i = 0; i < buf.Length; i++)
            {
                buf[i] = Mathf.Clamp((float)System.Math.Tanh(buf[i] * 1.25f), -1f, 1f);
            }
            return BuildSeamlessLoop("Siege_TaikoSlow", buf, n, fadeN, rate);
        }

        // Faster double-time taiko and wooden rim accents for desperate fights (4 s seamless loop).
        static AudioClip SynthTaikoFast()
        {
            const int rate = 22050;
            const float dur = 4.0f;
            const float fadeSec = 0.20f;
            int n = Mathf.RoundToInt(rate * dur);
            int fadeN = Mathf.RoundToInt(rate * fadeSec);
            float[] buf = new float[n + fadeN];

            float[] times = { 0.00f, 0.50f, 0.75f, 1.00f, 1.50f, 1.83f, 2.00f, 2.50f, 2.75f, 3.00f, 3.50f, 3.75f };
            float[] amps =  { 0.72f, 0.56f, 0.42f, 0.68f, 0.58f, 0.38f, 0.78f, 0.55f, 0.46f, 0.70f, 0.62f, 0.45f };
            for (int i = 0; i < times.Length; i++)
            {
                AddTaikoHit(buf, rate, times[i], amps[i], 112f, 58f, 7.2f, 9200 + i);
            }

            float[] rims = { 0.25f, 1.25f, 2.25f, 3.25f };
            for (int i = 0; i < rims.Length; i++)
            {
                AddWoodRim(buf, rate, rims[i], 0.32f, 9300 + i);
            }

            for (int i = 0; i < buf.Length; i++)
            {
                buf[i] = Mathf.Clamp((float)System.Math.Tanh(buf[i] * 1.2f), -1f, 1f);
            }
            return BuildSeamlessLoop("Siege_TaikoFast", buf, n, fadeN, rate);
        }

        static void AddTaikoHit(float[] buf, int rate, float startSec, float amp, float startHz, float endHz, float decay, int seed)
        {
            int start = Mathf.RoundToInt(startSec * rate);
            int len = Mathf.RoundToInt(0.9f * rate);
            var rng = new System.Random(seed);
            float phase = 0f, bodyPhase = 0f, lp = 0f;

            for (int i = 0; i < len && start + i < buf.Length; i++)
            {
                float t = i / (float)rate;
                float pitch = Mathf.Lerp(startHz, endHz, 1f - Mathf.Exp(-t * 14f));
                phase += 2f * Mathf.PI * pitch / rate;
                bodyPhase += 2f * Mathf.PI * (endHz * 2.02f) / rate;

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.72f + white * 0.28f;

                float attack = Mathf.Clamp01(t / 0.004f);
                float skin = Mathf.Sin(phase) * Mathf.Exp(-t * decay);
                float body = Mathf.Sin(bodyPhase) * 0.28f * Mathf.Exp(-t * (decay * 1.9f));
                float beater = lp * 0.55f * Mathf.Exp(-t * 58f);

                buf[start + i] += (skin + body + beater) * attack * amp * 0.75f;
            }
        }

        static void AddWoodRim(float[] buf, int rate, float startSec, float amp, int seed)
        {
            int start = Mathf.RoundToInt(startSec * rate);
            int len = Mathf.RoundToInt(0.14f * rate);
            var rng = new System.Random(seed);
            float p1 = 0f, p2 = 0f, lp = 0f;

            for (int i = 0; i < len && start + i < buf.Length; i++)
            {
                float t = i / (float)rate;
                p1 += 2f * Mathf.PI * 690f / rate;
                p2 += 2f * Mathf.PI * 1210f / rate;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.5f + white * 0.5f;
                float env = Mathf.Exp(-t * 42f);
                buf[start + i] += (Mathf.Sin(p1) * 0.55f + Mathf.Sin(p2) * 0.30f + lp * 0.35f) * env * amp;
            }
        }

        // Distant conch shell horn (horagai): breathy harmonic brass tone with upward scoop and valley echo.
        static AudioClip SynthNightHorn()
        {
            const int rate = 44100;
            const float dur = 3.2f;
            int n = Mathf.RoundToInt(rate * dur);
            float[] data = new float[n];
            var rng = new System.Random(8201);
            float phase = 0f, lp = 0f, breathLp = 0f;
            int echoDelay = Mathf.RoundToInt(0.42f * rate);

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float norm = i / (float)n;

                float attack = Mathf.Clamp01(t / 0.22f);
                float body = t < 2.15f ? 1f : Mathf.Exp(-(t - 2.15f) * 3.8f);
                float env = attack * body;

                // Characteristic conch scoop upward into a held note, then a faint drop.
                float scoop = Mathf.Lerp(0.84f, 1.0f, 1f - Mathf.Exp(-t * 5.2f));
                float vib = 1f + 0.008f * Mathf.Sin(2f * Mathf.PI * 4.2f * t) * Mathf.Clamp01(t * 2f);
                float tailDrop = t > 2.2f ? Mathf.Lerp(1f, 0.96f, Mathf.Clamp01((t - 2.2f) / 0.9f)) : 1f;
                float freq = 176f * scoop * vib * tailDrop;

                phase += 2f * Mathf.PI * freq / rate;
                float tone = Mathf.Sin(phase) * 0.52f
                           + Mathf.Sin(phase * 2f) * 0.34f
                           + Mathf.Sin(phase * 3f) * 0.20f
                           + Mathf.Sin(phase * 4f) * 0.10f
                           + Mathf.Sin(phase * 5f) * 0.04f;

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                breathLp = breathLp * 0.85f + white * 0.15f;
                float breath = breathLp * (0.28f * Mathf.Exp(-t * 3.5f) + 0.08f);

                // Slight distance softening.
                float sample = (tone + breath) * env;
                lp = lp * 0.72f + sample * 0.28f;
                float echo = i >= echoDelay ? data[i - echoDelay] * 0.24f : 0f;
                float outVal = lp * 0.92f + echo;
                data[i] = Mathf.Clamp((float)System.Math.Tanh(outVal * 1.15f) * 0.88f * EdgeFade(i, n, rate), -1f, 1f);
            }

            return AudioClipFromData("Siege_NightHorn", data, rate);
        }

        // Large bronze temple bell (bonsho): wood striker thud and slow beating inharmonic partials.
        static AudioClip SynthDawnBell()
        {
            const int rate = 44100;
            const float dur = 5.4f;
            int n = Mathf.RoundToInt(rate * dur);
            float[] data = new float[n];
            var rng = new System.Random(8301);

            float[] freqs = { 110f, 222.5f, 304f, 439f, 566f, 752f };
            float[] amps =  { 0.55f, 0.36f, 0.26f, 0.17f, 0.11f, 0.07f };
            float[] decays ={ 0.58f, 0.78f, 1.05f, 1.45f, 2.05f, 2.85f };
            float[] beats = { 0.48f, 0.72f, 0.95f, 1.18f, 1.40f, 1.85f };
            var phaseA = new float[freqs.Length];
            var phaseB = new float[freqs.Length];
            float lp = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float ring = 0f;
                for (int k = 0; k < freqs.Length; k++)
                {
                    phaseA[k] += 2f * Mathf.PI * freqs[k] / rate;
                    phaseB[k] += 2f * Mathf.PI * (freqs[k] + beats[k]) / rate;
                    float env = Mathf.Exp(-t * decays[k]);
                    ring += (Mathf.Sin(phaseA[k]) * 0.65f + Mathf.Sin(phaseB[k]) * 0.35f) * amps[k] * env;
                }

                // Heavy wooden beam impact at strike onset.
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.80f + white * 0.20f;
                float strike = lp * 0.62f * Mathf.Exp(-t * 36f);
                float attack = Mathf.Clamp01(t / 0.008f);

                float mixed = (ring * 0.88f + strike) * attack;
                data[i] = Mathf.Clamp((float)System.Math.Tanh(mixed * 1.15f) * 0.90f * EdgeFade(i, n, rate), -1f, 1f);
            }

            return AudioClipFromData("Siege_DawnBell", data, rate);
        }

        // Throaty unnatural demon cries via jittered glottal source, rattle modulation, and dual formant filters.
        static AudioClip SynthDemonCry(DemonCry cry, int variant)
        {
            const int rate = 22050;
            float dur = GetCryDuration(cry, variant);
            int n = Mathf.RoundToInt(rate * dur);
            float[] data = new float[n];
            var rng = new System.Random(7000 + (int)cry * 131 + variant * 29);

            float f0Start, f0Mid, f0End;
            float fm1Start, fm1End, fm2Start, fm2End;
            float rattleHz, rasp, drive;

            float vShift = 1f + (variant - 1) * 0.11f;
            float vRattle = 1f + (variant - 1) * 0.16f;

            switch (cry)
            {
                case DemonCry.Rise:
                    f0Start = 62f * vShift; f0Mid = 108f * vShift; f0End = 74f * vShift;
                    fm1Start = 320f; fm1End = 590f; fm2Start = 900f; fm2End = 1320f;
                    rattleHz = 24f * vRattle; rasp = 0.55f; drive = 2.6f;
                    break;
                case DemonCry.Growl:
                    f0Start = 58f * vShift; f0Mid = 52f * vShift; f0End = 46f * vShift;
                    fm1Start = 280f; fm1End = 240f; fm2Start = 760f; fm2End = 680f;
                    rattleHz = 19f * vRattle; rasp = 0.62f; drive = 2.8f;
                    break;
                case DemonCry.Attack:
                    f0Start = 128f * vShift; f0Mid = 152f * vShift; f0End = 72f * vShift;
                    fm1Start = 640f; fm1End = 360f; fm2Start = 1480f; fm2End = 820f;
                    rattleHz = 31f * vRattle; rasp = 0.68f; drive = 3.1f;
                    break;
                case DemonCry.Hurt:
                    f0Start = 185f * vShift; f0Mid = 140f * vShift; f0End = 88f * vShift;
                    fm1Start = 780f; fm1End = 400f; fm2Start = 1650f; fm2End = 920f;
                    rattleHz = 28f * vRattle; rasp = 0.60f; drive = 2.7f;
                    break;
                case DemonCry.Death:
                    f0Start = 132f * vShift; f0Mid = 84f * vShift; f0End = 38f * vShift;
                    fm1Start = 540f; fm1End = 220f; fm2Start = 1240f; fm2End = 580f;
                    rattleHz = 22f * vRattle; rasp = 0.72f; drive = 2.9f;
                    break;
                default: // Howl
                    f0Start = 138f * vShift; f0Mid = 228f * vShift; f0End = 112f * vShift;
                    fm1Start = 420f; fm1End = 680f; fm2Start = 1150f; fm2End = 1480f;
                    rattleHz = 16f * vRattle; rasp = 0.42f; drive = 2.2f;
                    break;
            }

            float phase = 0f, subPhase = 0f, rattlePhase = 0f;
            float bp1 = 0f, lp1 = 0f, bp2 = 0f, lp2 = 0f;
            float noiseLp = 0f;
            float jitterWalk = 0f;

            for (int i = 0; i < n; i++)
            {
                float u = i / (float)n;
                float tri = u < 0.35f ? u / 0.35f : 1f - (u - 0.35f) / 0.65f;
                float f0 = u < 0.35f
                    ? Mathf.Lerp(f0Start, f0Mid, u / 0.35f)
                    : Mathf.Lerp(f0Mid, f0End, (u - 0.35f) / 0.65f);

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                jitterWalk = jitterWalk * 0.96f + white * 0.04f;
                rattlePhase += 2f * Mathf.PI * rattleHz / rate;
                float rattle = 0.62f + 0.38f * Mathf.Sin(rattlePhase);
                float freq = f0 * (1f + jitterWalk * 0.32f + 0.07f * Mathf.Sin(rattlePhase * 0.5f));

                phase += 2f * Mathf.PI * freq / rate;
                subPhase += 2f * Mathf.PI * (freq * 0.5f) / rate;

                // Asymmetric glottal pulse plus subharmonic growl.
                float s1 = Mathf.Sin(phase);
                float glottal = s1 + 0.45f * Mathf.Sin(phase * 2f) + 0.22f * Mathf.Sin(phase * 3f) + 0.32f * Mathf.Sin(subPhase);
                noiseLp = noiseLp * 0.62f + white * 0.38f;
                float source = (glottal * rattle * 0.55f + noiseLp * rasp);

                // Two sweeping state-variable bandpass formants give a vocal, throaty resonance.
                float fm1 = Mathf.Lerp(fm1Start, fm1End, u);
                float fm2 = Mathf.Lerp(fm2Start, fm2End, u);
                float f1Coeff = 2f * Mathf.Sin(Mathf.PI * Mathf.Clamp(fm1, 120f, 3500f) / rate);
                float f2Coeff = 2f * Mathf.Sin(Mathf.PI * Mathf.Clamp(fm2, 300f, 5500f) / rate);
                const float q1 = 0.30f;
                const float q2 = 0.26f;

                float hp1 = source - lp1 - q1 * bp1;
                bp1 += f1Coeff * hp1;
                lp1 += f1Coeff * bp1;

                float hp2 = source - lp2 - q2 * bp2;
                bp2 += f2Coeff * hp2;
                lp2 += f2Coeff * bp2;

                float shaped = bp1 * 0.85f + bp2 * 0.55f + source * 0.22f;
                float env = CryEnvelope(cry, u, tri);
                float saturated = (float)System.Math.Tanh(shaped * drive) * env * 0.88f * EdgeFade(i, n, rate);
                data[i] = Mathf.Clamp(saturated, -1f, 1f);
            }

            return AudioClipFromData($"Siege_{cry}_{variant}", data, rate);
        }

        static float GetCryDuration(DemonCry cry, int variant)
        {
            float baseDur;
            switch (cry)
            {
                case DemonCry.Rise: baseDur = 1.05f; break;
                case DemonCry.Growl: baseDur = 0.92f; break;
                case DemonCry.Attack: baseDur = 0.48f; break;
                case DemonCry.Hurt: baseDur = 0.42f; break;
                case DemonCry.Death: baseDur = 1.35f; break;
                default: baseDur = 1.65f; break;
            }
            return baseDur * (0.90f + variant * 0.10f);
        }

        static float CryEnvelope(DemonCry cry, float u, float tri)
        {
            switch (cry)
            {
                case DemonCry.Attack:
                case DemonCry.Hurt:
                    return Mathf.Clamp01(u / 0.05f) * Mathf.Exp(-u * 3.1f);
                case DemonCry.Death:
                    return Mathf.Clamp01(u / 0.08f) * Mathf.Pow(1f - u, 1.3f);
                case DemonCry.Growl:
                    return Mathf.Sin(u * Mathf.PI) * (0.75f + 0.25f * tri);
                default:
                    return Mathf.Clamp01(u / 0.16f) * Mathf.Pow(Mathf.Clamp01(1f - u), 0.75f);
            }
        }

        static AudioClip BuildSeamlessLoop(string name, float[] raw, int loopLen, int fadeLen, int rate)
        {
            float[] loop = new float[loopLen];
            for (int i = 0; i < loopLen; i++) loop[i] = raw[i];
            for (int i = 0; i < fadeLen; i++)
            {
                float a = i / (float)fadeLen;
                float keepHead = Mathf.Sin(a * Mathf.PI * 0.5f);
                float keepTail = Mathf.Cos(a * Mathf.PI * 0.5f);
                loop[i] = loop[i] * keepHead + raw[loopLen + i] * keepTail;
            }
            return AudioClipFromData(name, loop, rate);
        }

        static float EdgeFade(int i, int n, int rate)
        {
            int fade = Mathf.Max(1, Mathf.RoundToInt(rate * 0.005f));
            if (i < fade) return i / (float)fade;
            if (i > n - fade) return Mathf.Max(0f, (n - i) / (float)fade);
            return 1f;
        }

        static AudioClip AudioClipFromData(string name, float[] data, int rate)
        {
            var clip = AudioClip.Create(name, data.Length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        float NextFloat()
        {
            uint x = _rng;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _rng = x;
            return (x & 0x00FFFFFFu) / 16777216f;
        }
    }
}
