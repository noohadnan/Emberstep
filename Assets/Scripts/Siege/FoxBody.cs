using UnityEngine;

namespace Emberstep
{
    /// <summary>
    /// Moves the fox-dragon: a heavy beast's walk and gallop, claws, a bite, a full spin behind the tails, leaps, flight and the way she braces to
    /// breathe fire. All of it is worked out here from what her FoxDragon is doing. The nine tails never rest.
    /// </summary>
    public class FoxBody : MonoBehaviour
    {
        static readonly string[] Names = { "Hips", "Spine", "Chest", "Neck_0", "Neck_1", "Head", "Jaw" };
        const int Hips = 0, Spine = 1, Chest = 2, Neck = 3, Nape = 4, Head = 5, Jaw = 6, Tails = 9, Links = 6;
        // When each foot lands within one stride: front left, front right, back left, back right
        static readonly float[] Walk = { 0f, 0.5f, 0.75f, 0.25f }, Gallop = { 0f, 0.12f, 0.52f, 0.64f };
        static readonly Vector3 MouthAt = new Vector3(0f, -0.21f, 0.66f); // from the head joint, in the space of the model

        FoxDragon _fox;
        readonly Transform[] _bones = new Transform[Names.Length], _paws = new Transform[4];
        readonly Quaternion[] _rest = new Quaternion[Names.Length], _turn = new Quaternion[Names.Length], _pawRest = new Quaternion[4];
        readonly Transform[,] _tail = new Transform[Tails, Links];
        readonly Quaternion[,] _tailRest = new Quaternion[Tails, Links];
        readonly DemonLimb[] _legs = new DemonLimb[4];
        Vector3 _hipsRest;
        float _stride, _pace, _side, _fast, _crouch, _low, _rear, _air, _hover, _down, _hurt, _jaw, _look, _pitch, _fan, _stream, _clawUp, _clawOut, _twist, _spin;
        int _claw;

        /// <summary>Where the fire comes out.</summary>
        public Vector3 Mouth => _bones[Head].position + transform.rotation * _turn[Head] * (MouthAt * transform.lossyScale.y);

        void Awake()
        {
            _fox = GetComponentInParent<FoxDragon>(true);
            Quaternion inv = Quaternion.Inverse(transform.rotation);
            for (int i = 0; i < Names.Length; i++) { _bones[i] = DemonLimb.Find(transform, Names[i]); _rest[i] = inv * _bones[i].rotation; _turn[i] = Quaternion.identity; }
            _hipsRest = transform.InverseTransformPoint(_bones[Hips].position);
            for (int i = 0; i < 4; i++)
            {
                string leg = (i < 2 ? "Front" : "Back") + (i % 2 == 0 ? "Left" : "Right");
                _paws[i] = DemonLimb.Find(transform, leg + "_2");
                _pawRest[i] = inv * _paws[i].rotation;
                _legs[i] = new DemonLimb(transform, DemonLimb.Find(transform, leg + "_0"), DemonLimb.Find(transform, leg + "_1"), transform.InverseTransformPoint(_paws[i].position));
            }
            for (int i = 0; i < Tails; i++)
                for (int k = 0; k < Links; k++) { _tail[i, k] = DemonLimb.Find(transform, $"Tail{i}_{k}"); _tailRest[i, k] = inv * _tail[i, k].rotation; }
            foreach (var skin in GetComponentsInChildren<SkinnedMeshRenderer>(true)) skin.localBounds = new Bounds(skin.localBounds.center, Vector3.one * 11f);
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime, t = Time.time;
            if (dt <= 0f) return;
            float Ease(float now, float want, float speed) => Mathf.Lerp(now, want, 1f - Mathf.Exp(-speed * dt));
            Vector3 stride = _fox.LocalStride;
            var pose = _fox.Pose;
            bool down = _fox.CurrentAction == HeroActionState.Down, staggered = _fox.CurrentAction == HeroActionState.Stagger, striking = _fox.Attacking && _fox.CurrentMove != null;
            string clip = striking ? _fox.CurrentMove.Clip : "";
            bool windup = striking && _fox.Phase == StrikePhase.Windup, swing = striking && _fox.Phase == StrikePhase.Swing, tail = clip == "tail", bite = clip == "bite", claw = striking && !tail && !bite;
            float p = _fox.PhaseProgress;
            bool spent = (pose == FoxPose.Spent || staggered) && !striking, high = _fox.Lift > 0.3f || _fox.Rising;

            _pace = Ease(_pace, stride.magnitude, 8f);
            _side = Ease(_side, Mathf.Atan2(stride.x, Mathf.Max(0.8f, Mathf.Abs(stride.z))) * Mathf.Rad2Deg * Mathf.Clamp01(_pace), 5f);
            _fast = Ease(_fast, Mathf.InverseLerp(4.5f, 6.5f, _pace), 5f);
            _crouch = Ease(_crouch, pose == FoxPose.Gather ? 1f : tail && windup ? 0.7f : pose == FoxPose.Beam ? 0.85f : spent ? 0.75f : bite && windup ? 0.5f : 0f, 9f);
            _low = Ease(_low, pose == FoxPose.Beam ? 1f : spent ? 0.85f : bite && swing ? 0.5f : 0f, 8f);
            _rear = Ease(_rear, pose == FoxPose.Charge ? 0.7f : pose == FoxPose.Roar ? 1f : bite && windup ? 0.8f : claw && windup ? 0.75f : 0f, 7f);
            _air = Ease(_air, high && pose != FoxPose.Hover ? 1f : 0f, 10f);
            _hover = Ease(_hover, high && pose == FoxPose.Hover ? 1f : 0f, 5f);
            _down = Mathf.MoveTowards(_down, down ? 1f : 0f, dt * 1.1f);
            _hurt = Ease(_hurt, _fox.CurrentAction == HeroActionState.Hurt ? 1f : 0f, 12f);
            _fan = Ease(_fan, pose == FoxPose.Charge || pose == FoxPose.Roar || pose == FoxPose.Beam ? 1f : spent || down ? -0.8f : 0f, 4f);
            _stream = Ease(_stream, _air + 0.6f * _hover, 6f);
            _jaw = Ease(_jaw, pose == FoxPose.Beam || pose == FoxPose.Hover && _fox.Lift > 5f ? 1.1f : pose == FoxPose.Roar ? 1.2f : bite ? windup ? 1.2f : p > 0.5f ? 0f : 1f : pose == FoxPose.Charge ? 0.5f : spent ? 0.45f + 0.15f * Mathf.Sin(t * 9f) : 0.12f + 0.08f * Mathf.Sin(t * 2f), 14f);
            if (claw) _claw = (clip == "claw_l") == (_legs[0].End.x < 0f) ? 0 : 1;
            _clawUp = Ease(_clawUp, claw && windup ? 1f : 0f, 11f);
            _clawOut = Ease(_clawOut, claw && swing ? 1f : 0f, swing ? 24f : 7f);
            float towards = Mathf.Sign(_legs[_claw].End.x);
            _twist = Ease(_twist, claw ? towards * (windup ? 20f : swing ? -24f : 0f) : tail && windup ? -38f : 0f, 10f);
            if (tail && swing) _spin = Mathf.Lerp(-38f, 360f, Mathf.SmoothStep(0f, 1f, p)); else if (_spin != 0f) { _spin = 0f; _twist = 0f; }

            float length = Mathf.Lerp(1.5f, 3.3f, _fast) * transform.lossyScale.y;
            _stride = Mathf.Repeat(_stride + dt * _pace / length, 1f);
            float moving = Mathf.Clamp01(_pace / 1.2f) * (1f - Mathf.Max(_air, _hover)) * (1f - _down), wave = _stride * Mathf.PI * 2f;

            // ---- The body
            float breath = Mathf.Sin(t * (spent ? 7f : 1.7f)) * (spent ? 1f : 0.5f);
            float pitch = Mathf.Sin(wave + 0.6f) * 9f * _fast * moving - _rear * 13f + _crouch * 6f - 16f * _hover;
            if (high && pose == FoxPose.Leap) pitch += Mathf.Lerp(-30f, 24f, Mathf.Clamp01(_fox.LeapProgress)) * _air;
            float arch = Mathf.Sin(wave + 2f) * 15f * _fast * moving - _air * 8f + _hover * 10f * Mathf.Sin(t * 2.2f);
            float lift = (0.03f * Mathf.Sin(wave * 2f) * (1f - _fast) + 0.10f * Mathf.Sin(wave + 1.2f) * _fast) * moving - 0.34f * _crouch + 0.012f * breath + 0.10f * _hover * Mathf.Sin(t * 1.8f);
            Quaternion lean = Quaternion.Euler(0f, _side * 0.2f + (tail && swing ? _spin : _twist * 0.5f), -_side * 0.08f);
            _turn[Hips] = Quaternion.Euler(0f, 0f, 84f * Mathf.SmoothStep(0f, 1f, _down)) * lean * Quaternion.Euler(pitch - arch * 0.5f, _hurt * 9f, 0f);
            _turn[Spine] = _turn[Hips] * Quaternion.Euler(arch * 0.6f - _rear * 5f, _side * 0.12f + _twist * 0.25f - _hurt * 10f, Mathf.Sin(wave) * 3f * moving);
            _turn[Chest] = _turn[Spine] * Quaternion.Euler(arch * 0.6f + _crouch * 8f + _low * 6f + breath, _side * 0.10f + _twist * 0.25f - _hurt * 10f, 0f);

            // ---- The head: carried low and always on the hero, or on whatever she is setting alight
            Vector3 goal = pose == FoxPose.Beam || pose == FoxPose.Hover || pose == FoxPose.Charge ? _fox.Aim : PlayerController3D.Hero != null ? PlayerController3D.Hero.transform.position + Vector3.up : transform.position + transform.forward * 5f;
            Vector3 to = transform.InverseTransformDirection(goal - _bones[Head].position);
            bool free = !down && !(tail && swing);
            _look = Ease(_look, free ? Mathf.Clamp(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, -80f, 80f) : 0f, 7f);
            _pitch = Ease(_pitch, free ? Mathf.Clamp(-Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg, -30f, 75f) : 10f, 7f);
            float level = 0.75f * (1f - _rear * 0.4f);
            Quaternion gaze = Quaternion.Euler(_pitch * (pose == FoxPose.Roar ? 0f : 1f) - _rear * (pose == FoxPose.Roar ? 38f : 8f) + (spent ? 10f + 4f * Mathf.Sin(t * 7f) : 0f), _look, _hurt * 20f + 4f * Mathf.Sin(t * 0.9f));
            Quaternion neck = Quaternion.Euler(34f * _low + 14f * _hover - 34f * _rear + 6f * Mathf.Sin(t * 1.3f) * (1f - _low), _look * 0.40f, 0f);
            _turn[Neck] = Quaternion.Slerp(Quaternion.Slerp(_turn[Chest], neck, level), _turn[Chest], _down);
            _turn[Nape] = Quaternion.Slerp(Quaternion.Slerp(_turn[Neck], Quaternion.Euler(30f * _low - 30f * _rear, _look * 0.75f, 0f), level), _turn[Chest], _down);
            _turn[Head] = tail && swing ? _turn[Nape] : Quaternion.Slerp(gaze, _turn[Chest], _down);
            _turn[Jaw] = _turn[Head] * Quaternion.Euler(Mathf.Max(0f, _jaw) * 27f, 0f, 0f);

            _bones[Hips].position = transform.TransformPoint(_hipsRest + new Vector3(0f, lift - 0.60f * Mathf.SmoothStep(0f, 1f, _down), 0f));
            for (int i = 0; i < _bones.Length; i++) _bones[i].rotation = transform.rotation * _turn[i] * _rest[i];
            for (int i = 0; i < 4; i++) Leg(i, moving, stride);
            MoveTails(t, moving);
        }

        void Leg(int i, float moving, Vector3 stride)
        {
            var leg = _legs[i];
            bool front = i < 2;
            float at = Mathf.Repeat(_stride + Mathf.Lerp(Walk[i], Gallop[i], _fast), 1f), stand = Mathf.Lerp(0.62f, 0.38f, _fast);
            float reach = Mathf.Lerp(0.38f, 0.62f, _fast) * Mathf.Clamp01(_pace / 4f + 0.3f), along, lift = 0f, curl = 0f;
            if (at < stand) along = Mathf.Lerp(reach, -reach, at / stand); // on the ground, carried back under the body
            else
            {
                float s = (at - stand) / (1f - stand);
                along = Mathf.Lerp(-reach, reach, Mathf.SmoothStep(0f, 1f, s));
                lift = Mathf.Sin(Mathf.PI * s) * Mathf.Lerp(0.18f, 0.32f, _fast);
                curl = Mathf.Sin(Mathf.PI * s) * (front ? 50f : 36f);
            }
            Vector3 way = stride.sqrMagnitude > 0.01f ? stride.normalized : Vector3.forward, rest = leg.End;
            Vector3 foot = rest + (way * along + Vector3.up * lift) * moving;
            curl *= moving;
            foot += new Vector3(rest.x * 0.22f, 0f, front ? 0.16f : -0.06f) * _crouch;
            if (_spin != 0f) foot = Quaternion.Euler(0f, _spin, 0f) * foot; // she turns on her feet

            float side = Mathf.Sign(rest.x);
            if (front && i == _claw && _clawUp + _clawOut > 0.01f)
            {
                foot = Vector3.Lerp(foot, new Vector3(rest.x + side * 0.45f, 1.55f, 0.95f), _clawUp);
                foot = Vector3.Lerp(foot, new Vector3(-side * 0.20f, 0.28f, 1.55f), _clawOut);
                curl = Mathf.Lerp(curl, -50f, _clawUp);
                curl = Mathf.Lerp(curl, 25f, _clawOut);
            }
            // A leap stretches the arms for the prey. Hovering, all four hang and tread the air
            float leap = Mathf.Clamp01(_fox.LeapProgress);
            foot = Vector3.Lerp(foot, front ? rest + new Vector3(0f, Mathf.Lerp(0.55f, 0.15f, leap), 0.45f) : rest + new Vector3(0f, 0.35f, Mathf.Lerp(-0.45f, 0.40f, leap)), _air);
            foot = Vector3.Lerp(foot, rest + new Vector3(0f, 0.30f + 0.10f * Mathf.Sin(Time.time * 2.4f + i * 1.7f), front ? 0.05f : -0.25f), _hover);
            curl = Mathf.Lerp(curl, front ? -30f : 45f, Mathf.Max(_air, _hover));
            if (_down > 0f) foot = Vector3.Lerp(foot, transform.InverseTransformPoint(_bones[Hips].position) + _turn[Hips] * (rest - _hipsRest) * 0.88f, _down);

            Vector3 bend = front ? new Vector3(side * 0.5f, 0.1f, -1f) : new Vector3(side * 0.35f, 0.1f, 1f);
            if (_spin != 0f) bend = Quaternion.Euler(0f, _spin, 0f) * bend;
            if (_down > 0f) bend = Quaternion.Slerp(Quaternion.identity, _turn[Hips], _down) * bend;
            leg.Reach(foot, bend);
            _paws[i].rotation = transform.rotation * Quaternion.Slerp(Quaternion.identity, _turn[Hips], _down) * Quaternion.Euler(0f, _spin, 0f) * Quaternion.Euler(curl, 0f, 0f) * _pawRest[i];
        }

        /// <summary>A wave runs down each tail, every one at its own time. They rise and spread before fire, trail in the air and lie flat for the sweep.</summary>
        void MoveTails(float t, float moving)
        {
            float lash = _spin != 0f ? 1f : 0f, limp = Mathf.Max(0f, -_fan), proud = Mathf.Max(0f, _fan);
            for (int i = 0; i < Tails; i++)
            {
                Quaternion turn = Quaternion.Slerp(_turn[Hips], Quaternion.Euler(0f, _turn[Hips].eulerAngles.y, _turn[Hips].eulerAngles.z), 0.7f);
                float own = i * 1.9f;
                for (int k = 0; k < Links; k++)
                {
                    float run = t * (1.15f + 0.5f * proud + 0.5f * moving) + own - k * 0.75f, far = (k + 1f) / Links;
                    float yaw = Mathf.Sin(run) * (4f + 11f * far) + lash * -14f;
                    float pitch = Mathf.Sin(run * 0.8f + 1.3f) * (3f + 9f * far) + proud * (k < 2 ? 9f : -3f) - limp * (k < 2 ? 17f : 2f) - _stream * (k < 3 ? 13f : -4f) - lash * (k < 2 ? 21f : 1f);
                    turn *= Quaternion.Euler(pitch, yaw, 0f);
                    _tail[i, k].rotation = transform.rotation * turn * _tailRest[i, k];
                }
            }
        }
    }
}
