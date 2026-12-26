using MagicWorld.Core;
using MagicWorld.Networking;
using UnityEngine;

namespace MagicWorld.Presentation
{
    /// <summary>
    /// Animador procedural elegante para o Avatar Humanoid estilizado (e fallback legado):
    /// - Converte a A-pose de bind do FBX numa postura natural de combate arcano (braços relaxados segurando o cajado).
    /// - Respiração suave no torso/peito, ciclo fluido de corrida com dobra de joelhos,
    ///   postura aerodinâmica de voo Mach 1 / Mach 2, postura de Grimório na mão esquerda,
    ///   impulso do cajado ao conjurar e pose épica de 3º Círculo (braços erguidos).
    /// </summary>
    public sealed class BlockyCharacterAnimator : MonoBehaviour
    {
        [Header("Articulated Pivots / Humanoid Bones")]
        [SerializeField] private Transform headPivot;
        [SerializeField] private Transform leftArmPivot;
        [SerializeField] private Transform rightArmPivot;
        [SerializeField] private Transform leftLegPivot;
        [SerializeField] private Transform rightLegPivot;

        [Header("Extended Humanoid Rig Bones (SM_Mage_Female)")]
        [SerializeField] private bool isHumanoidRig;
        [SerializeField] private Transform hipsBone;
        [SerializeField] private Transform spineBone;
        [SerializeField] private Transform chestBone;
        [SerializeField] private Transform leftForearmBone;
        [SerializeField] private Transform rightForearmBone;
        [SerializeField] private Transform leftShinBone;
        [SerializeField] private Transform rightShinBone;
        [SerializeField] private Transform leftHandBone;
        [SerializeField] private Transform rightHandBone;

        [Header("Options")]
        [SerializeField] private bool hideHeadForFirstPerson;
        [SerializeField] private float swingSpeed = 10.5f;
        [SerializeField] private float maxSwingAngle = 36f;
        [SerializeField] private float castRaiseDuration = 0.36f;

        private ISpellCastAuthority _authority;
        private NetworkMagePlayer _ownerMage;
        private Animator _unityAnimator;
        private Transform _heldStaffTr;
        private Quaternion _baseStaffLocalRot = Quaternion.Euler(86f, 0f, -14f);
        private bool _hasBaseStaffRot;
        private static readonly int AnimSpeedHash = Animator.StringToHash("Speed");
        private static readonly int AnimIsGroundedHash = Animator.StringToHash("IsGrounded");
        private static readonly int AnimIsFlyingHash = Animator.StringToHash("IsFlying");
        private static readonly int AnimMachTierHash = Animator.StringToHash("MachTier");
        private static readonly int AnimCastHash = Animator.StringToHash("Cast");
        private static readonly int AnimCastStyleHash = Animator.StringToHash("CastStyle");
        private static readonly int AnimIsChannelingHash = Animator.StringToHash("IsChanneling");
        private static readonly int AnimGrandCastHash = Animator.StringToHash("GrandCast");
        private float _channelAnimTimer;
        private Vector3 _lastPosition;
        private Vector3 _baseHipsLocalPos;
        private Quaternion _baseSpineRot = Quaternion.identity;
        private Quaternion _baseChestRot = Quaternion.identity;
        private Quaternion _baseHeadRot = Quaternion.identity;
        private Quaternion _baseLeftArmRot = Quaternion.identity;
        [System.NonSerialized] private Quaternion _baseRightArmRot = Quaternion.identity;
        private Quaternion _baseLeftForearmRot = Quaternion.identity;
        private Quaternion _baseRightForearmRot = Quaternion.identity;
        private Quaternion _baseLeftLegRot = Quaternion.identity;
        private Quaternion _baseRightLegRot = Quaternion.identity;
        private Quaternion _baseLeftShinRot = Quaternion.identity;
        private Quaternion _baseRightShinRot = Quaternion.identity;
        private bool _capturedBindPose;

        private float _walkCycle;
        private float _castTimer;
        private float _grandCastTimer;
        private float _grandCastDuration;
        private bool _holdingGrimoire;

        public Transform LeftArmPivot => leftHandBone != null ? leftHandBone : leftArmPivot;
        public Transform RightArmPivot => rightHandBone != null ? rightHandBone : rightArmPivot;
        public bool IsHumanoidRig => isHumanoidRig;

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
            isHumanoidRig = false;
            headPivot = head;
            leftArmPivot = leftArm;
            rightArmPivot = rightArm;
            leftLegPivot = leftLeg;
            rightLegPivot = rightLeg;
            hideHeadForFirstPerson = hideHeadFps;
            CaptureBindPose();
            ApplyHeadVisibility();
        }

        public void ConfigureHumanoidRig(
            Transform hips,
            Transform spine,
            Transform chest,
            Transform head,
            Transform leftUpperArm,
            Transform leftLowerArm,
            Transform leftHand,
            Transform rightUpperArm,
            Transform rightLowerArm,
            Transform rightHand,
            Transform leftUpperLeg,
            Transform leftLowerLeg,
            Transform rightUpperLeg,
            Transform rightLowerLeg,
            bool hideHeadFps)
        {
            isHumanoidRig = true;
            hipsBone = hips;
            spineBone = spine;
            chestBone = chest;
            headPivot = head;
            leftArmPivot = leftUpperArm;
            leftForearmBone = leftLowerArm;
            leftHandBone = leftHand;
            rightArmPivot = rightUpperArm;
            rightForearmBone = rightLowerArm;
            rightHandBone = rightHand;
            leftLegPivot = leftUpperLeg;
            leftShinBone = leftLowerLeg;
            rightLegPivot = rightUpperLeg;
            rightShinBone = rightLowerLeg;
            hideHeadForFirstPerson = hideHeadFps;
            CaptureBindPose();
            ApplyHeadVisibility();
        }

        private void CaptureBindPose()
        {
            if (hipsBone != null) _baseHipsLocalPos = hipsBone.localPosition;
            if (spineBone != null) _baseSpineRot = spineBone.localRotation;
            if (chestBone != null) _baseChestRot = chestBone.localRotation;
            if (headPivot != null) _baseHeadRot = headPivot.localRotation;
            if (leftArmPivot != null) _baseLeftArmRot = leftArmPivot.localRotation;
            if (rightArmPivot != null) _baseRightArmRot = rightArmPivot.localRotation;
            if (leftForearmBone != null) _baseLeftForearmRot = leftForearmBone.localRotation;
            if (rightForearmBone != null) _baseRightForearmRot = rightForearmBone.localRotation;
            if (leftLegPivot != null) _baseLeftLegRot = leftLegPivot.localRotation;
            if (rightLegPivot != null) _baseRightLegRot = rightLegPivot.localRotation;
            if (leftShinBone != null) _baseLeftShinRot = leftShinBone.localRotation;
            if (rightShinBone != null) _baseRightShinRot = rightShinBone.localRotation;
            _capturedBindPose = true;
        }

        private void Awake()
        {
            _authority = GetComponentInParent<ISpellCastAuthority>();
            _ownerMage = GetComponentInParent<NetworkMagePlayer>();
            _unityAnimator = GetComponentInChildren<Animator>(true);
            _lastPosition = transform.position;
            if (!_capturedBindPose) CaptureBindPose();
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

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0.0001f) return;

            Vector3 delta = transform.position - _lastPosition;
            _lastPosition = transform.position;
            delta.y = 0f;
            float speed = delta.magnitude / dt;

            float moveFactor = Mathf.Clamp01(speed / 6.8f);
            bool isFlying = _ownerMage != null && (_ownerMage.IsManualFlying || _ownerMage.IsFlightActive);
            bool isGrounded = _ownerMage == null || _ownerMage.IsGroundedNet;
            int machTier = _ownerMage != null ? _ownerMage.FlightMachTier : 0;

            if (_unityAnimator == null)
                _unityAnimator = GetComponentInChildren<Animator>(true);

            // Se houver AnimatorController real (AC_Mage_Female com animações Mixamo Humanoid), dirige os estados suaves!
            if (_unityAnimator != null && _unityAnimator.enabled && _unityAnimator.runtimeAnimatorController != null)
            {
                if (_grandCastTimer > 0f) _grandCastTimer = Mathf.Max(0f, _grandCastTimer - dt);
                if (_castTimer > 0f) _castTimer = Mathf.Max(0f, _castTimer - dt);
                if (_channelAnimTimer > 0f) _channelAnimTimer = Mathf.Max(0f, _channelAnimTimer - dt);

                _unityAnimator.SetFloat(AnimSpeedHash, isFlying ? 0f : moveFactor, 0.10f, dt);
                _unityAnimator.SetBool(AnimIsGroundedHash, isFlying || isGrounded);
                _unityAnimator.SetBool(AnimIsFlyingHash, false);
                _unityAnimator.SetInteger(AnimMachTierHash, machTier);
                _unityAnimator.SetBool(AnimIsChannelingHash, _channelAnimTimer > 0.01f);
                _unityAnimator.SetBool(AnimGrandCastHash, _grandCastTimer > 0.01f);

                ApplySecondaryStaffAndCloakMotion(dt, moveFactor, isFlying, machTier);
                return;
            }

            if (!isFlying && moveFactor > 0.05f)
                _walkCycle += dt * swingSpeed * Mathf.Lerp(0.65f, 1.30f, moveFactor);
            else
                _walkCycle = Mathf.Lerp(_walkCycle, 0f, dt * 6f);

            if (isHumanoidRig)
                AnimateHumanoidRig(dt, moveFactor, isFlying);
            else
                AnimateLegacyBlocky(dt, moveFactor);
        }

        private void ApplySecondaryStaffAndCloakMotion(float dt, float moveFactor, bool isFlying, int machTier)
        {
            if (_heldStaffTr == null && rightHandBone != null)
            {
                _heldStaffTr = rightHandBone.Find("HeldBlockyStaff");
                if (_heldStaffTr != null && !_hasBaseStaffRot)
                {
                    _baseStaffLocalRot = _heldStaffTr.localRotation;
                    _hasBaseStaffRot = true;
                }
            }

            if (_heldStaffTr != null)
            {
                float t = Time.time;
                float sway = Mathf.Sin(t * (isFlying ? 4.2f : 2.1f)) * (isFlying ? 4.5f : 2.8f);
                float castPitch = _castTimer > 0f ? -26f * Mathf.Sin((_castTimer / Mathf.Max(0.05f, castRaiseDuration)) * Mathf.PI) : 0f;
                float fastTilt = isFlying && machTier > 0 ? 18f : 0f;
                Quaternion targetStaff = _baseStaffLocalRot * Quaternion.Euler(sway + castPitch + fastTilt, 0f, sway * 0.4f);
                _heldStaffTr.localRotation = Quaternion.Slerp(_heldStaffTr.localRotation, targetStaff, Mathf.Clamp01(dt * 12f));
            }
        }

        private void AnimateHumanoidRig(float dt, float moveFactor, bool isFlying)
        {
            float t = Time.time;
            float breath = Mathf.Sin(t * 2.4f);
            float swing = Mathf.Sin(_walkCycle) * maxSwingAngle * moveFactor;

            // Subtle breathing & walk bob on Hips / Spine / Chest
            if (hipsBone != null)
            {
                float bobY = isFlying ? Mathf.Sin(t * 2.6f) * 0.035f : Mathf.Abs(Mathf.Sin(_walkCycle)) * 0.025f * moveFactor;
                hipsBone.localPosition = _baseHipsLocalPos + new Vector3(0f, bobY, 0f);
            }
            if (spineBone != null)
            {
                float leanFwd = isFlying ? 14f : (moveFactor * 6f + breath * 1.2f);
                Quaternion target = _baseSpineRot * Quaternion.Euler(leanFwd, 0f, 0f);
                spineBone.localRotation = Quaternion.Slerp(spineBone.localRotation, target, dt * 10f);
            }
            if (chestBone != null)
            {
                Quaternion target = _baseChestRot * Quaternion.Euler(breath * 2.2f, 0f, 0f);
                chestBone.localRotation = Quaternion.Slerp(chestBone.localRotation, target, dt * 10f);
            }
            if (headPivot != null)
            {
                float headPitch = isFlying ? -12f : -breath * 1.4f;
                Quaternion target = _baseHeadRot * Quaternion.Euler(headPitch, 0f, 0f);
                headPivot.localRotation = Quaternion.Slerp(headPivot.localRotation, target, dt * 10f);
            }

            // Legs + Knees (walking swing vs streamlined anime aerial flight pose!)
            if (leftLegPivot != null && rightLegPivot != null)
            {
                float lHipX = isFlying ? 14f + Mathf.Sin(t * 3.1f) * 4f : swing;
                float rHipX = isFlying ? 24f - Mathf.Sin(t * 3.1f) * 4f : -swing;
                leftLegPivot.localRotation = Quaternion.Slerp(leftLegPivot.localRotation, _baseLeftLegRot * Quaternion.Euler(lHipX, 0f, 0f), dt * 14f);
                rightLegPivot.localRotation = Quaternion.Slerp(rightLegPivot.localRotation, _baseRightLegRot * Quaternion.Euler(rHipX, 0f, 0f), dt * 14f);
            }
            if (leftShinBone != null && rightShinBone != null)
            {
                float lKnee = isFlying ? 18f : Mathf.Max(0f, -swing * 1.05f);
                float rKnee = isFlying ? 28f : Mathf.Max(0f, swing * 1.05f);
                leftShinBone.localRotation = Quaternion.Slerp(leftShinBone.localRotation, _baseLeftShinRot * Quaternion.Euler(lKnee, 0f, 0f), dt * 14f);
                rightShinBone.localRotation = Quaternion.Slerp(rightShinBone.localRotation, _baseRightShinRot * Quaternion.Euler(rKnee, 0f, 0f), dt * 14f);
            }

            // Relaxed A-pose correction: lower arms cleanly toward sides (approx +-36 deg roll)
            Quaternion leftArmTarget;
            Quaternion leftForeTarget = _baseLeftForearmRot * Quaternion.Euler(-16f, 0f, 0f);

            if (_grandCastTimer > 0f)
            {
                float p = 1f - (_grandCastTimer / Mathf.Max(0.1f, _grandCastDuration));
                float vib = Mathf.Sin(t * 40f) * (3.0f * p);
                leftArmTarget = _baseLeftArmRot * Quaternion.Euler(-118f + vib, 18f, -24f);
                leftForeTarget = _baseLeftForearmRot * Quaternion.Euler(-22f, 0f, 0f);
            }
            else if (_holdingGrimoire)
            {
                leftArmTarget = _baseLeftArmRot * Quaternion.Euler(-48f, -24f, 34f);
                leftForeTarget = _baseLeftForearmRot * Quaternion.Euler(-45f, 0f, 0f);
            }
            else if (isFlying)
            {
                leftArmTarget = _baseLeftArmRot * Quaternion.Euler(24f, 0f, 32f);
                leftForeTarget = _baseLeftForearmRot * Quaternion.Euler(-12f, 0f, 0f);
            }
            else
            {
                leftArmTarget = _baseLeftArmRot * Quaternion.Euler(-swing * 0.72f + 4f, 0f, 38f);
            }

            if (leftArmPivot != null)
                leftArmPivot.localRotation = Quaternion.Slerp(leftArmPivot.localRotation, leftArmTarget, dt * 12f);
            if (leftForearmBone != null)
                leftForearmBone.localRotation = Quaternion.Slerp(leftForearmBone.localRotation, leftForeTarget, dt * 12f);

            // Right Arm (Staff hand): relaxed combat hold, quick cast thrust, or 3rd-circle raised invocation!
            Quaternion rightArmTarget;
            Quaternion rightForeTarget = _baseRightForearmRot * Quaternion.Euler(-26f, 0f, 0f);

            if (_grandCastTimer > 0f)
            {
                _grandCastTimer = Mathf.Max(0f, _grandCastTimer - dt);
                float p = 1f - (_grandCastTimer / Mathf.Max(0.1f, _grandCastDuration));
                float vib = Mathf.Sin(t * 42f) * (3.2f * p);
                rightArmTarget = _baseRightArmRot * Quaternion.Euler(-128f + vib, -16f, 22f);
                rightForeTarget = _baseRightForearmRot * Quaternion.Euler(-18f, 0f, 0f);
            }
            else if (_castTimer > 0f)
            {
                _castTimer = Mathf.Max(0f, _castTimer - dt);
                float p = 1f - (_castTimer / Mathf.Max(0.05f, castRaiseDuration));
                float thrustPitch;
                if (p < 0.25f)
                    thrustPitch = Mathf.Lerp(-22f, 12f, p / 0.25f);
                else
                    thrustPitch = Mathf.Lerp(-22f, -86f, Mathf.Sin(((p - 0.25f) / 0.75f) * Mathf.PI));
                rightArmTarget = _baseRightArmRot * Quaternion.Euler(thrustPitch, 14f, -24f);
                rightForeTarget = _baseRightForearmRot * Quaternion.Euler(-12f, 0f, 0f);
            }
            else if (isFlying)
            {
                rightArmTarget = _baseRightArmRot * Quaternion.Euler(-18f, 10f, -28f);
                rightForeTarget = _baseRightForearmRot * Quaternion.Euler(-24f, 0f, 0f);
            }
            else
            {
                // Elegant staff-bearing idle/run stance
                rightArmTarget = _baseRightArmRot * Quaternion.Euler(-18f + swing * 0.45f, 12f, -34f);
            }

            if (rightArmPivot != null)
                rightArmPivot.localRotation = Quaternion.Slerp(rightArmPivot.localRotation, rightArmTarget, dt * 15f);
            if (rightForearmBone != null)
                rightForearmBone.localRotation = Quaternion.Slerp(rightForearmBone.localRotation, rightForeTarget, dt * 15f);
        }

        private void AnimateLegacyBlocky(float dt, float moveFactor)
        {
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
                float raiseAngle = p < 0.28f
                    ? Mathf.Lerp(0f, 22f, p / 0.28f)
                    : Mathf.Lerp(0f, -92f, Mathf.Sin(((p - 0.28f) / 0.72f) * Mathf.PI));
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
            if (_unityAnimator != null && _unityAnimator.enabled && _unityAnimator.runtimeAnimatorController != null)
            {
                _unityAnimator.SetInteger(AnimCastStyleHash, 2); // Cast_Area / 2H Spell
                _unityAnimator.SetBool(AnimGrandCastHash, true);
            }
            TriggerStaffPulse();
        }

        /// <summary>
        /// Dispara variação de conjuração Mixamo: 0=Quick (1H Attack), 1=Heavy (2H Attack), 2=Area (2H Cast), 3=Channel (1H Cast).
        /// </summary>
        public void TriggerCastAnimation(int castStyle = 0, float channelDuration = 0f)
        {
            _castTimer = castRaiseDuration;
            if (castStyle == 3 && channelDuration > 0.05f)
            {
                _channelAnimTimer = Mathf.Max(_channelAnimTimer, channelDuration);
            }
            if (_unityAnimator != null && _unityAnimator.enabled && _unityAnimator.runtimeAnimatorController != null)
            {
                _unityAnimator.SetInteger(AnimCastStyleHash, Mathf.Clamp(castStyle, 0, 3));
                if (castStyle == 3 && channelDuration > 0.05f)
                    _unityAnimator.SetBool(AnimIsChannelingHash, true);
                else
                    _unityAnimator.SetTrigger(AnimCastHash);
            }
            TriggerStaffPulse();
        }

        private void TriggerStaffPulse()
        {
            Transform search = rightHandBone != null ? rightHandBone : rightArmPivot;
            if (search != null)
            {
                BlockyStaffCrystalSpinner spinner = search.GetComponentInChildren<BlockyStaffCrystalSpinner>(true);
                spinner?.TriggerCastPulse();
            }
        }

        private void HandleSpellCast(int slotIndex, Vector3 origin, Vector3 direction)
        {
            TriggerCastAnimation();
        }

        private void ApplyHeadVisibility()
        {
            if (headPivot == null || isHumanoidRig) return;
            Renderer[] rends = headPivot.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++)
                rends[i].enabled = !hideHeadForFirstPerson;
        }
    }
}
