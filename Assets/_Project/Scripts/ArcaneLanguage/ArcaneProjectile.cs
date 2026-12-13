using System;
using MagicWorld.Audio;
using MagicWorld.Core;
using UnityEngine;

namespace MagicWorld.ArcaneLanguage
{
    public sealed class ArcaneProjectile : MonoBehaviour
    {
        private ArcaneSpellSentence _sentence;
        private CombatantIdentity _owner;
        private Material _material;
        private AudioClip _impactClip;
        private AudioClip _explosionClip;
        private Action<Vector3> _onImpactSecondaryForm;
        private Rigidbody _rb;
        private float _damage;
        private float _areaRadius;
        private float _lifeRemaining = 4.5f;
        private bool _terminated;

        public void Initialize(
            ArcaneSpellSentence sentence,
            CombatantIdentity owner,
            Vector3 velocity,
            bool useGravity,
            float damage,
            float areaRadius,
            bool alignLongAxisToVelocity,
            Material material,
            AudioClip impactClip,
            AudioClip explosionClip,
            Action<Vector3> onImpactSecondaryForm = null)
        {
            _sentence = sentence;
            _owner = owner;
            _damage = damage;
            _areaRadius = areaRadius;
            _material = material;
            _impactClip = impactClip;
            _explosionClip = explosionClip;
            _onImpactSecondaryForm = onImpactSecondaryForm;

            _rb = GetComponent<Rigidbody>();
            if (_rb != null)
            {
                _rb.isKinematic = false;
                _rb.useGravity = useGravity;
                _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                _rb.linearVelocity = velocity;
            }

            if (velocity.sqrMagnitude > 0.01f)
            {
                Quaternion look = Quaternion.LookRotation(velocity.normalized);
                transform.rotation = alignLongAxisToVelocity ? look * Quaternion.Euler(90f, 0f, 0f) : look;
            }
        }

        private void FixedUpdate()
        {
            if (_terminated) return;
            _lifeRemaining -= Time.fixedDeltaTime;
            if (_lifeRemaining <= 0f) Terminate(transform.position);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (_terminated || other == null || other.isTrigger) return;
            if (other.GetComponent<ArcaneProjectile>() != null) return;
            if (_owner != null && (other.gameObject == _owner.gameObject || other.transform.IsChildOf(_owner.transform))) return;

            Vector3 hitPoint = (other is MeshCollider mc && !mc.convex) ? other.bounds.ClosestPoint(transform.position) : other.ClosestPoint(transform.position);
            CombatantIdentity target = other.GetComponentInParent<CombatantIdentity>();

            if (target != null)
            {
                if (!ArcaneCombatUtils.IsEnemy(_owner, target)) return;

                Vector3 travel = _rb != null && _rb.linearVelocity.sqrMagnitude > 0.01f ? _rb.linearVelocity.normalized : transform.forward;
                ArcaneCombatUtils.Damage(target, _damage, hitPoint, _owner, _sentence.incantation);
                ArcaneCombatUtils.ApplyReactionAndVerbsOnHit(target, hitPoint, travel, _owner, _sentence);
            }

            Terminate(hitPoint);
        }

        private void Terminate(Vector3 point)
        {
            if (_terminated) return;
            _terminated = true;

            Color color = ArcaneVisuals.GetReactionColor(_sentence);

            // Multi-Form trigger on impact (e.g. Sphaera + Carcer -> raises Carcer at impact point!)
            _onImpactSecondaryForm?.Invoke(point);

            if (_sentence.HasVerbType(ArcaneVerb.Expando))
            {
                ArcaneCombatUtils.AreaEffect(point, _sentence.radius, _damage * 0.7f, _owner, _sentence);
                ArcaneCombatUtils.SpawnBurst(point, _sentence.radius, color, _material);
                AudioController.PlayClip3D(_explosionClip, point, 0.9f);
            }
            else if (_areaRadius > 0f)
            {
                ArcaneCombatUtils.AreaEffect(point, _areaRadius, _damage * 0.6f, _owner, _sentence);
                ArcaneCombatUtils.SpawnBurst(point, _areaRadius * 0.8f, color, _material);
                AudioController.PlayClip3D(_impactClip, point, 0.7f);
            }
            else
            {
                AudioController.PlayClip3D(_impactClip, point, 0.7f);
            }

            // Magma puddle / Vapor cloud on impact
            if (_sentence.reaction.kind == ElementalReactionKind.Magma)
            {
                ArcaneFieldZone.Create(point, null, _sentence, _owner, color, _material, 3.2f, 3.5f, _damage * 0.45f, 0f, false, _explosionClip, false, 0f);
            }
            else if (_sentence.reaction.kind == ElementalReactionKind.Vapor)
            {
                ArcaneCombatUtils.SpawnBurst(point + Vector3.up, Mathf.Max(4.5f, _sentence.radius), color, _material);
            }

            Destroy(gameObject);
        }
    }
}
