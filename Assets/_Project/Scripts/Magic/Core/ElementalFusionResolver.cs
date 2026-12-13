using System;
using System.Collections.Generic;
using UnityEngine;

namespace MagicWorld.Magic.Core
{
    public sealed class ResolvedElementProfile
    {
        public MagicElement BaseElement;
        public ElementalFusion Fusion;
        public string DisplayName;
        public string DialectWord;
        public Color PrimaryColor;
        public Color EmissiveColor; // HDR para Bloom
        public float ManaCost;
        public float BaseSpeed;
        public float BaseDamage;
        public float VoxelExplosionRadius;

        // Flags físicas oficiais
        public bool FreezesTarget;
        public bool CreatesIce;
        public bool CreatesMud;
        public bool CreatesMagma;
        public bool PullsObjects;
        public bool PushesTargets;
        public bool PiercesWalls;
        public bool NegatesSpells;
        public bool DrainsMana;
        public bool BlindsTarget;
        public bool ReflectsProjectiles;
        public bool HighStructureDurability;
        public bool SplitsOnCast;
        public bool ChainLightning;
        public bool CorrodesBlocks;
        public bool ObscuresVision;

        public bool IsFusion => Fusion != ElementalFusion.None;
    }

    /// <summary>
    /// Resolvedor determinístico e ordem-independente das 21 Fusões Elementais + 7 Elementos Base
    /// conforme MAGIC_SYSTEM_REFERENCE.md.
    /// </summary>
    public static class ElementalFusionResolver
    {
        private readonly struct PairKey : IEquatable<PairKey>
        {
            public readonly MagicElement A;
            public readonly MagicElement B;

            public PairKey(MagicElement e1, MagicElement e2)
            {
                if ((int)e1 <= (int)e2) { A = e1; B = e2; }
                else { A = e2; B = e1; }
            }

            public bool Equals(PairKey other) => A == other.A && B == other.B;
            public override bool Equals(object obj) => obj is PairKey p && Equals(p);
            public override int GetHashCode() => ((int)A * 31) ^ (int)B;
        }

        private static readonly Dictionary<PairKey, ElementalFusion> PairToFusion = new Dictionary<PairKey, ElementalFusion>
        {
            { new PairKey(MagicElement.Aqua, MagicElement.Ventus), ElementalFusion.Glacies },
            { new PairKey(MagicElement.Aqua, MagicElement.Ignis), ElementalFusion.Nebula },
            { new PairKey(MagicElement.Aqua, MagicElement.Terra), ElementalFusion.Lutum },
            { new PairKey(MagicElement.Aqua, MagicElement.Lux), ElementalFusion.Prisma },
            { new PairKey(MagicElement.Aqua, MagicElement.Umbra), ElementalFusion.Venenum },
            { new PairKey(MagicElement.Aqua, MagicElement.Gravis), ElementalFusion.Abyssus },

            { new PairKey(MagicElement.Ignis, MagicElement.Terra), ElementalFusion.Vulcan },
            { new PairKey(MagicElement.Ignis, MagicElement.Ventus), ElementalFusion.Inferna },
            { new PairKey(MagicElement.Ignis, MagicElement.Lux), ElementalFusion.Solis },
            { new PairKey(MagicElement.Ignis, MagicElement.Umbra), ElementalFusion.Cineris },
            { new PairKey(MagicElement.Ignis, MagicElement.Gravis), ElementalFusion.Stella },

            { new PairKey(MagicElement.Terra, MagicElement.Ventus), ElementalFusion.Arena },
            { new PairKey(MagicElement.Terra, MagicElement.Lux), ElementalFusion.Crysta },
            { new PairKey(MagicElement.Terra, MagicElement.Umbra), ElementalFusion.Obside },
            { new PairKey(MagicElement.Terra, MagicElement.Gravis), ElementalFusion.Seismos },

            { new PairKey(MagicElement.Ventus, MagicElement.Lux), ElementalFusion.Fulgur },
            { new PairKey(MagicElement.Ventus, MagicElement.Umbra), ElementalFusion.Vacuus },
            { new PairKey(MagicElement.Ventus, MagicElement.Gravis), ElementalFusion.Vortex },

            { new PairKey(MagicElement.Lux, MagicElement.Umbra), ElementalFusion.Eclipsa },
            { new PairKey(MagicElement.Lux, MagicElement.Gravis), ElementalFusion.Quasar },

            { new PairKey(MagicElement.Umbra, MagicElement.Gravis), ElementalFusion.Nihil }
        };

        private static readonly Dictionary<ElementalFusion, (MagicElement a, MagicElement b)> FusionToPair =
            BuildReverseTable();

        private static Dictionary<ElementalFusion, (MagicElement, MagicElement)> BuildReverseTable()
        {
            var dict = new Dictionary<ElementalFusion, (MagicElement, MagicElement)>(PairToFusion.Count);
            foreach (KeyValuePair<PairKey, ElementalFusion> kvp in PairToFusion)
                dict[kvp.Value] = (kvp.Key.A, kvp.Key.B);
            return dict;
        }

        public static ElementalFusion ResolveFusion(MagicElement a, MagicElement b)
        {
            if (a == MagicElement.None || b == MagicElement.None || a == b)
                return ElementalFusion.None;
            return PairToFusion.TryGetValue(new PairKey(a, b), out ElementalFusion f) ? f : ElementalFusion.None;
        }

        public static bool TryGetFusionComponents(ElementalFusion fusion, out MagicElement a, out MagicElement b)
        {
            if (FusionToPair.TryGetValue(fusion, out var pair))
            {
                a = pair.a;
                b = pair.b;
                return true;
            }
            a = MagicElement.None;
            b = MagicElement.None;
            return false;
        }

        public static ResolvedElementProfile Resolve(SpellBlueprint blueprint)
        {
            if (blueprint == null || blueprint.IsEmpty)
                return GetBaseProfile(MagicElement.Ignis);

            // Em modo OnHitTrigger (estilo Noita), cada círculo mantém seu próprio elemento e soma o custo de MP total
            if (blueprint.combineMode == CircleCombineMode.OnHitTrigger && blueprint.circles.Count >= 2)
            {
                ResolvedElementProfile primary = GetBaseProfile(blueprint.circles[0].element != MagicElement.None ? blueprint.circles[0].element : MagicElement.Ignis);
                float totalMana = primary.ManaCost;
                for (int i = 1; i < blueprint.circles.Count; i++)
                {
                    ResolvedElementProfile sub = GetBaseProfile(blueprint.circles[i].element != MagicElement.None ? blueprint.circles[i].element : MagicElement.Ignis);
                    totalMana += sub.ManaCost * 0.85f;
                }
                primary.ManaCost = totalMana;
                return primary;
            }

            MagicElement first = MagicElement.None;
            MagicElement second = MagicElement.None;

            for (int i = 0; i < blueprint.circles.Count; i++)
            {
                MagicElement e = blueprint.circles[i].element;
                if (e == MagicElement.None) continue;
                if (first == MagicElement.None) first = e;
                else if (e != first && second == MagicElement.None) { second = e; break; }
            }

            ResolvedElementProfile profile;
            if (first != MagicElement.None && second != MagicElement.None)
            {
                ElementalFusion fusion = ResolveFusion(first, second);
                profile = fusion != ElementalFusion.None
                    ? GetFusionProfile(fusion, first)
                    : GetBaseProfile(first);
            }
            else
            {
                profile = GetBaseProfile(first != MagicElement.None ? first : MagicElement.Ignis);
            }

            // Custo de MP escala com número de círculos e interligação
            int extraCircles = Mathf.Max(0, blueprint.circles.Count - 1);
            profile.ManaCost = Mathf.Clamp(profile.ManaCost + extraCircles * 10f + (blueprint.isLinked && extraCircles > 0 ? 5f : 0f), 10f, 95f);
            return profile;
        }

        public static ResolvedElementProfile GetBaseProfile(MagicElement element)
        {
            switch (element)
            {
                case MagicElement.Aqua:
                    return Make(element, ElementalFusion.None, "Água", "Aqua", new Color(0.16f, 0.72f, 1.0f), 2.2f, 16f, 22f, 16f, 1.4f, pushes: true);
                case MagicElement.Ignis:
                    return Make(element, ElementalFusion.None, "Fogo", "Ignis", new Color(1.0f, 0.36f, 0.10f), 2.8f, 18f, 24f, 24f, 2.6f);
                case MagicElement.Terra:
                    return Make(element, ElementalFusion.None, "Terra", "Terra", new Color(0.68f, 0.50f, 0.28f), 1.6f, 18f, 18f, 22f, 2.2f, pushes: true, highDurability: true);
                case MagicElement.Ventus:
                    return Make(element, ElementalFusion.None, "Vento", "Ventus", new Color(0.32f, 0.96f, 0.62f), 2.2f, 14f, 34f, 14f, 1.2f, pushes: true);
                case MagicElement.Lux:
                    return Make(element, ElementalFusion.None, "Luz", "Lux", new Color(1.0f, 0.94f, 0.56f), 3.0f, 20f, 48f, 18f, 1.2f, blinds: true);
                case MagicElement.Umbra:
                    return Make(element, ElementalFusion.None, "Trevas", "Umbra", new Color(0.46f, 0.14f, 0.72f), 2.5f, 20f, 24f, 20f, 1.6f, drains: true, blinds: true);
                case MagicElement.Gravis:
                    return Make(element, ElementalFusion.None, "Gravidade", "Gravis", new Color(0.60f, 0.28f, 1.0f), 2.6f, 22f, 20f, 18f, 2.4f, pulls: true);
                default:
                    return Make(MagicElement.Ignis, ElementalFusion.None, "Arcano", "Ignis", new Color(0.30f, 0.85f, 1.0f), 2.2f, 15f, 24f, 16f, 1.5f);
            }
        }

        public static ResolvedElementProfile GetFusionProfile(ElementalFusion fusion, MagicElement primaryBase = MagicElement.None)
        {
            switch (fusion)
            {
                case ElementalFusion.Glacies:
                    return Make(primaryBase, fusion, "Gelo", "Glacies", new Color(0.45f, 0.92f, 1.0f), 2.8f, 26f, 28f, 22f, 1.8f, freezes: true, ice: true);
                case ElementalFusion.Nebula:
                    return Make(primaryBase, fusion, "Vapor", "Nebula", new Color(0.84f, 0.90f, 0.96f), 2.0f, 24f, 20f, 18f, 1.6f, pushes: true, obscures: true);
                case ElementalFusion.Lutum:
                    return Make(primaryBase, fusion, "Lama", "Lutum", new Color(0.42f, 0.28f, 0.16f), 1.5f, 24f, 18f, 18f, 1.8f, mud: true);
                case ElementalFusion.Prisma:
                    return Make(primaryBase, fusion, "Prisma", "Prisma", new Color(0.68f, 0.96f, 1.0f), 3.2f, 28f, 38f, 20f, 1.4f, splits: true);
                case ElementalFusion.Venenum:
                    return Make(primaryBase, fusion, "Veneno", "Venenum", new Color(0.42f, 0.95f, 0.22f), 2.6f, 26f, 22f, 24f, 2.4f, corrodes: true, drains: true);
                case ElementalFusion.Abyssus:
                    return Make(primaryBase, fusion, "Maremoto", "Abyssus", new Color(0.08f, 0.36f, 0.86f), 2.5f, 30f, 22f, 26f, 2.8f, pulls: true, pushes: true);
                case ElementalFusion.Vulcan:
                    return Make(primaryBase, fusion, "Magma", "Vulcan", new Color(1.0f, 0.24f, 0.04f), 3.2f, 32f, 18f, 32f, 3.8f, magma: true);
                case ElementalFusion.Inferna:
                    return Make(primaryBase, fusion, "Tempestade Ígnea", "Inferna", new Color(1.0f, 0.48f, 0.12f), 3.2f, 30f, 36f, 30f, 3.4f, pushes: true);
                case ElementalFusion.Solis:
                    return Make(primaryBase, fusion, "Plasma Solar", "Solis", new Color(1.0f, 0.92f, 0.38f), 3.6f, 36f, 52f, 36f, 3.2f, pierces: true);
                case ElementalFusion.Cineris:
                    return Make(primaryBase, fusion, "Chama Negra", "Cineris", new Color(0.32f, 0.06f, 0.42f), 3.0f, 34f, 26f, 34f, 2.8f, drains: true);
                case ElementalFusion.Stella:
                    return Make(primaryBase, fusion, "Estrela / Meteoro", "Stella", new Color(1.0f, 0.62f, 0.20f), 3.6f, 38f, 26f, 38f, 4.8f, pulls: true);
                case ElementalFusion.Arena:
                    return Make(primaryBase, fusion, "Tempestade de Areia", "Arena", new Color(0.88f, 0.74f, 0.42f), 1.9f, 26f, 30f, 22f, 2.0f, pushes: true, blinds: true, obscures: true);
                case ElementalFusion.Crysta:
                    return Make(primaryBase, fusion, "Cristal", "Crysta", new Color(0.55f, 0.96f, 0.92f), 2.8f, 28f, 24f, 22f, 1.6f, reflects: true, highDurability: true);
                case ElementalFusion.Obside:
                    return Make(primaryBase, fusion, "Obsidiana", "Obside", new Color(0.22f, 0.14f, 0.34f), 2.0f, 30f, 16f, 24f, 1.8f, highDurability: true);
                case ElementalFusion.Seismos:
                    return Make(primaryBase, fusion, "Sismo / Terremoto", "Seismos", new Color(0.76f, 0.46f, 0.22f), 2.2f, 34f, 20f, 30f, 4.2f, pushes: true);
                case ElementalFusion.Fulgur:
                    return Make(primaryBase, fusion, "Relâmpago", "Fulgur", new Color(0.95f, 0.95f, 0.25f), 3.6f, 30f, 56f, 28f, 2.2f, chain: true);
                case ElementalFusion.Vacuus:
                    return Make(primaryBase, fusion, "Vácuo", "Vacuus", new Color(0.32f, 0.56f, 0.68f), 2.4f, 28f, 30f, 22f, 2.0f, pulls: true, drains: true);
                case ElementalFusion.Vortex:
                    return Make(primaryBase, fusion, "Tornado", "Vortex", new Color(0.36f, 0.88f, 0.80f), 2.6f, 32f, 28f, 24f, 2.8f, pulls: true, pushes: true);
                case ElementalFusion.Eclipsa:
                    return Make(primaryBase, fusion, "Eclipse", "Eclipsa", new Color(0.86f, 0.72f, 1.0f), 3.2f, 30f, 34f, 22f, 1.8f, negates: true);
                case ElementalFusion.Quasar:
                    return Make(primaryBase, fusion, "Pulsar", "Quasar", new Color(0.82f, 0.92f, 1.0f), 3.6f, 34f, 40f, 28f, 3.2f, pushes: true, blinds: true);
                case ElementalFusion.Nihil:
                    return Make(primaryBase, fusion, "Buraco Negro", "Nihil", new Color(0.38f, 0.08f, 0.68f), 3.4f, 40f, 18f, 34f, 4.6f, pulls: true, drains: true);
                default:
                    return GetBaseProfile(primaryBase);
            }
        }

        private static ResolvedElementProfile Make(
            MagicElement baseElem, ElementalFusion fusion, string name, string dialect, Color col, float hdrMult,
            float mana, float speed, float dmg, float radius,
            bool freezes = false, bool ice = false, bool mud = false, bool magma = false,
            bool pulls = false, bool pushes = false, bool pierces = false, bool negates = false,
            bool drains = false, bool blinds = false, bool reflects = false, bool highDurability = false,
            bool splits = false, bool chain = false, bool corrodes = false, bool obscures = false)
        {
            return new ResolvedElementProfile
            {
                BaseElement = baseElem,
                Fusion = fusion,
                DisplayName = name,
                DialectWord = dialect,
                PrimaryColor = col,
                EmissiveColor = col * hdrMult,
                ManaCost = mana,
                BaseSpeed = speed,
                BaseDamage = dmg,
                VoxelExplosionRadius = radius,
                FreezesTarget = freezes,
                CreatesIce = ice,
                CreatesMud = mud,
                CreatesMagma = magma,
                PullsObjects = pulls,
                PushesTargets = pushes,
                PiercesWalls = pierces,
                NegatesSpells = negates,
                DrainsMana = drains,
                BlindsTarget = blinds,
                ReflectsProjectiles = reflects,
                HighStructureDurability = highDurability,
                SplitsOnCast = splits,
                ChainLightning = chain,
                CorrodesBlocks = corrodes,
                ObscuresVision = obscures
            };
        }
    }
}
