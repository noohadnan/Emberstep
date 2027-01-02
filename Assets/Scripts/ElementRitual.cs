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
        bool _struck, _command, _crest;
        BoxCollider _shelf;

        internal bool Channeling { get; private set; }
        internal bool Quake { get; private set; }
        internal Vector3 Anchor { get; private set; }
        internal Vector3 Epicenter { get; private set; }
        internal float RitualAge { get; private set; } = 99f;
        internal float Lift => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.23f, Quake ? 1.28f : 1.05f, RitualAge));
        internal float Crown => Mathf.SmoothStep(0f, 1f, (RitualAge - .81f) / .49f);
        internal float Drop => Mathf.Pow(Mathf.Clamp01((RitualAge - _releaseAt) / FallTime), 2f);
        internal float ImpactAge => RitualAge - _releaseAt - FallTime;
        internal float Altitude => (Quake ? 5.45f : 2.54f) * Lift * (1f - Drop);
        internal float ShelfHeight => 1.13f * Lift * (1f - Mathf.SmoothStep(0f, 1f, ImpactAge / 1.28f));
        internal bool PromptDrop => Channeling && !_command && RitualAge > .84f && RitualAge < _releaseAt;
        float FallTime => Quake ? .38f : .24f;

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
            var mark = Nature == Element.Water && Snared != null ? Snared : AimTarget(11f);
            Quake = Nature == Element.Earth;
            AbsorbedWall = Quake && WallRaised && Vector3.Distance(_wall.transform.position, transform.position) < 5f;
            if (AbsorbedWall)
            {
                WallCenter = _wall.transform.position;
                _wall.enabled = false;
            }
            if (mark == null || FlatDistance(mark) > 11f || !HasPath(Chest, mark.position + Vector3.up))
            {
                if (AbsorbedWall) _wall.enabled = true;
                GameLoop.Instance.Notify(CombatMoment.Denied, Chest);
                return;
            }
            Anchor = transform.position;
            Epicenter = mark.position;
            Epicenter = new Vector3(Epicenter.x, Anchor.y, Epicenter.z);
            float reach = Quake ? 4.65f : 3.25f;
            foreach (var target in Targets)
            {
                if (!CanHit(target) || !(target is TrainingDummy3D || target is Duelist3D)) continue;
                if (target is Duelist3D d && (d.Invulnerable || d.Captured != null)) continue;
                Vector3 start = target.Body.position;
                if ((start - Epicenter).sqrMagnitude > reach * reach ||
                    !HasPath(Epicenter + Vector3.up, start + Vector3.up) || !HasPath(Chest, start + Vector3.up)) continue;
                _caught.Add(new Catch { Target = target, Start = start, Frozen = Frozen && target == _snare });
            }
            if (_caught.Count == 0)
            {
                if (AbsorbedWall) _wall.enabled = true;
                GameLoop.Instance.Notify(CombatMoment.Denied, Chest);
                return;
            }
            if (AbsorbedWall) CastAge = CastLife;

            ReleaseBinding();
            foreach (var c in _caught)
                if (c.Target is Duelist3D foe) foe.BindElement();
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
            _releaseAt = 2.09f;
            _struck = _command = _crest = false;
            if (Quake && _shelf == null)
            {
                _shelf = new GameObject("Fault shelf").AddComponent<BoxCollider>();
                _shelf.size = new Vector3(1.6f, 1.3f, 1.6f);
                _shelf.enabled = false;
            }
            GameLoop.Instance.Notify(Quake ? CombatMoment.Faultline : CombatMoment.Tidefall, Chest);
            AudioSynthManager.Instance?.PlayElement(Nature);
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
            if (!_crest && RitualAge >= 1.06f && Drop <= 0f)
            {
                _crest = true;
                if (Quake) AudioSynthManager.Instance?.PlayHeavyWindup();
                else AudioSynthManager.Instance?.PlayIce();
            }
            if (!Quake && !_struck && Drop > 0f && _crest)
            {
                _crest = false;
                AudioSynthManager.Instance?.PlayIce();
            }
            if (!_struck)
            {
                foreach (var c in _caught)
                {
                    if (!c.Target.CanBeStruck) continue;
                    Vector3 offset = c.Start - Epicenter;
                    offset.y = 0f;
                    Vector3 spin = Quaternion.AngleAxis((Quake ? 78f : -172f) * Lift, Vector3.up) * offset;
                    Vector3 goal = Epicenter + Vector3.Lerp(offset, spin * .28f, Lift) + Vector3.up * Altitude;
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
                    ReleaseCaught(true);
                    if (Quake) Guard = maxGuard;
                    else Health = Mathf.Min(maxHealth, Health + 22f);
                    FeelAndVfxManager.Instance?.RitualImpact(Quake);
                    if (Quake) AudioSynthManager.Instance?.PlayHeavyGroundImpact();
                    else AudioSynthManager.Instance?.PlayIce();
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
                if (!hit || !c.Target.CanBeStruck) continue;
                _collapse.Damage = (Quake ? (AbsorbedWall ? 116 : 96) : 84) + (_command ? 14 : 0) + (!Quake && c.Frozen ? 20 : 0);
                Land(_collapse, c.Target, c.Target.Body.position + Vector3.up * .65f, Vector3.down);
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
