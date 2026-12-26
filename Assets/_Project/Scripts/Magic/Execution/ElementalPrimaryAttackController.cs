using System.Collections.Generic;
using Fusion;
using MagicWorld.ArcaneLanguage;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Magic.Audio;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Execution.Fields;
using MagicWorld.Magic.UI;
using MagicWorld.Magic.Visuals;
using MagicWorld.Networking;
using MagicWorld.VoxelWorld;
using MagicWorld.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace MagicWorld.Magic.Execution
{
    /// <summary>
    /// Controlador dos 7 poderes elementais base do Botão Esquerdo (LMB), alternáveis com [TAB]:
    /// 0. Ignis  — Bola de Fogo (Clique)
    /// 1. Aqua   — Feixe / Jato Pressurizado de Água (Segurar; consome mana e despeja fluido 3D real no chão!)
    /// 2. Terra  — Estacas Gigantescas no Chão (Clicar e Segurar; ergue pilares sólidos com dano e knock-up!)
    /// 3. Ventus — Cortina de Vento (Clicar e Segurar; barreira que rebate projéteis, empurra inimigos e ondas!)
    /// 4. Lux    — Feixe de Luz Cortante (Segurar; corta terreno voxel real e fatia qualquer magia/escudo!)
    /// 5. Umbra  — Esfera Negra Explosiva (Clique; explode e cria campo 100% negro impedindo visão por 6.5s!)
    /// 6. Gravis — Telecinese Gravitacional (Segurar pega objetos/rochas/magias próprias ou inimigas; Soltar arremessa!)
    /// </summary>
    public sealed class ElementalPrimaryAttackController : MonoBehaviour
    {
        public static readonly MagicElement[] CycleOrder =
        {
            MagicElement.Ignis,
            MagicElement.Aqua,
            MagicElement.Terra,
            MagicElement.Ventus,
            MagicElement.Lux,
            MagicElement.Umbra,
            MagicElement.Gravis
        };

        private const int MaxActiveTerraSpikes = 14;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ShadowColorId = Shader.PropertyToID("_ShadowColor");
        private static readonly int CrackColorId = Shader.PropertyToID("_CrackColor");
        private static readonly int CrackIntensityId = Shader.PropertyToID("_CrackIntensity");
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        private static readonly int RimPowerId = Shader.PropertyToID("_RimPower");
        private static readonly int SecondaryColorId = Shader.PropertyToID("_SecondaryColor");
        private static readonly int ScrollSpeedId = Shader.PropertyToID("_ScrollSpeed");
        private static readonly int AlphaFadeId = Shader.PropertyToID("_AlphaFade");
        private static readonly int OpacityId = Shader.PropertyToID("_Opacity");

        private static Material _sharedSolidMat;
        private static Material _sharedVortexMat;
        private static Material _sharedSingularityMat;
        private static Material _sharedBlackoutMat;
        private static MaterialPropertyBlock _mpb;

        private NetworkSpellCaster _caster;
        private NetworkCombatant _combatant;
        private NetworkMagePlayer _mage;
        private CombatantIdentity _identity;
        private readonly Collider[] _overlapBuf = new Collider[48];
        private readonly HashSet<int> _tickHitIds = new HashSet<int>();
        private readonly Queue<GameObject> _terraSpikes = new Queue<GameObject>(MaxActiveTerraSpikes);

        private int _selectedIndex;
        private bool _isChanneling;
        private MagicElement _channelElement = MagicElement.None;
        private float _channelTickTimer;
        private float _terraSpikeTimer;
        private float _luxCarveTimer;
        private float _umbraCooldownUntil;
        private float _channelMinHoldRemaining;
        private Vector3 _lastLuxScarPos;
        private bool _hasLastLuxScar;

        // Visuais locais (sincronizados via RPC de estado para clientes remotos)
        private GameObject _beamRoot;
        private LineRenderer _beamCore;
        private LineRenderer _beamOuter;
        private ParticleSystem _beamTipPs;
        private SpellLoopAudioHandle _channelAudio;

        private GameObject _windCurtainRoot;
        private Transform[] _windCurtainLayers;

        // Telecinese Gravis
        private bool _isHoldingGravis;
        private ModularProjectileDriver _heldModProj;
        private SpellProjectile _heldLegacyProj;
        private SpellTrap _heldTrap;
        private Rigidbody _heldRb;
        private bool _heldRbOriginalGravity;
        private bool _heldIsRippedBoulder;
        private GameObject _gravisTetherRoot;
        private LineRenderer _gravisTetherLine;
        private Transform _gravisHoldRing;
        private Vector3 _lastAimOrigin;
        private Vector3 _lastAimDir = Vector3.forward;

        // Remote proxy visual state
        private bool _remoteChannelActive;
        private MagicElement _remoteChannelElem;
        private Vector3 _remoteChannelEnd;

        public int SelectedIndex => _selectedIndex;
        public MagicElement SelectedElement => CycleOrder[Mathf.Clamp(_selectedIndex, 0, CycleOrder.Length - 1)];
        public bool IsHoldingGravisTarget => _isHoldingGravis && HasAnyHeldTarget();
        public bool IsChannelingActive => _isChanneling;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _sharedSolidMat = null;
            _sharedVortexMat = null;
            _sharedSingularityMat = null;
            _sharedBlackoutMat = null;
            _mpb = null;
        }

        private void Awake()
        {
            _caster = GetComponent<NetworkSpellCaster>();
            _combatant = GetComponent<NetworkCombatant>();
            _mage = GetComponent<NetworkMagePlayer>();
            _identity = GetComponent<CombatantIdentity>();
        }

        private void OnDestroy()
        {
            StopAllChannelVisuals();
            ReleaseGravisIfDeadOrDestroyed();
        }

        private void Update()
        {
            // Para clientes remotos (!HasStateAuthority), renderiza o feixe/cortina sincronizado pelo dono!
            if (_remoteChannelActive && (_caster == null || !_caster.HasStateAuthority))
            {
                Vector3 origin = _mage != null && _mage.ActiveStaffTip != null
                    ? _mage.ActiveStaffTip.position
                    : transform.position + Vector3.up * 1.45f + transform.forward * 0.65f;
                Vector3 dir = (_remoteChannelEnd - origin);
                if (dir.sqrMagnitude < 0.01f) dir = transform.forward;
                else dir.Normalize();

                if (_remoteChannelElem == MagicElement.Ventus)
                    UpdateWindCurtainVisual(origin, dir, Time.deltaTime);
                else if (_remoteChannelElem == MagicElement.Aqua || _remoteChannelElem == MagicElement.Lux)
                    UpdateBeamVisual(_remoteChannelElem, origin, _remoteChannelEnd, Time.deltaTime);
            }
        }

        // ==================== SELEÇÃO DE ELEMENTO (TAB) ====================

        public MagicElement CycleElement(int step = 1)
        {
            // Se estiver canalizando ou segurando algo com Gravis, encerra suavemente antes de trocar
            if (_isChanneling) EndChannelAuthoritative();
            if (_isHoldingGravis) ReleaseGravisThrowAuthoritative(_lastAimOrigin, _lastAimDir);

            _selectedIndex = (_selectedIndex + step + CycleOrder.Length) % CycleOrder.Length;
            MagicElement elem = SelectedElement;

            SpellAudioLibrary.PlayCast(ElementalFusionResolver.GetBaseProfile(elem), transform.position);
            GetElementHudMetadata(elem, out string shortTitle, out string modeHint, out Color col);
            CombatEventBannerHUD.ShowStatusToast($"LMB: {shortTitle} ({modeHint})", col, 1.35f);
            return elem;
        }

        public void SetSelectedIndexLocal(int index)
        {
            _selectedIndex = Mathf.Clamp(index, 0, CycleOrder.Length - 1);
        }

        public static void GetElementHudMetadata(MagicElement elem, out string title, out string modeHint, out Color color)
        {
            switch (elem)
            {
                case MagicElement.Aqua:
                    title = "AQUA · Jato d'Água"; modeHint = "Segurar"; color = new Color(0.18f, 0.84f, 1.00f); break;
                case MagicElement.Terra:
                    title = "TERRA · Estacas"; modeHint = "Segurar"; color = new Color(0.85f, 0.58f, 0.26f); break;
                case MagicElement.Ventus:
                    title = "VENTUS · Cortina"; modeHint = "Segurar"; color = new Color(0.42f, 1.00f, 0.78f); break;
                case MagicElement.Lux:
                    title = "LUX · Raio Cortante"; modeHint = "Segurar"; color = new Color(1.00f, 0.90f, 0.34f); break;
                case MagicElement.Umbra:
                    title = "UMBRA · Esfera Cega"; modeHint = "Clique"; color = new Color(0.72f, 0.36f, 1.00f); break;
                case MagicElement.Gravis:
                    title = "GRAVIS · Telecinese"; modeHint = "Pegar/Soltar"; color = new Color(0.54f, 0.44f, 1.00f); break;
                default:
                    title = "IGNIS · Bola de Fogo"; modeHint = "Clique"; color = new Color(1.00f, 0.45f, 0.14f); break;
            }
        }

        public string GetHudDisplayText(out Color hudColor)
        {
            GetElementHudMetadata(SelectedElement, out string title, out string hint, out hudColor);
            if (SelectedElement == MagicElement.Gravis && IsHoldingGravisTarget)
                return "[LMB] GRAVIS · SOLTAR P/ ARREMESSAR!  [TAB]";
            if (_isChanneling)
                return $"[LMB] {title} · ATIVO  [TAB]";
            return $"[LMB] {title} ({hint})  [TAB]";
        }

        // ==================== LOOP AUTORITATIVO (CHAMADO DO FIXEDUPDATENETWORK) ====================

        public void HandlePrimaryInput(bool isHeld, bool wasPressed, bool wasReleased, Vector3 origin, Vector3 dir, Vector3 aimPt, float dt)
        {
            _lastAimOrigin = origin;
            _lastAimDir = dir.sqrMagnitude > 0.001f ? dir.normalized : transform.forward;

            if (_combatant != null && _combatant.IsDead)
            {
                if (_isChanneling) EndChannelAuthoritative();
                if (_isHoldingGravis) ReleaseGravisIfDeadOrDestroyed();
                return;
            }

            if (_mage != null && (_mage.IsStunned || _mage.IsFrozen))
            {
                if (_isChanneling) EndChannelAuthoritative();
                if (_isHoldingGravis) ReleaseGravisIfDeadOrDestroyed();
                return;
            }

            MagicElement elem = SelectedElement;

            switch (elem)
            {
                case MagicElement.Ignis:
                    if (_isChanneling) EndChannelAuthoritative();
                    if (wasPressed)
                        _caster?.TriggerQuickSpellFromFUN(0, origin, _lastAimDir);
                    break;

                case MagicElement.Umbra:
                    if (_isChanneling) EndChannelAuthoritative();
                    if (wasPressed)
                        TryCastUmbraBlackoutOrb(origin, _lastAimDir);
                    break;

                case MagicElement.Aqua:
                    HandleChanneledPrimary(MagicElement.Aqua, isHeld, wasPressed, wasReleased, origin, _lastAimDir, aimPt, dt,
                        initialCost: 6f, manaPerSec: 12f, minDuration: 0f);
                    break;

                case MagicElement.Terra:
                    HandleChanneledPrimary(MagicElement.Terra, isHeld, wasPressed, wasReleased, origin, _lastAimDir, aimPt, dt,
                        initialCost: 8f, manaPerSec: 14f, minDuration: 0f);
                    break;

                case MagicElement.Ventus:
                    HandleChanneledPrimary(MagicElement.Ventus, isHeld, wasPressed, wasReleased, origin, _lastAimDir, aimPt, dt,
                        initialCost: 7f, manaPerSec: 11f, minDuration: 0f);
                    break;

                case MagicElement.Lux:
                    HandleChanneledPrimary(MagicElement.Lux, isHeld, wasPressed, wasReleased, origin, _lastAimDir, aimPt, dt,
                        initialCost: 9f, manaPerSec: 18f, minDuration: 0.22f);
                    break;

                case MagicElement.Gravis:
                    if (_isChanneling) EndChannelAuthoritative();
                    HandleGravisTelekinesis(isHeld, wasPressed, wasReleased, origin, _lastAimDir, aimPt, dt);
                    break;
            }
        }

        // ==================== PODERES CANALIZADOS (AQUA / TERRA / VENTUS / LUX) ====================

        private void HandleChanneledPrimary(
            MagicElement elem, bool isHeld, bool wasPressed, bool wasReleased,
            Vector3 origin, Vector3 dir, Vector3 aimPt, float dt,
            float initialCost, float manaPerSec, float minDuration)
        {
            if (wasPressed && !_isChanneling)
            {
                if (!ConsumeMana(initialCost))
                {
                    CombatEventBannerHUD.ShowStatusToast("MANA INSUFICIENTE!", new Color(1.0f, 0.30f, 0.30f), 0.9f);
                    return;
                }
                _isChanneling = true;
                _channelElement = elem;
                _channelTickTimer = 0f;
                _terraSpikeTimer = 0f;
                _luxCarveTimer = 0f;
                _hasLastLuxScar = false;
                _channelMinHoldRemaining = minDuration;
                _mage?.TriggerCastAnimation();

                ResolvedElementProfile prof = ElementalFusionResolver.GetBaseProfile(elem);
                SpellAudioLibrary.PlayCast(prof, origin);
                _channelAudio = SpellAudioLibrary.AttachFluxLoop(gameObject, prof, 0.42f);
            }

            if (!_isChanneling || _channelElement != elem) return;

            if (_channelMinHoldRemaining > 0f) _channelMinHoldRemaining -= dt;
            bool shouldContinue = isHeld || _channelMinHoldRemaining > 0f;

            if (!shouldContinue || wasReleased && _channelMinHoldRemaining <= 0f)
            {
                EndChannelAuthoritative();
                return;
            }

            // Consome mana contínua enquanto segura o botão
            if (!ConsumeMana(manaPerSec * dt))
            {
                EndChannelAuthoritative();
                return;
            }

            Vector3 staffOrigin = _mage != null && _mage.ActiveStaffTip != null ? _mage.ActiveStaffTip.position : origin;

            switch (elem)
            {
                case MagicElement.Aqua:
                    StepAquaJet(staffOrigin, origin, dir, dt);
                    break;
                case MagicElement.Terra:
                    StepTerraGiantSpikes(origin, dir, aimPt, dt);
                    break;
                case MagicElement.Ventus:
                    StepVentusCurtain(staffOrigin, dir, dt);
                    break;
                case MagicElement.Lux:
                    StepLuxCuttingBeam(staffOrigin, origin, dir, dt);
                    break;
            }
        }

        private void EndChannelAuthoritative()
        {
            _isChanneling = false;
            MagicElement ended = _channelElement;
            _channelElement = MagicElement.None;
            StopAllChannelVisuals();
            _caster?.NotifyPrimaryChannelState(false, ended, transform.position);
        }

        // -------------------- 2. AQUA: FEIXE PRESSURIZADO DE ÁGUA (SEGURAR + MANA + FLUIDO 3D REAL!) --------------------

        private void StepAquaJet(Vector3 staffOrigin, Vector3 rayOrigin, Vector3 dir, float dt)
        {
            const float range = 28f;
            Vector3 endPos = rayOrigin + dir * range;
            bool hitAny = false;
            RaycastHit mainHit = default;

            if (Physics.SphereCast(rayOrigin, 0.32f, dir, out RaycastHit hit, range, ~0, QueryTriggerInteraction.Ignore))
            {
                CombatantIdentity cid = hit.collider.GetComponentInParent<CombatantIdentity>();
                if (cid != _identity)
                {
                    endPos = hit.point;
                    mainHit = hit;
                    hitAny = true;
                }
            }

            UpdateBeamVisual(MagicElement.Aqua, staffOrigin, endPos, dt);
            _caster?.NotifyPrimaryChannelState(true, MagicElement.Aqua, endPos);

            _channelTickTimer -= dt;
            if (_channelTickTimer > 0f) return;
            _channelTickTimer = 0.14f;

            PlayerRef ownerRef = GetOwnerPlayerRef();

            // Notifica CARCER (Aqua quebra CARCER de Ignis!) e VALLUM inimigo
            QuadraCarcerBehaviour.NotifyHitNearPosition(endPos, 1.4f, _identity, MagicElement.Aqua, null, 14f, null);
            if (hitAny && mainHit.collider != null)
            {
                QuadraVallumBehaviour hitVallum = mainHit.collider.GetComponentInParent<QuadraVallumBehaviour>();
                if (hitVallum != null && !hitVallum.IsBroken && hitVallum.Owner != _identity)
                    hitVallum.AbsorbHit(12f, mainHit.point);
            }

            // Despeja ÁGUA 3D REAL no terreno (escorre morro abaixo por 20s, apaga fogo, solidifica lava!)
            if (hitAny && mainHit.collider.GetComponentInParent<CombatantIdentity>() == null)
            {
                MagicFluidSimulationManager.PourFluid(mainHit.point, 1.55f, 0.58f, MagicFluidType.Water, _identity, ownerRef, MagicFluidSimulationManager.DefaultFluidLifetime);
                VoxelSurfaceStateManager.EnsureInstance().ApplyElementToSurface(mainHit.point, 1.8f, MagicElement.Aqua, ownerRef, ElementalFusion.None, dir);
                EnvironmentalReactionHub.TriggerElementEnvironmentalReaction(mainHit.point, 2.2f, ElementalFusionResolver.GetBaseProfile(MagicElement.Aqua), _identity, dir);
            }

            // Dano contínuo + Molhado (Wet) + empurrão hidráulico nos inimigos atingidos pelo jato!
            int hits = Physics.OverlapCapsuleNonAlloc(staffOrigin, endPos, 0.95f, _overlapBuf, ~0, QueryTriggerInteraction.Collide);
            _tickHitIds.Clear();
            for (int i = 0; i < hits; i++)
            {
                Collider c = _overlapBuf[i];
                if (c == null) continue;
                CombatantIdentity target = c.GetComponentInParent<CombatantIdentity>();
                if (target == null || target == _identity || !_tickHitIds.Add(target.gameObject.GetHashCode())) continue;

                Vector3 hitPt = target.transform.position + Vector3.up * 0.95f;
                DealPrimaryDamage(target, 14f * 0.14f, hitPt, "AquaJet");

                NetworkCombatant nc = target.GetComponent<NetworkCombatant>();
                if (nc != null) nc.RequestApplyWet(4.5f);

                Vector3 push = dir * 11.5f + Vector3.up * 1.6f;
                NetworkMagePlayer tm = target.GetComponent<NetworkMagePlayer>();
                if (tm != null) tm.RequestApplyExternalPull(push);
                PhysicsImpulseReceiver imp = target.GetComponent<PhysicsImpulseReceiver>();
                if (imp != null) imp.AddImpulse(push * 0.45f);
            }
        }

        // -------------------- 3. TERRA: ESTACAS GIGANTESCAS NO CHÃO (CLICAR E SEGURAR) --------------------

        private void StepTerraGiantSpikes(Vector3 rayOrigin, Vector3 dir, Vector3 aimPt, float dt)
        {
            _terraSpikeTimer -= dt;
            if (_terraSpikeTimer > 0f) return;
            _terraSpikeTimer = 0.26f;

            Vector3 groundPos = aimPt;
            bool foundGround = false;
            if (Physics.Raycast(rayOrigin, dir, out RaycastHit hit, 36f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<CombatantIdentity>() == null)
                {
                    groundPos = hit.point;
                    foundGround = true;
                }
            }
            if (!foundGround)
            {
                Vector3 probe = rayOrigin + dir * 16f;
                if (Physics.Raycast(new Vector3(probe.x, probe.y + 20f, probe.z), Vector3.down, out RaycastHit gHit, 60f, ~0, QueryTriggerInteraction.Ignore))
                {
                    groundPos = gHit.point;
                    foundGround = true;
                }
                else if (VoxelWorldManager.Instance != null)
                {
                    groundPos = new Vector3(probe.x, VoxelWorldManager.Instance.GetSurfaceHeightBilinear(probe.x, probe.z), probe.z);
                    foundGround = true;
                }
            }

            if (!foundGround) return;

            // Pequeno deslocamento orgânico para criar uma barreira/floresta de estacas gigantes enquanto segura!
            Vector3 jitter = new Vector3(Random.Range(-0.9f, 0.9f), 0f, Random.Range(-0.9f, 0.9f));
            Vector3 spikePos = groundPos + jitter;
            if (VoxelWorldManager.Instance != null)
                spikePos.y = VoxelWorldManager.Instance.GetSurfaceHeightBilinear(spikePos.x, spikePos.z);

            float height = Random.Range(4.6f, 6.8f);
            float width = Random.Range(1.45f, 1.95f);
            Vector3 tiltEuler = new Vector3(Random.Range(-14f, 14f), Random.Range(0f, 360f), Random.Range(-14f, 14f));

            // Sincroniza via RPC para todos os clientes verem as estacas gigantes irromperem do solo!
            if (_caster != null)
                _caster.BroadcastPrimaryTerraSpike(spikePos, tiltEuler, width, height);
            else
                SpawnTerraGiantSpikeLocal(spikePos, tiltEuler, width, height);

            // Notifica CARCER (Terra quebra CARCER de Aqua!)
            QuadraCarcerBehaviour.NotifyHitNearPosition(spikePos + Vector3.up * 2.0f, 2.8f, _identity, MagicElement.Terra, null, 20f, null);

            // Dano sísmico + knock-up forte nos inimigos atingidos pela estaca
            int hits = Physics.OverlapSphereNonAlloc(spikePos + Vector3.up * 2.0f, 2.8f, _overlapBuf, ~0, QueryTriggerInteraction.Collide);
            _tickHitIds.Clear();
            for (int i = 0; i < hits; i++)
            {
                CombatantIdentity target = _overlapBuf[i] != null ? _overlapBuf[i].GetComponentInParent<CombatantIdentity>() : null;
                if (target == null || target == _identity || !_tickHitIds.Add(target.gameObject.GetHashCode())) continue;

                DealPrimaryDamage(target, 20f, target.transform.position + Vector3.up, "TerraGiantSpike");
                Vector3 knockUp = Vector3.up * 11.5f + (target.transform.position - spikePos).normalized * 4.5f;
                NetworkMagePlayer tm = target.GetComponent<NetworkMagePlayer>();
                if (tm != null) tm.RequestApplyExternalPull(knockUp);
                PhysicsImpulseReceiver imp = target.GetComponent<PhysicsImpulseReceiver>();
                if (imp != null) imp.AddImpulse(knockUp * 0.6f);
            }
        }

        public void SpawnTerraGiantSpikeLocal(Vector3 pos, Vector3 euler, float width, float height)
        {
            while (_terraSpikes.Count >= MaxActiveTerraSpikes)
            {
                GameObject oldest = _terraSpikes.Dequeue();
                if (oldest != null) Destroy(oldest);
            }

            GameObject spike = new GameObject("TerraPrimaryGiantSpike");
            spike.transform.position = pos - Vector3.up * 0.25f;
            spike.transform.rotation = Quaternion.Euler(euler);
            spike.transform.localScale = new Vector3(width, height, width);

            MeshFilter mf = spike.AddComponent<MeshFilter>();
            mf.sharedMesh = ProceduralSpellMeshCache.GetCrystalSpikeMesh();
            MeshRenderer mr = spike.AddComponent<MeshRenderer>();
            mr.sharedMaterial = GetSharedSolidMat();
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.receiveShadows = true;

            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            _mpb.Clear();
            _mpb.SetColor(BaseColorId, new Color(0.56f, 0.42f, 0.25f, 1f));
            _mpb.SetColor(ShadowColorId, new Color(0.24f, 0.16f, 0.09f, 1f));
            _mpb.SetColor(CrackColorId, new Color(1.35f, 0.86f, 0.28f, 1f));
            _mpb.SetFloat(CrackIntensityId, 0.45f);
            _mpb.SetColor(RimColorId, new Color(1.1f, 0.78f, 0.34f, 1f));
            mr.SetPropertyBlock(_mpb);

            // Collider físico real (serve como cobertura, bloqueia projéteis e pode até ser arrancado pelo Gravis!)
            BoxCollider bc = spike.AddComponent<BoxCollider>();
            bc.center = new Vector3(0f, 0.45f, 0f);
            bc.size = new Vector3(0.55f, 0.90f, 0.55f);

            spike.AddComponent<RiseFromGround>().Configure(0.13f);
            SpellAudioLibrary.PlayImpact(ElementalFusionResolver.GetBaseProfile(MagicElement.Terra), pos);
            ArcaneCombatUtils.SpawnBurst(pos + Vector3.up * 0.6f, 2.2f, new Color(0.68f, 0.50f, 0.28f), null);
            SpellCameraFeedback.LocalInstance?.TriggerKick(0.18f, 1.5f, 0.08f);

            _terraSpikes.Enqueue(spike);
            Destroy(spike, 7.5f);
        }

        // -------------------- 4. VENTUS: CORTINA DE VENTO (CLICAR E SEGURAR) --------------------

        private void StepVentusCurtain(Vector3 staffOrigin, Vector3 dir, float dt)
        {
            UpdateWindCurtainVisual(staffOrigin, dir, dt);
            Vector3 curtainCenter = staffOrigin + dir * 3.8f;
            _caster?.NotifyPrimaryChannelState(true, MagicElement.Ventus, curtainCenter);

            // Física em todo tick: rebate projéteis inimigos instantaneamente + empurra inimigos!
            Quaternion curtainRot = ModularSpellVfxController.ComputeSafeLookRotation(dir);
            Vector3 halfExtents = new Vector3(4.0f, 2.6f, 1.35f);
            int hits = Physics.OverlapBoxNonAlloc(curtainCenter, halfExtents, _overlapBuf, curtainRot, ~0, QueryTriggerInteraction.Collide);

            _tickHitIds.Clear();
            for (int i = 0; i < hits; i++)
            {
                Collider c = _overlapBuf[i];
                if (c == null) continue;

                // 1) Rebate projéteis inimigos (ModularProjectileDriver & SpellProjectile)!
                ModularProjectileDriver mp = c.GetComponentInParent<ModularProjectileDriver>();
                if (mp != null && mp.IsClashActive && mp.Owner != _identity && _tickHitIds.Add(mp.gameObject.GetHashCode()))
                {
                    Vector3 reflectDir = (dir + Vector3.up * 0.12f).normalized;
                    mp.ApplyParryReflect(reflectDir, _identity, GetOwnerPlayerRef(), speedMult: 1.25f, powerBonus: 0);
                    AnimeImpactFX.SpawnFlightMachRing(mp.transform.position, dir, new Color(0.6f, 1.9f, 1.4f), 1.4f);
                    continue;
                }

                SpellProjectile sp = c.GetComponentInParent<SpellProjectile>();
                if (sp != null && sp.IsClashActive && sp.OwnerIdentity != _identity && _tickHitIds.Add(sp.gameObject.GetHashCode()))
                {
                    sp.ApplyParryReflect(dir, _identity, GetOwnerPlayerRef(), speedMult: 1.25f, powerBonus: 0);
                    AnimeImpactFX.SpawnFlightMachRing(sp.transform.position, dir, new Color(0.6f, 1.9f, 1.4f), 1.2f);
                    continue;
                }

                // 2) Dissipa nuvens de fumaça/veneno (Nebula / Venenum)
                EnvironmentalCloudTag cloud = c.GetComponentInParent<EnvironmentalCloudTag>();
                if (cloud != null)
                {
                    cloud.PushAndDissipate(dir, 14f);
                    continue;
                }

                // 3) Empurra jogadores inimigos violentamente para trás!
                CombatantIdentity target = c.GetComponentInParent<CombatantIdentity>();
                if (target != null && target != _identity && _tickHitIds.Add(target.gameObject.GetHashCode()))
                {
                    Vector3 gust = dir * 18.0f + Vector3.up * 3.5f;
                    NetworkMagePlayer tm = target.GetComponent<NetworkMagePlayer>();
                    if (tm != null) tm.RequestApplyExternalPull(gust, isVentusKnockback: true);
                    PhysicsImpulseReceiver imp = target.GetComponent<PhysicsImpulseReceiver>();
                    if (imp != null) imp.AddImpulse(gust * 0.55f);
                }
            }

            // Também rebate cortes de meia-lua e estacas de FLUX sem collider!
            for (int i = FluxLinearProjectileVisual.ActiveInstances.Count - 1; i >= 0; i--)
            {
                FluxLinearProjectileVisual fp = FluxLinearProjectileVisual.ActiveInstances[i];
                if (fp == null) continue;
                if ((fp.transform.position - curtainCenter).sqrMagnitude <= 16f)
                    fp.ApplyGravityPull(curtainCenter + dir * 24f, 55f, dt, 0.1f);
            }

            // Espalha fogo, empurra fluidos 3D e notifica CARCER (Ventus quebra CARCER de Terra!)
            _channelTickTimer -= dt;
            if (_channelTickTimer <= 0f)
            {
                _channelTickTimer = 0.25f;
                QuadraCarcerBehaviour.NotifyHitNearPosition(curtainCenter, 4.2f, _identity, MagicElement.Ventus, null, 12f, null);
                VoxelSurfaceStateManager.EnsureInstance().ApplyElementToSurface(curtainCenter, 4.5f, MagicElement.Ventus, GetOwnerPlayerRef(), ElementalFusion.None, dir);
                MagicFluidSimulationManager.TryPourFromProfile(curtainCenter, 5.2f, ElementalFusionResolver.GetBaseProfile(MagicElement.Ventus), _identity, GetOwnerPlayerRef(), 0f, dir);
            }
        }

        // -------------------- 5. LUX: FEIXE DE LUZ CORTANTE (CORTA TERRENO + QUALQUER MAGIA!) --------------------

        private void StepLuxCuttingBeam(Vector3 staffOrigin, Vector3 rayOrigin, Vector3 dir, float dt)
        {
            const float range = 46f;
            Vector3 endPos = rayOrigin + dir * range;
            bool hitWorld = false;
            RaycastHit surfHit = default;

            if (Physics.Raycast(rayOrigin, dir, out RaycastHit hit, range, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<CombatantIdentity>() == null)
                {
                    endPos = hit.point;
                    surfHit = hit;
                    hitWorld = true;
                }
            }

            // Lux reflete automaticamente em superfícies Frozen / Crysta!
            Vector3 bounceEnd = endPos;
            bool reflected = false;
            if (hitWorld && VoxelSurfaceStateManager.IsReflectiveSurfaceAt(surfHit.point, surfHit.collider))
            {
                Vector3 refl = Vector3.Reflect(dir, surfHit.normal).normalized;
                bounceEnd = surfHit.point + refl * (range * 0.65f);
                if (Physics.Raycast(surfHit.point + surfHit.normal * 0.12f, refl, out RaycastHit rh, range * 0.65f, ~0, QueryTriggerInteraction.Ignore))
                    bounceEnd = rh.point;
                reflected = true;
            }

            if (reflected)
                UpdateReflectedLuxVisual(staffOrigin, endPos, bounceEnd, dt);
            else
                UpdateBeamVisual(MagicElement.Lux, staffOrigin, endPos, dt);

            _caster?.NotifyPrimaryChannelState(true, MagicElement.Lux, endPos);

            // 1) FATIA E DESTRÓI QUALQUER MAGIA NO CAMINHO (Projéteis, Escudos, Paredes, Armadilhas, Domos de Umbra!)
            SliceAllSpellsAlongRay(staffOrigin, endPos, 1.15f);
            if (reflected) SliceAllSpellsAlongRay(endPos, bounceEnd, 1.15f);

            // 2) CORTA TERRENO VOXEL REAL + deixa cicatriz luminosa dourada!
            _luxCarveTimer -= dt;
            if (hitWorld && _luxCarveTimer <= 0f)
            {
                _luxCarveTimer = 0.09f;
                if (VoxelWorldManager.Instance != null)
                {
                    VoxelWorldManager.Instance.CorrodeDensityBatch(surfHit.point, radius: 1.55f, strength: 0.95f);
                    VoxelWorldManager.Instance.FlushCorrosionRebuilds();
                }

                if (!_hasLastLuxScar || Vector3.Distance(_lastLuxScarPos, surfHit.point) >= 1.1f)
                {
                    SpawnLuxCutScar(surfHit.point, surfHit.normal, _hasLastLuxScar ? (surfHit.point - _lastLuxScarPos).normalized : dir);
                    _lastLuxScarPos = surfHit.point;
                    _hasLastLuxScar = true;
                }
            }

            // 3) Dano cortante contínuo em inimigos + quebra de CARCER de Umbra (Lux = contraposto de Umbra!)
            _channelTickTimer -= dt;
            if (_channelTickTimer > 0f) return;
            _channelTickTimer = 0.14f;

            QuadraCarcerBehaviour.NotifyHitNearPosition(endPos, 1.35f, _identity, MagicElement.Lux, null, 22f, null);

            int count = Physics.OverlapCapsuleNonAlloc(staffOrigin, endPos, 0.85f, _overlapBuf, ~0, QueryTriggerInteraction.Collide);
            _tickHitIds.Clear();
            for (int i = 0; i < count; i++)
            {
                CombatantIdentity target = _overlapBuf[i] != null ? _overlapBuf[i].GetComponentInParent<CombatantIdentity>() : null;
                if (target == null || target == _identity || !_tickHitIds.Add(target.gameObject.GetHashCode())) continue;

                Vector3 hitPt = target.transform.position + Vector3.up * 1.0f;
                DealPrimaryDamage(target, 22f * 0.14f, hitPt, "LuxCutBeam");
                SpellVisualAssembler.SpawnEnemyHitSparks(ElementalFusionResolver.GetBaseProfile(MagicElement.Lux), hitPt);
            }
        }

        private void SliceAllSpellsAlongRay(Vector3 start, Vector3 end, float radius)
        {
            Color luxCol = new Color(2.4f, 2.0f, 0.65f);
            int count = Physics.OverlapCapsuleNonAlloc(start, end, radius, _overlapBuf, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                Collider col = _overlapBuf[i];
                if (col == null) continue;
                Vector3 pt = col.transform.position;

                IClashableProjectile proj = col.GetComponentInParent<IClashableProjectile>();
                if (proj != null && proj.IsClashActive && proj.OwnerIdentity != _identity)
                {
                    proj.ShatterFromClash(pt);
                    AnimeImpactFX.SpawnFlightMachRing(pt, _lastAimDir, luxCol, 1.3f);
                    continue;
                }

                SpellTrap trap = col.GetComponentInParent<SpellTrap>();
                if (trap != null && trap.IsArmed)
                {
                    AnimeImpactFX.SpawnFlightMachRing(pt, _lastAimDir, luxCol, 1.4f);
                    Destroy(trap.gameObject);
                    continue;
                }

                QuadraVallumBehaviour vallum = col.GetComponentInParent<QuadraVallumBehaviour>();
                if (vallum != null && !vallum.IsBroken && vallum.Owner != _identity)
                {
                    AnimeImpactFX.SpawnFlightMachRing(pt, _lastAimDir, luxCol, 1.9f);
                    CombatEventBannerHUD.ShowStatusToast("MURALHA CORTADA!", new Color(1f, 0.90f, 0.35f), 1.25f);
                    vallum.ShatterWall();
                    continue;
                }

                QuadraCarcerBehaviour carcer = col.GetComponentInParent<QuadraCarcerBehaviour>();
                if (carcer != null && carcer.IsActivePrison)
                {
                    carcer.HandleElementalHit(_identity, MagicElement.Lux, null, pt, 22f, null);
                    continue;
                }

                SpellSentinel sent = col.GetComponentInParent<SpellSentinel>();
                if (sent != null && sent.Owner != _identity)
                {
                    AnimeImpactFX.SpawnFlightMachRing(pt, _lastAimDir, luxCol, 1.5f);
                    Destroy(sent.gameObject);
                    continue;
                }

                // Lux também dissipa campos de escuridão de Umbra!
                UmbraBlackoutZoneField blackout = col.GetComponentInParent<UmbraBlackoutZoneField>();
                if (blackout != null)
                {
                    AnimeImpactFX.SpawnFlightMachRing(pt, Vector3.up, luxCol, 4.5f);
                    Destroy(blackout.gameObject);
                }
            }

            // Também fatia cortes de meia-lua e estacas de FLUX no ar!
            Vector3 seg = end - start;
            float segLenSq = Mathf.Max(0.001f, seg.sqrMagnitude);
            for (int i = FluxLinearProjectileVisual.ActiveInstances.Count - 1; i >= 0; i--)
            {
                FluxLinearProjectileVisual fp = FluxLinearProjectileVisual.ActiveInstances[i];
                if (fp == null) continue;
                float t = Mathf.Clamp01(Vector3.Dot(fp.transform.position - start, seg) / segLenSq);
                Vector3 closest = start + seg * t;
                if ((fp.transform.position - closest).sqrMagnitude <= radius * radius * 1.4f)
                {
                    AnimeImpactFX.SpawnFlightMachRing(fp.transform.position, _lastAimDir, luxCol, 1.2f);
                    Destroy(fp.gameObject);
                }
            }
        }

        private void SpawnLuxCutScar(Vector3 pos, Vector3 normal, Vector3 forward)
        {
            GameObject slash = GameObject.CreatePrimitive(PrimitiveType.Quad);
            slash.name = "LuxPrimaryCutScar";
            Destroy(slash.GetComponent<Collider>());
            Vector3 projFwd = Vector3.ProjectOnPlane(forward, normal);
            if (projFwd.sqrMagnitude < 0.001f) projFwd = Vector3.ProjectOnPlane(_lastAimDir, normal);
            if (projFwd.sqrMagnitude < 0.001f) projFwd = Vector3.forward;
            slash.transform.position = pos + normal * 0.06f;
            slash.transform.rotation = Quaternion.LookRotation(-normal, projFwd.normalized);
            slash.transform.localScale = new Vector3(0.55f, 1.95f, 1f);
            MeshRenderer mr = slash.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = GetSharedVortexMat();
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                ApplyVortexMpb(mr, new Color(2.4f, 1.95f, 0.45f, 1f), Color.white * 1.6f, 0.2f, -0.8f, 0.88f);
            }
            slash.AddComponent<TrenchScarFade>().Configure(5.0f);
        }

        // -------------------- 6. UMBRA: ESFERA NEGRA EXPLOSIVA + CAMPO DE ESCURIDÃO TOTAL --------------------

        private void TryCastUmbraBlackoutOrb(Vector3 origin, Vector3 dir)
        {
            if (Time.time < _umbraCooldownUntil) return;
            if (!ConsumeMana(16f))
            {
                CombatEventBannerHUD.ShowStatusToast("MANA INSUFICIENTE!", new Color(1.0f, 0.30f, 0.30f), 0.9f);
                return;
            }
            _umbraCooldownUntil = Time.time + 1.15f;
            _mage?.TriggerCastAnimation();

            Vector3 spawnPos = _mage != null && _mage.ActiveStaffTip != null ? _mage.ActiveStaffTip.position : origin;
            if (_caster != null)
                _caster.BroadcastPrimaryUmbraOrb(spawnPos, dir);
            else
                SpawnUmbraBlackoutOrbLocal(spawnPos, dir);
        }

        public void SpawnUmbraBlackoutOrbLocal(Vector3 origin, Vector3 dir)
        {
            ResolvedElementProfile umbraProf = ElementalFusionResolver.GetBaseProfile(MagicElement.Umbra);
            SpellAudioLibrary.PlayCast(umbraProf, origin);

            GameObject orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            orb.name = "UmbraPrimaryBlackoutOrb";
            orb.transform.position = origin + dir * 0.45f;
            orb.transform.localScale = Vector3.one * 0.92f;

            SphereCollider sc = orb.GetComponent<SphereCollider>();
            sc.isTrigger = true;
            sc.radius = 0.55f;

            MeshRenderer mr = orb.GetComponent<MeshRenderer>();
            mr.sharedMaterial = GetSharedSingularityMat();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            _mpb.Clear();
            _mpb.SetColor(RimColorId, new Color(1.45f, 0.26f, 2.4f, 1f));
            _mpb.SetFloat(RimPowerId, 3.2f);
            mr.SetPropertyBlock(_mpb);

            Rigidbody rb = orb.AddComponent<Rigidbody>();
            rb.useGravity = false;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.linearVelocity = dir.normalized * 24f;

            TrailRenderer tr = orb.AddComponent<TrailRenderer>();
            tr.time = 0.42f;
            tr.startWidth = 0.72f;
            tr.endWidth = 0.08f;
            tr.sharedMaterial = SpellElementFlyweight.GetSharedSmokeMaterial();
            tr.startColor = new Color(0.08f, 0.01f, 0.14f, 0.95f);
            tr.endColor = new Color(0.02f, 0.0f, 0.05f, 0f);
            tr.shadowCastingMode = ShadowCastingMode.Off;

            var driver = orb.AddComponent<UmbraBlackoutOrbProjectile>();
            driver.Initialize(_identity, GetOwnerPlayerRef(), _caster != null && _caster.HasStateAuthority);
        }

        // -------------------- 7. GRAVIS: TELECINESE (PEGAR OBJETOS / ROCHAS / MAGIAS PRÓPRIAS OU INIMIGAS E JOGAR!) --------------------

        private void HandleGravisTelekinesis(bool isHeld, bool wasPressed, bool wasReleased, Vector3 origin, Vector3 dir, Vector3 aimPt, float dt)
        {
            Vector3 staffOrigin = _mage != null && _mage.ActiveStaffTip != null ? _mage.ActiveStaffTip.position : origin;

            if (wasPressed && !_isHoldingGravis)
            {
                if (!ConsumeMana(6f))
                {
                    CombatEventBannerHUD.ShowStatusToast("MANA INSUFICIENTE!", new Color(1.0f, 0.30f, 0.30f), 0.9f);
                    return;
                }

                if (TryAcquireGravisTarget(origin, dir, aimPt))
                {
                    _isHoldingGravis = true;
                    _mage?.TriggerCastAnimation();
                    SpellAudioLibrary.PlayCast(ElementalFusionResolver.GetBaseProfile(MagicElement.Gravis), staffOrigin);
                }
            }

            if (!_isHoldingGravis) return;

            if (!HasAnyHeldTarget())
            {
                CleanupGravisVisuals();
                _isHoldingGravis = false;
                return;
            }

            // Soltou LMB OU acabou a mana -> ARREMESSA COM VIOLÊNCIA NA MIRA!
            if (wasReleased || !isHeld || !ConsumeMana(7f * dt))
            {
                ReleaseGravisThrowAuthoritative(origin, dir);
                return;
            }

            // Mantém o objeto / magia levitando suavemente à frente da mira + raio trator índigo!
            Vector3 holdPos = origin + dir * 4.5f;
            // Evita empurrar o objeto para dentro do solo
            if (VoxelWorldManager.Instance != null)
            {
                float groundY = VoxelWorldManager.Instance.GetSurfaceHeightBilinear(holdPos.x, holdPos.z);
                holdPos.y = Mathf.Max(holdPos.y, groundY + 1.15f);
            }

            UpdateHeldObjectPosition(holdPos, dt);
            UpdateGravisTetherVisual(staffOrigin, GetHeldPosition(), dt);
        }

        private bool TryAcquireGravisTarget(Vector3 origin, Vector3 dir, Vector3 aimPt)
        {
            const float grabRange = 28f;
            const float scanRadius = 2.4f;

            ModularProjectileDriver bestMod = null;
            SpellProjectile bestLegacy = null;
            SpellTrap bestTrap = null;
            Rigidbody bestRb = null;
            Transform bestLooseObj = null;

            float bestModScore = float.MaxValue;
            float bestLegScore = float.MaxValue;
            float bestTrapScore = float.MaxValue;
            float bestRbScore = float.MaxValue;

            // 1) Varre cápsula generosa na direção da mira para capturar MAGIAS EM VOO (próprias OU inimigas!), armadilhas e objetos!
            Vector3 scanEnd = origin + dir * grabRange;
            int count = Physics.OverlapCapsuleNonAlloc(origin + dir * 0.8f, scanEnd, scanRadius, _overlapBuf, ~0, QueryTriggerInteraction.Collide);

            for (int i = 0; i < count; i++)
            {
                Collider col = _overlapBuf[i];
                if (col == null) continue;
                if (col.GetComponentInParent<CombatantIdentity>() != null) continue;

                Vector3 toObj = col.transform.position - origin;
                float dist = toObj.magnitude;
                float angle = dist > 0.1f ? Vector3.Angle(dir, toObj / dist) : 0f;
                float score = dist * 0.35f + angle * 1.4f;

                // Prioridade 1A: Projéteis Modulares (TRIAS — PRÓPRIOS OU DOS OUTROS JOGADORES!)
                ModularProjectileDriver mp = col.GetComponentInParent<ModularProjectileDriver>();
                if (mp != null && mp.IsClashActive && score < bestModScore)
                {
                    bestModScore = score;
                    bestMod = mp;
                    continue;
                }

                // Prioridade 1B: Projéteis rápidos (Fireball / SpellProjectile — PRÓPRIOS OU DOS OUTROS!)
                SpellProjectile sp = col.GetComponentInParent<SpellProjectile>();
                if (sp != null && sp.IsClashActive && score < bestLegScore)
                {
                    bestLegScore = score;
                    bestLegacy = sp;
                    continue;
                }

                // Prioridade 2: Armadilhas (SpellTrap)
                SpellTrap trap = col.GetComponentInParent<SpellTrap>();
                if (trap != null && trap.IsArmed && score < bestTrapScore)
                {
                    bestTrapScore = score;
                    bestTrap = trap;
                    continue;
                }

                // Prioridade 3: Objetos físicos soltos (Rigidbody, estacas de Terra, pilares destrutíveis, detritos!)
                Rigidbody rb = col.attachedRigidbody;
                if (rb != null && !rb.isKinematic && score < bestRbScore)
                {
                    bestRbScore = score;
                    bestRb = rb;
                    continue;
                }

                if (col.gameObject.name.StartsWith("TerraPrimaryGiantSpike") || col.GetComponentInParent<DestructibleArcaneProp>() != null)
                {
                    if (bestLooseObj == null) bestLooseObj = col.transform;
                }
            }

            if (bestMod != null)
            {
                _heldModProj = bestMod;
                _heldModProj.SetTelekinesisHeld(true);
                CombatEventBannerHUD.ShowStatusToast("GRAVIS: MAGIA CAPTURADA! SOLTE P/ ARREMESSAR", new Color(0.56f, 0.44f, 1.0f), 1.2f);
                return true;
            }

            if (bestLegacy != null)
            {
                _heldLegacyProj = bestLegacy;
                _heldLegacyProj.SetTelekinesisHeld(true);
                CombatEventBannerHUD.ShowStatusToast("GRAVIS: PROJÉTIL CAPTURADO! SOLTE P/ ARREMESSAR", new Color(0.56f, 0.44f, 1.0f), 1.2f);
                return true;
            }

            if (bestTrap != null)
            {
                _heldTrap = bestTrap;
                CombatEventBannerHUD.ShowStatusToast("GRAVIS: ARMADILHA CAPTURADA! SOLTE P/ ARREMESSAR", new Color(0.56f, 0.44f, 1.0f), 1.2f);
                return true;
            }

            if (bestRb != null)
            {
                _heldRb = bestRb;
                _heldRbOriginalGravity = bestRb.useGravity;
                bestRb.useGravity = false;
                bestRb.linearVelocity = Vector3.zero;
                _heldIsRippedBoulder = false;
                CombatEventBannerHUD.ShowStatusToast("GRAVIS: OBJETO CAPTURADO! SOLTE P/ ARREMESSAR", new Color(0.56f, 0.44f, 1.0f), 1.2f);
                return true;
            }

            if (bestLooseObj != null)
            {
                Rigidbody addedRb = bestLooseObj.gameObject.GetComponent<Rigidbody>() ?? bestLooseObj.gameObject.AddComponent<Rigidbody>();
                addedRb.useGravity = false;
                addedRb.mass = 2.0f;
                _heldRb = addedRb;
                _heldRbOriginalGravity = true;
                _heldIsRippedBoulder = false;
                CombatEventBannerHUD.ShowStatusToast("GRAVIS: ROCHA ARRANCADA! SOLTE P/ ARREMESSAR", new Color(0.56f, 0.44f, 1.0f), 1.2f);
                return true;
            }

            // Prioridade 4: Se mirou no terreno/chão, arranca uma ROCHA GIGANTE real diretamente do terreno!
            Vector3 ripPoint = aimPt;
            bool hitGround = Physics.Raycast(origin, dir, out RaycastHit gHit, grabRange, ~0, QueryTriggerInteraction.Ignore)
                             && gHit.collider.GetComponentInParent<CombatantIdentity>() == null;
            if (hitGround) ripPoint = gHit.point;
            else if (VoxelWorldManager.Instance != null)
            {
                Vector3 p = origin + dir * 10f;
                ripPoint = new Vector3(p.x, VoxelWorldManager.Instance.GetSurfaceHeightBilinear(p.x, p.z), p.z);
            }

            if (VoxelWorldManager.Instance != null)
                VoxelWorldManager.Instance.ExplodeRadius(ripPoint, 1.85f, 0.20f);

            _heldRb = SpawnRippedGravisBoulder(ripPoint + Vector3.up * 0.9f);
            _heldRbOriginalGravity = true;
            _heldIsRippedBoulder = true;
            CombatEventBannerHUD.ShowStatusToast("GRAVIS: ROCHA ARRANCADA DO SOLO! SOLTE P/ JOGAR", new Color(0.56f, 0.44f, 1.0f), 1.2f);
            return _heldRb != null;
        }

        private Rigidbody SpawnRippedGravisBoulder(Vector3 pos)
        {
            GameObject rock = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            rock.name = "GravisTelekinesisBoulder";
            rock.transform.position = pos;
            rock.transform.localScale = new Vector3(1.55f, 1.32f, 1.48f);
            rock.transform.rotation = Random.rotation;

            SphereCollider sc = rock.GetComponent<SphereCollider>();
            sc.isTrigger = true;
            sc.radius = 0.65f;

            MeshRenderer mr = rock.GetComponent<MeshRenderer>();
            mr.sharedMaterial = GetSharedSolidMat();
            mr.shadowCastingMode = ShadowCastingMode.On;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            _mpb.Clear();
            _mpb.SetColor(BaseColorId, new Color(0.42f, 0.36f, 0.30f, 1f));
            _mpb.SetColor(ShadowColorId, new Color(0.18f, 0.14f, 0.12f, 1f));
            _mpb.SetColor(CrackColorId, new Color(0.75f, 0.50f, 2.2f, 1f));
            _mpb.SetFloat(CrackIntensityId, 0.72f);
            _mpb.SetColor(RimColorId, new Color(0.85f, 0.55f, 2.5f, 1f));
            mr.SetPropertyBlock(_mpb);

            Rigidbody rb = rock.AddComponent<Rigidbody>();
            rb.useGravity = false;
            rb.mass = 3.0f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.angularVelocity = Random.onUnitSphere * 3.5f;
            return rb;
        }

        private void UpdateHeldObjectPosition(Vector3 holdPos, float dt)
        {
            float lerpT = Mathf.Clamp01(dt * 15f);
            if (_heldModProj != null)
            {
                _heldModProj.transform.position = Vector3.Lerp(_heldModProj.transform.position, holdPos, lerpT);
                _heldModProj.transform.Rotate(0f, 180f * dt, 60f * dt, Space.Self);
            }
            else if (_heldLegacyProj != null)
            {
                _heldLegacyProj.transform.position = Vector3.Lerp(_heldLegacyProj.transform.position, holdPos, lerpT);
            }
            else if (_heldTrap != null)
            {
                _heldTrap.transform.position = Vector3.Lerp(_heldTrap.transform.position, holdPos, lerpT);
                _heldTrap.transform.Rotate(0f, 150f * dt, 0f, Space.Self);
            }
            else if (_heldRb != null)
            {
                _heldRb.position = Vector3.Lerp(_heldRb.position, holdPos, lerpT);
                _heldRb.linearVelocity = Vector3.zero;
            }
        }

        private void ReleaseGravisThrowAuthoritative(Vector3 origin, Vector3 dir)
        {
            Vector3 throwDir = dir.sqrMagnitude > 0.001f ? dir.normalized : transform.forward;
            Vector3 heldPos = GetHeldPosition();
            PlayerRef ownerRef = GetOwnerPlayerRef();

            if (_heldModProj != null)
            {
                _heldModProj.ReleaseTelekinesisThrow(throwDir, 42f, _identity, ownerRef);
                AnimeImpactFX.SpawnFlightMachRing(heldPos, throwDir, new Color(0.75f, 0.55f, 2.8f), 1.8f);
                _heldModProj = null;
            }
            else if (_heldLegacyProj != null)
            {
                _heldLegacyProj.ReleaseTelekinesisThrow(throwDir, 40f, _identity, ownerRef);
                AnimeImpactFX.SpawnFlightMachRing(heldPos, throwDir, new Color(0.75f, 0.55f, 2.8f), 1.6f);
                _heldLegacyProj = null;
            }
            else if (_heldTrap != null)
            {
                GameObject trapGo = _heldTrap.gameObject;
                Rigidbody trb = trapGo.GetComponent<Rigidbody>() ?? trapGo.AddComponent<Rigidbody>();
                trb.useGravity = true;
                trb.linearVelocity = throwDir * 36f + Vector3.up * 3.0f;
                var thrown = trapGo.GetComponent<GravisThrownObjectDriver>() ?? trapGo.AddComponent<GravisThrownObjectDriver>();
                thrown.Launch(_identity, ownerRef, damage: 24f, radius: 3.4f, isOwnerAuth: _caster == null || _caster.HasStateAuthority);
                AnimeImpactFX.SpawnFlightMachRing(heldPos, throwDir, new Color(0.75f, 0.55f, 2.8f), 1.8f);
                _heldTrap = null;
            }
            else if (_heldRb != null)
            {
                if (_heldIsRippedBoulder && _caster != null)
                {
                    Destroy(_heldRb.gameObject);
                    _caster.BroadcastPrimaryGravisBoulderThrow(heldPos, throwDir);
                }
                else
                {
                    _heldRb.useGravity = _heldRbOriginalGravity;
                    _heldRb.linearVelocity = throwDir * 40f + Vector3.up * 2.5f;
                    var thrown = _heldRb.gameObject.GetComponent<GravisThrownObjectDriver>() ?? _heldRb.gameObject.AddComponent<GravisThrownObjectDriver>();
                    thrown.Launch(_identity, ownerRef, damage: 28f, radius: 3.2f, isOwnerAuth: _caster == null || _caster.HasStateAuthority);
                    AnimeImpactFX.SpawnFlightMachRing(heldPos, throwDir, new Color(0.75f, 0.55f, 2.8f), 1.8f);
                }
                _heldRb = null;
            }

            SpellAudioLibrary.PlayImpact(ElementalFusionResolver.GetBaseProfile(MagicElement.Gravis), heldPos);
            SpellCameraFeedback.LocalInstance?.TriggerKick(0.24f, 2.2f, 0.12f);
            CleanupGravisVisuals();
            _isHoldingGravis = false;
        }

        public void SpawnThrownGravisBoulderLocal(Vector3 startPos, Vector3 dir)
        {
            Rigidbody rb = SpawnRippedGravisBoulder(startPos);
            rb.useGravity = true;
            rb.linearVelocity = dir.normalized * 40f + Vector3.up * 2.5f;

            TrailRenderer tr = rb.gameObject.AddComponent<TrailRenderer>();
            tr.time = 0.35f;
            tr.startWidth = 1.15f;
            tr.endWidth = 0.12f;
            tr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            tr.startColor = new Color(0.65f, 0.45f, 2.4f, 0.9f);
            tr.endColor = new Color(0.45f, 0.25f, 1.5f, 0f);
            tr.shadowCastingMode = ShadowCastingMode.Off;

            var thrown = rb.gameObject.AddComponent<GravisThrownObjectDriver>();
            thrown.Launch(_identity, GetOwnerPlayerRef(), damage: 28f, radius: 3.4f, isOwnerAuth: _caster == null || _caster.HasStateAuthority);
            AnimeImpactFX.SpawnFlightMachRing(startPos, dir, new Color(0.75f, 0.55f, 2.8f), 1.8f);
        }

        private void ReleaseGravisIfDeadOrDestroyed()
        {
            if (_heldModProj != null) { _heldModProj.SetTelekinesisHeld(false); _heldModProj = null; }
            if (_heldLegacyProj != null) { _heldLegacyProj.SetTelekinesisHeld(false); _heldLegacyProj = null; }
            if (_heldRb != null) { _heldRb.useGravity = _heldRbOriginalGravity; _heldRb = null; }
            _heldTrap = null;
            _isHoldingGravis = false;
            CleanupGravisVisuals();
        }

        private bool HasAnyHeldTarget() => _heldModProj != null || _heldLegacyProj != null || _heldTrap != null || _heldRb != null;

        private Vector3 GetHeldPosition()
        {
            if (_heldModProj != null) return _heldModProj.transform.position;
            if (_heldLegacyProj != null) return _heldLegacyProj.transform.position;
            if (_heldTrap != null) return _heldTrap.transform.position;
            if (_heldRb != null) return _heldRb.position;
            return transform.position + transform.forward * 4f;
        }

        // ==================== SINCRONIZAÇÃO DE VISUAIS REMOTOS (MULTIPLAYER) ====================

        public void ApplyRemoteChannelVisual(bool active, MagicElement elem, Vector3 endPos)
        {
            _remoteChannelActive = active;
            _remoteChannelElem = elem;
            _remoteChannelEnd = endPos;
            if (!active) StopAllChannelVisuals();
        }

        // ==================== CONSTRUTORES DE VISUAIS (ZERO CLONAGEM) ====================

        private void UpdateBeamVisual(MagicElement elem, Vector3 start, Vector3 end, float dt)
        {
            EnsureBeamVisual(elem);
            float pulse = 1.0f + Mathf.Sin(Time.time * 28f) * 0.14f;
            bool isLux = elem == MagicElement.Lux;

            if (_beamCore != null)
            {
                _beamCore.positionCount = 2;
                _beamCore.SetPosition(0, start);
                _beamCore.SetPosition(1, end);
                float cw = (isLux ? 0.24f : 0.30f) * pulse;
                _beamCore.startWidth = cw;
                _beamCore.endWidth = cw * 1.1f;
            }
            if (_beamOuter != null)
            {
                _beamOuter.positionCount = 2;
                _beamOuter.SetPosition(0, start);
                _beamOuter.SetPosition(1, end);
                float ow = (isLux ? 0.62f : 0.78f) * pulse;
                _beamOuter.startWidth = ow;
                _beamOuter.endWidth = ow * 1.25f;
            }
            if (_beamTipPs != null)
                _beamTipPs.transform.position = end;
        }

        private void UpdateReflectedLuxVisual(Vector3 start, Vector3 bounce, Vector3 end, float dt)
        {
            EnsureBeamVisual(MagicElement.Lux);
            float pulse = 1.0f + Mathf.Sin(Time.time * 28f) * 0.14f;
            Vector3[] pts = { start, bounce, end };
            if (_beamCore != null)
            {
                _beamCore.positionCount = 3;
                _beamCore.SetPositions(pts);
                _beamCore.startWidth = 0.24f * pulse;
                _beamCore.endWidth = 0.24f * pulse;
            }
            if (_beamOuter != null)
            {
                _beamOuter.positionCount = 3;
                _beamOuter.SetPositions(pts);
                _beamOuter.startWidth = 0.62f * pulse;
                _beamOuter.endWidth = 0.62f * pulse;
            }
            if (_beamTipPs != null)
                _beamTipPs.transform.position = bounce;
        }

        private void EnsureBeamVisual(MagicElement elem)
        {
            string expectedName = $"PrimaryBeam_{elem}";
            if (_beamRoot != null && _beamRoot.name == expectedName) return;
            StopAllChannelVisuals();

            bool isLux = elem == MagicElement.Lux;
            Color coreCol = isLux ? new Color(2.4f, 2.2f, 1.2f, 1f) : new Color(0.82f, 0.98f, 1.0f, 1f);
            Color outerCol = isLux ? new Color(2.2f, 1.65f, 0.28f, 0.78f) : new Color(0.14f, 0.72f, 1.0f, 0.74f);
            Material addMat = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);

            _beamRoot = new GameObject(expectedName);
            _beamRoot.transform.SetParent(transform, false);

            GameObject coreGo = new GameObject("BeamCore");
            coreGo.transform.SetParent(_beamRoot.transform, false);
            _beamCore = coreGo.AddComponent<LineRenderer>();
            _beamCore.useWorldSpace = true;
            _beamCore.numCapVertices = 2;
            _beamCore.sharedMaterial = addMat;
            _beamCore.startColor = coreCol;
            _beamCore.endColor = coreCol;
            _beamCore.shadowCastingMode = ShadowCastingMode.Off;

            GameObject outerGo = new GameObject("BeamOuter");
            outerGo.transform.SetParent(_beamRoot.transform, false);
            _beamOuter = outerGo.AddComponent<LineRenderer>();
            _beamOuter.useWorldSpace = true;
            _beamOuter.numCapVertices = 2;
            _beamOuter.sharedMaterial = addMat;
            _beamOuter.startColor = outerCol;
            _beamOuter.endColor = outerCol;
            _beamOuter.shadowCastingMode = ShadowCastingMode.Off;

            GameObject tipGo = new GameObject("BeamTipSpray");
            tipGo.SetActive(false);
            tipGo.transform.SetParent(_beamRoot.transform, false);
            _beamTipPs = tipGo.AddComponent<ParticleSystem>();
            var main = _beamTipPs.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = 2.0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.48f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(4.5f, 10.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.16f, 0.36f);
            main.startColor = outerCol;
            main.gravityModifier = isLux ? 0f : 0.9f;
            var em = _beamTipPs.emission;
            em.rateOverTime = 42f;
            var sh = _beamTipPs.shape;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = 0.25f;
            ParticleSystemRenderer psr = tipGo.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = addMat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            tipGo.SetActive(true);
            _beamTipPs.Play(true);
        }

        private void UpdateWindCurtainVisual(Vector3 staffOrigin, Vector3 dir, float dt)
        {
            if (_windCurtainRoot == null)
            {
                StopAllChannelVisuals();
                _windCurtainRoot = new GameObject("PrimaryVentusCurtain");
                _windCurtainLayers = new Transform[3];

                for (int i = 0; i < 3; i++)
                {
                    GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    quad.name = $"WindCurtainLayer_{i}";
                    Destroy(quad.GetComponent<Collider>());
                    quad.transform.SetParent(_windCurtainRoot.transform, false);
                    quad.transform.localPosition = new Vector3(0f, 0.4f, (i - 1) * 0.45f);
                    quad.transform.localScale = new Vector3(7.6f - i * 0.55f, 4.6f - i * 0.35f, 1f);

                    MeshRenderer mr = quad.GetComponent<MeshRenderer>();
                    mr.sharedMaterial = GetSharedVortexMat();
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    ApplyVortexMpb(mr,
                        new Color(0.38f, 1.0f, 0.76f, 1f) * (1.25f - i * 0.15f),
                        new Color(0.90f, 1.0f, 0.96f, 1f) * 1.4f,
                        rotSpeed: i % 2 == 0 ? 3.8f : -4.2f, riseSpeed: -2.4f, alpha: 0.46f);
                    _windCurtainLayers[i] = quad.transform;
                }

                // Partículas de rajadas rasgando horizontalmente na cortina
                GameObject psGo = new GameObject("WindCurtainStreaks");
                psGo.SetActive(false);
                psGo.transform.SetParent(_windCurtainRoot.transform, false);
                ParticleSystem ps = psGo.AddComponent<ParticleSystem>();
                var main = ps.main;
                main.playOnAwake = false;
                main.loop = true;
                main.duration = 2.0f;
                main.simulationSpace = ParticleSystemSimulationSpace.Local;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.42f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(10f, 16f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.28f);
                main.startColor = new Color(0.75f, 1.0f, 0.90f, 0.85f);
                var em = ps.emission;
                em.rateOverTime = 56f;
                var sh = ps.shape;
                sh.shapeType = ParticleSystemShapeType.Box;
                sh.scale = new Vector3(7.2f, 4.2f, 0.5f);
                ParticleSystemRenderer psr = psGo.GetComponent<ParticleSystemRenderer>();
                psr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
                psr.renderMode = ParticleSystemRenderMode.Stretch;
                psr.lengthScale = 3.2f;
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
                psGo.SetActive(true);
                ps.Play(true);
            }

            Vector3 desiredPos = staffOrigin + dir * 3.8f;
            Quaternion desiredRot = ModularSpellVfxController.ComputeSafeLookRotation(dir);
            _windCurtainRoot.transform.position = Vector3.Lerp(_windCurtainRoot.transform.position, desiredPos, Mathf.Clamp01(dt * 16f));
            _windCurtainRoot.transform.rotation = Quaternion.Slerp(_windCurtainRoot.transform.rotation, desiredRot, Mathf.Clamp01(dt * 16f));
        }

        private void UpdateGravisTetherVisual(Vector3 staffOrigin, Vector3 targetPos, float dt)
        {
            if (_gravisTetherRoot == null)
            {
                _gravisTetherRoot = new GameObject("PrimaryGravisTether");
                GameObject lineGo = new GameObject("TetherLine");
                lineGo.transform.SetParent(_gravisTetherRoot.transform, false);
                _gravisTetherLine = lineGo.AddComponent<LineRenderer>();
                _gravisTetherLine.useWorldSpace = true;
                _gravisTetherLine.positionCount = 2;
                _gravisTetherLine.startWidth = 0.14f;
                _gravisTetherLine.endWidth = 0.28f;
                _gravisTetherLine.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
                _gravisTetherLine.startColor = new Color(0.55f, 0.42f, 2.2f, 0.85f);
                _gravisTetherLine.endColor = new Color(0.85f, 0.65f, 2.8f, 0.95f);
                _gravisTetherLine.shadowCastingMode = ShadowCastingMode.Off;

                GameObject ringGo = new GameObject("HoldHaloRing");
                ringGo.transform.SetParent(_gravisTetherRoot.transform, false);
                ringGo.AddComponent<MeshFilter>().sharedMesh = ProceduralSpellMeshCache.GetAccretionDiskMesh();
                MeshRenderer mr = ringGo.AddComponent<MeshRenderer>();
                mr.sharedMaterial = GetSharedVortexMat();
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                ApplyVortexMpb(mr, new Color(0.65f, 0.45f, 2.4f, 1f), new Color(1.1f, 0.85f, 2.8f, 1f), 4.2f, 0.3f, 0.82f);
                ringGo.transform.localScale = Vector3.one * 0.72f;
                _gravisHoldRing = ringGo.transform;
            }

            if (_gravisTetherLine != null)
            {
                _gravisTetherLine.SetPosition(0, staffOrigin);
                _gravisTetherLine.SetPosition(1, targetPos);
            }
            if (_gravisHoldRing != null)
            {
                _gravisHoldRing.position = targetPos;
                _gravisHoldRing.Rotate(120f * dt, 320f * dt, 80f * dt, Space.Self);
            }
        }

        private void CleanupGravisVisuals()
        {
            if (_gravisTetherRoot != null)
            {
                Destroy(_gravisTetherRoot);
                _gravisTetherRoot = null;
                _gravisTetherLine = null;
                _gravisHoldRing = null;
            }
        }

        private void StopAllChannelVisuals()
        {
            if (_beamRoot != null) { Destroy(_beamRoot); _beamRoot = null; _beamCore = null; _beamOuter = null; _beamTipPs = null; }
            if (_windCurtainRoot != null) { Destroy(_windCurtainRoot); _windCurtainRoot = null; _windCurtainLayers = null; }
            if (_channelAudio != null) { _channelAudio.FadeOutAndStop(0.18f); _channelAudio = null; }
        }

        // ==================== HELPERS ====================

        private bool ConsumeMana(float amount)
        {
            if (amount <= 0f) return true;
            if (_combatant != null) return _combatant.TryConsumeManaOnHost(amount);
            ManaComponent mc = GetComponent<ManaComponent>();
            return mc == null || mc.TryConsume(amount);
        }

        private void DealPrimaryDamage(CombatantIdentity target, float damage, Vector3 hitPt, string source)
        {
            if (target == null || damage <= 0f) return;
            NetworkCombatant nc = target.GetComponent<NetworkCombatant>();
            if (nc != null && nc.Object != null && nc.Object.IsValid && !nc.HasStateAuthority)
            {
                nc.RPC_TakeDamage(damage, GetOwnerPlayerRef(), hitPt);
            }
            else
            {
                HealthComponent hp = target.GetComponent<HealthComponent>();
                if (hp != null && !hp.IsDead)
                {
                    hp.TakeDamage(new DamageContext(
                        _identity != null ? _identity.PlayerId : source,
                        _identity != null ? _identity.TeamId : TeamId.None,
                        damage, hitPt, source));
                }
            }
        }

        private PlayerRef GetOwnerPlayerRef()
        {
            if (_caster != null && _caster.Object != null && _caster.Object.IsValid)
                return _caster.Object.StateAuthority != PlayerRef.None ? _caster.Object.StateAuthority : _caster.Object.InputAuthority;
            return PlayerRef.None;
        }

        internal static Material GetSharedSolidMat()
        {
            if (_sharedSolidMat == null)
                _sharedSolidMat = new Material(Shader.Find("Custom/MagicWorld/StylizedSolidSpell") ?? Shader.Find("Universal Render Pipeline/Lit")) { name = "MAT_Primary_Solid", enableInstancing = true };
            return _sharedSolidMat;
        }

        internal static Material GetSharedVortexMat()
        {
            if (_sharedVortexMat == null)
                _sharedVortexMat = new Material(Shader.Find("Custom/MagicWorld/VortexScroll") ?? Shader.Find("Universal Render Pipeline/Particles/Unlit")) { name = "MAT_Primary_Vortex", enableInstancing = true };
            return _sharedVortexMat;
        }

        internal static Material GetSharedSingularityMat()
        {
            if (_sharedSingularityMat == null)
                _sharedSingularityMat = new Material(Shader.Find("Custom/MagicWorld/SingularityCore") ?? Shader.Find("Universal Render Pipeline/Unlit")) { name = "MAT_Primary_Singularity", enableInstancing = true };
            return _sharedSingularityMat;
        }

        internal static Material GetSharedBlackoutMat()
        {
            if (_sharedBlackoutMat == null)
                _sharedBlackoutMat = new Material(Shader.Find("Custom/MagicWorld/UmbraBlackoutDome") ?? Shader.Find("Universal Render Pipeline/Unlit")) { name = "MAT_Primary_UmbraBlackout" };
            return _sharedBlackoutMat;
        }

        private static void ApplyVortexMpb(Renderer r, Color c1, Color c2, float rotSpeed, float riseSpeed, float alpha)
        {
            if (r == null) return;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            _mpb.Clear();
            _mpb.SetColor(BaseColorId, c1);
            _mpb.SetColor(SecondaryColorId, c2);
            _mpb.SetVector(ScrollSpeedId, new Vector4(rotSpeed, riseSpeed, 0f, 0f));
            _mpb.SetFloat(AlphaFadeId, alpha);
            r.SetPropertyBlock(_mpb);
        }
    }

    /// <summary>Esfera negra de Umbra (LMB): voa, explode e cria o campo de escuridão total no local do impacto.</summary>
    public sealed class UmbraBlackoutOrbProjectile : MonoBehaviour
    {
        private CombatantIdentity _owner;
        private PlayerRef _ownerRef;
        private bool _isOwnerAuth;
        private bool _detonated;
        private float _life = 3.2f;

        public void Initialize(CombatantIdentity owner, PlayerRef ownerRef, bool isOwnerAuth)
        {
            _owner = owner;
            _ownerRef = ownerRef;
            _isOwnerAuth = isOwnerAuth;
        }

        private void Update()
        {
            if (_detonated) return;
            _life -= Time.deltaTime;
            if (_life <= 0f) Detonate(transform.position);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (_detonated || other == null) return;
            CombatantIdentity cid = other.GetComponentInParent<CombatantIdentity>();
            if (cid != null && cid == _owner) return;
            if (other.isTrigger && cid == null) return;
            Detonate(transform.position);
        }

        private void Detonate(Vector3 pos)
        {
            if (_detonated) return;
            _detonated = true;

            ResolvedElementProfile umbraProf = ElementalFusionResolver.GetBaseProfile(MagicElement.Umbra);
            SpellAudioLibrary.PlayImpact(umbraProf, pos);
            ArcaneCombatUtils.SpawnBurst(pos, 4.5f, new Color(0.14f, 0.02f, 0.26f), null);
            // Umbra quebra CARCER de Gravis!
            QuadraCarcerBehaviour.NotifyHitNearPosition(pos, 5.0f, _owner, MagicElement.Umbra, umbraProf, 22f, null);

            // Dano sombrio inicial na explosão
            if (_isOwnerAuth)
            {
                Collider[] hits = Physics.OverlapSphere(pos, 5.0f, ~0, QueryTriggerInteraction.Collide);
                HashSet<int> hitIds = new HashSet<int>();
                for (int i = 0; i < hits.Length; i++)
                {
                    CombatantIdentity target = hits[i] != null ? hits[i].GetComponentInParent<CombatantIdentity>() : null;
                    if (target == null || target == _owner || !hitIds.Add(target.gameObject.GetHashCode())) continue;

                    NetworkCombatant nc = target.GetComponent<NetworkCombatant>();
                    if (nc != null && nc.Object != null && nc.Object.IsValid && !nc.HasStateAuthority)
                        nc.RPC_TakeDamage(22f, _ownerRef, target.transform.position + Vector3.up);
                    else
                    {
                        HealthComponent hp = target.GetComponent<HealthComponent>();
                        if (hp != null && !hp.IsDead)
                            hp.TakeDamage(new DamageContext(_owner != null ? _owner.PlayerId : "UmbraOrb",
                                _owner != null ? _owner.TeamId : TeamId.None, 22f, pos, "UmbraBlackoutOrb"));
                    }
                }
            }

            // Cria o campo de escuridão total (9.5m de raio por 6.5s!)
            GameObject dome = new GameObject("UmbraBlackoutField");
            dome.transform.position = pos;
            var field = dome.AddComponent<UmbraBlackoutZoneField>();
            field.Initialize(radius: 9.5f, duration: 6.5f);

            Destroy(gameObject);
        }
    }

    /// <summary>
    /// Domo de Escuridão Absoluta de Umbra (9.5m por 6.5s):
    /// - Esfera negra impenetrável por fora e 100% preta por dentro (shader Cull Off).
    /// - Aplica cegueira total contínua em qualquer jogador dentro do campo até sair ou acabar o efeito (ou ser cortado por Lux!).
    /// </summary>
    public sealed class UmbraBlackoutZoneField : MonoBehaviour
    {
        private static readonly int OpacityId = Shader.PropertyToID("_Opacity");
        private float _radius = 9.5f;
        private float _duration = 6.5f;
        private float _elapsed;
        private Transform _domeVisual;
        private MeshRenderer _domeMr;
        private MaterialPropertyBlock _mpb;
        private float _blindTickTimer;

        public void Initialize(float radius, float duration)
        {
            _radius = Mathf.Clamp(radius, 4.0f, 14.0f);
            _duration = Mathf.Clamp(duration, 2.0f, 12.0f);

            // Collider trigger para poder ser dissipado por feixe de Lux!
            SphereCollider sc = gameObject.AddComponent<SphereCollider>();
            sc.isTrigger = true;
            sc.radius = _radius;

            GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = "BlackoutDomeMesh";
            Destroy(sphere.GetComponent<Collider>());
            sphere.transform.SetParent(transform, false);
            sphere.transform.localScale = Vector3.one * 0.5f;
            _domeVisual = sphere.transform;

            _domeMr = sphere.GetComponent<MeshRenderer>();
            _domeMr.sharedMaterial = ElementalPrimaryAttackController.GetSharedBlackoutMat();
            _domeMr.shadowCastingMode = ShadowCastingMode.Off;
            _domeMr.receiveShadows = false;
            _mpb = new MaterialPropertyBlock();

            // Névoa negra rodopiando na borda do campo
            GameObject mist = new GameObject("BlackoutDarkMist");
            mist.SetActive(false);
            mist.transform.SetParent(transform, false);
            ParticleSystem ps = mist.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = 2.0f;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.0f, 1.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(2.2f, 4.2f);
            main.startColor = new Color(0.03f, 0.01f, 0.06f, 0.92f);
            main.maxParticles = 45;
            var em = ps.emission;
            em.rateOverTime = 24f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = _radius * 0.85f;
            ParticleSystemRenderer psr = mist.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = SpellElementFlyweight.GetSharedSmokeMaterial();
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            mist.SetActive(true);
            ps.Play(true);
        }

        private void Update()
        {
            _elapsed += Time.deltaTime;
            if (_elapsed >= _duration)
            {
                Destroy(gameObject);
                return;
            }

            // Expande rapidamente nos primeiros 0.25s e dissolve suavemente no último 1.0s
            float expand = Mathf.SmoothStep(0.15f, 1.0f, Mathf.Clamp01(_elapsed / 0.25f));
            float fade = _elapsed > _duration - 1.0f ? Mathf.Clamp01((_duration - _elapsed) / 1.0f) : 1.0f;
            if (_domeVisual != null)
                _domeVisual.localScale = Vector3.one * (_radius * 2.0f * expand);

            if (_domeMr != null)
            {
                _mpb.Clear();
                _mpb.SetFloat(OpacityId, 0.985f * fade);
                _domeMr.SetPropertyBlock(_mpb);
            }

            // Qualquer jogador dentro do campo fica com a visão completamente bloqueada pela escuridão!
            _blindTickTimer -= Time.deltaTime;
            if (_blindTickTimer <= 0f)
            {
                _blindTickTimer = 0.20f;
                float rSq = _radius * _radius;
                for (int i = 0; i < NetworkMagePlayer.AllPlayers.Count; i++)
                {
                    NetworkMagePlayer p = NetworkMagePlayer.AllPlayers[i];
                    if (p == null || !p.gameObject.activeInHierarchy) continue;
                    if ((p.transform.position + Vector3.up - transform.position).sqrMagnitude <= rSq)
                        p.RequestApplyBlind(0.45f);
                }
            }
        }
    }

    /// <summary>Driver de impacto para rochas, armadilhas ou objetos físicos arremessados pela Telecinese de Gravis.</summary>
    public sealed class GravisThrownObjectDriver : MonoBehaviour
    {
        private CombatantIdentity _owner;
        private PlayerRef _ownerRef;
        private float _damage = 28f;
        private float _radius = 3.2f;
        private bool _isOwnerAuth;
        private bool _impacted;
        private float _life = 4.2f;

        public void Launch(CombatantIdentity owner, PlayerRef ownerRef, float damage, float radius, bool isOwnerAuth)
        {
            _owner = owner;
            _ownerRef = ownerRef;
            _damage = damage;
            _radius = radius;
            _isOwnerAuth = isOwnerAuth;
            _impacted = false;
            _life = 4.2f;
        }

        private void Update()
        {
            if (_impacted) return;
            _life -= Time.deltaTime;
            if (_life <= 0f) Explode(transform.position);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (_impacted || other == null) return;
            CombatantIdentity cid = other.GetComponentInParent<CombatantIdentity>();
            if (cid != null && cid == _owner) return;
            if (other.isTrigger && cid == null) return;
            Explode(transform.position);
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (_impacted || collision == null || collision.collider == null) return;
            CombatantIdentity cid = collision.collider.GetComponentInParent<CombatantIdentity>();
            if (cid != null && cid == _owner) return;
            Explode(transform.position);
        }

        private void Explode(Vector3 pos)
        {
            if (_impacted) return;
            _impacted = true;

            ResolvedElementProfile gravProf = ElementalFusionResolver.GetBaseProfile(MagicElement.Gravis);
            SpellAudioLibrary.PlayImpact(gravProf, pos);
            AnimeImpactFX.SpawnFiveLayerExplosion(gravProf, pos, scale: 1.05f, isHeavyOrFusion: true);
            // Gravis quebra CARCER de Lux!
            QuadraCarcerBehaviour.NotifyHitNearPosition(pos, _radius + 1.2f, _owner, MagicElement.Gravis, gravProf, _damage, null);

            if (_isOwnerAuth)
            {
                Collider[] hits = Physics.OverlapSphere(pos, _radius, ~0, QueryTriggerInteraction.Collide);
                HashSet<int> hitIds = new HashSet<int>();
                for (int i = 0; i < hits.Length; i++)
                {
                    CombatantIdentity target = hits[i] != null ? hits[i].GetComponentInParent<CombatantIdentity>() : null;
                    if (target == null || target == _owner || !hitIds.Add(target.gameObject.GetHashCode())) continue;

                    NetworkCombatant nc = target.GetComponent<NetworkCombatant>();
                    if (nc != null && nc.Object != null && nc.Object.IsValid && !nc.HasStateAuthority)
                        nc.RPC_TakeDamage(_damage, _ownerRef, target.transform.position + Vector3.up);
                    else
                    {
                        HealthComponent hp = target.GetComponent<HealthComponent>();
                        if (hp != null && !hp.IsDead)
                            hp.TakeDamage(new DamageContext(_owner != null ? _owner.PlayerId : "GravisThrow",
                                _owner != null ? _owner.TeamId : TeamId.None, _damage, pos, "GravisTelekinesis"));
                    }

                    Vector3 knock = (target.transform.position - pos).normalized * 12f + Vector3.up * 5f;
                    NetworkMagePlayer tm = target.GetComponent<NetworkMagePlayer>();
                    if (tm != null) tm.RequestApplyExternalPull(knock);
                }

                if (VoxelWorldManager.Instance != null)
                    VoxelWorldManager.Instance.ExplodeRadius(pos, 2.1f, 0.35f);
            }

            Destroy(gameObject);
        }
    }
}
