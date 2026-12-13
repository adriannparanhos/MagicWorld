using MagicWorld.Audio;
using MagicWorld.Core;
using UnityEngine;

namespace MagicWorld.Spells.Modular
{
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(SphereCollider))]
    [RequireComponent(typeof(MeshRenderer))]
    public sealed class ModularProjectileBehaviour : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private Rigidbody _rb;
        private MeshRenderer _renderer;
        private MaterialPropertyBlock _mpb;

        private SpellBlueprint _blueprint;
        private SpellStats _stats;
        private CombatantIdentity _ownerIdentity;
        private AudioClip _impactClip;
        private Material _vfxMaterial;

        private bool _canBounce;
        private int _bouncesRemaining;
        private bool _isHoming;
        private bool _explodeOnEnd;
        private bool _hasTerminated;
        private float _lifetimeRemaining;

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _rb.useGravity = false;
            _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            SphereCollider col = GetComponent<SphereCollider>();
            col.isTrigger = true;

            _renderer = GetComponent<MeshRenderer>();
            _mpb = new MaterialPropertyBlock();
        }

        public void Initialize(
            SpellBlueprint blueprint,
            SpellStats stats,
            Vector3 direction,
            CombatantIdentity ownerIdentity,
            AudioClip impactClip,
            Material vfxMaterial)
        {
            _blueprint = blueprint;
            _stats = stats;
            _ownerIdentity = ownerIdentity;
            _impactClip = impactClip;
            _vfxMaterial = vfxMaterial;

            _canBounce = blueprint.HasModifier(SpellModifier.Bounce);
            _bouncesRemaining = _canBounce ? 3 : 0;
            _isHoming = blueprint.HasModifier(SpellModifier.Homing);
            _explodeOnEnd = blueprint.HasModifier(SpellModifier.ExplodeOnEnd);
            _lifetimeRemaining = Mathf.Clamp(stats.Duration, 1.5f, 5f);

            Vector3 dir = direction.sqrMagnitude > 0.0001f ? direction.normalized : transform.forward;
            transform.rotation = Quaternion.LookRotation(dir);
            _rb.linearVelocity = dir * stats.Speed;

            ApplyColor(blueprint.ResolveColor());
        }

        private void FixedUpdate()
        {
            if (_hasTerminated) return;

            _lifetimeRemaining -= Time.fixedDeltaTime;
            if (_lifetimeRemaining <= 0f)
            {
                Terminate(transform.position);
                return;
            }

            if (_isHoming)
            {
                SteerTowardNearestEnemy();
            }
        }

        private void SteerTowardNearestEnemy()
        {
            CombatantIdentity[] combatants = FindObjectsByType<CombatantIdentity>();
            Transform bestTarget = null;
            float bestSqrDist = 30f * 30f;

            TeamId myTeam = _ownerIdentity != null ? _ownerIdentity.TeamId : TeamId.None;

            for (int i = 0; i < combatants.Length; i++)
            {
                CombatantIdentity c = combatants[i];
                if (c == null || c == _ownerIdentity) continue;
                if (myTeam != TeamId.None && c.TeamId == myTeam) continue;

                IHealthProvider hp = c.GetComponent<IHealthProvider>();
                if (hp != null && hp.IsDead) continue;

                float sqrDist = (c.transform.position - transform.position).sqrMagnitude;
                if (sqrDist < bestSqrDist)
                {
                    bestSqrDist = sqrDist;
                    bestTarget = c.transform;
                }
            }

            if (bestTarget != null)
            {
                Vector3 toTarget = ((bestTarget.position + Vector3.up * 0.9f) - transform.position).normalized;
                Vector3 currentDir = _rb.linearVelocity.sqrMagnitude > 0.01f ? _rb.linearVelocity.normalized : transform.forward;
                Vector3 newDir = Vector3.RotateTowards(currentDir, toTarget, 3.2f * Time.fixedDeltaTime, 0f).normalized;
                _rb.linearVelocity = newDir * _stats.Speed;
                transform.rotation = Quaternion.LookRotation(newDir);
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (_hasTerminated || other == null || other.isTrigger) return;
            if (_ownerIdentity != null && (other.gameObject == _ownerIdentity.gameObject || other.transform.IsChildOf(_ownerIdentity.transform)))
            {
                return;
            }

            Vector3 hitPoint = other.ClosestPoint(transform.position);
            IDamageable damageable = other.GetComponentInParent<IDamageable>();

            if (damageable != null)
            {
                ApplyHitPayload(other, damageable, hitPoint);
                Terminate(hitPoint);
                return;
            }

            // Environment hit: check Bounce modifier
            if (_canBounce && _bouncesRemaining > 0)
            {
                Vector3 incoming = _rb.linearVelocity.normalized;
                Vector3 normal = (transform.position - hitPoint).normalized;
                if (Physics.Raycast(transform.position - incoming * 0.5f, incoming, out RaycastHit rayHit, 1.5f, ~0, QueryTriggerInteraction.Ignore))
                {
                    normal = rayHit.normal;
                }

                if (normal.sqrMagnitude < 0.01f) normal = -incoming;
                Vector3 reflected = Vector3.Reflect(incoming, normal).normalized;
                _rb.linearVelocity = reflected * _stats.Speed;
                transform.rotation = Quaternion.LookRotation(reflected);
                _bouncesRemaining--;
                return;
            }

            Terminate(hitPoint);
        }

        private void ApplyHitPayload(Collider hitCollider, IDamageable damageable, Vector3 hitPoint)
        {
            string attackerId = _ownerIdentity != null ? _ownerIdentity.PlayerId : string.Empty;
            TeamId attackerTeam = _ownerIdentity != null ? _ownerIdentity.TeamId : TeamId.None;

            DamageContext ctx = new DamageContext(attackerId, attackerTeam, _stats.Damage, hitPoint, _blueprint.normalizedPhrase);
            damageable.TakeDamage(ctx);

            if (_blueprint.payload == SpellPayload.Knockback)
            {
                Vector3 pushDir = (_rb.linearVelocity.normalized + Vector3.up * 0.2f).normalized;
                CharacterController cc = hitCollider.GetComponentInParent<CharacterController>();
                if (cc != null)
                {
                    cc.Move(pushDir * 2.5f);
                }
                else
                {
                    Rigidbody targetRb = hitCollider.GetComponentInParent<Rigidbody>();
                    if (targetRb != null && !targetRb.isKinematic)
                    {
                        targetRb.AddForce(pushDir * 10f, ForceMode.Impulse);
                    }
                }
            }
        }

        private void Terminate(Vector3 impactPoint)
        {
            if (_hasTerminated) return;
            _hasTerminated = true;

            if (_explodeOnEnd || _blueprint.payload == SpellPayload.GravityPull)
            {
                TriggerAreaEffect(impactPoint);
            }

            if (_impactClip != null)
            {
                AudioController.PlayClip3D(_impactClip, impactPoint, 0.85f);
            }

            Destroy(gameObject);
        }

        private void TriggerAreaEffect(Vector3 center)
        {
            if (_blueprint.payload == SpellPayload.GravityPull)
            {
                GravityVortexBehaviour.Spawn(center, _blueprint, _stats, _ownerIdentity, _vfxMaterial);
                return;
            }

            // Explosion AoE damage
            string attackerId = _ownerIdentity != null ? _ownerIdentity.PlayerId : string.Empty;
            TeamId attackerTeam = _ownerIdentity != null ? _ownerIdentity.TeamId : TeamId.None;

            Collider[] hits = Physics.OverlapSphere(center, _stats.Radius, ~0, QueryTriggerInteraction.Ignore);
            var damaged = new System.Collections.Generic.HashSet<IDamageable>();
            for (int i = 0; i < hits.Length; i++)
            {
                if (_ownerIdentity != null && hits[i].transform.IsChildOf(_ownerIdentity.transform)) continue;
                IDamageable dmg = hits[i].GetComponentInParent<IDamageable>();
                if (dmg != null && damaged.Add(dmg))
                {
                    dmg.TakeDamage(new DamageContext(attackerId, attackerTeam, _stats.Damage * 0.7f, center, _blueprint.normalizedPhrase));
                }
            }

            SpawnExplosionVisual(center, _stats.Radius, _blueprint.ResolveColor());
        }

        private void SpawnExplosionVisual(Vector3 center, float radius, Color color)
        {
            GameObject flash = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            flash.name = "ModularExplosionVFX";
            Destroy(flash.GetComponent<Collider>());
            flash.transform.position = center;
            flash.transform.localScale = Vector3.one * (radius * 1.4f);

            MeshRenderer mr = flash.GetComponent<MeshRenderer>();
            if (_vfxMaterial != null) mr.sharedMaterial = _vfxMaterial;
            MaterialPropertyBlock mpb = new MaterialPropertyBlock();
            mpb.SetColor(BaseColorId, new Color(color.r, color.g, color.b, 0.65f));
            mpb.SetColor(EmissionColorId, color * 2.5f);
            mr.SetPropertyBlock(mpb);

            Destroy(flash, 0.25f);
        }

        private void ApplyColor(Color color)
        {
            if (_renderer == null) return;
            _renderer.GetPropertyBlock(_mpb);
            _mpb.SetColor(BaseColorId, color);
            _mpb.SetColor(EmissionColorId, color * 2.4f);
            _renderer.SetPropertyBlock(_mpb);
        }
    }
}
