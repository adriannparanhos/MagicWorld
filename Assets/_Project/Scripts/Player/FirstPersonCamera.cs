using MagicWorld.Core;
using UnityEngine;

namespace MagicWorld.Player
{
    public sealed class FirstPersonCamera : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Transform playerBody;
        [SerializeField] private Transform cameraTransform;
        [SerializeField] private MonoBehaviour inputSource;

        [Header("Look Settings")]
        [SerializeField] private float mouseSensitivity = 0.15f;
        [SerializeField] private float minPitch = -85f;
        [SerializeField] private float maxPitch = 85f;

        private IPlayerInput _input;
        private float _currentPitch;

        private void Awake()
        {
            _input = inputSource as IPlayerInput ?? GetComponent<IPlayerInput>();

            if (playerBody == null)
            {
                playerBody = transform;
            }

            if (cameraTransform == null && Camera.main != null)
            {
                cameraTransform = Camera.main.transform;
            }
        }

        private void Start()
        {
            LockCursor();
        }

        private void LateUpdate()
        {
            if (_input == null || cameraTransform == null || playerBody == null)
            {
                return;
            }

            Vector2 lookDelta = _input.LookInput * mouseSensitivity;
            if (lookDelta.sqrMagnitude <= Mathf.Epsilon)
            {
                return;
            }

            playerBody.Rotate(Vector3.up * lookDelta.x);

            _currentPitch = Mathf.Clamp(_currentPitch - lookDelta.y, minPitch, maxPitch);
            cameraTransform.localRotation = Quaternion.Euler(_currentPitch, 0f, 0f);
        }

        public void SetMouseSensitivity(float sens)
        {
            mouseSensitivity = Mathf.Clamp(sens, 0.04f, 0.50f);
        }

        public void LockCursor()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }
}
