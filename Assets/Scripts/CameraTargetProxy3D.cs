using Unity.Cinemachine;
using UnityEngine;

namespace Emberstep
{
    /// <summary>
    /// 3D camera target proxy: follows the hero's upper torso. With a target locked it swings the camera round behind the
    /// hero and leans the framing toward the opponent, so both fighters stay in view; a gamepad's right stick turns it freely.
    /// </summary>
    public class CameraTargetProxy3D : MonoBehaviour
    {
        [SerializeField] Transform heroTarget;
        [SerializeField] float followHeight = 1.65f;
        [SerializeField] CinemachineOrbitalFollow orbit;
        [SerializeField] float lockTurnSpeed = 4.5f;
        [SerializeField] float lockShoulder = 15f; // degrees off the line between the fighters, so neither hides the other
        [SerializeField] float lookSpeed = 150f;

        [SerializeField] float cameraRadius = 4.7f;
        [SerializeField] float cameraPitch = 13f;
        [SerializeField] float courtyardRadius = 14.0f; // the camera never backs out through the walls

        float _yaw, _distance = 4.7f;

        public void SetHeroTarget(Transform target) => heroTarget = target;

        void LateUpdate()
        {
            if (heroTarget == null) return;
            float dt = Time.unscaledDeltaTime;
            Vector3 focus = heroTarget.position;
            var hero = PlayerController3D.Hero;
            Transform foe = hero != null ? hero.LockTarget : null;
            if (foe != null)
            {
                Vector3 to = Vector3.ProjectOnPlane(foe.position - heroTarget.position, Vector3.up);
                focus += Vector3.ClampMagnitude(to * 0.22f, 1.4f);
                if (to.magnitude > 1.2f) _yaw = Mathf.LerpAngle(_yaw, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg - lockShoulder, 1f - Mathf.Exp(-lockTurnSpeed * dt));
            }
            else if (hero != null && Time.timeScale > 0f) _yaw += hero.LookInput.x * lookSpeed * dt;

            transform.position = Vector3.Lerp(transform.position, focus + Vector3.up * followHeight, dt * (foe != null ? 8f : 14f));
            transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
            if (orbit == null) return;

            // Distance from here to the courtyard's edge along the way the camera sits; it closes in and rises when that runs short
            Vector3 back = transform.rotation * Vector3.back, at = Vector3.ProjectOnPlane(transform.position, Vector3.up);
            float along = Vector3.Dot(at, back), room = -along + Mathf.Sqrt(Mathf.Max(0f, along * along + courtyardRadius * courtyardRadius - at.sqrMagnitude));
            float want = Mathf.Clamp(room, 1.9f, cameraRadius);
            _distance = Mathf.Lerp(_distance, want, 1f - Mathf.Exp(-(want < _distance ? 14f : 3f) * dt));
            orbit.Radius = _distance;
            orbit.HorizontalAxis.Value = Mathf.DeltaAngle(0f, _yaw);
            orbit.VerticalAxis.Value = Mathf.Lerp(44f, cameraPitch, Mathf.InverseLerp(1.9f, cameraRadius, _distance));
        }
    }
}
