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
        Lost
    }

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

        float _comboTimer;

        public event Action<RunState> StateChanged;
        public event Action<Vector3, int, bool, int> DummyHit; // worldPos, damage, isHeavy, combo
        public event Action<Vector3> HeavyGroundSlam;
        public event Action<int> ScoreChanged;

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

        public void StartRun()
        {
            if (State != RunState.Ready) return;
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

        public void RecordDummyHit(Vector3 worldPos, int damage, bool isHeavy)
        {
            if (State != RunState.Running) return;
            TotalHits++;
            ComboCount++;
            _comboTimer = comboResetSeconds;
            if (ComboCount > BestCombo) BestCombo = ComboCount;
            LastHitDamage = damage;
            TotalDamage += damage;
            if (TotalDamage > BestScore)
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
            ScoreChanged?.Invoke(TotalDamage);
        }

        public void RestartRun()
        {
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
