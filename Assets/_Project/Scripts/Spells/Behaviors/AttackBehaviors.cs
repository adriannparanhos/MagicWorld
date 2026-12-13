using MagicWorld.Audio;
using MagicWorld.Core;
using MagicWorld.Spells.Lua;
using MagicWorld.Spells.Modular;
using MagicWorld.Spells.Sculpture;
using UnityEngine;

namespace MagicWorld.Spells.Behaviors
{
    public sealed class RapidFireTurretBehavior : MonoBehaviour, ISpellBehavior
    {
        private SculptedEntityContext _ctx;
        private float _fireTimer;

        public void Initialize(SculptedEntityContext ctx)
        {
            _ctx = ctx;
            _fireTimer = 0.2f;
        }

        private void Update()
        {
            if (_ctx == null) return;

            CombatantIdentity target = _ctx.FindNearestEnemy(transform.position, 30f);
            if (target == null) return;

            Vector3 aimPos = target.transform.position + Vector3.up * 0.9f;
            Vector3 muzzle = transform.position + Vector3.up * 1.25f + transform.forward * 0.6f;
            Vector3 dir = (aimPos - muzzle).normalized;

            // Smoothly rotate turret/creature toward target if not already moving away
            Vector3 flatDir = new Vector3(dir.x, 0f, dir.z);
            if (flatDir.sqrMagnitude > 0.01f)
            {
                Quaternion rot = Quaternion.LookRotation(flatDir.normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, rot, Time.deltaTime * 8f);
            }

            _fireTimer -= Time.deltaTime;
            if (_fireTimer <= 0f)
            {
                float rate = Mathf.Clamp(_ctx.Blueprint.fireRate, 0.5f, 8f);
                _fireTimer = 1f / rate;
                FireBullet(muzzle, dir);
            }
        }

        private void FireBullet(Vector3 muzzle, Vector3 dir)
        {
            GameObject bulletGo = ProceduralShapeFactory.CreateShape(
                "sphere", muzzle, Vector3.one * 0.22f, _ctx.EffectColor, useGravity: false, isSolid: false, _ctx.BaseUrpMaterial);
            bulletGo.name = "TurretBullet";

            SculptedTurretBullet bullet = bulletGo.AddComponent<SculptedTurretBullet>();
            float bulletDamage = Mathf.Clamp(_ctx.Blueprint.damage / Mathf.Max(1f, _ctx.Blueprint.fireRate * 0.45f), 4f, 22f);
            bullet.Initialize(_ctx, dir * 34f, bulletDamage);

            AudioController.PlayClip3D(_ctx.ShootClip, muzzle, 0.55f);
        }
    }

    public sealed class SculptedTurretBullet : MonoBehaviour
    {
        private SculptedEntityContext _ctx;
        private float _damage;
        private bool _hit;

        public void Initialize(SculptedEntityContext ctx, Vector3 velocity, float damage)
        {
            _ctx = ctx;
            _damage = damage;

            Rigidbody rb = GetComponent<Rigidbody>();
            rb.useGravity = false;
            rb.isKinematic = false;
            rb.linearVelocity = velocity;

            Destroy(gameObject, 2.5f);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (_hit || other == null || other.isTrigger) return;
            if (_ctx == null) { Destroy(gameObject); return; }

            if (_ctx.OwnerIdentity != null && (other.gameObject == _ctx.OwnerIdentity.gameObject || other.transform.IsChildOf(_ctx.OwnerIdentity.transform)))
            {
                return;
            }

            if (_ctx.EntityRoot != null && (other.gameObject == _ctx.EntityRoot || other.transform.IsChildOf(_ctx.EntityRoot.transform)))
            {
                return;
            }

            if (other.GetComponent<SculptedTurretBullet>() != null) return;

            _hit = true;
            CombatantIdentity target = other.GetComponentInParent<CombatantIdentity>();
            if (target != null)
            {
                _ctx.DealDamage(target, _damage, other.ClosestPoint(transform.position));
            }

            Destroy(gameObject);
        }
    }

    public sealed class LaserBeamAttackBehavior : MonoBehaviour, ISpellBehavior
    {
        private SculptedEntityContext _ctx;
        private float _timer;

        public void Initialize(SculptedEntityContext ctx)
        {
            _ctx = ctx;
            _timer = 0.35f;
        }

        private void Update()
        {
            if (_ctx == null) return;

            _timer -= Time.deltaTime;
            if (_timer > 0f) return;

            float interval = 1f / Mathf.Clamp(_ctx.Blueprint.fireRate, 0.5f, 3f);
            _timer = Mathf.Max(0.45f, interval);

            CombatantIdentity target = _ctx.FindNearestEnemy(transform.position, 32f);
            if (target == null) return;

            Vector3 start = transform.position + Vector3.up * 1.15f;
            Vector3 end = target.transform.position + Vector3.up * 0.9f;

            HitscanBeamBehaviour.Spawn(start, end, _ctx.EffectColor);
            _ctx.DealDamage(target, _ctx.Blueprint.damage * 0.7f, end);
            AudioController.PlayClip3D(_ctx.ShootClip, start, 0.7f);
        }
    }
}
