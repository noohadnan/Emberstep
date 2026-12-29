using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace Emberstep
{
    public enum HeroActionState
    {
        Idle,
        Run,
        Jump,
        Roll,
        LightMelee,
        HeavyMelee
    }

    /// <summary>
    /// Death's Gambit / Dead Cells / Astral Ascent inspired 2D greatsword combat controller.
    /// Features fluid standing idle, run, jump, Dead Cells tucked dodge roll, front side-to-side
    /// light melee combo, and behind-the-back circular overhead heavy melee slam with trail & shake.
    /// Uses Input System actions only (no direct device polling).
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(CapsuleCollider2D))]
    public class PlayerController2D : MonoBehaviour
    {
        [Header("Movement & Roll")]
        [SerializeField] float moveSpeed = 7.6f;
        [SerializeField] float jumpVelocity = 12.8f;
        [SerializeField] float rollSpeed = 12.6f;
        [SerializeField] float rollDuration = 0.34f;
        [SerializeField] float rollCooldown = 0.16f;
        [SerializeField] float fallGravityMultiplier = 1.65f;

        [Header("Combat")]
        [SerializeField] int lightDamage = 28;
        [SerializeField] int heavyDamage = 95;
        [SerializeField] float lightRange = 2.9f;
        [SerializeField] float heavyRange = 3.6f;

        [Header("References")]
        [SerializeField] Transform visualRoot;
        [SerializeField] SpriteRenderer bodyRenderer;
        [SerializeField] Transform swordPivot;
        [SerializeField] SpriteRenderer swordRenderer;
        [SerializeField] TrailRenderer swordTrail;
        [SerializeField] SpriteRenderer slashArcRenderer;

        Rigidbody2D _rb;
        InputAction _moveAction;
        InputAction _jumpAction;
        InputAction _lightAttackAction;
        InputAction _heavyAttackAction;
        InputAction _rollAction;
        InputAction _cancelAction;

        Vector2 _moveInput;
        int _facing = 1;
        bool _isGrounded;
        bool _wasGrounded;
        bool _jumpHeld;
        float _coyoteTimer;
        float _jumpBufferTimer;
        float _rollCooldownTimer;
        float _animTimer;
        int _lightComboSide = 1;

        bool _pendingLightAttack;
        bool _pendingHeavyAttack;
        bool _pendingRoll;

        public HeroActionState CurrentAction { get; private set; } = HeroActionState.Idle;
        public bool IsGrounded => _isGrounded;
        public int Facing => _facing;
        public Transform VisualRoot => visualRoot != null ? visualRoot : transform;

        void Awake()
        {
            _rb = GetComponent<Rigidbody2D>();
            _rb.freezeRotation = true;
            _rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            _rb.interpolation = RigidbodyInterpolation2D.Interpolate;

            if (slashArcRenderer != null) slashArcRenderer.enabled = false;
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
            if (_jumpAction != null) { _jumpAction.performed += OnJump; _jumpAction.canceled += OnJumpCancel; _jumpAction.Enable(); }
            if (_lightAttackAction != null) { _lightAttackAction.performed += OnLightAttackAction; _lightAttackAction.Enable(); }
            if (_heavyAttackAction != null) { _heavyAttackAction.performed += OnHeavyAttackAction; _heavyAttackAction.Enable(); }
            if (_rollAction != null) { _rollAction.performed += OnRollAction; _rollAction.Enable(); }
            if (_cancelAction != null) { _cancelAction.performed += OnCancelAction; _cancelAction.Enable(); }
        }

        void OnDisable()
        {
            if (_moveAction != null) { _moveAction.performed -= OnMove; _moveAction.canceled -= OnMoveCancel; }
            if (_jumpAction != null) { _jumpAction.performed -= OnJump; _jumpAction.canceled -= OnJumpCancel; }
            if (_lightAttackAction != null) _lightAttackAction.performed -= OnLightAttackAction;
            if (_heavyAttackAction != null) _heavyAttackAction.performed -= OnHeavyAttackAction;
            if (_rollAction != null) _rollAction.performed -= OnRollAction;
            if (_cancelAction != null) _cancelAction.performed -= OnCancelAction;
        }

        void OnMove(InputAction.CallbackContext ctx) => SetMoveInput(ctx.ReadValue<Vector2>());
        void OnMoveCancel(InputAction.CallbackContext ctx) => SetMoveInput(Vector2.zero);
        void OnJump(InputAction.CallbackContext ctx) => TriggerJump();
        void OnJumpCancel(InputAction.CallbackContext ctx) => _jumpHeld = false;

        // Pointer/touch actions record press here; Update checks IsPointerOverGameObject (handling-input-target-ambiguity.md)
        void OnLightAttackAction(InputAction.CallbackContext ctx) => _pendingLightAttack = true;
        void OnHeavyAttackAction(InputAction.CallbackContext ctx) => _pendingHeavyAttack = true;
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
            _jumpBufferTimer = 0.14f;
            _jumpHeld = true;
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
            if (_jumpBufferTimer > 0f) _jumpBufferTimer -= Time.deltaTime;

            bool pointerOverUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

            if (_pendingLightAttack)
            {
                _pendingLightAttack = false;
                if (!pointerOverUi) TriggerLightMelee();
            }
            if (_pendingHeavyAttack)
            {
                _pendingHeavyAttack = false;
                if (!pointerOverUi) TriggerHeavyMelee();
            }
            if (_pendingRoll)
            {
                _pendingRoll = false;
                TriggerRoll();
            }

            UpdateSpritesAndSwordRest();
        }

        void FixedUpdate()
        {
            if (GameLoop.Instance == null || GameLoop.Instance.State != RunState.Running)
            {
                _rb.linearVelocity = new Vector2(0f, _rb.linearVelocity.y);
                return;
            }

            Vector2 footPos = (Vector2)transform.position + Vector2.down * 0.08f;
            var hit = Physics2D.OverlapBox(footPos, new Vector2(0.7f, 0.16f), 0f, ~0);
            _wasGrounded = _isGrounded;
            _isGrounded = hit != null && hit.gameObject != gameObject && !hit.isTrigger;

            if (_isGrounded)
            {
                _coyoteTimer = 0.12f;
                if (!_wasGrounded && _rb.linearVelocity.y <= 0.1f)
                    FeelAndVfxManager.Instance?.PlayLandPuff(transform.position);
            }
            else
            {
                _coyoteTimer -= Time.fixedDeltaTime;
            }

            if (CurrentAction == HeroActionState.Roll)
            {
                _rb.linearVelocity = new Vector2(_facing * rollSpeed, _rb.linearVelocity.y);
                return;
            }

            if (CurrentAction == HeroActionState.LightMelee || CurrentAction == HeroActionState.HeavyMelee)
            {
                _rb.linearVelocity = new Vector2(Mathf.MoveTowards(_rb.linearVelocity.x, 0f, 35f * Time.fixedDeltaTime), _rb.linearVelocity.y);
                return;
            }

            if (Mathf.Abs(_moveInput.x) > 0.08f)
                _facing = _moveInput.x > 0f ? 1 : -1;

            float vx = Mathf.MoveTowards(_rb.linearVelocity.x, _moveInput.x * moveSpeed, (_isGrounded ? 60f : 34f) * Time.fixedDeltaTime);
            float vy = _rb.linearVelocity.y;

            if (_jumpBufferTimer > 0f && _coyoteTimer > 0f)
            {
                vy = jumpVelocity;
                _jumpBufferTimer = 0f;
                _coyoteTimer = 0f;
                FeelAndVfxManager.Instance?.PlayJumpPuff(transform.position);
            }

            if (vy < 0f)
                vy += Physics2D.gravity.y * (fallGravityMultiplier - 1f) * Time.fixedDeltaTime;
            else if (vy > 0f && !_jumpHeld)
                vy += Physics2D.gravity.y * 0.55f * Time.fixedDeltaTime;

            _rb.linearVelocity = new Vector2(vx, vy);

            if (!_isGrounded) CurrentAction = HeroActionState.Jump;
            else CurrentAction = Mathf.Abs(vx) > 0.35f ? HeroActionState.Run : HeroActionState.Idle;
        }

        void UpdateSpritesAndSwordRest()
        {
            if (visualRoot != null)
                visualRoot.localScale = new Vector3(_facing, 1f, 1f);

            if (bodyRenderer == null) return;

            if (CurrentAction == HeroActionState.Idle)
            {
                _animTimer += Time.deltaTime * 6.5f;
                var idle = SpriteFactory.HeroIdle;
                bodyRenderer.sprite = idle[Mathf.FloorToInt(_animTimer) % idle.Length];
                SetSwordRestPose(Mathf.Sin(Time.time * 3.2f) * 3f);
            }
            else if (CurrentAction == HeroActionState.Run)
            {
                _animTimer += Time.deltaTime * 11f;
                var run = SpriteFactory.HeroRun;
                bodyRenderer.sprite = run[Mathf.FloorToInt(_animTimer) % run.Length];
                SetSwordRestPose(-145f + Mathf.Sin(Time.time * 11f) * 7f, useAbsoluteAngle: true);
            }
            else if (CurrentAction == HeroActionState.Jump)
            {
                bodyRenderer.sprite = _rb.linearVelocity.y >= 0f ? SpriteFactory.HeroJump : SpriteFactory.HeroFall;
                SetSwordRestPose(-130f, useAbsoluteAngle: true);
            }
        }

        void SetSwordRestPose(float angleOffset, bool useAbsoluteAngle = false)
        {
            if (swordPivot == null) return;
            if (swordRenderer != null)
            {
                swordRenderer.enabled = true;
                swordRenderer.sortingOrder = 5; // Rest behind hero silhouette
            }
            float targetAngle = useAbsoluteAngle ? angleOffset : (132f + angleOffset);
            swordPivot.localPosition = new Vector3(-0.08f, 1.08f, 0f);
            swordPivot.localRotation = Quaternion.Lerp(swordPivot.localRotation, Quaternion.Euler(0f, 0f, targetAngle), Time.deltaTime * 16f);
        }

        IEnumerator DoRoll()
        {
            CurrentAction = HeroActionState.Roll;
            if (swordRenderer != null) swordRenderer.enabled = false;
            AudioSynthManager.Instance?.PlayDodgeRoll();
            FeelAndVfxManager.Instance?.PlayLandPuff(transform.position);

            var frames = SpriteFactory.HeroRoll;
            float elapsed = 0f;
            float afterimageStep = 0f;
            while (elapsed < rollDuration)
            {
                elapsed += Time.deltaTime;
                afterimageStep += Time.deltaTime;
                int idx = Mathf.Clamp(Mathf.FloorToInt((elapsed / rollDuration) * frames.Length), 0, frames.Length - 1);
                if (bodyRenderer != null) bodyRenderer.sprite = frames[idx];

                if (afterimageStep >= 0.065f)
                {
                    afterimageStep = 0f;
                    FeelAndVfxManager.Instance?.SpawnRollAfterimage(transform.position, bodyRenderer.sprite, _facing);
                }
                yield return null;
            }

            if (swordRenderer != null) swordRenderer.enabled = true;
            _rollCooldownTimer = rollCooldown;
            CurrentAction = _isGrounded ? HeroActionState.Idle : HeroActionState.Jump;
        }

        IEnumerator DoLightMelee()
        {
            CurrentAction = HeroActionState.LightMelee;
            _lightComboSide = -_lightComboSide;
            if (swordRenderer != null) { swordRenderer.enabled = true; swordRenderer.sortingOrder = 7; }

            // Brief crisp anticipation
            if (bodyRenderer != null) bodyRenderer.sprite = SpriteFactory.HeroAttackWindup;
            float startAngle = _lightComboSide > 0 ? 78f : -62f;
            float endAngle = _lightComboSide > 0 ? -52f : 72f;
            swordPivot.localPosition = new Vector3(0.22f, 1.05f, 0f);
            swordPivot.localRotation = Quaternion.Euler(0f, 0f, startAngle);
            yield return new WaitForSeconds(0.055f);

            // Front side-to-side slash
            AudioSynthManager.Instance?.PlayLightSwing();
            if (bodyRenderer != null) bodyRenderer.sprite = SpriteFactory.HeroAttackSwing;
            if (swordTrail != null) { swordTrail.startColor = Palette.SlashLight; swordTrail.endColor = Palette.WithAlpha(Palette.SlashLight, 0f); swordTrail.Clear(); swordTrail.emitting = true; }
            if (slashArcRenderer != null)
            {
                slashArcRenderer.sprite = SpriteFactory.LightSlashArc;
                slashArcRenderer.flipY = _lightComboSide < 0;
                slashArcRenderer.color = Palette.SpriteNeutral;
                slashArcRenderer.transform.localPosition = new Vector3(1.15f, 1.05f, 0f);
                slashArcRenderer.enabled = true;
            }

            bool hitApplied = false;
            float swingTime = 0.14f;
            for (float t = 0f; t < 1f; t += Time.deltaTime / swingTime)
            {
                float e = Ease.OutCubic(t);
                swordPivot.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(startAngle, endAngle, e));
                if (!hitApplied && t >= 0.35f)
                {
                    hitApplied = true;
                    ApplyMeleeHit(lightRange, lightDamage, isHeavy: false);
                }
                yield return null;
            }

            if (swordTrail != null) swordTrail.emitting = false;
            if (slashArcRenderer != null) slashArcRenderer.enabled = false;
            yield return new WaitForSeconds(0.06f);
            CurrentAction = _isGrounded ? HeroActionState.Idle : HeroActionState.Jump;
        }

        IEnumerator DoHeavyMelee()
        {
            CurrentAction = HeroActionState.HeavyMelee;
            if (swordRenderer != null) { swordRenderer.enabled = true; swordRenderer.sortingOrder = 7; }

            // Phase 1: Wind-up — bring the massive greatsword low behind the hero's back
            if (bodyRenderer != null) bodyRenderer.sprite = SpriteFactory.HeroAttackWindup;
            AudioSynthManager.Instance?.PlayHeavyWindup();
            swordPivot.localPosition = new Vector3(-0.15f, 1.08f, 0f);

            float windupStart = 132f;
            float windupEnd = 225f; // Low behind the back!
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.24f)
            {
                swordPivot.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(windupStart, windupEnd, Ease.OutCubic(t)));
                yield return null;
            }

            // Phase 2: Full circular overhead arc (225° -> 90° overhead -> -22° ground slam in front!)
            if (bodyRenderer != null) bodyRenderer.sprite = SpriteFactory.HeroAttackSwing;
            AudioSynthManager.Instance?.PlayHeavySwingWhoosh();

            if (swordTrail != null)
            {
                swordTrail.startColor = Palette.SlashHeavyCore;
                swordTrail.endColor = Palette.WithAlpha(Palette.SlashHeavyEdge, 0f);
                swordTrail.Clear();
                swordTrail.emitting = true;
            }
            if (slashArcRenderer != null)
            {
                slashArcRenderer.sprite = SpriteFactory.HeavySlashArc;
                slashArcRenderer.flipY = false;
                slashArcRenderer.color = Palette.SpriteNeutral;
                slashArcRenderer.transform.localPosition = new Vector3(0.45f, 1.25f, 0f);
                slashArcRenderer.enabled = true;
            }

            bool hitApplied = false;
            float arcDuration = 0.20f;
            for (float t = 0f; t < 1f; t += Time.deltaTime / arcDuration)
            {
                float e = t * t; // Accelerating heavy gravity slam!
                float angle = Mathf.Lerp(225f, -18f, e);
                swordPivot.localPosition = new Vector3(Mathf.Lerp(-0.15f, 0.35f, e), 1.12f, 0f);
                swordPivot.localRotation = Quaternion.Euler(0f, 0f, angle);

                if (!hitApplied && t >= 0.65f)
                {
                    hitApplied = true;
                    ApplyMeleeHit(heavyRange, heavyDamage, isHeavy: true);
                }
                yield return null;
            }

            // Phase 3: Ground impact! Deep impact sound + subtle screen shake + dust/spark burst
            Vector3 impactPos = transform.position + new Vector3(_facing * 2.55f, 0.08f, 0f);
            AudioSynthManager.Instance?.PlayHeavyGroundImpact();
            GameLoop.Instance?.NotifyHeavyGroundSlam(impactPos);

            yield return new WaitForSeconds(0.06f);
            if (swordTrail != null) swordTrail.emitting = false;
            if (slashArcRenderer != null) slashArcRenderer.enabled = false;

            // Recovery hold so the slam weight settles
            yield return new WaitForSeconds(0.18f);
            CurrentAction = _isGrounded ? HeroActionState.Idle : HeroActionState.Jump;
        }

        void ApplyMeleeHit(float range, int damage, bool isHeavy)
        {
            Vector2 center = (Vector2)transform.position + new Vector2(_facing * (range * 0.55f), 1.0f);
            var hits = Physics2D.OverlapBoxAll(center, new Vector2(range, 2.2f), 0f);
            foreach (var h in hits)
            {
                var dummy = h.GetComponent<TrainingDummy>();
                if (dummy != null)
                {
                    dummy.TakeHit(damage, isHeavy, _facing);
                }
            }
        }
    }
}
