using System.Collections.Generic;
using UnityEngine;

namespace Emberstep
{
    /// <summary>Traces the blades after hand IK. The ribbon and the collision tests use the same world-space arc.</summary>
    [DefaultExecutionOrder(150)]
    public sealed class BladeSweep : MonoBehaviour
    {
        struct Blade
        {
            public Vector3 Hilt, Axis;
            public Blade(Transform pivot) { Hilt = pivot.position; Axis = pivot.up; }
        }

        readonly Blade[] _previous = new Blade[2];
        readonly SlashRibbon[] _ribbons = new SlashRibbon[2];
        readonly HashSet<IStrikeTarget>[] _touched = { new(), new() };
        readonly HashSet<Collider> _scenery = new();
        readonly Collider[] _near = new Collider[24];
        readonly RaycastHit[] _walls = new RaycastHit[12];
        readonly List<IStrikeTarget> _targets = new();
        Fighter _owner;
        int _serial = -1, _frame = -1;
        bool _finished, _struckWall;
        float _progress;

        void Awake()
        {
            _owner = GetComponent<Fighter>();
            for (int i = 0; i < 2; i++) _ribbons[i] = new SlashRibbon(transform);
        }

        void OnDestroy()
        {
            foreach (var ribbon in _ribbons) ribbon?.Dispose();
        }

        void LateUpdate()
        {
            if (Time.deltaTime <= 0f) return;
            // Both poses are final. Resolve the incoming blade first, regardless of component order,
            // while the hero's last frame is still available for synchronised interception.
            if (_owner is PlayerController3D player && player.Steering && player.Blade.CanIntercept)
                foreach (var target in Fighter.Targets)
                    if (target is Fighter foe && foe != player && foe.CurrentMove != null) foe.Sweep.Tick();
            Tick();
        }

        void ResetStroke(int serial)
        {
            _serial = serial;
            _finished = _struckWall = false;
            _progress = 0f;
            _scenery.Clear();
            _touched[0].Clear();
            _touched[1].Clear();
        }

        void Tick()
        {
            if (_frame == Time.frameCount) return;
            _frame = Time.frameCount;
            var m = _owner.CurrentMove;
            if (m?.Flash == true)
            {
                // Rush sweeps the actual displacement after controller collisions.
                foreach (var ribbon in _ribbons) ribbon.Draw();
                return;
            }
            if (_owner is PlayerController3D caster && caster.Combo.Active)
            {
                var combo = caster.Combo;
                if (!combo.Landed)
                {
                    combo.Strike();
                    for (int i = 0; i < (caster.Weapon.Dual ? 2 : 1); i++)
                    {
                        int stroke = combo.Trail(i);
                        if (stroke == 0) continue;
                        var blade = Read(i);
                        _ribbons[i].Add(blade.Hilt, blade.Hilt + blade.Axis * caster.Weapon.Length, Time.time, m, -10 - stroke);
                    }
                }
            }
            else if (_owner.isActiveAndEnabled && _owner is PlayerController3D player && player.Steering && GameLoop.Instance.State == RunState.Running)
            {
                int hands = player.Weapon.Dual ? 2 : 1;
                if (player.Blade.Cutting)
                {
                    int serial = ~player.Blade.Stroke;
                    if (_serial != serial) ResetStroke(serial);
                    _targets.Clear();
                    _targets.AddRange(player.ElementTargets);
                    for (int i = 0; i < hands && player.Steering && player.Blade.Cutting; i++)
                        if (player.Blade.Traces(i)) Trace(i, player.Weapon.Lights[0], true);
                }
                for (int i = 0; i < hands; i++) _previous[i] = Read(i);
            }
            else if (_owner.isActiveAndEnabled && m != null && GameLoop.Instance.State == RunState.Running)
            {
                int hands = _owner.Weapon.Dual ? 2 : 1;
                if (_serial != _owner.ActionSerial)
                {
                    ResetStroke(_owner.ActionSerial);
                    for (int i = 0; i < hands; i++) _previous[i] = Read(i);
                }

                if (_owner.Phase == StrikePhase.Windup)
                {
                    for (int i = 0; i < hands; i++) _previous[i] = Read(i);
                }
                else if (!_finished)
                {
                    // Include the first recovery pose, even when a long frame crossed the whole swing.
                    _targets.Clear();
                    _targets.AddRange(_owner is PlayerController3D hero ? hero.ElementTargets : Fighter.Targets);
                    for (int i = 0; i < hands && !_finished && _serial == _owner.ActionSerial; i++) Trace(i, m);
                    _progress = _owner.PhaseProgress;
                    if (!_finished && _owner.Phase == StrikePhase.Recover && _serial == _owner.ActionSerial)
                    {
                        _finished = true;
                        if (m.Slam) Slam(m);
                    }
                }
            }
            foreach (var ribbon in _ribbons) ribbon.Draw();
        }

        Blade Read(int hand) => new Blade(hand == 0 ? _owner.SwordPivot : _owner.OffhandPivot);

        static float Travel(Blade a, Blade b, float length) =>
            Vector3.Distance(a.Hilt, b.Hilt) + length * Vector3.Angle(a.Axis, b.Axis) * Mathf.Deg2Rad;

        bool Intercept(Vector3 edge, Vector3 tip, float t, out Vector3 point)
        {
            for (int k = 0; k < (_owner.Weapon.Dual ? 2 : 1); k++)
            {
                var from = _previous[k];
                var to = Read(k);
                Vector3 hilt = Vector3.Lerp(from.Hilt, to.Hilt, t);
                Vector3 axis = Vector3.Slerp(from.Axis, to.Axis, t);
                HeroPose.Nearest(edge, tip, hilt + axis * 0.06f, hilt + axis * _owner.Weapon.Length, out var a, out var b);
                if ((a - b).sqrMagnitude > 0.24f * 0.24f) continue;
                point = (a + b) * 0.5f;
                if (!Occluded(point)) return true;
            }
            // A swipe on the glint can meet steel anywhere across the space just in front of the guard.
            // Only the incoming attack gets this tolerance. Re-grip at the actual contact before hit stop.
            var hero = (PlayerController3D)_owner;
            if (hero.Blade.Countering)
            {
                Vector3 front = hero.Chest + transform.forward * 0.86f;
                HeroPose.Nearest(edge, tip, front - Vector3.up * 0.48f, front + Vector3.up * 0.53f, out var steel, out var guard);
                if ((steel - guard).sqrMagnitude <= 0.68f * 0.68f && !Occluded(steel))
                {
                    point = steel;
                    return true;
                }
            }
            point = default;
            return false;
        }

        void Trace(int hand, Move move, bool manual = false)
        {
            int action = _owner.ActionSerial;
            var from = _previous[hand];
            var to = Read(hand);
            float length = _owner.Weapon.Length;
            float travel = Travel(from, to, length);
            var hero = PlayerController3D.Hero;
            bool contest = !manual && !move.Unblockable && hero != null && hero != _owner && _owner.CanHit(hero)
                && hero.Steering && hero.Blade.CanIntercept && !hero.GuardBroken && !hero.Invulnerable
                && Vector3.Dot(hero.transform.forward, Vector3.ProjectOnPlane(transform.position - hero.transform.position, Vector3.up).normalized) > 0.15f;
            if (contest)
            {
                float counter = 0f;
                for (int k = 0; k < (hero.Weapon.Dual ? 2 : 1); k++)
                    counter = Mathf.Max(counter, Travel(hero.Sweep._previous[k], hero.Sweep.Read(k), hero.Weapon.Length));
                travel += counter;
            }
            int steps = Mathf.Clamp(Mathf.CeilToInt(travel / 0.14f), 1, 96);
            Vector3 last = from.Hilt + from.Axis * length;
            for (int i = 1; i <= steps; i++)
            {
                float t = (float)i / steps;
                float phase = Mathf.Lerp(_progress, _owner.PhaseProgress, t);
                Vector3 hilt = Vector3.Lerp(from.Hilt, to.Hilt, t);
                Vector3 axis = Vector3.Slerp(from.Axis, to.Axis, t);
                Vector3 tip = hilt + axis * length;
                Vector3 cut = (tip - last).normalized;
                last = tip;
                if (!manual && phase < (contest ? 0.025f : 0.12f)) continue;
                _ribbons[hand].Add(hilt, tip, Time.time - Time.deltaTime * (1f - t), move, _serial);
                Vector3 edge = hilt + axis * 0.06f;
                if (contest && !_touched[move.Hits > 1 ? hand : 0].Contains(hero) && hero.Sweep.Intercept(edge, tip, t, out var meeting) && !Occluded(meeting))
                {
                    hero.Pose?.CatchBlade(meeting);
                    Resolve(move, hero, meeting, cut, true);
                    _finished = true;
                    return;
                }
                if (!manual && phase < move.HitAt - 0.23f) continue;
                Scenery(edge, tip, cut, move.Heavy);
                var touched = _touched[move.Hits > 1 ? hand : 0];
                foreach (var target in _targets)
                {
                    if (touched.Contains(target) || !_owner.CanHit(target) || target is TownImpact { Person: null }) continue;
                    if (manual && hero.Blade.Countering && target is Duelist3D incoming && incoming.CanCounter) continue;
                    Vector3 center = target.Body.position;
                    Vector3 delta = Vector3.ProjectOnPlane(center - transform.position, Vector3.up);
                    if (!manual && (delta.magnitude > move.Range + 0.48f || (delta.magnitude > 0.9f && Vector3.Angle(transform.forward, delta) > move.Arc))) continue;
                    bool contact;
                    Vector3 point;
                    if (target is Fighter foe && foe.Pose != null)
                    {
                        bool covered = foe.CurrentAction == HeroActionState.Block || (contest && foe == hero);
                        contact = foe.Pose.TouchesBody(edge, tip, covered, out point);
                    }
                    else
                    {
                        Vector3 high = target is TrainingDummy3D dummy ? dummy.Top : center + Vector3.up * 1.65f;
                        contact = Contact(edge, tip, center + Vector3.up * .42f, high, .44f, out point);
                    }
                    if (!move.Unblockable && target is Fighter guard && guard.CurrentAction == HeroActionState.Block
                        && Vector3.Dot(guard.transform.forward, -delta.normalized) > 0.15f)
                    {
                        // A raised blade can intercept a cut just before the body. Keep the catch close to the guard.
                        var pivot = guard.SwordPivot;
                        Vector3 end = pivot.position + pivot.up * Mathf.Min(guard.Weapon.Length, 1.15f);
                        if (Contact(edge, tip, pivot.position, end, 0.09f, out Vector3 clash)
                            && (clash - guard.Chest).sqrMagnitude < 1.15f)
                        {
                            contact = true;
                            point = clash;
                        }
                    }
                    if (!contact || Occluded(point)) continue;
                    touched.Add(target);
                    Resolve(move, target, point, cut);
                    if (manual && !hero.Blade.Cutting) return;
                    if (move.Sunfall) { _finished = true; return; }
                    if (action != _owner.ActionSerial) return;
                }
                if (manual && _struckWall)
                {
                    hero.Blade.Deflect();
                    return;
                }
            }
            _previous[hand] = to;
        }

        internal static bool Contact(Vector3 edge, Vector3 tip, Vector3 low, Vector3 high, float radius, out Vector3 point)
        {
            HeroPose.Nearest(edge, tip, low, high, out var steel, out var body);
            Vector3 gap = steel - body;
            point = body + Vector3.ClampMagnitude(gap, radius);
            return gap.sqrMagnitude <= (radius + 0.10f) * (radius + 0.10f);
        }

        void Resolve(Move move, IStrikeTarget target, Vector3 point, Vector3 cut, bool intercepted = false)
        {
            var result = _owner.Land(move, target, point, cut, intercepted);
            if (result == StrikeResult.Evaded || result == StrikeResult.Missed) return;
            bool clash = result == StrikeResult.Parried || result == StrikeResult.Blocked || result == StrikeResult.GuardBroken;
            if (result == StrikeResult.Blocked && _owner is PlayerController3D player && player.Steering)
                player.Blade.Deflect();
            if (!move.Sunfall && !clash)
            {
                // Carry some of the resistance back up the striking arm at the real contact.
                _owner.Pose?.Recoil(-cut, point, move.Heavy ? .30f : .18f);
            }
            if (move.Sunfall && clash) FeelAndVfxManager.Instance?.SunfallImpact(point, true);
            else FeelAndVfxManager.Instance?.BladeImpact(point, cut, move.Heavy, clash);
        }

        bool Occluded(Vector3 point)
        {
            Vector3 path = point - _owner.Chest;
            int count = Physics.RaycastNonAlloc(_owner.Chest, path.normalized, _walls, path.magnitude, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (_walls[i].collider is BoxCollider || _walls[i].collider is MeshCollider) return true;
            return false;
        }

        void Scenery(Vector3 edge, Vector3 tip, Vector3 cut, bool heavy)
        {
            int count = Physics.OverlapCapsuleNonAlloc(edge, tip, 0.09f, _near, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                var col = _near[i];
                if (_scenery.Contains(col) || col is CharacterController) continue;
                if (col.TryGetComponent(out Townsfolk person))
                {
                    _scenery.Add(col);
                    if (_owner is not PlayerController3D && !Occluded(person.transform.position + Vector3.up)) person.Flinch(_owner.Chest);
                    continue;
                }
                bool wood = col.TryGetComponent(out StrikeProp prop);
                if (!wood && (col.isTrigger || _struckWall || !(col is BoxCollider || col is MeshCollider))) continue;
                if (!wood && col.GetComponentInParent<TrainingDummy3D>() != null) continue;
                _scenery.Add(col);
                Vector3 point = col.ClosestPoint(edge);
                if (col.Raycast(new Ray(edge, tip - edge), out var hit, Vector3.Distance(edge, tip) + 0.1f)) point = hit.point;
                if (point.y < transform.position.y + 0.12f) continue;
                if (wood)
                {
                    if (Occluded(point)) continue;
                    if (_owner is PlayerController3D && prop.TryGetComponent(out TownImpact item))
                        item.ReceiveStrike(new Strike { By = _owner, Direction = cut, Point = point, Heavy = heavy, Damage = heavy ? 42 : 14 });
                    else prop.Rock(cut, heavy);
                }
                else
                {
                    _struckWall = true;
                    _owner.Pose?.Recoil(-transform.forward, point, 0.34f);
                }
                FeelAndVfxManager.Instance?.SurfaceImpact(point, -cut, heavy, wood);
            }
        }

        // A plunge and Cinder Wave also travel along the ground. A direct hit already counted.
        void Slam(Move move)
        {
            var blade = _previous[0];
            Vector3 at = blade.Hilt + blade.Axis * _owner.Weapon.Length;
            at.y = transform.position.y + 0.08f;
            AudioSynthManager.Instance?.PlayHeavyGroundImpact();
            GameLoop.Instance?.NotifyHeavyGroundSlam(at);
            bool wave = move.Range > 5f;
            if (!wave && !move.Falling) return;
            if (wave) FeelAndVfxManager.Instance?.GroundWave(at, transform.forward, move.Range - Vector3.Distance(transform.position, at));
            foreach (var target in _targets)
            {
                if (_touched[0].Contains(target) || !_owner.CanHit(target)) continue;
                Vector3 d = target.Body.position - transform.position;
                if (Mathf.Abs(d.y) > 0.7f || d.magnitude > move.Range || Vector3.Angle(transform.forward, d) > move.Arc) continue;
                Vector3 point = target.Body.position + Vector3.up * 0.35f;
                if (Occluded(point)) continue;
                Resolve(move, target, point, transform.forward);
                if (_serial != _owner.ActionSerial) return;
            }
        }
    }
}
