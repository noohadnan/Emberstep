using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Emberstep
{
    public enum SiegePhase { Day, Dusk, Night, Dawn }

    /// <summary>
    /// Runs the Seven Nights mode: the quiet day, dusk, the waves of demons, and dawn once the last of them is dead.
    /// GameLoop creates it with the scene. It does nothing until a run starts in that mode.
    /// </summary>
    public class SiegeDirector : MonoBehaviour
    {
        /// <summary>
        /// Who comes in each wave, one row for each night. Dawn after the last row wins the run. The letters are DemonKind.Of:
        /// G gaki, W wolf, O oni, T tengu, S spider woman, Y ghost, K the oni king, F the nine-tailed dragon. Every night adds a kind and keeps the ones before,
        /// until the last, when she comes alone.
        /// </summary>
        static readonly string[][] Nights =
        {
            new[] { "GGG", "GGGG", "GGGGGG" },
            new[] { "GGW", "GWWW", "GGGWW", "GWGWWW" },
            new[] { "GGGW", "OGG", "GOGWWW" },
            new[] { "GGGT", "WOWG", "TTGG", "K" },
            new[] { "GWGWG", "SGG", "OTTG", "GSOWWGT" },
            new[] { "YGGG", "WWYWT", "SGYO", "TOYY", "GSOYWWGT" },
            new[] { "F" },
        };

        /// <summary>Who is new each night.</summary>
        static readonly string[] Heralds = { "THE GAKI ARE HUNGRY", "THE WOLVES HUNT", "THE ONI WALK", "THE TENGU DESCEND", "JOROGUMO SPINS HER WEB", "THE YUREI WEEP", "THE HORDE IS GONE. ONLY SHE IS LEFT" };

        const float DayLength = 120f, LastDayLength = 200f, // the last day is longer, to prepare
            DuskSeconds = 5f, DawnSeconds = 6f;
        const float WaveBreak = 4.5f;                     // long enough to drink a flask
        const int MostAlive = 12, AttackersAtOnce = 2;
        const float BlowGap = 0.65f;                      // seconds between two demons starting a blow

        public static SiegeDirector Instance { get; private set; }
        /// <summary>True from dusk until dawn has broken.</summary>
        public static bool IsNight => Instance != null && Instance._running && (Instance.Phase == SiegePhase.Dusk || Instance.Phase == SiegePhase.Night);

        public SiegePhase Phase { get; private set; }
        public int Night { get; private set; } = 1;
        public int Wave { get; private set; }
        public int Waves => Tonight.Length;
        public int DemonsLeft => _alive.Count + _coming.Count;
        public int Slain { get; private set; }
        public float SecondsToDusk => Mathf.Max(0f, DaySeconds - _clock);
        public IReadOnlyList<Demon> Alive => _alive;
        /// <summary>The night's great demon while it lives, for its health bar.</summary>
        public Demon Boss { get; private set; }

        /// <summary>Something to put on screen: the words, and how long they stay.</summary>
        public event Action<string, float> Announced;

        /// <summary>Raised when the day turns: dusk, night, dawn, or a new morning.</summary>
        public event Action<SiegePhase> Turned;
        public event Action<int> WaveBegan;
        /// <summary>The dragon has moved on to her next stage.</summary>
        public event Action<int> StageBegan;
        /// <summary>The kinds in the wave that is on, as the table writes them.</summary>
        public string WaveLetters => Tonight[Mathf.Clamp(Wave, 1, Waves) - 1];
        public Offerings Offerings { get; private set; }
        public event Action<Blessing> Blessed;

        /// <summary>The blessings to choose from while GameLoop is in Choosing.</summary>
        public Blessing[] Offer { get; private set; } = Array.Empty<Blessing>();
        public int LastNight => Nights.Length;

        readonly List<Demon> _alive = new List<Demon>();
        readonly Queue<DemonKind> _coming = new Queue<DemonKind>();
        NightSky _sky;
        TownPaths _paths;
        TownCurfew _curfew;
        SiegeAudio _audio;
        bool _running;
        TownRuin _ruin;
        int _refused, _expected, _fallen;
        float _clock, _spawnIn, _nextBlow, _playedBefore;

        float DaySeconds => Night == LastNight ? LastDayLength : DayLength;
        string[] Tonight => Nights[Mathf.Min(Night, Nights.Length) - 1];

        void Awake()
        {
            Instance = this;
            Offerings = gameObject.AddComponent<Offerings>(); // before telemetry looks for it
        }

        void Start()
        {
            GameLoop.Instance.StateChanged += OnStateChanged;
            _sky = gameObject.AddComponent<NightSky>();
            gameObject.AddComponent<TownGlow>();
            _ruin = gameObject.AddComponent<TownRuin>();
            var support = new GameObject("SiegeSupport");
            support.transform.SetParent(transform, false);
            _paths = support.AddComponent<TownPaths>();
            _curfew = support.AddComponent<TownCurfew>();
            _audio = support.AddComponent<SiegeAudio>();
            support.AddComponent<MobVoices>();
            // These three answer the hero's sword in the sandbox as well
            support.AddComponent<SwordMarks>();
            support.AddComponent<BreakableProps>();
            support.AddComponent<VillagerReactions>();
        }

        void OnDestroy()
        {
            if (GameLoop.Instance != null) GameLoop.Instance.StateChanged -= OnStateChanged;
            if (Instance == this) Instance = null;
        }

        void OnStateChanged(RunState state)
        {
            if (!GameLoop.Instance.Siege) return;
            if (state == RunState.Lost || state == RunState.Won)
            {
                SiegeSave.Clear(); // a finished run can't be continued
                _audio.SetIntensity(0f);
                return;
            }
            if (state != RunState.Running || _running) return;
            _running = true;
            if (GameLoop.Instance.Resuming && SiegeSave.TryLoad(out var saved))
            {
                Night = Mathf.Min(saved.day, Nights.Length);
                Slain = saved.demonsSlain;
                _playedBefore = saved.secondsPlayed;
                PlayerController3D.Hero.Resume(saved);
            }
            else SiegeSave.Clear();
            // The sandbox's opponent and practice dummy take no part in this mode
            foreach (var duelist in FindObjectsByType<Duelist3D>()) duelist.gameObject.SetActive(false);
            foreach (var dummy in FindObjectsByType<TrainingDummy3D>()) dummy.enabled = false;
            Enter(SiegePhase.Day);
        }

        void Update()
        {
            if (!_running || GameLoop.Instance.State != RunState.Running) return;
            _clock += Time.deltaTime;
            switch (Phase)
            {
                case SiegePhase.Day:
                    // One blessing for each night survived. The day is saved first, so a choice left open is asked again
                    if (PlayerController3D.Hero.Blessings.Count < Night - 1)
                    {
                        Offer = Blessing.Offer((ICollection<string>)PlayerController3D.Hero.Blessings, Slain * 31 + Night);
                        GameLoop.Instance.BeginChoice();
                        break;
                    }
                    if (_clock >= DaySeconds || NightCalled()) Enter(SiegePhase.Dusk);
                    break;

                case SiegePhase.Dusk:
                    Darken(Mathf.SmoothStep(0f, 1f, _clock / DuskSeconds), 0f);
                    _paths.SetGoal(PlayerController3D.Hero.transform.position); // so the way is known before the first one rises
                    if (_clock >= DuskSeconds) Enter(SiegePhase.Night);
                    break;

                case SiegePhase.Night:
                    RunWaves();
                    _ruin.Advance(Mathf.Max(_clock / 100f, Passed));
                    break;

                case SiegePhase.Dawn:
                    Darken(1f - Mathf.SmoothStep(0f, 1f, _clock / DawnSeconds), 1f);
                    if (_clock < DawnSeconds) break;
                    if (Night >= Nights.Length) { GameLoop.Instance.Win(); break; }
                    Night++;
                    Save();
                    Enter(SiegePhase.Day);
                    break;
            }
        }

        /// <summary>How much of the night's work is done. On the last night that is how much of her strength is gone.</summary>
        float Passed => Boss is FoxDragon fox ? 1f - fox.HealthFraction : _fallen / (float)_expected;

        public void Say(string text, float seconds) => Announced?.Invoke(text, seconds);

        public void Entered(FoxDragon fox)
        {
            _sky.Show(1f, Passed);
            StageBegan?.Invoke(fox.Stage);
        }

        /// <summary>The hero has chosen. The day begins.</summary>
        public void Choose(Blessing blessing)
        {
            if (GameLoop.Instance.State != RunState.Choosing) return;
            PlayerController3D.Hero.Bless(blessing.Id);
            Save();
            Blessed?.Invoke(blessing);
            GameLoop.Instance.EndChoice();
        }

        void Darken(float night, float passed)
        {
            _sky.Show(night, passed);
            _audio.SetNight(night);
            AudioSynthManager.Instance?.SetNight(night);
        }

        void Save()
        {
            var hero = PlayerController3D.Hero;
            SiegeSave.Save(new SiegeProgress
            {
                day = Night, health = hero.Health, flasks = hero.Flasks, ember = hero.Ember, weapon = Array.IndexOf(Armory.All, hero.Weapon),
                blessings = new List<string>(hero.Blessings).ToArray(), demonsSlain = Slain, secondsPlayed = _playedBefore + GameLoop.Instance.ElapsedRunTime
            });
        }

        static bool NightCalled() =>
            (Keyboard.current != null && Keyboard.current.nKey.wasPressedThisFrame) || (Gamepad.current != null && Gamepad.current.selectButton.wasPressedThisFrame);

        void Enter(SiegePhase phase)
        {
            Phase = phase;
            _clock = 0f;
            switch (phase)
            {
                case SiegePhase.Day:
                    Darken(0f, 0f);
                    _ruin.ShowMorning(Night);
                    FoxFire.Bite = 1f;
                    if (Night == LastNight) Offerings.SetOut();
                    Announced?.Invoke(Night == LastNight ? "THE LAST DAY  ·  GATHER THE THREE OFFERINGS" : $"DAY {Night}", Night == LastNight ? 5f : 2.4f);
                    break;
                case SiegePhase.Dusk:
                    Offerings.Clear();
                    Announced?.Invoke("NIGHT FALLS", 3f);
                    _audio.PlayNightHorn();
                    _curfew.SendHome(DuskSeconds - 0.5f);
                    break;
                case SiegePhase.Night:
                    Darken(1f, 0f);
                    _fallen = _expected = 0;
                    _ruin.BeginNight(Night);
                    foreach (var wave in Tonight) _expected += wave.Length;
                    Announced?.Invoke(Heralds[Mathf.Min(Night, Heralds.Length) - 1], 2.6f);
                    BeginWave(1);
                    break;
                case SiegePhase.Dawn:
                    _ruin.EndNight();
                    _curfew.ReturnToStreets(DawnSeconds);
                    _audio.PlayDawnBell();
                    _audio.SetIntensity(0f);
                    PlayerController3D.Hero.RestAtDawn();
                    SiegeSave.RecordNight(Night);
                    Announced?.Invoke("DAWN BREAKS", 3.5f);
                    break;
            }
            Turned?.Invoke(phase);
        }

        // ---- Waves ---------------------------------------------------------------------------------------------

        void BeginWave(int wave)
        {
            Wave = wave;
            WaveBegan?.Invoke(wave);
            foreach (char letter in Tonight[wave - 1]) _coming.Enqueue(DemonKind.Of(letter));
            _spawnIn = wave == 1 && WaveLetters != "F" ? 0.5f : WaveBreak;
            if (wave > 1) Announced?.Invoke(Tonight[wave - 1] == "K" ? "THE KING HAS COME" : "THEY COME AGAIN", 2f);
        }

        void RunWaves()
        {
            var hero = PlayerController3D.Hero;
            _paths.SetGoal(hero.transform.position);
            if (hero.Health <= 0f) return; // no dawn for the fallen
            _audio.SetIntensity(_alive.Count == 0 ? 0f : Boss is FoxDragon fox ? 0.6f + 0.13f * fox.Stage : 0.25f + _alive.Count / 12f + (1f - hero.HealthFraction) * 0.4f);
            if (_coming.Count > 0)
            {
                _spawnIn -= Time.deltaTime;
                if (_spawnIn > 0f || _alive.Count >= MostAlive) return;
                Vector3 place;
                if (_coming.Peek() == DemonKind.Dragon) FoxDragon.Open(hero.transform.position + hero.transform.forward * 13f, out place);
                else if (!FindPlace(out place)) return; // try again next frame
                _spawnIn = UnityEngine.Random.Range(0.4f, 0.9f);
                var demon = Demon.Raise(_coming.Dequeue(), place, transform);
                if (demon.Kind.Boss) Boss = demon;
                _alive.Add(demon);
                return;
            }
            if (_alive.Count > 0) return;
            if (Wave < Waves) BeginWave(Wave + 1); else Enter(SiegePhase.Dawn);
        }

        /// <summary>A demon has died: it no longer counts, though its body is still falling.</summary>
        public void Fell(Demon demon)
        {
            if (!_alive.Remove(demon)) return;
            Slain++;
            _fallen++;
            if (demon == Boss) Boss = null;
            _sky.Show(1f, Mathf.Clamp01(_fallen / (float)_expected)); // the moon crosses the sky as they die
        }

        /// <summary>More demons for the wave that is on, called by a boss.</summary>
        public void Reinforce(string letters)
        {
            foreach (char letter in letters) _coming.Enqueue(DemonKind.Of(letter));
            _expected += letters.Length;
        }

        /// <summary>Asks to start a blow. Only a few demons strike at once, and never two in the same instant.</summary>
        public bool MayStrike()
        {
            if (Time.time < _nextBlow) return false;
            int busy = 0;
            foreach (var d in _alive) if (d.Attacking) busy++;
            if (busy >= AttackersAtOnce) return false;
            _nextBlow = Time.time + BlowGap;
            return true;
        }

        /// <summary>Open ground a short walk from the hero. Most demons rise unseen, but some come up in plain view.</summary>
        public bool FindPlace(out Vector3 place)
        {
            var eye = UnityEngine.Random.value < 0.65f ? Camera.main : null;
            float nearest = Mathf.Max(1.6f, 8f - _refused * 0.1f); // a hero in a closed yard is no safer: they come up inside it
            if (SpawnPicker.TryPick(PlayerController3D.Hero.transform.position, _refused > 60 ? null : eye, nearest, 14f, out place)
                && place.magnitude < 90f                                    // inside the town wall
                && _paths.DistanceFrom(place) < 26f + _refused * 0.5f)      // not across the canal, unless there is nowhere better
            {
                _refused = 0;
                return true;
            }
            _refused++;
            return false;
        }
    }
}
