using System.Collections.Generic;
using UnityEngine;

namespace Emberstep
{
    /// <summary>
    /// One villager: plays the generated everyday movements (MotionLibrary, town_*) on the 23 joints of a townsfolk model.
    /// A light cousin of HeroPose with no cloth chains. People far off move at a lower rate and unseen ones not at all.
    /// </summary>
    public class Townsfolk : MonoBehaviour
    {
        public enum Prop { None, Staff, Broom, Crate }

        [SerializeField] string act = "town_talk_b";     // what they do while standing
        [SerializeField] string walk = "town_walk";
        [SerializeField] Prop holds = Prop.None;
        [SerializeField] bool curious = true;            // glances at the hero

        const int Chest = 3, Neck = 4, Head = 6, LeftArm = 8, LeftFore = 9, LeftHand = 10, RightArm = 16, RightFore = 17, RightHand = 18; // order of MotionLibrary.Joints
        const float Near = 16f, Far = 42f;

        /// <summary>Ground speed in metres a second, set by whoever moves this person.</summary>
        public float Pace { get; set; }

        static readonly Dictionary<string, int> Order = new Dictionary<string, int>();
        static int _count;

        readonly MotionPose _pose = new MotionPose(), _step = new MotionPose();
        Transform[] _bones;
        int[] _parent;
        Quaternion[] _rest, _toLocal;
        Vector3[] _home;
        Renderer[] _skins;
        MotionClip _act, _walk;
        Quaternion _look = Quaternion.identity;
        float _clock, _stride, _walking, _owed;
        int _turn;
        bool _posed;
        float _startled;
        Vector3 _lean;

        /// <summary>Duck away from passing steel, without participating in combat or scoring.</summary>
        internal void Flinch(Vector3 source)
        {
            Vector3 away = transform.InverseTransformDirection(transform.position - source);
            away.y = 0f;
            _lean = away.normalized;
            _startled = 0.8f;
        }

        internal TownImpact Impact { get; private set; }

        public bool Startled => _startled > 0.25f;

        void Awake()
        {
            Impact = gameObject.AddComponent<TownImpact>();
            MotionLibrary.Has("idle"); // reads the files, and with them the joint order
            var names = MotionLibrary.Joints;
            int n = names.Length;
            if (Order.Count == 0) for (int i = 0; i < n; i++) Order[names[i]] = i;
            _bones = new Transform[n]; _parent = new int[n]; _rest = new Quaternion[n]; _toLocal = new Quaternion[n]; _home = new Vector3[n];
            foreach (var t in GetComponentsInChildren<Transform>(true)) if (Order.TryGetValue(t.name, out int i)) _bones[i] = t;
            Quaternion toRoot = Quaternion.Inverse(transform.rotation);
            for (int i = 0; i < n; i++)
            {
                _parent[i] = i > 0 ? Order[_bones[i].parent.name] : -1;
                _rest[i] = toRoot * _bones[i].rotation;
                _home[i] = transform.InverseTransformPoint(_bones[i].position);
                _toLocal[i] = Quaternion.Inverse(i > 0 ? _rest[_parent[i]] : toRoot * _bones[0].parent.rotation);
            }
            _skins = GetComponentsInChildren<Renderer>(true);
            foreach (var skin in GetComponentsInChildren<SkinnedMeshRenderer>(true)) skin.localBounds = new Bounds(skin.localBounds.center, skin.localBounds.size + Vector3.one * 0.5f);
            _act = MotionLibrary.Pick(act);
            _walk = MotionLibrary.Pick(walk);
            _turn = _count++;
            _clock = _turn * 1.618f; // no two people in step
            _stride = _turn * 0.382f % 1f;
        }

        void LateUpdate()
        {
            if (_posed && (Impact.Held || (Impact.Down && Impact.FallWeight >= 1f))) return;
            _owed += Time.deltaTime;
            var cam = Camera.main;
            if (cam == null || _owed <= 0f) return;
            float away = (cam.transform.position - transform.position).sqrMagnitude;
            int every = away < Near * Near ? 1 : away < Far * Far ? 2 : 5;
            if (_posed && _startled <= 0f && ((Time.frameCount + _turn) % every != 0 || !Seen())) return;
            _posed = true; // everyone is posed once straight away, so nobody is ever met in the rest pose
            float dt = Mathf.Min(_owed, 0.25f);
            _owed = 0f;

            _clock += dt;
            _act.Sample(_clock, _pose);
            _walking = Mathf.MoveTowards(_walking, Pace > 0.08f ? 1f : 0f, dt * 4f);
            if (_walking > 0f)
            {
                float size = transform.lossyScale.y, rate = Pace / (_walk.Speed * size); // a child takes quicker, shorter steps
                _stride = Mathf.Repeat(_stride + dt * rate / _walk.Length, 1f);
                _walk.Sample(_stride * _walk.Length, _step);
                _pose.Blend(_step, Mathf.SmoothStep(0f, 1f, _walking));
            }
            if (curious && away < Near * Near) Glance(dt);
            if (_startled > 0f)
            {
                _startled = Mathf.Max(0f, _startled - dt);
                float w = Mathf.SmoothStep(0f, 1f, (0.8f - _startled) / 0.10f) * Mathf.SmoothStep(0f, 1f, _startled / 0.56f);
                Vector3 bend = new Vector3(13f + _lean.z * 16f, -_lean.x * 18f, -_lean.x * 19f);
                for (int i = 1; i <= Head; i++)
                    _pose.Turn[i] = Quaternion.Euler(bend * (w * i / Head)) * _pose.Turn[i];
                if (holds == Prop.None)
                {
                    _pose.Turn[LeftArm] = Quaternion.Euler(-34f * w, 0f, -15f * w) * _pose.Turn[LeftArm];
                    _pose.Turn[RightArm] = Quaternion.Euler(-34f * w, 0f, 15f * w) * _pose.Turn[RightArm];
                }
            }
            if (holds == Prop.Staff) HoldStaff();
            else if (holds == Prop.Broom) HoldBroom();
            else if (holds == Prop.Crate) HoldCrate();
            if (Impact.Down)
            {
                float fall = Impact.FallWeight;
                var turn = Quaternion.Euler(-83f*fall, 0f, 12f*fall);
                _pose.Hips.y = Mathf.Lerp(_pose.Hips.y,.22f,fall);
                for (int i=0;i<_bones.Length;i++) _pose.Turn[i] = turn * _pose.Turn[i];
            }
            Apply();
        }

        bool Seen()
        {
            foreach (var s in _skins) if (s.isVisible) return true;
            return false;
        }

        /// <summary>Eyes follow a hero who comes close, as far as a neck turns comfortably.</summary>
        void Glance(float dt)
        {
            Quaternion want = Quaternion.identity;
            var hero = PlayerController3D.Hero;
            if (hero != null)
            {
                Vector3 to = transform.InverseTransformPoint(hero.transform.position);
                to.y = 0f;
                Vector3 face = _pose.Turn[Chest] * Vector3.forward;
                face.y = 0f;
                float turn = Vector3.SignedAngle(face, to, Vector3.up);
                if (to.magnitude < 4.5f && Mathf.Abs(turn) < 100f) want = Quaternion.Euler(0f, Mathf.Clamp(turn, -55f, 55f), 0f);
            }
            _look = Quaternion.Slerp(_look, want, 1f - Mathf.Exp(-3.5f * dt));
            for (int i = Neck; i <= Head; i++) _pose.Turn[i] = Quaternion.Slerp(Quaternion.identity, _look, (i - Neck + 1) / 3f) * _pose.Turn[i];
        }

        Vector3 At(int joint)
        {
            if (joint == 0) return _pose.Hips;
            int p = _parent[joint];
            return At(p) + _pose.Turn[p] * (_home[joint] - _home[p]);
        }

        /// <summary>Which way a shaft runs through the closed right fist at rest.</summary>
        Vector3 Shaft => _shaft != Vector3.zero ? _shaft : _shaft = GripAxis();
        Vector3 _shaft;
        Vector3 GripAxis()
        {
            // The models are built with the shaft square to the fingers, along the knuckles (build_townsfolk.py, held)
            Vector3 along = (_home[RightHand] - _home[RightFore]).normalized;
            return Vector3.ProjectOnPlane(Vector3.forward, along).normalized;
        }

        /// <summary>A spear stands upright on the ground beside its guard, the forearm raised to it.</summary>
        void HoldStaff()
        {
            Vector3 shoulder = At(RightArm);
            Reach(RightArm, RightFore, RightHand, new Vector3(shoulder.x + 0.16f, shoulder.y - 0.30f, shoulder.z + 0.24f), new Vector3(0.5f, -1f, -0.5f));
            AimShaft(Vector3.up);
        }

        /// <summary>Both hands under the edges of a crate that rides in front of the chest.</summary>
        void HoldCrate()
        {
            Vector3 chest = At(Chest);
            Quaternion turn = _pose.Turn[Chest];
            Vector3 box = chest + turn * (new Vector3(0f, 1.03f, 0.22f) - _home[Chest]);
            Reach(LeftArm, LeftFore, LeftHand, box + turn * new Vector3(-0.19f, 0f, 0f), new Vector3(-0.6f, -1f, -0.4f));
            Reach(RightArm, RightFore, RightHand, box + turn * new Vector3(0.19f, 0f, 0f), new Vector3(0.6f, -1f, -0.4f));
            _pose.Turn[LeftHand] = _pose.Turn[LeftFore];
            _pose.Turn[RightHand] = _pose.Turn[RightFore];
        }

        /// <summary>Bends one arm so the wrist lands on a point (all in the space of this object).</summary>
        void Reach(int arm, int fore, int hand, Vector3 goal, Vector3 elbowSide)
        {
            Vector3 reach = goal - At(arm), dir = reach.normalized;
            float a = (_home[fore] - _home[arm]).magnitude, b = (_home[hand] - _home[fore]).magnitude;
            float d = Mathf.Clamp(reach.magnitude, Mathf.Abs(a - b) + 0.01f, a + b - 0.01f), x = (a * a - b * b + d * d) / (2f * d);
            Vector3 elbow = dir * x + Vector3.ProjectOnPlane(elbowSide, dir).normalized * Mathf.Sqrt(Mathf.Max(0f, a * a - x * x));
            _pose.Turn[arm] = Quaternion.FromToRotation(_home[fore] - _home[arm], elbow);
            _pose.Turn[fore] = Quaternion.FromToRotation(_home[hand] - _home[fore], dir * d - elbow);
        }

        /// <summary>A broom runs through both hands and down to the ground.</summary>
        void HoldBroom()
        {
            Vector3 right = At(RightHand), left = At(LeftHand), line = left - right;
            if (line.y < 0f) line = -line;
            line.y = Mathf.Max(line.y, 0.12f);
            AimShaft((line.normalized + Vector3.up * 0.55f).normalized);
        }

        void AimShaft(Vector3 up)
        {
            Quaternion hand = _pose.Turn[RightFore];
            _pose.Turn[RightHand] = Quaternion.FromToRotation(hand * Shaft, up) * hand;
        }

        void Apply()
        {
            _bones[0].position = transform.TransformPoint(_pose.Hips);
            for (int i = 0; i < _bones.Length; i++)
            {
                Quaternion parent = i > 0 ? Quaternion.Inverse(_pose.Turn[_parent[i]]) : Quaternion.identity;
                _bones[i].localRotation = _toLocal[i] * parent * _pose.Turn[i] * _rest[i];
            }
        }
    }
}
