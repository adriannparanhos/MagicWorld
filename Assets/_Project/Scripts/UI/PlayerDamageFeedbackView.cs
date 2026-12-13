using System.Collections;
using MagicWorld.Core;
using UnityEngine;
using UnityEngine.UI;

namespace MagicWorld.UI
{
    public sealed class PlayerDamageFeedbackView : MonoBehaviour
    {
        [Header("Data Source")]
        [SerializeField] private MonoBehaviour playerHealthSource;

        [Header("Screen Flash")]
        [SerializeField] private Image damageScreenFlash;
        [SerializeField] private float flashMaxAlpha = 0.35f;
        [SerializeField] private float flashFadeDuration = 0.25f;

        [Header("Floating Screen Damage")]
        [SerializeField] private RectTransform floatingDamageContainer;
        [SerializeField] private Font textFont;
        [SerializeField] private Color damageTextColor = new Color(1f, 0.22f, 0.22f, 1f);
        [SerializeField] private float textLifetime = 0.8f;
        [SerializeField] private float textRisePixels = 75f;

        private IHealthProvider _healthProvider;
        private float _flashAlpha;

        private void Awake()
        {
            _healthProvider = playerHealthSource as IHealthProvider;
            if (textFont == null)
            {
                textFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }

            SetFlashAlpha(0f);
        }

        public void RebindHealthProvider(IHealthProvider newProvider)
        {
            if (_healthProvider != null)
                _healthProvider.OnDamaged -= HandlePlayerDamaged;

            _healthProvider = newProvider;
            _flashAlpha = 0f;
            SetFlashAlpha(0f);

            if (_healthProvider != null && isActiveAndEnabled)
                _healthProvider.OnDamaged += HandlePlayerDamaged;
        }

        private void OnEnable()
        {
            if (_healthProvider != null)
            {
                _healthProvider.OnDamaged += HandlePlayerDamaged;
            }
        }

        private void OnDisable()
        {
            if (_healthProvider != null)
            {
                _healthProvider.OnDamaged -= HandlePlayerDamaged;
            }
        }

        private void Update()
        {
            if (_flashAlpha <= 0f)
            {
                return;
            }

            float fadeRate = flashMaxAlpha / Mathf.Max(0.05f, flashFadeDuration);
            _flashAlpha = Mathf.Max(0f, _flashAlpha - fadeRate * Time.deltaTime);
            SetFlashAlpha(_flashAlpha);
        }

        private void HandlePlayerDamaged(DamageContext context)
        {
            if (context.Amount <= 0f)
            {
                return;
            }

            _flashAlpha = flashMaxAlpha;
            SetFlashAlpha(_flashAlpha);

            if (floatingDamageContainer != null)
            {
                SpawnScreenDamageText(context.Amount);
            }
        }

        private void SpawnScreenDamageText(float amount)
        {
            GameObject go = new GameObject("IncomingDamageText", typeof(RectTransform));
            go.transform.SetParent(floatingDamageContainer, false);

            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(120f, 44f);
            rect.anchoredPosition = new Vector2(Random.Range(-45f, 45f), Random.Range(-55f, -25f));

            Text txt = go.AddComponent<Text>();
            txt.font = textFont;
            txt.fontSize = 30;
            txt.fontStyle = FontStyle.Bold;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = damageTextColor;
            txt.text = $"-{Mathf.RoundToInt(amount)}";
            txt.raycastTarget = false;

            StartCoroutine(AnimateScreenText(rect, txt));
        }

        private IEnumerator AnimateScreenText(RectTransform rect, Text txt)
        {
            float elapsed = 0f;
            Vector2 startPos = rect.anchoredPosition;
            Color baseCol = txt.color;

            while (elapsed < textLifetime && rect != null && txt != null)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, textLifetime));

                rect.anchoredPosition = startPos + Vector2.up * (textRisePixels * t);
                Color c = baseCol;
                c.a = 1f - t;
                txt.color = c;

                yield return null;
            }

            if (rect != null)
            {
                Destroy(rect.gameObject);
            }
        }

        private void SetFlashAlpha(float alpha)
        {
            if (damageScreenFlash == null)
            {
                return;
            }

            Color c = damageScreenFlash.color;
            c.a = alpha;
            damageScreenFlash.color = c;
        }
    }
}
