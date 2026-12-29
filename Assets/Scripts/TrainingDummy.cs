using System.Collections;
using UnityEngine;

namespace Emberstep
{
    /// <summary>
    /// Responsive Training Dummy for testing light and heavy greatsword melees.
    /// Wobbles with spring physics, flashes on hit, and reports damage/combo to GameLoop.
    /// </summary>
    [RequireComponent(typeof(BoxCollider2D))]
    public class TrainingDummy : MonoBehaviour
    {
        [SerializeField] SpriteRenderer spriteRenderer;

        float _wobbleAngle;
        float _wobbleVelocity;
        Coroutine _flashRoutine;

        void Awake()
        {
            var col = GetComponent<BoxCollider2D>();
            col.isTrigger = true;
            if (spriteRenderer == null) spriteRenderer = GetComponentInChildren<SpriteRenderer>();
        }

        void Update()
        {
            // Spring-damped wobble return
            float spring = -140f * _wobbleAngle;
            float damp = -12f * _wobbleVelocity;
            _wobbleVelocity += (spring + damp) * Time.deltaTime;
            _wobbleAngle += _wobbleVelocity * Time.deltaTime;
            transform.localRotation = Quaternion.Euler(0f, 0f, _wobbleAngle);
        }

        public void TakeHit(int damage, bool isHeavy, int hitDirection)
        {
            _wobbleVelocity = -hitDirection * (isHeavy ? 440f : 230f);

            if (_flashRoutine != null) StopCoroutine(_flashRoutine);
            _flashRoutine = StartCoroutine(HitFlash(isHeavy));

            AudioSynthManager.Instance?.PlayDummyImpact(isHeavy);
            GameLoop.Instance?.RecordDummyHit(transform.position + Vector3.up * 1.4f, damage, isHeavy);
        }

        IEnumerator HitFlash(bool isHeavy)
        {
            if (spriteRenderer == null) yield break;
            spriteRenderer.color = isHeavy ? Palette.SlashHeavyCore : Palette.SlashLight;
            yield return new WaitForSecondsRealtime(isHeavy ? 0.11f : 0.065f);
            spriteRenderer.color = Palette.SpriteNeutral;
        }
    }
}
