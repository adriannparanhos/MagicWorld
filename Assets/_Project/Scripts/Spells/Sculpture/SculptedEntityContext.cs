using MagicWorld.Combat;
using MagicWorld.Core;
using UnityEngine;

namespace MagicWorld.Spells.Sculpture
{
    public sealed class SculptedEntityContext
    {
        public SculptedSpellBlueprint Blueprint { get; }
        public CombatantIdentity OwnerIdentity { get; }
        public GameObject EntityRoot { get; }
        public Vector3 AimDirection { get; }
        public Color EffectColor { get; }
        public Material BaseUrpMaterial { get; }
        public AudioClip ShootClip { get; }
        public AudioClip ExplosionClip { get; }
        public AudioClip MagicClip { get; }
        public AudioClip HealClip { get; }

        public SculptedEntityContext(
            SculptedSpellBlueprint blueprint,
            CombatantIdentity ownerIdentity,
            GameObject entityRoot,
            Vector3 aimDirection,
            Material baseUrpMaterial,
            AudioClip shootClip,
            AudioClip explosionClip,
            AudioClip magicClip,
            AudioClip healClip)
        {
            Blueprint = blueprint;
            OwnerIdentity = ownerIdentity;
            EntityRoot = entityRoot;
            AimDirection = aimDirection.sqrMagnitude > 0.001f ? aimDirection.normalized : Vector3.forward;
            EffectColor = blueprint.ResolveEffectColor();
            BaseUrpMaterial = baseUrpMaterial;
            ShootClip = shootClip;
            ExplosionClip = explosionClip;
            MagicClip = magicClip;
            HealClip = healClip;
        }

        public CombatantIdentity FindNearestEnemy(Vector3 fromPos, float maxRange)
        {
            CombatantIdentity[] all = Object.FindObjectsByType<CombatantIdentity>();
            TeamId ownerTeam = OwnerIdentity != null ? OwnerIdentity.TeamId : TeamId.None;
            float bestSqr = maxRange * maxRange;
            CombatantIdentity best = null;

            for (int i = 0; i < all.Length; i++)
            {
                CombatantIdentity c = all[i];
                if (c == null || c == OwnerIdentity || c.gameObject == EntityRoot) continue;
                if (ownerTeam != TeamId.None && c.TeamId == ownerTeam) continue;

                IHealthProvider hp = c.GetComponent<IHealthProvider>();
                if (hp == null || hp.IsDead) continue;

                float sqr = (c.transform.position - fromPos).sqrMagnitude;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    best = c;
                }
            }

            return best;
        }

        public void DealDamage(CombatantIdentity target, float amount, Vector3 hitPoint)
        {
            if (target == null || amount <= 0f) return;
            TeamId ownerTeam = OwnerIdentity != null ? OwnerIdentity.TeamId : TeamId.None;
            if (ownerTeam != TeamId.None && target.TeamId == ownerTeam) return;

            IDamageable dmg = target.GetComponent<IDamageable>();
            dmg?.TakeDamage(new DamageContext(
                OwnerIdentity != null ? OwnerIdentity.PlayerId : string.Empty,
                ownerTeam,
                amount,
                hitPoint,
                Blueprint.normalizedPhrase));
        }

        public void DealAreaDamage(Vector3 center, float radius, float amount, float pushForce = 0f)
        {
            CombatantIdentity[] all = Object.FindObjectsByType<CombatantIdentity>();
            TeamId ownerTeam = OwnerIdentity != null ? OwnerIdentity.TeamId : TeamId.None;
            float sqrRadius = radius * radius;

            for (int i = 0; i < all.Length; i++)
            {
                CombatantIdentity c = all[i];
                if (c == null || c == OwnerIdentity || c.gameObject == EntityRoot) continue;
                if (ownerTeam != TeamId.None && c.TeamId == ownerTeam) continue;

                IHealthProvider hp = c.GetComponent<IHealthProvider>();
                if (hp == null || hp.IsDead) continue;

                Vector3 diff = c.transform.position - center;
                if (diff.sqrMagnitude > sqrRadius) continue;

                DealDamage(c, amount, c.transform.position + Vector3.up);

                if (pushForce > 0f)
                {
                    PhysicsImpulseReceiver imp = c.GetComponent<PhysicsImpulseReceiver>();
                    if (imp != null)
                    {
                        Vector3 dir = diff.sqrMagnitude > 0.01f ? diff.normalized : Vector3.up;
                        imp.AddImpulse(new Vector3(dir.x * pushForce, pushForce * 0.65f, dir.z * pushForce));
                    }
                }
            }
        }
    }
}
