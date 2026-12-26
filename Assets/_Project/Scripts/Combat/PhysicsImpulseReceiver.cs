using System.Collections;
using MagicWorld.VoxelWorld;
using UnityEngine;

namespace MagicWorld.Combat
{
    public sealed class PhysicsImpulseReceiver : MonoBehaviour
    {
        [Header("Physics Settings")]
        [SerializeField] private float horizontalDrag = 4.5f;
        [SerializeField] private float gravity = -22f;
        [SerializeField] private float minGroundY = 1.0f;
        [SerializeField] private float arenaHalfBounds = 122f;

        private CharacterController _characterController;
        private MagicWorld.Networking.NetworkMagePlayer _networkMagePlayer;
        private Vector3 _externalVelocity;
        private Vector3 _originalScale;
        private Coroutine _scaleCoroutine;

        private void Awake()
        {
            _characterController = GetComponent<CharacterController>();
            _networkMagePlayer = GetComponent<MagicWorld.Networking.NetworkMagePlayer>();
            _originalScale = transform.localScale;
            if (_characterController != null)
            {
                minGroundY = 0.05f;
            }
        }

        public void AddImpulse(Vector3 impulse)
        {
            if (float.IsNaN(impulse.x) || float.IsNaN(impulse.y) || float.IsNaN(impulse.z) ||
                float.IsInfinity(impulse.x) || float.IsInfinity(impulse.y) || float.IsInfinity(impulse.z))
                return;

            // Jogadores em rede já aplicam impulsos via NetworkMagePlayer.RequestApplyExternalPull (evita mover CharacterController 2x e arremessar fora do mapa!)
            if (_networkMagePlayer != null) return;

            Vector3 clamped = Vector3.ClampMagnitude(impulse, 28f);
            _externalVelocity += clamped;
            _externalVelocity = Vector3.ClampMagnitude(_externalVelocity, 32f);
        }

        public void ApplyTemporaryScale(float multiplier, float duration)
        {
            float clampedMult = Mathf.Clamp(multiplier, 0.4f, 2.2f);
            float clampedDuration = Mathf.Clamp(duration, 0.25f, 10f);

            if (_scaleCoroutine != null)
            {
                StopCoroutine(_scaleCoroutine);
            }

            _scaleCoroutine = StartCoroutine(TemporaryScaleRoutine(clampedMult, clampedDuration));
        }

        private float ResolveGroundY(float x, float z)
        {
            if (VoxelWorldManager.Instance != null)
                return VoxelWorldManager.Instance.GetSurfaceHeight(x, z) + 1.0f;
            return minGroundY;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            float groundY = ResolveGroundY(transform.position.x, transform.position.z);
            bool isAirborne = _characterController != null
                ? !_characterController.isGrounded
                : transform.position.y > groundY + 0.02f;

            if (_externalVelocity.sqrMagnitude < 0.001f && !isAirborne)
            {
                _externalVelocity = Vector3.zero;
                return;
            }

            if (_characterController != null && _characterController.enabled)
            {
                _characterController.Move(_externalVelocity * dt);
            }
            else
            {
                Vector3 nextPos = transform.position + _externalVelocity * dt;
                float nextGroundY = ResolveGroundY(nextPos.x, nextPos.z);
                if (nextPos.y < nextGroundY)
                {
                    nextPos.y = nextGroundY;
                    if (_externalVelocity.y < 0f) _externalVelocity.y = 0f;
                }

                nextPos.x = Mathf.Clamp(nextPos.x, -arenaHalfBounds, arenaHalfBounds);
                nextPos.z = Mathf.Clamp(nextPos.z, -arenaHalfBounds, arenaHalfBounds);
                transform.position = nextPos;
            }

            // Decay horizontal velocity
            Vector3 horiz = new Vector3(_externalVelocity.x, 0f, _externalVelocity.z);
            horiz = Vector3.Lerp(horiz, Vector3.zero, horizontalDrag * dt);
            _externalVelocity.x = horiz.x;
            _externalVelocity.z = horiz.z;

            // Apply gravity for non-CharacterController entities (like TrainingDummy)
            if (_characterController == null)
            {
                float curGround = ResolveGroundY(transform.position.x, transform.position.z);
                if (transform.position.y > curGround + 0.01f || _externalVelocity.y > 0f)
                {
                    _externalVelocity.y += gravity * dt;
                }
                else
                {
                    _externalVelocity.y = 0f;
                }
            }
            else
            {
                _externalVelocity.y = Mathf.Lerp(_externalVelocity.y, 0f, horizontalDrag * dt);
            }
        }

        private IEnumerator TemporaryScaleRoutine(float multiplier, float duration)
        {
            transform.localScale = _originalScale * multiplier;
            yield return new WaitForSeconds(duration);
            transform.localScale = _originalScale;
            _scaleCoroutine = null;
        }
    }
}
