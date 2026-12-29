using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace Emberstep
{
    /// <summary>
    /// 3D articulated greatsword warrior controller for the circular Japanese courtyard sandbox.
    /// Features camera-relative 360 movement, procedural gait & limb swing, fluid breathing idle,
    /// secondary scarf lag, jump/land squash, 3D Dead Cells tucked dodge roll, alternating front
    /// side-to-side light slashes, and behind-the-back full circular overhead heavy slam with
    /// glowing blade trail, subtle screen shake, and deep resonant ground impact.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController3D : MonoBehaviour
    {
        [Header("Movement & Roll")]
        [SerializeField] float moveSpeed = 7.2f;
        [SerializeField] float turnSpeed = 14f;
        [SerializeField] float jumpSpeed = 9.2f;
        [SerializeField] float gravity = -24f;
        [SerializeField] float rollSpeed = 12.2f;
        [SerializeField] float rollDuration = 0.38f;
        [SerializeField] float rollCooldown = 0.16f;
        [SerializeField] float arenaRadius = 15.0f;

        [Header("Combat")]
        [SerializeField] int lightDamage = 28;
        [SerializeField] int heavyDamage = 95;
        [SerializeField] float lightRange = 3.2f;
        [SerializeField] float heavyRange = 4.0f;

        [Header("Procedural Motion Tunables")]
        [SerializeField] float stepFreq = 2.6f;
        [SerializeField] float bobAmp = 0.09f;

        [Header("Articulated Rig References")]
        [SerializeField] Transform visualRoot;
        [SerializeField] Transform torso;
        [SerializeField] Transform head;
        [SerializeField] Transform leftArm;
        [SerializeField] Transform rightArm;
        [SerializeField] Transform leftLeg;
        [SerializeField] Transform rightLeg;
        [SerializeField] Transform scarfSeg1;
        [SerializeField] Transform scarfSeg2;
        [SerializeField] Transform swordPivot;
        [SerializeField] TrailRenderer swordTrail;

        CharacterController _cc;
        InputAction _moveAction;
        InputAction _jumpAction;
        InputAction _lightAttackAction;
        InputAction _heavyAttackAction;
        InputAction _rollAction;
        InputAction _cancelAction;

        Vector2 _moveInput;
        Vector3 _velocity;
        float _gaitBlend;
        float _gaitPhase;
        float _rollCooldownTimer;
        float _squashTimer;
        bool _wasGrounded;
        int _lightComboSide = 1;
        float _scarfLagYaw;

        bool _pendingLight;
        bool _pendingHeavy;
        bool _pendingRoll;

        public HeroActionState CurrentAction { get; private set; } = HeroActionState.Idle;
        public bool IsGrounded => _cc != null && _cc.isGrounded;
        public float GaitBlend => _gaitBlend;
        public float GaitPhase => _gaitPhase;
        public Transform VisualRoot => visualRoot != null ? visualRoot : transform;

        void Awake()
        {
            _cc = GetComponent<CharacterController>();
            if (swordTrail != null) swordTrail.emitting = false;
        }

        void OnEnable()
        {
            var actions = InputSystem.actions;
            if (actions == null) return;

            _moveAction = actions.FindAction("Player/Move");
            _jumpAction = actions.FindAction("Player/Jump");
            _lightAttackAction = actions.FindAction("Player/Attack");
            _heavyAttackAction = actions.FindAction("Player/Interact");
            _rollAction = actions.FindAction("Player/Sprint");
            _cancelAction = actions.FindAction("UI/Cancel");

            if (_moveAction != null) { _moveAction.performed += OnMove; _moveAction.canceled += OnMoveCancel; _moveAction.Enable(); }
            if (_jumpAction != null) { _jumpAction.performed += OnJump; _jumpAction.Enable(); }
            if (_lightAttackAction != null) { _lightAttackAction.performed += OnLightAction; _lightAttackAction.Enable(); }
            if (_heavyAttackAction != null) { _heavyAttackAction.performed += OnHeavyAction; _heavyAttackAction.Enable(); }
            if (_rollAction != null) { _rollAction.performed += OnRollAction; _rollAction.Enable(); }
            if (_cancelAction != null) { _cancelAction.performed += OnCancelAction; _cancelAction.Enable(); }
        }

        void OnDisable()
        {
            if (_moveAction != null) { _moveAction.performed -= OnMove; _moveAction.canceled -= OnMoveCancel; }
            if (_jumpAction != null) _jumpAction.performed -= OnJump;
            if (_lightAttackAction != null) _lightAttackAction.performed -= OnLightAction;
            if (_heavyAttackAction != null) _heavyAttackAction.performed -= OnHeavyAction;
            if (_rollAction != null) _rollAction.performed -= OnRollAction;
            if (_cancelAction != null) _cancelAction.performed -= OnCancelAction;
        }

        void OnMove(InputAction.CallbackContext ctx) => SetMoveInput(ctx.ReadValue<Vector2>());
        void OnMoveCancel(InputAction.CallbackContext ctx) => SetMoveInput(Vector2.zero);
        void OnJump(InputAction.CallbackContext ctx) => TriggerJump();
        void OnLightAction(InputAction.CallbackContext ctx) => _pendingLight = true;
        void OnHeavyAction(InputAction.CallbackContext ctx) => _pendingHeavy = true;
        void OnRollAction(InputAction.CallbackContext ctx) => _pendingRoll = true;

        void OnCancelAction(InputAction.CallbackContext ctx)
        {
            if (GameLoop.Instance != null && (GameLoop.Instance.State == RunState.Running || GameLoop.Instance.State == RunState.Paused))
                GameLoop.Instance.TogglePause();
        }

        public void SetMoveInput(Vector2 input) => _moveInput = input;

        public void TriggerJump()
        {
            if (GameLoop.Instance != null && GameLoop.Instance.State == RunState.Ready)
            {
                GameLoop.Instance.StartRun();
                return;
            }
            if (GameLoop.Instance == null || GameLoop.Instance.State != RunState.Running) return;
            if (CurrentAction == HeroActionState.Roll || CurrentAction == HeroActionState.LightMelee || CurrentAction == HeroActionState.HeavyMelee) return;
            if (_cc.isGrounded)
            {
                _velocity.y = jumpSpeed;
                FeelAndVfxManager.Instance?.PlayJumpPuff(transform.position);
            }
        }

        public void TriggerLightMelee()
        {
            if (GameLoop.Instance == null || GameLoop.Instance.State != RunState.Running) return;
            if (CurrentAction == HeroActionState.Roll || CurrentAction == HeroActionState.LightMelee || CurrentAction == HeroActionState.HeavyMelee) return;
            StartCoroutine(DoLightMelee());
        }

        public void TriggerHeavyMelee()
        {
            if (GameLoop.Instance == null || GameLoop.Instance.State != RunState.Running) return;
            if (CurrentAction == HeroActionState.Roll || CurrentAction == HeroActionState.LightMelee || CurrentAction == HeroActionState.HeavyMelee) return;
            StartCoroutine(DoHeavyMelee());
        }

        public void TriggerRoll()
        {
            if (GameLoop.Instance == null || GameLoop.Instance.State != RunState.Running) return;
            if (_rollCooldownTimer > 0f || CurrentAction == HeroActionState.Roll) return;
            if (CurrentAction == HeroActionState.LightMelee || CurrentAction == HeroActionState.HeavyMelee) return;
            StartCoroutine(DoRoll());
        }

        void Update()
        {
            if (_rollCooldownTimer > 0f) _rollCooldownTimer -= Time.deltaTime;
            if (_squashTimer > 0f) _squashTimer -= Time.deltaTime;

            bool pointerOverUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            if (_pendingLight) { _pendingLight = false; if (!pointerOverUi) TriggerLightMelee(); }
            if (_pendingHeavy) { _pendingHeavy = false; if (!pointerOverUi) TriggerHeavyMelee(); }
            if (_pendingRoll) { _pendingRoll = false; TriggerRoll(); }

            if (GameLoop.Instance == null || GameLoop.Instance.State != RunState.Running)
            {
                UpdateProceduralMotion(0f);
                return;
            }

            Vector3 moveDir = GetCameraRelativeDirection(_moveInput);
            bool inCombat = CurrentAction == HeroActionState.LightMelee || CurrentAction == HeroActionState.HeavyMelee;

            Vector3 horizontalVel;
            if (CurrentAction == HeroActionState.Roll)
            {
                horizontalVel = transform.forward * rollSpeed;
            }
            else if (inCombat)
            {
                horizontalVel = Vector3.zero;
            }
            else
            {
                horizontalVel = moveDir * moveSpeed;
                if (moveDir.sqrMagnitude > 0.01f)
                {
                    Quaternion targetRot = Quaternion.LookRotation(moveDir, Vector3.up);
                    transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * turnSpeed);
                }
            }

            if (_cc.isGrounded && _velocity.y < 0f) _velocity.y = -2f;
            _velocity.y += gravity * Time.deltaTime;

            Vector3 motion = (horizontalVel + Vector3.up * _velocity.y) * Time.deltaTime;
            _cc.Move(motion);

            // Soft circular arena clamp inside the courtyard walls
            Vector2 flat = new Vector2(transform.position.x, transform.position.z);
            if (flat.magnitude > arenaRadius)
            {
                flat = flat.normalized * arenaRadius;
                _cc.enabled = false;
                transform.position = new Vector3(flat.x, transform.position.y, flat.y);
                _cc.enabled = true;
            }

            if (_cc.isGrounded && !_wasGrounded && _velocity.y <= 0f)
            {
                _squashTimer = 0.12f;
                FeelAndVfxManager.Instance?.PlayLandPuff(transform.position);
            }
            _wasGrounded = _cc.isGrounded;

            if (!inCombat && CurrentAction != HeroActionState.Roll)
            {
                float speedN = horizontalVel.magnitude / Mathf.Max(0.1f, moveSpeed);
                CurrentAction = !_cc.isGrounded ? HeroActionState.Jump : (speedN > 0.1f ? HeroActionState.Run : HeroActionState.Idle);
                UpdateProceduralMotion(speedN);
            }
            else
            {
                UpdateScarfSecondary(horizontalVel.magnitude / moveSpeed);
            }
        }

        Vector3 GetCameraRelativeDirection(Vector2 input)
        {
            if (input.sqrMagnitude < 0.001f) return Vector3.zero;
            var cam = Camera.main;
            if (cam == null) return new Vector3(input.x, 0f, input.y).normalized;
            Vector3 fwd = cam.transform.forward; fwd.y = 0f; fwd.Normalize();
            Vector3 right = cam.transform.right; right.y = 0f; right.Normalize();
            return (fwd * input.y + right * input.x).normalized;
        }

        void UpdateProceduralMotion(float speedN)
        {
            // Smooth settle into idle breathing (never hard-freezes)
            _gaitBlend = Mathf.MoveTowards(_gaitBlend, speedN, Time.deltaTime * 4.5f);
            _gaitPhase += Time.deltaTime * stepFreq * Mathf.PI * 2f * Mathf.Max(0.35f, _gaitBlend);

            float sinGait = Mathf.Sin(_gaitPhase);
            float breath = Mathf.Sin(Time.time * 2.6f);

            if (visualRoot != null)
            {
                float bobY = Mathf.Abs(sinGait) * bobAmp * _gaitBlend + breath * 0.018f * (1f - _gaitBlend);
                visualRoot.localPosition = new Vector3(0f, bobY, 0f);

                Vector3 targetScale = Vector3.one;
                if (_squashTimer > 0f) targetScale = new Vector3(1.12f, 0.85f, 1.12f);
                else if (!_cc.isGrounded && _velocity.y > 0.5f) targetScale = new Vector3(0.92f, 1.10f, 0.92f);
                visualRoot.localScale = Vector3.Lerp(visualRoot.localScale, targetScale, Time.deltaTime * 16f);

                float leanPitch = 8.5f * _gaitBlend;
                float rollSway = sinGait * 2.5f * _gaitBlend;
                visualRoot.localRotation = Quaternion.Lerp(visualRoot.localRotation, Quaternion.Euler(leanPitch, 0f, rollSway), Time.deltaTime * 14f);
            }

            if (torso != null)
                torso.localScale = new Vector3(1f - breath * 0.015f, 1f + breath * 0.025f, 1f);

            // Opposing limb swing
            float legSwing = sinGait * 34f * _gaitBlend;
            float armSwing = sinGait * 26f * _gaitBlend;
            if (leftLeg != null) leftLeg.localRotation = Quaternion.Euler(legSwing, 0f, 0f);
            if (rightLeg != null) rightLeg.localRotation = Quaternion.Euler(-legSwing, 0f, 0f);
            if (leftArm != null) leftArm.localRotation = Quaternion.Euler(-armSwing, 0f, 8f);
            if (rightArm != null) rightArm.localRotation = Quaternion.Euler(armSwing, 0f, -8f);

            // Greatsword resting diagonally across back
            if (swordPivot != null)
            {
                swordPivot.localPosition = Vector3.Lerp(swordPivot.localPosition, new Vector3(0.18f, 1.32f, -0.26f), Time.deltaTime * 14f);
                swordPivot.localRotation = Quaternion.Slerp(swordPivot.localRotation, Quaternion.Euler(22f + breath * 2f, 0f, 38f), Time.deltaTime * 14f);
            }

            UpdateScarfSecondary(_gaitBlend);
        }

        void UpdateScarfSecondary(float speedN)
        {
            float flutter = Mathf.Sin(Time.time * (3.5f + speedN * 6f)) * (7f + speedN * 14f);
            float trailPitch = 18f + speedN * 48f;
            _scarfLagYaw = Mathf.Lerp(_scarfLagYaw, flutter, Time.deltaTime * 10f);
            if (scarfSeg1 != null) scarfSeg1.localRotation = Quaternion.Euler(trailPitch, _scarfLagYaw, 0f);
            if (scarfSeg2 != null) scarfSeg2.localRotation = Quaternion.Euler(trailPitch * 0.45f, _scarfLagYaw * 1.35f, 0f);
        }

        IEnumerator DoRoll()
        {
            CurrentAction = HeroActionState.Roll;
            AudioSynthManager.Instance?.PlayDodgeRoll();
            FeelAndVfxManager.Instance?.PlayLandPuff(transform.position);

            if (leftLeg != null) leftLeg.localRotation = Quaternion.Euler(-65f, 0f, 0f);
            if (rightLeg != null) rightLeg.localRotation = Quaternion.Euler(-65f, 0f, 0f);
            if (leftArm != null) leftArm.localRotation = Quaternion.Euler(-55f, 0f, 20f);
            if (rightArm != null) rightArm.localRotation = Quaternion.Euler(-55f, 0f, -20f);

            float elapsed = 0f;
            while (elapsed < rollDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / rollDuration);
                if (visualRoot != null)
                {
                    float arcY = Mathf.Sin(t * Mathf.PI) * 0.45f;
                    visualRoot.localPosition = new Vector3(0f, 0.55f + arcY, 0f);
                    visualRoot.localRotation = Quaternion.Euler(360f * t, 0f, 0f);
                }
                yield return null;
            }

            if (visualRoot != null)
            {
                visualRoot.localPosition = Vector3.zero;
                visualRoot.localRotation = Quaternion.identity;
            }
            _squashTimer = 0.10f;
            _rollCooldownTimer = rollCooldown;
            CurrentAction = HeroActionState.Idle;
        }

        IEnumerator DoLightMelee()
        {
            CurrentAction = HeroActionState.LightMelee;
            _lightComboSide = -_lightComboSide;

            // Wind-up to one side
            float startYaw = _lightComboSide > 0 ? -95f : 95f;
            float endYaw = _lightComboSide > 0 ? 105f : -105f;
            swordPivot.localPosition = new Vector3(0f, 1.20f, 0.35f);
            swordPivot.localRotation = Quaternion.Euler(86f, startYaw, 0f);
            if (visualRoot != null) visualRoot.localRotation = Quaternion.Euler(6f, startYaw * 0.25f, 0f);
            yield return new WaitForSeconds(0.06f);

            // Crisp horizontal side-to-side slash across front
            AudioSynthManager.Instance?.PlayLightSwing();
            if (swordTrail != null)
            {
                swordTrail.startColor = Palette.SlashLight;
                swordTrail.endColor = Palette.WithAlpha(Palette.SlashLight, 0f);
                swordTrail.Clear();
                swordTrail.emitting = true;
            }

            bool hitApplied = false;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.16f)
            {
                float e = Ease.OutCubic(t);
                float yaw = Mathf.Lerp(startYaw, endYaw, e);
                swordPivot.localRotation = Quaternion.Euler(86f, yaw, 0f);
                if (visualRoot != null) visualRoot.localRotation = Quaternion.Euler(10f, yaw * 0.22f, 0f);
                if (!hitApplied && t >= 0.38f)
                {
                    hitApplied = true;
                    ApplyMeleeHit(lightRange, lightDamage, isHeavy: false);
                }
                yield return null;
            }

            if (swordTrail != null) swordTrail.emitting = false;
            yield return new WaitForSeconds(0.07f);
            if (visualRoot != null) visualRoot.localRotation = Quaternion.identity;
            CurrentAction = HeroActionState.Idle;
        }

        IEnumerator DoHeavyMelee()
        {
            CurrentAction = HeroActionState.HeavyMelee;

            // Phase 1: Pull the colossal greatsword low BEHIND the hero's back
            AudioSynthManager.Instance?.PlayHeavyWindup();
            swordPivot.localPosition = new Vector3(0f, 1.25f, 0.10f);
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.26f)
            {
                float e = Ease.OutCubic(t);
                swordPivot.localRotation = Quaternion.Euler(Mathf.Lerp(20f, -135f, e), 0f, 0f);
                if (visualRoot != null) visualRoot.localRotation = Quaternion.Euler(Mathf.Lerp(0f, -14f, e), 0f, 0f);
                yield return null;
            }

            // Phase 2: Full circular overhead 3D arc (-135° behind -> 0° overhead -> +102° ground slam in front!)
            AudioSynthManager.Instance?.PlayHeavySwingWhoosh();
            if (swordTrail != null)
            {
                swordTrail.startColor = Palette.SlashHeavyCore;
                swordTrail.endColor = Palette.WithAlpha(Palette.SlashHeavyEdge, 0f);
                swordTrail.Clear();
                swordTrail.emitting = true;
            }

            bool hitApplied = false;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.22f)
            {
                float e = t * t;
                float pitch = Mathf.Lerp(-135f, 102f, e);
                swordPivot.localPosition = new Vector3(0f, 1.28f, Mathf.Lerp(0.10f, 0.55f, e));
                swordPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
                if (visualRoot != null) visualRoot.localRotation = Quaternion.Euler(Mathf.Lerp(-14f, 16f, e), 0f, 0f);

                if (!hitApplied && t >= 0.65f)
                {
                    hitApplied = true;
                    ApplyMeleeHit(heavyRange, heavyDamage, isHeavy: true);
                }
                yield return null;
            }

            // Phase 3: Ground slam! Deep impact audio + subtle Cinemachine screen shake + dust/sparks
            Vector3 impactPos = transform.position + transform.forward * 3.1f + Vector3.up * 0.08f;
            AudioSynthManager.Instance?.PlayHeavyGroundImpact();
            GameLoop.Instance?.NotifyHeavyGroundSlam(impactPos);

            yield return new WaitForSeconds(0.08f);
            if (swordTrail != null) swordTrail.emitting = false;
            yield return new WaitForSeconds(0.20f);

            if (visualRoot != null) visualRoot.localRotation = Quaternion.identity;
            CurrentAction = HeroActionState.Idle;
        }

        void ApplyMeleeHit(float range, int damage, bool isHeavy)
        {
            Vector3 center = transform.position + transform.forward * (range * 0.55f) + Vector3.up * 1.1f;
            var hits = Physics.OverlapSphere(center, range * 0.62f);
            foreach (var h in hits)
            {
                var dummy = h.GetComponentInParent<TrainingDummy3D>();
                if (dummy != null)
                {
                    dummy.TakeHit(damage, isHeavy, transform.forward);
                    break;
                }
            }
        }
    }
}
