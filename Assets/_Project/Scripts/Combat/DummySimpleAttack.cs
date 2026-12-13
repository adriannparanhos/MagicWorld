using MagicWorld.Audio;
using MagicWorld.Core;
using MagicWorld.Networking;
using UnityEngine;

namespace MagicWorld.Combat
{
    [RequireComponent(typeof(HealthComponent))]
    [RequireComponent(typeof(CombatantIdentity))]
    public sealed class DummySimpleAttack : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private HealthComponent healthComponent;
        [SerializeField] private CombatantIdentity identity;
        [SerializeField] private SpellData enemySpell;
        [SerializeField] private SpellProjectile projectilePrefab;
        [SerializeField] private Transform firePoint;

        [Header("Attack Settings")]
        [SerializeField] private float attackInterval = 2.5f;
        [SerializeField] private float detectionRange = 25f;
        [SerializeField] private float targetAimHeightOffset = 1.1f;

        private Transform _targetTransform;
        private IHealthProvider _targetHealth;
        private float _nextAttackTime;

        private void Awake()
        {
            if (healthComponent == null) healthComponent = GetComponent<HealthComponent>();
            if (identity == null) identity = GetComponent<CombatantIdentity>();
            _nextAttackTime = Time.time + attackInterval;
        }

        private void Update()
        {
            if (healthComponent == null || healthComponent.IsDead)
            {
                return;
            }

            if (enemySpell == null || projectilePrefab == null)
            {
                return;
            }

            if (Time.time < _nextAttackTime)
            {
                return;
            }

            if (!EnsureTarget())
            {
                return;
            }

            if (_targetHealth != null && _targetHealth.IsDead)
            {
                return;
            }

            Vector3 origin = firePoint != null ? firePoint.position : transform.position + Vector3.up * 0.5f;
            Vector3 targetPoint = _targetTransform.position + Vector3.up * targetAimHeightOffset;
            float sqrDistance = (targetPoint - origin).sqrMagnitude;
            if (sqrDistance > detectionRange * detectionRange)
            {
                return;
            }

            Vector3 direction = (targetPoint - origin).normalized;
            SpellProjectile projectile = Instantiate(projectilePrefab, origin, Quaternion.LookRotation(direction));
            projectile.Initialize(enemySpell, direction, identity);

            if (enemySpell.CastClip != null)
            {
                AudioController.PlayClip3D(enemySpell.CastClip, origin, enemySpell.Volume);
            }

            _nextAttackTime = Time.time + attackInterval;
        }

        private bool EnsureTarget()
        {
            if (NetworkAuthorityContext.IsOnline)
            {
                if (!NetworkAuthorityContext.IsAuthoritative) return false;
                NetworkMagePlayer nearest = null;
                float bestSqr = detectionRange * detectionRange;
                for (int i = 0; i < NetworkMagePlayer.AllPlayers.Count; i++)
                {
                    NetworkMagePlayer p = NetworkMagePlayer.AllPlayers[i];
                    if (p == null) continue;
                    IHealthProvider hp = p.GetComponent<IHealthProvider>();
                    if (hp != null && hp.IsDead) continue;
                    float sqr = (p.transform.position - transform.position).sqrMagnitude;
                    if (sqr < bestSqr)
                    {
                        bestSqr = sqr;
                        nearest = p;
                    }
                }
                if (nearest == null) return false;
                _targetTransform = nearest.transform;
                _targetHealth = nearest.GetComponent<IHealthProvider>();
                return true;
            }

            if (_targetTransform != null)
            {
                return true;
            }

            GameObject playerGo = GameObject.FindWithTag("Player");
            if (playerGo == null)
            {
                return false;
            }

            _targetTransform = playerGo.transform;
            _targetHealth = playerGo.GetComponent<IHealthProvider>();
            return true;
        }
    }
}
