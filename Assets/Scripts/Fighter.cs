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
    /// parries, staggers and ground movement. HeroPose bends the body around whatever this class does with the weapon.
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
        [SerializeField] protected float arenaRadius = 12.0f;

        [Header("Procedural Motion Tunables")]
        [SerializeField] float stepFreq = 2.6f;
        [SerializeField] float bobAmp = 0.05f;

        [Header("Articulated Rig References")]
        [SerializeField] protected Transform visualRoot;
        [SerializeField] protected Transform torso;
        [SerializeField] Transform scarfSeg1;
        [SerializeField] Transform scarfSeg2;
        [SerializeField] protected Transform swordPivot;
        [SerializeField] protected Transform offhandPivot;
        [SerializeField] TrailRenderer swordTrail;
        [SerializeField] TrailRenderer offhandTrail;

        protected CharacterController _cc;
        protected Vector3 _velocity, _drive, _push, _stride;
        protected float _squashTimer;
        protected int _serial;
        float _gaitBlend, _gaitPhase, _scarfLagYaw, _guardWait, _flash;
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
        public float GaitBlend => _gaitBlend;
        public float GaitPhase => _gaitPhase;
        public Vector2 GaitDirection { get; private set; } = Vector2.up;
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
            _skins = GetComponentsInChildren<MeshRenderer>(true);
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

            Vector3 p = swordPivot.localPosition, op = OffhandPosition;
            Quaternion r = swordPivot.localRotation, or = OffhandRotation;
            Transform aim = AimTarget(m.Range + m.Lunge + 1.2f);
            float swing = m.Swing * Mathf.Lerp(1f, Weapon.Heft, 0.8f), contact = swing * m.HitAt;
            for (float t = 0f; t < 1f; t += Time.deltaTime / Mathf.Max(0.01f, windup))
            {
                float e = Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, t * 1.15f));
                swordPivot.localPosition = Vector3.Lerp(p, m.P0, e);
                swordPivot.localRotation = Quaternion.Slerp(r, Quaternion.Euler(m.R0), e);
                if (Weapon.Dual)
                {
                    offhandPivot.localPosition = Vector3.Lerp(op, Mirror(m.P0), e);
                    offhandPivot.localRotation = Quaternion.Slerp(or, MirrorRotation(m.R0), e);
                }
                LeanBody(m, 0f, e);
                float left = (1f - t) * windup;
                if (left > 0.08f || windup < 0.2f) FaceToward(aim, 9f);
                WindupTick(m, left + contact);
                yield return null;
            }

            Phase = StrikePhase.Swing;
            if (m.Heavy) AudioSynthManager.Instance?.PlayHeavySwingWhoosh(); else AudioSynthManager.Instance?.PlayLightSwing();
            Trails(true, m.Unblockable ? Palette.SlashHeavyEdge : m.Heavy ? Palette.SlashHeavyCore : Palette.SlashLight);

            float gap = aim != null ? FlatDistance(aim) - BodyRadius : m.Range;
            float travel = aim != null ? Mathf.Clamp(gap - m.Range * 0.6f, 0f, m.Lunge * 0.65f) : m.Lunge * 0.2f;
            int landed = 0;
            for (float t = 0f; t < 1f; t += Time.deltaTime / swing)
            {
                _drive = transform.forward * (travel / swing * 1.5f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t)));
                PlaceSwing(m, t);
                while (landed < m.Hits && t >= m.HitAt + landed * 0.28f)
                {
                    landed++;
                    Land(m);
                    if (serial != _serial) yield break; // parried or interrupted by the exchange
                }
                yield return null;
            }
            _drive = Vector3.zero;
            PlaceSwing(m, 1f);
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

        void PlaceSwing(Move m, float t)
        {
            float e = Travel(m, t);
            swordPivot.localPosition = Vector3.Lerp(m.P0, m.P1, e);
            swordPivot.localRotation = Quaternion.Euler(Vector3.Lerp(m.R0, m.R1, e));
            if (Weapon.Dual)
            {
                float late = Mathf.Clamp01((t - m.OffhandLag) / (1f - m.OffhandLag));
                float o = Travel(m, late);
                offhandPivot.localPosition = Mirror(Vector3.Lerp(m.P0, m.P1, o));
                offhandPivot.localRotation = MirrorRotation(Vector3.Lerp(m.R0, m.R1, o));
            }
            LeanBody(m, e, 1f);
        }

        /// <summary>Steel has mass: it gathers speed, is fastest through the target, and carries past it.</summary>
        static float Travel(Move m, float t) => m.Overhead && m.Heavy ? Mathf.Pow(t, 2.2f) : Mathf.SmoothStep(0f, 1f, Mathf.Pow(t, 1.15f));

        void LeanBody(Move m, float e, float weight)
        {
            float pitch = m.Overhead ? Mathf.Lerp(-14f, 16f, e) : m.Thrust ? Mathf.Lerp(-4f, 14f, e) : 9f;
            float yaw = m.Overhead ? 0f : Mathf.Lerp(m.R0.y, m.R1.y, e) * 0.22f;
            visualRoot.localRotation = Quaternion.Slerp(visualRoot.localRotation, Quaternion.Euler(pitch, yaw, 0f), weight);
            visualRoot.localPosition = Vector3.Lerp(visualRoot.localPosition, Vector3.zero, weight);
        }

        void Land(Move m)
        {
            // Copied because a kill or a parry can change the list while it is being walked
            foreach (var target in Targets.ToArray())
            {
                if (ReferenceEquals(target, this) || !target.CanBeStruck || !Opposes(target)) continue;
                Vector3 to = Vector3.ProjectOnPlane(target.Body.position - transform.position, Vector3.up);
                if (to.magnitude - BodyRadius > m.Range || Mathf.Abs(target.Body.position.y - transform.position.y) > 2.2f) continue;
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

        // ---- Movement and carried-weapon motion ----------------------------------------------------------------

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
                _squashTimer = 0.12f;
                FeelAndVfxManager.Instance?.PlayLandPuff(transform.position);
            }
            _wasGrounded = _cc.isGrounded;

            if (_stride.sqrMagnitude > 0.04f)
            {
                Vector3 local = transform.InverseTransformDirection(_stride).normalized;
                GaitDirection = Vector2.Lerp(GaitDirection, new Vector2(local.x, local.z), 1f - Mathf.Exp(-12f * Time.deltaTime));
            }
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

        /// <summary>Breathing, running bob, reactions, and where the weapon is carried whenever no attack owns it.</summary>
        protected void UpdateProceduralMotion(float speedN)
        {
            float dt = Time.deltaTime;
            _gaitBlend = Mathf.MoveTowards(_gaitBlend, speedN, dt * 4.5f);
            _gaitPhase += dt * stepFreq * Mathf.PI * 2f * Mathf.Max(0.35f, _gaitBlend);
            float sinGait = Mathf.Sin(_gaitPhase), breath = Mathf.Sin(Time.time * 2.6f);
            bool down = CurrentAction == HeroActionState.Down;

            float bobY = Mathf.Abs(sinGait) * bobAmp * _gaitBlend + breath * 0.018f * (1f - _gaitBlend);
            visualRoot.localPosition = Vector3.Lerp(visualRoot.localPosition, down ? new Vector3(0f, 0.17f, 0.75f) : new Vector3(0f, bobY, 0f), 1f - Mathf.Exp(-dt * (down ? 7f : 40f)));

            Vector3 scale = Vector3.one;
            if (_squashTimer > 0f) scale = new Vector3(1.03f, 0.95f, 1.03f);
            else if (!_cc.isGrounded && _velocity.y > 0.5f) scale = new Vector3(0.99f, 1.02f, 0.99f);
            visualRoot.localScale = Vector3.Lerp(visualRoot.localScale, scale, dt * 16f);

            Quaternion lean = Quaternion.Euler(8.5f * _gaitBlend * GaitDirection.y, 0f, sinGait * 2.5f * _gaitBlend - 7f * _gaitBlend * GaitDirection.x);
            if (down) lean = Quaternion.Euler(-86f, 0f, 0f);
            else if (CurrentAction == HeroActionState.Hurt) lean = Quaternion.Euler(-11f, 9f, 3f);
            visualRoot.localRotation = Quaternion.Slerp(visualRoot.localRotation, lean, 1f - Mathf.Exp(-dt * (down ? 7f : 14f)));
            if (torso != null) torso.localScale = new Vector3(1f - breath * 0.015f, 1f + breath * 0.025f, 1f);

            WeaponPose pose = WeaponDrawn ? Weapon.Ready : Weapon.Rest;
            float follow = 14f;
            if (CurrentAction == HeroActionState.Block) { pose = Weapon.Guard; follow = 34f; }
            else if (CurrentAction == HeroActionState.Hurt) pose.Rot.x -= 30f;
            else if (CurrentAction == HeroActionState.Stagger || down) { pose.Pos += new Vector3(0.04f, -0.22f, 0f); pose.Rot.x = 118f; follow = 9f; }
            pose.Rot.x += breath * 2f;
            pose.Pos.y += WeaponDrawn ? Mathf.Abs(sinGait) * 0.03f * _gaitBlend : 0f;
            float k = 1f - Mathf.Exp(-dt * follow);
            swordPivot.localPosition = Vector3.Lerp(swordPivot.localPosition, pose.Pos, k);
            swordPivot.localRotation = Quaternion.Slerp(swordPivot.localRotation, Quaternion.Euler(pose.Rot), k);
            if (Weapon.Dual)
            {
                offhandPivot.localPosition = Vector3.Lerp(offhandPivot.localPosition, Mirror(pose.Pos), k);
                offhandPivot.localRotation = Quaternion.Slerp(offhandPivot.localRotation, MirrorRotation(pose.Rot), k);
            }
        }

        protected void UpdateSecondary(float speedN)
        {
            if (_squashTimer > 0f) _squashTimer -= Time.deltaTime;
            if (_flash > 0f)
            {
                _flash -= Time.unscaledDeltaTime;
                if (_flash <= 0f) foreach (var r in _skins) if (r != null) r.SetPropertyBlock(null); // HeroPose re-applies the joints this same frame
            }
            float flutter = Mathf.Sin(Time.time * (3.5f + speedN * 6f)) * (7f + speedN * 14f);
            float trailPitch = 18f + speedN * 48f;
            _scarfLagYaw = Mathf.Lerp(_scarfLagYaw, flutter, Time.deltaTime * 10f);
            if (scarfSeg1 != null) scarfSeg1.localRotation = Quaternion.Euler(trailPitch, _scarfLagYaw, 0f);
            if (scarfSeg2 != null) scarfSeg2.localRotation = Quaternion.Euler(trailPitch * 0.45f, _scarfLagYaw * 1.35f, 0f);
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

        Vector3 OffhandPosition => offhandPivot != null ? offhandPivot.localPosition : Vector3.zero;
        Quaternion OffhandRotation => offhandPivot != null ? offhandPivot.localRotation : Quaternion.identity;
        static Vector3 Mirror(Vector3 p) => new Vector3(-p.x, p.y, p.z);
        static Quaternion MirrorRotation(Vector3 e) => Quaternion.Euler(e.x, -e.y, -e.z);
    }
}
