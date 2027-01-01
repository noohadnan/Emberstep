using System.Collections.Generic;
using UnityEngine;

namespace Emberstep
{
    /// <summary>Distinct monster voice families for the night siege.</summary>
    public enum MobVoice { Wolf, Oni, Tengu, Spider, Ghost, King, Fox }

    /// <summary>Physical impact and destruction sounds heard across the burning town.</summary>
    public enum TownSound { WoodBreak, PotBreak, ClothTear, HouseCollapse, SwordOnWood, SwordOnStone }

    /// <summary>
    /// Procedural sound engine for monster voices, breakable town sounds, and looping fire ambience.
    /// Synthesizes all clips across frames (no audio files), follows AudioSynthManager.SfxVolume and pause
    /// ducking, uses fixed 3D pools (12 voices, 8 town sounds, 3 moving fires), and crossfades fire slots silently.
    /// </summary>
    public class MobVoices : MonoBehaviour
    {
        public static MobVoices Instance { get; private set; }

        const int VoiceKinds = 7;
        const int CryKinds = 6;
        const int VoiceVariations = 2;
        const int TownKinds = 6;
        const int TownVariations = 2;
        const int VoicePoolSize = 12;
        const int TownPoolSize = 8;
        const int FirePoolSize = 3;
        const int MaxSameVoiceStart = 2;
        const float VoiceRateWindow = 0.12f;
        const float TownRateWindow = 0.08f;
        const float PauseDuckLinear = 0.5012f;
        const float FireBaseGain = 0.44f;

        struct SoundSlot
        {
            public AudioSource source;
            public float startTime;
            public float baseGain;
        }

        struct FireSlot
        {
            public AudioSource source;
            public int fireIndex;
            public int pendingFireIndex;
            public Vector3 targetPos;
            public float gain; // 0..1 smooth fade envelope
        }

        SoundSlot[] _voicePool;
        SoundSlot[] _townPool;
        FireSlot[] _firePool;

        AudioClip[,,] _voiceClips;
        AudioClip[,] _townClips;
        AudioClip _fireLoop;

        int[,] _lastVoiceVar;
        int[] _lastTownVar;
        float[,,] _recentVoiceStarts;
        float[,] _recentTownStarts;

        Vector3[] _fires = System.Array.Empty<Vector3>();
        int _fireCount;
        int[] _nearestIdx = { -1, -1, -1 };
        float[] _nearestDistSq = { float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity };

        int _synthStep;
        uint _rng = 0xD1B54A32u;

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

            _voiceClips = new AudioClip[VoiceKinds, CryKinds, VoiceVariations];
            _townClips = new AudioClip[TownKinds, TownVariations];
            _lastVoiceVar = new int[VoiceKinds, CryKinds];
            _lastTownVar = new int[TownKinds];
            _recentVoiceStarts = new float[VoiceKinds, CryKinds, MaxSameVoiceStart];
            _recentTownStarts = new float[TownKinds, MaxSameVoiceStart];

            for (int v = 0; v < VoiceKinds; v++)
            {
                for (int c = 0; c < CryKinds; c++)
                {
                    _lastVoiceVar[v, c] = -1;
                    for (int s = 0; s < MaxSameVoiceStart; s++) _recentVoiceStarts[v, c, s] = -10f;
                }
            }
            for (int t = 0; t < TownKinds; t++)
            {
                _lastTownVar[t] = -1;
                for (int s = 0; s < MaxSameVoiceStart; s++) _recentTownStarts[t, s] = -10f;
            }

            _voicePool = BuildPool("MobVoiceCry_", VoicePoolSize, 4f, 58f);
            _townPool = BuildPool("TownSound_", TownPoolSize, 3f, 44f);
            _firePool = new FireSlot[FirePoolSize];
            for (int i = 0; i < FirePoolSize; i++)
            {
                var go = new GameObject("TownFire_" + i);
                go.transform.SetParent(transform, false);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = true;
                src.spatialBlend = 1f;
                src.rolloffMode = AudioRolloffMode.Logarithmic;
                src.minDistance = 3.5f;
                src.maxDistance = 32f;
                src.dopplerLevel = 0f;
                src.volume = 0f;
                _firePool[i] = new FireSlot { source = src, fireIndex = -1, pendingFireIndex = -1 };
            }
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            BuildNextClip();

            bool paused = (GameLoop.Instance != null && GameLoop.Instance.State == RunState.Paused)
                          || Time.timeScale <= 0.0001f;
            float sfxVol = AudioSynthManager.SfxVolume;
            float duck = paused ? PauseDuckLinear : 1f;

            UpdatePoolVolumes(_voicePool, sfxVol);
            UpdatePoolVolumes(_townPool, sfxVol);
            UpdateFires(Time.unscaledDeltaTime, sfxVol * duck);
        }

        /// <summary>Plays a 3D monster voice cry from the 12-source pool. Larger size lowers pitch.</summary>
        public void Cry(MobVoice who, DemonCry cry, Vector3 position, float size = 1f)
        {
            int v = (int)who;
            int c = (int)cry;
            if ((uint)v >= VoiceKinds || (uint)c >= CryKinds || _voicePool == null) return;

            float now = Time.unscaledTime;
            int openRateSlot = -1;
            for (int s = 0; s < MaxSameVoiceStart; s++)
            {
                if (now - _recentVoiceStarts[v, c, s] >= VoiceRateWindow)
                {
                    openRateSlot = s;
                    break;
                }
            }
            if (openRateSlot < 0) return;

            int varIdx = (_lastVoiceVar[v, c] + 1 + (NextFloat() < 0.35f ? 0 : 1)) % VoiceVariations;
            if (varIdx == _lastVoiceVar[v, c]) varIdx = (varIdx + 1) % VoiceVariations;
            _lastVoiceVar[v, c] = varIdx;

            AudioClip clip = EnsureVoiceClip(who, cry, varIdx);
            if (clip == null) return;

            int slotIdx = AcquireSlot(_voicePool);
            float baseGain = who == MobVoice.King || who == MobVoice.Fox ? 0.96f : who == MobVoice.Ghost ? 0.72f : 0.84f;
            float clampedSize = Mathf.Clamp(size, 0.4f, 3.5f);
            float pitch = Mathf.Clamp(Mathf.Pow(1f / clampedSize, 0.55f) * (0.95f + NextFloat() * 0.10f), 0.42f, 1.70f);

            AudioSource src = _voicePool[slotIdx].source;
            src.Stop();
            src.transform.position = position;
            src.clip = clip;
            src.pitch = pitch;
            src.volume = AudioSynthManager.SfxVolume * baseGain;
            src.Play();

            _voicePool[slotIdx].startTime = now;
            _voicePool[slotIdx].baseGain = baseGain;
            _recentVoiceStarts[v, c, openRateSlot] = now;
        }

        /// <summary>Plays a 3D town sound effect from the 8-source pool.</summary>
        public void Play(TownSound sound, Vector3 position, float size = 1f)
        {
            int k = (int)sound;
            if ((uint)k >= TownKinds || _townPool == null) return;

            float now = Time.unscaledTime;
            int openRateSlot = -1;
            for (int s = 0; s < MaxSameVoiceStart; s++)
            {
                if (now - _recentTownStarts[k, s] >= TownRateWindow)
                {
                    openRateSlot = s;
                    break;
                }
            }
            if (openRateSlot < 0) return;

            int varIdx = (_lastTownVar[k] + 1) % TownVariations;
            _lastTownVar[k] = varIdx;

            AudioClip clip = EnsureTownClip(sound, varIdx);
            if (clip == null) return;

            int slotIdx = AcquireSlot(_townPool);
            float baseGain = sound == TownSound.HouseCollapse ? 0.95f : sound == TownSound.ClothTear ? 0.65f : 0.82f;
            float clampedSize = Mathf.Clamp(size, 0.4f, 3.0f);
            float pitch = Mathf.Clamp(Mathf.Pow(1f / clampedSize, 0.42f) * (0.94f + NextFloat() * 0.12f), 0.50f, 1.65f);

            AudioSource src = _townPool[slotIdx].source;
            src.Stop();
            src.transform.position = position;
            src.clip = clip;
            src.pitch = pitch;
            src.volume = AudioSynthManager.SfxVolume * baseGain;
            src.Play();

            _townPool[slotIdx].startTime = now;
            _townPool[slotIdx].baseGain = baseGain;
            _recentTownStarts[k, openRateSlot] = now;
        }

        /// <summary>Sets active burning world positions. An empty list or null extinguishes all fire loops.</summary>
        public void SetFires(IReadOnlyList<Vector3> fires)
        {
            if (fires == null || fires.Count == 0)
            {
                _fireCount = 0;
                return;
            }

            if (_fires.Length < fires.Count)
            {
                _fires = new Vector3[Mathf.NextPowerOfTwo(fires.Count)];
            }
            _fireCount = fires.Count;
            for (int i = 0; i < _fireCount; i++) _fires[i] = fires[i];

            if (_fireLoop == null) _fireLoop = SynthFireLoop();
            for (int i = 0; i < FirePoolSize; i++)
            {
                AudioSource src = _firePool[i].source;
                if (src != null && src.clip == null)
                {
                    src.clip = _fireLoop;
                    src.time = (i * 1.37f) % _fireLoop.length;
                    src.Play();
                }
            }
        }

        SoundSlot[] BuildPool(string prefix, int size, float minDist, float maxDist)
        {
            var pool = new SoundSlot[size];
            for (int i = 0; i < size; i++)
            {
                var go = new GameObject(prefix + i);
                go.transform.SetParent(transform, false);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = false;
                src.spatialBlend = 1f;
                src.rolloffMode = AudioRolloffMode.Logarithmic;
                src.minDistance = minDist;
                src.maxDistance = maxDist;
                src.dopplerLevel = 0f;
                pool[i] = new SoundSlot { source = src, startTime = -10f };
            }
            return pool;
        }

        void BuildNextClip()
        {
            int totalVoices = VoiceKinds * CryKinds * VoiceVariations; // 84
            int totalTown = TownKinds * TownVariations;                // 12

            if (_synthStep == 0)
            {
                if (_fireLoop == null) _fireLoop = SynthFireLoop();
                for (int i = 0; i < FirePoolSize; i++)
                {
                    var src = _firePool[i].source;
                    if (src != null && src.clip == null)
                    {
                        src.clip = _fireLoop;
                        src.time = (i * 1.37f) % _fireLoop.length;
                        src.Play();
                    }
                }
            }
            else if (_synthStep <= totalTown)
            {
                int idx = _synthStep - 1;
                EnsureTownClip((TownSound)(idx / TownVariations), idx % TownVariations);
            }
            else if (_synthStep <= totalTown + totalVoices)
            {
                int idx = _synthStep - 1 - totalTown;
                int v = idx / (CryKinds * VoiceVariations);
                int rem = idx % (CryKinds * VoiceVariations);
                int c = rem / VoiceVariations;
                int varIdx = rem % VoiceVariations;
                EnsureVoiceClip((MobVoice)v, (DemonCry)c, varIdx);
            }
            else
            {
                return;
            }

            _synthStep++;
        }

        AudioClip EnsureVoiceClip(MobVoice who, DemonCry cry, int varIdx)
        {
            int v = (int)who;
            int c = (int)cry;
            AudioClip clip = _voiceClips[v, c, varIdx];
            if (clip == null)
            {
                clip = SynthVoiceCry(who, cry, varIdx);
                _voiceClips[v, c, varIdx] = clip;
            }
            return clip;
        }

        AudioClip EnsureTownClip(TownSound sound, int varIdx)
        {
            int k = (int)sound;
            AudioClip clip = _townClips[k, varIdx];
            if (clip == null)
            {
                clip = SynthTownSound(sound, varIdx);
                _townClips[k, varIdx] = clip;
            }
            return clip;
        }

        static void UpdatePoolVolumes(SoundSlot[] pool, float sfxVol)
        {
            for (int i = 0; i < pool.Length; i++)
            {
                if (pool[i].source != null && pool[i].source.isPlaying)
                {
                    pool[i].source.volume = sfxVol * pool[i].baseGain;
                }
            }
        }

        void UpdateFires(float dt, float targetVolScale)
        {
            Vector3 ear = Camera.main != null ? Camera.main.transform.position : transform.position;

            for (int k = 0; k < FirePoolSize; k++)
            {
                _nearestIdx[k] = -1;
                _nearestDistSq[k] = float.PositiveInfinity;
            }

            for (int i = 0; i < _fireCount; i++)
            {
                Vector3 fp = _fires[i];
                float dSq = (fp - ear).sqrMagnitude;
                for (int k = 0; k < FirePoolSize; k++)
                {
                    if (dSq < _nearestDistSq[k])
                    {
                        for (int m = FirePoolSize - 1; m > k; m--)
                        {
                            _nearestIdx[m] = _nearestIdx[m - 1];
                            _nearestDistSq[m] = _nearestDistSq[m - 1];
                        }
                        _nearestIdx[k] = i;
                        _nearestDistSq[k] = dSq;
                        break;
                    }
                }
            }

            // Keep slots matched to fires that stayed in the nearest 3 so nothing jumps unnecessarily.
            bool used0 = false, used1 = false, used2 = false;
            for (int s = 0; s < FirePoolSize; s++)
            {
                int cur = _firePool[s].fireIndex;
                bool kept = false;
                if (cur >= 0)
                {
                    if (cur == _nearestIdx[0]) { used0 = true; kept = true; }
                    else if (cur == _nearestIdx[1]) { used1 = true; kept = true; }
                    else if (cur == _nearestIdx[2]) { used2 = true; kept = true; }
                }
                if (kept)
                {
                    _firePool[s].pendingFireIndex = cur;
                    _firePool[s].targetPos = _fires[cur];
                }
                else
                {
                    _firePool[s].pendingFireIndex = -1;
                }
            }

            for (int s = 0; s < FirePoolSize; s++)
            {
                if (_firePool[s].pendingFireIndex >= 0) continue;
                if (!used0 && _nearestIdx[0] >= 0) { used0 = true; _firePool[s].pendingFireIndex = _nearestIdx[0]; _firePool[s].targetPos = _fires[_nearestIdx[0]]; }
                else if (!used1 && _nearestIdx[1] >= 0) { used1 = true; _firePool[s].pendingFireIndex = _nearestIdx[1]; _firePool[s].targetPos = _fires[_nearestIdx[1]]; }
                else if (!used2 && _nearestIdx[2] >= 0) { used2 = true; _firePool[s].pendingFireIndex = _nearestIdx[2]; _firePool[s].targetPos = _fires[_nearestIdx[2]]; }
            }

            // Ramp gain down to 0 before moving a fire source, then ramp back up (zero click).
            float fadeRate = dt * 5.5f;
            for (int s = 0; s < FirePoolSize; s++)
            {
                ref FireSlot slot = ref _firePool[s];
                bool wantsMove = slot.fireIndex != slot.pendingFireIndex;
                if (wantsMove)
                {
                    slot.gain = Mathf.MoveTowards(slot.gain, 0f, fadeRate);
                    if (slot.gain <= 0.001f)
                    {
                        slot.gain = 0f;
                        slot.fireIndex = slot.pendingFireIndex;
                        if (slot.fireIndex >= 0) slot.source.transform.position = slot.targetPos;
                    }
                }
                else if (slot.fireIndex >= 0)
                {
                    slot.source.transform.position = slot.targetPos;
                    slot.gain = Mathf.MoveTowards(slot.gain, 1f, fadeRate);
                }
                else
                {
                    slot.gain = Mathf.MoveTowards(slot.gain, 0f, fadeRate);
                }

                if (slot.source != null) slot.source.volume = slot.gain * FireBaseGain * targetVolScale;
            }
        }

        int AcquireSlot(SoundSlot[] pool)
        {
            for (int i = 0; i < pool.Length; i++)
            {
                if (pool[i].source != null && !pool[i].source.isPlaying) return i;
            }

            Vector3 ear = Camera.main != null ? Camera.main.transform.position : transform.position;
            int best = 0;
            float worstScore = float.PositiveInfinity;
            float oldest = float.PositiveInfinity;

            for (int i = 0; i < pool.Length; i++)
            {
                float dist = Vector3.Distance(ear, pool[i].source.transform.position);
                float score = pool[i].baseGain / Mathf.Max(1f, dist);
                if (score < worstScore - 0.0001f || (Mathf.Abs(score - worstScore) <= 0.0001f && pool[i].startTime < oldest))
                {
                    worstScore = score;
                    oldest = pool[i].startTime;
                    best = i;
                }
            }
            return best;
        }

        static AudioClip SynthVoiceCry(MobVoice who, DemonCry cry, int varIdx)
        {
            int seed = 10000 + (int)who * 977 + (int)cry * 131 + varIdx * 37;
            switch (who)
            {
                case MobVoice.Wolf: return SynthWolf(cry, varIdx, seed);
                case MobVoice.Oni: return SynthOni(cry, varIdx, seed, false);
                case MobVoice.King: return SynthOni(cry, varIdx, seed, true);
                case MobVoice.Fox: return Layered(SynthOni(cry, varIdx, seed, true), SynthWolf(cry, varIdx, seed), 0.62f);
                case MobVoice.Tengu: return SynthTengu(cry, varIdx, seed);
                case MobVoice.Spider: return SynthSpider(cry, varIdx, seed);
                default: return SynthGhost(cry, varIdx, seed);
            }
        }

        /// <summary>Two voices at once: a deep one, and a second slowed down over it. The dragon speaks with both.</summary>
        static AudioClip Layered(AudioClip deep, AudioClip high, float slow)
        {
            var a = new float[deep.samples];
            var b = new float[high.samples];
            deep.GetData(a, 0);
            high.GetData(b, 0);
            var mix = new float[Mathf.Max(a.Length, (int)((b.Length - 1) / slow))];
            for (int i = 0; i < mix.Length; i++)
            {
                float at = i * slow;
                int k = (int)at;
                float over = k + 1 < b.Length ? Mathf.Lerp(b[k], b[k + 1], at - k) : 0f;
                mix[i] = (float)System.Math.Tanh(((i < a.Length ? a[i] : 0f) + over * 0.9f) * 1.1f);
            }
            var clip = AudioClip.Create("Voice_Fox", mix.Length, 1, deep.frequency, false);
            clip.SetData(mix, 0);
            Destroy(deep);
            Destroy(high);
            return clip;
        }

        static AudioClip SynthWolf(DemonCry cry, int varIdx, int seed)
        {
            const int rate = 22050;
            float dur = cry == DemonCry.Howl ? (2.1f + varIdx * 0.35f) : cry == DemonCry.Attack ? 0.52f : cry == DemonCry.Hurt ? 0.46f : cry == DemonCry.Death ? 1.15f : 0.95f;
            int n = Mathf.RoundToInt(rate * dur);
            float[] data = new float[n];
            var rng = new System.Random(seed);
            float vShift = varIdx == 0 ? 0.95f : 1.09f;

            float f0A, f0B, f0C, fm1, fm2, rasp, rattle;
            if (cry == DemonCry.Howl)
            {
                f0A = 220f * vShift; f0B = 420f * vShift; f0C = 285f * vShift;
                fm1 = 560f; fm2 = 1280f; rasp = 0.22f; rattle = 6f;
            }
            else if (cry == DemonCry.Hurt)
            {
                f0A = 540f * vShift; f0B = 340f * vShift; f0C = 190f * vShift;
                fm1 = 920f; fm2 = 1750f; rasp = 0.34f; rattle = 14f;
            }
            else if (cry == DemonCry.Attack)
            {
                f0A = 165f * vShift; f0B = 260f * vShift; f0C = 115f * vShift;
                fm1 = 680f; fm2 = 1520f; rasp = 0.72f; rattle = 32f;
            }
            else if (cry == DemonCry.Death)
            {
                f0A = 240f * vShift; f0B = 135f * vShift; f0C = 72f * vShift;
                fm1 = 490f; fm2 = 1040f; rasp = 0.50f; rattle = 20f;
            }
            else
            {
                f0A = 96f * vShift; f0B = 82f * vShift; f0C = 68f * vShift;
                fm1 = 380f; fm2 = 960f; rasp = 0.58f; rattle = 28f;
            }

            float p = 0f, rp = 0f, bp1 = 0f, lp1 = 0f, bp2 = 0f, lp2 = 0f, nlp = 0f;
            for (int i = 0; i < n; i++)
            {
                float u = i / (float)n;
                float f0 = u < 0.32f ? Mathf.Lerp(f0A, f0B, u / 0.32f) : Mathf.Lerp(f0B, f0C, (u - 0.32f) / 0.68f);
                rp += 2f * Mathf.PI * rattle / rate;
                float mod = cry == DemonCry.Howl ? (1f + 0.015f * Mathf.Sin(rp)) : (0.6f + 0.4f * Mathf.Sin(rp));
                p += 2f * Mathf.PI * f0 * (cry == DemonCry.Howl ? mod : 1f) / rate;

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                nlp = nlp * 0.65f + white * 0.35f;
                float src = (Mathf.Sin(p) + 0.48f * Mathf.Sin(p * 2f) + 0.22f * Mathf.Sin(p * 3f)) * (cry == DemonCry.Howl ? 0.62f : mod * 0.58f) + nlp * rasp;

                float c1 = 2f * Mathf.Sin(Mathf.PI * fm1 / rate);
                float c2 = 2f * Mathf.Sin(Mathf.PI * fm2 / rate);
                bp1 += c1 * (src - lp1 - 0.26f * bp1); lp1 += c1 * bp1;
                bp2 += c2 * (src - lp2 - 0.28f * bp2); lp2 += c2 * bp2;

                float env = cry == DemonCry.Howl
                    ? Mathf.Clamp01(u / 0.18f) * Mathf.Pow(1f - u, 0.72f)
                    : cry == DemonCry.Attack || cry == DemonCry.Hurt
                        ? Mathf.Clamp01(u / 0.05f) * Mathf.Exp(-u * 3.2f)
                        : Mathf.Sin(u * Mathf.PI);

                data[i] = Mathf.Clamp((float)System.Math.Tanh((bp1 * 0.9f + bp2 * 0.45f) * 2.2f) * env * 0.88f * EdgeFade(i, n, rate), -1f, 1f);
            }
            return MakeClip($"Mob_Wolf_{cry}_{varIdx}", data, rate);
        }

        static AudioClip SynthOni(DemonCry cry, int varIdx, int seed, bool king)
        {
            const int rate = 22050;
            float baseDur = cry == DemonCry.Attack ? 0.62f : cry == DemonCry.Hurt ? 0.50f : cry == DemonCry.Death ? 1.55f : 1.25f;
            float dur = (king ? baseDur * 1.38f : baseDur) * (varIdx == 0 ? 0.94f : 1.08f);
            int n = Mathf.RoundToInt(rate * dur);
            float[] data = new float[n];
            var rng = new System.Random(seed);
            float pitchScale = (king ? 0.72f : 1.0f) * (varIdx == 0 ? 0.95f : 1.06f);

            float f0A = (cry == DemonCry.Hurt ? 110f : cry == DemonCry.Attack ? 98f : 72f) * pitchScale;
            float f0B = (cry == DemonCry.Howl ? 128f : cry == DemonCry.Death ? 40f : 62f) * pitchScale;
            float fm1 = king ? 240f : 310f;
            float fm2 = king ? 560f : 760f;

            float p = 0f, sub = 0f, rp = 0f, bp1 = 0f, lp1 = 0f, bp2 = 0f, lp2 = 0f, nlp = 0f;
            int echo1 = Mathf.RoundToInt(0.22f * rate);
            int echo2 = Mathf.RoundToInt(0.46f * rate);

            for (int i = 0; i < n; i++)
            {
                float u = i / (float)n;
                float f0 = Mathf.Lerp(f0A, f0B, u);
                rp += 2f * Mathf.PI * (king ? 15f : 21f) / rate;
                float rattle = 0.55f + 0.45f * Mathf.Sin(rp);
                p += 2f * Mathf.PI * f0 / rate;
                sub += 2f * Mathf.PI * (f0 * 0.5f) / rate;

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                nlp = nlp * 0.70f + white * 0.30f;
                float src = (Mathf.Sin(p) + 0.5f * Mathf.Sin(p * 2f) + 0.45f * Mathf.Sin(sub)) * rattle * 0.62f + nlp * 0.52f;

                float c1 = 2f * Mathf.Sin(Mathf.PI * fm1 / rate);
                float c2 = 2f * Mathf.Sin(Mathf.PI * fm2 / rate);
                bp1 += c1 * (src - lp1 - 0.30f * bp1); lp1 += c1 * bp1;
                bp2 += c2 * (src - lp2 - 0.28f * bp2); lp2 += c2 * bp2;

                float env = cry == DemonCry.Attack || cry == DemonCry.Hurt
                    ? Mathf.Clamp01(u / 0.06f) * Mathf.Exp(-u * 2.6f)
                    : Mathf.Clamp01(u / 0.14f) * Mathf.Pow(1f - u, 0.85f);

                float val = (float)System.Math.Tanh((bp1 * 1.15f + bp2 * 0.52f + Mathf.Sin(sub) * 0.28f) * 2.8f) * env * 0.85f;
                if (king)
                {
                    if (i >= echo1) val += data[i - echo1] * 0.34f;
                    if (i >= echo2) val += data[i - echo2] * 0.19f;
                }
                data[i] = Mathf.Clamp(val * EdgeFade(i, n, rate), -1f, 1f);
            }
            return MakeClip($"Mob_{(king ? "King" : "Oni")}_{cry}_{varIdx}", data, rate);
        }

        static AudioClip SynthTengu(DemonCry cry, int varIdx, int seed)
        {
            const int rate = 22050;
            float dur = (cry == DemonCry.Howl ? 1.15f : cry == DemonCry.Attack ? 0.44f : 0.68f) * (varIdx == 0 ? 0.94f : 1.10f);
            int n = Mathf.RoundToInt(rate * dur);
            float[] data = new float[n];
            var rng = new System.Random(seed);
            float vShift = varIdx == 0 ? 0.93f : 1.12f;

            float f0A = (cry == DemonCry.Hurt ? 640f : 430f) * vShift;
            float f0B = (cry == DemonCry.Death ? 210f : 310f) * vShift;
            float p = 0f, rp = 0f, bp1 = 0f, lp1 = 0f, bp2 = 0f, lp2 = 0f, nlp = 0f;

            for (int i = 0; i < n; i++)
            {
                float u = i / (float)n;
                float f0 = Mathf.Lerp(f0A, f0B, u);
                rp += 2f * Mathf.PI * 38f / rate;
                float flutter = 0.55f + 0.45f * Mathf.Sin(rp);
                p += 2f * Mathf.PI * (f0 * (1f + 0.04f * Mathf.Sin(rp))) / rate;

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                nlp = nlp * 0.55f + white * 0.45f;
                float saw = 2f * Mathf.Repeat(p / (2f * Mathf.PI), 1f) - 1f;
                float src = saw * flutter * 0.58f + nlp * 0.42f;

                float c1 = 2f * Mathf.Sin(Mathf.PI * 1050f / rate);
                float c2 = 2f * Mathf.Sin(Mathf.PI * 2280f / rate);
                bp1 += c1 * (src - lp1 - 0.24f * bp1); lp1 += c1 * bp1;
                bp2 += c2 * (src - lp2 - 0.26f * bp2); lp2 += c2 * bp2;

                float env = Mathf.Clamp01(u / 0.04f) * Mathf.Pow(1f - u, 0.9f);
                data[i] = Mathf.Clamp((float)System.Math.Tanh((bp1 * 0.95f + bp2 * 0.65f) * 2.4f) * env * 0.84f * EdgeFade(i, n, rate), -1f, 1f);
            }
            return MakeClip($"Mob_Tengu_{cry}_{varIdx}", data, rate);
        }

        static AudioClip SynthSpider(DemonCry cry, int varIdx, int seed)
        {
            const int rate = 22050;
            float dur = (cry == DemonCry.Howl ? 1.1f : cry == DemonCry.Attack ? 0.48f : 0.78f) * (varIdx == 0 ? 0.94f : 1.08f);
            int n = Mathf.RoundToInt(rate * dur);
            float[] data = new float[n];
            var rng = new System.Random(seed);

            float hpPrev = 0f, bp = 0f, lp = 0f;
            int clickCount = cry == DemonCry.Growl ? 9 : 6;
            float nextClick = 0.03f;
            float clickEnv = 0f;
            float clickPhase = 0f;
            float clickHz = 1850f + varIdx * 240f;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float u = i / (float)n;
                if (clickCount > 0 && t >= nextClick)
                {
                    clickEnv = 1f;
                    clickHz = 1600f + (float)rng.NextDouble() * 1400f;
                    nextClick = t + 0.045f + (float)rng.NextDouble() * 0.085f;
                    clickCount--;
                }

                clickEnv *= Mathf.Exp(-38f / rate);
                clickPhase += 2f * Mathf.PI * clickHz / rate;
                float chitter = Mathf.Sin(clickPhase) * clickEnv * 0.85f;

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                float hp = white - hpPrev;
                hpPrev = white * 0.85f;
                float hissFc = Mathf.Lerp(2600f, 3800f, u);
                float c = 2f * Mathf.Sin(Mathf.PI * hissFc / rate);
                bp += c * (hp - lp - 0.35f * bp);
                lp += c * bp;

                float env = Mathf.Clamp01(u / 0.06f) * Mathf.Pow(1f - u, 0.7f);
                data[i] = Mathf.Clamp((float)System.Math.Tanh((bp * 0.65f + chitter) * 1.9f) * env * 0.86f * EdgeFade(i, n, rate), -1f, 1f);
            }
            return MakeClip($"Mob_Spider_{cry}_{varIdx}", data, rate);
        }

        static AudioClip SynthGhost(DemonCry cry, int varIdx, int seed)
        {
            const int rate = 22050;
            float dur = (cry == DemonCry.Howl ? 2.0f : cry == DemonCry.Death ? 1.8f : 1.2f) * (varIdx == 0 ? 0.95f : 1.08f);
            int n = Mathf.RoundToInt(rate * dur);
            float[] data = new float[n];
            var rng = new System.Random(seed);
            float vShift = varIdx == 0 ? 0.92f : 1.11f;
            float fBase = (cry == DemonCry.Hurt ? 520f : cry == DemonCry.Growl ? 290f : 410f) * vShift;
            float p1 = 0f, p2 = 0f, bp = 0f, lp = 0f, nlp = 0f;
            int echoDelay = Mathf.RoundToInt(0.32f * rate);

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float u = i / (float)n;
                float waver = 1f + 0.055f * Mathf.Sin(2f * Mathf.PI * 5.3f * t) + 0.025f * Mathf.Sin(2f * Mathf.PI * 2.1f * t);
                float freq = fBase * Mathf.Lerp(0.88f, 1.16f, Mathf.Sin(u * Mathf.PI)) * waver;
                p1 += 2f * Mathf.PI * freq / rate;
                p2 += 2f * Mathf.PI * (freq * 1.498f) / rate;

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                nlp = nlp * 0.78f + white * 0.22f;
                float breathSrc = nlp * 0.8f;
                float c = 2f * Mathf.Sin(Mathf.PI * Mathf.Clamp(freq * 1.8f, 400f, 3400f) / rate);
                bp += c * (breathSrc - lp - 0.18f * bp);
                lp += c * bp;

                float env = Mathf.Clamp01(u / 0.22f) * Mathf.Pow(1f - u, 0.9f);
                float wail = (Mathf.Sin(p1) * 0.42f + Mathf.Sin(p2) * 0.18f + bp * 0.85f) * env;
                if (i >= echoDelay) wail += data[i - echoDelay] * 0.30f;
                data[i] = Mathf.Clamp((float)System.Math.Tanh(wail * 1.4f) * 0.82f * EdgeFade(i, n, rate), -1f, 1f);
            }
            return MakeClip($"Mob_Ghost_{cry}_{varIdx}", data, rate);
        }

        static AudioClip SynthTownSound(TownSound sound, int varIdx)
        {
            const int rate = 22050;
            int seed = 20000 + (int)sound * 173 + varIdx * 41;
            var rng = new System.Random(seed);
            float dur = sound == TownSound.HouseCollapse ? 1.85f : sound == TownSound.WoodBreak ? 0.55f : sound == TownSound.PotBreak ? 0.48f : sound == TownSound.ClothTear ? 0.36f : 0.28f;
            int n = Mathf.RoundToInt(rate * dur);
            float[] data = new float[n];
            float lp = 0f, p1 = 0f, p2 = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                float outVal = 0f;

                switch (sound)
                {
                    case TownSound.WoodBreak:
                        lp = lp * 0.6f + white * 0.4f;
                        p1 += 2f * Mathf.PI * (190f + varIdx * 35f) / rate;
                        float snap = lp * Mathf.Exp(-t * 22f) + lp * 0.65f * Mathf.Exp(-Mathf.Abs(t - 0.11f) * 32f);
                        outVal = snap * 0.85f + Mathf.Sin(p1) * Mathf.Exp(-t * 18f) * 0.45f;
                        break;
                    case TownSound.PotBreak:
                        p1 += 2f * Mathf.PI * (1450f + varIdx * 180f) / rate;
                        p2 += 2f * Mathf.PI * (2680f + varIdx * 240f) / rate;
                        lp = lp * 0.35f + white * 0.65f;
                        outVal = (Mathf.Sin(p1) * 0.5f + Mathf.Sin(p2) * 0.35f) * Mathf.Exp(-t * 24f) + lp * Mathf.Exp(-t * 36f) * 0.55f;
                        break;
                    case TownSound.ClothTear:
                        lp = lp * 0.5f + white * 0.5f;
                        outVal = (white - lp) * Mathf.Sin(Mathf.Clamp01(t / dur) * Mathf.PI) * 0.72f;
                        break;
                    case TownSound.HouseCollapse:
                        lp = lp * 0.88f + white * 0.12f;
                        p1 += 2f * Mathf.PI * Mathf.Lerp(78f, 34f, t / dur) / rate;
                        float rumble = lp * 1.3f * Mathf.Exp(-t * 1.3f) + Mathf.Sin(p1) * 0.62f * Mathf.Exp(-t * 2.1f);
                        float crash = white * 0.45f * Mathf.Exp(-t * 6.5f);
                        outVal = rumble + crash;
                        break;
                    case TownSound.SwordOnWood:
                        p1 += 2f * Mathf.PI * (340f + varIdx * 40f) / rate;
                        lp = lp * 0.72f + white * 0.28f;
                        outVal = Mathf.Sin(p1) * Mathf.Exp(-t * 24f) * 0.7f + lp * Mathf.Exp(-t * 38f) * 0.65f;
                        break;
                    default: // SwordOnStone
                        p1 += 2f * Mathf.PI * (2150f + varIdx * 260f) / rate;
                        p2 += 2f * Mathf.PI * (3620f + varIdx * 310f) / rate;
                        lp = lp * 0.4f + white * 0.6f;
                        outVal = (Mathf.Sin(p1) * 0.45f + Mathf.Sin(p2) * 0.32f) * Mathf.Exp(-t * 20f) + lp * Mathf.Exp(-t * 48f) * 0.7f;
                        break;
                }

                data[i] = Mathf.Clamp((float)System.Math.Tanh(outVal * 1.35f) * 0.88f * EdgeFade(i, n, rate), -1f, 1f);
            }
            return MakeClip($"Town_{sound}_{varIdx}", data, rate);
        }

        static AudioClip SynthFireLoop()
        {
            const int rate = 22050;
            const float dur = 4.0f;
            const float fadeSec = 0.35f;
            int n = Mathf.RoundToInt(rate * dur);
            int fadeN = Mathf.RoundToInt(rate * fadeSec);
            int rawN = n + fadeN;
            float[] raw = new float[rawN];
            var rng = new System.Random(31001);

            float lp = 0f, lp2 = 0f, popEnv = 0f, popPhase = 0f, popHz = 1200f;
            for (int i = 0; i < rawN; i++)
            {
                float t = i / (float)rate;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                float sway = 0.74f + 0.26f * Mathf.Sin(2f * Mathf.PI * 0.5f * t + 0.3f);

                lp = lp * 0.90f + white * 0.10f;
                lp2 = lp2 * 0.96f + lp * 0.04f;
                float roar = (lp2 * 2.1f + lp * 0.45f) * sway;

                // Keep crackle pops away from the loop crossfade seam so the boundary stays click-free.
                bool seamQuiet = i < fadeN + (rate / 15) || (i > n - (rate / 15) && i < n + (rate / 15));
                if (!seamQuiet && rng.NextDouble() < 0.00065)
                {
                    popEnv = 0.45f + (float)rng.NextDouble() * 0.55f;
                    popHz = 950f + (float)rng.NextDouble() * 2200f;
                }
                popEnv *= Mathf.Exp(-140f / rate);
                popPhase += 2f * Mathf.PI * popHz / rate;
                float crackle = (white * 0.55f + Mathf.Sin(popPhase) * 0.45f) * popEnv * 0.95f;

                raw[i] = Mathf.Clamp((float)System.Math.Tanh((roar * 0.95f + crackle) * 1.15f), -1f, 1f);
            }

            float[] loop = new float[n];
            for (int i = 0; i < n; i++) loop[i] = raw[i];
            for (int i = 0; i < fadeN; i++)
            {
                float a = i / (float)fadeN;
                loop[i] = loop[i] * Mathf.Sin(a * Mathf.PI * 0.5f) + raw[n + i] * Mathf.Cos(a * Mathf.PI * 0.5f);
            }
            return MakeClip("Town_FireLoop", loop, rate);
        }

        static float EdgeFade(int i, int n, int rate)
        {
            int fade = Mathf.Max(1, Mathf.RoundToInt(rate * 0.005f));
            if (i < fade) return i / (float)fade;
            if (i > n - fade) return Mathf.Max(0f, (n - i) / (float)fade);
            return 1f;
        }

        static AudioClip MakeClip(string name, float[] data, int rate)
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
