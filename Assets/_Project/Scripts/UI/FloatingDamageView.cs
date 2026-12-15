using MagicWorld.Presentation;
using TMPro;
using UnityEngine;

namespace MagicWorld.UI
{
    /// <summary>
    /// Texto de dano flutuante 3D (Billboard) colorido automaticamente conforme o elemento/fusão do dano recebido.
    /// </summary>
    [RequireComponent(typeof(TextMeshPro))]
    public sealed class FloatingDamageView : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private TextMeshPro textMesh;

        [Header("Animation")]
        [SerializeField] private float lifetime = 0.95f;
        [SerializeField] private float riseSpeed = 1.65f;
        [SerializeField] private float horizontalSpread = 0.55f;

        private Vector3 _moveVelocity;
        private Color _baseColor;
        private float _elapsed;
        private Vector3 _baseScale = Vector3.one;

        public static FloatingDamageView Spawn(float damageAmount, Vector3 worldPos, string sourceName = null)
        {
            if (damageAmount <= 0.4f) return null;

            GameObject go = new GameObject("FloatingDamageText");
            go.transform.position = worldPos + new Vector3(Random.Range(-0.28f, 0.28f), Random.Range(0.25f, 0.65f), Random.Range(-0.28f, 0.28f));

            TextMeshPro tmp = go.AddComponent<TextMeshPro>();
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.fontSize = damageAmount >= 30f ? 6.8f : (damageAmount >= 15f ? 5.6f : 4.6f);
            tmp.fontStyle = FontStyles.Bold;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.sortingOrder = 95;

            if (go.GetComponent<Billboard>() == null)
                go.AddComponent<Billboard>();

            FloatingDamageView view = go.AddComponent<FloatingDamageView>();
            view.textMesh = tmp;
            view.Initialize(damageAmount, ResolveElementColor(sourceName));
            return view;
        }

        public static Color ResolveElementColor(string sourceName)
        {
            if (string.IsNullOrEmpty(sourceName))
                return new Color(1f, 0.95f, 0.80f, 1f);

            string s = sourceName.ToLowerInvariant();
            if (s.Contains("vulcan") || s.Contains("molten") || s.Contains("magma"))
                return new Color(1.0f, 0.22f, 0.05f, 1f);
            if (s.Contains("ignis") || s.Contains("inferna") || s.Contains("burn") || s.Contains("stella") || s.Contains("fire"))
                return new Color(1.0f, 0.48f, 0.10f, 1f);
            if (s.Contains("glacies") || s.Contains("ice") || s.Contains("frozen"))
                return new Color(0.42f, 0.94f, 1.0f, 1f);
            if (s.Contains("aqua") || s.Contains("abyssus") || s.Contains("water") || s.Contains("nebula"))
                return new Color(0.20f, 0.72f, 1.0f, 1f);
            if (s.Contains("fulgur") || s.Contains("shock") || s.Contains("solis") || s.Contains("lux") || s.Contains("quasar") || s.Contains("prisma"))
                return new Color(1.0f, 0.94f, 0.28f, 1f);
            if (s.Contains("ventus") || s.Contains("vortex") || s.Contains("venenum"))
                return new Color(0.36f, 0.98f, 0.58f, 1f);
            if (s.Contains("terra") || s.Contains("seismos") || s.Contains("arena") || s.Contains("lutum"))
                return new Color(0.86f, 0.64f, 0.34f, 1f);
            if (s.Contains("umbra") || s.Contains("nihil") || s.Contains("cineris") || s.Contains("eclipsa") || s.Contains("obside"))
                return new Color(0.76f, 0.32f, 1.0f, 1f);
            if (s.Contains("gravis") || s.Contains("vacuus"))
                return new Color(0.64f, 0.44f, 1.0f, 1f);
            if (s.Contains("crysta"))
                return new Color(0.55f, 0.98f, 0.92f, 1f);

            return new Color(1f, 0.95f, 0.80f, 1f);
        }

        private void Awake()
        {
            if (textMesh == null)
                textMesh = GetComponent<TextMeshPro>();
        }

        public void Initialize(float damageAmount, Color color)
        {
            _baseColor = color;
            _elapsed = 0f;
            _baseScale = Vector3.one * (damageAmount >= 30f ? 1.25f : 1.0f);

            if (textMesh != null)
            {
                textMesh.text = $"-{Mathf.Max(1, Mathf.RoundToInt(damageAmount))}";
                textMesh.color = _baseColor;
            }

            float randomX = Random.Range(-horizontalSpread, horizontalSpread);
            float randomZ = Random.Range(-horizontalSpread * 0.5f, horizontalSpread * 0.5f);
            _moveVelocity = new Vector3(randomX, riseSpeed, randomZ);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _elapsed += dt;
            float norm = Mathf.Clamp01(_elapsed / Mathf.Max(0.05f, lifetime));

            transform.position += _moveVelocity * dt;
            _moveVelocity.y = Mathf.Lerp(_moveVelocity.y, 0.20f, dt * 2.5f);

            float pop = norm < 0.15f ? Mathf.Lerp(0.6f, 1.2f, norm / 0.15f) : Mathf.Lerp(1.2f, 0.95f, (norm - 0.15f) / 0.85f);
            transform.localScale = _baseScale * pop;

            if (textMesh != null)
            {
                Color c = _baseColor;
                c.a = 1f - (norm * norm);
                textMesh.color = c;
            }

            if (_elapsed >= lifetime)
            {
                Destroy(gameObject);
            }
        }
    }
}
