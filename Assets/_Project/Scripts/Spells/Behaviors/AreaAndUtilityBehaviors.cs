using MagicWorld.Audio;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Spells.Compositional;
using MagicWorld.Spells.Lua;
using MagicWorld.Spells.Sculpture;
using UnityEngine;

namespace MagicWorld.Spells.Behaviors
{
    public sealed class ExplodeOnContactBehavior : MonoBehaviour, ISpellBehavior
    {
        private SculptedEntityContext _ctx;
        private bool _hasExploded;

        public void Initialize(SculptedEntityContext ctx)
        {
            _ctx = ctx;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (_hasExploded || _ctx == null || other == null || other.isTrigger) return;
            CombatantIdentity target = other.GetComponentInParent<CombatantIdentity>();
            if (target == null || target == _ctx.OwnerIdentity || target.gameObject == gameObject) return;

            TeamId ownerTeam = _ctx.OwnerIdentity != null ? _ctx.OwnerIdentity.TeamId : TeamId.None;
            if (ownerTeam != TeamId.None && target.TeamId == ownerTeam) return;

            Explode();
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (!_hasExploded && _ctx != null && gameObject.scene.isLoaded)
            {
                Explode();
            }
        }

        private void Explode()
        {
            _hasExploded = true;
            Vector3 pos = transform.position;
            _ctx.DealAreaDamage(pos, _ctx.Blueprint.radius, _ctx.Blueprint.damage, pushForce: 13f);
            CompositionalSpellExecutor.SpawnBurstVisual(pos, _ctx.Blueprint.radius * 0.85f, _ctx.EffectColor, _ctx.BaseUrpMaterial);
            AudioController.PlayClip3D(_ctx.ExplosionClip, pos, 0.95f);
        }
    }

    public sealed class GravityPullBehavior : MonoBehaviour, ISpellBehavior
    {
        private SculptedEntityContext _ctx;
        private float _tickTimer;

        public void Initialize(SculptedEntityContext ctx)
        {
            _ctx = ctx;
            _tickTimer = 0.4f;
            ProceduralShapeFactory.AttachProceduralVfx(gameObject, "vortex", ctx.EffectColor);
        }

        private void Update()
        {
            if (_ctx == null) return;
            float dt = Time.deltaTime;

            transform.Rotate(0f, 140f * dt, 0f, Space.Self);

            float pullRadius = Mathf.Clamp(_ctx.Blueprint.radius, 2f, 10f);
            TeamId ownerTeam = _ctx.OwnerIdentity != null ? _ctx.OwnerIdentity.TeamId : TeamId.None;
            CombatantIdentity[] all = FindObjectsByType<CombatantIdentity>();

            for (int i = 0; i < all.Length; i++)
            {
                CombatantIdentity c = all[i];
                if (c == null || c == _ctx.OwnerIdentity || c.gameObject == gameObject) continue;
                if (ownerTeam != TeamId.None && c.TeamId == ownerTeam) continue;

                Vector3 diff = transform.position - c.transform.position;
                diff.y = 0f;
                float dist = diff.magnitude;
                if (dist <= pullRadius && dist > 0.65f)
                {
                    PhysicsImpulseReceiver imp = c.GetComponent<PhysicsImpulseReceiver>();
                    imp?.AddImpulse((diff / dist) * (18f * dt));
                }
            }

            _tickTimer -= dt;
            if (_tickTimer <= 0f)
            {
                _tickTimer = 0.6f;
                _ctx.DealAreaDamage(transform.position, pullRadius * 0.85f, _ctx.Blueprint.damage * 0.45f);
            }
        }
    }

    public sealed class SolidBarrierBehavior : MonoBehaviour, ISpellBehavior
    {
        public void Initialize(SculptedEntityContext ctx)
        {
            BoxCollider col = GetComponent<BoxCollider>();
            if (col != null) col.isTrigger = false;

            Rigidbody rb = GetComponent<Rigidbody>();
            if (rb == null) rb = gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
        }
    }

    public sealed class GrowOverTimeBehavior : MonoBehaviour, ISpellBehavior
    {
        private SculptedEntityContext _ctx;
        private Vector3 _initialScale;
        private float _elapsed;

        public void Initialize(SculptedEntityContext ctx)
        {
            _ctx = ctx;
            _initialScale = transform.localScale;
        }

        private void Update()
        {
            if (_ctx == null) return;
            _elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(_elapsed / Mathf.Max(0.5f, _ctx.Blueprint.duration));
            transform.localScale = Vector3.Lerp(_initialScale, _initialScale * 2.2f, t);
        }
    }

    public sealed class HealCasterBehavior : MonoBehaviour, ISpellBehavior
    {
        private SculptedEntityContext _ctx;
        private float _timer;

        public void Initialize(SculptedEntityContext ctx)
        {
            _ctx = ctx;
            _timer = 0.25f;
        }

        private void Update()
        {
            if (_ctx == null || _ctx.OwnerIdentity == null) return;

            _timer -= Time.deltaTime;
            if (_timer > 0f) return;

            _timer = 1.0f;
            HealthComponent hp = _ctx.OwnerIdentity.GetComponent<HealthComponent>();
            if (hp != null && !hp.IsDead)
            {
                hp.Heal(Mathf.Clamp(_ctx.Blueprint.damage * 0.6f, 5f, 18f));
                AudioController.PlayClip3D(_ctx.HealClip, _ctx.OwnerIdentity.transform.position, 0.5f);
            }
        }
    }
}
