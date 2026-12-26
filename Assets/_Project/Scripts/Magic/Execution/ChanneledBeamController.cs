using System.Collections.Generic;
using Fusion;
using MagicWorld.ArcaneLanguage;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Magic.Audio;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Visuals;
using MagicWorld.Networking;
using MagicWorld.VoxelWorld;
using MagicWorld.World;
using UnityEngine;

namespace MagicWorld.Magic.Execution
{
    /// <summary>
    /// Controlador unificado de Feixes Contínuos Canalizados (Flux) sincronizado em GameMode.Shared:
    /// - Visual em 2 camadas Flyweight (CoreBeam HDR + OuterBeam elemental pulsante) via MaterialPropertyBlock.
    /// - Acompanha mira e origem em tempo real + lentidão de ~30% no conjurador enquanto canaliza.
    /// - 7 Identidades Elementais: Lux (aquecimento até 2.2x), Ignis (rastro de fogo + sulco voxel),
    ///   Aqua (jato de knockback contínuo), Gravis (raio trator + reduz pulo), Umbra (vínculo curvo drenando HP/MP),
    ///   Terra (broca sísmica 18m + 2x dano em barreiras) e Ventus (corredor de vendaval desviando projéteis).
    /// - 6 Trajetórias: Vor (reto), Reverbero (até 3 ricochetes), Spargo (tridente 3 feixes ±14°),
    ///   Fulgur (zigue-zague + chain até 2 alvos em 8m), Sequor (curva Bézier) e Helix (dupla hélice).
    /// - Integração com SpellTrap (detona ao varrer), SpellClashSystem (Flux x Flux) e PlayerParryController (Veto/Q espelha o feixe).
    /// </summary>
    public sealed class ChanneledBeamController : MonoBehaviour
    {
        public const int MaxReverberoBounces = 3;
        public const float TickInterval = 0.18f;

        private sealed class BeamPairVisual
        {
            public LineRenderer core;
            public LineRenderer outer;
        }

        private SpellBlueprint _blueprint;
        private MagicCircleData _circle;
        private ResolvedElementProfile _profile;
        private CombatantIdentity _owner;
        private NetworkMagePlayer _ownerMage;
        private NetworkCombatant _ownerCombatant;
        private ModularSpellExecutor _executor;
        private SpellBlueprint _onHitPayload;

        private Vector3 _origin;
        private Vector3 _smoothDir;
        private float _duration;
        private float _elapsed;
        private float _tickTimer;
        private float _firePatchTimer;
        private float _maxRange;
        private bool _isOwnerAuthority;
        private bool _payloadFired;
        private bool _hasDetonated;
        private Vector3 _lastImpactTipPos;

        // Lux: aquecimento progressivo até 2.2x no mesmo alvo
        private CombatantIdentity _luxLockedTarget;
        private float _luxHeatBonus;

        // Umbra: vínculo sombrio grudado no alvo
        private CombatantIdentity _umbraTetherTarget;

        private readonly List<BeamPairVisual> _beams = new List<BeamPairVisual>();
        private LineRenderer _helixA;
        private LineRenderer _helixB;
        private LineRenderer _chainLine;
        private BeamPairVisual _geyserBeam;
        private Transform _geyserBaseRing;
        private Transform _impactTipRoot;
        private SpellLoopAudioHandle _loopAudio;
        private ActiveFluxBeamRecord _clashRecord;
        private readonly HashSet<int> _subterTickHitIds = new HashSet<int>();
        private readonly Collider[] _coneBuffer = new Collider[32];

        // Visuais e estado físico dedicados por Elemento (acabando com "tudo é laser"!)
        private Transform _coneVisualRoot;
        private ParticleSystem _coneParticles;
        private ParticleSystem _fluidSprayParticles;
        private GameObject _fusionLensingSphere;
        private float _fusionRingTimer;
        private float _seismicSpikeTimer;
        private Rigidbody _telekinesisBlock;
        private bool _telekinesisLaunched;
        private TripleFluxBeamBehaviour _tripleFlux;

        public int ActiveBeamCount => _beams.Count;
        public int CurrentReflectCount { get; private set; }
        public int FirePatchesSpawned { get; private set; }
        public int TerrainCarvesCount { get; private set; }
        public int TrapsTriggeredCount { get; private set; }
        public int SubterVertexCount { get; private set; }
        public int SeismicSpikesSpawned { get; private set; }
        public int VentusSelfBoostCount { get; private set; }
        public bool HasConeVisual => _coneVisualRoot != null;
        public bool HasTelekinesisBlock => _telekinesisBlock != null;
        public bool TelekinesisBlockLaunched => _telekinesisLaunched;
        public string ActiveFluxPhysicalMode { get; private set; } = "Beam";
        public bool HasActiveGeyser => _geyserBeam != null && _geyserBeam.core != null && _geyserBeam.core.enabled;
        public Vector3 GeyserBasePosition { get; private set; }
        public MagicElement Element => _circle != null ? _circle.element : MagicElement.None;
        public SpellTrajectory Trajectory => _circle != null ? _circle.trajectory : SpellTrajectory.Vor;

        public static void InterruptForOwner(CombatantIdentity owner)
        {
            if (owner == null) return;
            ChanneledBeamController[] active = FindObjectsByType<ChanneledBeamController>();
            for (int i = 0; i < active.Length; i++)
            {
                if (active[i] != null && active[i]._owner == owner)
                    Destroy(active[i].gameObject);
            }
        }

        public void Initialize(
            SpellBlueprint bp,
            MagicCircleData circle,
            ResolvedElementProfile profile,
            CombatantIdentity owner,
            ModularSpellExecutor executor,
            Vector3 origin,
            Vector3 initialDir,
            SpellBlueprint onHitPayload = null)
        {
            _blueprint = bp;
            _circle = circle;
            _profile = profile;
            _owner = owner;
            _executor = executor;
            _onHitPayload = onHitPayload;
            _origin = origin;
            _smoothDir = initialDir.sqrMagnitude > 0.001f ? initialDir.normalized : Vector3.forward;

            if (_owner != null)
            {
                _ownerMage = _owner.GetComponent<NetworkMagePlayer>();
                _ownerCombatant = _owner.GetComponent<NetworkCombatant>();
            }

            _isOwnerAuthority = CheckIsOwnerAuthority(owner);
            _duration = ModularSpellExecutor.ComputeFluxDuration(bp, profile);
            _maxRange = _circle.element == MagicElement.Terra ? 18.0f : 34.0f;
            _tickTimer = 0.05f;

            bool useCreativeFluxEngine = _circle.trajectory != SpellTrajectory.Reverbero;
            FluxTripleSpec fluxSpec = useCreativeFluxEngine
                ? FluxTripleRegistry.ResolveForAnyFlux(_profile, _circle.element)
                : null;
            bool isTripleFlux = fluxSpec != null && fluxSpec.CircleTier >= 3;

            _clashRecord = new ActiveFluxBeamRecord
            {
                BeamId = gameObject.GetHashCode(),
                Owner = _owner,
                PowerLevel = isTripleFlux ? 9 : SpellClashSystem.ComputePowerLevel(bp),
                Origin = _origin,
                Direction = _smoothDir,
                MaxRange = fluxSpec != null ? fluxSpec.Range : _maxRange,
                BeamColor = _profile != null ? _profile.PrimaryColor : Color.cyan
            };
            SpellClashSystem.RegisterFluxBeam(_clashRecord);

            if (fluxSpec != null)
            {
                _maxRange = fluxSpec.Range;
                _tripleFlux = gameObject.AddComponent<TripleFluxBeamBehaviour>();
                _tripleFlux.Initialize(fluxSpec, _profile, _owner, _ownerMage, _executor, _clashRecord, _onHitPayload, _isOwnerAuthority, _duration, _origin, _smoothDir);
                ActiveFluxPhysicalMode = $"Flux_{fluxSpec.Form}_{fluxSpec.FluxName}";
                _loopAudio = SpellAudioLibrary.AttachFluxLoop(gameObject, _profile, isTripleFlux ? 0.90f : 0.68f);
                SpellCameraFeedback.NotifyFluxChannel(_owner, _duration, _profile != null && (_profile.IsFusion || isTripleFlux));
            }
            else
            {
                BuildBeamVisuals();
                _loopAudio = SpellAudioLibrary.AttachFluxLoop(gameObject, _profile, 0.65f);
                SpellCameraFeedback.NotifyFluxChannel(_owner, _duration, _profile != null && _profile.IsFusion);
            }

            // Executa um frame imediato para já atualizar geometria no frame 0
            StepChannelFrame(0.016f, allowTick: true);
        }

        private void OnDestroy()
        {
            if (_tripleFlux != null)
            {
                _tripleFlux.ReleaseAnchor();
            }
            if (_fusionLensingSphere != null)
            {
                EnvironmentalReactionHub.ReturnLensing(_fusionLensingSphere);
                _fusionLensingSphere = null;
            }
            if (_telekinesisBlock != null && !_telekinesisLaunched)
            {
                LaunchTelekinesisBlock();
            }
            if (_clashRecord != null) SpellClashSystem.UnregisterFluxBeam(_clashRecord);
            if (_loopAudio != null) _loopAudio.FadeOutAndStop(0.14f);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _elapsed += dt;
            if (_elapsed >= _duration)
            {
                if (!_hasDetonated)
                {
                    _hasDetonated = true;
                    Vector3 tipPos = _lastImpactTipPos.sqrMagnitude > 0.001f ? _lastImpactTipPos : (_origin + _smoothDir * 6f);
                    if (_tripleFlux != null)
                    {
                        _tripleFlux.OnChannelComplete(tipPos);
                    }
                    else
                    {
                        ElementalEndExplosionVfx.Spawn(_profile, tipPos, baseScale: 0.95f);
                        SpellAudioLibrary.PlayImpact(_profile, tipPos);
                    }
                }
                Destroy(gameObject);
                return;
            }

            // Redução de 20% na velocidade de movimento e voo enquanto canaliza qualquer FLUX (jogador continua livre para andar e voar!)
            if (_isOwnerAuthority && _ownerMage != null && _circle.location == CastLocation.Locus)
            {
                _ownerMage.RequestApplyControlDebuff(slowMoveMult: 0.80f, slowJumpMult: 1.0f, slowDuration: 0.25f);
            }

            _tickTimer -= dt;
            bool doTick = _tickTimer <= 0f;
            if (doTick) _tickTimer = TickInterval;

            StepChannelFrame(dt, doTick);
        }

        private void StepChannelFrame(float dt, bool allowTick)
        {
            // Atualiza origem e mira em tempo real (usando ActiveStaffTip + GetCrosshairAim para 1ª e 3ª pessoa!)
            if (_ownerMage != null && _circle.location == CastLocation.Locus)
            {
                Vector3 targetDir;
                if (_ownerMage.PlayerCamera != null && _ownerMage.PlayerCamera.enabled)
                {
                    _ownerMage.GetCrosshairAim(out Vector3 staffOrigin, out Vector3 aimShootDir, out _, _maxRange);
                    targetDir = aimShootDir;
                    _origin = staffOrigin + _smoothDir * 0.16f;
                }
                else
                {
                    targetDir = Quaternion.Euler(_ownerMage.NetworkPitch, _ownerMage.NetworkYaw, 0f) * Vector3.forward;
                    Transform staffTip = _ownerMage.ActiveStaffTip;
                    _origin = staffTip != null
                        ? staffTip.position + _smoothDir * 0.22f
                        : _owner.transform.position + Vector3.up * 1.45f + _smoothDir * 0.8f;
                }
                _smoothDir = Vector3.Slerp(_smoothDir, targetDir.normalized, Mathf.Clamp01(dt * 18f)).normalized;
            }

            float widthFade = 1f;
            if (_elapsed < 0.14f) widthFade = Mathf.Lerp(0.4f, 1.25f, _elapsed / 0.14f);
            else if (_elapsed > _duration - 0.25f) widthFade = Mathf.Clamp01((_duration - _elapsed) / 0.25f);
            float pulse = (1.0f + Mathf.Sin(Time.time * 26f) * 0.12f) * widthFade;

            if (_tripleFlux != null)
            {
                Vector3 tipEnd = _tripleFlux.StepFrame(_origin, _smoothDir, dt, _elapsed, widthFade, allowTick);
                _lastImpactTipPos = tipEnd;
                return;
            }

            CurrentReflectCount = 0;

            // ==================== 21 FUSÕES DUPLAS NO FLUX (CONCORDÂNCIA FÍSICA REAL) ====================
            if (_profile != null && _profile.IsFusion && _circle.trajectory != SpellTrajectory.Reverbero)
            {
                if (TryEvaluateDoubleFusionFlux(dt, pulse, widthFade, allowTick))
                    return;
            }

            // ==================== 7 IDENTIDADES FÍSICAS SOLO NO FLUX ====================
            // 1. IGNIS (sem Reverbero): Lança-Chamas orgânico em partículas World Space + incendeia o mapa!
            if (_circle.element == MagicElement.Ignis && _circle.trajectory != SpellTrajectory.Reverbero && (_profile == null || !_profile.ChainLightning))
            {
                ActiveFluxPhysicalMode = "IgnisFlamethrower";
                EvaluateIgnisFlamethrower(pulse, widthFade, allowTick);
                return;
            }

            // 2. AQUA (sem Reverbero): Jato d'Água em arco parabólico com gravidade real + encharca/solidifica lava!
            if (_circle.element == MagicElement.Aqua && _circle.trajectory != SpellTrajectory.Reverbero && (_profile == null || !_profile.ChainLightning))
            {
                ActiveFluxPhysicalMode = "AquaParabolicStream";
                EvaluateAquaParabolicStream(_beams[0], pulse, allowTick);
                return;
            }

            // 3. TERRA (sem Reverbero): Trilha Sísmica correndo pelo relevo + espinhos de pedra reais!
            if (_circle.element == MagicElement.Terra && _circle.trajectory != SpellTrajectory.Reverbero)
            {
                ActiveFluxPhysicalMode = "TerraSeismicTrail";
                EvaluateTerraSeismicTrail(_beams[0], pulse, widthFade, allowTick);
                return;
            }

            // 4. VENTUS (sem Reverbero/ChainLightning): Vendaval largo + Propulsor de voo ao mirar para o chão!
            if (_circle.element == MagicElement.Ventus && _circle.trajectory != SpellTrajectory.Reverbero && (_profile == null || !_profile.ChainLightning))
            {
                ActiveFluxPhysicalMode = "VentusGustJet";
                EvaluateVentusGustJet(pulse, widthFade, allowTick);
                return;
            }

            // 5. GRAVIS: Raio Trator + Telecinese (arranca e levita um bloco do mapa e arremessa ao soltar!)
            if (_circle.element == MagicElement.Gravis)
            {
                ActiveFluxPhysicalMode = "GravisTelekinesis";
                EvaluateGravisTelekinesis(_beams[0], dt, pulse, allowTick);
                return;
            }

            // 6. UMBRA: Vínculo Sombrio curvo (drena HP/MP + cega)
            if (_circle.element == MagicElement.Umbra && TryUpdateUmbraTether(_beams[0], pulse, allowTick))
            {
                ActiveFluxPhysicalMode = "UmbraTether";
                return;
            }

            // 7. LUX (e Fusões de Raio/Spargo/Reverbero): Laser concentrado / Prisma / Ricochete / Fulgur!
            ActiveFluxPhysicalMode = _profile != null && _profile.ChainLightning ? "FulgurChain" : "LuxLaser";

            // Spargo (Feixe Prisma): 3 feixes simultâneos em leque (-14°, 0°, +14°)
            if (_circle.trajectory == SpellTrajectory.Spargo && _beams.Count >= 3)
            {
                float[] angles = { -14f, 0f, 14f };
                Vector3 lastTip = _origin + _smoothDir * _maxRange;
                for (int i = 0; i < 3; i++)
                {
                    Vector3 bDir = Quaternion.AngleAxis(angles[i], Vector3.up) * _smoothDir;
                    Vector3 end = EvaluateSingleRayBeam(_beams[i], _origin, bDir, pulse * (i == 1 ? 0.9f : 0.72f), allowTick, dmgMult: 0.48f, checkClash: i == 1);
                    if (i == 1) lastTip = end;
                }
                UpdateImpactTip(lastTip);
                return;
            }

            // Sequor: Feixe Curvo (Bézier quadrática dobrando até o inimigo mais próximo no cone)
            if (_circle.trajectory == SpellTrajectory.Sequor && TryUpdateSequorCurvedBeam(_beams[0], pulse, allowTick))
                return;

            // Reverbero: Laser Ricochete (até 3 reflexões via Vector3.Reflect)
            if (_circle.trajectory == SpellTrajectory.Reverbero)
            {
                Vector3 finalEnd = EvaluateReverberoBeam(_beams[0], _origin, _smoothDir, pulse, allowTick);
                UpdateImpactTip(finalEnd);
                return;
            }

            // Fulgur (Fusão Ventus+Lux): Corrente Elétrica em zigue-zague + Chain para até 2 alvos próximos (8m)
            if (_profile != null && _profile.ChainLightning)
            {
                Vector3 end = EvaluateFulgurChainBeam(_beams[0], _origin, _smoothDir, pulse, allowTick);
                UpdateImpactTip(end);
                return;
            }

            // Vor / Redeo (e demais): feixe direto
            Vector3 tip = EvaluateSingleRayBeam(_beams[0], _origin, _smoothDir, pulse, allowTick, dmgMult: 1.0f, checkClash: true);
            UpdateImpactTip(tip);
        }

        // ==================== IMPLEMENTAÇÃO DAS NOVAS FÍSICAS ELEMENTAIS DO FLUX ====================

        private void HideStandardBeamLines()
        {
            for (int i = 0; i < _beams.Count; i++)
            {
                if (_beams[i].core != null) _beams[i].core.enabled = false;
                if (_beams[i].outer != null) _beams[i].outer.enabled = false;
            }
        }

        private bool TryEvaluateDoubleFusionFlux(float dt, float pulse, float widthFade, bool allowTick)
        {
            ElementalFusion f = _profile.Fusion;
            switch (f)
            {
                // ---- LANÇA-CHAMAS, SOPROS E CONES ORGÂNICOS EM WORLD SPACE (ZERO LASER RETO!) ----
                case ElementalFusion.Vulcan:   // Lança-Magma vulcânico
                case ElementalFusion.Inferna:  // Lança-Chamas supersônico longo
                case ElementalFusion.Cineris:  // Lança-Chamas negro (drena MP)
                case ElementalFusion.Stella:   // Fluxo solar gravitacional (com lente!)
                case ElementalFusion.Nebula:   // Jato denso de vapor escaldante
                case ElementalFusion.Glacies:  // Sopro congelante (crio-lança)
                case ElementalFusion.Arena:    // Jato abrasivo de areia
                {
                    ActiveFluxPhysicalMode = $"FusionStream_{f}";
                    FluxParticleKind kind = f == ElementalFusion.Glacies ? FluxParticleKind.Ice
                        : (f == ElementalFusion.Nebula || f == ElementalFusion.Arena ? FluxParticleKind.Smoke : FluxParticleKind.Fire);
                    float range = f == ElementalFusion.Inferna ? 21.0f : (f == ElementalFusion.Vulcan ? 14.5f : 17.0f);
                    float halfAngle = _circle.trajectory == SpellTrajectory.Spargo ? 26f : 18f;
                    EvaluateOrganicBreathStream(kind, range, halfAngle, widthFade, allowTick,
                        pullInward: f == ElementalFusion.Stella,
                        pushOutward: f == ElementalFusion.Inferna || f == ElementalFusion.Nebula || f == ElementalFusion.Arena,
                        hasLensing: f == ElementalFusion.Stella);
                    return true;
                }

                // ---- JORROS FLUIDOS PARABÓLICOS COM GOTAS (Lama / Veneno / Abissal) ----
                case ElementalFusion.Lutum:
                case ElementalFusion.Venenum:
                case ElementalFusion.Abyssus:
                {
                    ActiveFluxPhysicalMode = $"FusionFluid_{f}";
                    EvaluateAquaParabolicStream(_beams[0], pulse, allowTick);
                    return true;
                }

                // ---- TRILHA SÍSMICA / ESTACAS (Obsidiana / Sismo) ----
                case ElementalFusion.Obside:
                case ElementalFusion.Seismos:
                {
                    ActiveFluxPhysicalMode = $"FusionSeismic_{f}";
                    EvaluateTerraSeismicTrail(_beams[0], pulse, widthFade, allowTick);
                    return true;
                }

                // ---- CORREDORES DE VENTO / VÓRTICE / VÁCUO (Anéis avançando reto na mira!) ----
                case ElementalFusion.Vortex:
                case ElementalFusion.Vacuus:
                {
                    ActiveFluxPhysicalMode = $"FusionWind_{f}";
                    EvaluateOrganicBreathStream(
                        f == ElementalFusion.Vacuus ? FluxParticleKind.Dark : FluxParticleKind.Wind,
                        range: 20.0f, halfAngle: 20f, widthFade, allowTick,
                        pullInward: true, pushOutward: false, hasLensing: f == ElementalFusion.Vortex);
                    _fusionRingTimer -= dt;
                    if (_fusionRingTimer <= 0f)
                    {
                        _fusionRingTimer = 0.24f;
                        AnimeImpactFX.SpawnFlightMachRing(_origin + _smoothDir * 2.2f, _smoothDir, _profile.PrimaryColor * 2.0f, 1.35f);
                    }
                    return true;
                }

                // ---- FEIXES RETOS ENERGÉTICOS & CORTANTES (Prisma / Solis / Crysta / Fulgur / Eclipsa / Quasar / Nihil) ----
                case ElementalFusion.Prisma: // Tridente prismático reto (-10°, 0°, +10°)
                {
                    ActiveFluxPhysicalMode = "FusionPrismTrident";
                    float[] angles = { -10f, 0f, 10f };
                    Vector3 lastTip = _origin + _smoothDir * _maxRange;
                    int beamCount = Mathf.Min(3, _beams.Count);
                    for (int i = 0; i < beamCount; i++)
                    {
                        Vector3 bDir = Quaternion.AngleAxis(angles[i], Vector3.up) * _smoothDir;
                        Vector3 end = EvaluateSingleRayBeam(_beams[i], _origin, bDir, pulse * (i == 1 ? 0.95f : 0.72f), allowTick, dmgMult: 0.52f, checkClash: i == 1);
                        if (i == 1) lastTip = end;
                    }
                    UpdateImpactTip(lastTip);
                    return true;
                }

                case ElementalFusion.Crysta: // Feixe cristalino reto que brota estacas de cristal onde toca o chão!
                {
                    ActiveFluxPhysicalMode = "FusionCrystaBeam";
                    Vector3 tip = EvaluateSingleRayBeam(_beams[0], _origin, _smoothDir, pulse, allowTick, dmgMult: 1.0f, checkClash: true);
                    UpdateImpactTip(tip);
                    _seismicSpikeTimer -= dt;
                    if (_seismicSpikeTimer <= 0f && Vector3.Distance(_origin, tip) < _maxRange - 0.5f)
                    {
                        _seismicSpikeTimer = 0.28f;
                        SpawnSeismicGroundSpike(tip);
                    }
                    return true;
                }

                case ElementalFusion.Solis:   // Feixe de plasma solar reto + faíscas ígneas em World Space
                case ElementalFusion.Eclipsa: // Feixe de eclipse reto (anula projéteis/armadilhas)
                case ElementalFusion.Quasar:  // Feixe pulsar reto com anéis rítmicos avançando
                case ElementalFusion.Nihil:   // Feixe buraco negro com lente gravitacional viva na ponta
                {
                    ActiveFluxPhysicalMode = $"FusionBeam_{f}";
                    Vector3 tip = EvaluateSingleRayBeam(_beams[0], _origin, _smoothDir, pulse * 1.15f, allowTick, dmgMult: 1.05f, checkClash: true);
                    UpdateImpactTip(tip);

                    if (f == ElementalFusion.Quasar || f == ElementalFusion.Solis)
                    {
                        _fusionRingTimer -= dt;
                        if (_fusionRingTimer <= 0f)
                        {
                            _fusionRingTimer = f == ElementalFusion.Quasar ? 0.28f : 0.36f;
                            AnimeImpactFX.SpawnFlightMachRing(_origin + _smoothDir * 2.5f, _smoothDir, _profile.PrimaryColor * 2.2f, 1.15f);
                        }
                    }

                    if (f == ElementalFusion.Nihil)
                    {
                        EnsureFusionLensing(tip, 5.2f);
                    }
                    return true;
                }

                case ElementalFusion.Fulgur:
                {
                    ActiveFluxPhysicalMode = "FulgurChain";
                    Vector3 end = EvaluateFulgurChainBeam(_beams[0], _origin, _smoothDir, pulse, allowTick);
                    UpdateImpactTip(end);
                    return true;
                }
            }

            return false;
        }

        private void EnsureFusionLensing(Vector3 tipPos, float scale)
        {
            if (_fusionLensingSphere == null)
            {
                _fusionLensingSphere = EnvironmentalReactionHub.SpawnLensingDistortion(
                    null, tipPos, scale: scale,
                    ringHdrColor: (_profile != null ? _profile.PrimaryColor : Color.magenta) * 2.5f,
                    strength: 0.11f, swirlSpeed: 4.8f, duration: 0f);
            }
            if (_fusionLensingSphere != null)
            {
                _fusionLensingSphere.transform.position = tipPos;
            }
        }

        private void EnsureOrganicParticleStream(FluxParticleKind kind, bool isWide)
        {
            if (_coneVisualRoot != null) return;
            HideStandardBeamLines();

            GameObject root = new GameObject($"FluxOrganicStream_{kind}");
            root.transform.SetParent(transform, false);
            _coneVisualRoot = root.transform;

            // 100% Partículas orgânicas em World Space (ZERO cone branco sólido, ZERO clonagem de material!)
            GameObject psGo = new GameObject("FluxOrganicParticles");
            psGo.SetActive(false);
            psGo.transform.SetParent(_coneVisualRoot, false);
            _coneParticles = psGo.AddComponent<ParticleSystem>();

            Color c1 = _profile != null ? _profile.PrimaryColor : new Color(1f, 0.42f, 0.10f, 1f);
            Color cStart = kind == FluxParticleKind.Fire ? Color.Lerp(c1, new Color(1f, 0.92f, 0.45f), 0.42f) : c1;
            Color cEnd = kind == FluxParticleKind.Fire ? new Color(c1.r * 0.45f, c1.g * 0.18f, c1.b * 0.12f, 0f) : new Color(c1.r, c1.g, c1.b, 0f);

            var main = _coneParticles.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = 2.0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(18f, 26f);
            main.startSize = new ParticleSystem.MinMaxCurve(kind == FluxParticleKind.Smoke ? 0.95f : 0.62f, kind == FluxParticleKind.Smoke ? 2.1f : 1.45f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = kind == FluxParticleKind.Fire ? (_profile != null && _profile.CreatesMagma ? 0.35f : -0.18f) : 0f;
            main.startColor = cStart;
            main.maxParticles = 140;

            var em = _coneParticles.emission;
            em.rateOverTime = kind == FluxParticleKind.Fire || kind == FluxParticleKind.Smoke ? 95f : 75f;

            var shMod = _coneParticles.shape;
            shMod.shapeType = ParticleSystemShapeType.Cone;
            shMod.angle = isWide ? 18f : 11.5f;
            shMod.radius = 0.22f;

            var szLife = _coneParticles.sizeOverLifetime;
            szLife.enabled = true;
            szLife.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.42f), new Keyframe(0.5f, 1.35f), new Keyframe(1f, 2.2f)));

            var colLife = _coneParticles.colorOverLifetime;
            colLife.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(cStart, 0f), new GradientColorKey(c1, 0.45f), new GradientColorKey(cEnd, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.90f, 0.14f), new GradientAlphaKey(0f, 1f) });
            colLife.color = grad;

            ParticleSystemRenderer psr = psGo.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                Material mat = kind == FluxParticleKind.Fire
                    ? SpellElementFlyweight.GetSharedFireMaterial()
                    : (kind == FluxParticleKind.Smoke || kind == FluxParticleKind.Dark
                        ? SpellElementFlyweight.GetSharedSmokeMaterial()
                        : SpellElementFlyweight.GetSharedParticlesMaterial(additive: kind != FluxParticleKind.Ice));
                psr.sharedMaterial = mat;
                psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }

            psGo.SetActive(true);
            _coneParticles.Play(true);

            // Pluma secundária de fumaça suave em lança-chamas (realismo de fogo!)
            if (kind == FluxParticleKind.Fire)
            {
                GameObject smokeGo = new GameObject("FluxFireSmokePlume");
                smokeGo.SetActive(false);
                smokeGo.transform.SetParent(_coneVisualRoot, false);
                ParticleSystem sps = smokeGo.AddComponent<ParticleSystem>();
                var sm = sps.main;
                sm.playOnAwake = false;
                sm.loop = true;
                sm.duration = 2.0f;
                sm.simulationSpace = ParticleSystemSimulationSpace.World;
                sm.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 1.15f);
                sm.startSpeed = new ParticleSystem.MinMaxCurve(14f, 20f);
                sm.startSize = new ParticleSystem.MinMaxCurve(0.9f, 1.9f);
                sm.gravityModifier = -0.32f;
                sm.startColor = new Color(0.20f, 0.18f, 0.22f, 0.42f);
                sm.maxParticles = 60;
                var sem = sps.emission;
                sem.rateOverTime = 28f;
                var ssh = sps.shape;
                ssh.shapeType = ParticleSystemShapeType.Cone;
                ssh.angle = isWide ? 20f : 14f;
                ssh.radius = 0.25f;
                ParticleSystemRenderer spsr = smokeGo.GetComponent<ParticleSystemRenderer>();
                if (spsr != null)
                {
                    spsr.sharedMaterial = SpellElementFlyweight.GetSharedSmokeMaterial();
                    spsr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    spsr.receiveShadows = false;
                }
                smokeGo.SetActive(true);
                sps.Play(true);
            }
        }

        private void EnsureConeVisual(bool isWind)
        {
            EnsureOrganicParticleStream(isWind ? FluxParticleKind.Wind : FluxParticleKind.Fire, _circle.trajectory == SpellTrajectory.Spargo);
        }

        private void EvaluateOrganicBreathStream(
            FluxParticleKind kind, float range, float halfAngle, float widthFade, bool allowTick,
            bool pullInward, bool pushOutward, bool hasLensing)
        {
            EnsureOrganicParticleStream(kind, _circle.trajectory == SpellTrajectory.Spargo);
            _coneVisualRoot.position = _origin;
            _coneVisualRoot.rotation = ModularSpellVfxController.ComputeSafeLookRotation(_smoothDir);

            Vector3 tipPt = _origin + _smoothDir * (range * 0.78f);
            bool hitSurface = Physics.Raycast(_origin, _smoothDir, out RaycastHit surfHit, range, ~0, QueryTriggerInteraction.Ignore);
            if (hitSurface) tipPt = surfHit.point;
            UpdateImpactTip(tipPt);

            if (hasLensing) EnsureFusionLensing(tipPt, 4.6f);

            if (!allowTick) return;

            MagicElement surfaceElem = _profile != null && _profile.BaseElement != MagicElement.None ? _profile.BaseElement : _circle.element;
            ElementalFusion surfaceFusion = _profile != null ? _profile.Fusion : ElementalFusion.None;
            if (hitSurface)
                VoxelSurfaceStateManager.EnsureInstance().ApplyElementToSurface(surfHit.point, 2.5f, surfaceElem, GetOwnerPlayerRef(), surfaceFusion, _smoothDir);
            else if (Physics.Raycast(tipPt, Vector3.down, out RaycastHit groundBelow, 22f, ~0, QueryTriggerInteraction.Ignore))
                VoxelSurfaceStateManager.EnsureInstance().ApplyElementToSurface(groundBelow.point, 2.2f, surfaceElem, GetOwnerPlayerRef(), surfaceFusion, _smoothDir);

            if (!_isOwnerAuthority) return;

            Vector3 coneCenter = _origin + _smoothDir * (range * 0.5f);
            int hits = Physics.OverlapSphereNonAlloc(coneCenter, range * 0.58f, _coneBuffer, ~0, QueryTriggerInteraction.Collide);
            _subterTickHitIds.Clear();
            for (int i = 0; i < hits; i++)
            {
                CombatantIdentity target = _coneBuffer[i].GetComponentInParent<CombatantIdentity>();
                if (target == null || target == _owner) continue;
                if (!_subterTickHitIds.Add(target.gameObject.GetHashCode())) continue;

                Vector3 toT = (target.transform.position + Vector3.up * 0.9f) - _origin;
                float d = toT.magnitude;
                if (d > range || Vector3.Angle(_smoothDir, toT / Mathf.Max(0.01f, d)) > halfAngle) continue;

                Vector3 hitPt = target.transform.position + Vector3.up;
                DealBeamDamageToTarget(target, ComputeElementalTickDamage(target, 1.05f), hitPt);
                ApplyElementalHitDebuffs(target, _smoothDir);
                FusionSignatureEffects.ApplyTargetSignatures(_profile, target, target.GetComponent<NetworkMagePlayer>(), target.GetComponent<NetworkCombatant>(), hitPt);

                if (pullInward || pushOutward)
                {
                    Vector3 force = pullInward
                        ? ((tipPt - target.transform.position).normalized * 10.5f)
                        : (_smoothDir * 12.5f + Vector3.up * 2.5f);
                    NetworkMagePlayer tm = target.GetComponent<NetworkMagePlayer>();
                    if (tm != null) tm.RequestApplyExternalPull(force, isVentusKnockback: pushOutward);
                    PhysicsImpulseReceiver imp = target.GetComponent<PhysicsImpulseReceiver>();
                    if (imp != null) imp.AddImpulse(force);
                }
            }
        }

        private void EvaluateIgnisFlamethrower(float pulse, float widthFade, bool allowTick)
        {
            EnsureConeVisual(isWind: false);
            float range = _circle.trajectory == SpellTrajectory.Spargo ? 15.5f : 13.0f;
            float halfAngle = _circle.trajectory == SpellTrajectory.Spargo ? 27f : 19f;

            _coneVisualRoot.position = _origin;
            _coneVisualRoot.rotation = Quaternion.LookRotation(_smoothDir, Vector3.up);
            _coneVisualRoot.localScale = Vector3.one * Mathf.Max(0.05f, widthFade);

            Vector3 tipPt = _origin + _smoothDir * (range * 0.72f);
            bool hitSurface = Physics.Raycast(_origin, _smoothDir, out RaycastHit surfHit, range, ~0, QueryTriggerInteraction.Ignore);
            if (hitSurface) tipPt = surfHit.point;
            UpdateImpactTip(tipPt);

            if (!allowTick) return;

            // Fogo tem gravidade: só incendeia se o jato atingir uma superfície ou cair no solo real abaixo (nunca flutua no ar!)
            if (hitSurface)
            {
                VoxelSurfaceStateManager.EnsureInstance().ApplyElementToSurface(surfHit.point, 2.2f, MagicElement.Ignis, GetOwnerPlayerRef(), _profile != null ? _profile.Fusion : ElementalFusion.None, _smoothDir);
            }
            else if (Physics.Raycast(tipPt, Vector3.down, out RaycastHit groundBelow, 24f, ~0, QueryTriggerInteraction.Ignore))
            {
                VoxelSurfaceStateManager.EnsureInstance().ApplyElementToSurface(groundBelow.point, 2.0f, MagicElement.Ignis, GetOwnerPlayerRef(), _profile != null ? _profile.Fusion : ElementalFusion.None, _smoothDir);
            }

            if (!_isOwnerAuthority) return;

            Vector3 coneCenter = _origin + _smoothDir * (range * 0.5f);
            int hits = Physics.OverlapSphereNonAlloc(coneCenter, range * 0.58f, _coneBuffer, ~0, QueryTriggerInteraction.Collide);
            _subterTickHitIds.Clear();
            for (int i = 0; i < hits; i++)
            {
                CombatantIdentity target = _coneBuffer[i].GetComponentInParent<CombatantIdentity>();
                if (target == null || target == _owner) continue;
                if (!_subterTickHitIds.Add(target.gameObject.GetHashCode())) continue;

                Vector3 toT = (target.transform.position + Vector3.up * 0.9f) - _origin;
                float d = toT.magnitude;
                if (d > range || Vector3.Angle(_smoothDir, toT / Mathf.Max(0.01f, d)) > halfAngle) continue;

                DealBeamDamageToTarget(target, ComputeElementalTickDamage(target, 1.05f), target.transform.position + Vector3.up);
                ApplyElementalHitDebuffs(target, _smoothDir);
            }
        }

        private void EnsureFluidSprayParticles()
        {
            if (_fluidSprayParticles != null) return;
            GameObject go = new GameObject("FluidParabolicSpray");
            go.SetActive(false);
            go.transform.SetParent(transform, false);
            _fluidSprayParticles = go.AddComponent<ParticleSystem>();
            var main = _fluidSprayParticles.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = 2.0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 1.05f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(19f, 22f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.42f, 0.95f);
            main.gravityModifier = 1.65f;
            main.startColor = _profile != null ? _profile.PrimaryColor : new Color(0.16f, 0.72f, 1.0f, 0.85f);
            main.maxParticles = 120;
            var em = _fluidSprayParticles.emission;
            em.rateOverTime = 75f;
            var sh = _fluidSprayParticles.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 5.5f;
            sh.radius = 0.18f;
            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = SpellElementFlyweight.GetSharedFluidMaterial();
                psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }
            go.SetActive(true);
            _fluidSprayParticles.Play(true);
        }

        private void EvaluateAquaParabolicStream(BeamPairVisual pair, float pulse, bool allowTick)
        {
            EnsureFluidSprayParticles();
            if (_fluidSprayParticles != null)
            {
                _fluidSprayParticles.transform.position = _origin;
                _fluidSprayParticles.transform.rotation = ModularSpellVfxController.ComputeSafeLookRotation(_smoothDir);
            }

            const int samples = 16;
            const float launchSpeed = 20.0f;
            const float grav = 18.0f;
            const float stepDt = 0.085f;

            List<Vector3> pts = new List<Vector3>(samples + 1) { _origin };
            Vector3 vel = _smoothDir * launchSpeed;
            Vector3 pos = _origin;
            Vector3 impactPt = _origin + _smoothDir * 10f;
            RaycastHit waterHit = default;
            bool hitAny = false;

            for (int i = 1; i <= samples; i++)
            {
                Vector3 nextPos = pos + vel * stepDt + Vector3.down * (0.5f * grav * stepDt * stepDt);
                vel += Vector3.down * (grav * stepDt);

                Vector3 seg = nextPos - pos;
                float segLen = seg.magnitude;
                if (segLen > 0.01f && Physics.SphereCast(pos, 0.25f, seg / segLen, out RaycastHit h, segLen, ~0, QueryTriggerInteraction.Ignore))
                {
                    CombatantIdentity cid = h.collider.GetComponentInParent<CombatantIdentity>();
                    if (cid != _owner)
                    {
                        pts.Add(h.point);
                        impactPt = h.point;
                        waterHit = h;
                        hitAny = true;
                        break;
                    }
                }
                pts.Add(nextPos);
                pos = nextPos;
                impactPt = nextPos;
            }

            SetBeamPoints(pair, pts.ToArray(), pulse * 1.45f);
            UpdateImpactTip(impactPt);

            if (!allowTick) return;

            // Encharca o terreno (Wet/Muddy), apaga fogo e solidifica lava em Obsidian + Nebula!
            VoxelSurfaceStateManager.EnsureInstance().ApplyElementToSurface(impactPt, 2.4f, MagicElement.Aqua, GetOwnerPlayerRef(), _profile != null ? _profile.Fusion : ElementalFusion.None, _smoothDir);

            if (hitAny && _isOwnerAuthority)
            {
                ApplyBeamHitEffects(waterHit, vel.normalized, 1.0f);
            }
        }

        private void EvaluateTerraSeismicTrail(BeamPairVisual pair, float pulse, float widthFade, bool allowTick)
        {
            // Usa a trilha rasteira acompanhando o relevo do terreno + ergue espinhos de pedra reais pelo caminho!
            EvaluateSubterFissureAndGeyser(pair, pulse, widthFade, allowTick);

            _seismicSpikeTimer -= Time.deltaTime;
            if (_seismicSpikeTimer <= 0f)
            {
                _seismicSpikeTimer = 0.24f;
                SpawnSeismicGroundSpike(GeyserBasePosition);
            }
        }

        private void SpawnSeismicGroundSpike(Vector3 pos)
        {
            SeismicSpikesSpawned++;
            GameObject spike = new GameObject("TerraFluxSpike");
            spike.transform.position = pos;
            spike.transform.rotation = Quaternion.Euler(Random.Range(-12f, 12f), Random.Range(0f, 360f), Random.Range(-12f, 12f));
            spike.transform.localScale = new Vector3(0.85f, Random.Range(1.4f, 2.4f), 0.85f);

            MeshFilter mf = spike.AddComponent<MeshFilter>();
            mf.sharedMesh = ProceduralSpellMeshCache.GetCrystalSpikeMesh();
            MeshRenderer mr = spike.AddComponent<MeshRenderer>();
            mr.sharedMaterial = SpellElementFlyweight.GetSharedUnlitMaterial();
            SpellElementFlyweight.ApplyColorWithPropertyBlock(mr, _profile != null ? _profile.PrimaryColor : new Color(0.55f, 0.40f, 0.24f, 1f));
            spike.AddComponent<RiseFromGround>().Configure(0.14f);
            Destroy(spike, 1.8f);
        }

        private void EvaluateVentusGustJet(float pulse, float widthFade, bool allowTick)
        {
            EnsureConeVisual(isWind: true);
            float range = _circle.trajectory == SpellTrajectory.Spargo ? 18.0f : 15.0f;
            float halfAngle = _circle.trajectory == SpellTrajectory.Spargo ? 30f : 22f;

            _coneVisualRoot.position = _origin;
            _coneVisualRoot.rotation = Quaternion.LookRotation(_smoothDir, Vector3.up);
            _coneVisualRoot.localScale = Vector3.one * Mathf.Max(0.05f, widthFade);
            UpdateImpactTip(_origin + _smoothDir * 8f);

            // FÍSICA SANDBOX: Mirar Ventus Flux para baixo impulsiona o próprio mago para cima (Propulsor / Jetpack)!
            if (_smoothDir.y < -0.35f && _isOwnerAuthority && _ownerMage != null)
            {
                _ownerMage.ApplyExternalVerticalLaunch(10.5f);
                _ownerMage.ActivateVentusFlight(0.45f, speedMult: 1.25f, initialLift: 6.5f);
                VentusSelfBoostCount++;
            }

            if (!allowTick) return;

            // Espalha fogo e dissipa nuvens de vapor/veneno na frente
            Vector3 windCenter = _origin + _smoothDir * (range * 0.48f);
            VoxelSurfaceStateManager.EnsureInstance().ApplyElementToSurface(windCenter, 4.5f, MagicElement.Ventus, GetOwnerPlayerRef(), _profile != null ? _profile.Fusion : ElementalFusion.None, _smoothDir);

            // Empurra inimigos (1.8x se estiverem em superfície Frozen!) e desvia projéteis inimigos
            int hits = Physics.OverlapSphereNonAlloc(windCenter, range * 0.56f, _coneBuffer, ~0, QueryTriggerInteraction.Collide);
            _subterTickHitIds.Clear();
            for (int i = 0; i < hits; i++)
            {
                ModularProjectileDriver proj = _coneBuffer[i].GetComponentInParent<ModularProjectileDriver>();
                if (proj != null && proj.Owner != _owner)
                {
                    proj.DeflectOutward(_smoothDir);
                    continue;
                }

                if (!_isOwnerAuthority) continue;
                CombatantIdentity target = _coneBuffer[i].GetComponentInParent<CombatantIdentity>();
                if (target == null || target == _owner) continue;
                if (!_subterTickHitIds.Add(target.gameObject.GetHashCode())) continue;

                Vector3 toT = (target.transform.position + Vector3.up * 0.9f) - _origin;
                float d = toT.magnitude;
                if (d > range || Vector3.Angle(_smoothDir, toT / Mathf.Max(0.01f, d)) > halfAngle) continue;

                DealBeamDamageToTarget(target, ComputeElementalTickDamage(target, 0.72f), target.transform.position + Vector3.up);
                Vector3 gustForce = _smoothDir * 13.5f + Vector3.up * 3.5f;
                NetworkMagePlayer tm = target.GetComponent<NetworkMagePlayer>();
                if (tm != null) tm.RequestApplyExternalPull(gustForce, isVentusKnockback: true);
                PhysicsImpulseReceiver imp = target.GetComponent<PhysicsImpulseReceiver>();
                if (imp != null) imp.AddImpulse(gustForce);
            }
        }

        private void EvaluateGravisTelekinesis(BeamPairVisual pair, float dt, float pulse, bool allowTick)
        {
            // Arranca/invoca um bloco de terreno para levitar na frente da varinha e arremessar ao soltar!
            if (_telekinesisBlock == null && !_telekinesisLaunched)
            {
                Vector3 spawnPos = _origin + _smoothDir * 4.5f;
                if (Physics.Raycast(_origin, _smoothDir, out RaycastHit hit, 14f, ~0, QueryTriggerInteraction.Ignore))
                    spawnPos = hit.point + hit.normal * 0.6f;

                GameObject blk = GameObject.CreatePrimitive(PrimitiveType.Cube);
                blk.name = "GravisTelekinesisBoulder";
                blk.transform.position = spawnPos;
                blk.transform.localScale = Vector3.one * 0.95f;
                Collider col = blk.GetComponent<Collider>();
                if (col != null) col.isTrigger = true;
                Renderer r = blk.GetComponent<Renderer>();
                if (r != null)
                {
                    r.sharedMaterial = SpellElementFlyweight.GetSharedUnlitMaterial();
                    SpellElementFlyweight.ApplyColorWithPropertyBlock(r, new Color(0.46f, 0.36f, 0.56f, 1f));
                }
                _telekinesisBlock = blk.AddComponent<Rigidbody>();
                _telekinesisBlock.useGravity = false;
                _telekinesisBlock.linearDamping = 4f;
                _telekinesisBlock.angularVelocity = new Vector3(2.2f, 3.4f, 1.8f);
            }

            Vector3 holdPos = _origin + _smoothDir * 4.6f;
            if (_telekinesisBlock != null)
            {
                _telekinesisBlock.position = Vector3.Lerp(_telekinesisBlock.position, holdPos, Mathf.Clamp01(dt * 12f));
                SetBeamPoints(pair, new[] { _origin, _telekinesisBlock.position }, pulse);
                UpdateImpactTip(_telekinesisBlock.position);
            }
            else
            {
                Vector3 end = EvaluateSingleRayBeam(pair, _origin, _smoothDir, pulse, allowTick, dmgMult: 0.9f, checkClash: true);
                UpdateImpactTip(end);
            }
        }

        private void LaunchTelekinesisBlock()
        {
            if (_telekinesisBlock == null || _telekinesisLaunched) return;
            _telekinesisLaunched = true;
            _telekinesisBlock.useGravity = true;
            _telekinesisBlock.linearDamping = 0.05f;
            _telekinesisBlock.linearVelocity = _smoothDir * 28.0f + Vector3.up * 2.5f;

            var shrapnel = _telekinesisBlock.gameObject.AddComponent<MagicWorld.Magic.Execution.Fields.GravityShrapnelProjectile>();
            shrapnel.Initialize(_owner, _profile, damage: 22.0f, lifeSeconds: 3.5f);
            _telekinesisBlock = null;
        }

        // ==================== SUBTER + FLUX: FISSURA RASTEIRA + GÊISER VERTICAL ====================

        private void EvaluateSubterFissureAndGeyser(BeamPairVisual pair, float pulse, float widthFade, bool allowTick)
        {
            const int surfaceSamples = 20; // 20 segmentos + entrada = 21-22 vértices acompanhando o relevo
            const float geyserHeight = 9.0f;

            Vector3 casterPos = _owner != null ? _owner.transform.position : _origin;
            Vector3 flatFwd = new Vector3(_smoothDir.x, 0f, _smoothDir.z);
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
            flatFwd.Normalize();

            // 1) Ponto de destino na superfície (Raycast da câmera/origem limitado a _maxRange = 25m)
            Vector3 aimRayOrigin = (_ownerMage != null && _ownerMage.PlayerCamera != null && _ownerMage.PlayerCamera.enabled)
                ? _ownerMage.PlayerCamera.transform.position
                : _origin;
            Vector3 rawTip = casterPos + flatFwd * Mathf.Min(16f, _maxRange);
            if (Physics.Raycast(aimRayOrigin, _smoothDir, out RaycastHit aimHit, _maxRange, ~0, QueryTriggerInteraction.Ignore))
            {
                rawTip = aimHit.point;
            }
            Vector3 horizDelta = new Vector3(rawTip.x - casterPos.x, 0f, rawTip.z - casterPos.z);
            if (horizDelta.magnitude > _maxRange)
            {
                horizDelta = horizDelta.normalized * _maxRange;
                rawTip = new Vector3(casterPos.x + horizDelta.x, rawTip.y, casterPos.z + horizDelta.z);
            }
            else if (horizDelta.magnitude < 2.2f)
            {
                rawTip = casterPos + flatFwd * 4.5f;
            }

            Vector3 groundStart = SampleTerrainSurface(casterPos + flatFwd * 1.25f);
            Vector3 groundEnd = SampleTerrainSurface(rawTip);
            GeyserBasePosition = groundEnd;

            // 2) Amostragem de relevo (Surface Hugging com +0.12f para evitar z-fighting)
            bool includeStaffDive = _circle.location == CastLocation.Locus;
            int totalPts = surfaceSamples + (includeStaffDive ? 2 : 1);
            Vector3[] fissurePts = new Vector3[totalPts];
            int writeIdx = 0;
            if (includeStaffDive)
                fissurePts[writeIdx++] = _origin;

            for (int i = 0; i <= surfaceSamples; i++)
            {
                float t = i / (float)surfaceSamples;
                Vector3 sampleXZ = Vector3.Lerp(groundStart, groundEnd, t);
                fissurePts[writeIdx++] = SampleTerrainSurface(sampleXZ) + Vector3.up * 0.12f;
            }

            SubterVertexCount = fissurePts.Length;
            SetBeamPoints(pair, fissurePts, pulse * 0.85f);

            // 3) Gêiser / Pilar vertical contínuo na ponta (9.0m de altura, 2 camadas + anel na base)
            Vector3 geyserBottom = groundEnd + Vector3.up * 0.08f;
            Vector3 geyserTop = groundEnd + Vector3.up * geyserHeight;
            if (_geyserBeam != null)
            {
                float gOuterW = 1.35f * pulse;
                float gCoreW = gOuterW * 0.42f;
                _geyserBeam.core.positionCount = 2;
                _geyserBeam.core.SetPosition(0, geyserBottom);
                _geyserBeam.core.SetPosition(1, geyserTop);
                _geyserBeam.core.startWidth = gCoreW;
                _geyserBeam.core.endWidth = gCoreW * 0.65f;

                _geyserBeam.outer.positionCount = 2;
                _geyserBeam.outer.SetPosition(0, geyserBottom);
                _geyserBeam.outer.SetPosition(1, geyserTop);
                _geyserBeam.outer.startWidth = gOuterW;
                _geyserBeam.outer.endWidth = gOuterW * 0.72f;
            }

            if (_geyserBaseRing != null)
            {
                _geyserBaseRing.position = groundEnd + Vector3.up * 0.14f;
                _geyserBaseRing.Rotate(0f, 180f * Time.deltaTime, 0f, Space.Self);
                _geyserBaseRing.localScale = Vector3.one * Mathf.Max(0.01f, widthFade);
            }
            UpdateImpactTip(groundEnd + Vector3.up * 0.25f);

            // 4) Dano, Física Elemental e Armadilhas (apenas no dono)
            if (!allowTick) return;
            _subterTickHitIds.Clear();

            // 4a. Varredura ao longo da fissura rasteira (~40% do dano normal + detonação de SpellTrap)
            for (int i = includeStaffDive ? 1 : 0; i < fissurePts.Length - 1; i += 2)
            {
                Vector3 pt = fissurePts[i];
                Collider[] hits = Physics.OverlapSphere(pt, 1.25f, ~0, QueryTriggerInteraction.Collide);
                for (int h = 0; h < hits.Length; h++)
                {
                    SpellTrap trap = hits[h].GetComponentInParent<SpellTrap>();
                    if (trap != null && trap.IsArmed)
                    {
                        TrapsTriggeredCount++;
                        trap.TriggerTrap(pt);
                        continue;
                    }

                    if (!_isOwnerAuthority) continue;
                    CombatantIdentity target = hits[h].GetComponentInParent<CombatantIdentity>();
                    if (target == null || target == _owner) continue;
                    if (!_subterTickHitIds.Add(target.gameObject.GetHashCode())) continue;

                    DealBeamDamageToTarget(target, ComputeElementalTickDamage(target, 0.40f), pt);
                    if (_circle.element == MagicElement.Ignis)
                    {
                        NetworkCombatant nc = target.GetComponent<NetworkCombatant>();
                        if (nc != null) nc.RequestApplyBurn(4.5f, 1.5f, GetOwnerPlayerRef(), _owner != null ? _owner.PlayerId : "SubterIgnis");
                    }
                }
            }

            // 4b. Gêiser vertical na ponta (100% dano + knock-up vertical contínuo + identidade elemental completa)
            Collider[] geyserHits = Physics.OverlapCapsule(geyserBottom, geyserTop, 1.75f, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < geyserHits.Length; i++)
            {
                SpellTrap trap = geyserHits[i].GetComponentInParent<SpellTrap>();
                if (trap != null && trap.IsArmed)
                {
                    TrapsTriggeredCount++;
                    trap.TriggerTrap(groundEnd);
                    continue;
                }

                if (!_isOwnerAuthority) continue;
                CombatantIdentity target = geyserHits[i].GetComponentInParent<CombatantIdentity>();
                if (target == null || target == _owner) continue;
                if (!_subterTickHitIds.Add(target.gameObject.GetHashCode())) continue;

                DealBeamDamageToTarget(target, ComputeElementalTickDamage(target, 1.0f), target.transform.position + Vector3.up);
                ApplyElementalHitDebuffs(target, Vector3.up);

                // Leve knock-up vertical contínuo no gêiser (ou puxão para o centro em Gravis)
                Vector3 geyserForce = _circle.element == MagicElement.Gravis
                    ? ((groundEnd - target.transform.position).normalized * 7.5f + Vector3.up * 2.0f)
                    : (Vector3.up * (_circle.element == MagicElement.Aqua ? 9.5f : 6.5f));
                NetworkMagePlayer tm = target.GetComponent<NetworkMagePlayer>();
                if (tm != null) tm.RequestApplyExternalPull(geyserForce);
                PhysicsImpulseReceiver imp = target.GetComponent<PhysicsImpulseReceiver>();
                if (imp != null) imp.AddImpulse(geyserForce);
            }

            // Efeitos de terreno na ponta do gêiser
            if (_circle.element == MagicElement.Ignis)
            {
                _firePatchTimer -= TickInterval;
                if (_firePatchTimer <= 0f)
                {
                    _firePatchTimer = 0.28f;
                    SpawnIgnisGroundFirePatch(groundEnd);
                }
                if (_isOwnerAuthority) CarveTerrain(groundEnd, radius: 1.55f);
            }
            else if (_circle.element == MagicElement.Terra && _isOwnerAuthority)
            {
                CarveTerrain(groundEnd, radius: 2.1f);
            }
        }

        private static Vector3 SampleTerrainSurface(Vector3 pos)
        {
            Vector3 probe = new Vector3(pos.x, pos.y + 18f, pos.z);
            RaycastHit[] hits = Physics.RaycastAll(probe, Vector3.down, 48f, ~0, QueryTriggerInteraction.Ignore);
            float bestY = float.MinValue;
            Vector3 bestPt = pos;
            bool found = false;
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].collider.GetComponentInParent<CombatantIdentity>() != null) continue;
                if (hits[i].point.y > bestY)
                {
                    bestY = hits[i].point.y;
                    bestPt = hits[i].point;
                    found = true;
                }
            }
            return found ? bestPt : pos;
        }

        private Vector3 EvaluateSingleRayBeam(BeamPairVisual pair, Vector3 start, Vector3 dir, float pulse, bool allowTick, float dmgMult, bool checkClash)
        {
            Vector3 endPos = start + dir * _maxRange;
            RaycastHit mainHit = default;
            bool hitAnything = false;

            // Disputa de Feixes (Flux x Flux)
            if (checkClash && _clashRecord != null)
            {
                _clashRecord.Origin = start;
                _clashRecord.Direction = dir;
                if (SpellClashSystem.TryResolveBeamStruggle(_clashRecord, Time.deltaTime, out Vector3 clashPt))
                {
                    SetBeamPoints(pair, new[] { start, clashPt }, pulse);
                    return clashPt;
                }
            }

            float castRadius = 0.24f;
            ScanTrapsAndProjectilesAlongSegment(start, dir, _maxRange);

            if (Physics.SphereCast(start, castRadius, dir, out RaycastHit hit, _maxRange, ~0, QueryTriggerInteraction.Ignore))
            {
                CombatantIdentity cid = hit.collider.GetComponentInParent<CombatantIdentity>();
                if (cid != _owner)
                {
                    endPos = hit.point;
                    mainHit = hit;
                    hitAnything = true;
                }
            }

            // Verifica Parry com Veto (Q): se inimigo atingido está em janela de parry, espelha o feixe!
            if (hitAnything && TryHandleParryMirror(pair, start, mainHit, pulse, allowTick, dmgMult))
                return endPos;

            // Lux em Frozen / Crysta: reflete o feixe automaticamente via Vector3.Reflect!
            if (hitAnything && _circle != null && _circle.element == MagicElement.Lux &&
                MagicWorld.World.VoxelSurfaceStateManager.IsReflectiveSurfaceAt(mainHit.point, mainHit.collider))
            {
                Vector3 reflDir = Vector3.Reflect(dir, mainHit.normal).normalized;
                Vector3 bounceStart = mainHit.point + mainHit.normal * 0.12f;
                Vector3 bounceEnd = bounceStart + reflDir * (_maxRange * 0.65f);
                if (Physics.Raycast(bounceStart, reflDir, out RaycastHit bHit, _maxRange * 0.65f, ~0, QueryTriggerInteraction.Ignore))
                {
                    bounceEnd = bHit.point;
                    if (allowTick) ApplyBeamHitEffects(bHit, reflDir, dmgMult * 0.85f);
                }
                CurrentReflectCount = 1;
                SetBeamPoints(pair, new[] { start, mainHit.point, bounceEnd }, pulse);
                return bounceEnd;
            }

            SetBeamPoints(pair, new[] { start, endPos }, pulse);

            if (allowTick && hitAnything)
                ApplyBeamHitEffects(mainHit, dir, dmgMult);

            return endPos;
        }

        private Vector3 EvaluateReverberoBeam(BeamPairVisual pair, Vector3 start, Vector3 dir, float pulse, bool allowTick)
        {
            List<Vector3> pts = new List<Vector3>(MaxReverberoBounces + 2) { start };
            Vector3 curOrigin = start;
            Vector3 curDir = dir;
            float remainingRange = _maxRange;
            int bounces = 0;

            for (int seg = 0; seg <= MaxReverberoBounces; seg++)
            {
                ScanTrapsAndProjectilesAlongSegment(curOrigin, curDir, remainingRange);

                if (Physics.Raycast(curOrigin, curDir, out RaycastHit hit, remainingRange, ~0, QueryTriggerInteraction.Ignore))
                {
                    CombatantIdentity cid = hit.collider.GetComponentInParent<CombatantIdentity>();
                    if (cid == _owner)
                    {
                        curOrigin = hit.point + curDir * 0.35f;
                        continue;
                    }

                    pts.Add(hit.point);
                    if (allowTick) ApplyBeamHitEffects(hit, curDir, seg == 0 ? 0.90f : 0.72f);

                    // Se acertou um jogador, não reflete nele (exceto se ele der Parry Veto)
                    if (cid != null) break;

                    if (seg < MaxReverberoBounces)
                    {
                        bounces++;
                        curDir = Vector3.Reflect(curDir, hit.normal).normalized;
                        curOrigin = hit.point + hit.normal * 0.12f;
                        remainingRange = Mathf.Max(6f, remainingRange * 0.72f);
                    }
                }
                else
                {
                    pts.Add(curOrigin + curDir * remainingRange);
                    break;
                }
            }

            CurrentReflectCount = bounces;
            SetBeamPoints(pair, pts.ToArray(), pulse);
            return pts[pts.Count - 1];
        }

        private Vector3 EvaluateFulgurChainBeam(BeamPairVisual pair, Vector3 start, Vector3 dir, float pulse, bool allowTick)
        {
            Vector3 end = start + dir * _maxRange;
            CombatantIdentity primaryTarget = null;
            RaycastHit primaryHit = default;
            bool hitAny = false;

            ScanTrapsAndProjectilesAlongSegment(start, dir, _maxRange);
            if (Physics.SphereCast(start, 0.35f, dir, out RaycastHit hit, _maxRange, ~0, QueryTriggerInteraction.Ignore))
            {
                CombatantIdentity cid = hit.collider.GetComponentInParent<CombatantIdentity>();
                if (cid != _owner)
                {
                    end = hit.point;
                    primaryTarget = cid;
                    primaryHit = hit;
                    hitAny = true;
                }
            }

            // Deslocamento procedural em zigue-zague entre segmentos
            const int segs = 10;
            Vector3[] jagged = new Vector3[segs + 1];
            Vector3 right = Vector3.Cross(Vector3.up, dir);
            if (right.sqrMagnitude < 0.001f) right = Vector3.right;
            right.Normalize();
            Vector3 up = Vector3.Cross(dir, right).normalized;

            for (int i = 0; i <= segs; i++)
            {
                float t = i / (float)segs;
                Vector3 p = Vector3.Lerp(start, end, t);
                if (i > 0 && i < segs)
                {
                    float jitterX = Mathf.Sin(Time.time * 48f + i * 3.1f) * 0.55f;
                    float jitterY = Mathf.Cos(Time.time * 42f + i * 2.3f) * 0.35f;
                    p += right * jitterX + up * jitterY;
                }
                jagged[i] = p;
            }
            SetBeamPoints(pair, jagged, pulse);

            if (allowTick && hitAny)
                ApplyBeamHitEffects(primaryHit, dir, 0.90f);

            // Chain automático para até 2 alvos próximos em 8m (jogadores ou sentinelas)
            if (_chainLine != null)
            {
                List<Vector3> chainPts = new List<Vector3>();
                if (primaryTarget != null)
                {
                    Vector3 anchor = primaryTarget.transform.position + Vector3.up * 1.0f;
                    int chained = 0;
                    Collider[] near = Physics.OverlapSphere(anchor, 8.0f);
                    for (int i = 0; i < near.Length && chained < 2; i++)
                    {
                        CombatantIdentity next = near[i].GetComponentInParent<CombatantIdentity>();
                        if (next == null || next == _owner || next == primaryTarget) continue;
                        Vector3 nextPt = next.transform.position + Vector3.up * 1.0f;
                        chainPts.Add(anchor);
                        chainPts.Add(nextPt);
                        if (allowTick && _isOwnerAuthority)
                            DealBeamDamageToTarget(next, (_profile != null ? _profile.BaseDamage : 22f) * 0.16f, nextPt);
                        chained++;
                    }
                }
                _chainLine.enabled = chainPts.Count >= 2;
                if (chainPts.Count >= 2)
                {
                    _chainLine.positionCount = chainPts.Count;
                    _chainLine.SetPositions(chainPts.ToArray());
                }
            }

            return end;
        }

        private bool TryUpdateSequorCurvedBeam(BeamPairVisual pair, float pulse, bool allowTick)
        {
            CombatantIdentity target = FindEnemyInAimCone(_origin, _smoothDir, _maxRange, 40f);
            if (target == null) return false;

            Vector3 targetPt = target.transform.position + Vector3.up * 1.05f;
            float dist = Vector3.Distance(_origin, targetPt);
            Vector3 controlPt = _origin + _smoothDir * (dist * 0.52f);

            const int samples = 14;
            Vector3[] curvePts = new Vector3[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)(samples - 1);
                float inv = 1f - t;
                curvePts[i] = inv * inv * _origin + 2f * inv * t * controlPt + t * t * targetPt;
            }
            SetBeamPoints(pair, curvePts, pulse);
            UpdateImpactTip(targetPt);

            if (allowTick && _isOwnerAuthority)
            {
                DealBeamDamageToTarget(target, ComputeElementalTickDamage(target, 0.90f), targetPt);
                ApplyElementalHitDebuffs(target, (targetPt - _origin).normalized);
            }
            return true;
        }

        private bool TryUpdateUmbraTether(BeamPairVisual pair, float pulse, bool allowTick)
        {
            if (_umbraTetherTarget == null)
                _umbraTetherTarget = FindEnemyInAimCone(_origin, _smoothDir, 22f, 26f);

            if (_umbraTetherTarget == null || !_umbraTetherTarget.gameObject.activeInHierarchy)
                return false;

            Vector3 targetPt = _umbraTetherTarget.transform.position + Vector3.up * 1.05f;
            float dist = Vector3.Distance(_origin, targetPt);
            if (dist > 24f)
            {
                _umbraTetherTarget = null;
                return false;
            }

            // Verifica linha de visão (quebra se o inimigo se esconder atrás de parede)
            if (Physics.Raycast(_origin, (targetPt - _origin).normalized, out RaycastHit losHit, dist - 0.5f, ~0, QueryTriggerInteraction.Ignore))
            {
                CombatantIdentity blocking = losHit.collider.GetComponentInParent<CombatantIdentity>();
                if (blocking != _owner && blocking != _umbraTetherTarget)
                {
                    _umbraTetherTarget = null;
                    return false;
                }
            }

            // Curva suave do vínculo sombrio
            Vector3 mid = (_origin + targetPt) * 0.5f + Vector3.up * 1.1f;
            const int samples = 12;
            Vector3[] pts = new Vector3[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)(samples - 1);
                float inv = 1f - t;
                pts[i] = inv * inv * _origin + 2f * inv * t * mid + t * t * targetPt;
            }
            SetBeamPoints(pair, pts, pulse);
            UpdateImpactTip(targetPt);

            if (allowTick && _isOwnerAuthority)
            {
                float drainDmg = (_profile != null ? _profile.BaseDamage : 22f) * 0.20f;
                DealBeamDamageToTarget(_umbraTetherTarget, drainDmg, targetPt);
                // Drena HP e MP continuamente para o conjurador!
                if (_ownerCombatant != null)
                {
                    _ownerCombatant.HealOnHost(drainDmg * 0.55f);
                    _ownerCombatant.RestoreManaOnHost(4.5f);
                }
                NetworkCombatant targetNc = _umbraTetherTarget.GetComponent<NetworkCombatant>();
                if (targetNc != null) targetNc.RequestApplyMpRegenDamp(1.5f);
            }
            return true;
        }

        private bool TryHandleParryMirror(BeamPairVisual pair, Vector3 start, RaycastHit hit, float pulse, bool allowTick, float dmgMult)
        {
            PlayerParryController enemyParry = hit.collider.GetComponentInParent<PlayerParryController>();
            if (enemyParry == null || !enemyParry.IsDeflectingBeams) return false;

            enemyParry.NotifyBeamDeflected();
            NetworkMagePlayer enemyMage = enemyParry.GetComponent<NetworkMagePlayer>();
            Vector3 mirrorDir = (enemyMage != null && enemyMage.PlayerCamera != null)
                ? enemyMage.PlayerCamera.transform.forward
                : enemyParry.transform.forward;
            Vector3 mirrorEnd = hit.point + mirrorDir * 22f;

            if (Physics.Raycast(hit.point + mirrorDir * 0.6f, mirrorDir, out RaycastHit mirrorHit, 22f, ~0, QueryTriggerInteraction.Ignore))
            {
                mirrorEnd = mirrorHit.point;
                if (allowTick && _isOwnerAuthority)
                {
                    CombatantIdentity reflectedTarget = mirrorHit.collider.GetComponentInParent<CombatantIdentity>();
                    if (reflectedTarget != null)
                        DealBeamDamageToTarget(reflectedTarget, (_profile != null ? _profile.BaseDamage : 24f) * 0.26f * dmgMult, mirrorHit.point);
                }
            }

            SetBeamPoints(pair, new[] { start, hit.point, mirrorEnd }, pulse);
            return true;
        }

        // ==================== IDENTIDADE ELEMENTAL NO IMPACTO ====================

        private void ApplyBeamHitEffects(RaycastHit hit, Vector3 beamDir, float dmgMult)
        {
            CombatantIdentity target = hit.collider.GetComponentInParent<CombatantIdentity>();

            // OnHitTrigger (Estilo Noita) dispara autoritativamente no primeiro impacto do feixe
            if (!_payloadFired && _onHitPayload != null && !_onHitPayload.IsEmpty && _executor != null)
            {
                _payloadFired = true;
                _executor.DispatchTriggerPayloadAuthoritative(_onHitPayload, _owner, hit.point, beamDir, 77, ModularSpellExecutor.SingleTriggerPowerScale);
            }

            if (target != null && target != _owner)
            {
                if (_isOwnerAuthority)
                {
                    float dmg = ComputeElementalTickDamage(target, dmgMult);
                    DealBeamDamageToTarget(target, dmg, hit.point);
                    ApplyElementalHitDebuffs(target, beamDir);
                }
                SpellVisualAssembler.SpawnEnemyHitSparks(_profile, hit.point);
                return;
            }

            // Notifica CARCER (Quebra por Contraposto ou Shatter Combo!) e VALLUM inimigo
            QuadraCarcerBehaviour.NotifyHitNearPosition(
                hit.point, 1.8f, _owner, _circle.element, _profile, ComputeElementalTickDamage(null, dmgMult), _executor);

            QuadraVallumBehaviour hitVallum = hit.collider.GetComponentInParent<QuadraVallumBehaviour>();
            if (hitVallum != null && !hitVallum.IsBroken && hitVallum.Owner != _owner)
            {
                float wallDmg = _circle.element == MagicElement.Terra ? 34f : 16f;
                hitVallum.AbsorbHit(wallDmg, hit.point);
            }

            // Terra: dano dobrado contra barreiras físicas (Quadra Vallum / Custos) + alta taxa de escavação no VoxelWorld
            if (_circle.element == MagicElement.Terra)
            {
                if (_isOwnerAuthority)
                {
                    SpellSentinel ss = hit.collider.GetComponentInParent<SpellSentinel>();
                    if (ss != null && ss.Owner != _owner && _elapsed > 0.8f) Destroy(ss.gameObject);
                    CarveTerrain(hit.point, radius: 2.15f);
                }
                return;
            }

            // Ignis: rastro temporário de chamas no solo + sulco contínuo no VoxelWorld
            if (_circle.element == MagicElement.Ignis)
            {
                _firePatchTimer -= TickInterval;
                if (_firePatchTimer <= 0f)
                {
                    _firePatchTimer = 0.28f;
                    SpawnIgnisGroundFirePatch(hit.point);
                }
                if (_isOwnerAuthority)
                    CarveTerrain(hit.point, radius: 1.45f);
            }
            else if (_isOwnerAuthority && _profile != null && _profile.VoxelExplosionRadius >= 2.2f)
            {
                CarveTerrain(hit.point, radius: 1.15f);
            }
        }

        private float ComputeElementalTickDamage(CombatantIdentity target, float dmgMult)
        {
            float baseTick = (_profile != null ? _profile.BaseDamage : 24f) * 0.24f * dmgMult;
            if (_circle.element == MagicElement.Lux)
            {
                // Lux: escala progressivamente até 2.2x enquanto cravado no mesmo alvo (derrete Orbis!)
                if (_luxLockedTarget == target)
                    _luxHeatBonus = Mathf.Min(1.2f, _luxHeatBonus + 0.15f);
                else
                {
                    _luxLockedTarget = target;
                    _luxHeatBonus = 0f;
                }
                return baseTick * (1.0f + _luxHeatBonus);
            }
            return baseTick;
        }

        private void ApplyElementalHitDebuffs(CombatantIdentity target, Vector3 beamDir)
        {
            NetworkMagePlayer tm = target.GetComponent<NetworkMagePlayer>();
            NetworkCombatant nc = target.GetComponent<NetworkCombatant>();
            PhysicsImpulseReceiver imp = target.GetComponent<PhysicsImpulseReceiver>();

            switch (_circle.element)
            {
                case MagicElement.Aqua:
                    // Jato de alta pressão: knockback contínuo forte
                    Vector3 push = beamDir.normalized * 12.5f + Vector3.up * 2.5f;
                    if (tm != null) tm.RequestApplyExternalPull(push);
                    if (imp != null) imp.AddImpulse(push);
                    break;

                case MagicElement.Gravis:
                    // Raio Trator: puxa continuamente na direção do conjurador + reduz pulo
                    Vector3 pull = -beamDir.normalized * 9.5f;
                    if (tm != null)
                    {
                        tm.RequestApplyExternalPull(pull);
                        tm.RequestApplyControlDebuff(0.85f, 0.32f, 0.6f);
                    }
                    if (imp != null) imp.AddImpulse(pull);
                    break;

                case MagicElement.Ignis:
                    if (nc != null) nc.RequestApplyBurn(7.5f, 2.2f, GetOwnerPlayerRef(), _owner != null ? _owner.PlayerId : "IgnisFlux");
                    break;

                case MagicElement.Ventus:
                    Vector3 gust = beamDir.normalized * 8.5f + Vector3.up * 2.0f;
                    if (tm != null) tm.RequestApplyExternalPull(gust);
                    if (imp != null) imp.AddImpulse(gust);
                    break;
            }
        }

        private void ScanTrapsAndProjectilesAlongSegment(Vector3 start, Vector3 dir, float range)
        {
            RaycastHit[] hits = Physics.SphereCastAll(start, 0.75f, dir, range, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < hits.Length; i++)
            {
                // Detona qualquer SpellTrap varrida pelo feixe!
                SpellTrap trap = hits[i].collider.GetComponentInParent<SpellTrap>();
                if (trap != null && trap.IsArmed)
                {
                    TrapsTriggeredCount++;
                    trap.TriggerTrap(hits[i].point);
                    continue;
                }

                // Ventus desvia projéteis inimigos; Gravis puxa projéteis próximos
                if (_circle.element == MagicElement.Ventus || _circle.element == MagicElement.Gravis)
                {
                    IClashableProjectile proj = hits[i].collider.GetComponentInParent<IClashableProjectile>();
                    if (proj != null && proj.IsClashActive && proj.OwnerIdentity != _owner)
                    {
                        Vector3 forceDir = _circle.element == MagicElement.Ventus
                            ? Vector3.Cross(Vector3.up, dir).normalized + dir * 0.5f
                            : -dir;
                        if (proj is SpellProjectile sp) sp.DeflectOutward(forceDir);
                        else if (proj is ModularProjectileDriver mp) mp.DeflectOutward(forceDir);
                    }
                }
            }
        }

        private void SpawnIgnisGroundFirePatch(Vector3 pos)
        {
            FirePatchesSpawned++;
            EnvironmentalReactionHub.SpawnGroundLiquidPatch(pos, 1.55f, MagicWorld.World.SurfaceState.Burning, 2.6f);
        }

        private void CarveTerrain(Vector3 pos, float radius)
        {
            TerrainCarvesCount++;
            if (VoxelNetworkManager.Instance != null && VoxelNetworkManager.Instance.Object != null && VoxelNetworkManager.Instance.Object.IsValid)
                VoxelNetworkManager.Instance.RequestExplodeRadius(pos, radius, 0.25f);
            else
                VoxelWorldManager.Instance?.ExplodeRadius(pos, radius, 0.25f);
        }

        // ==================== VISUAIS FLYWEIGHT (2 CAMADAS) ====================

        private void BuildBeamVisuals()
        {
            bool needsThree = _circle.trajectory == SpellTrajectory.Spargo || (_profile != null && _profile.Fusion == ElementalFusion.Prisma);
            int count = needsThree ? 3 : 1;
            for (int i = 0; i < count; i++)
                _beams.Add(CreateBeamPair($"Beam_{i}"));

            if (_profile != null && _profile.ChainLightning)
            {
                _chainLine = CreateAuxiliaryLine("FulgurChainArc", 0.16f);
                _chainLine.enabled = false;
            }

            // Ponta de impacto com partículas
            GameObject tip = new GameObject("BeamImpactTip");
            tip.transform.SetParent(transform, false);
            _impactTipRoot = tip.transform;

            GameObject psGo = new GameObject("TipSparks");
            psGo.transform.SetParent(_impactTipRoot, false);
            ParticleSystem ps = psGo.AddComponent<ParticleSystem>();
            SpellElementFlyweight fw = SpellElementFlyweight.Get(_profile);
            var main = ps.main;
            main.startLifetime = 0.35f;
            main.startSpeed = 5.5f;
            main.startSize = 0.18f;
            main.startColor = fw.PrimaryColor;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission;
            em.rateOverTime = 30f;
            ParticleSystemRenderer psr = psGo.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
                SpellElementFlyweight.ApplyColorWithPropertyBlock(psr, fw.PrimaryColor, fw.HdrCoreColor);
            }
        }

        private BeamPairVisual CreateBeamPair(string name)
        {
            SpellElementFlyweight fw = SpellElementFlyweight.Get(_profile);
            Material sharedAdd = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);

            GameObject coreGo = new GameObject($"{name}_Core");
            coreGo.transform.SetParent(transform, false);
            LineRenderer core = coreGo.AddComponent<LineRenderer>();
            core.useWorldSpace = true;
            core.numCapVertices = 0;
            core.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            core.sharedMaterial = sharedAdd;
            Color hdrWhite = new Color(
                Mathf.Clamp(Mathf.Lerp(fw.PrimaryColor.r, 1f, 0.80f) * 2.3f, 0f, 2.4f),
                Mathf.Clamp(Mathf.Lerp(fw.PrimaryColor.g, 1f, 0.80f) * 2.3f, 0f, 2.4f),
                Mathf.Clamp(Mathf.Lerp(fw.PrimaryColor.b, 1f, 0.80f) * 2.3f, 0f, 2.4f),
                1f);
            core.startColor = hdrWhite;
            core.endColor = hdrWhite;
            SpellElementFlyweight.ApplyColorWithPropertyBlock(core, hdrWhite, hdrWhite);

            GameObject outerGo = new GameObject($"{name}_Outer");
            outerGo.transform.SetParent(transform, false);
            LineRenderer outer = outerGo.AddComponent<LineRenderer>();
            outer.useWorldSpace = true;
            outer.numCapVertices = 0;
            outer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            outer.sharedMaterial = sharedAdd;
            Color aura = new Color(fw.PrimaryColor.r, fw.PrimaryColor.g, fw.PrimaryColor.b, 0.58f);
            outer.startColor = aura;
            outer.endColor = aura;
            SpellElementFlyweight.ApplyColorWithPropertyBlock(outer, aura, fw.HdrOuterColor);

            return new BeamPairVisual { core = core, outer = outer };
        }

        private LineRenderer CreateAuxiliaryLine(string name, float width)
        {
            SpellElementFlyweight fw = SpellElementFlyweight.Get(_profile);
            GameObject go = new GameObject(name);
            go.transform.SetParent(transform, false);
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.numCapVertices = 0;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            lr.startColor = fw.PrimaryColor;
            lr.endColor = fw.HdrCoreColor;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            SpellElementFlyweight.ApplyColorWithPropertyBlock(lr, fw.PrimaryColor, fw.HdrCoreColor);
            return lr;
        }

        private void SetBeamPoints(BeamPairVisual pair, Vector3[] pts, float pulse)
        {
            float outerW = 0.58f * pulse;
            float coreW = outerW * 0.40f;

            pair.core.positionCount = pts.Length;
            pair.core.SetPositions(pts);
            pair.core.startWidth = coreW;
            pair.core.endWidth = coreW;

            pair.outer.positionCount = pts.Length;
            pair.outer.SetPositions(pts);
            pair.outer.startWidth = outerW;
            pair.outer.endWidth = outerW;
        }

        private void UpdateHelixSpirals(Vector3 start, Vector3 end, float pulse)
        {
            if (_helixA == null || _helixB == null) return;
            Vector3 axis = (end - start);
            float len = axis.magnitude;
            if (len < 0.2f) return;
            Vector3 fwd = axis / len;
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            if (right.sqrMagnitude < 0.001f) right = Vector3.right;
            right.Normalize();
            Vector3 up = Vector3.Cross(fwd, right).normalized;

            const int segs = 24;
            Vector3[] ptsA = new Vector3[segs];
            Vector3[] ptsB = new Vector3[segs];
            for (int i = 0; i < segs; i++)
            {
                float t = i / (float)(segs - 1);
                Vector3 c = Vector3.Lerp(start, end, t);
                float angle = t * Mathf.PI * 8f - Time.time * 16f;
                float r = 0.48f * pulse;
                Vector3 off = (right * Mathf.Cos(angle) + up * Mathf.Sin(angle)) * r;
                ptsA[i] = c + off;
                ptsB[i] = c - off;
            }
            _helixA.positionCount = segs;
            _helixA.SetPositions(ptsA);
            _helixB.positionCount = segs;
            _helixB.SetPositions(ptsB);
        }

        private void UpdateImpactTip(Vector3 pos)
        {
            _lastImpactTipPos = pos;
            if (_impactTipRoot != null) _impactTipRoot.position = pos;
        }

        // ==================== HELPERS ====================

        private void DealBeamDamageToTarget(CombatantIdentity target, float damage, Vector3 hitPoint)
        {
            if (target == null || damage <= 0f) return;
            NetworkCombatant nc = target.GetComponent<NetworkCombatant>();
            if (nc != null && nc.Object != null && nc.Object.IsValid && !nc.HasStateAuthority)
            {
                nc.RPC_TakeDamage(damage, GetOwnerPlayerRef(), hitPoint);
            }
            else
            {
                HealthComponent hp = target.GetComponent<HealthComponent>();
                if (hp != null)
                {
                    hp.TakeDamage(new DamageContext(
                        _owner != null ? _owner.PlayerId : "FluxBeam",
                        _owner != null ? _owner.TeamId : TeamId.None,
                        damage, hitPoint, _profile != null ? _profile.DialectWord : "Flux"));
                }
            }
        }

        private CombatantIdentity FindEnemyInAimCone(Vector3 origin, Vector3 dir, float maxDist, float maxAngle)
        {
            CombatantIdentity[] all = Object.FindObjectsByType<CombatantIdentity>();
            CombatantIdentity best = null;
            float bestScore = float.MaxValue;
            for (int i = 0; i < all.Length; i++)
            {
                CombatantIdentity c = all[i];
                if (c == null || c == _owner || !c.gameObject.activeInHierarchy) continue;
                HealthComponent hp = c.GetComponent<HealthComponent>();
                if (hp != null && hp.IsDead) continue;

                Vector3 toC = (c.transform.position + Vector3.up * 1.0f) - origin;
                float d = toC.magnitude;
                if (d < 1f || d > maxDist) continue;
                float ang = Vector3.Angle(dir, toC / d);
                if (ang > maxAngle) continue;

                float score = ang * 0.7f + d * 0.3f;
                if (score < bestScore) { bestScore = score; best = c; }
            }
            return best;
        }

        private static bool CheckIsOwnerAuthority(CombatantIdentity owner)
        {
            if (!NetworkAuthorityContext.IsOnline) return true;
            if (owner == null) return NetworkAuthorityContext.IsAuthoritative;
            NetworkObject no = owner.GetComponent<NetworkObject>();
            if (no == null || !no.IsValid) return NetworkAuthorityContext.IsAuthoritative;
            return no.HasStateAuthority;
        }

        private PlayerRef GetOwnerPlayerRef()
        {
            if (_owner == null) return PlayerRef.None;
            NetworkObject no = _owner.GetComponent<NetworkObject>();
            if (no == null || !no.IsValid) return PlayerRef.None;
            return no.StateAuthority != PlayerRef.None ? no.StateAuthority : no.InputAuthority;
        }
    }
}
