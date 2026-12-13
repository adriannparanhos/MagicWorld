using MagicWorld.Audio;
using MagicWorld.Combat;
using MagicWorld.Core;
using UnityEngine;

namespace MagicWorld.Spells.Modular
{
    public sealed class ModularSpellExecutor : MonoBehaviour
    {
        [Header("Visual Material")]
        [SerializeField] private Material modularVfxMaterial;

        [Header("Audio Mapping (A.M.P. DEMO)")]
        [SerializeField] private AudioClip projectileCastClip;
        [SerializeField] private AudioClip projectileImpactClip;
        [SerializeField] private AudioClip beamCastClip;
        [SerializeField] private AudioClip aoeCastClip;
        [SerializeField] private AudioClip barrierCastClip;
        [SerializeField] private AudioClip selfHealCastClip;

        public void Execute(SpellBlueprint blueprint, SpellStats stats, Vector3 origin, Vector3 direction, CombatantIdentity owner)
        {
            if (blueprint == null) return;

            Vector3 dir = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.forward;

            switch (blueprint.delivery)
            {
                case SpellDelivery.Projectile:
                    ExecuteProjectile(blueprint, stats, origin, dir, owner);
                    break;
                case SpellDelivery.HitscanBeam:
                    ExecuteHitscanBeam(blueprint, stats, origin, dir, owner);
                    break;
                case SpellDelivery.AreaOfEffect:
                    ExecuteAreaOfEffect(blueprint, stats, origin, dir, owner);
                    break;
                case SpellDelivery.BarrierWall:
                    ExecuteBarrierWall(blueprint, stats, origin, dir, owner);
                    break;
                case SpellDelivery.SelfCast:
                    ExecuteSelfCast(blueprint, stats, origin, owner);
                    break;
            }
        }

        private void ExecuteProjectile(SpellBlueprint blueprint, SpellStats stats, Vector3 origin, Vector3 dir, CombatantIdentity owner)
        {
            AudioController.PlayClip3D(projectileCastClip, origin, 0.85f);

            bool splitThree = blueprint.HasModifier(SpellModifier.SplitThree);
            float[] yawOffsets = splitThree ? new[] { -10f, 0f, 10f } : new[] { 0f };

            for (int i = 0; i < yawOffsets.Length; i++)
            {
                Vector3 shotDir = Quaternion.AngleAxis(yawOffsets[i], Vector3.up) * dir;
                GameObject projGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                projGo.name = $"ModProj_{blueprint.spellName}";
                projGo.transform.position = origin;
                projGo.transform.localScale = Vector3.one * 0.28f;

                MeshRenderer mr = projGo.GetComponent<MeshRenderer>();
                if (modularVfxMaterial != null) mr.sharedMaterial = modularVfxMaterial;

                ModularProjectileBehaviour behaviour = projGo.AddComponent<ModularProjectileBehaviour>();
                behaviour.Initialize(blueprint, stats, shotDir, owner, projectileImpactClip, modularVfxMaterial);
            }
        }

        private void ExecuteHitscanBeam(SpellBlueprint blueprint, SpellStats stats, Vector3 origin, Vector3 dir, CombatantIdentity owner)
        {
            AudioController.PlayClip3D(beamCastClip != null ? beamCastClip : projectileCastClip, origin, 0.85f);

            float maxRange = 65f;
            Vector3 endPoint = origin + dir * maxRange;

            RaycastHit[] hits = Physics.RaycastAll(origin, dir, maxRange, ~0, QueryTriggerInteraction.Ignore);
            float closestDist = maxRange;
            RaycastHit? bestHit = null;

            for (int i = 0; i < hits.Length; i++)
            {
                if (owner != null && hits[i].collider.transform.IsChildOf(owner.transform)) continue;
                if (hits[i].distance < closestDist)
                {
                    closestDist = hits[i].distance;
                    bestHit = hits[i];
                }
            }

            if (bestHit.HasValue)
            {
                endPoint = bestHit.Value.point;
                IDamageable damageable = bestHit.Value.collider.GetComponentInParent<IDamageable>();
                if (damageable != null)
                {
                    string attackerId = owner != null ? owner.PlayerId : string.Empty;
                    TeamId attackerTeam = owner != null ? owner.TeamId : TeamId.None;
                    damageable.TakeDamage(new DamageContext(attackerId, attackerTeam, stats.Damage, endPoint, blueprint.normalizedPhrase));
                }

                AudioController.PlayClip3D(projectileImpactClip, endPoint, 0.8f);
            }

            HitscanBeamBehaviour.Spawn(origin, endPoint, blueprint.ResolveColor());
        }

        private void ExecuteAreaOfEffect(SpellBlueprint blueprint, SpellStats stats, Vector3 origin, Vector3 dir, CombatantIdentity owner)
        {
            Vector3 targetPos = ResolveGroundOrHitPoint(origin, dir, 22f, owner);
            AudioController.PlayClip3D(aoeCastClip != null ? aoeCastClip : projectileCastClip, targetPos, 0.9f);
            GravityVortexBehaviour.Spawn(targetPos, blueprint, stats, owner, modularVfxMaterial);
        }

        private void ExecuteBarrierWall(SpellBlueprint blueprint, SpellStats stats, Vector3 origin, Vector3 dir, CombatantIdentity owner)
        {
            Vector3 flatForward = new Vector3(dir.x, 0f, dir.z);
            if (flatForward.sqrMagnitude < 0.001f) flatForward = Vector3.forward;
            flatForward.Normalize();

            Vector3 basePos = owner != null ? owner.transform.position : origin;
            Vector3 wallPos = basePos + flatForward * 4.5f + Vector3.up * 1.5f;
            Quaternion wallRot = Quaternion.LookRotation(flatForward, Vector3.up);

            AudioController.PlayClip3D(barrierCastClip != null ? barrierCastClip : aoeCastClip, wallPos, 0.85f);
            MagicBarrierBehaviour.Spawn(wallPos, wallRot, blueprint, stats, modularVfxMaterial);
        }

        private void ExecuteSelfCast(SpellBlueprint blueprint, SpellStats stats, Vector3 origin, CombatantIdentity owner)
        {
            AudioController.PlayClip3D(selfHealCastClip != null ? selfHealCastClip : aoeCastClip, origin, 0.85f);

            if (owner == null) return;

            if (blueprint.payload == SpellPayload.Heal)
            {
                HealthComponent hp = owner.GetComponent<HealthComponent>();
                if (hp != null)
                {
                    hp.Heal(stats.Damage);
                }
            }
            else
            {
                // Temporary protective aura barrier around caster
                Vector3 pos = owner.transform.position + owner.transform.forward * 2.5f + Vector3.up * 1.4f;
                MagicBarrierBehaviour.Spawn(pos, owner.transform.rotation, blueprint, stats, modularVfxMaterial);
            }
        }

        private static Vector3 ResolveGroundOrHitPoint(Vector3 origin, Vector3 dir, float maxDistance, CombatantIdentity owner)
        {
            RaycastHit[] hits = Physics.RaycastAll(origin, dir, maxDistance, ~0, QueryTriggerInteraction.Ignore);
            float bestDist = maxDistance;
            Vector3 bestPoint = origin + dir * 12f;

            for (int i = 0; i < hits.Length; i++)
            {
                if (owner != null && hits[i].collider.transform.IsChildOf(owner.transform)) continue;
                if (hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    bestPoint = hits[i].point + Vector3.up * 1.1f;
                }
            }

            return bestPoint;
        }
    }
}
