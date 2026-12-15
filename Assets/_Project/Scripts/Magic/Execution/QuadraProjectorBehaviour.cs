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
using UnityEngine.Rendering;

namespace MagicWorld.Magic.Execution
{
    /// <summary>
    /// Projetor / Lente Direcional para Quadra (Surgo) em modo Host (2 ou 3 círculos):
    /// - Flutua 1.4m à frente do conjurador acompanhando a mira da câmera em tempo real.
    /// - O Elemento do Quadra (Círculo 0) define o formato físico da projeção:
    ///   1. Ventus: Lança-Chamas / Sopro Cônico Contínuo (14m, cone 2 camadas + partículas)
    ///   2. Terra: Jorro Pesado em Arco Parabólico com gravidade (0.14s)
    ///   3. Lux: Lente / Feixe Concentrado Perfurante (32m, ticks 0.15s + recuo visual)
    ///   4. Aqua: Onda Horizontal Larga (6.5m) varrendo o solo à frente
    ///   5. Gravis / Umbra / Ignis: Canhão de Compressão (esferas ampliadas 1.45x)
    /// - O Círculo 1 (+ Círculo 2 fundido automaticamente) define a matéria/elemento projetado.
    /// </summary>
    public sealed class QuadraProjectorBehaviour : MonoBehaviour
    {
        private const int BufferSize = 48;
        private const float CloseDuration = 0.25f;
        private const float NozzleForwardOffset = 1.4f;
        private const float ConeMaxRange = 14.0f;
        private const float ConeHalfAngleDeg = 18.0f;

        private static MaterialPropertyBlock _sharedMpb;
        private static MaterialPropertyBlock SharedMpb => _sharedMpb ?? (_sharedMpb = new MaterialPropertyBlock());
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int SecondaryColorId = Shader.PropertyToID("_SecondaryColor");
        private static readonly int ScrollSpeedId = Shader.PropertyToID("_ScrollSpeed");
        private static readonly int NoiseScaleId = Shader.PropertyToID("_NoiseScale");
        private static readonly int FresnelPowerId = Shader.PropertyToID("_FresnelPower");
        private static readonly int AlphaFadeId = Shader.PropertyToID("_AlphaFade");

        private readonly Collider[] _overlapBuffer = new Collider[BufferSize];
        private readonly HashSet<int> _processedIds = new HashSet<int>();

        private MagicCircleData _hostCircle;
        private ResolvedElementProfile _hostProfile;
        private MagicCircleData _payloadCircle;
        private ResolvedElementProfile _payloadProfile;
        private CombatantIdentity _owner;
        private NetworkMagePlayer _ownerMage;
        private ModularSpellExecutor _executor;
        private bool _isOwnerAuthority;

        private Vector3 _smoothDir;
        private float _duration;
        private float _elapsed;
        private float _actionTimer;
        private float _voxelCarveTimer;
        private float _recoilOffset;
        private int _castSeed;
        private bool _closingStarted;
        private bool _destroyedScheduled;

        private Transform _visualRoot;
        private Transform _frameRoot;
        private Transform _outerCone;
        private Transform _innerCone;
        private LineRenderer _luxCoreLine;
        private LineRenderer _luxOuterLine;
        private ParticleSystem _projectorParticles;
        private SpellLoopAudioHandle _loopAudio;

        public MagicElement HostElement => _hostCircle != null ? _hostCircle.element : MagicElement.None;
        public ResolvedElementProfile PayloadProfile => _payloadProfile;
        public bool HasConeVisual => _outerCone != null;
        public int HeavyArcDropsSpawned { get; private set; }
        public int CompressionShotsFired { get; private set; }
        public int HorizontalWavesSpawned { get; private set; }

        public static void InterruptForOwner(CombatantIdentity owner)
        {
            if (owner == null) return;
            QuadraProjectorBehaviour[] active = FindObjectsByType<QuadraProjectorBehaviour>();
            for (int i = 0; i < active.Length; i++)
            {
                if (active[i] != null && active[i]._owner == owner)
                    Destroy(active[i].gameObject);
            }
        }

        public void Initialize(
            MagicCircleData hostCircle,
            ResolvedElementProfile hostProfile,
            MagicCircleData payloadCircle,
            ResolvedElementProfile payloadProfile,
            CombatantIdentity owner,
            ModularSpellExecutor executor,
            Vector3 initialAimDir,
            int castSeed)
        {
            _hostCircle = hostCircle;
            _hostProfile = hostProfile;
            _payloadCircle = payloadCircle;
            _payloadProfile = payloadProfile ?? hostProfile;
            _owner = owner;
            _executor = executor;
            _castSeed = castSeed;
            _smoothDir = initialAimDir.sqrMagnitude > 0.001f ? initialAimDir.normalized : Vector3.forward;

            if (_owner != null)
                _ownerMage = _owner.GetComponent<NetworkMagePlayer>();
            _isOwnerAuthority = CheckIsOwnerAuthority(owner);

            _duration = hostCircle.effectMode == SpellEffectMode.Flux
                ? 3.2f
                : (hostCircle.effectMode == SpellEffectMode.Fragor ? 1.4f : 2.6f);

            UpdateAnchorTransform(1.0f);
            BuildNozzleFrameVisual();
            BuildProjectionVisual();

            _loopAudio = SpellAudioLibrary.AttachFluxLoop(gameObject, _payloadProfile, 0.65f);
            SpellAudioLibrary.PlayCast(_hostProfile, transform.position);
        }

        private void OnDestroy()
        {
            if (_loopAudio != null) _loopAudio.FadeOutAndStop(0.15f);
        }

        private void Update()
        {
            if (_destroyedScheduled) return;

            float dt = Time.deltaTime;
            _elapsed += dt;

            UpdateAnchorTransform(dt);

            if (_recoilOffset > 0f)
                _recoilOffset = Mathf.MoveTowards(_recoilOffset, 0f, dt * 1.8f);
            if (_frameRoot != null)
                _frameRoot.localPosition = new Vector3(0f, 0f, -_recoilOffset);

            // Encerramento suave nos últimos 0.25s
            float remaining = _duration - _elapsed;
            if (remaining <= CloseDuration)
            {
                if (!_closingStarted)
                {
                    _closingStarted = true;
                    if (_loopAudio != null) _loopAudio.FadeOutAndStop(CloseDuration);
                    if (_projectorParticles != null)
                        _projectorParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }

                float closeNorm = Mathf.Clamp01(remaining / CloseDuration);
                if (_visualRoot != null)
                    _visualRoot.localScale = Vector3.one * Mathf.Max(0.001f, closeNorm);

                if (remaining <= 0f)
                {
                    _destroyedScheduled = true;
                    if (_visualRoot != null) _visualRoot.gameObject.SetActive(false);
                    Destroy(gameObject, 0.85f);
                }
                return;
            }

            TickProjection(dt);
        }

        private void UpdateAnchorTransform(float dt)
        {
            Vector3 desiredDir = _smoothDir;
            if (_ownerMage != null)
            {
                if (_ownerMage.PlayerCamera != null && _ownerMage.PlayerCamera.enabled)
                    desiredDir = _ownerMage.PlayerCamera.transform.forward;
                else
                    desiredDir = Quaternion.Euler(_ownerMage.NetworkPitch, _ownerMage.NetworkYaw, 0f) * Vector3.forward;
            }
            else if (_owner != null)
            {
                desiredDir = _owner.transform.forward;
            }

            if (desiredDir.sqrMagnitude > 0.001f)
                _smoothDir = Vector3.Slerp(_smoothDir, desiredDir.normalized, Mathf.Clamp01(dt * 18f)).normalized;

            Vector3 origin;
            if (_ownerMage != null && _ownerMage.ActiveStaffTip != null)
                origin = _ownerMage.ActiveStaffTip.position + _smoothDir * NozzleForwardOffset;
            else if (_owner != null)
                origin = _owner.transform.position + Vector3.up * 1.35f + _smoothDir * NozzleForwardOffset;
            else
                origin = transform.position;

            transform.position = origin;
            transform.rotation = Quaternion.LookRotation(_smoothDir, Vector3.up);
        }

        // ==================== VISUAIS DO BOCAL E FORMATO ====================

        private void BuildNozzleFrameVisual()
        {
            GameObject vRoot = new GameObject("ProjectorVisualRoot");
            vRoot.transform.SetParent(transform, false);
            _visualRoot = vRoot.transform;

            GameObject frameGo = new GameObject("QuadraProjectorFrame");
            frameGo.transform.SetParent(_visualRoot, false);
            _frameRoot = frameGo.transform;

            SpellElementFlyweight hostFw = SpellElementFlyweight.Get(_hostProfile);
            Material addMat = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);

            CreateSquareRunicLoop(_frameRoot, "OuterSquare", 0.52f, 0.055f, addMat, hostFw.PrimaryColor, hostFw.HdrCoreColor);
            CreateSquareRunicLoop(_frameRoot, "InnerSquare", 0.36f, 0.035f, addMat, hostFw.SecondaryColor, hostFw.HdrOuterColor, rotZ: 45f);
        }

        private void BuildProjectionVisual()
        {
            SpellElementFlyweight payFw = SpellElementFlyweight.Get(_payloadProfile);
            Color primary = payFw != null ? payFw.HdrCoreColor : Color.cyan;
            Color secondary = payFw != null ? payFw.HdrOuterColor : Color.white;

            switch (HostElement)
            {
                case MagicElement.Ventus:
                    BuildVentusConeVisual(primary, secondary);
                    break;
                case MagicElement.Lux:
                    BuildLuxConcentratedBeamVisual(primary, secondary);
                    break;
            }
        }

        private void BuildVentusConeVisual(Color primary, Color secondary)
        {
            Mesh funnel = ProceduralSpellMeshCache.GetInvertedFunnelMesh();
            Material vortexMat = PentaFluxArchetypeBuilder.GetSharedVortexScrollMaterial();

            // 2 camadas de funil rotacionado 90° para frente (+Z): ponta fina no Quadra, boca larga (3.2m) a 14m
            float lengthScale = ConeMaxRange / 12f;
            float outerRadial = 3.2f / 2.6f;

            GameObject outer = CreateConeLayer("VentusOuterCone", funnel, new Vector3(outerRadial, lengthScale, outerRadial),
                vortexMat, primary, secondary, new Vector4(0.85f, -2.4f, 0f, 0f), 4.5f, 2.0f, 0.62f);
            _outerCone = outer.transform;

            GameObject inner = CreateConeLayer("VentusInnerCone", funnel, new Vector3(outerRadial * 0.56f, lengthScale * 0.94f, outerRadial * 0.56f),
                vortexMat, secondary, Color.white * 1.5f, new Vector4(-1.4f, -3.2f, 0f, 0f), 5.8f, 1.6f, 0.78f);
            _innerCone = inner.transform;

            // ParticleSystem cônico (angle = 16°, speed = 16..22, lifetime = 0.45..0.75)
            GameObject psGo = new GameObject("VentusConeParticles");
            psGo.transform.SetParent(transform, false);
            _projectorParticles = psGo.AddComponent<ParticleSystem>();
            var main = _projectorParticles.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.75f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(16f, 22f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.32f, 0.78f);
            main.startColor = primary;
            main.maxParticles = 96;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var em = _projectorParticles.emission;
            em.rateOverTime = 72f;

            var sh = _projectorParticles.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 16f;
            sh.radius = 0.42f;

            ParticleSystemRenderer psr = psGo.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            SpellElementFlyweight.ApplyColorWithPropertyBlock(psr, primary, secondary);
        }

        private void BuildLuxConcentratedBeamVisual(Color primary, Color secondary)
        {
            Material addMat = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            _luxCoreLine = CreateBeamLine("LuxLensCoreBeam", 0.14f, addMat, Color.white * 2.2f);
            _luxOuterLine = CreateBeamLine("LuxLensOuterBeam", 0.36f, addMat, primary);
        }

        // ==================== EXECUÇÃO POR FORMATO (5 MODOS) ====================

        private void TickProjection(float dt)
        {
            if (_outerCone != null) _outerCone.Rotate(0f, 180f * dt, 0f, Space.Self);
            if (_innerCone != null) _innerCone.Rotate(0f, -310f * dt, 0f, Space.Self);

            switch (HostElement)
            {
                case MagicElement.Ventus:
                    TickVentusCone(dt);
                    break;
                case MagicElement.Terra:
                    TickTerraHeavyArc(dt);
                    break;
                case MagicElement.Lux:
                    TickLuxConcentratedBeam(dt);
                    break;
                case MagicElement.Aqua:
                    TickAquaHorizontalWave(dt);
                    break;
                default: // Gravis, Umbra, Ignis -> Canhão de Compressão
                    TickCompressionCannon(dt);
                    break;
            }
        }

        private void TickVentusCone(float dt)
        {
            _actionTimer -= dt;
            _voxelCarveTimer -= dt;
            if (_actionTimer > 0f) return;
            _actionTimer = 0.18f;

            Vector3 origin = transform.position;
            Vector3 fwd = _smoothDir;

            if (_isOwnerAuthority)
            {
                int count = Physics.OverlapSphereNonAlloc(origin + fwd * (ConeMaxRange * 0.5f), ConeMaxRange * 0.65f, _overlapBuffer, ~0, QueryTriggerInteraction.Collide);
                _processedIds.Clear();

                for (int i = 0; i < count; i++)
                {
                    Collider col = _overlapBuffer[i];
                    if (col == null) continue;
                    CombatantIdentity target = col.GetComponentInParent<CombatantIdentity>();
                    if (target == null || target == _owner) continue;
                    if (!_processedIds.Add(target.gameObject.GetHashCode())) continue;

                    Vector3 toTarget = (target.transform.position + Vector3.up * 0.9f) - origin;
                    float dist = toTarget.magnitude;
                    if (dist > ConeMaxRange || dist < 0.2f) continue;
                    if (Vector3.Angle(fwd, toTarget / dist) > ConeHalfAngleDeg) continue;

                    if (_executor != null && _payloadProfile != null)
                        _executor.ApplyAreaEffectAuthoritative(target.transform.position, 2.2f, _payloadProfile, _owner, _payloadProfile.BaseDamage * 0.26f);

                    Vector3 push = fwd * 5.2f + Vector3.up * 1.2f;
                    NetworkMagePlayer tm = target.GetComponent<NetworkMagePlayer>();
                    if (tm != null) tm.RequestApplyExternalPull(push);
                    PhysicsImpulseReceiver imp = target.GetComponent<PhysicsImpulseReceiver>();
                    if (imp != null) imp.AddImpulse(push);
                }

                // Desgaste gradual de voxels na ponta do cone
                if (_voxelCarveTimer <= 0f)
                {
                    _voxelCarveTimer = 0.45f;
                    if (Physics.Raycast(origin, fwd, out RaycastHit hit, ConeMaxRange, ~0, QueryTriggerInteraction.Ignore))
                    {
                        if (hit.collider.GetComponentInParent<CombatantIdentity>() == null)
                            CarveVoxels(hit.point, Mathf.Clamp(_payloadProfile.VoxelExplosionRadius * 0.55f, 1.0f, 1.8f));
                    }
                }
            }
        }

        private void TickTerraHeavyArc(float dt)
        {
            _actionTimer -= dt;
            if (_actionTimer > 0f) return;
            _actionTimer = 0.14f;

            HeavyArcDropsSpawned++;
            Vector3 spread = new Vector3(Random.Range(-0.08f, 0.08f), Random.Range(0.05f, 0.16f), Random.Range(-0.08f, 0.08f));
            Vector3 launchDir = (_smoothDir + spread).normalized;
            Vector3 spawnPos = transform.position + _smoothDir * 0.35f;

            GameObject blob = SpellObjectPool.SpawnPooledPentaOrb(spawnPos, scale: 0.52f, lifetimeSeconds: 2.2f, profile: _payloadProfile);
            if (blob != null)
            {
                HeavyArcDroplet drop = blob.GetComponent<HeavyArcDroplet>();
                if (drop == null) drop = blob.AddComponent<HeavyArcDroplet>();
                drop.Launch(launchDir * 17.5f, _payloadProfile, _owner, _executor, _isOwnerAuthority);
            }
            _recoilOffset = 0.08f;
        }

        private void TickLuxConcentratedBeam(float dt)
        {
            const float range = 32f;
            Vector3 start = transform.position;
            Vector3 end = start + _smoothDir * range;
            bool hitAny = false;
            RaycastHit mainHit = default;

            if (Physics.Raycast(start, _smoothDir, out RaycastHit hit, range, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<CombatantIdentity>() != _owner)
                {
                    end = hit.point;
                    mainHit = hit;
                    hitAny = true;
                }
            }

            if (_luxCoreLine != null)
            {
                _luxCoreLine.SetPosition(0, start);
                _luxCoreLine.SetPosition(1, end);
            }
            if (_luxOuterLine != null)
            {
                _luxOuterLine.SetPosition(0, start);
                _luxOuterLine.SetPosition(1, end);
            }

            _actionTimer -= dt;
            if (_actionTimer > 0f) return;
            _actionTimer = 0.15f;
            _recoilOffset = 0.14f;

            if (_isOwnerAuthority && hitAny && _executor != null && _payloadProfile != null)
            {
                _executor.ApplyAreaEffectAuthoritative(mainHit.point, 2.0f, _payloadProfile, _owner, _payloadProfile.BaseDamage * 0.30f);
                CarveVoxels(mainHit.point, Mathf.Clamp(_payloadProfile.VoxelExplosionRadius * 0.45f, 0.9f, 1.5f));
            }
        }

        private void TickAquaHorizontalWave(float dt)
        {
            _actionTimer -= dt;
            if (_actionTimer > 0f) return;
            _actionTimer = 0.65f;

            HorizontalWavesSpawned++;
            Vector3 flatFwd = new Vector3(_smoothDir.x, 0f, _smoothDir.z);
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
            flatFwd.Normalize();

            GameObject waveGo = new GameObject($"AquaProjectorWave_{_payloadProfile.DialectWord}");
            waveGo.transform.position = SpellTrap.SnapToGround(transform.position) + Vector3.up * 0.65f;
            HorizontalGroundWave wave = waveGo.AddComponent<HorizontalGroundWave>();
            wave.Launch(flatFwd, width: 6.5f, speed: 15.5f, lifetime: 1.35f, _payloadProfile, _owner, _executor, _isOwnerAuthority);
            _recoilOffset = 0.16f;
        }

        private void TickCompressionCannon(float dt)
        {
            _actionTimer -= dt;
            if (_actionTimer > 0f) return;
            _actionTimer = 0.72f;

            CompressionShotsFired++;
            _recoilOffset = 0.24f;
            if (_executor == null || _payloadProfile == null) return;

            MagicCircleData shotCircle = _payloadCircle != null ? _payloadCircle.Clone() : new MagicCircleData();
            shotCircle.shape = InvocationShape.Trias;
            shotCircle.trajectory = SpellTrajectory.Vor;
            shotCircle.location = CastLocation.Locus;
            shotCircle.effectMode = SpellEffectMode.Fragor;

            Vector3 spawnPos = transform.position + _smoothDir * 0.55f;
            Vector3 aimPt = spawnPos + _smoothDir * 24f;

            // Dispara esfera comprimida e ampliada (1.45x escala) com física do elemento
            GameObject proj = SpellVisualAssembler.BuildTriasProjectile(shotCircle, _payloadProfile, spawnPos, _smoothDir, isHeavyFragor: true);
            proj.transform.localScale *= 1.45f;

            if (HostElement == MagicElement.Gravis || _payloadProfile.PullsObjects)
            {
                GravityWellField gField = proj.AddComponent<GravityWellField>();
                gField.ConfigureField(_payloadProfile, _owner, radius: 5.5f, strength: 15f, flowDirection: Vector3.zero, affectOwner: false);
            }

            Rigidbody rb = proj.AddComponent<Rigidbody>();
            rb.useGravity = false;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            float speed = _payloadProfile.BaseSpeed * 1.15f;
            rb.linearVelocity = _smoothDir * speed;

            ModularProjectileDriver driver = proj.AddComponent<ModularProjectileDriver>();
            driver.Initialize(_payloadProfile, _owner, _executor, SpellTrajectory.Vor, SpellEffectMode.Fragor,
                spawnPos, _smoothDir, aimPt, speed, isHeavy: true, damageScale: 1.25f, shotSeed: _castSeed + CompressionShotsFired, onHitPayload: null, powerLevel: 3);
            Destroy(proj, 5.0f);
        }

        // ==================== HELPERS ====================

        private GameObject CreateConeLayer(string name, Mesh mesh, Vector3 scale, Material mat, Color primary, Color secondary, Vector4 scroll, float noiseScale, float fresnel, float alphaFade)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(_visualRoot, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = scale;

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;

            SharedMpb.Clear();
            SharedMpb.SetColor(BaseColorId, primary);
            SharedMpb.SetColor(SecondaryColorId, secondary);
            SharedMpb.SetVector(ScrollSpeedId, scroll);
            SharedMpb.SetFloat(NoiseScaleId, noiseScale);
            SharedMpb.SetFloat(FresnelPowerId, fresnel);
            SharedMpb.SetFloat(AlphaFadeId, alphaFade);
            mr.SetPropertyBlock(SharedMpb);
            return go;
        }

        private LineRenderer CreateBeamLine(string name, float width, Material mat, Color col)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(_visualRoot, false);
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.sharedMaterial = mat;
            lr.startColor = col;
            lr.endColor = col;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            SpellElementFlyweight.ApplyColorWithPropertyBlock(lr, col, col);
            return lr;
        }

        private static void CreateSquareRunicLoop(Transform parent, string name, float halfSize, float width, Material mat, Color col, Color hdr, float rotZ = 0f)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localRotation = Quaternion.Euler(0f, 0f, rotZ);

            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            lr.positionCount = 4;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.sharedMaterial = mat;
            lr.startColor = col;
            lr.endColor = hdr;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            SpellElementFlyweight.ApplyColorWithPropertyBlock(lr, col, hdr);

            lr.SetPosition(0, new Vector3(-halfSize, -halfSize, 0f));
            lr.SetPosition(1, new Vector3(halfSize, -halfSize, 0f));
            lr.SetPosition(2, new Vector3(halfSize, halfSize, 0f));
            lr.SetPosition(3, new Vector3(-halfSize, halfSize, 0f));
        }

        private static void CarveVoxels(Vector3 pos, float radius)
        {
            if (VoxelNetworkManager.Instance != null && VoxelNetworkManager.Instance.Object != null && VoxelNetworkManager.Instance.Object.IsValid)
                VoxelNetworkManager.Instance.RequestExplodeRadius(pos, radius, 0.25f);
            else
                VoxelWorldManager.Instance?.ExplodeRadius(pos, radius, 0.25f);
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

    /// <summary>Gota/jato pesado em arco parabólico com gravidade (Quadra Terra Host).</summary>
    public sealed class HeavyArcDroplet : MonoBehaviour
    {
        private Vector3 _velocity;
        private ResolvedElementProfile _profile;
        private CombatantIdentity _owner;
        private ModularSpellExecutor _executor;
        private bool _isOwnerAuthority;
        private bool _active;

        public void Launch(Vector3 initialVel, ResolvedElementProfile profile, CombatantIdentity owner, ModularSpellExecutor executor, bool isOwnerAuth)
        {
            _velocity = initialVel;
            _profile = profile;
            _owner = owner;
            _executor = executor;
            _isOwnerAuthority = isOwnerAuth;
            _active = true;
        }

        private void FixedUpdate()
        {
            if (!_active) return;
            float dt = Time.fixedDeltaTime;
            _velocity += Vector3.down * (22f * dt);
            Vector3 step = _velocity * dt;

            if (Physics.Raycast(transform.position, step.normalized, out RaycastHit hit, step.magnitude + 0.35f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<CombatantIdentity>() != _owner)
                {
                    Impact(hit.point);
                    return;
                }
            }

            transform.position += step;
        }

        private void Impact(Vector3 pos)
        {
            _active = false;
            ArcaneCombatUtils.SpawnBurst(pos + Vector3.up * 0.2f, 1.9f, _profile != null ? _profile.PrimaryColor : Color.red, null);
            if (_isOwnerAuthority && _executor != null && _profile != null)
            {
                _executor.ApplyAreaEffectAuthoritative(pos, 2.4f, _profile, _owner, _profile.BaseDamage * 0.32f);
                if (VoxelNetworkManager.Instance != null && VoxelNetworkManager.Instance.Object != null && VoxelNetworkManager.Instance.Object.IsValid)
                    VoxelNetworkManager.Instance.RequestExplodeRadius(pos, 1.25f, 0.25f);
                else
                    VoxelWorldManager.Instance?.ExplodeRadius(pos, 1.25f, 0.25f);
            }
            if (!SpellObjectPool.Release(gameObject))
                Destroy(gameObject);
        }
    }

    /// <summary>Onda horizontal larga rente ao chão (Quadra Aqua Host).</summary>
    public sealed class HorizontalGroundWave : MonoBehaviour
    {
        private const int BufferSize = 32;
        private readonly Collider[] _buffer = new Collider[BufferSize];
        private readonly HashSet<int> _hitIds = new HashSet<int>();

        private Vector3 _dir;
        private float _width;
        private float _speed;
        private float _remaining;
        private ResolvedElementProfile _profile;
        private CombatantIdentity _owner;
        private ModularSpellExecutor _executor;
        private bool _isOwnerAuthority;

        public void Launch(Vector3 dir, float width, float speed, float lifetime, ResolvedElementProfile profile, CombatantIdentity owner, ModularSpellExecutor executor, bool isOwnerAuth)
        {
            _dir = dir;
            _width = width;
            _speed = speed;
            _remaining = lifetime;
            _profile = profile;
            _owner = owner;
            _executor = executor;
            _isOwnerAuthority = isOwnerAuth;

            transform.rotation = Quaternion.LookRotation(_dir, Vector3.up);
            SpellElementFlyweight fw = SpellElementFlyweight.Get(_profile);
            LineRenderer lr = gameObject.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.positionCount = 2;
            lr.startWidth = 0.55f;
            lr.endWidth = 0.55f;
            lr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            lr.startColor = fw.PrimaryColor;
            lr.endColor = fw.HdrCoreColor;
            SpellElementFlyweight.ApplyColorWithPropertyBlock(lr, fw.PrimaryColor, fw.HdrCoreColor);
            lr.SetPosition(0, new Vector3(-_width * 0.5f, 0f, 0f));
            lr.SetPosition(1, new Vector3(_width * 0.5f, 0f, 0f));
        }

        private void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            _remaining -= dt;
            if (_remaining <= 0f) { Destroy(gameObject); return; }

            Vector3 next = transform.position + _dir * (_speed * dt);
            transform.position = SpellTrap.SnapToGround(next) + Vector3.up * 0.65f;

            if (!_isOwnerAuthority) return;

            int count = Physics.OverlapBoxNonAlloc(transform.position, new Vector3(_width * 0.5f, 0.9f, 0.8f), _buffer, transform.rotation, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                CombatantIdentity target = _buffer[i].GetComponentInParent<CombatantIdentity>();
                if (target == null || target == _owner) continue;
                if (!_hitIds.Add(target.gameObject.GetHashCode())) continue;

                if (_executor != null && _profile != null)
                    _executor.ApplyAreaEffectAuthoritative(target.transform.position, 2.2f, _profile, _owner, _profile.BaseDamage * 0.55f);

                Vector3 push = _dir * 10.5f + Vector3.up * 3.0f;
                NetworkMagePlayer tm = target.GetComponent<NetworkMagePlayer>();
                if (tm != null) tm.RequestApplyExternalPull(push);
                PhysicsImpulseReceiver imp = target.GetComponent<PhysicsImpulseReceiver>();
                if (imp != null) imp.AddImpulse(push);
            }
        }
    }
}
