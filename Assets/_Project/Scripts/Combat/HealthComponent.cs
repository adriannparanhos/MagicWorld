using System;
using MagicWorld.Core;
using MagicWorld.Networking;
using UnityEngine;

namespace MagicWorld.Combat
{
    public sealed class HealthComponent : MonoBehaviour, IDamageable, IHealthProvider
    {
        [Header("Health Settings")]
        [SerializeField] private float maxHealth = 100f;
        [SerializeField] private CombatantIdentity identity;

        private float _currentHealth;

        public float CurrentHealth => _currentHealth;
        public float MaxHealth => maxHealth;
        public bool IsDead => _currentHealth <= 0f;
        public bool IsNetworkControlled { get; set; }

        public event Action<float, float> OnHealthChanged;
        public event Action<DamageContext> OnDamaged;
        public event Action<DamageContext> OnKilled;
        public event Action OnDeath;

        private void Awake()
        {
            if (identity == null)
            {
                identity = GetComponent<CombatantIdentity>();
            }

            _currentHealth = Mathf.Max(1f, maxHealth);
        }

        private void Start()
        {
            OnHealthChanged?.Invoke(_currentHealth, maxHealth);
        }

        public void TakeDamage(DamageContext context)
        {
            if (context.Amount <= 0f || IsDead)
            {
                return;
            }

            if (IsNetworkControlled)
            {
                NetworkCombatant netCombatant = GetComponent<NetworkCombatant>();
                if (netCombatant != null)
                {
                    netCombatant.ApplyAuthoritativeDamage(context, allowSelfDamage: false);
                    return;
                }
            }

            // Friendly Fire protection: ignore damage from teammates
            if (identity != null &&
                context.AttackerTeam != TeamId.None &&
                identity.TeamId != TeamId.None &&
                identity.TeamId == context.AttackerTeam)
            {
                return;
            }

            float finalDamage = context.Amount;
            NetworkCombatant offlineNet = GetComponent<NetworkCombatant>();
            if (offlineNet != null)
            {
                finalDamage = offlineNet.AbsorbIncomingDamage(finalDamage);
                if (finalDamage <= 0.01f)
                {
                    return;
                }
            }

            _currentHealth = Mathf.Max(0f, _currentHealth - finalDamage);
            MagicWorld.UI.FloatingDamageView.Spawn(finalDamage, context.HitPoint, context.SpellId);
            OnDamaged?.Invoke(context);
            OnHealthChanged?.Invoke(_currentHealth, maxHealth);

            if (_currentHealth <= 0f)
            {
                OnKilled?.Invoke(context);
                OnDeath?.Invoke();
            }
        }

        public void ResetHealth()
        {
            _currentHealth = Mathf.Max(1f, maxHealth);
            OnHealthChanged?.Invoke(_currentHealth, maxHealth);
        }

        public void Heal(float amount)
        {
            if (amount <= 0f || IsDead)
            {
                return;
            }

            if (IsNetworkControlled && !NetworkAuthorityContext.IsAuthoritative)
            {
                return;
            }

            _currentHealth = Mathf.Min(maxHealth, _currentHealth + amount);
            OnHealthChanged?.Invoke(_currentHealth, maxHealth);
        }

        public void SyncFromNetwork(float current, float max)
        {
            maxHealth = Mathf.Max(1f, max);
            if (!Mathf.Approximately(_currentHealth, current))
            {
                _currentHealth = Mathf.Clamp(current, 0f, maxHealth);
                OnHealthChanged?.Invoke(_currentHealth, maxHealth);
            }
        }

        public void NotifyDamagedVisual(DamageContext context)
        {
            OnDamaged?.Invoke(context);
        }
    }
}
