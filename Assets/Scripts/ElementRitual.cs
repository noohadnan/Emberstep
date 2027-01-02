using System.Collections.Generic;
using UnityEngine;

namespace Emberstep
{
    /// <summary>Two-handed casts. The camera, hand poses, terrain and carried fighters sample the same clock.</summary>
    public partial class PlayerController3D
    {
        struct Catch
        {
            public IStrikeTarget Target;
            public Vector3 Start;
            public bool Frozen;
        }

        readonly List<Catch> _caught = new();
        readonly Move _collapse = new Move { Heavy = true, Armored = true, Unblockable = true };
        float _releaseAt;
        bool _struck, _command, _falling, _clamped;
        BoxCollider _shelf;

        internal bool Channeling { get; private set; }
        internal bool Quake { get; private set; }
        internal Vector3 Anchor { get; private set; }
        internal Vector3 Epicenter { get; private set; }
        internal float RitualAge { get; private set; } = 99f;
        internal float Lift => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.23f, Quake ? 1.28f : 1.05f, RitualAge));
        internal float Crown => Mathf.SmoothStep(0f, 1f, (RitualAge - .81f) / .49f);
        // Close the jaws and hold the compressed mass in view before accelerating it down.
        internal float Crush => Quake ? Mathf.SmoothStep(0f, 1f, (RitualAge - _releaseAt) / .22f) : 0f;
        float PlungeStart => _releaseAt + (Quake ? .39f : 0f);
        internal float Drop => Mathf.Pow(Mathf.Clamp01((RitualAge - PlungeStart) / FallTime), 2f);
        internal float ImpactAge => RitualAge - PlungeStart - FallTime;
        internal float Altitude => (Quake ? 5.45f : 1.92f) * Lift * (1f - Drop);
        internal float WaveSpan => 1.4f + 4.86f * Lift;
        internal Vector3 WaveFront => Vector3.Lerp(Anchor, Epicenter, Mathf.SmoothStep(0, 1, (RitualAge-.11f)/1.21f))
            + transform.forward * (Drop * _runout);
        float _runout;
        Vector3 _lastFront;
        Transform _primed;
        internal float ShelfHeight => 1.13f * Lift * (1f - Mathf.SmoothStep(0f, 1f, ImpactAge / 1.28f));
        internal bool PromptDrop => Channeling && !_command && RitualAge > .84f && RitualAge < _releaseAt;
        float FallTime => Quake ? .42f : .45f;

        void CommandDrop()
        {
            if (!PromptDrop) return;
            _command = true;
            _releaseAt = Mathf.Max(1.34f, RitualAge + .04f);
        }

        bool Carried(IStrikeTarget target)
        {
            foreach (var c in _caught) if (c.Target == target) return true;
            return false;
        }

        internal bool AbsorbedWall { get; private set; }
        internal Vector3 WallCenter { get; private set; }

        void ShowBlades(bool visible)
        {
            if (SwordPivot != null) SwordPivot.gameObject.SetActive(visible);
            if (OffhandPivot != null && Weapon.Dual) OffhandPivot.gameObject.SetActive(visible);
        }

        void StartRitual()
        {
            var mark = Nature == Element.Water && Snared != null ? Snared : ElementMark(11f);
            Quake = Nature == Element.Earth;
            AbsorbedWall = Quake && WallRaised && Vector3.Distance(_wall.transform.position, transform.position) < 5f;
            if (AbsorbedWall)
            {
                WallCenter = _wall.transform.position;
                _wall.enabled = false;
            }
            Anchor = transform.position;
            if (Quake)
            {
                Vector3 aim = mark == null ? AimElement(11f) : Vector3.ProjectOnPlane(mark.position-Anchor,Vector3.up).normalized;
                if (aim.sqrMagnitude < .5f) aim = transform.forward;
                float range = mark == null ? 6.5f : Mathf.Min(FlatDistance(mark),11f);
                Epicenter = Anchor + aim * OpenDistance(Anchor+Vector3.up,aim,range,.15f);
                foreach (var target in ElementTargets)
                {
                    if (!CanCatch(target)) continue;
                    Vector3 start = target.Body.position;
                    if ((start - Epicenter).sqrMagnitude > 4.65f * 4.65f ||
                        !HasPath(Epicenter + Vector3.up, ContactPoint(target,Epicenter + Vector3.up)) ||
                        !HasPath(Chest,ContactPoint(target,Chest))) continue;
                    _caught.Add(new Catch { Target = target, Start = start });
                }
                ReleaseBinding();
                foreach (var c in _caught)
                {
                    if (c.Target is Duelist3D foe) foe.BindElement();
                    if (c.Target is TownImpact town) town.Held = true;
                }
            }
            else
            {
                Vector3 dir = mark == null ? AimElement(11f) : Vector3.ProjectOnPlane(mark.position-Anchor,Vector3.up).normalized;
                if (dir.sqrMagnitude < .5f) dir = transform.forward;
                float clear = OpenDistance(Anchor + Vector3.up, dir, 14f, .26f);
                if (clear < .75f) { GameLoop.Instance.Notify(CombatMoment.Denied, Chest); return; }
                float reach = Mathf.Min(clear, mark == null ? 11f : Mathf.Clamp(FlatDistance(mark), 3.5f, 11f));
                Epicenter = Anchor + dir * reach;
                _runout = Mathf.Min(3f, clear-reach);
                _lastFront = Anchor;
                _primed = Frozen ? Snared : null;
            }
            if (AbsorbedWall) CastAge = CastLife;

            Interrupt();
            EndAction();
            Blade.Cancel();
            _lastFight = Time.time;
            _vaultReady = Time.time + vaultCooldown;
            _stride = _push = _velocity = Vector3.zero;
            if ((Epicenter - Anchor).sqrMagnitude > .001f) transform.forward = Epicenter - Anchor;
            WeaponDrawn = false;
            ShowBlades(false);
            Invulnerable = Channeling = true;
            RitualAge = 0f;
            _releaseAt = Quake ? 2.09f : 1.72f;
            _struck = _command = _falling = _clamped = false;
            if (Quake && _shelf == null)
            {
                _shelf = new GameObject("Fault shelf").AddComponent<BoxCollider>();
                _shelf.size = new Vector3(1.6f, 1.3f, 1.6f);
                _shelf.enabled = false;
            }
            GameLoop.Instance.Notify(Quake ? CombatMoment.Faultline : CombatMoment.Tidefall, Chest);
        }

        bool CanCatch(IStrikeTarget target) => CanHit(target) && (target is TownImpact || target is TrainingDummy3D ||
            target is Duelist3D d && !d.Invulnerable && d.Captured == null);

        // Sweep the actual breaking front, so late arrivals can be caught and targets can leave its path.
        void SweepTide()
        {
            Vector3 front = WaveFront;
            Vector3 right = transform.right, forward = transform.forward;
            foreach (var target in ElementTargets)
            {
                if (!CanCatch(target) || Carried(target)) continue;
                Vector3 start = target.Body.position;
                float across = Vector3.Dot(start - front, right);
                float along = Vector3.Dot(start - front, forward);
                if (Mathf.Abs(across) > WaveSpan || Mathf.Abs(start.y-Anchor.y) > 2.6f ||
                    along > 1.12f || Vector3.Dot(start-_lastFront,forward) < -.68f ||
                    Vector3.Dot(start-Anchor,forward) < 0f || !HasPath(Chest,ContactPoint(target,Chest))) continue;
                _caught.Add(new Catch { Target = target, Start = start, Frozen = target.Body == _primed });
                if (_snare == target) ReleaseBinding();
                if (target is Duelist3D foe) foe.BindElement();
                if (target is TownImpact town) town.Held = true;
                FeelAndVfxManager.Instance?.PlayLandPuff(start);
            }
            _lastFront = front;
        }

        Vector3 RideTide(Vector3 start)
        {
            Vector3 gap = WaveFront - start;
            float swept = Vector3.Dot(gap, transform.forward);
            float pickup = Mathf.SmoothStep(0, 1, (swept + 1.12f) / 1.37f);
            float push = Mathf.Max(0, swept + .74f) * pickup;
            return start + transform.forward * push + Vector3.up * (Altitude * pickup);
        }

        void TickRitual()
        {
            RitualAge += Time.deltaTime;
            float height = Quake ? ShelfHeight : 0f;
            // Retract the collider while stepping so it cannot obstruct the descent.
            if (Quake) _shelf.enabled = false;
            Motor(Vector3.zero, Vector3.up * (Anchor.y + height - transform.position.y));
            if (Quake && height > .025f)
            {
                _shelf.transform.position = Anchor + Vector3.up * (height - .66f);
                _shelf.enabled = true;
            }
            if (!_clamped && Crush >= .92f)
            {
                _clamped = true;
                AudioSynthManager.Instance?.PlayTerrain(ElementAudio.Cue.Split,.84f);
                FeelAndVfxManager.Instance?.StoneClamp(Epicenter + Vector3.up * (Altitude + 1f));
            }
            if (!_falling && Drop > 0f)
            {
                _falling = true;
                if (Quake) AudioSynthManager.Instance?.PlayTerrain(ElementAudio.Cue.Fall, .78f);
            }
            if (!_struck)
            {
                if (!Quake && RitualAge > .17f) SweepTide();
                foreach (var c in _caught)
                {
                    if (!c.Target.CanBeStruck || c.Target is TownImpact { Person: null }) continue;
                    if (!Quake)
                    {
                        Vector3 ride = RideTide(c.Start);
                        if (c.Target is Duelist3D surfer) surfer.Carry(ride);
                        else c.Target.Body.position = new Vector3(c.Start.x,ride.y,c.Start.z);
                        continue;
                    }
                    Vector3 offset = c.Start - Epicenter;
                    offset.y = 0f;
                    Vector3 spin = Quaternion.AngleAxis(78f * Lift, Vector3.up) * offset;
                    Vector3 goal = Epicenter + Vector3.Lerp(offset, spin * Mathf.Lerp(.28f,.08f,Crush), Lift) + Vector3.up * Altitude;
                    if (c.Target is Duelist3D foe) foe.Carry(goal);
                    else
                    {
                        // Practice posts are anchored. Return each to its own base as the orbit closes.
                        goal.y = c.Start.y + Altitude;
                        c.Target.Body.position = Vector3.Lerp(goal, c.Start + Vector3.up * Altitude, Drop);
                    }
                }
                if (ImpactAge >= 0f)
                {
                    _struck = true;
                    bool connected = _caught.Exists(c => c.Target is not TownImpact);
                    ReleaseCaught(true);
                    if (Quake)
                    {
                        Guard = maxGuard;
                        DamageScenery(Epicenter + Vector3.up,4.65f,AbsorbedWall ? 100 : 82,false);
                    }
                    else if (connected) Health = Mathf.Min(maxHealth, Health + 22f);
                    FeelAndVfxManager.Instance?.RitualImpact(Quake);
                    if (Quake) AudioSynthManager.Instance?.PlayTerrain(ElementAudio.Cue.Collision);
                    else
                    {
                        AudioSynthManager.Instance?.PlayTerrain(ElementAudio.Cue.Break,.48f);
                        AudioSynthManager.Instance?.PlayIce();
                    }
                }
            }
            if (ImpactAge < (Quake ? 1.28f : .81f)) return;
            if (Quake) _shelf.enabled = false;
            Channeling = false;
            ShowBlades(true);
            WeaponDrawn = true;
            EndAction();
        }

        void ReleaseCaught(bool hit)
        {
            foreach (var c in _caught)
            {
                if (c.Target.Body == null) continue;
                if (c.Target is Duelist3D foe)
                {
                    if (!foe.Bound) continue;
                    if (!hit && foe.isActiveAndEnabled) foe.Carry(c.Start);
                    foe.UnbindElement();
                }
                else c.Target.Body.position = c.Start;
                if (c.Target is TownImpact town) town.Held = false;
                if (!hit || !c.Target.CanBeStruck) continue;
                _collapse.Damage = (Quake ? (AbsorbedWall ? 116 : 96) : 84) + (_command ? 14 : 0) + (!Quake && c.Frozen ? 20 : 0);
                var result = Land(_collapse, c.Target, c.Target.Body.position + Vector3.up * .65f, Vector3.down);
                if (result == StrikeResult.Hit)
                {
                    if (Quake) StaggerTarget(c.Target,1.96f);
                    else Soak(c.Target,3.5f);
                }
                if (!Quake && result == StrikeResult.Hit && c.Target is Duelist3D soaked)
                    soaked.Shove(transform.forward, 10f);
            }
            _caught.Clear();
        }

        void ClearRitual()
        {
            if (_shelf != null) _shelf.enabled = false;
            ReleaseCaught(false);
            if (Channeling) { ShowBlades(true); EndAction(); }
            Channeling = false;
            RitualAge = 99f;
        }
    }
}
