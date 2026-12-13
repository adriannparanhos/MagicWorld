using MagicWorld.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MagicWorld.Player
{
    [RequireComponent(typeof(CharacterController))]
    public sealed class FirstPersonController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private MonoBehaviour inputSource;

        [Header("Movement")]
        [SerializeField] private float moveSpeed = 7f;
        [SerializeField] private float jumpHeight = 1.6f;
        [SerializeField] private float gravity = -22f;

        [Header("Dash")]
        [SerializeField] private float dashSpeed = 20f;
        [SerializeField] private float dashDuration = 0.18f;
        [SerializeField] private float dashCooldown = 1.5f;

        private CharacterController _controller;
        private IPlayerInput _input;

        private Vector3 _verticalVelocity;
        private Vector3 _horizontalVelocity;
        private Vector3 _dashDirection;
        private float _dashTimeRemaining;
        private float _nextDashTime;
        private float _flightTimeRemaining;
        private float _surfaceSpeedMultiplier = 1f;
        private float _surfaceAcceleration = 18f;
        private float _buffTimeRemaining;
        private float _buffSpeedMultiplier = 1f;
        private float _buffJumpMultiplier = 1f;

        public bool IsDashing => _dashTimeRemaining > 0f;
        public bool IsFlying => _flightTimeRemaining > 0f;
        public bool HasSpeedBuff => _buffTimeRemaining > 0f;
        public bool ExternalMovementOverride { get; set; }
        public float DashCooldownRemaining => Mathf.Max(0f, _nextDashTime - Time.time);

        public void ResetVerticalVelocity() => _verticalVelocity = Vector3.zero;

        public void ApplyExternalVerticalLaunch(float upwardVelocity)
        {
            _verticalVelocity.y = Mathf.Max(_verticalVelocity.y, upwardVelocity);
        }

        public void ApplySpeedAltarBuff(float speedMult, float jumpMult, float duration)
        {
            _buffSpeedMultiplier = Mathf.Clamp(speedMult, 1f, 2.0f);
            _buffJumpMultiplier = Mathf.Clamp(jumpMult, 1f, 1.8f);
            _buffTimeRemaining = Mathf.Max(_buffTimeRemaining, duration);
        }

        public void SetSurfaceModifiers(float speedMultiplier, float accelerationRate)
        {
            _surfaceSpeedMultiplier = Mathf.Clamp(speedMultiplier, 0.25f, 2.0f);
            _surfaceAcceleration = Mathf.Clamp(accelerationRate, 0.8f, 30f);
        }

        public void ActivateFlight(float duration, float initialLift = 6.5f)
        {
            _flightTimeRemaining = Mathf.Max(_flightTimeRemaining, Mathf.Clamp(duration, 1f, 10f));
            _verticalVelocity.y = Mathf.Max(_verticalVelocity.y, initialLift);
        }

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _input = inputSource as IPlayerInput ?? GetComponent<IPlayerInput>();
        }

        private void OnEnable()
        {
            if (_input != null)
            {
                _input.OnJumpPressed += HandleJumpPressed;
                _input.OnDashPressed += HandleDashPressed;
            }
        }

        private void OnDisable()
        {
            if (_input != null)
            {
                _input.OnJumpPressed -= HandleJumpPressed;
                _input.OnDashPressed -= HandleDashPressed;
            }
        }

        private void Update()
        {
            if (_input == null || ExternalMovementOverride)
            {
                return;
            }

            float dt = Time.deltaTime;
            bool isGrounded = _controller.isGrounded;

            if (isGrounded && _verticalVelocity.y < 0f)
            {
                _verticalVelocity.y = -2f;
            }

            if (_buffTimeRemaining > 0f)
            {
                _buffTimeRemaining = Mathf.Max(0f, _buffTimeRemaining - dt);
                if (_buffTimeRemaining <= 0f)
                {
                    _buffSpeedMultiplier = 1f;
                    _buffJumpMultiplier = 1f;
                }
            }

            Vector3 horizontalMove;
            if (_dashTimeRemaining > 0f)
            {
                _dashTimeRemaining -= dt;
                _horizontalVelocity = _dashDirection * dashSpeed;
                horizontalMove = _horizontalVelocity;
            }
            else
            {
                Vector2 moveInput = _input.MoveInput;
                Vector3 moveDir = transform.right * moveInput.x + transform.forward * moveInput.y;
                if (moveDir.sqrMagnitude > 1f)
                {
                    moveDir.Normalize();
                }

                Vector3 desiredHorizontal = moveDir * (moveSpeed * _surfaceSpeedMultiplier * _buffSpeedMultiplier);
                float accel = _flightTimeRemaining > 0f ? 10f : _surfaceAcceleration;
                _horizontalVelocity = Vector3.Lerp(_horizontalVelocity, desiredHorizontal, Mathf.Clamp01(accel * dt));
                horizontalMove = _horizontalVelocity;
            }

            if (_flightTimeRemaining > 0f)
            {
                _flightTimeRemaining = Mathf.Max(0f, _flightTimeRemaining - dt);
                horizontalMove *= 1.3f;

                bool ascend = Keyboard.current != null && Keyboard.current.spaceKey.isPressed;
                bool descend = Keyboard.current != null && (Keyboard.current.leftCtrlKey.isPressed || Keyboard.current.cKey.isPressed);
                if (ascend) _verticalVelocity.y = Mathf.Lerp(_verticalVelocity.y, 7.2f, 8f * dt);
                else if (descend) _verticalVelocity.y = Mathf.Lerp(_verticalVelocity.y, -6.0f, 8f * dt);
                else _verticalVelocity.y = Mathf.Lerp(_verticalVelocity.y, 0.25f, 5f * dt);
            }
            else
            {
                _verticalVelocity.y += gravity * dt;
            }

            Vector3 finalVelocity = horizontalMove + _verticalVelocity;
            _controller.Move(finalVelocity * dt);
        }

        private void HandleJumpPressed()
        {
            if (!_controller.isGrounded)
            {
                return;
            }

            _verticalVelocity.y = Mathf.Sqrt(jumpHeight * _buffJumpMultiplier * -2f * gravity);
        }

        private void HandleDashPressed()
        {
            if (Time.time < _nextDashTime || IsDashing)
            {
                return;
            }

            Vector2 moveInput = _input != null ? _input.MoveInput : Vector2.zero;
            Vector3 desiredDir = transform.right * moveInput.x + transform.forward * moveInput.y;
            _dashDirection = desiredDir.sqrMagnitude > 0.01f ? desiredDir.normalized : transform.forward;

            _dashTimeRemaining = dashDuration;
            _nextDashTime = Time.time + dashCooldown;
        }
    }
}
