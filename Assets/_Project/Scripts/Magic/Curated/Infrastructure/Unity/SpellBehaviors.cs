using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Magic.Curated.Application;
using MagicWorld.Magic.Curated.Domain;
using MagicWorld.Networking;
using UnityEngine;

namespace MagicWorld.Magic.Curated.Infrastructure
{
    public static class SpellBehaviorFactory
    {
        public static ISpellBehavior Create(SpellData data)
        {
            if (data == null) return new ProjectileBehavior();

            // Especializações de arquétipo para comportamentos icônicos (ex: Meteoro caindo do céu, Lança-Chamas contínuo)
            if (data.spellId == "meteoro" || data.spellId == "chuva_de_meteoros" || data.spellId == "meteoro_sombrio" || data.spellId == "meteoro_de_obsidiana" || data.spellId == "monolito")
                return new SkyMeteorBehavior();

            if (data.spellId == "lanca_chamas")
                return new ConeFlameStreamBehavior();

            if (data.spellId == "lancas_da_noite")
                return new NightSpearsBarrageBehavior();

            if (data.spellId == "garras_do_abismo")
                return new AbyssClawsSlashBehavior();

            if (data.spellId == "furia_dos_ventos")
                return new WindFuryDomeBehavior();

            switch (data.archetype)
            {
                case SpellArchetype.Projectile:   return new ProjectileBehavior();
                case SpellArchetype.Beam:         return new BeamBehavior();
                case SpellArchetype.AreaGround:   return new AreaGroundBehavior();
                case SpellArchetype.Barrier:      return new BarrierBehavior();
                case SpellArchetype.Singularity:  return new SingularityBehavior();
                case SpellArchetype.DashMovement: return new DashMovementBehavior();
                case SpellArchetype.SelfBuff:     return new SelfBuffBehavior();
                case SpellArchetype.Summon:       return new SummonBehavior();
                case SpellArchetype.Nova:         return new NovaBehavior();
                default:                          return new ProjectileBehavior();
            }
        }

        internal static void EnsureTriggerSphere(GameObject go, float radius)
        {
            SphereCollider sc = go.GetComponent<SphereCollider>();
            if (sc == null) sc = go.AddComponent<SphereCollider>();
            sc.isTrigger = true;
            sc.radius = radius;

            Rigidbody rb = go.GetComponent<Rigidbody>();
            if (rb == null) rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
        }

        internal static Vector3 GetOwnerAimForward(GameObject ownerObj, Vector3 fallbackDir)
        {
            if (ownerObj != null)
            {
                NetworkMagePlayer mage = ownerObj.GetComponent<NetworkMagePlayer>();
                if (mage != null) return mage.GetNetworkAimForward();
                return ownerObj.transform.forward;
            }
            return fallbackDir.sqrMagnitude > 0.001f ? fallbackDir.normalized : Vector3.forward;
        }

        internal static bool TryDealPvpDamage(ISpellEntityContext entity, Collider col, float baseDamage, Vector3 hitPoint)
        {
            if (entity == null || !entity.HasAuthority || baseDamage <= 0f || col == null) return false;
            NetworkMagePlayer mage = col.GetComponentInParent<NetworkMagePlayer>();
            if (mage == null || mage.gameObject == entity.OwnerObject) return false;

            NetworkCombatant combatant = mage.GetComponent<NetworkCombatant>();
            if (combatant == null || combatant.IsDead) return false;

            float mult = SpellInteractionResolver.Instance != null
                ? SpellInteractionResolver.Instance.ResolveConductiveDamageMultiplier(entity, mage.transform.position, mage.gameObject)
                : 1f;
            float finalDmg = Mathf.Max(0.5f, baseDamage * mult);

            if (combatant.Object != null && combatant.Object.IsValid)
                combatant.RPC_TakeDamage(finalDmg, entity.CasterRef, hitPoint);
            else
                combatant.ApplyAuthoritativeDamage(new DamageContext("Mage", TeamId.None, finalDmg, hitPoint, entity.SpellId), allowSelfDamage: false);
            return true;
        }
    }

    /// <summary>1. Projectile (ex: Bola de Fogo, Lâmina de Vento) — voa, sofre gravidade/reflexão e reage no impacto.</summary>
    public sealed class ProjectileBehavior : ISpellBehavior
    {
        public void Initialize(ISpellEntityContext entity, SpellCastContext ctx)
        {
            entity.Transform.position = ctx.Origin;
            entity.Transform.rotation = Quaternion.LookRotation(ctx.Direction, Vector3.up);
            entity.Velocity = ctx.Direction * Mathf.Max(8f, entity.Speed);
            SpellBehaviorFactory.EnsureTriggerSphere(entity.GameObject, Mathf.Max(0.45f, entity.Radius * 0.35f));
        }

        public void Tick(ISpellEntityContext entity, float dt)
        {
            Vector3 step = entity.Velocity * dt;
            if (step.sqrMagnitude > 0.0001f)
            {
                entity.Transform.rotation = Quaternion.LookRotation(step.normalized, Vector3.up);
                entity.Transform.position += step;
            }
        }

        public void OnHitWorld(ISpellEntityContext entity, Vector3 hitPoint, Vector3 hitNormal, Collider hitCollider)
        {
            SpellInteractionResolver.Instance?.ApplySurfaceInteraction(entity, hitPoint, entity.Radius);
            entity.ConsumeAndDestroy();
        }
    }

    /// <summary>Especialização de Projectile: Meteoro descendo do céu (Sliceable + Heat + Área Burning no impacto).</summary>
    public sealed class SkyMeteorBehavior : ISpellBehavior
    {
        public void Initialize(ISpellEntityContext entity, SpellCastContext ctx)
        {
            Vector3 target = ctx.AimPoint;
            Vector3 skyStart = target + Vector3.up * 36f - ctx.Direction * 8f;
            entity.Transform.position = skyStart;
            Vector3 fallDir = (target - skyStart).normalized;
            entity.Velocity = fallDir * Mathf.Max(7f, entity.Speed);
            SpellBehaviorFactory.EnsureTriggerSphere(entity.GameObject, Mathf.Max(2.0f, entity.Radius * 0.6f));
        }

        public void Tick(ISpellEntityContext entity, float dt)
        {
            entity.Transform.position += entity.Velocity * dt;
            entity.Transform.Rotate(new Vector3(45f, 70f, 25f) * dt, Space.Self);
        }

        private readonly Collider[] _impactBuf = new Collider[24];

        public void OnHitWorld(ISpellEntityContext entity, Vector3 hitPoint, Vector3 hitNormal, Collider hitCollider)
        {
            float blastRadius = Mathf.Max(4.5f, entity.Radius * 1.25f);
            SpellInteractionResolver.Instance?.ApplySurfaceInteraction(entity, hitPoint, blastRadius);

            if (entity.HasAuthority && entity.Damage > 0f)
            {
                int count = Physics.OverlapSphereNonAlloc(hitPoint, blastRadius, _impactBuf, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                    SpellBehaviorFactory.TryDealPvpDamage(entity, _impactBuf[i], entity.Damage, hitPoint);
            }

            entity.ConsumeAndDestroy();
        }
    }

    /// <summary>
    /// 2. Beam (ex: Corte Solar, Feixes de Luz, Raio de Plasma, Relâmpago) —
    /// feixe contínuo sustentado por alguns segundos que acompanha a mira do conjurador e
    /// corta cenário, barreiras, projéteis/meteoros e inimigos em tempo real no ponto de contato.
    /// </summary>
    public sealed class BeamBehavior : ISpellBehavior
    {
        private readonly Collider[] _buf = new Collider[40];
        private readonly RaycastHit[] _rayHits = new RaycastHit[12];
        private Transform _ownerTransform;
        private SpellVisualProxy _visualProxy;
        private Vector3 _origin;
        private Vector3 _direction;
        private Vector3 _lastCutPoint;
        private bool _hasLastCutPoint;
        private float _tickTimer;
        private float _cutMarkCooldown;
        private float _maxBeamLen;

        public void Initialize(ISpellEntityContext entity, SpellCastContext ctx)
        {
            _ownerTransform = ctx.OwnerObject != null ? ctx.OwnerObject.transform : null;
            _visualProxy = entity.GameObject != null ? entity.GameObject.GetComponent<SpellVisualProxy>() : null;
            _origin = ctx.Origin;
            _direction = ctx.Direction.sqrMagnitude > 0.001f ? ctx.Direction.normalized : Vector3.forward;
            _maxBeamLen = Mathf.Max(34f, entity.Range * 1.45f);
            _hasLastCutPoint = false;
            _tickTimer = 0f;
            _cutMarkCooldown = 0f;

            UpdateBeamGeometryAndTouch(entity, 0.08f, forceSweep: true);
        }

        public void Tick(ISpellEntityContext entity, float dt)
        {
            // Acompanha a mira sincronizada em rede (local usa PlayerCamera, remoto usa NetworkPitch/Yaw)
            if (_ownerTransform != null)
            {
                Vector3 fwd = SpellBehaviorFactory.GetOwnerAimForward(entity.OwnerObject, _direction);
                if (fwd.sqrMagnitude > 0.001f) _direction = fwd.normalized;
                _origin = _ownerTransform.position + Vector3.up * 1.85f + _direction * 1.15f;
            }

            _tickTimer += dt;
            _cutMarkCooldown = Mathf.Max(0f, _cutMarkCooldown - dt);

            bool doSweep = _tickTimer >= 0.05f;
            float stepDt = doSweep ? _tickTimer : dt;
            if (doSweep) _tickTimer = 0f;

            UpdateBeamGeometryAndTouch(entity, stepDt, forceSweep: doSweep);
        }

        private void UpdateBeamGeometryAndTouch(ISpellEntityContext entity, float stepDt, bool forceSweep)
        {
            // Raycast contra o cenário (ignorando triggers e o próprio conjurador) para saber exatamente onde o feixe toca
            bool hitScenario = false;
            RaycastHit closestHit = default;
            float actualLen = _maxBeamLen;

            int hitCount = Physics.RaycastNonAlloc(_origin, _direction, _rayHits, _maxBeamLen, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hitCount; i++)
            {
                Collider c = _rayHits[i].collider;
                if (c == null) continue;
                if (entity.OwnerObject != null && c.transform.IsChildOf(entity.OwnerObject.transform)) continue;
                if (entity.GameObject != null && c.transform.IsChildOf(entity.GameObject.transform)) continue;

                // Se for uma barreira/SpellEntity física, o corte de magia vai tratar na varredura; mas o feixe ainda encosta nela
                if (_rayHits[i].distance < actualLen)
                {
                    actualLen = _rayHits[i].distance;
                    closestHit = _rayHits[i];
                    hitScenario = true;
                }
            }

            Vector3 beamEnd = _origin + _direction * actualLen;
            entity.Transform.position = _origin + _direction * (actualLen * 0.5f);
            entity.Transform.rotation = Quaternion.LookRotation(_direction, Vector3.up);
            entity.Velocity = _direction * Mathf.Max(30f, entity.Speed);

            if (_visualProxy != null)
                _visualProxy.SetBeamLengthScale(actualLen, 26f);

            if (!forceSweep) return;

            bool isCutting = (entity.Tags & SpellInteractionTag.Cutting) != 0;

            // 1. Corte de Cenário / Terreno no ponto exato em que o feixe toca
            if (hitScenario)
            {
                Vector3 hitPt = closestHit.point;
                Vector3 hitNorm = closestHit.normal;
                ISpellEntityContext hitSpell = closestHit.collider != null
                    ? closestHit.collider.GetComponentInParent<ISpellEntityContext>()
                    : null;

                if (hitSpell == null)
                {
                    SpellInteractionResolver.Instance?.ApplySurfaceInteraction(entity, hitPt, Mathf.Max(1.2f, entity.Radius * 0.65f));

                    if (isCutting)
                    {
                        float movedDist = _hasLastCutPoint ? Vector3.Distance(hitPt, _lastCutPoint) : 99f;
                        if (movedDist >= 0.35f || _cutMarkCooldown <= 0f)
                        {
                            Vector3 cutDir = _hasLastCutPoint && movedDist > 0.05f
                                ? (hitPt - _lastCutPoint).normalized
                                : _direction;

                            // Corte literal do terreno (voxels/terrain) e fatiamento 3D real de estruturas/árvores/pilares!
                            LuxWorldCutter.TryCutWorldHit(closestHit, _direction, cutDir, entity.PrimaryColor, Mathf.Max(1.35f, entity.Radius * 0.65f), entity.HasAuthority);

                            SpellInteractionResolver.Instance?.NotifyScenarioCut(
                                hitPt, hitNorm, cutDir, entity.PrimaryColor, Mathf.Max(0.75f, entity.Radius * 0.5f));
                            _lastCutPoint = hitPt;
                            _hasLastCutPoint = true;
                            _cutMarkCooldown = 0.12f;
                        }
                    }
                }
            }

            // 2. Corte de Magias, Barreiras e Jogadores ao longo de todo o feixe em tempo real
            float sweepRadius = Mathf.Max(0.85f, entity.Radius * 0.55f);
            int count = Physics.OverlapCapsuleNonAlloc(_origin, beamEnd, sweepRadius, _buf, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                Collider col = _buf[i];
                if (col == null) continue;

                ISpellEntityContext other = col.GetComponentInParent<ISpellEntityContext>();
                if (other != null && !ReferenceEquals(other, entity) && !other.IsConsumed)
                {
                    SpellInteractionResolver.Instance?.ResolveSpellVsSpell(entity, other, stepDt);
                    continue;
                }

                NetworkMagePlayer mage = col.GetComponentInParent<NetworkMagePlayer>();
                if (mage != null && mage.gameObject != entity.OwnerObject)
                {
                    if ((entity.Tags & SpellInteractionTag.GravityPush) != 0)
                        mage.RequestApplyExternalPull(_direction * Mathf.Max(10f, entity.ForceStrength) * stepDt * 4f);

                    if (entity.Damage > 0f)
                    {
                        SpellBehaviorFactory.TryDealPvpDamage(entity, col, entity.Damage * stepDt, mage.transform.position);
                    }
                }
            }
        }

        public void OnHitWorld(ISpellEntityContext entity, Vector3 hitPoint, Vector3 hitNormal, Collider hitCollider) { }
    }

    /// <summary>Especialização de Beam/Cone: Lança-Chamas contínuo que acompanha a frente do mago e derrete barreiras de Terra.</summary>
    public sealed class ConeFlameStreamBehavior : ISpellBehavior
    {
        private readonly Collider[] _buf = new Collider[32];
        private float _tickTimer;
        private Transform _ownerTransform;

        public void Initialize(ISpellEntityContext entity, SpellCastContext ctx)
        {
            _ownerTransform = ctx.OwnerObject != null ? ctx.OwnerObject.transform : null;
            entity.Transform.position = ctx.Origin + ctx.Direction * 4.6f;
            entity.Transform.rotation = Quaternion.LookRotation(ctx.Direction, Vector3.up);
            SpellBehaviorFactory.EnsureTriggerSphere(entity.GameObject, Mathf.Max(1.8f, entity.Radius));
        }

        public void Tick(ISpellEntityContext entity, float dt)
        {
            if (_ownerTransform != null)
            {
                Vector3 fwd = SpellBehaviorFactory.GetOwnerAimForward(entity.OwnerObject, _ownerTransform.forward);
                entity.Transform.position = _ownerTransform.position + Vector3.up * 1.75f + fwd * 4.6f;
                entity.Transform.rotation = Quaternion.LookRotation(fwd, Vector3.up);
            }

            _tickTimer += dt;
            if (_tickTimer < 0.12f) return;
            float stepDt = _tickTimer;
            _tickTimer = 0f;

            Vector3 pos = entity.Transform.position;
            SpellInteractionResolver.Instance?.ApplySurfaceInteraction(entity, pos, entity.Radius * 0.7f);

            int count = Physics.OverlapSphereNonAlloc(pos, Mathf.Max(2.2f, entity.Radius), _buf, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                if (_buf[i] == null) continue;
                ISpellEntityContext other = _buf[i].GetComponentInParent<ISpellEntityContext>();
                if (other != null && !ReferenceEquals(other, entity))
                {
                    SpellInteractionResolver.Instance?.ResolveSpellVsSpell(entity, other, stepDt);
                    continue;
                }
                SpellBehaviorFactory.TryDealPvpDamage(entity, _buf[i], entity.Damage * stepDt, pos);
            }
        }

        public void OnHitWorld(ISpellEntityContext entity, Vector3 hitPoint, Vector3 hitNormal, Collider hitCollider) { }
    }

    /// <summary>3. AreaGround (ex: Dilúvio, Tornado, Pântano, Nevasca) — aplica estado de superfície e interações em área.</summary>
    public sealed class AreaGroundBehavior : ISpellBehavior
    {
        private readonly Collider[] _buf = new Collider[32];
        private float _tickTimer;

        public void Initialize(ISpellEntityContext entity, SpellCastContext ctx)
        {
            Vector3 ground = ctx.AimPoint;
            if (Physics.Raycast(ctx.AimPoint + Vector3.up * 10f, Vector3.down, out RaycastHit hit, 40f, ~0, QueryTriggerInteraction.Ignore))
                ground = hit.point;
            entity.Transform.position = ground;
            SpellBehaviorFactory.EnsureTriggerSphere(entity.GameObject, Mathf.Max(2.5f, entity.Radius));
            RunAreaTick(entity, 0.2f);
        }

        public void Tick(ISpellEntityContext entity, float dt)
        {
            if ((entity.Tags & (SpellInteractionTag.GravityPull | SpellInteractionTag.GravityPush)) != 0)
                SpellInteractionResolver.Instance?.ApplyGravityField(entity, dt);

            _tickTimer += dt;
            if (_tickTimer < 0.20f) return;
            float stepDt = _tickTimer;
            _tickTimer = 0f;
            RunAreaTick(entity, stepDt);
        }

        private void RunAreaTick(ISpellEntityContext entity, float dt)
        {
            Vector3 pos = entity.Transform.position;
            SpellInteractionResolver.Instance?.ApplySurfaceInteraction(entity, pos, entity.Radius);

            int count = Physics.OverlapSphereNonAlloc(pos, entity.Radius, _buf, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                if (_buf[i] == null) continue;
                ISpellEntityContext other = _buf[i].GetComponentInParent<ISpellEntityContext>();
                if (other != null && !ReferenceEquals(other, entity))
                {
                    SpellInteractionResolver.Instance?.ResolveSpellVsSpell(entity, other, dt);
                    continue;
                }
                SpellBehaviorFactory.TryDealPvpDamage(entity, _buf[i], entity.Damage * dt, pos);
            }
        }

        public void OnHitWorld(ISpellEntityContext entity, Vector3 hitPoint, Vector3 hitNormal, Collider hitCollider) { }
    }

    /// <summary>4. Barrier (ex: Muralha, Prisma, Espelhos de Cristal) — barreira física com integridade que bloqueia/reflete/derrete.</summary>
    public sealed class BarrierBehavior : ISpellBehavior
    {
        public void Initialize(ISpellEntityContext entity, SpellCastContext ctx)
        {
            Vector3 flatDir = new Vector3(ctx.Direction.x, 0f, ctx.Direction.z);
            if (flatDir.sqrMagnitude < 0.001f) flatDir = Vector3.forward;
            flatDir.Normalize();

            Vector3 spawnPos = ctx.AimPoint;
            if (Vector3.Distance(ctx.Origin, spawnPos) > 35f)
                spawnPos = ctx.Origin + flatDir * 8.5f;

            if (Physics.Raycast(spawnPos + Vector3.up * 8f, Vector3.down, out RaycastHit hit, 30f, ~0, QueryTriggerInteraction.Ignore))
                spawnPos = hit.point + Vector3.up * 1.8f;
            else
                spawnPos.y = 1.8f;

            entity.Transform.position = spawnPos;
            entity.Transform.rotation = Quaternion.LookRotation(flatDir, Vector3.up);

            BoxCollider bc = entity.GameObject.GetComponent<BoxCollider>();
            if (bc == null) bc = entity.GameObject.AddComponent<BoxCollider>();
            bc.isTrigger = false;
            bc.size = new Vector3(5.0f, 3.0f, 1.0f);
        }

        public void Tick(ISpellEntityContext entity, float dt) { }
        public void OnHitWorld(ISpellEntityContext entity, Vector3 hitPoint, Vector3 hitNormal, Collider hitCollider) { }
    }

    /// <summary>5. Singularity (ex: Buraco Negro, Buraco Branco) — puxa/repele jogadores e projéteis + Clash Icônico.</summary>
    public sealed class SingularityBehavior : ISpellBehavior
    {
        public void Initialize(ISpellEntityContext entity, SpellCastContext ctx)
        {
            Vector3 pos = ctx.AimPoint;
            if (Vector3.Distance(ctx.Origin, pos) > 55f)
                pos = ctx.Origin + ctx.Direction * 18f;
            pos.y = Mathf.Max(3.4f, pos.y + 3.2f);
            entity.Transform.position = pos;
            SpellBehaviorFactory.EnsureTriggerSphere(entity.GameObject, Mathf.Max(2.0f, entity.Radius * 0.35f));
        }

        private readonly Collider[] _singBuf = new Collider[24];
        private float _singDmgTimer;

        public void Tick(ISpellEntityContext entity, float dt)
        {
            entity.Transform.Rotate(Vector3.up * (140f * dt), Space.Self);
            SpellInteractionResolver.Instance?.ApplyGravityField(entity, dt);

            _singDmgTimer += dt;
            if (_singDmgTimer >= 0.25f)
            {
                float stepDt = _singDmgTimer;
                _singDmgTimer = 0f;
                int count = Physics.OverlapSphereNonAlloc(entity.Transform.position, Mathf.Max(3.5f, entity.Radius * 0.65f), _singBuf, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                    SpellBehaviorFactory.TryDealPvpDamage(entity, _singBuf[i], entity.Damage * stepDt, entity.Transform.position);
            }
        }

        public void OnHitWorld(ISpellEntityContext entity, Vector3 hitPoint, Vector3 hitNormal, Collider hitCollider) { }
    }

    /// <summary>6. DashMovement (ex: Passos de Brasa, Impulso Aéreo, Passo Sombrio) — impulsiona o conjurador e deixa rastro elemental.</summary>
    public sealed class DashMovementBehavior : ISpellBehavior
    {
        private Transform _ownerTransform;
        private float _trailTimer;

        public void Initialize(ISpellEntityContext entity, SpellCastContext ctx)
        {
            _ownerTransform = ctx.OwnerObject != null ? ctx.OwnerObject.transform : null;
            entity.Transform.position = ctx.Origin;
            if (ctx.OwnerObject != null)
            {
                NetworkMagePlayer mage = ctx.OwnerObject.GetComponent<NetworkMagePlayer>();
                if (mage != null)
                    mage.RequestApplyExternalPull(ctx.Direction * Mathf.Max(14f, entity.ForceStrength));
                PhysicsImpulseReceiver imp = ctx.OwnerObject.GetComponent<PhysicsImpulseReceiver>();
                if (imp != null)
                    imp.AddImpulse(ctx.Direction * Mathf.Max(14f, entity.ForceStrength));
            }
        }

        public void Tick(ISpellEntityContext entity, float dt)
        {
            if (_ownerTransform != null)
                entity.Transform.position = _ownerTransform.position + Vector3.up * 0.5f;

            _trailTimer += dt;
            if (_trailTimer >= 0.15f)
            {
                _trailTimer = 0f;
                SpellInteractionResolver.Instance?.ApplySurfaceInteraction(entity, entity.Transform.position, 1.5f);
            }
        }

        public void OnHitWorld(ISpellEntityContext entity, Vector3 hitPoint, Vector3 hitNormal, Collider hitCollider) { }
    }

    /// <summary>7. SelfBuff (ex: Armadura de Rocha, Manto Noturno) — acompanha o conjurador como escudo/aura pessoal.</summary>
    public sealed class SelfBuffBehavior : ISpellBehavior
    {
        private Transform _ownerTransform;

        public void Initialize(ISpellEntityContext entity, SpellCastContext ctx)
        {
            _ownerTransform = ctx.OwnerObject != null ? ctx.OwnerObject.transform : null;
            entity.Transform.position = _ownerTransform != null ? _ownerTransform.position + Vector3.up : ctx.Origin;
            SpellBehaviorFactory.EnsureTriggerSphere(entity.GameObject, Mathf.Max(1.4f, entity.Radius));
        }

        public void Tick(ISpellEntityContext entity, float dt)
        {
            if (_ownerTransform != null)
                entity.Transform.position = _ownerTransform.position + Vector3.up;
            entity.Transform.Rotate(Vector3.up * (80f * dt), Space.Self);
        }

        public void OnHitWorld(ISpellEntityContext entity, Vector3 hitPoint, Vector3 hitNormal, Collider hitCollider) { }
    }

    /// <summary>8. Summon (ex: Golem Sombrio, Vulcão, Núcleo Solar) — construto estacionário ou móvel que pulsa interações.</summary>
    public sealed class SummonBehavior : ISpellBehavior
    {
        private float _pulseTimer;

        public void Initialize(ISpellEntityContext entity, SpellCastContext ctx)
        {
            Vector3 pos = ctx.AimPoint;
            if (Vector3.Distance(ctx.Origin, pos) > 45f)
                pos = ctx.Origin + ctx.Direction * 14f;
            if (Physics.Raycast(pos + Vector3.up * 8f, Vector3.down, out RaycastHit hit, 30f, ~0, QueryTriggerInteraction.Ignore))
                pos = hit.point + Vector3.up * 1.8f;
            entity.Transform.position = pos;
            SpellBehaviorFactory.EnsureTriggerSphere(entity.GameObject, Mathf.Max(1.5f, entity.Radius * 0.5f));
        }

        private readonly Collider[] _sumBuf = new Collider[24];

        public void Tick(ISpellEntityContext entity, float dt)
        {
            entity.Transform.Rotate(Vector3.up * (45f * dt), Space.Self);
            _pulseTimer += dt;
            if (_pulseTimer >= 0.6f)
            {
                _pulseTimer = 0f;
                Vector3 pos = entity.Transform.position;
                SpellInteractionResolver.Instance?.ApplySurfaceInteraction(entity, pos, entity.Radius);
                SpellInteractionResolver.Instance?.ApplyGravityField(entity, 0.6f);

                int count = Physics.OverlapSphereNonAlloc(pos, Mathf.Max(3.0f, entity.Radius), _sumBuf, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                    SpellBehaviorFactory.TryDealPvpDamage(entity, _sumBuf[i], entity.Damage * 0.55f, pos);
            }
        }

        public void OnHitWorld(ISpellEntityContext entity, Vector3 hitPoint, Vector3 hitNormal, Collider hitCollider) { }
    }

    /// <summary>9. Nova (ex: Repulsão, Clarão, Supernova) — expansão radial ao redor do ponto de origem ou mira.</summary>
    public sealed class NovaBehavior : ISpellBehavior
    {
        private float _elapsed;

        private readonly Collider[] _novaBuf = new Collider[32];

        public void Initialize(ISpellEntityContext entity, SpellCastContext ctx)
        {
            entity.Transform.position = ctx.OwnerObject != null ? ctx.OwnerObject.transform.position + Vector3.up : ctx.Origin;
            float rad = Mathf.Max(3.0f, entity.Radius);
            SpellBehaviorFactory.EnsureTriggerSphere(entity.GameObject, rad);
            SpellInteractionResolver.Instance?.ApplyGravityField(entity, 0.35f);
            SpellInteractionResolver.Instance?.ApplySurfaceInteraction(entity, entity.Transform.position, rad);

            int count = Physics.OverlapSphereNonAlloc(entity.Transform.position, rad, _novaBuf, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                SpellBehaviorFactory.TryDealPvpDamage(entity, _novaBuf[i], entity.Damage, entity.Transform.position);
        }

        public void Tick(ISpellEntityContext entity, float dt)
        {
            _elapsed += dt;
            float t = Mathf.Clamp01(_elapsed / Mathf.Max(0.2f, entity.Duration));
            float s = Mathf.Lerp(0.5f, Mathf.Max(2f, entity.Radius * 1.5f), t);
            entity.Transform.localScale = Vector3.one * s;
        }

        public void OnHitWorld(ISpellEntityContext entity, Vector3 hitPoint, Vector3 hitNormal, Collider hitCollider) { }
    }

    /// <summary>
    /// Lanças da Noite (Umbra): 5 lanças negras flutuam em arco atrás das costas do mago por 0.4s
    /// e disparam em rajada rápida estilo anime para a mira, perfurando escudos leves.
    /// </summary>
    public sealed class NightSpearsBarrageBehavior : ISpellBehavior
    {
        private const int SpearCount = 5;
        private const float HoverDuration = 0.40f;
        private const float FireInterval = 0.09f;

        private readonly Collider[] _buf = new Collider[24];
        private readonly GameObject[] _spears = new GameObject[SpearCount];
        private readonly Vector3[] _velocities = new Vector3[SpearCount];
        private readonly bool[] _launched = new bool[SpearCount];
        private readonly bool[] _impacted = new bool[SpearCount];
        private readonly Vector3[] _arcOffsets =
        {
            new Vector3(-1.9f, 1.85f, -0.85f),
            new Vector3(-1.0f, 2.45f, -0.95f),
            new Vector3( 0.0f, 2.75f, -1.00f),
            new Vector3( 1.0f, 2.45f, -0.95f),
            new Vector3( 1.9f, 1.85f, -0.85f)
        };

        private Transform _ownerTransform;
        private Vector3 _fallbackOrigin;
        private Vector3 _fallbackDir;
        private Vector3 _fallbackAimPoint;
        private float _elapsed;

        public void Initialize(ISpellEntityContext entity, SpellCastContext ctx)
        {
            _ownerTransform = ctx.OwnerObject != null ? ctx.OwnerObject.transform : null;
            _fallbackOrigin = ctx.Origin;
            _fallbackDir = ctx.Direction.sqrMagnitude > 0.001f ? ctx.Direction.normalized : Vector3.forward;
            _fallbackAimPoint = ctx.AimPoint;
            _elapsed = 0f;

            entity.Transform.position = ctx.Origin;
            entity.Transform.rotation = Quaternion.LookRotation(_fallbackDir, Vector3.up);

            // Clona 5 lanças visuais independentes a partir do visualPrefab para o arco nas costas
            GameObject prefab = (entity as SpellEntity)?.Data?.visualPrefab;
            // Oculta o visual raiz duplicado para que apenas as 5 lanças do arco sejam vistas
            foreach (Renderer r in entity.GameObject.GetComponentsInChildren<Renderer>(true))
                r.enabled = false;
            foreach (Light l in entity.GameObject.GetComponentsInChildren<Light>(true))
                l.enabled = false;

            for (int i = 0; i < SpearCount; i++)
            {
                GameObject sp = prefab != null
                    ? Object.Instantiate(prefab, entity.Transform)
                    : GameObject.CreatePrimitive(PrimitiveType.Capsule);
                sp.name = $"NightSpear_{i + 1}";
                sp.transform.localScale = Vector3.one * 0.85f;
                _spears[i] = sp;
                _launched[i] = false;
                _impacted[i] = false;
            }

            PositionHoveringSpears(entity);
        }

        public void Tick(ISpellEntityContext entity, float dt)
        {
            _elapsed += dt;
            Vector3 liveAim = ResolveLiveAimPoint();
            float speed = Mathf.Max(42f, entity.Speed);
            int finishedCount = 0;

            for (int i = 0; i < SpearCount; i++)
            {
                if (_impacted[i] || _spears[i] == null)
                {
                    finishedCount++;
                    continue;
                }

                float launchTime = HoverDuration + i * FireInterval;
                if (!_launched[i])
                {
                    PositionSingleHoveringSpear(i, liveAim);
                    if (_elapsed >= launchTime)
                    {
                        _launched[i] = true;
                        Vector3 pos = _spears[i].transform.position;
                        Vector3 dir = (liveAim - pos).sqrMagnitude > 0.25f ? (liveAim - pos).normalized : _fallbackDir;
                        _velocities[i] = dir * speed;
                        _spears[i].transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
                    }
                    continue;
                }

                // Voo perfurante da lança
                Vector3 curPos = _spears[i].transform.position;
                Vector3 step = _velocities[i] * dt;
                float stepDist = step.magnitude;
                Vector3 stepDir = stepDist > 0.0001f ? step / stepDist : _fallbackDir;

                // Colisão com terreno/obstáculos sólidos (ignora o próprio conjurador)
                if (Physics.Raycast(curPos, stepDir, out RaycastHit hit, stepDist + 0.35f, ~0, QueryTriggerInteraction.Ignore))
                {
                    bool isOwner = entity.OwnerObject != null && hit.collider != null && hit.collider.transform.IsChildOf(entity.OwnerObject.transform);
                    bool isSelf = hit.collider != null && hit.collider.transform.IsChildOf(entity.Transform);
                    ISpellEntityContext hitSpell = hit.collider != null ? hit.collider.GetComponentInParent<ISpellEntityContext>() : null;

                    // Perfura barreiras leves (Piercing) sem parar na hora, mas causa dano de integridade
                    if (hitSpell != null && !ReferenceEquals(hitSpell, entity))
                    {
                        SpellInteractionResolver.Instance?.ResolveSpellVsSpell(entity, hitSpell, 0.15f);
                    }
                    else if (!isOwner && !isSelf)
                    {
                        _spears[i].transform.position = hit.point;
                        SpellInteractionResolver.Instance?.ApplySurfaceInteraction(entity, hit.point, 1.5f);
                        GameObject impactPref = (entity as SpellEntity)?.Data?.impactPrefab;
                        SpellVisualProxy.SpawnImpactPlaceholder(impactPref, hit.point, entity.PrimaryColor, 1.8f);
                        _spears[i].SetActive(false);
                        _impacted[i] = true;
                        finishedCount++;
                        continue;
                    }
                }

                Vector3 nextPos = curPos + step;
                _spears[i].transform.position = nextPos;
                _spears[i].transform.rotation = Quaternion.LookRotation(stepDir, Vector3.up);

                // Checa acerto em inimigos e magias
                int count = Physics.OverlapSphereNonAlloc(nextPos, 0.95f, _buf, ~0, QueryTriggerInteraction.Collide);
                for (int c = 0; c < count; c++)
                {
                    Collider col = _buf[c];
                    if (col == null) continue;
                    ISpellEntityContext other = col.GetComponentInParent<ISpellEntityContext>();
                    if (other != null && !ReferenceEquals(other, entity) && !other.IsConsumed)
                    {
                        SpellInteractionResolver.Instance?.ResolveSpellVsSpell(entity, other, 0.15f);
                        continue;
                    }

                    NetworkMagePlayer mage = col.GetComponentInParent<NetworkMagePlayer>();
                    if (mage != null && mage.gameObject != entity.OwnerObject)
                    {
                        SpellBehaviorFactory.TryDealPvpDamage(entity, col, Mathf.Max(8f, entity.Damage * 0.42f), nextPos);

                        GameObject impactPref = (entity as SpellEntity)?.Data?.impactPrefab;
                        SpellVisualProxy.SpawnImpactPlaceholder(impactPref, nextPos, entity.PrimaryColor, 1.8f);
                        _spears[i].SetActive(false);
                        _impacted[i] = true;
                        break;
                    }
                }
            }

            if (finishedCount >= SpearCount && _elapsed > HoverDuration + SpearCount * FireInterval + 0.1f)
            {
                entity.ConsumeAndDestroy();
            }
        }

        private void PositionHoveringSpears(ISpellEntityContext entity)
        {
            Vector3 aim = ResolveLiveAimPoint();
            for (int i = 0; i < SpearCount; i++)
                PositionSingleHoveringSpear(i, aim);
        }

        private void PositionSingleHoveringSpear(int index, Vector3 aimPoint)
        {
            if (_spears[index] == null) return;
            Vector3 basePos = _ownerTransform != null ? _ownerTransform.position : _fallbackOrigin;
            Quaternion basis = _ownerTransform != null
                ? Quaternion.LookRotation(new Vector3(_ownerTransform.forward.x, 0f, _ownerTransform.forward.z).sqrMagnitude > 0.001f
                    ? new Vector3(_ownerTransform.forward.x, 0f, _ownerTransform.forward.z).normalized
                    : _fallbackDir, Vector3.up)
                : Quaternion.LookRotation(_fallbackDir, Vector3.up);

            Vector3 worldPos = basePos + basis * _arcOffsets[index];
            _spears[index].transform.position = worldPos;
            Vector3 dir = (aimPoint - worldPos).sqrMagnitude > 0.1f ? (aimPoint - worldPos).normalized : _fallbackDir;
            _spears[index].transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
        }

        private Vector3 ResolveLiveAimPoint()
        {
            if (_ownerTransform != null)
            {
                NetworkMagePlayer ownerMage = _ownerTransform.GetComponent<NetworkMagePlayer>();
                if (ownerMage != null && ownerMage.HasStateAuthority && ownerMage.PlayerCamera != null && ownerMage.PlayerCamera.isActiveAndEnabled)
                {
                    Transform cam = ownerMage.PlayerCamera.transform;
                    if (Physics.Raycast(new Ray(cam.position, cam.forward), out RaycastHit hit, 80f, ~0, QueryTriggerInteraction.Ignore))
                        return hit.point;
                    return cam.position + cam.forward * 45f;
                }
            }
            return _fallbackAimPoint;
        }

        public void OnHitWorld(ISpellEntityContext entity, Vector3 hitPoint, Vector3 hitNormal, Collider hitCollider) { }
    }

    /// <summary>
    /// Garras do Abismo (Umbra): Golpe colossal em arco de 3 lâminas gigantes de sombra à frente do mago,
    /// causando dano pesado e cortando projéteis/magias no caminho.
    /// </summary>
    public sealed class AbyssClawsSlashBehavior : ISpellBehavior
    {
        private readonly Collider[] _buf = new Collider[36];
        private readonly System.Collections.Generic.HashSet<int> _hitTargets = new System.Collections.Generic.HashSet<int>();
        private Vector3 _pivotPos;
        private Quaternion _baseRot;
        private float _elapsed;
        private bool _groundCutDone;

        public void Initialize(ISpellEntityContext entity, SpellCastContext ctx)
        {
            Vector3 flatFwd = new Vector3(ctx.Direction.x, 0f, ctx.Direction.z);
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
            flatFwd.Normalize();

            _pivotPos = ctx.Origin + flatFwd * 2.8f;
            _baseRot = Quaternion.LookRotation(flatFwd, Vector3.up);
            _elapsed = 0f;
            _groundCutDone = false;

            entity.Transform.position = _pivotPos;
            entity.Transform.rotation = _baseRot * Quaternion.Euler(0f, -65f, -14f);
            SpellBehaviorFactory.EnsureTriggerSphere(entity.GameObject, Mathf.Max(4.5f, entity.Radius));

            SweepArc(entity, 0.2f);
        }

        public void Tick(ISpellEntityContext entity, float dt)
        {
            _elapsed += dt;
            float sweepT = Mathf.Clamp01(_elapsed / 0.42f);
            // Varredura colossal em arco de -65° até +65°
            float yaw = Mathf.Lerp(-65f, 65f, 1f - (1f - sweepT) * (1f - sweepT));
            entity.Transform.position = _pivotPos;
            entity.Transform.rotation = _baseRot * Quaternion.Euler(0f, yaw, Mathf.Lerp(-18f, 14f, sweepT));

            if (_elapsed <= 0.58f)
                SweepArc(entity, dt);
        }

        private void SweepArc(ISpellEntityContext entity, float dt)
        {
            float rad = Mathf.Max(5.8f, entity.Radius);
            int count = Physics.OverlapSphereNonAlloc(_pivotPos, rad, _buf, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                Collider col = _buf[i];
                if (col == null) continue;

                ISpellEntityContext other = col.GetComponentInParent<ISpellEntityContext>();
                if (other != null && !ReferenceEquals(other, entity) && !other.IsConsumed)
                {
                    // Corta projéteis e magias Sliceable/Shield no arco das garras
                    if ((other.Tags & SpellInteractionTag.Projectile) != 0 && (other.Tags & SpellInteractionTag.Sliceable) == 0)
                    {
                        other.ConsumeAndDestroy();
                    }
                    else
                    {
                        SpellInteractionResolver.Instance?.ResolveSpellVsSpell(entity, other, Mathf.Max(0.15f, dt));
                    }
                    continue;
                }

                NetworkMagePlayer mage = col.GetComponentInParent<NetworkMagePlayer>();
                if (mage != null && mage.gameObject != entity.OwnerObject)
                {
                    int key = mage.GetHashCode();
                    if (_hitTargets.Add(key))
                    {
                        SpellBehaviorFactory.TryDealPvpDamage(entity, col, Mathf.Max(32f, entity.Damage), mage.transform.position);
                    }
                }
            }

            if (!_groundCutDone && Physics.Raycast(_pivotPos + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 8f, ~0, QueryTriggerInteraction.Ignore))
            {
                _groundCutDone = true;
                SpellInteractionResolver.Instance?.NotifyScenarioCut(hit.point, hit.normal, entity.Transform.right, entity.PrimaryColor, 1.4f);
            }
        }

        public void OnHitWorld(ISpellEntityContext entity, Vector3 hitPoint, Vector3 hitNormal, Collider hitCollider) { }
    }

    /// <summary>
    /// Fúria dos Ventos (Ventus): Domo de tempestade repleto de lâminas de vento visíveis
    /// que aplicam múltiplos cortes rápidos em inimigos e destroem magias Sliceable/projéteis na área.
    /// </summary>
    public sealed class WindFuryDomeBehavior : ISpellBehavior
    {
        private readonly Collider[] _buf = new Collider[40];
        private float _hitTimer;

        public void Initialize(ISpellEntityContext entity, SpellCastContext ctx)
        {
            Vector3 ground = ctx.AimPoint;
            if (Physics.Raycast(ctx.AimPoint + Vector3.up * 10f, Vector3.down, out RaycastHit hit, 40f, ~0, QueryTriggerInteraction.Ignore))
                ground = hit.point;

            entity.Transform.position = ground;
            SpellBehaviorFactory.EnsureTriggerSphere(entity.GameObject, Mathf.Max(5.5f, entity.Radius));
            _hitTimer = 0f;
            ExecuteWindSlashPulse(entity, 0.16f);
        }

        public void Tick(ISpellEntityContext entity, float dt)
        {
            _hitTimer += dt;
            if (_hitTimer < 0.16f) return;
            float stepDt = _hitTimer;
            _hitTimer = 0f;
            ExecuteWindSlashPulse(entity, stepDt);
        }

        private void ExecuteWindSlashPulse(ISpellEntityContext entity, float stepDt)
        {
            Vector3 center = entity.Transform.position + Vector3.up * 2.2f;
            float rad = Mathf.Max(5.5f, entity.Radius);
            SpellInteractionResolver.Instance?.ApplySurfaceInteraction(entity, entity.Transform.position, rad);

            int count = Physics.OverlapSphereNonAlloc(center, rad, _buf, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                Collider col = _buf[i];
                if (col == null) continue;

                ISpellEntityContext other = col.GetComponentInParent<ISpellEntityContext>();
                if (other != null && !ReferenceEquals(other, entity) && !other.IsConsumed)
                {
                    SpellInteractionResolver.Instance?.ResolveSpellVsSpell(entity, other, stepDt);
                    continue;
                }

                NetworkMagePlayer mage = col.GetComponentInParent<NetworkMagePlayer>();
                if (mage != null && mage.gameObject != entity.OwnerObject)
                {
                    SpellBehaviorFactory.TryDealPvpDamage(entity, col, Mathf.Max(3f, entity.Damage * 0.24f), mage.transform.position);
                }
            }
        }

        public void OnHitWorld(ISpellEntityContext entity, Vector3 hitPoint, Vector3 hitNormal, Collider hitCollider) { }
    }
}
