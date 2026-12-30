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
        public bool CanBeStruck => isActiveAndEnabled;
        void OnEnable() => Fighter.Targets.Add(this);
        void OnDisable() => Fighter.Targets.Remove(this);

        public StrikeResult ReceiveStrike(in Strike strike)
        {
            TakeHit(strike.Damage, strike.Heavy, strike.Direction);
            return StrikeResult.Hit;
        }

        void Update()
        {
            Vector2 spring = -150f * _wobbleAngle;
            Vector2 damp = -11f * _wobbleVel;
            _wobbleVel += (spring + damp) * Time.deltaTime;
            _wobbleAngle += _wobbleVel * Time.deltaTime;
            wobblePivot.localRotation = Quaternion.Euler(_wobbleAngle.x, 0f, _wobbleAngle.y);
        }

        public void TakeHit(int damage, bool isHeavy, Vector3 hitDirection)
        {
            Vector3 flat = new Vector3(hitDirection.x, 0f, hitDirection.z).normalized;
            float impulse = isHeavy ? 330f : 170f;
            _wobbleVel += new Vector2(flat.z * impulse, -flat.x * impulse);

            if (_flashRoutine != null) StopCoroutine(_flashRoutine);
            _flashRoutine = StartCoroutine(HitFlash(isHeavy));

            AudioSynthManager.Instance?.PlayDummyImpact(isHeavy);
            GameLoop.Instance?.RecordDummyHit(transform.position + Vector3.up * 1.65f, damage, isHeavy);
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
