using UnityEngine;

namespace Emberstep
{
    /// <summary>
    /// Poses a demon on the 23 joints of a townsfolk model with the fighters' movements, bent into a hunch.
    /// The models come from ArtSource/build_demons.py. Wings and spider legs are extra bones, moved here in code.
    /// </summary>
    public class DemonBody : MonoBehaviour
    {
        static readonly int[] Legs = { 11, 12, 13, 14, 19, 20, 21, 22 };
        const int Chest = 3, Head = 6, LeftArm = 7, RightArm = 15;
        // How far each joint of the back leans forward, in degrees; the head lifts again to look at the hero
        static readonly float[] Lean = { 0f, 10f, 20f, 30f, 24f, 14f, 4f };

        readonly MotionPose _pose = new MotionPose(), _step = new MotionPose(), _last = new MotionPose(), _from = new MotionPose();
        Demon _demon;
        DemonWings _wings;
        SpiderLegs _legs;
        string _stance;
        float _lean;
        Transform[] _bones;
        int[] _parent;
        Quaternion[] _rest, _toLocal;
        MotionClip _clip, _walk, _run;
        string _key;
        int _serial = -1;
        HeroActionState _action;
        StrikePhase _phase;
        float _clock, _phaseClock, _stride, _carry, _fade = 0.2f, _hunch = 1f, _pace;

        void Awake()
        {
            _demon = GetComponentInParent<Demon>(true);
            _stance = _demon.Kind.Stance;
            _lean = _demon.Kind.Hunch;
            MotionLibrary.Has("idle"); // reads the files, and with them the joint order
            var names = MotionLibrary.Joints;
            int n = names.Length;
            _bones = new Transform[n]; _parent = new int[n]; _rest = new Quaternion[n]; _toLocal = new Quaternion[n];
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                int i = System.Array.IndexOf(names, t.name);
                if (i >= 0) _bones[i] = t;
            }
            Quaternion toRoot = Quaternion.Inverse(transform.rotation);
            for (int i = 0; i < n; i++)
            {
                _parent[i] = i > 0 ? System.Array.IndexOf(names, _bones[i].parent.name) : -1;
                _rest[i] = toRoot * _bones[i].rotation;
                _toLocal[i] = Quaternion.Inverse(i > 0 ? _rest[_parent[i]] : toRoot * _bones[0].parent.rotation);
            }
            foreach (var skin in GetComponentsInChildren<SkinnedMeshRenderer>(true)) skin.localBounds = new Bounds(skin.localBounds.center, Vector3.one * 3.2f);
            _walk = MotionLibrary.Pick("walk");
            _run = MotionLibrary.Pick("run");
            _stride = Random.value;
            if (_demon.Kind == DemonKind.Tengu) _wings = new DemonWings(transform);
            if (_demon.Kind == DemonKind.Jorogumo) _legs = new SpiderLegs(transform);
            Play(_stance);
            _clock = Random.value * 3f; // no two in step
        }

        void Play(string key) { _key = key; _clip = MotionLibrary.Pick(key); _clock = 0f; }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            _clock += dt;
            Choose(dt);
            _clip.Sample(ClipTime(), _pose);
            if (_demon.Free && !_demon.Kind.Glides) Walk(dt);

            _hunch = Mathf.MoveTowards(_hunch, _demon.Attacking ? 0.45f : _demon.CurrentAction == HeroActionState.Down ? 0f : 1f, dt * 4f);
            Hunch();
            if (_carry > 0f)
            {
                _carry = Mathf.Max(0f, _carry - dt / _fade);
                _pose.Blend(_from, Mathf.SmoothStep(0f, 1f, _carry));
            }
            _last.CopyFrom(_pose);
            if (_demon.Kind.Glides) Float();
            Apply();
            _wings?.Move(_demon, dt);
            _legs?.Move(_demon, dt);
        }

        /// <summary>A ghost has no feet to stand on: she hangs a little above the ground, the hem trailing behind her.</summary>
        void Float()
        {
            _pace = Mathf.Lerp(_pace, _demon.LocalStride.z, 1f - Mathf.Exp(-3f * Time.deltaTime));
            _pose.Hips += Vector3.up * (0.16f + 0.05f * Mathf.Sin(Time.time * 1.6f + _stride * 6f));
            Quaternion trail = Quaternion.Euler(Mathf.Clamp(_pace * 9f, -10f, 22f), 0f, 0f);
            foreach (int leg in Legs) _pose.Turn[leg] = trail;
        }

        void Choose(float dt)
        {
            var action = _demon.Free ? HeroActionState.Idle : _demon.CurrentAction; // standing and walking are one movement
            _phaseClock = _demon.Phase == _phase ? _phaseClock + dt : 0f;
            _phase = _demon.Phase;
            bool fresh = _demon.ActionSerial != _serial || action != _action;
            if (!fresh) return;
            _serial = _demon.ActionSerial;
            _action = action;
            string key = _demon.Attacking && _demon.CurrentMove != null ? _demon.CurrentMove.Clip : action switch
            {
                HeroActionState.Hurt => "hurt",
                HeroActionState.Stagger => "stagger",
                HeroActionState.Down => "down",
                _ => _stance
            };
            if (key == _key && action == HeroActionState.Idle) return;
            _from.CopyFrom(_last);
            _carry = 1f;
            _fade = action == HeroActionState.Hurt || action == HeroActionState.Down ? 0.12f : 0.25f;
            Play(key);
        }

        float ClipTime()
        {
            if (_demon.Attacking)
                return _demon.Phase switch
                {
                    StrikePhase.Windup => Mathf.Lerp(Mathf.Max(0f, _clip.Start - _demon.ActionSeconds), _clip.Start, _demon.PhaseProgress),
                    StrikePhase.Swing => Mathf.Lerp(_clip.Start, _clip.End, _demon.PhaseProgress),
                    _ => _clip.End + _phaseClock
                };
            return _action == HeroActionState.Hurt || _action == HeroActionState.Down ? _clip.Start + _clock * 1.2f : _clock;
        }

        /// <summary>Steps follow the ground actually covered.</summary>
        void Walk(float dt)
        {
            _pace = Mathf.Lerp(_pace, _demon.LocalStride.magnitude, 1f - Mathf.Exp(-10f * dt));
            float running = Mathf.InverseLerp(2.1f, 2.7f, _pace);
            var gait = running > 0.5f ? _run : _walk;
            _stride = Mathf.Repeat(_stride + dt * _pace / (gait.Speed * transform.lossyScale.y) / gait.Length, 1f);
            gait.Sample(_stride * gait.Length, _step);
            float w = Mathf.InverseLerp(0.1f, 0.9f, _pace);
            // The legs walk; the arms stay half raised, claws forward
            for (int i = 0; i < _pose.Turn.Length; i++)
            {
                bool arm = (i >= LeftArm && i < LeftArm + 4) || (i >= RightArm && i < RightArm + 4);
                _pose.Turn[i] = Quaternion.Slerp(_pose.Turn[i], _step.Turn[i], arm ? w * 0.35f : w);
            }
            _pose.Hips = Vector3.Lerp(_pose.Hips, _step.Hips, w);
        }

        void Hunch()
        {
            for (int i = 1; i < _pose.Turn.Length; i++)
            {
                bool arm = (i >= LeftArm && i < LeftArm + 4) || (i >= RightArm && i < RightArm + 4);
                if (i > Head && !arm) continue; // the legs stay under the hips
                float sway = Mathf.Sin(Time.time * 1.7f + _stride * 6f) * 3f;
                _pose.Turn[i] = Quaternion.Euler(Lean[arm ? Chest : i] * _hunch * _lean, 0f, sway * _hunch * _lean) * _pose.Turn[i];
            }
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
