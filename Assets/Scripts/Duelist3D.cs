using System.Collections;
using UnityEngine;

namespace Emberstep
{
    /// <summary>
    /// The masked duelist. Waits across the courtyard until the hero comes close, then circles, guards, answers pressure
    /// with counters and attacks in readable strings: a pale glint just before a blow that can be parried, a red one for a blow
    /// that must be dodged. Each defeat brings it back quicker, with the next weapon.
    /// </summary>
    public class Duelist3D : Fighter
    {
        [Header("Duelist")]
        [SerializeField] float wakeDistance = 5.5f;
        [SerializeField] float strafeSpeed = 1.1f;
        [SerializeField] float chaseSpeed = 3.2f;

        static readonly Weapon[] Order = { Armory.Katana, Armory.Naginata, Armory.TwinBlades, Armory.Greatsword };

        Vector3 _home, _wish;
        Quaternion _homeRotation;
        bool _awake, _lastOfString, _glinted, _counter;
        float _guardUntil, _side = 1f;
        int _blocked;

        public int Bout { get; private set; }
        public bool Dueling => _awake && Health > 0f;
        public string Title => "ASHEN RONIN  ·  " + Weapon.Name;
        static PlayerController3D Hero => PlayerController3D.Hero;
        float Haste => Mathf.Max(0.75f, 1f - 0.05f * Bout);
        protected override float StaggerSeconds => 3.2f;

        protected override void Awake()
        {
            base.Awake();
            _home = transform.position;
            _homeRotation = transform.rotation;
            Equip(Order[0]);
        }

        void Start()
        {
            if (GameLoop.Instance != null) { GameLoop.Instance.SandboxReset += OnSandboxReset; GameLoop.Instance.DuelEnded += OnDuelEnded; }
        }

        void OnDestroy()
        {
            if (GameLoop.Instance != null) { GameLoop.Instance.SandboxReset -= OnSandboxReset; GameLoop.Instance.DuelEnded -= OnDuelEnded; }
        }

        protected override Transform AimTarget(float reach) => Hero != null ? Hero.transform : null;
        protected override bool Opposes(IStrikeTarget target) => ReferenceEquals(target, Hero);

        void Update()
        {
            if (Playing && !_awake && Health > 0f && Hero != null && Hero.CanBeStruck && FlatDistance(Hero.transform) < wakeDistance) Wake();

            Vector3 wish = Playing && Free && _awake ? _wish : Vector3.zero;
            if (Free && _awake) FaceToward(Hero.transform, 9f);
            if (Playing) Motor(wish);
            if (Free) CurrentAction = Time.time < _guardUntil ? HeroActionState.Block : _stride.sqrMagnitude > 0.2f ? HeroActionState.Run : HeroActionState.Idle;
            float speedN = Vector3.ProjectOnPlane(_stride, Vector3.up).magnitude / 4.4f;
            if (!Attacking) UpdateProceduralMotion(speedN);
            UpdateSecondary(speedN);
        }

        void Wake()
        {
            _awake = true;
            WeaponDrawn = true;
            _blocked = 0;
            GameLoop.Instance.BeginDuel(this);
            StartCoroutine(Brain(1.6f));
        }

        IEnumerator Brain(float pause)
        {
            if (!_counter) yield return Circle(pause);
            while (Hero != null && Hero.CanBeStruck)
            {
                for (float t = 0f; t < 2.5f && FlatDistance(Hero.transform) > Weapon.Lights[0].Range + 1.3f; t += Time.deltaTime)
                {
                    _wish = transform.forward * chaseSpeed;
                    yield return null;
                }
                _wish = Vector3.zero;

                float roll = Random.value;
                if (_counter) roll = 0.5f + roll * 0.5f;
                _counter = false;
                if (roll < 0.20f || FlatDistance(Hero.transform) > Weapon.Lights[0].Range + 2.5f) yield return Peril();
                else if (roll < 0.42f) yield return Swing(Weapon.Heavy, 1.05f, true);
                else yield return Combo(Random.Range(2, 3 + Mathf.Min(2, Bout)));

                yield return Circle(Random.Range(1.1f, 2.4f) * Haste);
            }
            _wish = Vector3.zero;
        }

        IEnumerator Circle(float seconds)
        {
            if (Random.value < 0.5f) _side = -_side;
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                float d = FlatDistance(Hero.transform);
                _wish = transform.right * (_side * strafeSpeed) + transform.forward * Mathf.Clamp((d - 3.4f) * 1.5f, -1.4f, 1.8f);
                yield return null;
            }
            _wish = Vector3.zero;
        }

        IEnumerator Combo(int length)
        {
            for (int i = 0; i < length; i++)
            {
                bool last = i == length - 1;
                yield return Swing(Weapon.Lights[i % Weapon.Lights.Length], i == 0 ? 0.80f : Random.Range(0.50f, 0.68f), last);
                if (FlatDistance(Hero.transform) > Weapon.Lights[0].Range + 3f) yield break;
            }
        }

        IEnumerator Peril()
        {
            GameLoop.Instance.Notify(CombatMoment.Peril, Chest + Vector3.up * 0.9f);
            yield return Swing(Weapon.Peril, 1.10f, true);
        }

        /// <summary>The hero's moves, wound up long enough to read and followed by an opening after the last blow.</summary>
        IEnumerator Swing(Move m, float windup, bool last)
        {
            _lastOfString = last;
            _glinted = false;
            return Attack(m, windup * Haste, last ? 1.05f * Haste : 0.16f);
        }

        protected override void WindupTick(Move m, float secondsToContact)
        {
            if (_glinted || m.Unblockable || secondsToContact > 0.34f) return;
            _glinted = true;
            GameLoop.Instance.Notify(CombatMoment.Glint, SwordPivot.TransformPoint(0f, Weapon.Length * 0.6f, 0f));
        }

        protected override Strike MakeStrike(Move m) => new Strike
        {
            Damage = m.Unblockable ? 46 : m.Heavy ? 36 : m.Hits > 1 ? 10 : 19,
            GuardDamage = m.Heavy ? 40f : m.Hits > 1 ? 10f : 19f,
            Heavy = m.Heavy, Unblockable = m.Unblockable
        };

        // ---- Defence -------------------------------------------------------------------------------------------

        protected override Defence Defend(in Strike strike, bool facing)
        {
            if (!_awake) return Defence.None;
            return Free && facing && Random.value < 0.86f ? Defence.Block : Defence.None;
        }

        protected override void OnDefended(Defence how, in Strike strike)
        {
            _guardUntil = Time.time + 0.42f;
            if (++_blocked < 4 || Guard - strike.GuardDamage <= 0f) return;
            _blocked = 0;
            _counter = true;
            Interrupt();
            CurrentAction = HeroActionState.Idle;
            StartCoroutine(Brain(0f));
        }

        protected override void OnParried(in Strike s)
        {
            GameLoop.Instance.RecordParry();
            if (DrainGuard(s.Heavy ? 45f : CurrentMove != null && CurrentMove.Hits > 1 ? 13f : 26f)) return;
            if (_lastOfString || s.Heavy) React(HeroActionState.Hurt, 1.25f);
        }

        protected override void OnHurt(in Strike s)
        {
            GameLoop.Instance.RecordDummyHit(transform.position + Vector3.up * 1.65f, Mathf.RoundToInt(s.Damage * (GuardBroken ? 1.25f : 1f)), s.Heavy);
            AudioSynthManager.Instance?.PlayDummyImpact(s.Heavy);
            if (Health <= 0f) return;
            if (!_awake) { Wake(); return; }
            if (GuardBroken || (Attacking && (!s.Heavy || CurrentMove.Unblockable))) return; // light blows do not stop a committed attack
            if (CurrentAction == HeroActionState.Hurt && !s.Heavy) return;                    // no endless stun from quick strings
            React(HeroActionState.Hurt, s.Heavy ? 0.85f : 0.45f);
        }

        protected override void OnRecovered()
        {
            if (_awake && Health > 0f) StartCoroutine(Brain(0.35f));
        }

        protected override void OnKilled()
        {
            Interrupt();
            _awake = false;
            CurrentAction = HeroActionState.Down;
            GameLoop.Instance.Notify(CombatMoment.DuelistFell, Chest);
            Hero.RewardVictory();
            GameLoop.Instance.EndDuel(true);
            StartCoroutine(Return());
        }

        IEnumerator Return()
        {
            yield return new WaitForSeconds(4f);
            FeelAndVfxManager.Instance?.PlayLandPuff(transform.position);
            Bout++;
            GoHome();
        }

        void OnDuelEnded(bool won) { if (!won) GoHome(); }
        void OnSandboxReset() { Bout = 0; GoHome(); }

        void GoHome()
        {
            Restore();
            _awake = false;
            _wish = Vector3.zero;
            _guardUntil = 0f;
            WeaponDrawn = false;
            Equip(Order[Bout % Order.Length]);
            Teleport(_home, _homeRotation);
        }
    }
}
