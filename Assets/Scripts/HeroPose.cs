using UnityEngine;

namespace Emberstep
{
    /// <summary>
    /// Body language on top of PlayerController3D: planted feet, bending knees and elbows, a turning torso, and hands
    /// that hold the sword while attacking. Runs after the controller and its attack coroutines and never touches
    /// timing, damage or movement. Joints are bent in the CourtyardToon shader (BendLimb); the maths here mirrors it.
    /// </summary>
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(PlayerController3D))]
    public class HeroPose : MonoBehaviour
    {
        const float ElbowY = -0.265f, WristY = -0.505f, WristZ = 0.053f;
        const float Thigh = 0.42f, Shin = 0.38f, AnkleHeight = 0.08f;
        static readonly int JointA = Shader.PropertyToID("_JointA"), JointB = Shader.PropertyToID("_JointB"), JointTwist = Shader.PropertyToID("_JointTwist");

        struct Pose
        {
            public Quaternion Rot;
            public float Bend, End, Twist;
            public static Pose Lerp(Pose a, Pose b, float t) => new Pose { Rot = Quaternion.Slerp(a.Rot, b.Rot, t), Bend = Mathf.Lerp(a.Bend, b.Bend, t), End = Mathf.Lerp(a.End, b.End, t), Twist = Mathf.Lerp(a.Twist, b.Twist, t) };
        }

        class Limb
        {
            public Transform Pivot;
            public Vector3 Home;
            public MeshRenderer[] Skins;
            public MeshRenderer Open, Grip;
            public float Side;
            public Pose Now = new Pose { Rot = Quaternion.identity };
        }

        PlayerController3D _hero;
        Transform _root, _torso, _head, _sword;
        Vector3 _torsoHome;
        Limb _armL, _armR, _legL, _legR;
        MaterialPropertyBlock _block;
        float _combat, _air, _tuck, _drop;
        Vector3 _spine; // pitch, yaw, roll in degrees

        void Awake()
        {
            _hero = GetComponent<PlayerController3D>();
            _root = _hero.VisualRoot;
            _torso = _root.Find("Torso");
            _head = _torso.Find("Head");
            _sword = _root.Find("SwordPivot");
            _torsoHome = _torso.localPosition;
            _block = new MaterialPropertyBlock();
            _armL = MakeLimb(_torso.Find("LeftArm"), -1f);
            _armR = MakeLimb(_torso.Find("RightArm"), 1f);
            _legL = MakeLimb(_root.Find("LeftLeg"), -1f);
            _legR = MakeLimb(_root.Find("RightLeg"), 1f);
        }

        static Limb MakeLimb(Transform pivot, float side)
        {
            var limb = new Limb { Pivot = pivot, Side = side, Home = pivot.localPosition, Skins = pivot.GetComponentsInChildren<MeshRenderer>(true) };
            foreach (var r in limb.Skins)
            {
                r.localBounds = new Bounds(new Vector3(0f, -0.3f, 0f), Vector3.one * 1.9f); // the shader moves vertices outside the mesh's own bounds
                if (r.name.Contains("HandOpen")) limb.Open = r;
                if (r.name.Contains("HandGrip")) limb.Grip = r;
            }
            return limb;
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            var action = _hero.CurrentAction;
            bool light = action == HeroActionState.LightMelee, heavy = action == HeroActionState.HeavyMelee;
            _combat = Mathf.MoveTowards(_combat, light || heavy ? 1f : 0f, dt * (light || heavy ? 20f : 4.5f));
            bool roll = action == HeroActionState.Roll;
            Vector3 crown = _root.localRotation * Vector3.up;
            float turned = Mathf.Repeat(Mathf.Atan2(crown.z, crown.y) * Mathf.Rad2Deg, 360f);
            _tuck = Mathf.MoveTowards(_tuck, roll && turned < 285f ? 1f : 0f, dt * (turned < 285f ? 16f : 11f)); // unfolds over the last quarter turn
            _air = Mathf.MoveTowards(_air, action == HeroActionState.Jump ? 1f : 0f, dt * 8f);
            float run = light || heavy || action == HeroActionState.Roll ? 0f : _hero.GaitBlend;
            float phase = _hero.GaitPhase, time = Time.time;

            // Spine: a slow weight shift at rest, a driving lean at a run, and a twist that leads the blade in attacks
            float sway = Mathf.Sin(time * 0.55f), breath = Mathf.Sin(time * 1.7f), swing = Mathf.Sin(phase);
            Vector3 spine = Vector3.Lerp(new Vector3(1.5f + breath * 0.8f, -9f + 2f * Mathf.Sin(time * 0.4f), 1.5f * sway), new Vector3(9f, -12f * swing, 2.5f * Mathf.Cos(phase)), run);
            float drop = Mathf.Lerp(0.030f + 0.005f * breath, 0.075f, run);
            if (light || heavy)
            {
                Vector3 blade = _sword.localRotation * Vector3.up;
                float reach = Mathf.Atan2(blade.z, blade.y) * Mathf.Rad2Deg;
                spine = light ? new Vector3(12f, Mathf.Atan2(blade.x, blade.z) * Mathf.Rad2Deg * 0.30f, 0f) : new Vector3(Mathf.Lerp(-10f, 26f, Mathf.InverseLerp(-120f, 100f, reach)), 0f, 0f);
                drop = light ? 0.11f : Mathf.Lerp(0.06f, 0.16f, Mathf.InverseLerp(0f, 100f, reach));
            }
            spine = Vector3.Lerp(spine, new Vector3(4f, 0f, 0f), _air);
            spine = Vector3.Lerp(spine, new Vector3(82f, 0f, 0f), _tuck);
            float follow = 1f - Mathf.Exp(-dt * (light || heavy || roll ? 30f : 13f));
            _spine = Vector3.Lerp(_spine, spine, follow);
            _drop = Mathf.Lerp(_drop, drop, follow);

            // The controller spins the hero about the feet; turn about the tucked body's middle instead so the head clears the floor
            if (roll)
            {
                Vector3 middle = new Vector3(0f, 0.98f, 0.30f * _tuck);
                _root.localPosition = new Vector3(0f, Mathf.Lerp(0.98f, 0.70f, _tuck), 0f) - _root.localRotation * middle;
            }

            float rest = (1f - run) * (1f - _combat) * (1f - _air) * (1f - _tuck);
            Vector3 hips = new Vector3((0.018f + 0.012f * sway) * rest, -_drop, 0f);
            _torso.localPosition = _torsoHome + hips;
            _torso.localRotation = Quaternion.Euler(_spine);
            _head.localRotation = Quaternion.Euler(-0.75f * _spine.x + 78f * _tuck, -0.85f * _spine.y + 7f * Mathf.Sin(time * 0.37f) * rest, -0.7f * _spine.z);

            float limbFollow = 1f - Mathf.Exp(-dt * 20f);
            MoveLeg(_legL, hips, phase, run, limbFollow);
            MoveLeg(_legR, hips, phase + Mathf.PI, run, limbFollow);
            MoveArm(_armL, swing, run, -0.14f, limbFollow);
            MoveArm(_armR, -swing, run, 0.15f, limbFollow);
        }

        void MoveLeg(Limb leg, Vector3 hips, float phase, float run, float follow)
        {
            float s = leg.Side, back = Mathf.Sin(phase), lift = Mathf.Max(0f, -Mathf.Cos(phase));
            leg.Pivot.localPosition = leg.Home + hips;

            // Foot targets live in the hero's own space so feet stay on the ground while the body bobs and leans
            Vector3 stand = new Vector3(s * 0.20f, AnkleHeight, s < 0f ? 0.11f : -0.08f);
            Vector3 stride = new Vector3(s * 0.12f, AnkleHeight + 0.27f * lift + 0.07f * Mathf.Max(0f, back), 0.03f - 0.40f * back);
            Vector3 brace = new Vector3(s * 0.25f, AnkleHeight, s < 0f ? 0.36f : -0.30f);
            Vector3 foot = Vector3.Lerp(Vector3.Lerp(stand, stride, run), brace, _combat);
            Vector3 target = _root.InverseTransformPoint(transform.TransformPoint(foot));
            target = Vector3.Lerp(target, new Vector3(s * 0.16f, s < 0f ? 0.46f : 0.26f, s < 0f ? 0.26f : -0.20f), _air);
            target = Vector3.Lerp(target, new Vector3(s * 0.16f, 0.66f, 0.24f), _tuck);
            float toeOut = Mathf.Lerp(s < 0f ? -12f : 24f, 0f, Mathf.Max(run, _tuck));
            float toeUp = Mathf.Lerp(0f, back > 0f ? -0.85f * back : -0.25f * back, run) - 0.5f * Mathf.Max(_air, _tuck);

            Vector3 reach = target - leg.Pivot.localPosition;
            float d = Mathf.Clamp(reach.magnitude, 0.22f, Thigh + Shin - 0.004f);
            float knee = Mathf.Acos(Mathf.Clamp((Thigh * Thigh + Shin * Shin - d * d) / (2f * Thigh * Shin), -1f, 1f)) - Mathf.PI;
            Vector3 end = new Vector3(0f, -Thigh - Shin * Mathf.Cos(knee), Shin * Mathf.Sin(knee));
            Vector3 forward = Quaternion.Euler(0f, toeOut, 0f) * Vector3.forward;
            var pose = new Pose { Rot = Quaternion.LookRotation(reach, forward) * Quaternion.Inverse(Quaternion.LookRotation(end, Vector3.forward)), Bend = knee };
            Vector3 toe = pose.Rot * new Vector3(0f, Mathf.Sin(knee), Mathf.Cos(knee));
            pose.End = Mathf.Clamp(toeUp - Mathf.Atan2(toe.y, Vector3.Dot(toe, forward)), -1f, 0.9f);

            leg.Now = Pose.Lerp(leg.Now, pose, Mathf.Lerp(follow, 1f, run));
            Apply(leg, -Thigh, 0f, 0.075f, -(Thigh + Shin), 0f, 0.035f);
        }

        void MoveArm(Limb arm, float ahead, float run, float gripHeight, float follow)
        {
            float s = arm.Side, breath = Mathf.Sin(Time.time * 1.7f + s);
            Pose idle = Swing(s, s < 0f ? -3f : 5f, 9f + breath, 24f, s < 0f ? 0.42f : 0.34f, 0.05f);
            Pose stride = Swing(s, 14f - 36f * ahead, 11f, 26f, 1.35f + 0.30f * ahead, 0f);
            Pose fall = Swing(s, -14f, 42f, 10f, 0.85f, -0.2f);
            Pose tuck = Swing(s, -62f, 6f, 28f, 1.75f, 0f);
            Pose free = Pose.Lerp(Pose.Lerp(Pose.Lerp(idle, stride, run), fall, _air), tuck, _tuck);
            arm.Now = Pose.Lerp(arm.Now, free, follow);

            Pose shown = arm.Now;
            if (_combat > 0f) shown = Pose.Lerp(shown, Hold(arm, gripHeight), Mathf.SmoothStep(0f, 1f, _combat));
            bool grip = _combat > 0.45f;
            if (arm.Open != null) arm.Open.enabled = !grip;
            if (arm.Grip != null) arm.Grip.enabled = grip;

            Pose keep = arm.Now;
            arm.Now = shown;
            Apply(arm, ElbowY, 0f, 0.055f, WristY, WristZ, 0.022f);
            arm.Now = keep;
        }

        static Pose Swing(float side, float pitch, float outward, float inward, float bend, float wrist) => new Pose
        {
            Rot = Quaternion.Euler(pitch, 0f, side * outward) * Quaternion.Euler(0f, -side * inward, 0f),
            Bend = bend, End = wrist
        };

        /// <summary>Solves shoulder, elbow, forearm twist and wrist so the closed fist sits on the hilt, thumb toward the guard.</summary>
        Pose Hold(Limb arm, float height)
        {
            Transform space = arm.Pivot.parent;
            Vector3 reach = space.InverseTransformPoint(_sword.TransformPoint(0f, height, 0f)) - arm.Pivot.localPosition;
            Vector3 hilt = space.InverseTransformDirection(_sword.up);
            Vector3 elbowOut = new Vector3(arm.Side * 0.75f, -0.60f, -0.30f);
            var pose = new Pose { Rot = Quaternion.identity };
            for (int pass = 0; pass < 4; pass++)
            {
                float lo = 0f, hi = 2.5f;
                for (int i = 0; i < 12; i++)
                {
                    pose.Bend = (lo + hi) * 0.5f;
                    if (Fist(arm.Side, pose).sqrMagnitude > reach.sqrMagnitude) lo = pose.Bend; else hi = pose.Bend;
                }
                pose.Rot = Quaternion.LookRotation(reach, elbowOut) * Quaternion.Inverse(Quaternion.LookRotation(Fist(arm.Side, pose), Vector3.back));
                Vector3 h = Quaternion.Inverse(pose.Rot) * hilt;
                Vector2 yz = Turn(new Vector2(h.y, h.z), -pose.Bend);
                pose.Twist = Mathf.Clamp(Mathf.Atan2(h.x, yz.y), -2.1f, 2.1f);
                pose.End = Mathf.Clamp(Mathf.Atan2(yz.x, new Vector2(h.x, yz.y).magnitude), -0.9f, 0.9f);
            }
            return pose;
        }

        static Vector2 Turn(Vector2 v, float angle)
        {
            float s = Mathf.Sin(angle), c = Mathf.Cos(angle);
            return new Vector2(c * v.x + s * v.y, c * v.y - s * v.x);
        }

        /// <summary>Centre of the closed fist in the arm's own space after the shader has bent it.</summary>
        static Vector3 Fist(float side, Pose pose)
        {
            Vector3 p = new Vector3(-side * 0.036f, -0.598f, 0.063f);
            Vector2 a = Turn(new Vector2(p.y - WristY, p.z - WristZ), pose.End);
            Vector2 b = Turn(new Vector2(p.x, a.y), pose.Twist);
            Vector2 c = Turn(new Vector2(a.x + WristY - ElbowY, b.y + WristZ), pose.Bend);
            return new Vector3(b.x, c.x + ElbowY, c.y);
        }

        void Apply(Limb limb, float y0, float z0, float w0, float y1, float z1, float w1)
        {
            limb.Pivot.localRotation = limb.Now.Rot;
            foreach (var r in limb.Skins)
            {
                r.GetPropertyBlock(_block);
                _block.SetVector(JointA, new Vector4(y0, z0, limb.Now.Bend, w0));
                _block.SetVector(JointB, new Vector4(y1, z1, limb.Now.End, w1));
                _block.SetFloat(JointTwist, limb.Now.Twist);
                r.SetPropertyBlock(_block);
            }
        }
    }
}
