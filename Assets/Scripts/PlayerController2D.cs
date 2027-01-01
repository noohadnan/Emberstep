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
        HeavyMelee,
        Block,
        Step,
        Hurt,
        Stagger,
        Down,
        Heal,
        Cast
    }

    /// <summary>
    /// High-resolution 2D greatsword combat controller inspired by Death's Gambit, Astral Ascent, and Dead Cells.
    /// Uses hand-painted HD sprites with fluid procedural motion (breathing idle, leaning stride, landing squash,
    /// spinning tucked dodge roll with afterimages, front side-to-side light slashes, and behind-the-back
    /// circular overhead heavy slam with glowing trail & screen shake).
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(CapsuleCollider2D))]
    public class PlayerController2D : MonoBehaviour
    {
        [Header("Movement & Roll")]
        [SerializeField] float moveSpeed = 7.8f;
        [SerializeField] float jumpVelocity = 13.0f;
        [SerializeField] float rollSpeed = 12.8f;
        [SerializeField] float rollDuration = 0.36f;
        [SerializeField] float rollCooldown = 0.16f;
        [SerializeField] float fallGravityMultiplier = 1.65f;

        [Header("Combat")]
        [SerializeField] int lightDamage = 28;
        [SerializeField] int heavyDamage = 95;
        [SerializeField] float lightRange = 3.2f;
        [SerializeField] float heavyRange = 4.0f;

        [Header("HD Sprite Poses")]
        [SerializeField] Sprite idleSprite;
        [SerializeField] Sprite swingSprite;
        [SerializeField] Sprite rollSprite;

        [Header("References")]
        [SerializeField] Transform visualRoot;
        [SerializeField] Transform bodyTransform;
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
        float _squashTimer;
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
            if (_squashTimer > 0f) _squashTimer -= Time.deltaTime;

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

            UpdateFluidMotion();
        }

        void FixedUpdate()
        {
            if (GameLoop.Instance == null || GameLoop.Instance.State != RunState.Running)
            {
                _rb.linearVelocity = new Vector2(0f, _rb.linearVelocity.y);
                return;
            }

            Vector2 footPos = (Vector2)transform.position + Vector2.down * 0.08f;
            var hit = Physics2D.OverlapBox(footPos, new Vector2(0.8f, 0.16f), 0f, ~0);
            _wasGrounded = _isGrounded;
            _isGrounded = hit != null && hit.gameObject != gameObject && !hit.isTrigger;

            if (_isGrounded)
            {
                _coyoteTimer = 0.12f;
                if (!_wasGrounded && _rb.linearVelocity.y <= 0.1f)
                {
                    _squashTimer = 0.14f;
                    FeelAndVfxManager.Instance?.PlayLandPuff(transform.position);
                }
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
                _rb.linearVelocity = new Vector2(Mathf.MoveTowards(_rb.linearVelocity.x, 0f, 38f * Time.fixedDeltaTime), _rb.linearVelocity.y);
                return;
            }

            if (Mathf.Abs(_moveInput.x) > 0.08f)
                _facing = _moveInput.x > 0f ? 1 : -1;

            float vx = Mathf.MoveTowards(_rb.linearVelocity.x, _moveInput.x * moveSpeed, (_isGrounded ? 62f : 36f) * Time.fixedDeltaTime);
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

        void UpdateFluidMotion()
        {
            if (visualRoot != null)
                visualRoot.localScale = new Vector3(_facing, 1f, 1f);

            if (bodyRenderer == null || bodyTransform == null) return;
            if (CurrentAction == HeroActionState.Roll || CurrentAction == HeroActionState.LightMelee || CurrentAction == HeroActionState.HeavyMelee)
                return;

            bodyRenderer.sprite = idleSprite;
            bodyTransform.localPosition = Vector3.zero;

            if (CurrentAction == HeroActionState.Idle)
            {
                // Fluid martial-arts breathing stance
                float breath = Mathf.Sin(Time.time * 2.8f);
                float sy = 1f + breath * 0.022f;
                float sx = 1f - breath * 0.012f;
                float sway = Mathf.Sin(Time.time * 1.4f) * 1.2f;
                if (_squashTimer > 0f) { sx = 1.13f; sy = 0.87f; }

                bodyTransform.localScale = Vector3.Lerp(bodyTransform.localScale, new Vector3(sx, sy, 1f), Time.deltaTime * 16f);
                bodyTransform.localRotation = Quaternion.Lerp(bodyTransform.localRotation, Quaternion.Euler(0f, 0f, sway), Time.deltaTime * 12f);
                SetSwordRestPose(128f + breath * 2.5f);
            }
            else if (CurrentAction == HeroActionState.Run)
            {
                // Dynamic athletic dash with rhythmic stride bounce and forward lean
                float stride = Mathf.Sin(Time.time * 14f);
                float bounce = Mathf.Abs(stride) * 0.14f;
                bodyTransform.localPosition = new Vector3(0f, bounce, 0f);
                bodyTransform.localScale = Vector3.Lerp(bodyTransform.localScale, new Vector3(1.03f, 0.97f + Mathf.Abs(stride) * 0.04f, 1f), Time.deltaTime * 18f);
                bodyTransform.localRotation = Quaternion.Lerp(bodyTransform.localRotation, Quaternion.Euler(0f, 0f, -9.5f + stride * 2.5f), Time.deltaTime * 16f);
                SetSwordRestPose(154f + stride * 5f);
            }
            else if (CurrentAction == HeroActionState.Jump)
            {
                bool rising = _rb.linearVelocity.y >= 0f;
                bodyTransform.localScale = Vector3.Lerp(bodyTransform.localScale, rising ? new Vector3(0.93f, 1.09f, 1f) : new Vector3(1.05f, 0.95f, 1f), Time.deltaTime * 14f);
                bodyTransform.localRotation = Quaternion.Lerp(bodyTransform.localRotation, Quaternion.Euler(0f, 0f, rising ? -6f : 5f), Time.deltaTime * 12f);
                SetSwordRestPose(148f);
            }
        }

        void SetSwordRestPose(float angleDeg)
        {
            if (swordPivot == null) return;
            if (swordRenderer != null)
            {
                swordRenderer.enabled = true;
                swordRenderer.sortingOrder = 5; // Behind hero silhouette when resting
            }
            swordPivot.localPosition = new Vector3(-0.14f, 1.38f, 0f);
            swordPivot.localRotation = Quaternion.Lerp(swordPivot.localRotation, Quaternion.Euler(0f, 0f, angleDeg), Time.deltaTime * 16f);
        }

        IEnumerator DoRoll()
        {
            CurrentAction = HeroActionState.Roll;
            if (swordRenderer != null) swordRenderer.enabled = false;
            AudioSynthManager.Instance?.PlayDodgeRoll();
            FeelAndVfxManager.Instance?.PlayLandPuff(transform.position);

            if (bodyRenderer != null && rollSprite != null) bodyRenderer.sprite = rollSprite;
            float elapsed = 0f;
            float afterimageTimer = 0f;

            while (elapsed < rollDuration)
            {
                elapsed += Time.deltaTime;
                afterimageTimer += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / rollDuration);

                // Smooth forward somersault tuck spin
                if (bodyTransform != null)
                {
                    float arcY = Mathf.Sin(t * Mathf.PI) * 0.42f;
                    bodyTransform.localPosition = new Vector3(0f, 0.72f + arcY, 0f);
                    bodyTransform.localRotation = Quaternion.Euler(0f, 0f, -360f * t);
                    bodyTransform.localScale = new Vector3(0.95f, 0.95f, 1f);
                }

                if (afterimageTimer >= 0.06f && bodyRenderer != null)
                {
                    afterimageTimer = 0f;
                    FeelAndVfxManager.Instance?.SpawnRollAfterimage(
                        bodyTransform.position, bodyRenderer.sprite, _facing, bodyTransform.localRotation, bodyTransform.lossyScale);
                }
                yield return null;
            }

            if (bodyTransform != null)
            {
                bodyTransform.localPosition = Vector3.zero;
                bodyTransform.localRotation = Quaternion.identity;
                bodyTransform.localScale = Vector3.one;
            }
            if (bodyRenderer != null) bodyRenderer.sprite = idleSprite;
            if (swordRenderer != null) swordRenderer.enabled = true;

            _squashTimer = 0.10f;
            _rollCooldownTimer = rollCooldown;
            CurrentAction = _isGrounded ? HeroActionState.Idle : HeroActionState.Jump;
        }

        IEnumerator DoLightMelee()
        {
            CurrentAction = HeroActionState.LightMelee;
            _lightComboSide = -_lightComboSide;
            if (bodyRenderer != null && swingSprite != null) bodyRenderer.sprite = swingSprite;
            if (swordRenderer != null) { swordRenderer.enabled = true; swordRenderer.sortingOrder = 7; }

            // Crisp anticipation
            float startAngle = _lightComboSide > 0 ? 78f : -58f;
            float endAngle = _lightComboSide > 0 ? -48f : 72f;
            swordPivot.localPosition = new Vector3(0.45f, 1.32f, 0f);
            swordPivot.localRotation = Quaternion.Euler(0f, 0f, startAngle);
            if (bodyTransform != null) bodyTransform.localRotation = Quaternion.Euler(0f, 0f, 6f);
            yield return new WaitForSeconds(0.055f);

            // Front side-to-side slash
            AudioSynthManager.Instance?.PlayLightSwing();
            if (bodyTransform != null) bodyTransform.localRotation = Quaternion.Euler(0f, 0f, -8f);
            if (swordTrail != null)
            {
                swordTrail.startColor = Palette.SlashLight;
                swordTrail.endColor = Palette.WithAlpha(Palette.SlashLight, 0f);
                swordTrail.Clear();
                swordTrail.emitting = true;
            }
            if (slashArcRenderer != null)
            {
                slashArcRenderer.sprite = SpriteFactory.LightSlashArc;
                slashArcRenderer.flipY = _lightComboSide < 0;
                slashArcRenderer.color = Palette.SpriteNeutral;
                slashArcRenderer.transform.localPosition = new Vector3(1.45f, 1.32f, 0f);
                slashArcRenderer.enabled = true;
            }

            bool hitApplied = false;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.14f)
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
            if (bodyTransform != null) bodyTransform.localRotation = Quaternion.identity;
            CurrentAction = _isGrounded ? HeroActionState.Idle : HeroActionState.Jump;
        }

        IEnumerator DoHeavyMelee()
        {
            CurrentAction = HeroActionState.HeavyMelee;
            if (bodyRenderer != null && swingSprite != null) bodyRenderer.sprite = swingSprite;
            if (swordRenderer != null) { swordRenderer.enabled = true; swordRenderer.sortingOrder = 7; }

            // Phase 1: Dramatic wind-up pulling the Dragonslayer behind the hero's back
            AudioSynthManager.Instance?.PlayHeavyWindup();
            swordPivot.localPosition = new Vector3(-0.18f, 1.38f, 0f);
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.25f)
            {
                float e = Ease.OutCubic(t);
                swordPivot.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(128f, 228f, e));
                if (bodyTransform != null) bodyTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(0f, 12f, e));
                yield return null;
            }

            // Phase 2: Massive circular overhead arc (228° -> overhead -> -16° ground slam)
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
                slashArcRenderer.transform.localPosition = new Vector3(0.55f, 1.55f, 0f);
                slashArcRenderer.enabled = true;
            }

            bool hitApplied = false;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.20f)
            {
                float e = t * t;
                swordPivot.localPosition = new Vector3(Mathf.Lerp(-0.18f, 0.55f, e), 1.42f, 0f);
                swordPivot.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(228f, -16f, e));
                if (bodyTransform != null) bodyTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(12f, -12f, e));

                if (!hitApplied && t >= 0.62f)
                {
                    hitApplied = true;
                    ApplyMeleeHit(heavyRange, heavyDamage, isHeavy: true);
                }
                yield return null;
            }

            // Phase 3: Ground impact! Deep impact sound + subtle screen shake + dust/spark burst
            Vector3 impactPos = transform.position + new Vector3(_facing * 3.1f, 0.08f, 0f);
            AudioSynthManager.Instance?.PlayHeavyGroundImpact();
            GameLoop.Instance?.NotifyHeavyGroundSlam(impactPos);

            yield return new WaitForSeconds(0.07f);
            if (swordTrail != null) swordTrail.emitting = false;
            if (slashArcRenderer != null) slashArcRenderer.enabled = false;
            yield return new WaitForSeconds(0.18f);

            if (bodyTransform != null) bodyTransform.localRotation = Quaternion.identity;
            CurrentAction = _isGrounded ? HeroActionState.Idle : HeroActionState.Jump;
        }

        void ApplyMeleeHit(float range, int damage, bool isHeavy)
        {
            Vector2 center = (Vector2)transform.position + new Vector2(_facing * (range * 0.55f), 1.25f);
            var hits = Physics2D.OverlapBoxAll(center, new Vector2(range, 2.5f), 0f);
            foreach (var h in hits)
            {
                var dummy = h.GetComponent<TrainingDummy>();
                if (dummy != null) dummy.TakeHit(damage, isHeavy, _facing);
            }
        }
    }
}
