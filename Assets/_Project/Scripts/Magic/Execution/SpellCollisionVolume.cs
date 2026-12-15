using System;
using MagicWorld.ArcaneLanguage;
using MagicWorld.Core;
using MagicWorld.Magic.Core;
using MagicWorld.Networking;
using MagicWorld.VoxelWorld;
using UnityEngine;

namespace MagicWorld.Magic.Execution
{
    /// <summary>
    /// Volume de colisão dedicado na layer SpellCollider para interações Magia x Magia:
    /// - Detona armadilhas Porta ao colidir
    /// - Eclipsa (Lux + Umbra) anula/dissipa magias inimigas
    /// - Crysta (Terra + Luz) reflete projéteis inimigos
    /// - Elementos combináveis/opostos (ex: Aqua vs Ignis -> explosão Nebula) geram reação sem loop infinito (HasCollided).
    /// </summary>
    public sealed class SpellCollisionVolume : MonoBehaviour
    {
        public const string SpellLayerName = "SpellCollider";

        public SpellBlueprint Blueprint { get; private set; }
        public ResolvedElementProfile Profile { get; private set; }
        public CombatantIdentity Owner { get; private set; }
        public bool IsArmedTrap { get; set; }
        public bool HasCollided { get; private set; }

        public event Action<SpellCollisionVolume> OnSpellCollided;

        public void Initialize(SpellBlueprint bp, ResolvedElementProfile profile, CombatantIdentity owner, bool isTrap = false)
        {
            Blueprint = bp;
            Profile = profile;
            Owner = owner;
            IsArmedTrap = isTrap;
            HasCollided = false;

            int spellLayer = LayerMask.NameToLayer(SpellLayerName);
            if (spellLayer >= 0) gameObject.layer = spellLayer;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (HasCollided || other == null) return;
            SpellCollisionVolume otherSpell = other.GetComponent<SpellCollisionVolume>();
            if (otherSpell == null || otherSpell == this || otherSpell.HasCollided) return;

            // Resolução autoritativa no Host (evita reações duplicadas em rede)
            if (!NetworkAuthorityContext.IsAuthoritative) return;

            // 1. Se qualquer uma for armadilha Porta, detona imediatamente!
            if (IsArmedTrap)
            {
                HasCollided = true;
                OnSpellCollided?.Invoke(otherSpell);
                return;
            }
            if (otherSpell.IsArmedTrap)
            {
                otherSpell.TriggerTrapFromSpell(this);
                return;
            }

            // Ignora colisão entre duas magias do mesmo conjurador
            if (Owner != null && otherSpell.Owner == Owner) return;

            // 2. Eclipsa (Lux + Umbra) anula a magia adversária!
            if (Profile != null && Profile.NegatesSpells)
            {
                otherSpell.HasCollided = true;
                ArcaneCombatUtils.SpawnBurst(otherSpell.transform.position, 2.8f, Profile.PrimaryColor, null);
                Destroy(otherSpell.gameObject);
                return;
            }

            // 3. Crysta (Terra + Luz) reflete projéteis inimigos!
            if (Profile != null && Profile.ReflectsProjectiles)
            {
                Rigidbody rb = otherSpell.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    rb.linearVelocity = -rb.linearVelocity;
                    ArcaneCombatUtils.SpawnBurst(otherSpell.transform.position, 1.8f, Profile.PrimaryColor, null);
                }
                return;
            }

            // 4. Reação elemental entre duas magias opostas/combináveis (Química de Mundo: Ignis + Aqua/Glacies -> Nuvem de Vapor Nebula)
            if (Profile != null && otherSpell.Profile != null)
            {
                bool isThermalSteamClash =
                    (IsFireProfile(Profile) && IsWaterOrIceProfile(otherSpell.Profile)) ||
                    (IsWaterOrIceProfile(Profile) && IsFireProfile(otherSpell.Profile));

                if (isThermalSteamClash)
                {
                    HasCollided = true;
                    otherSpell.HasCollided = true;
                    Vector3 mid = (transform.position + otherSpell.transform.position) * 0.5f;
                    SpawnSteamCloudVisual(mid, radius: 4.2f, duration: 4.5f);
                    OnSpellCollided?.Invoke(otherSpell);
                    Destroy(otherSpell.gameObject);
                    Destroy(gameObject);
                    return;
                }

                ElementalFusion clash = ElementalFusionResolver.ResolveFusion(Profile.BaseElement, otherSpell.Profile.BaseElement);
                if (clash != ElementalFusion.None)
                {
                    HasCollided = true;
                    otherSpell.HasCollided = true;
                    ResolvedElementProfile reactionProf = ElementalFusionResolver.GetFusionProfile(clash);
                    Vector3 mid = (transform.position + otherSpell.transform.position) * 0.5f;
                    ArcaneCombatUtils.SpawnBurst(mid, 3.6f, reactionProf.PrimaryColor, null);
                    VoxelWorldManager.Instance?.ExplodeRadius(mid, Mathf.Min(3.0f, reactionProf.VoxelExplosionRadius), 0.35f);
                    OnSpellCollided?.Invoke(otherSpell);
                    Destroy(otherSpell.gameObject);
                    Destroy(gameObject);
                }
            }
        }

        private static bool IsFireProfile(ResolvedElementProfile p)
        {
            return p != null && (p.BaseElement == MagicElement.Ignis || p.CreatesMagma || p.Fusion == ElementalFusion.Inferna || p.Fusion == ElementalFusion.Solis);
        }

        private static bool IsWaterOrIceProfile(ResolvedElementProfile p)
        {
            return p != null && (p.BaseElement == MagicElement.Aqua || p.FreezesTarget || p.Fusion == ElementalFusion.Glacies);
        }

        public static GameObject SpawnSteamCloudVisual(Vector3 center, float radius = 4.2f, float duration = 4.5f)
        {
            GameObject steam = new GameObject("NebulaSteamCloud");
            steam.transform.position = center;
            steam.AddComponent<MagicWorld.World.EnvironmentalCloudTag>();

            ParticleSystem ps = steam.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(radius * 0.45f, radius * 0.80f);
            main.startColor = new Color(0.88f, 0.93f, 0.98f, 0.52f);
            main.maxParticles = 32;

            var em = ps.emission;
            em.rateOverTime = 16f;

            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = radius * 0.55f;

            ParticleSystemRenderer psr = steam.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = MagicWorld.Magic.Visuals.SpellElementFlyweight.GetSharedParticlesMaterial(additive: false);
            }

            Destroy(steam, duration);
            return steam;
        }

        public void TriggerTrapFromSpell(SpellCollisionVolume incoming)
        {
            if (HasCollided) return;
            HasCollided = true;
            OnSpellCollided?.Invoke(incoming);
        }
    }
}
