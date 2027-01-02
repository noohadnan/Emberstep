using System.Collections.Generic;
using UnityEngine;

namespace Emberstep
{
    internal enum Element { Fire, Water, Earth, Lightning }

    /// <summary>Element selection, traveling support attacks and the repeatable lightning rush.</summary>
    public partial class PlayerController3D
    {
        internal Element Nature { get; private set; }
        internal Element CastElement { get; private set; }
        internal float SupportWait => Mathf.Max(0f, _supportReady - Time.time);
        internal float CastAge { get; private set; } = 99f;
        internal float CastTravel { get; private set; }
        internal Vector3 CastOrigin { get; private set; }
        internal Vector3 CastForward { get; private set; }
        internal bool WallRaised => _wall != null && _wall.enabled;
        internal bool Pushing { get; private set; }
        internal bool Flashing => CurrentMove?.Flash == true;
        internal int Flashes { get; private set; }
        internal bool CanChain => Flashes > 0 && Flashes < 8 && Time.time < _chainDeadline;
        internal float ChainTime => Mathf.Max(0f, _chainDeadline - Time.time);
        internal float FlashAge => Time.time - _flashStart;
        internal Vector3 FlashOrigin { get; private set; }
        internal Vector3 FlashEnd { get; private set; }
        internal float FlashCharge => Flashes == 1 ? .19f : .075f;
        internal bool Energized => CastElement == Element.Lightning && CastAge < 2.1f;
        internal float ConvergeTime => .21f + _castLimit / 17f;
        internal Vector3 Convergence => CastOrigin + CastForward * _castLimit;
        internal Transform Snared => _snare?.Body;
        internal bool CanFreeze => _snare != null && !Frozen && Nature == Element.Water;
        internal bool Frozen { get; private set; }
        internal float BindAge => Time.time - _bindStart;
        internal float BindLeft => _bindEnd - Time.time;
        IStrikeTarget _snare;
        float _bindStart, _bindEnd;
        bool _freezeQueued;
        IStrikeTarget _kindled;
        float _kindledUntil;
        internal Transform Kindled => _kindled != null && Time.time < _kindledUntil && _kindled.CanBeStruck
            ? _kindled.Body : null;

        float _wallDistance, _supportReady, _castLimit, _chainDeadline, _flashDistance, _flashCovered;
        float _flashStart = -99f;
        int _pulse;
        bool _extra, _repeat;
        int _openingCuts;
        Vector3 _rushDirection;
        BoxCollider _wall;
        readonly RaycastHit[] _obstacles = new RaycastHit[24];
        readonly HashSet<IStrikeTarget> _supportHits = new(), _flashHits = new();
        readonly Move _supportHit = new Move { Armored = true };
        readonly Move _flash = new Move { Flash = true, Armored = true, Heavy = true, GuardDamage = 27f };

        readonly List<IStrikeTarget> _nearby = new();
        int _gatherFrame = -1;

        // Town residents and props can be hit, but never become automatic duel locks or yield score.
        internal List<IStrikeTarget> ElementTargets
        {
            get
            {
                if (_gatherFrame == Time.frameCount) return _nearby;
                _gatherFrame = Time.frameCount;
                _nearby.Clear();
                _nearby.AddRange(Targets);
                Vector3 origin = transform.position;
                foreach (var item in TownImpact.All)
                    if (item.CanBeStruck && (item.Body.position-origin).sqrMagnitude < 24f*24f)
                        _nearby.Add(item);
                return _nearby;
            }
        }

        internal static Vector3 ContactPoint(IStrikeTarget target, Vector3 from) =>
            target is TownImpact { Person: null } item ? item.Surface(from) : target.Body.position + Vector3.up;

        Transform ElementMark(float range, float cone = 46f)
        {
            if (LockTarget != null) return LockTarget;
            Vector3 forward = GetCameraRelativeDirection(Vector2.up);
            float best = float.MaxValue;
            Transform pick = null;
            foreach (var target in ElementTargets)
            {
                if (!CanHit(target)) continue;
                Vector3 gap = Vector3.ProjectOnPlane(target.Body.position - transform.position,Vector3.up);
                if (gap.sqrMagnitude > range*range || gap.sqrMagnitude < .001f) continue;
                float angle = Vector3.Angle(gap,forward);
                bool town = target is TownImpact;
                if (angle > (town ? Mathf.Min(15f,cone) : cone)) continue;
                float score = angle * .31f + gap.magnitude*.24f + (town ? 1.25f : 0f);
                if (score >= best || !HasPath(Chest,ContactPoint(target,Chest))) continue;
                best = score;
                pick = target.Body;
            }
            return pick;
        }

        internal const float WaterSpeed = .45f;
        static void Soak(IStrikeTarget target, float seconds)
        {
            if (target is Duelist3D foe) foe.Slow(seconds);
            if (target is TownImpact town) town.Slow(seconds);
        }

        internal static void StaggerTarget(IStrikeTarget target, float seconds)
        {
            if (target is Duelist3D foe) foe.Stun(seconds);
            if (target is TownImpact town) town.Stun(seconds);
        }

        void ClearElements()
        {
            ReleaseBinding();
            ClearRitual();
            _kindled = null;
            if (_wall != null) _wall.enabled = false;
            if (Flashing) EndAction();
            CastAge = 99f;
            _supportReady = _chainDeadline = 0f;
            _flashStart = -99f;
            Flashes = 0;
            Pushing = _repeat = _extra = false;
            _supportHits.Clear();
            _flashHits.Clear();
        }

        void CycleElement()
        {
            if (!Playing || Channeling || CurrentMove?.Sunfall == true || Flashing || Health <= 0f) return;
            Nature = (Element)(((int)Nature + 1) % 4);
            _chainDeadline = 0f;
            _repeat = false;
            AudioSynthManager.Instance?.PlayUiClick();
        }

        Vector3 AimElement(float range)
        {
            Transform mark = ElementMark(range);
            Vector3 aim = mark == null ? GetCameraRelativeDirection(Vector2.up) :
                Vector3.ProjectOnPlane(mark.position - transform.position, Vector3.up);
            return aim.sqrMagnitude < .001f ? transform.forward : aim.normalized;
        }

        // Existing architecture uses box and mesh colliders for scenery. Do not mistake a fighter for a wall.
        float OpenDistance(Vector3 origin, Vector3 dir, float range, float radius = .08f)
        {
            int count = Physics.SphereCastNonAlloc(origin, radius, dir, _obstacles, range, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var col = _obstacles[i].collider;
                if (!(col is BoxCollider || col is MeshCollider) || col.GetComponentInParent<TrainingDummy3D>() != null) continue;
                range = Mathf.Min(range, _obstacles[i].distance);
            }
            return range;
        }

        internal bool HasPath(Vector3 from, Vector3 to)
        {
            Vector3 path = to - from;
            return OpenDistance(from, path.normalized, path.magnitude) + .08f >= path.magnitude;
        }

        // Sweep the full face. Loose objects shatter in its path, masonry stops it.
        readonly RaycastHit[] _wallHits = new RaycastHit[64];
        readonly HashSet<TownStructure> _damaged = new();
        readonly Collider[] _blast = new Collider[48];
        readonly Vector3 _halfWall = new(1.92f,1.08f,.33f);
        float _wallHitTime;

        float WallReach()
        {
            Vector3 origin = CastOrigin + Vector3.up*1.15f + CastForward*_wallDistance;
            int count = Physics.BoxCastNonAlloc(origin,_halfWall,CastForward,_wallHits,
                Quaternion.LookRotation(CastForward),9f-_wallDistance,~0,QueryTriggerInteraction.Ignore);
            float limit = 9f;
            for (int i=0;i<count;i++)
            {
                var col = _wallHits[i].collider;
                if (col is not BoxCollider && col is not MeshCollider) continue;
                if (col.GetComponentInParent<TrainingDummy3D>() != null ||
                    (col.TryGetComponent<TownStructure>(out var link) && link.Loose != null)) continue;
                limit = Mathf.Min(limit,_wallDistance+_wallHits[i].distance);
            }
            return limit;
        }

        void DamageScenery(Vector3 center, float radius, int force, bool wall)
        {
            int count = wall ? Physics.OverlapBoxNonAlloc(center, _halfWall + Vector3.one*.14f,_blast,
                Quaternion.LookRotation(CastForward),~0,QueryTriggerInteraction.Collide) :
                Physics.OverlapSphereNonAlloc(center,radius,_blast,~0,QueryTriggerInteraction.Collide);
            bool collision = false;
            for (int i=0;i<count;i++)
            {
                var col = _blast[i];
                if (col == null || !col.enabled) continue;
                var link = col.GetComponent<TownStructure>();
                var item = link != null ? link.Loose : col.GetComponent<TownImpact>();
                if (item != null && (item.Person != null || item.Down)) continue;
                if (link == null && item == null) continue;
                Vector3 point = col.ClosestPoint(center);
                if (!wall && !HasPath(center,point)) continue;
                Vector3 dir = wall ? CastForward : (point-center).normalized;
                if (item != null)
                {
                    item.ReceiveStrike(new Strike { By=this, Heavy=true, Damage=force, Point=point, Direction=dir });
                }
                else
                {
                    link.Strike(point,dir,force);
                    _damaged.Add(link);
                }
                collision = true;
                GetComponent<ElementEffects>().BreakSurface(point,dir);
            }
            if (collision && wall)
            {
                FeelAndVfxManager.Instance?.StoneClamp(center);
                AudioSynthManager.Instance?.PlayTerrain(ElementAudio.Cue.Collision,.71f);
            }
        }

        void ReleaseBinding()
        {
            if (Frozen && _snare is Duelist3D foe && foe != null) foe.UnbindElement();
            if (Frozen && _snare is TownImpact town && town != null) town.Held = false;
            _snare = null;
            _freezeQueued = Frozen = false;
        }

        void TickBinding()
        {
            if (_snare == null) return;
            if (!_snare.CanBeStruck || BindLeft <= 0f || (Frozen && _snare is Duelist3D foe && !foe.Bound))
            {
                ReleaseBinding();
                return;
            }
            if (!_freezeQueued || Frozen || BindAge < .14f) return;
            if (_snare is Duelist3D caught) caught.BindElement();
            if (_snare is TownImpact captured) captured.Held = true;
            Frozen = true;
            _bindStart = Time.time;
            _bindEnd = Time.time + 1.95f;
            GameLoop.Instance.Notify(CombatMoment.Freeze, Snared.position);
            AudioSynthManager.Instance?.PlayIce();
            _supportHit.SilentImpact = true;
            _supportHit.Damage = 13;
            Land(_supportHit, _snare, Snared.position + Vector3.up, Vector3.up);
        }

        bool CastSupport()
        {
            // A second tap while the whip is travelling is buffered until contact.
            if (Nature == Element.Water && CastElement == Element.Water && (CanFreeze || CastAge < CastLife))
            {
                _freezeQueued = true;
                return true;
            }
            if (WallRaised)
            {
                _wall.enabled = false;
                Pushing = true;
                CastAge = 0f;
                CastTravel = _wallDistance;
                _castLimit = WallReach();
                _wallHitTime = .10f + (_castLimit-_wallDistance)/15f;
                _pulse = 0;
                GameLoop.Instance.Notify(CombatMoment.RampartPush, CastOrigin);
                AudioSynthManager.Instance?.PlayTerrain(ElementAudio.Cue.Split, .68f);
                return true;
            }
            if (SupportWait > 0f) return true;
            if (!_cc.isGrounded || !(Free || Recovering || EvadeExit)) return false;
            Vector3 aim = AimElement(11f);
            if (Nature == Element.Earth)
            {
                // Leave both fighters on their own side when raising the wall in melee range.
                _wallDistance = 1.45f;
                foreach (var target in ElementTargets)
                {
                    if (!CanHit(target)) continue;
                    Vector3 gap = target.Body.position - transform.position;
                    float along = Vector3.Dot(aim, gap);
                    if (along > 0f && Mathf.Abs(Vector3.Dot(Vector3.Cross(Vector3.up,aim),gap)) < 2.2f)
                        _wallDistance = Mathf.Clamp(along - .82f, .84f, _wallDistance);
                }
                Vector3 center = transform.position + aim * _wallDistance + Vector3.up * 1.15f;
                Quaternion facing = Quaternion.LookRotation(aim);
                var area = new Vector3(1.92f, 1.02f, .36f);
                if (Physics.CheckBox(center, area, facing, ~0, QueryTriggerInteraction.Ignore))
                {
                    GameLoop.Instance.Notify(CombatMoment.Denied, center);
                    return true;
                }
                if (_wall == null)
                {
                    _wall = new GameObject("Rampart collision").AddComponent<BoxCollider>();
                    _wall.size = new Vector3(3.84f, 2.3f, .66f);
                }
                _wall.transform.SetPositionAndRotation(center, facing);
                _wall.enabled = true;
            }
            if (!Free) { LeaveEvade(); Interrupt(); EndAction(); }
            Blade.Cancel();
            _lastFight = Time.time;
            WeaponDrawn = true;
            CastOrigin = transform.position;
            CastForward = aim;
            transform.forward = aim;
            CastElement = Nature;
            Pushing = false;
            _pulse = 0;
            CastAge = 0f;
            CastTravel = Nature == Element.Earth ? _wallDistance : 0f;
            _supportHits.Clear();
            _castLimit = OpenDistance(CastOrigin + Vector3.up, aim, Nature == Element.Fire ? 11f : 8.5f);
            _freezeQueued = false;
            if (Nature == Element.Fire)
            {
                Transform mark = ElementMark(11f);
                if (mark != null) _castLimit = Mathf.Min(_castLimit, FlatDistance(mark));
            }
            _supportReady = Time.time + (Nature == Element.Earth ? 7f : Nature == Element.Lightning ? 5f : 4f);
            CombatMoment moment = Nature switch
            {
                Element.Earth => CombatMoment.Rampart,
                Element.Water => CombatMoment.Breaker,
                Element.Lightning => CombatMoment.Discharge,
                _ => CombatMoment.Firefront
            };
            GameLoop.Instance.Notify(moment, Chest);
            AudioSynthManager.Instance?.PlayElement(Nature);
            return true;
        }

        internal float CastLife => CastElement switch
        {
            Element.Lightning => 2.1f,
            Element.Earth => Pushing ? _wallHitTime + .21f : 4.5f,
            Element.Fire => ConvergeTime + .85f,
            _ => .97f
        };

        void TickSupport()
        {
            if (CastAge >= CastLife) return;
            float previous = CastTravel;
            CastAge += Time.deltaTime;
            if (CastElement == Element.Earth && !Pushing)
            {
                CastTravel = _wallDistance;
                if (CastAge >= CastLife) _wall.enabled = false;
                return;
            }
            if (CastElement == Element.Fire)
            {
                if (CastAge < .21f) return;
                CastTravel = Mathf.Lerp(0f, _castLimit, Mathf.InverseLerp(.21f, ConvergeTime, CastAge));
                if (CastAge >= ConvergeTime && _pulse == 0)
                {
                    _pulse++;
                    _supportHits.Clear();
                    AudioSynthManager.Instance?.PlayFireBurst();
                }
            }
            else if (CastElement == Element.Lightning)
            {
                if (_pulse >= 5 || CastAge < .06f + _pulse * .45f) return;
                _pulse++;
                AudioSynthManager.Instance?.PlayLightning(_pulse, false);
                _supportHits.Clear();
                CastOrigin = transform.position;
            }
            else
            {
                float start = Pushing ? _wallDistance : 0f;
                if (CastAge < .10f) return;
                CastTravel = Mathf.Lerp(start, _castLimit, Mathf.InverseLerp(.10f, CastLife - .21f, CastAge));
            }
            if (Pushing && CastAge >= _wallHitTime && _pulse == 0)
            {
                _pulse++;
                DamageScenery(CastOrigin + Vector3.up*1.15f + CastForward*CastTravel,0f,56,true);
            }
            float width = FrontWidth(CastTravel);
            IStrikeTarget first = null;
            float nearest = float.PositiveInfinity;
            Vector3 source = CastOrigin + Vector3.up;
            var targets = ElementTargets;
            for (int i = targets.Count - 1; i >= 0; i--)
            {
                var target = targets[i];
                if (!CanHit(target) || _supportHits.Contains(target) || Combo.Victim == target.Body || Carried(target)) continue;
                Vector3 point = ContactPoint(target,source);
                Vector3 gap = point - source;
                if (Mathf.Abs(gap.y) > 2.25f) continue;
                gap.y = 0f;
                float along = Vector3.Dot(gap, CastForward);
                if (CastElement == Element.Lightning)
                {
                    if (gap.magnitude > width) continue;
                }
                else if (CastElement == Element.Fire && _pulse > 0)
                {
                    if ((point - (Convergence + Vector3.up)).sqrMagnitude > 3.15f * 3.15f ||
                        !HasPath(Convergence + Vector3.up, point)) continue;
                }
                else if (along < previous - .75f || along > CastTravel + .55f ||
                    Mathf.Abs(Vector3.Dot(gap, Vector3.Cross(Vector3.up, CastForward))) > width + .26f) continue;
                if (Pushing && target is TownImpact { Person: null } loose)
                {
                    // The broad face already stopped at the first structural obstruction.
                    if (along > _castLimit+.48f) continue;
                    GetComponent<ElementEffects>().BreakSurface(point,CastForward);
                }
                else if (!HasPath(source,point)) continue;
                // A single water lash can graze props but only catches the first body it reaches.
                if (CastElement == Element.Water && target is not TownImpact { Person: null })
                {
                    float distance = gap.sqrMagnitude;
                    if (distance < nearest) { first = target; nearest = distance; }
                    continue;
                }
                HitSupport(target,point,gap);
            }
            if (first == null) return;
            Vector3 delta = first.Body.position - CastOrigin;
            if (HitSupport(first,first.Body.position + Vector3.up,delta) != StrikeResult.Hit) return;
            if (first is not TownImpact) Guard = Mathf.Min(maxGuard, Guard + 16f);
            _snare = first;
            _bindStart = Time.time;
            _bindEnd = Time.time + 2.5f;
            Soak(first,2.5f);
            CastTravel = Vector3.Dot(delta,CastForward);
            CastAge = CastLife;
        }

        StrikeResult HitSupport(IStrikeTarget target, Vector3 point, Vector3 gap)
        {
            _supportHits.Add(target);
            _supportHit.SilentImpact = CastElement == Element.Lightning;
            _supportHit.Heavy = CastElement == Element.Earth || (CastElement == Element.Fire && _pulse > 0);
            _supportHit.Damage = CastElement switch
            {
                Element.Fire => _pulse == 0 ? 10 : 36, Element.Earth => target is TownImpact { Person: null } ? 56 : 36, Element.Water => 18, _ => 7
            };
            _supportHit.GuardDamage = CastElement == Element.Earth ? 70f : _supportHit.Heavy ? 26f : 6f;
            var result = Land(_supportHit, target, point, gap.normalized + Vector3.up * .34f);
            if (result == StrikeResult.Hit)
            {
                if (CastElement == Element.Earth) StaggerTarget(target,1.38f);
                if (CastElement == Element.Fire) Fire.ApplyBurn(target);
                if (CastElement == Element.Lightning && (_pulse == 1 || _pulse == 5))
                    StaggerTarget(target, _pulse == 1 ? .59f : .92f);
            }
            if (result == StrikeResult.Hit && CastElement == Element.Fire && _pulse > 0 &&
                (Kindled == null || target.Body == LockTarget || target is Duelist3D))
            {
                _kindled = target;
                _kindledUntil = Time.time + 2.5f;
            }
            if (result == StrikeResult.Hit && target is Duelist3D foe && _supportHit.Heavy)
                foe.Shove(CastForward, CastElement == Element.Earth ? 10f : 7f);
            return result;
        }

        internal float FrontWidth(float distance) => CastElement switch
        {
            Element.Lightning => 3.65f, Element.Earth => 1.92f,
            Element.Water => .85f + distance * .045f, _ => 1.18f
        };

        void RequestUltimate()
        {
            if (!Playing) return;
            if (Channeling) { CommandDrop(); return; }
            if (Flashing) { _repeat = Flashes < 8; return; }
            if (CurrentMove?.Sunfall == true) { ExtraStrike(); return; }
            Ask(Want.Sunfall);
            if (CanChain) _wantUntil = _chainDeadline;
        }

        bool ExtraStrike()
        {
            if (!Playing) return false;
            if (Channeling) { CommandDrop(); return true; }
            if (Flashing) { _extra = true; return true; }
            if (CurrentMove?.Sunfall != true || Phase == StrikePhase.Recover) return false;
            if (Combo.Active) Combo.QueueStrike();
            else _openingCuts = Mathf.Min(3, _openingCuts + 1);
            return true;
        }

        void StartFlash()
        {
            bool chained = CanChain;
            Flashes = chained ? Flashes + 1 : 1;
            _chainDeadline = 0f;
            Interrupt();
            Blade.Cancel();
            _finishing = _repeat = _extra = false;
            _flashHits.Clear();
            _flashStart = _lastFight = Time.time;
            _vaultReady = Time.time + vaultCooldown;
            FlashOrigin = FlashEnd = transform.position;
            var mark = ElementMark(10f, chained ? 180f : 48f);
            Vector3 aim = mark == null ? AimElement(10f) : Vector3.ProjectOnPlane(mark.position - FlashOrigin, Vector3.up).normalized;
            if (aim.sqrMagnitude < .5f) aim = transform.forward;
            float range = mark == null ? 7f : Mathf.Clamp(FlatDistance(mark) + 1.85f, 2.2f, 10f);
            // Pass the shoulder instead of trying to teleport through a CharacterController.
            float side = Mathf.Abs(_moveInput.x) > .25f ? Mathf.Sign(_moveInput.x) : Flashes % 2 == 0 ? -1f : 1f;
            float offset = mark == null ? 0f : Mathf.Min(1.34f, .96f + 1.2f / range);
            _rushDirection = (aim * (range - 1.65f) + Vector3.Cross(Vector3.up, aim) * side * offset).normalized;
            _flashDistance = OpenDistance(FlashOrigin + Vector3.up, _rushDirection, range, _cc.radius);
            _flashCovered = 0f;
            transform.forward = _rushDirection;
            CurrentAction = HeroActionState.HeavyMelee;
            WeaponDrawn = true;
            ActionSeconds = FlashCharge;
            Phase = StrikePhase.Windup;
            PhaseProgress = 0f;
            _flash.Clip = Weapon.Lights[(Flashes - 1) % Weapon.Lights.Length].Clip;
            _flash.Damage = (Flashes == 8 ? 36 : 17) + (Energized ? 5 : 0);
            CurrentMove = _flash;
            if (!chained) AudioSynthManager.Instance?.PlayElement(Element.Lightning);
            GameLoop.Instance.Notify(CombatMoment.Stormstep, Chest);
        }

        void Rush()
        {
            const float duration = .17f;
            float elapsed = FlashAge - FlashCharge;
            if (elapsed < 0f)
            {
                PhaseProgress = Mathf.Clamp01(FlashAge / FlashCharge);
                Motor(Vector3.zero, Vector3.down * .025f);
                return;
            }
            if (Phase == StrikePhase.Windup)
            {
                Phase = StrikePhase.Swing;
                AudioSynthManager.Instance?.PlayLightning(Flashes, true);
            }
            Invulnerable = true;
            PhaseProgress = Mathf.Clamp01(elapsed / duration);
            float travel = _flashDistance * (1f - Mathf.Pow(1f - PhaseProgress, 2f));
            Vector3 from = transform.position;
            float hop = .34f * Mathf.Sin(Mathf.PI * PhaseProgress);
            Motor(Vector3.zero, _rushDirection * (travel - _flashCovered) +
                Vector3.up * (FlashOrigin.y + hop - from.y - .025f));
            _flashCovered = travel;
            FlashEnd = transform.position;
            var targets = ElementTargets;
            for (int i = targets.Count - 1; i >= 0; i--)
            {
                var target = targets[i];
                if (!CanHit(target) || _flashHits.Contains(target)) continue;
                Vector3 center = ContactPoint(target,from + Vector3.up);
                Vector3 a = from + Vector3.up, segment = FlashEnd - from;
                Vector3 near = a + segment * Mathf.Clamp01(Vector3.Dot(center - a, segment) / Mathf.Max(.0001f, segment.sqrMagnitude));
                Vector3 gap = center - near;
                if (gap.magnitude > 1.63f || OpenDistance(near, gap.normalized, gap.magnitude) + .06f < gap.magnitude) continue;
                _flashHits.Add(target);
                var result = Land(_flash, target, center, _rushDirection);
                if (result == StrikeResult.Hit && (Flashes == 8 || Flashes == 1 && Energized))
                    StaggerTarget(target, Flashes == 8 ? 1.56f : .94f);
                if (result != StrikeResult.Missed && result != StrikeResult.Evaded)
                    FeelAndVfxManager.Instance?.BladeImpact(center, _rushDirection, Flashes == 8, result == StrikeResult.Blocked);
            }
            if (PhaseProgress < 1f) return;
            EndAction();
            _chainDeadline = Flashes < 8 ? Time.time + .92f : 0f;
            if (_extra)
            {
                _extra = false;
                var move = Weapon.Lights[Flashes % Weapon.Lights.Length];
                FaceToward(AimTarget(4f), 1000f);
                Begin(Attack(move, .065f, .09f));
            }
            if (_repeat)
            {
                Ask(Want.Sunfall);
                _wantUntil = _chainDeadline;
            }
            _repeat = false;
        }
    }
}
