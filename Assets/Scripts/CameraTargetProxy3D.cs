using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace Emberstep
{
    /// <summary>
    /// 3D third-person camera target proxy with mouse + gamepad look, closer exploration framing,
    /// and an intimate shoulder-to-shoulder battle camera when locked on, drawing a weapon, or dueling.
    /// Applies horizontal shoulder offset in camera-relative right space so framing holds at all 360° angles.
    /// </summary>
    public class CameraTargetProxy3D : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] Transform heroTarget;
        [SerializeField] CinemachineOrbitalFollow orbit;
        [SerializeField] float courtyardRadius = 92.0f; // the camera never backs out past the town boundary

        [Header("Mouse & Gamepad Look")]
        [SerializeField] float mouseSensitivityX = 0.16f;
        [SerializeField] float mouseSensitivityY = 0.11f;
        [SerializeField] float gamepadLookSpeed = 150f;
        [SerializeField] float minPitch = -6f;
        [SerializeField] float maxPitch = 46f;
        [SerializeField] float lockTurnSpeed = 5.5f;
        [SerializeField] float lockShoulder = 18f; // degrees off the line between fighters so neither hides the other

        [Header("Explore Camera")]
        [SerializeField] float exploreRadius = 3.0f;
        [SerializeField] float exploreHeight = 1.52f;
        [SerializeField] float exploreShoulder = 0.42f;
        [SerializeField] float explorePitch = 11f;
        [SerializeField] float exploreFov = 56f;

        [Header("Battle Camera")]
        [SerializeField] float battleRadius = 1.75f;
        [SerializeField] float battleHeight = 1.44f;
        [SerializeField] float battleShoulder = 0.72f;
        [SerializeField] float battlePitch = 6.5f;
        [SerializeField] float battleFov = 50f;
        [SerializeField] float modeBlendSpeed = 6.5f;

        [Header("Siege Camera")]
        [SerializeField] float siegeRadius = 3.5f; // further back, to keep a whole ring of demons in view
        [SerializeField] float siegeHeight = 1.62f;
        [SerializeField] float siegeShoulder = 0.5f;
        [SerializeField] float siegeFov = 57f;

        [Header("Dragon Camera")]
        [SerializeField] float dragonRadius = 6.4f; // she is as tall as a house
        [SerializeField] float dragonHeight = 2.3f;
        [SerializeField] float dragonFov = 64f;

        CinemachineCamera _cmCam;
        CinemachineRotationComposer _composer;
        float _yaw;
        float _pitch = 11f;
        float _distance = 3.0f;
        float _battleBlend, _siegeBlend, _dragonBlend;
        bool _wasPlaying;
        readonly RaycastHit[] _camHits = new RaycastHit[12];

        public float CurrentDistance => _distance;
        public float CurrentYaw => _yaw;
        public float CurrentPitch => _pitch;
        public bool InBattleCamera => _battleBlend > 0.5f;

        public void SetHeroTarget(Transform target) => heroTarget = target;

        public void ApplyLookDelta(Vector2 mouseDelta)
        {
            _yaw += mouseDelta.x * mouseSensitivityX;
            _pitch = Mathf.Clamp(_pitch - mouseDelta.y * mouseSensitivityY, minPitch, maxPitch);
        }

        void Awake()
        {
            if (orbit == null) orbit = FindAnyObjectByType<CinemachineOrbitalFollow>();
            if (orbit != null)
            {
                _cmCam = orbit.GetComponent<CinemachineCamera>();
                _composer = orbit.GetComponent<CinemachineRotationComposer>();
                orbit.TargetOffset = new Vector3(0f, 0.12f, 0f);
                orbit.VerticalAxis.Range = new Vector2(-10f, 52f);
            }
            if (_cmCam == null) _cmCam = FindAnyObjectByType<CinemachineCamera>();
            _pitch = explorePitch;
            _distance = exploreRadius;
        }

        void OnDisable()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            _wasPlaying = false;
        }

        void UpdateCursorLock()
        {
            bool playing = (GameLoop.Instance == null || GameLoop.Instance.State == RunState.Running) && Time.timeScale > 0f;
            bool touch = Application.isMobilePlatform || (GameShellUI.Instance != null && GameShellUI.Instance.ShowTouchControls);

            if (!playing || touch)
            {
                if (Cursor.lockState != CursorLockMode.None)
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
                _wasPlaying = false;
                return;
            }

            if (!_wasPlaying)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                _wasPlaying = true;
                return;
            }

            if (Cursor.lockState != CursorLockMode.Locked && Mouse.current != null)
            {
                bool clicked = Mouse.current.leftButton.wasPressedThisFrame || Mouse.current.rightButton.wasPressedThisFrame;
                bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
                if (clicked && !overUi)
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
            }
        }

        void LateUpdate()
        {
            if (heroTarget == null) return;
            UpdateCursorLock();

            float dt = Time.unscaledDeltaTime;
            var hero = PlayerController3D.Hero;
            Transform foe = hero != null ? hero.LockTarget : null;
            bool inBattle = hero != null && (foe != null || hero.WeaponDrawn || (GameLoop.Instance != null && GameLoop.Instance.Duelist != null));

            float blendAlpha = 1f - Mathf.Exp(-modeBlendSpeed * dt);
            _battleBlend = Mathf.Lerp(_battleBlend, inBattle ? 1f : 0f, blendAlpha);

            float targetRadius = Mathf.Lerp(exploreRadius, battleRadius, _battleBlend);
            float targetHeight = Mathf.Lerp(exploreHeight, battleHeight, _battleBlend);
            float targetShoulder = Mathf.Lerp(exploreShoulder, battleShoulder, _battleBlend);
            float targetFov = Mathf.Lerp(exploreFov, battleFov, _battleBlend);

            _siegeBlend = Mathf.Lerp(_siegeBlend, SiegeDirector.IsNight ? 1f : 0f, 1f - Mathf.Exp(-2.5f * dt));
            targetRadius = Mathf.Lerp(targetRadius, siegeRadius, _siegeBlend);
            targetHeight = Mathf.Lerp(targetHeight, siegeHeight, _siegeBlend);
            targetShoulder = Mathf.Lerp(targetShoulder, siegeShoulder, _siegeBlend);
            targetFov = Mathf.Lerp(targetFov, siegeFov, _siegeBlend);

            _dragonBlend = Mathf.Lerp(_dragonBlend, SiegeDirector.Instance != null && SiegeDirector.Instance.Boss is FoxDragon ? 1f : 0f, 1f - Mathf.Exp(-2f * dt));
            targetRadius = Mathf.Lerp(targetRadius, dragonRadius, _dragonBlend);
            targetHeight = Mathf.Lerp(targetHeight, dragonHeight, _dragonBlend);
            targetFov = Mathf.Lerp(targetFov, dragonFov, _dragonBlend);

            Vector3 focus = heroTarget.position;
            if (foe != null)
            {
                Vector3 to = Vector3.ProjectOnPlane(foe.position - heroTarget.position, Vector3.up);
                focus += Vector3.ClampMagnitude(to * 0.16f, 0.9f);
                if (to.magnitude > 1.2f)
                {
                    float targetYaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg - lockShoulder;
                    _yaw = Mathf.LerpAngle(_yaw, targetYaw, 1f - Mathf.Exp(-lockTurnSpeed * dt));
                }
                _pitch = Mathf.Lerp(_pitch, battlePitch, 1f - Mathf.Exp(-5f * dt));
            }
            else if (hero != null && Time.timeScale > 0f)
            {
                if (Mouse.current != null && Cursor.lockState == CursorLockMode.Locked)
                {
                    Vector2 md = Mouse.current.delta.ReadValue();
                    if (md.sqrMagnitude > 0.0001f) ApplyLookDelta(md);
                }
                if (hero.LookInput.sqrMagnitude > 0.0001f)
                {
                    _yaw += hero.LookInput.x * gamepadLookSpeed * dt;
                    _pitch = Mathf.Clamp(_pitch - hero.LookInput.y * (gamepadLookSpeed * 0.65f) * dt, minPitch, maxPitch);
                }
            }

            Quaternion yawRot = Quaternion.Euler(0f, _yaw, 0f);
            Vector3 right = yawRot * Vector3.right;
            // At night the hero is often fought back against a wall, so the shoulder offset stops short of it
            if (_siegeBlend > 0.01f) targetShoulder = Mathf.Max(0f, RoomToward(heroTarget.position + Vector3.up * targetHeight, right, targetShoulder + 0.05f) - 0.05f);
            Vector3 desiredPos = focus + Vector3.up * targetHeight + right * targetShoulder;
            transform.position = Vector3.Lerp(transform.position, desiredPos, 1f - Mathf.Exp(-(inBattle ? 16f : 14f) * dt));
            transform.rotation = yawRot;

            if (_composer != null)
                _composer.TargetOffset = new Vector3(0f, Mathf.Lerp(-0.04f, -0.02f, _battleBlend), Mathf.Lerp(0.9f, 1.5f, _battleBlend));
            if (_cmCam != null)
            {
                var lens = _cmCam.Lens;
                lens.FieldOfView = Mathf.Lerp(lens.FieldOfView, targetFov, 1f - Mathf.Exp(-6f * dt));
                _cmCam.Lens = lens;
            }
            if (orbit == null) return;

            // Keep inside the outer town boundary
            Vector3 back = yawRot * Vector3.back;
            Vector3 at = Vector3.ProjectOnPlane(transform.position, Vector3.up);
            float along = Vector3.Dot(at, back);
            float room = -along + Mathf.Sqrt(Mathf.Max(0f, along * along + courtyardRadius * courtyardRadius - at.sqrMagnitude));
            float want = Mathf.Clamp(room, 1.15f, targetRadius);

            // Keep the camera out of tight alley walls, eaves, and stalls while ignoring fighters and passers-by
            Vector3 castOrigin = heroTarget.position + Vector3.up * targetHeight;
            Vector3 castDir = Quaternion.Euler(_pitch, _yaw, 0f) * Vector3.back;
            float closest = RoomToward(castOrigin, castDir, want);
            float nearest = 1.05f;
            if (_siegeBlend > 0.01f)
            {
                closest = Mathf.Min(closest, RoomToward(castOrigin + right * targetShoulder, castDir, want));
                nearest = 0.55f;
            }
            want = Mathf.Min(want, Mathf.Max(nearest, closest - 0.14f));

            _distance = Mathf.Lerp(_distance, want, 1f - Mathf.Exp(-(want < _distance ? 16f : 5f) * dt));
            orbit.Radius = _distance;
            orbit.HorizontalAxis.Value = Mathf.DeltaAngle(0f, _yaw);
            float wallLift = Mathf.Lerp(10f, 0f, Mathf.InverseLerp(1.05f, targetRadius, _distance));
            orbit.VerticalAxis.Value = Mathf.Clamp(_pitch + wallLift, minPitch, maxPitch);
        }

        /// <summary>How far a small ball can travel before it meets something solid. Fighters and passers-by don't count.</summary>
        float RoomToward(Vector3 from, Vector3 direction, float distance)
        {
            int hitCount = Physics.SphereCastNonAlloc(from, 0.25f, direction, _camHits, distance, ~0, QueryTriggerInteraction.Ignore);
            float closest = distance;
            for (int i = 0; i < hitCount; i++)
            {
                var col = _camHits[i].collider;
                if (col == null) continue;
                var tr = col.transform;
                if (tr.IsChildOf(heroTarget) || tr.GetComponentInParent<Fighter>() != null || tr.GetComponentInParent<Townsfolk>() != null) continue;
                if (_camHits[i].distance < closest) closest = _camHits[i].distance;
            }
            return closest;
        }
    }
}
