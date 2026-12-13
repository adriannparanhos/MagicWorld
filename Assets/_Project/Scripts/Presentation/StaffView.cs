using MagicWorld.ArcaneCircuit;
using MagicWorld.Core;
using MagicWorld.MagicCircle;
using MagicWorld.Voice;
using MagicWorld.WitchHatMagic;
using UnityEngine;

namespace MagicWorld.Presentation
{
    public sealed class StaffView : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private MonoBehaviour spellAuthoritySource;
        [SerializeField] private VoiceSpellRecorder voiceRecorder;

        [Header("Cast Recoil")]
        [SerializeField] private Vector3 recoilOffset = new Vector3(0f, -0.04f, -0.14f);
        [SerializeField] private Vector3 recoilRotationEuler = new Vector3(-12f, 0f, 3f);
        [SerializeField] private float recoilRecoverySpeed = 10f;

        [Header("Idle Sway & Charge Vibration")]
        [SerializeField] private float swayAmplitude = 0.008f;
        [SerializeField] private float swayFrequency = 1.8f;
        [SerializeField] private float chargeVibrationAmplitude = 0.012f;

        private ISpellCastAuthority _spellAuthority;
        private Vector3 _baseLocalPosition;
        private Quaternion _baseLocalRotation;
        private Vector3 _currentRecoilPos;
        private Vector3 _currentRecoilRot;
        private bool _isCharging;

        private void Awake()
        {
            _baseLocalPosition = transform.localPosition;
            _baseLocalRotation = transform.localRotation;
            _spellAuthority = spellAuthoritySource as ISpellCastAuthority ?? GetComponentInParent<ISpellCastAuthority>();
            if (voiceRecorder == null) voiceRecorder = GetComponentInParent<VoiceSpellRecorder>();
        }

        private void OnEnable()
        {
            if (_spellAuthority != null) _spellAuthority.OnSpellCastApproved += HandleSpellCastApproved;
            if (voiceRecorder != null)
            {
                voiceRecorder.OnRecordingStarted += HandleChargingStart;
                voiceRecorder.OnAtelierGraphCast += HandleChargingEndGraph;
                voiceRecorder.OnMagicCircleCast += HandleChargingEndCircle;
                voiceRecorder.OnCircuitSpellCast += HandleChargingEndCast;
                voiceRecorder.OnSpellFailed += HandleChargingEndFailed;
            }
        }

        private void OnDisable()
        {
            if (_spellAuthority != null) _spellAuthority.OnSpellCastApproved -= HandleSpellCastApproved;
            if (voiceRecorder != null)
            {
                voiceRecorder.OnRecordingStarted -= HandleChargingStart;
                voiceRecorder.OnAtelierGraphCast -= HandleChargingEndGraph;
                voiceRecorder.OnMagicCircleCast -= HandleChargingEndCircle;
                voiceRecorder.OnCircuitSpellCast -= HandleChargingEndCast;
                voiceRecorder.OnSpellFailed -= HandleChargingEndFailed;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _currentRecoilPos = Vector3.Lerp(_currentRecoilPos, Vector3.zero, recoilRecoverySpeed * dt);
            _currentRecoilRot = Vector3.Lerp(_currentRecoilRot, Vector3.zero, recoilRecoverySpeed * dt);

            float swayY = Mathf.Sin(Time.time * swayFrequency) * swayAmplitude;
            float swayX = Mathf.Cos(Time.time * swayFrequency * 0.5f) * swayAmplitude * 0.5f;
            Vector3 swayOffset = new Vector3(swayX, swayY, 0f);

            Vector3 chargeOffset = Vector3.zero;
            if (_isCharging)
            {
                chargeOffset = new Vector3(
                    Mathf.Sin(Time.time * 48f) * chargeVibrationAmplitude,
                    Mathf.Cos(Time.time * 54f) * chargeVibrationAmplitude + 0.03f,
                    0f);
            }

            transform.localPosition = _baseLocalPosition + swayOffset + chargeOffset + _currentRecoilPos;
            transform.localRotation = _baseLocalRotation * Quaternion.Euler(_currentRecoilRot);
        }

        private void HandleSpellCastApproved(int slotIndex, Vector3 origin, Vector3 direction)
        {
            float intensity = slotIndex == 1 ? 0.65f : 1.1f;
            _currentRecoilPos = recoilOffset * intensity;
            _currentRecoilRot = recoilRotationEuler * intensity;
        }

        private void HandleChargingStart() => _isCharging = true;
        private void HandleChargingEndGraph(CompiledSpellGraph _, bool __) => _isCharging = false;
        private void HandleChargingEndCircle(CompiledCircleSpell _) => _isCharging = false;
        private void HandleChargingEndCast(ArcaneCircuitBlueprint _) => _isCharging = false;
        private void HandleChargingEndFailed(string _) => _isCharging = false;
    }
}
