using MagicWorld.Core;
using MagicWorld.Spells.Sculpture;
using UnityEngine;

namespace MagicWorld.Spells.Behaviors
{
    public sealed class WalkTowardsEnemyBehavior : MonoBehaviour, ISpellBehavior
    {
        private SculptedEntityContext _ctx;
        private float _baseY;
        private float _stepPhase;

        public void Initialize(SculptedEntityContext ctx)
        {
            _ctx = ctx;
            _baseY = transform.position.y;
        }

        private void Update()
        {
            if (_ctx == null) return;
            CombatantIdentity target = _ctx.FindNearestEnemy(transform.position, 40f);
            if (target == null) return;

            Vector3 toTarget = target.transform.position - transform.position;
            toTarget.y = 0f;
            float dist = toTarget.magnitude;
            if (dist < 0.01f) return;

            Quaternion targetRot = Quaternion.LookRotation(toTarget.normalized, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * 6f);

            float speed = Mathf.Max(2f, _ctx.Blueprint.moveSpeed);
            if (dist > 2.4f)
            {
                Vector3 nextPos = transform.position + toTarget.normalized * (speed * Time.deltaTime);
                _stepPhase += Time.deltaTime * (speed * 2.2f);
                nextPos.y = _baseY + Mathf.Abs(Mathf.Sin(_stepPhase)) * 0.14f;
                nextPos.x = Mathf.Clamp(nextPos.x, -18.5f, 18.5f);
                nextPos.z = Mathf.Clamp(nextPos.z, -18.5f, 18.5f);
                transform.position = nextPos;
            }
        }
    }

    public sealed class FlyTowardsEnemyBehavior : MonoBehaviour, ISpellBehavior
    {
        private SculptedEntityContext _ctx;
        private float _hoverPhase;

        public void Initialize(SculptedEntityContext ctx)
        {
            _ctx = ctx;
            Vector3 p = transform.position;
            p.y = 2.5f;
            transform.position = p;
        }

        private void Update()
        {
            if (_ctx == null) return;
            _hoverPhase += Time.deltaTime * 3.5f;
            float targetY = 2.5f + Mathf.Sin(_hoverPhase) * 0.35f;

            CombatantIdentity target = _ctx.FindNearestEnemy(transform.position, 45f);
            Vector3 pos = transform.position;
            pos.y = Mathf.Lerp(pos.y, targetY, Time.deltaTime * 5f);

            if (target != null)
            {
                Vector3 toTarget = target.transform.position - pos;
                toTarget.y = 0f;
                float dist = toTarget.magnitude;
                if (dist > 0.1f)
                {
                    Quaternion rot = Quaternion.LookRotation(toTarget.normalized, Vector3.up);
                    transform.rotation = Quaternion.Slerp(transform.rotation, rot, Time.deltaTime * 7f);

                    if (dist > 3.0f)
                    {
                        float speed = Mathf.Max(4f, _ctx.Blueprint.moveSpeed);
                        pos += toTarget.normalized * (speed * Time.deltaTime);
                    }
                }
            }

            pos.x = Mathf.Clamp(pos.x, -18.5f, 18.5f);
            pos.z = Mathf.Clamp(pos.z, -18.5f, 18.5f);
            transform.position = pos;
        }
    }

    public sealed class BounceProjectileBehavior : MonoBehaviour, ISpellBehavior
    {
        private SculptedEntityContext _ctx;
        private Vector3 _velocity;

        public void Initialize(SculptedEntityContext ctx)
        {
            _ctx = ctx;
            float speed = Mathf.Clamp(ctx.Blueprint.moveSpeed > 2f ? ctx.Blueprint.moveSpeed : 14f, 6f, 24f);
            _velocity = ctx.AimDirection * speed;
            transform.position += Vector3.up * 0.9f;
        }

        private void Update()
        {
            if (_ctx == null) return;
            float dt = Time.deltaTime;
            Vector3 step = _velocity * dt;

            if (Physics.Raycast(transform.position, _velocity.normalized, out RaycastHit hit, step.magnitude + 0.6f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (_ctx.OwnerIdentity == null || !hit.collider.transform.IsChildOf(_ctx.OwnerIdentity.transform))
                {
                    CombatantIdentity enemy = hit.collider.GetComponentInParent<CombatantIdentity>();
                    if (enemy != null)
                    {
                        _ctx.DealDamage(enemy, _ctx.Blueprint.damage, hit.point);
                    }

                    _velocity = Vector3.Reflect(_velocity, hit.normal);
                }
            }

            transform.position += _velocity * dt;
            transform.Rotate(160f * dt, 220f * dt, 90f * dt, Space.Self);
        }
    }

    public sealed class OrbitCasterBehavior : MonoBehaviour, ISpellBehavior
    {
        private SculptedEntityContext _ctx;
        private float _angle;

        public void Initialize(SculptedEntityContext ctx)
        {
            _ctx = ctx;
            _angle = Random.Range(0f, Mathf.PI * 2f);
        }

        private void Update()
        {
            if (_ctx == null || _ctx.OwnerIdentity == null) return;

            float angularSpeed = Mathf.Max(2.2f, _ctx.Blueprint.moveSpeed * 0.45f);
            _angle += angularSpeed * Time.deltaTime;

            Vector3 center = _ctx.OwnerIdentity.transform.position + Vector3.up * 1.4f;
            float orbitRadius = 2.6f;
            Vector3 offset = new Vector3(Mathf.Cos(_angle) * orbitRadius, Mathf.Sin(_angle * 2f) * 0.25f, Mathf.Sin(_angle) * orbitRadius);
            transform.position = center + offset;
            transform.Rotate(0f, 120f * Time.deltaTime, 0f, Space.Self);
        }
    }
}
