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
                GameLoop.Instance.Moment += OnMoment;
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
                GameLoop.Instance.Moment -= OnMoment;
            }

            // LIFO teardown of any open gameplay/screen frames on scene reload (never exit session here)
            ClosePauseOverlay(Outcome.Abandoned);
            CloseGameplayStack(Outcome.Abandoned);
            CloseTitle(Outcome.Abandoned);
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
                    else
                    {
                        CloseTitle(Outcome.Completed);
                        OpenGameplayStack();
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
                    break;

                case RunState.Lost:
                    ClosePauseOverlay(Outcome.Failed);
                    CloseGameplayStack(Outcome.Failed);
                    break;
            }
        }

        void Update()
        {
            if (!_hudOpen || _pauseOverlayOpen || _duelOpen || PlayerController3D.Hero == null) return;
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

        void OnMoment(CombatMoment moment, Vector3 point)
        {
            string id = moment switch
            {
                CombatMoment.Sunfall => "ability_sunfall",
                CombatMoment.Tidefall => "ability_tidefall",
                CombatMoment.Faultline => "ability_faultline",
                CombatMoment.Stormstep => "ability_stormstep",
                CombatMoment.Firefront => "ability_firefront",
                CombatMoment.Breaker => "ability_breaker",
                CombatMoment.Freeze => "ability_freeze",
                CombatMoment.Rampart => "ability_rampart",
                CombatMoment.RampartPush => "ability_rampart_push",
                CombatMoment.Discharge => "ability_discharge",
                _ => null
            };
            if (id != null) Events.SendPowerupUsed(id, "combat");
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

        void CloseGameplayStack(Outcome outcome)
        {
            CloseDuel(outcome);
            CloseWard(outcome);
            if (_hudOpen)
            {
                _hudOpen = false;
                Events.ExitScreen(outcome);
            }
            if (_attemptOpen)
            {
                _attemptOpen = false;
                long score = GameLoop.Instance != null ? GameLoop.Instance.TotalDamage : 0;
                Events.ExitAttempt(outcome, score: score);
            }
            if (_playOpen)
            {
                _playOpen = false;
                Events.ExitPlay(outcome);
            }
        }
    }
}
