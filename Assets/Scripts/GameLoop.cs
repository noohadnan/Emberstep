using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Emberstep
{
    public enum RunState
    {
        Ready,
        Running,
        Paused,
        Won,
        Lost,
        Choosing // a blessing, at dawn: the town goes on but the hero stands still
    }

    /// <summary>Everything in a duel worth a sound, a spark or a word on screen.</summary>
    public enum CombatMoment { Parry, Block, GuardBreak, Hurt, PerfectDodge, Peril, Glint, Art, Heal, Swap, Finisher, Denied, HeroFell, DuelistFell }

    /// <summary>
    /// Single run-state owner for the greatsword combat sandbox.
    /// In sandbox mode, players freely test idle, run, jump, dodge roll, light melee, and heavy melee
    /// against the Training Dummy, with live combo/damage tracking and instant reset.
    /// </summary>
    public class GameLoop : MonoBehaviour
    {
        public static GameLoop Instance { get; private set; }

        [Header("Sandbox Session")]
        [SerializeField] float comboResetSeconds = 3.2f;

        public RunState State { get; private set; } = RunState.Ready;
        public int TotalHits { get; private set; }
        public int ComboCount { get; private set; }
        public int BestCombo { get; private set; }
        public int TotalDamage { get; private set; }
        public int LastHitDamage { get; private set; }
        public int Score => TotalDamage;
        public int BestScore { get; private set; }
        public float ElapsedRunTime { get; private set; }

        public Fighter Duelist { get; private set; }
        public int DuelsWon { get; private set; }
        public int Parries { get; private set; }

        /// <summary>True when this run is the Seven Nights mode instead of the sandbox.</summary>
        public bool Siege { get; private set; }

        /// <summary>True when the run picks up a saved one instead of starting on day 1.</summary>
        public bool Resuming { get; private set; }

        static bool _siegeAgain; // carries "try again" across the scene reload

        float _comboTimer;

        public event Action<RunState> StateChanged;
        public event Action<Vector3, int, bool, int> DummyHit; // worldPos, damage, isHeavy, combo
        public event Action<Vector3> HeavyGroundSlam;
        public event Action<int> ScoreChanged;

        public event Action<CombatMoment, Vector3> Moment;
        public event Action<Fighter> DuelStarted;
        public event Action<bool> DuelEnded; // true when the hero won
        public event Action<Weapon> WeaponChanged;
        public event Action SandboxReset;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            Time.timeScale = 1f;
            BestScore = PlayerPrefs.GetInt("Sandbox_BestDamage", 0);
            gameObject.AddComponent<SiegeDirector>();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => _siegeAgain = false;

        System.Collections.IEnumerator Start()
        {
            if (!_siegeAgain) yield break;
            _siegeAgain = false;
            yield return null; // once everyone is listening
            StartRun(siege: true);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            Time.timeScale = 1f;
        }

        void Update()
        {
            if (State != RunState.Running) return;
            ElapsedRunTime += Time.deltaTime;
            if (ComboCount > 0)
            {
                _comboTimer -= Time.deltaTime;
                if (_comboTimer <= 0f)
                {
                    ComboCount = 0;
                    ScoreChanged?.Invoke(TotalDamage);
                }
            }
        }

        public void StartRun(bool siege = false, bool resume = false)
        {
            if (State != RunState.Ready) return;
            Siege = siege;
            Resuming = siege && resume;
            TotalHits = 0;
            ComboCount = 0;
            TotalDamage = 0;
            LastHitDamage = 0;
            ElapsedRunTime = 0f;
            Time.timeScale = 1f;
            SetState(RunState.Running);
            ScoreChanged?.Invoke(TotalDamage);
        }

        public void TogglePause()
        {
            if (State == RunState.Running)
            {
                Time.timeScale = 0f;
                SetState(RunState.Paused);
            }
            else if (State == RunState.Paused)
            {
                ResumeRun();
            }
        }

        public void ResumeRun()
        {
            if (State != RunState.Paused) return;
            Time.timeScale = 1f;
            SetState(RunState.Running);
        }

        public void BeginChoice()
        {
            if (State == RunState.Running) SetState(RunState.Choosing);
        }

        public void EndChoice()
        {
            if (State == RunState.Choosing) SetState(RunState.Running);
        }

        public void RecordDummyHit(Vector3 worldPos, int damage, bool isHeavy)
        {
            if (State != RunState.Running) return;
            TotalHits++;
            ComboCount++;
            _comboTimer = comboResetSeconds;
            if (ComboCount > BestCombo) BestCombo = ComboCount;
            LastHitDamage = damage;
            TotalDamage += damage;
            if (!Siege && TotalDamage > BestScore) // the record belongs to the sandbox
            {
                BestScore = TotalDamage;
                PlayerPrefs.SetInt("Sandbox_BestDamage", BestScore);
            }
            DummyHit?.Invoke(worldPos, damage, isHeavy, ComboCount);
            ScoreChanged?.Invoke(TotalDamage);
        }

        public void NotifyHeavyGroundSlam(Vector3 impactPos)
        {
            if (State != RunState.Running) return;
            HeavyGroundSlam?.Invoke(impactPos);
        }

        public void Notify(CombatMoment moment, Vector3 pos)
        {
            if (State == RunState.Running) Moment?.Invoke(moment, pos);
        }

        public void NotifyWeapon(Weapon weapon, Vector3 pos)
        {
            Notify(CombatMoment.Swap, pos);
            WeaponChanged?.Invoke(weapon);
        }

        public void RecordParry() => Parries++;

        public void BeginDuel(Fighter duelist)
        {
            if (Duelist != null || State != RunState.Running) return;
            Duelist = duelist;
            DuelStarted?.Invoke(duelist);
        }

        public void EndDuel(bool won)
        {
            if (Duelist == null) return;
            Duelist = null;
            if (won) DuelsWon++;
            DuelEnded?.Invoke(won);
        }

        public void Win()
        {
            if (State != RunState.Running) return;
            SetState(RunState.Won);
        }

        public void Lose()
        {
            if (State != RunState.Running) return;
            SetState(RunState.Lost);
        }

        public void SetBestScoreFromCloud(int cloudBest)
        {
            if (cloudBest > BestScore)
            {
                BestScore = cloudBest;
                PlayerPrefs.SetInt("Sandbox_BestDamage", BestScore);
            }
        }

        public void ResetSandboxStats()
        {
            TotalHits = 0;
            ComboCount = 0;
            TotalDamage = 0;
            LastHitDamage = 0;
            DuelsWon = 0;
            Parries = 0;
            EndDuel(false);
            SandboxReset?.Invoke();
            ScoreChanged?.Invoke(TotalDamage);
        }

        public void RestartRun()
        {
            _siegeAgain = Siege;
            Time.timeScale = 1f;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        public void ReturnToTitle()
        {
            Time.timeScale = 1f;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        void SetState(RunState next)
        {
            if (State == next) return;
            State = next;
            StateChanged?.Invoke(State);
        }
    }
}
