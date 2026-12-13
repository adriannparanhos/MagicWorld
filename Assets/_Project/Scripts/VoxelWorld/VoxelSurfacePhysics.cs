using MagicWorld.Player;
using UnityEngine;

namespace MagicWorld.VoxelWorld
{
    /// <summary>
    /// Consulta VoxelWorldManager.GetBlockAt(feetPos) no chão a cada frame para aplicar:
    /// - Ice: baixo atrito (desliza mantendo o momento).
    /// - Mud: lentidão de ~45% na velocidade.
    /// - Passos reativos por tipo de superfície via VoxelAudioManager.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class VoxelSurfacePhysics : MonoBehaviour
    {
        [Header("Surface Physics Tuning")]
        [SerializeField] private float normalAcceleration = 18f;
        [SerializeField] private float iceAcceleration = 1.6f;
        [SerializeField] private float mudSpeedMultiplier = 0.55f;
        [SerializeField] private float stepDistanceInterval = 2.15f;

        private CharacterController _controller;
        private FirstPersonController _fpc;
        private Vector3 _lastPos;
        private float _stepAccum;

        public BlockType CurrentSurfaceBlock { get; private set; } = BlockType.Grass;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _fpc = GetComponent<FirstPersonController>();
            _lastPos = transform.position;
        }

        private void Update()
        {
            if (_controller == null || _fpc == null) return;

            VoxelWorldManager world = VoxelWorldManager.Instance;
            if (world == null) return;

            Vector3 feetPos = transform.position + Vector3.down * (_controller.height * 0.5f + 0.15f);

            if (_controller.isGrounded && !_fpc.IsFlying)
            {
                BlockType block = world.GetBlockAt(feetPos);
                if (block == BlockType.Air)
                    block = world.GetBlockAt(feetPos + Vector3.down * 0.45f);

                if (block != BlockType.Air) CurrentSurfaceBlock = block;

                switch (CurrentSurfaceBlock)
                {
                    case BlockType.Ice:
                        _fpc.SetSurfaceModifiers(1.08f, iceAcceleration);
                        break;
                    case BlockType.Mud:
                        _fpc.SetSurfaceModifiers(mudSpeedMultiplier, normalAcceleration * 1.1f);
                        break;
                    default:
                        _fpc.SetSurfaceModifiers(1.0f, normalAcceleration);
                        break;
                }

                // Acumular distância percorrida para tocar passos específicos da superfície
                Vector3 delta = transform.position - _lastPos;
                delta.y = 0f;
                float moved = delta.magnitude;
                if (moved > 0.002f)
                {
                    _stepAccum += moved;
                    if (_stepAccum >= stepDistanceInterval)
                    {
                        _stepAccum = 0f;
                        VoxelAudioManager.Instance?.PlayFootstep(CurrentSurfaceBlock, feetPos);
                    }
                }
            }
            else
            {
                _fpc.SetSurfaceModifiers(1.0f, normalAcceleration);
            }

            _lastPos = transform.position;
        }
    }
}
