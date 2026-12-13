using System.Collections;
using UnityEngine;

namespace MagicWorld.Combat
{
    [RequireComponent(typeof(HealthComponent))]
    public sealed class DummyFeedback : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [Header("References")]
        [SerializeField] private HealthComponent healthComponent;
        [SerializeField] private Renderer targetRenderer;

        [Header("Feedback Settings")]
        [SerializeField] private Color hitFlashColor = new Color(1f, 0.2f, 0.2f, 1f);
        [SerializeField] private float hitFlashDuration = 0.1f;
        [SerializeField] private float resetDelayOnDeath = 3f;

        private MaterialPropertyBlock _propertyBlock;
        private float _lastHealth;
        private Coroutine _flashCoroutine;
        private Coroutine _resetCoroutine;

        private void Awake()
        {
            if (healthComponent == null)
            {
                healthComponent = GetComponent<HealthComponent>();
            }

            if (targetRenderer == null)
            {
                targetRenderer = GetComponentInChildren<Renderer>();
            }

            _propertyBlock = new MaterialPropertyBlock();
            _lastHealth = healthComponent != null ? healthComponent.MaxHealth : 100f;
        }

        private void OnEnable()
        {
            if (healthComponent != null)
            {
                healthComponent.OnHealthChanged += HandleHealthChanged;
                healthComponent.OnDeath += HandleDeath;
            }
        }

        private void OnDisable()
        {
            if (healthComponent != null)
            {
                healthComponent.OnHealthChanged -= HandleHealthChanged;
                healthComponent.OnDeath -= HandleDeath;
            }
        }

        private void HandleHealthChanged(float current, float max)
        {
            bool tookDamage = current < _lastHealth;
            _lastHealth = current;

            if (tookDamage)
            {
                if (_flashCoroutine != null)
                {
                    StopCoroutine(_flashCoroutine);
                }

                _flashCoroutine = StartCoroutine(FlashRoutine());
            }
        }

        private void HandleDeath()
        {
            if (_resetCoroutine != null)
            {
                StopCoroutine(_resetCoroutine);
            }

            _resetCoroutine = StartCoroutine(ResetHealthRoutine());
        }

        private IEnumerator FlashRoutine()
        {
            if (targetRenderer == null)
            {
                yield break;
            }

            targetRenderer.GetPropertyBlock(_propertyBlock);
            _propertyBlock.SetColor(BaseColorId, hitFlashColor);
            _propertyBlock.SetColor(EmissionColorId, hitFlashColor * 1.5f);
            targetRenderer.SetPropertyBlock(_propertyBlock);

            yield return new WaitForSeconds(hitFlashDuration);

            _propertyBlock.Clear();
            targetRenderer.SetPropertyBlock(_propertyBlock);
            _flashCoroutine = null;
        }

        private IEnumerator ResetHealthRoutine()
        {
            yield return new WaitForSeconds(resetDelayOnDeath);

            if (healthComponent != null)
            {
                healthComponent.ResetHealth();
            }

            _resetCoroutine = null;
        }
    }
}
