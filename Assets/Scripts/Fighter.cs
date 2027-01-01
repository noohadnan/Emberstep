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
        public bool Heavy, Unblockable;
        public Vector3 Direction;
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
        const float BodyRadius = 0.45f;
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
        public StrikePhase Phase { get; private set; }
        public Move CurrentMove { get; private set; }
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
        public float PhaseProgress { get; private set; }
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

        /// <summary>The part of this body closest to somebody, and how thick it is there. Long bodies override it.</summary>
        public virtual Vector3 NearestTo(Vector3 from, out float girth) { girth = BodyRadius; return transform.position; }

        /// <summary>The flat way to the nearest part of a target.</summary>
        protected Vector3 WayTo(Transform target, out float girth)
        {
            girth = BodyRadius;
            Vector3 at = target.TryGetComponent<Fighter>(out var fighter) ? fighter.NearestTo(transform.position, out girth) : target.position;
            return Vector3.ProjectOnPlane(at - transform.position, Vector3.up);
        }

        /// <summary>How far away a target is, counting a thick body as nearer.</summary>
        protected float Gap(Transform target) => WayTo(target, out float girth).magnitude - girth + BodyRadius;

        protected virtual void Awake()
        {
            _cc = GetComponent<CharacterController>();
            _skins = System.Array.FindAll(GetComponentsInChildren<Renderer>(true), r => r is SkinnedMeshRenderer || r is MeshRenderer);
            _block = new MaterialPropertyBlock();
            Health = maxHealth;
            Guard = maxGuard;
            Equip(Weapon);
            Trails(false);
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

        /// <summary>Plays one move. Hits always resolve, even when a slow frame skips past the contact point.</summary>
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
            for (float t = 0f; t < 1f; t += Time.deltaTime / Mathf.Max(0.01f, windup))
            {
                PhaseProgress = t;
                float left = (1f - t) * windup;
                if (aim != null && (left > 0.08f || windup < 0.2f)) FaceDirection(WayTo(aim, out _), 9f);
                WindupTick(m, left + contact);
                yield return null;
            }

            Phase = StrikePhase.Swing;
            if (m.Heavy) AudioSynthManager.Instance?.PlayHeavySwingWhoosh(); else AudioSynthManager.Instance?.PlayLightSwing();
            Trails(true, m.Unblockable ? Palette.SlashHeavyEdge : m.Heavy ? Palette.SlashHeavyCore : Palette.SlashLight);

            float gap = aim != null ? Gap(aim) - BodyRadius : m.Range;
            float travel = aim != null ? Mathf.Clamp(gap - m.Range * 0.6f, 0f, m.Lunge * 0.65f) : m.Lunge * 0.2f;
            int landed = 0;
            for (float t = 0f; t < 1f; t += Time.deltaTime / swing)
            {
                _drive = transform.forward * (travel / swing * 1.5f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t)));
                PhaseProgress = t;
                while (landed < m.Hits && t >= m.HitAt + landed * 0.28f)
                {
                    landed++;
                    Land(m);
                    if (serial != _serial) yield break; // parried or interrupted by the exchange
                }
                yield return null;
            }
            _drive = Vector3.zero;
            PhaseProgress = 1f;
            while (landed < m.Hits)
            {
                landed++;
                Land(m);
                if (serial != _serial) yield break;
            }

            if (m.Slam)
            {
                AudioSynthManager.Instance?.PlayHeavyGroundImpact();
                GameLoop.Instance?.NotifyHeavyGroundSlam(transform.position + transform.forward * Mathf.Min(m.Range * 0.85f, 3.1f) + Vector3.up * 0.08f);
            }
            Phase = StrikePhase.Recover;
            if (recover > 0f)
            {
                Trails(false);
                yield return new WaitForSeconds(Mathf.Min(0.07f, recover));
                yield return new WaitForSeconds(Mathf.Max(0f, recover - 0.07f));
            }
            EndAction();
        }

        void Land(Move m)
        {
            OnSwept(m);
            // Copied because a kill or a parry can change the list while it is being walked
            foreach (var target in Targets.ToArray())
            {
                if (ReferenceEquals(target, this) || !target.CanBeStruck || !Opposes(target)) continue;
                Vector3 to = WayTo(target.Body, out float girth);
                if (to.magnitude - girth > m.Range || Mathf.Abs(target.Body.position.y - transform.position.y) > 2.2f) continue;
                if (to.magnitude > 0.9f && Vector3.Angle(transform.forward, to) > m.Arc) continue;
                var strike = MakeStrike(m);
                strike.By = this;
                strike.Direction = to.sqrMagnitude > 0.01f ? to.normalized : transform.forward;
                int serial = _serial;
                OnStrikeResolved(m, target, target.ReceiveStrike(strike));
                if (serial != _serial) return;
            }
        }

        protected virtual bool Opposes(IStrikeTarget target) => true;
        protected virtual Strike MakeStrike(Move m) => new Strike { Damage = m.Damage, GuardDamage = m.GuardDamage, Heavy = m.Heavy, Unblockable = m.Unblockable };
        protected virtual void OnStrikeResolved(Move m, IStrikeTarget target, StrikeResult result) { }
        /// <summary>The weapon has just passed through its arc, whether or not it met anybody.</summary>
        protected virtual void OnSwept(Move m) { }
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
            Vector3 clash = transform.position + Vector3.up * 1.3f - s.Direction * 0.6f;
            if (how == Defence.Parry)
            {
                Guard = Mathf.Min(maxGuard, Guard + 14f);
                GameLoop.Instance?.Notify(CombatMoment.Parry, clash);
                OnDefended(how, s);
                s.By.OnParried(s);
                return StrikeResult.Parried;
            }
            if (how == Defence.Block)
            {
                _push = s.Direction * (s.Heavy ? 6f : 3f);
                OnDefended(how, s);
                if (DrainGuard(s.GuardDamage)) return StrikeResult.GuardBroken;
                GameLoop.Instance?.Notify(CombatMoment.Block, clash);
                return StrikeResult.Blocked;
            }

            bool broken = GuardBroken;
            Health = Mathf.Max(0f, Health - s.Damage * (broken ? 1.25f : 1f));
            _guardWait = guardRegenDelay;
            _push = s.Direction * (s.Heavy ? 7f : 2.5f);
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

        protected bool DrainGuard(float amount)
        {
            Guard = Mathf.Max(0f, Guard - amount);
            _guardWait = guardRegenDelay;
            if (Guard > 0f) return false;
            GameLoop.Instance?.Notify(CombatMoment.GuardBreak, Chest);
            React(HeroActionState.Stagger, StaggerSeconds);
            GuardBroken = true;
            return true;
        }

        /// <summary>Ends a broken guard at once.</summary>
        protected void Steady() { GuardBroken = false; Guard = maxGuard; }

        protected virtual float StaggerSeconds => 1.2f;

        protected void Interrupt()
        {
            StopAllCoroutines();
            _serial++;
            _drive = Vector3.zero;
            Invulnerable = false;
            Phase = StrikePhase.None;
            CurrentMove = null;
            Trails(false);
        }

        protected virtual void EndAction()
        {
            Phase = StrikePhase.None;
            CurrentMove = null;
            Invulnerable = false;
            _drive = Vector3.zero;
            Trails(false);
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

        protected void Motor(Vector3 wish)
        {
            if (_guardWait > 0f) _guardWait -= Time.deltaTime;
            else if (!GuardBroken) Guard = Mathf.Min(maxGuard, Guard + guardRegen * (CurrentAction == HeroActionState.Block ? 0.35f : 1f) * Time.deltaTime);

            if (_cc.isGrounded && _velocity.y < 0f) _velocity.y = -2f;
            _velocity.y += gravity * Time.deltaTime;
            _stride = Vector3.MoveTowards(_stride, wish, acceleration * (_cc.isGrounded ? 1f : 0.25f) * Time.deltaTime); // momentum: no instant starts, stops or air turns
            _push = Vector3.MoveTowards(_push, Vector3.zero, 26f * Time.deltaTime);
            _cc.Move((_stride + _drive + _push + Vector3.up * _velocity.y) * Time.deltaTime);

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

        void Trails(bool on, Color color = default)
        {
            Trail(swordTrail, on, color);
            Trail(offhandTrail, on && Weapon.Dual, color);
        }

        static void Trail(TrailRenderer trail, bool on, Color color)
        {
            if (trail == null) return;
            if (on)
            {
                trail.startColor = Palette.WithAlpha(color, 0.30f);
                trail.endColor = Palette.WithAlpha(color, 0f);
                trail.widthMultiplier = 0.16f;
                trail.time = 0.12f;
                if (!trail.emitting) trail.Clear();
            }
            trail.emitting = on;
        }

    }
}
