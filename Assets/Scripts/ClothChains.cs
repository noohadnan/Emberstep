using System.Collections.Generic;
using UnityEngine;

namespace Emberstep
{
    /// <summary>
    /// Live cloth for the skinned characters: the haori's skirt, the long sleeve, the scarf and the belt cords.
    /// Nothing pulls the cloth back to a set shape. It has weight, it does not stretch, the air holds it back, it folds with a
    /// little stiffness and it lies on the legs, back and ground. The skirt is one sheet: a lattice woven across its chains of bones.
    /// </summary>
    public sealed class ClothChains
    {
        const float Step = 1f / 240f, Gravity = 9.81f, Thick = 0.018f;
        const int MostSteps = 12;

        /// <summary>Face and Edge: air drag across and along the cloth (1/s). Stiff: how hard a fold opens (1/s²). Settle: how fast ripples die inside the cloth (1/s).
        /// Rub: how fast swinging dies against the clothes under it (1/s). Follow: share of the fighter's own travel the cloth is simply carried along with. Bend: sharpest fold between two joints, degrees. Flutter: how much it whips in fast air.</summary>
        struct Feel { public float Face, Edge, Stiff, Settle, Follow, Bend, Flutter, Rub; }

        sealed class Chain
        {
            public Transform Parent;
            public Transform[] Bones;
            public Vector3[] Segment;     // rest, root space
            public Vector3 Offset;        // first joint relative to the parent bone
            public Quaternion[] BoneRest; // root space
            public Quaternion ParentRest;
            public float[] Length, Along;
            public Feel Feel;
            public bool Collides, Panel;
            public float[] Lies;          // how close each joint lies to the trunk at rest: it is never pushed further out than that
            public Vector3[] X, V, Was;
            public Quaternion[] Turn;     // of each segment away from rest
            public float[] Touch;
            public Vector3 LastRoot, Root, Carried;
            public Quaternion LastTurn, EndTurn;
            public Vector3 EndRoot;
        }

        struct Capsule { public Transform A, B; public float Radius, End; public Vector3 P, Q, P0, Q0, P1, Q1; }

        /// <summary>A thread between two joints of neighbouring panels.</summary>
        struct Thread { public Chain A, B; public int I, J; public float Rest; public bool Slant; }

        readonly Transform _root;
        readonly List<Chain> _chains = new List<Chain>();
        readonly List<Chain> _panels = new List<Chain>();
        readonly List<Thread> _weave = new List<Thread>();
        readonly Quaternion[][] _panelRest; // rest frame of every skirt segment
        readonly Capsule[] _body;
        readonly float _seed;
        bool _started;
        Vector3 _air;

        public ClothChains(Transform root, Dictionary<string, Transform> bones, float seed)
        {
            _root = root;
            _seed = seed;
            var groups = new SortedDictionary<string, List<Transform>>(System.StringComparer.Ordinal);
            foreach (var pair in bones)
            {
                if (!TryFeel(pair.Key, out _)) continue;
                string key = pair.Key.Substring(0, pair.Key.LastIndexOf('_'));
                if (!groups.TryGetValue(key, out var list)) groups[key] = list = new List<Transform>();
                list.Add(pair.Value);
            }
            foreach (var pair in groups) _chains.Add(Build(pair.Key, pair.Value));
            foreach (var c in _chains) if (c.Panel) _panels.Add(c);

            Quaternion toRoot = Quaternion.Inverse(_root.rotation);
            foreach (var c in _chains) Lay(c, c.Parent.rotation, c.Parent.position + _root.rotation * c.Offset, _root.rotation);
            for (int i = 0; i + 1 < _panels.Count; i++)
            {
                Chain a = _panels[i], b = _panels[i + 1];
                for (int k = 1; k < a.X.Length; k++)
                {
                    Weave(a, k, b, k, false);
                    Weave(a, k, b, k - 1, true);
                    Weave(a, k - 1, b, k, true);
                }
            }
            _panelRest = new Quaternion[_panels.Count][];
            for (int i = 0; i < _panels.Count; i++)
            {
                _panelRest[i] = new Quaternion[_panels[i].Bones.Length];
                for (int k = 0; k < _panelRest[i].Length; k++) _panelRest[i][k] = Quaternion.Inverse(toRoot * Frame(i, k));
            }

            Capsule Cap(string a, string b, float r, float end) => new Capsule { A = bones[a], B = bones[b], Radius = r, End = end };
            _body = new[] // legs as wide as the trousers and wraps on them, then the trunk
            {
                Cap("LeftLeg", "LeftShin", 0.138f, 0.112f), Cap("LeftShin", "LeftFoot", 0.092f, 0.070f), Cap("RightLeg", "RightShin", 0.138f, 0.112f), Cap("RightShin", "RightFoot", 0.092f, 0.070f),
                Cap("Hips", "Spine2", 0.150f, 0.150f), Cap("Spine2", "Neck1", 0.145f, 0.145f)
            };
            foreach (var c in _chains)
                for (int k = 0; k < c.X.Length; k++)
                {
                    c.Lies[k] = 1f;
                    for (int i = 4; i < _body.Length; i++)
                    {
                        Vector3 p = _body[i].A.position, d = _body[i].B.position - p;
                        c.Lies[k] = Mathf.Min(c.Lies[k], (c.X[k] - p - d * Mathf.Clamp01(Vector3.Dot(c.X[k] - p, d) / d.sqrMagnitude)).magnitude);
                    }
                }
        }

        void Weave(Chain a, int i, Chain b, int j, bool slant) => _weave.Add(new Thread { A = a, B = b, I = i, J = j, Rest = (a.X[i] - b.X[j]).magnitude, Slant = slant });

        static bool TryFeel(string name, out Feel feel)
        {
            feel = default;
            if (name.StartsWith("Haori_")) feel = new Feel { Face = 1.7f, Edge = 0.45f, Stiff = 26f, Settle = 9f, Follow = 0.45f, Bend = 55f, Flutter = 0.10f, Rub = 2.8f };
            else if (name.StartsWith("Sleeve_")) feel = new Feel { Face = 2.2f, Edge = 0.8f, Stiff = 45f, Settle = 10f, Follow = 0.45f, Bend = 75f, Flutter = 0.06f, Rub = 1.5f };
            else if (name.StartsWith("Scarf_")) feel = new Feel { Face = 2.6f, Edge = 0.30f, Stiff = 5f, Settle = 5f, Follow = 0.30f, Bend = 70f, Flutter = 0.34f, Rub = 0.5f };
            else if (name.StartsWith("Cord_")) feel = new Feel { Face = 1.0f, Edge = 0.4f, Stiff = 6f, Settle = 7f, Follow = 0.45f, Bend = 70f, Flutter = 0.08f, Rub = 2.0f };
            else return false;
            return true;
        }

        Chain Build(string key, List<Transform> bones)
        {
            bones.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            int n = bones.Count + 1;
            TryFeel(key + "_", out var feel);
            var c = new Chain
            {
                Parent = bones[0].parent, Bones = bones.ToArray(), Feel = feel, Collides = !key.StartsWith("Sleeve"), Panel = key.StartsWith("Haori"),
                Segment = new Vector3[n - 1], BoneRest = new Quaternion[n - 1], Length = new float[n - 1], Along = new float[n], X = new Vector3[n], V = new Vector3[n], Was = new Vector3[n],
                Turn = new Quaternion[n - 1], Touch = new float[n], Lies = new float[n]
            };
            Quaternion toRoot = Quaternion.Inverse(_root.rotation);
            c.ParentRest = toRoot * c.Parent.rotation;
            c.Offset = _root.InverseTransformPoint(bones[0].position) - _root.InverseTransformPoint(c.Parent.position);
            for (int i = 0; i < n - 1; i++)
            {
                if (i < n - 2) c.Segment[i] = _root.InverseTransformPoint(bones[i + 1].position) - _root.InverseTransformPoint(bones[i].position);
                else c.Segment[i] = c.Segment[i - 1]; // the exporter leaves bone tips out; the last one carries on straight
                c.BoneRest[i] = toRoot * bones[i].rotation;
                c.Length[i] = c.Segment[i].magnitude;
                c.Along[i + 1] = c.Along[i] + c.Length[i];
            }
            return c;
        }

        /// <summary>Puts a chain in its rest shape on the body.</summary>
        static void Lay(Chain c, Quaternion parent, Vector3 root, Quaternion turn)
        {
            c.X[0] = root;
            for (int k = 1; k < c.X.Length; k++) c.X[k] = c.X[k - 1] + turn * c.Segment[k - 1];
            for (int k = 0; k < c.X.Length; k++) { c.V[k] = Vector3.zero; c.Was[k] = c.X[k]; c.Touch[k] = 0f; }
            c.LastRoot = c.Root = root;
            c.LastTurn = turn;
        }

        // ---- Frame ---------------------------------------------------------------------------------------------

        /// <summary>Call after the body is posed. Floor is the height it stands on.</summary>
        public void Tick(float dt, float floor)
        {
            dt = Mathf.Min(dt, 0.05f);
            int steps = Mathf.Clamp(Mathf.CeilToInt(dt / Step), 1, MostSteps);
            float h = dt / steps;
            bool jumped = !_started;
            foreach (var c in _chains)
            {
                c.EndTurn = c.Parent.rotation * Quaternion.Inverse(c.ParentRest);
                c.EndRoot = c.Parent.position + c.EndTurn * c.Offset;
                jumped |= (c.EndRoot - c.LastRoot).sqrMagnitude > 1f; // the fighter was put somewhere else
            }
            for (int i = 0; i < _body.Length; i++)
            {
                ref var cap = ref _body[i];
                cap.P0 = jumped ? cap.A.position : cap.P1; cap.Q0 = jumped ? cap.B.position : cap.Q1;
                cap.P1 = cap.A.position; cap.Q1 = cap.B.position;
            }
            if (jumped) foreach (var c in _chains) Lay(c, c.Parent.rotation, c.EndRoot, c.EndTurn);
            _started = true;

            for (int s = 0; s < steps; s++)
            {
                float a = (s + 1f) / steps, time = Time.time - dt + h * (s + 1);
                // One slow breeze for everyone, with gusts in it
                float gust = Mathf.PerlinNoise(time * 0.35f, 3.7f);
                _air = new Vector3(0.75f, 0f, 0.45f) * (0.25f + 1.5f * gust * gust);
                for (int i = 0; i < _body.Length; i++)
                {
                    ref var cap = ref _body[i];
                    cap.P = Vector3.Lerp(cap.P0, cap.P1, a); cap.Q = Vector3.Lerp(cap.Q0, cap.Q1, a);
                }
                foreach (var c in _chains) Fall(c, a, h, time);
                for (int pass = 0; pass < 2; pass++)
                {
                    foreach (var c in _chains) Hold(c);
                    foreach (var t in _weave) Pull(t);
                    foreach (var c in _chains) if (c.Collides) Touch(c);
                    foreach (var t in _weave) if (!t.Slant) Between(t);
                }
                foreach (var c in _chains) Finish(c, h, dt, floor);
            }

            foreach (var c in _chains)
            {
                c.LastRoot = c.EndRoot;
                c.LastTurn = c.EndTurn;
                if (c.Panel) continue;
                for (int i = 0; i < c.Bones.Length; i++) c.Bones[i].rotation = c.Turn[i] * c.BoneRest[i];
            }
            for (int i = 0; i < _panels.Count; i++)
                for (int k = 0; k < _panels[i].Bones.Length; k++)
                    _panels[i].Bones[k].rotation = Frame(i, k) * _panelRest[i][k] * _panels[i].BoneRest[k];
        }

        /// <summary>How a piece of the skirt faces: down along its own panel, across to the panels beside it. So folds turn the cloth instead of shearing it.</summary>
        Quaternion Frame(int i, int k)
        {
            Chain c = _panels[i], l = _panels[Mathf.Max(0, i - 1)], r = _panels[Mathf.Min(_panels.Count - 1, i + 1)];
            Vector3 down = c.X[k + 1] - c.X[k], across = r.X[k] + r.X[k + 1] - l.X[k] - l.X[k + 1];
            return Quaternion.LookRotation(down, Vector3.Cross(down, across));
        }

        // ---- One small step ------------------------------------------------------------------------------------

        /// <summary>Weight, air and the stiffness of a fold.</summary>
        void Fall(Chain c, float a, float h, float time)
        {
            Quaternion turn = Quaternion.Slerp(c.LastTurn, c.EndTurn, a);
            Vector3 root = Vector3.Lerp(c.LastRoot, c.EndRoot, a), travel = root - c.Root;
            Feel f = c.Feel;
            c.Carried = travel * f.Follow;
            Vector3 ride = c.Carried / h;
            int n = c.X.Length;
            Quaternion held = turn;
            Vector3 above = c.V[0];
            for (int k = 1; k < n; k++)
            {
                Vector3 seg = c.X[k] - c.X[k - 1], along = seg / Mathf.Max(1e-5f, seg.magnitude), v = c.V[k], next = k + 1 < n ? c.V[k + 1] : v;

                // The air sees how the cloth really moves through the world
                float d = c.Along[k];
                Vector3 wind = _air - (v + ride);
                float speed = wind.magnitude;
                Vector3 side = Vector3.Cross(along, wind);
                float whip = Mathf.Sin(time * (5f + 2.2f * speed) - d * 9f + _seed + c.Offset.x * 23f) * 0.6f + (Mathf.PerlinNoise(time * 3.1f + d * 2f, _seed + c.Offset.x * 40f) - 0.5f) * 1.6f;
                wind += side * (f.Flutter * whip);
                Vector3 lengthwise = along * Vector3.Dot(wind, along), broadside = wind - lengthwise;
                Vector3 push = broadside * (f.Face * (0.5f + 0.14f * Mathf.Min(speed, 6f))) + lengthwise * f.Edge;

                Vector3 straight = c.X[k - 1] + held * c.Segment[k - 1];
                float stiff = k == 1 ? f.Stiff * 5f : f.Stiff; // the belt and the collar hold the top
                Vector3 pull = Vector3.down * Gravity + push + (straight - c.X[k]) * stiff;
                Vector3 calm = (above + next) * 0.5f;
                v += pull * h;
                v += (calm - v) * (1f - Mathf.Exp(-f.Settle * h));
                v += (c.V[0] - v) * (1f - Mathf.Exp(-f.Rub * h));
                above = c.V[k];
                c.V[k] = v;
                held = Quaternion.FromToRotation(held * c.Segment[k - 1], seg) * held;
            }
            c.V[0] = (travel - c.Carried) / h;
            c.X[0] = c.Was[0] = root;
            c.Root = root;
            c.Turn[0] = turn; // the way the body holds it, until Finish
            for (int k = 1; k < n; k++)
            {
                c.X[k] += c.Carried;
                c.Was[k] = c.X[k];
                c.X[k] += c.V[k] * h;
                c.Touch[k] = 0f;
            }
        }

        /// <summary>Cloth does not stretch: every joint keeps its distance to the next, and none is further from the seam than the cloth is long.</summary>
        static void Hold(Chain c)
        {
            int n = c.X.Length;
            for (int k = 1; k < n; k++)
            {
                Vector3 d = c.X[k] - c.X[k - 1];
                float l = d.magnitude;
                Vector3 move = d * ((l - c.Length[k - 1]) / (l + 1e-6f));
                if (k == 1) c.X[k] -= move;
                else { c.X[k - 1] += move * 0.5f; c.X[k] -= move * 0.5f; }
            }
            for (int k = 2; k < n; k++) c.X[k] = c.X[0] + Vector3.ClampMagnitude(c.X[k] - c.X[0], c.Along[k]);
        }

        /// <summary>Across the skirt the threads pull tight but fold freely.</summary>
        static void Pull(in Thread t)
        {
            Vector3 d = t.B.X[t.J] - t.A.X[t.I];
            float l = d.magnitude, most = t.Rest * (t.Slant ? 1.05f : 1.02f), least = t.Rest * (t.Slant ? 0.62f : 0.58f);
            float off = l > most ? l - most : l < least ? (l - least) * 0.5f : 0f;
            if (off == 0f) return;
            float wa = t.I == 0 ? 0f : 1f, wb = t.J == 0 ? 0f : 1f, sum = wa + wb;
            if (sum == 0f) return;
            Vector3 move = d * (off / (l + 1e-6f) / sum);
            t.A.X[t.I] += move * wa;
            t.B.X[t.J] -= move * wb;
        }

        /// <summary>Joints and the middle of the cloth between them stay out of the legs and trunk.</summary>
        void Touch(Chain c)
        {
            int n = c.X.Length;
            for (int i = 0; i < _body.Length; i++)
            {
                ref var cap = ref _body[i];
                Vector3 d = cap.Q - cap.P;
                float inv = 1f / Mathf.Max(1e-6f, d.sqrMagnitude), ra = cap.Radius + Thick, rb = cap.End + Thick;
                for (int k = 1; k < n; k++)
                {
                    float at = i < 4 ? 1f : c.Lies[k], half = i < 4 ? 1f : Mathf.Min(at, c.Lies[k - 1]);
                    if (Out((c.X[k] + c.X[k - 1]) * 0.5f, cap.P, d, inv, ra, rb, half, out Vector3 move))
                    {
                        if (k > 1) { c.X[k - 1] += move; c.X[k] += move; } else c.X[k] += move * 1.5f;
                        c.Touch[k] = 1f;
                    }
                    if (Out(c.X[k], cap.P, d, inv, ra, rb, at, out move)) { c.X[k] += move; c.Touch[k] = 1f; }
                }
            }
        }

        /// <summary>The cloth between two panels goes round a leg as well.</summary>
        void Between(in Thread t)
        {
            for (int i = 0; i < 4; i++)
            {
                ref var cap = ref _body[i];
                Vector3 d = cap.Q - cap.P;
                if (!Out((t.A.X[t.I] + t.B.X[t.J]) * 0.5f, cap.P, d, 1f / Mathf.Max(1e-6f, d.sqrMagnitude), cap.Radius + Thick, cap.End + Thick, 1f, out Vector3 move)) continue;
                t.A.X[t.I] += move; t.B.X[t.J] += move;
                t.A.Touch[t.I] = t.B.Touch[t.J] = 1f;
            }
        }

        static bool Out(Vector3 x, Vector3 p, Vector3 d, float inv, float ra, float rb, float most, out Vector3 move)
        {
            float t = Mathf.Clamp01(Vector3.Dot(x - p, d) * inv), reach = Mathf.Min(most, ra + (rb - ra) * t);
            Vector3 v = x - p - d * t;
            float l2 = v.sqrMagnitude;
            move = default;
            if (l2 >= reach * reach) return false;
            float l = Mathf.Sqrt(l2);
            move = v * ((reach - l) / (l + 1e-6f));
            return true;
        }

        void Finish(Chain c, float h, float dt, float floor)
        {
            int n = c.X.Length;
            Quaternion held = c.Turn[0];
            for (int k = 1; k < n; k++)
            {
                if (c.X[k].y < floor + 0.03f) { c.X[k].y = floor + 0.03f; c.Touch[k] = 1f; }
                Vector3 rest = held * c.Segment[k - 1], seg = c.X[k] - c.X[k - 1];
                Quaternion fold = Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(rest, seg), c.Feel.Bend); // no sharper than cloth folds
                held = fold * held;
                c.X[k] = c.X[k - 1] + held * c.Segment[k - 1];
                c.Turn[k - 1] = held;
            }
            float grip = Mathf.Exp(-14f * h);
            for (int k = 1; k < n; k++)
            {
                Vector3 v = (c.X[k] - c.Was[k]) / h;
                if (c.Touch[k] > 0f) v = Vector3.Lerp(c.V[0], v, grip); // it drags on what it lies against
                c.V[k] = Vector3.ClampMagnitude(v, 12f);
            }
        }
    }
}
