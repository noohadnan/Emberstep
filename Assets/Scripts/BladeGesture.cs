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
        public float Weight { get; private set; }
        public float Progress { get; private set; }
        public Vector2 Aim { get; private set; }
        public float Mirror { get; private set; }
        public float Lead => _axis.x * (1f - Progress * Progress) * 0.23f;

        Vector2 _input, _axis, _bend, _pending;
        float _pressed, _start, _lastInput, _windup, _swing, _recovery;
        bool _active, _spent, _released;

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
            Weight = 0f;
            _input = _pending = Vector2.zero;
        }

        public void Deflect()
        {
            Cutting = false;
            _spent = true;
        }

        // A quick tap still plays a normal combo. A flick finishes its arc after release.
        public bool Sample(Mouse mouse, float sensitivity, bool dual, bool ready, bool danger)
        {
            _threshold = danger ? 0.047f : 0.105f;
            _input = _released ? Vector2.zero : mouse.delta.ReadValue() * sensitivity;
            if (!_released && dual && mouse.rightButton.wasPressedThisFrame) Crossed = !Crossed;
            _released |= !mouse.leftButton.isPressed;
            if (!_active && Time.unscaledTime - _lastInput > 0.095f && _pending.magnitude < _threshold) _pending = Vector2.zero;
            if (_input.sqrMagnitude > 0f)
            {
                _lastInput = Time.unscaledTime;
                if (!_active || (Progress > 0.48f && Vector2.Dot(_axis, _input.normalized) < -0.35f))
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
            bool start = !_active && rested && _pending.magnitude >= _threshold;
            if (start)
            {
                _counter = danger;
                _axis = _pending.normalized;
                _pending = _bend = Vector2.zero;
                _active = true;
                _spent = false;
                _start = Time.time;
                float swing = weapon.Lights[0].Swing * weapon.Heft;
                _windup = 0.045f + swing * 0.17f;
                _swing = 0.085f + swing * 0.55f;
                _recovery = 0.065f + swing * 0.27f;
                // A glint gives a quick, compact counter that stays out through the incoming swing.
                if (_counter) { _windup = 0.044f; _swing = 0.38f; _recovery = 0.13f; }
                Stroke++;
            }
            if (!_active)
            {
                // Do not swing automatically when guard recharges.
                if (!rested) _pending = Vector2.zero;
                return false;
            }
            float age = Time.time - _start;
            float previous = start ? -1f : Progress;
            Progress = Mathf.Clamp01((age - _windup) / _swing);
            // Perpendicular travel bends the arc. A hard reversal queues the next stroke.
            if (!start && Progress < 1f && Vector2.Dot(_input.normalized, _axis) > -0.35f)
                _bend = Vector2.ClampMagnitude(_bend + _input - _axis * Vector2.Dot(_axis, _input), 0.48f);
            Mirror = Mathf.MoveTowards(Mirror, Crossed ? -1f : 1f, dt * 17f);
            float arc = Mathf.SmoothStep(-1f, 1f, Progress);
            Aim = _axis * arc + _bend * (1f - arc * arc);
            if (_counter) Aim = Aim * 0.45f + Vector2.up * 0.32f;
            Cutting = !_spent && Progress > 0.03f && previous < 0.97f;
            float recover = (age - _windup - _swing) / _recovery;
            Weight = Mathf.SmoothStep(0f, 1f, age / _windup) * (1f - Mathf.SmoothStep(0f, 1f, recover));
            if (recover >= 1f)
            {
                _active = false;
                if (Time.unscaledTime - _lastInput > 0.42f) _pending = Vector2.zero;
            }
            return start;
        }
    }
}
