using System.Collections;
using UnityEngine;

namespace Emberstep
{
    /// <summary>
    /// One demon of the night, of any kind. It arrives, hunts the hero, waits its turn in the ring around them and strikes with blows
    /// that can be read and answered. What sets the kinds apart is in DemonKind. It fights through the shared Fighter body.
    /// </summary>
    public class Demon : Fighter
    {
        const float VanishSeconds = 0.45f;

        public DemonKind Kind { get; private set; }
        /// <summary>0 while hidden, 1 once it is fully there.</summary>
        public float Presence => Mathf.Clamp01(_rise);
        /// <summary>True while a leap carries it through the air.</summary>
        public bool Airborne => Attacking && CurrentMove == Kind.Leap && Phase == StrikePhase.Swing;
        public bool Hopping => _hop > 0f;

        protected Transform _body;
        Vector3 _scale;
        float _vanish, _hop;                              // seconds left of either
        bool _moved;                                      // already reappeared behind the hero
        int _calls;                                       // how often a boss has called for help
        float _rise, _cool, _side, _stuck, _growl;
        Vector3 _heading;                                 // where it looks: at the hero, or along the street on the way
        int _more;                                        // blows still to come in this string
        bool _glinted;
        Vector3 _stuckAt;

        static PlayerController3D Hero => PlayerController3D.Hero;
        public bool Rising => _rise < 1f;
        public override bool CanBeStruck => base.CanBeStruck && !Rising && _vanish <= 0f;
        protected override float StaggerSeconds => Kind.Boss ? 3.4f : 2.6f;

        public static Demon Raise(DemonKind kind, Vector3 at, Transform parent)
        {
            var go = new GameObject(kind.Model);
            go.SetActive(false); // Awake waits until everything is in place
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(Vector3.ProjectOnPlane(Hero.transform.position - at, Vector3.up) + Vector3.forward * 0.001f));
            var cc = go.AddComponent<CharacterController>();
            cc.radius = kind.Radius; cc.height = kind.Height; cc.center = new Vector3(0f, kind.Height * 0.5f + 0.05f, 0f); cc.stepOffset = 0.3f;
            var body = Instantiate(Resources.Load<GameObject>("Demons/" + kind.Model), go.transform);
            body.name = "Body";
            body.transform.localScale *= kind.Size * Random.Range(1f, kind.Boss ? 1f : 1.08f);
            var demon = kind == DemonKind.Dragon ? go.AddComponent<FoxDragon>() : go.AddComponent<Demon>();
            demon.Kind = kind;
            demon._body = body.transform;
            demon._scale = body.transform.localScale;
            demon.visualRoot = body.transform;
            demon.swordPivot = new GameObject("Claws").transform; // Fighter expects something to hang a weapon on
            demon.swordPivot.SetParent(go.transform, false);
            demon.swordPivot.localPosition = new Vector3(0.2f, kind.Height * 0.85f, 0.35f);
            demon.maxHealth = kind.Health; demon.maxGuard = kind.Guard; demon.turnSpeed = kind.Turn; demon.acceleration = kind.Pickup;
            if (kind == DemonKind.Dragon) body.AddComponent<FoxBody>(); else if (kind == DemonKind.Okami) body.AddComponent<WolfBody>(); else body.AddComponent<DemonBody>();
            go.SetActive(true);
            return demon;
        }

        protected override void Awake()
        {
            base.Awake();
            Equip(Kind.Weapon);
            WeaponDrawn = true;
        }

        void Start() => BeginRise();

        void BeginRise()
        {
            _rise = 0f;
            _vanish = _hop = 0f;
            Place();
            _cool = Random.Range(0.3f, 1.4f);
            _side = Random.value < 0.5f ? -1f : 1f;
            _stuck = 0f;
            _stuckAt = transform.position;
            _growl = Random.Range(2f, 6f);
            Cry(Kind == DemonKind.Okami ? DemonCry.Howl : DemonCry.Rise);
            if (Kind.Comes == DemonKind.Entrance.Ground) FeelAndVfxManager.Instance?.PlayLandPuff(transform.position);
        }

        /// <summary>Puts the body where its entrance, a leap or a vanishing has it. The fighter underneath stays on the ground.</summary>
        protected virtual void Place()
        {
            float here = Mathf.SmoothStep(0f, 1f, _rise), up = 0f, thin = 1f;
            if (Rising)
                switch (Kind.Comes)
                {
                    case DemonKind.Entrance.Sky: up = 11f * (1f - _rise) * (1f - _rise); break;
                    case DemonKind.Entrance.Mist: thin = here; break;
                    default: up = -1.15f * Kind.Height * (1f - here); break;
                }
            if (_vanish > 0f) thin = Mathf.Abs(_vanish / VanishSeconds - 1f);
            if (Airborne) up = Kind.LeapHeight * Mathf.Sin(Mathf.PI * Mathf.Clamp01(PhaseProgress / 0.85f));
            else if (_hop > 0f) up = 0.9f * Mathf.Sin(Mathf.PI * _hop / HopSeconds);
            _body.localPosition = Vector3.up * up;
            thin = Mathf.Max(0.02f, thin);
            _body.localScale = new Vector3(_scale.x * thin, _scale.y * (1.25f - 0.25f * thin), _scale.z * thin);
        }
        const float HopSeconds = 0.5f;

        protected void Cry(DemonCry cry)
        {
            // The voices are made for each kind already, so only how big this one happens to be is left to say
            if (Kind.Sound.HasValue && MobVoices.Instance != null) MobVoices.Instance.Cry(Kind.Sound.Value, cry, Chest, _scale.y / Kind.Size);
            else SiegeAudio.Instance?.PlayCry(cry, Chest, Kind.Voice);
        }

        protected override void OnSwept(Move m)
        {
            if (Kind.Wrecks || m.Heavy) BreakableProps.Instance?.Strike(transform.position, transform.forward, m.Range, m.Arc, m.Heavy ? 2f : 1.2f);
        }

        protected override Transform AimTarget(float reach) => Hero != null ? Hero.transform : null;
        protected override bool Opposes(IStrikeTarget target) => ReferenceEquals(target, Hero);
        protected override Defence Defend(in Strike strike, bool facing) => Defence.None;

        /// <summary>Carries the entrance on. True for as long as it lasts, its last frame included.</summary>
        protected bool Arriving()
        {
            if (!Rising) return false;
            _rise = Mathf.Min(1f, _rise + Time.deltaTime / Kind.RiseSeconds);
            Place();
            return true;
        }

        protected virtual void Update()
        {
            UpdateSecondary();
            if (!Playing || Health <= 0f) { _stride = Vector3.zero; return; }
            if (Arriving())
            {
                if (!Rising && !Kind.Glides) FeelAndVfxManager.Instance?.PlayLandPuff(transform.position);
                return;
            }
            Place();
            if (_vanish > 0f) { Vanishing(); return; }
            _hop = Mathf.Max(0f, _hop - Time.deltaTime);

            Vector3 wish = Vector3.zero;
            if (Free && Hero != null)
            {
                _heading = Hero.transform.position - transform.position;
                if (_hop > 0f) wish = -_heading.normalized * 7f;
                else if (Hero.CanBeStruck) wish = Hunt();
                if (Free) FaceDirection(_heading, turnSpeed);
            }
            Motor(wish);
            if (Free) CurrentAction = _stride.sqrMagnitude > 0.05f ? HeroActionState.Run : HeroActionState.Idle;
        }

        Vector3 Hunt()
        {
            float d = FlatDistance(Hero.transform), route = TownPaths.Instance.DistanceFrom(transform.position);
            bool around = !ClearWay(transform.position, Hero.transform.position); // something stands between them: follow the streets
            _cool -= Time.deltaTime;
            _growl -= Time.deltaTime;
            if (_growl <= 0f) { _growl = Random.Range(4f, 9f); Cry(DemonCry.Growl); }
            if (_cool <= 0f && !around)
            {
                bool facing = Vector3.Angle(transform.forward, _heading) < 35f;
                if (Kind.Vanishes && d > 2.5f && d < 11f && SiegeDirector.Instance.MayStrike()) { BeginVanish(); return Vector3.zero; }
                if (Kind.Leap != null && facing && d > Kind.LeapFrom && d < Kind.LeapTo && SiegeDirector.Instance.MayStrike())
                {
                    _more = Kind.HopsAway ? 1 : 0;
                    Strike(Kind.Leap, Kind.Windup * 1.15f);
                    return Vector3.zero;
                }
                if (d < Kind.Reach && facing && SiegeDirector.Instance.MayStrike())
                {
                    _more = 0;
                    while (_more < Kind.MoreBlows && Random.value < Kind.MoreChance) _more++;
                    bool heavy = Random.value < Kind.HeavyChance;
                    if (heavy) _more = 0;
                    Strike(heavy ? Weapon.Heavy : Weapon.Lights[0], Kind.Windup);
                    return Vector3.zero;
                }
            }

            Vector3 to = Vector3.ProjectOnPlane(Hero.transform.position - transform.position, Vector3.up).normalized;
            if (around)
            {
                Vector3 street = TownPaths.Instance.DirectionFrom(transform.position);
                if (street != Vector3.zero) _heading = to = street;
            }
            Vector3 wish;
            bool leaper = Kind.Leap != null && d < Kind.LeapTo && d > Kind.LeapFrom && !around; // near enough to jump: hold this distance
            if (around || d > Kind.Ring + 0.6f && !leaper || _cool <= 0f && !leaper) wish = to * (around || d > 7f ? Kind.Run : Kind.Walk); // close in
            else wish = Vector3.Cross(Vector3.up, to) * (_side * Kind.Circle) + to * Mathf.Clamp((d - Kind.Ring) * 1.5f, -Kind.Walk, 1f);  // wait a turn

            // Keep out of each other's way, so they surround the hero instead of queueing
            foreach (var other in SiegeDirector.Instance.Alive)
            {
                if (other == this) continue;
                Vector3 gap = Vector3.ProjectOnPlane(transform.position - other.transform.position, Vector3.up);
                float g = gap.magnitude, room = 0.9f + Kind.Radius + other.Kind.Radius;
                if (g < room && g > 0.01f) wish += gap / g * ((room - g) * 1.6f);
            }
            WatchForWalls(around ? route : d);
            return Vector3.ClampMagnitude(wish, Kind.Run);
        }

        /// <summary>True when nothing solid stands on the straight line between two places.</summary>
        static bool ClearWay(Vector3 from, Vector3 to)
        {
            float d = Vector3.Distance(from, to);
            for (float at = 0.5f; at < d - 1.2f; at += 0.5f) // the hero may have their back to a wall, so the last step isn't checked
                if (!TownPaths.Instance.IsWalkable(Vector3.Lerp(from, to, at / d))) return false;
            return true;
        }

        /// <summary>One that has lost the hero or walks into a wall sinks and comes up closer, so a night can always end.</summary>
        void WatchForWalls(float distance)
        {
            if (distance < Kind.Ring + 1.5f || distance < Kind.LeapTo && Kind.Leap != null) { _stuck = 0f; _stuckAt = transform.position; return; }
            _stuck += Time.deltaTime;
            if ((transform.position - _stuckAt).sqrMagnitude > 1.5f * 1.5f) { _stuck = 0f; _stuckAt = transform.position; }
            if (_stuck < 4f && distance < 45f) return;
            if (!SiegeDirector.Instance.FindPlace(out var place)) return;
            Teleport(place, transform.rotation);
            BeginRise();
        }

        // ---- The ghost's trick ---------------------------------------------------------------------------------

        void BeginVanish()
        {
            _vanish = VanishSeconds * 2f;
            _moved = false;
            _stride = Vector3.zero;
            Cry(DemonCry.Growl);
        }

        /// <summary>She thins out to nothing, comes back behind the hero and strikes.</summary>
        void Vanishing()
        {
            _vanish -= Time.deltaTime;
            if (!_moved && _vanish <= VanishSeconds)
            {
                _moved = true;
                Vector3 hero = Hero.transform.position, back = -Hero.transform.forward;
                for (int i = 0; i < 6; i++) // straight behind if there is room, else further round
                {
                    Vector3 at = hero + Quaternion.Euler(0f, (i % 2 == 0 ? 1 : -1) * (i + 1) / 2 * 40f, 0f) * back * 2.4f;
                    if (!TownPaths.Instance.IsWalkable(at) || !ClearWay(at, hero)) continue;
                    Teleport(new Vector3(at.x, 0.05f, at.z), Quaternion.LookRotation(Vector3.ProjectOnPlane(hero - at, Vector3.up)));
                    break;
                }
            }
            if (_vanish > 0f) return;
            _vanish = 0f;
            Place();
            if (!Hero.CanBeStruck || FlatDistance(Hero.transform) > Kind.Reach + 0.5f) { _cool = 1.5f; return; }
            _more = 0;
            Strike(Random.value < Kind.HeavyChance ? Weapon.Heavy : Weapon.Lights[0], Kind.Windup);
        }

        // ---- Blows ---------------------------------------------------------------------------------------------

        void Strike(Move m, float windup)
        {
            Announce(m);
            StartCoroutine(Attack(m, windup * (m.Heavy ? 1.3f : 1f), _more > 0 ? 0.12f : 0.9f));
        }

        /// <summary>The cry and the warning light before a blow.</summary>
        protected void Announce(Move m)
        {
            _glinted = false;
            if (m.Unblockable) GameLoop.Instance.Notify(CombatMoment.Peril, Chest);
            if (m.Heavy || Random.value < 0.6f) Cry(DemonCry.Attack);
        }

        protected override void WindupTick(Move m, float secondsToContact)
        {
            if (_glinted || m.Unblockable || secondsToContact > 0.34f) return;
            _glinted = true;
            GameLoop.Instance.Notify(CombatMoment.Glint, SwordPivot.position);
        }

        protected override void EndAction()
        {
            bool struck = Attacking;
            base.EndAction();
            if (!struck) return;
            if (_more > 0 && Playing && Hero.CanBeStruck && FlatDistance(Hero.transform) < Kind.Reach + 0.5f) { _more--; Strike(Weapon.Lights[(Kind.MoreBlows - _more) % Weapon.Lights.Length], Kind.Windup * 0.65f); return; }
            _more = 0;
            _cool = Random.Range(Kind.RestMin, Kind.RestMax);
            if (Kind.HopsAway && TownPaths.Instance.IsWalkable(transform.position - transform.forward * 2.5f)) _hop = HopSeconds;
        }

        // ---- Being struck --------------------------------------------------------------------------------------

        protected override void OnParried(in Strike s)
        {
            GameLoop.Instance.RecordParry();
            _more = 0;
            if (!DrainGuard(s.Heavy ? 55f : 30f)) React(HeroActionState.Hurt, Kind.Boss ? 0.6f : 0.9f);
        }

        /// <summary>Where the sparks of a blow fly from.</summary>
        protected virtual Vector3 WoundAt(in Strike s) => Chest;

        protected override void OnHurt(in Strike s)
        {
            GameLoop.Instance.RecordDummyHit(WoundAt(s), s.Damage, s.Heavy);
            AudioSynthManager.Instance?.PlayDummyImpact(s.Heavy);
            if (Health <= 0f) return;
            Cry(DemonCry.Hurt);
            if (GuardBroken) return;
            if (Kind.CallsHelp && _calls < 2 && HealthFraction < (_calls == 0 ? 0.66f : 0.33f)) { _calls++; Cry(DemonCry.Howl); SiegeDirector.Instance.Reinforce("GG"); }
            if (Kind.Poise > 0)
            {
                if (!s.Heavy || DrainGuard(s.GuardDamage * 0.6f)) return; // too big to flinch: heavy blows wear its guard down
                if (Kind.Poise > 1 || Attacking) return;
            }
            if (Attacking && !s.Heavy && Phase == StrikePhase.Swing) return; // too late to stop the claw
            _more = 0;
            _cool = Mathf.Max(_cool, 0.7f);
            React(HeroActionState.Hurt, s.Heavy ? 0.9f : 0.5f);
        }

        protected override void OnKilled()
        {
            Interrupt();
            CurrentAction = HeroActionState.Down;
            Cry(DemonCry.Death);
            _cc.enabled = false; // the living walk over the dead
            SiegeDirector.Instance.Fell(this);
            StartCoroutine(Sink());
        }

        IEnumerator Sink()
        {
            yield return new WaitForSeconds(2.2f);
            if (!Kind.Glides) FeelAndVfxManager.Instance?.PlayLandPuff(transform.position);
            for (float t = 0f; t < 1f; t += Time.deltaTime / 1.4f)
            {
                _body.localPosition = Vector3.down * ((Kind.Boss ? 1.6f : 0.8f) * Kind.Size * t * t);
                yield return null;
            }
            Destroy(gameObject);
        }
    }
}
