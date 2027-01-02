using System.Collections.Generic;
using UnityEngine;

namespace Emberstep
{
    /// <summary>Ground fire at the slam site. Combat and rendering share the same edge and scaled clock.</summary>
    internal sealed class SunfallFire
    {
        const float Interval = 0.55f, Duration = 3.2f;
        static readonly int[] Damage = { 5, 5, 4, 3, 2 };
        readonly RaycastHit[] _walls = new RaycastHit[12];
        int _ticks;
        public Vector3 Center { get; private set; }
        public float Age { get; private set; } = Duration;
        public bool Burning => Age < Duration;
        public bool Empowered { get; private set; }
        float Radius => Mathf.SmoothStep(3.1f, 1.85f, Age / Duration) + (Empowered ? .9f : 0f);
        // Keep the edge readable through the last damage pulse, then let the coals die away.
        public float Heat => Mathf.Lerp(1f, .58f, Age / (Damage.Length * Interval))
            * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(Damage.Length * Interval, Duration, Age));
        public float Pulse => Mathf.Clamp01(1f - (Age - Interval * _ticks) / 0.21f);

        // Five fissures fan out from the strike. Sample the same rim for damage, coals and plumes.
        internal const int Sectors = 120;
        const float Step = Mathf.PI*2f/Sectors;
        readonly float[] _shape = new float[Sectors], _clear = new float[Sectors];
        internal Vector3 Ray(int i) => new Vector3(Mathf.Cos(i*Step),0f,Mathf.Sin(i*Step));
        internal float Reach(int i) => Mathf.Min(_clear[i%Sectors],Radius*_shape[i%Sectors]);

        internal float Reach(Vector3 dir)
        {
            float f = Mathf.Repeat(Mathf.Atan2(dir.z,dir.x)/Step,Sectors);
            int i = (int)f;
            return Mathf.Lerp(Reach(i),Reach(i+1),f-i);
        }

        public void Ignite(Vector3 ground, bool empowered, Vector3 forward)
        {
            Empowered = empowered;
            Center = ground;
            Age = 0f;
            _ticks = 0;
            float heading = Mathf.Atan2(forward.z,forward.x);
            for (int i=0;i<Sectors;i++)
            {
                float a = i*Step-heading;
                float crest = .5f+.5f*Mathf.Cos(5*a+.81f*Mathf.Sin(3*a));
                _shape[i] = .68f+.69f*crest*crest+.092f*Mathf.Sin(13*a)+.056f*Mathf.Cos(27*a);
                _clear[i] = 6.4f;
                int n = Physics.RaycastNonAlloc(Center+Vector3.up*.35f,Ray(i),_walls,6.4f,~0,QueryTriggerInteraction.Ignore);
                for (int j=0;j<n;j++)
                {
                    var c = _walls[j].collider;
                    if ((c is BoxCollider || c is MeshCollider) && c.GetComponentInParent<TrainingDummy3D>() == null)
                        _clear[i] = Mathf.Min(_clear[i],_walls[j].distance);
                }
            }
        }

        // Each victim has one burn. A new hit refreshes it, and a ground pulse takes
        // the place of a personal tick so standing in the flames never double-hits.
        internal struct Burn
        {
            internal IStrikeTarget Target;
            internal int Ticks;
            internal float Next;
        }
        const float BurnInterval = .6f;
        readonly List<Burn> _burns = new();
        internal IReadOnlyList<Burn> Burns => _burns;

        internal bool IsBurning(IStrikeTarget target)
        {
            foreach (var burn in _burns) if (burn.Target == target) return true;
            return false;
        }

        internal void ApplyBurn(IStrikeTarget target)
        {
            if (!target.CanBeStruck) return;
            var burn = new Burn { Target = target, Ticks = 4, Next = Time.time + BurnInterval };
            for (int i=0;i<_burns.Count;i++)
            {
                if (_burns[i].Target != target) continue;
                _burns[i] = burn;
                return;
            }
            _burns.Add(burn);
        }

        public void Clear()
        {
            Age = Duration;
            _burns.Clear();
        }

        static void Hurt(PlayerController3D hero, IStrikeTarget target, int damage)
        {
            Vector3 point = target.Body.position + Vector3.up*.65f;
            if (target is TownImpact town)
                town.ReceiveStrike(new Strike { By=hero, Burning=true, Damage=damage, Point=point, Direction=Vector3.up });
            else if (target is Duelist3D foe) foe.Burn(damage,point);
            else if (target is TrainingDummy3D dummy) dummy.Burn(damage,point);
        }

        void TickBurns(PlayerController3D hero)
        {
            for (int i=_burns.Count-1;i>=0;i--)
            {
                var burn = _burns[i];
                if (burn.Target is not MonoBehaviour body || !body || !burn.Target.CanBeStruck)
                {
                    _burns.RemoveAt(i);
                    continue;
                }
                if (Time.time < burn.Next) continue;
                // Preserve the launcher and the airborne target until the slam lands.
                if (hero.Combo.Victim == body.transform || burn.Target is Duelist3D { Bound: true }
                    || burn.Target is TownImpact { Held: true }) continue;
                Hurt(hero,burn.Target,3);
                burn.Next = Time.time + BurnInterval;
                if (--burn.Ticks == 0 || !burn.Target.CanBeStruck) _burns.RemoveAt(i);
                else _burns[i] = burn;
            }
        }

        public void Tick(PlayerController3D hero)
        {
            TickBurns(hero);
            if (!Burning) return;
            Age += Time.deltaTime;
            while (_ticks < Damage.Length && Age >= (_ticks + 1) * Interval)
            {
                int damage = Damage[_ticks++] + (Empowered ? 3 : 0);
                var targets = hero.ElementTargets;
                for (int i = targets.Count - 1; i >= 0; i--)
                {
                    var target = targets[i];
                    if (!hero.CanHit(target)) continue;
                    Vector3 gap = target is TownImpact { Person: null } item
                        ? item.Surface(Center + Vector3.up * .35f) - (Center + Vector3.up * .35f)
                        : target.Body.position - Center;
                    if (Mathf.Abs(gap.y) > .85f || gap.sqrMagnitude > 42f) continue;
                    float reach = Reach(gap);
                    if (gap.x*gap.x + gap.z*gap.z > reach*reach) continue;
                    if (Blocked(gap)) continue;
                    Hurt(hero,target,damage);
                    ApplyBurn(target);
                }
            }
        }

        bool Blocked(Vector3 gap)
        {
            int count = Physics.RaycastNonAlloc(Center + Vector3.up * 0.35f, gap.normalized,
                _walls, gap.magnitude, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if ((_walls[i].collider is BoxCollider || _walls[i].collider is MeshCollider) &&
                    _walls[i].collider.GetComponentInParent<TrainingDummy3D>() == null) return true;
            return false;
        }
    }
}
