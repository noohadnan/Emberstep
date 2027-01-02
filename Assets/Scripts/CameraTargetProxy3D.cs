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

        CinemachineCamera _cmCam;
        CinemachineRotationComposer _composer;
        float _yaw;
        float _pitch = 11f;
        float _distance = 3.0f;
        float _battleBlend, _sunfall, _pairBlend, _lead, _rush;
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

            // Give a locked pair room for the whole arc and the defender's recoil.
            float separation = foe != null ? Vector3.Distance(foe.position, heroTarget.position) : 0f;
            _pairBlend = Mathf.Lerp(_pairBlend, foe != null ? 1f : 0f, 1f - Mathf.Exp(-10f * dt));
            float roomForCut = _pairBlend * (1.25f + Mathf.Clamp(separation - 2f, 0f, 4f) * .14f);
            float targetRadius = Mathf.Lerp(exploreRadius, battleRadius + roomForCut, _battleBlend);
            float targetHeight = Mathf.Lerp(exploreHeight, battleHeight, _battleBlend);
            float targetShoulder = Mathf.Lerp(exploreShoulder, battleShoulder, _battleBlend);
            float targetFov = Mathf.Lerp(exploreFov, battleFov, _battleBlend);

            Vector3 focus = heroTarget.position;
            // Frame the direction of travel without inheriting every footfall or impact.
            float drift = hero != null && hero.CurrentMove?.Sunfall != true ? hero.LocalStride.x : 0f;
            _lead = Mathf.Lerp(_lead, Mathf.Clamp(drift * .082f, -.25f, .25f), 1f - Mathf.Exp(-7f * dt));
            targetShoulder *= 1f - .45f * _pairBlend;
            targetHeight -= .22f * _pairBlend;
            targetFov += 4f * _pairBlend;
            if (foe != null)
            {
                Vector3 to = Vector3.ProjectOnPlane(foe.position - heroTarget.position, Vector3.up);
                focus += Vector3.ClampMagnitude(to * 0.28f, 1.35f);
                focus += heroTarget.right * _lead;
                if (to.magnitude > .65f)
                {
                    float targetYaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg - lockShoulder - 13f;
                    float speed = lockTurnSpeed + Mathf.Min(Mathf.Abs(drift), 3.2f);
                    float turn = Mathf.DeltaAngle(_yaw, targetYaw) * (1f - Mathf.Exp(-speed * dt));
                    _yaw += Mathf.Clamp(turn, -205f * dt, 205f * dt);
                }
                _pitch = Mathf.Lerp(_pitch, battlePitch, 1f - Mathf.Exp(-5f * dt));
            }
            else if (hero != null && Time.timeScale > 0f)
            {
                if (!hero.MouseOnBlade && Mouse.current != null && Cursor.lockState == CursorLockMode.Locked)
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

            // Open up during the draw. Keep the same lens through every cut and the slam.
            bool casting = hero != null && hero.CurrentMove?.Sunfall == true;
            _sunfall = Mathf.Lerp(_sunfall, casting ? 1f : 0f, 1f - Mathf.Exp(-(casting ? 10f : 5f) * dt));
            float yaw = _yaw - _sunfall * (foe != null ? 19f : 12f);
            float pitch = Mathf.Lerp(_pitch, 10f, _sunfall);
            targetFov = Mathf.Lerp(targetFov, 61f, _sunfall);
            targetRadius = Mathf.Lerp(targetRadius, 4.7f, _sunfall);
            targetShoulder *= 1f - _sunfall;
            // Open the frame for the pass and keep both shoulders in view between repeated dashes.
            bool rushing = hero != null && hero.Flashing;
            _rush = Mathf.Lerp(_rush, rushing ? 1f : 0f, 1f - Mathf.Exp(-(rushing ? 17f : 5f) * dt));
            targetRadius += 1.63f * _rush;
            targetFov += 9f * _rush;
            targetShoulder *= 1f - _rush;
            pitch += 6f * _rush;
            float bank = 0f;
            if (casting && hero.Combo.Active)
            {
                var combo = hero.Combo;
                Vector3 other = combo.Victim.position;
                float w = combo.Framing;
                Vector3 middle = Vector3.Lerp(heroTarget.position, other, 0.63f + 0.12f * combo.Descent);
                // Lead the drop so camera damping does not leave the landing below the frame.
                middle.y -= 1.32f * Mathf.Sin(Mathf.PI * combo.Descent);
                focus = Vector3.Lerp(focus, middle, w);
                float heading = Mathf.Atan2(combo.Direction.x, combo.Direction.z) * Mathf.Rad2Deg;
                yaw = Mathf.LerpAngle(yaw, heading - 51f - 20f * combo.Follow + 17f * combo.Descent + combo.Bank * .64f, w);
                pitch = Mathf.Lerp(pitch, 3f + 6f * combo.Follow + 17f * combo.Descent, w);
                float split = Mathf.Abs(other.y - heroTarget.position.y);
                targetRadius = Mathf.Lerp(targetRadius, 5.8f + split * .48f + combo.Descent * 1.3f, w);
                targetHeight = Mathf.Lerp(targetHeight, 1.03f, w);
                targetShoulder *= 1f - w;
                float close = combo.Follow * (1f - combo.Descent);
                bank = combo.Bank * close * w * .55f;
            }
            if (hero != null && hero.Channeling)
            {
                casting = true;
                float w = Mathf.SmoothStep(0f, 1f, hero.RitualAge / .51f) *
                    (1f - Mathf.SmoothStep(0f, 1f, (hero.ImpactAge - .12f) / (hero.Quake ? 1.15f : .68f)));
                float rise = hero.Lift, fall = Mathf.Sqrt(hero.Drop);
                Vector3 axis = hero.Epicenter - hero.Anchor;
                float heading = Mathf.Atan2(axis.x, axis.z) * Mathf.Rad2Deg;
                Vector3 middle = Vector3.Lerp(heroTarget.position, hero.Epicenter + Vector3.up * hero.Altitude, .58f + fall * .15f);
                if (!hero.Quake)
                {
                    Vector3 lip = hero.WaveFront + heroTarget.forward * .61f + Vector3.up * (1.26f * rise * (1-fall));
                    middle = Vector3.Lerp(heroTarget.position, lip, .78f + fall * .14f);
                    w = Mathf.SmoothStep(0,1,hero.RitualAge/.94f) * (1f-Mathf.SmoothStep(0,1,(hero.ImpactAge-.12f)/.68f));
                }
                focus = Vector3.Lerp(focus, middle, w);
                float orbitAngle = hero.Quake ? -49f - 23f * rise : -64f - 59f * rise;
                yaw = Mathf.LerpAngle(yaw, heading + orbitAngle, w);
                pitch = Mathf.Lerp(pitch, (hero.Quake ? 12f - rise * 20f : 8f) + 24f * hero.Drop, w);
                targetRadius = Mathf.Lerp(targetRadius, 4.14f + axis.magnitude * .49f +
                    (hero.Quake ? 3.26f : 1.35f) * rise - .48f * fall, w);
                if (!hero.Quake)
                    targetRadius = Mathf.Lerp(targetRadius, 6.1f+rise*5.15f, w);
                else
                    targetRadius += w * (.72f*rise - 1.25f*fall + 1.75f*Mathf.SmoothStep(0,1,hero.ImpactAge/.26f));
                if (hero.Quake)
                {
                    // Show the jaws edge-on with the captive in the opening.
                    float grip = w * rise * (1f - fall);
                    focus = Vector3.Lerp(focus, hero.Epicenter + Vector3.up * hero.Altitude, .8f * grip);
                    targetRadius = Mathf.Lerp(targetRadius, 8.7f, grip);
                    pitch = Mathf.Lerp(pitch, 1f, grip);
                }
                targetHeight = Mathf.Lerp(targetHeight, 1.07f + .32f * rise * (1f - fall), w);
                targetShoulder *= 1f - w;
                targetFov += w * (5f * fall + 3f * rise);
                bank = w * rise * (1f - fall) * (hero.Quake ? -3f : 5f);
            }
            Quaternion yawRot = Quaternion.Euler(0f, yaw, 0f);
            Vector3 right = yawRot * Vector3.right;
            Vector3 desiredPos = focus + Vector3.up * targetHeight + right * targetShoulder;
            transform.position = Vector3.Lerp(transform.position, desiredPos, 1f - Mathf.Exp(-(inBattle ? 16f : 14f) * dt));
            transform.rotation = yawRot;

            if (_composer != null)
                _composer.TargetOffset = new Vector3(0f, Mathf.Lerp(-0.04f, -0.02f, _battleBlend), Mathf.Lerp(0.9f, 1.5f, _battleBlend) * (1f - _sunfall));
            if (_cmCam != null)
            {
                var lens = _cmCam.Lens;
                float punch = FeelAndVfxManager.Instance != null ? FeelAndVfxManager.Instance.CameraPunch * (1f - _sunfall) : 0f;
                lens.Dutch = bank;
                lens.FieldOfView = Mathf.Lerp(lens.FieldOfView, targetFov - punch * 6f, 1f - Mathf.Exp(-(punch > 0.1f ? 17f : 6f) * dt));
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
            Vector3 castOrigin = (casting ? focus : heroTarget.position) + Vector3.up * targetHeight;
            Vector3 castDir = Quaternion.Euler(pitch, yaw, 0f) * Vector3.back;
            int hitCount = Physics.SphereCastNonAlloc(castOrigin, 0.25f, castDir, _camHits, want, ~0, QueryTriggerInteraction.Ignore);
            float closest = want;
            for (int i = 0; i < hitCount; i++)
            {
                var col = _camHits[i].collider;
                if (col == null) continue;
                var tr = col.transform;
                if (tr.IsChildOf(heroTarget) || tr.GetComponentInParent<Fighter>() != null || tr.GetComponentInParent<Townsfolk>() != null
                    || tr.GetComponentInParent<TrainingDummy3D>() != null) continue;
                if (_camHits[i].distance < closest) closest = _camHits[i].distance;
            }
            want = Mathf.Min(want, Mathf.Max(1.05f, closest - 0.14f));

            _distance = Mathf.Lerp(_distance, want, 1f - Mathf.Exp(-(casting ? 14f : want < _distance ? 16f : 5f) * dt));
            orbit.Radius = _distance;
            orbit.HorizontalAxis.Value = Mathf.DeltaAngle(0f, yaw);
            float wallLift = Mathf.Lerp(10f, 0f, Mathf.InverseLerp(1.05f, targetRadius, _distance));
            orbit.VerticalAxis.Value = Mathf.Clamp(pitch + wallLift, minPitch, maxPitch);
        }
    }
}
