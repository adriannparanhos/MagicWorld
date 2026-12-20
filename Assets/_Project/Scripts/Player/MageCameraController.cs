using System;
using MagicWorld.Magic.Execution;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace MagicWorld.Player
{
    /// <summary>
    /// Controlador de Câmera 1ª ↔ 3ª Pessoa para o jogador local (Tecla C):
    /// - Alterna suavemente entre 1ª Pessoa e 3ª Pessoa Over-the-Shoulder (ombro direito).
    /// - Zoom In / Zoom Out via Scroll do Mouse entre 2.0m e 8.5m (padrão 4.2m), travado no mínimo.
    /// - Anti-clipping via Physics.SphereCast (raio 0.22m) filtrando o próprio jogador e triggers de magia.
    /// </summary>
    public sealed class MageCameraController : MonoBehaviour
    {
        [Header("Third-Person Camera")]
        [SerializeField] private bool isThirdPerson = true;
        // Enquadramento Over-the-Shoulder estilo Unreal Engine 4: descentraliza o mago para a esquerda deixando o crosshair central 100% livre
        [SerializeField] private Vector3 shoulderOffset = new Vector3(1.05f, 1.80f, 0f);

        [Header("Third-Person Zoom")]
        [SerializeField] private float minZoomDistance = 2.0f;
        [SerializeField] private float maxZoomDistance = 8.5f;
        [SerializeField] private float defaultZoomDistance = 4.4f;
        [SerializeField] private float zoomStepPerNotch = 0.65f;
        [SerializeField] private float zoomSmoothSpeed = 12f;

        [Header("Anti-Clipping")]
        [SerializeField] private float collisionRadius = 0.22f;
        [SerializeField] private float collisionPadding = 0.15f;
        [SerializeField] private float minClippedDistance = 0.45f;

        [Header("Dynamic FOV & Micro Shake")]
        [SerializeField] private float baseFov = 60f;
        [SerializeField] private float fovSmoothSpeed = 9f;

        private Transform _playerRoot;
        private Camera _camera;
        private bool _isLocalOwner;

        private float _targetZoomDistance;
        private float _currentZoomDistance;
        private float _lastResolvedDistance;
        private float _targetFov = 60f;
        private float _shakeRemaining;
        private float _shakeDuration;
        private float _shakeIntensity;
        private bool _isClippedByGeometry;
        private bool _poseInitialized;

        public event Action<bool> OnPerspectiveChanged;

        public bool IsThirdPerson => true;
        public float MinZoomDistance => minZoomDistance;
        public float MaxZoomDistance => maxZoomDistance;
        public float TargetZoomDistance => _targetZoomDistance;
        public float CurrentZoomDistance => _currentZoomDistance;
        public float LastResolvedDistance => _lastResolvedDistance;
        public float CurrentFov => _camera != null ? _camera.fieldOfView : baseFov;
        public float BaseFov => baseFov;
        public bool IsClippedByGeometry => _isClippedByGeometry;
        public Vector3 ShoulderOffset => shoulderOffset;

        public void Initialize(Transform playerRoot, Camera playerCamera, bool isLocalOwner)
        {
            _playerRoot = playerRoot != null ? playerRoot : transform;
            _camera = playerCamera;
            _isLocalOwner = isLocalOwner;
            isThirdPerson = true;
            _targetZoomDistance = Mathf.Clamp(defaultZoomDistance, minZoomDistance, maxZoomDistance);
            _currentZoomDistance = _targetZoomDistance;
            _lastResolvedDistance = _currentZoomDistance;
            _targetFov = baseFov;
            if (_camera != null) _camera.fieldOfView = baseFov;
            _poseInitialized = false;
        }

        public void SetTargetFov(float fov)
        {
            _targetFov = Mathf.Clamp(fov, 50f, 95f);
        }

        public void TriggerMicroShake(float intensity, float duration = 0.14f)
        {
            if (!_isLocalOwner) return;
            float clampedI = Mathf.Clamp(intensity, 0.02f, 0.45f);
            float clampedD = Mathf.Clamp(duration, 0.05f, 0.45f);
            if (clampedI >= _shakeIntensity || _shakeRemaining <= 0.01f)
            {
                _shakeIntensity = clampedI;
                _shakeDuration = clampedD;
                _shakeRemaining = clampedD;
            }
        }

        private void Awake()
        {
            if (_playerRoot == null) _playerRoot = transform;
            _targetZoomDistance = Mathf.Clamp(defaultZoomDistance, minZoomDistance, maxZoomDistance);
            _currentZoomDistance = _targetZoomDistance;
        }

        public void PollLocalInput()
        {
            if (!_isLocalOwner) return;
            if (IsTypingInTextField()) return;

            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                float rawScroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(rawScroll) > 0.01f)
                {
                    // No Input System do Windows cada notch costuma ser ±120; normaliza de forma segura
                    float notches = Mathf.Abs(rawScroll) >= 20f ? (rawScroll / 120f) : rawScroll;
                    AdjustZoom(notches);
                }
            }
        }

        public void ToggleCameraMode()
        {
            SetThirdPerson(true);
        }

        public void SetThirdPerson(bool thirdPerson)
        {
            isThirdPerson = true;
            OnPerspectiveChanged?.Invoke(true);
        }

        /// <summary>
        /// Ajusta o zoom da câmera em 3ª pessoa (scrollDelta positivo = Zoom In / aproxima; negativo = Zoom Out / afasta).
        /// Mantém travado em [minZoomDistance, maxZoomDistance] para nunca conflitar com o toggle da tecla C.
        /// </summary>
        public void AdjustZoom(float scrollDelta)
        {
            if (Mathf.Abs(scrollDelta) <= 0.0001f) return;
            _targetZoomDistance = Mathf.Clamp(_targetZoomDistance - scrollDelta * zoomStepPerNotch, minZoomDistance, maxZoomDistance);
        }

        public void SetTargetZoomDistance(float distance, bool instant = false)
        {
            _targetZoomDistance = Mathf.Clamp(distance, minZoomDistance, maxZoomDistance);
            if (instant) _currentZoomDistance = _targetZoomDistance;
        }

        /// <summary>
        /// Atualiza posição e rotação da câmera local com transição suave 1ª↔3ª pessoa, zoom suave e anti-clipping.
        /// </summary>
        public void UpdateCameraPose(float yaw, float pitch, float dt, bool instant = false, Vector3 shakeLocalOffset = default)
        {
            if (!_isLocalOwner || _camera == null || _playerRoot == null) return;

            float clampedPitch = Mathf.Clamp(pitch, -65f, 72f);
            Quaternion yawRot = Quaternion.Euler(0f, yaw, 0f);
            Quaternion camRot = Quaternion.Euler(clampedPitch, yaw, 0f);

            if (instant || !_poseInitialized)
            {
                _currentZoomDistance = _targetZoomDistance;
                _poseInitialized = true;
            }
            else
            {
                _currentZoomDistance = Mathf.Lerp(_currentZoomDistance, _targetZoomDistance, Mathf.Clamp01(dt * zoomSmoothSpeed));
            }

            Vector3 tpPivot = _playerRoot.position + yawRot * shoulderOffset;
            Vector3 camBackDir = -(camRot * Vector3.forward);

            float desiredDist = _currentZoomDistance;
            float resolvedDist = ResolveCollisionDistance(tpPivot, camBackDir, desiredDist, out bool clipped);
            _isClippedByGeometry = clipped;
            _lastResolvedDistance = resolvedDist;

            // FOV Dinâmico suave (Dash / Voo / Mach 1 / Mach 2)
            float targetFov = Mathf.Clamp(_targetFov, 50f, 95f);
            if (instant)
                _camera.fieldOfView = targetFov;
            else
                _camera.fieldOfView = Mathf.Lerp(_camera.fieldOfView, targetFov, Mathf.Clamp01(dt * fovSmoothSpeed));

            // Micro Camera Shake próprio (Dash / Magias / Dano)
            Vector3 microShake = Vector3.zero;
            if (_shakeRemaining > 0f)
            {
                _shakeRemaining = Mathf.Max(0f, _shakeRemaining - dt);
                float falloff = _shakeDuration > 0.001f ? (_shakeRemaining / _shakeDuration) : 0f;
                float mag = _shakeIntensity * falloff;
                float t = Time.unscaledTime * 55f;
                microShake = new Vector3(
                    (Mathf.PerlinNoise(t, 1.3f) - 0.5f) * 2f * mag,
                    (Mathf.PerlinNoise(2.7f, t) - 0.5f) * 2f * mag,
                    0f);
            }

            // Posiciona diretamente sem lag de rotação para eliminar travamentos/micro-stutter ao virar a câmera
            Vector3 targetWorldPos = tpPivot + camBackDir * resolvedDist + camRot * (shakeLocalOffset + microShake);
            _camera.transform.position = targetWorldPos;
            _camera.transform.rotation = camRot;
        }

        private float ResolveCollisionDistance(Vector3 pivot, Vector3 backDir, float maxDist, out bool clipped)
        {
            clipped = false;
            if (maxDist <= 0.05f) return 0f;

            RaycastHit[] hits = Physics.SphereCastAll(pivot, collisionRadius, backDir, maxDist, ~0, QueryTriggerInteraction.Ignore);
            float nearest = maxDist;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col == null) continue;
                if (col.transform.IsChildOf(_playerRoot)) continue;
                if (col.GetComponent<SpellCollisionVolume>() != null) continue;
                if (hits[i].distance <= 0.001f) continue;

                if (hits[i].distance < nearest)
                {
                    nearest = hits[i].distance;
                    clipped = true;
                }
            }

            return clipped ? Mathf.Max(minClippedDistance, nearest - collisionPadding) : maxDist;
        }

        private static bool IsTypingInTextField()
        {
            if (EventSystem.current == null) return false;
            GameObject selected = EventSystem.current.currentSelectedGameObject;
            if (selected == null) return false;
            if (selected.GetComponent<TMP_InputField>() != null) return true;
            if (selected.GetComponent<InputField>() != null) return true;
            return false;
        }
    }
}
