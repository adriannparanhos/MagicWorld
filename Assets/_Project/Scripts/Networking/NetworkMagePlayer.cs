using System.Collections.Generic;
using Fusion;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Magic.UI;
using MagicWorld.Magic.Visuals;
using MagicWorld.Presentation;
using MagicWorld.Profile;
using MagicWorld.UI;
using MagicWorld.Voice;
using MagicWorld.VoxelWorld;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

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
        [SerializeField] private float jumpHeight = 1.65f;
        [SerializeField] private float gravity = -22f;
        [SerializeField] private float dashSpeed = 20f;
        [SerializeField] private float dashDuration = 0.18f;
        [SerializeField] private float dashCooldown = 1.5f;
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
        [Networked] private TickTimer FlightTimer { get; set; }
        [Networked] private TickTimer SpeedBuffTimer { get; set; }
        [Networked] private float SpeedBuffMult { get; set; }
        [Networked] private float JumpBuffMult { get; set; }
        [Networked] private TickTimer FreezeTimer { get; set; }
        [Networked] private TickTimer KnockbackImmuneTimer { get; set; }
        [Networked] public NetworkBool IsStealthedNet { get; set; }
        [Networked] private TickTimer StealthTimer { get; set; }
        [Networked] private TickTimer SlowTimer { get; set; }
        [Networked] private float SlowMoveMult { get; set; }
        [Networked] private float SlowJumpMult { get; set; }
        [Networked] private TickTimer RootTimer { get; set; }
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
        private Vector3 _externalPullVel;
        private bool _lastStealthVisual;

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
        private BlockyCharacterAnimator _bodyAnimator;
        private FirstPersonStaffAnimator _firstPersonStaffAnimator;
        private BlockyGrimoireBook _firstPersonBook;
        private BlockyGrimoireBook _thirdPersonBook;
        private GameObject _nameplateRoot;
        private TMP_Text _nameplateText;

        private Vector3 _horizontalVel;
        private float _localYaw;
        private float _localPitch;
        private float _mantleCooldown;
        private float _suppressPrimaryFireUntil;

        public Camera PlayerCamera => playerCamera;
        public Transform SpellSpawnPoint => spellSpawnPoint;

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
                SpeedBuffMult = 1f;
                JumpBuffMult = 1f;
                if (string.IsNullOrEmpty(NetHairColorHex.ToString())) NetHairColorHex = "#231E2A";
            }

            bool isLocal = HasStateAuthority;
            if (isLocal)
            {
                LocalPlayer = this;
                _localYaw = transform.eulerAngles.y;
                _localPitch = 0f;
                SetupLocalPlayerPresentation();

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
                }
            }
            if (audioListener == null && playerCamera != null)
                audioListener = playerCamera.GetComponent<AudioListener>() ?? playerCamera.gameObject.AddComponent<AudioListener>();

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

            AudioListener[] allListeners = FindObjectsByType<AudioListener>();
            for (int i = 0; i < allListeners.Length; i++)
            {
                allListeners[i].enabled = allListeners[i] == audioListener;
            }

            if (playerCamera != null)
            {
                playerCamera.enabled = true;
                playerCamera.tag = "MainCamera";
                SpellCameraFeedback camFb = playerCamera.GetComponent<SpellCameraFeedback>() ?? playerCamera.gameObject.AddComponent<SpellCameraFeedback>();
                camFb.Initialize(playerCamera, _firstPersonStaffRoot != null ? _firstPersonStaffRoot.transform : null);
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

        private void CastModularBlueprintFromLocal(MagicWorld.Magic.Core.SpellBlueprint bp)
        {
            if (bp == null || _spellCaster == null) return;
            if (_combatant != null && _combatant.IsDead) return;
            if (NetworkMatchManager.Instance != null && NetworkMatchManager.Instance.IsMatchEnded) return;
            Vector3 origin = spellSpawnPoint != null ? spellSpawnPoint.position : transform.position + Vector3.up * 1.45f;
            Vector3 dir = playerCamera != null ? playerCamera.transform.forward : transform.forward;
            Vector3 aimPoint = origin + dir * 24f;
            if (playerCamera != null && Physics.Raycast(playerCamera.transform.position, dir, out RaycastHit hit, 50f, ~0, QueryTriggerInteraction.Ignore))
                aimPoint = hit.point;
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

        public void TriggerCastAnimation()
        {
            _bodyAnimator?.TriggerCastAnimation();
            _firstPersonStaffAnimator?.TriggerCastAnimation();
        }

        public NetworkInputData SampleLocalInput()
        {
            NetworkInputData input = new NetworkInputData();
            bool uiOpen = Cursor.lockState != CursorLockMode.Locked ||
                          (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null);

            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;

            if (!uiOpen && mouse != null)
            {
                float sens = GameSettingsService.MouseSensitivity;
                Vector2 delta = mouse.delta.ReadValue();
                _localYaw = (_localYaw + delta.x * sens) % 360f;
                _localPitch = Mathf.Clamp(_localPitch - delta.y * sens, -85f, 85f);
            }

            input.Yaw = _localYaw;
            input.Pitch = _localPitch;

            if (!uiOpen && kb != null)
            {
                float x = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
                float y = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
                input.Move = new Vector2(x, y);

                input.Buttons.Set(MageInputButton.Jump, kb.spaceKey.isPressed);
                input.Buttons.Set(MageInputButton.Dash, kb.leftShiftKey.isPressed);
                input.Buttons.Set(MageInputButton.SwimUp, kb.spaceKey.isPressed);
                input.Buttons.Set(MageInputButton.SwimDown, kb.leftCtrlKey.isPressed || kb.cKey.isPressed);
                input.Buttons.Set(MageInputButton.CloseArmedRing, kb.fKey.isPressed);
            }

            if (!uiOpen && mouse != null)
            {
                bool allowPrimary = Time.unscaledTime >= _suppressPrimaryFireUntil;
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

            // Rede de segurança: se por algum motivo cair abaixo do mapa, reposiciona em superfície segura
            if (transform.position.y < 0.5f)
            {
                var occupied = FusionLobbyService.CollectActivePlayerPositions(this);
                Vector3 safePos = FusionLobbyService.FindSafeRandomSpawnPosition(occupied, 24f);
                TeleportAuthoritative(safePos);
                return;
            }

            float dt = Runner.DeltaTime;
            bool isFrozen = !FreezeTimer.ExpiredOrNotRunning(Runner);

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
            if (playerCamera != null)
                playerCamera.transform.localRotation = Quaternion.Euler(NetworkPitch, 0f, 0f);

            if (!isFrozen)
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

            // VoxelSurfacePhysics (Gelo / Lama)
            float surfaceSpeedMult = 1f;
            float surfaceAccel = 18f;
            if (isGrounded && !inWater && VoxelWorldManager.Instance != null)
            {
                BlockType under = VoxelWorldManager.Instance.GetBlockAt(transform.position - Vector3.up * 0.15f);
                if (under == BlockType.Ice) { surfaceSpeedMult = 1.15f; surfaceAccel = 1.6f; }
                else if (under == BlockType.Mud) { surfaceSpeedMult = 0.55f; surfaceAccel = 12f; }
            }

            bool hasBuff = !SpeedBuffTimer.ExpiredOrNotRunning(Runner);
            bool hasSlow = !SlowTimer.ExpiredOrNotRunning(Runner);
            bool isRooted = !RootTimer.ExpiredOrNotRunning(Runner);
            IsStealthedNet = !StealthTimer.ExpiredOrNotRunning(Runner);

            float buffSpd = hasBuff ? Mathf.Max(1f, SpeedBuffMult) : 1f;
            float buffJmp = hasBuff ? Mathf.Max(1f, JumpBuffMult) : 1f;
            float slowSpd = hasSlow ? Mathf.Clamp(SlowMoveMult, 0.15f, 1f) : 1f;
            float slowJmp = hasSlow ? Mathf.Clamp(SlowJumpMult, 0.2f, 1f) : 1f;
            if (isRooted) { slowSpd = 0f; slowJmp = 0.1f; }

            Vector3 moveDir = isRooted ? Vector3.zero : (transform.right * input.Move.x + transform.forward * input.Move.y);
            if (moveDir.sqrMagnitude > 1f) moveDir.Normalize();
            IsMovingNet = moveDir.sqrMagnitude > 0.01f;

            // Dash (bloqueado se enraizado por Umbra + Quadra)
            bool dashPressed = !isRooted && input.Buttons.WasPressed(PrevButtons, MageInputButton.Dash);
            if (dashPressed && DashCooldownTimer.ExpiredOrNotRunning(Runner))
            {
                DashDirNet = moveDir.sqrMagnitude > 0.01f ? moveDir : transform.forward;
                DashTimer = TickTimer.CreateFromSeconds(Runner, dashDuration);
                DashCooldownTimer = TickTimer.CreateFromSeconds(Runner, dashCooldown);
            }

            Vector3 horiz;
            if (!isRooted && !DashTimer.ExpiredOrNotRunning(Runner))
            {
                horiz = DashDirNet * dashSpeed;
                _horizontalVel = horiz;
            }
            else
            {
                float targetSpd = (inWater ? swimSpeed : moveSpeed) * surfaceSpeedMult * buffSpd * slowSpd;
                Vector3 desired = moveDir * targetSpd;
                _horizontalVel = Vector3.Lerp(_horizontalVel, desired, Mathf.Clamp01(surfaceAccel * dt));
                horiz = _horizontalVel;
            }

            bool isFlying = !FlightTimer.ExpiredOrNotRunning(Runner);
            if (isFlying)
            {
                horiz *= 1.15f;
                if (input.Buttons.IsSet(MageInputButton.SwimUp)) VerticalVelocity = Mathf.Lerp(VerticalVelocity, 7.2f, 8f * dt);
                else if (input.Buttons.IsSet(MageInputButton.SwimDown)) VerticalVelocity = Mathf.Lerp(VerticalVelocity, -6.0f, 8f * dt);
                else VerticalVelocity = Mathf.Lerp(VerticalVelocity, 0.25f, 5f * dt);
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
                        VerticalVelocity = Mathf.Sqrt(jumpHeight * buffJmp * slowJmp * -2f * gravity);
                    }
                    else if (!isRooted)
                    {
                        TryMantleTwoBlocks();
                    }
                }
                VerticalVelocity += gravity * dt;
            }

            // Aplica força externa de controle (Gravis + Quadra puxando ao centro / Ventus + Quadra ciclone)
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
                        VerticalVelocity += _externalPullVel.y * dt * 4f;
                    _externalPullVel = Vector3.Lerp(_externalPullVel, Vector3.zero, Mathf.Clamp01(dt * 8f));
                }
            }

            if (_mantleCooldown > 0f) _mantleCooldown -= dt;
            _cc.Move((horiz + Vector3.up * VerticalVelocity) * dt);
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
            Vector3 dir = (Quaternion.Euler(NetworkPitch, NetworkYaw, 0f) * Vector3.forward).normalized;
            Vector3 origin = (HasStateAuthority && spellSpawnPoint != null)
                ? spellSpawnPoint.position
                : transform.position + Vector3.up * 1.45f + dir * 0.70f;

            if (input.Buttons.WasPressed(PrevButtons, MageInputButton.PrimaryFire))
                _spellCaster.TriggerQuickSpellFromFUN(0, origin, dir);
            if (input.Buttons.WasPressed(PrevButtons, MageInputButton.CloseArmedRing))
            {
                Vector3 aimPt = origin + dir * 24f;
                if (Physics.Raycast(origin, dir, out RaycastHit hit, 60f, ~0, QueryTriggerInteraction.Ignore)) aimPt = hit.point;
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
                // Rotação instantânea da câmera local para 0 lag de mouse (sem mover posição no Render!)
                transform.rotation = Quaternion.Euler(0f, _localYaw, 0f);
                playerCamera.transform.localRotation = Quaternion.Euler(_localPitch, 0f, 0f);
            }

            bool curStealth = IsStealthed;
            if (_lastStealthVisual != curStealth)
            {
                _lastStealthVisual = curStealth;
                ApplyStealthVisual(curStealth);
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

        public void RequestApplyExternalPull(Vector3 pullVelocity)
        {
            if (IsNetworkedActive)
            {
                if (HasStateAuthority)
                    ApplyExternalPullLocal(pullVelocity);
                else
                    RPC_ApplyExternalPull(pullVelocity);
            }
            else
            {
                ApplyExternalPullLocal(pullVelocity);
            }
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_ApplyExternalPull(Vector3 pullVelocity)
        {
            if (!HasStateAuthority) return;
            ApplyExternalPullLocal(pullVelocity);
        }

        private void ApplyExternalPullLocal(Vector3 pullVelocity)
        {
            if (IsKnockbackImmune) return;
            _externalPullVel = Vector3.ClampMagnitude(_externalPullVel + pullVelocity, 16f);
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
            if (!HasStateAuthority) return;
            FreezeTimer = TickTimer.CreateFromSeconds(Runner, Mathf.Clamp(duration, 0.5f, 6f));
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
            bool isLocal = HasStateAuthority;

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

            // Corpo voxel completo (para locais, oculta cabeça/chapéu/cabelo para não bloquear câmera em 1ª pessoa)
            _bodyAnimator = BlockyHumanoidBuilder.BuildFromProfile(
                transform,
                "MageBodyRig",
                profile,
                robeColor,
                accentColor,
                hideHeadForFirstPerson: isLocal,
                includeStaffInHand: !isLocal,
                rootOffsetY: 0f);
            _bodyVisualRoot = _bodyAnimator != null ? _bodyAnimator.gameObject : null;

            // Grimório 3D na mão esquerda do modelo em 3ª pessoa (visível aos outros jogadores em rede)
            if (_bodyAnimator != null && _bodyAnimator.LeftArmPivot != null)
            {
                _thirdPersonBook = BlockyGrimoireBook.BuildUnder(_bodyAnimator.LeftArmPivot, isFirstPerson: false);
                _thirdPersonBook.SetOpen(IsGrimoireOpen);
                _bodyAnimator.SetHoldingGrimoire(IsGrimoireOpen);
            }

            if (isLocal && playerCamera != null)
            {
                // Grimório 3D em 1ª pessoa no canto inferior esquerdo da câmera
                _firstPersonBook = BlockyGrimoireBook.BuildUnder(playerCamera.transform, isFirstPerson: true);
                _firstPersonBook.SetOpen(IsGrimoireOpen);
                // Pivot do cajado em 1ª pessoa no canto inferior direito da câmera
                Transform pivot = playerCamera.transform.Find("StaffPivot");
                if (pivot == null)
                {
                    GameObject pivotGo = new GameObject("StaffPivot");
                    pivot = pivotGo.transform;
                    pivot.SetParent(playerCamera.transform, false);
                    pivot.localPosition = new Vector3(0.42f, -0.34f, 0.68f);
                    pivot.localRotation = Quaternion.Euler(8f, -12f, 4f);
                }

                Transform tip = BlockyStaffBuilder.BuildFirstPersonStaff(pivot, profile.staffIndex, out _firstPersonStaffRoot);
                _firstPersonStaffAnimator = pivot.GetComponent<FirstPersonStaffAnimator>() ?? pivot.gameObject.AddComponent<FirstPersonStaffAnimator>();
                _firstPersonStaffAnimator.CaptureBasePose();
                if (_firstPersonStaffRoot != null && SpellCameraFeedback.LocalInstance != null)
                    SpellCameraFeedback.LocalInstance.BindStaff(_firstPersonStaffRoot.transform);

                if (tip != null && spellSpawnPoint != null)
                {
                    spellSpawnPoint.SetParent(tip, false);
                    spellSpawnPoint.localPosition = Vector3.zero;
                    spellSpawnPoint.localRotation = Quaternion.identity;
                }
            }

            // Placa de nome flutuante colorida por Time A/B apenas para jogadores remotos
            if (!isLocal)
            {
                EnsureNameplate(profile.mageName, team);
            }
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
                rt.sizeDelta = new Vector2(220f, 44f);
                rt.localScale = Vector3.one * 0.01f;
                _nameplateRoot.AddComponent<Billboard>();

                GameObject txtGo = new GameObject("NameText", typeof(RectTransform));
                txtGo.transform.SetParent(_nameplateRoot.transform, false);
                RectTransform tr = txtGo.GetComponent<RectTransform>();
                tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one;
                tr.offsetMin = Vector2.zero; tr.offsetMax = Vector2.zero;

                TextMeshProUGUI tmp = txtGo.AddComponent<TextMeshProUGUI>();
                tmp.fontSize = 26f;
                tmp.fontStyle = FontStyles.Bold;
                tmp.alignment = TextAlignmentOptions.Center;
                _nameplateText = tmp;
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
}
