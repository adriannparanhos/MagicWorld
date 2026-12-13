using MagicWorld.Core;
using UnityEngine;
using UnityEngine.UI;

namespace MagicWorld.UI
{
    public sealed class WorldHealthBarView : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private MonoBehaviour healthProviderSource;
        [SerializeField] private Image fillImage;

        [Header("Animation")]
        [SerializeField] private float smoothSpeed = 10f;

        private IHealthProvider _healthProvider;
        private float _targetFill = 1f;

        private void Awake()
        {
            _healthProvider = healthProviderSource as IHealthProvider ?? GetComponentInParent<IHealthProvider>();
        }

        private void OnEnable()
        {
            if (_healthProvider != null)
            {
                _healthProvider.OnHealthChanged += HandleHealthChanged;
                float initial = _healthProvider.MaxHealth > 0f
                    ? Mathf.Clamp01(_healthProvider.CurrentHealth / _healthProvider.MaxHealth)
                    : 1f;
                _targetFill = initial;
                if (fillImage != null)
                {
                    fillImage.fillAmount = initial;
                }
            }
        }

        private void OnDisable()
        {
            if (_healthProvider != null)
            {
                _healthProvider.OnHealthChanged -= HandleHealthChanged;
            }
        }

        private void Update()
        {
            if (fillImage == null)
            {
                return;
            }

            if (!Mathf.Approximately(fillImage.fillAmount, _targetFill))
            {
                fillImage.fillAmount = Mathf.MoveTowards(fillImage.fillAmount, _targetFill, smoothSpeed * Time.deltaTime);
            }
        }

        private void HandleHealthChanged(float current, float max)
        {
            _targetFill = max > 0f ? Mathf.Clamp01(current / max) : 0f;
        }
    }
}
