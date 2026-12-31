using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Emberstep
{
    /// <summary>
    /// Makes townsfolk flinch, back away, guard or run when the hero swings a sword nearby, then return
    /// calmly to their exact place and facing once danger passes. Keeps TownLife enabled, respects TownPaths
    /// walkability, handles TownCurfew deactivation cleanly, and allocates nothing while running.
    /// </summary>
    public class VillagerReactions : MonoBehaviour
    {
        public static VillagerReactions Instance { get; private set; }

        const int JointCount = MotionLibrary.JointCount;
        const int MaxBreadcrumbs = 8;
        const int Chest = 3, LeftArm = 8, LeftFore = 9, LeftHand = 10, RightArm = 16, RightFore = 17, RightHand = 18;
        const float FarPoseDistSq = 18f * 18f;
        const float FlinchDist = 2.5f;
        const float BackOffDist = 6.0f;
        const float NoticeDist = 11.0f;
        const float FearWindow = 4.5f;

        enum Kind { Normal, Guard, Child, Elder, Porter }
        enum Phase { Delay, React, Hold, Return, BlendOut }

        sealed class Person
        {
            public Transform root;
            public GameObject go;
            public Townsfolk body;
            public TownLife.Walker walker;
            public TownLife.StationaryNpc stationary;
            public Kind kind;
            public bool upperBodyOnly;
            public bool holdsStaff;
            public MotionClip actClip;
            public float jitter;

            public Transform[] bones;
            public int[] parent;
            public Quaternion[] rest;
            public Quaternion[] toLocal;
            public Vector3[] homeBonePos;
            public Quaternion[] blendFromLocal;
            public Vector3 blendFromHips;
            public Vector3 shaftAxis;
            public float scaleY;

            // Active state
            public bool active;
            public int activeSlot;
            public Phase phase;
            public float delayTimer;
            public float phaseTimer;
            public float stateTime;
            public float fear;
            public float lastAlarmTime;
            public float targetRetreatDist;
            public bool wantsRun;
            public bool sharpFlinch;
            public Vector3 homePos;
            public Quaternion homeRot;
            public float savedWaitTimer;
            public Vector3 alarmOrigin;
            public Vector3 fleeDir;
            public float stride;
            public float clipTime;
            public float blendWeight;
            public Vector3[] crumbs;
            public int crumbCount;
            public Vector3 lastCrumb;
        }

        static readonly Dictionary<string, int> JointOrder = new Dictionary<string, int>(JointCount);
        static readonly float[] SlideAngles = { 0f, 35f, -35f, 70f, -70f, 105f, -105f };

        Person[] _people = System.Array.Empty<Person>();
        Person[] _active = System.Array.Empty<Person>();
        int _activeCount;

        MotionClip _walkBackClip;
        MotionClip _runClip;
        MotionClip _staggerClip;
        MotionClip _hurtClip;
        MotionClip _guardClip;
        MotionClip _townWalkClip;
        MotionClip _townLookClip;

        readonly MotionPose _poseA = new MotionPose();
        readonly MotionPose _poseB = new MotionPose();
        bool _ready;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Instance = null;
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            InitializeCatalog();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>Notifies nearby villagers that a sword was swung here.</summary>
        public void Alarm(Vector3 origin, Vector3 forward, float range, bool heavy)
        {
            if (!_ready) InitializeCatalog();
            if (!_ready || _people.Length == 0) return;

            Vector3 flatFwd = new Vector3(forward.x, 0f, forward.z);
            if (flatFwd.sqrMagnitude < 0.0001f) flatFwd = Vector3.forward;
            flatFwd.Normalize();

            float now = Time.time;
            float maxHear = heavy ? NoticeDist + 1.5f : NoticeDist;
            float maxHearSq = maxHear * maxHear;
            float bladeReach = Mathf.Max(1.0f, range) + 0.9f;

            for (int i = 0; i < _people.Length; i++)
            {
                Person p = _people[i];
                if (p == null || p.go == null || !p.go.activeInHierarchy) continue;

                Vector3 delta = p.root.position - origin;
                delta.y = 0f;
                float distSq = delta.sqrMagnitude;
                if (distSq > maxHearSq) continue;

                float dist = Mathf.Sqrt(distSq);
                Vector3 away = dist > 0.01f ? delta / dist : flatFwd;
                bool inFrontOfBlade = dist <= bladeReach && Vector3.Dot(away, flatFwd) >= 0.52f;

                bool repeated = p.active && (now - p.lastAlarmTime) <= FearWindow;
                p.lastAlarmTime = now;

                float addFear = heavy ? 0.52f : 0.34f;
                if (dist <= FlinchDist || inFrontOfBlade) addFear += 0.45f;
                else if (dist <= BackOffDist) addFear += 0.25f;
                else addFear *= 0.45f;

                p.fear = Mathf.Clamp01(repeated ? p.fear + addFear : addFear);
                p.alarmOrigin = origin;

                if (!p.active)
                {
                    BeginReaction(p, away, dist, inFrontOfBlade, heavy);
                }
                else
                {
                    EscalateReaction(p, away, dist, inFrontOfBlade, heavy);
                }
            }
        }

        /// <summary>Immediately returns every reacting villager to their original spot, facing and calm state.</summary>
        public void Calm()
        {
            for (int i = _activeCount - 1; i >= 0; i--)
            {
                RestorePerson(_active[i]);
            }
            _activeCount = 0;
        }

        void LateUpdate()
        {
            if (_activeCount == 0) return;

            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            if (dt <= 0f) return;

            Camera cam = Camera.main;
            Vector3 camPos = cam != null ? cam.transform.position : Vector3.zero;
            int frame = Time.frameCount;
            TownPaths paths = TownPaths.Instance;

            for (int i = _activeCount - 1; i >= 0; i--)
            {
                Person p = _active[i];
                if (p == null || p.go == null || !p.go.activeInHierarchy)
                {
                    // Curfew or something else deactivated this villager; reset them calmly so they reappear in place.
                    if (p != null) RemoveAndRestore(p, i);
                    continue;
                }

                // Keep TownLife's walker logic paused while we drive this person.
                if (p.walker != null)
                {
                    p.walker.waitTimer = 0.5f;
                    p.walker.pace = 0f;
                }

                bool finished = StepPerson(p, dt, paths);
                if (finished)
                {
                    RemoveAndRestore(p, i);
                    continue;
                }

                // Stagger bone pose evaluation for distant active villagers to stay well under 0.3 ms.
                bool far = cam != null && (p.root.position - camPos).sqrMagnitude > FarPoseDistSq;
                if (!far || ((frame + i) & 1) == 0)
                {
                    PosePerson(p);
                }
            }
        }

        void BeginReaction(Person p, Vector3 away, float dist, bool inFrontOfBlade, bool heavy)
        {
            p.active = true;
            p.homePos = p.root.position;
            p.homeRot = p.root.rotation;
            p.crumbCount = 1;
            p.crumbs[0] = p.homePos;
            p.lastCrumb = p.homePos;
            p.fleeDir = away;
            p.stride = p.jitter * 0.6f;
            p.clipTime = 0f;
            p.blendWeight = 0f;

            if (p.walker != null)
            {
                p.savedWaitTimer = p.walker.waitTimer;
                p.walker.waitTimer = 0.5f;
                p.walker.pace = 0f;
            }

            CaptureCurrentBones(p);
            if (p.body != null) p.body.enabled = false;

            // Ripple timing across the crowd so people never move on the exact same frame.
            float baseDelay = p.kind == Kind.Child ? 0.02f : p.kind == Kind.Elder ? 0.14f : p.kind == Kind.Guard ? 0.05f : 0.07f;
            p.delayTimer = baseDelay + dist * 0.020f + p.jitter * 0.075f;
            p.phase = Phase.Delay;

            ConfigureResponse(p, dist, inFrontOfBlade, heavy);

            p.activeSlot = _activeCount;
            _active[_activeCount++] = p;
        }

        void EscalateReaction(Person p, Vector3 away, float dist, bool inFrontOfBlade, bool heavy)
        {
            p.fleeDir = (p.fleeDir * 0.4f + away * 0.6f).normalized;
            ConfigureResponse(p, dist, inFrontOfBlade, heavy);
            if (p.phase == Phase.Return || p.phase == Phase.BlendOut || p.phase == Phase.Hold)
            {
                p.phase = Phase.React;
                p.clipTime = 0f;
                p.stateTime = 0f;
            }
        }

        void ConfigureResponse(Person p, float dist, bool inFrontOfBlade, bool heavy)
        {
            bool terrified = p.fear >= 0.72f;
            p.sharpFlinch = dist <= FlinchDist || inFrontOfBlade || (heavy && dist <= 3.6f);

            if (p.kind == Kind.Guard)
            {
                p.wantsRun = false;
                p.targetRetreatDist = 0f;
                p.phaseTimer = terrified ? 4.8f : 3.2f;
                return;
            }

            if (p.upperBodyOnly)
            {
                p.wantsRun = false;
                p.targetRetreatDist = 0f;
                p.phaseTimer = terrified ? 4.5f : p.sharpFlinch ? 3.1f : 2.1f;
                return;
            }

            if (p.kind == Kind.Child)
            {
                p.wantsRun = true;
                p.targetRetreatDist = terrified ? 8.0f : Mathf.Lerp(4.2f, 6.2f, p.jitter);
                p.phaseTimer = terrified ? 6.0f : 3.8f;
                return;
            }

            if (p.kind == Kind.Elder)
            {
                p.wantsRun = false;
                p.targetRetreatDist = terrified ? 3.4f : p.sharpFlinch ? 1.8f : 1.0f;
                p.phaseTimer = terrified ? 5.6f : 3.6f;
                return;
            }

            if (terrified)
            {
                p.wantsRun = true;
                p.targetRetreatDist = Mathf.Lerp(5.5f, 8.0f, p.jitter);
                p.phaseTimer = Mathf.Lerp(5.0f, 7.2f, p.jitter);
            }
            else if (p.sharpFlinch)
            {
                p.wantsRun = false;
                p.targetRetreatDist = Mathf.Lerp(1.2f, 2.2f, p.jitter);
                p.phaseTimer = Mathf.Lerp(2.4f, 3.6f, p.jitter);
            }
            else if (dist <= BackOffDist)
            {
                p.wantsRun = p.jitter > 0.62f;
                p.targetRetreatDist = p.wantsRun ? Mathf.Lerp(3.0f, 4.5f, p.jitter) : Mathf.Lerp(1.5f, 2.8f, p.jitter);
                p.phaseTimer = Mathf.Lerp(2.2f, 3.2f, p.jitter);
            }
            else
            {
                p.wantsRun = false;
                p.targetRetreatDist = Mathf.Lerp(0.3f, 0.7f, p.jitter);
                p.phaseTimer = Mathf.Lerp(1.4f, 2.3f, p.jitter);
            }
        }

        bool StepPerson(Person p, float dt, TownPaths paths)
        {
            p.blendWeight = Mathf.MoveTowards(p.blendWeight, p.phase == Phase.BlendOut ? 0f : 1f, dt * (p.phase == Phase.BlendOut ? 4.5f : 7.0f));
            p.clipTime += dt;

            if (p.phase == Phase.Delay)
            {
                p.delayTimer -= dt;
                if (p.delayTimer <= 0f)
                {
                    p.phase = Phase.React;
                    p.clipTime = 0f;
                    p.stateTime = 0f;
                }
                return false;
            }

            if (p.phase == Phase.React)
            {
                p.stateTime += dt;
                Vector3 toAlarm = p.alarmOrigin - p.root.position;
                toAlarm.y = 0f;
                Quaternion lookAlarm = toAlarm.sqrMagnitude > 0.01f ? Quaternion.LookRotation(toAlarm) : p.root.rotation;

                if (p.kind == Kind.Guard || p.upperBodyOnly)
                {
                    p.root.rotation = Quaternion.Slerp(p.root.rotation, lookAlarm, 1f - Mathf.Exp(-7f * dt));
                    p.phase = Phase.Hold;
                    p.stateTime = 0f;
                    return false;
                }

                float speed = p.wantsRun
                    ? (p.kind == Kind.Child ? 3.55f : 3.25f)
                    : (p.kind == Kind.Elder ? 1.15f : 1.75f);
                float maxReactTime = Mathf.Clamp(p.targetRetreatDist / Mathf.Max(0.8f, speed) + 1.0f, 1.2f, 3.8f);
                float moved = FlatDist(p.root.position, p.homePos);
                if (moved < p.targetRetreatDist - 0.15f && p.stateTime < maxReactTime)
                {
                    Vector3 moveDir = p.fleeDir;
                    Vector3 nextPos = StepWalkable(p.root.position, moveDir, speed * dt, paths, out Vector3 usedDir);
                    bool didMove = (nextPos - p.root.position).sqrMagnitude > 0.00001f;
                    p.root.position = nextPos;

                    if (p.wantsRun)
                    {
                        Quaternion faceFlee = usedDir.sqrMagnitude > 0.01f ? Quaternion.LookRotation(usedDir) : p.root.rotation;
                        p.root.rotation = Quaternion.Slerp(p.root.rotation, faceFlee, 1f - Mathf.Exp(-9f * dt));
                        p.stride = Mathf.Repeat(p.stride + dt * (speed / Mathf.Max(0.4f, _runClip.Speed * p.scaleY)) / _runClip.Length, 1f);
                    }
                    else
                    {
                        p.root.rotation = Quaternion.Slerp(p.root.rotation, lookAlarm, 1f - Mathf.Exp(-7f * dt));
                        p.stride = Mathf.Repeat(p.stride + dt * (speed / Mathf.Max(0.4f, _walkBackClip.Speed * p.scaleY)) / _walkBackClip.Length, 1f);
                    }

                    if (didMove && FlatDist(p.root.position, p.lastCrumb) >= 1.45f && p.crumbCount < MaxBreadcrumbs)
                    {
                        p.crumbs[p.crumbCount++] = p.root.position;
                        p.lastCrumb = p.root.position;
                    }

                    if (!didMove)
                    {
                        p.phase = Phase.Hold;
                        p.stateTime = 0f;
                    }
                }
                else
                {
                    p.phase = Phase.Hold;
                    p.stateTime = 0f;
                }
                return false;
            }

            if (p.phase == Phase.Hold)
            {
                Vector3 toAlarm = p.alarmOrigin - p.root.position;
                toAlarm.y = 0f;
                if (toAlarm.sqrMagnitude > 0.01f)
                {
                    p.root.rotation = Quaternion.Slerp(p.root.rotation, Quaternion.LookRotation(toAlarm), 1f - Mathf.Exp(-4.5f * dt));
                }

                p.phaseTimer -= dt;
                if (p.phaseTimer <= 0f)
                {
                    if (p.upperBodyOnly || p.kind == Kind.Guard || FlatDist(p.root.position, p.homePos) < 0.08f)
                    {
                        p.phase = Phase.BlendOut;
                        p.phaseTimer = 0.24f;
                        p.stateTime = 0f;
                    }
                    else
                    {
                        p.phase = Phase.Return;
                        p.stateTime = 0f;
                    }
                }
                return false;
            }

            if (p.phase == Phase.Return)
            {
                p.stateTime += dt;
                int targetIdx = p.crumbCount - 1;
                Vector3 target = targetIdx >= 0 ? p.crumbs[targetIdx] : p.homePos;
                Vector3 toTarget = target - p.root.position;
                toTarget.y = 0f;
                float dist = toTarget.magnitude;

                if (dist < 0.14f)
                {
                    if (p.crumbCount > 1)
                    {
                        p.crumbCount--;
                        return false;
                    }
                    p.root.position = p.homePos;
                    p.phase = Phase.BlendOut;
                    p.phaseTimer = 0.24f;
                    p.stateTime = 0f;
                    return false;
                }

                if (p.stateTime > 12f)
                {
                    p.root.position = Vector3.MoveTowards(p.root.position, p.homePos, dt * 2.5f);
                    if (FlatDist(p.root.position, p.homePos) < 0.14f)
                    {
                        p.root.position = p.homePos;
                        p.phase = Phase.BlendOut;
                        p.phaseTimer = 0.24f;
                        p.stateTime = 0f;
                    }
                    return false;
                }

                Vector3 dir = toTarget / dist;
                float walkSpeed = p.kind == Kind.Elder ? 1.05f : 1.45f;
                float step = Mathf.Min(dist, walkSpeed * dt);
                Vector3 nextPos = StepWalkable(p.root.position, dir, step, paths, out Vector3 usedDir);
                if ((nextPos - p.root.position).sqrMagnitude < 0.00001f)
                {
                    // Direct fallback toward home if a breadcrumb corner got tight.
                    Vector3 toHome = p.homePos - p.root.position;
                    toHome.y = 0f;
                    p.root.position = Vector3.MoveTowards(p.root.position, p.homePos, step);
                    if (toHome.sqrMagnitude > 0.001f) usedDir = toHome.normalized;
                }
                else
                {
                    p.root.position = nextPos;
                }

                if (usedDir.sqrMagnitude > 0.01f)
                {
                    p.root.rotation = Quaternion.Slerp(p.root.rotation, Quaternion.LookRotation(usedDir), 1f - Mathf.Exp(-6.5f * dt));
                }
                p.stride = Mathf.Repeat(p.stride + dt * (walkSpeed / Mathf.Max(0.4f, _townWalkClip.Speed * p.scaleY)) / _townWalkClip.Length, 1f);
                return false;
            }

            // Phase.BlendOut
            p.root.position = Vector3.Lerp(p.root.position, p.homePos, 1f - Mathf.Exp(-14f * dt));
            p.root.rotation = Quaternion.Slerp(p.root.rotation, p.homeRot, 1f - Mathf.Exp(-12f * dt));
            p.phaseTimer -= dt;
            return p.phaseTimer <= 0f;
        }

        void PosePerson(Person p)
        {
            if (p.bones == null || p.bones[0] == null) return;

            MotionClip baseClip = p.actClip != null ? p.actClip : _townLookClip;

            if (p.phase == Phase.BlendOut)
            {
                baseClip.Sample(p.clipTime, _poseA);
            }
            else if (p.kind == Kind.Guard)
            {
                _guardClip.Sample(p.clipTime, _poseA);
                if (p.holdsStaff) AimGuardSpear(_poseA, p);
            }
            else if (p.upperBodyOnly)
            {
                baseClip.Sample(p.clipTime * 0.25f, _poseA);
                MotionClip upper = p.sharpFlinch ? _hurtClip : _staggerClip;
                upper.Sample(Mathf.Min(p.clipTime, upper.Length), _poseB);
                float w = p.sharpFlinch ? 0.72f : 0.45f;
                for (int j = 1; j <= 10; j++) _poseA.Turn[j] = Quaternion.Slerp(_poseA.Turn[j], _poseB.Turn[j], w);
                for (int j = 16; j <= 18; j++) _poseA.Turn[j] = Quaternion.Slerp(_poseA.Turn[j], _poseB.Turn[j], w);
            }
            else if (p.phase == Phase.React)
            {
                if (p.wantsRun)
                {
                    _runClip.Sample(p.stride * _runClip.Length, _poseA);
                }
                else if (p.sharpFlinch && p.clipTime < 0.35f)
                {
                    _hurtClip.Sample(p.clipTime, _poseA);
                }
                else
                {
                    _walkBackClip.Sample(p.stride * _walkBackClip.Length, _poseA);
                }
            }
            else if (p.phase == Phase.Hold)
            {
                if (p.sharpFlinch || p.kind == Kind.Elder || p.fear >= 0.72f)
                {
                    _staggerClip.Sample(p.clipTime, _poseA);
                }
                else
                {
                    _townLookClip.Sample(p.clipTime, _poseA);
                }
                // Raise arms slightly to shield face when cowering or shielding.
                if (p.sharpFlinch || p.kind == Kind.Elder)
                {
                    _poseA.Turn[LeftArm] = _poseA.Turn[LeftArm] * Quaternion.Euler(-48f, 18f, 0f);
                    _poseA.Turn[LeftFore] = _poseA.Turn[LeftFore] * Quaternion.Euler(-55f, 0f, 0f);
                    _poseA.Turn[RightArm] = _poseA.Turn[RightArm] * Quaternion.Euler(-48f, -18f, 0f);
                    _poseA.Turn[RightFore] = _poseA.Turn[RightFore] * Quaternion.Euler(-55f, 0f, 0f);
                }
            }
            else // Return
            {
                _townWalkClip.Sample(p.stride * _townWalkClip.Length, _poseA);
            }

            float blend = p.phase == Phase.BlendOut ? 1f - p.blendWeight : p.blendWeight;
            if (p.phase == Phase.BlendOut)
            {
                p.bones[0].position = Vector3.Lerp(p.bones[0].position, p.root.TransformPoint(_poseA.Hips), 0.35f);
                for (int i = 0; i < JointCount; i++)
                {
                    Quaternion parent = i > 0 ? Quaternion.Inverse(_poseA.Turn[p.parent[i]]) : Quaternion.identity;
                    Quaternion target = p.toLocal[i] * parent * _poseA.Turn[i] * p.rest[i];
                    p.bones[i].localRotation = Quaternion.Slerp(p.bones[i].localRotation, target, 0.25f + blend * 0.55f);
                }
            }
            else
            {
                Vector3 targetHips = p.root.TransformPoint(_poseA.Hips);
                p.bones[0].position = Vector3.Lerp(p.blendFromHips, targetHips, blend);
                for (int i = 0; i < JointCount; i++)
                {
                    Quaternion parent = i > 0 ? Quaternion.Inverse(_poseA.Turn[p.parent[i]]) : Quaternion.identity;
                    Quaternion target = p.toLocal[i] * parent * _poseA.Turn[i] * p.rest[i];
                    p.bones[i].localRotation = Quaternion.Slerp(p.blendFromLocal[i], target, blend);
                }
            }
        }

        static void AimGuardSpear(MotionPose pose, Person p)
        {
            Vector3 shoulder = BonePos(pose, p, RightArm);
            Vector3 goal = new Vector3(shoulder.x + 0.14f, shoulder.y - 0.18f, shoulder.z + 0.32f);
            Vector3 reach = goal - shoulder;
            float dRaw = reach.magnitude;
            if (dRaw < 0.001f) return;
            Vector3 dir = reach / dRaw;
            float a = (p.homeBonePos[RightFore] - p.homeBonePos[RightArm]).magnitude;
            float b = (p.homeBonePos[RightHand] - p.homeBonePos[RightFore]).magnitude;
            float d = Mathf.Clamp(dRaw, Mathf.Abs(a - b) + 0.01f, a + b - 0.01f);
            float x = (a * a - b * b + d * d) / (2f * d);
            Vector3 elbow = dir * x + Vector3.ProjectOnPlane(new Vector3(0.45f, -1f, -0.4f), dir).normalized * Mathf.Sqrt(Mathf.Max(0f, a * a - x * x));
            pose.Turn[RightArm] = Quaternion.FromToRotation(p.homeBonePos[RightFore] - p.homeBonePos[RightArm], elbow);
            pose.Turn[RightFore] = Quaternion.FromToRotation(p.homeBonePos[RightHand] - p.homeBonePos[RightFore], dir * d - elbow);
            Quaternion hand = pose.Turn[RightFore];
            pose.Turn[RightHand] = Quaternion.FromToRotation(hand * p.shaftAxis, (Vector3.up * 0.85f + Vector3.forward * 0.52f).normalized) * hand;
        }

        static Vector3 BonePos(MotionPose pose, Person p, int joint)
        {
            if (joint == 0) return pose.Hips;
            int par = p.parent[joint];
            return BonePos(pose, p, par) + pose.Turn[par] * (p.homeBonePos[joint] - p.homeBonePos[par]);
        }

        static void CaptureCurrentBones(Person p)
        {
            if (p.bones == null || p.bones[0] == null) return;
            p.blendFromHips = p.bones[0].position;
            for (int i = 0; i < JointCount; i++) p.blendFromLocal[i] = p.bones[i].localRotation;
        }

        static Vector3 StepWalkable(Vector3 pos, Vector3 desiredDir, float step, TownPaths paths, out Vector3 usedDir)
        {
            usedDir = desiredDir;
            if (paths == null || !paths.Ready) return pos + desiredDir * step;

            for (int i = 0; i < SlideAngles.Length; i++)
            {
                Vector3 dir = i == 0 ? desiredDir : Quaternion.AngleAxis(SlideAngles[i], Vector3.up) * desiredDir;
                Vector3 cand = pos + dir * step;
                if (paths.IsWalkable(cand))
                {
                    usedDir = dir;
                    return cand;
                }
            }
            return pos;
        }

        void RemoveAndRestore(Person p, int activeIndex)
        {
            RestorePerson(p);
            int last = --_activeCount;
            if (activeIndex < last)
            {
                Person moved = _active[last];
                _active[activeIndex] = moved;
                moved.activeSlot = activeIndex;
            }
            _active[last] = null;
        }

        static void RestorePerson(Person p)
        {
            if (p == null) return;
            if (p.root != null)
            {
                p.root.position = p.homePos;
                p.root.rotation = p.homeRot;
            }
            if (p.walker != null)
            {
                p.walker.waitTimer = p.savedWaitTimer;
                p.walker.pace = 0f;
            }
            if (p.body != null) p.body.enabled = true;
            p.active = false;
            p.activeSlot = -1;
            p.fear = 0f;
            p.crumbCount = 0;
        }

        void InitializeCatalog()
        {
            TownLife life = FindAnyObjectByType<TownLife>();
            if (life == null) return;

            MotionLibrary.Has("idle");
            var names = MotionLibrary.Joints;
            if (names == null || names.Length != JointCount) return;
            if (JointOrder.Count == 0)
            {
                for (int i = 0; i < names.Length; i++) JointOrder[names[i]] = i;
            }

            _walkBackClip = LoadClip("walk_back", "town_walk");
            _runClip = LoadClip("run", "town_walk");
            _staggerClip = LoadClip("stagger", "town_look");
            _hurtClip = LoadClip("hurt", "town_look");
            _guardClip = LoadClip("guard_tb", "town_guard");
            _townWalkClip = LoadClip("town_walk", "idle");
            _townLookClip = LoadClip("town_look", "idle");

            var actField = typeof(Townsfolk).GetField("act", BindingFlags.Instance | BindingFlags.NonPublic);
            var holdsField = typeof(Townsfolk).GetField("holds", BindingFlags.Instance | BindingFlags.NonPublic);

            var list = new List<Person>(450);
            var seen = new HashSet<Transform>();

            if (life.Walkers != null)
            {
                for (int i = 0; i < life.Walkers.Length; i++)
                {
                    var w = life.Walkers[i];
                    if (w == null || w.root == null || !seen.Add(w.root)) continue;
                    list.Add(BuildPerson(w.root, w.body, w, null, list.Count, actField, holdsField));
                }
            }

            if (life.StationaryNpcs != null)
            {
                for (int i = 0; i < life.StationaryNpcs.Length; i++)
                {
                    var s = life.StationaryNpcs[i];
                    if (s == null || s.root == null || !seen.Add(s.root)) continue;
                    list.Add(BuildPerson(s.root, s.root.GetComponent<Townsfolk>(), null, s, list.Count, actField, holdsField));
                }
            }

            _people = list.ToArray();
            _active = new Person[_people.Length];
            _ready = true;
        }

        static Person BuildPerson(
            Transform root,
            Townsfolk body,
            TownLife.Walker walker,
            TownLife.StationaryNpc stationary,
            int index,
            FieldInfo actField,
            FieldInfo holdsField)
        {
            string n = root.name;
            Kind kind = Kind.Normal;
            if (n.StartsWith("Guard", System.StringComparison.Ordinal)) kind = Kind.Guard;
            else if (n.StartsWith("Child", System.StringComparison.Ordinal)) kind = Kind.Child;
            else if (n.StartsWith("Elder", System.StringComparison.Ordinal)) kind = Kind.Elder;
            else if (n.StartsWith("Porter", System.StringComparison.Ordinal)) kind = Kind.Porter;

            string actName = "town_look";
            Townsfolk.Prop holds = Townsfolk.Prop.None;
            if (body != null)
            {
                if (actField != null && actField.GetValue(body) is string a && !string.IsNullOrEmpty(a)) actName = a;
                if (holdsField != null) holds = (Townsfolk.Prop)holdsField.GetValue(body);
            }

            bool upperOnly = kind == Kind.Porter
                             || holds == Townsfolk.Prop.Crate
                             || actName == "town_sit"
                             || actName == "town_sit_talk";

            var bones = new Transform[JointCount];
            var parent = new int[JointCount];
            var rest = new Quaternion[JointCount];
            var toLocal = new Quaternion[JointCount];
            var homeBonePos = new Vector3[JointCount];

            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (JointOrder.TryGetValue(t.name, out int j)) bones[j] = t;
            }

            Quaternion toRoot = Quaternion.Inverse(root.rotation);
            bool validRig = true;
            for (int j = 0; j < JointCount; j++)
            {
                if (bones[j] == null) { validRig = false; break; }
                parent[j] = j > 0 ? JointOrder[bones[j].parent.name] : -1;
                rest[j] = toRoot * bones[j].rotation;
                homeBonePos[j] = root.InverseTransformPoint(bones[j].position);
                toLocal[j] = Quaternion.Inverse(j > 0 ? rest[parent[j]] : toRoot * bones[0].parent.rotation);
            }

            Vector3 shaft = Vector3.forward;
            if (validRig)
            {
                Vector3 along = (homeBonePos[RightHand] - homeBonePos[RightFore]).normalized;
                shaft = Vector3.ProjectOnPlane(Vector3.forward, along).normalized;
            }

            float jitter = Mathf.Repeat(Mathf.Sin((index + 1) * 12.9898f) * 43758.5453f, 1f);

            return new Person
            {
                root = root,
                go = root.gameObject,
                body = body,
                walker = walker,
                stationary = stationary,
                kind = kind,
                upperBodyOnly = upperOnly,
                holdsStaff = holds == Townsfolk.Prop.Staff || kind == Kind.Guard,
                actClip = LoadClip(actName, "town_look"),
                jitter = jitter,
                bones = validRig ? bones : null,
                parent = parent,
                rest = rest,
                toLocal = toLocal,
                homeBonePos = homeBonePos,
                blendFromLocal = new Quaternion[JointCount],
                shaftAxis = shaft,
                scaleY = Mathf.Max(0.4f, root.lossyScale.y),
                crumbs = new Vector3[MaxBreadcrumbs],
                activeSlot = -1
            };
        }

        static MotionClip LoadClip(string primary, string fallback)
        {
            if (MotionLibrary.Has(primary)) return MotionLibrary.Pick(primary);
            if (MotionLibrary.Has(fallback)) return MotionLibrary.Pick(fallback);
            return MotionLibrary.Pick("idle");
        }

        static float FlatDist(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
