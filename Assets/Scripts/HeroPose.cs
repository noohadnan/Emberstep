using System.Collections.Generic;
using UnityEngine;

namespace Emberstep
{
    /// <summary>
    /// Plays the generated movements (MotionLibrary) on a Fighter's 77-joint SOMA skeleton. It chooses the clip for what the fighter
    /// is doing, keeps wind-up and contact on the controller's timing, and carries momentum from one movement into the next. On top
    /// it only settles what a clip cannot know: fingers and wrists on the hilt, planted feet on the ground, and the clothes.
    /// It never touches timing, damage or movement. Turns are measured from the rest pose in the visual root's space.
    /// </summary>
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(Fighter))]
    public class HeroPose : MonoBehaviour
    {
        sealed class Bone
        {
            public Transform T;
            public Bone Parent;
            public Vector3 Home, At;           // rest and posed position
            public Quaternion Rest;            // rest rotation
            public Quaternion Turn = Quaternion.identity;
        }

        sealed class Finger { public Bone[] Joints; public Vector3 Axis; public float[] Curl; }

        sealed class Arm
        {
            public Bone Shoulder, Upper, Fore, Hand;
            public Finger[] Fingers;
            public float UpperLength, ForeLength;
            public Quaternion Palm;            // rest frame of the hand: z along the fingers, y along whatever it holds
            public Vector3 Grip;               // from the wrist to the middle of a closed fist, at rest
            public float Hold;                 // how firmly the hand is on the weapon
        }

        sealed class Leg
        {
            public Bone Thigh, Shin, Foot, Toe;
            public float ThighLength, ShinLength;
            public bool Locked;
            public Vector3 Lock, Shift;        // where it stands in the world, and how far that is from the clip
            public float Stepping;             // 1..0 while it takes a small step back under him
            public Vector3 StepFrom;
        }

        /// <summary>The difference between the old movement and the new one, with its speed, dying away like a damped spring.</summary>
        struct Carry
        {
            public Vector3 Value, Speed;
            public Vector3 Fade(float rate, float dt)
            {
                Vector3 push = Speed + Value * rate;
                float gone = Mathf.Exp(-rate * dt);
                Value = (Value + push * dt) * gone;
                Speed = (Speed - push * (rate * dt)) * gone;
                return Value;
            }
        }

        const int LeftArmFirst = 7, LeftLegFirst = 11, RightArmFirst = 15, ChestIndex = 3, HeadIndex = 6; // order of MotionLibrary.Joints
        const float StepsWalk = 1.8f, StepsRun = 3.8f;

        Fighter _hero;
        Transform _root, _sword;
        readonly Dictionary<string, Bone> _bones = new Dictionary<string, Bone>();
        Bone[] _posed;
        Bone _hips, _chest;
        Arm _armL, _armR;
        Leg _legL, _legR;
        ClothChains _cloth;
        float _floor, _still;

        readonly MotionPose _pose = new MotionPose(), _stand = new MotionPose(), _step = new MotionPose(), _gait = new MotionPose(), _last = new MotionPose(), _before = new MotionPose();
        Carry[] _turnCarry;
        readonly Carry[] _hiltTurnCarry = new Carry[2], _hiltCarry = new Carry[2];
        Carry _hipsCarry, _recoil;
        float _fade = 12f, _lastDt, _watch;
        bool _started, _steering, _paired;

        // What is playing
        string _key;
        MotionClip _clip, _strokeClip;
        int _stroke = -1;
        readonly MotionPose _strokePose = new();
        Vector3 _previousPace, _lean;
        HeroActionState _action;
        StrikePhase _phase;
        int _serial = -1;
        float _clock, _phaseClock, _landing, _stepPhase;
        Vector3 _pace;

        /// <summary>How far each fist is from the hilt it should be holding, in metres. Zero when the weapon is in reach.</summary>
        public float GripErrorLeft { get; private set; }
        public float GripErrorRight { get; private set; }
        /// <summary>The generated movement on screen.</summary>
        public string Playing => _key;

        void Awake()
        {
            _hero = GetComponent<Fighter>();
            _root = _hero.VisualRoot;
            _root.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            _root.localScale = Vector3.one;
            _sword = _root.Find("SwordPivot");
            _floor = transform.position.y;

            var all = new Dictionary<string, Transform>();
            var skeleton = _root.Find("Body/SOMA");
            Quaternion toRoot = Quaternion.Inverse(_root.rotation);
            foreach (var t in skeleton.GetComponentsInChildren<Transform>(true))
            {
                if (t == skeleton) continue;
                all[t.name] = t;
                _bones.TryGetValue(t.parent.name, out var parent);
                _bones[t.name] = new Bone { T = t, Parent = parent, Home = _root.InverseTransformPoint(t.position), At = _root.InverseTransformPoint(t.position), Rest = toRoot * t.rotation };
            }
            foreach (var skin in _root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                skin.localBounds = new Bounds(skin.localBounds.center, Vector3.one * 3.2f); // arms, scarf and coat reach well outside the rest pose

            MotionLibrary.Has("idle"); // reads the file, and with it the joint order
            _posed = System.Array.ConvertAll(MotionLibrary.Joints, n => _bones[n]);
            _turnCarry = new Carry[_posed.Length];
            _hips = _bones["Hips"]; _chest = _bones["Chest"];
            _armL = MakeArm("Left", -1f);
            _armR = MakeArm("Right", 1f);
            _legL = MakeLeg("Left");
            _legR = MakeLeg("Right");
            _cloth = new ClothChains(_root, all, transform.position.z * 3.7f + 11f);
            _stepPhase = Random.value;
        }

        Arm MakeArm(string s, float side)
        {
            var arm = new Arm { Shoulder = _bones[s + "Shoulder"], Upper = _bones[s + "Arm"], Fore = _bones[s + "ForeArm"], Hand = _bones[s + "Hand"] };
            arm.UpperLength = (arm.Fore.Home - arm.Upper.Home).magnitude;
            arm.ForeLength = (arm.Hand.Home - arm.Fore.Home).magnitude;
            Vector3 wrist = arm.Hand.Home, knuckle = _bones[s + "HandMiddle2"].Home;
            Vector3 along = (knuckle - wrist).normalized;
            Vector3 across = Vector3.ProjectOnPlane(_bones[s + "HandIndex2"].Home - _bones[s + "HandPinky2"].Home, along).normalized;
            Vector3 palm = Vector3.Cross(along, across) * side; // out of the palm
            arm.Palm = Quaternion.LookRotation(along, across);
            arm.Grip = (knuckle - wrist) * 0.90f + palm * 0.036f;

            Vector3 curl = Vector3.Cross(along, palm);
            Finger Make(string name, Vector3 axis, params float[] bend)
            {
                var joints = new Bone[bend.Length];
                int first = name == "Thumb" ? 1 : 2;
                for (int i = 0; i < joints.Length; i++) joints[i] = _bones[s + "Hand" + name + (first + i)];
                return new Finger { Joints = joints, Axis = axis, Curl = bend };
            }
            arm.Fingers = new[]
            {
                Make("Index", curl, 52f, 128f, 172f), Make("Middle", curl, 56f, 134f, 180f), Make("Ring", curl, 60f, 138f, 184f), Make("Pinky", curl, 64f, 142f, 188f),
                Make("Thumb", (curl * 0.55f + along * (side * 0.85f)).normalized, 14f, 38f, 74f)
            };
            return arm;
        }

        Leg MakeLeg(string s)
        {
            var leg = new Leg { Thigh = _bones[s + "Leg"], Shin = _bones[s + "Shin"], Foot = _bones[s + "Foot"], Toe = _bones[s + "ToeBase"] };
            leg.ThighLength = (leg.Shin.Home - leg.Thigh.Home).magnitude;
            leg.ShinLength = (leg.Foot.Home - leg.Shin.Home).magnitude;
            return leg;
        }

        // ---- Frame ---------------------------------------------------------------------------------------------

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            bool changed = Choose(dt, out float fade);
            Evaluate();
            var player = _hero as PlayerController3D;
            bool steering = player != null && player.Steering;
            if (steering != _steering)
            {
                changed = true;
                _steering = steering;
                if (steering) fade = 0.068f;
                else if (_hero.Free) fade = 0.16f;
            }
            if (steering && player.Blade.Stroke != _stroke)
            {
                var blade = player.Blade;
                _stroke = blade.Stroke;
                _strokeClip = MotionLibrary.Pick(CutClip(blade.Direction));
                if (blade.Linked) { changed = true; fade = .078f; }
            }
            if (steering && player.Blade.Weight > 0f) SteeredCut(player.Blade);
            Balance(dt);
            if (player != null && player.Channeling) Gather(player);
            else if (player != null && player.Flashing)
            {
                float t = _phase == StrikePhase.Windup ? 0f : player.PhaseProgress;
                float weight = _phase == StrikePhase.Windup ? player.PhaseProgress : 1f;
                float side = player.Flashes % 2 == 0 ? 1f : -1f;
                _pose.Hips.y -= .13f * weight * (1f - t);
                GuidedCut(new Vector2(side * Mathf.SmoothStep(-1.18f, 1.24f, t), -.48f + t),
                    -1f, .15f, weight, .75f * (1f - t));
            }
            else if (player != null && player.CastAge < .46f && player.Free && !steering)
            {
                float t = player.CastAge / .46f;
                float reach = Mathf.SmoothStep(0f, 1f, t * 3f) * (1f - Mathf.SmoothStep(0f, 1f, (t - .46f) / .54f));
                Vector2 aim = player.CastElement == Element.Earth ? new Vector2(0f, 1f - 2f * t)
                    : new Vector2(Mathf.Lerp(-1f, 1f, t), player.CastElement == Element.Lightning ? .8f : .06f);
                GuidedCut(aim, -1f, .22f, reach, .35f);
            }
            if (_hero.CurrentMove != null && _hero.CurrentMove.Sunfall) VaultPose();
            if (_hero is Duelist3D foe && foe.Captured != null) Toss(foe.Captured);
            if (_hero is Duelist3D captive && captive.Bound && PlayerController3D.Hero is { Channeling: true } caster)
            {
                float lift = caster.Lift * (1f - caster.Drop);
                RotateBody(Quaternion.Euler(-53f * lift, 72f * lift, -19f * lift));
                _pose.Planted = Vector2.zero;
            }
            bool paired = player != null && (player.Combo.Active || player.Channeling);
            if (_paired && !paired) { changed = true; fade = 0.22f; }
            _paired = paired;
            if (_catching) { changed = true; fade = 0.18f; _catching = false; }
            CarryOver(changed, fade, dt);
            Absorb(dt);
            Watch(dt);
            Apply();
            Feet(dt);
            Hands(dt);
            if (player != null && player.Channeling)
            {
                CastHand(player, _armR, 1f);
                CastHand(player, _armL, -1f);
            }
            else if (player != null && player.Free && !steering && !player.Weapon.Dual &&
                (player.CastElement == Element.Water || player.CastElement == Element.Fire))
            {
                // Let go with the leading hand, then find the grip again before normal movement resumes.
                float time = player.Frozen ? player.BindAge : player.CastAge;
                if (time < .65f)
                {
                    float t = time / .65f;
                    float arc = Mathf.Sin(Mathf.PI * t);
                    bool water = player.CastElement == Element.Water;
                    Vector3 offset = player.Frozen ? new Vector3(.03f, .41f - t*.59f, .48f)
                        : water ? new Vector3(-.39f * Mathf.Cos(t*4f), .22f - t*.43f, .57f)
                        : new Vector3(-.07f, .07f, .17f + arc*.49f);
                    ReachHand(_armL, offset, arc, -1f);
                }
            }
            _floor = _hero.IsGrounded ? transform.position.y : Mathf.Min(_floor, transform.position.y);
            _cloth.Tick(dt, _floor);
        }

        // Choose the take once per stroke so its hips, feet and elbow poles travel together.
        string CutClip(Vector2 axis)
        {
            var w = _hero.Weapon;
            if (axis.y < -.75f) return w.MotionId + "_over";
            if (w == Armory.Greatsword)
                return axis.y > .6f ? "gs_3" : axis.x > 0f ? "gs_1" : "gs_2";
            if (w == Armory.Katana)
                return axis.y > .4f || axis.x > .1f ? "kt_2" : axis.y < -.28f ? "kt_1" : "kt_3";
            if (w.Dual) return axis.x > 0f ? "tb_2" : axis.y < -.25f ? "tb_1" : "tb_3";
            return axis.x > 0f ? "ng_2" : "ng_1";
        }

        void SteeredCut(BladeGesture blade)
        {
            float t = blade.Progress;
            float weight = blade.Weight;
            float drive = blade.Countering ? .16f : _hero.Weapon.Dual ? .33f : .82f;
            _strokeClip.Sample(Mathf.Lerp(_strokeClip.Start, _strokeClip.End, t + .24f * t * (1f - t)), _strokePose);
            float body = drive * weight;
            float foot = body * (1f - Mathf.InverseLerp(.05f, 1.65f, _pace.magnitude));
            _stand.CopyFrom(_pose);
            // Walking owns the stride. At rest the attack can lift the heel and plant a lead foot.
            BlendLegs(_strokePose, foot);
            _pose.Hips = Vector3.Lerp(_pose.Hips, _strokePose.Hips, body * .64f);
            for (int i = 0; i < RightArmFirst + 4; i++)
            {
                if (i >= LeftLegFirst && i < RightArmFirst) continue;
                _pose.Turn[i] = Quaternion.Slerp(_pose.Turn[i], _strokePose.Turn[i], body);
            }
            // Carry the ready grip with the changed ribcage until the hands extend.
            Vector3 shift = Reach(_pose) - Reach(_stand);
            for (int k = 0; k < (_hero.Weapon.Dual ? 2 : 1); k++) _pose.HiltAt[k] += shift;
            if (_hero.Weapon.Dual) TwinCut(blade, weight);
            else GuidedCut(blade.Aim, blade.Mirror, blade.Lead, weight, 0f, blade);
        }

        // Keep the spare blade inside the shoulder line. The attacking wrist leads the tip
        // through contact, then folds back instead of pulling both elbows straight.
        void TwinCut(BladeGesture blade, float weight)
        {
            float t = blade.Progress;
            float reach = Mathf.Sin(t * Mathf.PI);
            float lead = blade.LeadHand == 0 ? 1f : -1f;
            float yaw = blade.PairedCut ? 0f : lead * Mathf.SmoothStep(19f, -27f, t);
            _stand.CopyFrom(_pose);
            _pose.Hips += new Vector3(.043f * lead * reach, -.068f, .086f * reach) * weight;
            for (int i = 0; i <= HeadIndex; i++)
            {
                float share = i <= ChestIndex ? .38f + .20f * i : 1f - (i-ChestIndex)*.27f;
                var turn = Quaternion.Euler(7f + 6f*reach, yaw, -lead*reach*6f);
                _pose.Turn[i] = Quaternion.Slerp(Quaternion.identity, turn, share*weight) * _pose.Turn[i];
            }
            Rebase(_stand, 1f);
            Vector3 chest = Reach(_pose);
            for (int k=0;k<2;k++)
            {
                float side = k==0 ? 1f : -1f;
                Vector2 a = blade.Aim;
                bool cutting = blade.Traces(k);
                if (blade.PairedCut && k!=blade.LeadHand) a.x = -a.x;
                float lane = blade.PairedCut ? side*.091f : 0f;
                float angle = Mathf.Clamp(a.x*53f - side*10f, -62f, 62f);
                float pitch = Mathf.Clamp(a.y*39f - 6f + lane*48f, -44f, 43f);
                Vector3 hand = new Vector3(side*.215f+a.x*.155f,
                    -.135f+lane+.195f*a.y, .285f+.234f*reach);
                if (!cutting)
                {
                    hand = new Vector3(side*(.221f+.066f*reach), -.205f+.056f*reach, .257f);
                    angle = -side*23f;
                    pitch = 43f-12f*reach;
                }
                Vector3 grip = Vector3.Lerp(Grip(_pose,k),chest+hand,weight);
                _pose.HiltTurn[k] = Quaternion.Slerp(_pose.HiltTurn[k],
                    Quaternion.Euler(90f-pitch,angle,side*(cutting?12f:33f)),weight);
                _pose.HiltAt[k] += grip - Grip(_pose,k);
            }
        }

        // Lean into a push-off, then settle over the support foot. The hands follow the ribcage.
        void Balance(float dt)
        {
            Vector3 acceleration = (_pace - _previousPace) / Mathf.Max(.005f, dt);
            _previousPace = _pace;
            bool moving = _hero.IsGrounded && _hero.WeaponDrawn && (_hero.Free || _hero.Attacking)
                && _hero.CurrentMove?.Sunfall != true;
            Vector3 want = moving ? Vector3.ClampMagnitude(_pace * 1.25f + acceleration * .16f, 8f) : Vector3.zero;
            _lean = Vector3.Lerp(_lean, want, 1f - Mathf.Exp(-14f * dt));
            if (!moving || _lean.sqrMagnitude < .001f) return;
            _stand.CopyFrom(_pose);
            _pose.Hips.y -= .0045f * _lean.magnitude;
            Vector3 bend = new Vector3(_lean.z, -_lean.x * .45f, -_lean.x);
            for (int i = 0; i <= HeadIndex; i++)
            {
                float share = i <= ChestIndex ? .4f + i * .2f : 1f - (i - ChestIndex) * .24f;
                _pose.Turn[i] = Quaternion.Euler(bend * share) * _pose.Turn[i];
            }
            Rebase(_stand, 1f);
        }

        // Lead with the hips and chest, extend through contact, then fold back into the moving stance.
        void GuidedCut(Vector2 aim, float mirror, float lead, float weight, float dive, BladeGesture blade = null)
        {
            var w = _hero.Weapon;
            float twist = (aim.x + lead) * (w.Dual ? (1f + mirror) * 0.5f : 1f);
            float extend = 1f - Mathf.Clamp01(aim.magnitude);
            float natural = blade != null && !blade.Countering ? 1f : 0f;
            _stand.CopyFrom(_pose);
            _pose.Hips += new Vector3(twist * 0.055f, -0.065f, extend * 0.08f) * (weight * (1f - natural * .55f));
            for (int i = 0; i <= HeadIndex; i++)
            {
                float share = i <= ChestIndex ? 0.38f + 0.62f * i / ChestIndex : 1f - (i - ChestIndex) * 0.24f;
                Vector3 bend = new Vector3(6f - aim.y * 10f + dive * 20f, twist * 29f, -twist * 6f);
                _pose.Turn[i] = Quaternion.Euler(bend * (weight * share * (1f - natural * .62f))) * _pose.Turn[i];
            }
            Rebase(_stand, 1f);
            Vector3 chest = Reach(_pose);
            for (int k = 0; k < (w.Dual ? 2 : 1); k++)
            {
                float x = k == 0 ? aim.x : aim.x * mirror;
                float side = w.Dual ? (k == 0 ? 1f : -1f) : 0f;
                float reach = w == Armory.Naginata ? 0.34f : w.Dual ? 0.44f : 0.38f;
                Vector3 hands = chest + new Vector3(side * 0.22f + x * 0.24f,
                    -0.08f + aim.y * 0.22f + side * 0.055f - dive * 0.10f, reach + 0.095f * extend);
                if (natural > 0f)
                {
                    Vector3 baked = Grip(_strokePose, k) - Reach(_strokePose);
                    hands = Vector3.Lerp(hands, chest + baked, (w.Dual ? .16f : .37f) * (1f - .62f * extend));
                    hands.z += .04f * extend;
                }
                float down = Mathf.Asin(Mathf.Clamp01((hands.y - 0.06f) / (w.Length - w.GripLeft))) * Mathf.Rad2Deg;
                float pitch = Mathf.Max(-down, 2f + 46f * aim.y - 17f * dive);
                float yaw = x * (w == Armory.Naginata ? 47f : w.Dual ? 57f : 51f);
                yaw += x * natural * (w == Armory.Greatsword ? 24f : 14f);
                Vector3 grip = Vector3.Lerp(Grip(_pose, k), hands, weight);
                _pose.HiltTurn[k] = Quaternion.Slerp(_pose.HiltTurn[k], Quaternion.Euler(90f - pitch, yaw, 0f), weight);
                _pose.HiltAt[k] += grip - Grip(_pose, k);
            }
        }

        // A held guard, fast extension through the target, then a readable silhouette.
        // Interpolate the recovery into the next guard independently of blade speed.
        Vector2 AirPath(SunfallCombo combo, int hand)
        {
            var w = _hero.Weapon;
            float age = combo.Age;
            float side = hand == 0 ? 1f : -1f;
            Vector2 guard = w.Dual ? new Vector2(side * 1.18f, -.65f)
                : w == Armory.Greatsword ? new Vector2(-.65f, -1.17f)
                : w == Armory.Katana ? new Vector2(-1.47f, -.66f) : new Vector2(-1.38f, -.22f);
            Vector2 at = Vector2.Lerp(new Vector2(.3f, -.22f), guard, combo.Ease(0f, .32f));
            float previous = .38f;
            foreach (var beat in combo.Cuts)
            {
                if (beat.Hand != hand && beat.Hand != 2) continue;
                Vector2 line = beat.Axis;
                if (beat.Hand == 2) line.x *= side;
                bool stab = beat.Thrust;
                Vector2 from = beat.Time == SunfallCombo.Cross || (w.Dual && previous == .38f) ? guard : -line * 1.32f;
                if (stab) from = new Vector2(.15f, -.06f);
                Vector2 to = stab ? new Vector2(.06f, -.08f) : line * 1.31f;
                float start = beat.Time - beat.Width, end = beat.Time + beat.Width;
                at = Vector2.Lerp(at, from, combo.Ease(previous, start));
                if (age <= start) break;
                at = Vector2.Lerp(at, Vector2.zero, combo.Ease(start, beat.Time));
                at = Vector2.Lerp(at, to, combo.Ease(beat.Time, end));
                if (age <= end) break;
                previous = end + .025f;
            }
            return Vector2.Lerp(at, new Vector2(-.08f * side, -1.25f), combo.Ease(1.62f, 2.1f));
        }

        void AirPose(SunfallCombo combo)
        {
            var w = _hero.Weapon;
            float rise = Mathf.InverseLerp(SunfallCombo.Chase, SunfallCombo.Cross, combo.Age);
            float air = Mathf.Clamp01(rise * 4f) * (1f - Mathf.Pow(combo.Landing, 5f));
            var leap = MotionLibrary.Pick("jump");
            leap.Sample(Mathf.Lerp(leap.Start, leap.End, rise * .54f + combo.Landing * .46f), _step);
            BlendLegs(_step, air);
            _pose.Hips.y -= .15f * (1f - air);
            Vector2 right = combo.ReturnCut(AirPath(combo, 0), 0);
            Vector2 left = w.Dual ? combo.ReturnCut(AirPath(combo, 1), 1) : right;
            float drive = combo.Ease(.46f, .67f) + .72f * combo.Ease(1.37f, 1.53f);
            float coil = w == Armory.Katana ? combo.Ease(.18f, .46f) * (1f - combo.Ease(.59f, .67f)) : 0f;
            float twist = w.Dual ? (right.x + left.x) * .62f : right.x;
            float tuck = w == Armory.Greatsword ? combo.Ease(.77f, .97f) - combo.Ease(1.18f, 1.43f)
                : w.Dual ? .75f : .38f + .48f * coil;
            _stand.CopyFrom(_pose);
            for (int i = 0; i <= HeadIndex; i++)
            {
                float share = i <= ChestIndex ? .43f + .57f * i / ChestIndex : 1f - (i - ChestIndex) * .22f;
                _pose.Turn[i] = Quaternion.Euler(new Vector3(9f * drive + 18f * coil - right.y * 9f,
                    twist * 39f, -twist * 10f) * share) * _pose.Turn[i];
            }
            Rebase(_stand, 1f);
            for (int i = 0; i < 4; i++)
            {
                float fold = i == 0 ? -49f : 32f;
                int l = LeftLegFirst + i, r = RightArmFirst + 4 + i;
                _pose.Turn[l] = Quaternion.Euler(air * fold * tuck, 0f, -air * 13f) * _pose.Turn[l];
                _pose.Turn[r] = Quaternion.Euler(air * (18f + fold * tuck * .52f), 0f, air * 11f) * _pose.Turn[r];
            }
            Vector3 chest = Reach(_pose);
            for (int k = 0; k < (w.Dual ? 2 : 1); k++)
            {
                Vector2 arc = k == 0 ? right : left;
                float side = w.Dual ? (k == 0 ? 1f : -1f) : 0f;
                float extension = 1f - Mathf.Clamp01(arc.magnitude);
                float reach = .31f + extension * (w.Dual ? .24f : .15f) - .19f * coil;
                if (w == Armory.Naginata) reach -= .22f * (combo.Ease(.83f, 1.02f) - combo.Ease(1.03f, 1.12f));
                Vector3 grip = chest + new Vector3(.22f * side + .21f * arc.x,
                    -.10f + arc.y * .26f - coil * .12f + side * .055f, reach);
                float pitch = -9f - 21f * combo.Ease(1.28f, 1.47f) + arc.y * 50f;
                pitch = Mathf.Lerp(pitch, -17f, combo.Ease(1.58f, 2.1f));
                pitch = Mathf.Lerp(pitch, -4f, coil);
                float yaw = arc.x * (w.Dual ? 74f : 66f) - 32f * coil - side * 10f;
                _pose.HiltTurn[k] = Quaternion.Euler(90f - pitch, yaw, 0f);
                _pose.HiltAt[k] += grip - Grip(_pose, k);
            }
            // Bank into the pass. Keep both feet under the hips when changing direction.
            float bank = Mathf.Sin((combo.Age-SunfallCombo.Cross)*7f) * (1f-combo.Accent);
            RotateBody(Quaternion.Euler(air*(8f+coil*8f),0f,air*bank*16f));
        }

        void VaultPose()
        {
            var combo = ((PlayerController3D)_hero).Combo;
            if (combo.Active)
            {
                AirPose(combo);
                return;
            }
            bool coil = _phase == StrikePhase.Windup;
            float t = coil ? 0f : _hero.PhaseProgress;
            float weight = coil ? Mathf.SmoothStep(0f, 1f, _hero.PhaseProgress)
                : _phase == StrikePhase.Recover ? 1f - Mathf.SmoothStep(0f, 1f, _phaseClock / _hero.CurrentMove.Recover) : 1f;
            float air = Mathf.Sin(t * Mathf.PI);
            var jump = MotionLibrary.Pick("jump");
            jump.Sample(Mathf.Lerp(jump.Start, jump.End, t), _step);
            BlendLegs(_step, air);
            _pose.Hips.y -= weight * (0.16f * (1f - air));
            float slash = Mathf.SmoothStep(1f, -1f, Mathf.InverseLerp(0.54f, 1f, t));
            Vector2 finish = new Vector2(slash, -0.52f * slash - 0.04f);
            if (_phase == StrikePhase.Recover && ((PlayerController3D)_hero).Combo.Landed)
                finish = new Vector2(-0.08f, -1.25f);
            GuidedCut(finish, -1f, -0.18f, weight, air * 0.65f);
        }

        internal Vector3 Palm => _armL.Hand.T.position;

        void Gather(PlayerController3D player)
        {
            float load = (1f - player.Lift) * Mathf.SmoothStep(0f, 1f, player.RitualAge / .22f);
            float press = player.Drop * (1f - Mathf.SmoothStep(0f, 1f, player.ImpactAge / .58f));
            float raise = player.Lift * (1f - player.Drop);
            float coil = player.Quake ? 0f : Mathf.Sin(player.RitualAge * 4.8f) * 29f * (1f - player.Drop);
            _pose.Hips.y -= (player.Quake ? .22f : .13f) * (load + press);
            for (int i = 0; i <= HeadIndex; i++)
            {
                float w = i <= ChestIndex ? .25f + .25f * i : 1f - (i - ChestIndex) * .13f;
                _pose.Turn[i] = Quaternion.Euler((22f * load - 17f * raise + 32f * press) * w, coil * w, 0f) * _pose.Turn[i];
            }
            CarryWeapon();
        }

        void CastHand(PlayerController3D p, Arm arm, float side)
        {
            float sweep = p.RitualAge * 5.1f;
            float w = Mathf.SmoothStep(0f, 1f, p.RitualAge / .25f) * (1f - Mathf.SmoothStep(0f, 1f, (p.ImpactAge - .15f) / .53f));
            float spread = Mathf.Sin(p.Lift * Mathf.PI) + p.Crown * .17f * Mathf.Sin(sweep);
            Vector3 reach = p.Quake
                ? new Vector3(side * (.16f + spread * .38f), -.48f + 1.1f * p.Lift, .37f - .18f * p.Lift)
                : new Vector3(side * (.03f + spread * .46f), -.34f + p.Lift*.96f + side*.07f*Mathf.Sin(sweep), .36f);
            Vector3 finish = p.Quake ? new Vector3(side * .15f, -.54f, .36f) : new Vector3(side * .09f, -.13f, .66f);
            ReachHand(arm, Vector3.Lerp(reach, finish, Mathf.Sqrt(p.Drop)), w, side);
        }

        void ReachHand(Arm arm, Vector3 offset, float w, float side)
        {
            Vector3 wrist = arm.Upper.At + offset;
            Bend(arm.Upper, arm.Fore, arm.Hand, arm.UpperLength, arm.ForeLength, Vector3.Lerp(arm.Hand.At, wrist, w));
            ElbowOut(arm);
            Quaternion palm = Quaternion.LookRotation(arm.Hand.At - arm.Fore.At, Vector3.right * -side) * Quaternion.Inverse(arm.Palm);
            Set(arm.Hand, Quaternion.Slerp(arm.Hand.Turn, palm, w));
        }

        void Toss(SunfallCombo combo)
        {
            float t = combo.Age;
            float up = Mathf.SmoothStep(0f, 1f, t / 0.36f);
            float down = Mathf.SmoothStep(0f, 1f, (t - SunfallCombo.Chop) / 0.23f);
            float roll = Mathf.Sin(Mathf.PI * up) * 16f + Mathf.Sin(Mathf.PI * combo.Descent) * 24f;
            float pitch = -49f * up - 34f * down;
            float shock = Mathf.Clamp01(1f - (t - combo.LastHit) / .24f);
            Vector2 axis = combo.LastCut.Axis * shock * shock;
            RotateBody(Quaternion.Euler(pitch - axis.y * 23f, -16f * up + axis.x * 32f, roll + axis.x * 22f));
            _pose.Hips.y = Mathf.Lerp(_pose.Hips.y, .27f, Mathf.SmoothStep(0f, 1f, combo.Descent));
            _pose.Planted = Vector2.zero;
        }

        void RotateBody(Quaternion turn)
        {
            Vector3 hips = _pose.Hips;
            for (int i = 0; i < _pose.Turn.Length; i++) _pose.Turn[i] = turn * _pose.Turn[i];
            for (int k = 0; k < 2; k++)
            {
                _pose.HiltAt[k] = hips + turn * (_pose.HiltAt[k] - hips);
                _pose.HiltTurn[k] = turn * _pose.HiltTurn[k];
            }
        }

        /// <summary>Feed the direction and the lever arm of a hit into the spine, even during an armored attack.</summary>
        internal void Recoil(Vector3 direction, Vector3 point, float weight)
        {
            Vector3 local = _root.InverseTransformDirection(direction);
            Vector3 lever = Vector3.ClampMagnitude(_root.InverseTransformPoint(point) - _pose.Hips, 0.85f);
            float twist = Vector3.Cross(lever, local).y;
            Vector3 kick = new Vector3(local.z, twist * 1.6f, -local.x);
            kick.x += (lever.y + .12f) * local.z * .54f;
            kick.z -= lever.y * local.x * .58f;
            _recoil.Speed = Vector3.ClampMagnitude(_recoil.Speed + kick * (weight * 640f), 850f);
        }

        void Absorb(float dt)
        {
            Vector3 angles = _recoil.Fade(16f, dt);
            if (angles.sqrMagnitude < 0.0001f) return;
            _stand.CopyFrom(_pose);
            _pose.Hips.y -= angles.magnitude * 0.0024f;
            for (int i = 1; i <= HeadIndex; i++)
            {
                float bend = i <= ChestIndex ? i / (float)ChestIndex : 1f - (i - ChestIndex) * 0.09f;
                _pose.Turn[i] = Quaternion.Euler(angles * bend) * _pose.Turn[i];
            }
            // Move the hands with the ribcage, then let the usual grip and foot solvers pin the extremities.
            Rebase(_stand, 1f);
        }

        // ---- Choosing the movement -----------------------------------------------------------------------------

        /// <summary>Moves the clocks on and picks a clip when the fighter starts something new. True on the frame it changes.</summary>
        bool Choose(float dt, out float fade)
        {
            var action = _hero.CurrentAction;
            bool moving = action == HeroActionState.Idle || action == HeroActionState.Run || action == HeroActionState.Block || action == HeroActionState.Heal;
            bool fresh = _hero.ActionSerial != _serial || action != _action;
            _clock += dt;
            _phaseClock = _hero.Phase == _phase ? _phaseClock + dt : 0f;
            var from = _action;
            _action = action; _phase = _hero.Phase; _serial = _hero.ActionSerial;

            // Steps follow the ground actually covered
            Vector3 pace = moving || _hero.Attacking ? _hero.LocalStride : Vector3.zero;
            _pace = Vector3.Lerp(_pace, pace, 1f - Mathf.Exp(-dt * 14f));

            fade = 0.22f;
            string id = _hero.Weapon.MotionId, key;
            if (_hero.Attacking)
            {
                key = _hero.CurrentMove != null ? _hero.CurrentMove.Clip : id + "_over";
                bool falling = _clip != null && _key == key && _hero.CurrentMove != null && _hero.CurrentMove.Falling; // the slam goes on from the raised blade
                if (!fresh || falling) return false;
                fade = Mathf.Clamp(_hero.ActionSeconds * 0.80f, 0.095f, 0.26f);
                return Play(key);
            }
            switch (action)
            {
                case HeroActionState.Roll: key = "roll"; fade = 0.12f; break;
                case HeroActionState.Step: key = fresh ? Dodge() : _key; fade = 0.10f; break;
                case HeroActionState.Hurt: key = "hurt"; fade = 0.09f; break;
                case HeroActionState.Stagger: key = "stagger"; fade = 0.25f; break;
                case HeroActionState.Down: key = "down"; fade = 0.14f; break;
                case HeroActionState.Heal: key = "drink"; fade = 0.25f; break;
                case HeroActionState.Jump: key = "jump"; fade = 0.12f; break;
                default:
                    if (from == HeroActionState.Jump && fresh) _landing = 0.45f;
                    _landing -= dt;
                    if (_landing > 0f && _pace.magnitude < 1.2f && action != HeroActionState.Block) { key = "jump"; break; } // the knees take the landing
                    _landing = 0f;
                    key = action == HeroActionState.Block ? "guard_" + id : _hero.WeaponDrawn ? "ready_" + id : "idle";
                    fade = action == HeroActionState.Block ? 0.12f : _hero.WeaponDrawn ? 0.22f + 0.10f * _hero.Weapon.Heft * _hero.Weapon.Length / 1.4f : 0.50f; // a heavy blade takes longer to bring back
                    fresh = false;
                    break;
            }
            if (key == _key && !(fresh && action != HeroActionState.Stagger && action != HeroActionState.Down)) return false;
            return Play(key);
        }

        bool Play(string key)
        {
            _key = key;
            _clip = MotionLibrary.Pick(key);
            _clock = _phaseClock = 0f;
            return true;
        }

        string Dodge()
        {
            Vector3 way = _hero.LocalDrive;
            if (Mathf.Abs(way.x) > Mathf.Abs(way.z)) return way.x < 0f ? "dodge_left" : "dodge_right";
            return way.z < 0f ? "dodge_back" : "dodge_forward";
        }

        /// <summary>Where in the clip the controller's own timing puts the body.</summary>
        float ClipTime()
        {
            float done = _hero.ActionSeconds > 0f ? Mathf.Clamp01(_clock / _hero.ActionSeconds) : 1f;
            if (_hero.Attacking)
            {
                if (_hero.CurrentMove == null) return Mathf.Lerp(_clip.Start * 0.6f, _clip.Start, _clock / 0.14f); // hanging at the top of a plunge
                switch (_hero.Phase)
                {
                    case StrikePhase.Windup: return Mathf.Lerp(Mathf.Max(0f, _clip.Start - _hero.ActionSeconds * 1.3f), _clip.Start, _hero.PhaseProgress);
                    case StrikePhase.Swing:
                        float t = _hero.PhaseProgress;
                        // Shorten the held pose baked into the start of each swing and ease into follow-through.
                        float sweep = t + 0.36f * t * (1f - t);
                        return Mathf.Lerp(_clip.Start, _clip.End, sweep);
                    default: return _clip.End + _phaseClock;
                }
            }
            switch (_action)
            {
                case HeroActionState.Roll: case HeroActionState.Step: return Mathf.Lerp(_clip.Start, _clip.End, done);
                case HeroActionState.Hurt: return _clip.Start + _clock * 1.2f;
                case HeroActionState.Heal: return done * _clip.Length;
                case HeroActionState.Jump: return Mathf.Lerp(_clip.Start, _clip.End, _hero.AirProgress);
                case HeroActionState.Down: return _clip.Start + _clock * 1.15f;
                default: return _key == "jump" ? _clip.End + (0.45f - _landing) : _clock;
            }
        }

        // ---- Building the pose ---------------------------------------------------------------------------------

        void Evaluate()
        {
            _clip.Sample(ClipTime(), _pose);
            if (_clip.Loop || _action == HeroActionState.Heal || _hero.Attacking) Steps();
            if (_clip.Weapons == 0) CarryWeapon();
            if (_key == "gs_thrust" && _phase != StrikePhase.Windup)
            {
                // Lower the high point of the greatsword to chest height as the arms extend.
                float w = _phase == StrikePhase.Swing ? Mathf.SmoothStep(0f, 1f, _hero.PhaseProgress / 0.62f)
                    : 1f - Mathf.SmoothStep(0f, 1f, _phaseClock / 0.28f);
                Vector3 grip = Grip(_pose, 0);
                Vector3 axis = _pose.HiltTurn[0] * Vector3.up;
                Vector3 aimed = Vector3.Lerp(axis, (new Vector3(0f, 1.38f, 3.1f) - grip).normalized, 0.82f * w);
                _pose.HiltTurn[0] = Quaternion.FromToRotation(axis, aimed) * _pose.HiltTurn[0];
                _pose.HiltAt[0] += grip - Grip(_pose, 0);
            }
        }

        /// <summary>Lays walking, running, strafing and backing off over the way the fighter stands, mixed by direction and speed.</summary>
        void Steps()
        {
            float speed = _pace.magnitude;
            if (speed < 0.08f || _action == HeroActionState.Stagger) return;
            Vector3 way = _pace / speed;
            float ahead = way.z > 0f ? way.z * way.z : 0f, back = way.z < 0f ? way.z * way.z : 0f, left = way.x < 0f ? way.x * way.x : 0f, right = way.x > 0f ? way.x * way.x : 0f;
            float run = Mathf.InverseLerp(StepsWalk, StepsRun, speed), sum = 0f, own = 0f, cycle = 0f;
            void Add(string name, float w)
            {
                if (w < 0.01f) return;
                var clip = MotionLibrary.Pick(name);
                clip.Sample(_stepPhase * clip.Length, _step);
                sum += w; own += w * clip.Speed; cycle += w * clip.Length;
                if (sum - w <= 0f) _gait.CopyFrom(_step); else _gait.Blend(_step, w / sum);
            }
            Add("walk", ahead * (1f - run)); Add("run", ahead * run); Add("walk_back", back); Add("strafe_left", left); Add("strafe_right", right);
            float pace = speed / own, size = Mathf.Clamp01(Mathf.Sqrt(pace)); // slower means shorter steps as well as fewer
            _stepPhase = Mathf.Repeat(_stepPhase + Time.deltaTime * pace / size / cycle, 1f);

            if (_hero.Attacking)
            {
                // Keep the authored cut above the waist while stepping in the input direction.
                BlendLegs(_gait, size);
                return;
            }
            _stand.CopyFrom(_pose);
            _pose.Blend(_gait, size);
            if (_clip.Weapons > 0) Rebase(_stand, 1f);
        }

        void BlendLegs(MotionPose gait, float size)
        {
            _pose.Planted = Vector2.Lerp(_pose.Planted, gait.Planted, size);
            _pose.Hips.y = Mathf.Lerp(_pose.Hips.y, gait.Hips.y, size * 0.55f);
            for (int i = 0; i < 4; i++)
            {
                int leftLeg = LeftLegFirst + i, rightLeg = RightArmFirst + 4 + i;
                _pose.Turn[leftLeg] = Quaternion.Slerp(_pose.Turn[leftLeg], gait.Turn[leftLeg], size);
                _pose.Turn[rightLeg] = Quaternion.Slerp(_pose.Turn[rightLeg], gait.Turn[rightLeg], size);
            }
        }

        /// <summary>Keeps arms and weapon as the other clip holds them, but on this body's chest.</summary>
        void Rebase(MotionPose holder, float weight)
        {
            Quaternion moved = _pose.Turn[ChestIndex] * Quaternion.Inverse(holder.Turn[ChestIndex]);
            Vector3 from = Reach(holder), to = Reach(_pose);
            for (int i = 0; i < 4; i++)
            {
                _pose.Turn[LeftArmFirst + i] = Quaternion.Slerp(_pose.Turn[LeftArmFirst + i], moved * holder.Turn[LeftArmFirst + i], weight);
                _pose.Turn[RightArmFirst + i] = Quaternion.Slerp(_pose.Turn[RightArmFirst + i], moved * holder.Turn[RightArmFirst + i], weight);
            }
            for (int k = 0; k < 2; k++)
            {
                _pose.HiltAt[k] = to + moved * (holder.HiltAt[k] - from);
                _pose.HiltTurn[k] = moved * holder.HiltTurn[k];
            }
        }

        /// <summary>Where a pose puts the chest.</summary>
        Vector3 Reach(MotionPose p)
        {
            Vector3 at = p.Hips;
            for (int i = 1; i <= ChestIndex; i++) at += p.Turn[i - 1] * (_posed[i].Home - _posed[i - 1].Home);
            return at;
        }

        /// <summary>The weapon during movements that were not made with one: held as in the ready stance, on the back or hip, or let fall.</summary>
        void CarryWeapon()
        {
            if (_action == HeroActionState.Down)
            {
                for (int k = 0; k < 2; k++)
                {
                    var hand = _posed[(k == 0 ? RightArmFirst : LeftArmFirst) + 3];
                    float side = k == 0 ? 1f : -1f;
                    _pose.HiltAt[k] = Vector3.Lerp(_pose.Hips, Fist(k == 0 ? _armR : _armL, _pose, k), 1f);
                    _pose.HiltAt[k].y = Mathf.Max(0.05f, _pose.HiltAt[k].y);
                    Vector3 lie = Quaternion.Euler(0f, side * 35f, 0f) * Vector3.back;
                    lie.y = -Mathf.Clamp(_pose.HiltAt[k].y - 0.05f, 0f, 1f) / Mathf.Max(0.5f, _hero.Weapon.Length);
                    _pose.HiltTurn[k] = Quaternion.LookRotation(Vector3.Cross(lie, Vector3.up), lie);
                }
                return;
            }
            if (_hero.WeaponDrawn)
            {
                MotionLibrary.Pick("ready_" + _hero.Weapon.MotionId).Sample(Time.time, _stand);
                Quaternion l0 = _pose.Turn[LeftArmFirst], l1 = _pose.Turn[LeftArmFirst + 1], l2 = _pose.Turn[LeftArmFirst + 2], l3 = _pose.Turn[LeftArmFirst + 3];
                Rebase(_stand, 1f);
                if (LeftFree) { _pose.Turn[LeftArmFirst] = l0; _pose.Turn[LeftArmFirst + 1] = l1; _pose.Turn[LeftArmFirst + 2] = l2; _pose.Turn[LeftArmFirst + 3] = l3; }
                return;
            }
            var rest = _hero.Weapon.Rest;
            bool onBack = rest.Pos.y > 1.1f;
            Quaternion turn = _pose.Turn[onBack ? ChestIndex : 0];
            Vector3 at = onBack ? Reach(_pose) : _pose.Hips, home = onBack ? _chest.Home : _hips.Home;
            for (int k = 0; k < 2; k++)
            {
                Vector3 p = rest.Pos, e = rest.Rot;
                if (k == 1) { p.x = -p.x; e.y = -e.y; e.z = -e.z; }
                _pose.HiltAt[k] = at + turn * (p - home);
                _pose.HiltTurn[k] = turn * Quaternion.Euler(e);
            }
        }

        /// <summary>A drink, a roll or a fall takes the left hand off a two-handed weapon.</summary>
        bool LeftFree => _action == HeroActionState.Heal || _action == HeroActionState.Down || (_action == HeroActionState.Roll && !_hero.Weapon.Dual);

        Vector3 Fist(Arm arm, MotionPose p, int k)
        {
            int first = k == 0 ? RightArmFirst : LeftArmFirst;
            Vector3 at = Reach(p) + p.Turn[ChestIndex] * (_posed[first].Home - _chest.Home);
            for (int i = 1; i < 4; i++) at += p.Turn[first + i - 1] * (_posed[first + i].Home - _posed[first + i - 1].Home);
            return at + p.Turn[first + 3] * arm.Grip;
        }

        // ---- From one movement into the next -------------------------------------------------------------------

        static Vector3 Log(Quaternion q)
        {
            if (q.w < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
            Vector3 v = new Vector3(q.x, q.y, q.z);
            float s = v.magnitude;
            return s < 1e-5f ? v * 2f : v * (2f * Mathf.Atan2(s, q.w) / s);
        }

        static Quaternion Exp(Vector3 v)
        {
            float a = v.magnitude;
            return a < 1e-5f ? Quaternion.identity : Quaternion.AngleAxis(a * Mathf.Rad2Deg, v / a);
        }

        static Carry Difference(Quaternion last, Quaternion before, Quaternion next, float dt) =>
            new Carry { Value = Log(last * Quaternion.Inverse(next)), Speed = Vector3.ClampMagnitude(Log(last * Quaternion.Inverse(before)) / dt, 12f) * 0.5f };

        /// <summary>The middle of the two fists: a weapon turns about the hands, not about its guard.</summary>
        Vector3 Grip(MotionPose p, int k) => p.HiltAt[k] + p.HiltTurn[k] * new Vector3(0f, (_hero.Weapon.GripRight + _hero.Weapon.GripLeft) * 0.5f, 0f);

        void CarryOver(bool changed, float fade, float dt)
        {
            if (changed && _started)
            {
                _fade = 4.2f / fade;
                for (int i = 0; i < _posed.Length; i++) _turnCarry[i] = Difference(_last.Turn[i], _before.Turn[i], _pose.Turn[i], _lastDt);
                _hipsCarry = new Carry { Value = _last.Hips - _pose.Hips, Speed = Vector3.ClampMagnitude((_last.Hips - _before.Hips) / _lastDt, 3f) * 0.5f };
                for (int k = 0; k < 2; k++)
                {
                    _hiltTurnCarry[k] = Difference(_last.HiltTurn[k], _before.HiltTurn[k], _pose.HiltTurn[k], _lastDt);
                    _hiltCarry[k] = new Carry { Value = Grip(_last, k) - Grip(_pose, k), Speed = Vector3.zero };
                }
            }
            for (int i = 0; i < _posed.Length; i++) _pose.Turn[i] = Exp(_turnCarry[i].Fade(_fade, dt)) * _pose.Turn[i];
            _pose.Hips += _hipsCarry.Fade(_fade, dt);
            for (int k = 0; k < 2; k++)
            {
                Vector3 grip = Grip(_pose, k) + _hiltCarry[k].Fade(_fade, dt);
                _pose.HiltTurn[k] = Exp(_hiltTurnCarry[k].Fade(_fade, dt)) * _pose.HiltTurn[k];
                _pose.HiltAt[k] += grip - Grip(_pose, k);
            }
            _before.CopyFrom(_started ? _last : _pose);
            _last.CopyFrom(_pose);
            _lastDt = dt;
            _started = true;
        }

        // ---- Skeleton ------------------------------------------------------------------------------------------

        void Set(Bone b, Quaternion turn)
        {
            b.Turn = turn;
            if (b.Parent != null) b.At = b.Parent.At + b.Parent.Turn * (b.Home - b.Parent.Home);
            b.T.rotation = _root.rotation * turn * b.Rest;
        }

        /// <summary>A fighter keeps the eyes up and on the opponent however the body bends under the blow.</summary>
        void Watch(float dt)
        {
            bool blind = _action == HeroActionState.Roll || _action == HeroActionState.Down || _action == HeroActionState.Stagger || _action == HeroActionState.Heal || _action == HeroActionState.Hurt;
            _watch = Mathf.MoveTowards(_watch, blind ? 0f : _hero.WeaponDrawn ? 0.70f : 0.35f, dt * 4f);
            Vector3 eyes = _pose.Turn[HeadIndex] * Vector3.forward;
            Quaternion lift = Quaternion.RotateTowards(Quaternion.identity, Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(eyes, Vector3.forward), _watch), 42f);
            for (int i = ChestIndex + 1; i <= HeadIndex; i++) _pose.Turn[i] = Quaternion.Slerp(Quaternion.identity, lift, (i - ChestIndex) / 3f) * _pose.Turn[i];
        }

        void Apply()
        {
            _hips.At = _pose.Hips;
            _hips.T.position = _root.TransformPoint(_hips.At);
            for (int i = 0; i < _posed.Length; i++) Set(_posed[i], _pose.Turn[i]);
        }

        /// <summary>Bends two bones so the third reaches a point, keeping the elbow or knee on the side the clip had it. Returns what is out of reach.</summary>
        float Bend(Bone upper, Bone lower, Bone end, float a, float b, Vector3 goal)
        {
            Vector3 root = upper.At, oldUp = lower.At - root, oldLow = end.At - lower.At, oldReach = end.At - root, reach = goal - root;
            float want = reach.magnitude, d = Mathf.Clamp(want, Mathf.Abs(a - b) + 0.03f, a + b - 0.002f);
            Vector3 dir = reach / Mathf.Max(want, 1e-4f);
            Vector3 pole = Quaternion.FromToRotation(oldReach, reach) * Vector3.ProjectOnPlane(oldUp, oldReach.normalized);
            pole = Vector3.ProjectOnPlane(pole, dir).normalized;
            if (pole.sqrMagnitude < 0.5f) pole = Vector3.ProjectOnPlane(upper.Turn * Vector3.forward, dir).normalized;
            float along = (a * a - b * b + d * d) / (2f * d);
            Vector3 joint = dir * along + pole * Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
            Quaternion end0 = end.Turn;
            Quaternion lowTurn = Quaternion.FromToRotation(oldLow, dir * d - joint) * lower.Turn;
            Set(upper, Quaternion.FromToRotation(oldUp, joint) * upper.Turn);
            Set(lower, lowTurn);
            Set(end, end0);
            return Mathf.Max(0f, want - (a + b - 0.002f));
        }

        // ---- Feet ----------------------------------------------------------------------------------------------

        void Feet(float dt)
        {
            bool stands = (_hero is PlayerController3D player && player.Channeling) || !(_hero is Duelist3D foe && foe.Captured != null) && _hero.IsGrounded && _action != HeroActionState.Roll && _action != HeroActionState.Down && _action != HeroActionState.Jump;
            float hold = stands ? 1f - Mathf.InverseLerp(1.9f, 2.6f, _pace.magnitude) : 0f; // at a run a foot touches too briefly to be pinned: grabbing and letting go would jolt the leg
            // Stopped in mid-stride: bring the feet back under him, one at a time
            bool rests = stands && _pace.magnitude < 0.15f && (_action == HeroActionState.Idle || _action == HeroActionState.Block);
            _still = rests ? _still + dt : 0f;
            if (_still > 0.18f && _legL.Stepping <= 0f && _legR.Stepping <= 0f)
            {
                var far = _legL.Shift.sqrMagnitude > _legR.Shift.sqrMagnitude ? _legL : _legR;
                if (far.Shift.magnitude > 0.07f) { far.Stepping = 1f; far.StepFrom = far.Shift; }
            }
            Foot(_legL, _pose.Planted.x * hold, stands, dt);
            Foot(_legR, _pose.Planted.y * hold, stands, dt);
        }

        /// <summary>A standing foot stays where it is in the world while the body moves over it, until the clip lifts it or the leg is pulled away.</summary>
        void Foot(Leg leg, float planted, bool stands, float dt)
        {
            Vector3 clip = _root.TransformPoint(leg.Foot.At);
            float lift = 0f;
            if (leg.Stepping > 0f && _still > 0f)
            {
                leg.Stepping -= dt / 0.30f;
                float t = Mathf.Clamp01(1f - leg.Stepping);
                leg.Shift = leg.StepFrom * (1f - Mathf.SmoothStep(0f, 1f, t));
                lift = Mathf.Sin(t * Mathf.PI) * Mathf.Min(0.06f, leg.StepFrom.magnitude * 0.35f);
                leg.Lock = clip + leg.Shift;
                leg.Locked = true;
            }
            else if (planted > 0.5f)
            {
                if (!leg.Locked) { leg.Locked = true; leg.Lock = clip + leg.Shift; }
                Vector3 pull = leg.Lock - clip;
                pull.y = 0f;
                if (pull.magnitude > 0.26f) leg.Locked = false; else leg.Shift = pull;
            }
            else leg.Locked = false;
            if (_still <= 0f) leg.Stepping = 0f;
            if (!leg.Locked) leg.Shift *= Mathf.Exp(-dt * 11f);

            Vector3 goal = leg.Foot.At + _root.InverseTransformVector(leg.Shift) + Vector3.up * lift;
            if (stands)
            {
                float sole = Mathf.Min(leg.Foot.At.y - leg.Foot.Home.y, (leg.Foot.At + leg.Foot.Turn * (leg.Toe.Home - leg.Foot.Home)).y - leg.Toe.Home.y);
                if (sole < 0f) goal.y -= sole;
            }
            if ((goal - leg.Foot.At).sqrMagnitude < 1e-6f) return;
            Quaternion toe = leg.Toe.Turn;
            Bend(leg.Thigh, leg.Shin, leg.Foot, leg.ThighLength, leg.ShinLength, goal);
            Set(leg.Toe, toe);
        }

        // ---- Hands ---------------------------------------------------------------------------------------------

        // Close the last gap at a deflection, then blend out of the caught pose during recoil.
        internal void CatchBlade(Vector3 meeting)
        {
            Vector3 local = _root.InverseTransformPoint(meeting);
            int k = _hero.Weapon.Dual && local.x < 0f ? 1 : 0;
            Vector3 grip = Grip(_pose, k);
            Vector3 axis = (local - grip).normalized;
            if (axis.sqrMagnitude < 0.5f) return;
            _pose.HiltTurn[k] = Quaternion.FromToRotation(_pose.HiltTurn[k] * Vector3.up, axis) * _pose.HiltTurn[k];
            _pose.HiltAt[k] += grip - Grip(_pose, k);
            Hands(0f);
            _last.CopyFrom(_pose);
            _catching = true;
        }

        bool _catching;

        void Hands(float dt)
        {
            var weapon = _hero.Weapon;
            if (_hero.WeaponDrawn && _action != HeroActionState.Down && _action != HeroActionState.Roll)
                for (int k = 0; k < (weapon.Dual ? 2 : 1); k++) Clear(weapon, ref _pose.HiltAt[k], ref _pose.HiltTurn[k]);
            _sword.SetLocalPositionAndRotation(_pose.HiltAt[0], _pose.HiltTurn[0]);
            if (weapon.Dual) _hero.OffhandPivot.SetLocalPositionAndRotation(_pose.HiltAt[1], _pose.HiltTurn[1]);
            float rate = dt * (_steering || _hero.Attacking || _action == HeroActionState.Block ? 14f : 6f);
            _armR.Hold = Mathf.MoveTowards(_armR.Hold, _hero.WeaponDrawn ? 1f : 0f, rate);
            _armL.Hold = Mathf.MoveTowards(_armL.Hold, _hero.WeaponDrawn && (weapon.Dual || !LeftFree) ? 1f : 0f, rate);
            int left = weapon.Dual ? 1 : 0;
            GripErrorLeft = Close(_armL, _pose.HiltAt[left], _pose.HiltTurn[left] * Vector3.up, weapon.GripLeft, weapon.GripRight);
            GripErrorRight = Close(_armR, _pose.HiltAt[0], _pose.HiltTurn[0] * Vector3.up, weapon.GripRight, weapon.GripRight);
        }

        /// <summary>Clips never run a weapon through the body, but the way from one clip into the next can: slide or tilt it round the trunk and head.</summary>
        void Clear(Weapon weapon, ref Vector3 at, ref Quaternion turn)
        {
            float grip = (weapon.GripRight + weapon.GripLeft) * 0.5f;
            for (int pass = 0; pass < 6; pass++)
            {
                Vector3 up = turn * Vector3.up, a = at - up * weapon.Butt, b = at + up * weapon.Length, push = Vector3.zero;
                float deepest = 0f, where = 0f;
                for (int i = 0; i < 3; i++)
                {
                    Body(i, out Vector3 p, out Vector3 q, out float r);
                    Nearest(a, b, p, q, out Vector3 onShaft, out Vector3 onBody);
                    Vector3 gap = onShaft - onBody;
                    float d = gap.magnitude, deep = r - d;
                    if (deep <= deepest) continue;
                    deepest = deep;
                    Vector3 front = _chest.Turn * Vector3.forward;
                    push = Vector3.ProjectOnPlane(gap + front * (0.35f * Mathf.Max(0f, 0.06f - d)), up).normalized * deep; // from dead centre, out through the front
                    where = Vector3.Dot(onShaft - at, up) - grip;
                }
                if (deepest < 0.002f) return;
                float tilt = Mathf.Clamp(Mathf.Abs(where) / 0.9f, 0f, 0.8f); // near the hands it slides, far along the blade it tilts
                Vector3 hands = at + up * grip + push * (1f - tilt);
                if (tilt > 0.1f) turn = Quaternion.FromToRotation(up, up + push * (tilt / where)) * turn;
                at = hands - turn * Vector3.up * grip;
            }
        }

        /// <summary>Trunk (two capsules side by side) and head, a little inside the skin the clips were cleared against.</summary>
        void Body(int i, out Vector3 p, out Vector3 q, out float r)
        {
            if (i == 2) { var head = _posed[HeadIndex]; p = head.At; q = head.At + head.Turn * new Vector3(0f, 0.10f, 0.02f); r = 0.125f; return; }
            float x = i == 0 ? -0.055f : 0.055f;
            p = _hips.At + _hips.Turn * new Vector3(x, 0f, 0f); q = _chest.At + _chest.Turn * new Vector3(x, 0.14f, 0.01f); r = 0.142f;
        }

        // Use the final IK positions, including raised elbows and an extended lead leg.
        // A counter or block checks the sword before the exposed arms.
        internal bool TouchesBody(Vector3 edge, Vector3 tip, bool cover, out Vector3 at)
        {
            bool Hit(Bone a, Bone b, float radius, out Vector3 point) =>
                BladeSweep.Contact(edge, tip, a.T.position, b.T.position, radius, out point);
            var head = _posed[HeadIndex];
            if (Hit(_hips, _chest, .32f, out at) || Hit(_chest, head, .215f, out at)) return true;
            if (!cover && (Hit(_armL.Upper, _armL.Fore, .14f, out at) || Hit(_armR.Upper, _armR.Fore, .14f, out at)
                || Hit(_armL.Fore, _armL.Hand, .105f, out at) || Hit(_armR.Fore, _armR.Hand, .105f, out at))) return true;
            return Hit(_legL.Thigh, _legL.Shin, .17f, out at) || Hit(_legR.Thigh, _legR.Shin, .17f, out at)
                || Hit(_legL.Shin, _legL.Foot, .115f, out at) || Hit(_legR.Shin, _legR.Foot, .115f, out at);
        }

        internal static void Nearest(Vector3 a, Vector3 b, Vector3 p, Vector3 q, out Vector3 onAB, out Vector3 onPQ)
        {
            Vector3 u = b - a, v = q - p, w = a - p;
            float uu = Vector3.Dot(u, u), vv = Vector3.Dot(v, v), uv = Vector3.Dot(u, v), uw = Vector3.Dot(u, w), vw = Vector3.Dot(v, w), den = uu * vv - uv * uv;
            float s = den > 1e-6f ? Mathf.Clamp01((uv * vw - vv * uw) / den) : 0f, t = Mathf.Clamp01((uv * s + vw) / Mathf.Max(vv, 1e-6f));
            s = Mathf.Clamp01((uv * t - uw) / Mathf.Max(uu, 1e-6f));
            onAB = a + u * s; onPQ = p + v * t;
        }

        /// <summary>Turns the elbow round the arm until the forearm is out of the trunk.</summary>
        void ElbowOut(Arm arm)
        {
            Vector3 deep = Vector3.zero;
            for (int i = 0; i < 2; i++)
            {
                Body(i, out Vector3 p, out Vector3 q, out float r);
                Nearest(arm.Fore.At, arm.Hand.At, p, q, out Vector3 on, out Vector3 body);
                Vector3 gap = on - body;
                float d = r + 0.03f - gap.magnitude;
                if (d > deep.magnitude) deep = gap.normalized * d;
            }
            if (deep == Vector3.zero) return;
            Vector3 reach = (arm.Hand.At - arm.Upper.At).normalized, out_ = Vector3.ProjectOnPlane(arm.Fore.At - arm.Upper.At, reach);
            if (out_.magnitude < 0.03f) return;
            float turn = Vector3.SignedAngle(out_, out_ + Vector3.ProjectOnPlane(deep, reach) * 2f, reach);
            Quaternion swing = Quaternion.AngleAxis(Mathf.Clamp(turn, -50f, 50f), reach), hand = arm.Hand.Turn, fore = swing * arm.Fore.Turn;
            Set(arm.Upper, swing * arm.Upper.Turn);
            Set(arm.Fore, fore);
            Set(arm.Hand, hand);
        }

        /// <summary>Closes the last few centimetres between a generated hand and the hilt, and wraps the fingers round it.</summary>
        float Close(Arm arm, Vector3 hilt, Vector3 up, float height, float near)
        {
            float hold = Mathf.SmoothStep(0f, 1f, arm.Hold), error = 0f;
            Quaternion hand = arm.Hand.Turn;
            if (hold > 0f)
            {
                // Fingers keep the direction the clip gave them, turned square to the hilt; a hilt nearly along the forearm runs across the palm
                Vector3 along = hand * (arm.Palm * Vector3.forward);
                float lean = Mathf.Clamp(Vector3.Dot(along, up), -1f, 1f), slant = Mathf.Clamp(Mathf.Asin(lean), -0.73f, 0.73f);
                Vector3 flat = Vector3.ProjectOnPlane(along, up);
                flat = flat.sqrMagnitude > 0.01f ? flat.normalized : Vector3.ProjectOnPlane(arm.Fore.Turn * Vector3.forward, up).normalized;
                Quaternion closed = Quaternion.LookRotation(Mathf.Cos(slant) * flat + Mathf.Sin(slant) * up, Mathf.Cos(slant) * up - Mathf.Sin(slant) * flat) * Quaternion.Inverse(arm.Palm);
                float limit = arm.UpperLength + arm.ForeLength - 0.004f;

                // Out of reach: the shoulder comes forward first, then the hand slides along the shaft toward the other one
                Vector3 wrist = hilt + up * height - closed * arm.Grip, socket = arm.Upper.At - arm.Shoulder.At;
                float missing = (wrist - arm.Upper.At).magnitude - limit;
                if (missing > 0f)
                {
                    Quaternion u = arm.Upper.Turn, f = arm.Fore.Turn;
                    Set(arm.Shoulder, Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(socket, wrist - arm.Shoulder.At), Mathf.Min(24f, missing * 420f) * hold) * arm.Shoulder.Turn);
                    Set(arm.Upper, u); Set(arm.Fore, f); Set(arm.Hand, hand);
                    for (int i = 1; i <= 6 && (wrist - arm.Upper.At).magnitude > limit; i++) wrist = hilt + up * Mathf.Lerp(height, near, i / 9f) - closed * arm.Grip;
                }
                error = Bend(arm.Upper, arm.Fore, arm.Hand, arm.UpperLength, arm.ForeLength, Vector3.Lerp(arm.Hand.At, wrist, hold));
                ElbowOut(arm);
                hand = Quaternion.Slerp(hand, closed, hold);

                // The forearm shares the wrist's roll
                Quaternion local = Quaternion.Inverse(arm.Fore.Turn) * hand;
                Vector3 axis = (arm.Hand.Home - arm.Fore.Home).normalized;
                float twist = Mathf.DeltaAngle(0f, 2f * Mathf.Atan2(Vector3.Dot(new Vector3(local.x, local.y, local.z), axis), local.w) * Mathf.Rad2Deg);
                Set(arm.Fore, arm.Fore.Turn * Quaternion.AngleAxis(Mathf.Clamp(twist, -120f, 120f) * 0.5f, axis));
                Set(arm.Hand, hand);
            }
            float close = Mathf.Max(hold, _action == HeroActionState.Heal || _action == HeroActionState.Roll ? 0.6f : 0.20f);
            foreach (var finger in arm.Fingers)
                for (int i = 0; i < finger.Joints.Length; i++)
                    Set(finger.Joints[i], hand * Quaternion.AngleAxis(finger.Curl[i] * close, finger.Axis));
            return hold > 0.99f ? error : 0f;
        }
    }
}
