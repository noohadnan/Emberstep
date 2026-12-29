using System.Collections.Generic;
using UnityEngine;

namespace Emberstep
{
    /// <summary>
    /// Live cloth for the skinned characters: the haori's panels, the long sleeve, the scarf and the belt cords are chains of
    /// bones dragged along by the body. They lag, swing, settle, stay outside the legs and catch a little wind.
    /// The same solver as ArtSource/apply_motion.py, which bakes it into clips.
    /// </summary>
    public sealed class ClothChains
    {
        const float Step = 1f / 100f, Straighten = 0.35f;

        struct Feel { public float Spring, Damping, Hang, Swing, Wind; }

        sealed class Chain
        {
            public Transform Parent;
            public Transform[] Bones;
            public Vector3[] Rest;        // joints in the parent's rest frame, root space axes, relative to the first
            public Vector3 Offset;        // first joint relative to the parent bone
            public Quaternion[] BoneRest; // root space
            public Quaternion ParentRest;
            public float[] Length, Along;
            public Feel Feel;
            public bool Collides, Panel;
            public Vector3[] X, V, Goal;
            public Vector3 LastRoot;
            public Quaternion LastTurn;
        }

        struct Capsule { public Transform A, B; public float Radius; public Vector3 P, Q; }

        readonly Transform _root;
        readonly List<Chain> _chains = new List<Chain>();
        readonly List<Chain> _panels = new List<Chain>();
        readonly List<float[]> _gaps = new List<float[]>();
        readonly Capsule[] _body;
        readonly float _seed;
        bool _started;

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
            for (int i = 0; i + 1 < _panels.Count; i++)
            {
                Chain a = _panels[i], b = _panels[i + 1];
                var gap = new float[Mathf.Min(a.Rest.Length, b.Rest.Length)];
                for (int k = 0; k < gap.Length; k++) gap[k] = (a.Offset + a.Rest[k] - b.Offset - b.Rest[k]).magnitude;
                _gaps.Add(gap);
            }
            Capsule Cap(string a, string b, float r) => new Capsule { A = bones[a], B = bones[b], Radius = r };
            _body = new[]
            {
                Cap("LeftLeg", "LeftShin", 0.105f), Cap("LeftShin", "LeftFoot", 0.075f), Cap("RightLeg", "RightShin", 0.105f), Cap("RightShin", "RightFoot", 0.075f),
                Cap("Hips", "Spine2", 0.150f), Cap("Spine2", "Neck1", 0.145f)
            };
        }

        static bool TryFeel(string name, out Feel feel)
        {
            feel = default;
            if (name.StartsWith("Haori_")) feel = new Feel { Spring = 5.8f, Damping = 0.27f, Hang = 0.80f, Swing = 0.75f, Wind = 0.9f };
            else if (name.StartsWith("Sleeve_")) feel = new Feel { Spring = 8.5f, Damping = 0.36f, Hang = 0.75f, Swing = 0.75f, Wind = 0.6f };
            else if (name.StartsWith("Scarf_")) feel = new Feel { Spring = 5.2f, Damping = 0.28f, Hang = 0.85f, Swing = 0.95f, Wind = 2.0f };
            else if (name.StartsWith("Cord_")) feel = new Feel { Spring = 9.0f, Damping = 0.35f, Hang = 0.80f, Swing = 0.70f, Wind = 0.8f };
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
                Rest = new Vector3[n], BoneRest = new Quaternion[n - 1], Length = new float[n - 1], Along = new float[n], X = new Vector3[n], V = new Vector3[n], Goal = new Vector3[n]
            };
            Quaternion toRoot = Quaternion.Inverse(_root.rotation);
            Vector3 first = _root.InverseTransformPoint(bones[0].position);
            c.ParentRest = toRoot * c.Parent.rotation;
            c.Offset = first - _root.InverseTransformPoint(c.Parent.position);
            for (int i = 0; i < n - 1; i++)
            {
                c.Rest[i] = _root.InverseTransformPoint(bones[i].position) - first;
                c.BoneRest[i] = toRoot * bones[i].rotation;
            }
            c.Rest[n - 1] = 2f * c.Rest[n - 2] - c.Rest[n - 3]; // the exporter leaves bone tips out; the last one carries on straight
            for (int i = 0; i < n - 1; i++)
            {
                c.Length[i] = (c.Rest[i + 1] - c.Rest[i]).magnitude;
                c.Along[i + 1] = c.Along[i] + c.Length[i];
            }
            return c;
        }

        /// <summary>Call after the body is posed. Upright is the fighter's own heading, floor the height it stands on.</summary>
        public void Tick(float dt, Quaternion upright, float floor)
        {
            dt = Mathf.Min(dt, 0.05f);
            int steps = Mathf.Max(1, Mathf.CeilToInt(dt / Step));
            float h = dt / steps, time = Time.time;
            float up = Mathf.Clamp01(Vector3.Dot(_root.up, Vector3.up)); // cloth hangs from a standing body, and is carried by a tumbling one
            for (int i = 0; i < _body.Length; i++)
            {
                _body[i].P = _body[i].A.position;
                _body[i].Q = _body[i].B.position;
            }

            foreach (var c in _chains)
            {
                Quaternion turn = c.Parent.rotation * Quaternion.Inverse(c.ParentRest);
                Vector3 root = c.Parent.position + turn * c.Offset;
                if (!_started || (root - c.LastRoot).sqrMagnitude > 1f) // first frame, or the fighter was put somewhere else
                {
                    for (int k = 0; k < c.X.Length; k++) { c.X[k] = root + turn * c.Rest[k]; c.V[k] = Vector3.zero; }
                    c.LastRoot = root;
                    c.LastTurn = turn;
                }
            }

            for (int s = 0; s < steps; s++)
            {
                float a = (s + 1f) / steps;
                foreach (var c in _chains) Swing(c, a, h, upright, up, time);
                for (int i = 0; i < _gaps.Count; i++) Join(_panels[i], _panels[i + 1], _gaps[i]);
                foreach (var c in _chains) Constrain(c, floor, h);
            }

            foreach (var c in _chains)
            {
                Quaternion turn = c.Parent.rotation * Quaternion.Inverse(c.ParentRest);
                c.LastRoot = c.X[0];
                c.LastTurn = turn;
                for (int i = 0; i < c.Bones.Length; i++)
                    c.Bones[i].rotation = Quaternion.FromToRotation(turn * (c.Rest[i + 1] - c.Rest[i]), c.X[i + 1] - c.X[i]) * turn * c.BoneRest[i];
            }
            _started = true;
        }

        void Swing(Chain c, float a, float h, Quaternion upright, float up, float time)
        {
            Quaternion end = c.Parent.rotation * Quaternion.Inverse(c.ParentRest);
            Quaternion turn = Quaternion.Slerp(c.LastTurn, end, a);
            Vector3 root = Vector3.Lerp(c.LastRoot, c.Parent.position + end * c.Offset, a);
            float hang = c.Feel.Hang * up;
            int n = c.X.Length;
            for (int k = 0; k < n; k++)
            {
                Vector3 goal = root + Vector3.Lerp(turn * c.Rest[k], upright * c.Rest[k], hang);
                c.Goal[k] = c.X[k]; // where it was, for the velocity after the constraints
                if (k == 0) { c.X[0] = root; continue; }
                float w = Mathf.Lerp(1.25f, 0.8f, k / (n - 1f)) * c.Feel.Spring;
                Vector3 p = c.X[k], v = c.V[k];
                Vector3 wind = new Vector3(Mathf.PerlinNoise(time * 0.7f + p.x, _seed + p.y) - 0.5f, 0f, Mathf.PerlinNoise(_seed + p.z, time * 0.6f) - 0.5f) * (c.Feel.Wind * 4f * k / (n - 1f));
                v += (w * w * (goal - p) - 2f * c.Feel.Damping * w * v + wind) * h;
                p += v * h;
                if (k == 1) p = Vector3.Lerp(p, root + turn * c.Rest[1], 0.45f); // still held by the waist or collar
                c.X[k] = goal + Vector3.ClampMagnitude(p - goal, c.Along[k] * c.Feel.Swing);
            }
        }

        /// <summary>Neighbouring panels are one coat: they may not drift apart or pile up.</summary>
        static void Join(Chain a, Chain b, float[] gaps)
        {
            for (int k = 1; k < gaps.Length; k++)
            {
                Vector3 d = b.X[k] - a.X[k];
                float l = d.magnitude;
                Vector3 move = d * ((l - Mathf.Clamp(l, gaps[k] * 0.55f, gaps[k] * 1.22f)) * 0.5f / (l + 1e-6f));
                a.X[k] += move;
                b.X[k] -= move;
            }
        }

        void Constrain(Chain c, float floor, float h)
        {
            int n = c.X.Length;
            for (int pass = 0; pass < 2; pass++)
            {
                if (c.Collides)
                    foreach (var cap in _body)
                    {
                        Vector3 d = cap.Q - cap.P;
                        float inv = 1f / Mathf.Max(1e-6f, d.sqrMagnitude), reach = cap.Radius + 0.018f;
                        for (int k = 1; k < n; k++)
                        {
                            Vector3 v = c.X[k] - cap.P - d * Mathf.Clamp01(Vector3.Dot(c.X[k] - cap.P, d) * inv);
                            float l2 = v.sqrMagnitude;
                            if (l2 < reach * reach) { float l = Mathf.Sqrt(l2); c.X[k] += v * ((reach - l) / (l + 1e-6f)); }
                        }
                    }
                for (int k = 1; k < n; k++) c.X[k].y = Mathf.Max(c.X[k].y, floor + 0.03f);
                for (int k = 2; k < n; k++)
                {
                    Vector3 straight = c.X[k - 1] + (c.X[k - 1] - c.X[k - 2]) * (c.Length[k - 1] / c.Length[k - 2]);
                    c.X[k] += (straight - c.X[k]) * (Straighten * 0.5f);
                }
                for (int k = 1; k < n; k++) c.X[k] = c.X[k - 1] + (c.X[k] - c.X[k - 1]).normalized * c.Length[k - 1];
            }
            for (int k = 1; k < n; k++) c.V[k] = Vector3.ClampMagnitude((c.X[k] - c.Goal[k]) / h, 14f);
        }
    }
}
