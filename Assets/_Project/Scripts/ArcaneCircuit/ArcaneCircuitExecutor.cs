using MagicWorld.ArcaneLanguage;
using MagicWorld.Audio;
using MagicWorld.Combat;
using MagicWorld.Core;
using UnityEngine;

namespace MagicWorld.ArcaneCircuit
{
    /// <summary>
    /// Executor de Núcleo Único: toda conjuração cria exatamente UM ArcaneCore (ou colapsa na mão se houver Conflito/Paradoxo).
    /// </summary>
    public sealed class ArcaneCircuitExecutor : MonoBehaviour
    {
        [Header("Material (URP Lit)")]
        [SerializeField] private Material baseUrpMaterial;

        [Header("Audio Clips (A.M.P. DEMO)")]
        [SerializeField] private AudioClip castClip;
        [SerializeField] private AudioClip impactClip;
        [SerializeField] private AudioClip explosionClip;
        [SerializeField] private AudioClip whooshClip;
        [SerializeField] private AudioClip magicClip;
        [SerializeField] private AudioClip healClip;

        public AudioClip CastClip => castClip;
        public AudioClip ImpactClip => impactClip;
        public AudioClip ExplosionClip => explosionClip;
        public AudioClip WhooshClip => whooshClip;
        public AudioClip MagicClip => magicClip;

        public ArcaneCore Execute(
            ArcaneCircuitBlueprint bp,
            CombatantIdentity owner,
            Vector3 staffOrigin,
            Vector3 aimDirection,
            Vector3 aimPoint)
        {
            if (bp == null || bp.IsEmpty) return null;

            Vector3 dir = aimDirection.sqrMagnitude > 0.001f ? aimDirection.normalized : Vector3.forward;
            Vector3 flatFwd = new Vector3(dir.x, 0f, dir.z);
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
            flatFwd.Normalize();

            Vector3 ownerPos = owner != null ? owner.transform.position : staffOrigin;
            Color primaryColor = bp.ResolveStageColor(bp.primaryStage);

            // 1. CONFLITO FÍSICO ou PARADOXO -> colapso literal na ponta do cajado!
            if (bp.validation.collapsesInHand)
            {
                AudioController.PlayClip3D(explosionClip != null ? explosionClip : impactClip, staffOrigin, 1f);
                ArcaneCombatUtils.SpawnBurst(staffOrigin, 3.2f, primaryColor, baseUrpMaterial);
                ArcaneCombatUtils.ApplyImpulse(owner, -flatFwd * 16f + Vector3.up * 11f);
                ArcaneCombatUtils.DamageSelf(owner, Mathf.Clamp(bp.damage * 0.45f, 8f, 22f), bp.incantation);
                return null;
            }

            // Recuo parcial em Caos Primordial
            if (bp.validation.triggersOverloadRecoil)
            {
                ArcaneCombatUtils.ApplyImpulse(owner, -flatFwd * 10f + Vector3.up * 6f);
            }

            // 2. Lei de Reficio (Cura pura de Lux)
            if (bp.validation.isPureHeal && owner != null)
            {
                owner.GetComponent<HealthComponent>()?.Heal(Mathf.Clamp(bp.damage + 16f, 18f, 45f));
                ArcaneCombatUtils.SpawnBurst(ownerPos + Vector3.up, 2.2f, primaryColor, baseUrpMaterial);
                AudioController.PlayClip3D(healClip != null ? healClip : magicClip, ownerPos, 0.9f);
                return null;
            }

            // 3. Instancia UM ÚNICO ArcaneCore
            Vector3 spawnPos;
            if (bp.validation.manifestsOnCaster || bp.validation.isStoneArmor)
            {
                spawnPos = ownerPos + Vector3.up * 1.1f;
            }
            else if (bp.primaryStage.HasVector(ArcaneVector.Sisto) && !bp.primaryStage.HasVector(ArcaneVector.Impello))
            {
                spawnPos = ArcaneCombatUtils.ClampArena(aimPoint + Vector3.up * 1.4f);
            }
            else
            {
                spawnPos = staffOrigin + dir * 0.7f;
            }

            GameObject coreGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            coreGo.name = $"ArcaneCore_{bp.displayName}";
            coreGo.transform.position = spawnPos;

            MeshRenderer mr = coreGo.GetComponent<MeshRenderer>();
            if (mr != null && baseUrpMaterial != null) mr.sharedMaterial = baseUrpMaterial;

            Rigidbody rb = coreGo.AddComponent<Rigidbody>();
            rb.useGravity = false;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            ArcaneCore core = coreGo.AddComponent<ArcaneCore>();
            core.Initialize(bp, owner, this, dir, aimPoint);
            return core;
        }
    }
}
