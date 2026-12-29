using UnityEngine;

namespace Emberstep
{
    /// <summary>
    /// 3D Camera target proxy: slowly orbits the courtyard centerpiece on the Title screen (~5 deg/s)
    /// and tracks the Hero's upper torso smoothly during gameplay.
    /// </summary>
    public class CameraTargetProxy3D : MonoBehaviour
    {
        [SerializeField] Transform heroTarget;
        [SerializeField] float followHeight = 1.65f;

        public void SetHeroTarget(Transform target) => heroTarget = target;

        void LateUpdate()
        {
            if (heroTarget == null) return;
            Vector3 targetPos = heroTarget.position + Vector3.up * followHeight;
            transform.position = Vector3.Lerp(transform.position, targetPos, Time.unscaledDeltaTime * 14f);
        }
    }
}
