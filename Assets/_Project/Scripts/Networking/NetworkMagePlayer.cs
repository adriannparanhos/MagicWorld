using System.Collections.Generic;
using Fusion;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Magic.UI;
using MagicWorld.Magic.Visuals;
using MagicWorld.Player;
using MagicWorld.Presentation;
using MagicWorld.Profile;
using MagicWorld.UI;
using MagicWorld.Voice;
using MagicWorld.VoxelWorld;
using MagicWorld.World;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace MagicWorld.Networking
{
    /// <summary>
    /// Jogador Mago sincronizado via Photon Fusion 2 (Host Mode):
    /// - Movimento preditivo + reconciliação em FixedUpdateNetwork com Runner.DeltaTime
    /// - Suporte completo a Gelo/Lama, Auto-Step/Mantle de 2 blocos, Natação 3D, Voo, SpeedBuff e FreezeBlock
    /// - Câmera/AudioListener/UI ativos apenas no HasInputAuthority; corpo voxel + placa de nome visíveis aos outros
    /// - Sincronização completa do MageProfileData (cabelo, cor, chapéu, cajado, pele, olhos, gênero, nome)
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    [RequireComponent(typeof(NetworkTransform))]
    [RequireComponent(typeof(CombatantIdentity))]
    [RequireComponent(typeof(HealthComponent))]
    [RequireComponent(typeof(ManaComponent))]
    [RequireComponent(typeof(NetworkCombatant))]
    public sealed class NetworkMagePlayer : NetworkBehaviour
    {
        public static readonly List<NetworkMagePlayer> AllPlayers = new List<NetworkMagePlayer>();
        public static NetworkMagePlayer LocalPlayer { get; private set; }

        [Header("Movement & Physics")]
        [SerializeField] private float moveSpeed = 7.2f;
        [SerializeField] private float jumpHeight = 3.0f;
        [SerializeField] private float gravity = -22f;
        [SerializeField] private float dashSpeed = 58f;
        [SerializeField] private float dashDuration = 0.34f;
        [SerializeField] private float dashCooldown = 0f;
        [SerializeField] private float flightSpeed = 18.0f;
        [SerializeField] private float flightMach1Speed = 343.0f;
        [SerializeField] private float flightMach2Speed = 686.0f;
        [SerializeField] private float swimSpeed = 5.2f;

        [Header("References")]
        [SerializeField] private Camera playerCamera;
        [SerializeField] private AudioListener audioListener;
        [SerializeField] private Transform spellSpawnPoint;

        // Estado de movimento sincronizado
        [Networked] public Vector3 NetworkPosition { get; set; }
        [Networked] public float NetworkYaw { get; set; }
        [Networked] public float NetworkPitch { get; set; }
        [Networked] public float VerticalVelocity { get; set; }
        [Networked] public NetworkBool IsMovingNet { get; set; }
        [Networked] public NetworkBool IsGroundedNet { get; set; }
        [Networked] public NetworkBool IsSwimmingNet { get; set; }
        [Networked] private TickTimer DashTimer { get; set; }
        [Networked] private TickTimer DashCooldownTimer { get; set; }
        [Networked] private Vector3 DashDirNet { get; set; }
        [Networked] private int DashVisualSeq { get; set; }
        [Networked] public NetworkBool IsManualFlyingNet { get; set; }
        [Networked] public byte FlightMachTier { get; set; }
        [Networked] private Vector2 LastMoveInputNet { get; set; }
        [Networked] private TickTimer FlightTimer { get; set; }
        [Networked] private TickTimer SpeedBuffTimer { get; set; }
        [Networked] private float SpeedBuffMult { get; set; }
        [Networked] private float JumpBuffMult { get; set; }
        [Networked] private TickTimer FreezeTimer { get; set; }
        [Networked] private TickTimer BlindTimer { get; set; }
        [Networked] private TickTimer StunTimer { get; set; }
        [Networked] private TickTimer SilenceTimer { get; set; }
        [Networked] private int ChillStacksNet { get; set; }
        [Networked] private TickTimer KnockbackImmuneTimer { get; set; }
        [Networked] public NetworkBool IsStealthedNet { get; set; }
        [Networked] private TickTimer StealthTimer { get; set; }
        [Networked] private TickTimer SlowTimer { get; set; }
        [Networked] private float SlowMoveMult { get; set; }
        [Networked] private float SlowJumpMult { get; set; }
        [Networked] private TickTimer RootTimer { get; set; }
        [Networked] private TickTimer AnchorHoverTimer { get; set; }
        [Networked] private NetworkButtons PrevButtons { get; set; }

        // Fallback local para testes diretos sem NetworkRunner + força externa de Quadra (Gravis/Ventus)
        private float _localFlightUntil;
        private float _localSpeedBuffUntil;
        private float _localSpeedBuffMult = 1f;
        private float _localKnockbackImmuneUntil;
        private float _localStealthUntil;
        private float _localSlowUntil;
        private float _localSlowMoveMult = 1f;
        private float _localSlowJumpMult = 1f;
        private float _localRootUntil;
        private float _localAnchorHoverUntil;
        private float _anchorHoverTargetY;
        private bool _wasAnchorHovering;
        private float _localFreezeUntil;
        private float _localBlindUntil;
        private float _localStunUntil;
        private float _localSilenceUntil;
        private int _localChillStacks;
        private float _localChillDecayAt;
        private float _surfaceDpsAccum;
        private Vector3 _externalPullVel;
        private bool _lastStealthVisual;
        private bool _lastFrozenVisual;
        private bool _lastBlindedVisual;
        private GameObject _iceBlockVisual;
        private GameObject _blindOverlayCanvas;

        public SurfaceState CurrentSurfaceState { get; private set; } = SurfaceState.Normal;
        public bool IsStandingOnFrozenSurface => CurrentSurfaceState == SurfaceState.Frozen;

        public bool IsFrozen => IsNetworkedActive
            ? !FreezeTimer.ExpiredOrNotRunning(Runner)
            : Time.time < _localFreezeUntil;

        public bool IsBlinded => IsNetworkedActive
            ? !BlindTimer.ExpiredOrNotRunning(Runner)
            : Time.time < _localBlindUntil;

        public bool IsStunned => IsNetworkedActive
            ? !StunTimer.ExpiredOrNotRunning(Runner)
            : Time.time < _localStunUntil;

        public bool IsSilenced => IsNetworkedActive
            ? !SilenceTimer.ExpiredOrNotRunning(Runner)
            : Time.time < _localSilenceUntil;

        public int CurrentChillStacks => IsNetworkedActive
            ? ChillStacksNet
            : (Time.time < _localChillDecayAt ? _localChillStacks : 0);

        public bool HasBlindOverlayActive => _blindOverlayCanvas != null && _blindOverlayCanvas.activeSelf;
        public bool HasIceBlockVisualActive => _iceBlockVisual != null && _iceBlockVisual.activeSelf;

        private bool IsNetworkedActive => Object != null && Object.IsValid && Runner != null && Runner.IsRunning;

        public bool IsFlightActive => IsNetworkedActive
            ? !FlightTimer.ExpiredOrNotRunning(Runner)
            : Time.time < _localFlightUntil;

        public bool IsKnockbackImmune => IsNetworkedActive
            ? !KnockbackImmuneTimer.ExpiredOrNotRunning(Runner)
            : Time.time < _localKnockbackImmuneUntil;

        public bool IsStealthed => IsNetworkedActive
            ? (bool)IsStealthedNet || !StealthTimer.ExpiredOrNotRunning(Runner)
            : Time.time < _localStealthUntil;

        public bool IsRooted => IsNetworkedActive
            ? !RootTimer.ExpiredOrNotRunning(Runner)
            : Time.time < _localRootUntil;

        public bool IsAnchorHovering => IsNetworkedActive
            ? !AnchorHoverTimer.ExpiredOrNotRunning(Runner)
            : Time.time < _localAnchorHoverUntil;

        public float ActiveSpeedMultiplier
        {
            get
            {
                float buff = IsNetworkedActive
                    ? (!SpeedBuffTimer.ExpiredOrNotRunning(Runner) ? Mathf.Max(1f, SpeedBuffMult) : 1f)
                    : (Time.time < _localSpeedBuffUntil ? Mathf.Max(1f, _localSpeedBuffMult) : 1f);
                float slow = IsNetworkedActive
                    ? (!SlowTimer.ExpiredOrNotRunning(Runner) ? Mathf.Clamp(SlowMoveMult, 0.15f, 1f) : 1f)
                    : (Time.time < _localSlowUntil ? Mathf.Clamp(_localSlowMoveMult, 0.15f, 1f) : 1f);
                return IsRooted ? 0f : buff * slow;
            }
        }

        public float ActiveJumpMultiplier
        {
            get
            {
                float buff = IsNetworkedActive
                    ? (!SpeedBuffTimer.ExpiredOrNotRunning(Runner) ? Mathf.Max(1f, JumpBuffMult) : 1f)
                    : 1f;
                float slow = IsNetworkedActive
                    ? (!SlowTimer.ExpiredOrNotRunning(Runner) ? Mathf.Clamp(SlowJumpMult, 0.2f, 1f) : 1f)
                    : (Time.time < _localSlowUntil ? Mathf.Clamp(_localSlowJumpMult, 0.2f, 1f) : 1f);
                return IsRooted ? 0.1f : buff * slow;
            }
        }

        // Estado do Grimório 3D sincronizado para todos na sala
        [Networked] public NetworkBool IsGrimoireOpen { get; set; }
        [Networked] public int GrimoirePageFlipCount { get; set; }

        // Perfil do Mago sincronizado (isolado por NetworkObject)
        [Networked] public NetworkString<_32> PlayerName { get; set; }
        [Networked] public NetworkString<_32> NetMageName { get; set; }
        [Networked] public byte NetGender { get; set; }
        [Networked] public byte NetSkinIndex { get; set; }
        [Networked] public byte NetEyeIndex { get; set; }
        [Networked] public byte NetHairStyleIndex { get; set; }
        [Networked] public NetworkString<_16> NetHairColorHex { get; set; }
        [Networked] public sbyte NetHatIndex { get; set; }
        [Networked] public byte NetStaffIndex { get; set; }

        private CharacterController _cc;
        private NetworkTransform _netTransform;
        private NetworkCombatant _combatant;
        private NetworkSpellCaster _spellCaster;
        private ChangeDetector _changes;

        private GameObject _bodyVisualRoot;
        private GameObject _firstPersonStaffRoot;
        private GameObject _thirdPersonStaffRoot;
        private Transform _thirdPersonStaffTip;
        private MageCameraController _cameraController;
        private BlockyCharacterAnimator _bodyAnimator;
        private FirstPersonStaffAnimator _firstPersonStaffAnimator;
        private BlockyGrimoireBook _firstPersonBook;
        private BlockyGrimoireBook _thirdPersonBook;
        private GameObject _nameplateRoot;
        private TMP_Text _nameplateText;
        private Image _remoteHpFill;
        private GameObject _burnStatusVfx;
        private GameObject _stunStatusVfx;
        private GameObject _silenceStatusVfx;
        private GameObject _wetStatusVfx;
        private GameObject _blindHeadVfx;
        private bool _lastBurningVisual;
        private bool _lastStunnedVisual;
        private bool _lastSilencedVisual;
        private bool _lastWetVisual;

        private Vector3 _horizontalVel;
        private float _localYaw;
        private float _localPitch;
        private float _mantleCooldown;
        private float _suppressPrimaryFireUntil;
        private PlayerHudView _cachedHudView;
        private float _lastSpaceTapTime = -10f;
        private int _lastDashVisualSeq;
        private float _dashTrailRemaining;
        private float _dashGhostSpawnTimer;
        private float _damageFlashRemaining;
        private bool _damageFlashActive;
        private MaterialPropertyBlock _damageFlashMpb;
        private static readonly int FlashBaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int FlashColorId = Shader.PropertyToID("_Color");
        private static readonly int FlashEmissionId = Shader.PropertyToID("_EmissionColor");
        private static Material _dashGhostMaterial;

        public bool IsManualFlying => IsManualFlyingNet;

        public Camera PlayerCamera => playerCamera;
        public Transform SpellSpawnPoint => spellSpawnPoint;
        public Transform ThirdPersonStaffTip => _thirdPersonStaffTip;
        public Transform ActiveStaffTip => _thirdPersonStaffTip != null ? _thirdPersonStaffTip : spellSpawnPoint;
        public MageCameraController CameraController => _cameraController;
        public bool IsThirdPersonCamera => true;
        public GameObject FirstPersonStaffRoot => _firstPersonStaffRoot;
        public GameObject BodyVisualRoot => _bodyVisualRoot;

        private void Awake()
        {
            _cc = GetComponent<CharacterController>();
            _netTransform = GetComponent<NetworkTransform>();
            _combatant = GetComponent<NetworkCombatant>();
            _spellCaster = GetComponent<NetworkSpellCaster>();
            if (GetComponent<PlayerParryController>() == null)
                gameObject.AddComponent<PlayerParryController>();

            _cc.stepOffset = 1.05f;
            _cc.slopeLimit = 50f;
            _cc.height = 1.85f;
            _cc.radius = 0.38f;
            _cc.center = new Vector3(0f, 0.92f, 0f);
        }

        public override void Spawned()
        {
            if (!AllPlayers.Contains(this)) AllPlayers.Add(this);
            _changes = GetChangeDetector(ChangeDetector.Source.SimulationState);

            if (VoxelWorldManager.Instance != null && VoxelWorldManager.Instance.IsWorldReady)
                VoxelWorldManager.Instance.EnsureChunkColliderReadyAt(transform.position.x, transform.position.z);

            EnsureCameraAndRig();

            if (HasStateAuthority)
            {
                NetworkPosition = transform.position;
                NetworkYaw = transform.eulerAngles.y;
                NetworkPitch = 0f;
                SpeedBuffMult = 1f;
                JumpBuffMult = 1f;
                if (string.IsNullOrEmpty(NetHairColorHex.ToString())) NetHairColorHex = "#231E2A";
            }

            bool isLocal = HasStateAuthority || (Object != null && Object.HasInputAuthority);
            if (isLocal)
            {
                LocalPlayer = this;
                _localYaw = transform.eulerAngles.y;
                _localPitch = 0f;
                SetupLocalPlayerPresentation();
                if (_cameraController != null)
                {
                    _cameraController.UpdateCameraPose(_localYaw, 0f, 0f, instant: true);
                }

                // Lê EXCLUSIVAMENTE do perfil em memória da sessão (LocalPlayerProfile) — NUNCA relê PlayerPrefs no Spawned()!
                MageProfileData profile = LocalPlayerProfile.Current;
                PlayerName = profile.mageName;
                NetMageName = profile.mageName;
                NetGender = (byte)profile.gender;
                NetSkinIndex = (byte)profile.skinColorIndex;
                NetEyeIndex = (byte)profile.eyeColorIndex;
                NetHairStyleIndex = (byte)profile.hairStyleIndex;
                NetHairColorHex = profile.hairColorHex;
                NetHatIndex = (sbyte)profile.hatIndex;
                NetStaffIndex = (byte)profile.staffIndex;

                PlayerRef myRef = Object.StateAuthority != PlayerRef.None ? Object.StateAuthority : Object.InputAuthority;
                NetworkMatchManager.Instance?.RequestRegisterPlayer(myRef);
            }
            else
            {
                SetupRemotePlayerPresentation();
            }

            RebuildMageVisuals();
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            AllPlayers.Remove(this);
            if (LocalPlayer == this) LocalPlayer = null;
        }

        private void EnsureCameraAndRig()
        {
            if (playerCamera == null)
            {
                playerCamera = GetComponentInChildren<Camera>(true);
                if (playerCamera == null)
                {
                    GameObject camGo = new GameObject("PlayerCamera");
                    camGo.transform.SetParent(transform, false);
                    camGo.transform.localPosition = new Vector3(0f, 1.58f, 0f);
                    playerCamera = camGo.AddComponent<Camera>();
                    playerCamera.tag = "MainCamera";
                    playerCamera.nearClipPlane = 0.08f;
                    playerCamera.farClipPlane = 300f;
                    audioListener = camGo.AddComponent<AudioListener>();
                    audioListener.enabled = false;
                }
            }
            if (audioListener == null && playerCamera != null)
                audioListener = playerCamera.GetComponent<AudioListener>() ?? playerCamera.gameObject.AddComponent<AudioListener>();
            if (audioListener != null)
                audioListener.enabled = false;

            if (playerCamera != null)
            {
                var urpCamData = playerCamera.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
                if (urpCamData == null)
                    urpCamData = playerCamera.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
                urpCamData.renderPostProcessing = true;
            }

            if (spellSpawnPoint == null && playerCamera != null)
            {
                GameObject sp = new GameObject("SpellSpawnPoint");
                sp.transform.SetParent(playerCamera.transform, false);
                sp.transform.localPosition = new Vector3(0.45f, -0.18f, 0.95f);
                spellSpawnPoint = sp.transform;
            }
        }

        private void SetupLocalPlayerPresentation()
        {
            // Desativa qualquer câmera e AudioListener órfãos da cena (garante exatamente 1 AudioListener ativo)
            Camera[] allCams = FindObjectsByType<Camera>();
            for (int i = 0; i < allCams.Length; i++)
            {
                if (allCams[i] != playerCamera && allCams[i].CompareTag("MainCamera"))
                {
                    allCams[i].enabled = false;
                }
            }

            AudioListener[] allListeners = FindObjectsByType<AudioListener>(FindObjectsInactive.Include);
            for (int i = 0; i < allListeners.Length; i++)
            {
                allListeners[i].enabled = allListeners[i] == audioListener;
            }

            if (playerCamera != null)
            {
                playerCamera.enabled = true;
                playerCamera.tag = "MainCamera";
                var urpCamData = playerCamera.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
                if (urpCamData == null)
                    urpCamData = playerCamera.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
                urpCamData.renderPostProcessing = true;
                SpellCameraFeedback camFb = playerCamera.GetComponent<SpellCameraFeedback>();
                if (camFb == null) camFb = playerCamera.gameObject.AddComponent<SpellCameraFeedback>();
                camFb.Initialize(playerCamera, _firstPersonStaffRoot != null ? _firstPersonStaffRoot.transform : null);
                camFb.ExternalPositionDriver = true;

                _cameraController = GetComponent<MageCameraController>();
                if (_cameraController == null) _cameraController = gameObject.AddComponent<MageCameraController>();
                _cameraController.Initialize(transform, playerCamera, isLocalOwner: true);
                _cameraController.OnPerspectiveChanged -= ApplyLocalCameraPerspectiveVisuals;
                _cameraController.OnPerspectiveChanged += ApplyLocalCameraPerspectiveVisuals;
            }
            if (audioListener != null) audioListener.enabled = true;

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;

            // Conecta HUD e sistema de Voz/Grimório/Texto da cena ao Player local em rede
            LocalSpellAuthority localAuth = GetComponent<LocalSpellAuthority>();
            PlayerHudView hud = FindAnyObjectByType<PlayerHudView>();
            if (hud != null)
            {
                hud.RebindProviders(
                    GetComponent<HealthComponent>(),
                    GetComponent<ManaComponent>(),
                    localAuth);
            }

            PlayerDamageFeedbackView dmgFeedback = FindAnyObjectByType<PlayerDamageFeedbackView>();
            if (dmgFeedback != null)
            {
                dmgFeedback.RebindHealthProvider(GetComponent<HealthComponent>());
            }

            VoiceSpellRecorder voiceRecorder = FindAnyObjectByType<VoiceSpellRecorder>(FindObjectsInactive.Include);
            if (voiceRecorder != null)
            {
                voiceRecorder.gameObject.SetActive(true);
                voiceRecorder.RebindToPlayer(localAuth, playerCamera, spellSpawnPoint);

                // Conecta a moldagem 3D em tempo real e a conjuração modular às palavras faladas no dialeto (V)
                LiveSpellSculptor sculptor = GetComponent<LiveSpellSculptor>();
                if (sculptor != null)
                {
                    voiceRecorder.OnDialectBlueprintUpdated += sculptor.SetDraftLocal;
                    voiceRecorder.OnDialectSpellFinalized += bp =>
                    {
                        sculptor.ClearSculptLocal();
                        CastModularBlueprintFromLocal(bp);
                    };
                }
            }

            // Garante que o novo Grimório 3D Diegético (G + 1..7) esteja ativo com seu próprio ScreenSpaceOverlay Canvas
            if (GrimoirePageController.Instance == null)
            {
                GameObject grimGo = new GameObject("GrimoirePageController");
                grimGo.AddComponent<GrimoirePageController>();
            }

            if (GrimoirePageController.Instance != null)
            {
                GrimoirePageController.Instance.OnSpellCastRequested += CastModularBlueprintFromLocal;
            }
        }

        public void SetGrimoireOpenLocal(bool open)
        {
            if (_firstPersonBook != null) _firstPersonBook.SetOpen(open);
            if (_thirdPersonBook != null) _thirdPersonBook.SetOpen(open);
            if (_bodyAnimator != null) _bodyAnimator.SetHoldingGrimoire(open);

            if (Object != null && Object.IsValid && HasStateAuthority)
            {
                IsGrimoireOpen = open;
            }
        }

        public void TriggerGrimoirePageFlipLocal(bool forward)
        {
            if (_firstPersonBook != null) _firstPersonBook.TriggerPageFlip(forward, playSound: true);
            if (_thirdPersonBook != null) _thirdPersonBook.TriggerPageFlip(forward, playSound: false);

            if (Object != null && Object.IsValid && HasStateAuthority)
            {
                GrimoirePageFlipCount++;
            }
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        private void RPC_SetGrimoireOpen(NetworkBool open)
        {
            if (!HasStateAuthority) return;
            IsGrimoireOpen = open;
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        private void RPC_NotifyGrimoirePageFlip()
        {
            if (!HasStateAuthority) return;
            GrimoirePageFlipCount++;
        }

        /// <summary>
        /// Calcula origem de disparo, direção exata e ponto de impacto alinhados ao centro do Crosshair
        /// da PlayerCamera (funciona com precisão tanto em 1ª quanto em 3ª Pessoa Over-the-Shoulder).
        /// </summary>
        public void GetCrosshairAim(out Vector3 spawnOrigin, out Vector3 shootDir, out Vector3 aimPoint, float maxRange = 60f)
        {
            Camera cam = playerCamera != null ? playerCamera : Camera.main;
            Vector3 camOrigin = cam != null ? cam.transform.position : (transform.position + Vector3.up * 1.58f);
            Vector3 camFwd = cam != null ? cam.transform.forward : (Quaternion.Euler(_localPitch, _localYaw, 0f) * Vector3.forward);
            camFwd.Normalize();

            aimPoint = camOrigin + camFwd * maxRange;
            RaycastHit[] hits = Physics.RaycastAll(camOrigin, camFwd, maxRange, ~0, QueryTriggerInteraction.Ignore);
            float bestDist = maxRange;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col == null) continue;
                if (col.transform.IsChildOf(transform)) continue;
                if (col.GetComponent<MagicWorld.Magic.Execution.SpellCollisionVolume>() != null) continue;
                if (hits[i].distance < 0.25f) continue;

                if (hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    aimPoint = hits[i].point;
                }
            }

            if (IsThirdPersonCamera)
            {
                if (_thirdPersonStaffTip != null)
                {
                    spawnOrigin = _thirdPersonStaffTip.position;
                }
                else
                {
                    Vector3 flatFwd = new Vector3(camFwd.x, 0f, camFwd.z);
                    if (flatFwd.sqrMagnitude < 0.001f) flatFwd = transform.forward;
                    flatFwd.Normalize();
                    spawnOrigin = transform.position + Vector3.up * 1.45f + transform.right * 0.35f + flatFwd * 0.75f;
                }
            }
            else
            {
                spawnOrigin = spellSpawnPoint != null
                    ? spellSpawnPoint.position
                    : transform.position + Vector3.up * 1.45f + camFwd * 0.65f;
            }

            Vector3 toAim = aimPoint - spawnOrigin;
            shootDir = toAim.sqrMagnitude > 0.04f ? toAim.normalized : camFwd;
        }

        private void CastModularBlueprintFromLocal(MagicWorld.Magic.Core.SpellBlueprint bp)
        {
            if (bp == null || _spellCaster == null) return;
            if (_combatant != null && _combatant.IsDead) return;
            if (NetworkMatchManager.Instance != null && NetworkMatchManager.Instance.IsMatchEnded) return;
            GetCrosshairAim(out Vector3 origin, out Vector3 dir, out Vector3 aimPoint, 50f);
            _spellCaster.RequestCastModularSpell(bp, origin, dir, aimPoint);
        }

        private void SetupRemotePlayerPresentation()
        {
            if (playerCamera != null) playerCamera.enabled = false;
            if (audioListener != null) audioListener.enabled = false;
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        private void RPC_SubmitMageProfile(
            NetworkString<_32> mageName, byte gender, byte skinIdx, byte eyeIdx,
            byte hairIdx, NetworkString<_16> hairHex, sbyte hatIdx, byte staffIdx)
        {
            NetMageName = mageName;
            NetGender = gender;
            NetSkinIndex = skinIdx;
            NetEyeIndex = eyeIdx;
            NetHairStyleIndex = hairIdx;
            NetHairColorHex = hairHex;
            NetHatIndex = hatIdx;
            NetStaffIndex = staffIdx;

            if (_combatant != null && _combatant.Identity != null)
            {
                NetworkMatchManager.Instance?.UpdateCombatantNameOnHost(_combatant.Identity.PlayerId, mageName.ToString());
            }
        }

        public void RestoreControlFromUI(float suppressFireSeconds = 0.20f)
        {
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(null);

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            _suppressPrimaryFireUntil = Time.unscaledTime + suppressFireSeconds;
        }

        public void TriggerCastAnimation(int castStyle = 0, float channelDuration = 0f)
        {
            _bodyAnimator?.TriggerCastAnimation(castStyle, channelDuration);
            _firstPersonStaffAnimator?.TriggerCastAnimation();
            if (HasStateAuthority) TriggerCameraMicroShake(castStyle == 1 || castStyle == 2 ? 0.11f : 0.06f, 0.10f);
        }

        public void TriggerGrandCastAnimation(float duration = 2.0f)
        {
            _bodyAnimator?.TriggerGrandCastAnimation(duration);
            _firstPersonStaffAnimator?.TriggerCastAnimation();
            if (HasStateAuthority) TriggerCameraMicroShake(0.18f, 0.22f);
        }

        public void TriggerCameraMicroShake(float intensity, float duration = 0.14f)
        {
            if (_cameraController != null)
                _cameraController.TriggerMicroShake(intensity, duration);
        }

        public void TriggerDamageFlash(float duration = 0.10f)
        {
            _damageFlashRemaining = Mathf.Max(_damageFlashRemaining, duration);
            ApplyDamageFlashToBody(true);
        }

        private void ApplyDamageFlashToBody(bool flashOn)
        {
            if (_bodyVisualRoot == null) return;
            _damageFlashActive = flashOn;
            Renderer[] rends = _bodyVisualRoot.GetComponentsInChildren<Renderer>(true);
            if (flashOn)
            {
                if (_damageFlashMpb == null) _damageFlashMpb = new MaterialPropertyBlock();
                Color flashCol = new Color(2.2f, 0.48f, 0.48f, 1f);
                _damageFlashMpb.SetColor(FlashBaseColorId, flashCol);
                _damageFlashMpb.SetColor(FlashColorId, flashCol);
                _damageFlashMpb.SetColor(FlashEmissionId, new Color(2.6f, 0.55f, 0.45f, 1f));
                for (int i = 0; i < rends.Length; i++)
                {
                    if (rends[i] != null) rends[i].SetPropertyBlock(_damageFlashMpb);
                }
            }
            else
            {
                for (int i = 0; i < rends.Length; i++)
                {
                    if (rends[i] != null) rends[i].SetPropertyBlock(null);
                }
            }
        }

        private void Update()
        {
            bool isNetworked = Object != null && Object.IsValid;

            // 1. Leitura de Mouse Look 1x por frame de renderização (elimina travamentos e lentidão em qualquer FPS!)
            if ((isNetworked && HasStateAuthority) || !IsNetworkedActive)
            {
                bool uiOpen = Cursor.lockState != CursorLockMode.Locked ||
                              (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null);
                Mouse mouse = Mouse.current;
                if (!uiOpen && mouse != null)
                {
                    float sens = Mathf.Max(0.12f, GameSettingsService.MouseSensitivity);
                    Vector2 delta = mouse.delta.ReadValue();
                    delta.x = Mathf.Clamp(delta.x, -120f, 120f);
                    delta.y = Mathf.Clamp(delta.y, -120f, 120f);
                    _localYaw = (_localYaw + delta.x * sens) % 360f;
                    if (_localYaw < 0f) _localYaw += 360f;
                    _localPitch = Mathf.Clamp(_localPitch - delta.y * sens, -65f, 72f);
                    transform.rotation = Quaternion.Euler(0f, _localYaw, 0f);
                }

                // Alternar marcha de voo Mach 1 / Mach 2 com [E] ou [Left Ctrl] enquanto voa (sem cones/anéis/speedlines na tela)
                Keyboard kb = Keyboard.current;
                if (!uiOpen && kb != null && IsManualFlyingNet &&
                    (kb.eKey.wasPressedThisFrame || kb.leftCtrlKey.wasPressedThisFrame))
                {
                    FlightMachTier = (byte)((FlightMachTier + 1) % 3);
                    if (FlightMachTier > 0)
                    {
                        MagicWorld.Magic.Audio.SpellAudioLibrary.PlayDash(transform.position);
                    }
                }

                // Alternar elemento base do disparo LMB com [TAB] (7 elementos: Ignis, Aqua, Terra, Ventus, Lux, Umbra, Gravis)
                bool grimoireOpen = MagicWorld.Magic.UI.GrimoirePageController.Instance != null && MagicWorld.Magic.UI.GrimoirePageController.Instance.IsOpen;
                bool voiceNamingOpen = MagicWorld.Magic.Voice.VoiceSpellController.Instance != null && MagicWorld.Magic.Voice.VoiceSpellController.Instance.IsNamingModalOpen;
                if (!uiOpen && !grimoireOpen && !voiceNamingOpen && kb != null && kb.tabKey.wasPressedThisFrame)
                {
                    _spellCaster?.CyclePrimaryElement();
                }

                // Atualiza badge do LMB + Recast no canto inferior direito com ícone elemental (cacheado, zero Find por frame!)
                if (_spellCaster != null && _spellCaster.PrimaryController != null)
                {
                    if (_cachedHudView == null) _cachedHudView = FindAnyObjectByType<PlayerHudView>();
                    if (_cachedHudView != null)
                    {
                        string lmbText = _spellCaster.PrimaryController.GetHudDisplayText(out Color lmbCol);
                        _cachedHudView.UpdatePrimaryElementHud(lmbText, lmbCol, _spellCaster.PrimaryController.SelectedElement);

                        MagicWorld.Magic.UI.GrimoirePageController grim = MagicWorld.Magic.UI.GrimoirePageController.Instance;
                        if (grim != null && grim.HasLastCastSpell)
                            _cachedHudView.UpdateRecastHud($"[R] Recast: {grim.LastCastSummary}", grim.LastCastColor);
                        else
                            _cachedHudView.UpdateRecastHud("[G] Grimório 1-7 · Montar Magia", new Color(0.68f, 0.80f, 0.94f, 0.85f));
                    }
                }
            }

            // 2. Projeção visual estilo Mega Man X5/X6 (Afterimage Ghost Trail) sincronizada em todos os clientes
            if (_dashTrailRemaining > 0f)
            {
                _dashTrailRemaining -= Time.deltaTime;
                _dashGhostSpawnTimer -= Time.deltaTime;
                if (_dashGhostSpawnTimer <= 0f)
                {
                    _dashGhostSpawnTimer = 0.032f;
                    SpawnDashAfterimage();
                }
            }

            // 2b. Flash visual de dano (0.1s branco/vermelho via MaterialPropertyBlock)
            if (_damageFlashRemaining > 0f)
            {
                _damageFlashRemaining -= Time.deltaTime;
                if (_damageFlashRemaining <= 0f && _damageFlashActive)
                {
                    ApplyDamageFlashToBody(false);
                }
            }

            // 2c. Inclinação do personagem no voo (Banking / Tilt suave estilo anime — sem VFX bloqueando a tela)
            UpdateFlightBankingTilt(Time.deltaTime);

            // 3. Em modo offline (sem NetworkRunner), mantém visuais de Frozen/Blind e câmera local sincronizados no Update
            if (!IsNetworkedActive)
            {
                SyncElementalStatusVisuals();
                if (_cameraController != null)
                {
                    _cameraController.PollLocalInput();

                    // FOV Dinâmico (sensação de velocidade estilo anime em Dash e Voo Normal / Mach 1 / Mach 2)
                    bool dashingNow = _dashTrailRemaining > 0.01f;
                    bool flyingNow = IsManualFlyingNet || !FlightTimer.ExpiredOrNotRunning(Runner);
                    bool movingNow = LastMoveInputNet.sqrMagnitude > 0.04f;
                    float desiredFov = _cameraController.BaseFov;
                    if (dashingNow)
                    {
                        desiredFov = flyingNow && FlightMachTier == 2 ? 90f
                            : (flyingNow && FlightMachTier == 1 ? 82f : 76f);
                    }
                    else if (flyingNow && movingNow)
                    {
                        desiredFov = FlightMachTier == 2 ? 86f : (FlightMachTier == 1 ? 78f : 68f);
                    }
                    else if (IsAnchorHovering)
                    {
                        desiredFov = _cameraController.BaseFov + 7.5f;
                    }
                    _cameraController.SetTargetFov(desiredFov);

                    Vector3 shakeOffset = SpellCameraFeedback.LocalInstance != null ? SpellCameraFeedback.LocalInstance.CurrentShakeOffset : Vector3.zero;
                    _cameraController.UpdateCameraPose(_localYaw, _localPitch, Time.deltaTime, instant: false, shakeLocalOffset: shakeOffset);
                }
            }
        }

        public NetworkInputData SampleLocalInput()
        {
            NetworkInputData input = new NetworkInputData();
            bool uiOpen = Cursor.lockState != CursorLockMode.Locked ||
                          (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null);

            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;

            input.Yaw = _localYaw;
            input.Pitch = _localPitch;

            bool grimOpen = MagicWorld.Magic.UI.GrimoirePageController.Instance != null && MagicWorld.Magic.UI.GrimoirePageController.Instance.IsOpen;

            if (!uiOpen && kb != null)
            {
                float x = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
                float y = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
                input.Move = new Vector2(x, y);

                input.Buttons.Set(MageInputButton.Jump, kb.spaceKey.isPressed);
                input.Buttons.Set(MageInputButton.Dash, kb.leftShiftKey.isPressed);
                input.Buttons.Set(MageInputButton.SwimUp, kb.spaceKey.isPressed);
                input.Buttons.Set(MageInputButton.SwimDown, kb.leftCtrlKey.isPressed);
                input.Buttons.Set(MageInputButton.CloseArmedRing, !grimOpen && kb.fKey.isPressed);
            }

            if (!uiOpen && mouse != null)
            {
                bool allowPrimary = !grimOpen && Time.unscaledTime >= _suppressPrimaryFireUntil;
                input.Buttons.Set(MageInputButton.PrimaryFire, allowPrimary && mouse.leftButton.isPressed);
                // RMB agora é exclusivo do Push-to-Talk (VoiceSpellController)
                input.Buttons.Set(MageInputButton.SecondaryFire, false);
            }

            return input;
        }

        public override void FixedUpdateNetwork()
        {
            // Em GameMode.Shared, apenas o dono do avatar (HasStateAuthority) simula movimento/pulo/gravidade/rotação usando Runner.DeltaTime!
            if (!HasStateAuthority) return;

            if ((_combatant != null && _combatant.IsDead) ||
                (NetworkMatchManager.Instance != null && NetworkMatchManager.Instance.IsMatchEnded))
                return;

            // Aguarda o terreno voxel e seus colliders ficarem prontos antes de aplicar gravidade/movimento
            if (VoxelWorldManager.Instance != null)
            {
                if (!VoxelWorldManager.Instance.IsWorldReady)
                {
                    VerticalVelocity = 0f;
                    return;
                }
                VoxelWorldManager.Instance.EnsureChunkColliderReadyAt(transform.position.x, transform.position.z);
            }

            // Rede de segurança anti-void / anti-NaN / anti-extrapolação de arena: impede que qualquer magia arremesse o mago para fora do mapa!
            Vector3 curPos = transform.position;
            bool posInvalid = float.IsNaN(curPos.x) || float.IsNaN(curPos.y) || float.IsNaN(curPos.z)
                || float.IsInfinity(curPos.x) || float.IsInfinity(curPos.y) || float.IsInfinity(curPos.z);
            float maxHorizBound = VoxelWorldManager.Instance != null ? (VoxelWorldManager.Instance.WorldHalfExtent + 28f) : 160f;
            if (posInvalid || curPos.y < 0.5f || curPos.y > 265f || Mathf.Abs(curPos.x) > maxHorizBound || Mathf.Abs(curPos.z) > maxHorizBound)
            {
                _externalPullVel = Vector3.zero;
                _horizontalVel = Vector3.zero;
                VerticalVelocity = 0f;
                if (posInvalid || curPos.y < 0.5f)
                {
                    var occupied = FusionLobbyService.CollectActivePlayerPositions(this);
                    Vector3 safePos = FusionLobbyService.FindSafeRandomSpawnPosition(occupied, 24f);
                    TeleportAuthoritative(safePos);
                }
                else
                {
                    Vector3 clampedPos = new Vector3(
                        Mathf.Clamp(curPos.x, -maxHorizBound + 4f, maxHorizBound - 4f),
                        Mathf.Clamp(curPos.y, 12f, 255f),
                        Mathf.Clamp(curPos.z, -maxHorizBound + 4f, maxHorizBound - 4f));
                    TeleportAuthoritative(clampedPos);
                }
                return;
            }

            if (audioListener != null && !audioListener.enabled)
                audioListener.enabled = true;

            float dt = Runner.DeltaTime;
            bool isFrozen = !FreezeTimer.ExpiredOrNotRunning(Runner);
            bool isStunned = !StunTimer.ExpiredOrNotRunning(Runner);

            // Em Shared Mode lê diretamente o input local no tick fixo (0 lag e velocidade 100% idêntica independente de FPS)
            NetworkInputData input;
            if (Runner.GameMode == GameMode.Shared)
            {
                input = SampleLocalInput();
            }
            else if (!GetInput(out input))
            {
                input = SampleLocalInput();
            }

            NetworkYaw = input.Yaw;
            NetworkPitch = input.Pitch;

            transform.rotation = Quaternion.Euler(0f, NetworkYaw, 0f);
            if (playerCamera != null && _cameraController == null)
                playerCamera.transform.localRotation = Quaternion.Euler(NetworkPitch, 0f, 0f);

            if (!isFrozen && !isStunned)
            {
                SimulateMovement(input, dt);
                HandleActionButtons(input);
            }
            PrevButtons = input.Buttons;
            NetworkPosition = transform.position;
        }

        private void SimulateMovement(NetworkInputData input, float dt)
        {
            bool inWater = CheckInWater();
            IsSwimmingNet = inWater;
            bool isGrounded = _cc.isGrounded;
            IsGroundedNet = isGrounded;

            // VoxelSurfaceStateManager + VoxelWorldManager (Frozen / Muddy / Burning / Molten)
            float surfaceSpeedMult = 1f;
            float surfaceJumpMult = 1f;
            float surfaceAccel = 18f;
            SurfaceState surface = SurfaceState.Normal;
            if (isGrounded && !inWater)
            {
                Vector3 feetProbe = transform.position - Vector3.up * 0.15f;
                if (VoxelSurfaceStateManager.Instance != null)
                {
                    surface = VoxelSurfaceStateManager.Instance.GetSurfaceStateAt(feetProbe);
                }
                else if (VoxelWorldManager.Instance != null)
                {
                    BlockType under = VoxelWorldManager.Instance.GetBlockAt(feetProbe);
                    if (under == BlockType.Ice) surface = SurfaceState.Frozen;
                    else if (under == BlockType.Mud) surface = SurfaceState.Muddy;
                    else if (under == BlockType.MagmaVolatile) surface = SurfaceState.Molten;
                }

                if (surface == SurfaceState.Frozen)
                {
                    // Atrito quase zero / escorregadio
                    surfaceSpeedMult = 1.12f;
                    surfaceAccel = 1.2f;
                }
                else if (surface == SurfaceState.Muddy)
                {
                    // Lama: -45% velocidade e -40% altura do pulo
                    surfaceSpeedMult = 0.55f;
                    surfaceJumpMult = 0.60f;
                    surfaceAccel = 12f;
                }
                else if (surface == SurfaceState.Burning || surface == SurfaceState.Molten)
                {
                    _surfaceDpsAccum += dt;
                    if (_surfaceDpsAccum >= 0.50f)
                    {
                        _surfaceDpsAccum = 0f;
                        float dps = surface == SurfaceState.Molten
                            ? VoxelSurfaceStateManager.MoltenDps
                            : VoxelSurfaceStateManager.BurningDps;
                        if (_combatant != null && !_combatant.IsDead)
                        {
                            _combatant.ApplyAuthoritativeDamage(
                                new DamageContext("SurfaceHazard", TeamId.None, dps * 0.50f, transform.position + Vector3.up, surface.ToString()),
                                allowSelfDamage: true);
                        }
                    }
                }
                else
                {
                    _surfaceDpsAccum = 0f;
                }
            }
            CurrentSurfaceState = surface;

            bool hasBuff = !SpeedBuffTimer.ExpiredOrNotRunning(Runner);
            bool hasSlow = !SlowTimer.ExpiredOrNotRunning(Runner);
            bool isRooted = !RootTimer.ExpiredOrNotRunning(Runner);
            bool isAnchorHovering = !AnchorHoverTimer.ExpiredOrNotRunning(Runner);
            IsStealthedNet = !StealthTimer.ExpiredOrNotRunning(Runner);

            // Ancoragem Flutuante (FLUX Triplo): trava o mago pairando no ar enquanto gira a mira 360° para varrer o feixe!
            if (isAnchorHovering)
            {
                if (!_wasAnchorHovering)
                {
                    _wasAnchorHovering = true;
                    float desiredY = transform.position.y;
                    if (isGrounded)
                        desiredY = transform.position.y + 1.35f;
                    else if (Physics.Raycast(transform.position + Vector3.up * 0.2f, Vector3.down, out RaycastHit gHit, 2.2f, ~0, QueryTriggerInteraction.Ignore))
                        desiredY = Mathf.Max(transform.position.y, gHit.point.y + 1.35f);
                    _anchorHoverTargetY = desiredY;
                }

                IsMovingNet = false;
                LastMoveInputNet = Vector2.zero;
                _horizontalVel = Vector3.zero;
                float bob = Mathf.Sin(Runner.SimulationTime * 3.4f) * 0.14f;
                float yErr = (_anchorHoverTargetY + bob) - transform.position.y;
                VerticalVelocity = Mathf.Clamp(yErr * 7.5f, -6f, 8f);
                _cc.Move(Vector3.up * (VerticalVelocity * dt));
                return;
            }
            _wasAnchorHovering = false;

            float buffSpd = hasBuff ? Mathf.Max(1f, SpeedBuffMult) : 1f;
            float buffJmp = hasBuff ? Mathf.Max(1f, JumpBuffMult) : 1f;
            float slowSpd = hasSlow ? Mathf.Clamp(SlowMoveMult, 0.15f, 1f) : 1f;
            float slowJmp = hasSlow ? Mathf.Clamp(SlowJumpMult, 0.2f, 1f) : 1f;
            if (isRooted) { slowSpd = 0f; slowJmp = 0.1f; }

            Vector3 moveDir = isRooted ? Vector3.zero : (transform.right * input.Move.x + transform.forward * input.Move.y);
            if (moveDir.sqrMagnitude > 1f) moveDir.Normalize();
            IsMovingNet = moveDir.sqrMagnitude > 0.01f;
            LastMoveInputNet = isRooted ? Vector2.zero : input.Move;

            // Voo manual via duplo toque na Barra de Espaço (toggle ON/OFF sem precisar segurar!)
            if (isRooted)
            {
                IsManualFlyingNet = false;
                FlightMachTier = 0;
            }
            else if (input.Buttons.WasPressed(PrevButtons, MageInputButton.Jump))
            {
                float simTime = Runner.SimulationTime;
                if (simTime - _lastSpaceTapTime <= 0.35f)
                {
                    IsManualFlyingNet = !IsManualFlyingNet;
                    _lastSpaceTapTime = -10f;
                    if (IsManualFlyingNet)
                    {
                        VerticalVelocity = Mathf.Max(VerticalVelocity, 2.5f);
                    }
                    else
                    {
                        FlightMachTier = 0;
                    }
                }
                else
                {
                    _lastSpaceTapTime = simTime;
                }
            }

            bool isFlying = IsManualFlyingNet || !FlightTimer.ExpiredOrNotRunning(Runner);

            // Direção de mira 3D da câmera (usada no voo e no dash aéreo)
            Quaternion aimRot = Quaternion.Euler(NetworkPitch, NetworkYaw, 0f);
            Vector3 aimFwd3D = aimRot * Vector3.forward;
            Vector3 aimRight3D = aimRot * Vector3.right;

            // Dash infinito (sem cooldown!) — bloqueado apenas se enraizado por Umbra + Quadra
            bool dashPressed = !isRooted && input.Buttons.WasPressed(PrevButtons, MageInputButton.Dash);
            if (dashPressed)
            {
                if (isFlying)
                {
                    Vector3 flyDashDir = aimFwd3D * input.Move.y + aimRight3D * input.Move.x;
                    DashDirNet = flyDashDir.sqrMagnitude > 0.01f ? flyDashDir.normalized : aimFwd3D;
                }
                else
                {
                    DashDirNet = moveDir.sqrMagnitude > 0.01f ? moveDir : transform.forward;
                }
                DashTimer = TickTimer.CreateFromSeconds(Runner, dashDuration);
                DashVisualSeq++;
            }

            bool isDashing = !isRooted && !DashTimer.ExpiredOrNotRunning(Runner);
            Vector3 horiz;
            if (isDashing)
            {
                float activeDashSpeed = dashSpeed;
                if (isFlying)
                {
                    float currentMachSpd = FlightMachTier == 2 ? flightMach2Speed
                        : (FlightMachTier == 1 ? flightMach1Speed : flightSpeed);
                    activeDashSpeed = Mathf.Max(dashSpeed, currentMachSpd * 1.40f);
                }

                horiz = new Vector3(DashDirNet.x, 0f, DashDirNet.z) * activeDashSpeed;
                _horizontalVel = horiz;
                if (isFlying)
                {
                    VerticalVelocity = DashDirNet.y * activeDashSpeed;
                }
            }
            else if (isFlying)
            {
                // Voo 3D direcionado pela mira (Normal / Mach 1 / Mach 2):
                // W voa para onde a câmera mira (cima/baixo/frente), S voa para trás (kiting back), A/D strafe.
                float activeFlySpd = FlightMachTier == 2 ? flightMach2Speed
                    : (FlightMachTier == 1 ? flightMach1Speed : flightSpeed);
                Vector3 flyInput = aimFwd3D * input.Move.y + aimRight3D * input.Move.x;
                if (flyInput.sqrMagnitude > 1f) flyInput.Normalize();
                Vector3 targetFlyVel = flyInput * (activeFlySpd * buffSpd * slowSpd);
                Vector3 desiredHoriz = new Vector3(targetFlyVel.x, 0f, targetFlyVel.z);
                _horizontalVel = Vector3.Lerp(_horizontalVel, desiredHoriz, Mathf.Clamp01(10f * dt));
                horiz = _horizontalVel;
                VerticalVelocity = Mathf.Lerp(VerticalVelocity, targetFlyVel.y, Mathf.Clamp01(10f * dt));
            }
            else
            {
                float targetSpd = (inWater ? swimSpeed : moveSpeed) * surfaceSpeedMult * buffSpd * slowSpd;
                Vector3 desired = moveDir * targetSpd;
                _horizontalVel = Vector3.Lerp(_horizontalVel, desired, Mathf.Clamp01(surfaceAccel * dt));
                horiz = _horizontalVel;
            }

            if (isFlying)
            {
                // Velocidade vertical já calculada pelo vetor 3D da câmera acima
            }
            else if (inWater)
            {
                float targetY = -0.6f;
                if (input.Buttons.IsSet(MageInputButton.SwimUp)) targetY = 4.6f;
                else if (input.Buttons.IsSet(MageInputButton.SwimDown)) targetY = -4.2f;
                VerticalVelocity = Mathf.Lerp(VerticalVelocity, targetY, 6f * dt);
            }
            else
            {
                if (isGrounded && VerticalVelocity < 0f) VerticalVelocity = -2f;
                if (input.Buttons.WasPressed(PrevButtons, MageInputButton.Jump))
                {
                    if (isGrounded)
                    {
                        VerticalVelocity = Mathf.Sqrt(jumpHeight * buffJmp * slowJmp * surfaceJumpMult * -2f * gravity);
                    }
                    else if (!isRooted)
                    {
                        TryMantleTwoBlocks();
                    }
                }
                VerticalVelocity += gravity * dt;
            }

            // Aplica força externa de controle (Gravis puxando com força 3D no chão e no voo / Ventus empurrando)
            float externalY = 0f;
            if (_externalPullVel.sqrMagnitude > 0.01f)
            {
                if (IsKnockbackImmune)
                {
                    _externalPullVel = Vector3.zero;
                }
                else
                {
                    horiz += new Vector3(_externalPullVel.x, 0f, _externalPullVel.z);
                    if (Mathf.Abs(_externalPullVel.y) > 0.05f)
                    {
                        externalY = _externalPullVel.y;
                        if (!isFlying && _externalPullVel.y > 2.5f && isGrounded)
                            VerticalVelocity = Mathf.Max(VerticalVelocity, Mathf.Min(10f, _externalPullVel.y * 0.55f));
                    }
                    _externalPullVel = Vector3.Lerp(_externalPullVel, Vector3.zero, Mathf.Clamp01(dt * 5.0f));
                }
            }

            if (_mantleCooldown > 0f) _mantleCooldown -= dt;
            _cc.Move((horiz + Vector3.up * (VerticalVelocity + externalY)) * dt);
        }

        private void TryMantleTwoBlocks()
        {
            if (_mantleCooldown > 0f) return;
            Vector3 chestOrigin = transform.position + Vector3.up * 1.15f;
            Vector3 headOrigin = transform.position + Vector3.up * 2.25f;
            if (Physics.Raycast(chestOrigin, transform.forward, 0.95f) &&
                !Physics.Raycast(headOrigin, transform.forward, 1.05f))
            {
                VerticalVelocity = 9.5f;
                _mantleCooldown = 0.45f;
            }
        }

        private bool CheckInWater()
        {
            if (VoxelWorldManager.Instance == null) return false;
            BlockType torso = VoxelWorldManager.Instance.GetBlockAt(transform.position + Vector3.up * 0.9f);
            return torso == BlockType.Water;
        }

        private void HandleActionButtons(NetworkInputData input)
        {
            if (_spellCaster == null) return;
            Vector3 origin;
            Vector3 dir;
            Vector3 aimPt;
            if (HasStateAuthority && playerCamera != null)
            {
                GetCrosshairAim(out origin, out dir, out aimPt, 60f);
            }
            else
            {
                dir = (Quaternion.Euler(NetworkPitch, NetworkYaw, 0f) * Vector3.forward).normalized;
                origin = transform.position + Vector3.up * 1.45f + dir * 0.70f;
                aimPt = origin + dir * 24f;
                if (Physics.Raycast(origin, dir, out RaycastHit hit, 60f, ~0, QueryTriggerInteraction.Ignore)) aimPt = hit.point;
            }

            bool primaryHeld = input.Buttons.IsSet(MageInputButton.PrimaryFire);
            bool primaryPressed = input.Buttons.WasPressed(PrevButtons, MageInputButton.PrimaryFire);
            bool primaryReleased = PrevButtons.IsSet(MageInputButton.PrimaryFire) && !primaryHeld;
            float actionDt = Runner != null ? Runner.DeltaTime : Time.fixedDeltaTime;
            _spellCaster.HandlePrimaryFireFromFUN(primaryHeld, primaryPressed, primaryReleased, origin, dir, aimPt, actionDt);

            if (input.Buttons.WasPressed(PrevButtons, MageInputButton.CloseArmedRing))
            {
                _spellCaster.TriggerCloseArmedFromFUN(origin, dir, aimPt);
            }
        }

        public override void Render()
        {
            // Com NetworkTransform no prefab, proxies (!HasStateAuthority) são interpolados suavemente pelo Fusion 2!
            if (_netTransform == null && !HasStateAuthority)
            {
                transform.position = Vector3.Lerp(transform.position, NetworkPosition, Time.deltaTime * 18f);
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, NetworkYaw, 0f), Time.deltaTime * 18f);
            }
            else if (HasStateAuthority && playerCamera != null)
            {
                // Rotação instantânea da câmera local + controle 1ª/3ª pessoa (Tecla C + Zoom Scroll + Anti-Clipping)
                transform.rotation = Quaternion.Euler(0f, _localYaw, 0f);
                if (_cameraController != null)
                {
                    _cameraController.PollLocalInput();

                    // FOV Dinâmico (sensação de velocidade estilo anime em Dash e Voo Normal / Mach 1 / Mach 2)
                    bool dashingNow = _dashTrailRemaining > 0.01f;
                    bool flyingNow = IsManualFlyingNet || !FlightTimer.ExpiredOrNotRunning(Runner);
                    bool movingNow = LastMoveInputNet.sqrMagnitude > 0.04f;
                    float desiredFov = _cameraController.BaseFov;
                    if (dashingNow)
                    {
                        desiredFov = flyingNow && FlightMachTier == 2 ? 90f
                            : (flyingNow && FlightMachTier == 1 ? 82f : 76f);
                    }
                    else if (flyingNow && movingNow)
                    {
                        desiredFov = FlightMachTier == 2 ? 86f : (FlightMachTier == 1 ? 78f : 68f);
                    }
                    else if (IsAnchorHovering)
                    {
                        desiredFov = _cameraController.BaseFov + 7.5f;
                    }
                    _cameraController.SetTargetFov(desiredFov);

                    Vector3 shakeOffset = SpellCameraFeedback.LocalInstance != null ? SpellCameraFeedback.LocalInstance.CurrentShakeOffset : Vector3.zero;
                    _cameraController.UpdateCameraPose(_localYaw, _localPitch, Time.deltaTime, instant: false, shakeLocalOffset: shakeOffset);
                }
                else
                {
                    playerCamera.transform.localRotation = Quaternion.Euler(_localPitch, 0f, 0f);
                }
            }

            bool curStealth = IsStealthed;
            if (_lastStealthVisual != curStealth)
            {
                _lastStealthVisual = curStealth;
                ApplyStealthVisual(curStealth);
            }

            SyncElementalStatusVisuals();

            if (DashVisualSeq != _lastDashVisualSeq)
            {
                _lastDashVisualSeq = DashVisualSeq;
                _dashTrailRemaining = Mathf.Max(0.24f, dashDuration);
                _dashGhostSpawnTimer = 0f;
                SpawnDashAfterimage();
                MagicWorld.Magic.Audio.SpellAudioLibrary.PlayDash(transform.position);
                if (HasStateAuthority) TriggerCameraMicroShake(0.09f, 0.13f);
            }

            if (_changes != null)
            {
                bool rebuildVisuals = false;
                foreach (string prop in _changes.DetectChanges(this))
                {
                    if (prop == nameof(IsGrimoireOpen))
                    {
                        bool open = IsGrimoireOpen;
                        if (!Object.HasInputAuthority)
                        {
                            if (_thirdPersonBook != null) _thirdPersonBook.SetOpen(open);
                            if (_bodyAnimator != null) _bodyAnimator.SetHoldingGrimoire(open);
                        }
                    }
                    else if (prop == nameof(GrimoirePageFlipCount))
                    {
                        if (!Object.HasInputAuthority && _thirdPersonBook != null)
                        {
                            _thirdPersonBook.TriggerPageFlip(forward: true, playSound: true);
                        }
                    }
                    else if (prop == nameof(PlayerName) || prop == nameof(NetMageName) || prop == nameof(NetGender) ||
                        prop == nameof(NetSkinIndex) || prop == nameof(NetEyeIndex) ||
                        prop == nameof(NetHairStyleIndex) || prop == nameof(NetHairColorHex) ||
                        prop == nameof(NetHatIndex) || prop == nameof(NetStaffIndex))
                    {
                        rebuildVisuals = true;
                    }
                }
                if (rebuildVisuals) RebuildMageVisuals();
            }
        }

        // ==================== APIs Autoritativas (Host) ====================
        public void ApplyExternalVerticalLaunch(float upwardVelocity)
        {
            if (!HasStateAuthority && !Object.HasInputAuthority) return;
            VerticalVelocity = Mathf.Max(VerticalVelocity, upwardVelocity);
        }

        public void ActivateFlightAuthoritative(float duration, float initialLift = 6.5f)
        {
            float clamped = Mathf.Clamp(duration, 1f, 10f);
            if (IsNetworkedActive)
            {
                if (!HasStateAuthority) return;
                FlightTimer = TickTimer.CreateFromSeconds(Runner, clamped);
                VerticalVelocity = Mathf.Max(VerticalVelocity, initialLift);
            }
            else
            {
                _localFlightUntil = Time.time + clamped;
            }
        }

        public void ActivateVentusFlight(float duration, float speedMult = 1.4f, float initialLift = 5.2f)
        {
            float clampedDur = Mathf.Clamp(duration, 1f, 10f);
            float clampedSpd = Mathf.Clamp(speedMult, 1f, 2.0f);
            if (IsNetworkedActive)
            {
                if (!HasStateAuthority) return;
                FlightTimer = TickTimer.CreateFromSeconds(Runner, clampedDur);
                SpeedBuffMult = Mathf.Max(SpeedBuffMult, clampedSpd);
                JumpBuffMult = Mathf.Max(JumpBuffMult, 1.25f);
                SpeedBuffTimer = TickTimer.CreateFromSeconds(Runner, clampedDur);
                VerticalVelocity = Mathf.Max(VerticalVelocity, initialLift);
            }
            else
            {
                _localFlightUntil = Time.time + clampedDur;
                _localSpeedBuffMult = Mathf.Max(_localSpeedBuffMult, clampedSpd);
                _localSpeedBuffUntil = Time.time + clampedDur;
            }
        }

        public void ActivateKnockbackImmunity(float duration)
        {
            float clamped = Mathf.Clamp(duration, 0.5f, 12f);
            if (IsNetworkedActive)
            {
                if (!HasStateAuthority) return;
                KnockbackImmuneTimer = TickTimer.CreateFromSeconds(Runner, clamped);
            }
            else
            {
                _localKnockbackImmuneUntil = Time.time + clamped;
            }
        }

        public void ActivateStealth(float duration)
        {
            float clamped = Mathf.Clamp(duration, 0.5f, 12f);
            if (IsNetworkedActive)
            {
                if (!HasStateAuthority) return;
                StealthTimer = TickTimer.CreateFromSeconds(Runner, clamped);
                IsStealthedNet = true;
            }
            else
            {
                _localStealthUntil = Time.time + clamped;
            }
        }

        public void RequestApplyControlDebuff(float slowMoveMult, float slowJumpMult, float slowDuration, float rootDuration = 0f)
        {
            if (IsNetworkedActive)
            {
                if (HasStateAuthority)
                    ApplyControlDebuffLocal(slowMoveMult, slowJumpMult, slowDuration, rootDuration);
                else
                    RPC_ApplyControlDebuff(slowMoveMult, slowJumpMult, slowDuration, rootDuration);
            }
            else
            {
                ApplyControlDebuffLocal(slowMoveMult, slowJumpMult, slowDuration, rootDuration);
            }
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_ApplyControlDebuff(float slowMoveMult, float slowJumpMult, float slowDuration, float rootDuration)
        {
            if (!HasStateAuthority) return;
            ApplyControlDebuffLocal(slowMoveMult, slowJumpMult, slowDuration, rootDuration);
        }

        private void ApplyControlDebuffLocal(float slowMoveMult, float slowJumpMult, float slowDuration, float rootDuration)
        {
            if (slowDuration > 0f)
            {
                float sm = Mathf.Clamp(slowMoveMult, 0.15f, 1f);
                float sj = Mathf.Clamp(slowJumpMult, 0.2f, 1f);
                if (IsNetworkedActive && HasStateAuthority)
                {
                    SlowMoveMult = sm;
                    SlowJumpMult = sj;
                    SlowTimer = TickTimer.CreateFromSeconds(Runner, Mathf.Clamp(slowDuration, 0.2f, 8f));
                }
                else
                {
                    _localSlowMoveMult = sm;
                    _localSlowJumpMult = sj;
                    _localSlowUntil = Time.time + slowDuration;
                }
            }
            if (rootDuration > 0f)
            {
                if (IsNetworkedActive && HasStateAuthority)
                    RootTimer = TickTimer.CreateFromSeconds(Runner, Mathf.Clamp(rootDuration, 0.2f, 4f));
                else
                    _localRootUntil = Time.time + rootDuration;
            }
        }

        public void RequestAnchorHover(float duration)
        {
            float clamped = Mathf.Clamp(duration, 0.2f, 10.0f);
            if (IsNetworkedActive)
            {
                if (HasStateAuthority)
                    AnchorHoverTimer = TickTimer.CreateFromSeconds(Runner, clamped);
                else
                    RPC_AnchorHover(clamped);
            }
            else
            {
                _localAnchorHoverUntil = Time.time + clamped;
            }
        }

        public void ReleaseAnchorHover()
        {
            if (IsNetworkedActive)
            {
                if (HasStateAuthority)
                    AnchorHoverTimer = TickTimer.None;
                else
                    RPC_ReleaseAnchorHover();
            }
            else
            {
                _localAnchorHoverUntil = 0f;
            }
            _wasAnchorHovering = false;
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_AnchorHover(float duration)
        {
            if (!HasStateAuthority) return;
            AnchorHoverTimer = TickTimer.CreateFromSeconds(Runner, Mathf.Clamp(duration, 0.2f, 10.0f));
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_ReleaseAnchorHover()
        {
            if (!HasStateAuthority) return;
            AnchorHoverTimer = TickTimer.None;
        }

        public void RequestApplySilence(float duration)
        {
            float clamped = Mathf.Clamp(duration, 0.25f, 4.0f);
            if (IsNetworkedActive)
            {
                if (HasStateAuthority)
                {
                    SilenceTimer = TickTimer.CreateFromSeconds(Runner, clamped);
                    MagicWorld.Magic.UI.CombatEventBannerHUD.ShowStatusToast("SILENCIADO", new Color(0.78f, 0.38f, 1f));
                }
                else
                    RPC_ApplySilence(clamped);
            }
            else
            {
                _localSilenceUntil = Mathf.Max(_localSilenceUntil, Time.time + clamped);
                MagicWorld.Magic.UI.CombatEventBannerHUD.ShowStatusToast("SILENCIADO", new Color(0.78f, 0.38f, 1f));
            }
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_ApplySilence(float duration)
        {
            if (!HasStateAuthority) return;
            SilenceTimer = TickTimer.CreateFromSeconds(Runner, Mathf.Clamp(duration, 0.25f, 4.0f));
            MagicWorld.Magic.UI.CombatEventBannerHUD.ShowStatusToast("SILENCIADO", new Color(0.78f, 0.38f, 1f));
        }

        public void RequestForceGroundFlight(float downwardImpulse = 22f)
        {
            if (IsNetworkedActive)
            {
                if (HasStateAuthority)
                    ForceGroundFlightLocal(downwardImpulse);
                else
                    RPC_ForceGroundFlight(downwardImpulse);
            }
            else
            {
                ForceGroundFlightLocal(downwardImpulse);
            }
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_ForceGroundFlight(float downwardImpulse)
        {
            if (!HasStateAuthority) return;
            ForceGroundFlightLocal(downwardImpulse);
        }

        private void ForceGroundFlightLocal(float downwardImpulse)
        {
            bool wasFlying = IsManualFlyingNet || (IsNetworkedActive && !FlightTimer.ExpiredOrNotRunning(Runner));
            if (IsNetworkedActive && HasStateAuthority)
            {
                IsManualFlyingNet = false;
                FlightTimer = TickTimer.None;
            }
            if (wasFlying && (!IsNetworkedActive || HasStateAuthority))
                MagicWorld.Magic.UI.CombatEventBannerHUD.ShowStatusToast("VOO INTERROMPIDO!", new Color(1.0f, 0.58f, 0.18f));
            ApplyExternalPullLocal(Vector3.down * Mathf.Abs(downwardImpulse), isVentusKnockback: false);
        }

        public void RequestApplyExternalPull(Vector3 pullVelocity, bool isVentusKnockback = false)
        {
            if (IsNetworkedActive)
            {
                if (HasStateAuthority)
                    ApplyExternalPullLocal(pullVelocity, isVentusKnockback);
                else
                    RPC_ApplyExternalPull(pullVelocity, isVentusKnockback);
            }
            else
            {
                ApplyExternalPullLocal(pullVelocity, isVentusKnockback);
            }
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_ApplyExternalPull(Vector3 pullVelocity, NetworkBool isVentusKnockback = default)
        {
            if (!HasStateAuthority) return;
            ApplyExternalPullLocal(pullVelocity, (bool)isVentusKnockback);
        }

        private void ApplyExternalPullLocal(Vector3 pullVelocity, bool isVentusKnockback = false)
        {
            if (IsKnockbackImmune) return;
            if (float.IsNaN(pullVelocity.x) || float.IsNaN(pullVelocity.y) || float.IsNaN(pullVelocity.z) ||
                float.IsInfinity(pullVelocity.x) || float.IsInfinity(pullVelocity.y) || float.IsInfinity(pullVelocity.z))
                return;

            // Em superfície congelada (Frozen), knockback de Ventus é amplificado em 1.8x!
            bool onIce = IsStandingOnFrozenSurface ||
                         (VoxelSurfaceStateManager.Instance != null &&
                          VoxelSurfaceStateManager.Instance.GetSurfaceStateAt(transform.position - Vector3.up * 0.15f) == SurfaceState.Frozen);
            if (isVentusKnockback && onIce)
                pullVelocity *= 1.8f;

            _externalPullVel = Vector3.ClampMagnitude(_externalPullVel + pullVelocity, 36f);
        }

        private void SyncElementalStatusVisuals()
        {
            bool curFrozen = IsFrozen;
            if (_lastFrozenVisual != curFrozen)
            {
                _lastFrozenVisual = curFrozen;
                SetIceBlockVisual(curFrozen);
            }

            bool curBlinded = IsBlinded;
            if (_lastBlindedVisual != curBlinded)
            {
                _lastBlindedVisual = curBlinded;
                SetBlindOverlayVisual(curBlinded);
                SetBlindHeadVisual(curBlinded);
            }

            bool curBurning = _combatant != null && _combatant.IsBurning;
            if (_lastBurningVisual != curBurning)
            {
                _lastBurningVisual = curBurning;
                SetBurnStatusVisual(curBurning);
            }

            bool curStunned = IsStunned;
            if (_lastStunnedVisual != curStunned)
            {
                _lastStunnedVisual = curStunned;
                SetStunStatusVisual(curStunned);
            }

            bool curSilenced = IsSilenced;
            if (_lastSilencedVisual != curSilenced)
            {
                _lastSilencedVisual = curSilenced;
                SetSilenceStatusVisual(curSilenced);
            }

            bool curWet = _combatant != null && _combatant.IsWet;
            if (_lastWetVisual != curWet)
            {
                _lastWetVisual = curWet;
                SetWetStatusVisual(curWet);
            }

            if (_stunStatusVfx != null && _stunStatusVfx.activeSelf)
                _stunStatusVfx.transform.Rotate(0f, 260f * Time.deltaTime, 0f, Space.Self);

            if (_silenceStatusVfx != null && _silenceStatusVfx.activeSelf)
                _silenceStatusVfx.transform.Rotate(0f, -210f * Time.deltaTime, 0f, Space.Self);

            // Atualiza barra de vida flutuante de outros jogadores em tempo real
            if (_remoteHpFill != null && _combatant != null && _combatant.MaxHP > 0.01f)
            {
                float ratio = Mathf.Clamp01(_combatant.CurrentHP / _combatant.MaxHP);
                _remoteHpFill.fillAmount = ratio;
                _remoteHpFill.color = ratio > 0.5f
                    ? new Color(0.24f, 0.90f, 0.42f, 0.95f)
                    : (ratio > 0.25f ? new Color(1.0f, 0.78f, 0.18f, 0.95f) : new Color(0.95f, 0.22f, 0.24f, 0.95f));
            }
        }

        private void SetBurnStatusVisual(bool active)
        {
            if (active && _burnStatusVfx == null)
            {
                _burnStatusVfx = CreateStatusParticleRig("StatusVfx_Burning", new Vector3(0f, 0.9f, 0f),
                    new Color(1.0f, 0.42f, 0.08f, 0.90f), speedMin: 1.2f, speedMax: 2.6f, grav: -0.35f, size: 0.34f);
            }
            if (_burnStatusVfx != null) _burnStatusVfx.SetActive(active);
        }

        private void SetWetStatusVisual(bool active)
        {
            if (active && _wetStatusVfx == null)
            {
                _wetStatusVfx = CreateStatusParticleRig("StatusVfx_Wet", new Vector3(0f, 1.15f, 0f),
                    new Color(0.22f, 0.72f, 1.0f, 0.85f), speedMin: 0.2f, speedMax: 0.6f, grav: 0.75f, size: 0.16f);
            }
            if (_wetStatusVfx != null) _wetStatusVfx.SetActive(active);
        }

        private void SetSilenceStatusVisual(bool active)
        {
            if (active && _silenceStatusVfx == null)
            {
                _silenceStatusVfx = new GameObject("StatusVfx_SilenceSeal");
                _silenceStatusVfx.transform.SetParent(transform, false);
                _silenceStatusVfx.transform.localPosition = new Vector3(0f, 1.35f, 0f);

                LineRenderer lr = _silenceStatusVfx.AddComponent<LineRenderer>();
                lr.useWorldSpace = false;
                lr.loop = true;
                const int segs = 20;
                lr.positionCount = segs;
                lr.startWidth = 0.08f;
                lr.endWidth = 0.08f;
                lr.sharedMaterial = MagicWorld.Magic.Visuals.SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
                lr.startColor = new Color(0.68f, 0.18f, 1.0f, 0.95f);
                lr.endColor = new Color(0.95f, 0.55f, 1.0f, 0.95f);
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                for (int i = 0; i < segs; i++)
                {
                    float a = (i / (float)segs) * Mathf.PI * 2f;
                    lr.SetPosition(i, new Vector3(Mathf.Cos(a) * 0.72f, 0f, Mathf.Sin(a) * 0.72f));
                }
            }
            if (_silenceStatusVfx != null) _silenceStatusVfx.SetActive(active);
        }

        private void SetStunStatusVisual(bool active)
        {
            if (active && _stunStatusVfx == null)
            {
                _stunStatusVfx = new GameObject("StatusVfx_StunHalo");
                _stunStatusVfx.transform.SetParent(transform, false);
                _stunStatusVfx.transform.localPosition = new Vector3(0f, 2.25f, 0f);
                Material mat = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
                Color gold = new Color(1.0f, 0.94f, 0.24f, 1f);
                for (int i = 0; i < 4; i++)
                {
                    float a = i * 90f * Mathf.Deg2Rad;
                    GameObject star = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Destroy(star.GetComponent<Collider>());
                    star.transform.SetParent(_stunStatusVfx.transform, false);
                    star.transform.localPosition = new Vector3(Mathf.Cos(a) * 0.48f, 0f, Mathf.Sin(a) * 0.48f);
                    star.transform.localScale = Vector3.one * 0.14f;
                    star.transform.localRotation = Quaternion.Euler(45f, i * 45f, 45f);
                    Renderer r = star.GetComponent<Renderer>();
                    if (r != null)
                    {
                        r.sharedMaterial = mat;
                        SpellElementFlyweight.ApplyColorWithPropertyBlock(r, gold, gold * 2.0f);
                    }
                }
            }
            if (_stunStatusVfx != null) _stunStatusVfx.SetActive(active);
        }

        private void SetBlindHeadVisual(bool active)
        {
            if (active && _blindHeadVfx == null)
            {
                _blindHeadVfx = CreateStatusParticleRig("StatusVfx_Blinded", new Vector3(0f, 1.65f, 0f),
                    new Color(0.32f, 0.06f, 0.48f, 0.82f), speedMin: 0.15f, speedMax: 0.45f, grav: -0.05f, size: 0.42f);
            }
            if (_blindHeadVfx != null) _blindHeadVfx.SetActive(active);
        }

        private GameObject CreateStatusParticleRig(string goName, Vector3 localPos, Color col, float speedMin, float speedMax, float grav, float size)
        {
            GameObject go = new GameObject(goName);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPos;
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.7f, size * 1.2f);
            main.startColor = col;
            main.gravityModifier = grav;
            main.maxParticles = 24;
            var em = ps.emission;
            em.rateOverTime = 18f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = 0.48f;
            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null) psr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            return go;
        }

        private void SetIceBlockVisual(bool active)
        {
            if (active && _iceBlockVisual == null)
            {
                _iceBlockVisual = GameObject.CreatePrimitive(PrimitiveType.Cube);
                _iceBlockVisual.name = "FrozenIceBlockVisual";
                Collider c = _iceBlockVisual.GetComponent<Collider>();
                if (c != null) Destroy(c);
                _iceBlockVisual.transform.SetParent(transform, false);
                _iceBlockVisual.transform.localPosition = new Vector3(0f, 1.0f, 0f);
                _iceBlockVisual.transform.localScale = new Vector3(1.25f, 2.15f, 1.25f);
                Renderer r = _iceBlockVisual.GetComponent<Renderer>();
                if (r != null)
                {
                    r.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: false);
                    SpellElementFlyweight.ApplyColorWithPropertyBlock(r, new Color(0.55f, 0.92f, 1.0f, 0.48f));
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }
            if (_iceBlockVisual != null)
                _iceBlockVisual.SetActive(active);
        }

        private void SetBlindOverlayVisual(bool active)
        {
            // Overlay escuro na câmera apenas para o jogador local (ou em testes offline)
            bool isLocal = !IsNetworkedActive || HasStateAuthority || (Object != null && Object.HasInputAuthority);
            if (!isLocal) return;

            if (active && _blindOverlayCanvas == null)
            {
                _blindOverlayCanvas = new GameObject("UmbraBlindOverlayCanvas", typeof(Canvas));
                _blindOverlayCanvas.transform.SetParent(transform, false);
                Canvas canvas = _blindOverlayCanvas.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 120;

                GameObject imgGo = new GameObject("UmbraBlindVignette", typeof(RectTransform), typeof(Image));
                imgGo.transform.SetParent(_blindOverlayCanvas.transform, false);
                RectTransform rt = imgGo.GetComponent<RectTransform>();
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;

                Image img = imgGo.GetComponent<Image>();
                img.color = new Color(0.03f, 0.01f, 0.06f, 0.93f);
                img.raycastTarget = false;
            }

            if (_blindOverlayCanvas != null)
                _blindOverlayCanvas.SetActive(active);
        }

        private void ApplyStealthVisual(bool stealthed)
        {
            if (_bodyVisualRoot == null) return;
            // Para o jogador local não oculta; para observadores remotos deixa semitransparente/sombrio
            if (HasStateAuthority) return;
            Renderer[] rends = _bodyVisualRoot.GetComponentsInChildren<Renderer>(true);
            Color stealthColor = new Color(0.08f, 0.04f, 0.14f, 0.22f);
            for (int i = 0; i < rends.Length; i++)
            {
                if (rends[i] == null) continue;
                if (stealthed)
                {
                    SpellElementFlyweight.ApplyColorWithPropertyBlock(rends[i], stealthColor);
                }
                else
                {
                    rends[i].SetPropertyBlock(null);
                }
            }
            if (_nameplateRoot != null) _nameplateRoot.SetActive(!stealthed);
        }

        public void ApplySpeedAltarBuff(float speedMult, float jumpMult, float duration)
        {
            if (!HasStateAuthority) return;
            SpeedBuffMult = Mathf.Clamp(speedMult, 1f, 2.0f);
            JumpBuffMult = Mathf.Clamp(jumpMult, 1f, 1.8f);
            SpeedBuffTimer = TickTimer.CreateFromSeconds(Runner, duration);
        }

        public void ApplyFreezeAuthoritative(float duration)
        {
            float clamped = Mathf.Clamp(duration, 0.5f, 6f);
            if (IsNetworkedActive)
            {
                if (!HasStateAuthority) return;
                FreezeTimer = TickTimer.CreateFromSeconds(Runner, clamped);
                ChillStacksNet = 0;
            }
            else
            {
                _localFreezeUntil = Time.time + clamped;
                _localChillStacks = 0;
            }
            SyncElementalStatusVisuals();

            if (DashVisualSeq != _lastDashVisualSeq)
            {
                _lastDashVisualSeq = DashVisualSeq;
                _dashTrailRemaining = Mathf.Max(0.24f, dashDuration);
                _dashGhostSpawnTimer = 0f;
                SpawnDashAfterimage();
                MagicWorld.Magic.Audio.SpellAudioLibrary.PlayDash(transform.position);
                if (HasStateAuthority) TriggerCameraMicroShake(0.09f, 0.13f);
            }
        }

        /// <summary>
        /// Acumula cargas de frio (Glacies): 3 acúmulos congelam por 2.5s;
        /// se o alvo estiver Molhado (Aqua), congela instantaneamente em 1 único hit!
        /// </summary>
        public void RequestApplyChillStack(bool targetIsWet = false, float freezeDuration = 2.5f)
        {
            if (IsNetworkedActive)
            {
                if (HasStateAuthority)
                    ApplyChillStackLocal(targetIsWet, freezeDuration);
                else
                    RPC_ApplyChillStack(targetIsWet, freezeDuration);
            }
            else
            {
                ApplyChillStackLocal(targetIsWet, freezeDuration);
            }
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_ApplyChillStack(NetworkBool targetIsWet, float freezeDuration)
        {
            if (!HasStateAuthority) return;
            ApplyChillStackLocal((bool)targetIsWet, freezeDuration);
        }

        private void ApplyChillStackLocal(bool targetIsWet, float freezeDuration)
        {
            bool isWet = targetIsWet || (_combatant != null && _combatant.IsWet);
            if (isWet)
            {
                if (_combatant != null) _combatant.CleanseWet();
                ApplyFreezeAuthoritative(freezeDuration);
                return;
            }

            if (IsNetworkedActive && HasStateAuthority)
            {
                if (Time.time >= _localChillDecayAt) ChillStacksNet = 0;
                ChillStacksNet++;
                _localChillDecayAt = Time.time + 5.0f;
                if (ChillStacksNet >= 3)
                    ApplyFreezeAuthoritative(freezeDuration);
            }
            else
            {
                if (Time.time >= _localChillDecayAt) _localChillStacks = 0;
                _localChillStacks++;
                _localChillDecayAt = Time.time + 5.0f;
                if (_localChillStacks >= 3)
                    ApplyFreezeAuthoritative(freezeDuration);
            }
        }

        public void RequestBreakFreeze()
        {
            if (IsNetworkedActive)
            {
                if (HasStateAuthority)
                    BreakFreezeLocal();
                else
                    RPC_BreakFreeze();
            }
            else
            {
                BreakFreezeLocal();
            }
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_BreakFreeze()
        {
            if (!HasStateAuthority) return;
            BreakFreezeLocal();
        }

        private void BreakFreezeLocal()
        {
            _localFreezeUntil = 0f;
            _localChillStacks = 0;
            if (IsNetworkedActive && HasStateAuthority)
            {
                FreezeTimer = default;
                ChillStacksNet = 0;
            }
            SyncElementalStatusVisuals();

            if (DashVisualSeq != _lastDashVisualSeq)
            {
                _lastDashVisualSeq = DashVisualSeq;
                _dashTrailRemaining = Mathf.Max(0.24f, dashDuration);
                _dashGhostSpawnTimer = 0f;
                SpawnDashAfterimage();
                MagicWorld.Magic.Audio.SpellAudioLibrary.PlayDash(transform.position);
                if (HasStateAuthority) TriggerCameraMicroShake(0.09f, 0.13f);
            }
        }

        public void RequestApplyBlind(float duration = 3.0f)
        {
            float clamped = Mathf.Clamp(duration, 0.5f, 8f);
            if (IsNetworkedActive)
            {
                if (HasStateAuthority)
                    ApplyBlindLocal(clamped);
                else
                    RPC_ApplyBlind(clamped);
            }
            else
            {
                ApplyBlindLocal(clamped);
            }
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_ApplyBlind(float duration)
        {
            if (!HasStateAuthority) return;
            ApplyBlindLocal(Mathf.Clamp(duration, 0.5f, 8f));
        }

        private void ApplyBlindLocal(float duration)
        {
            if (IsNetworkedActive && HasStateAuthority)
                BlindTimer = TickTimer.CreateFromSeconds(Runner, duration);
            else
                _localBlindUntil = Time.time + duration;
            SyncElementalStatusVisuals();

            if (DashVisualSeq != _lastDashVisualSeq)
            {
                _lastDashVisualSeq = DashVisualSeq;
                _dashTrailRemaining = Mathf.Max(0.24f, dashDuration);
                _dashGhostSpawnTimer = 0f;
                SpawnDashAfterimage();
                MagicWorld.Magic.Audio.SpellAudioLibrary.PlayDash(transform.position);
                if (HasStateAuthority) TriggerCameraMicroShake(0.09f, 0.13f);
            }
        }

        public void ClearBlind()
        {
            if (IsNetworkedActive)
            {
                if (HasStateAuthority)
                    ClearBlindLocal();
                else
                    RPC_ClearBlind();
            }
            else
            {
                ClearBlindLocal();
            }
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_ClearBlind()
        {
            if (!HasStateAuthority) return;
            ClearBlindLocal();
        }

        private void ClearBlindLocal()
        {
            _localBlindUntil = 0f;
            if (IsNetworkedActive && HasStateAuthority)
                BlindTimer = default;
            SyncElementalStatusVisuals();

            if (DashVisualSeq != _lastDashVisualSeq)
            {
                _lastDashVisualSeq = DashVisualSeq;
                _dashTrailRemaining = Mathf.Max(0.24f, dashDuration);
                _dashGhostSpawnTimer = 0f;
                SpawnDashAfterimage();
                MagicWorld.Magic.Audio.SpellAudioLibrary.PlayDash(transform.position);
                if (HasStateAuthority) TriggerCameraMicroShake(0.09f, 0.13f);
            }
        }

        public void RequestApplyStun(float duration = 0.8f)
        {
            float clamped = Mathf.Clamp(duration, 0.2f, 4f);
            if (IsNetworkedActive)
            {
                if (HasStateAuthority)
                    ApplyStunLocal(clamped);
                else
                    RPC_ApplyStun(clamped);
            }
            else
            {
                ApplyStunLocal(clamped);
            }
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_ApplyStun(float duration)
        {
            if (!HasStateAuthority) return;
            ApplyStunLocal(Mathf.Clamp(duration, 0.2f, 4f));
        }

        private void ApplyStunLocal(float duration)
        {
            if (IsNetworkedActive && HasStateAuthority)
                StunTimer = TickTimer.CreateFromSeconds(Runner, duration);
            else
                _localStunUntil = Time.time + duration;

            // Interrompe canalizações ativas (Feixes Flux) ao ser atordoado!
            CombatantIdentity myId = _combatant != null ? _combatant.Identity : GetComponent<CombatantIdentity>();
            if (myId != null)
            {
                MagicWorld.Magic.Execution.ChanneledBeamController.InterruptForOwner(myId);
            }
        }

        public void TeleportAuthoritative(Vector3 targetPos)
        {
            if (_cc != null) _cc.enabled = false;
            if (_netTransform != null)
                _netTransform.Teleport(targetPos, transform.rotation);
            else
                transform.position = targetPos;
            NetworkPosition = targetPos;
            VerticalVelocity = 0f;
            if (_cc != null) _cc.enabled = true;
        }

        public void SetAliveVisualState(bool alive)
        {
            if (_bodyVisualRoot != null) _bodyVisualRoot.SetActive(alive);
            if (_firstPersonStaffRoot != null) _firstPersonStaffRoot.SetActive(alive);
            if (_nameplateRoot != null) _nameplateRoot.SetActive(alive && !HasStateAuthority);
            if (_cc != null) _cc.enabled = alive;
        }

        private MageProfileData BuildCurrentProfileData()
        {
            string syncedName = !string.IsNullOrWhiteSpace(PlayerName.ToString())
                ? PlayerName.ToString()
                : NetMageName.ToString();
            PlayerRef ownerRef = Object != null && Object.IsValid
                ? (Object.StateAuthority != PlayerRef.None ? Object.StateAuthority : Object.InputAuthority)
                : PlayerRef.None;
            MageProfileData p = new MageProfileData
            {
                mageName = string.IsNullOrWhiteSpace(syncedName) ? $"Mago {ownerRef.PlayerId}" : syncedName,
                gender = (MageGender)NetGender,
                skinColorIndex = NetSkinIndex,
                eyeColorIndex = NetEyeIndex,
                hairStyleIndex = NetHairStyleIndex,
                hairColorHex = string.IsNullOrWhiteSpace(NetHairColorHex.ToString()) ? "#231E2A" : NetHairColorHex.ToString(),
                hatIndex = NetHatIndex,
                staffIndex = NetStaffIndex
            };
            p.Sanitize();
            return p;
        }

        private void RebuildMageVisuals()
        {
            MageProfileData profile = BuildCurrentProfileData();
            bool isLocal = HasStateAuthority || (Object != null && Object.HasInputAuthority);

            if (_bodyVisualRoot != null) Destroy(_bodyVisualRoot);
            if (_firstPersonStaffRoot != null) Destroy(_firstPersonStaffRoot);
            if (_firstPersonBook != null) Destroy(_firstPersonBook.gameObject);
            _thirdPersonBook = null;

            TeamId team = _combatant != null ? _combatant.Team : TeamId.TeamA;
            Color robeColor = team == TeamId.TeamB
                ? new Color(0.74f, 0.20f, 0.24f)
                : new Color(0.18f, 0.44f, 0.86f);
            Color accentColor = team == TeamId.TeamB
                ? new Color(1.0f, 0.65f, 0.28f)
                : new Color(0.95f, 0.80f, 0.30f);

            // Corpo completo sempre visível (câmera exclusivamente em 3ª pessoa)
            _bodyAnimator = BlockyHumanoidBuilder.BuildFromProfile(
                transform,
                "MageBodyRig",
                profile,
                robeColor,
                accentColor,
                hideHeadForFirstPerson: false,
                includeStaffInHand: true,
                rootOffsetY: 0f);
            _bodyVisualRoot = _bodyAnimator != null ? _bodyAnimator.gameObject : null;
            _thirdPersonStaffRoot = (_bodyAnimator != null && _bodyAnimator.RightArmPivot != null)
                ? (_bodyAnimator.RightArmPivot.Find("HeldBlockyStaff")?.gameObject ?? FindHeldStaffChild(_bodyAnimator.RightArmPivot))
                : null;
            _thirdPersonStaffTip = _thirdPersonStaffRoot != null
                ? _thirdPersonStaffRoot.transform.Find("ThirdPersonStaffTip")
                : null;

            // Grimório 3D na mão esquerda do modelo em 3ª pessoa
            if (_bodyAnimator != null && _bodyAnimator.LeftArmPivot != null)
            {
                _thirdPersonBook = BlockyGrimoireBook.BuildUnder(_bodyAnimator.LeftArmPivot, isFirstPerson: false);
                _thirdPersonBook.SetOpen(IsGrimoireOpen);
                _bodyAnimator.SetHoldingGrimoire(IsGrimoireOpen);
            }

            if (isLocal)
            {
                if (_thirdPersonStaffTip != null && spellSpawnPoint != null)
                {
                    spellSpawnPoint.SetParent(_thirdPersonStaffTip, false);
                    spellSpawnPoint.localPosition = Vector3.zero;
                    spellSpawnPoint.localRotation = Quaternion.identity;
                }

                ApplyLocalCameraPerspectiveVisuals(true);
            }

            // Placa de nome flutuante colorida por Time A/B apenas para jogadores remotos
            if (!isLocal)
            {
                EnsureNameplate(profile.mageName, team);
            }
        }

        private void UpdateFlightBankingTilt(float dt)
        {
            if (_bodyVisualRoot == null) return;
            bool flying = IsManualFlyingNet || (Object != null && Object.IsValid && !FlightTimer.ExpiredOrNotRunning(Runner));
            Quaternion targetRot = Quaternion.identity;
            if (flying)
            {
                Vector2 mv = LastMoveInputNet;
                float fwdMaxPitch = FlightMachTier == 2 ? 44f : (FlightMachTier == 1 ? 34f : 24f);
                float pitchTilt = mv.y >= 0f ? mv.y * fwdMaxPitch : mv.y * 18f;
                float rollTilt = -mv.x * 24f;
                targetRot = Quaternion.Euler(pitchTilt, 0f, rollTilt);
            }
            _bodyVisualRoot.transform.localRotation = Quaternion.Slerp(
                _bodyVisualRoot.transform.localRotation,
                targetRot,
                Mathf.Clamp01(dt * 10f));
        }

        private void SpawnDashAfterimage()
        {
            if (_bodyVisualRoot == null) return;

            if (_dashGhostMaterial == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Universal Render Pipeline/Unlit");
                _dashGhostMaterial = new Material(sh);
                _dashGhostMaterial.SetFloat("_Surface", 1f);
                _dashGhostMaterial.SetFloat("_Blend", 1f); // Additive
                _dashGhostMaterial.SetFloat("_ZWrite", 0f);
                _dashGhostMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                _dashGhostMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
                _dashGhostMaterial.renderQueue = 3100;
                _dashGhostMaterial.color = new Color(0.28f, 0.88f, 1.0f, 0.62f);
            }

            GameObject ghost = Instantiate(_bodyVisualRoot, _bodyVisualRoot.transform.position, _bodyVisualRoot.transform.rotation);
            ghost.name = "DashAfterimageGhost";

            foreach (Animator an in ghost.GetComponentsInChildren<Animator>(true))
                Destroy(an);
            foreach (MonoBehaviour mb in ghost.GetComponentsInChildren<MonoBehaviour>(true))
                Destroy(mb);
            foreach (Collider c in ghost.GetComponentsInChildren<Collider>(true))
                Destroy(c);
            foreach (Light l in ghost.GetComponentsInChildren<Light>(true))
                Destroy(l);
            foreach (AudioSource a in ghost.GetComponentsInChildren<AudioSource>(true))
                Destroy(a);

            Renderer[] rends = ghost.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++)
            {
                if (rends[i] == null) continue;
                int slotCount = Mathf.Max(1, rends[i].sharedMaterials.Length);
                Material[] ghostMats = new Material[slotCount];
                for (int s = 0; s < slotCount; s++) ghostMats[s] = _dashGhostMaterial;
                rends[i].sharedMaterials = ghostMats;
                rends[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                rends[i].receiveShadows = false;
            }

            DashAfterimageFade fade = ghost.AddComponent<DashAfterimageFade>();
            fade.Initialize(rends, new Color(0.28f, 0.88f, 1.0f, 0.62f), 0.28f);
        }

        /// <summary>
        /// Mantém o corpo completo do mago, cajado e grimório sempre visíveis em 3ª pessoa.
        /// </summary>
        public void ApplyLocalCameraPerspectiveVisuals(bool thirdPerson)
        {
            if (_firstPersonStaffRoot != null)
                _firstPersonStaffRoot.SetActive(false);
            if (_firstPersonBook != null)
                _firstPersonBook.gameObject.SetActive(false);

            if (_bodyVisualRoot != null)
            {
                Renderer[] bodyRends = _bodyVisualRoot.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < bodyRends.Length; i++)
                {
                    if (bodyRends[i] == null) continue;
                    bodyRends[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                }
            }

            if (_bodyAnimator != null)
                _bodyAnimator.SetFirstPersonHeadHidden(false);
            if (_thirdPersonStaffRoot != null)
                _thirdPersonStaffRoot.SetActive(true);
            if (_thirdPersonBook != null)
                _thirdPersonBook.gameObject.SetActive(true);
        }

        private static GameObject FindHeldStaffChild(Transform rightArmPivot)
        {
            for (int i = 0; i < rightArmPivot.childCount; i++)
            {
                Transform child = rightArmPivot.GetChild(i);
                if (child.name.IndexOf("Staff", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return child.gameObject;
            }
            return null;
        }

        private void EnsureNameplate(string displayName, TeamId team)
        {
            if (_nameplateRoot == null)
            {
                _nameplateRoot = new GameObject("NameplateCanvas");
                _nameplateRoot.transform.SetParent(transform, false);
                _nameplateRoot.transform.localPosition = new Vector3(0f, 2.55f, 0f);
                Canvas canvas = _nameplateRoot.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                RectTransform rt = _nameplateRoot.GetComponent<RectTransform>();
                rt.sizeDelta = new Vector2(220f, 62f);
                rt.localScale = Vector3.one * 0.01f;
                _nameplateRoot.AddComponent<Billboard>();

                GameObject txtGo = new GameObject("NameText", typeof(RectTransform));
                txtGo.transform.SetParent(_nameplateRoot.transform, false);
                RectTransform tr = txtGo.GetComponent<RectTransform>();
                tr.anchorMin = new Vector2(0f, 0.36f); tr.anchorMax = Vector2.one;
                tr.offsetMin = Vector2.zero; tr.offsetMax = Vector2.zero;

                TextMeshProUGUI tmp = txtGo.AddComponent<TextMeshProUGUI>();
                tmp.fontSize = 25f;
                tmp.fontStyle = FontStyles.Bold;
                tmp.alignment = TextAlignmentOptions.Center;
                _nameplateText = tmp;

                // Barra de vida flutuante dos outros jogadores
                GameObject hpBg = new GameObject("RemoteHpBg", typeof(RectTransform), typeof(Image));
                hpBg.transform.SetParent(_nameplateRoot.transform, false);
                RectTransform bgRt = hpBg.GetComponent<RectTransform>();
                bgRt.anchorMin = new Vector2(0.08f, 0.05f);
                bgRt.anchorMax = new Vector2(0.92f, 0.30f);
                bgRt.offsetMin = Vector2.zero;
                bgRt.offsetMax = Vector2.zero;
                hpBg.GetComponent<Image>().color = new Color(0.06f, 0.07f, 0.11f, 0.88f);

                GameObject hpFill = new GameObject("RemoteHpFill", typeof(RectTransform), typeof(Image));
                hpFill.transform.SetParent(hpBg.transform, false);
                RectTransform fillRt = hpFill.GetComponent<RectTransform>();
                fillRt.anchorMin = Vector2.zero;
                fillRt.anchorMax = Vector2.one;
                fillRt.offsetMin = new Vector2(2f, 2f);
                fillRt.offsetMax = new Vector2(-2f, -2f);
                Image fillImg = hpFill.GetComponent<Image>();
                fillImg.color = new Color(0.24f, 0.90f, 0.42f, 0.95f);
                fillImg.type = Image.Type.Filled;
                fillImg.fillMethod = Image.FillMethod.Horizontal;
                fillImg.fillAmount = 1f;
                _remoteHpFill = fillImg;
            }

            if (_nameplateText != null)
            {
                _nameplateText.text = displayName;
                _nameplateText.color = team == TeamId.TeamB
                    ? new Color(1f, 0.42f, 0.46f)
                    : new Color(0.32f, 0.85f, 1f);
            }
        }
    }

    /// <summary>
    /// Faz o fade suave da projeção fantasma do Dash (estilo Mega Man X5/X6) usando MaterialPropertyBlock (sem clonar materiais).
    /// </summary>
    public sealed class DashAfterimageFade : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private Renderer[] _renderers;
        private MaterialPropertyBlock _mpb;
        private Color _startColor;
        private float _duration;
        private float _elapsed;

        public void Initialize(Renderer[] renderers, Color startColor, float duration)
        {
            _renderers = renderers;
            _startColor = startColor;
            _duration = Mathf.Max(0.05f, duration);
            _mpb = new MaterialPropertyBlock();
            ApplyAlpha(startColor.a);
        }

        private void Update()
        {
            _elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(_elapsed / _duration);
            if (t >= 1f)
            {
                Destroy(gameObject);
                return;
            }
            ApplyAlpha(Mathf.Lerp(_startColor.a, 0f, t));
        }

        private void ApplyAlpha(float alpha)
        {
            if (_renderers == null || _mpb == null) return;
            Color c = new Color(_startColor.r, _startColor.g, _startColor.b, alpha);
            _mpb.SetColor(BaseColorId, c);
            _mpb.SetColor(ColorId, c);
            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] != null) _renderers[i].SetPropertyBlock(_mpb);
            }
        }
    }
}
