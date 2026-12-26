using MagicWorld.VoxelWorld;
using UnityEngine;

namespace MagicWorld.Presentation
{
    public sealed class BlockyStaffCrystalSpinner : MonoBehaviour
    {
        [SerializeField] private float rotateSpeed = 55f;
        [SerializeField] private float bobSpeed = 2.6f;
        [SerializeField] private float bobAmplitude = 0.022f;
        [SerializeField] private Light staffLight;
        [SerializeField] private float baseLightIntensity = 0.85f;

        private Vector3 _baseLocalPos;
        private Vector3 _baseLocalScale = Vector3.one;
        private float _pulseTimer;

        public void SetLight(Light l) => staffLight = l;

        public void TriggerCastPulse()
        {
            _pulseTimer = 0.28f;
        }

        private void Awake()
        {
            _baseLocalPos = transform.localPosition;
            _baseLocalScale = transform.localScale;
        }

        private void Update()
        {
            float pulseBoost = 0f;
            if (_pulseTimer > 0f)
            {
                _pulseTimer = Mathf.Max(0f, _pulseTimer - Time.deltaTime);
                pulseBoost = Mathf.Sin((_pulseTimer / 0.28f) * Mathf.PI);
            }

            float spinMult = 1f + pulseBoost * 4.5f;
            transform.Rotate(new Vector3(22f, rotateSpeed * spinMult, 14f) * Time.deltaTime, Space.Self);
            transform.localPosition = _baseLocalPos + new Vector3(0f, Mathf.Sin(Time.time * bobSpeed) * bobAmplitude, 0f);
            transform.localScale = _baseLocalScale * (1f + pulseBoost * 0.42f);

            if (staffLight != null)
            {
                float nf = DayNightCycleController.Instance != null ? DayNightCycleController.Instance.NightFactor : 0f;
                staffLight.intensity = baseLightIntensity * Mathf.Lerp(1.0f, 1.45f, nf) * (1f + pulseBoost * 0.65f);
            }
        }
    }
}
