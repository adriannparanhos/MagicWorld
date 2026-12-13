using MagicWorld.ArcaneLanguage;
using MagicWorld.Audio;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Spells.Lua;
using UnityEngine;

namespace MagicWorld.ArcaneCircuit
{
    /// <summary>
    /// Núcleo único de energia de uma conjuração.
    /// Executa a Etapa 1 e, quando o Gatilho (Tactus ou Mora) dispara, transforma o MESMO GameObject para a Etapa 2.
    /// </summary>
    public sealed class ArcaneCore : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private ArcaneCircuitBlueprint _bp;
        private CombatantIdentity _owner;
        private ArcaneCircuitExecutor _executor;
        private Vector3 _aimDirection;
        private Vector3 _aimPoint;

        private Rigidbody _rb;
        private SphereCollider _col;
        private MeshRenderer _renderer;
        private MaterialPropertyBlock _mpb;

        private CircuitStage _activeStage;
        private bool _inSecondaryStage;
        private bool _hasTerminated;
        private bool _attachToOwner;

        private float _moraTimer = -1f;
        private float _lifeRemaining;
        private float _tickTimer;
        private Vector3 _targetScale;
        private bool _isExpanding;
        private bool _isSpinningVortex;
        private bool _isFixedSolid;

        public bool IsInSecondaryStage => _inSecondaryStage;

        public void Initialize(
            ArcaneCircuitBlueprint bp,
            CombatantIdentity owner,
            ArcaneCircuitExecutor executor,
            Vector3 aimDirection,
            Vector3 aimPoint)
        {
            _bp = bp;
            _owner = owner;
            _executor = executor;
            _aimDirection = aimDirection.sqrMagnitude > 0.001f ? aimDirection.normalized : Vector3.forward;
            _aimPoint = aimPoint;

            _rb = GetComponent<Rigidbody>();
            _col = GetComponent<SphereCollider>();
            _renderer = GetComponent<MeshRenderer>();
            _mpb = new MaterialPropertyBlock();

            CombatantIdentity coreId = gameObject.AddComponent<CombatantIdentity>();
            coreId.Initialize($"ArcaneCore_{bp.incantation}", owner != null ? owner.TeamId : TeamId.None);

            _lifeRemaining = bp.durationSeconds;
            _attachToOwner = bp.validation.manifestsOnCaster;

            if (bp.HasSecondaryStage && bp.trigger == CircuitTrigger.Mora)
            {
                _moraTimer = 1.5f;
            }

            ApplyStage(bp.primaryStage, isSecondary: false);
        }

        private void ApplyStage(CircuitStage stage, bool isSecondary)
        {
            _activeStage = stage;
            _inSecondaryStage = isSecondary;
            _isExpanding = stage.HasVector(ArcaneVector.Expando);
            _isSpinningVortex = stage.HasVector(ArcaneVector.Gyrum);
            _isFixedSolid = stage.HasVector(ArcaneVector.Sisto);
            _tickTimer = 0.25f;

            if (stage.reaction.isFusion)
            {
                ElementalReactionResolver.MarkDiscovered(stage.reaction.kind);
            }

            Color col = _bp.ResolveStageColor(stage);
            ApplyVisual(col, stage.HasVector(ArcaneVector.Pressio) ? 2.8f : 1.9f);

            string vfxType = stage.elements.Count > 0 ? ArcaneVisuals.GetVfx(stage.elements[0]) : "sparks";
            if (_isSpinningVortex) vfxType = "vortex";
            ProceduralShapeFactory.AttachProceduralVfx(gameObject, vfxType, col);

            float baseScale = _bp.coreScale;
            if (stage.HasVector(ArcaneVector.Pressio)) baseScale *= 0.65f;
            if (_isFixedSolid)
            {
                _targetScale = new Vector3(baseScale * 3.8f, baseScale * 2.8f, baseScale * 1.1f);
            }
            else if (_isExpanding)
            {
                _targetScale = Vector3.one * Mathf.Clamp(_bp.radius * 1.15f, 2.2f, 7.5f);
            }
            else
            {
                _targetScale = Vector3.one * Mathf.Clamp(baseScale, 0.35f, 3.0f);
            }

            if (!isSecondary)
            {
                transform.localScale = _isExpanding ? Vector3.one * 0.45f : _targetScale;
            }

            // Configure physics for this stage on the SAME ArcaneCore
            if (_isFixedSolid)
            {
                _attachToOwner = false;
                _rb.linearVelocity = Vector3.zero;
                _rb.useGravity = false;
                _rb.isKinematic = true;
                _col.isTrigger = false;
                Vector3 flatFwd = new Vector3(_aimDirection.x, 0f, _aimDirection.z);
                if (flatFwd.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(flatFwd.normalized, Vector3.up);
                AudioController.PlayClip3D(_executor.ImpactClip, transform.position, 0.9f);
            }
            else if (stage.HasVector(ArcaneVector.Caelum))
            {
                _attachToOwner = false;
                transform.position = new Vector3(_aimPoint.x, 14f, _aimPoint.z);
                _col.isTrigger = true;
                _rb.isKinematic = false;
                _rb.useGravity = true;
                _rb.linearVelocity = Vector3.down * Mathf.Max(14f, _bp.speed * 0.6f);
                AudioController.PlayClip3D(_executor.WhooshClip, transform.position, 0.85f);
            }
            else if (stage.HasVector(ArcaneVector.Impello))
            {
                _attachToOwner = false;
                _col.isTrigger = true;
                _rb.isKinematic = false;
                _rb.useGravity = stage.HasElement(ArcaneElement.Petra);
                _rb.linearVelocity = _aimDirection * _bp.speed;
                AudioController.PlayClip3D(_executor.CastClip, transform.position, 0.85f);
            }
            else
            {
                // Stationary / expanding / vortex core
                _col.isTrigger = true;
                _rb.linearVelocity = Vector3.zero;
                _rb.useGravity = false;
                _rb.isKinematic = true;
            }

            // Immediate burst if Expando is applied
            if (_isExpanding)
            {
                float dmg = _bp.damage * (isSecondary ? 1.15f : 0.85f);
                DealAreaDamage(transform.position, _bp.radius, dmg, pushForce: 13f);
                if (_attachToOwner && _bp.primaryStage.elements.Count > 0 && !_bp.primaryStage.HasElement(ArcaneElement.Lux))
                {
                    ArcaneCombatUtils.DamageSelf(_owner, Mathf.Clamp(dmg * 0.35f, 6f, 18f), _bp.incantation);
                }
                AudioController.PlayClip3D(_executor.ExplosionClip, transform.position, 0.95f);

                if (isSecondary && !stage.HasModifier(ArcaneModifier.Diu) && !_isSpinningVortex && !_isFixedSolid)
                {
                    _lifeRemaining = Mathf.Min(_lifeRemaining, 0.45f);
                }
            }
            else if (isSecondary)
            {
                // Extend lifetime slightly for Stage 2 persistent effects (e.g. Sisto / Gyrum)
                _lifeRemaining = Mathf.Max(_lifeRemaining, stage.HasModifier(ArcaneModifier.Diu) ? 5f : 3.5f);
            }
        }

        private void Update()
        {
            if (_hasTerminated) return;
            float dt = Time.deltaTime;

            if (_attachToOwner && _owner != null)
            {
                transform.position = _owner.transform.position + Vector3.up * 1.1f;
            }

            // Smooth scale transition (especially visible on Expando or Sisto!)
            transform.localScale = Vector3.Lerp(transform.localScale, _targetScale, dt * (_isExpanding ? 10f : 6f));

            if (_isSpinningVortex)
            {
                transform.Rotate(0f, 260f * dt, 0f, Space.Self);
                ApplyVortexPull(dt);
            }

            // Mora trigger (1.5s delay -> Stage 2)
            if (!_inSecondaryStage && _moraTimer > 0f)
            {
                _moraTimer -= dt;
                if (_moraTimer <= 0f && _bp.HasSecondaryStage)
                {
                    ApplyStage(_bp.secondaryStage, isSecondary: true);
                }
            }

            // Periodic damage for Gyrum / Diu / attached backfire cores
            if (_isSpinningVortex || _attachToOwner)
            {
                _tickTimer -= dt;
                if (_tickTimer <= 0f)
                {
                    _tickTimer = 0.55f;
                    DealAreaDamage(transform.position, _isSpinningVortex ? _bp.radius : 2.4f, _bp.damage * 0.4f, pushForce: 0f);
                    if (_attachToOwner && _bp.primaryStage.elements.Count > 0 && !_bp.primaryStage.HasElement(ArcaneElement.Lux))
                    {
                        ArcaneCombatUtils.DamageSelf(_owner, 3.5f, _bp.incantation);
                    }
                }
            }

            _lifeRemaining -= dt;
            if (_lifeRemaining <= 0f)
            {
                _hasTerminated = true;
                Destroy(gameObject);
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (_hasTerminated || other == null || other.isTrigger) return;
            if (_owner != null && (other.gameObject == _owner.gameObject || other.transform.IsChildOf(_owner.transform))) return;
            if (other.GetComponent<ArcaneCore>() != null) return;

            Vector3 hitPt = (other is MeshCollider mc && !mc.convex) ? other.bounds.ClosestPoint(transform.position) : other.ClosestPoint(transform.position);
            HandleContact(other, hitPt);
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (_hasTerminated || collision == null || collision.collider == null) return;
            if (_owner != null && (collision.collider.gameObject == _owner.gameObject || collision.collider.transform.IsChildOf(_owner.transform))) return;
            Vector3 hitPoint = collision.contactCount > 0 ? collision.GetContact(0).point : transform.position;
            HandleContact(collision.collider, hitPoint);
        }

        private void HandleContact(Collider other, Vector3 hitPoint)
        {
            CombatantIdentity target = other.GetComponentInParent<CombatantIdentity>();
            if (target != null && ArcaneCombatUtils.IsEnemy(_owner, target))
            {
                ArcaneCombatUtils.Damage(target, _bp.damage, hitPoint, _owner, _bp.incantation);
            }

            // Tactus trigger: transform the SAME ArcaneCore into Stage 2 on touch!
            if (!_inSecondaryStage && _bp.HasSecondaryStage && _bp.trigger == CircuitTrigger.Tactus)
            {
                transform.position = hitPoint + Vector3.up * 0.4f;
                ApplyStage(_bp.secondaryStage, isSecondary: true);
                return;
            }

            // If moving projectile with no pending Tactus, finish cleanly on impact
            if (!_isFixedSolid && !_isSpinningVortex && !_attachToOwner)
            {
                AudioController.PlayClip3D(_executor.ImpactClip, hitPoint, 0.8f);
                _hasTerminated = true;
                Destroy(gameObject);
            }
        }

        private void ApplyVortexPull(float dt)
        {
            CombatantIdentity[] all = FindObjectsByType<CombatantIdentity>();
            float r = _bp.radius;
            for (int i = 0; i < all.Length; i++)
            {
                if (!ArcaneCombatUtils.IsEnemy(_owner, all[i])) continue;
                Vector3 diff = transform.position - all[i].transform.position;
                diff.y = 0f;
                float dist = diff.magnitude;
                if (dist <= r && dist > 0.65f)
                {
                    ArcaneCombatUtils.ApplyImpulse(all[i], (diff / dist) * (18f * dt));
                }
            }
        }

        private void DealAreaDamage(Vector3 center, float radius, float amount, float pushForce)
        {
            CombatantIdentity[] all = FindObjectsByType<CombatantIdentity>();
            float sqrR = radius * radius;
            for (int i = 0; i < all.Length; i++)
            {
                CombatantIdentity c = all[i];
                if (!ArcaneCombatUtils.IsEnemy(_owner, c)) continue;
                Vector3 diff = c.transform.position - center;
                if (diff.sqrMagnitude > sqrR) continue;

                ArcaneCombatUtils.Damage(c, amount, c.transform.position + Vector3.up, _owner, _bp.incantation);
                if (pushForce > 0f)
                {
                    Vector3 dir = diff.sqrMagnitude > 0.01f ? diff.normalized : Vector3.up;
                    ArcaneCombatUtils.ApplyImpulse(c, new Vector3(dir.x * pushForce, pushForce * 0.55f, dir.z * pushForce));
                }
            }
        }

        private void ApplyVisual(Color col, float emissionMult)
        {
            if (_renderer == null) return;
            _renderer.GetPropertyBlock(_mpb);
            _mpb.SetColor(BaseColorId, col);
            _mpb.SetColor(EmissionColorId, col * emissionMult);
            _renderer.SetPropertyBlock(_mpb);
        }
    }
}
