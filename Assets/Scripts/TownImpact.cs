using System.Collections.Generic;
using UnityEngine;

namespace Emberstep
{
    /// <summary>Damageable town objects are kept out of the duelist registry and sandbox score.</summary>
    internal sealed class TownImpact : MonoBehaviour, IStrikeTarget
    {
        internal static readonly List<TownImpact> All = new();
        internal Townsfolk Person { get; private set; }
        internal bool Held { get; set; }
        internal bool Stopped => Held || Time.time < _stunUntil || Down;
        internal bool Down => Health <= 0;
        internal int Health { get; private set; }
        internal float FallWeight => Down ? Mathf.SmoothStep(0f,1f,(Time.time-_fellAt)/.41f) : 0f;
        public Transform Body => transform;
        public bool CanBeStruck => this != null && isActiveAndEnabled && !Down;
        StrikeProp _prop;
        BoxCollider _box, _solid;
        CapsuleCollider _body;
        Renderer[] _pieces;
        float _fellAt, _stunUntil, _slowUntil;
        internal bool Slowed => Time.time < _slowUntil;
        internal void Slow(float seconds) => _slowUntil = Mathf.Max(_slowUntil,Time.time+seconds);
        internal int Maximum => Person != null ? 80 : 42;

        void Awake()
        {
            Person = GetComponent<Townsfolk>();
            _prop = GetComponent<StrikeProp>();
            _body = GetComponent<CapsuleCollider>();
            _box = GetComponent<BoxCollider>();
            Health = Maximum;
        }

        internal void LinkSolid(BoxCollider solid) => _solid = solid;
        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        void Hide()
        {
            _pieces ??= GetComponentsInChildren<Renderer>(true);
            foreach (var piece in _pieces) piece.forceRenderingOff = true;
        }

        internal void Restore()
        {
            CancelInvoke();
            if (Down)
            {
                if (_pieces != null)
                    foreach(var piece in _pieces) if (piece != null) piece.forceRenderingOff = false;
                if (_solid != null) _solid.enabled = true;
                if (_body != null) _body.enabled = true;
                if (_box != null) _box.enabled = true;
            }
            Health = Maximum;
            Held = false;
            _fellAt = _stunUntil = _slowUntil = 0f;
        }

        // Props can have a pivot buried inside a stall. Test their exposed surface.
        internal Vector3 Surface(Vector3 from) => _box.ClosestPoint(from);

        internal void Stun(float seconds) => _stunUntil = Mathf.Max(_stunUntil,Time.time+seconds);

        public StrikeResult ReceiveStrike(in Strike strike)
        {
            if (!CanBeStruck) return StrikeResult.Missed;
            int before = Health;
            Health = Mathf.Max(strike.Sunfall && Person != null ? 1 : 0, Health-strike.Damage);
            if (Person != null)
            {
                GameShellUI.Instance?.ShowTownHit(this,before-Health);
                if (!strike.Burning)
                {
                    Person.Flinch(strike.By.transform.position);
                    Stun(strike.Heavy ? .68f : .22f);
                }
            }
            else
            {
                _prop.Rock(strike.Direction,strike.Heavy);
                if (Down)
                {
                    _box.enabled = false;
                    if (_solid != null) _solid.enabled = false;
                    Hide();
                    FeelAndVfxManager.Instance?.SurfaceImpact(strike.Point, strike.Direction,true,true);
                    FeelAndVfxManager.Instance?.PlayLandPuff(transform.position);
                }
            }
            if (!Down) return StrikeResult.Hit;
            Held = false;
            _fellAt = Time.time;
            if (Person != null)
            {
                if (_body != null) _body.enabled = false;
                Invoke(nameof(Hide), 1.05f);
            }
            return StrikeResult.Killed;
        }
    }
}
