using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace Emberstep
{
    /// <summary>
    /// The hero. Reads input and decides what the shared Fighter body does: weapon strings that flow into each other,
    /// hold-to-guard with a parry on the first instant, sidesteps and rolls that slip through attacks, plunging attacks,
    /// weapon switching mid-string, and a weapon art paid for with Ember earned by fighting well.
    /// </summary>
    public partial class PlayerController3D : Fighter
    {
        enum Want { None, Light, Heavy, Dodge, Art, Heal, Swap, Sunfall, Support }

        [Header("Movement & Roll")]
        [SerializeField] float moveSpeed = 4.4f;
        [SerializeField] float lockedSpeed = 2.9f;
        [SerializeField] float jumpSpeed = 5.8f;
        [SerializeField] float rollSpeed = 5.8f;
        [SerializeField] float rollDuration = 0.66f;
        [SerializeField] float rollCooldown = 0.30f;
        [SerializeField] float stepSpeed = 6.0f;
        [SerializeField] float stepDuration = 0.36f;

        [Header("Mouse sword control")]
        [SerializeField, Range(0.001f, 0.015f)] float bladeSensitivity = 0.0055f;
        internal readonly BladeGesture Blade = new();
        internal bool Steering => Blade.Steering && Free && CurrentAction != HeroActionState.Block;
        internal bool MouseOnBlade => (Blade.Held && !Blade.Released) || _mouseFrame == Time.frameCount;
        int _mouseFrame = -1;
        float _stepLength, _stepDone, _evadeProgress;
        Vector3 _stepHeading;
        internal bool Threatening => Steering ? Blade.Weight > .08f && Blade.Progress < .65f && !Blade.Countering
            : Attacking && CurrentMove != null && Phase == StrikePhase.Windup;

        bool EvadeExit => (CurrentAction == HeroActionState.Step || CurrentAction == HeroActionState.Roll)
            && _evadeProgress >= .76f && _cc.isGrounded;

        [Header("Defence")]
        [SerializeField] float parryWindow = 0.20f;
        [SerializeField] float mashedParryWindow = 0.09f;
        [SerializeField] int maxFlasks = 3;
        [SerializeField] float flaskHeal = 45f;

        [Header("Ember")]
        [SerializeField] float artCost = 50f;

        [Header("Sunfall")]
        [SerializeField] float vaultCooldown = 6f;
        [SerializeField] float vaultRange = 8f;
        internal readonly SunfallCombo Combo = new();
        internal readonly SunfallFire Fire = new();
        float _vaultReady, _vaultStart, _vaultDistance;
        Transform _vaultTarget;
        Vector3 _vaultOrigin, _vaultDirection;
        public float VaultWait => Mathf.Max(0f, _vaultReady - Time.time);

        const float BufferSeconds = 0.35f, SheatheAfter = 7f, LockRange = 15f;

        readonly System.Collections.Generic.List<(InputAction action, System.Action<InputAction.CallbackContext> down, System.Action<InputAction.CallbackContext> up)> _bound = new();
        Vector2 _moveInput;
        Vector3 _home;
        Quaternion _homeRotation;
        Want _want;
        float _wantUntil, _rollCooldownTimer, _lastBlockPress = -9f, _blockPressedAt = -9f, _lastFight = -99f, _chainUntil;
        int _chain, _swapTo;
        bool _blockHeld, _dodgedStrike, _finishing;
        IStrikeTarget _lock;

        public Vector2 LookInput { get; private set; }
        public float Ember { get; private set; }
        public float EmberFraction => Ember / 100f;
        public float ArtCostFraction => artCost / 100f;
        public int Flasks { get; private set; }
        public Transform LockTarget => _lock != null && _lock.CanBeStruck ? _lock.Body : null;
        public static PlayerController3D Hero { get; private set; }

        protected override void Awake()
        {
            base.Awake();
            Hero = this;
            gameObject.AddComponent<ElementEffects>();
            _home = transform.position;
            _homeRotation = transform.rotation;
            Flasks = maxFlasks;
        }

        void Start()
        {
            if (GameLoop.Instance != null) { GameLoop.Instance.SandboxReset += OnSandboxReset; GameLoop.Instance.DuelStarted += OnDuelStarted; }
        }

        void OnDestroy()
        {
            if (GameLoop.Instance != null) { GameLoop.Instance.SandboxReset -= OnSandboxReset; GameLoop.Instance.DuelStarted -= OnDuelStarted; }
            if (_wall != null) Destroy(_wall.gameObject);
            if (_shelf != null) Destroy(_shelf.gameObject);
            if (Hero == this) Hero = null;
        }

        // ---- Input ---------------------------------------------------------------------------------------------

        protected override void OnEnable()
        {
            base.OnEnable();
            Bind("Player/Move", c => SetMoveInput(c.ReadValue<Vector2>()), c => SetMoveInput(Vector2.zero));
            Bind("Player/Look", c => LookInput = c.control.device is Gamepad ? c.ReadValue<Vector2>() : Vector2.zero, c => LookInput = Vector2.zero);
            Bind("Player/Jump", c => TriggerJump());
            Bind("Player/Attack", c =>
            {
                if (ExtraStrike()) return;
                if (c.control.device is not Mouse) Ask(Want.Light);
                else if (Playing) Blade.Press();
            });
            Bind("Player/Interact", c => Ask(Want.Heavy));
            Bind("Player/Sprint", c => Ask(Want.Dodge));
            Bind("Player/Crouch", c => Ask(Want.Dodge));
            Bind("Player/Block", c =>
            {
                if (c.control.device is Mouse mouse && Weapon.Dual && mouse.leftButton.isPressed) return;
                SetBlock(true);
            }, c => SetBlock(false));
            Bind("Player/LockOn", c => ToggleLock());
            Bind("Player/Sunfall", c => RequestUltimate());
            Bind("Player/Support", c => { if (Playing) Ask(Want.Support); });
            Bind("Player/Element", c => CycleElement());
            Bind("Player/WeaponArt", c => Ask(Want.Art));
            Bind("Player/Heal", c => Ask(Want.Heal));
            Bind("Player/NextWeapon", c => SelectWeapon((System.Array.IndexOf(Armory.All, Weapon) + 1) % Armory.All.Length));
            for (int i = 0; i < Armory.All.Length; i++) { int slot = i; Bind("Player/Weapon" + (i + 1), c => SelectWeapon(slot)); }
            Bind("UI/Cancel", c =>
            {
                if (GameLoop.Instance != null && (GameLoop.Instance.State == RunState.Running || GameLoop.Instance.State == RunState.Paused)) GameLoop.Instance.TogglePause();
            });
        }

        protected override void OnDisable()
        {
            ClearElements();
            Fire.Clear();
            if (Combo.Active) { Combo.Release(); EndAction(); }
            Blade.Cancel();
            base.OnDisable();
            foreach (var (action, down, up) in _bound)
            {
                action.performed -= down;
                if (up != null) action.canceled -= up;
            }
            _bound.Clear();
        }

        void Bind(string name, System.Action<InputAction.CallbackContext> down, System.Action<InputAction.CallbackContext> up = null)
        {
            var action = InputSystem.actions != null ? InputSystem.actions.FindAction(name) : null;
            if (action == null) return;
            action.performed += down;
            if (up != null) action.canceled += up;
            action.Enable();
            _bound.Add((action, down, up));
        }

        void Ask(Want want) { _want = want; _wantUntil = Time.time + BufferSeconds; }

        public void SetMoveInput(Vector2 input) => _moveInput = input;
        public void TriggerLightMelee() { if (!ExtraStrike()) Ask(Want.Light); }
        public void TriggerHeavyMelee() => Ask(Want.Heavy);
        public void TriggerRoll() => Ask(Want.Dodge);
        public void TriggerArt() => Ask(Want.Art);
        public void TriggerHeal() => Ask(Want.Heal);

        public void SelectWeapon(int slot)
        {
            if (slot < 0 || slot >= Armory.All.Length || Armory.All[slot] == Weapon) return;
            _swapTo = slot;
            Ask(Want.Swap);
        }

        public void SetBlock(bool held)
        {
            if (held && !_blockHeld)
            {
                _lastBlockPress = _blockPressedAt;
                _blockPressedAt = Time.time;
            }
            _blockHeld = held;
        }

        public void TriggerJump()
        {
            if (GameLoop.Instance != null && GameLoop.Instance.State == RunState.Ready)
            {
                GameLoop.Instance.StartRun();
                return;
            }
            if (Channeling || !Playing || !Free || !_cc.isGrounded) return;
            Blade.Cancel();
            CurrentAction = HeroActionState.Jump;
            _velocity.y = jumpSpeed;
            FeelAndVfxManager.Instance?.PlayJumpPuff(transform.position);
        }

        public void ToggleLock()
        {
            if (!Playing) return;
            _lock = LockTarget != null ? null : FindTarget(LockRange, 180f);
        }

        // ---- Choosing actions ----------------------------------------------------------------------------------

        bool Recovering => Attacking && Phase == StrikePhase.Recover;
        bool Committed => Attacking && (Phase == StrikePhase.Swing || (CurrentMove != null && CurrentMove.Armored && Phase == StrikePhase.Windup));

        const float DodgeCost = 16f, Winded = 6f;
        static float Cost(Move m) => (m.Heavy ? 17f : 8f);

        bool TryPerform(Want want)
        {
            if (Guard < Winded && (want == Want.Light || want == Want.Heavy || want == Want.Dodge)) return false; // out of breath: wait for it
            bool open = Free || Recovering;
            switch (want)
            {
                case Want.Light:
                    if (CurrentAction == HeroActionState.Jump) { Begin(Plunge()); return true; }
                    if (!open && !EvadeExit) return false;
                    _chain = Recovering || Time.time < _chainUntil ? (_chain + 1) % Weapon.Lights.Length : 0;
                    Begin(Play(Weapon.Lights[_chain]));
                    return true;

                case Want.Heavy:
                    if (CurrentAction == HeroActionState.Jump) { Begin(Plunge()); return true; }
                    if (!open && !EvadeExit) return false;
                    _chain = -1;
                    if (_lock is Fighter foe && foe.GuardBroken && foe.CanBeStruck && FlatDistance(foe.Body) < 4.5f || FindBroken(out foe))
                    {
                        _lock = foe;
                        _finishing = true;
                        Begin(Play(Weapon.Finisher));
                        GameLoop.Instance.Notify(CombatMoment.Finisher, foe.Chest);
                    }
                    else Begin(Play(Weapon.Heavy));
                    return true;

                case Want.Dodge:
                    if (CurrentAction == HeroActionState.Step) { Begin(Roll()); return true; } // a second press turns the sidestep into a roll
                    if (_rollCooldownTimer > 0f || (Committed && CurrentMove != null && CurrentMove.Armored) || !(open || Attacking || CurrentAction == HeroActionState.Heal)) return false;
                    _finishing = false;
                    Begin(LockTarget != null ? Sidestep() : Roll());
                    return true;

                case Want.Support:
                    return CastSupport();

                case Want.Sunfall:
                    if (!open || !_cc.isGrounded) return false;
                    if (VaultWait > 0f && !CanChain) return true;
                    if (Nature == Element.Lightning) { StartFlash(); return true; }
                    if (Nature == Element.Water || Nature == Element.Earth) { StartRitual(); return true; }
                    _openingCuts = 0;
                    Interrupt();
                    Blade.Cancel();
                    _finishing = false;
                    Combo.ResetLanding();
                    _vaultReady = Time.time + vaultCooldown;
                    _lastFight = _vaultStart = Time.time;
                    _vaultTarget = ElementMark(vaultRange + 1f, 32f);
                    _vaultDirection = GetCameraRelativeDirection(Vector2.up);
                    WeaponDrawn = true;
                    CurrentAction = HeroActionState.HeavyMelee;
                    ActionSeconds = 0.46f;
                    Phase = StrikePhase.Windup;
                    PhaseProgress = 0f;
                    CurrentMove = new Move
                    {
                        Clip = Weapon.Lights[0].Clip, Sunfall = true, Armored = true, Heavy = true,
                        Range = vaultRange + Weapon.Length, Arc = 105f, Damage = 15, GuardDamage = 55f,
                        Swing = 0.42f, Recover = 0.34f, HitAt = 0.65f
                    };
                    GameLoop.Instance.Notify(CombatMoment.Sunfall, Chest);
                    return true;

                case Want.Art:
                    if (!open) return false;
                    if (Ember < artCost) { GameLoop.Instance.Notify(CombatMoment.Denied, Chest); return true; }
                    Ember -= artCost;
                    GameLoop.Instance.Notify(CombatMoment.Art, Chest);
                    Begin(Art());
                    return true;

                case Want.Heal:
                    if (!Free) return false;
                    if (Flasks <= 0 || Health >= maxHealth) { GameLoop.Instance.Notify(CombatMoment.Denied, Chest); return true; }
                    Begin(Heal());
                    return true;

                case Want.Swap:
                    if (!open) return false;
                    bool flowing = Recovering;
                    Blade.Cancel();
                    Equip(Armory.All[_swapTo]);
                    GameLoop.Instance.NotifyWeapon(Weapon, Chest);
                    _chain = -1;
                    WeaponDrawn = true;
                    _lastFight = Time.time;
                    if (flowing) Begin(Play(Weapon.Entry)); // switching inside a string is itself an attack
                    return true;
            }
            return true;
        }

        void LeaveEvade()
        {
            if (EvadeExit) _rollCooldownTimer = CurrentAction == HeroActionState.Roll ? rollCooldown : .1f;
        }

        void Begin(IEnumerator action)
        {
            LeaveEvade();
            Interrupt();
            Blade.Cancel();
            _dodgedStrike = false;
            StartCoroutine(action);
        }

        IEnumerator Play(Move m)
        {
            _lastFight = Time.time;
            Exert(_finishing ? 0f : Cost(m));
            return Attack(m, m.Windup * Weapon.Heft, m.Recover * Weapon.Heft);
        }

        protected override void EndAction()
        {
            if (Attacking) { _chainUntil = Time.time + 0.6f; _lastFight = Time.time; }
            _finishing = false;
            base.EndAction();
        }

        void OnApplicationFocus(bool focused)
        {
            if (!focused) Blade.Cancel();
        }

        void HandleBlade()
        {
            if (!Blade.Held) return;
            if (!Blade.Released) _mouseFrame = Time.frameCount;
            if (Mouse.current == null || _blockHeld || (Blade.Steering && !Steering) || (!Blade.Steering && EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()))
            {
                Blade.Cancel();
                return;
            }
            bool wasSteering = Steering;
            bool danger = GameLoop.Instance.Duelist is Duelist3D foe && foe.CanCounter
                && FlatDistance(foe.Body) < foe.Weapon.Length + 2.5f
                && Vector3.Dot(transform.forward, (foe.transform.position - transform.position).normalized) > 0.25f;
            if (Blade.Sample(Mouse.current, bladeSensitivity, Weapon.Dual, _cc.isGrounded && (Free || Recovering || EvadeExit), danger))
                Ask(Want.Light);
            if (!Blade.Steering) return;
            if (!wasSteering)
            {
                LeaveEvade();
                Interrupt();
                EndAction();
                _chain = -1;
            }
            _lastFight = Time.time;
            WeaponDrawn = true;
            if (!Blade.Advance(Weapon, Guard >= Winded, danger)) return;
            _stepDone = 0f;
            _stepLength = 0f;
            Transform mark = LockTarget != null ? LockTarget : FindTarget(Weapon.Length + 1.35f, 40f)?.Body;
            if (mark != null && !Blade.Countering)
            {
                _stepHeading = Vector3.ProjectOnPlane(mark.position - transform.position, Vector3.up).normalized;
                float reach = Weapon.Length + (Weapon.Dual ? .24f : .32f);
                if (Vector3.Dot(_stepHeading, transform.forward) > .66f)
                    _stepLength = Mathf.Clamp(FlatDistance(mark) - reach, 0f, Weapon.Dual ? .66f : .54f);
            }
            Exert(Cost(Weapon.Lights[0]));
            AudioSynthManager.Instance?.PlayLightSwing();
        }

        // A short weight transfer, paid out once per stroke. Never pull against a retreat.
        Vector3 BladeStep(Vector3 dir)
        {
            if (!Steering || _stepLength <= 0f || !_cc.isGrounded) return Vector3.zero;
            float delta = Mathf.Max(0f, Blade.Step - _stepDone);
            _stepDone = Mathf.Max(_stepDone, Blade.Step);
            float input = Vector3.Dot(dir, _stepHeading);
            if (input < -.1f) _stepLength = 0f;
            return _stepHeading * (delta * _stepLength * (1f - .85f * Mathf.Abs(input)));
        }

        // In lock-on, left and right follow the circle around the opponent even with the camera off-axis.
        Vector3 FightDirection(Transform target)
        {
            if (target == null) return GetCameraRelativeDirection(_moveInput);
            Vector3 toward = Vector3.ProjectOnPlane(target.position - transform.position, Vector3.up);
            if (toward.sqrMagnitude < .01f) return GetCameraRelativeDirection(_moveInput);
            toward.Normalize();
            return Vector3.ClampMagnitude(toward * _moveInput.y + Vector3.Cross(Vector3.up, toward) * _moveInput.x, 1f);
        }

        void Update()
        {
            if (_rollCooldownTimer > 0f) _rollCooldownTimer -= Time.deltaTime;
            if (!Playing)
            {
                Blade.Cancel();
                _want = Want.None;
                _stride = Vector3.zero;
                UpdateSecondary();
                return;
            }

            Fire.Tick(this);
            TickBinding();
            TickSupport();
            if (Channeling)
            {
                _want = Want.None;
                TickRitual();
                UpdateSecondary();
                return;
            }
            if (Flashing)
            {
                Rush();
                UpdateSecondary();
                return;
            }
            if (Combo.Active)
            {
                if (Combo.Victim == null || !Combo.Victim.gameObject.activeInHierarchy)
                {
                    Combo.Release();
                    EndAction();
                    return;
                }
                _want = Want.None;
                PhaseProgress = 1f;
                Motor(Vector3.zero, Combo.Step());
                UpdateSecondary();
                if (Combo.Age >= SunfallCombo.Finish)
                {
                    Combo.Release();
                    Invulnerable = false;
                    Phase = StrikePhase.Recover;
                    _vaultStart = Time.time - ActionSeconds - CurrentMove.Swing;
                }
                return;
            }
            HandleBlade();
            if (_want != Want.None)
            {
                bool click = _want == Want.Light || _want == Want.Heavy;
                if (Time.time > _wantUntil || (click && _wantUntil - Time.time > BufferSeconds - 0.02f && EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())) _want = Want.None;
                else if (TryPerform(_want)) _want = Want.None;
            }

            if (Channeling) return;

            // Guarding cancels anything short of a swing; a quick tap still holds long enough to parry
            bool guard = _blockHeld || Time.time - _blockPressedAt < parryWindow;
            if (guard && _cc.isGrounded && CurrentAction != HeroActionState.Block && (Free || Recovering || (Attacking && !Committed && Time.time - _blockPressedAt < 0.1f)))
            {
                Blade.Cancel();
                Interrupt();
                CurrentAction = HeroActionState.Block;
                WeaponDrawn = true;
            }
            else if (!guard && CurrentAction == HeroActionState.Block) CurrentAction = HeroActionState.Idle;
            if (CurrentAction == HeroActionState.Block) _lastFight = Time.time;

            Transform target = LockTarget;
            if (_lock != null && (target == null || FlatDistance(target) > LockRange + 4f)) { _lock = null; target = null; }

            Vector3 dir = FightDirection(target);
            float speed = CurrentAction switch
            {
                HeroActionState.Block => lockedSpeed * .71f,
                HeroActionState.Heal => 1.2f,
                HeroActionState.Idle or HeroActionState.Run or HeroActionState.Jump => target != null ? lockedSpeed : moveSpeed,
                _ => 0f
            };
            // Keep footwork independent of the hands. A two-handed heave still slows the stride.
            if (Steering || (Attacking && CurrentMove != null && !CurrentMove.Armored))
            {
                float weight = Mathf.InverseLerp(1.6f, 2f, Weapon.Heft);
                speed = lockedSpeed * Mathf.Lerp(1.12f, 0.78f, weight);
                if (Attacking && !Recovering)
                {
                    float load = Phase == StrikePhase.Windup ? PhaseProgress : 1f - Mathf.SmoothStep(0f, 1f, PhaseProgress);
                    speed *= Mathf.Lerp(1f, CurrentMove.Heavy ? .54f : .84f, load);
                }
            }
            Vector3 wish = dir * speed;
            if (EvadeExit)
                wish = dir * ((target == null ? moveSpeed : lockedSpeed) * Mathf.InverseLerp(.76f, 1f, _evadeProgress));
            if (target != null && _moveInput.y > 0f)
            {
                // Brake inside punching distance without damping the sidestep.
                Vector3 inward = Vector3.ProjectOnPlane(target.position - transform.position, Vector3.up).normalized;
                float close = 1f - Mathf.InverseLerp(.85f, 1.38f, FlatDistance(target));
                wish -= inward * (close * Mathf.Max(0f, Vector3.Dot(wish, inward)));
            }
            if (speed > 0f)
            {
                if (target != null) FaceToward(target, turnSpeed);
                else if (Steering || Attacking)
                {
                    if (Camera.main != null && (Steering || Recovering)) FaceDirection(Camera.main.transform.forward, turnSpeed * 1.5f);
                }
                else if (dir.sqrMagnitude > 0.01f) FaceDirection(dir, turnSpeed);
            }
            Motor(wish, CurrentMove != null && CurrentMove.Sunfall ? VaultStep() : null, BladeStep(dir));

            float speedN = Vector3.ProjectOnPlane(_stride, Vector3.up).magnitude / Mathf.Max(0.1f, moveSpeed);
            if (CurrentAction == HeroActionState.Idle || CurrentAction == HeroActionState.Run || CurrentAction == HeroActionState.Jump)
                CurrentAction = !_cc.isGrounded ? HeroActionState.Jump : speedN > 0.1f ? HeroActionState.Run : HeroActionState.Idle;
            if (target != null) _lastFight = Time.time;
            if (Free) WeaponDrawn = Time.time - _lastFight < SheatheAfter;
            UpdateSecondary();
        }

        Vector3 GetCameraRelativeDirection(Vector2 input)
        {
            if (input.sqrMagnitude < 0.001f) return Vector3.zero;
            var cam = Camera.main;
            if (cam == null) return new Vector3(input.x, 0f, input.y).normalized;
            Vector3 fwd = cam.transform.forward; fwd.y = 0f; fwd.Normalize();
            Vector3 right = cam.transform.right; right.y = 0f; right.Normalize();
            return Vector3.ClampMagnitude(fwd * input.y + right * input.x, 1f);
        }

        // ---- Targets -------------------------------------------------------------------------------------------

        protected override Transform AimTarget(float reach)
        {
            if (LockTarget != null) return LockTarget;
            var t = FindTarget(reach, 75f);
            return t?.Body;
        }

        IStrikeTarget FindTarget(float reach, float halfAngle)
        {
            Vector3 look = GetCameraRelativeDirection(_moveInput);
            if (look == Vector3.zero || halfAngle > 90f) look = transform.forward;
            IStrikeTarget best = null;
            float bestScore = float.MaxValue;
            foreach (var t in Targets)
            {
                if (ReferenceEquals(t, this) || !t.CanBeStruck) continue;
                Vector3 to = Vector3.ProjectOnPlane(t.Body.position - transform.position, Vector3.up);
                float angle = Vector3.Angle(look, to);
                if (to.magnitude > reach || (angle > halfAngle && to.magnitude > 1f)) continue;
                float score = to.magnitude + angle * 0.03f + (t is Fighter ? 0f : 4f);
                if (score < bestScore) { bestScore = score; best = t; }
            }
            return best;
        }

        bool FindBroken(out Fighter foe)
        {
            foreach (var t in Targets)
                if (t is Fighter f && f != this && f.GuardBroken && f.CanBeStruck && FlatDistance(f.Body) < 4.5f) { foe = f; return true; }
            foe = null;
            return false;
        }

        // ---- Results -------------------------------------------------------------------------------------------

        void GainEmber(float amount) => Ember = Mathf.Min(100f, Ember + amount);

        protected override void OnStrikeResolved(Move m, IStrikeTarget target, StrikeResult result)
        {
            if (m.Sunfall && !Combo.Active && result == StrikeResult.Hit && (target is Duelist3D || target is TrainingDummy3D || target is TownImpact { Person: not null }))
            {
                if (target == _snare) ReleaseBinding();
                Combo.Launch(this, target, _vaultOrigin.y);
                for (int i = 0; i < _openingCuts; i++) Combo.QueueStrike();
                _openingCuts = 0;
                if (target is not TownImpact) _lock = target;
                Invulnerable = true;
            }
            if (target is TownImpact) return;
            if (result == StrikeResult.Hit || result == StrikeResult.Killed) GainEmber(m.Armored ? 0f : (m.Heavy ? 9f : 5f) / m.Hits);
            else if (result == StrikeResult.Blocked) GainEmber(2f / m.Hits);
            if (_finishing && (result == StrikeResult.Hit || result == StrikeResult.Killed)) FeelAndVfxManager.Instance?.SlowMotion(0.35f, 0.22f);
        }

        protected override Defence Defend(in Strike strike, bool facing)
        {
            if (strike.Intercepted && facing && Steering && Blade.CanIntercept) return Defence.Parry;
            if (CurrentAction != HeroActionState.Block || !facing) return Defence.None;
            float window = _blockPressedAt - _lastBlockPress < 0.55f ? mashedParryWindow : parryWindow; // mashing guard shortens the window
            return Time.time - _blockPressedAt <= window ? Defence.Parry : Defence.Block;
        }

        protected override void OnDefended(Defence how, in Strike strike)
        {
            if (how != Defence.Parry) return;
            if (strike.Intercepted) Blade.Deflect();
            GainEmber(16f);
            _lastBlockPress = -9f; // a clean parry earns the full window for the next hit of the string
        }

        protected override void OnEvaded()
        {
            if (_dodgedStrike) return;
            _dodgedStrike = true;
            GainEmber(14f);
            GameLoop.Instance.Notify(CombatMoment.PerfectDodge, Chest);
        }

        protected override void OnHurt(in Strike strike)
        {
            _lastFight = Time.time;
            Blade.Cancel();
            GameLoop.Instance.Notify(CombatMoment.Hurt, strike.Point);
            if (Health <= 0f || (Attacking && CurrentMove != null && CurrentMove.Armored)) return;
            React(HeroActionState.Hurt, strike.Heavy ? 0.80f : 0.45f);
        }

        protected override void OnKilled()
        {
            ClearElements();
            Fire.Clear();
            Interrupt();
            _lock = null;
            CurrentAction = HeroActionState.Down;
            StartCoroutine(Fall());
        }

        IEnumerator Fall()
        {
            GameLoop.Instance.Notify(CombatMoment.HeroFell, Chest);
            yield return new WaitForSeconds(2.2f);
            GameLoop.Instance.EndDuel(false);
            Refresh();
            Teleport(_home, _homeRotation);
        }

        void Refresh()
        {
            ClearElements();
            Fire.Clear();
            Combo.Release();
            Blade.Cancel();
            Restore();
            _want = Want.None;
            _chainUntil = _rollCooldownTimer = _vaultReady = 0f;
            Flasks = maxFlasks;
            Ember = 0f;
            _lock = null;
            WeaponDrawn = false;
            _lastFight = -99f;
        }

        void OnSandboxReset()
        {
            Refresh();
            Teleport(_home, _homeRotation);
            foreach (var item in TownImpact.All) item.Restore();
            foreach (var wall in _damaged) if (wall != null) wall.Restore();
            _damaged.Clear();
            GetComponent<ElementEffects>().ClearDebris();
        }

        void OnDuelStarted(Fighter foe) => _lock = foe;

        /// <summary>A won duel refills the flasks, so every bout starts fair.</summary>
        public void RewardVictory()
        {
            Flasks = maxFlasks;
            Health = Mathf.Min(maxHealth, Health + 40f);
        }

        // ---- Actions -------------------------------------------------------------------------------------------

        // Feed a short ballistic hop and a forward burst through the controller so walls stop the rush.
        Vector3? VaultStep()
        {
            float elapsed = Time.time - _vaultStart - ActionSeconds;
            if (Phase == StrikePhase.Windup)
            {
                if (_vaultTarget != null)
                    _vaultDirection = Vector3.ProjectOnPlane(_vaultTarget.position - transform.position, Vector3.up).normalized;
                FaceDirection(_vaultDirection, 22f);
                PhaseProgress = Mathf.Clamp01(1f + elapsed / ActionSeconds);
                if (elapsed < 0f) return null;
                _vaultOrigin = transform.position;
                _vaultDirection = transform.forward;
                _vaultDistance = _vaultTarget == null ? vaultRange :
                    Mathf.Clamp(FlatDistance(_vaultTarget) - Mathf.Min(1.6f, Weapon.Length + 0.12f), 0f, vaultRange);
                Phase = StrikePhase.Swing;
                PhaseProgress = 0f;
                FeelAndVfxManager.Instance?.PlayJumpPuff(_vaultOrigin);
                AudioSynthManager.Instance?.PlayHeavySwingWhoosh();
            }
            if (Phase == StrikePhase.Swing)
            {
                if (PhaseProgress < 1f)
                {
                    float before = PhaseProgress;
                    PhaseProgress = Mathf.Clamp01(elapsed / CurrentMove.Swing);
                    float Distance(float t) => Mathf.SmoothStep(0f, _vaultDistance, Mathf.InverseLerp(0.16f, 0.78f, t));
                    float height = 0.86f * PhaseProgress * (1f - PhaseProgress);
                    return _vaultDirection * (Distance(PhaseProgress) - Distance(before))
                        + Vector3.up * (_vaultOrigin.y + height - transform.position.y - 0.02f);
                }
                Phase = StrikePhase.Recover;
                FeelAndVfxManager.Instance?.PlayLandPuff(transform.position);
                // A missed launcher still leaves a damaging fire zone where the dash actually ended.
                Fire.Ignite(transform.position, false, _vaultDirection);
                FeelAndVfxManager.Instance?.SunfallImpact(transform.position + Vector3.up*.12f, false);
            }
            if (elapsed >= CurrentMove.Swing + CurrentMove.Recover) EndAction();
            return null;
        }

        IEnumerator Sidestep()
        {
            _evadeProgress = 0f;
            CurrentAction = HeroActionState.Step;
            ActionSeconds = stepDuration;
            Exert(DodgeCost);
            _lastFight = Time.time;
            AudioSynthManager.Instance?.PlayDodgeRoll();
            FeelAndVfxManager.Instance?.PlayLandPuff(transform.position);
            Vector3 dir = FightDirection(LockTarget);
            dir = dir == Vector3.zero ? -transform.forward : dir.normalized;
            _stride *= .22f;
            Invulnerable = true;
            for (float t = 0f; t < 1f; t += Time.deltaTime / stepDuration)
            {
                _evadeProgress = t;
                Vector3 steer = FightDirection(LockTarget);
                if (Vector3.Dot(steer, dir) > .35f)
                    dir = Vector3.RotateTowards(dir, steer.normalized, Time.deltaTime * 3.8f, 0f);
                float exit = Mathf.SmoothStep(0f, 1f, (t - .5f) * 2f);
                _drive = dir * (stepSpeed * (1.23f + .26f * Mathf.Sin(Mathf.PI * t)) * (1f - exit));
                if (t > 0.70f) Invulnerable = false;
                FaceToward(LockTarget, turnSpeed);
                yield return null;
            }
            _rollCooldownTimer = 0.10f;
            EndAction();
        }

        IEnumerator Roll()
        {
            _evadeProgress = 0f;
            CurrentAction = HeroActionState.Roll;
            ActionSeconds = rollDuration;
            Exert(DodgeCost);
            AudioSynthManager.Instance?.PlayDodgeRoll();
            FeelAndVfxManager.Instance?.PlayLandPuff(transform.position);
            Vector3 dir = FightDirection(LockTarget);
            if (dir != Vector3.zero) transform.rotation = Quaternion.LookRotation(dir);
            _stride *= .18f;
            Invulnerable = true;
            for (float elapsed = 0f; elapsed < rollDuration;)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / rollDuration);
                _evadeProgress = t;
                _drive = transform.forward * (rollSpeed * (1.24f - 1.15f * Mathf.SmoothStep(0f, 1f, (t - .56f) / .44f)));
                if (t > 0.65f) Invulnerable = false;
                yield return null;
            }
            _rollCooldownTimer = rollCooldown;
            EndAction();
        }

        IEnumerator Art()
        {
            _lastFight = Time.time;
            foreach (var m in Weapon.Art) yield return Attack(m, m.Windup * Weapon.Heft, m.Recover * Weapon.Heft);
        }

        /// <summary>Hangs for a beat at the top, then drives the weapon into the ground.</summary>
        IEnumerator Plunge()
        {
            _lastFight = Time.time;
            CurrentAction = HeroActionState.HeavyMelee;
            WeaponDrawn = true;
            AudioSynthManager.Instance?.PlayHeavyWindup();
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.14f)
            {
                _velocity.y = Mathf.Max(_velocity.y, 0.3f);
                FaceToward(AimTarget(6f), 20f);
                yield return null;
            }
            for (float t = 0f; t < 1.2f && !_cc.isGrounded; t += Time.deltaTime)
            {
                _velocity.y = Mathf.Min(_velocity.y, -9f);
                _drive = transform.forward * 2.5f;
                yield return null;
            }
            _drive = Vector3.zero;
            var slam = Weapon.Heavy;
            yield return Attack(new Move
            {
                Clip = Weapon.MotionId + "_over", Falling = true,
                Windup = 0.01f, Swing = 0.10f, Recover = 0.28f, HitAt = 0.5f, Range = Weapon.Lights[0].Range + 0.7f, Arc = 110f, Lunge = 0.6f,
                Damage = Mathf.RoundToInt(slam.Damage * 0.85f), GuardDamage = slam.GuardDamage + 10f, Heavy = true, Slam = true, Armored = true
            }, 0.01f, 0.28f);
        }

        IEnumerator Heal()
        {
            CurrentAction = HeroActionState.Heal;
            ActionSeconds = 1.35f;
            yield return new WaitForSeconds(0.9f);
            Flasks--;
            Health = Mathf.Min(maxHealth, Health + flaskHeal);
            GameLoop.Instance.Notify(CombatMoment.Heal, Chest);
            yield return new WaitForSeconds(0.45f);
            EndAction();
        }
    }
}
