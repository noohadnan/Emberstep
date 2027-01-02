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
        internal float FallWeight => Down ? Mathf.SmoothStep(0f,1f,(_recover-Time.time)/.56f) *
            Mathf.SmoothStep(0f,1f,(Time.time-_recover+5f)/.36f) : 0f;
        public Transform Body => transform;
        public bool CanBeStruck => this != null && isActiveAndEnabled && !Down;
        StrikeProp _prop;
        BoxCollider _box;
        Renderer[] _pieces;
        bool[] _visible;
        float _recover, _stunUntil;
        int Maximum => Person != null ? 80 : 42;

        void Awake()
        {
            Person = GetComponent<Townsfolk>();
            _prop = GetComponent<StrikeProp>();
            if (_prop != null)
            {
                _box = GetComponent<BoxCollider>();
                _pieces = GetComponentsInChildren<Renderer>();
                _visible = new bool[_pieces.Length];
                for (int i=0;i<_pieces.Length;i++) _visible[i] = _pieces[i].enabled;
            }
            Health = Maximum;
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        internal void Restore()
        {
            if (Down) CancelInvoke(nameof(Restore));
            if (Down && _prop != null)
            {
                for(int i=0;i<_pieces.Length;i++) _pieces[i].enabled = _visible[i];
                _box.enabled = true;
            }
            Health = Maximum;
            Held = false;
            _recover = _stunUntil = 0f;
        }

        // Props can have a pivot buried inside a stall. Test their exposed surface.
        internal Vector3 Surface(Vector3 from) => _box.ClosestPoint(from);

        internal void Stun(float seconds) => _stunUntil = Mathf.Max(_stunUntil,Time.time+seconds);

        public StrikeResult ReceiveStrike(in Strike strike)
        {
            if (!CanBeStruck) return StrikeResult.Missed;
            Health = Mathf.Max(strike.Sunfall && Person != null ? 1 : 0, Health-strike.Damage);
            if (Person != null)
            {
                Person.Flinch(strike.By.transform.position);
                Stun(strike.Heavy ? .68f : .22f);
            }
            else
            {
                _prop.Rock(strike.Direction,strike.Heavy);
                if (Down)
                {
                    _box.enabled = false;
                    foreach(var piece in _pieces) piece.enabled = false;
                    FeelAndVfxManager.Instance?.SurfaceImpact(strike.Point, strike.Direction,true,true);
                    FeelAndVfxManager.Instance?.PlayLandPuff(transform.position);
                }
            }
            if (!Down) return StrikeResult.Hit;
            Held = false;
            _recover = Time.time + 5f;
            Invoke(nameof(Restore), 5f);
            return StrikeResult.Killed;
        }
    }
}
