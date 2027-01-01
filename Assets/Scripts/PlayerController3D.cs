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
    public class PlayerController3D : Fighter
    {
        enum Want { None, Light, Heavy, Dodge, Art, Heal, Swap }

        [Header("Movement & Roll")]
        [SerializeField] float moveSpeed = 4.4f;
        [SerializeField] float lockedSpeed = 2.9f;
        [SerializeField] float jumpSpeed = 5.8f;
        [SerializeField] float rollSpeed = 5.8f;
        [SerializeField] float rollDuration = 0.66f;
        [SerializeField] float rollCooldown = 0.30f;
        [SerializeField] float stepSpeed = 6.0f;
        [SerializeField] float stepDuration = 0.36f;

        [Header("Defence")]
        [SerializeField] float parryWindow = 0.20f;
        [SerializeField] float mashedParryWindow = 0.09f;
        [SerializeField] int maxFlasks = 3;
        [SerializeField] float flaskHeal = 45f;

        [Header("Ember")]
        [SerializeField] float artCost = 50f;

        const float BufferSeconds = 0.35f, SheatheAfter = 7f, LockRange = 15f;

        readonly System.Collections.Generic.List<(InputAction action, System.Action<InputAction.CallbackContext> down, System.Action<InputAction.CallbackContext> up)> _bound = new();
        Vector2 _moveInput;
        Vector3 _home;
        Quaternion _homeRotation;
        Want _want;
        float _wantUntil, _rollCooldownTimer, _lastBlockPress = -9f, _blockPressedAt = -9f, _lastFight = -99f, _chainUntil;
        int _chain, _swapTo;
        bool _blockHeld, _dodgedStrike, _finishing;
        float _answerUntil;                               // blows hit harder until then, after a parry
        readonly System.Collections.Generic.List<string> _blessings = new();
        IStrikeTarget _lock;

        public Vector2 LookInput { get; private set; }
        public float Ember { get; private set; }
        public float EmberFraction => Ember / 100f;
        public float ArtCostFraction => artCost / 100f;
        public int Flasks { get; private set; }
        public Transform LockTarget => _lock != null && _lock.CanBeStruck ? _lock.Body : null;
        public static PlayerController3D Hero { get; private set; }
        public Fighter LastStruckBy { get; private set; }
        /// <summary>The blessings taken this run, oldest first.</summary>
        public System.Collections.Generic.IReadOnlyList<string> Blessings => _blessings;
        /// <summary>The dragon fills half a street, so she can be watched from much further off.</summary>
        static float LockReach => Dragon != null ? 40f : LockRange;
        static FoxDragon Dragon => SiegeDirector.Instance != null ? SiegeDirector.Instance.Boss as FoxDragon : null;
        bool Has(string blessing) => _blessings.Contains(blessing);

        protected override void Awake()
        {
            base.Awake();
            Hero = this;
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
            if (Hero == this) Hero = null;
        }

        // ---- Input ---------------------------------------------------------------------------------------------

        protected override void OnEnable()
        {
            base.OnEnable();
            Bind("Player/Move", c => SetMoveInput(c.ReadValue<Vector2>()), c => SetMoveInput(Vector2.zero));
            Bind("Player/Look", c => LookInput = c.control.device is Gamepad ? c.ReadValue<Vector2>() : Vector2.zero, c => LookInput = Vector2.zero);
            Bind("Player/Jump", c => TriggerJump());
            Bind("Player/Attack", c => Ask(Want.Light));
            Bind("Player/Interact", c => Ask(Want.Heavy));
            Bind("Player/Sprint", c => Ask(Want.Dodge));
            Bind("Player/Crouch", c => Ask(Want.Dodge));
            Bind("Player/Block", c => SetBlock(true), c => SetBlock(false));
            Bind("Player/LockOn", c => ToggleLock());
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
        public void TriggerLightMelee() => Ask(Want.Light);
        public void TriggerHeavyMelee() => Ask(Want.Heavy);
        public void TriggerRoll() => Ask(Want.Dodge);
        public void TriggerArt() => Ask(Want.Art);
        public void TriggerHeal() => Ask(Want.Heal);

        public void SelectWeapon(int slot)
        {
            if (!Playing || slot < 0 || slot >= Armory.All.Length || Armory.All[slot] == Weapon) return;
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
            if (!Playing || !Free || !_cc.isGrounded) return;
            CurrentAction = HeroActionState.Jump;
            _velocity.y = jumpSpeed;
            FeelAndVfxManager.Instance?.PlayJumpPuff(transform.position);
        }

        public void ToggleLock()
        {
            if (!Playing) return;
            _lock = LockTarget != null ? null : FindTarget(LockReach, 180f);
        }

        // ---- Choosing actions ----------------------------------------------------------------------------------

        bool Recovering => Attacking && Phase == StrikePhase.Recover;
        bool Committed => Attacking && (Phase == StrikePhase.Swing || (CurrentMove != null && CurrentMove.Armored && Phase == StrikePhase.Windup));

        const float DodgeCost = 16f, Winded = 6f;
        float DodgeTires => Has("wind") ? DodgeCost * 0.5f : DodgeCost;
        static float Cost(Move m) => (m.Heavy ? 17f : 8f);

        bool TryPerform(Want want)
        {
            if (Guard < Winded && (want == Want.Light || want == Want.Heavy || want == Want.Dodge)) return false; // out of breath: wait for it
            bool open = Free || Recovering;
            switch (want)
            {
                case Want.Light:
                    if (CurrentAction == HeroActionState.Jump) { Begin(Plunge()); return true; }
                    if (!open) return false;
                    _chain = Recovering || Time.time < _chainUntil ? (_chain + 1) % Weapon.Lights.Length : 0;
                    Begin(Play(Weapon.Lights[_chain]));
                    return true;

                case Want.Heavy:
                    if (CurrentAction == HeroActionState.Jump) { Begin(Plunge()); return true; }
                    if (!open) return false;
                    _chain = -1;
                    if (_lock is Fighter foe && foe.GuardBroken && foe.CanBeStruck && Gap(foe.Body) < 4.5f || FindBroken(out foe))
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
                    if (_rollCooldownTimer > 0f || Committed || !(open || Attacking || CurrentAction == HeroActionState.Heal)) return false;
                    Begin(LockTarget != null ? Sidestep() : Roll());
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

        void Begin(IEnumerator action)
        {
            Interrupt();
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

        void Update()
        {
            if (_rollCooldownTimer > 0f) _rollCooldownTimer -= Time.deltaTime;
            if (!Playing)
            {
                _want = Want.None;
                _stride = Vector3.zero;
                UpdateSecondary();
                return;
            }

            if (_want != Want.None)
            {
                bool click = _want == Want.Light || _want == Want.Heavy;
                if (Time.time > _wantUntil || (click && _wantUntil - Time.time > BufferSeconds - 0.02f && EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())) _want = Want.None;
                else if (TryPerform(_want)) _want = Want.None;
            }

            // Guarding cancels anything short of a swing; a quick tap still holds long enough to parry
            bool guard = _blockHeld || Time.time - _blockPressedAt < parryWindow;
            if (guard && _cc.isGrounded && CurrentAction != HeroActionState.Block && (Free || Recovering || (Attacking && !Committed && Time.time - _blockPressedAt < 0.1f)))
            {
                Interrupt();
                CurrentAction = HeroActionState.Block;
                WeaponDrawn = true;
            }
            else if (!guard && CurrentAction == HeroActionState.Block) CurrentAction = HeroActionState.Idle;
            if (CurrentAction == HeroActionState.Block) _lastFight = Time.time;

            Transform target = LockTarget;
            if (_lock != null && (target == null || FlatDistance(target) > LockReach + 4f)) { _lock = null; target = null; }

            Vector3 dir = GetCameraRelativeDirection(_moveInput);
            bool fleeing = target != null && Dragon != null && Gap(target) > 4f && dir.sqrMagnitude > 0.01f; // her fire has to be outrun, even while watching her
            float speed = CurrentAction switch
            {
                HeroActionState.Block => 1.5f,
                HeroActionState.Heal => 1.2f,
                HeroActionState.Idle or HeroActionState.Run or HeroActionState.Jump => target != null && !fleeing ? lockedSpeed : moveSpeed,
                _ => 0f
            };
            Vector3 wish = dir * speed;
            if (speed > 0f)
            {
                if (target != null && !fleeing) FaceToward(target, turnSpeed);
                else if (dir.sqrMagnitude > 0.01f) FaceDirection(dir, turnSpeed);
            }
            Motor(wish);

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
                Vector3 to = WayTo(t.Body, out float girth);
                float angle = Vector3.Angle(look, to);
                if (to.magnitude - girth > reach || (angle > halfAngle && to.magnitude > 1f)) continue;
                float score = to.magnitude + angle * 0.03f + (t is Fighter ? 0f : 4f);
                if (score < bestScore) { bestScore = score; best = t; }
            }
            return best;
        }

        bool FindBroken(out Fighter foe)
        {
            foreach (var t in Targets)
                if (t is Fighter f && f != this && f.GuardBroken && f.CanBeStruck && Gap(f.Body) < 4.5f) { foe = f; return true; }
            foe = null;
            return false;
        }

        // ---- Results -------------------------------------------------------------------------------------------

        void GainEmber(float amount) => Ember = Mathf.Min(100f, Ember + (Has("ember") ? amount * 1.5f : amount));

        protected override Strike MakeStrike(Move m)
        {
            var strike = base.MakeStrike(m);
            float harder = (Has("edge") ? 1.15f : 1f) * (Time.time < _answerUntil ? 1.6f : 1f);
            strike.Damage = Mathf.RoundToInt(strike.Damage * harder);
            return strike;
        }

        /// <summary>The blade marks walls, smashes loose things in the street and frightens whoever is standing there.</summary>
        protected override void OnSwept(Move m)
        {
            Vector3 at = transform.position, ahead = transform.forward;
            float reach = Mathf.Min(m.Range, 4.5f); // the blade itself, not the wave some arts send out
            BreakableProps.Instance?.Strike(at, ahead, reach, m.Arc, m.Heavy ? 1.8f : 1f);
            SwordMarks.Instance?.Cut(at, m.Slam ? (ahead + Vector3.down * 0.45f).normalized : ahead, reach, m.Arc, m.Heavy);
            VillagerReactions.Instance?.Alarm(at, ahead, reach, m.Heavy);
        }

        protected override void OnStrikeResolved(Move m, IStrikeTarget target, StrikeResult result)
        {
            if (result == StrikeResult.Hit || result == StrikeResult.Killed) GainEmber(m.Armored ? 0f : (m.Heavy ? 9f : 5f) / m.Hits);
            else if (result == StrikeResult.Blocked) GainEmber(2f / m.Hits);
            if (result == StrikeResult.Killed && Has("tithe")) Health = Mathf.Min(maxHealth, Health + 5f);
            if (_finishing && (result == StrikeResult.Hit || result == StrikeResult.Killed)) FeelAndVfxManager.Instance?.SlowMotion(0.35f, 0.22f);
        }

        protected override Defence Defend(in Strike strike, bool facing)
        {
            if (CurrentAction != HeroActionState.Block || !facing) return Defence.None;
            float window = _blockPressedAt - _lastBlockPress < 0.55f ? mashedParryWindow : parryWindow; // mashing guard shortens the window
            return Time.time - _blockPressedAt <= window ? Defence.Parry : Defence.Block;
        }

        protected override void OnDefended(Defence how, in Strike strike)
        {
            if (how != Defence.Parry) return;
            GainEmber(16f);
            if (Has("counter")) _answerUntil = Time.time + 2f;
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
            LastStruckBy = strike.By;
            _lastFight = Time.time;
            GameLoop.Instance.Notify(CombatMoment.Hurt, Chest);
            if (Health <= 0f || (Attacking && CurrentMove != null && CurrentMove.Armored)) return;
            React(HeroActionState.Hurt, strike.Heavy ? 0.80f : 0.45f);
        }

        protected override void OnKilled()
        {
            Interrupt();
            _lock = null;
            CurrentAction = HeroActionState.Down;
            StartCoroutine(Fall());
        }

        IEnumerator Fall()
        {
            GameLoop.Instance.Notify(CombatMoment.HeroFell, Chest);
            yield return new WaitForSeconds(2.2f);
            if (GameLoop.Instance.Siege) { GameLoop.Instance.Lose(); yield break; } // there is no getting up again
            GameLoop.Instance.EndDuel(false);
            Refresh();
            Teleport(_home, _homeRotation);
        }

        void Refresh()
        {
            Restore();
            Flasks = maxFlasks;
            Ember = 0f;
            _lock = null;
            WeaponDrawn = false;
            _lastFight = -99f;
        }

        void OnSandboxReset() { Refresh(); Teleport(_home, _homeRotation); }

        void OnDuelStarted(Fighter foe) => _lock = foe;

        /// <summary>A won duel refills the flasks, so every bout starts fair.</summary>
        public void RewardVictory()
        {
            Flasks = maxFlasks;
            Health = Mathf.Min(maxHealth, Health + 40f);
        }

        float _scorched;

        /// <summary>Burning ground: no blow that could be parried, only health lost while standing in it.</summary>
        public void Scorch(Fighter by, float amount)
        {
            if (!CanBeStruck || Invulnerable) return;
            Health = Mathf.Max(0f, Health - amount);
            LastStruckBy = by;
            _scorched += amount;
            if (_scorched > 4f) { _scorched = 0f; GameLoop.Instance.Notify(CombatMoment.Hurt, Chest); }
            if (Health <= 0f) OnKilled();
        }

        /// <summary>What the offerings of the last day give.</summary>
        public void TakeFlask() => Flasks++;
        public void FillEmber() => Ember = 100f;

        /// <summary>Surviving a night heals every wound and refills the flasks.</summary>
        public void RestAtDawn()
        {
            Flasks = maxFlasks;
            Health = maxHealth;
        }

        /// <summary>Takes a blessing for the rest of the run. The hero is made anew for the next one, so nothing has to be undone.</summary>
        public void Bless(string id)
        {
            if (Has(id) || Blessing.Find(id) == null) return;
            _blessings.Add(id);
            switch (id)
            {
                case "reflex": parryWindow *= 1.5f; mashedParryWindow *= 1.5f; break;
                case "flask": maxFlasks++; Flasks++; break;
                case "heart": maxHealth *= 1.25f; Health = maxHealth; break;
                case "breath": guardRegen *= 1.4f; break;
                case "wind": moveSpeed *= 1.15f; lockedSpeed *= 1.15f; break;
            }
        }

        /// <summary>Takes up a saved run as it was that morning.</summary>
        public void Resume(SiegeProgress saved)
        {
            foreach (string id in saved.blessings) Bless(id);
            Health = Mathf.Clamp(saved.health, 1f, maxHealth);
            Flasks = Mathf.Min(saved.flasks, maxFlasks);
            Ember = Mathf.Min(saved.ember, 100f);
            Equip(Armory.All[saved.weapon]);
        }

        // ---- Actions -------------------------------------------------------------------------------------------

        IEnumerator Sidestep()
        {
            CurrentAction = HeroActionState.Step;
            ActionSeconds = stepDuration;
            Exert(DodgeTires);
            _lastFight = Time.time;
            AudioSynthManager.Instance?.PlayDodgeRoll();
            FeelAndVfxManager.Instance?.PlayLandPuff(transform.position);
            Vector3 dir = GetCameraRelativeDirection(_moveInput);
            dir = dir == Vector3.zero ? -transform.forward : dir.normalized;
            Invulnerable = true;
            for (float t = 0f; t < 1f; t += Time.deltaTime / stepDuration)
            {
                _drive = dir * (stepSpeed * (1.25f - 0.9f * t * t));
                if (t > 0.70f) Invulnerable = false;
                FaceToward(LockTarget, turnSpeed);
                yield return null;
            }
            _rollCooldownTimer = 0.10f;
            EndAction();
        }

        IEnumerator Roll()
        {
            CurrentAction = HeroActionState.Roll;
            ActionSeconds = rollDuration;
            Exert(DodgeTires);
            AudioSynthManager.Instance?.PlayDodgeRoll();
            FeelAndVfxManager.Instance?.PlayLandPuff(transform.position);
            Vector3 dir = GetCameraRelativeDirection(_moveInput);
            if (dir != Vector3.zero) transform.rotation = Quaternion.LookRotation(dir);
            _drive = transform.forward * rollSpeed;
            Invulnerable = true;
            for (float elapsed = 0f; elapsed < rollDuration;)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / rollDuration);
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
