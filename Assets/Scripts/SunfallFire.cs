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
        public float Radius => Mathf.SmoothStep(3.1f, 1.85f, Age / Duration) + (Empowered ? .9f : 0f);
        // Keep the edge readable through the last damage pulse, then let the coals die away.
        public float Heat => Mathf.Lerp(1f, .58f, Age / (Damage.Length * Interval))
            * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(Damage.Length * Interval, Duration, Age));
        public float Pulse => Mathf.Clamp01(1f - (Age - Interval * _ticks) / 0.21f);

        public void Ignite(Vector3 ground, bool empowered)
        {
            Empowered = empowered;
            Center = ground;
            Age = 0f;
            _ticks = 0;
        }

        public void Clear() => Age = Duration;

        public void Tick(PlayerController3D hero)
        {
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
                    if (Mathf.Abs(gap.y) > 0.85f || gap.x * gap.x + gap.z * gap.z > Radius * Radius) continue;
                    if (Blocked(gap)) continue;
                    Vector3 point = target.Body.position + Vector3.up * 0.65f;
                    if (target is TownImpact town)
                        town.ReceiveStrike(new Strike { By = hero, Damage = damage, Point = point, Direction = gap.normalized });
                    else if (target is Duelist3D foe) foe.Burn(damage, point);
                    else if (target is TrainingDummy3D dummy) dummy.Burn(damage, point);
                }
            }
        }

        bool Blocked(Vector3 gap)
        {
            int count = Physics.RaycastNonAlloc(Center + Vector3.up * 0.35f, gap.normalized,
                _walls, gap.magnitude, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (_walls[i].collider is BoxCollider || _walls[i].collider is MeshCollider) return true;
            return false;
        }
    }
}
