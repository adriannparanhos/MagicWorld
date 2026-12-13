using TMPro;
using UnityEngine;

namespace MagicWorld.UI
{
    [RequireComponent(typeof(TextMeshPro))]
    public sealed class FloatingDamageView : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private TextMeshPro textMesh;

        [Header("Animation")]
        [SerializeField] private float lifetime = 0.9f;
        [SerializeField] private float riseSpeed = 1.4f;
        [SerializeField] private float horizontalSpread = 0.45f;

        private Vector3 _moveVelocity;
        private Color _baseColor;
        private float _elapsed;

        private void Awake()
        {
            if (textMesh == null)
            {
                textMesh = GetComponent<TextMeshPro>();
            }
        }

        public void Initialize(float damageAmount, Color color)
        {
            _baseColor = color;
            _elapsed = 0f;

            if (textMesh != null)
            {
                textMesh.text = Mathf.RoundToInt(damageAmount).ToString();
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

            transform.position += _moveVelocity * dt;
            _moveVelocity.y = Mathf.Lerp(_moveVelocity.y, 0.25f, dt * 2.5f);

            if (textMesh != null)
            {
                float alpha = 1f - Mathf.Clamp01(_elapsed / Mathf.Max(0.05f, lifetime));
                Color c = _baseColor;
                c.a = alpha;
                textMesh.color = c;
            }

            if (_elapsed >= lifetime)
            {
                Destroy(gameObject);
            }
        }
    }
}
