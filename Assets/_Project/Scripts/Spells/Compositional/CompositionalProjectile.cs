using System.Collections.Generic;
using MagicWorld.Audio;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Spells.Lua;
using UnityEngine;

namespace MagicWorld.Spells.Compositional
{
    public sealed class CompositionalProjectile : MonoBehaviour
    {
        private Rigidbody _rb;
        private CompositionalSpellRecipe _recipe;
        private CombatantIdentity _owner;
        private Material _baseMaterial;
        private AudioClip _impactClip;
        private AudioClip _explosionClip;

        private bool _canBounce;
        private int _bouncesLeft;
        private bool _isHoming;
        private bool _isGrowing;
        private bool _isExplosive;
        private bool _hasTerminated;
        private float _lifeRemaining;
        private Vector3 _baseScale;

        public void Initialize(
            CompositionalSpellRecipe recipe,
            Vector3 velocity,
            CombatantIdentity owner,
            Material baseMaterial,
            AudioClip impactClip,
            AudioClip explosionClip,
            bool useGravity)
        {
            _recipe = recipe;
            _owner = owner;
            _baseMaterial = baseMaterial;
            _impactClip = impactClip;
            _explosionClip = explosionClip;

            _rb = GetComponent<Rigidbody>();
            _rb.useGravity = useGravity;
            _rb.isKinematic = false;
            _rb.linearVelocity = velocity;
            _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            _baseScale = transform.localScale;
            _canBounce = recipe.HasModifier(CompositionalModifier.Bouncing);
            _bouncesLeft = _canBounce ? 3 : 0;
            _isHoming = recipe.HasModifier(CompositionalModifier.Homing);
            _isGrowing = recipe.HasModifier(CompositionalModifier.Growing);
            _isExplosive = recipe.HasModifier(CompositionalModifier.Explosive) || recipe.anchor == SpellAnchor.MeteorShower;
            _lifeRemaining = Mathf.Clamp(recipe.duration, 1.5f, 6f);

            if (velocity.sqrMagnitude > 0.01f)
            {
                transform.rotation = Quaternion.LookRotation(velocity.normalized);
            }
        }

        private void FixedUpdate()
        {
            if (_hasTerminated) return;

            float dt = Time.fixedDeltaTime;
            _lifeRemaining -= dt;
            if (_lifeRemaining <= 0f)
            {
                Terminate(transform.position);
                return;
            }

            if (_isGrowing)
            {
                float maxScale = _recipe.HasModifier(CompositionalModifier.Giant) ? 5.2f : 3.4f;
                Vector3 next = transform.localScale + Vector3.one * (dt * 1.15f);
                if (next.x <= maxScale)
                {
                    transform.localScale = next;
                }
            }

            if (_isHoming)
            {
                SteerTowardNearestEnemy(dt);
            }
        }

        private void SteerTowardNearestEnemy(float dt)
        {
            CombatantIdentity target = CompositionalSpellExecutor.FindNearestEnemy(transform.position, 32f, _owner);
            if (target == null) return;

            Vector3 toTarget = ((target.transform.position + Vector3.up * 0.9f) - transform.position).normalized;
            Vector3 currentDir = _rb.linearVelocity.sqrMagnitude > 0.01f ? _rb.linearVelocity.normalized : transform.forward;
            float speed = Mathf.Max(12f, _rb.linearVelocity.magnitude);
            Vector3 newDir = Vector3.RotateTowards(currentDir, toTarget, 3.6f * dt, 0f).normalized;
            _rb.linearVelocity = newDir * speed;
            transform.rotation = Quaternion.LookRotation(newDir);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (_hasTerminated || other == null || other.isTrigger) return;
            if (_owner != null && (other.gameObject == _owner.gameObject || other.transform.IsChildOf(_owner.transform)))
            {
                return;
            }

            if (other.GetComponent<CompositionalProjectile>() != null) return;

            Vector3 hitPoint = other.ClosestPoint(transform.position);
            CombatantIdentity hitIdentity = other.GetComponentInParent<CombatantIdentity>();

            if (hitIdentity != null)
            {
                TeamId ownerTeam = _owner != null ? _owner.TeamId : TeamId.None;
                if (ownerTeam != TeamId.None && hitIdentity.TeamId == ownerTeam)
                {
                    return; // No friendly fire
                }

                ApplyDirectHit(hitIdentity, hitPoint);
                Terminate(hitPoint);
                return;
            }

            // World / wall collision
            if (_canBounce && _bouncesLeft > 0)
            {
                Vector3 incoming = _rb.linearVelocity.normalized;
                Vector3 normal = (transform.position - hitPoint).normalized;
                if (Physics.Raycast(transform.position - incoming * 0.6f, incoming, out RaycastHit rayHit, 1.8f, ~0, QueryTriggerInteraction.Ignore))
                {
                    normal = rayHit.normal;
                }

                if (normal.sqrMagnitude < 0.01f) normal = -incoming;
                Vector3 reflected = Vector3.Reflect(incoming, normal).normalized;
                _rb.linearVelocity = reflected * Mathf.Max(12f, _rb.linearVelocity.magnitude);
                transform.rotation = Quaternion.LookRotation(reflected);
                _bouncesLeft--;
                AudioController.PlayClip3D(_impactClip, hitPoint, 0.7f);
                return;
            }

            Terminate(hitPoint);
        }

        private void ApplyDirectHit(CombatantIdentity target, Vector3 hitPoint)
        {
            string attackerId = _owner != null ? _owner.PlayerId : string.Empty;
            TeamId attackerTeam = _owner != null ? _owner.TeamId : TeamId.None;

            IDamageable damageable = target.GetComponent<IDamageable>();
            if (damageable != null && _recipe.damage > 0f)
            {
                damageable.TakeDamage(new DamageContext(attackerId, attackerTeam, _recipe.damage, hitPoint, _recipe.normalizedPhrase));
            }

            PhysicsImpulseReceiver impulse = target.GetComponent<PhysicsImpulseReceiver>();
            if (impulse != null)
            {
                Vector3 dir = _rb.linearVelocity.sqrMagnitude > 0.01f ? _rb.linearVelocity.normalized : transform.forward;
                if (_recipe.HasModifier(CompositionalModifier.Push) || _recipe.element == SpellElement.Stone || _recipe.HasModifier(CompositionalModifier.Growing))
                {
                    impulse.AddImpulse(new Vector3(dir.x * 11f, 10f, dir.z * 11f));
                }
                else if (_recipe.HasModifier(CompositionalModifier.Pull) || _recipe.element == SpellElement.Gravity)
                {
                    Vector3 towardCaster = _owner != null ? (_owner.transform.position - target.transform.position).normalized : -dir;
                    impulse.AddImpulse(new Vector3(towardCaster.x * 12f, 3f, towardCaster.z * 12f));
                }
                else if (_recipe.element == SpellElement.Ice)
                {
                    // Brief chill feedback
                    impulse.ApplyTemporaryScale(0.85f, 1.5f);
                }
            }

            if (_recipe.HasModifier(CompositionalModifier.Swap) && _owner != null)
            {
                CompositionalSpellExecutor.SwapPositions(_owner.gameObject, target.gameObject);
            }
        }

        private void Terminate(Vector3 impactPoint)
        {
            if (_hasTerminated) return;
            _hasTerminated = true;

            if (_isExplosive)
            {
                CompositionalSpellExecutor.ApplyAreaDamageAndImpulse(
                    impactPoint,
                    _recipe.radius,
                    _recipe.damage * 0.75f,
                    _recipe,
                    _owner);
                CompositionalSpellExecutor.SpawnBurstVisual(impactPoint, _recipe.radius, _recipe.GetElementColor(), _baseMaterial);
                AudioController.PlayClip3D(_explosionClip != null ? _explosionClip : _impactClip, impactPoint, 0.9f);
            }
            else
            {
                AudioController.PlayClip3D(_impactClip, impactPoint, 0.75f);
            }

            Destroy(gameObject);
        }
    }
}
