using UnityEngine;

namespace MagicWorld.Magic.Curated.Infrastructure
{
    /// <summary>
    /// Animação procedural leve em runtime para formas 3D de magias PvP:
    /// rotação violenta de tornados/vórtices, entrada explosiva (pop-in), pulsação energética e balanço.
    /// </summary>
    public sealed class SpellVisualAnimator : MonoBehaviour
    {
        public Vector3 spinSpeedDeg = Vector3.zero;
        public float spawnPopDuration = 0.18f;
        public float pulseAmplitude = 0f;
        public float pulseSpeed = 4.5f;
        public float swayAmplitude = 0f;
        public float swaySpeed = 2.4f;

        private Vector3 _baseScale;
        private Vector3 _baseLocalPos;
        private float _age;
        private bool _captured;

        private void OnEnable()
        {
            if (!_captured)
            {
                _baseScale = transform.localScale;
                _baseLocalPos = transform.localPosition;
                _captured = true;
            }
            _age = 0f;
            if (spawnPopDuration > 0.01f)
                transform.localScale = _baseScale * 0.12f;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _age += dt;

            if (spinSpeedDeg.sqrMagnitude > 0.001f)
                transform.Rotate(spinSpeedDeg * dt, Space.Self);

            float popFactor = 1f;
            if (spawnPopDuration > 0.01f && _age < spawnPopDuration)
            {
                float t = Mathf.Clamp01(_age / spawnPopDuration);
                // Curva com leve overshoot para entrada espalhafatosa
                popFactor = t < 0.72f
                    ? Mathf.Lerp(0.12f, 1.14f, t / 0.72f)
                    : Mathf.Lerp(1.14f, 1.0f, (t - 0.72f) / 0.28f);
            }

            float pulse = pulseAmplitude > 0.0001f
                ? 1f + Mathf.Sin(_age * pulseSpeed) * pulseAmplitude
                : 1f;

            transform.localScale = _baseScale * (popFactor * pulse);

            if (swayAmplitude > 0.0001f)
            {
                float sx = Mathf.Sin(_age * swaySpeed) * swayAmplitude;
                float sz = Mathf.Cos(_age * swaySpeed * 0.83f) * swayAmplitude;
                transform.localPosition = _baseLocalPos + new Vector3(sx, 0f, sz);
            }
        }
    }
}
