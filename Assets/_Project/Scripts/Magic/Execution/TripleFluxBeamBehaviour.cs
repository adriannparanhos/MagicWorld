using System.Collections;
using System.Collections.Generic;
using Fusion;
using MagicWorld.ArcaneLanguage;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Magic.Audio;
using MagicWorld.Magic.Core;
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
    /// Motor Visual e Físico Unificado dos 12 Arquétipos Criativos de FLUX (7 Solo + 21 Duplas + 35 Triplas em Latim):
    /// A. ElementalSerpent     — Dragão/Serpente vivo com cabeça 3D serpenteando até a mira
    /// B. CrescentSlashWave    — Rajada contínua de Lâminas em Meia-Lua (Getsuga Tensho!)
    /// C. CircleBarrageGatling — 3–5 Mini-Círculos ao lado do mago disparando metralhadora de estacas/rochas
    /// D. GroundGeyserTrail    — Fileira de Gêiseres / Pilares / Chamas brotando do solo seguindo a mira
    /// E. GuidedCelestialOrb   — Astro Portátil (Mini-Sol / Buraco Negro / Orbe) guiado à frente da mira
    /// F. GuidedStormCloud     — Nuvem de Tempestade acima da mira chovendo raios/ácido/chamas para baixo
    /// G. SpiralDrillTunnel    — Broca/Furadeira Espiral com anéis avançando retos no eixo da mira
    /// H. GroundTidalWave      — Ondas/Tsunamis 3D curvados deslizando colados no terreno
    /// I. LivingTendrilsWeb    — 3–5 Tentáculos vivos ou Teia de Relâmpagos chicoteando/agarrando alvos
    /// J. PrismaticCuttingBeam — Feixe reto cortante / Tridente Prismático / Railgun com anéis aceleradores
    /// K. EtherealAuroraCurtain— 3 Fitas altas de Aurora/Cortina ondulando no ar com cristais/vapor
    /// L. ClassicFlamethrower  — Lança-chamas clássico (exclusivo de Ignis solo!)
    /// ZERO clonagem de material (100% sharedMaterial + MaterialPropertyBlock) e ShadowCastingMode.Off.
    /// </summary>
    public sealed class TripleFluxBeamBehaviour : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int SecondaryColorId = Shader.PropertyToID("_SecondaryColor");
        private static readonly int ScrollSpeedId = Shader.PropertyToID("_ScrollSpeed");
        private static readonly int AlphaFadeId = Shader.PropertyToID("_AlphaFade");
        private static readonly int FresnelPowerId = Shader.PropertyToID("_FresnelPower");
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        private static readonly int RimPowerId = Shader.PropertyToID("_RimPower");
        private static readonly int ShadowColorId = Shader.PropertyToID("_ShadowColor");
        private static readonly int CrackColorId = Shader.PropertyToID("_CrackColor");
        private static readonly int CrackIntensityId = Shader.PropertyToID("_CrackIntensity");

        private static Material _sharedVortexMat;
        private static Material _sharedSingularityMat;
        private static Material _sharedCrystalMat;
        private static Material _sharedSolidRockMat;
        private static Material _sharedViscousMat;
        private static MaterialPropertyBlock _mpb;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _sharedVortexMat = null;
            _sharedSingularityMat = null;
            _sharedCrystalMat = null;
            _sharedSolidRockMat = null;
            _sharedViscousMat = null;
            _mpb = null;
        }

        private FluxTripleSpec _spec;
        private ResolvedElementProfile _profile;
        private CombatantIdentity _owner;
        private NetworkMagePlayer _ownerMage;
        private NetworkCombatant _ownerCombatant;
        private ModularSpellExecutor _executor;
        private SpellBlueprint _onHitPayload;
        private ActiveFluxBeamRecord _clashRecord;
        private bool _isOwnerAuthority;
        private bool _payloadFired;

        private float _duration;
        private float _elapsed;
        private Vector3 _origin;
        private Vector3 _dir;
        private Vector3 _lastTipPos;
        private float _lastBeamLength = 24f;

        // Timers específicos de emissão/interação
        private float _spawnCadenceTimer;
        private float _envReactionTimer;
        private float _trenchTimer;
        private float _spikeTimer;
        private float _debrisTimer;
        private float _machRingTimer;
        private float _cameraShakeTimer;
        private int _spawnSeqIndex;
        private Vector3 _lastTrenchPos;
        private bool _hasLastTrenchPos;

        // Lux heat-up para solo Lux
        private CombatantIdentity _luxLockedTarget;
        private float _luxHeatBonus;

        // Pontos de sulco para Fornax (erupção em cadeia)
        private readonly List<Vector3> _trenchPoints = new List<Vector3>(32);
        private readonly HashSet<int> _tickHitIds = new HashSet<int>();
        private readonly Collider[] _overlapBuf = new Collider[64];
        private readonly List<CombatantIdentity> _tendrilTargets = new List<CombatantIdentity>(4);

        // Rig focal discreto na ponta do cajado
        private Transform _muzzleRigRoot;
        private Transform _muzzleLensCircle;
        private Light _muzzleLight;
        private Light _tipLight;

        // Referências visuais específicas do arquétipo ativo
        private LineRenderer _coreLine;
        private LineRenderer _outerLine;
        private LineRenderer[] _multiLines;      // Serpentes, Tridente, Tentáculos, Broca, Aurora, Raios
        private Transform[] _serpentHeads;       // Cabeças 3D de Dragão/Serpente (A)
        private Transform _eclipseHaloRing;      // Anel de eclipse giratório em Umbrisol (B)
        private Transform[] _gatlingCircles;     // 3–5 Mini-Círculos ao lado do mago (C)
        private Transform _guidedOrbRoot;        // Astro Portátil Guiado (E)
        private Transform _guidedOrbRingA;
        private Transform _guidedOrbRingB;
        private CollapsingStarDynamicAnimator _guidedStarAnim;
        private Vector3 _guidedOrbPos;
        private Transform _stormCloudRoot;       // Nuvem de Tempestade Guiada (F)
        private StormDynamicAnimator _guidedStormAnim;
        private Vector3 _stormCloudPos;
        private Transform _drillTipCone;         // Ponta perfurante da Broca (G)
        private Transform[] _advancingRings;     // Anéis avançando retos no eixo da mira (G / J)
        private Transform _alignedBlackCylinder; // Cilindro preto de Eventus (E+J)
        private ParticleSystem _primaryPs;
        private ParticleSystem _secondaryPs;
        private GameObject _lensingSphere;
        private Rigidbody _soloGravisBoulder;    // Pedregulho telecinético do Gravis Solo
        private AimedBeamHandle[] _aimedBeamHandles; // Feixes 3D esculpidos no Blender para PrismaticCuttingBeam / Railgun / Trident!

        public FluxTripleSpec Spec => _spec;
        public float MaxRange => _spec != null ? _spec.Range : 36f;

        public void Initialize(
            FluxTripleSpec spec,
            ResolvedElementProfile profile,
            CombatantIdentity owner,
            NetworkMagePlayer ownerMage,
            ModularSpellExecutor executor,
            ActiveFluxBeamRecord clashRecord,
            SpellBlueprint onHitPayload,
            bool isOwnerAuthority,
            float duration,
            Vector3 origin,
            Vector3 dir)
        {
            _spec = spec;
            _profile = profile;
            _owner = owner;
            _ownerMage = ownerMage;
            _ownerCombatant = owner != null ? owner.GetComponent<NetworkCombatant>() : null;
            _executor = executor;
            _clashRecord = clashRecord;
            _onHitPayload = onHitPayload;
            _isOwnerAuthority = isOwnerAuthority;
            _duration = Mathf.Max(2.2f, duration);
            _origin = origin;
            _dir = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector3.forward;
            _lastTipPos = _origin + _dir * Mathf.Min(14f, _spec.Range);
            _guidedOrbPos = _origin + _dir * 8f;
            _stormCloudPos = _origin + _dir * 12f + Vector3.up * 7.2f;

            if (_spec.CircleTier >= 3)
            {
                AnimeImpactFX.TriggerAnimeImpactFrame(2, 0.70f);
                AnimeImpactFX fx = AnimeImpactFX.EnsureInstance();
                if (fx != null) fx.TriggerPostProcessPunch(0.70f);
                if (_ownerMage != null && _ownerMage.HasStateAuthority)
                    _ownerMage.TriggerCameraMicroShake(0.22f, 0.25f);
            }

            BuildMuzzleRig();
            BuildArchetypeVisuals();

            bool usesBlenderOrb = _spec.Form == FluxVisualForm.GuidedCelestialOrb;
            if (_spec.HasGravisLensing && !usesBlenderOrb)
            {
                float lensSize = _spec.CircleTier >= 3 ? 7.0f : (_spec.CircleTier == 2 ? 5.2f : 3.8f);
                _lensingSphere = EnvironmentalReactionHub.SpawnLensingDistortion(
                    null, _lastTipPos, scale: lensSize,
                    ringHdrColor: _spec.PrimaryColor * 2.5f,
                    strength: 0.11f, swirlSpeed: 5.0f, duration: 0f);
            }
        }

        public void ReleaseAnchor()
        {
            if (_soloGravisBoulder != null)
            {
                LaunchSoloGravisBoulder();
            }
            if (_lensingSphere != null)
            {
                EnvironmentalReactionHub.ReturnLensing(_lensingSphere);
                _lensingSphere = null;
            }
            if (_muzzleRigRoot != null)
            {
                Destroy(_muzzleRigRoot.gameObject);
                _muzzleRigRoot = null;
            }
            if (_gatlingCircles != null)
            {
                for (int i = 0; i < _gatlingCircles.Length; i++)
                    if (_gatlingCircles[i] != null) Destroy(_gatlingCircles[i].gameObject);
                _gatlingCircles = null;
            }
            if (_guidedOrbRoot != null)
            {
                if (_guidedStarAnim != null)
                {
                    // Detona a Mini-Supernova da Estrela Guiada (Sideralis / Stella / Fervor) ao encerrar a canalização!
                    _guidedOrbRoot.SetParent(null, true);
                    _guidedStarAnim.BeginDissipation(1.15f);
                    Destroy(_guidedOrbRoot.gameObject, 1.30f);
                    _guidedStarAnim = null;
                }
                else
                {
                    Destroy(_guidedOrbRoot.gameObject);
                }
                _guidedOrbRoot = null;
            }
            if (_stormCloudRoot != null)
            {
                Destroy(_stormCloudRoot.gameObject);
                _stormCloudRoot = null;
            }
            if (_aimedBeamHandles != null)
            {
                for (int i = 0; i < _aimedBeamHandles.Length; i++)
                    if (_aimedBeamHandles[i] != null) Destroy(_aimedBeamHandles[i].gameObject);
                _aimedBeamHandles = null;
            }
        }

        private void OnDestroy()
        {
            ReleaseAnchor();
        }

        public Vector3 StepFrame(Vector3 origin, Vector3 dir, float dt, float elapsed, float widthFade, bool allowTick)
        {
            _elapsed = elapsed;
            _origin = origin;
            _dir = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector3.forward;

            float pulse = (1.0f + Mathf.Sin(Time.time * 24f) * 0.08f) * Mathf.Clamp(widthFade, 0.08f, 1.25f);
            UpdateMuzzleRig(widthFade);

            // Raycast principal da mira para saber onde o jogador está apontando
            Vector3 endPos = _origin + _dir * _spec.Range;
            RaycastHit surfHit = default;
            bool hitWorld = false;
            bool clashed = false;

            if (_clashRecord != null)
            {
                _clashRecord.Origin = _origin;
                _clashRecord.Direction = _dir;
                _clashRecord.MaxRange = _spec.Range;
                if (SpellClashSystem.TryResolveBeamStruggle(_clashRecord, dt, out Vector3 clashPt))
                {
                    endPos = clashPt;
                    clashed = true;
                }
            }

            if (!clashed)
            {
                RaycastHit[] hits = Physics.RaycastAll(_origin, _dir, _spec.Range, ~0, QueryTriggerInteraction.Ignore);
                float bestDist = _spec.Range;
                for (int i = 0; i < hits.Length; i++)
                {
                    Collider col = hits[i].collider;
                    if (col == null) continue;
                    if (col.GetComponentInParent<CombatantIdentity>() != null) continue;
                    if (_spec.HasLuxCutting &&
                        (col.GetComponentInParent<QuadraVallumBehaviour>() != null ||
                         col.GetComponentInParent<SpellSentinel>() != null))
                        continue;

                    if (hits[i].distance < bestDist)
                    {
                        bestDist = hits[i].distance;
                        surfHit = hits[i];
                        hitWorld = true;
                    }
                }
                if (hitWorld) endPos = surfHit.point;
            }

            _lastTipPos = endPos;
            _lastBeamLength = Mathf.Max(2.0f, Vector3.Distance(_origin, endPos));

            // Atualiza o arquétipo visual ativo (1 dos 12!)
            UpdateActiveArchetype(endPos, hitWorld, surfHit, dt, pulse, widthFade, allowTick);

            // Atualiza luz da ponta & lente gravitacional
            Vector3 focalTip = _spec.Form == FluxVisualForm.GuidedCelestialOrb ? _guidedOrbPos
                : (_spec.Form == FluxVisualForm.GuidedStormCloud ? (_stormCloudPos - Vector3.up * 6.5f) : endPos);

            if (_tipLight != null)
            {
                _tipLight.transform.position = focalTip + Vector3.up * 0.6f;
                _tipLight.intensity = (_spec.CircleTier >= 3 ? 13f : 8f) * widthFade;
            }
            if (_lensingSphere != null)
            {
                _lensingSphere.transform.position = focalTip;
                float ls = (_spec.CircleTier >= 3 ? 7.2f : 4.8f) * Mathf.Clamp(widthFade, 0.2f, 1.15f);
                _lensingSphere.transform.localScale = Vector3.one * ls;
            }

            if (_spec.CircleTier >= 3)
            {
                _cameraShakeTimer -= dt;
                if (_cameraShakeTimer <= 0f && _ownerMage != null && _ownerMage.HasStateAuthority)
                {
                    _cameraShakeTimer = 0.20f;
                    _ownerMage.TriggerCameraMicroShake(0.045f, 0.14f);
                }
            }

            // Interações globais de combate, Lux cutting, superfície e ambiente no tick
            if (allowTick)
            {
                EvaluateGlobalTickInteractions(focalTip, endPos, hitWorld, surfHit);
            }

            return focalTip;
        }

        public void OnChannelComplete(Vector3 tipPos)
        {
            ReleaseAnchor();
            if (_spec == null || _spec.Climax == FluxClimaxType.None)
            {
                if (_spec != null && _spec.CircleTier < 3)
                {
                    ElementalEndExplosionVfx.Spawn(_profile, tipPos, baseScale: 0.72f);
                    SpellAudioLibrary.PlayImpact(_profile, tipPos);
                }
                return;
            }

            if (_executor != null)
            {
                _executor.StartCoroutine(ExecuteClimaxRoutine(_spec, _profile, _owner, _executor, tipPos, new List<Vector3>(_trenchPoints), _isOwnerAuthority));
            }
        }

        // ==================== RIG DISCRETO NO CAJADO ====================

        private void BuildMuzzleRig()
        {
            GameObject rig = new GameObject($"FluxMuzzleRig_{_spec.FluxName}");
            _muzzleRigRoot = rig.transform;
            _muzzleRigRoot.position = _origin;
            _muzzleRigRoot.rotation = ModularSpellVfxController.ComputeSafeLookRotation(_dir);

            float circleR = _spec.CircleTier >= 3 ? 0.66f : (_spec.CircleTier == 2 ? 0.50f : 0.38f);
            GameObject circle = LuminousAoECircleBuilder.CreateZoltraakBloomCircle(
                _muzzleRigRoot, "MuzzleFocalCircle", radius: circleR, _spec.PrimaryColor, intensity: 1.45f);
            circle.transform.localPosition = Vector3.forward * 0.28f;
            _muzzleLensCircle = circle.transform;

            GameObject lGo = new GameObject("MuzzleLight");
            lGo.transform.SetParent(_muzzleRigRoot, false);
            _muzzleLight = lGo.AddComponent<Light>();
            _muzzleLight.type = LightType.Point;
            _muzzleLight.color = _spec.PrimaryColor;
            _muzzleLight.range = 12f;
            _muzzleLight.intensity = 8f;
            _muzzleLight.shadows = LightShadows.None;

            GameObject tGo = new GameObject("TipLight");
            tGo.transform.SetParent(transform, false);
            _tipLight = tGo.AddComponent<Light>();
            _tipLight.type = LightType.Point;
            _tipLight.color = _spec.PrimaryColor;
            _tipLight.range = 16f;
            _tipLight.intensity = 10f;
            _tipLight.shadows = LightShadows.None;
        }

        private void UpdateMuzzleRig(float widthFade)
        {
            if (_muzzleRigRoot == null) return;
            _muzzleRigRoot.position = _origin;
            _muzzleRigRoot.rotation = ModularSpellVfxController.ComputeSafeLookRotation(_dir);
            if (_muzzleLensCircle != null)
            {
                _muzzleLensCircle.localScale = Vector3.one * Mathf.Clamp(widthFade, 0.1f, 1.15f);
                _muzzleLensCircle.localRotation = Quaternion.AngleAxis(_elapsed * 140f, Vector3.forward);
            }
            if (_muzzleLight != null) _muzzleLight.intensity = 8f * widthFade;
        }

        // ==================== CONSTRUÇÃO DOS 12 ARQUÉTIPOS VISUAIS ====================

        private void BuildArchetypeVisuals()
        {
            Material addMat = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            Material alphaMat = SpellElementFlyweight.GetSharedParticlesMaterial(additive: false);
            Color coreCol = _spec.HasDarkCore
                ? new Color(0.03f, 0.01f, 0.06f, 0.96f)
                : Color.Lerp(_spec.PrimaryColor, Color.white, 0.52f) * 1.55f;
            coreCol.a = 1f;

            switch (_spec.Form)
            {
                // ---- A. SERPENTE / DRAGÃO ELEMENTAL VIVO ----
                case FluxVisualForm.ElementalSerpent:
                {
                    int serpCount = _spec.TwinSerpent ? 2 : 1;
                    _multiLines = new LineRenderer[serpCount];
                    _serpentHeads = new Transform[serpCount];
                    Mesh headMesh = ProceduralSpellMeshCache.GetSerpentHeadMesh();

                    for (int s = 0; s < serpCount; s++)
                    {
                        Color col = s == 0 ? _spec.PrimaryColor : _spec.SecondaryColor;
                        Material bodyMat = (s == 1 && _spec.TwinSerpent) || _spec.HasDarkCore ? alphaMat : addMat;
                        LineRenderer body = CreateLine($"SerpentBody_{s}", bodyMat, col * (bodyMat == addMat ? 1.55f : 1.0f));
                        // Curva de espessura de serpente real: pescoço grosso -> corpo sinuoso -> ponta fina na cauda!
                        body.widthCurve = new AnimationCurve(
                            new Keyframe(0f, 0.18f),
                            new Keyframe(0.28f, 0.72f),
                            new Keyframe(0.76f, 1.00f),
                            new Keyframe(0.95f, 0.85f),
                            new Keyframe(1f, 0.45f));
                        _multiLines[s] = body;

                        // Cabeça 3D estilizada de Dragão com chifres!
                        GameObject headGo = new GameObject($"SerpentHead3D_{s}");
                        headGo.transform.SetParent(transform, false);
                        MeshFilter mf = headGo.AddComponent<MeshFilter>();
                        mf.sharedMesh = headMesh;
                        MeshRenderer mr = headGo.AddComponent<MeshRenderer>();
                        mr.sharedMaterial = _spec.HasDarkCore && s == 0 ? GetSharedSingularityMaterial() : GetSharedCrystalMaterial();
                        mr.shadowCastingMode = ShadowCastingMode.Off;
                        mr.receiveShadows = false;
                        if (_spec.HasDarkCore && s == 0)
                            ApplySingularityMpb(mr, _spec.PrimaryColor * 2.8f, 2.2f);
                        else
                            ApplyRockOrCrystalMpb(mr, true, col, Color.Lerp(col, Color.white, 0.45f));
                        float hs = _spec.CircleTier >= 3 ? 1.35f : 0.95f;
                        headGo.transform.localScale = Vector3.one * hs;
                        _serpentHeads[s] = headGo.transform;
                    }

                    // Solaris: Dragão Solar envolvendo um Feixe Cortante Central!
                    if (_spec.HasCentralBeam)
                    {
                        _coreLine = CreateLine("SolarisCentralCore", addMat, coreCol);
                        _outerLine = CreateLine("SolarisCentralOuter", addMat, new Color(_spec.PrimaryColor.r, _spec.PrimaryColor.g, _spec.PrimaryColor.b, 0.48f));
                    }

                    _primaryPs = CreateWorldSpaceParticles("SerpentAuraSparks",
                        _spec.ParticleKind == FluxParticleKind.Fire ? SpellElementFlyweight.GetSharedFireMaterial() : SpellElementFlyweight.GetSharedParticlesMaterial(true),
                        rate: 55f, speedMin: 4f, speedMax: 10f, sizeMin: 0.45f, sizeMax: 1.15f,
                        angle: 32f, lifeMin: 0.35f, lifeMax: 0.65f, gravity: -0.15f, _spec.PrimaryColor, _spec.SecondaryColor, expand: true);
                    break;
                }

                // ---- B. RAJADA DE CORTES MEIA-LUA (GETSUGA TENSHO!) ----
                case FluxVisualForm.CrescentSlashWave:
                {
                    if (_spec.HasEclipseHalo)
                    {
                        // Umbrisol: Anel de Eclipse negro-dourado girando na frente disparando os cortes!
                        GameObject ring = new GameObject("UmbrisolEclipseHalo");
                        ring.transform.SetParent(transform, false);
                        MeshFilter mf = ring.AddComponent<MeshFilter>();
                        mf.sharedMesh = ProceduralSpellMeshCache.GetAccretionDiskMesh();
                        MeshRenderer mr = ring.AddComponent<MeshRenderer>();
                        mr.sharedMaterial = GetSharedVortexMaterial();
                        mr.shadowCastingMode = ShadowCastingMode.Off;
                        mr.receiveShadows = false;
                        ApplyVortexMpb(mr, _spec.PrimaryColor * 2.2f, _spec.SecondaryColor * 1.8f, 3.6f, 0.2f, 0.85f);
                        _eclipseHaloRing = ring.transform;
                    }
                    break;
                }

                // ---- C. METRALHADORA DE MINI-CÍRCULOS (3 a 5 círculos ao redor dos ombros!) ----
                case FluxVisualForm.CircleBarrageGatling:
                {
                    int n = Mathf.Clamp(_spec.SubCount, 3, 5);
                    _gatlingCircles = new Transform[n];
                    for (int i = 0; i < n; i++)
                    {
                        GameObject cRoot = new GameObject($"GatlingCircle_{i}");
                        LuminousAoECircleBuilder.CreateZoltraakBloomCircle(
                            cRoot.transform, "Circle", radius: 0.58f, i % 2 == 0 ? _spec.PrimaryColor : _spec.SecondaryColor, intensity: 1.75f);
                        _gatlingCircles[i] = cRoot.transform;
                    }
                    break;
                }

                // ---- D. FILEIRA DE GÊISERES / PILARES / CHAMAS NO SOLO ----
                case FluxVisualForm.GroundGeyserTrail:
                {
                    // Linha guia brilhante rasteira no chão mostrando a fissura sendo aberta
                    _coreLine = CreateLine("GeyserGroundFissure", _spec.HasDarkCore ? alphaMat : addMat, _spec.PrimaryColor * 1.4f);
                    if (_spec.HasCentralBeam)
                    {
                        _outerLine = CreateLine("GeyserSolarLance", addMat, coreCol);
                    }
                    break;
                }

                // ---- E. ASTRO PORTÁTIL GUIADO (Mini-Sol / Buraco Negro / Esfera Hidrotermal / Orbe Gravis) ----
                case FluxVisualForm.GuidedCelestialOrb:
                {
                    GameObject orbRoot = new GameObject($"GuidedCelestialOrb_{_spec.FluxName}");
                    orbRoot.transform.position = _guidedOrbPos;
                    _guidedOrbRoot = orbRoot.transform;

                    float orbDiam = _spec.CircleTier >= 3 ? 2.85f : (_spec.CircleTier == 2 ? 2.10f : 1.45f);
                    bool useBlenderSingularity = _spec.HasDarkCore || (_spec.HasGravisLensing && _spec.CircleTier == 1);
                    if (useBlenderSingularity)
                    {
                        // Buraco Negro Gargantua portátil (Eventus, Infernus, Nihil, Gravis) com malhas 3D do Blender + lente!
                        SingularityVisualBuilder.BuildSingularity(
                            _guidedOrbRoot, _profile, null,
                            baseRadius: orbDiam * 0.95f,
                            hoverHeight: 0f,
                            addGroundCircle: false,
                            compactMode: true);
                    }
                    else
                    {
                        // Estrela Colapsante 3D Blender (Sideralis 2+5+7, Stella 2+7, Fervor 1+2+7) com arcos solares + Supernova no fim!
                        CollapsingStarVisualBuilder.StarParts starParts = CollapsingStarVisualBuilder.BuildCollapsingStar(
                            _guidedOrbRoot, _profile, null, _spec,
                            baseRadius: orbDiam * 1.25f,
                            hoverHeight: 0f,
                            addGroundCircle: false,
                            compactMode: true,
                            owner: _owner);
                        _guidedStarAnim = starParts.Animator;
                    }

                    // Link fino (ou cilindro preto em Eventus) conectando o cajado ao Astro Guiado
                    if (_spec.HasCentralBeam && _spec.HasDarkCore)
                    {
                        _alignedBlackCylinder = CreateCylinderLayer("EventusBlackBeamLink", GetSharedSingularityMaterial());
                        ApplySingularityMpb(_alignedBlackCylinder.GetComponent<Renderer>(), _spec.PrimaryColor * 2.8f, 2.4f);
                    }
                    _coreLine = CreateLine("OrbTetherCore", addMat, coreCol);
                    _outerLine = CreateLine("OrbTetherOuter", addMat, new Color(_spec.PrimaryColor.r, _spec.PrimaryColor.g, _spec.PrimaryColor.b, 0.42f));

                    // Partículas emanando da própria esfera guiada (chamas / vapor / faíscas)
                    Material psMat = _spec.ParticleKind == FluxParticleKind.Fire
                        ? SpellElementFlyweight.GetSharedFireMaterial()
                        : (_spec.ParticleKind == FluxParticleKind.Smoke ? SpellElementFlyweight.GetSharedSmokeMaterial() : addMat);
                    _primaryPs = CreateWorldSpaceParticles("OrbCoronaParticles", psMat,
                        rate: 65f, speedMin: 2.5f, speedMax: 7.5f, sizeMin: 0.65f, sizeMax: 1.65f,
                        angle: 65f, lifeMin: 0.45f, lifeMax: 0.85f, gravity: -0.2f, _spec.PrimaryColor, _spec.SecondaryColor, expand: true, sphereShape: true, shapeRadius: orbDiam * 0.45f);

                    // Solo Gravis: arranca um bloco de pedra para orbitar a esfera e arremessar no fim!
                    if (_spec.CircleTier == 1)
                    {
                        SpawnSoloGravisBoulder();
                    }
                    break;
                }

                // ---- F. NUVEM DE TEMPESTADE GUIADA ACIMA DA MIRA ----
                case FluxVisualForm.GuidedStormCloud:
                {
                    GameObject cloud = new GameObject($"GuidedStormCloud_{_spec.FluxName}");
                    // Expansão de Domínio / Santuário Portátil de 4 Monólitos Guiado pela Mira (Ideia 2)!
                    Vector3 groundPt = SampleGroundUnder(_origin + _dir * 12f);
                    cloud.transform.position = groundPt;
                    _stormCloudPos = groundPt + Vector3.up * 5.0f;
                    _stormCloudRoot = cloud.transform;

                    StormVisualBuilder.StormParts stormParts = StormVisualBuilder.BuildStormDomain(
                        _stormCloudRoot, _profile, pentaSpec: null, fluxSpec: _spec,
                        baseRadius: _spec.BeamRadius * (_spec.CircleTier >= 3 ? 1.55f : 1.15f),
                        compactGuidedMode: true,
                        owner: _owner);
                    _guidedStormAnim = stormParts != null ? stormParts.DynamicAnimator : null;
                    break;
                }

                // ---- G. BROCA / FURADEIRA ESPIRAL PERFURANTE ----
                case FluxVisualForm.SpiralDrillTunnel:
                {
                    _multiLines = new[]
                    {
                        CreateLine("DrillStrand_0", _spec.HasDarkCore ? alphaMat : addMat, _spec.PrimaryColor * (_spec.HasDarkCore ? 1f : 1.6f)),
                        CreateLine("DrillStrand_1", addMat, _spec.SecondaryColor * 1.55f),
                        CreateLine("DrillStrand_2", addMat, Color.Lerp(_spec.PrimaryColor, Color.white, 0.45f) * 1.6f)
                    };
                    if (_spec.HasCentralBeam)
                        _coreLine = CreateLine("DrillCentralBeam", addMat, coreCol);

                    // Ponta de broca cônica girando estritamente no eixo +Z!
                    GameObject tip = new GameObject("SpiralDrillTip");
                    tip.transform.SetParent(transform, false);
                    MeshFilter mf = tip.AddComponent<MeshFilter>();
                    mf.sharedMesh = ProceduralSpellMeshCache.GetCrystalSpikeMesh();
                    MeshRenderer mr = tip.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = _spec.HasDarkCore ? GetSharedSingularityMaterial() : GetSharedCrystalMaterial();
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    if (_spec.HasDarkCore) ApplySingularityMpb(mr, _spec.PrimaryColor * 2.8f, 2.0f);
                    else ApplyRockOrCrystalMpb(mr, true, _spec.PrimaryColor, _spec.SecondaryColor);
                    _drillTipCone = tip.transform;

                    BuildAdvancingRings(count: 5, _spec.PrimaryColor * 1.5f, _spec.SecondaryColor * 1.4f);
                    break;
                }

                // ---- H. ONDA / TSUNAMI RASTEIRO 3D ----
                case FluxVisualForm.GroundTidalWave:
                {
                    // As ondas 3D (GetTidalWaveMesh) são lançadas periodicamente no UpdateActiveArchetype!
                    // + spray leve saindo da varinha em direção à base da onda
                    Material sprayMat = _spec.ParticleKind == FluxParticleKind.Fire
                        ? SpellElementFlyweight.GetSharedFireMaterial()
                        : SpellElementFlyweight.GetSharedFluidMaterial();
                    _primaryPs = CreateWorldSpaceParticles("WaveLaunchSpray", sprayMat,
                        rate: 55f, speedMin: 14f, speedMax: 20f, sizeMin: 0.45f, sizeMax: 1.05f,
                        angle: 16f, lifeMin: 0.38f, lifeMax: 0.65f, gravity: 1.15f, _spec.PrimaryColor, _spec.SecondaryColor, expand: true);
                    break;
                }

                // ---- I. TENTÁCULOS VIVOS / TEIA DE RELÂMPAGOS ----
                case FluxVisualForm.LivingTendrilsWeb:
                {
                    int n = Mathf.Clamp(_spec.SubCount, 3, 5);
                    _multiLines = new LineRenderer[n];
                    for (int i = 0; i < n; i++)
                    {
                        bool dark = _spec.HasDarkCore && (i % 2 == 1 || !_spec.HasLightningArcs);
                        Color col = dark ? new Color(0.10f, 0.03f, 0.20f, 0.94f) : (i % 2 == 0 ? _spec.PrimaryColor * 1.75f : _spec.SecondaryColor * 1.65f);
                        LineRenderer lr = CreateLine($"TendrilOrBolt_{i}", dark ? alphaMat : addMat, col);
                        if (!_spec.HasLightningArcs)
                        {
                            // Tentáculo grosso na base, fino chicoteando na ponta!
                            lr.widthCurve = new AnimationCurve(new Keyframe(0f, 1.0f), new Keyframe(0.6f, 0.62f), new Keyframe(1f, 0.14f));
                        }
                        _multiLines[i] = lr;
                    }
                    if (_spec.HasCentralBeam)
                        _coreLine = CreateLine("TendrilCentralLance", addMat, coreCol);
                    break;
                }

                // ---- J. FEIXE CORTANTE 3D BLENDER / TRIDENTE PRISMÁTICO / RAILGUN ----
                case FluxVisualForm.PrismaticCuttingBeam:
                {
                    if (_spec.IsPrismTrident)
                    {
                        _aimedBeamHandles = new AimedBeamHandle[3];
                        for (int i = 0; i < 3; i++)
                        {
                            _aimedBeamHandles[i] = BeamVisualBuilder.BuildAimedBeam(
                                transform, _profile, _spec, _spec.BeamRadius, isSecondaryTridentBranch: i != 1);
                        }
                    }
                    else
                    {
                        _aimedBeamHandles = new[]
                        {
                            BeamVisualBuilder.BuildAimedBeam(transform, _profile, _spec, _spec.BeamRadius, isSecondaryTridentBranch: false)
                        };
                        // Linha auxiliar leve caso Lux solo reflita em gelo/cristal!
                        if (_spec.CircleTier == 1)
                        {
                            _coreLine = CreateLine("LuxReflectSegment", addMat, coreCol);
                            _coreLine.enabled = false;
                        }
                    }

                    if (_spec.HasLightningArcs)
                    {
                        _multiLines = new[]
                        {
                            CreateLine("RailLightning_A", addMat, _spec.PrimaryColor * 1.8f),
                            CreateLine("RailLightning_B", addMat, _spec.SecondaryColor * 1.7f)
                        };
                    }
                    break;
                }

                // ---- K. CORTINA ETÉREA / AURORA BOREAL ----
                case FluxVisualForm.EtherealAuroraCurtain:
                {
                    int ribbons = Mathf.Clamp(_spec.SubCount, 3, 4);
                    _multiLines = new LineRenderer[ribbons];
                    for (int i = 0; i < ribbons; i++)
                    {
                        Color col = i == 0 ? _spec.PrimaryColor : (i == 1 ? _spec.SecondaryColor : Color.Lerp(_spec.PrimaryColor, _spec.SecondaryColor, 0.5f));
                        col.a = _spec.HasDarkCore ? 0.72f : 0.52f;
                        LineRenderer rb = CreateLine($"AuroraCurtain_{i}", _spec.HasDarkCore ? alphaMat : addMat, col * (_spec.HasDarkCore ? 1f : 1.35f));
                        rb.widthCurve = new AnimationCurve(new Keyframe(0f, 0.35f), new Keyframe(0.5f, 1.0f), new Keyframe(1f, 0.65f));
                        _multiLines[i] = rb;
                    }
                    if (_spec.HasCentralBeam)
                    {
                        _coreLine = CreateLine("AuroraCoreBeam", addMat, coreCol);
                    }
                    Material fallMat = _spec.ParticleKind == FluxParticleKind.Smoke
                        ? SpellElementFlyweight.GetSharedSmokeMaterial()
                        : SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
                    _primaryPs = CreateWorldSpaceParticles("AuroraFallingMist", fallMat,
                        rate: 65f, speedMin: 12f, speedMax: 22f, sizeMin: 0.45f, sizeMax: 1.35f,
                        angle: 14f, lifeMin: 0.55f, lifeMax: 1.05f, gravity: _spec.ParticleKind == FluxParticleKind.Smoke ? -0.18f : 0.45f,
                        _spec.PrimaryColor, _spec.SecondaryColor, expand: true);
                    break;
                }

                // ---- L. LANÇA-CHAMAS CLÁSSICO (EXCLUSIVO IGNIS SOLO!) ----
                case FluxVisualForm.ClassicFlamethrower:
                {
                    _primaryPs = CreateWorldSpaceParticles("IgnisFlamethrowerFire", SpellElementFlyweight.GetSharedFireMaterial(),
                        rate: 115f, speedMin: 18f, speedMax: 28f, sizeMin: 0.65f, sizeMax: 1.65f,
                        angle: 12f, lifeMin: 0.48f, lifeMax: 0.85f, gravity: -0.18f,
                        Color.Lerp(_spec.PrimaryColor, new Color(1f, 0.92f, 0.45f), 0.42f), _spec.SecondaryColor, expand: true);

                    _secondaryPs = CreateWorldSpaceParticles("IgnisFlamethrowerSmoke", SpellElementFlyweight.GetSharedSmokeMaterial(),
                        rate: 32f, speedMin: 14f, speedMax: 20f, sizeMin: 0.95f, sizeMax: 2.1f,
                        angle: 15f, lifeMin: 0.65f, lifeMax: 1.1f, gravity: -0.32f,
                        new Color(0.22f, 0.18f, 0.20f, 0.45f), new Color(0.15f, 0.14f, 0.16f, 0f), expand: true);
                    break;
                }
            }
        }

        // ==================== ATUALIZAÇÃO POR FRAME DOS 12 ARQUÉTIPOS ====================

        private void UpdateActiveArchetype(Vector3 endPos, bool hitWorld, RaycastHit surfHit, float dt, float pulse, float widthFade, bool allowTick)
        {
            Quaternion lookRot = ModularSpellVfxController.ComputeSafeLookRotation(_dir);
            Vector3 right = Vector3.Cross(Vector3.up, _dir);
            if (right.sqrMagnitude < 0.001f) right = Vector3.right;
            right.Normalize();
            Vector3 up = Vector3.Cross(_dir, right).normalized;

            switch (_spec.Form)
            {
                // ---- A. DRAGÃO / SERPENTE ELEMENTAL VIVO ----
                case FluxVisualForm.ElementalSerpent:
                {
                    const int segs = 28;
                    Vector3[] pts = new Vector3[segs];
                    float beamLen = _lastBeamLength;
                    // Comprimento visível estica rapidamente nos primeiros 0.45s como uma serpente dando o bote!
                    float reach = Mathf.Lerp(4f, beamLen, Mathf.Clamp01(_elapsed / 0.42f));
                    Vector3 tip = _origin + _dir * reach;

                    for (int s = 0; s < _multiLines.Length; s++)
                    {
                        float phaseOff = s * Mathf.PI;
                        float waveAmp = (_spec.CircleTier >= 3 ? 1.35f : 0.95f) * pulse;
                        float waveFreq = Mathf.Clamp(reach * 0.24f, 2.5f, 6.5f);

                        for (int i = 0; i < segs; i++)
                        {
                            float t = i / (float)(segs - 1);
                            Vector3 center = Vector3.Lerp(_origin, tip, t);
                            float env = Mathf.Sin(t * Mathf.PI * 0.92f); // 0 na mão, largo no corpo, focado na cabeça
                            float ang = t * Mathf.PI * 2f * waveFreq - _elapsed * 11.5f + phaseOff;
                            float wx = Mathf.Sin(ang) * waveAmp * env;
                            float wy = Mathf.Cos(ang * 0.85f) * (waveAmp * 0.55f) * env;
                            pts[i] = center + right * wx + up * wy;
                        }

                        _multiLines[s].positionCount = segs;
                        _multiLines[s].SetPositions(pts);
                        _multiLines[s].widthMultiplier = (_spec.CircleTier >= 3 ? 1.15f : 0.78f) * pulse;

                        if (_serpentHeads != null && s < _serpentHeads.Length && _serpentHeads[s] != null)
                        {
                            Vector3 headPos = pts[segs - 1];
                            Vector3 tangent = (pts[segs - 1] - pts[segs - 2]);
                            _serpentHeads[s].position = headPos;
                            _serpentHeads[s].rotation = ModularSpellVfxController.ComputeSafeLookRotation(tangent.sqrMagnitude > 0.001f ? tangent : _dir);
                        }
                    }

                    if (_coreLine != null) SetStraightLine(_coreLine, _origin, endPos, 0.55f * pulse, 0.65f * pulse);
                    if (_outerLine != null) SetStraightLine(_outerLine, _origin, endPos, 1.25f * pulse, 1.45f * pulse);
                    if (_primaryPs != null && _serpentHeads != null && _serpentHeads[0] != null)
                    {
                        _primaryPs.transform.position = _serpentHeads[0].position;
                        _primaryPs.transform.rotation = _serpentHeads[0].rotation;
                    }
                    break;
                }

                // ---- B. RAJADA CONTÍNUA DE CORTES MEIA-LUA (GETSUGA TENSHO!) ----
                case FluxVisualForm.CrescentSlashWave:
                {
                    if (_spec.IsVentusJetpack && _dir.y < -0.35f && _isOwnerAuthority && _ownerMage != null)
                    {
                        _ownerMage.ApplyExternalVerticalLaunch(10.5f);
                        _ownerMage.ActivateVentusFlight(0.45f, speedMult: 1.25f, initialLift: 6.5f);
                    }

                    if (_eclipseHaloRing != null)
                    {
                        _eclipseHaloRing.position = _origin + _dir * 1.1f;
                        _eclipseHaloRing.rotation = lookRot * Quaternion.AngleAxis(_elapsed * 260f, Vector3.forward) * Quaternion.Euler(90f, 0f, 0f);
                        _eclipseHaloRing.localScale = Vector3.one * (0.58f * Mathf.Clamp(widthFade, 0.1f, 1.1f));
                    }

                    _spawnCadenceTimer -= dt;
                    if (_spawnCadenceTimer <= 0f)
                    {
                        _spawnCadenceTimer = _spec.CircleTier >= 3 ? 0.14f : 0.18f;
                        SpawnFlyingCrescentSlash();
                    }
                    break;
                }

                // ---- C. METRALHADORA DE 3–5 MINI-CÍRCULOS ----
                case FluxVisualForm.CircleBarrageGatling:
                {
                    Vector3 anchor = _owner != null ? _owner.transform.position + Vector3.up * 1.55f : _origin;
                    if (_gatlingCircles != null)
                    {
                        int n = _gatlingCircles.Length;
                        for (int i = 0; i < n; i++)
                        {
                            if (_gatlingCircles[i] == null) continue;
                            float side = (i % 2 == 0) ? -1f : 1f;
                            int tier = i / 2;
                            float lat = side * (1.45f + tier * 0.72f);
                            float vert = 0.45f + tier * 0.75f + Mathf.Sin(_elapsed * 4f + i) * 0.12f;
                            float fwdOff = 0.65f + tier * 0.35f;
                            _gatlingCircles[i].position = anchor + right * lat + up * vert + _dir * fwdOff;
                            _gatlingCircles[i].rotation = lookRot * Quaternion.AngleAxis(_elapsed * (i % 2 == 0 ? 150f : -150f), Vector3.forward);
                            _gatlingCircles[i].localScale = Vector3.one * Mathf.Clamp(widthFade, 0.1f, 1.1f);
                        }
                    }

                    _spawnCadenceTimer -= dt;
                    if (_spawnCadenceTimer <= 0f && _gatlingCircles != null && _gatlingCircles.Length > 0)
                    {
                        _spawnCadenceTimer = _spec.CircleTier >= 3 ? 0.085f : 0.12f;
                        Transform emitter = _gatlingCircles[_spawnSeqIndex % _gatlingCircles.Length];
                        _spawnSeqIndex++;
                        if (emitter != null)
                        {
                            Vector3 shootDir = (endPos - emitter.position).sqrMagnitude > 1f
                                ? (endPos - emitter.position).normalized : _dir;
                            SpawnGatlingShard(emitter.position, shootDir);
                        }
                    }
                    break;
                }

                // ---- D. FILEIRA DE GÊISERES / PILARES / CHAMAS NO SOLO ----
                case FluxVisualForm.GroundGeyserTrail:
                {
                    Vector3 groundTip = SampleGroundUnder(endPos);
                    if (_coreLine != null)
                    {
                        const int fSegs = 12;
                        Vector3[] fPts = new Vector3[fSegs];
                        Vector3 startG = SampleGroundUnder((_owner != null ? _owner.transform.position : _origin) + new Vector3(_dir.x, 0f, _dir.z).normalized * 1.4f);
                        for (int i = 0; i < fSegs; i++)
                            fPts[i] = SampleGroundUnder(Vector3.Lerp(startG, groundTip, i / (float)(fSegs - 1))) + Vector3.up * 0.12f;
                        _coreLine.positionCount = fSegs;
                        _coreLine.SetPositions(fPts);
                        _coreLine.startWidth = 0.35f * pulse;
                        _coreLine.endWidth = 0.78f * pulse;
                    }
                    if (_outerLine != null)
                        SetStraightLine(_outerLine, _origin, groundTip, 0.45f * pulse, 0.55f * pulse);

                    _spawnCadenceTimer -= dt;
                    if (_spawnCadenceTimer <= 0f)
                    {
                        _spawnCadenceTimer = _spec.CircleTier >= 3 ? 0.17f : 0.22f;
                        // Brota um gêiser/pilar diretamente no ponto mirado no chão (ou avançando ao longo da linha!)
                        float progress = Mathf.Repeat(_spawnSeqIndex * 0.18f + 0.22f, 0.85f) + 0.15f;
                        _spawnSeqIndex++;
                        Vector3 startG = _owner != null ? _owner.transform.position + new Vector3(_dir.x, 0f, _dir.z).normalized * 2.0f : _origin;
                        Vector3 eruptPos = hitWorld && Vector3.Distance(_origin, groundTip) < _spec.Range * 0.95f
                            ? groundTip + right * Random.Range(-0.85f, 0.85f)
                            : SampleGroundUnder(Vector3.Lerp(startG, groundTip, progress));
                        SpawnGroundGeyserColumn(eruptPos);
                        if (_trenchPoints.Count < 24) _trenchPoints.Add(eruptPos);
                    }
                    break;
                }

                // ---- E. ASTRO PORTÁTIL GUIADO (Mini-Sol / Buraco Negro / Esfera Hidrotermal / Gravis) ----
                case FluxVisualForm.GuidedCelestialOrb:
                {
                    bool isColossalSingularity = _spec.HasDarkCore || (_spec.HasGravisLensing && _spec.CircleTier == 1);
                    float maxDist = isColossalSingularity ? (_spec.CircleTier >= 3 ? 24f : 18f) : (_spec.CircleTier >= 3 ? 14f : 10f);
                    float minDist = isColossalSingularity ? 9.5f : 3.8f;
                    float desiredDist = Mathf.Min(_lastBeamLength - 1.2f, maxDist);
                    desiredDist = Mathf.Max(minDist, desiredDist);
                    Vector3 targetOrbPos = _origin + _dir * desiredDist;
                    _guidedOrbPos = Vector3.Lerp(_guidedOrbPos, targetOrbPos, Mathf.Clamp01(dt * 9.5f));

                    if (_guidedOrbRoot != null)
                    {
                        _guidedOrbRoot.position = _guidedOrbPos;
                        if (_guidedStarAnim == null)
                        {
                            _guidedOrbRoot.localScale = Vector3.one * Mathf.Clamp(widthFade, 0.15f, 1.15f);
                            if (_guidedOrbRingA != null)
                                _guidedOrbRingA.localRotation = Quaternion.Euler(22f, _elapsed * 220f, -14f);
                            if (_guidedOrbRingB != null)
                                _guidedOrbRingB.localRotation = Quaternion.Euler(-38f, -_elapsed * 280f, 26f);
                        }
                    }

                    if (_alignedBlackCylinder != null)
                    {
                        float linkLen = Vector3.Distance(_origin, _guidedOrbPos);
                        Vector3 linkDir = (_guidedOrbPos - _origin).normalized;
                        _alignedBlackCylinder.position = (_origin + _guidedOrbPos) * 0.5f;
                        _alignedBlackCylinder.rotation = ModularSpellVfxController.ComputeSafeLookRotation(linkDir) * Quaternion.Euler(90f, 0f, 0f);
                        _alignedBlackCylinder.localScale = new Vector3(0.68f * pulse, linkLen * 0.5f, 0.68f * pulse);
                    }

                    if (_coreLine != null) SetStraightLine(_coreLine, _origin, _guidedOrbPos, 0.28f * pulse, 0.42f * pulse);
                    if (_outerLine != null) SetStraightLine(_outerLine, _origin, _guidedOrbPos, 0.65f * pulse, 0.95f * pulse);
                    if (_primaryPs != null) _primaryPs.transform.position = _guidedOrbPos;

                    if (_soloGravisBoulder != null)
                    {
                        float ang = _elapsed * 4.2f;
                        Vector3 orbitPt = _guidedOrbPos + new Vector3(Mathf.Cos(ang) * 2.2f, Mathf.Sin(ang * 1.4f) * 0.6f, Mathf.Sin(ang) * 2.2f);
                        _soloGravisBoulder.position = Vector3.Lerp(_soloGravisBoulder.position, orbitPt, Mathf.Clamp01(dt * 12f));
                    }
                    break;
                }

                // ---- F. EXPANSÃO DE DOMÍNIO PORTÁTIL GUIADA PELA MIRA (4 MONÓLITOS RÚNICOS!) ----
                case FluxVisualForm.GuidedStormCloud:
                {
                    const float hoverH = 5.0f;
                    Vector3 targetGround = SampleGroundUnder(endPos);
                    Vector3 targetCloudPos = targetGround + Vector3.up * hoverH;
                    _stormCloudPos = Vector3.Lerp(_stormCloudPos, targetCloudPos, Mathf.Clamp01(dt * 6.5f));
                    if (_stormCloudRoot != null)
                    {
                        _stormCloudRoot.position = _stormCloudPos - Vector3.up * hoverH;
                    }
                    if (widthFade < 0.85f && _guidedStormAnim != null)
                    {
                        _guidedStormAnim.BeginDissipation(0.55f);
                    }
                    break;
                }

                // ---- G. BROCA / FURADEIRA ESPIRAL PERFURANTE ----
                case FluxVisualForm.SpiralDrillTunnel:
                {
                    const int dSegs = 28;
                    Vector3[] dPts = new Vector3[dSegs];
                    float drillLen = Mathf.Min(_lastBeamLength, _spec.Range);
                    Vector3 drillEnd = _origin + _dir * drillLen;
                    float turns = Mathf.Clamp(drillLen * 0.22f, 4f, 9f);

                    for (int s = 0; s < _multiLines.Length; s++)
                    {
                        float baseAng = s * (Mathf.PI * 2f / _multiLines.Length);
                        for (int i = 0; i < dSegs; i++)
                        {
                            float t = i / (float)(dSegs - 1);
                            Vector3 c = Vector3.Lerp(_origin, drillEnd, t);
                            float ang = baseAng + t * Mathf.PI * 2f * turns - _elapsed * 22f;
                            // Formato real de BROCA: largo atrás -> afunila até uma ponta perfurante afiada!
                            float rad = _spec.BeamRadius * Mathf.Lerp(0.85f, 0.06f, Mathf.Pow(t, 1.2f)) * pulse;
                            dPts[i] = c + (right * Mathf.Cos(ang) + up * Mathf.Sin(ang)) * rad;
                        }
                        _multiLines[s].positionCount = dSegs;
                        _multiLines[s].SetPositions(dPts);
                        _multiLines[s].startWidth = 0.34f * pulse;
                        _multiLines[s].endWidth = 0.14f * pulse;
                    }

                    if (_coreLine != null) SetStraightLine(_coreLine, _origin, drillEnd, 0.45f * pulse, 0.22f * pulse);

                    if (_drillTipCone != null)
                    {
                        _drillTipCone.position = drillEnd - _dir * 1.4f;
                        // Ponta +Y alinhada para +Z e girando APENAS no eixo +Z!
                        _drillTipCone.rotation = lookRot * Quaternion.AngleAxis(_elapsed * 720f, Vector3.forward) * Quaternion.Euler(90f, 0f, 0f);
                        float tipSz = _spec.BeamRadius * 0.65f * pulse;
                        _drillTipCone.localScale = new Vector3(tipSz, tipSz * 2.2f, tipSz);
                    }

                    UpdateAdvancingRings(lookRot, drillLen, widthFade);
                    break;
                }

                // ---- H. ONDA / TSUNAMI RASTEIRO 3D ----
                case FluxVisualForm.GroundTidalWave:
                {
                    if (_primaryPs != null)
                    {
                        _primaryPs.transform.position = _origin;
                        _primaryPs.transform.rotation = lookRot;
                    }

                    _spawnCadenceTimer -= dt;
                    if (_spawnCadenceTimer <= 0f)
                    {
                        _spawnCadenceTimer = _spec.CircleTier >= 3 ? 0.34f : 0.42f;
                        SpawnRollingTidalWave();
                    }
                    break;
                }

                // ---- I. 3–5 TENTÁCULOS VIVOS / TEIA DE RELÂMPAGOS ----
                case FluxVisualForm.LivingTendrilsWeb:
                {
                    FindEnemiesInCone(_origin, _dir, _spec.Range, 36f, _tendrilTargets);
                    const int tSegs = 18;
                    Vector3[] pts = new Vector3[tSegs];
                    int n = _multiLines.Length;

                    for (int s = 0; s < n; s++)
                    {
                        Vector3 targetPt;
                        if (s < _tendrilTargets.Count && _tendrilTargets[s] != null)
                        {
                            targetPt = _tendrilTargets[s].transform.position + Vector3.up * 1.05f;
                        }
                        else
                        {
                            float fanAng = ((s / (float)Mathf.Max(1, n - 1)) - 0.5f) * 24f;
                            Vector3 fDir = Quaternion.AngleAxis(fanAng, up) * _dir;
                            targetPt = _origin + fDir * Mathf.Min(_lastBeamLength, _spec.Range * 0.85f);
                        }

                        if (_spec.HasLightningArcs)
                        {
                            float amp = _spec.BeamRadius * 0.55f;
                            for (int i = 0; i < tSegs; i++)
                            {
                                float t = i / (float)(tSegs - 1);
                                Vector3 p = Vector3.Lerp(_origin, targetPt, t);
                                if (i > 0 && i < tSegs - 1)
                                {
                                    float jx = Mathf.Sin(Time.time * 62f + i * 4.7f + s * 2.9f) * amp;
                                    float jy = Mathf.Cos(Time.time * 54f + i * 3.3f + s * 1.7f) * amp;
                                    p += right * jx + up * jy;
                                }
                                pts[i] = p;
                            }
                            _multiLines[s].widthMultiplier = 0.24f * pulse;
                        }
                        else
                        {
                            // Tentáculos orgânicos serpenteando e chicoteando!
                            float dist = Vector3.Distance(_origin, targetPt);
                            Vector3 ctrl = Vector3.Lerp(_origin, targetPt, 0.5f)
                                + right * (Mathf.Sin(_elapsed * 6.5f + s * 1.9f) * dist * 0.16f)
                                + up * (Mathf.Cos(_elapsed * 5.2f + s * 2.3f) * dist * 0.12f + 0.8f);
                            for (int i = 0; i < tSegs; i++)
                            {
                                float t = i / (float)(tSegs - 1);
                                float inv = 1f - t;
                                pts[i] = inv * inv * _origin + 2f * inv * t * ctrl + t * t * targetPt;
                            }
                            _multiLines[s].widthMultiplier = (_spec.CircleTier >= 3 ? 0.62f : 0.40f) * pulse;
                        }
                        _multiLines[s].positionCount = tSegs;
                        _multiLines[s].SetPositions(pts);
                    }

                    if (_coreLine != null) SetStraightLine(_coreLine, _origin, endPos, 0.42f * pulse, 0.52f * pulse);
                    break;
                }

                // ---- J. FEIXE CORTANTE 3D BLENDER / TRIDENTE PRISMÁTICO / RAILGUN ----
                case FluxVisualForm.PrismaticCuttingBeam:
                {
                    if (_spec.IsPrismTrident && _aimedBeamHandles != null && _aimedBeamHandles.Length >= 3)
                    {
                        float[] angles = { -10f, 0f, 10f };
                        for (int i = 0; i < 3; i++)
                        {
                            if (_aimedBeamHandles[i] == null) continue;
                            Vector3 bDir = Quaternion.AngleAxis(angles[i], up) * _dir;
                            float bLen = _spec.Range;
                            if (Physics.Raycast(_origin, bDir, out RaycastHit bh, _spec.Range, ~0, QueryTriggerInteraction.Ignore))
                            {
                                if (bh.collider.GetComponentInParent<CombatantIdentity>() == null)
                                    bLen = bh.distance;
                            }
                            _aimedBeamHandles[i].UpdateAim(_origin, bDir, bLen, widthFade, dt);
                        }
                    }
                    else if (_aimedBeamHandles != null && _aimedBeamHandles.Length > 0 && _aimedBeamHandles[0] != null)
                    {
                        _aimedBeamHandles[0].UpdateAim(_origin, _dir, _lastBeamLength, widthFade, dt);

                        // Lux solo reflete em gelo/cristal com segmento extra refletido!
                        if (_coreLine != null)
                        {
                            if (_spec.CircleTier == 1 && hitWorld && VoxelSurfaceStateManager.IsReflectiveSurfaceAt(surfHit.point, surfHit.collider))
                            {
                                Vector3 refl = Vector3.Reflect(_dir, surfHit.normal).normalized;
                                Vector3 bEnd = surfHit.point + refl * (_spec.Range * 0.65f);
                                if (Physics.Raycast(surfHit.point + surfHit.normal * 0.1f, refl, out RaycastHit rh, _spec.Range * 0.65f, ~0, QueryTriggerInteraction.Ignore))
                                    bEnd = rh.point;
                                _coreLine.enabled = true;
                                SetStraightLine(_coreLine, surfHit.point, bEnd, 0.32f * pulse, 0.24f * pulse);
                            }
                            else
                            {
                                _coreLine.enabled = false;
                            }
                        }
                    }

                    if (_spec.HasLightningArcs && _multiLines != null)
                    {
                        const int segs = 16;
                        Vector3[] pts = new Vector3[segs];
                        for (int s = 0; s < _multiLines.Length; s++)
                        {
                            for (int i = 0; i < segs; i++)
                            {
                                float t = i / (float)(segs - 1);
                                Vector3 p = Vector3.Lerp(_origin, endPos, t);
                                if (i > 0 && i < segs - 1)
                                    p += right * (Mathf.Sin(Time.time * 58f + i * 4f + s * 3f) * 0.85f)
                                       + up * (Mathf.Cos(Time.time * 52f + i * 3f + s * 2f) * 0.85f);
                                pts[i] = p;
                            }
                            _multiLines[s].positionCount = segs;
                            _multiLines[s].SetPositions(pts);
                            _multiLines[s].widthMultiplier = 0.20f * pulse;
                        }
                    }

                    _machRingTimer -= dt;
                    if (_spec.IsRailgunRings && _machRingTimer <= 0f)
                    {
                        _machRingTimer = 0.28f;
                        AnimeImpactFX.SpawnFlightMachRing(_origin + _dir * 2.2f, _dir, _spec.PrimaryColor * 2.0f, _spec.BeamRadius * 0.85f);
                    }
                    break;
                }

                // ---- K. CORTINA ETÉREA / AURORA BOREAL ----
                case FluxVisualForm.EtherealAuroraCurtain:
                {
                    const int aSegs = 24;
                    Vector3[] pts = new Vector3[aSegs];
                    float curtainLen = Mathf.Min(_lastBeamLength, _spec.Range);
                    Vector3 curtainEnd = _origin + _dir * curtainLen;

                    for (int s = 0; s < _multiLines.Length; s++)
                    {
                        float liftBase = (s - 1) * 0.95f + 0.95f;
                        for (int i = 0; i < aSegs; i++)
                        {
                            float t = i / (float)(aSegs - 1);
                            Vector3 p = Vector3.Lerp(_origin, curtainEnd, t);
                            float waveX = Mathf.Sin(t * 10f - _elapsed * 6.5f + s * 2.1f) * (1.25f * pulse);
                            float waveY = liftBase + Mathf.Cos(t * 7f - _elapsed * 4.5f + s) * 0.55f;
                            pts[i] = p + right * waveX + up * waveY;
                        }
                        _multiLines[s].positionCount = aSegs;
                        _multiLines[s].SetPositions(pts);
                        _multiLines[s].widthMultiplier = (_spec.CircleTier >= 3 ? 1.35f : 0.95f) * pulse;
                    }

                    if (_coreLine != null) SetStraightLine(_coreLine, _origin, endPos, 0.40f * pulse, 0.50f * pulse);
                    if (_primaryPs != null)
                    {
                        _primaryPs.transform.position = _origin + _dir * 0.6f;
                        _primaryPs.transform.rotation = lookRot;
                    }
                    break;
                }

                // ---- L. LANÇA-CHAMAS CLÁSSICO (EXCLUSIVO IGNIS SOLO!) ----
                case FluxVisualForm.ClassicFlamethrower:
                {
                    if (_primaryPs != null)
                    {
                        _primaryPs.transform.position = _origin + _dir * 0.25f;
                        _primaryPs.transform.rotation = lookRot;
                    }
                    if (_secondaryPs != null)
                    {
                        _secondaryPs.transform.position = _origin + _dir * 0.45f;
                        _secondaryPs.transform.rotation = lookRot;
                    }
                    break;
                }
            }
        }

        // ==================== SPAWNERS DE PROJÉTEIS/ONDA/GÊISER/RAIO DOS ARQUÉTIPOS ====================

        private void SpawnFlyingCrescentSlash()
        {
            float[] tiltAngles = { -28f, 28f, 0f, 52f, -52f };
            float tilt = tiltAngles[_spawnSeqIndex % tiltAngles.Length];
            _spawnSeqIndex++;

            GameObject go = new GameObject($"FluxCrescentSlash_{_spec.FluxName}");
            go.transform.position = _origin + _dir * 1.15f;
            Quaternion rot = ModularSpellVfxController.ComputeSafeLookRotation(_dir) * Quaternion.AngleAxis(tilt, Vector3.forward);
            go.transform.rotation = rot;
            float sz = _spec.CircleTier >= 3 ? 1.85f : (_spec.CircleTier == 2 ? 1.25f : 0.95f);
            go.transform.localScale = new Vector3(sz, sz, sz * 1.15f);

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = ProceduralSpellMeshCache.GetCrescentSlashMesh();
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _spec.HasDarkCore ? GetSharedSingularityMaterial() : GetSharedVortexMaterial();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            if (_spec.HasDarkCore)
                ApplySingularityMpb(mr, _spec.PrimaryColor * 3.0f, 1.6f);
            else
                ApplyVortexMpb(mr, _spec.PrimaryColor * 2.0f, _spec.SecondaryColor * 1.6f, 0.5f, -3.5f, 0.92f);

            float speed = _spec.CircleTier >= 3 ? 44f : 34f;
            var mover = go.AddComponent<FluxLinearProjectileVisual>();
            mover.Configure(_dir * speed, life: _spec.Range / speed, _spec.PrimaryColor, spinForward: 0f, _spec.HasLuxCutting, _owner);
        }

        private void SpawnGatlingShard(Vector3 pos, Vector3 shootDir)
        {
            GameObject go = new GameObject($"FluxGatlingShard_{_spec.FluxName}");
            go.transform.position = pos;
            // Spike tem ponta em +Y -> alinha +Y para +Z (direção de voo)
            go.transform.rotation = ModularSpellVfxController.ComputeSafeLookRotation(shootDir) * Quaternion.Euler(90f, 0f, 0f);
            float sz = _spec.CircleTier >= 3 ? 0.62f : 0.45f;
            go.transform.localScale = new Vector3(sz, sz * 2.4f, sz);

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = ProceduralSpellMeshCache.GetCrystalSpikeMesh();
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            bool isCrystal = _spec.GroundSpikes == FluxGroundSpikeType.Crystal || _spec.GroundSpikes == FluxGroundSpikeType.Ice;
            mr.sharedMaterial = isCrystal ? GetSharedCrystalMaterial() : GetSharedSolidRockMaterial();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            ApplyRockOrCrystalMpb(mr, isCrystal, _spec.PrimaryColor, _spec.SecondaryColor);

            float speed = _spec.CircleTier >= 3 ? 48f : 38f;
            var mover = go.AddComponent<FluxLinearProjectileVisual>();
            mover.Configure(shootDir * speed, life: _spec.Range / speed, _spec.PrimaryColor, spinForward: 540f, _spec.HasLuxCutting, _owner);
        }

        private void SpawnGroundGeyserColumn(Vector3 groundPos)
        {
            // 1. Estaca/Pilar 3D emergindo do solo (Terra, Crysta, Seismos, Barathrum, Avernus)
            if (_spec.GroundSpikes != FluxGroundSpikeType.None)
            {
                int spikes = _spec.CircleTier >= 3 ? 2 : 1;
                for (int i = 0; i < spikes; i++)
                {
                    Vector3 p = groundPos + new Vector3(Random.Range(-0.7f, 0.7f), 0f, Random.Range(-0.7f, 0.7f));
                    SpawnSweptGroundSpike(p, Vector3.up, _spec.GroundSpikes);
                }
            }

            // 2. Coluna vertical de fogo / vapor / magma explodindo pra cima!
            if (_spec.IsFlameGeyser || _spec.GroundSpikes == FluxGroundSpikeType.None)
            {
                GameObject col = new GameObject($"GroundGeyserBurst_{_spec.FluxName}");
                col.SetActive(false);
                col.transform.position = groundPos + Vector3.up * 0.15f;
                col.transform.rotation = Quaternion.LookRotation(Vector3.up, Vector3.forward);

                ParticleSystem ps = col.AddComponent<ParticleSystem>();
                var main = ps.main;
                main.playOnAwake = false;
                main.loop = false;
                main.duration = 0.55f;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(11f, 18f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.75f, 1.85f);
                main.startColor = _spec.PrimaryColor;
                main.maxParticles = 32;
                var em = ps.emission;
                em.rateOverTime = 0f;
                em.SetBursts(new[] { new ParticleSystem.Burst(0f, 18) });
                var sh = ps.shape;
                sh.shapeType = ParticleSystemShapeType.Cone;
                sh.angle = 12f;
                sh.radius = 0.55f;
                ParticleSystemRenderer psr = col.GetComponent<ParticleSystemRenderer>();
                if (psr != null)
                {
                    psr.sharedMaterial = _spec.ParticleKind == FluxParticleKind.Smoke
                        ? SpellElementFlyweight.GetSharedSmokeMaterial()
                        : SpellElementFlyweight.GetSharedFireMaterial();
                    psr.shadowCastingMode = ShadowCastingMode.Off;
                    psr.receiveShadows = false;
                }
                col.SetActive(true);
                ps.Play(true);
                Destroy(col, 1.6f);

                AnimeImpactFX.SpawnFlightMachRing(groundPos + Vector3.up * 0.25f, Vector3.up, _spec.PrimaryColor * 2.0f, 1.35f);
            }
        }

        private void SpawnCloudDownwardStrike(Vector3 cloudCenter)
        {
            Vector3 strikeTop = cloudCenter + new Vector3(Random.Range(-2.6f, 2.6f), -0.4f, Random.Range(-2.6f, 2.6f));
            Vector3 strikeGround = SampleGroundUnder(strikeTop);

            if (_spec.HasLightningArcs)
            {
                // Raio vertical ziguezagueante caindo da nuvem!
                GameObject bolt = new GameObject("CloudLightningStrike");
                LineRenderer lr = bolt.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
                lr.shadowCastingMode = ShadowCastingMode.Off;
                lr.startColor = Color.Lerp(_spec.PrimaryColor, Color.white, 0.6f) * 2.0f;
                lr.endColor = _spec.SecondaryColor * 1.8f;
                lr.startWidth = 0.32f;
                lr.endWidth = 0.14f;
                const int segs = 10;
                lr.positionCount = segs;
                for (int i = 0; i < segs; i++)
                {
                    float t = i / (float)(segs - 1);
                    Vector3 p = Vector3.Lerp(strikeTop, strikeGround, t);
                    if (i > 0 && i < segs - 1)
                        p += new Vector3(Random.Range(-0.75f, 0.75f), 0f, Random.Range(-0.75f, 0.75f));
                    lr.SetPosition(i, p);
                }
                Destroy(bolt, 0.18f);
                AnimeImpactFX.SpawnFlightMachRing(strikeGround + Vector3.up * 0.18f, Vector3.up, _spec.SecondaryColor * 2.2f, 1.55f);
            }
            else
            {
                // Explosão ácida / combustão de enxofre no chão abaixo da nuvem!
                AnimeImpactFX.SpawnFlightMachRing(strikeGround + Vector3.up * 0.18f, Vector3.up, _spec.PrimaryColor * 1.8f, 1.75f);
                if (_spec.IsFlameGeyser) SpawnGroundGeyserColumn(strikeGround);
            }
        }

        private void SpawnRollingTidalWave()
        {
            Vector3 flatFwd = new Vector3(_dir.x, 0f, _dir.z);
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
            flatFwd.Normalize();

            Vector3 startPos = SampleGroundUnder((_owner != null ? _owner.transform.position : _origin) + flatFwd * 2.1f);
            GameObject wave = new GameObject($"FluxRollingWave_{_spec.FluxName}");
            wave.transform.position = startPos;
            wave.transform.rotation = Quaternion.LookRotation(flatFwd, Vector3.up);
            float wScale = _spec.CircleTier >= 3 ? 1.65f : (_spec.CircleTier == 2 ? 1.25f : 0.95f);
            wave.transform.localScale = new Vector3(wScale, wScale * 0.95f, wScale * 1.1f);

            MeshFilter mf = wave.AddComponent<MeshFilter>();
            mf.sharedMesh = ProceduralSpellMeshCache.GetTidalWaveMesh();
            MeshRenderer mr = wave.AddComponent<MeshRenderer>();
            bool isViscous = _spec.ParticleKind == FluxParticleKind.Fluid;
            mr.sharedMaterial = isViscous ? GetSharedViscousMaterial() : GetSharedVortexMaterial();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;

            if (isViscous)
                ApplyRockOrCrystalMpb(mr, false, _spec.PrimaryColor, _spec.SecondaryColor);
            else
                ApplyVortexMpb(mr, _spec.PrimaryColor * 1.65f, _spec.SecondaryColor * 1.35f, 0.8f, -2.5f, 0.88f);

            float speed = _spec.CircleTier >= 3 ? 22f : 18f;
            var surfer = wave.AddComponent<FluxGroundWaveMover>();
            surfer.Configure(flatFwd * speed, life: _spec.Range / speed);
        }

        private void SpawnSoloGravisBoulder()
        {
            GameObject blk = GameObject.CreatePrimitive(PrimitiveType.Cube);
            blk.name = "GravisSoloOrbitBoulder";
            blk.transform.position = _guidedOrbPos;
            blk.transform.localScale = Vector3.one * 0.85f;
            Collider c = blk.GetComponent<Collider>();
            if (c != null) c.isTrigger = true;
            MeshRenderer mr = blk.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = GetSharedSolidRockMaterial();
                mr.shadowCastingMode = ShadowCastingMode.Off;
                ApplyRockOrCrystalMpb(mr, false, new Color(0.45f, 0.36f, 0.56f, 1f), _spec.PrimaryColor);
            }
            _soloGravisBoulder = blk.AddComponent<Rigidbody>();
            _soloGravisBoulder.useGravity = false;
            _soloGravisBoulder.angularVelocity = new Vector3(2.4f, 3.6f, 1.8f);
        }

        private void LaunchSoloGravisBoulder()
        {
            if (_soloGravisBoulder == null) return;
            _soloGravisBoulder.useGravity = true;
            _soloGravisBoulder.linearVelocity = _dir * 28f + Vector3.up * 2.5f;
            var shrapnel = _soloGravisBoulder.gameObject.AddComponent<MagicWorld.Magic.Execution.Fields.GravityShrapnelProjectile>();
            shrapnel.Initialize(_owner, _profile, damage: 22f, lifeSeconds: 3.5f);
            _soloGravisBoulder = null;
        }

        // ==================== INTERAÇÕES DE COMBATE, CORTE DE LUX & MUNDO ====================

        private void EvaluateGlobalTickInteractions(Vector3 focalTip, Vector3 endPos, bool hitWorld, RaycastHit surfHit)
        {
            float hitRadius = Mathf.Max(1.35f, _spec.BeamRadius * 0.92f);

            // 1. Regra de Lux (ou Eclipsa): corta e destrói magias/escudos/projéteis inimigos no caminho!
            if (_spec.HasLuxCutting)
            {
                SliceEnemySpellsAlongBeam(_origin, endPos, hitRadius + 0.55f);
            }

            // 2B. Campo gravitacional intenso em FLUX com Gravis: puxa TODAS as magias próximas e TODOS os jogadores (incluindo o próprio conjurador!)
            if (_spec.PullsInward || _spec.HasGravisLensing)
            {
                float gravRadius = Mathf.Clamp(_spec.BeamRadius * 4.2f, 15f, 28f);
                float gravPull = _spec.CircleTier >= 3 ? 24f : 17f;
                int gCount = Physics.OverlapSphereNonAlloc(focalTip, gravRadius, _overlapBuf, ~0, QueryTriggerInteraction.Collide);
                _tickHitIds.Clear();
                for (int i = 0; i < gCount; i++)
                {
                    Collider gc = _overlapBuf[i];
                    if (gc == null) continue;

                    ModularProjectileDriver mp = gc.GetComponentInParent<ModularProjectileDriver>();
                    if (mp != null && mp.IsClashActive)
                    {
                        Vector3 toCore = focalTip - mp.transform.position;
                        if (toCore.magnitude < 1.65f) mp.ShatterFromClash(focalTip);
                        else if (toCore.sqrMagnitude > 0.01f) mp.DeflectOutward(toCore.normalized);
                        continue;
                    }

                    SpellProjectile sp = gc.GetComponentInParent<SpellProjectile>();
                    if (sp != null)
                    {
                        Vector3 toCore = focalTip - sp.transform.position;
                        if (toCore.sqrMagnitude > 0.01f) sp.DeflectOutward(toCore.normalized);
                        continue;
                    }

                    CombatantIdentity cid = gc.GetComponentInParent<CombatantIdentity>();
                    if (cid != null && _tickHitIds.Add(cid.gameObject.GetHashCode()))
                    {
                        Vector3 toCore = focalTip - (cid.transform.position + Vector3.up * 0.9f);
                        float dist = toCore.magnitude;
                        bool isSelf = cid == _owner;
                        float minDist = isSelf ? 2.4f : 1.35f;
                        if (dist > minDist)
                        {
                            float mult = isSelf ? 0.65f : 1.0f;
                            float inv = Mathf.Clamp(gravRadius / Mathf.Max(2.0f, dist), 0.7f, 2.6f);
                            Vector3 pullForce = (toCore / dist) * (gravPull * inv * mult);
                            NetworkMagePlayer m = cid.GetComponent<NetworkMagePlayer>();
                            if (m != null) m.RequestApplyExternalPull(pullForce);
                            PhysicsImpulseReceiver imp = cid.GetComponent<PhysicsImpulseReceiver>();
                            if (imp != null) imp.AddImpulse(pullForce * 0.55f);
                        }
                        continue;
                    }

                    Rigidbody rb = gc.attachedRigidbody;
                    if (rb != null && !rb.isKinematic && rb != _soloGravisBoulder)
                    {
                        Vector3 toCore = focalTip - rb.worldCenterOfMass;
                        if (toCore.magnitude > 0.5f)
                            rb.AddForce(toCore.normalized * (gravPull * 2.2f), ForceMode.VelocityChange);
                    }
                }

                // Puxa também cortes de meia-lua e estacas de FLUX sem collider!
                for (int i = FluxLinearProjectileVisual.ActiveInstances.Count - 1; i >= 0; i--)
                {
                    FluxLinearProjectileVisual fp = FluxLinearProjectileVisual.ActiveInstances[i];
                    if (fp == null) continue;
                    if ((fp.transform.position - focalTip).sqrMagnitude <= gravRadius * gravRadius)
                        fp.ApplyGravityPull(focalTip, gravPull * 2.4f, ChanneledBeamController.TickInterval, 1.8f);
                }
            }

            // 2. Varredura de combate (cápsula ao longo do eixo OU esfera na área do Astro / Nuvem!)
            QuadraCarcerBehaviour.NotifyHitNearPosition(
                focalTip, hitRadius + 1.4f, _owner,
                _profile != null ? _profile.BaseElement : MagicElement.None,
                _profile, ComputeTickDamage(null), _executor);

            int count;
            if (_spec.Form == FluxVisualForm.GuidedCelestialOrb)
                count = Physics.OverlapSphereNonAlloc(_guidedOrbPos, _spec.BeamRadius * 2.1f, _overlapBuf, ~0, QueryTriggerInteraction.Collide);
            else if (_spec.Form == FluxVisualForm.GuidedStormCloud)
                count = Physics.OverlapCapsuleNonAlloc(_stormCloudPos, _stormCloudPos - Vector3.up * 9.5f, _spec.BeamRadius * 1.65f, _overlapBuf, ~0, QueryTriggerInteraction.Collide);
            else
                count = Physics.OverlapCapsuleNonAlloc(_origin, endPos, hitRadius, _overlapBuf, ~0, QueryTriggerInteraction.Collide);

            _tickHitIds.Clear();
            for (int i = 0; i < count; i++)
            {
                Collider col = _overlapBuf[i];
                if (col == null) continue;

                SpellTrap trap = col.GetComponentInParent<SpellTrap>();
                if (trap != null && trap.IsArmed)
                {
                    trap.TriggerTrap(col.transform.position);
                    continue;
                }

                // Gravis puxa projéteis inimigos; Ventus desvia projéteis!
                if ((_spec.PullsInward || _spec.PushesOutward) && !_spec.HasLuxCutting)
                {
                    ModularProjectileDriver mp = col.GetComponentInParent<ModularProjectileDriver>();
                    if (mp != null && mp.Owner != _owner)
                    {
                        Vector3 forceDir = _spec.PullsInward ? (focalTip - mp.transform.position).normalized : _dir;
                        mp.DeflectOutward(forceDir);
                        continue;
                    }
                }

                if (!_isOwnerAuthority) continue;

                CombatantIdentity target = col.GetComponentInParent<CombatantIdentity>();
                if (target == null || target == _owner) continue;
                if (!_tickHitIds.Add(target.gameObject.GetHashCode())) continue;

                Vector3 hitPt = target.transform.position + Vector3.up * 1.0f;
                float dmg = ComputeTickDamage(target);
                DealDamage(target, dmg, hitPt);

                // Umbra solo / tentáculos drenam HP e MP de volta pro conjurador!
                if (_profile != null && _profile.DrainsMana && _ownerCombatant != null)
                {
                    _ownerCombatant.HealOnHost(dmg * 0.45f);
                    _ownerCombatant.RestoreManaOnHost(4.0f);
                }

                NetworkMagePlayer tm = target.GetComponent<NetworkMagePlayer>();
                NetworkCombatant nc = target.GetComponent<NetworkCombatant>();
                FusionSignatureEffects.ApplyTargetSignatures(_profile, target, tm, nc, hitPt);

                if (_spec.PullsInward || _spec.PushesOutward)
                {
                    Vector3 force = _spec.PullsInward
                        ? ((focalTip - target.transform.position).normalized * 11.5f + Vector3.up * 1.5f)
                        : (_dir * 13.5f + Vector3.up * 2.8f);
                    if (tm != null) tm.RequestApplyExternalPull(force, isVentusKnockback: _spec.PushesOutward);
                    PhysicsImpulseReceiver imp = target.GetComponent<PhysicsImpulseReceiver>();
                    if (imp != null) imp.AddImpulse(force);
                }

                SpellVisualAssembler.SpawnEnemyHitSparks(_profile, hitPt);

                if (!_payloadFired && _onHitPayload != null && !_onHitPayload.IsEmpty && _executor != null)
                {
                    _payloadFired = true;
                    _executor.DispatchTriggerPayloadAuthoritative(_onHitPayload, _owner, hitPt, _dir, 91, ModularSpellExecutor.SingleTriggerPowerScale);
                }
            }

            // 3. Interações com Terreno (Sulcos de Lux, Estacas, Superfícies Químicas e Reação Ambiental)
            Vector3 groundPt = SampleGroundUnder(focalTip);
            bool hasGround = Vector3.Distance(groundPt, focalTip) < 12f || hitWorld;
            if (hasGround)
            {
                _trenchTimer -= ChanneledBeamController.TickInterval;
                if (_spec.HasLuxCutting && _trenchTimer <= 0f)
                {
                    if (!_hasLastTrenchPos || Vector3.Distance(_lastTrenchPos, groundPt) >= 1.3f)
                    {
                        _trenchTimer = 0.14f;
                        SpawnGlowingTrenchSlash(groundPt, hitWorld ? surfHit.normal : Vector3.up, _hasLastTrenchPos ? (groundPt - _lastTrenchPos).normalized : _dir);
                        _lastTrenchPos = groundPt;
                        _hasLastTrenchPos = true;
                        if (_trenchPoints.Count < 24) _trenchPoints.Add(groundPt);
                        if (_isOwnerAuthority) CarveTerrain(groundPt, radius: 1.85f);
                    }
                }
                else if (_isOwnerAuthority && _spec.CircleTier >= 3 && (_spec.HasGravisLensing || _spec.GroundSpikes != FluxGroundSpikeType.None))
                {
                    CarveTerrain(groundPt, radius: 1.55f);
                }

                // Estacas no chão para arquétipos que não são GroundGeyserTrail (que já ergue suas próprias estacas!)
                if (_spec.Form != FluxVisualForm.GroundGeyserTrail && _spec.GroundSpikes != FluxGroundSpikeType.None)
                {
                    _spikeTimer -= ChanneledBeamController.TickInterval;
                    if (_spikeTimer <= 0f)
                    {
                        _spikeTimer = 0.28f;
                        SpawnSweptGroundSpike(groundPt, Vector3.up, _spec.GroundSpikes);
                    }
                }

                if (_spec.SurfacePaint != SurfaceState.Normal)
                {
                    MagicElement paintElem = MapSurfaceToElement(_spec.SurfacePaint);
                    ElementalFusion paintFusion = _spec.SurfacePaint == SurfaceState.Frozen ? ElementalFusion.Glacies
                        : (_spec.SurfacePaint == SurfaceState.Molten ? ElementalFusion.Vulcan
                        : (_spec.SurfacePaint == SurfaceState.Muddy ? ElementalFusion.Lutum
                        : (_spec.SurfacePaint == SurfaceState.Obsidian ? ElementalFusion.Obside : ElementalFusion.None)));
                    VoxelSurfaceStateManager.EnsureInstance().ApplyElementToSurface(
                        groundPt, _spec.BeamRadius * 1.4f, paintElem, GetOwnerPlayerRef(), paintFusion, _dir);
                }

                // Despejo contínuo de líquido real 3D no ponto onde o FLUX toca o solo/colina (20s, escorre e corrói!)
                MagicFluidSimulationManager.TryPourFromProfile(
                    groundPt, _spec.BeamRadius * 1.15f, _profile, _owner, GetOwnerPlayerRef(),
                    volumeMultiplier: _spec.CircleTier >= 3 ? 0.65f : 0.45f, windDir: _dir);

                _envReactionTimer -= ChanneledBeamController.TickInterval;
                if (_envReactionTimer <= 0f)
                {
                    _envReactionTimer = 0.45f;
                    EnvironmentalReactionHub.TriggerElementEnvironmentalReaction(groundPt, _spec.BeamRadius * 2.2f, _profile, _owner, _dir);
                }

                _debrisTimer -= ChanneledBeamController.TickInterval;
                if ((_spec.HasGravisLensing || _spec.HasOrbitingDebris) && _debrisTimer <= 0f)
                {
                    _debrisTimer = 0.50f;
                    EnvironmentalReactionHub.SpawnOrbitingTerrainDebris(groundPt + Vector3.up * 1.4f, 4.2f, _spec.CircleTier >= 3 ? 6 : 3, 1.4f, explodeOutward: !_spec.PullsInward);
                }
            }
        }

        private float ComputeTickDamage(CombatantIdentity target)
        {
            float baseTick = (_profile != null ? _profile.BaseDamage : 24f) * (_spec.CircleTier >= 3 ? 0.30f : 0.25f);
            if (_spec.CircleTier == 1 && _profile != null && _profile.BaseElement == MagicElement.Lux)
            {
                if (_luxLockedTarget == target) _luxHeatBonus = Mathf.Min(1.2f, _luxHeatBonus + 0.15f);
                else { _luxLockedTarget = target; _luxHeatBonus = 0f; }
                return baseTick * (1f + _luxHeatBonus);
            }
            return baseTick;
        }

        private void SliceEnemySpellsAlongBeam(Vector3 start, Vector3 end, float sliceRadius)
        {
            int count = Physics.OverlapCapsuleNonAlloc(start, end, sliceRadius, _overlapBuf, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                Collider col = _overlapBuf[i];
                if (col == null) continue;
                Vector3 pt = col.transform.position;

                IClashableProjectile proj = col.GetComponentInParent<IClashableProjectile>();
                if (proj != null && proj.IsClashActive && proj.OwnerIdentity != _owner)
                {
                    proj.ShatterFromClash(pt);
                    AnimeImpactFX.SpawnFlightMachRing(pt, _dir, _spec.PrimaryColor * 2.6f, 1.4f);
                    continue;
                }
                QuadraVallumBehaviour vallum = col.GetComponentInParent<QuadraVallumBehaviour>();
                if (vallum != null && !vallum.IsBroken && vallum.Owner != _owner)
                {
                    AnimeImpactFX.SpawnFlightMachRing(pt, _dir, _spec.PrimaryColor * 3.0f, 2.1f);
                    CombatEventBannerHUD.ShowStatusToast("MURALHA CORTADA!", _spec.PrimaryColor, 1.4f);
                    vallum.ShatterWall();
                    continue;
                }
                QuadraCarcerBehaviour carcer = col.GetComponentInParent<QuadraCarcerBehaviour>();
                if (carcer != null && carcer.IsActivePrison)
                {
                    carcer.HandleElementalHit(_owner, _profile != null ? _profile.BaseElement : MagicElement.Lux, _profile, pt, ComputeTickDamage(null), _executor);
                    continue;
                }
                SpellSentinel sent = col.GetComponentInParent<SpellSentinel>();
                if (sent != null && sent.Owner != _owner)
                {
                    AnimeImpactFX.SpawnFlightMachRing(pt, _dir, _spec.PrimaryColor * 2.6f, 1.6f);
                    Destroy(sent.gameObject);
                    continue;
                }
                SpellCollisionVolume scv = col.GetComponentInParent<SpellCollisionVolume>();
                if (scv != null && scv.Owner != _owner && scv.gameObject != gameObject)
                {
                    AnimeImpactFX.SpawnFlightMachRing(pt, _dir, _spec.PrimaryColor * 2.6f, 1.7f);
                    Destroy(scv.gameObject);
                }
            }
        }

        // ==================== HELPERS DE GEOMETRIA, ANÉIS & CLÍMAX ====================

        private void BuildAdvancingRings(int count, Color colorA, Color colorB)
        {
            _advancingRings = new Transform[count];
            Mesh diskMesh = ProceduralSpellMeshCache.GetAccretionDiskMesh();
            Material mat = GetSharedVortexMaterial();

            for (int i = 0; i < count; i++)
            {
                GameObject ring = new GameObject($"FluxAdvancingRing_{i}");
                ring.transform.SetParent(transform, false);
                MeshFilter mf = ring.AddComponent<MeshFilter>();
                mf.sharedMesh = diskMesh;
                MeshRenderer mr = ring.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                ApplyVortexMpb(mr, i % 2 == 0 ? colorA : colorB, colorB, 2.6f, 0.2f, 0.65f);
                _advancingRings[i] = ring.transform;
            }
        }

        private void UpdateAdvancingRings(Quaternion lookRot, float beamLen, float widthFade)
        {
            if (_advancingRings == null) return;
            int n = _advancingRings.Length;
            for (int i = 0; i < n; i++)
            {
                Transform rt = _advancingRings[i];
                if (rt == null) continue;
                float travelT = Mathf.Repeat(((i + 0.5f) / n) + _elapsed * 0.90f, 1f);
                float dist = Mathf.Lerp(1.2f, Mathf.Max(2.5f, beamLen * 0.88f), travelT);
                rt.position = _origin + _dir * dist;
                float spin = (_elapsed * (i % 2 == 0 ? 220f : -260f)) + i * 48f;
                // Estritamente perpendicular ao eixo da mira (ZERO giro lateral!)
                rt.rotation = lookRot * Quaternion.AngleAxis(spin, Vector3.forward) * Quaternion.Euler(90f, 0f, 0f);
                float ringScale = Mathf.Lerp(0.28f, 0.85f, travelT) * (_spec.BeamRadius * 0.42f) * Mathf.Clamp(widthFade, 0.1f, 1.15f);
                rt.localScale = Vector3.one * ringScale;
            }
        }

        private Transform CreateOrbDisk(Transform parent, string name, Mesh mesh, Color c1, Color c2, float scale)
        {
            GameObject g = new GameObject(name);
            g.transform.SetParent(parent, false);
            g.transform.localScale = Vector3.one * scale;
            MeshFilter mf = g.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = g.AddComponent<MeshRenderer>();
            mr.sharedMaterial = GetSharedVortexMaterial();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            ApplyVortexMpb(mr, c1, c2, 3.2f, 0.3f, 0.78f);
            return g.transform;
        }

        private void SpawnGlowingTrenchSlash(Vector3 groundPos, Vector3 normal, Vector3 forward)
        {
            GameObject slash = GameObject.CreatePrimitive(PrimitiveType.Quad);
            slash.name = $"LuxTrenchSlash_{_spec.FluxName}";
            Destroy(slash.GetComponent<Collider>());
            Vector3 projFwd = Vector3.ProjectOnPlane(forward, normal);
            if (projFwd.sqrMagnitude < 0.001f) projFwd = Vector3.ProjectOnPlane(_dir, normal);
            if (projFwd.sqrMagnitude < 0.001f) projFwd = Vector3.forward;
            slash.transform.position = groundPos + normal * 0.06f;
            slash.transform.rotation = Quaternion.LookRotation(-normal, projFwd.normalized);
            slash.transform.localScale = new Vector3(0.85f, 2.4f, 1f);
            MeshRenderer mr = slash.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = GetSharedVortexMaterial();
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                ApplyVortexMpb(mr, _spec.PrimaryColor * 2.2f, Color.white * 1.4f, 0.2f, -0.7f, 0.85f);
            }
            slash.AddComponent<TrenchScarFade>().Configure(6.0f);
        }

        private void SpawnSweptGroundSpike(Vector3 pos, Vector3 normal, FluxGroundSpikeType kind)
        {
            GameObject spike = new GameObject($"FluxGroundSpike_{kind}");
            spike.transform.position = pos - normal * 0.15f;
            Quaternion align = Quaternion.FromToRotation(Vector3.up, normal);
            spike.transform.rotation = align * Quaternion.Euler(Random.Range(-15f, 15f), Random.Range(0f, 360f), Random.Range(-15f, 15f));
            float h = kind == FluxGroundSpikeType.Stone || kind == FluxGroundSpikeType.Obsidian
                ? Random.Range(2.4f, 4.4f) : Random.Range(1.8f, 3.2f);
            float w = kind == FluxGroundSpikeType.Stone ? Random.Range(0.85f, 1.35f) : Random.Range(0.55f, 0.95f);
            spike.transform.localScale = new Vector3(w, h, w);

            MeshFilter mf = spike.AddComponent<MeshFilter>();
            mf.sharedMesh = ProceduralSpellMeshCache.GetCrystalSpikeMesh();
            MeshRenderer mr = spike.AddComponent<MeshRenderer>();
            bool isCrystal = kind == FluxGroundSpikeType.Crystal || kind == FluxGroundSpikeType.Ice;
            mr.sharedMaterial = isCrystal ? GetSharedCrystalMaterial() : GetSharedSolidRockMaterial();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;

            Color baseCol = kind == FluxGroundSpikeType.Obsidian ? new Color(0.10f, 0.05f, 0.18f, 1f)
                : (kind == FluxGroundSpikeType.Ice ? new Color(0.62f, 0.94f, 1.00f, 1f)
                : (kind == FluxGroundSpikeType.Crystal ? _spec.PrimaryColor : new Color(0.54f, 0.42f, 0.28f, 1f)));
            ApplyRockOrCrystalMpb(mr, isCrystal, baseCol, _spec.PrimaryColor);
            spike.AddComponent<RiseFromGround>().Configure(0.16f);
            Destroy(spike, 4.5f);
        }

        private static IEnumerator ExecuteClimaxRoutine(
            FluxTripleSpec spec, ResolvedElementProfile prof, CombatantIdentity owner,
            ModularSpellExecutor executor, Vector3 tipPos, List<Vector3> trenchPoints, bool isOwnerAuthority)
        {
            switch (spec.Climax)
            {
                case FluxClimaxType.VolcanicTrenchEruption:
                {
                    if (trenchPoints.Count == 0) trenchPoints.Add(tipPos);
                    int step = Mathf.Max(1, trenchPoints.Count / 8);
                    for (int i = 0; i < trenchPoints.Count; i += step)
                    {
                        Vector3 pt = trenchPoints[i];
                        AnimeImpactFX.SpawnFiveLayerExplosion(prof, pt, scale: 1.50f, isHeavyOrFusion: true);
                        SpellAudioLibrary.PlayImpact(prof, pt);
                        if (isOwnerAuthority && executor != null)
                            executor.ApplyAreaEffectAuthoritative(pt, 5.5f, prof, owner, prof.BaseDamage * 0.72f);
                        yield return new WaitForSeconds(0.10f);
                    }
                    break;
                }
                case FluxClimaxType.SolarSupernova:
                {
                    AnimeImpactFX.TriggerAnimeImpactFrame(4, 1.1f);
                    AnimeImpactFX.SpawnFiveLayerExplosion(prof, tipPos, scale: 2.3f, isHeavyOrFusion: true);
                    SpellAudioLibrary.PlayCataclysmCastBoom(tipPos);
                    if (isOwnerAuthority && executor != null)
                        executor.ApplyAreaEffectAuthoritative(tipPos, 13.5f, prof, owner, prof.BaseDamage * 1.15f);
                    yield return new WaitForSeconds(0.32f);
                    AnimeImpactFX.SpawnFlightMachRing(tipPos + Vector3.up * 0.8f, Vector3.up, spec.PrimaryColor * 2.8f, 6.0f);
                    AnimeImpactFX.SpawnFiveLayerExplosion(prof, tipPos, scale: 2.0f, isHeavyOrFusion: true);
                    if (isOwnerAuthority && executor != null)
                        executor.ApplyAreaEffectAuthoritative(tipPos, 15.0f, prof, owner, prof.BaseDamage * 0.85f);
                    break;
                }
                case FluxClimaxType.EventHorizonCollapse:
                {
                    EnvironmentalReactionHub.SpawnLensingDistortion(null, tipPos + Vector3.up, 14f, Color.white * 2.8f, strength: 0.16f, swirlSpeed: 7.5f, duration: 0.55f);
                    EnvironmentalReactionHub.SpawnOrbitingTerrainDebris(tipPos + Vector3.up * 1.8f, 9f, 16, 0.55f, explodeOutward: false);
                    yield return new WaitForSeconds(0.38f);
                    AnimeImpactFX.TriggerAnimeImpactFrame(4, 1.2f);
                    AnimeImpactFX.SpawnFiveLayerExplosion(prof, tipPos, scale: 2.5f, isHeavyOrFusion: true);
                    SpellAudioLibrary.PlayCataclysmCastBoom(tipPos);
                    if (isOwnerAuthority && executor != null)
                        executor.ApplyAreaEffectAuthoritative(tipPos, 14.5f, prof, owner, prof.BaseDamage * 1.25f);
                    break;
                }
                case FluxClimaxType.StellarCollapse:
                case FluxClimaxType.HydrothermalImplosion:
                case FluxClimaxType.VoidAshCollapse:
                {
                    EnvironmentalReactionHub.SpawnLensingDistortion(null, tipPos + Vector3.up, 12f, spec.PrimaryColor * 2.6f, strength: 0.14f, swirlSpeed: 6.0f, duration: 0.60f);
                    yield return new WaitForSeconds(0.24f);
                    AnimeImpactFX.TriggerAnimeImpactFrame(3, 0.95f);
                    AnimeImpactFX.SpawnFiveLayerExplosion(prof, tipPos, scale: 2.1f, isHeavyOrFusion: true);
                    SpellAudioLibrary.PlayImpact(prof, tipPos);
                    if (isOwnerAuthority && executor != null)
                        executor.ApplyAreaEffectAuthoritative(tipPos, 12.0f, prof, owner, prof.BaseDamage * 1.05f);
                    break;
                }
                case FluxClimaxType.MagmaCataclysm:
                case FluxClimaxType.CyclonicEmberBurst:
                case FluxClimaxType.PyroclasticShockwave:
                {
                    AnimeImpactFX.TriggerAnimeImpactFrame(3, 0.95f);
                    AnimeImpactFX.SpawnFiveLayerExplosion(prof, tipPos, scale: 2.2f, isHeavyOrFusion: true);
                    EnvironmentalReactionHub.SpawnOrbitingTerrainDebris(tipPos + Vector3.up * 1.5f, 8.5f, 16, 1.4f, explodeOutward: true);
                    SpellAudioLibrary.PlayCataclysmCastBoom(tipPos);
                    if (isOwnerAuthority && executor != null)
                        executor.ApplyAreaEffectAuthoritative(tipPos, 12.5f, prof, owner, prof.BaseDamage * 1.10f);
                    break;
                }
            }
        }

        private ParticleSystem CreateWorldSpaceParticles(
            string goName, Material sharedMat, float rate, float speedMin, float speedMax,
            float sizeMin, float sizeMax, float angle, float lifeMin, float lifeMax, float gravity,
            Color cStart, Color cEnd, bool expand, bool sphereShape = false, float shapeRadius = 0.25f)
        {
            GameObject go = new GameObject(goName);
            go.SetActive(false);
            go.transform.SetParent(transform, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = 2.0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = gravity;
            main.startColor = cStart;
            main.maxParticles = 180;
            var em = ps.emission;
            em.rateOverTime = rate;
            var sh = ps.shape;
            sh.shapeType = sphereShape ? ParticleSystemShapeType.Sphere : ParticleSystemShapeType.Cone;
            sh.angle = angle;
            sh.radius = shapeRadius;
            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(cStart, 0f), new GradientColorKey(cEnd, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.88f, 0.14f), new GradientAlphaKey(0f, 1f) });
            colLife.color = g;
            if (expand)
            {
                var sz = ps.sizeOverLifetime;
                sz.enabled = true;
                sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.45f), new Keyframe(0.55f, 1.4f), new Keyframe(1f, 2.15f)));
            }
            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = sharedMat;
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }
            go.SetActive(true);
            ps.Play(true);
            return ps;
        }

        private void FindEnemiesInCone(Vector3 origin, Vector3 dir, float maxDist, float maxAngle, List<CombatantIdentity> results)
        {
            results.Clear();
            CombatantIdentity[] all = Object.FindObjectsByType<CombatantIdentity>();
            for (int i = 0; i < all.Length && results.Count < 4; i++)
            {
                CombatantIdentity c = all[i];
                if (c == null || c == _owner || !c.gameObject.activeInHierarchy) continue;
                HealthComponent hp = c.GetComponent<HealthComponent>();
                if (hp != null && hp.IsDead) continue;
                Vector3 toC = (c.transform.position + Vector3.up) - origin;
                float d = toC.magnitude;
                if (d < 1f || d > maxDist) continue;
                if (Vector3.Angle(dir, toC / d) <= maxAngle) results.Add(c);
            }
        }

        private static Vector3 SampleGroundUnder(Vector3 pos)
        {
            if (Physics.Raycast(new Vector3(pos.x, pos.y + 14f, pos.z), Vector3.down, out RaycastHit hit, 42f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<CombatantIdentity>() == null)
                    return hit.point;
            }
            return pos;
        }

        private static void SetStraightLine(LineRenderer lr, Vector3 a, Vector3 b, float wStart, float wEnd)
        {
            lr.positionCount = 2;
            lr.SetPosition(0, a);
            lr.SetPosition(1, b);
            lr.startWidth = wStart;
            lr.endWidth = wEnd;
        }

        private LineRenderer CreateLine(string goName, Material sharedMat, Color col)
        {
            GameObject go = new GameObject(goName);
            go.transform.SetParent(transform, false);
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.numCapVertices = 0;
            lr.sharedMaterial = sharedMat;
            lr.startColor = col;
            lr.endColor = col;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            SpellElementFlyweight.ApplyColorWithPropertyBlock(lr, col, col);
            return lr;
        }

        private Transform CreateCylinderLayer(string goName, Material sharedMat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = goName;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = sharedMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go.transform;
        }

        private static Material GetSharedVortexMaterial()
        {
            if (_sharedVortexMat == null)
                _sharedVortexMat = new Material(Shader.Find("Custom/MagicWorld/VortexScroll") ?? Shader.Find("Universal Render Pipeline/Particles/Unlit")) { name = "MAT_SharedFlux_Vortex", enableInstancing = true };
            return _sharedVortexMat;
        }

        private static Material GetSharedSingularityMaterial()
        {
            if (_sharedSingularityMat == null)
                _sharedSingularityMat = new Material(Shader.Find("Custom/MagicWorld/SingularityCore") ?? Shader.Find("Universal Render Pipeline/Unlit")) { name = "MAT_SharedFlux_Singularity", enableInstancing = true };
            return _sharedSingularityMat;
        }

        private static Material GetSharedCrystalMaterial()
        {
            if (_sharedCrystalMat == null)
                _sharedCrystalMat = new Material(Shader.Find("Custom/MagicWorld/StylizedCrystalSpell") ?? Shader.Find("Universal Render Pipeline/Unlit")) { name = "MAT_SharedFlux_Crystal", enableInstancing = true };
            return _sharedCrystalMat;
        }

        private static Material GetSharedSolidRockMaterial()
        {
            if (_sharedSolidRockMat == null)
                _sharedSolidRockMat = new Material(Shader.Find("Custom/MagicWorld/StylizedSolidSpell") ?? Shader.Find("Universal Render Pipeline/Unlit")) { name = "MAT_SharedFlux_Rock", enableInstancing = true };
            return _sharedSolidRockMat;
        }

        private static Material GetSharedViscousMaterial()
        {
            if (_sharedViscousMat == null)
                _sharedViscousMat = new Material(Shader.Find("Custom/MagicWorld/StylizedViscousSpell") ?? Shader.Find("Universal Render Pipeline/Unlit")) { name = "MAT_SharedFlux_Viscous", enableInstancing = true };
            return _sharedViscousMat;
        }

        private static void ApplyVortexMpb(Renderer r, Color primary, Color secondary, float rotSpeed, float riseSpeed, float alphaFade)
        {
            if (r == null) return;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            r.GetPropertyBlock(_mpb);
            _mpb.SetColor(BaseColorId, primary);
            _mpb.SetColor(SecondaryColorId, secondary);
            _mpb.SetVector(ScrollSpeedId, new Vector4(rotSpeed, riseSpeed, 0f, 0f));
            _mpb.SetFloat(AlphaFadeId, alphaFade);
            _mpb.SetFloat(FresnelPowerId, 1.8f);
            r.SetPropertyBlock(_mpb);
        }

        private static void ApplySingularityMpb(Renderer r, Color rimHdr, float rimPower)
        {
            if (r == null) return;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            r.GetPropertyBlock(_mpb);
            _mpb.SetColor(RimColorId, rimHdr);
            _mpb.SetFloat(RimPowerId, rimPower);
            r.SetPropertyBlock(_mpb);
        }

        private static void ApplyRockOrCrystalMpb(Renderer r, bool isCrystal, Color baseCol, Color accentCol)
        {
            if (r == null) return;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            r.GetPropertyBlock(_mpb);
            _mpb.SetColor(BaseColorId, baseCol);
            _mpb.SetColor(ShadowColorId, baseCol * 0.42f);
            _mpb.SetColor(RimColorId, accentCol * 2.1f);
            if (!isCrystal)
            {
                _mpb.SetColor(CrackColorId, accentCol * 2.0f);
                _mpb.SetFloat(CrackIntensityId, 0.78f);
            }
            r.SetPropertyBlock(_mpb);
        }

        private static MagicElement MapSurfaceToElement(SurfaceState state)
        {
            switch (state)
            {
                case SurfaceState.Burning:
                case SurfaceState.Molten: return MagicElement.Ignis;
                case SurfaceState.Frozen:
                case SurfaceState.Wet: return MagicElement.Aqua;
                case SurfaceState.Muddy:
                case SurfaceState.Obsidian: return MagicElement.Terra;
                default: return MagicElement.None;
            }
        }

        private void DealDamage(CombatantIdentity target, float damage, Vector3 hitPoint)
        {
            if (target == null || damage <= 0f) return;
            NetworkCombatant nc = target.GetComponent<NetworkCombatant>();
            if (nc != null && nc.Object != null && nc.Object.IsValid && !nc.HasStateAuthority)
                nc.RPC_TakeDamage(damage, GetOwnerPlayerRef(), hitPoint);
            else
            {
                HealthComponent hp = target.GetComponent<HealthComponent>();
                if (hp != null)
                    hp.TakeDamage(new DamageContext(_owner != null ? _owner.PlayerId : "Flux",
                        _owner != null ? _owner.TeamId : TeamId.None, damage, hitPoint, _spec != null ? _spec.FluxName : "Flux"));
            }
        }

        private void CarveTerrain(Vector3 pos, float radius)
        {
            if (VoxelNetworkManager.Instance != null && VoxelNetworkManager.Instance.Object != null && VoxelNetworkManager.Instance.Object.IsValid)
                VoxelNetworkManager.Instance.RequestExplodeRadius(pos, radius, 0.30f);
            else
                VoxelWorldManager.Instance?.ExplodeRadius(pos, radius, 0.30f);
        }

        private PlayerRef GetOwnerPlayerRef()
        {
            if (_owner == null) return PlayerRef.None;
            NetworkObject no = _owner.GetComponent<NetworkObject>();
            if (no == null || !no.IsValid) return PlayerRef.None;
            return no.StateAuthority != PlayerRef.None ? no.StateAuthority : no.InputAuthority;
        }
    }

    /// <summary>Move Cortes de Meia-Lua e Estacas da Metralhadora em linha reta com dissipação limpa e resposta à gravidade de Gravis.</summary>
    public sealed class FluxLinearProjectileVisual : MonoBehaviour
    {
        public static readonly List<FluxLinearProjectileVisual> ActiveInstances = new List<FluxLinearProjectileVisual>(32);

        private Vector3 _vel;
        private float _life;
        private float _age;
        private Color _color;
        private float _spinFwd;
        private bool _sliceSpells;
        private CombatantIdentity _owner;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetActiveList() => ActiveInstances.Clear();

        private void OnEnable()
        {
            if (!ActiveInstances.Contains(this)) ActiveInstances.Add(this);
        }

        private void OnDisable()
        {
            ActiveInstances.Remove(this);
        }

        public void ApplyGravityPull(Vector3 towardPos, float strength, float dt, float consumeRadius = 1.6f)
        {
            Vector3 toCore = towardPos - transform.position;
            float dist = toCore.magnitude;
            if (dist <= consumeRadius)
            {
                Destroy(gameObject);
                return;
            }
            float speed = Mathf.Max(8f, _vel.magnitude);
            Vector3 desired = (_vel + (toCore / dist) * (strength * dt)).normalized * speed;
            _vel = desired;
            if (_vel.sqrMagnitude > 0.01f)
                transform.rotation = ModularSpellVfxController.ComputeSafeLookRotation(_vel);
        }

        public void Configure(Vector3 velocity, float life, Color color, float spinForward, bool sliceSpells, CombatantIdentity owner)
        {
            _vel = velocity;
            _life = Mathf.Clamp(life, 0.25f, 2.0f);
            _color = color;
            _spinFwd = spinForward;
            _sliceSpells = sliceSpells;
            _owner = owner;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _age += dt;
            if (_age >= _life)
            {
                Destroy(gameObject);
                return;
            }
            Vector3 step = _vel * dt;
            float dist = step.magnitude;
            if (dist > 0.01f && Physics.Raycast(transform.position, step / dist, out RaycastHit hit, dist + 0.35f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<CombatantIdentity>() == null)
                {
                    AnimeImpactFX.SpawnFlightMachRing(hit.point, hit.normal, _color * 2.2f, 0.85f);
                    Destroy(gameObject);
                    return;
                }
            }
            transform.position += step;
            if (Mathf.Abs(_spinFwd) > 1f)
                transform.Rotate(0f, _spinFwd * dt, 0f, Space.Self);
        }
    }

    /// <summary>Move Ondas/Tsunamis 3D colados ao relevo do solo até se dissiparem.</summary>
    public sealed class FluxGroundWaveMover : MonoBehaviour
    {
        private Vector3 _vel;
        private float _life;
        private float _age;
        private Vector3 _baseScale;

        public void Configure(Vector3 velocity, float life)
        {
            _vel = velocity;
            _life = Mathf.Clamp(life, 0.35f, 2.2f);
            _baseScale = transform.localScale;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _age += dt;
            if (_age >= _life)
            {
                Destroy(gameObject);
                return;
            }
            Vector3 next = transform.position + _vel * dt;
            if (Physics.Raycast(new Vector3(next.x, next.y + 8f, next.z), Vector3.down, out RaycastHit hit, 24f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<CombatantIdentity>() == null)
                    next.y = hit.point.y + 0.05f;
            }
            transform.position = next;
            float p = _age / _life;
            float env = p < 0.2f ? Mathf.Lerp(0.35f, 1.0f, p / 0.2f) : (p > 0.72f ? Mathf.Lerp(1.0f, 0.05f, (p - 0.72f) / 0.28f) : 1.0f);
            transform.localScale = new Vector3(_baseScale.x * (1f + p * 0.45f), _baseScale.y * env, _baseScale.z * env);
        }
    }

    /// <summary>Encolhe/esfria suavemente as marcas de sulco incandescente cortadas no terreno por Lux FLUX.</summary>
    public sealed class TrenchScarFade : MonoBehaviour
    {
        private float _life = 6.0f;
        private float _age;
        private Vector3 _initialScale;

        public void Configure(float duration)
        {
            _life = Mathf.Max(0.8f, duration);
            _initialScale = transform.localScale;
        }

        private void Update()
        {
            _age += Time.deltaTime;
            if (_age >= _life)
            {
                Destroy(gameObject);
                return;
            }
            float p = _age / _life;
            if (p > 0.65f)
            {
                float shrink = 1f - Mathf.Clamp01((p - 0.65f) / 0.35f);
                transform.localScale = new Vector3(_initialScale.x * shrink, _initialScale.y, _initialScale.z);
            }
        }
    }
}
