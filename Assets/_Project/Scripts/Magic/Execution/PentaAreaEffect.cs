using System;
using System.Collections;
using System.Collections.Generic;
using Fusion;
using MagicWorld.ArcaneLanguage;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Magic.Audio;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Execution.Fields;
using MagicWorld.Magic.Visuals;
using MagicWorld.Networking;
using MagicWorld.VoxelWorld;
using UnityEngine;

namespace MagicWorld.Magic.Execution
{
    /// <summary>
    /// Controlador oficial da forma PENTA (Magias em Área / Zona / Chuva):
    /// - 2 Origens ancoradas no terreno: Surgo (imediato do chão) e Cado (telégrafo gigante de 1.35s + queda do céu com +40% dano e cratera maior).
    /// - 5 Trajetórias dinâmicas: Vor (avanço linear), Sequor (perseguição contínua),
    ///   Spargo (bombardeio espalhado), Reverbero (3 anéis expansivos) e Redeo (bumerangue).
    /// - 5 Efeitos exclusivos: Flux (pilar contínuo 3.5s), Pulsus (4 ondas ritmadas), Fragor (impacto único brutal),
    ///   Pluvia (chuva contínua 4s com ObjectPool) e Ruptura (cataclismo de terreno + forte knock-up).
    /// </summary>
    public sealed class PentaAreaEffect : MonoBehaviour, ISpellHost
    {
        public const float CadoTelegraphDuration = 1.35f;
        public const float ThirdCircleCadoDuration = 3.20f; // Queda lenta e dramática para Meteoro Gigante de 3º Círculo!
        public const float CadoDamageMultiplier = 1.40f;
        public const float CadoCraterMultiplier = 1.35f;
        public const float SequorChaseSpeed = 5.6f; // Ligeiramente abaixo dos 7.2 m/s do mago para ser esquivável
        public const float SkyOriginHeight = 180.0f; // Acima das nuvens e dentro do farClipPlane (300m)
        public const float SkyPortalHeight = 95.0f;  // Altura do portal celeste horizontal voltado para baixo
        public const float CadoDropMinHeight = 82.0f;
        public const float CadoDropMaxHeight = 108.0f;
        public const float BeamDescendDuration = 0.18f;
        public const float BeamCloseDuration = 0.25f;

        private MagicCircleData _circle;
        private ResolvedElementProfile _profile;
        private CombatantIdentity _owner;
        private ModularSpellExecutor _executor;
        private Vector3 _anchorPos;
        private Vector3 _forwardDir;
        private float _baseRadius;
        private System.Random _rng;
        private bool _isOwnerAuthority;

        private GameObject _telegraphRoot;
        private Transform _telegraphChargeRing;
        private Transform _skyDropVisual;
        private GameObject _activePillarRoot;
        private LineRenderer _coreBeamLine;
        private LineRenderer _outerBeamLine;
        private Transform _skyPortalRoot;
        private Transform _groundImpactBase;
        private float _beamBaseWidth;
        private bool _beamIsCado;
        private CombatantIdentity _chaseTarget;
        private SpellBlueprint _onHitPayload;
        private GravityWellField _gravityField;
        private WindCurrentField _windField;
        private PentaFluxArchetypeRuntime _fluxArchetypeRuntime;
        private PentaSpec _pentaSpec;
        private bool _expiredNotified;
        private bool _hasDetonated;
        private int _triggerDispatches;
        private bool _isThirdCircle;

        public bool IsThirdCircleSpell => _isThirdCircle;
        public float ActiveCadoDuration => _isThirdCircle ? ThirdCircleCadoDuration : CadoTelegraphDuration;
        public Transform SkyDropVisual => _skyDropVisual;

        public Transform HostTransform => transform;
        public LineRenderer CoreBeamLine => _coreBeamLine;
        public LineRenderer OuterBeamLine => _outerBeamLine;
        public Transform SkyPortalRoot => _skyPortalRoot;
        public Transform GroundImpactBase => _groundImpactBase;
        public GravityWellField GravityField => _gravityField;
        public WindCurrentField WindField => _windField;
        public PentaFluxArchetypeRuntime FluxArchetypeRuntime => _fluxArchetypeRuntime;
        public FluxVisualArchetype ActiveFluxArchetype => _profile != null ? _profile.VisualArchetype : FluxVisualArchetype.Beam;

        public event Action<Vector3, Vector3> OnHostPulse;
        public event Action<Vector3> OnHostExpired;

        public Vector3 GetEmissionPoint(int index) => CurrentCenter + Vector3.up * 0.6f;
        public Vector3 GetEmissionDirection(int index, Vector3 fallbackAim) =>
            fallbackAim.sqrMagnitude > 0.001f ? fallbackAim.normalized : _forwardDir;

        private readonly List<SubDropMotion> _activeDrops = new List<SubDropMotion>();

        private struct SubDropMotion
        {
            public GameObject go;
            public Vector3 startPos;
            public Vector3 endPos;
            public float elapsed;
            public float duration;
            public float radius;
            public float damage;
            public bool carveCrater;
        }

        public bool IsTelegraphing { get; private set; }
        public bool IsActivePhase { get; private set; }
        public Vector3 CurrentCenter { get; private set; }
        public int SubImpactsSpawned { get; private set; }
        public int CraterCarvesTriggered { get; private set; }
        public int KnockUpsApplied { get; private set; }
        public SpellEffectMode EffectMode => _circle != null ? _circle.effectMode : SpellEffectMode.Flux;
        public SpellTrajectory Trajectory => _circle != null ? _circle.trajectory : SpellTrajectory.Vor;
        public CastLocation Location => _circle != null ? _circle.location : CastLocation.Surgo;

        public void Initialize(
            MagicCircleData circle,
            ResolvedElementProfile profile,
            CombatantIdentity owner,
            ModularSpellExecutor executor,
            Vector3 targetPos,
            Vector3 forwardDir,
            int randomSeed,
            SpellBlueprint onHitPayload = null,
            bool isThirdCircle = false)
        {
            _circle = circle;
            _profile = profile;
            _owner = owner;
            _executor = executor;
            _onHitPayload = onHitPayload;
            _isThirdCircle = isThirdCircle;
            _pentaSpec = PentaTripleRegistry.ResolveForAnyPenta(_profile, _circle.element);
            _anchorPos = SnapToGround(targetPos);
            CurrentCenter = _anchorPos;
            transform.position = _anchorPos;

            Vector3 flatFwd = new Vector3(forwardDir.x, 0f, forwardDir.z);
            _forwardDir = flatFwd.sqrMagnitude > 0.001f ? flatFwd.normalized : Vector3.forward;
            float scaleMult = profile != null ? Mathf.Clamp(profile.ScaleMultiplier, 1f, 2.5f) : 1f;
            float thirdMult = _isThirdCircle ? 1.45f : 1.0f;
            float specRadMult = _pentaSpec != null ? _pentaSpec.RadiusMultiplier : 1.0f;
            _baseRadius = Mathf.Clamp((profile != null ? profile.VoxelExplosionRadius : 2.5f) * 1.45f * scaleMult * thirdMult * specRadMult, 3.6f, 16.0f);
            _rng = new System.Random(randomSeed != 0 ? randomSeed : 1337);
            _isOwnerAuthority = CheckIsOwnerAuthority(owner);

            if (_circle.trajectory == SpellTrajectory.Sequor)
                _chaseTarget = FindNearestEnemy(_anchorPos, _owner);

            StartCoroutine(RunPentaLifecycle());
        }

        private void OnDestroy()
        {
            if (!_expiredNotified)
            {
                _expiredNotified = true;
                OnHostExpired?.Invoke(CurrentCenter);
            }
        }

        private IEnumerator RunPentaLifecycle()
        {
            bool isCado = _circle.location == CastLocation.Cado;
            float dmgMult = (isCado ? CadoDamageMultiplier : 1.0f) * (_isThirdCircle ? 1.35f : 1.0f);
            float craterMult = (isCado ? CadoCraterMultiplier : 1.0f) * (_isThirdCircle ? 1.75f : 1.0f);

            // FASE 1: Telégrafo visual gigante no chão + descida dramática para CADO (ou abertura rápida de portal para PULSUS chuva!)
            if (isCado)
            {
                bool isRainMode = _circle.effectMode == SpellEffectMode.Pulsus && _circle.trajectory == SpellTrajectory.Spargo;
                IsTelegraphing = true;
                float dropDur = isRainMode ? (_isThirdCircle ? 0.80f : 0.52f) : ActiveCadoDuration;
                BuildCadoTelegraphVisual(_baseRadius, buildSkyDropColossus: !isRainMode);
                float t = 0f;
                while (t < dropDur)
                {
                    t += Time.deltaTime;
                    float p = Mathf.Clamp01(t / dropDur);

                    // Sequor acompanha suavemente o alvo já durante o carregamento
                    if (_circle.trajectory == SpellTrajectory.Sequor)
                        UpdateSequorCenter(Time.deltaTime * 0.55f);

                    if (_telegraphRoot != null)
                    {
                        _telegraphRoot.transform.position = CurrentCenter + Vector3.up * 0.14f;
                        _telegraphRoot.transform.Rotate(0f, 55f * Time.deltaTime, 0f, Space.Self);
                    }
                    if (_telegraphChargeRing != null)
                    {
                        float s = Mathf.Lerp(1.0f, 0.12f, p);
                        _telegraphChargeRing.localScale = new Vector3(s, 1f, s);
                    }
                    if (_skyDropVisual != null)
                    {
                        bool isInstantSkyLightning = _pentaSpec != null && _pentaSpec.CadoVisual == PentaCadoDropVisual.TitanicLightning;
                        if (isInstantSkyLightning)
                        {
                            // Relâmpago Titânico carrega lá em cima no portal (nuvem tempestuosa + stepped leaders), depois rasga instantaneamente no impacto!
                            _skyDropVisual.position = CurrentCenter + Vector3.up * SkyPortalHeight;
                        }
                        else
                        {
                            // Meteoro / Colosso / Espada / Castelo cai de forma dramática!
                            float curve = _isThirdCircle ? Mathf.Lerp(p, p * p, 0.35f) : (p * p);
                            float landingHeight = (_pentaSpec != null && (_pentaSpec.CadoVisual == PentaCadoDropVisual.CelestialSpear || PentaVisualExtensions.IsAnyCastleSpec(_pentaSpec)))
                                ? 0.0f
                                : (_pentaSpec != null && _pentaSpec.IsEclipse ? 14.5f : (_isThirdCircle ? 7.5f : 2.6f));
                            float h = Mathf.Lerp(SkyPortalHeight, landingHeight, curve);
                            _skyDropVisual.position = CurrentCenter + Vector3.up * h;

                            // Apenas Meteoro e Montanha giram durante a queda; Espada, Castelo, Catedral, Iceberg e Eclipse mantêm orientação limpa!
                            bool shouldTumble = _pentaSpec == null
                                || _pentaSpec.CadoVisual == PentaCadoDropVisual.MagmaMeteor
                                || _pentaSpec.CadoVisual == PentaCadoDropVisual.FloatingMountain;
                            if (shouldTumble)
                                _skyDropVisual.Rotate(24f * Time.deltaTime, 48f * Time.deltaTime, 16f * Time.deltaTime, Space.Self);
                        }
                    }
                    if (_skyPortalRoot != null)
                    {
                        _skyPortalRoot.position = CurrentCenter + Vector3.up * SkyPortalHeight;
                        _skyPortalRoot.Rotate(0f, 75f * Time.deltaTime, 0f, Space.Self);
                        float portalScale = Mathf.Lerp(0.25f, 1.0f, Mathf.Clamp01(p * 2.2f));
                        _skyPortalRoot.localScale = Vector3.one * portalScale;
                    }
                    yield return null;
                }

                IsTelegraphing = false;
                if (_telegraphRoot != null) Destroy(_telegraphRoot);
                if (_skyDropVisual != null)
                {
                    if (_pentaSpec != null && _pentaSpec.CadoVisual == PentaCadoDropVisual.TitanicLightning)
                    {
                        PentaVisualExtensions.DetonateTitanicLightningImpact(_skyDropVisual, _pentaSpec, CurrentCenter, _baseRadius, _isThirdCircle);
                        _skyDropVisual = null;
                    }
                    else if (_pentaSpec != null && _pentaSpec.IsEclipse)
                    {
                        // Diesirae / Eclipsa em CADO permanece pairando ameaçadoramente por 4.5s antes do corte diagonal em cinzas!
                        _skyDropVisual.SetParent(null, true);
                        CrescentMoonDynamicAnimator moonAnim = _skyDropVisual.GetComponentInChildren<CrescentMoonDynamicAnimator>();
                        if (moonAnim != null)
                        {
                            moonAnim.HoldThenSlashDissipate(_isThirdCircle ? 4.8f : 3.2f, _skyDropVisual.gameObject);
                        }
                        else
                        {
                            Destroy(_skyDropVisual.gameObject, 0.25f);
                        }
                        _skyDropVisual = null;
                    }
                    else if (PentaVisualExtensions.ShouldStayImpaledOnImpact(_pentaSpec))
                    {
                        PentaVisualExtensions.ImpaleColossusOnImpact(_skyDropVisual, _pentaSpec, CurrentCenter, _isThirdCircle);
                        _skyDropVisual = null;
                    }
                    else
                    {
                        Destroy(_skyDropVisual.gameObject);
                        _skyDropVisual = null;
                    }
                }
            }

            // FASE 2: Execução do Efeito de Área + Campos Físicos Reais (ISpellField)
            IsActivePhase = true;
            AttachElementalPhysicsField();

            switch (_circle.effectMode)
            {
                case SpellEffectMode.Flux:
                    yield return StartCoroutine(RunFluxRoutine(isCado, dmgMult, craterMult));
                    break;
                case SpellEffectMode.Pulsus:
                    yield return StartCoroutine(RunPulsusRoutine(isCado, dmgMult, craterMult));
                    break;
                case SpellEffectMode.Fragor:
                    yield return StartCoroutine(RunFragorRoutine(isCado, dmgMult, craterMult));
                    break;
                case SpellEffectMode.Muta:
                    // Bomba-relógio de área: atraso extra de 2.5s piscando -> detonação +35% dano!
                    yield return new WaitForSeconds(2.5f);
                    yield return StartCoroutine(RunFragorRoutine(isCado, dmgMult * 1.35f, craterMult * 1.2f));
                    break;
            }

            // Colapso final de GravityWellField (arremessa estilhaços orbitantes + dano bônus + implosão)
            if (_gravityField != null)
            {
                _gravityField.TriggerCollapseShrapnel();
                if (_gravityField.BonusCollapseDamage > 0f && _isOwnerAuthority && _executor != null)
                {
                    _executor.ApplyAreaEffectAuthoritative(CurrentCenter, _baseRadius * 1.1f, _profile, _owner, _gravityField.BonusCollapseDamage);
                    GravityWellField.ApplyImplosionImpulse(CurrentCenter, _baseRadius * 1.2f, 14f, _owner);
                }
            }

            // Aguarda sub-projéteis de Spargo finalizarem
            while (_activeDrops.Count > 0)
            {
                StepActiveDrops(Time.deltaTime);
                yield return null;
            }

            // Explosão elemental de encerramento ao finalizar a duração do Penta (Flux / Pulsus) sem duplicar Fragor/Muta!
            if (!_hasDetonated)
            {
                _hasDetonated = true;
                ElementalEndExplosionVfx.Spawn(
                    _profile, CurrentCenter + Vector3.up * 0.45f,
                    baseScale: _isThirdCircle ? 1.45f : 1.08f,
                    isFragorOrMuta: _isThirdCircle,
                    triggerImpactFrameAndShake: _isThirdCircle);
                SpellAudioLibrary.PlayImpact(_profile, CurrentCenter);
            }

            IsActivePhase = false;
            if (!_expiredNotified)
            {
                _expiredNotified = true;
                OnHostExpired?.Invoke(CurrentCenter);
            }
            if (_activePillarRoot != null) Destroy(_activePillarRoot);
            if (_skyPortalRoot != null) Destroy(_skyPortalRoot.gameObject);
            Destroy(gameObject, 0.25f);
        }

        private void AttachElementalPhysicsField()
        {
            if (_profile == null) return;
            bool isGravity = _profile.PullsObjects
                || _profile.BaseElement == MagicElement.Gravis
                || _profile.Fusion == ElementalFusion.Nihil
                || (_pentaSpec != null && _pentaSpec.HasLensing);
            if (isGravity)
            {
                _gravityField = gameObject.AddComponent<GravityWellField>();
                bool isSingularityDomain = ActiveFluxArchetype == FluxVisualArchetype.Singularity
                    && (_pentaSpec == null || (!_pentaSpec.IsEclipse && !_pentaSpec.IsCollapsingStar));
                float gravRad = isSingularityDomain
                    ? Mathf.Clamp(_baseRadius * 2.8f, 24f, 44f)
                    : Mathf.Clamp(_baseRadius * 2.0f, 15f, 30f);
                float gravStrength = _isThirdCircle ? 58f : 40f;
                // Gravis puxa TUDO ao redor: magias/projéteis e todos os jogadores, INCLUINDO o próprio conjurador!
                _gravityField.ConfigureField(_profile, _owner, gravRad, gravStrength, Vector3.zero, affectOwner: true);

                // Em Flux o visual já é construído pelo PentaFluxArchetypeBuilder (evita duplicar esfera preta sobreposta!)
                if (_circle.effectMode != SpellEffectMode.Flux && _profile.Fusion == ElementalFusion.Nihil)
                {
                    _gravityField.SpawnSingularityVisual(Mathf.Clamp(_baseRadius * 0.24f, 0.9f, 2.2f));
                }
            }
            else if (ActiveFluxArchetype == FluxVisualArchetype.Vortex || _profile.Fusion == ElementalFusion.Vortex || (!_profile.IsFusion && !_profile.IsCataclysm && _profile.BaseElement == MagicElement.Ventus))
            {
                _windField = gameObject.AddComponent<WindCurrentField>();
                // Em PENTA não arremessa o próprio conjurador para o espaço!
                _windField.ConfigureField(_profile, _owner, _baseRadius * 1.05f, 12f, Vector3.up, affectOwner: false);
            }
        }

        // ==================== 5 EFEITOS DE ÁREA ====================

        private IEnumerator RunFluxRoutine(bool isCado, float dmgMult, float craterMult)
        {
            float sustainDuration = _isThirdCircle ? 5.8f : 3.5f;
            float beamWidth = Mathf.Clamp(_baseRadius * 0.72f, 2.2f, 4.4f);
            BuildFluxPillarVisual(isCado, beamWidth);
            if (_fluxArchetypeRuntime != null && _fluxArchetypeRuntime.HasSingularityAnimator)
                sustainDuration += SingularityDynamicAnimator.SpawnDuration; // Preserva duração total após 1.5s de contorção inicial!
            else if (_fluxArchetypeRuntime != null && _fluxArchetypeRuntime.HasBeamAnimator)
                sustainDuration += BeamDynamicAnimator.BirthDuration; // Preserva duração total após 0.75s de feixe-guia + BOOM!
            else if (_fluxArchetypeRuntime != null && _fluxArchetypeRuntime.HasCrescentMoonAnimator)
                sustainDuration += CrescentMoonDynamicAnimator.SpawnDuration + (_isThirdCircle ? 4.2f : 2.5f); // Diesirae (~11.2s) e Eclipsa (~7.2s) bem mais longas!
            PentaVisualExtensions.AttachDomainExtras(_activePillarRoot.transform, _pentaSpec, _baseRadius);
            SpellLoopAudioHandle loopAudio = SpellAudioLibrary.AttachFluxLoop(_activePillarRoot, _profile, 0.62f);

            // Reação ambiental inicial + pintura química e despejo de fluido 3D real (20s)!
            bool hasOwnSingularityLens = _fluxArchetypeRuntime != null && _fluxArchetypeRuntime.HasSingularityAnimator;
            EnvironmentalReactionHub.TriggerElementEnvironmentalReaction(
                CurrentCenter, _baseRadius * 1.15f, _profile, _owner, _forwardDir, skipGravityLens: hasOwnSingularityLens);
            PentaVisualExtensions.PaintPentaSurface(CurrentCenter, _baseRadius * 0.95f, _pentaSpec, _profile, GetOwnerPlayerRef(), _forwardDir, _owner);

            // 1) Animação de descida rápida do céu até o solo (0.18s) — ou subida rápida em Surgo
            float descendElapsed = 0f;
            while (descendElapsed < BeamDescendDuration)
            {
                float dt = Time.deltaTime;
                descendElapsed += dt;
                float p = Mathf.Clamp01(descendElapsed / BeamDescendDuration);
                UpdateFluxBeamGeometry(dt, descendProgress: p, widthScale: Mathf.Lerp(0.65f, 1.15f, p));
                yield return null;
            }

            // 2) Sustentação viva (3.5s / 5.8s) com perseguição (Sequor), raios internos, Dispel e dano contínuo
            float elapsed = 0f;
            float tickTimer = 0f;
            float lightningTimer = 0.25f;
            while (elapsed < sustainDuration)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                float norm = Mathf.Clamp01(elapsed / sustainDuration);

                UpdateTrajectoryCenter(norm, dt, sustainDuration);
                UpdateDynamicVisuals(dt);
                UpdateFluxBeamGeometry(dt, descendProgress: 1.0f, widthScale: 1.0f);
                StepActiveDrops(dt);

                // Domínios Storm já disparam sua própria tempestade densa de raios verticais finos e luminosos no StormVisualBuilder!
                if (_pentaSpec != null && _pentaSpec.HasLightningInsideDomain && ActiveFluxArchetype != FluxVisualArchetype.Storm)
                {
                    lightningTimer -= dt;
                    if (lightningTimer <= 0f)
                    {
                        lightningTimer = _isThirdCircle ? 0.18f : 0.28f;
                        int boltCount = _isThirdCircle ? 3 : 2;
                        for (int b = 0; b < boltCount; b++)
                        {
                            Vector3 strikePt = SnapToGround(CurrentCenter + SampleRandomDisk(_baseRadius * 0.88f));
                            Vector3 skyTop = strikePt + new Vector3(UnityEngine.Random.Range(-2.2f, 2.2f), UnityEngine.Random.Range(28f, 40f), UnityEngine.Random.Range(-2.2f, 2.2f));
                            PentaVisualExtensions.SpawnBranchingLightningBolt(
                                skyTop, strikePt, _pentaSpec.PrimaryColor, _pentaSpec.SecondaryColor,
                                width: _isThirdCircle ? 0.16f : 0.12f, duration: 0.22f, subForks: 3,
                                spawnTopCircle: true, fallTravelDuration: UnityEngine.Random.Range(0.14f, 0.20f),
                                impactProfile: _profile, owner: _owner, carveTerrain: true, carveRadius: 1.55f);
                        }
                    }
                }

                tickTimer -= dt;
                if (tickTimer <= 0f)
                {
                    tickTimer = 0.30f;
                    if (_pentaSpec != null && _pentaSpec.HasDispelRing)
                        PentaVisualExtensions.DispelEnemySpellsInRadius(CurrentCenter, _baseRadius * 0.95f, _owner, _pentaSpec.PrimaryColor);
                    PentaVisualExtensions.PaintPentaSurface(CurrentCenter, _baseRadius * 0.72f, _pentaSpec, _profile, GetOwnerPlayerRef(), _forwardDir, _owner);

                    float tickDmg = (_profile != null ? _profile.BaseDamage : 24f) * 0.28f * dmgMult;
                    if (_circle.trajectory == SpellTrajectory.Spargo)
                    {
                        Vector3 scatterPos = SnapToGround(_anchorPos + SampleRandomDisk(_baseRadius * 1.45f));
                        ApplyImpactAt(scatterPos, _baseRadius * 0.65f, tickDmg, carveCrater: false, craterRadius: 0f, knockUp: 0f);
                    }
                    else if (_circle.trajectory == SpellTrajectory.Reverbero)
                    {
                        float ringR = _baseRadius * (0.75f + norm * 0.85f);
                        ApplyImpactAt(CurrentCenter, ringR, tickDmg, carveCrater: false, craterRadius: 0f, knockUp: 0f);
                    }
                    else
                    {
                        ApplyImpactAt(CurrentCenter, _baseRadius * 0.82f, tickDmg, carveCrater: true, craterRadius: 1.35f * craterMult, knockUp: 0f);
                    }
                }
                yield return null;
            }

            // 3) Encerramento cinematográfico por arquétipo: Tornado (Rope-Out), Singularidade (CRT), Beam (Fio Vibrante), Eclipse (Corte + Cinzas), Estrela Colapsante (Implosão -> Supernova!), Eruption (Shatter/Crumble), Storm (Colapso Dominó)!
            bool isTornadoClose = _fluxArchetypeRuntime != null && _fluxArchetypeRuntime.Archetype == FluxVisualArchetype.Vortex;
            bool isSingularityClose = _fluxArchetypeRuntime != null && _fluxArchetypeRuntime.HasSingularityAnimator;
            bool isBeamClose = _fluxArchetypeRuntime != null && _fluxArchetypeRuntime.HasBeamAnimator;
            bool isEclipseClose = _fluxArchetypeRuntime != null && _fluxArchetypeRuntime.HasCrescentMoonAnimator;
            bool isStarClose = _fluxArchetypeRuntime != null && _fluxArchetypeRuntime.HasCollapsingStarAnimator;
            bool isEruptionClose = _fluxArchetypeRuntime != null && _fluxArchetypeRuntime.Archetype == FluxVisualArchetype.Eruption;
            bool isStormClose = _fluxArchetypeRuntime != null && _fluxArchetypeRuntime.Archetype == FluxVisualArchetype.Storm;
            float closeDur = isTornadoClose
                ? 0.90f
                : (isSingularityClose ? SingularityDynamicAnimator.DefaultCollapseDuration
                : (isBeamClose ? BeamDynamicAnimator.ShutdownDuration
                : (isEclipseClose ? CrescentMoonDynamicAnimator.DefaultSlashCloseDuration
                : (isStarClose ? CollapsingStarDynamicAnimator.DefaultSupernovaCollapseDuration
                : (isEruptionClose ? 0.92f
                : (isStormClose ? StormDynamicAnimator.DefaultCollapseDuration : BeamCloseDuration))))));
            if (isTornadoClose || isSingularityClose || isBeamClose || isEclipseClose || isStarClose || isEruptionClose || isStormClose)
            {
                _fluxArchetypeRuntime.BeginDissipation(closeDur);
                _hasDetonated = true; // Evita bola genérica estourando depois da dissipação cinematográfica!
            }
            if (loopAudio != null) loopAudio.FadeOutAndStop(closeDur);

            float closeElapsed = 0f;
            while (closeElapsed < closeDur)
            {
                float dt = Time.deltaTime;
                closeElapsed += dt;
                float closeNorm = 1f - Mathf.Clamp01(closeElapsed / closeDur);
                if (_fluxArchetypeRuntime != null) _fluxArchetypeRuntime.SetCloseScale(closeNorm);
                UpdateDynamicVisuals(dt);
                UpdateFluxBeamGeometry(dt, descendProgress: 1.0f, widthScale: closeNorm);
                if (_skyPortalRoot != null)
                    _skyPortalRoot.localScale = Vector3.one * closeNorm;
                if (_groundImpactBase != null)
                    _groundImpactBase.localScale = Vector3.one * closeNorm;
                yield return null;
            }
        }

        private IEnumerator RunPulsusRoutine(bool isCado, float dmgMult, float craterMult)
        {
            // Modo Chuva Apocalíptica (Cado + Spargo + Pulsus): rajada densa e estilizada do portal celeste!
            if (isCado && _circle.trajectory == SpellTrajectory.Spargo)
            {
                int waves = _isThirdCircle ? 8 : 5;
                int dropsPerWave = _isThirdCircle ? 4 : 3;
                float interval = _isThirdCircle ? 0.38f : 0.48f;
                float dropDmg = (_profile != null ? _profile.BaseDamage : 24f) * (_isThirdCircle ? 0.34f : 0.30f) * dmgMult;
                float dropRad = _baseRadius * 0.48f;

                EnvironmentalReactionHub.TriggerElementEnvironmentalReaction(CurrentCenter, _baseRadius * 1.15f, _profile, _owner, _forwardDir);

                for (int w = 0; w < waves; w++)
                {
                    for (int s = 0; s < dropsPerWave; s++)
                    {
                        Vector3 p = SnapToGround(_anchorPos + SampleRandomDisk(_baseRadius * 1.25f));
                        SpawnSubDrop(isCado: true, p, travelTime: 0.30f + s * 0.05f, dropRad, dropDmg, carveCrater: s == 0);
                    }
                    if (_pentaSpec != null && _pentaSpec.HasDispelRing)
                        PentaVisualExtensions.DispelEnemySpellsInRadius(CurrentCenter, _baseRadius, _owner, _pentaSpec.PrimaryColor);

                    float wait = 0f;
                    while (wait < interval)
                    {
                        float dt = Time.deltaTime;
                        wait += dt;
                        if (_skyPortalRoot != null) _skyPortalRoot.Rotate(0f, 95f * dt, 0f, Space.Self);
                        StepActiveDrops(dt);
                        yield return null;
                    }
                }
                yield break;
            }

            int waveCount = _circle.trajectory == SpellTrajectory.Reverbero ? 3 : 4;
            const float defaultInterval = 0.68f;
            float totalDur = waveCount * defaultInterval;
            float elapsed = 0f;

            for (int w = 0; w < waveCount; w++)
            {
                float waveRadius = _circle.trajectory == SpellTrajectory.Reverbero
                    ? _baseRadius * (0.75f + w * 0.42f)
                    : _baseRadius * 0.92f;
                float waveDmg = (_profile != null ? _profile.BaseDamage : 24f) * 0.48f * dmgMult;

                Vector3 wavePos = CurrentCenter;
                SpawnShockwaveRingVisual(wavePos, waveRadius);
                ApplyImpactAt(wavePos, waveRadius, waveDmg, carveCrater: true, craterRadius: 1.6f * craterMult, knockUp: isCado ? 3.5f : 5.5f);

                float wait = 0f;
                while (wait < defaultInterval)
                {
                    float dt = Time.deltaTime;
                    wait += dt;
                    elapsed += dt;
                    UpdateTrajectoryCenter(Mathf.Clamp01(elapsed / totalDur), dt, totalDur);
                    UpdateDynamicVisuals(dt);
                    StepActiveDrops(dt);
                    yield return null;
                }
            }
        }

        private IEnumerator RunFragorRoutine(bool isCado, float dmgMult, float craterMult)
        {
            float heavyDmg = (_profile != null ? _profile.BaseDamage : 28f) * 1.50f * dmgMult;
            float heavyCrater = Mathf.Clamp((_profile != null ? _profile.VoxelExplosionRadius : 2.8f) * 1.25f * craterMult, 2.4f, 5.2f);

            if (_circle.trajectory == SpellTrajectory.Reverbero)
            {
                // 3 anéis expansivos brutais em sequência
                for (int r = 0; r < 3; r++)
                {
                    float rad = _baseRadius * (0.8f + r * 0.45f);
                    SpawnShockwaveRingVisual(CurrentCenter, rad);
                    ApplyImpactAt(CurrentCenter, rad, heavyDmg * (r == 0 ? 0.85f : 0.45f), carveCrater: r == 0, craterRadius: heavyCrater, knockUp: 6.5f);
                    yield return new WaitForSeconds(0.35f);
                }
                yield break;
            }

            if (_circle.trajectory == SpellTrajectory.Spargo)
            {
                for (int i = 0; i < 4; i++)
                {
                    Vector3 p = SnapToGround(_anchorPos + SampleRandomDisk(_baseRadius * 1.4f));
                    SpawnSubDrop(isCado, p, 0.30f + i * 0.08f, _baseRadius * 0.72f, heavyDmg * 0.45f, carveCrater: true);
                }
                yield return new WaitForSeconds(0.55f);
                yield break;
            }

            // Impacto único massivo (Colosso de CADO ou Mega Erupção)
            _hasDetonated = true;
            SpawnShockwaveRingVisual(CurrentCenter, _baseRadius * (_isThirdCircle ? 1.55f : 1.25f));
            float impactScale = _isThirdCircle ? 1.85f : (isCado ? 1.38f : 1.15f);
            AnimeImpactFX.SpawnFiveLayerExplosion(_profile, CurrentCenter + Vector3.up * 0.5f, scale: impactScale, isHeavyOrFusion: true);
            EnvironmentalReactionHub.TriggerElementEnvironmentalReaction(CurrentCenter, _baseRadius * 1.35f, _profile, _owner, _forwardDir);
            PentaVisualExtensions.PaintPentaSurface(CurrentCenter, _baseRadius * 1.15f, _pentaSpec, _profile, GetOwnerPlayerRef(), _forwardDir, _owner);
            if (_pentaSpec != null && _pentaSpec.HasDispelRing)
                PentaVisualExtensions.DispelEnemySpellsInRadius(CurrentCenter, _baseRadius * 1.25f, _owner, _pentaSpec.PrimaryColor);
            if (_isThirdCircle && _executor != null && _profile != null)
                FusionSignatureEffects.ExecuteImpactSignatures(CurrentCenter, Vector3.down, _profile, _owner, _executor);
            ApplyImpactAt(CurrentCenter, _baseRadius * (_isThirdCircle ? 1.35f : 1.15f), heavyDmg, carveCrater: true, craterRadius: heavyCrater, knockUp: isCado ? 5.5f : 8.5f);
            yield return new WaitForSeconds(0.4f);
        }

        // ==================== 6 TRAJETÓRIAS DINÂMICAS ====================

        private void UpdateTrajectoryCenter(float normProgress, float dt, float totalDuration)
        {
            switch (_circle.trajectory)
            {
                case SpellTrajectory.Vor:
                    // SURGO (Domínio no Chão) permanece ancorado no ponto escolhido pelo jogador!
                    CurrentCenter = _anchorPos;
                    break;

                case SpellTrajectory.Sequor:
                    // Perseguição contínua ao inimigo mais próximo (velocidade justa e esquivável)
                    UpdateSequorCenter(dt);
                    break;

                case SpellTrajectory.Redeo:
                    // Bumerangue de área: avança até metade da duração e retorna ao ponto de origem
                    float boomDist = normProgress <= 0.5f ? (normProgress * 2f) : ((1f - normProgress) * 2f);
                    CurrentCenter = SnapToGround(_anchorPos + _forwardDir * (boomDist * 14f));
                    break;

                default:
                    // Spargo e Reverbero mantêm o pivô no ponto mirado
                    CurrentCenter = _anchorPos;
                    break;
            }

            transform.position = CurrentCenter;
        }

        private void UpdateSequorCenter(float dt)
        {
            if (_chaseTarget == null || !_chaseTarget.gameObject.activeInHierarchy)
                _chaseTarget = FindNearestEnemy(CurrentCenter, _owner);

            if (_chaseTarget == null) return;
            Vector3 desired = new Vector3(_chaseTarget.transform.position.x, CurrentCenter.y, _chaseTarget.transform.position.z);
            Vector3 moved = Vector3.MoveTowards(CurrentCenter, desired, SequorChaseSpeed * dt);
            CurrentCenter = SnapToGround(moved);
        }

        private void ApplyHelixSwirlPull(float dt)
        {
            if (!_isOwnerAuthority) return;
            Collider[] hits = Physics.OverlapSphere(_anchorPos + Vector3.up * 1.2f, _baseRadius + 1.2f);
            for (int i = 0; i < hits.Length; i++)
            {
                CombatantIdentity target = hits[i].GetComponentInParent<CombatantIdentity>();
                if (target == null || target == _owner) continue;

                Vector3 flat = new Vector3(_anchorPos.x - target.transform.position.x, 0f, _anchorPos.z - target.transform.position.z);
                if (flat.sqrMagnitude < 0.25f) continue;
                Vector3 pull = flat.normalized * (5.5f * dt * 10f);
                NetworkMagePlayer mage = target.GetComponent<NetworkMagePlayer>();
                if (mage != null) mage.RequestApplyExternalPull(pull);
            }
        }

        // ==================== SUB-PROJÉTEIS EM POOL (PLUVIA / SPARGO) ====================

        private void SpawnSubDrop(bool isCado, Vector3 groundTarget, float travelTime, float radius, float damage, bool carveCrater)
        {
            float skyHeight = CadoDropMinHeight + (float)_rng.NextDouble() * (CadoDropMaxHeight - CadoDropMinHeight);
            float angleOffsetX = (float)(_rng.NextDouble() - 0.5) * 14f;
            float angleOffsetZ = (float)(_rng.NextDouble() - 0.5) * 14f;

            Vector3 startPos = isCado
                ? groundTarget + new Vector3(angleOffsetX, skyHeight, angleOffsetZ)
                : groundTarget + Vector3.down * 0.6f;
            Vector3 endPos = isCado ? groundTarget : groundTarget + Vector3.up * 4.5f;
            bool isInstantLightning = isCado && _pentaSpec != null && _pentaSpec.RainStyle == PentaRainDropStyle.LightningBolts;
            float dropDuration = isInstantLightning ? 0.14f : (isCado ? Mathf.Max(0.40f, travelTime * 1.25f) : Mathf.Max(0.15f, travelTime));

            GameObject orb = isCado && _pentaSpec != null
                ? PentaVisualExtensions.SpawnTypedRainDrop(_pentaSpec, startPos, endPos, dropDuration, _isThirdCircle)
                : SpellObjectPool.SpawnPooledPentaOrb(startPos, scale: isCado ? 0.88f : 0.65f, lifetimeSeconds: dropDuration + 0.25f, profile: _profile);
            _activeDrops.Add(new SubDropMotion
            {
                go = orb,
                startPos = startPos,
                endPos = endPos,
                elapsed = 0f,
                duration = dropDuration,
                radius = radius,
                damage = damage,
                carveCrater = carveCrater
            });
            SubImpactsSpawned++;
        }

        private void StepActiveDrops(float dt)
        {
            for (int i = _activeDrops.Count - 1; i >= 0; i--)
            {
                SubDropMotion d = _activeDrops[i];
                d.elapsed += dt;
                float p = Mathf.Clamp01(d.elapsed / d.duration);
                if (d.go != null && !d.go.name.StartsWith("RainLightning"))
                    d.go.transform.position = Vector3.Lerp(d.startPos, d.endPos, p);

                if (p >= 1f)
                {
                    Vector3 hitPos = _circle.location == CastLocation.Cado ? d.endPos : d.startPos + Vector3.up * 0.6f;
                    PentaVisualExtensions.PaintPentaSurface(hitPos, d.radius * 0.85f, _pentaSpec, _profile, GetOwnerPlayerRef(), _forwardDir, _owner);
                    ApplyImpactAt(hitPos, d.radius, d.damage, d.carveCrater, craterRadius: 1.55f, knockUp: 3.5f);
                    if (d.go != null)
                    {
                        if (d.go.name.StartsWith("PentaRainDrop_") || d.go.name.StartsWith("RainLightning"))
                            Destroy(d.go);
                        else
                            SpellObjectPool.Release(d.go);
                    }
                    _activeDrops.RemoveAt(i);
                }
                else
                {
                    _activeDrops[i] = d;
                }
            }
        }

        // ==================== DANO, CRATERAS E KNOCK-UP (SHARED MODE) ====================

        private void ApplyImpactAt(Vector3 pos, float radius, float damage, bool carveCrater, float craterRadius, float knockUp)
        {
            SpellAudioLibrary.PlayImpact(_profile, pos);
            // Evita spawnar esfera rosa/brilhante gigante no meio do Tornado, Buraco Negro, Pilar Beam ou Eclipse durante ticks contínuos!
            bool suppressBurstOrb = _circle != null && _circle.effectMode == SpellEffectMode.Flux &&
                (ActiveFluxArchetype == FluxVisualArchetype.Vortex
                 || ActiveFluxArchetype == FluxVisualArchetype.Singularity
                 || ActiveFluxArchetype == FluxVisualArchetype.Beam
                 || ActiveFluxArchetype == FluxVisualArchetype.Storm
                 || (_pentaSpec != null && (_pentaSpec.IsEclipse || _pentaSpec.IsCollapsingStar)));
            if (!suppressBurstOrb)
                ArcaneCombatUtils.SpawnBurst(pos + Vector3.up * 0.4f, radius * 0.75f, _profile != null ? _profile.PrimaryColor : Color.cyan, null);

            // Emite evento de ISpellHost e/ou dispara payload OnHitTrigger autoritativamente (ex: Chuva de Buracos Negros!)
            OnHostPulse?.Invoke(pos + Vector3.up * 0.4f, _forwardDir);
            if (_onHitPayload != null && !_onHitPayload.IsEmpty && _executor != null && _triggerDispatches < 6)
            {
                _triggerDispatches++;
                float triggerScale = _circle.effectMode == SpellEffectMode.Fragor || _circle.effectMode == SpellEffectMode.Muta
                    ? ModularSpellExecutor.SingleTriggerPowerScale
                    : ModularSpellExecutor.MultiTriggerPowerScale;
                _executor.DispatchTriggerPayloadAuthoritative(_onHitPayload, _owner, pos, _forwardDir, _triggerDispatches * 19, triggerScale);
            }

            if (!_isOwnerAuthority) return;

            if (_executor != null && _profile != null && damage > 0f)
            {
                // Em magias Beam (Pilar Celestial), TODO o comprimento vertical causa dano (inclusive magos voando lá no alto!)
                float beamHeight = (_circle != null && _circle.effectMode == SpellEffectMode.Flux && ActiveFluxArchetype == FluxVisualArchetype.Beam) ? 105f : 0f;
                _executor.ApplyAreaEffectAuthoritative(pos, radius, _profile, _owner, damage, verticalHeight: beamHeight);
            }

            if (knockUp > 0.1f)
            {
                if ((_profile != null && (_profile.PullsObjects || _profile.BaseElement == MagicElement.Gravis)) || (_pentaSpec != null && _pentaSpec.HasLensing))
                {
                    // Implosão gravitacional intensa: puxa magias ao redor e TODOS os jogadores (incluindo o próprio conjurador!)
                    GravityWellField.ApplyImplosionImpulse(pos + Vector3.up * 0.8f, Mathf.Max(radius * 1.55f, 12f), Mathf.Max(20f, knockUp * 2.5f), _owner, affectOwner: true);
                }
                else
                {
                    Collider[] hits = Physics.OverlapSphere(pos + Vector3.up * 0.8f, radius);
                    for (int i = 0; i < hits.Length; i++)
                    {
                        CombatantIdentity target = hits[i].GetComponentInParent<CombatantIdentity>();
                        if (target == null || target == _owner) continue;

                        Vector3 launch = Vector3.up * knockUp;
                        NetworkMagePlayer mage = target.GetComponent<NetworkMagePlayer>();
                        if (mage != null) mage.RequestApplyExternalPull(launch);
                        PhysicsImpulseReceiver imp = target.GetComponent<PhysicsImpulseReceiver>();
                        if (imp != null) imp.AddImpulse(launch);
                        KnockUpsApplied++;
                    }
                }
            }

            if (carveCrater && craterRadius > 0.5f)
            {
                CraterCarvesTriggered++;
                if (VoxelNetworkManager.Instance != null && VoxelNetworkManager.Instance.Object != null && VoxelNetworkManager.Instance.Object.IsValid)
                    VoxelNetworkManager.Instance.RequestExplodeRadius(pos, craterRadius, 0.35f);
                else
                    VoxelWorldManager.Instance?.ExplodeRadius(pos, craterRadius, 0.35f);
            }
        }

        // ==================== VISUAIS FLYWEIGHT (MATERIALPROPERTYBLOCK) ====================

        private void BuildCadoTelegraphVisual(float radius, bool buildSkyDropColossus = true)
        {
            _telegraphRoot = new GameObject("PentaCadoTelegraph");
            _telegraphRoot.transform.position = CurrentCenter + Vector3.up * 0.08f;

            // Círculo mágico luminoso de 2 camadas (T_Circle_OuterRunes + T_Circle_InnerStar) na cor exata do elemento!
            Color exactElemCol = LuminousAoECircleBuilder.ResolveExactElementColor(_profile, _circle.element);
            LuminousAoECircleBuilder.CreateGroundMagicCircle(
                _telegraphRoot.transform,
                "LuminousCadoCircle",
                radius,
                exactElemCol,
                out _telegraphChargeRing,
                intensity: 2.8f);

            // Portal celeste gigante nas nuvens (y = impactPoint.y + 95f) voltado para baixo
            EnsureSkyPortalVisual(radius * 2.4f);

            // Colosso 3D estilizado descendo lá do portal celeste (95m de altura)
            if (buildSkyDropColossus && _circle.effectMode != SpellEffectMode.Flux)
            {
                _skyDropVisual = PentaVisualExtensions.BuildCadoColossus(
                    _pentaSpec, _profile, CurrentCenter + Vector3.up * SkyPortalHeight,
                    _isThirdCircle, _circle.effectMode == SpellEffectMode.Fragor);
            }
        }

        private void EnsureSkyPortalVisual(float portalRadius)
        {
            if (_skyPortalRoot != null) return;
            SpellElementFlyweight fw = SpellElementFlyweight.Get(_profile);
            Material sharedMat = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);

            GameObject portal = new GameObject("PentaSkyPortal");
            portal.transform.position = CurrentCenter + Vector3.up * SkyPortalHeight;
            _skyPortalRoot = portal.transform;

            // Círculo mágico celeste gigante horizontal + Torre de círculos ornamentados HDR no céu (estilo Explosion!)
            CreateFlyweightRing(_skyPortalRoot, "SkyPortalOuterRing", portalRadius, 0.65f, sharedMat, fw.PrimaryColor, fw.HdrCoreColor);
            CreateFlyweightRing(_skyPortalRoot, "SkyPortalInnerRing", portalRadius * 0.68f, 0.45f, sharedMat, fw.SecondaryColor, fw.HdrOuterColor);

            Color exactCol = LuminousAoECircleBuilder.ResolveExactElementColor(_profile, _circle != null ? _circle.element : MagicElement.Ignis);
            GameObject skyStacked = LuminousAoECircleBuilder.CreateStackedRitualSkyCircles(
                _skyPortalRoot,
                "SkyPortalStackedCircles",
                baseRadius: portalRadius * 0.45f,
                elementColor: exactCol,
                tiers: _isThirdCircle ? 5 : 4,
                heightStep: _isThirdCircle ? -8.5f : -6.2f, // Desce em espiral a partir do portal no céu em direção ao alvo!
                intensity: 3.3f);
            skyStacked.transform.localPosition = Vector3.zero;

            // Pentagrama rúnico interno no portal
            GameObject starGo = new GameObject("SkyPortalPentagram");
            starGo.transform.SetParent(_skyPortalRoot, false);
            LineRenderer starLr = starGo.AddComponent<LineRenderer>();
            starLr.useWorldSpace = false;
            starLr.loop = true;
            starLr.positionCount = 5;
            starLr.startWidth = 0.38f;
            starLr.endWidth = 0.38f;
            starLr.numCapVertices = 0;
            starLr.sharedMaterial = sharedMat;
            starLr.startColor = fw.HdrCoreColor;
            starLr.endColor = fw.HdrCoreColor;
            starLr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            SpellElementFlyweight.ApplyColorWithPropertyBlock(starLr, fw.SecondaryColor, fw.HdrCoreColor);
            int[] starOrder = { 0, 2, 4, 1, 3 };
            for (int i = 0; i < 5; i++)
            {
                float a = (starOrder[i] * 72f) * Mathf.Deg2Rad;
                starLr.SetPosition(i, new Vector3(Mathf.Cos(a) * (portalRadius * 0.85f), 0f, Mathf.Sin(a) * (portalRadius * 0.85f)));
            }
        }

        private void BuildFluxPillarVisual(bool isCado, float totalWidth)
{
    SpellElementFlyweight fw = SpellElementFlyweight.Get(_profile);
    Material sharedAdd = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
    _beamBaseWidth = totalWidth;
    _beamIsCado = isCado;

    _activePillarRoot = new GameObject($"PentaFluxPillar_{_profile.DialectWord}");
    _activePillarRoot.transform.position = CurrentCenter;

    if (isCado)
    {
        EnsureSkyPortalVisual(_baseRadius * 2.4f);
    }

    Color hdrWhiteCore = new Color(
        Mathf.Clamp(Mathf.Lerp(fw.PrimaryColor.r, 1f, 0.80f) * 2.35f, 0f, 2.5f),
        Mathf.Clamp(Mathf.Lerp(fw.PrimaryColor.g, 1f, 0.80f) * 2.35f, 0f, 2.5f),
        Mathf.Clamp(Mathf.Lerp(fw.PrimaryColor.b, 1f, 0.80f) * 2.35f, 0f, 2.5f),
        1f);

            FluxVisualArchetype archetype = _profile != null ? _profile.VisualArchetype : FluxVisualArchetype.Beam;
            _fluxArchetypeRuntime = PentaFluxArchetypeBuilder.Build(archetype, _activePillarRoot.transform, _profile, _baseRadius, totalWidth, _pentaSpec, isCado, _owner);

            GameObject baseGo = new GameObject("GroundImpactBase");
            baseGo.transform.SetParent(_activePillarRoot.transform, false);
            baseGo.transform.position = CurrentCenter + Vector3.up * 0.14f;
            _groundImpactBase = baseGo.transform;

            bool isCustomBuiltDomain = archetype == FluxVisualArchetype.Vortex
                || archetype == FluxVisualArchetype.Beam
                || archetype == FluxVisualArchetype.Storm
                || (_pentaSpec != null && _pentaSpec.IsCollapsingStar)
                || (archetype == FluxVisualArchetype.Singularity && (_pentaSpec == null || (!_pentaSpec.IsEclipse && !_pentaSpec.IsCollapsingStar)));

            if ((_pentaSpec == null || !_pentaSpec.IsEclipse) && !isCustomBuiltDomain)
            {
                CreateFlyweightRing(_groundImpactBase, "ImpactGroundRing", totalWidth * 1.15f, 0.22f, sharedAdd, fw.PrimaryColor, fw.HdrCoreColor);
                Color baseGlyphCol = LuminousAoECircleBuilder.ResolveExactElementColor(_profile, _circle != null ? _circle.element : MagicElement.Ignis);
                LuminousAoECircleBuilder.CreateGroundMagicCircle(_groundImpactBase, "ImpactGroundMagicCircle", totalWidth * 1.15f, baseGlyphCol, out _, intensity: 2.6f);
            }

            if (!isCustomBuiltDomain && (_pentaSpec == null || !_pentaSpec.IsEclipse))
            {
                GameObject psGo = new GameObject("ImpactSparks");
                psGo.SetActive(false);
                psGo.transform.SetParent(_groundImpactBase, false);
                ParticleSystem ps = psGo.AddComponent<ParticleSystem>();
                var main = ps.main;
                main.playOnAwake = false;
                main.duration = 2.0f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.70f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(4.5f, 9.5f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.34f);
                main.startColor = fw.PrimaryColor;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                var emission = ps.emission;
                emission.rateOverTime = 42f;
                var shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.radius = totalWidth * 0.65f;
                shape.angle = 32f;
                ParticleSystemRenderer psr = psGo.GetComponent<ParticleSystemRenderer>();
                if (psr != null)
                {
                    psr.sharedMaterial = sharedAdd;
                    SpellElementFlyweight.ApplyColorWithPropertyBlock(psr, fw.PrimaryColor, fw.HdrCoreColor);
                }
                psGo.SetActive(true);
                ps.Play(true);
            }

    UpdateFluxBeamGeometry(0f, descendProgress: 0.05f, widthScale: 0.7f);
}

        private void UpdateFluxBeamGeometry(float dt, float descendProgress, float widthScale)
        {
            Vector3 groundPt = CurrentCenter;
            float topY = groundPt.y + (_beamIsCado ? SkyOriginHeight : 115f);
            Vector3 topPt = new Vector3(groundPt.x, topY, groundPt.z);

            Vector3 startPos;
            Vector3 endPos;
            if (_beamIsCado)
            {
                // Desce rapidamente lá do alto (180m) atravessando o portal celeste (95m) até o solo
                startPos = topPt;
                endPos = Vector3.Lerp(topPt, groundPt, descendProgress);
            }
            else
            {
                // Surgo: sobe rapidamente do solo para o céu
                startPos = groundPt;
                endPos = Vector3.Lerp(groundPt, topPt, descendProgress);
            }

            float pulse = 1.0f + Mathf.Sin(Time.time * 25f) * 0.12f;
            float outerW = Mathf.Max(0f, _beamBaseWidth * widthScale * pulse);
            float coreW = outerW * 0.40f;

            if (_coreBeamLine != null)
            {
                _coreBeamLine.SetPosition(0, startPos);
                _coreBeamLine.SetPosition(1, endPos);
                _coreBeamLine.startWidth = coreW;
                _coreBeamLine.endWidth = coreW;
            }

            if (_outerBeamLine != null)
            {
                _outerBeamLine.SetPosition(0, startPos);
                _outerBeamLine.SetPosition(1, endPos);
                _outerBeamLine.startWidth = outerW;
                _outerBeamLine.endWidth = outerW;
            }

            if (_skyPortalRoot != null)
            {
                _skyPortalRoot.position = new Vector3(groundPt.x, groundPt.y + SkyPortalHeight, groundPt.z);
                _skyPortalRoot.Rotate(0f, 85f * dt, 0f, Space.Self);
            }

            if (_groundImpactBase != null)
            {
                _groundImpactBase.position = groundPt + Vector3.up * 0.14f;
                _groundImpactBase.Rotate(0f, 160f * dt, 0f, Space.Self);
                _groundImpactBase.gameObject.SetActive(descendProgress >= 0.92f);
            }
        }

        private void UpdateDynamicVisuals(float dt)
        {
            if (_activePillarRoot != null)
            {
                // Acompanha CurrentCenter suavemente (compatível com Sequor, Vor, Redeo)
                _activePillarRoot.transform.position = Vector3.Lerp(_activePillarRoot.transform.position, CurrentCenter, Mathf.Clamp01(dt * 12f));
                if (_fluxArchetypeRuntime == null)
                {
                    _activePillarRoot.transform.Rotate(0f, 140f * dt, 0f, Space.Self);
                }
            }

            if (_fluxArchetypeRuntime != null)
            {
                _fluxArchetypeRuntime.TickVisual(dt);
            }
        }

        private void SpawnShockwaveRingVisual(Vector3 pos, float radius)
        {
            SpellElementFlyweight fw = SpellElementFlyweight.Get(_profile);
            GameObject ring = new GameObject("PentaWaveRing");
            ring.transform.position = pos + Vector3.up * 0.18f;
            CreateFlyweightRing(ring.transform, "WaveLine", radius, 0.18f,
                SpellElementFlyweight.GetSharedParticlesMaterial(additive: true), fw.PrimaryColor, fw.HdrCoreColor);
            Destroy(ring, 0.55f);
        }

        private static void CreateFlyweightRing(Transform parent, string name, float radius, float width, Material sharedMat, Color col, Color hdr, float yOffset = 0f)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, yOffset, 0f);
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            const int segs = 36;
            lr.positionCount = segs;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.sharedMaterial = sharedMat;
            lr.startColor = col;
            lr.endColor = col;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            SpellElementFlyweight.ApplyColorWithPropertyBlock(lr, col, hdr);

            for (int i = 0; i < segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                lr.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
            }
        }

        // ==================== HELPERS ====================

        private Vector3 SampleRandomDisk(float maxRadius)
        {
            double angle = _rng.NextDouble() * System.Math.PI * 2.0;
            double dist = System.Math.Sqrt(_rng.NextDouble()) * maxRadius;
            return new Vector3((float)(System.Math.Cos(angle) * dist), 0f, (float)(System.Math.Sin(angle) * dist));
        }

        private static Vector3 SnapToGround(Vector3 pos)
        {
            Vector3 probe = new Vector3(pos.x, pos.y + 18f, pos.z);
            if (Physics.Raycast(probe, Vector3.down, out RaycastHit hit, 48f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<CombatantIdentity>() == null)
                    return hit.point;
            }
            return pos;
        }

        private static CombatantIdentity FindNearestEnemy(Vector3 origin, CombatantIdentity owner)
        {
            // Prioriza jogadores remotos (!HasStateAuthority) em GameMode.Shared
            CombatantIdentity best = null;
            float bestDistSq = 40f * 40f;

            for (int i = 0; i < NetworkMagePlayer.AllPlayers.Count; i++)
            {
                NetworkMagePlayer p = NetworkMagePlayer.AllPlayers[i];
                if (p == null || !p.gameObject.activeInHierarchy) continue;
                CombatantIdentity cid = p.GetComponent<CombatantIdentity>();
                if (cid == null || cid == owner) continue;
                if (p.Object != null && p.Object.IsValid && p.HasStateAuthority) continue;

                NetworkCombatant nc = p.GetComponent<NetworkCombatant>();
                if (nc != null && nc.IsDead) continue;

                float dSq = (p.transform.position - origin).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = cid;
                }
            }

            if (best != null) return best;

            // Fallback para qualquer CombatantIdentity inimigo (ex: testes offline em SampleScene)
            CombatantIdentity[] all = UnityEngine.Object.FindObjectsByType<CombatantIdentity>();
            for (int i = 0; i < all.Length; i++)
            {
                CombatantIdentity c = all[i];
                if (c == null || c == owner || !c.gameObject.activeInHierarchy) continue;
                HealthComponent hp = c.GetComponent<HealthComponent>();
                if (hp != null && hp.IsDead) continue;

                float dSq = (c.transform.position - origin).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = c;
                }
            }

            return best;
        }

        private PlayerRef GetOwnerPlayerRef()
        {
            if (_owner == null) return PlayerRef.None;
            NetworkObject no = _owner.GetComponent<NetworkObject>();
            if (no == null || !no.IsValid) return PlayerRef.None;
            return no.StateAuthority != PlayerRef.None ? no.StateAuthority : no.InputAuthority;
        }

        private static bool CheckIsOwnerAuthority(CombatantIdentity owner)
        {
            if (!NetworkAuthorityContext.IsOnline) return true;
            if (owner == null) return NetworkAuthorityContext.IsAuthoritative;
            NetworkObject no = owner.GetComponent<NetworkObject>();
            if (no == null || !no.IsValid) return NetworkAuthorityContext.IsAuthoritative;
            return no.HasStateAuthority;
        }
    }
}
