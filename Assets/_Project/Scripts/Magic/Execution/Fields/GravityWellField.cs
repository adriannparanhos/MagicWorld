using System.Collections.Generic;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Visuals;
using MagicWorld.Networking;
using MagicWorld.VoxelWorld;
using UnityEngine;

namespace MagicWorld.Magic.Execution.Fields
{
    /// <summary>
    /// Campo físico gravitacional real (Gravis / Nihil / PullsObjects == true):
    /// - Sucção 3D contínua em FixedUpdate via Physics.OverlapSphereNonAlloc (zero GC).
    /// - Curva projéteis (ModularProjectileDriver / SpellProjectile) em direção ao núcleo
    ///   e consome no horizonte de eventos (ShatterFromClash), aumentando o dano do colapso final.
    /// - Suporta modo orbital (para Orbis: entorta projéteis inimigos ao redor sem puxar para o conjurador).
    /// - Visual opcional de Singularidade (esfera preta sólida Unlit + anel energético/Fresnel).
    /// </summary>
    public sealed class GravityWellField : MonoBehaviour, ISpellField
    {
        private const int BufferSize = 48;
        public const int MaxActiveDebris = 18;
        public const float DebrisRipInterval = 0.25f;

        private readonly Collider[] _overlapBuffer = new Collider[BufferSize];
        private readonly HashSet<int> _processedFrameIds = new HashSet<int>();
        private readonly List<Rigidbody> _orbitingDebris = new List<Rigidbody>(MaxActiveDebris);

        private ResolvedElementProfile _profile;
        private CombatantIdentity _owner;
        private float _radius = 6.5f;
        private float _strength = 16f;
        private float _eventHorizonRadius = 1.25f;
        private bool _affectOwner;
        private bool _isActive = true;
        private bool _orbitalDeflectMode;
        private bool _shrapnelLaunched;
        private float _ripTimer = 0.15f;
        private Transform _singularityVisualRoot;
        private Transform _accretionRing;

        public float FieldRadius => _radius;
        public bool IsFieldActive => _isActive;
        public bool OrbitalDeflectMode => _orbitalDeflectMode;
        public int ConsumedProjectileCount { get; private set; }
        public float BonusCollapseDamage { get; private set; }
        public int EntitiesPulledCount { get; private set; }
        public int ProjectilesCurvedCount { get; private set; }
        public int OrbitingDebrisCount => _orbitingDebris.Count;
        public int TotalDebrisRippedCount { get; private set; }
        public int ShrapnelLaunchedCount { get; private set; }
        public bool HasSingularityVisual => _singularityVisualRoot != null;

        public void ConfigureField(
            ResolvedElementProfile profile,
            CombatantIdentity owner,
            float radius,
            float strength,
            Vector3 flowDirection,
            bool affectOwner = false)
        {
            _profile = profile;
            _owner = owner;
            _radius = Mathf.Clamp(radius, 2.5f, 18f);
            _strength = Mathf.Max(2f, strength);
            _eventHorizonRadius = Mathf.Clamp(_radius * 0.20f, 0.85f, 2.2f);
            _affectOwner = affectOwner;
            _isActive = true;
        }

        public void SetOrbitalDeflectMode(bool orbitalMode)
        {
            _orbitalDeflectMode = orbitalMode;
        }

        public void SetFieldActive(bool active)
        {
            _isActive = active;
        }

        public void SpawnSingularityVisual(float coreRadius = 1.15f)
        {
            if (_singularityVisualRoot != null) return;

            GameObject root = new GameObject("SingularityVisual");
            root.transform.SetParent(transform, false);
            root.transform.localPosition = Vector3.up * 1.35f;
            _singularityVisualRoot = root.transform;

            // Núcleo esférico preto sólido (Unlit preto puro)
            GameObject core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            core.name = "EventHorizonCore";
            Collider col = core.GetComponent<Collider>();
            if (col != null) Destroy(col);
            core.transform.SetParent(_singularityVisualRoot, false);
            core.transform.localScale = Vector3.one * (coreRadius * 2f);
            Renderer coreRenderer = core.GetComponent<Renderer>();
            if (coreRenderer != null)
            {
                coreRenderer.sharedMaterial = SpellElementFlyweight.GetSharedUnlitMaterial();
                SpellElementFlyweight.ApplyColorWithPropertyBlock(coreRenderer, Color.black, Color.black);
                coreRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                coreRenderer.receiveShadows = false;
            }

            // Anel de energia / Fresnel cercando a singularidade
            SpellElementFlyweight fw = SpellElementFlyweight.Get(_profile);
            Color ringColor = _profile != null ? _profile.PrimaryColor : new Color(0.55f, 0.12f, 0.95f, 1f);
            Color hdrColor = fw != null ? fw.HdrCoreColor : ringColor * 2.2f;

            GameObject ringGo = new GameObject("AccretionEnergyRing");
            ringGo.transform.SetParent(_singularityVisualRoot, false);
            ringGo.transform.localRotation = Quaternion.Euler(18f, 0f, 12f);
            _accretionRing = ringGo.transform;

            LineRenderer lr = ringGo.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            const int segs = 40;
            lr.positionCount = segs;
            lr.startWidth = 0.24f;
            lr.endWidth = 0.24f;
            lr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            lr.startColor = ringColor;
            lr.endColor = hdrColor;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            SpellElementFlyweight.ApplyColorWithPropertyBlock(lr, ringColor, hdrColor);

            float ringRadius = coreRadius * 1.65f;
            for (int i = 0; i < segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                lr.SetPosition(i, new Vector3(Mathf.Cos(a) * ringRadius, 0f, Mathf.Sin(a) * ringRadius));
            }

            // Distorção gravitacional contínua do disco de acreção (_CameraOpaqueTexture)
            EnvironmentalReactionHub.SpawnLensingDistortion(_singularityVisualRoot, _singularityVisualRoot.position, coreRadius * 4.2f, hdrColor, strength: 0.11f, swirlSpeed: 4.5f, duration: 0f);
        }

        private void Update()
        {
            if (_accretionRing != null)
            {
                _accretionRing.Rotate(0f, 165f * Time.deltaTime, 35f * Time.deltaTime, Space.Self);
            }
        }

        private void FixedUpdate()
        {
            if (!_isActive) return;

            float dt = Time.fixedDeltaTime;
            Vector3 center = _singularityVisualRoot != null
                ? _singularityVisualRoot.position
                : transform.position + Vector3.up * 1.15f;

            // Arranca periodicamente (0.25s) blocos/destroços de voxels e árvores dentro do raio (limite 18 por buraco negro)
            if (!_orbitalDeflectMode)
            {
                _ripTimer -= dt;
                if (_ripTimer <= 0f)
                {
                    _ripTimer = DebrisRipInterval;
                    TryRipTerrainDebris(center);
                    EnvironmentalReactionHub.RegisterField(center, _radius * 1.25f, forceSign: -1.5f, tintType: 4f, duration: 0.65f);
                    EnvironmentalReactionHub.SpawnOrbitingTerrainDebris(center, _radius * 0.75f, count: 2, duration: 1.4f, explodeOutward: false);
                }
                StepOrbitingDebrisSpiral(center, dt);
            }

            int hitCount = Physics.OverlapSphereNonAlloc(center, _radius, _overlapBuffer, ~0, QueryTriggerInteraction.Collide);
            if (hitCount <= 0) return;

            _processedFrameIds.Clear();

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _overlapBuffer[i];
                if (col == null) continue;

                // 1) Curvatura e consumo de projéteis modulares (Trias)
                ModularProjectileDriver modProj = col.GetComponentInParent<ModularProjectileDriver>();
                if (modProj != null && modProj.IsClashActive)
                {
                    int projKey = modProj.gameObject.GetHashCode();
                    if (_processedFrameIds.Add(projKey))
                    {
                        ApplyGravityToModularProjectile(modProj, center, dt);
                    }
                    continue;
                }

                // 2) Projéteis legados (SpellProjectile)
                SpellProjectile legacyProj = col.GetComponentInParent<SpellProjectile>();
                if (legacyProj != null)
                {
                    int projKey = legacyProj.gameObject.GetHashCode();
                    if (_processedFrameIds.Add(projKey))
                    {
                        ApplyGravityToLegacyProjectile(legacyProj, center, dt);
                    }
                    continue;
                }

                // Em modo orbital (Orbis), foca apenas em curvar projéteis inimigos
                if (_orbitalDeflectMode) continue;

                // 3) Entidades / Jogadores (NetworkMagePlayer + PhysicsImpulseReceiver)
                CombatantIdentity combatant = col.GetComponentInParent<CombatantIdentity>();
                if (combatant != null)
                {
                    if (!_affectOwner && combatant == _owner) continue;
                    int entityKey = combatant.gameObject.GetHashCode();
                    if (_processedFrameIds.Add(entityKey))
                    {
                        Vector3 toCenter = center - (combatant.transform.position + Vector3.up * 0.9f);
                        float dist = toCenter.magnitude;
                        if (dist > 0.35f)
                        {
                            // Força composta em espiral orbital (atração radial + força tangencial perpendicular)
                            float invDistFactor = Mathf.Clamp(_radius / Mathf.Max(1.0f, dist), 0.55f, 3.0f);
                            Vector3 radialDir = toCenter / dist;
                            Vector3 tangentDir = Vector3.Cross(Vector3.up, radialDir);
                            if (tangentDir.sqrMagnitude < 0.001f) tangentDir = Vector3.right;
                            tangentDir.Normalize();

                            Vector3 spiralAccel = radialDir * (_strength * invDistFactor) + tangentDir * (_strength * 0.95f);

                            NetworkMagePlayer mage = combatant.GetComponent<NetworkMagePlayer>();
                            if (mage != null)
                            {
                                mage.RequestApplyExternalPull(spiralAccel * dt * 8.5f);
                                EntitiesPulledCount++;
                            }

                            PhysicsImpulseReceiver imp = combatant.GetComponent<PhysicsImpulseReceiver>();
                            if (imp != null)
                            {
                                imp.AddImpulse(spiralAccel * dt * 2.5f);
                                EntitiesPulledCount++;
                            }
                        }
                    }
                    continue;
                }

                // 4) Destroços e objetos físicos com Rigidbody livre
                Rigidbody rb = col.attachedRigidbody;
                if (rb != null && !rb.isKinematic)
                {
                    int rbKey = rb.gameObject.GetHashCode();
                    if (_processedFrameIds.Add(rbKey))
                    {
                        Vector3 toCenter = center - rb.worldCenterOfMass;
                        float dist = toCenter.magnitude;
                        if (dist > 0.25f)
                        {
                            float invDistFactor = Mathf.Clamp(_radius / Mathf.Max(0.8f, dist), 0.5f, 3.5f);
                            Vector3 radialDir = toCenter / dist;
                            Vector3 tangentDir = Vector3.Cross(Vector3.up, radialDir);
                            if (tangentDir.sqrMagnitude < 0.001f) tangentDir = Vector3.right;
                            tangentDir.Normalize();

                            rb.AddForce(radialDir * (_strength * invDistFactor * 1.9f) + tangentDir * (_strength * 1.35f), ForceMode.Acceleration);
                            EntitiesPulledCount++;
                        }
                    }
                }
            }
        }

        private void ApplyGravityToModularProjectile(ModularProjectileDriver proj, Vector3 center, float dt)
        {
            if (_orbitalDeflectMode && proj.Owner == _owner) return;

            Rigidbody rb = proj.GetComponent<Rigidbody>();
            if (rb == null || rb.isKinematic) return;

            Vector3 toCenter = center - proj.transform.position;
            float dist = toCenter.magnitude;

            if (!_orbitalDeflectMode && dist <= _eventHorizonRadius)
            {
                // Horizonte de eventos: consome o projétil e aumenta o dano do colapso final
                ConsumedProjectileCount++;
                BonusCollapseDamage += 10f * Mathf.Max(1, proj.PowerLevel);
                proj.ShatterFromClash(center);
                return;
            }

            Vector3 curVel = rb.linearVelocity;
            float speed = curVel.magnitude;
            if (speed < 0.1f) return;

            Vector3 dirToCenter = dist > 0.01f ? (toCenter / dist) : Vector3.down;
            Vector3 bendDir;
            if (_orbitalDeflectMode)
            {
                // Curva tangencialmente ao redor do conjurador (evita puxar projétil inimigo na cara do dono)
                Vector3 tangent = Vector3.Cross(Vector3.up, -dirToCenter);
                if (tangent.sqrMagnitude < 0.001f) tangent = Vector3.right;
                bendDir = (tangent.normalized * 0.85f - dirToCenter * 0.45f).normalized;
            }
            else
            {
                bendDir = dirToCenter;
            }

            float invDist = Mathf.Clamp(_radius / Mathf.Max(0.8f, dist), 0.6f, 3.2f);
            Vector3 nextVel = (curVel + bendDir * (_strength * invDist * 2.4f * dt)).normalized * speed;
            rb.linearVelocity = nextVel;
            proj.transform.rotation = Quaternion.LookRotation(nextVel.normalized, Vector3.up);
            ProjectilesCurvedCount++;
        }

        private void ApplyGravityToLegacyProjectile(SpellProjectile proj, Vector3 center, float dt)
        {
            if (_orbitalDeflectMode && _owner != null && proj.OwnerObject == _owner.gameObject) return;

            Vector3 toCenter = center - proj.transform.position;
            float dist = toCenter.magnitude;
            if (dist < 0.05f) return;

            Vector3 dir = _orbitalDeflectMode
                ? Vector3.Cross(Vector3.up, -(toCenter / dist)).normalized
                : (toCenter / dist);
            Vector3 blended = Vector3.Lerp(proj.CurrentVelocity.normalized, dir, Mathf.Clamp01(dt * 4.5f)).normalized;
            proj.DeflectOutward(blended);
            ProjectilesCurvedCount++;
        }

        private void OnDestroy()
        {
            if (!_shrapnelLaunched && !_orbitalDeflectMode && _orbitingDebris.Count > 0)
            {
                TriggerCollapseShrapnel();
            }
        }

        private void TryRipTerrainDebris(Vector3 center)
        {
            // Limpa referências destruídas antes de checar o limite de 18 destroços
            for (int i = _orbitingDebris.Count - 1; i >= 0; i--)
            {
                if (_orbitingDebris[i] == null) _orbitingDebris.RemoveAt(i);
            }
            if (_orbitingDebris.Count >= MaxActiveDebris) return;

            float angle = Random.Range(0f, Mathf.PI * 2f);
            float dist = Random.Range(Mathf.Max(1.5f, _eventHorizonRadius + 0.6f), Mathf.Max(2.5f, _radius * 0.92f));
            Vector3 probePos = new Vector3(center.x + Mathf.Cos(angle) * dist, center.y - 0.8f, center.z + Mathf.Sin(angle) * dist);

            Color debrisColor = new Color(0.42f, 0.34f, 0.26f, 1f);
            bool rippedRealVoxel = false;

            if (VoxelWorldManager.Instance != null)
            {
                float sy = VoxelWorldManager.Instance.GetSurfaceHeight(probePos.x, probePos.z);
                Vector3 voxelSample = new Vector3(probePos.x, Mathf.Max(0.5f, sy - 0.35f), probePos.z);
                BlockType blk = VoxelWorldManager.Instance.GetBlockAt(voxelSample);
                if (blk != BlockType.Air && blk != BlockType.Bedrock && blk != BlockType.Water)
                {
                    debrisColor = GetDebrisColorForBlock(blk);
                    probePos = voxelSample + Vector3.up * 0.45f;
                    // Remove o bloco no dono (ou localmente) para criar o efeito real de arrancar o terreno
                    bool isOwner = !NetworkAuthorityContext.IsOnline ||
                                   (_owner != null && _owner.GetComponent<Fusion.NetworkObject>() != null && _owner.GetComponent<Fusion.NetworkObject>().HasStateAuthority);
                    if (isOwner)
                    {
                        if (VoxelNetworkManager.Instance != null && VoxelNetworkManager.Instance.Object != null && VoxelNetworkManager.Instance.Object.IsValid)
                            VoxelNetworkManager.Instance.RequestDestroyBlockAt(voxelSample);
                        else
                            VoxelWorldManager.Instance.DestroyBlockAtLocal(voxelSample);
                    }
                    rippedRealVoxel = true;
                }
            }

            if (!rippedRealVoxel)
            {
                probePos = new Vector3(center.x + Mathf.Cos(angle) * dist, Mathf.Max(0.5f, transform.position.y + 0.45f), center.z + Mathf.Sin(angle) * dist);
            }

            GameObject chunk = GameObject.CreatePrimitive(PrimitiveType.Cube);
            chunk.name = "GravityOrbitDebris";
            chunk.transform.position = probePos;
            chunk.transform.localScale = Vector3.one * Random.Range(0.38f, 0.68f);
            chunk.transform.rotation = Random.rotation;

            Collider col = chunk.GetComponent<Collider>();
            if (col != null) col.isTrigger = true; // Evita travar jogadores enquanto orbita; no colapso vira projétil físico!

            Renderer r = chunk.GetComponent<Renderer>();
            if (r != null)
            {
                r.sharedMaterial = SpellElementFlyweight.GetSharedUnlitMaterial();
                SpellElementFlyweight.ApplyColorWithPropertyBlock(r, debrisColor);
            }

            Rigidbody rb = chunk.AddComponent<Rigidbody>();
            rb.useGravity = false;
            rb.mass = 1.5f;
            rb.linearDamping = 0.35f;
            rb.angularVelocity = Random.onUnitSphere * 6f;

            // Velocidade tangencial inicial para já subir girando em espiral
            Vector3 toCenter = center - probePos;
            Vector3 tangent = Vector3.Cross(Vector3.up, toCenter.normalized);
            if (tangent.sqrMagnitude < 0.001f) tangent = Vector3.right;
            rb.linearVelocity = tangent.normalized * 7.5f + Vector3.up * 3.8f;

            _orbitingDebris.Add(rb);
            TotalDebrisRippedCount++;
        }

        private void StepOrbitingDebrisSpiral(Vector3 center, float dt)
        {
            float targetOrbitRadius = Mathf.Clamp(_eventHorizonRadius * 1.85f, 1.8f, _radius * 0.65f);
            for (int i = _orbitingDebris.Count - 1; i >= 0; i--)
            {
                Rigidbody rb = _orbitingDebris[i];
                if (rb == null)
                {
                    _orbitingDebris.RemoveAt(i);
                    continue;
                }

                Vector3 toCenter = center - rb.position;
                float dist = toCenter.magnitude;
                if (dist < 0.1f) continue;

                Vector3 radialDir = toCenter / dist;
                Vector3 tangentDir = Vector3.Cross(Vector3.up, radialDir);
                if (tangentDir.sqrMagnitude < 0.001f) tangentDir = Vector3.right;
                tangentDir.Normalize();

                // Mantém em órbita espiral estável ao redor do horizonte de eventos
                float radialPull = dist > targetOrbitRadius ? _strength * 1.8f : -_strength * 0.45f;
                Vector3 desiredAccel = radialDir * radialPull + tangentDir * (_strength * 1.65f);
                rb.AddForce(desiredAccel, ForceMode.Acceleration);
                if (rb.linearVelocity.magnitude > 16f)
                    rb.linearVelocity = rb.linearVelocity.normalized * 16f;
            }
        }

        /// <summary>
        /// Colapso Final: arremessa todos os destroços orbitantes radialmente para fora em alta velocidade
        /// como projéteis físicos temporários que causam dano leve ao atingir jogadores ou terreno!
        /// </summary>
        public void TriggerCollapseShrapnel()
        {
            if (_shrapnelLaunched) return;
            _shrapnelLaunched = true;

            Vector3 center = _singularityVisualRoot != null
                ? _singularityVisualRoot.position
                : transform.position + Vector3.up * 1.15f;

            for (int i = 0; i < _orbitingDebris.Count; i++)
            {
                Rigidbody rb = _orbitingDebris[i];
                if (rb == null) continue;

                Vector3 outDir = rb.position - center;
                if (outDir.sqrMagnitude < 0.01f) outDir = Random.onUnitSphere;
                outDir.y = Mathf.Clamp(outDir.y, 0.15f, 0.75f);
                outDir.Normalize();

                rb.useGravity = true;
                rb.linearDamping = 0.05f;
                rb.linearVelocity = outDir * 24.0f + Vector3.up * 5.0f;

                GravityShrapnelProjectile shrapnel = rb.gameObject.AddComponent<GravityShrapnelProjectile>();
                shrapnel.Initialize(_owner, _profile, damage: 8.5f, lifeSeconds: 2.8f);
                ShrapnelLaunchedCount++;
            }

            _orbitingDebris.Clear();
        }

        private static Color GetDebrisColorForBlock(BlockType blk)
        {
            switch (blk)
            {
                case BlockType.Wood:   return new Color(0.42f, 0.25f, 0.12f, 1f);
                case BlockType.Leaves: return new Color(0.20f, 0.56f, 0.22f, 1f);
                case BlockType.Grass:  return new Color(0.28f, 0.62f, 0.24f, 1f);
                case BlockType.Stone:
                case BlockType.DarkStone: return new Color(0.45f, 0.46f, 0.50f, 1f);
                case BlockType.Ice:    return new Color(0.55f, 0.90f, 1.0f, 1f);
                default:               return new Color(0.48f, 0.34f, 0.22f, 1f);
            }
        }

        /// <summary>
        /// Aplica implosão instantânea (inversão de Fragor quando profile.PullsObjects == true).
        /// </summary>
        public static void ApplyImplosionImpulse(Vector3 center, float radius, float strength, CombatantIdentity owner)
        {
            Collider[] hits = Physics.OverlapSphere(center, radius, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < hits.Length; i++)
            {
                CombatantIdentity target = hits[i].GetComponentInParent<CombatantIdentity>();
                if (target == null || target == owner) continue;

                Vector3 toCenter = center - target.transform.position;
                Vector3 pullDir = toCenter.sqrMagnitude > 0.01f ? toCenter.normalized : Vector3.down;
                Vector3 impulse = pullDir * strength;

                NetworkMagePlayer mage = target.GetComponent<NetworkMagePlayer>();
                if (mage != null) mage.RequestApplyExternalPull(impulse);

                PhysicsImpulseReceiver imp = target.GetComponent<PhysicsImpulseReceiver>();
                if (imp != null) imp.AddImpulse(impulse);
            }
        }
    }

    /// <summary>
    /// Projétil físico temporário de estilhaço lançado no colapso final do Buraco Negro (GravityWellField).
    /// Causa dano leve ao atingir jogadores ou se destrói ao colidir com terreno.
    /// </summary>
    public sealed class GravityShrapnelProjectile : MonoBehaviour
    {
        private CombatantIdentity _owner;
        private ResolvedElementProfile _profile;
        private float _damage = 8.5f;
        private bool _consumed;

        public void Initialize(CombatantIdentity owner, ResolvedElementProfile profile, float damage, float lifeSeconds)
        {
            _owner = owner;
            _profile = profile;
            _damage = damage;
            Destroy(gameObject, Mathf.Clamp(lifeSeconds, 0.5f, 5.0f));
        }

        private void OnTriggerEnter(Collider other)
        {
            if (_consumed || other == null) return;
            if (other.GetComponent<GravityShrapnelProjectile>() != null) return;

            CombatantIdentity target = other.GetComponentInParent<CombatantIdentity>();
            if (target != null)
            {
                if (target == _owner) return;
                _consumed = true;

                bool isOwner = !NetworkAuthorityContext.IsOnline ||
                               (_owner != null && _owner.GetComponent<Fusion.NetworkObject>() != null && _owner.GetComponent<Fusion.NetworkObject>().HasStateAuthority);
                if (isOwner)
                {
                    NetworkCombatant nc = target.GetComponent<NetworkCombatant>();
                    if (nc != null && nc.Object != null && nc.Object.IsValid && !nc.HasStateAuthority)
                    {
                        Fusion.NetworkObject ownerNet = _owner != null ? _owner.GetComponent<Fusion.NetworkObject>() : null;
                        Fusion.PlayerRef atk = ownerNet != null && ownerNet.IsValid ? ownerNet.StateAuthority : Fusion.PlayerRef.None;
                        nc.RPC_TakeDamage(_damage, atk, transform.position);
                    }
                    else
                    {
                        HealthComponent hp = target.GetComponent<HealthComponent>();
                        if (hp != null && !hp.IsDead)
                        {
                            hp.TakeDamage(new DamageContext(
                                _owner != null ? _owner.PlayerId : "NihilShrapnel",
                                _owner != null ? _owner.TeamId : TeamId.None,
                                _damage, transform.position, "NihilShrapnel"));
                        }
                    }
                }

                Destroy(gameObject);
                return;
            }

            if (!other.isTrigger)
            {
                _consumed = true;
                Destroy(gameObject);
            }
        }
    }
}
