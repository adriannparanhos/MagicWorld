using MagicWorld.Audio;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Spells.Lua;
using MagicWorld.Spells.Modular;
using UnityEngine;

namespace MagicWorld.Spells.Compositional
{
    public sealed class CompositionalSpellExecutor : MonoBehaviour
    {
        [Header("Visual Material (URP Lit)")]
        [SerializeField] private Material baseUrpMaterial;

        [Header("Audio Clips (A.M.P. DEMO)")]
        [SerializeField] private AudioClip castClip;
        [SerializeField] private AudioClip impactClip;
        [SerializeField] private AudioClip explosionClip;
        [SerializeField] private AudioClip whooshClip;
        [SerializeField] private AudioClip magicClip;
        [SerializeField] private AudioClip iceClip;
        [SerializeField] private AudioClip lightningClip;
        [SerializeField] private AudioClip healClip;

        public void Execute(
            CompositionalSpellRecipe recipe,
            CombatantIdentity owner,
            Vector3 origin,
            Vector3 direction,
            Vector3 aimPoint)
        {
            if (recipe == null) return;
            Vector3 dir = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.forward;

            switch (recipe.anchor)
            {
                case SpellAnchor.Orb:
                    ExecuteOrbOrPillar(recipe, owner, origin, dir, isPillar: false);
                    break;
                case SpellAnchor.Pillar:
                    ExecuteOrbOrPillar(recipe, owner, origin, dir, isPillar: true);
                    break;
                case SpellAnchor.Beam:
                    ExecuteBeam(recipe, owner, origin, dir);
                    break;
                case SpellAnchor.Wall:
                    ExecuteWall(recipe, owner, dir);
                    break;
                case SpellAnchor.Cage:
                    ExecuteCage(recipe, aimPoint);
                    break;
                case SpellAnchor.MeteorShower:
                    ExecuteMeteorShower(recipe, owner, aimPoint);
                    break;
                case SpellAnchor.Vortex:
                    ExecuteVortex(recipe, owner, aimPoint);
                    break;
                case SpellAnchor.Nova:
                    ExecuteNova(recipe, owner, aimPoint);
                    break;
                case SpellAnchor.SelfBuff:
                    ExecuteSelfBuff(recipe, owner, origin, aimPoint);
                    break;
            }
        }

        private void ExecuteOrbOrPillar(CompositionalSpellRecipe recipe, CombatantIdentity owner, Vector3 origin, Vector3 dir, bool isPillar)
        {
            AudioController.PlayClip3D(ResolveCastClip(recipe), origin, 0.85f);

            float[] yaws = recipe.HasModifier(CompositionalModifier.Triple) ? new[] { -11f, 0f, 11f } : new[] { 0f };
            float scaleMult = recipe.HasModifier(CompositionalModifier.Giant) ? 2.2f : 1.0f;
            Color color = recipe.GetElementColor();
            bool useGravity = recipe.element == SpellElement.Stone;

            for (int i = 0; i < yaws.Length; i++)
            {
                Vector3 shotDir = Quaternion.AngleAxis(yaws[i], Vector3.up) * dir;
                Vector3 spawnPos = origin + shotDir * 0.7f;
                Vector3 scale = isPillar
                    ? new Vector3(0.32f, 0.32f, 1.45f) * scaleMult
                    : Vector3.one * (0.38f * scaleMult);

                string shape = isPillar ? "cone" : "sphere";
                GameObject go = ProceduralShapeFactory.CreateShape(shape, spawnPos, scale, color, useGravity, isSolid: false, baseUrpMaterial);
                go.name = $"Spell_{recipe.displayName}_{i}";
                ProceduralShapeFactory.AttachProceduralVfx(go, recipe.GetVfxType(), color);

                CompositionalProjectile proj = go.AddComponent<CompositionalProjectile>();
                proj.Initialize(recipe, shotDir * recipe.speed, owner, baseUrpMaterial, impactClip, explosionClip, useGravity);
            }
        }

        private void ExecuteBeam(CompositionalSpellRecipe recipe, CombatantIdentity owner, Vector3 origin, Vector3 dir)
        {
            AudioController.PlayClip3D(lightningClip != null ? lightningClip : castClip, origin, 0.9f);

            float[] yaws = recipe.HasModifier(CompositionalModifier.Triple) ? new[] { -7f, 0f, 7f } : new[] { 0f };
            Color col = recipe.GetElementColor();
            float maxDist = 60f;

            for (int b = 0; b < yaws.Length; b++)
            {
                Vector3 beamDir = Quaternion.AngleAxis(yaws[b], Vector3.up) * dir;
                Vector3 endPoint = origin + beamDir * maxDist;

                RaycastHit[] hits = Physics.RaycastAll(origin, beamDir, maxDist, ~0, QueryTriggerInteraction.Ignore);
                float bestDist = maxDist;
                RaycastHit? bestHit = null;

                for (int i = 0; i < hits.Length; i++)
                {
                    if (owner != null && hits[i].collider.transform.IsChildOf(owner.transform)) continue;
                    if (hits[i].distance < bestDist)
                    {
                        bestDist = hits[i].distance;
                        bestHit = hits[i];
                    }
                }

                if (bestHit.HasValue)
                {
                    endPoint = bestHit.Value.point;
                    CombatantIdentity hitIdentity = bestHit.Value.collider.GetComponentInParent<CombatantIdentity>();
                    if (hitIdentity != null)
                    {
                        TeamId ownerTeam = owner != null ? owner.TeamId : TeamId.None;
                        if (ownerTeam == TeamId.None || hitIdentity.TeamId != ownerTeam)
                        {
                            IDamageable dmg = hitIdentity.GetComponent<IDamageable>();
                            dmg?.TakeDamage(new DamageContext(
                                owner != null ? owner.PlayerId : string.Empty,
                                ownerTeam,
                                recipe.damage,
                                endPoint,
                                recipe.normalizedPhrase));

                            if (recipe.HasModifier(CompositionalModifier.Swap) && owner != null)
                            {
                                SwapPositions(owner.gameObject, hitIdentity.gameObject);
                            }
                            else if (recipe.HasModifier(CompositionalModifier.Push))
                            {
                                hitIdentity.GetComponent<PhysicsImpulseReceiver>()?.AddImpulse(beamDir * 14f + Vector3.up * 6f);
                            }
                        }
                    }

                    if (recipe.HasModifier(CompositionalModifier.Explosive))
                    {
                        ApplyAreaDamageAndImpulse(endPoint, recipe.radius, recipe.damage * 0.7f, recipe, owner);
                        SpawnBurstVisual(endPoint, recipe.radius, col, baseUrpMaterial);
                    }

                    AudioController.PlayClip3D(impactClip, endPoint, 0.8f);
                }

                HitscanBeamBehaviour.Spawn(origin, endPoint, col);
            }
        }

        private void ExecuteWall(CompositionalSpellRecipe recipe, CombatantIdentity owner, Vector3 dir)
        {
            Vector3 flatForward = new Vector3(dir.x, 0f, dir.z);
            if (flatForward.sqrMagnitude < 0.001f) flatForward = Vector3.forward;
            flatForward.Normalize();

            float scaleMult = recipe.HasModifier(CompositionalModifier.Giant) ? 1.7f : 1.0f;
            Vector3 basePos = owner != null ? owner.transform.position : transform.position;
            Vector3 wallPos = basePos + flatForward * 4.5f + Vector3.up * (1.6f * scaleMult);
            Quaternion wallRot = Quaternion.LookRotation(flatForward, Vector3.up);
            Color col = recipe.GetElementColor();

            GameObject wall = ProceduralShapeFactory.CreateShape(
                "cube", wallPos, new Vector3(4.8f * scaleMult, 3.2f * scaleMult, 0.55f), col, false, isSolid: true, baseUrpMaterial);
            wall.name = $"Wall_{recipe.displayName}";
            wall.transform.rotation = wallRot;
            ProceduralShapeFactory.AttachProceduralVfx(wall, recipe.GetVfxType(), col);

            AudioController.PlayClip3D(recipe.element == SpellElement.Ice && iceClip != null ? iceClip : impactClip, wallPos, 0.9f);
            Destroy(wall, recipe.duration);
        }

        private void ExecuteCage(CompositionalSpellRecipe recipe, Vector3 aimPoint)
        {
            float scaleMult = recipe.HasModifier(CompositionalModifier.Giant) ? 1.55f : 1.0f;
            float cageRadius = 2.4f * scaleMult;
            Color col = recipe.GetElementColor();
            Vector3 center = new Vector3(aimPoint.x, 1.6f * scaleMult, aimPoint.z);

            AudioController.PlayClip3D(impactClip, center, 0.9f);

            const int pillarCount = 6;
            for (int i = 0; i < pillarCount; i++)
            {
                float angle = (i / (float)pillarCount) * Mathf.PI * 2f;
                Vector3 pos = new Vector3(
                    center.x + Mathf.Cos(angle) * cageRadius,
                    center.y,
                    center.z + Mathf.Sin(angle) * cageRadius);

                GameObject pillar = ProceduralShapeFactory.CreateShape(
                    "cylinder", pos, new Vector3(0.85f, 3.2f * scaleMult, 0.85f), col, false, isSolid: true, baseUrpMaterial);
                pillar.name = $"CagePillar_{i}";
                ProceduralShapeFactory.AttachProceduralVfx(pillar, recipe.GetVfxType(), col);
                Destroy(pillar, recipe.duration);
            }
        }

        private void ExecuteMeteorShower(CompositionalSpellRecipe recipe, CombatantIdentity owner, Vector3 aimPoint)
        {
            AudioController.PlayClip3D(magicClip != null ? magicClip : castClip, aimPoint + Vector3.up * 6f, 0.9f);
            CompositionalMeteorShower.Spawn(aimPoint, recipe, owner, baseUrpMaterial, whooshClip, impactClip, explosionClip);
        }

        private void ExecuteVortex(CompositionalSpellRecipe recipe, CombatantIdentity owner, Vector3 aimPoint)
        {
            Vector3 center = aimPoint + Vector3.up * 1.5f;
            AudioController.PlayClip3D(magicClip != null ? magicClip : castClip, center, 0.95f);
            CompositionalVortex.Spawn(center, recipe, owner, baseUrpMaterial, explosionClip);
        }

        private void ExecuteNova(CompositionalSpellRecipe recipe, CombatantIdentity owner, Vector3 aimPoint)
        {
            Vector3 center = owner != null ? owner.transform.position + Vector3.up * 1.0f : aimPoint;
            Color col = recipe.GetElementColor();
            ApplyAreaDamageAndImpulse(center, recipe.radius, recipe.damage, recipe, owner);
            SpawnBurstVisual(center, recipe.radius, col, baseUrpMaterial);
            AudioController.PlayClip3D(explosionClip != null ? explosionClip : impactClip, center, 0.95f);
        }

        private void ExecuteSelfBuff(CompositionalSpellRecipe recipe, CombatantIdentity owner, Vector3 origin, Vector3 aimPoint)
        {
            if (owner == null) return;
            Color col = recipe.GetElementColor();

            if (recipe.HasModifier(CompositionalModifier.Swap))
            {
                CombatantIdentity target = FindNearestEnemy(aimPoint, 12f, owner);
                if (target != null)
                {
                    SwapPositions(owner.gameObject, target.gameObject);
                    SpawnBurstVisual(aimPoint + Vector3.up, 2.2f, col, baseUrpMaterial);
                    AudioController.PlayClip3D(magicClip != null ? magicClip : whooshClip, aimPoint, 0.9f);
                    return;
                }
            }

            if (recipe.isTeleport)
            {
                Vector3 dest = new Vector3(
                    Mathf.Clamp(aimPoint.x, -19f, 19f),
                    Mathf.Max(0.05f, aimPoint.y + 0.1f),
                    Mathf.Clamp(aimPoint.z, -19f, 19f));
                SafeTeleport(owner.gameObject, dest);
                SpawnBurstVisual(dest + Vector3.up, 1.8f, col, baseUrpMaterial);
                AudioController.PlayClip3D(whooshClip != null ? whooshClip : magicClip, dest, 0.9f);
                return;
            }

            // Default SelfBuff = Heal + glowing ring aura
            HealthComponent hp = owner.GetComponent<HealthComponent>();
            hp?.Heal(recipe.damage);

            GameObject aura = ProceduralShapeFactory.CreateShape(
                "ring", owner.transform.position + Vector3.up * 0.6f, new Vector3(2.2f, 0.25f, 2.2f), col, false, false, baseUrpMaterial);
            Destroy(aura.GetComponent<Collider>());
            Destroy(aura.GetComponent<Rigidbody>());
            ProceduralShapeFactory.AttachProceduralVfx(aura, "sparks", col);
            Destroy(aura, 1.6f);

            AudioController.PlayClip3D(healClip != null ? healClip : magicClip, origin, 0.9f);
        }

        private AudioClip ResolveCastClip(CompositionalSpellRecipe recipe)
        {
            if (recipe.element == SpellElement.Ice && iceClip != null) return iceClip;
            if (recipe.element == SpellElement.Lightning && lightningClip != null) return lightningClip;
            if (recipe.element == SpellElement.Gravity && magicClip != null) return magicClip;
            return castClip;
        }

        public static CombatantIdentity FindNearestEnemy(Vector3 position, float maxRadius, CombatantIdentity owner)
        {
            CombatantIdentity[] all = FindObjectsByType<CombatantIdentity>();
            TeamId ownerTeam = owner != null ? owner.TeamId : TeamId.None;
            float bestSqr = maxRadius * maxRadius;
            CombatantIdentity best = null;

            for (int i = 0; i < all.Length; i++)
            {
                CombatantIdentity c = all[i];
                if (c == null || c == owner) continue;
                if (ownerTeam != TeamId.None && c.TeamId == ownerTeam) continue;

                IHealthProvider hp = c.GetComponent<IHealthProvider>();
                if (hp != null && hp.IsDead) continue;

                float sqr = (c.transform.position - position).sqrMagnitude;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    best = c;
                }
            }

            return best;
        }

        public static void ApplyAreaDamageAndImpulse(
            Vector3 center,
            float radius,
            float amount,
            CompositionalSpellRecipe recipe,
            CombatantIdentity owner,
            bool applyImpulse = true)
        {
            TeamId ownerTeam = owner != null ? owner.TeamId : TeamId.None;
            string attackerId = owner != null ? owner.PlayerId : string.Empty;
            float sqrRadius = radius * radius;
            CombatantIdentity[] all = FindObjectsByType<CombatantIdentity>();

            for (int i = 0; i < all.Length; i++)
            {
                CombatantIdentity c = all[i];
                if (c == null || c == owner) continue;
                if (ownerTeam != TeamId.None && c.TeamId == ownerTeam) continue;

                Vector3 diff = c.transform.position - center;
                if (diff.sqrMagnitude > sqrRadius) continue;

                if (amount > 0f)
                {
                    IDamageable dmg = c.GetComponent<IDamageable>();
                    dmg?.TakeDamage(new DamageContext(attackerId, ownerTeam, amount, c.transform.position + Vector3.up, recipe.normalizedPhrase));
                }

                if (applyImpulse)
                {
                    PhysicsImpulseReceiver imp = c.GetComponent<PhysicsImpulseReceiver>();
                    if (imp != null)
                    {
                        Vector3 dir = diff.sqrMagnitude > 0.01f ? diff.normalized : Vector3.up;
                        if (recipe.HasModifier(CompositionalModifier.Pull))
                        {
                            imp.AddImpulse(-dir * 10f);
                        }
                        else if (recipe.HasModifier(CompositionalModifier.Push) || recipe.anchor == SpellAnchor.Nova)
                        {
                            imp.AddImpulse(new Vector3(dir.x * 13f, 8f, dir.z * 13f));
                        }
                    }
                }
            }
        }

        public static void SpawnBurstVisual(Vector3 center, float radius, Color color, Material baseMaterial)
        {
            GameObject burst = ProceduralShapeFactory.CreateShape(
                "sphere", center, Vector3.one * Mathf.Clamp(radius * 1.15f, 1.2f, 7f), color, false, false, baseMaterial);
            burst.name = "CompositionalBurstVFX";
            Destroy(burst.GetComponent<Collider>());
            Destroy(burst.GetComponent<Rigidbody>());
            ProceduralShapeFactory.AttachProceduralVfx(burst, "sparks", color);
            Destroy(burst, 0.28f);
        }

        public static void SwapPositions(GameObject a, GameObject b)
        {
            if (a == null || b == null) return;
            Vector3 posA = a.transform.position;
            Vector3 posB = b.transform.position;
            SafeTeleport(a, new Vector3(posB.x, Mathf.Max(0.05f, posB.y - 0.5f), posB.z));
            SafeTeleport(b, new Vector3(posA.x, Mathf.Max(1.0f, posA.y + 0.5f), posA.z));
        }

        public static void SafeTeleport(GameObject go, Vector3 pos)
        {
            CharacterController cc = go.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            go.transform.position = pos;
            if (cc != null) cc.enabled = true;
        }
    }
}
