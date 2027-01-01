using UnityEngine;

namespace Emberstep
{
    /// <summary>A limb of two bones that can be told where its end should be.</summary>
    public sealed class DemonLimb
    {
        readonly Transform _root, _upper, _lower;
        readonly Quaternion _upperRest, _lowerRest;       // in the space of the body
        readonly Vector3 _upperWay, _lowerWay;
        readonly float _a, _b;                            // lengths, in the space of the body
        /// <summary>Where the limb starts and ends at rest, in the space of the body.</summary>
        public readonly Vector3 Start, End;

        public DemonLimb(Transform root, Transform upper, Transform lower, Vector3 endAt)
        {
            _root = root; _upper = upper; _lower = lower;
            Quaternion inv = Quaternion.Inverse(root.rotation);
            _upperRest = inv * upper.rotation; _lowerRest = inv * lower.rotation;
            Start = root.InverseTransformPoint(upper.position); End = endAt;
            Vector3 joint = root.InverseTransformPoint(lower.position);
            _upperWay = joint - Start; _lowerWay = End - joint;
            _a = _upperWay.magnitude; _b = _lowerWay.magnitude;
        }

        /// <summary>Bends the limb so its end lands on a point, the joint pointing the given way (all in the space of the body).</summary>
        public void Reach(Vector3 goal, Vector3 bend)
        {
            Vector3 from = _root.InverseTransformPoint(_upper.position), to = goal - from, dir = to.normalized;
            float d = Mathf.Clamp(to.magnitude, Mathf.Abs(_a - _b) + 0.01f, _a + _b - 0.01f), x = (_a * _a - _b * _b + d * d) / (2f * d);
            Vector3 joint = dir * x + Vector3.ProjectOnPlane(bend, dir).normalized * Mathf.Sqrt(Mathf.Max(0f, _a * _a - x * x));
            _upper.rotation = _root.rotation * Quaternion.FromToRotation(_upperWay, joint) * _upperRest;
            _lower.rotation = _root.rotation * Quaternion.FromToRotation(_lowerWay, dir * d - joint) * _lowerRest;
        }

        public static Transform Find(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            Debug.LogError($"{root.name} has no bone {name}");
            return null;
        }
    }

    /// <summary>The spider woman's eight legs. Each foot stays where it stands until the body has moved on, then steps after it.</summary>
    public sealed class SpiderLegs
    {
        readonly Transform _body;
        readonly DemonLimb[] _legs = new DemonLimb[8];
        readonly Vector3[] _foot = new Vector3[8], _from = new Vector3[8]; // on the ground, in the world
        readonly float[] _step = new float[8];
        float _curl, _raise;
        bool _placed;

        public SpiderLegs(Transform body)
        {
            _body = body;
            for (int i = 0; i < 8; i++)
            {
                string side = i < 4 ? "Left" : "Right";
                Transform upper = DemonLimb.Find(body, $"Leg{side}{i % 4}_0"), lower = DemonLimb.Find(body, $"Leg{side}{i % 4}_1");
                Vector3 a = body.InverseTransformPoint(upper.position), b = body.InverseTransformPoint(lower.position);
                // The model's feet stand 1.18 m out, the knees 0.56 m (build_demons.py, spider)
                Vector3 tip = a + Vector3.ProjectOnPlane(b - a, Vector3.up) * (1.18f / 0.56f);
                tip.y = 0f;
                _legs[i] = new DemonLimb(body, upper, lower, tip);
            }
        }

        public void Move(Demon demon, float dt)
        {
            bool down = demon.CurrentAction == HeroActionState.Down, loose = demon.Rising || down;
            _curl = Mathf.MoveTowards(_curl, down ? 1f : 0f, dt * 2.2f);
            // The front pair does the stabbing: up while she draws back, then down in front of her
            float raise = !demon.Attacking ? 0f : demon.Phase == StrikePhase.Windup ? Mathf.SmoothStep(0f, 1f, demon.PhaseProgress) : demon.Phase == StrikePhase.Swing ? 1f - 2f * demon.PhaseProgress : -1f;
            _raise = Mathf.MoveTowards(_raise, raise, dt * 14f);
            Vector3 ahead = _body.parent.TransformVector(demon.LocalStride) * 0.16f;
            for (int i = 0; i < 8; i++)
            {
                var leg = _legs[i];
                Vector3 home = _body.TransformPoint(leg.End);
                home.y = _body.parent.position.y;
                if (!_placed || loose) { _foot[i] = home; _step[i] = 1f; }
                // Neighbours never lift at the same time
                if (_step[i] >= 1f && (home + ahead - _foot[i]).sqrMagnitude > 0.16f && _step[Beside(i)] >= 1f && _step[(i + 4) % 8] >= 1f) { _step[i] = 0f; _from[i] = _foot[i]; }
                Vector3 at = _foot[i];
                if (_step[i] < 1f)
                {
                    _step[i] = Mathf.Min(1f, _step[i] + dt / 0.13f);
                    _foot[i] = Vector3.Lerp(_from[i], home + ahead, _step[i]);
                    at = _foot[i] + Vector3.up * (0.34f * Mathf.Sin(Mathf.PI * _step[i]));
                }
                Vector3 goal = _body.InverseTransformPoint(at), outward = Vector3.ProjectOnPlane(leg.End - leg.Start, Vector3.up).normalized;
                if (loose) goal = leg.End;
                if (i % 4 == 0 && _raise != 0f)
                {
                    Vector3 up = leg.Start + new Vector3(outward.x * 0.35f, 1.0f, 0.75f), stab = new Vector3(leg.End.x * 0.25f, 0.55f, 1.55f);
                    goal = Vector3.Lerp(goal, _raise > 0f ? up : stab, Mathf.Abs(_raise));
                }
                goal = Vector3.Lerp(goal, leg.Start + outward * 0.30f + Vector3.up * 0.35f, _curl);
                leg.Reach(goal, Vector3.up + outward * 0.3f);
            }
            _placed = true;
        }

        static int Beside(int i) => i % 4 == 3 ? i - 1 : i + 1;
    }

    /// <summary>The tengu's wings: folded on the back, thrown open for a leap, and beating while it is in the air.</summary>
    public sealed class DemonWings
    {
        readonly Transform[,] _bones = new Transform[2, 3];
        readonly Quaternion[,] _rest = new Quaternion[2, 3];
        float _open, _beat;

        public DemonWings(Transform body)
        {
            for (int s = 0; s < 2; s++)
                for (int i = 0; i < 3; i++)
                {
                    _bones[s, i] = DemonLimb.Find(body, $"Wing{(s == 0 ? "Left" : "Right")}_{i}");
                    _rest[s, i] = _bones[s, i].localRotation;
                }
        }

        public void Move(Demon demon, float dt)
        {
            bool air = demon.Rising || demon.Airborne || demon.Hopping;
            float want = air ? 1f : demon.Attacking ? 0.75f : demon.CurrentAction == HeroActionState.Down ? 0.5f : 0.12f + 0.05f * Mathf.Sin(Time.time * 1.3f);
            _open = Mathf.Lerp(_open, want, 1f - Mathf.Exp(-(air ? 14f : 6f) * dt));
            _beat += dt * (air ? 22f : 2f);
            float flap = Mathf.Sin(_beat) * (air ? 26f : 1.5f);
            Transform root = demon.transform;
            for (int s = 0; s < 2; s++)
            {
                float side = s == 0 ? -1f : 1f, shut = 1f - _open;
                for (int i = 0; i < 3; i++)
                {
                    _bones[s, i].localRotation = _rest[s, i];
                    // Folding swings the arm of the wing back and down, and tucks each part behind the last
                    float back = i == 0 ? 62f : i == 1 ? 24f : 40f, drop = i == 0 ? 34f : i == 1 ? 26f : 10f;
                    _bones[s, i].rotation = Quaternion.AngleAxis(side * back * shut, Vector3.up) * Quaternion.AngleAxis(side * (-drop * shut + flap * (i == 0 ? 1f : 0.45f)), root.forward) * _bones[s, i].rotation;
                }
            }
        }
    }
}
