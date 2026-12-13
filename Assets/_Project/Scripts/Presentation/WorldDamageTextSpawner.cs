using MagicWorld.Core;
using MagicWorld.UI;
using UnityEngine;

namespace MagicWorld.Presentation
{
    public sealed class WorldDamageTextSpawner : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private MonoBehaviour healthProviderSource;
        [SerializeField] private FloatingDamageView floatingTextPrefab;

        [Header("Display Settings")]
        [SerializeField] private Color damageTextColor = new Color(1f, 0.92f, 0.25f, 1f);
        [SerializeField] private Vector3 spawnOffset = new Vector3(0f, 0.35f, 0f);

        private IHealthProvider _healthProvider;

        private void Awake()
        {
            _healthProvider = healthProviderSource as IHealthProvider ?? GetComponent<IHealthProvider>();
        }

        private void OnEnable()
        {
            if (_healthProvider != null)
            {
                _healthProvider.OnDamaged += HandleDamaged;
            }
        }

        private void OnDisable()
        {
            if (_healthProvider != null)
            {
                _healthProvider.OnDamaged -= HandleDamaged;
            }
        }

        private void HandleDamaged(DamageContext context)
        {
            if (floatingTextPrefab == null || context.Amount <= 0f)
            {
                return;
            }

            Vector3 basePos = context.HitPoint.sqrMagnitude > 0.001f
                ? context.HitPoint
                : transform.position + Vector3.up * 1.2f;

            FloatingDamageView instance = Instantiate(floatingTextPrefab, basePos + spawnOffset, Quaternion.identity);
            instance.Initialize(context.Amount, damageTextColor);
        }
    }
}
