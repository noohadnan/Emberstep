using UnityEngine;

namespace Emberstep
{
    /// <summary>
    /// Moves the wolf. It has its own four-legged skeleton, which the baked human movements can't drive, so its trot, gallop, crouch, leap,
    /// bite and fall are worked out here from what its Demon is doing.
    /// </summary>
    public class WolfBody : MonoBehaviour
    {
        static readonly string[] Names = { "Hips", "Spine", "Chest", "Neck", "Head", "Jaw", "Tail_0", "Tail_1", "Tail_2" };
        const int Hips = 0, Spine = 1, Chest = 2, Neck = 3, Head = 4, Jaw = 5, Tail = 6;
        // When each foot lands within one stride: front left, front right, back left, back right
        static readonly float[] Trot = { 0f, 0.5f, 0.5f, 0f }, Gallop = { 0f, 0.14f, 0.52f, 0.66f };

        Demon _demon;
        readonly Transform[] _bones = new Transform[Names.Length], _paws = new Transform[4];
        readonly Quaternion[] _rest = new Quaternion[Names.Length], _pawRest = new Quaternion[4];
        readonly Quaternion[] _turn = new Quaternion[Names.Length];
        readonly DemonLimb[] _legs = new DemonLimb[4];
        Vector3 _hipsRest;
        float _stride, _pace, _side, _fast, _crouch, _air, _down, _hurt, _jaw, _howl, _look, _seed;

        void Awake()
        {
            _demon = GetComponentInParent<Demon>(true);
            Quaternion inv = Quaternion.Inverse(transform.rotation);
            for (int i = 0; i < Names.Length; i++) { _bones[i] = DemonLimb.Find(transform, Names[i]); _rest[i] = inv * _bones[i].rotation; }
            _hipsRest = transform.InverseTransformPoint(_bones[Hips].position);
            for (int i = 0; i < 4; i++)
            {
                string leg = (i < 2 ? "Front" : "Back") + (i % 2 == 0 ? "Left" : "Right");
                _paws[i] = DemonLimb.Find(transform, leg + "_2");
                _pawRest[i] = inv * _paws[i].rotation;
                _legs[i] = new DemonLimb(transform, DemonLimb.Find(transform, leg + "_0"), DemonLimb.Find(transform, leg + "_1"), transform.InverseTransformPoint(_paws[i].position));
            }
            foreach (var skin in GetComponentsInChildren<SkinnedMeshRenderer>(true)) skin.localBounds = new Bounds(skin.localBounds.center, Vector3.one * 3.5f);
            _seed = Random.value * 20f;
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime, t = Time.time + _seed;
            if (dt <= 0f) return;
            Vector3 stride = _demon.LocalStride;
            bool biting = _demon.Attacking, leaping = biting && _demon.CurrentMove == _demon.Kind.Leap, down = _demon.CurrentAction == HeroActionState.Down;
            float p = _demon.PhaseProgress;
            float Ease(float now, float want, float speed) => Mathf.Lerp(now, want, 1f - Mathf.Exp(-speed * dt));

            _pace = Ease(_pace, stride.magnitude, 9f);
            _side = Ease(_side, Mathf.Atan2(stride.x, Mathf.Max(0.6f, Mathf.Abs(stride.z))) * Mathf.Rad2Deg * Mathf.Clamp01(_pace), 6f);
            _fast = Ease(_fast, Mathf.InverseLerp(3.4f, 5.0f, _pace), 6f);
            _crouch = Ease(_crouch, biting && _demon.Phase == StrikePhase.Windup ? 1f : _demon.CurrentAction == HeroActionState.Stagger ? 0.9f : 0f, 12f);
            _air = Ease(_air, _demon.Airborne ? 1f : 0f, 18f);
            _down = Mathf.MoveTowards(_down, down ? 1f : 0f, dt * 3.2f);
            _hurt = Ease(_hurt, _demon.CurrentAction == HeroActionState.Hurt ? 1f : 0f, 14f);
            _howl = Ease(_howl, _demon.Rising && _demon.Presence > 0.35f ? 1f : 0f, 7f);
            _jaw = Ease(_jaw, biting ? _demon.Phase == StrikePhase.Windup ? 0.7f : _demon.Phase == StrikePhase.Swing && p < 0.7f ? 1.3f : 0.1f : _howl * 0.8f + (down ? 0.5f : 0f) + 0.16f + 0.10f * Mathf.Sin(t * 7f), 20f);

            float length = Mathf.Lerp(1.15f, 2.5f, _fast) * transform.lossyScale.y;      // ground covered by one stride
            _stride = Mathf.Repeat(_stride + dt * _pace / length, 1f);
            float moving = Mathf.Clamp01(_pace / 0.8f) * (1f - _air) * (1f - _down), wave = _stride * Mathf.PI * 2f;

            // The body: bounding at a gallop, close to the ground before a leap, stretched out in the air
            float pitch = Mathf.Sin(wave + 0.6f) * 9f * _fast * moving + _crouch * 7f;
            if (_demon.Airborne) pitch += Mathf.Lerp(-26f, 20f, p);
            float arch = Mathf.Sin(wave + 2.0f) * 13f * _fast * moving - _air * 8f;
            float lift = (0.045f * Mathf.Sin(wave * 2f) * (1f - _fast) + 0.09f * Mathf.Sin(wave + 1.2f) * _fast) * moving - 0.20f * _crouch - 0.04f * _fast + 0.010f * Mathf.Sin(t * 2.4f);
            for (int i = 0; i < _turn.Length; i++) _turn[i] = Quaternion.identity;
            Quaternion lean = Quaternion.Euler(0f, _side * 0.25f, -_side * 0.12f);
            _turn[Hips] = Quaternion.Euler(0f, 0f, 86f * Mathf.SmoothStep(0f, 1f, _down)) * lean * Quaternion.Euler(pitch - arch * 0.5f, _hurt * 10f, 0f);
            _turn[Spine] = _turn[Hips] * Quaternion.Euler(arch * 0.6f, _side * 0.15f - _hurt * 14f, 0f);
            _turn[Chest] = _turn[Spine] * Quaternion.Euler(arch * 0.6f + _crouch * 6f, _side * 0.10f - _hurt * 14f, 0f);

            // The head stays level and on the hero while the body rolls under it
            float want = 0f;
            var hero = PlayerController3D.Hero;
            if (hero != null && !down) want = Mathf.Clamp(Vector3.SignedAngle(transform.forward, Vector3.ProjectOnPlane(hero.transform.position - transform.position, Vector3.up), Vector3.up), -65f, 65f);
            _look = Ease(_look, want, 6f);
            Quaternion gaze = Quaternion.Euler(8f + 5f * Mathf.Sin(t * 1.1f) - _howl * 62f + _crouch * 6f - _air * 12f, _look, _hurt * 25f);
            _turn[Neck] = Quaternion.Slerp(Quaternion.Slerp(_turn[Chest], Quaternion.Euler(18f - _howl * 50f, _look * 0.5f, 0f), 0.65f), _turn[Chest], _down);
            _turn[Head] = Quaternion.Slerp(gaze, _turn[Chest], _down);
            _turn[Jaw] = _turn[Head] * Quaternion.Euler(_jaw * 30f, 0f, 0f);
            for (int i = 0; i < 3; i++)
                _turn[Tail + i] = (i == 0 ? _turn[Hips] : _turn[Tail + i - 1]) * Quaternion.Euler(-(22f * _fast + 26f * _air) * (i == 0 ? 1f : 0.3f) + _crouch * 6f, Mathf.Sin(t * (2f + 5f * moving) - i * 0.8f) * (7f + 5f * i), 0f);

            _bones[Hips].position = transform.TransformPoint(_hipsRest + new Vector3(0f, lift - 0.62f * Mathf.SmoothStep(0f, 1f, _down), 0f));
            for (int i = 0; i < _bones.Length; i++) _bones[i].rotation = transform.rotation * _turn[i] * _rest[i];

            for (int i = 0; i < 4; i++) Leg(i, moving, stride, p);
        }

        void Leg(int i, float moving, Vector3 stride, float p)
        {
            var leg = _legs[i];
            bool front = i < 2;
            float at = Mathf.Repeat(_stride + Mathf.Lerp(Trot[i], Gallop[i], _fast), 1f), stand = Mathf.Lerp(0.55f, 0.36f, _fast);
            float reach = Mathf.Lerp(0.30f, 0.45f, _fast) * Mathf.Clamp01(_pace / 2.4f + 0.25f), along, lift = 0f, curl = 0f;
            if (at < stand) along = Mathf.Lerp(reach, -reach, at / stand); // on the ground, carried back under the body
            else
            {
                float s = (at - stand) / (1f - stand);
                along = Mathf.Lerp(-reach, reach, Mathf.SmoothStep(0f, 1f, s));
                lift = Mathf.Sin(Mathf.PI * s) * Mathf.Lerp(0.13f, 0.24f, _fast);
                curl = Mathf.Sin(Mathf.PI * s) * (front ? 55f : 40f);
            }
            Vector3 way = stride.sqrMagnitude > 0.01f ? stride.normalized : Vector3.forward;
            Vector3 foot = leg.End + (way * along + Vector3.up * lift) * moving;
            curl *= moving;
            foot.z += _crouch * (front ? 0.14f : 0.05f);

            // In the air the front legs stretch for the hero and the back ones trail
            Vector3 flight = front ? leg.End + new Vector3(0f, 0.42f, 0.52f) : leg.End + new Vector3(0f, 0.30f - 0.1f * p, Mathf.Lerp(-0.42f, 0.30f, p));
            foot = Vector3.Lerp(foot, flight, _air);
            curl = Mathf.Lerp(curl, front ? -35f : 50f, _air);
            // Once it is dead the legs go with the body
            if (_down > 0f) foot = Vector3.Lerp(foot, transform.InverseTransformPoint(_bones[Hips].position) + _turn[Hips] * (leg.End - _hipsRest) * 0.86f, _down);

            Vector3 bend = front ? new Vector3(0f, 0.1f, -1f) : new Vector3(0f, 0.1f, 1f);
            if (_down > 0f) bend = Quaternion.Slerp(Quaternion.identity, _turn[Hips], _down) * bend;
            leg.Reach(foot, bend);
            _paws[i].rotation = transform.rotation * Quaternion.Slerp(Quaternion.identity, _turn[Hips], _down) * Quaternion.Euler(curl, 0f, 0f) * _pawRest[i];
        }
    }
}
