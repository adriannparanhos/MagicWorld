using System;
using MagicWorld.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MagicWorld.Player
{
    public sealed class PlayerInputHandler : MonoBehaviour, IPlayerInput
    {
        [Header("Input Asset")]
        [SerializeField] private InputActionAsset inputActions;
        [SerializeField] private string actionMapName = "Player";

        private InputActionMap _playerMap;
        private InputAction _moveAction;
        private InputAction _lookAction;
        private InputAction _jumpAction;
        private InputAction _dashAction;
        private InputAction _primaryCastAction;
        private InputAction _secondaryCastAction;

        public Vector2 MoveInput => _moveAction != null ? _moveAction.ReadValue<Vector2>() : Vector2.zero;
        public Vector2 LookInput => _lookAction != null ? _lookAction.ReadValue<Vector2>() : Vector2.zero;

        public event Action OnJumpPressed;
        public event Action OnDashPressed;
        public event Action OnPrimaryCastPressed;
        public event Action OnSecondaryCastPressed;

        private void Awake()
        {
            InitializeActions();
        }

        private void OnEnable()
        {
            if (_playerMap != null)
            {
                _playerMap.Enable();
            }

            if (_jumpAction != null) _jumpAction.performed += HandleJumpPerformed;
            if (_dashAction != null) _dashAction.performed += HandleDashPerformed;
            if (_primaryCastAction != null) _primaryCastAction.performed += HandlePrimaryCastPerformed;

            if (_secondaryCastAction != null)
            {
                _secondaryCastAction.performed += HandleSecondaryCastPerformed;
            }
        }

        private void Update()
        {
            // RMB desacoplado do ataque secundário (Arcane Bolt) — agora exclusivo do Push-to-Talk de Voz
        }

        private void OnDisable()
        {
            if (_jumpAction != null) _jumpAction.performed -= HandleJumpPerformed;
            if (_dashAction != null) _dashAction.performed -= HandleDashPerformed;
            if (_primaryCastAction != null) _primaryCastAction.performed -= HandlePrimaryCastPerformed;
            if (_secondaryCastAction != null) _secondaryCastAction.performed -= HandleSecondaryCastPerformed;

            if (_playerMap != null)
            {
                _playerMap.Disable();
            }
        }

        private void InitializeActions()
        {
            if (inputActions != null)
            {
                _playerMap = inputActions.FindActionMap(actionMapName, throwIfNotFound: false);
            }

            if (_playerMap != null)
            {
                _moveAction = _playerMap.FindAction("Move", throwIfNotFound: false);
                _lookAction = _playerMap.FindAction("Look", throwIfNotFound: false);
                _jumpAction = _playerMap.FindAction("Jump", throwIfNotFound: false);
                _dashAction = _playerMap.FindAction("Sprint", throwIfNotFound: false);
                _primaryCastAction = _playerMap.FindAction("Attack", throwIfNotFound: false);
                _secondaryCastAction = _playerMap.FindAction("SecondaryAttack", throwIfNotFound: false);
            }
        }

        private void HandleJumpPerformed(InputAction.CallbackContext context) => OnJumpPressed?.Invoke();
        private void HandleDashPerformed(InputAction.CallbackContext context) => OnDashPressed?.Invoke();
        private void HandlePrimaryCastPerformed(InputAction.CallbackContext context) => OnPrimaryCastPressed?.Invoke();
        private void HandleSecondaryCastPerformed(InputAction.CallbackContext context) => OnSecondaryCastPressed?.Invoke();
    }
}
