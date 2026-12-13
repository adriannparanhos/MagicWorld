using MagicWorld.Core;
using MagicWorld.VoxelWorld;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace MagicWorld.Player
{
    /// <summary>
    /// Física de Natação 3D no lago voxel:
    /// - Reduz gravidade, aplica arrasto fluido, permite nadar em 3D na direção da câmera,
    ///   subir/flutuar com Espaço e mergulhar com Ctrl / C.
    /// - Ao submergir a câmera: ativa filtro azulado suave na HUD e abafa os sons.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerSwimmingController : MonoBehaviour
    {
        [Header("Swimming Settings")]
        [SerializeField] private float swimSpeed = 5.4f;
        [SerializeField] private float verticalSwimSpeed = 4.2f;
        [SerializeField] private float waterDrag = 4.5f;
        [SerializeField] private float sinkSpeed = -0.75f;
        [SerializeField] private float strokeInterval = 0.65f;

        private CharacterController _cc;
        private FirstPersonController _fpc;
        private PlayerObstacleTraversal _traversal;
        private IPlayerInput _input;
        private Camera _cam;

        private Vector3 _swimVelocity;
        private bool _inWater;
        private bool _cameraSubmerged;
        private float _strokeTimer;
        private Image _underwaterOverlay;

        public bool IsInWater => _inWater;
        public bool IsCameraSubmerged => _cameraSubmerged;

        private void Awake()
        {
            _cc = GetComponent<CharacterController>();
            _fpc = GetComponent<FirstPersonController>();
            _traversal = GetComponent<PlayerObstacleTraversal>();
            _input = GetComponent<IPlayerInput>();
            _cam = GetComponentInChildren<Camera>();
        }

        private void Start()
        {
            EnsureUnderwaterOverlay();
        }

        private void OnDisable()
        {
            if (_inWater && _fpc != null) _fpc.ExternalMovementOverride = false;
            SetCameraSubmerged(false);
        }

        private void Update()
        {
            VoxelWorldManager world = VoxelWorldManager.Instance;
            if (world == null || _cc == null || _fpc == null) return;

            if (_traversal != null && _traversal.IsMantling) return;
            if (_fpc.IsFlying)
            {
                if (_inWater) ExitWater();
                return;
            }

            Vector3 chestPos = transform.position + Vector3.up * 0.1f;
            Vector3 camPos = _cam != null ? _cam.transform.position : transform.position + Vector3.up * 0.65f;

            bool nowInWater = world.IsWaterAt(chestPos) || world.IsWaterAt(transform.position - Vector3.up * 0.35f);
            bool nowSubmerged = world.IsWaterAt(camPos);

            SetCameraSubmerged(nowSubmerged);

            if (nowInWater && !_inWater)
            {
                EnterWater();
            }
            else if (!nowInWater && _inWater)
            {
                ExitWater();
            }

            if (!_inWater) return;

            float dt = Time.deltaTime;
            Vector2 moveIn = _input != null ? _input.MoveInput : Vector2.zero;
            Transform aim = _cam != null ? _cam.transform : transform;

            Vector3 desired = (aim.forward * moveIn.y + aim.right * moveIn.x);
            if (desired.sqrMagnitude > 1f) desired.Normalize();
            desired *= swimSpeed;

            Keyboard kb = Keyboard.current;
            bool swimUp = kb != null && kb.spaceKey.isPressed;
            bool diveDown = kb != null && (kb.leftCtrlKey.isPressed || kb.cKey.isPressed);

            if (swimUp)
            {
                desired.y += verticalSwimSpeed;
                // Impulso extra na superfície para sair do lago com facilidade!
                if (!nowSubmerged && !world.IsWaterAt(transform.position + Vector3.up * 0.55f))
                    desired.y = Mathf.Max(desired.y, 6.2f);
            }
            else if (diveDown)
            {
                desired.y -= verticalSwimSpeed;
            }
            else if (moveIn.sqrMagnitude < 0.05f)
            {
                desired.y = sinkSpeed;
            }

            _swimVelocity = Vector3.Lerp(_swimVelocity, desired, Mathf.Clamp01(waterDrag * dt));
            _cc.Move(_swimVelocity * dt);

            // Sons procedurais de braçadas ao nadar
            if (moveIn.sqrMagnitude > 0.1f || swimUp || diveDown)
            {
                _strokeTimer -= dt;
                if (_strokeTimer <= 0f)
                {
                    _strokeTimer = strokeInterval;
                    VoxelAudioManager.Instance?.PlaySwimStroke(transform.position);
                }
            }
        }

        private void EnterWater()
        {
            _inWater = true;
            _fpc.ExternalMovementOverride = true;
            _fpc.ResetVerticalVelocity();
            _swimVelocity = Vector3.down * 1.5f;
            _strokeTimer = 0.35f;
            VoxelAudioManager.Instance?.PlaySplash(transform.position);
        }

        private void ExitWater()
        {
            _inWater = false;
            _fpc.ExternalMovementOverride = false;
            _swimVelocity = Vector3.zero;
        }

        private void SetCameraSubmerged(bool submerged)
        {
            if (_cameraSubmerged == submerged) return;
            _cameraSubmerged = submerged;
            if (_underwaterOverlay != null) _underwaterOverlay.enabled = submerged;
            VoxelAudioManager.Instance?.SetUnderwaterMuffle(submerged);
        }

        private void EnsureUnderwaterOverlay()
        {
            if (_underwaterOverlay != null) return;
            GameObject hud = GameObject.Find("HUD");
            if (hud == null) return;

            Transform existing = hud.transform.Find("UnderwaterOverlay");
            if (existing != null)
            {
                _underwaterOverlay = existing.GetComponent<Image>();
                if (_underwaterOverlay != null) _underwaterOverlay.enabled = false;
                return;
            }

            GameObject go = new GameObject("UnderwaterOverlay", typeof(RectTransform));
            go.transform.SetParent(hud.transform, false);
            go.transform.SetAsFirstSibling();
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            _underwaterOverlay = go.AddComponent<Image>();
            _underwaterOverlay.color = new Color(0.08f, 0.42f, 0.58f, 0.36f);
            _underwaterOverlay.raycastTarget = false;
            _underwaterOverlay.enabled = false;
        }
    }
}
