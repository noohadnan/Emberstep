using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Emberstep
{
    public enum StrikeResult { Missed, Evaded, Parried, Blocked, GuardBroken, Hit, Killed }
    public enum StrikePhase { None, Windup, Swing, Recover }

    public struct Strike
    {
        public Fighter By;
        public int Damage;
        public float GuardDamage;
        public bool Heavy, Unblockable, Intercepted, Sunfall, SilentImpact, Burning;
        public Vector3 Direction, Point, Cut;
    }

    public interface IStrikeTarget
    {
        Transform Body { get; }
        bool CanBeStruck { get; }
        StrikeResult ReceiveStrike(in Strike strike);
    }

    /// <summary>
    /// Everything the hero and the duelist share: the rig, the carried weapon, attack playback, health, guard,
    /// parries, staggers and ground movement. HeroPose plays the generated movement that fits whatever this class is doing.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public abstract class Fighter : MonoBehaviour, IStrikeTarget
    {
        float _lungeStart, _lungeTime, _travel, _covered;
        internal BladeSweep Sweep { get; private set; }
        internal HeroPose Pose { get; private set; }
        public static readonly List<IStrikeTarget> Targets = new List<IStrikeTarget>();

        [Header("Fighter")]
        [SerializeField] protected float maxHealth = 100f;
        [SerializeField] protected float maxGuard = 100f;
        [SerializeField] protected float guardRegen = 22f;
        [SerializeField] protected float guardRegenDelay = 1.1f;
        [SerializeField] protected float turnSpeed = 9f;
        [SerializeField] protected float acceleration = 15f;
        [SerializeField] protected float gravity = -19f;
        [SerializeField] protected float arenaRadius = 96.0f;

        [Header("Articulated Rig References")]
        [SerializeField] protected Transform visualRoot;
        [SerializeField] protected Transform swordPivot;
        [SerializeField] protected Transform offhandPivot;
        [SerializeField] TrailRenderer swordTrail;
        [SerializeField] TrailRenderer offhandTrail;

        protected CharacterController _cc;
        protected Vector3 _velocity, _drive, _push, _stride;
        protected int _serial;
        float _guardWait, _flash;
        bool _wasGrounded;
        Renderer[] _skins;
        MaterialPropertyBlock _block;

        public HeroActionState CurrentAction { get; protected set; } = HeroActionState.Idle;
        public StrikePhase Phase { get; protected set; }
        public Move CurrentMove { get; protected set; }
        public Weapon Weapon { get; private set; } = Armory.Greatsword;
        public float Health { get; protected set; }
        public float Guard { get; protected set; }
        public float HealthFraction => Health / maxHealth;
        public float GuardFraction => Guard / maxGuard;
        public bool GuardBroken { get; private set; }
        public bool WeaponDrawn { get; protected set; }
        public bool Invulnerable { get; protected set; }
        public bool Attacking => CurrentAction == HeroActionState.LightMelee || CurrentAction == HeroActionState.HeavyMelee;
        public bool Free => CurrentAction == HeroActionState.Idle || CurrentAction == HeroActionState.Run || CurrentAction == HeroActionState.Block;
        public bool IsGrounded => _cc != null && _cc.isGrounded;
        /// <summary>Changes whenever an action starts or is cut short.</summary>
        public int ActionSerial => _serial;
        /// <summary>How long the current action lasts; for an attack, its wind-up.</summary>
        public float ActionSeconds { get; protected set; }
        /// <summary>0 to 1 through the wind-up or the swing.</summary>
        public float PhaseProgress { get; protected set; }
        /// <summary>0 on leaving the ground, 1 on landing.</summary>
        public float AirProgress => Mathf.Clamp01(0.5f - _velocity.y / 11.6f);
        public Vector3 LocalStride => transform.InverseTransformDirection(Vector3.ProjectOnPlane(_stride, Vector3.up));
        public Vector3 LocalDrive => transform.InverseTransformDirection(_drive);
        public Transform VisualRoot => visualRoot != null ? visualRoot : transform;
        public Transform SwordPivot => swordPivot;
        public Transform OffhandPivot => offhandPivot;
        public Transform Body => transform;
        public virtual bool CanBeStruck => Health > 0f && isActiveAndEnabled;
        public Vector3 Chest => transform.position + Vector3.up * 1.25f;
        protected static bool Playing => GameLoop.Instance != null && GameLoop.Instance.State == RunState.Running;

        /// <summary>Whoever the next attack should turn to and close in on.</summary>
        protected abstract Transform AimTarget(float reach);

        protected virtual void Awake()
        {
            _cc = GetComponent<CharacterController>();
            Pose = GetComponent<HeroPose>();
            _skins = System.Array.FindAll(GetComponentsInChildren<Renderer>(true), r => r is SkinnedMeshRenderer || r is MeshRenderer);
            Sweep = gameObject.AddComponent<BladeSweep>();
            _block = new MaterialPropertyBlock();
            Health = maxHealth;
            Guard = maxGuard;
            Equip(Weapon);
            if (swordTrail != null) swordTrail.emitting = false;
            if (offhandTrail != null) offhandTrail.emitting = false;
        }

        protected virtual void OnEnable() => Targets.Add(this);
        protected virtual void OnDisable() => Targets.Remove(this);

        protected void Equip(Weapon weapon)
        {
            Weapon = weapon;
            foreach (Transform t in swordPivot) if (t.name.StartsWith("Hero_")) t.gameObject.SetActive(t.name == weapon.Model);
            if (offhandPivot != null) offhandPivot.gameObject.SetActive(weapon.Dual);
            if (swordTrail != null) swordTrail.transform.localPosition = new Vector3(0f, weapon.Length, 0f);
            if (offhandTrail != null) offhandTrail.transform.localPosition = new Vector3(0f, weapon.Length, 0f);
        }

        // ---- Attacks -------------------------------------------------------------------------------------------

        /// <summary>The motor closes the gap before the cut. BladeSweep checks contact after both rigs have posed.</summary>
        protected IEnumerator Attack(Move m, float windup, float recover)
        {
            int serial = ++_serial;
            CurrentMove = m;
            CurrentAction = m.Heavy ? HeroActionState.HeavyMelee : HeroActionState.LightMelee;
            Phase = StrikePhase.Windup;
            WeaponDrawn = true;
            GuardBroken = false;
            if (m.Heavy) AudioSynthManager.Instance?.PlayHeavyWindup();

            ActionSeconds = windup;
            PhaseProgress = 0f;
            Transform aim = AimTarget(m.Range + m.Lunge + 1.2f);
            float swing = m.Swing * Mathf.Lerp(1f, Weapon.Heft, 0.8f), contact = swing * m.HitAt;
            float start = Time.time;
            float lead = Mathf.Min(windup * 0.55f, 0.16f);
            _lungeStart = start + windup - lead;
            _lungeTime = lead + swing * Mathf.Min(0.92f, m.HitAt + 0.12f);
            float reach = Weapon.Length + (Weapon.Dual ? 0.22f : 0.30f);
            if (m.Clip == "ng_sweep") reach = 1.58f; // keep the broadside of the polearm in reach of a retreating guard
            _travel = m.Lunge * 0.20f;
            _covered = 0f;
            for (float t = 0f; t < 1f; t = (Time.time - start) / Mathf.Max(0.01f, windup))
            {
                PhaseProgress = t;
                float left = (1f - t) * windup;
                // Track a circling defender only until the front foot commits. A late sidestep still wins.
                if (aim != null && _covered <= 0f)
                    _travel = Mathf.Clamp(FlatDistance(aim) - reach, 0f, m.Lunge);
                if (left > 0.06f || windup < 0.2f) FaceToward(aim, 14f);
                WindupTick(m, left + contact);
                yield return null;
            }

            Phase = StrikePhase.Swing;
            WindupTick(m, Mathf.Min(0.34f, contact));
            if (m.Heavy) AudioSynthManager.Instance?.PlayHeavySwingWhoosh(); else AudioSynthManager.Instance?.PlayLightSwing();
            float swingStart = start + windup;
            for (float elapsed = Time.time - swingStart; elapsed < swing; elapsed = Time.time - swingStart)
            {
                PhaseProgress = Mathf.Clamp01(elapsed / swing);
                yield return null;
            }
            PhaseProgress = 1f;
            Phase = StrikePhase.Recover;
            if (recover > 0f) yield return new WaitForSeconds(recover);
            if (serial == _serial) EndAction();
        }

        // Integrate displacement, so a slow frame or hit-stop can't add or lose a whole frame of travel.
        Vector3 Lunge()
        {
            if (!Attacking || _covered >= _travel || Time.time < _lungeStart) return Vector3.zero;
            float distance = Mathf.SmoothStep(0f, _travel, (Time.time - _lungeStart) / _lungeTime);
            float step = distance - _covered;
            _covered = distance;
            // Backpedalling gives up the automatic step in, so a retreat never fights the lunge.
            float advance = this is PlayerController3D && !CurrentMove.Armored ? Mathf.Clamp01(1f + LocalStride.z / 1.4f) : 1f;
            return transform.forward * (step * advance);
        }

        internal bool CanHit(IStrikeTarget target) => !ReferenceEquals(target, this) && target.CanBeStruck && Opposes(target);

        internal StrikeResult Land(Move move, IStrikeTarget target, Vector3 point, Vector3 cut, bool intercepted = false)
        {
            var strike = MakeStrike(move);
            strike.By = this;
            strike.Intercepted = intercepted;
            strike.Sunfall = move.Sunfall;
            strike.SilentImpact = move.SilentImpact;
            strike.Point = point;
            strike.Cut = cut;
            Vector3 to = Vector3.ProjectOnPlane(target.Body.position - transform.position, Vector3.up);
            strike.Direction = to.sqrMagnitude > 0.01f ? to.normalized : transform.forward;
            var result = target.ReceiveStrike(strike);
            OnStrikeResolved(move, target, result);
            return result;
        }

        protected virtual bool Opposes(IStrikeTarget target) => true;
        protected virtual Strike MakeStrike(Move m) => new Strike { Damage = m.Damage, GuardDamage = m.GuardDamage, Heavy = m.Heavy, Unblockable = m.Unblockable };
        protected virtual void OnStrikeResolved(Move m, IStrikeTarget target, StrikeResult result) { }
        protected virtual void WindupTick(Move m, float secondsToContact) { }

        // ---- Being struck --------------------------------------------------------------------------------------

        protected enum Defence { None, Block, Parry }
        protected abstract Defence Defend(in Strike strike, bool facing);
        protected abstract void OnHurt(in Strike strike);
        protected abstract void OnKilled();
        protected virtual void OnEvaded() { }
        protected virtual void OnDefended(Defence how, in Strike strike) { }

        public StrikeResult ReceiveStrike(in Strike s)
        {
            if (!CanBeStruck) return StrikeResult.Missed;
            if (Invulnerable) { OnEvaded(); return StrikeResult.Evaded; }

            bool facing = Vector3.Dot(transform.forward, -s.Direction) > 0.15f;
            var how = s.Unblockable || GuardBroken ? Defence.None : Defend(s, facing);
            Vector3 clash = s.Point;
            Vector3 impulse = (s.Direction + Vector3.ProjectOnPlane(s.Cut, Vector3.up) * 0.42f).normalized;
            Pose?.Recoil(impulse, s.Point, (s.Heavy ? 1f : 0.64f) * (how == Defence.None ? 1f : 0.45f));
            if (how == Defence.Parry)
            {
                Guard = Mathf.Min(maxGuard, Guard + 14f);
                GameLoop.Instance?.Notify(CombatMoment.Parry, clash);
                OnDefended(how, s);
                s.By.Pose?.Recoil(-impulse, clash, 0.85f);
                s.By.OnParried(s);
                return StrikeResult.Parried;
            }
            if (how == Defence.Block)
            {
                _push = impulse * (s.Heavy ? 5f : 2.6f);
                s.By.Pose?.Recoil(-impulse, clash, 0.28f);
                OnDefended(how, s);
                if (DrainGuard(s.GuardDamage, clash)) return StrikeResult.GuardBroken;
                GameLoop.Instance?.Notify(CombatMoment.Block, clash);
                return StrikeResult.Blocked;
            }

            bool broken = GuardBroken;
            // The last slam resolves a lethal Sunfall. Keep its launch and air cuts nonlethal.
            Health = Mathf.Max(s.Sunfall ? Mathf.Min(Health, 1f) : 0f, Health - s.Damage * (broken ? 1.25f : 1f));
            _guardWait = guardRegenDelay;
            _push = impulse * (s.Heavy ? 8.6f : 3.5f);
            if (s.Heavy && !s.Sunfall && !Attacking && IsGrounded && !broken)
                _velocity.y = s.Cut.y > 0.28f ? 3.2f : 1.6f;
            _flash = 0.06f;
            Paint(Palette.SlashHeavyEdge * 0.35f);
            OnHurt(s);
            if (Health > 0f) return StrikeResult.Hit;
            OnKilled();
            return StrikeResult.Killed;
        }

        /// <summary>The attack this fighter threw was deflected.</summary>
        protected virtual void OnParried(in Strike s)
        {
            if (!DrainGuard(s.Heavy ? 45f : 30f)) React(HeroActionState.Hurt, 0.5f);
        }

        /// <summary>Swinging and dodging tire the arms that hold the guard up. Exertion alone never breaks it.</summary>
        protected void Exert(float amount)
        {
            Guard = Mathf.Max(1f, Guard - amount);
            _guardWait = guardRegenDelay;
        }

        protected bool DrainGuard(float amount, Vector3? contact = null)
        {
            Guard = Mathf.Max(0f, Guard - amount);
            _guardWait = guardRegenDelay;
            if (Guard > 0f) return false;
            GameLoop.Instance?.Notify(CombatMoment.GuardBreak, contact ?? Chest);
            React(HeroActionState.Stagger, StaggerSeconds);
            GuardBroken = true;
            return true;
        }

        protected virtual float StaggerSeconds => 1.2f;

        protected void Interrupt()
        {
            StopAllCoroutines();
            _serial++;
            _travel = 0f;
            _drive = Vector3.zero;
            Invulnerable = false;
            Phase = StrikePhase.None;
            CurrentMove = null;
        }

        protected virtual void EndAction()
        {
            Phase = StrikePhase.None;
            CurrentMove = null;
            Invulnerable = false;
            _drive = Vector3.zero;
            CurrentAction = HeroActionState.Idle;
        }

        protected void React(HeroActionState state, float seconds)
        {
            Interrupt();
            CurrentAction = state;
            ActionSeconds = seconds;
            WeaponDrawn = true;
            StartCoroutine(Reacting(seconds));
        }

        IEnumerator Reacting(float seconds)
        {
            yield return new WaitForSeconds(seconds);
            if (GuardBroken) { GuardBroken = false; Guard = maxGuard; }
            EndAction();
            OnRecovered();
        }

        protected virtual void OnRecovered() { }

        protected void Restore()
        {
            Interrupt();
            Health = maxHealth;
            Guard = maxGuard;
            GuardBroken = false;
            _push = Vector3.zero;
            CurrentAction = HeroActionState.Idle;
        }

        protected void Teleport(Vector3 position, Quaternion rotation)
        {
            _cc.enabled = false;
            transform.SetPositionAndRotation(position, rotation);
            _cc.enabled = true;
            _velocity = _stride = Vector3.zero;
        }

        // ---- Movement ----------------------------------------------------------------

        // Water slows self-propelled steps and lunges. Knockback and cinematic carries keep their timing.
        protected virtual float MovementScale => 1f;

        protected void Motor(Vector3 wish, Vector3? leap = null, Vector3 step = default)
        {
            if (_guardWait > 0f) _guardWait -= Time.deltaTime;
            else if (!GuardBroken) Guard = Mathf.Min(maxGuard, Guard + guardRegen * (CurrentAction == HeroActionState.Block ? 0.35f : 1f) * Time.deltaTime);

            if (_cc.isGrounded && _velocity.y < 0f) _velocity.y = -2f;
            _velocity.y += gravity * Time.deltaTime;
            float traction = _cc.isGrounded ? 1f : .25f;
            if (_cc.isGrounded && WeaponDrawn)
            {
                // Push off the planted foot to change direction. Retain some glide on release.
                float turn = Mathf.Clamp01(-Vector3.Dot(_stride.normalized, wish.normalized));
                traction = 1.32f + turn * .86f;
            }
            _stride = Vector3.MoveTowards(_stride, wish * MovementScale, acceleration * traction * Time.deltaTime);
            _push = Vector3.MoveTowards(_push, Vector3.zero, 26f * Time.deltaTime);
            if (leap.HasValue) _velocity.y = 0f;
            var flags = _cc.Move(leap ?? ((step + Lunge()) * MovementScale + (_stride + _drive * MovementScale + _push + Vector3.up * _velocity.y) * Time.deltaTime));
            if ((flags & CollisionFlags.Sides) != 0 && _push.sqrMagnitude > 30f)
            {
                Vector3 impact = Chest + _push.normalized * _cc.radius;
                Pose?.Recoil(-_push.normalized, impact, 0.75f);
                FeelAndVfxManager.Instance?.SurfaceImpact(impact, -_push.normalized, true, false);
                _push *= -0.28f;
            }

            // Soft circular arena clamp inside the courtyard walls
            Vector2 flat = new Vector2(transform.position.x, transform.position.z);
            if (flat.magnitude > arenaRadius)
            {
                flat = flat.normalized * arenaRadius;
                _cc.enabled = false;
                transform.position = new Vector3(flat.x, transform.position.y, flat.y);
                _cc.enabled = true;
            }

            if (_cc.isGrounded && !_wasGrounded && _velocity.y <= 0f)
            {
                FeelAndVfxManager.Instance?.PlayLandPuff(transform.position);
            }
            _wasGrounded = _cc.isGrounded;
        }

        protected void FaceToward(Transform target, float speed)
        {
            if (target != null) FaceDirection(target.position - transform.position, speed);
        }

        protected void FaceDirection(Vector3 direction, float speed)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(direction), 1f - Mathf.Exp(-speed * Time.deltaTime));
        }

        protected float FlatDistance(Transform t) => Vector3.ProjectOnPlane(t.position - transform.position, Vector3.up).magnitude;

        protected void UpdateSecondary()
        {
            if (_flash > 0f)
            {
                _flash -= Time.unscaledDeltaTime;
                if (_flash <= 0f) foreach (var r in _skins) if (r != null) r.SetPropertyBlock(null);
            }
        }

        void Paint(Color emission)
        {
            foreach (var r in _skins)
            {
                if (r == null) continue;
                r.GetPropertyBlock(_block);
                _block.SetColor("_EmissionColor", emission);
                r.SetPropertyBlock(_block);
            }
        }
    }
}
