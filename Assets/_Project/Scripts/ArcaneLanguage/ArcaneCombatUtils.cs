using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Spells.Lua;
using MagicWorld.Spells.Modular;
using UnityEngine;

namespace MagicWorld.ArcaneLanguage
{
    public static class ArcaneCombatUtils
    {
        public static bool IsEnemy(CombatantIdentity owner, CombatantIdentity candidate)
        {
            if (candidate == null || candidate == owner) return false;
            TeamId ownerTeam = owner != null ? owner.TeamId : TeamId.None;
            if (ownerTeam != TeamId.None && candidate.TeamId == ownerTeam) return false;

            IHealthProvider hp = candidate.GetComponent<IHealthProvider>();
            return hp == null || !hp.IsDead;
        }

        public static CombatantIdentity FindNearestEnemy(Vector3 position, float maxRange, CombatantIdentity owner, CombatantIdentity exclude = null)
        {
            CombatantIdentity[] all = Object.FindObjectsByType<CombatantIdentity>();
            float bestSqr = maxRange * maxRange;
            CombatantIdentity best = null;

            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == exclude || !IsEnemy(owner, all[i])) continue;
                float sqr = (all[i].transform.position - position).sqrMagnitude;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    best = all[i];
                }
            }

            return best;
        }

        public static void Damage(CombatantIdentity target, float amount, Vector3 hitPoint, CombatantIdentity owner, string spellId)
        {
            if (amount <= 0f || !IsEnemy(owner, target)) return;

            IDamageable dmg = target.GetComponent<IDamageable>();
            dmg?.TakeDamage(new DamageContext(
                owner != null ? owner.PlayerId : string.Empty,
                owner != null ? owner.TeamId : TeamId.None,
                amount,
                hitPoint,
                spellId));
        }

        public static void DamageSelf(CombatantIdentity owner, float amount, string spellId)
        {
            if (owner == null || amount <= 0f) return;
            IDamageable dmg = owner.GetComponent<IDamageable>();
            dmg?.TakeDamage(new DamageContext("arcane_law", TeamId.None, amount, owner.transform.position + Vector3.up, spellId));
        }

        public static void ApplyImpulse(CombatantIdentity target, Vector3 impulse)
        {
            if (target == null) return;
            target.GetComponent<PhysicsImpulseReceiver>()?.AddImpulse(impulse);
        }

        public static void ApplyReactionAndVerbsOnHit(
            CombatantIdentity target,
            Vector3 hitPoint,
            Vector3 travelDir,
            CombatantIdentity owner,
            ArcaneSpellSentence s)
        {
            if (target == null) return;

            Vector3 flatTravel = new Vector3(travelDir.x, 0f, travelDir.z);
            flatTravel = flatTravel.sqrMagnitude > 0.01f ? flatTravel.normalized : Vector3.forward;

            // Physical Verbs in chain
            if (s.HasVerbType(ArcaneVerb.Impello))
            {
                float force = s.HasElementType(ArcaneElement.Petra) ? 20f : 15f;
                ApplyImpulse(target, flatTravel * force + Vector3.up * 8f);
            }

            if (s.HasVerbType(ArcaneVerb.Ligo))
            {
                // Freeze/bind visual & scale chill
                target.GetComponent<PhysicsImpulseReceiver>()?.ApplyTemporaryScale(0.78f, Mathf.Min(3f, s.durationSeconds));
            }

            if (s.HasVerbType(ArcaneVerb.Muta) && owner != null)
            {
                Swap(owner.gameObject, target.gameObject);
            }

            // Elemental Fusion bonus effects
            if (s.reaction.kind == ElementalReactionKind.Supercondutor)
            {
                CombatantIdentity chainTarget = FindNearestEnemy(hitPoint, 10f, owner, exclude: target);
                if (chainTarget != null)
                {
                    Vector3 end = chainTarget.transform.position + Vector3.up;
                    HitscanBeamBehaviour.Spawn(hitPoint, end, ArcaneVisuals.GetReactionColor(s));
                    Damage(chainTarget, s.damage * 0.65f, end, owner, s.incantation);
                }
            }
            else if (s.reaction.kind == ElementalReactionKind.Cristal || !s.HasElement)
            {
                ApplyImpulse(target, flatTravel * 12f + Vector3.up * 4f);
            }
            else if (s.reaction.kind == ElementalReactionKind.Magnetismo && owner != null)
            {
                Vector3 pull = (owner.transform.position - target.transform.position);
                pull.y = 0f;
                if (pull.sqrMagnitude > 0.01f) ApplyImpulse(target, pull.normalized * 13f + Vector3.up * 3f);
            }
        }

        public static void AreaEffect(
            Vector3 center,
            float radius,
            float damage,
            CombatantIdentity owner,
            ArcaneSpellSentence s,
            float pushOverride = 0f,
            bool applyImpulses = true)
        {
            CombatantIdentity[] all = Object.FindObjectsByType<CombatantIdentity>();
            float sqrRadius = radius * radius;

            for (int i = 0; i < all.Length; i++)
            {
                CombatantIdentity c = all[i];
                if (!IsEnemy(owner, c)) continue;

                Vector3 diff = c.transform.position - center;
                if (diff.sqrMagnitude > sqrRadius) continue;

                Damage(c, damage, c.transform.position + Vector3.up, owner, s.incantation);

                if (!applyImpulses) continue;

                Vector3 flat = new Vector3(diff.x, 0f, diff.z);
                Vector3 dir = flat.sqrMagnitude > 0.01f ? flat.normalized : Vector3.forward;

                if (s.HasVerbType(ArcaneVerb.Impello)) ApplyImpulse(c, dir * 16f + Vector3.up * 8f);
                else if (s.HasVerbType(ArcaneVerb.Expando)) ApplyImpulse(c, dir * 11f + Vector3.up * 6f);
                else if (s.reaction.kind == ElementalReactionKind.Estrela || s.reaction.kind == ElementalReactionKind.Magnetismo)
                    ApplyImpulse(c, -dir * 12f + Vector3.up * 2f);
                else if (pushOverride > 0f) ApplyImpulse(c, dir * pushOverride + Vector3.up * (pushOverride * 0.5f));
                else if (!s.HasElement) ApplyImpulse(c, dir * 10f + Vector3.up * 4f);
            }
        }

        public static void SafeTeleport(GameObject go, Vector3 position)
        {
            if (go == null) return;
            CharacterController cc = go.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            go.transform.position = position;
            if (cc != null) cc.enabled = true;
        }

        public static void Swap(GameObject a, GameObject b)
        {
            if (a == null || b == null) return;
            Vector3 posA = a.transform.position;
            Vector3 posB = b.transform.position;
            SafeTeleport(a, new Vector3(posB.x, Mathf.Max(0.05f, posB.y - 0.5f), posB.z));
            SafeTeleport(b, new Vector3(posA.x, Mathf.Max(1.0f, posA.y + 0.5f), posA.z));
        }

        public static void SpawnBurst(Vector3 center, float radius, Color color, Material material)
        {
            // Substitui a antiga esfera sólida por anel de onda de choque horizontal + faíscas (ZERO bolinhas sólidas!)
            float r = Mathf.Clamp(radius * 0.85f, 0.9f, 9.5f);
            MagicWorld.Magic.Visuals.AnimeImpactFX.SpawnFlightMachRing(center + Vector3.up * 0.18f, Vector3.up, color * 1.9f, r * 0.55f);

            GameObject sparkGo = new GameObject("ArcaneBurstSparks");
            sparkGo.SetActive(false);
            sparkGo.transform.position = center;
            ParticleSystem ps = sparkGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.25f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.55f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(r * 1.4f, r * 3.0f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.45f);
            main.startColor = color;
            main.gravityModifier = 0.75f;
            main.maxParticles = 28;
            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 22) });
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = Mathf.Clamp(r * 0.22f, 0.25f, 1.5f);
            var psr = sparkGo.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.renderMode = ParticleSystemRenderMode.Stretch;
                psr.lengthScale = 2.2f;
                psr.sharedMaterial = MagicWorld.Magic.Visuals.SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
                psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }
            sparkGo.SetActive(true);
            ps.Play(true);
            Object.Destroy(sparkGo, 0.85f);
        }

        public static Vector3 ClampArena(Vector3 p)
        {
            return new Vector3(Mathf.Clamp(p.x, -18.5f, 18.5f), Mathf.Max(0.05f, p.y), Mathf.Clamp(p.z, -18.5f, 18.5f));
        }
    }
}
