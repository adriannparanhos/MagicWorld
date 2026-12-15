using MagicWorld.Core;
using UnityEngine;

namespace MagicWorld.Presentation
{
    /// <summary>
    /// Animação procedural leve para o personagem humanoide em blocos:
    /// balança braços e pernas conforme a velocidade de movimento, ergue o braço do cajado ao conjurar
    /// e oculta a cabeça em primeira pessoa para a câmera local não clipar.
    /// </summary>
    public sealed class BlockyCharacterAnimator : MonoBehaviour
    {
        [Header("Articulated Pivots")]
        [SerializeField] private Transform headPivot;
        [SerializeField] private Transform leftArmPivot;
        [SerializeField] private Transform rightArmPivot;
        [SerializeField] private Transform leftLegPivot;
        [SerializeField] private Transform rightLegPivot;

        [Header("Options")]
        [SerializeField] private bool hideHeadForFirstPerson;
        [SerializeField] private float swingSpeed = 10f;
        [SerializeField] private float maxSwingAngle = 38f;
        [SerializeField] private float castRaiseDuration = 0.35f;

        private ISpellCastAuthority _authority;
        private Vector3 _lastPosition;
        private float _walkCycle;
        private float _castTimer;
        private float _grandCastTimer;
        private float _grandCastDuration;
        private bool _holdingGrimoire;

        public Transform LeftArmPivot => leftArmPivot;
        public Transform RightArmPivot => rightArmPivot;

        public void SetHoldingGrimoire(bool holding) => _holdingGrimoire = holding;

        public void SetFirstPersonHeadHidden(bool hidden)
        {
            hideHeadForFirstPerson = hidden;
            ApplyHeadVisibility();
        }

        public void ConfigurePivots(
            Transform head,
            Transform leftArm,
            Transform rightArm,
            Transform leftLeg,
            Transform rightLeg,
            bool hideHeadFps)
        {
            headPivot = head;
            leftArmPivot = leftArm;
            rightArmPivot = rightArm;
            leftLegPivot = leftLeg;
            rightLegPivot = rightLeg;
            hideHeadForFirstPerson = hideHeadFps;
            ApplyHeadVisibility();
        }

        private void Awake()
        {
            _authority = GetComponentInParent<ISpellCastAuthority>();
            _lastPosition = transform.position;
            ApplyHeadVisibility();
        }

        private void OnEnable()
        {
            if (_authority != null) _authority.OnSpellCastApproved += HandleSpellCast;
        }

        private void OnDisable()
        {
            if (_authority != null) _authority.OnSpellCastApproved -= HandleSpellCast;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0.0001f) return;

            Vector3 delta = transform.position - _lastPosition;
            _lastPosition = transform.position;
            delta.y = 0f;
            float speed = delta.magnitude / dt;

            float moveFactor = Mathf.Clamp01(speed / 6.5f);
            if (moveFactor > 0.05f)
                _walkCycle += dt * swingSpeed * Mathf.Lerp(0.6f, 1.25f, moveFactor);
            else
                _walkCycle = Mathf.Lerp(_walkCycle, 0f, dt * 6f);

            float swing = Mathf.Sin(_walkCycle) * maxSwingAngle * moveFactor;

            if (leftLegPivot != null) leftLegPivot.localRotation = Quaternion.Euler(swing, 0f, 0f);
            if (rightLegPivot != null) rightLegPivot.localRotation = Quaternion.Euler(-swing, 0f, 0f);
            if (leftArmPivot != null)
            {
                Quaternion targetLeft = _holdingGrimoire
                    ? Quaternion.Euler(-62f, 16f, -10f)
                    : Quaternion.Euler(-swing * 0.85f, 0f, 0f);
                leftArmPivot.localRotation = Quaternion.Slerp(leftArmPivot.localRotation, targetLeft, dt * 12f);
            }

            if (_grandCastTimer > 0f)
            {
                // Animação épica de conjuração de 3º círculo: ergue ambos os braços + cajado para o alto vibrando energia!
                _grandCastTimer = Mathf.Max(0f, _grandCastTimer - dt);
                float p = 1f - (_grandCastTimer / Mathf.Max(0.1f, _grandCastDuration));
                float vib = Mathf.Sin(Time.time * 42f) * (3.5f * p);
                float raise = Mathf.Lerp(-40f, -148f, Mathf.Clamp01(p * 1.4f));
                if (rightArmPivot != null) rightArmPivot.localRotation = Quaternion.Euler(raise + vib, 0f, -14f);
                if (leftArmPivot != null) leftArmPivot.localRotation = Quaternion.Euler(raise - vib, 0f, 14f);
            }
            else if (_castTimer > 0f)
            {
                _castTimer = Mathf.Max(0f, _castTimer - dt);
                float p = 1f - (_castTimer / Mathf.Max(0.05f, castRaiseDuration));
                float raiseAngle;
                if (p < 0.28f)
                {
                    // Fase 1: leve recuo para trás
                    raiseAngle = Mathf.Lerp(0f, 22f, p / 0.28f);
                }
                else
                {
                    // Fase 2: avanço/impulso firme para frente erguendo o braço + cajado juntos
                    float k = Mathf.Sin(((p - 0.28f) / 0.72f) * Mathf.PI);
                    raiseAngle = Mathf.Lerp(0f, -92f, k);
                }
                if (rightArmPivot != null) rightArmPivot.localRotation = Quaternion.Euler(raiseAngle, 0f, 0f);
            }
            else if (rightArmPivot != null)
            {
                rightArmPivot.localRotation = Quaternion.Euler(swing * 0.85f, 0f, 0f);
            }
        }

        public void TriggerGrandCastAnimation(float duration = 2.0f)
        {
            _grandCastDuration = Mathf.Max(0.5f, duration);
            _grandCastTimer = _grandCastDuration;
            if (rightArmPivot != null)
            {
                BlockyStaffCrystalSpinner spinner = rightArmPivot.GetComponentInChildren<BlockyStaffCrystalSpinner>(true);
                spinner?.TriggerCastPulse();
            }
        }

        public void TriggerCastAnimation()
        {
            _castTimer = castRaiseDuration;
            if (rightArmPivot != null)
            {
                BlockyStaffCrystalSpinner spinner = rightArmPivot.GetComponentInChildren<BlockyStaffCrystalSpinner>(true);
                spinner?.TriggerCastPulse();
            }
        }

        private void HandleSpellCast(int slotIndex, Vector3 origin, Vector3 direction)
        {
            TriggerCastAnimation();
        }

        private void ApplyHeadVisibility()
        {
            if (headPivot == null) return;
            Renderer[] rends = headPivot.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++)
                rends[i].enabled = !hideHeadForFirstPerson;
        }
    }
}
