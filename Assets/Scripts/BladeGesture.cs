using UnityEngine;
using UnityEngine.InputSystem;

namespace Emberstep
{
    /// <summary>Turns a mouse stroke into a windup, steerable cut and return to the weapon's stance.</summary>
    internal sealed class BladeGesture
    {
        public bool Held { get; private set; }
        public bool Steering { get; private set; }
        public bool Cutting { get; private set; }
        public bool Countering => _active && !_spent && _counter && Time.time - _start <= 0.42f;
        public bool CanIntercept => Cutting || Countering;
        bool _counter;
        float _threshold;
        public bool Crossed { get; private set; }
        public int Stroke { get; private set; }
        public int LeadHand { get; private set; }
        public bool PairedCut { get; private set; }
        public bool Traces(int hand) => PairedCut || hand == LeadHand;
        public float Weight { get; private set; }
        public float Progress { get; private set; }
        public Vector2 Aim { get; private set; }
        public float Mirror { get; private set; }
        public Vector2 Direction => _axis;
        public float Lead => _axis.x * (1f - Progress * Progress) * 0.23f;
        public bool Linked { get; private set; }
        public float Step { get; private set; }
        public bool Released => _released;

        Vector2 _input, _axis, _bend, _pending;
        float _pressed, _start, _lastInput, _windup, _swing, _recovery;
        bool _active, _spent, _released;
        float _caughtAt, _caughtProgress, _caughtWeight;
        Vector2 _caughtAim;

        public void Press()
        {
            Cancel();
            Held = true;
            _pressed = Time.unscaledTime;
            Mirror = 1f;
        }

        public void Cancel()
        {
            Held = Steering = Cutting = Crossed = _active = _released = false;
            Weight = Step = 0f;
            Linked = false;
            _input = _pending = Vector2.zero;
        }

        public void Deflect()
        {
            if (!_active || _spent) return;
            Cutting = false;
            _spent = true;
            _caughtAt = Time.time;
            _caughtProgress = Progress;
            _caughtWeight = Weight;
            _caughtAim = Aim;
        }

        // A quick tap still plays a normal combo. A flick finishes its arc after release.
        public bool Sample(Mouse mouse, float sensitivity, bool dual, bool ready, bool danger)
        {
            _threshold = danger ? .047f : dual ? .14f : .105f;
            _input = _released ? Vector2.zero : mouse.delta.ReadValue() * sensitivity;
            if (!_released && dual && mouse.rightButton.wasPressedThisFrame) Crossed = !Crossed;
            _released |= !mouse.leftButton.isPressed;
            if (!_active && Time.unscaledTime - _lastInput > 0.095f && _pending.magnitude < _threshold) _pending = Vector2.zero;
            if (_input.sqrMagnitude > 0f)
            {
                _lastInput = Time.unscaledTime;
                if (!_active || _spent || (Progress > 0.40f && Vector2.Dot(_axis, _input.normalized) < -0.35f))
                    _pending += _input;
            }
            if (!Steering && ready && (_pending.magnitude >= _threshold || Crossed || Time.unscaledTime - _pressed > 0.16f))
                Steering = true;
            if (!_released || _active || (Steering && _pending.magnitude >= _threshold)) return false;
            bool tap = !Steering;
            Cancel();
            return tap;
        }

        public bool Advance(Weapon weapon, bool rested, bool danger)
        {
            Cutting = false;
            float dt = Time.deltaTime;
            if (dt <= 0f) return false;
            // Let a deliberate reversal use the end of this cut as its windup.
            // The previous edge still finishes tracing before the serial changes.
            bool reverse = _active && !_counter && !_spent && Progress >= .93f
                && Vector2.Dot(_axis, _pending.normalized) < -.35f;
            bool start = (!_active || reverse) && rested && _pending.magnitude >= _threshold;
            if (start)
            {
                Linked = reverse;
                _counter = danger;
                Step = 0f;
                _axis = _pending.normalized;
                // Decide at commitment. A mid-cut toggle cannot drag the other hand across the body.
                PairedCut = weapon.Dual && (Crossed || danger);
                LeadHand = !weapon.Dual || PairedCut ? 0 : Mathf.Abs(_axis.x) < .34f ? Stroke % 2 : _axis.x < 0 ? 0 : 1;
                _pending = _bend = Vector2.zero;
                _active = true;
                _spent = false;
                _start = Time.time;
                float swing = weapon.Lights[0].Swing * weapon.Heft;
                _windup = (Linked ? .025f : .052f) + swing * .16f;
                _swing = 0.085f + swing * 0.55f;
                _recovery = 0.065f + swing * 0.27f;
                if (weapon.Dual)
                {
                    _windup = Linked ? .054f : .10f;
                    _swing = PairedCut ? .24f : .193f;
                    _recovery = .155f;
                }
                // A glint gives a quick, compact counter that stays out through the incoming swing.
                if (_counter) { _windup = 0.044f; _swing = 0.38f; _recovery = 0.13f; }
                Stroke++;
            }
            if (!_active)
            {
                // Do not swing automatically when guard recharges.
                if (!rested) _pending = Vector2.zero;
                Step = 0f;
                return false;
            }
            if (_spent)
            {
                // Rebound along the incoming path. A stopped edge never sweeps through the guard.
                float recoil = Mathf.Clamp01((Time.time - _caughtAt) / (.115f + _recovery * .62f));
                float kick = Mathf.SmoothStep(0f, 1f, recoil * 2.6f);
                Progress = Mathf.Max(0f, _caughtProgress - .14f * kick);
                Aim = Vector2.ClampMagnitude(_caughtAim - _axis * (.33f * kick) + Vector2.up * (.13f * kick), 1f);
                Weight = _caughtWeight * (1f - Mathf.SmoothStep(0f, 1f, (recoil - .20f) / .80f));
                if (recoil >= 1f) _active = false;
                return false;
            }
            float age = Time.time - _start;
            float previous = start ? -1f : Progress;
            Progress = Mathf.Clamp01((age - _windup) / _swing);
            // Perpendicular travel bends the arc. A hard reversal queues the next stroke.
            if (!start && Progress < 1f && Vector2.Dot(_input.normalized, _axis) > -0.35f)
                _bend = Vector2.ClampMagnitude(_bend + _input - _axis * Vector2.Dot(_axis, _input), weapon.Dual ? .24f : .48f);
            Mirror = Mathf.MoveTowards(Mirror, Crossed ? -1f : 1f, dt * 17f);
            float arc = Mathf.SmoothStep(-1f, 1f, Progress);
            Step = _counter ? 0f : Mathf.SmoothStep(0f, 1f, (age - _windup * .36f) / (_windup * .64f + _swing * .56f));
            Aim = _axis * arc + _bend * (1f - arc * arc);
            if (_counter) Aim = Aim * 0.45f + Vector2.up * 0.32f;
            Cutting = !_spent && Progress > 0.03f && previous < 0.97f;
            float recover = (age - _windup - _swing) / _recovery;
            float raised = Linked && !weapon.Dual ? 1f : Mathf.SmoothStep(0f, 1f, age / _windup);
            Weight = raised * (1f - Mathf.SmoothStep(0f, 1f, recover));
            if (recover >= 1f)
            {
                _active = false;
                if (Time.unscaledTime - _lastInput > 0.42f) _pending = Vector2.zero;
            }
            return start;
        }
    }
}
