using System.Collections;
using UnityEngine;

namespace Emberstep
{
    /// <summary>
    /// 3D cel-shaded wooden & bound-straw Training Dummy that wobbles away from strikes
    /// using directional 3D spring physics and flashes on impact.
    /// </summary>
    public class TrainingDummy3D : MonoBehaviour, IStrikeTarget
    {
        [SerializeField] Transform wobblePivot;
        [SerializeField] Renderer[] flashRenderers;

        Vector2 _wobbleAngle;
        Vector2 _wobbleVel;
        MaterialPropertyBlock _mpb;
        Coroutine _flashRoutine;

        void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            if (wobblePivot == null) wobblePivot = transform;
            if (flashRenderers == null || flashRenderers.Length == 0)
                flashRenderers = GetComponentsInChildren<Renderer>();
        }

        public Transform Body => transform;
        internal Vector3 Top => wobblePivot.TransformPoint(Vector3.up * 1.78f);
        public bool CanBeStruck => isActiveAndEnabled;
        void OnEnable() => Fighter.Targets.Add(this);
        void OnDisable() => Fighter.Targets.Remove(this);

        public StrikeResult ReceiveStrike(in Strike strike)
        {
            TakeHit(strike.Damage, strike.Heavy, strike.Direction + strike.Cut * 0.68f, strike.Point, strike.SilentImpact);
            return StrikeResult.Hit;
        }

        void Update()
        {
            // Exact damped spring, stable even on the frame after a hitch.
            float dt = Time.deltaTime, decay = Mathf.Exp(-5.5f * dt);
            float c = Mathf.Cos(11f * dt), s = Mathf.Sin(11f * dt);
            Vector2 speed = (_wobbleVel + 5.5f * _wobbleAngle) / 11f;
            _wobbleVel = decay * (_wobbleVel * c - (11f * _wobbleAngle + 5.5f * speed) * s);
            _wobbleAngle = decay * (_wobbleAngle * c + speed * s);
            wobblePivot.localRotation = Quaternion.Euler(_wobbleAngle.x, 0f, _wobbleAngle.y);
        }

        void TakeHit(int damage, bool isHeavy, Vector3 hitDirection, Vector3 point, bool silent)
        {
            Vector3 flat = new Vector3(hitDirection.x, 0f, hitDirection.z).normalized;
            flat = transform.InverseTransformDirection(flat);
            float impulse = (isHeavy ? 400f : 210f) * Mathf.Clamp((point.y - transform.position.y) / 1.4f, 0.5f, 1.3f);
            _wobbleVel += new Vector2(flat.z * impulse, -flat.x * impulse);

            if (_flashRoutine != null) StopCoroutine(_flashRoutine);
            _flashRoutine = StartCoroutine(HitFlash(isHeavy));

            if (!silent) AudioSynthManager.Instance?.PlayDummyImpact(isHeavy);
            GameLoop.Instance?.RecordDummyHit(point, damage, isHeavy);
        }

        internal void Burn(int damage, Vector3 point)
        {
            if (_flashRoutine != null) StopCoroutine(_flashRoutine);
            _flashRoutine = StartCoroutine(HitFlash(false));
            GameLoop.Instance?.RecordDummyHit(point, damage, false);
        }

        IEnumerator HitFlash(bool isHeavy)
        {
            Color em = Palette.SlashLight * (isHeavy ? 0.30f : 0.18f);
            SetEmission(em);
            yield return new WaitForSecondsRealtime(isHeavy ? 0.12f : 0.065f);
            SetEmission(Palette.WithAlpha(Palette.ShadowDark, 0f));
        }

        void SetEmission(Color c)
        {
            if (flashRenderers == null) return;
            foreach (var r in flashRenderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(_mpb);
                _mpb.SetColor("_EmissionColor", c);
                r.SetPropertyBlock(_mpb);
            }
        }
    }
}
