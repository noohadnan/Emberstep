using UnityEngine;

namespace Emberstep
{
    /// <summary>A successful Sunfall pairs the two actors until the slam. All movement uses scaled time.</summary>
    internal sealed class SunfallCombo
    {
        public const float Chase = 0.22f, Cross = 0.67f, Chop = 1.47f, Crash = 1.81f, Finish = 2.19f;

        // Each beat owns its contact time, follow-through direction and striking hand.
        internal readonly struct Cut
        {
            public readonly float Time, Angle, Width;
            public readonly int Hand;
            public readonly bool Thrust;
            public Cut(float time, float angle, float width, int hand = 0, bool thrust = false)
            {
                Time = time; Angle = angle; Width = width; Hand = hand; Thrust = thrust;
            }
            public Vector2 Axis => new Vector2(Mathf.Cos(Angle * Mathf.Deg2Rad), Mathf.Sin(Angle * Mathf.Deg2Rad));
        }

        static readonly Cut[] Draw = { new(Cross, 28f, .075f), new(1.07f, 155f, .07f), new(Chop, -61f, .09f) };
        static readonly Cut[] Cleave = { new(Cross, 64f, .155f), new(Chop, -90f, .14f) };
        static readonly Cut[] Flurry = { new(Cross, 145f, .082f), new(.85f, 32f, .08f, 1),
            new(1.03f, -138f, .08f), new(1.21f, -38f, .08f, 1), new(Chop, -124f, .09f, 2) };
        static readonly Cut[] Spear = { new(Cross, 9f, .132f), new(1.12f, 0f, .085f, thrust: true), new(Chop, -78f, .11f) };

        Cut[] _sequence;
        public Cut[] Cuts => _sequence;
        readonly Move _airCut = new Move { Armored = true, Sunfall = true, Heavy = true };
        public float Ease(float from, float to) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, Age));
        public float Bank => _sequence == Draw ? 7f - 14f * Ease(.73f, .92f) + 12f * Ease(1.12f, 1.32f)
            : _sequence == Flurry ? 8f * Mathf.Sin(8f * Age) : _sequence == Spear ? -6f : 4f;
        public float Accent
        {
            get
            {
                float weight = 0f;
                foreach (var beat in _sequence)
                    weight = Mathf.Max(weight, Mathf.SmoothStep(1f, 0f, Mathf.Abs(Age - beat.Time) / (beat.Width * 1.6f)));
                return weight;
            }
        }
        public int Trail(int hand)
        {
            if (Extra) return ExtraTime > .23f && ExtraTime < .77f ? 10 + ExtraCount : 0;
            for (int i = 0; i < _sequence.Length; i++)
            {
                Cut b = _sequence[i];
                if ((b.Hand == hand || b.Hand == 2) && Mathf.Abs(Age - b.Time) <= b.Width * .88f) return i + 1;
            }
            return 0;
        }

        public float LastHit { get; private set; }
        public Vector3 Contact { get; private set; }
        public Cut LastCut { get; private set; }
        public float Age { get; private set; }
        public bool Active => _target != null;
        public bool Landed { get; private set; }
        public Transform Victim => _target is MonoBehaviour component && component != null ? component.transform : null;
        public Vector3 Direction { get; private set; }
        public float Floor => _origin.y;
        public float Lift => Mathf.Max(0f, Victim.position.y - Floor);
        public float Follow => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Chase, Cross, Age));
        public float Descent => Mathf.InverseLerp(Chop, Crash, Age);
        public float Landing => Mathf.InverseLerp(Crash - 0.06f, Finish, Age);
        public float Framing => Mathf.SmoothStep(0f, 1f, Age / 0.24f) * (1f - Mathf.SmoothStep(0f, 1f, Landing));

        PlayerController3D _hero;
        IStrikeTarget _target;
        Duelist3D _foe;
        Vector3 _origin, _start;
        float _ground;
        int _hits;
        bool _bonusHit;
        public int Queued { get; private set; }
        float _bonusClock;
        const float BonusDuration = .245f;
        public bool Extra => _bonusClock > 0f;
        public float ExtraTime => Mathf.Clamp01(_bonusClock / BonusDuration);
        public int ExtraCount { get; private set; }
        public bool CanStrike => Active && Age < Chop && ExtraCount + Queued < 3 && _hits + Queued < _sequence.Length;
        public void QueueStrike() { if (CanStrike) Queued++; }

        // The paired motion holds at contact while the player cuts back across the same target.
        public Vector2 ReturnCut(Vector2 at, int hand)
        {
            if (!Extra) return at;
            float t = ExtraTime;
            float side = (ExtraCount % 2 == 0 ? 1f : -1f) * (hand == 0 ? 1f : -1f);
            Vector2 axis = new Vector2(.95f * side, -.62f);
            if (t < .25f) return Vector2.Lerp(at, -axis, Mathf.SmoothStep(0f, 1f, t * 4f));
            if (t < .75f) return axis * Mathf.SmoothStep(-1f, 1f, (t - .25f) * 2f);
            return Vector2.Lerp(axis, at, Mathf.SmoothStep(0f, 1f, (t - .75f) * 4f));
        }

        public void ResetLanding() => Landed = false;

        bool _kindled;

        public void Launch(PlayerController3D hero, IStrikeTarget target, float ground)
        {
            _hero = hero;
            _target = target;
            _kindled = hero.Kindled == target.Body;
            _foe = target as Duelist3D;
            _ground = ground;
            _start = hero.transform.position;
            _origin = target.Body.position;
            Direction = Vector3.ProjectOnPlane(_origin - _start, Vector3.up).normalized;
            if (Direction.sqrMagnitude < 0.5f) Direction = hero.transform.forward;
            Age = 0f;
            _sequence = hero.Weapon == Armory.Katana ? Draw : hero.Weapon == Armory.Greatsword ? Cleave
                : hero.Weapon.Dual ? Flurry : Spear;
            _airCut.Damage = 30 / _sequence.Length;
            _hits = ExtraCount = 0;
            _bonusClock = 0f;
            Queued = 0;
            LastHit = -1f;
            Landed = false;
            if (_foe != null) _foe.Launch(this);
        }

        public void Release()
        {
            if (_foe != null) _foe.Release(this);
            else if (_target is TrainingDummy3D dummy && dummy != null) dummy.transform.position = _origin;
            _target = null;
            _foe = null;
        }

        // First the target rises alone. The hero pushes off later and catches up at the apex.
        public Vector3 Step()
        {
            if (Extra)
            {
                float beforeCut = ExtraTime;
                _bonusClock += Time.deltaTime;
                if (beforeCut < .5f && ExtraTime > .5f) _bonusClock = BonusDuration * .5f;
                if (ExtraTime >= 1f) _bonusClock = 0f;
                return Vector3.zero;
            }
            float before = Age;
            Age += Time.deltaTime;
            // Preserve even the quickest draw pose across a long frame.
            foreach (Cut beat in _sequence)
            {
                if (before < beat.Time && Age > beat.Time) Age = beat.Time;
                if (before < beat.Time - beat.Width && Age >= beat.Time - beat.Width)
                {
                    if (_sequence == Cleave || beat.Time == Chop) AudioSynthManager.Instance?.PlayHeavySwingWhoosh();
                    else AudioSynthManager.Instance?.PlayLightSwing();
                }
            }
            if (_sequence == Draw && LastHit >= 0f && before < LastHit + .07f && Age >= LastHit + .07f)
                AudioSynthManager.Instance?.PlayDrawRing();
            if (before < Chase && Age >= Chase)
            {
                AudioSynthManager.Instance?.PlayHeavySwingWhoosh();
                FeelAndVfxManager.Instance?.PlayJumpPuff(_hero.transform.position);
            }
            if (!Landed)
            {
                float up = Mathf.Clamp01(Age / Cross);
                float height = 4.25f * up * (2f - up) + 0.33f * Mathf.Sin(Mathf.PI * Mathf.InverseLerp(Cross, Chop, Age));
                height *= 1f - Descent * (0.42f + 0.58f * Descent);
                Vector3 goal = _origin + Vector3.up * height;
                if (_foe != null)
                {
                    goal += Direction * (1.32f * Mathf.SmoothStep(0f, 1f, up) + 0.52f * Descent);
                    _foe.Carry(goal);
                }
                else Victim.position = goal;

                if (Age >= Crash)
                {
                    Landed = true;
                    Vector3 point = Victim.position + Vector3.up * 0.12f;
                    _hero.Fire.Ignite(Victim.position, _kindled);
                    _hero.Land(Finisher, _target, point, Vector3.down);
                    FeelAndVfxManager.Instance?.SunfallImpact(point, false);
                    AudioSynthManager.Instance?.PlayHeavyGroundImpact();
                }
            }

            float jump = Mathf.InverseLerp(Chase, 0.78f, Age);
            float y = Mathf.Lerp(_start.y, _ground, Mathf.Clamp01(Age / Chase));
            float orbit = 0f, heightGain = 0f, spacing;
            if (_sequence == Draw)
            {
                // Break past the far shoulder, hang on the silhouette, then cut back across.
                orbit = 166f * (Ease(.62f, .81f) - Ease(1.03f, 1.23f));
                heightGain = -.36f + .63f * Ease(.63f, .84f) - .40f * Ease(.98f, 1.12f) + .65f * Ease(1.13f, 1.37f);
                spacing = 2.05f - .65f * Accent - .6f * Ease(1.40f, 1.77f);
            }
            else if (_sequence == Flurry)
            {
                orbit = -360f * Ease(.57f, 1.41f);
                heightGain = -.24f + .54f * Ease(.7f, 1.32f);
                spacing = 1.27f - .21f * Accent;
            }
            else if (_sequence == Cleave)
            {
                heightGain = 1.17f * Mathf.Sin(Mathf.PI * Ease(.72f, 1.46f));
                spacing = 2.4f - .34f * Accent - .82f * Ease(Chop, Crash);
            }
            else
            {
                orbit = -53f * Ease(.55f, .90f) + 83f * Ease(.98f, 1.33f) - 30f * Ease(1.4f, Crash);
                heightGain = -.25f + .89f * Ease(1.16f, 1.42f);
                spacing = 1.84f + .69f * (Ease(.7f, .96f) - Ease(1.02f, 1.12f)) - .42f * Ease(Chop, Crash);
            }
            float fall = .26f * Descent * Descent + .74f * Landing * Landing;
            y += (4.67f + heightGain) * jump * (2f - jump) * (1f - fall);
            Vector3 forward = Quaternion.AngleAxis(orbit, Vector3.up) * Direction;
            Vector3 destination = Victim.position - forward * spacing;
            Vector3 at = Vector3.Lerp(_start, destination, Follow);
            at.y = y;
            _hero.transform.forward = Vector3.Slerp(_hero.transform.forward, forward, Follow);
            return at - _hero.transform.position;
        }

        // Check the posed edge after hand IK. The crossing finish counts once even if both blades connect.
        public void Strike()
        {
            if (Extra)
            {
                if (ExtraTime < .5f || _bonusHit) return;
                _bonusHit = true;
                if (!Touches(_hero.SwordPivot, out var contact) &&
                    (!_hero.Weapon.Dual || !Touches(_hero.OffhandPivot, out contact))) return;
                Vector3 direction = _hero.transform.right * (ExtraCount % 2 == 0 ? 1f : -1f) - Vector3.up * .58f;
                _hero.Land(ReturnStrike, _target, contact, direction);
                FeelAndVfxManager.Instance?.BladeImpact(contact, direction, false, false);
                return;
            }
            if (Landed || _hits >= _sequence.Length) return;
            Cut beat = _sequence[_hits];
            if (Age < beat.Time) return;
            if (Age > beat.Time + .08f) { _hits++; return; }
            Transform blade = beat.Hand == 1 ? _hero.OffhandPivot : _hero.SwordPivot;
            if (!Touches(blade, out var body) && (beat.Hand != 2 || !Touches(_hero.OffhandPivot, out body))) return;
            LastHit = Age;
            LastCut = beat;
            Contact = body;
            _hits++;
            Vector3 cut = _hero.transform.right * beat.Axis.x + Vector3.up * beat.Axis.y;
            if (beat.Thrust) cut = _hero.transform.forward;
            _hero.Land(_airCut, _target, body, cut);
            if (Queued > 0)
            {
                Queued--;
                _bonusHit = false;
                _bonusClock = .0001f;
                ExtraCount++;
                AudioSynthManager.Instance?.PlayLightSwing();
            }
            FeelAndVfxManager.Instance?.BladeImpact(body, cut, _sequence == Cleave || _sequence == Draw || beat.Time == Chop, false);
        }

        bool Touches(Transform blade, out Vector3 body)
        {
            Vector3 chest = Victim.position + Vector3.up * 1.28f;
            HeroPose.Nearest(blade.position, blade.position + blade.up * _hero.Weapon.Length,
                chest - Vector3.up * 0.54f, chest + Vector3.up * 0.4f, out var steel, out body);
            return (steel - body).sqrMagnitude <= 0.75f * 0.75f;
        }

        static readonly Move ReturnStrike = new Move { Damage = 12, Sunfall = true, Armored = true };
        static readonly Move Finisher = new Move { Damage = 40, Armored = true, Heavy = true, Slam = true };
    }
}
