using System.Collections;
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
using UnityEngine;

namespace MagicWorld.Magic.Execution
{
    /// <summary>
    /// Controlador oficial da forma PENTA (Magias em Área / Zona / Chuva):
    /// - 2 Origens ancoradas no terreno: Surgo (imediato do chão) e Cado (telégrafo gigante de 1.35s + queda do céu com +40% dano e cratera maior).
    /// - 6 Trajetórias dinâmicas: Vor (avanço linear), Arcus (varredura em arco), Sequor (perseguição contínua),
    ///   Spargo (bombardeio espalhado determinístico), Reverbero (3 anéis expansivos) e Helix (vórtice/tornado espiral).
    /// - 5 Efeitos exclusivos: Flux (pilar contínuo 3.5s), Pulsus (4 ondas ritmadas), Fragor (impacto único brutal),
    ///   Pluvia (chuva contínua 4s com ObjectPool) e Ruptura (cataclismo de terreno + forte knock-up).
    /// </summary>
    public sealed class PentaAreaEffect : MonoBehaviour
    {
        public const float CadoTelegraphDuration = 1.35f;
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
        private Transform _helixSpinnerRoot;
        private CombatantIdentity _chaseTarget;

        public LineRenderer CoreBeamLine => _coreBeamLine;
        public LineRenderer OuterBeamLine => _outerBeamLine;
        public Transform SkyPortalRoot => _skyPortalRoot;
        public Transform GroundImpactBase => _groundImpactBase;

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
            int randomSeed)
        {
            _circle = circle;
            _profile = profile;
            _owner = owner;
            _executor = executor;
            _anchorPos = SnapToGround(targetPos);
            CurrentCenter = _anchorPos;
            transform.position = _anchorPos;

            Vector3 flatFwd = new Vector3(forwardDir.x, 0f, forwardDir.z);
            _forwardDir = flatFwd.sqrMagnitude > 0.001f ? flatFwd.normalized : Vector3.forward;
            _baseRadius = Mathf.Clamp((profile != null ? profile.VoxelExplosionRadius : 2.5f) * 1.45f, 3.4f, 6.8f);
            _rng = new System.Random(randomSeed != 0 ? randomSeed : 1337);
            _isOwnerAuthority = CheckIsOwnerAuthority(owner);

            if (_circle.trajectory == SpellTrajectory.Sequor)
                _chaseTarget = FindNearestEnemy(_anchorPos, _owner);

            StartCoroutine(RunPentaLifecycle());
        }

        private IEnumerator RunPentaLifecycle()
        {
            bool isCado = _circle.location == CastLocation.Cado;
            float dmgMult = isCado ? CadoDamageMultiplier : 1.0f;
            float craterMult = isCado ? CadoCraterMultiplier : 1.0f;

            // FASE 1: Telégrafo visual gigante no chão + descida lenta do céu para Cado (1.35s)
            if (isCado)
            {
                IsTelegraphing = true;
                BuildCadoTelegraphVisual(_baseRadius);
                float t = 0f;
                while (t < CadoTelegraphDuration)
                {
                    t += Time.deltaTime;
                    float p = Mathf.Clamp01(t / CadoTelegraphDuration);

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
                        float h = Mathf.Lerp(SkyPortalHeight, 1.2f, p * p);
                        _skyDropVisual.position = CurrentCenter + Vector3.up * h;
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
                if (_skyDropVisual != null) Destroy(_skyDropVisual.gameObject);
            }

            // FASE 2: Execução do Efeito de Área + Trajetória Dinâmica
            IsActivePhase = true;
            if (_circle.trajectory == SpellTrajectory.Helix)
                BuildHelixVortexVisual(isCado);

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
                case SpellEffectMode.Pluvia:
                    yield return StartCoroutine(RunPluviaRoutine(isCado, dmgMult, craterMult));
                    break;
                case SpellEffectMode.Ruptura:
                    yield return StartCoroutine(RunRupturaRoutine(isCado, dmgMult, craterMult));
                    break;
                case SpellEffectMode.Fissura:
                    yield return StartCoroutine(RunPluviaRoutine(isCado, dmgMult, craterMult));
                    break;
                case SpellEffectMode.Muta:
                    // Bomba-relógio de área: atraso extra de 2.5s piscando -> detonação +35% dano!
                    yield return new WaitForSeconds(2.5f);
                    yield return StartCoroutine(RunFragorRoutine(isCado, dmgMult * 1.35f, craterMult * 1.2f));
                    break;
            }

            // Aguarda sub-projéteis de Pluvia/Spargo finalizarem
            while (_activeDrops.Count > 0)
            {
                StepActiveDrops(Time.deltaTime);
                yield return null;
            }

            IsActivePhase = false;
            if (_activePillarRoot != null) Destroy(_activePillarRoot);
            if (_skyPortalRoot != null) Destroy(_skyPortalRoot.gameObject);
            if (_helixSpinnerRoot != null) Destroy(_helixSpinnerRoot.gameObject);
            Destroy(gameObject, 0.25f);
        }

        // ==================== 5 EFEITOS DE ÁREA ====================

        private IEnumerator RunFluxRoutine(bool isCado, float dmgMult, float craterMult)
        {
            const float sustainDuration = 3.5f;
            float beamWidth = Mathf.Clamp(_baseRadius * 0.72f, 2.2f, 4.4f);
            BuildFluxPillarVisual(isCado, beamWidth);
            SpellLoopAudioHandle loopAudio = SpellAudioLibrary.AttachFluxLoop(_activePillarRoot, _profile, 0.62f);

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

            // 2) Sustentação viva (3.5s) com pulso de largura, perseguição e dano contínuo
            float elapsed = 0f;
            float tickTimer = 0f;
            while (elapsed < sustainDuration)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                float norm = Mathf.Clamp01(elapsed / sustainDuration);

                UpdateTrajectoryCenter(norm, dt, sustainDuration);
                UpdateDynamicVisuals(dt);
                UpdateFluxBeamGeometry(dt, descendProgress: 1.0f, widthScale: 1.0f);
                StepActiveDrops(dt);

                tickTimer -= dt;
                if (tickTimer <= 0f)
                {
                    tickTimer = 0.30f;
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

            // 3) Encerramento suave (0.25s): afina até largura 0 enquanto o portal celeste se fecha
            if (loopAudio != null) loopAudio.FadeOutAndStop(BeamCloseDuration);
            float closeElapsed = 0f;
            while (closeElapsed < BeamCloseDuration)
            {
                float dt = Time.deltaTime;
                closeElapsed += dt;
                float closeNorm = 1f - Mathf.Clamp01(closeElapsed / BeamCloseDuration);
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
            int waveCount = _circle.trajectory == SpellTrajectory.Reverbero ? 3 : 4;
            const float interval = 0.68f;
            float totalDur = waveCount * interval;
            float elapsed = 0f;

            for (int w = 0; w < waveCount; w++)
            {
                float norm = (float)w / Mathf.Max(1, waveCount - 1);
                float waveRadius = _circle.trajectory == SpellTrajectory.Reverbero
                    ? _baseRadius * (0.75f + w * 0.42f)
                    : _baseRadius * 0.92f;
                float waveDmg = (_profile != null ? _profile.BaseDamage : 24f) * 0.48f * dmgMult;

                if (_circle.trajectory == SpellTrajectory.Spargo)
                {
                    for (int s = 0; s < 3; s++)
                    {
                        Vector3 p = SnapToGround(_anchorPos + SampleRandomDisk(_baseRadius * 1.55f));
                        SpawnSubDrop(isCado, p, 0.28f, _baseRadius * 0.55f, waveDmg * 0.55f, carveCrater: s == 0);
                    }
                }
                else
                {
                    Vector3 wavePos = CurrentCenter;
                    SpawnShockwaveRingVisual(wavePos, waveRadius);
                    ApplyImpactAt(wavePos, waveRadius, waveDmg, carveCrater: true, craterRadius: 1.6f * craterMult, knockUp: isCado ? 3.5f : 5.5f);
                }

                float wait = 0f;
                while (wait < interval)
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

            // Impacto único massivo (Meteoro gigante ou Mega Erupção)
            SpawnShockwaveRingVisual(CurrentCenter, _baseRadius * 1.25f);
            SpellVisualAssembler.SpawnImpactExplosion(_profile, CurrentCenter + Vector3.up * 0.5f, scale: isCado ? 1.65f : 1.35f, withShockwaveDome: true);
            ApplyImpactAt(CurrentCenter, _baseRadius * 1.15f, heavyDmg, carveCrater: true, craterRadius: heavyCrater, knockUp: isCado ? 5.5f : 8.5f);
            yield return new WaitForSeconds(0.4f);
        }

        private IEnumerator RunPluviaRoutine(bool isCado, float dmgMult, float craterMult)
        {
            const float duration = 4.0f;
            float elapsed = 0f;
            float spawnTimer = 0f;
            float spreadRadius = _circle.trajectory == SpellTrajectory.Spargo ? _baseRadius * 1.75f : _baseRadius * 1.25f;
            float dropDmg = (_profile != null ? _profile.BaseDamage : 22f) * 0.26f * dmgMult;

            while (elapsed < duration)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                float norm = Mathf.Clamp01(elapsed / duration);

                UpdateTrajectoryCenter(norm, dt, duration);
                UpdateDynamicVisuals(dt);
                StepActiveDrops(dt);

                spawnTimer -= dt;
                if (spawnTimer <= 0f)
                {
                    spawnTimer = 0.22f;
                    int burst = _circle.trajectory == SpellTrajectory.Spargo ? 2 : 1;
                    for (int b = 0; b < burst; b++)
                    {
                        Vector3 impactPos = SnapToGround(CurrentCenter + SampleRandomDisk(spreadRadius));
                        SpawnSubDrop(isCado, impactPos, travelTime: 0.36f, radius: 2.3f, damage: dropDmg, carveCrater: (SubImpactsSpawned % 3 == 0));
                    }
                }
                yield return null;
            }
        }

        private IEnumerator RunRupturaRoutine(bool isCado, float dmgMult, float craterMult)
        {
            float baseDmg = (_profile != null ? _profile.BaseDamage : 24f) * 0.85f * dmgMult;
            float wideCrater = Mathf.Clamp((_profile != null ? _profile.VoxelExplosionRadius : 2.8f) * 1.55f * craterMult, 3.2f, 5.8f);
            const float knockUpStrength = 13.5f; // Forte knock-up jogando inimigos para o alto

            int fissures = _circle.trajectory == SpellTrajectory.Vor || _circle.trajectory == SpellTrajectory.Arcus || _circle.trajectory == SpellTrajectory.Sequor ? 4 : 3;
            const float stepDelay = 0.42f;
            float totalDur = fissures * stepDelay;
            float elapsed = 0f;

            for (int f = 0; f < fissures; f++)
            {
                Vector3 pos = _circle.trajectory == SpellTrajectory.Spargo
                    ? SnapToGround(_anchorPos + SampleRandomDisk(_baseRadius * 1.45f))
                    : CurrentCenter;
                float rad = _circle.trajectory == SpellTrajectory.Reverbero
                    ? _baseRadius * (0.9f + f * 0.42f)
                    : _baseRadius * 1.1f;

                SpawnShockwaveRingVisual(pos, rad);
                SpellVisualAssembler.SpawnImpactExplosion(_profile, pos + Vector3.up * 0.4f, scale: 1.25f, withShockwaveDome: false);
                ApplyImpactAt(pos, rad, f == 0 ? baseDmg : baseDmg * 0.45f, carveCrater: true, craterRadius: f == 0 ? wideCrater : wideCrater * 0.72f, knockUp: knockUpStrength);

                float wait = 0f;
                while (wait < stepDelay)
                {
                    float dt = Time.deltaTime;
                    wait += dt;
                    elapsed += dt;
                    UpdateTrajectoryCenter(Mathf.Clamp01(elapsed / totalDur), dt, totalDur);
                    UpdateDynamicVisuals(dt);
                    yield return null;
                }
            }
        }

        // ==================== 6 TRAJETÓRIAS DINÂMICAS ====================

        private void UpdateTrajectoryCenter(float normProgress, float dt, float totalDuration)
        {
            switch (_circle.trajectory)
            {
                case SpellTrajectory.Vor:
                    // Avança em linha reta pelo terreno acompanhando a altura via raycast
                    Vector3 nextLinear = _anchorPos + _forwardDir * (normProgress * 16.5f);
                    CurrentCenter = SnapToGround(nextLinear);
                    break;

                case SpellTrajectory.Arcus:
                    // Varredura em arco / meia-lua horizontal (-75° a +75°) ao redor da mira
                    float angle = Mathf.Lerp(-75f, 75f, normProgress);
                    Vector3 right = Vector3.Cross(Vector3.up, _forwardDir).normalized;
                    Vector3 dir = Quaternion.AngleAxis(angle, Vector3.up) * right;
                    CurrentCenter = SnapToGround(_anchorPos + dir * 5.2f);
                    break;

                case SpellTrajectory.Sequor:
                    // Perseguição contínua ao inimigo mais próximo (velocidade justa e esquivável)
                    UpdateSequorCenter(dt);
                    break;

                case SpellTrajectory.Helix:
                    // Redemoinho orbital fechado ao redor do ponto mirado + puxão leve para o centro
                    float spiralA = normProgress * Mathf.PI * 6f;
                    Vector3 swirlOffset = new Vector3(Mathf.Cos(spiralA), 0f, Mathf.Sin(spiralA)) * 1.35f;
                    CurrentCenter = SnapToGround(_anchorPos + swirlOffset);
                    ApplyHelixSwirlPull(dt);
                    break;

                case SpellTrajectory.Redeo:
                    // Bumerangue de área: avança até metade da duração e retorna ao ponto de origem
                    float boomDist = normProgress <= 0.5f ? (normProgress * 2f) : ((1f - normProgress) * 2f);
                    CurrentCenter = SnapToGround(_anchorPos + _forwardDir * (boomDist * 14f));
                    break;

                case SpellTrajectory.Fulgur:
                    // Zigue-zague de área avançando em quebras angulares rápidas
                    Vector3 fRight = Vector3.Cross(Vector3.up, _forwardDir).normalized;
                    float zig = Mathf.Sign(Mathf.Sin(normProgress * Mathf.PI * 8f)) * 3.2f;
                    CurrentCenter = SnapToGround(_anchorPos + _forwardDir * (normProgress * 15f) + fRight * zig);
                    break;

                case SpellTrajectory.Subter:
                    // Avança rente ao solo deixando rastro subterrâneo
                    CurrentCenter = SnapToGround(_anchorPos + _forwardDir * (normProgress * 16f));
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
            float dropDuration = isCado ? Mathf.Max(0.42f, travelTime * 1.35f) : Mathf.Max(0.15f, travelTime);

            GameObject orb = SpellObjectPool.SpawnPooledPentaOrb(startPos, scale: isCado ? 0.88f : 0.65f, lifetimeSeconds: dropDuration + 0.25f, profile: _profile);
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
                if (d.go != null)
                    d.go.transform.position = Vector3.Lerp(d.startPos, d.endPos, p);

                if (p >= 1f)
                {
                    Vector3 hitPos = _circle.location == CastLocation.Cado ? d.endPos : d.startPos + Vector3.up * 0.6f;
                    ApplyImpactAt(hitPos, d.radius, d.damage, d.carveCrater, craterRadius: 1.55f, knockUp: 3.5f);
                    if (d.go != null) SpellObjectPool.Release(d.go);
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
            ArcaneCombatUtils.SpawnBurst(pos + Vector3.up * 0.4f, radius * 0.75f, _profile != null ? _profile.PrimaryColor : Color.cyan, null);

            if (!_isOwnerAuthority) return;

            if (_executor != null && _profile != null && damage > 0f)
                _executor.ApplyAreaEffectAuthoritative(pos, radius, _profile, _owner, damage);

            if (knockUp > 0.1f)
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

        private void BuildCadoTelegraphVisual(float radius)
        {
            SpellElementFlyweight fw = SpellElementFlyweight.Get(_profile);
            Material sharedMat = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);

            _telegraphRoot = new GameObject("PentaCadoTelegraph");
            _telegraphRoot.transform.position = CurrentCenter + Vector3.up * 0.14f;

            // Anel externo gigante no chão
            CreateFlyweightRing(_telegraphRoot.transform, "OuterTelegraphRing", radius, 0.18f, sharedMat, fw.PrimaryColor, fw.HdrCoreColor);

            // Anel interno que encolhe conforme carrega (1.35s)
            GameObject chargeHolder = new GameObject("ChargeRingHolder");
            chargeHolder.transform.SetParent(_telegraphRoot.transform, false);
            _telegraphChargeRing = chargeHolder.transform;
            CreateFlyweightRing(_telegraphChargeRing, "InnerChargeRing", radius * 0.88f, 0.14f, sharedMat, fw.SecondaryColor, fw.HdrOuterColor);

            // Portal celeste gigante nas nuvens (y = impactPoint.y + 95f) voltado para baixo
            EnsureSkyPortalVisual(radius * 2.4f);

            // Meteoro/orbe descendo lá do portal celeste (95m de altura) com rastro (Trail)
            if (_circle.effectMode != SpellEffectMode.Flux)
            {
                GameObject skyOrb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                skyOrb.name = "CadoSkyApproach";
                Collider c = skyOrb.GetComponent<Collider>();
                if (c != null) Destroy(c);
                skyOrb.transform.position = CurrentCenter + Vector3.up * SkyPortalHeight;
                skyOrb.transform.localScale = Vector3.one * (_circle.effectMode == SpellEffectMode.Fragor ? 3.2f : 1.9f);
                Renderer r = skyOrb.GetComponent<Renderer>();
                if (r != null)
                {
                    r.sharedMaterial = SpellElementFlyweight.GetSharedUnlitMaterial();
                    SpellElementFlyweight.ApplyColorWithPropertyBlock(r, fw.PrimaryColor, fw.HdrCoreColor);
                }

                TrailRenderer tr = skyOrb.AddComponent<TrailRenderer>();
                tr.time = 0.45f;
                tr.startWidth = _circle.effectMode == SpellEffectMode.Fragor ? 2.6f : 1.4f;
                tr.endWidth = 0.12f;
                tr.numCapVertices = 0;
                tr.sharedMaterial = sharedMat;
                tr.startColor = fw.HdrCoreColor;
                tr.endColor = new Color(fw.PrimaryColor.r, fw.PrimaryColor.g, fw.PrimaryColor.b, 0f);
                SpellElementFlyweight.ApplyColorWithPropertyBlock(tr, fw.PrimaryColor, fw.HdrCoreColor);

                _skyDropVisual = skyOrb.transform;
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

            // Círculo mágico celeste gigante horizontal (duplo anel + estrela/pentagrama interno)
            CreateFlyweightRing(_skyPortalRoot, "SkyPortalOuterRing", portalRadius, 0.65f, sharedMat, fw.PrimaryColor, fw.HdrCoreColor);
            CreateFlyweightRing(_skyPortalRoot, "SkyPortalInnerRing", portalRadius * 0.68f, 0.45f, sharedMat, fw.SecondaryColor, fw.HdrOuterColor);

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

            if (isCado) EnsureSkyPortalVisual(_baseRadius * 2.4f);

            // Camada 1: Núcleo Interno (CoreBeam) — 40% largura, branco/claro HDR forte, numCapVertices = 0
            GameObject coreGo = new GameObject("CoreBeam");
            coreGo.transform.SetParent(_activePillarRoot.transform, false);
            _coreBeamLine = coreGo.AddComponent<LineRenderer>();
            _coreBeamLine.useWorldSpace = true;
            _coreBeamLine.positionCount = 2;
            _coreBeamLine.numCapVertices = 0;
            _coreBeamLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _coreBeamLine.sharedMaterial = sharedAdd;
            Color hdrWhiteCore = new Color(
                Mathf.Clamp(Mathf.Lerp(fw.PrimaryColor.r, 1f, 0.80f) * 2.35f, 0f, 2.5f),
                Mathf.Clamp(Mathf.Lerp(fw.PrimaryColor.g, 1f, 0.80f) * 2.35f, 0f, 2.5f),
                Mathf.Clamp(Mathf.Lerp(fw.PrimaryColor.b, 1f, 0.80f) * 2.35f, 0f, 2.5f),
                1f);
            _coreBeamLine.startColor = hdrWhiteCore;
            _coreBeamLine.endColor = hdrWhiteCore;
            SpellElementFlyweight.ApplyColorWithPropertyBlock(_coreBeamLine, hdrWhiteCore, hdrWhiteCore);

            // Camada 2: Aura Externa (OuterBeam) — 100% largura, cor elemental aditiva pulsando, numCapVertices = 0
            GameObject outerGo = new GameObject("OuterBeam");
            outerGo.transform.SetParent(_activePillarRoot.transform, false);
            _outerBeamLine = outerGo.AddComponent<LineRenderer>();
            _outerBeamLine.useWorldSpace = true;
            _outerBeamLine.positionCount = 2;
            _outerBeamLine.numCapVertices = 0;
            _outerBeamLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _outerBeamLine.sharedMaterial = sharedAdd;
            Color auraCol = new Color(fw.PrimaryColor.r, fw.PrimaryColor.g, fw.PrimaryColor.b, 0.58f);
            _outerBeamLine.startColor = auraCol;
            _outerBeamLine.endColor = auraCol;
            SpellElementFlyweight.ApplyColorWithPropertyBlock(_outerBeamLine, auraCol, fw.HdrOuterColor);

            // Base de Impacto no Solo (brilho intenso + anel no chão + faíscas contínuas acompanhando Sequor)
            GameObject baseGo = new GameObject("GroundImpactBase");
            baseGo.transform.SetParent(_activePillarRoot.transform, false);
            baseGo.transform.position = CurrentCenter + Vector3.up * 0.14f;
            _groundImpactBase = baseGo.transform;

            GameObject flashCore = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            flashCore.name = "ImpactFlashCore";
            Collider fc = flashCore.GetComponent<Collider>();
            if (fc != null) Destroy(fc);
            flashCore.transform.SetParent(_groundImpactBase, false);
            flashCore.transform.localScale = new Vector3(totalWidth * 0.95f, totalWidth * 0.42f, totalWidth * 0.95f);
            Renderer fr = flashCore.GetComponent<Renderer>();
            if (fr != null)
            {
                fr.sharedMaterial = sharedAdd;
                SpellElementFlyweight.ApplyColorWithPropertyBlock(fr, hdrWhiteCore, hdrWhiteCore);
            }

            CreateFlyweightRing(_groundImpactBase, "ImpactGroundRing", totalWidth * 1.15f, 0.22f, sharedAdd, fw.PrimaryColor, fw.HdrCoreColor);

            // Partículas contínuas de faíscas/energia subindo na base do impacto
            GameObject psGo = new GameObject("ImpactSparks");
            psGo.transform.SetParent(_groundImpactBase, false);
            ParticleSystem ps = psGo.AddComponent<ParticleSystem>();
            var main = ps.main;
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

        private void BuildHelixVortexVisual(bool isCado)
        {
            SpellElementFlyweight fw = SpellElementFlyweight.Get(_profile);
            GameObject vortex = new GameObject("PentaHelixVortex");
            vortex.transform.position = _anchorPos;
            _helixSpinnerRoot = vortex.transform;

            Material sharedMat = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            for (int i = 0; i < 4; i++)
            {
                float h = 0.6f + i * 2.2f;
                float r = 1.4f + i * 0.65f;
                CreateFlyweightRing(_helixSpinnerRoot, $"VortexRing_{i}", r, 0.12f, sharedMat, fw.PrimaryColor, fw.HdrCoreColor, yOffset: h);
            }
        }

        private void UpdateDynamicVisuals(float dt)
        {
            if (_activePillarRoot != null)
            {
                _activePillarRoot.transform.position = CurrentCenter;
                _activePillarRoot.transform.Rotate(0f, 140f * dt, 0f, Space.Self);
            }
            if (_helixSpinnerRoot != null)
            {
                _helixSpinnerRoot.position = _anchorPos;
                _helixSpinnerRoot.Rotate(0f, 260f * dt, 0f, Space.Self);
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
            CombatantIdentity[] all = Object.FindObjectsByType<CombatantIdentity>();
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
