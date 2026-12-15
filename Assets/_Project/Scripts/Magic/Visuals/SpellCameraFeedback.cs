using MagicWorld.Core;
using MagicWorld.Magic.Core;
using MagicWorld.Networking;
using UnityEngine;

namespace MagicWorld.Magic.Visuals
{
    /// <summary>
    /// Feedback de Câmera e Cajado (Game Feel Anime) anexado EXCLUSIVAMENTE à câmera do jogador local (HasInputAuthority):
    /// - Camera Shake suave e direcional (mais forte em Fragor, Penta e fusões 2-3 círculos; tremor contínuo em Flux)
    /// - FOV Kick (+4° a +6° com retorno elástico Lerp em feixes Flux e explosões Fragor)
    /// - Recuo e vibração sutil do cajado em 1ª pessoa durante disparos e canalização Flux
    /// </summary>
    public sealed class SpellCameraFeedback : MonoBehaviour
    {
        public static SpellCameraFeedback LocalInstance { get; private set; }

        private Camera _cam;
        private Transform _staffTarget;
        private Vector3 _baseCamLocalPos;
        private Vector3 _baseStaffLocalPos;
        private bool _hasBaseCamPos;
        private bool _hasBaseStaffPos;
        private float _baseFov = 60f;

        private float _shakeIntensity;
        private float _shakeDecay = 4.5f;
        private float _channelUntilTime;
        private float _channelIntensity;
        private float _fovKickCurrent;
        private float _staffRecoilZ;

        /// <summary>
        /// Quando true (ex: MageCameraController ativo), SpellCameraFeedback NÃO sobrescreve _cam.transform.localPosition;
        /// expõe apenas CurrentShakeOffset para ser somado sobre a posição da câmera (1ª ou 3ª pessoa).
        /// </summary>
        public bool ExternalPositionDriver { get; set; }
        public Vector3 CurrentShakeOffset { get; private set; }

        public void Initialize(Camera cam, Transform firstPersonStaff = null)
        {
            _cam = cam != null ? cam : GetComponent<Camera>();
            if (_cam != null)
            {
                _baseFov = _cam.fieldOfView;
                _baseCamLocalPos = _cam.transform.localPosition;
                _hasBaseCamPos = true;
            }
            BindStaff(firstPersonStaff);
            LocalInstance = this;
        }

        public void BindStaff(Transform firstPersonStaff)
        {
            _staffTarget = firstPersonStaff;
            if (_staffTarget != null)
            {
                _baseStaffLocalPos = _staffTarget.localPosition;
                _hasBaseStaffPos = true;
            }
        }

        private void OnDestroy()
        {
            if (LocalInstance == this) LocalInstance = null;
        }

        public static void NotifySpellCast(CombatantIdentity owner, SpellBlueprint bp, MagicCircleData circle, ResolvedElementProfile prof)
        {
            if (LocalInstance == null || !IsLocalOwner(owner)) return;

            bool isHeavy = circle.effectMode == SpellEffectMode.Fragor || circle.shape == InvocationShape.Penta;
            bool isFlux = circle.effectMode == SpellEffectMode.Flux;
            int circles = bp != null ? Mathf.Max(1, bp.circles.Count) : 1;
            float powerMult = 1.0f + (circles - 1) * 0.22f + (prof != null && prof.IsFusion ? 0.25f : 0f);

            float shake = isHeavy ? 0.14f : (isFlux ? 0.085f : 0.06f);
            float fovKick = isHeavy ? 5.6f : (isFlux ? 4.4f : 2.2f);
            float recoil = isHeavy ? 0.14f : (isFlux ? 0.09f : 0.07f);

            LocalInstance.TriggerKick(shake * powerMult, Mathf.Clamp(fovKick * powerMult, 1.5f, 6.5f), recoil);
        }

        public static void NotifyFluxChannel(CombatantIdentity owner, float duration, bool isFusion)
        {
            if (LocalInstance == null || !IsLocalOwner(owner)) return;
            LocalInstance._channelUntilTime = Mathf.Max(LocalInstance._channelUntilTime, Time.time + duration);
            LocalInstance._channelIntensity = isFusion ? 0.042f : 0.028f;
            // Punch forte no instante t = 0 (+5° a +6° FOV Kick + tranco inicial de shake e recuo)
            LocalInstance.TriggerKick(isFusion ? 0.17f : 0.13f, isFusion ? 6.0f : 5.2f, isFusion ? 0.14f : 0.11f);
        }

        public static void NotifyFluxClimax(CombatantIdentity owner, bool isFusion)
        {
            if (LocalInstance == null || !IsLocalOwner(owner)) return;
            // Último tranco leve na descarga final do Flux
            LocalInstance.TriggerKick(isFusion ? 0.11f : 0.08f, isFusion ? 3.2f : 2.4f, 0.08f);
        }

        public void TriggerKick(float shake, float fovKickDegrees, float staffRecoil)
        {
            _shakeIntensity = Mathf.Clamp(Mathf.Max(_shakeIntensity, shake), 0f, 0.26f);
            _fovKickCurrent = Mathf.Clamp(Mathf.Max(_fovKickCurrent, fovKickDegrees), 0f, 6.5f);
            _staffRecoilZ = Mathf.Clamp(Mathf.Max(_staffRecoilZ, staffRecoil), 0f, 0.18f);
        }

        private static bool IsLocalOwner(CombatantIdentity owner)
        {
            if (owner == null) return false;
            NetworkMagePlayer local = NetworkMagePlayer.LocalPlayer;
            if (local == null) return false;
            return owner.gameObject == local.gameObject;
        }

        private void LateUpdate()
        {
            if (_cam == null) return;
            float dt = Time.deltaTime;
            bool channeling = Time.time < _channelUntilTime;

            // 1. Camera Shake (impulso + tremor contínuo sutil em Flux)
            float activeShake = _shakeIntensity + (channeling ? _channelIntensity : 0f);
            if (activeShake > 0.0005f)
            {
                float nx = (Mathf.PerlinNoise(Time.time * 38f, 1.3f) - 0.5f) * 2f;
                float ny = (Mathf.PerlinNoise(2.7f, Time.time * 38f) - 0.5f) * 2f;
                CurrentShakeOffset = new Vector3(nx * activeShake, ny * activeShake, -activeShake * 0.45f);
            }
            else
            {
                CurrentShakeOffset = Vector3.Lerp(CurrentShakeOffset, Vector3.zero, dt * 16f);
            }

            if (_hasBaseCamPos && !ExternalPositionDriver)
            {
                _cam.transform.localPosition = _baseCamLocalPos + CurrentShakeOffset;
            }
            _shakeIntensity = Mathf.MoveTowards(_shakeIntensity, 0f, dt * _shakeDecay * 0.12f);

            // 2. FOV Kick elástico (+4°..+6° retornando suavemente)
            float targetFov = _baseFov + _fovKickCurrent;
            _cam.fieldOfView = Mathf.Lerp(_cam.fieldOfView, targetFov, dt * 14f);
            float fovDecayRate = channeling ? 2.2f : 8.5f;
            _fovKickCurrent = Mathf.Lerp(_fovKickCurrent, channeling ? 3.2f : 0f, dt * fovDecayRate);

            // 3. Recuo e vibração do cajado em 1ª pessoa
            if (_staffTarget != null && _hasBaseStaffPos)
            {
                Vector3 vib = channeling
                    ? new Vector3(Mathf.Sin(Time.time * 62f) * 0.008f, Mathf.Cos(Time.time * 54f) * 0.008f, -0.035f)
                    : Vector3.zero;
                Vector3 targetStaffPos = _baseStaffLocalPos + new Vector3(0f, 0f, -_staffRecoilZ) + vib;
                _staffTarget.localPosition = Vector3.Lerp(_staffTarget.localPosition, targetStaffPos, dt * 18f);
            }
            _staffRecoilZ = Mathf.MoveTowards(_staffRecoilZ, 0f, dt * 0.75f);
        }
    }
}
