using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace MagicWorld.Menu
{
    public enum MenuCameraMode
    {
        Start,
        Creator,
        Lobby
    }

    /// <summary>
    /// Câmera cinematográfica suave do Menu:
    /// - Start: enquadra o cenário mágico voxel + mago em destaque à direita.
    /// - Creator: enquadra o mago inteiro centralizado nos ~58% direitos livres da tela
    ///   e permite girar com botão esquerdo ou direito do mouse.
    /// - Lobby: enquadra o mago ao lado da grade de times 3x3.
    /// </summary>
    public sealed class MenuCameraRig : MonoBehaviour
    {
        [Header("Camera Poses")]
        [SerializeField] private Vector3 startPos = new Vector3(-0.8f, 2.7f, -6.2f);
        [SerializeField] private Vector3 startLookAt = new Vector3(0.4f, 1.4f, 0.5f);

        [SerializeField] private Vector3 creatorPos = new Vector3(-0.20f, 1.85f, -4.45f);
        [SerializeField] private Vector3 creatorLookAt = new Vector3(-0.15f, 1.48f, 0f);

        [SerializeField] private Vector3 lobbyPos = new Vector3(-1.4f, 2.15f, -4.6f);
        [SerializeField] private Vector3 lobbyLookAt = new Vector3(1.1f, 1.35f, 0f);

        [SerializeField] private float smoothSpeed = 4.5f;
        [SerializeField] private float dragRotateSpeed = 0.50f;

        private MenuCameraMode _mode = MenuCameraMode.Start;
        private Transform _mageTurnTable;
        private bool _isDraggingMage;

        public MenuCameraMode Mode => _mode;

        public void SetMode(MenuCameraMode mode)
        {
            _mode = mode;
            if (mode != MenuCameraMode.Creator) _isDraggingMage = false;
        }

        public void SetMageTurnTable(Transform turntable) => _mageTurnTable = turntable;

        public void ApplyCreatorFramingDefaults()
        {
            creatorPos = new Vector3(-0.20f, 1.85f, -4.45f);
            creatorLookAt = new Vector3(-0.15f, 1.48f, 0f);
        }

        private void LateUpdate()
        {
            Vector3 desiredPos;
            Vector3 desiredLook;
            switch (_mode)
            {
                case MenuCameraMode.Creator:
                    desiredPos = creatorPos;
                    desiredLook = creatorLookAt;
                    break;
                case MenuCameraMode.Lobby:
                    desiredPos = lobbyPos;
                    desiredLook = lobbyLookAt;
                    break;
                default:
                    desiredPos = startPos;
                    desiredLook = startLookAt;
                    break;
            }

            // Sutil flutuação cinematográfica (menor no Creator para facilitar edição)
            float driftMult = _mode == MenuCameraMode.Creator ? 0.35f : 1f;
            float driftX = Mathf.Sin(Time.time * 0.45f) * 0.10f * driftMult;
            float driftY = Mathf.Cos(Time.time * 0.65f) * 0.05f * driftMult;
            desiredPos += new Vector3(driftX, driftY, 0f);

            transform.position = Vector3.Lerp(transform.position, desiredPos, Time.deltaTime * smoothSpeed);
            Quaternion targetRot = Quaternion.LookRotation((desiredLook - transform.position).normalized, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * smoothSpeed);

            HandleMageDragRotation();
        }

        private void HandleMageDragRotation()
        {
            if (_mageTurnTable == null) return;

            Mouse mouse = Mouse.current;
            if (_mode == MenuCameraMode.Creator && mouse != null)
            {
                bool pressed = mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame;
                bool held = mouse.leftButton.isPressed || mouse.rightButton.isPressed;

                if (pressed)
                {
                    bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
                    if (!overUi) _isDraggingMage = true;
                }
                else if (!held)
                {
                    _isDraggingMage = false;
                }

                if (_isDraggingMage)
                {
                    float dx = mouse.delta.ReadValue().x;
                    _mageTurnTable.Rotate(Vector3.up, -dx * dragRotateSpeed, Space.Self);
                }
            }
            else if (_mode != MenuCameraMode.Creator)
            {
                Quaternion idleRot = Quaternion.Euler(0f, 162f, 0f);
                _mageTurnTable.localRotation = Quaternion.Slerp(_mageTurnTable.localRotation, idleRot, Time.deltaTime * 3f);
            }
        }
    }
}
