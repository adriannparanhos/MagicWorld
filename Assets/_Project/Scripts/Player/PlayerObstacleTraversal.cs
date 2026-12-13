using System.Collections;
using MagicWorld.Core;
using MagicWorld.VoxelWorld;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MagicWorld.Player
{
    /// <summary>
    /// Movimentação fluida sobre terreno voxel:
    /// - Garante Auto-Step suave em blocos de 1.0f sem engasgar.
    /// - Executa Mantle (escalada de borda de até 2.2f) ao pular de frente para um bloco com espaço livre no topo,
    ///   com leve impulso visual na câmera e som de apoio.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerObstacleTraversal : MonoBehaviour
    {
        [Header("Auto-Step & Mantle")]
        [SerializeField] private float autoStepOffset = 1.08f;
        [SerializeField] private float maxMantleHeight = 2.25f;
        [SerializeField] private float mantleCheckDistance = 0.85f;
        [SerializeField] private float mantleDuration = 0.26f;

        private CharacterController _cc;
        private FirstPersonController _fpc;
        private IPlayerInput _input;
        private Transform _cameraTransform;
        private bool _isMantling;
        private float _nextMantleTime;

        public bool IsMantling => _isMantling;

        private void Awake()
        {
            _cc = GetComponent<CharacterController>();
            _fpc = GetComponent<FirstPersonController>();
            _input = GetComponent<IPlayerInput>();
            Camera cam = GetComponentInChildren<Camera>();
            if (cam != null) _cameraTransform = cam.transform;

            if (_cc != null) _cc.stepOffset = autoStepOffset;
        }

        private void Update()
        {
            if (_isMantling || _cc == null || _fpc == null || _fpc.IsFlying || _fpc.ExternalMovementOverride)
                return;

            if (Time.time < _nextMantleTime) return;

            bool wantsForward = _input != null && _input.MoveInput.y > 0.25f;
            bool pressingJump = Keyboard.current != null && Keyboard.current.spaceKey.isPressed;

            // Tenta Mantle quando está no ar (ou pulando) pressionando para frente contra um degrau alto (1.1m..2.25m)
            if ((wantsForward || pressingJump) && (!_cc.isGrounded || pressingJump))
            {
                if (TryFindMantleTarget(out Vector3 targetPos))
                {
                    StartCoroutine(PerformMantleRoutine(targetPos));
                }
            }
        }

        private bool TryFindMantleTarget(out Vector3 landingPos)
        {
            landingPos = Vector3.zero;
            Vector3 feet = transform.position + Vector3.down * (_cc.height * 0.5f);
            Vector3 fwd = transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.01f) return false;
            fwd.Normalize();

            // 1. Raycast na altura do peito para detectar parede/bloco à frente
            Vector3 chestOrigin = feet + Vector3.up * 0.95f;
            if (!Physics.Raycast(chestOrigin, fwd, out RaycastHit wallHit, mantleCheckDistance, ~0, QueryTriggerInteraction.Ignore))
                return false;
            if (wallHit.collider.transform.IsChildOf(transform)) return false;

            // 2. Raycast acima da altura máxima do mantle para garantir que há espaço livre no topo
            Vector3 overOrigin = feet + Vector3.up * (maxMantleHeight + 0.15f);
            if (Physics.Raycast(overOrigin, fwd, mantleCheckDistance + 0.35f, ~0, QueryTriggerInteraction.Ignore))
                return false;

            // 3. Raycast vertical para baixo a partir do topo para encontrar a superfície exata do bloco
            Vector3 topProbe = overOrigin + fwd * (wallHit.distance + 0.35f);
            if (!Physics.Raycast(topProbe, Vector3.down, out RaycastHit topHit, maxMantleHeight, ~0, QueryTriggerInteraction.Ignore))
                return false;

            float climbHeight = topHit.point.y - feet.y;
            if (climbHeight < 1.05f || climbHeight > maxMantleHeight) return false;

            // 4. Verifica se a cabeça não bate em teto no ponto de chegada
            Vector3 finalCenter = topHit.point + Vector3.up * (_cc.height * 0.5f + 0.08f);
            if (Physics.CheckSphere(finalCenter + Vector3.up * 0.4f, _cc.radius * 0.85f, ~0, QueryTriggerInteraction.Ignore))
                return false;

            landingPos = finalCenter;
            return true;
        }

        private IEnumerator PerformMantleRoutine(Vector3 targetPos)
        {
            _isMantling = true;
            _nextMantleTime = Time.time + mantleDuration + 0.25f;
            _fpc.ExternalMovementOverride = true;
            _fpc.ResetVerticalVelocity();

            VoxelAudioManager.Instance?.PlayMantleGrab(transform.position);

            Vector3 startPos = transform.position;
            Vector3 midPos = new Vector3(startPos.x, targetPos.y + 0.12f, startPos.z);
            Vector3 camBaseLocal = _cameraTransform != null ? _cameraTransform.localPosition : Vector3.zero;

            float elapsed = 0f;
            while (elapsed < mantleDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / mantleDuration);
                // Curva suave: sobe primeiro, avança sobre a borda depois
                Vector3 nextPos = t < 0.55f
                    ? Vector3.Lerp(startPos, midPos, t / 0.55f)
                    : Vector3.Lerp(midPos, targetPos, (t - 0.55f) / 0.45f);

                Vector3 delta = nextPos - transform.position;
                _cc.Move(delta);

                if (_cameraTransform != null)
                {
                    float bob = Mathf.Sin(t * Mathf.PI) * 0.12f;
                    _cameraTransform.localPosition = camBaseLocal + new Vector3(0f, -bob, 0f);
                }

                yield return null;
            }

            if (_cameraTransform != null) _cameraTransform.localPosition = camBaseLocal;
            _fpc.ExternalMovementOverride = false;
            _isMantling = false;
        }
    }
}
