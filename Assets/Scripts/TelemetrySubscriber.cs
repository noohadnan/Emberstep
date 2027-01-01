using Unity.Insights.Events;
using UnityEngine;

namespace Emberstep
{
    /// <summary>
    /// Greenfield Insights Events telemetry subscriber.
    /// Configures Events once at BeforeSceneLoad, opens the session on first routed screen/event,
    /// and maintains strict LIFO context pairing across GameLoop state transitions.
    /// </summary>
    public class TelemetrySubscriber : MonoBehaviour
    {
        static bool _configured;
        static bool _sessionOpen;

        bool _titleOpen;
        bool _playOpen;
        bool _attemptOpen;
        bool _hudOpen;
        bool _pauseOverlayOpen;
        bool _duelOpen;
        bool _blessingOpen;
        bool _resultOpen;
        bool _waveOpen;        // a wave of demons, or the king
        int _slainBefore;      // demons killed before this night began
        string _ward;          // the ward phase that is open
        string _wardAhead;     // the ward the hero has just stepped into
        float _wardSince;
        const float WardSettle = 2f; // seconds in a ward before it counts, so street corners don't flicker

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            _configured = false;
            _sessionOpen = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void BootstrapConfigure()
        {
            if (_configured) return;
            _configured = true;

            Events.Configure()
                .WithSandbox(Debug.isDebugBuild || Application.isEditor)
                .Add(Collectors.Log())
                .Add(Collectors.GameTelemetry())
                .Apply();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void FallbackOpenSession()
        {
            EnsureSessionOpen();
        }

        static void EnsureSessionOpen()
        {
            if (!_configured) BootstrapConfigure();
            if (_sessionOpen) return;
            _sessionOpen = true;
            Events.EnterSession();
        }

        void Start()
        {
            EnsureSessionOpen();
            if (GameLoop.Instance != null)
            {
                GameLoop.Instance.StateChanged += OnStateChanged;
                GameLoop.Instance.DuelStarted += OnDuelStarted;
                GameLoop.Instance.DuelEnded += OnDuelEnded;
                GameLoop.Instance.WeaponChanged += OnWeaponChanged;
                if (SiegeDirector.Instance != null)
                {
                    SiegeDirector.Instance.Turned += OnTurned;
                    SiegeDirector.Instance.WaveBegan += OnWaveBegan;
                    SiegeDirector.Instance.StageBegan += OnStageBegan;
                    SiegeDirector.Instance.Offerings.Taken += OnOffering;
                    SiegeDirector.Instance.Blessed += OnBlessed;
                }
                if (GameLoop.Instance.State == RunState.Ready)
                    OpenTitle();
            }
        }

        void OnDestroy()
        {
            if (GameLoop.Instance != null)
            {
                GameLoop.Instance.StateChanged -= OnStateChanged;
                GameLoop.Instance.DuelStarted -= OnDuelStarted;
                GameLoop.Instance.DuelEnded -= OnDuelEnded;
                GameLoop.Instance.WeaponChanged -= OnWeaponChanged;
            }

            if (SiegeDirector.Instance != null)
            {
                SiegeDirector.Instance.Turned -= OnTurned;
                SiegeDirector.Instance.WaveBegan -= OnWaveBegan;
                SiegeDirector.Instance.StageBegan -= OnStageBegan;
                if (SiegeDirector.Instance.Offerings != null) SiegeDirector.Instance.Offerings.Taken -= OnOffering;
                SiegeDirector.Instance.Blessed -= OnBlessed;
            }

            // LIFO teardown of any open gameplay/screen frames on scene reload (never exit session here)
            ClosePauseOverlay(Outcome.Abandoned);
            CloseBlessing(Outcome.Abandoned);
            CloseGameplayStack(Outcome.Abandoned);
            CloseTitle(Outcome.Abandoned);
            CloseResult();
        }

        void OnStateChanged(RunState next)
        {
            EnsureSessionOpen();
            switch (next)
            {
                case RunState.Ready:
                    ClosePauseOverlay(Outcome.Abandoned);
                    CloseGameplayStack(Outcome.Abandoned);
                    OpenTitle();
                    break;

                case RunState.Running:
                    if (_pauseOverlayOpen)
                    {
                        ClosePauseOverlay(Outcome.Completed);
                    }
                    else if (_blessingOpen) CloseBlessing(Outcome.Completed);
                    else
                    {
                        CloseTitle(Outcome.Completed);
                        if (!GameLoop.Instance.Siege) OpenGameplayStack(); // Seven Nights opens an attempt each morning, in OnTurned
                    }
                    break;

                case RunState.Choosing:
                    if (!_blessingOpen)
                    {
                        _blessingOpen = true;
                        Events.EnterScreen("scr_blessing", NavDirection.DrillIn, overlay: true);
                    }
                    break;

                case RunState.Paused:
                    if (!_pauseOverlayOpen)
                    {
                        _pauseOverlayOpen = true;
                        Events.EnterScreen("scr_pause", NavDirection.DrillIn, overlay: true);
                    }
                    break;

                case RunState.Won:
                    ClosePauseOverlay(Outcome.Completed);
                    CloseGameplayStack(Outcome.Completed);
                    OpenResult();
                    break;

                case RunState.Lost:
                    ClosePauseOverlay(Outcome.Failed);
                    CloseGameplayStack(Outcome.Failed, WhoKilledTheHero());
                    OpenResult();
                    break;
            }
        }

        // ---- Seven Nights ----------------------------------------------------------------------

        /// <summary>Each morning closes the night before and opens the next: one attempt for every day and night.</summary>
        void OnTurned(SiegePhase phase)
        {
            if (phase == SiegePhase.Dawn) CloseWave(Outcome.Completed);
            if (phase != SiegePhase.Day) return;
            EnsureSessionOpen();
            CloseTitle(Outcome.Completed);
            CloseNight(Outcome.Completed, null);
            if (!_playOpen)
            {
                _playOpen = true;
                Events.EnterPlay("mode_seven_nights");
            }
            _slainBefore = SiegeDirector.Instance.Slain;
            _attemptOpen = true;
            Events.EnterAttempt("node_night_" + SiegeDirector.Instance.Night, difficulty: "siege");
            _hudOpen = true;
            Events.EnterScreen("scr_siege_hud", NavDirection.DrillIn, overlay: false);
        }

        void OnWaveBegan(int wave)
        {
            if (!_hudOpen) return;
            CloseWave(Outcome.Completed);
            CloseWard(Outcome.Completed); // reopens by itself at dawn
            var siege = SiegeDirector.Instance;
            _waveOpen = true;
            Events.EnterPhase(siege.WaveLetters == "K" ? "phase_boss_king" : siege.WaveLetters == "F" ? "phase_boss_fox_1" : "phase_wave_" + wave);
        }

        /// <summary>The dragon's three stages are phases of their own, to see which one ends most runs.</summary>
        void OnStageBegan(int stage)
        {
            if (!_waveOpen) return;
            Events.ExitPhase(Outcome.Completed);
            Events.EnterPhase("phase_boss_fox_" + stage);
        }

        void OnOffering(string id) => Events.SendSelectionChanged("offering", id);

        void OnBlessed(Blessing blessing) => Events.SendSelectionChanged("blessing", blessing.TelemetryId);

        static string WhoKilledTheHero()
        {
            var by = PlayerController3D.Hero != null ? PlayerController3D.Hero.LastStruckBy as Demon : null;
            return by != null ? "slain_by_" + by.Kind.Model.ToLowerInvariant() : null;
        }

        void CloseWave(Outcome outcome)
        {
            if (!_waveOpen) return;
            _waveOpen = false;
            Events.ExitPhase(outcome);
        }

        void CloseBlessing(Outcome outcome)
        {
            if (!_blessingOpen) return;
            _blessingOpen = false;
            Events.ExitScreen(outcome);
        }

        void OpenResult()
        {
            if (_resultOpen || !GameLoop.Instance.Siege) return;
            _resultOpen = true;
            Events.EnterScreen("scr_siege_result", NavDirection.Replace, overlay: false);
        }

        void CloseResult()
        {
            if (!_resultOpen) return;
            _resultOpen = false;
            Events.ExitScreen(Outcome.Completed);
        }

        void Update()
        {
            if (!_hudOpen || _pauseOverlayOpen || _blessingOpen || _waveOpen || _duelOpen || PlayerController3D.Hero == null) return;
            string ward = TownLife.WardAt(PlayerController3D.Hero.transform.position);
            if (ward != _wardAhead) { _wardAhead = ward; _wardSince = Time.time; }
            if (ward == _ward || (_ward != null && Time.time - _wardSince < WardSettle)) return;
            CloseWard(Outcome.Completed);
            _ward = ward;
            Events.EnterPhase("phase_ward_" + ward);
        }

        void CloseWard(Outcome outcome)
        {
            if (_ward == null) return;
            _ward = null;
            Events.ExitPhase(outcome);
        }

        void OnDuelStarted(Fighter duelist)
        {
            if (_duelOpen || !_hudOpen) return;
            CloseWard(Outcome.Completed); // reopens by itself once the duel is over
            _duelOpen = true;
            Events.EnterPhase(duelist.Weapon.DuelPhaseId);
        }

        void OnDuelEnded(bool won) => CloseDuel(won ? Outcome.Completed : Outcome.Failed);

        void CloseDuel(Outcome outcome)
        {
            if (!_duelOpen) return;
            _duelOpen = false;
            Events.ExitPhase(outcome);
        }

        void OnWeaponChanged(Weapon weapon) => Events.SendSelectionChanged("weapon", weapon.TelemetryId);

        void OpenTitle()
        {
            if (_titleOpen) return;
            _titleOpen = true;
            Events.EnterScreen("scr_title", NavDirection.Replace, overlay: false);
        }

        void CloseTitle(Outcome outcome)
        {
            if (!_titleOpen) return;
            _titleOpen = false;
            Events.ExitScreen(outcome);
        }

        void OpenGameplayStack()
        {
            if (!_playOpen)
            {
                _playOpen = true;
                Events.EnterPlay("mode_sandbox");
            }
            if (!_attemptOpen)
            {
                _attemptOpen = true;
                Events.EnterAttempt("node_courtyard_sandbox", difficulty: "sandbox");
            }
            if (!_hudOpen)
            {
                _hudOpen = true;
                Events.EnterScreen("scr_sandbox_hud", NavDirection.DrillIn, overlay: false);
            }
        }

        void ClosePauseOverlay(Outcome outcome)
        {
            if (!_pauseOverlayOpen) return;
            _pauseOverlayOpen = false;
            Events.ExitScreen(outcome);
        }

        void CloseGameplayStack(Outcome outcome, string reason = null)
        {
            CloseNight(outcome, reason);
            if (_playOpen)
            {
                _playOpen = false;
                Events.ExitPlay(outcome, reason);
            }
        }

        /// <summary>Everything inside the play context: the phase, the HUD and the attempt.</summary>
        void CloseNight(Outcome outcome, string reason)
        {
            CloseDuel(outcome);
            CloseWave(outcome);
            CloseWard(outcome);
            if (_hudOpen)
            {
                _hudOpen = false;
                Events.ExitScreen(outcome);
            }
            if (_attemptOpen)
            {
                _attemptOpen = false;
                bool siege = GameLoop.Instance != null && GameLoop.Instance.Siege && SiegeDirector.Instance != null;
                long score = siege ? SiegeDirector.Instance.Slain - _slainBefore : GameLoop.Instance != null ? GameLoop.Instance.TotalDamage : 0; // demons killed, or damage dealt
                Events.ExitAttempt(outcome, reason, score: score);
            }
        }
    }
}
