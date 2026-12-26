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
        public float ScaleMultiplier = 1f;
        public float PowerMultiplier = 1f;
        public int SameElementStacks = 1;
        public FluxVisualArchetype VisualArchetype = FluxVisualArchetype.Beam;

        // 3º Círculo: Catalisador Universal + 35 Cataclismos Triplos (+ identidades exclusivas de FLUX e PENTA)
        public MagicElement CatalystElement = MagicElement.None;
        public ThirdCircleCatalyst Catalyst = ThirdCircleCatalyst.None;
        public TripleCataclysm Cataclysm = TripleCataclysm.None;
        public bool IsFluxTriple;
        public string FluxTripleName;
        public bool IsPentaTriple;
        public string PentaTripleName;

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

        // Assinaturas táticas exclusivas das 21 Fusões
        public bool BreaksShields;           // Obside, Seismos, Venenum (dano 2x em escudos/barreiras)
        public bool GroundsFlyingTargets;    // Lutum, Abyssus, Seismos (derruba magos voando)
        public bool SilencesTarget;          // Vacuus (silêncio de conjuração 1.5s)
        public bool UnquenchableManaBurn;    // Cineris (queima HP + Mana)
        public bool EmitsRhythmicPulses;     // Quasar (pulsos rítmicos de empurrão/flash em voo)
        public bool PreImpactPull;           // Stella / Collapse (puxão gravitacional antes do impacto)
        public bool AbsorbsManaOnBlock;      // Obside estruturas (converte bloqueio em Mana)

        public bool IsFusion => Fusion != ElementalFusion.None;
        public bool HasCatalyst => Catalyst != ThirdCircleCatalyst.None;
        public bool IsCataclysm => Cataclysm != TripleCataclysm.None;

        public ResolvedElementProfile CloneWithPowerScale(float powerScale)
        {
            float clamped = Mathf.Clamp(powerScale, 0.15f, 3.0f);
            return new ResolvedElementProfile
            {
                BaseElement = BaseElement,
                Fusion = Fusion,
                DisplayName = DisplayName,
                DialectWord = DialectWord,
                PrimaryColor = PrimaryColor,
                EmissiveColor = EmissiveColor,
                ManaCost = ManaCost,
                BaseSpeed = BaseSpeed,
                BaseDamage = BaseDamage * clamped,
                VoxelExplosionRadius = VoxelExplosionRadius,
                ScaleMultiplier = ScaleMultiplier,
                PowerMultiplier = PowerMultiplier * clamped,
                SameElementStacks = SameElementStacks,
                VisualArchetype = VisualArchetype,
                CatalystElement = CatalystElement,
                Catalyst = Catalyst,
                Cataclysm = Cataclysm,
                IsFluxTriple = IsFluxTriple,
                FluxTripleName = FluxTripleName,
                IsPentaTriple = IsPentaTriple,
                PentaTripleName = PentaTripleName,
                FreezesTarget = FreezesTarget,
                CreatesIce = CreatesIce,
                CreatesMud = CreatesMud,
                CreatesMagma = CreatesMagma,
                PullsObjects = PullsObjects,
                PushesTargets = PushesTargets,
                PiercesWalls = PiercesWalls,
                NegatesSpells = NegatesSpells,
                DrainsMana = DrainsMana,
                BlindsTarget = BlindsTarget,
                ReflectsProjectiles = ReflectsProjectiles,
                HighStructureDurability = HighStructureDurability,
                SplitsOnCast = SplitsOnCast,
                ChainLightning = ChainLightning,
                CorrodesBlocks = CorrodesBlocks,
                ObscuresVision = ObscuresVision,
                BreaksShields = BreaksShields,
                GroundsFlyingTargets = GroundsFlyingTargets,
                SilencesTarget = SilencesTarget,
                UnquenchableManaBurn = UnquenchableManaBurn,
                EmitsRhythmicPulses = EmitsRhythmicPulses,
                PreImpactPull = PreImpactPull,
                AbsorbsManaOnBlock = AbsorbsManaOnBlock
            };
        }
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

            int count = blueprint.circles.Count;
            if (count == 1)
            {
                MagicElement e0 = blueprint.circles[0].element != MagicElement.None ? blueprint.circles[0].element : MagicElement.Ignis;
                return GetBaseProfile(e0);
            }

            CircleCombineMode link01 = blueprint.GetLinkMode(0);
            CircleCombineMode link12 = blueprint.GetLinkMode(1);

            // Caso A: Conector 0->1 é Gatilho -> C0 é o corpo primário e C1(..C2) é sub-receita no impacto
            if (link01 == CircleCombineMode.OnHitTrigger)
            {
                MagicElement e0 = blueprint.circles[0].element != MagicElement.None ? blueprint.circles[0].element : MagicElement.Ignis;
                ResolvedElementProfile primary = GetBaseProfile(e0);

                // Calcula o custo real da sub-receita (C1 ou C1..C2 respeitando link12)
                SpellBlueprint subBp = new SpellBlueprint
                {
                    outerTrigger = OuterRingTrigger.Clavis,
                    combineMode = count >= 3 && link12 == CircleCombineMode.OnHitTrigger ? CircleCombineMode.OnHitTrigger : CircleCombineMode.Fusion
                };
                for (int i = 1; i < count; i++)
                    subBp.circles.Add(blueprint.circles[i].Clone());

                ResolvedElementProfile subProf = Resolve(subBp);
                primary.ManaCost = Mathf.Clamp(primary.ManaCost + subProf.ManaCost * 0.90f, 10f, 100f);
                return primary;
            }

            // Caso B: 3 círculos onde (C0 + C1) estão em Fusão/Empilhamento, mas C1->C2 é Gatilho!
            // Ex: (Aqua + Ventus = Glacies) -> [OnHitTrigger] -> Penta Gravis
            if (count >= 3 && link12 == CircleCombineMode.OnHitTrigger)
            {
                ResolvedElementProfile fusedPrimary = ResolveFusedRange(blueprint.circles, 0, 2);
                MagicElement e2 = blueprint.circles[2].element != MagicElement.None ? blueprint.circles[2].element : MagicElement.Ignis;
                ResolvedElementProfile tailProf = GetBaseProfile(e2);
                fusedPrimary.ManaCost = Mathf.Clamp(fusedPrimary.ManaCost + tailProf.ManaCost * 0.90f, 10f, 100f);
                return fusedPrimary;
            }

            // Caso C: Fusão / Empilhamento completo de todos os círculos (2 ou 3 círculos em Fusion)
            ResolvedElementProfile fused = ResolveFusedRange(blueprint.circles, 0, count);
            if (fused.IsCataclysm && fused.Cataclysm != TripleCataclysm.Doom)
            {
                if (blueprint.circles[0].shape == InvocationShape.Trias &&
                    blueprint.circles[0].effectMode == SpellEffectMode.Flux)
                {
                    FluxTripleRegistry.ApplyFluxIdentityToProfile(fused);
                }
                else if (blueprint.circles[0].shape == InvocationShape.Penta)
                {
                    PentaTripleRegistry.ApplyPentaIdentityToProfile(fused);
                }
            }
            return fused;
        }

        public static ResolvedElementProfile ResolveFusedRange(IReadOnlyList<MagicCircleData> circles, int startIndex, int count)
        {
            MagicElement first = MagicElement.None;
            MagicElement second = MagicElement.None;
            MagicElement third = MagicElement.None;
            int sameElementCount = 0;
            int end = Mathf.Min(circles.Count, startIndex + count);

            for (int i = startIndex; i < end; i++)
            {
                MagicElement e = circles[i].element;
                if (e == MagicElement.None) continue;
                if (first == MagicElement.None)
                {
                    first = e;
                    sameElementCount = 1;
                }
                else if (e == first)
                {
                    sameElementCount++;
                }
                else if (second == MagicElement.None)
                {
                    second = e;
                }
                else if (e != second && third == MagicElement.None)
                {
                    third = e;
                }
            }

            ResolvedElementProfile profile;
            if (first != MagicElement.None && second != MagicElement.None)
            {
                ElementalFusion fusion = ResolveFusion(first, second);
                profile = fusion != ElementalFusion.None
                    ? GetFusionProfile(fusion, first)
                    : GetBaseProfile(first);
                if (third != MagicElement.None)
                {
                    ApplyThirdCircleCatalystAndCataclysm(profile, first, second, third);
                }
                else if (count >= 3)
                {
                    profile.ScaleMultiplier = 1.25f;
                    profile.BaseDamage *= 1.18f;
                }
            }
            else
            {
                profile = GetBaseProfile(first != MagicElement.None ? first : MagicElement.Ignis);
                if (first == MagicElement.Umbra && sameElementCount >= 3)
                {
                    // COMBINAÇÃO SECRETA 6-6-6 (Umbra + Umbra + Umbra): MAGIA PROIBIDA DOOM!
                    profile.Cataclysm = TripleCataclysm.Doom;
                    profile.SameElementStacks = sameElementCount;
                    profile.DialectWord = "DOOM";
                    profile.DisplayName = "DOOM (Magia Proibida)";
                    profile.PrimaryColor = new Color(0.88f, 0.06f, 0.14f);
                    profile.EmissiveColor = profile.PrimaryColor * 3.8f;
                    profile.BaseDamage = 68f;
                    profile.VoxelExplosionRadius = 6.5f;
                    profile.ScaleMultiplier = 2.6f;
                    profile.ManaCost = 99.5f; // Consome 100% da barra de MP (tolerância float de 0.5 MP)
                    profile.BreaksShields = true;
                    profile.NegatesSpells = true;
                    profile.SilencesTarget = true;
                    profile.GroundsFlyingTargets = true;
                    profile.PullsObjects = true;
                    profile.BlindsTarget = true;
                    profile.DrainsMana = true;
                    profile.VisualArchetype = FluxVisualArchetype.Singularity;
                    return profile;
                }

                if (sameElementCount > 1)
                {
                    // Empilhamento do mesmo elemento (ex: Terra + Terra -> massa/escala/raio maiores!)
                    profile.SameElementStacks = sameElementCount;
                    profile.ScaleMultiplier = 1f + (sameElementCount - 1) * 0.45f;
                    profile.BaseDamage *= 1f + (sameElementCount - 1) * 0.40f;
                    profile.VoxelExplosionRadius *= 1f + (sameElementCount - 1) * 0.35f;
                }
            }

            int extraCircles = Mathf.Max(0, (end - startIndex) - 1);
            profile.ManaCost = Mathf.Clamp(profile.ManaCost + extraCircles * 12f, 10f, 95f);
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
                    return Make(primaryBase, fusion, "Lama", "Lutum", new Color(0.42f, 0.28f, 0.16f), 1.5f, 24f, 18f, 18f, 1.8f, mud: true, groundsFlying: true);
                case ElementalFusion.Prisma:
                    return Make(primaryBase, fusion, "Prisma", "Prisma", new Color(0.68f, 0.96f, 1.0f), 3.2f, 28f, 38f, 20f, 1.4f, splits: true, reflects: true);
                case ElementalFusion.Venenum:
                    return Make(primaryBase, fusion, "Veneno", "Venenum", new Color(0.42f, 0.95f, 0.22f), 2.6f, 26f, 22f, 24f, 2.4f, corrodes: true, drains: true, breaksShields: true);
                case ElementalFusion.Abyssus:
                    return Make(primaryBase, fusion, "Maremoto", "Abyssus", new Color(0.08f, 0.36f, 0.86f), 2.5f, 30f, 22f, 26f, 2.8f, pulls: true, pushes: true, groundsFlying: true);
                case ElementalFusion.Vulcan:
                    return Make(primaryBase, fusion, "Magma", "Vulcan", new Color(1.0f, 0.24f, 0.04f), 3.2f, 32f, 18f, 32f, 3.8f, magma: true);
                case ElementalFusion.Inferna:
                    return Make(primaryBase, fusion, "Tempestade Ígnea", "Inferna", new Color(1.0f, 0.48f, 0.12f), 3.2f, 30f, 36f, 30f, 3.4f, pushes: true);
                case ElementalFusion.Solis:
                    return Make(primaryBase, fusion, "Plasma Solar", "Solis", new Color(1.0f, 0.92f, 0.38f), 3.6f, 36f, 52f, 36f, 3.2f, pierces: true);
                case ElementalFusion.Cineris:
                    return Make(primaryBase, fusion, "Chama Negra", "Cineris", new Color(0.32f, 0.06f, 0.42f), 3.0f, 34f, 26f, 34f, 2.8f, drains: true, manaBurn: true);
                case ElementalFusion.Stella:
                    return Make(primaryBase, fusion, "Estrela / Meteoro", "Stella", new Color(1.0f, 0.62f, 0.20f), 3.6f, 38f, 26f, 38f, 4.8f, pulls: true, prePull: true);
                case ElementalFusion.Arena:
                    return Make(primaryBase, fusion, "Tempestade de Areia", "Arena", new Color(0.88f, 0.74f, 0.42f), 1.9f, 26f, 30f, 22f, 2.0f, pushes: true, blinds: true, obscures: true);
                case ElementalFusion.Crysta:
                    return Make(primaryBase, fusion, "Cristal", "Crysta", new Color(0.55f, 0.96f, 0.92f), 2.8f, 28f, 24f, 22f, 1.6f, reflects: true, highDurability: true);
                case ElementalFusion.Obside:
                    return Make(primaryBase, fusion, "Obsidiana", "Obside", new Color(0.22f, 0.14f, 0.34f), 2.0f, 30f, 16f, 24f, 1.8f, highDurability: true, breaksShields: true, absorbsMana: true);
                case ElementalFusion.Seismos:
                    return Make(primaryBase, fusion, "Sismo / Terremoto", "Seismos", new Color(0.76f, 0.46f, 0.22f), 2.2f, 34f, 20f, 30f, 4.2f, pushes: true, breaksShields: true, groundsFlying: true);
                case ElementalFusion.Fulgur:
                    return Make(primaryBase, fusion, "Relâmpago", "Fulgur", new Color(0.95f, 0.95f, 0.25f), 3.6f, 30f, 56f, 28f, 2.2f, chain: true);
                case ElementalFusion.Vacuus:
                    return Make(primaryBase, fusion, "Vácuo", "Vacuus", new Color(0.32f, 0.56f, 0.68f), 2.4f, 28f, 30f, 22f, 2.0f, pulls: true, drains: true, silences: true);
                case ElementalFusion.Vortex:
                    return Make(primaryBase, fusion, "Tornado", "Vortex", new Color(0.36f, 0.88f, 0.80f), 2.6f, 32f, 28f, 24f, 2.8f, pulls: true, pushes: true);
                case ElementalFusion.Eclipsa:
                    return Make(primaryBase, fusion, "Eclipse", "Eclipsa", new Color(0.86f, 0.72f, 1.0f), 3.2f, 30f, 34f, 22f, 1.8f, negates: true);
                case ElementalFusion.Quasar:
                    return Make(primaryBase, fusion, "Pulsar", "Quasar", new Color(0.82f, 0.92f, 1.0f), 3.6f, 34f, 40f, 28f, 3.2f, pushes: true, blinds: true, rhythmicPulses: true);
                case ElementalFusion.Nihil:
                    return Make(primaryBase, fusion, "Buraco Negro", "Nihil", new Color(0.38f, 0.08f, 0.68f), 3.4f, 40f, 18f, 34f, 4.6f, pulls: true, drains: true);
                default:
                    return GetBaseProfile(primaryBase);
            }
        }

        public static ThirdCircleCatalyst MapCatalyst(MagicElement thirdElement)
        {
            switch (thirdElement)
            {
                case MagicElement.Ignis: return ThirdCircleCatalyst.Volatile;
                case MagicElement.Aqua: return ThirdCircleCatalyst.Spread;
                case MagicElement.Terra: return ThirdCircleCatalyst.Colossal;
                case MagicElement.Ventus: return ThirdCircleCatalyst.Cyclonic;
                case MagicElement.Lux: return ThirdCircleCatalyst.Refractory;
                case MagicElement.Umbra: return ThirdCircleCatalyst.Cursed;
                case MagicElement.Gravis: return ThirdCircleCatalyst.Collapse;
                default: return ThirdCircleCatalyst.None;
            }
        }

        private static int TriMask(MagicElement a, MagicElement b, MagicElement c)
        {
            return (1 << (int)a) | (1 << (int)b) | (1 << (int)c);
        }

        private static readonly Dictionary<int, TripleCataclysm> TripleMaskToCataclysm = new Dictionary<int, TripleCataclysm>(35)
        {
            // 6 Originais
            { TriMask(MagicElement.Ignis, MagicElement.Terra, MagicElement.Gravis), TripleCataclysm.Cataclysmus },
            { TriMask(MagicElement.Aqua, MagicElement.Ventus, MagicElement.Lux), TripleCataclysm.Aurora },
            { TriMask(MagicElement.Ignis, MagicElement.Ventus, MagicElement.Lux), TripleCataclysm.Supernova },
            { TriMask(MagicElement.Umbra, MagicElement.Gravis, MagicElement.Lux), TripleCataclysm.Singularis },
            { TriMask(MagicElement.Aqua, MagicElement.Terra, MagicElement.Umbra), TripleCataclysm.Miasma },
            { TriMask(MagicElement.Terra, MagicElement.Ventus, MagicElement.Gravis), TripleCataclysm.Monolith },
            // 29 Complementares
            { TriMask(MagicElement.Aqua, MagicElement.Ignis, MagicElement.Terra), TripleCataclysm.Caldera },
            { TriMask(MagicElement.Aqua, MagicElement.Ignis, MagicElement.Ventus), TripleCataclysm.Tempestas },
            { TriMask(MagicElement.Aqua, MagicElement.Ignis, MagicElement.Lux), TripleCataclysm.Mirage },
            { TriMask(MagicElement.Aqua, MagicElement.Ignis, MagicElement.Umbra), TripleCataclysm.Sulfur },
            { TriMask(MagicElement.Aqua, MagicElement.Ignis, MagicElement.Gravis), TripleCataclysm.Hydroflare },
            { TriMask(MagicElement.Aqua, MagicElement.Terra, MagicElement.Ventus), TripleCataclysm.Avalanche },
            { TriMask(MagicElement.Aqua, MagicElement.Terra, MagicElement.Lux), TripleCataclysm.Opalis },
            { TriMask(MagicElement.Aqua, MagicElement.Terra, MagicElement.Gravis), TripleCataclysm.Tectonis },
            { TriMask(MagicElement.Aqua, MagicElement.Ventus, MagicElement.Umbra), TripleCataclysm.Noxgelu },
            { TriMask(MagicElement.Aqua, MagicElement.Ventus, MagicElement.Gravis), TripleCataclysm.Maelstrom },
            { TriMask(MagicElement.Aqua, MagicElement.Lux, MagicElement.Umbra), TripleCataclysm.Styx },
            { TriMask(MagicElement.Aqua, MagicElement.Lux, MagicElement.Gravis), TripleCataclysm.Tidalux },
            { TriMask(MagicElement.Aqua, MagicElement.Umbra, MagicElement.Gravis), TripleCataclysm.Leviathan },
            { TriMask(MagicElement.Ignis, MagicElement.Terra, MagicElement.Ventus), TripleCataclysm.Pyroclast },
            { TriMask(MagicElement.Ignis, MagicElement.Terra, MagicElement.Lux), TripleCataclysm.Vitrifica },
            { TriMask(MagicElement.Ignis, MagicElement.Terra, MagicElement.Umbra), TripleCataclysm.Tartarus },
            { TriMask(MagicElement.Ignis, MagicElement.Ventus, MagicElement.Umbra), TripleCataclysm.Cineravortex },
            { TriMask(MagicElement.Ignis, MagicElement.Ventus, MagicElement.Gravis), TripleCataclysm.Ignisfera },
            { TriMask(MagicElement.Ignis, MagicElement.Lux, MagicElement.Umbra), TripleCataclysm.Coronam },
            { TriMask(MagicElement.Ignis, MagicElement.Lux, MagicElement.Gravis), TripleCataclysm.Hypernova },
            { TriMask(MagicElement.Ignis, MagicElement.Umbra, MagicElement.Gravis), TripleCataclysm.Oblivion },
            { TriMask(MagicElement.Terra, MagicElement.Ventus, MagicElement.Lux), TripleCataclysm.Sirocco },
            { TriMask(MagicElement.Terra, MagicElement.Ventus, MagicElement.Umbra), TripleCataclysm.Desolatio },
            { TriMask(MagicElement.Terra, MagicElement.Lux, MagicElement.Umbra), TripleCataclysm.Obsilux },
            { TriMask(MagicElement.Terra, MagicElement.Lux, MagicElement.Gravis), TripleCataclysm.Astralith },
            { TriMask(MagicElement.Terra, MagicElement.Umbra, MagicElement.Gravis), TripleCataclysm.Erebus },
            { TriMask(MagicElement.Ventus, MagicElement.Lux, MagicElement.Umbra), TripleCataclysm.Noxfulgur },
            { TriMask(MagicElement.Ventus, MagicElement.Lux, MagicElement.Gravis), TripleCataclysm.Aetherstorm },
            { TriMask(MagicElement.Ventus, MagicElement.Umbra, MagicElement.Gravis), TripleCataclysm.Voidstorm }
        };

        public static TripleCataclysm ResolveTripleCataclysm(MagicElement a, MagicElement b, MagicElement c)
        {
            return TripleMaskToCataclysm.TryGetValue(TriMask(a, b, c), out TripleCataclysm cat) ? cat : TripleCataclysm.None;
        }

        private static void ApplyThirdCircleCatalystAndCataclysm(ResolvedElementProfile p, MagicElement a, MagicElement b, MagicElement third)
        {
            p.CatalystElement = third;
            p.Catalyst = MapCatalyst(third);
            p.Cataclysm = ResolveTripleCataclysm(a, b, third);

            switch (p.Catalyst)
            {
                case ThirdCircleCatalyst.Volatile:   p.BaseDamage *= 1.18f; break;
                case ThirdCircleCatalyst.Spread:     p.VoxelExplosionRadius *= 1.50f; break;
                case ThirdCircleCatalyst.Colossal:   p.ScaleMultiplier *= 1.45f; p.HighStructureDurability = true; break;
                case ThirdCircleCatalyst.Cyclonic:   p.BaseSpeed *= 1.35f; p.PushesTargets = true; break;
                case ThirdCircleCatalyst.Refractory: p.PiercesWalls = true; p.SplitsOnCast = true; break;
                case ThirdCircleCatalyst.Cursed:     p.DrainsMana = true; p.SilencesTarget = true; break;
                case ThirdCircleCatalyst.Collapse:   p.PullsObjects = true; p.PreImpactPull = true; break;
            }

            if (p.Cataclysm != TripleCataclysm.None)
            {
                p.ScaleMultiplier = Mathf.Max(p.ScaleMultiplier, 1.55f);
                p.BaseDamage *= 1.22f;
                p.ManaCost = Mathf.Clamp(p.ManaCost + 12f, 36f, 80f);
                p.DialectWord = p.Cataclysm.ToString();

                switch (p.Cataclysm)
                {
                    case TripleCataclysm.Cataclysmus:  p.DisplayName = "Cataclysmus (Meteoros de Magma)"; p.CreatesMagma = true; break;
                    case TripleCataclysm.Aurora:       p.DisplayName = "Aurora (Tempestade Glacial)"; p.FreezesTarget = true; p.CreatesIce = true; break;
                    case TripleCataclysm.Supernova:    p.DisplayName = "Supernova (Explosão Solar)"; p.BlindsTarget = true; p.PushesTargets = true; p.PrimaryColor = new Color(1.00f, 0.68f, 0.14f); break;
                    case TripleCataclysm.Singularis:   p.DisplayName = "Singularis (Eclipse Abissal)"; p.PullsObjects = true; p.NegatesSpells = true; p.BlindsTarget = true; p.PrimaryColor = new Color(0.52f, 0.14f, 0.96f); break;
                    case TripleCataclysm.Miasma:       p.DisplayName = "Miasma (Pântano Ácido)"; p.CreatesMud = true; p.CorrodesBlocks = true; p.GroundsFlyingTargets = true; break;
                    case TripleCataclysm.Monolith:     p.DisplayName = "Monolith (Tornado de Rochas)"; p.BreaksShields = true; p.PullsObjects = true; break;
                    case TripleCataclysm.Caldera:      p.DisplayName = "Caldera (Gêiser Vulcânico)"; p.CreatesMagma = true; p.ObscuresVision = true; p.PrimaryColor = new Color(1f, 0.45f, 0.15f); break;
                    case TripleCataclysm.Tempestas:    p.DisplayName = "Tempestas (Tufão Escaldante)"; p.PushesTargets = true; p.ObscuresVision = true; p.PrimaryColor = new Color(0.95f, 0.78f, 0.65f); break;
                    case TripleCataclysm.Mirage:       p.DisplayName = "Mirage (Refração Solar)"; p.BlindsTarget = true; p.SplitsOnCast = true; p.PrimaryColor = new Color(0.85f, 0.98f, 1f); break;
                    case TripleCataclysm.Sulfur:       p.DisplayName = "Sulfur (Névoa de Enxofre)"; p.UnquenchableManaBurn = true; p.CorrodesBlocks = true; p.PrimaryColor = new Color(0.68f, 0.85f, 0.12f); break;
                    case TripleCataclysm.Hydroflare:   p.DisplayName = "Hydroflare (Colapso Hidrotermal)"; p.PullsObjects = true; p.ObscuresVision = true; p.PrimaryColor = new Color(0.35f, 0.85f, 1f); break;
                    case TripleCataclysm.Avalanche:    p.DisplayName = "Avalanche (Avalanche Glacial)"; p.FreezesTarget = true; p.GroundsFlyingTargets = true; p.PrimaryColor = new Color(0.72f, 0.92f, 1f); break;
                    case TripleCataclysm.Opalis:       p.DisplayName = "Opalis (Recife de Cristal)"; p.ReflectsProjectiles = true; p.HighStructureDurability = true; p.PrimaryColor = new Color(0.55f, 1f, 0.95f); break;
                    case TripleCataclysm.Tectonis:     p.DisplayName = "Tectonis (Fossa Abissal)"; p.GroundsFlyingTargets = true; p.CreatesMud = true; p.BreaksShields = true; p.PrimaryColor = new Color(0.18f, 0.48f, 0.82f); break;
                    case TripleCataclysm.Noxgelu:      p.DisplayName = "Noxgelu (Nevasca Sombria)"; p.FreezesTarget = true; p.SilencesTarget = true; p.BlindsTarget = true; p.PrimaryColor = new Color(0.45f, 0.35f, 0.95f); break;
                    case TripleCataclysm.Maelstrom:    p.DisplayName = "Maelstrom (Redemoinho Oceânico)"; p.PullsObjects = true; p.GroundsFlyingTargets = true; p.PrimaryColor = new Color(0.12f, 0.65f, 0.95f); break;
                    case TripleCataclysm.Styx:         p.DisplayName = "Styx (Maré do Eclipse)"; p.NegatesSpells = true; p.DrainsMana = true; p.PrimaryColor = new Color(0.42f, 0.25f, 0.78f); break;
                    case TripleCataclysm.Tidalux:      p.DisplayName = "Tidalux (Maré Pulsar)"; p.EmitsRhythmicPulses = true; p.PushesTargets = true; p.PrimaryColor = new Color(0.55f, 0.92f, 1f); break;
                    case TripleCataclysm.Leviathan:    p.DisplayName = "Leviathan (Abismo Devorador)"; p.PullsObjects = true; p.GroundsFlyingTargets = true; p.DrainsMana = true; p.PrimaryColor = new Color(0.10f, 0.18f, 0.65f); break;
                    case TripleCataclysm.Pyroclast:    p.DisplayName = "Pyroclast (Nuvem Piroclástica)"; p.PushesTargets = true; p.BlindsTarget = true; p.CreatesMagma = true; p.PrimaryColor = new Color(1f, 0.35f, 0.08f); break;
                    case TripleCataclysm.Vitrifica:    p.DisplayName = "Vitrifica (Forja Solar)"; p.PiercesWalls = true; p.CreatesMagma = true; p.PrimaryColor = new Color(1f, 0.86f, 0.35f); break;
                    case TripleCataclysm.Tartarus:     p.DisplayName = "Tartarus (Fenda de Obsidiana)"; p.BreaksShields = true; p.UnquenchableManaBurn = true; p.CreatesMagma = true; p.PrimaryColor = new Color(0.85f, 0.14f, 0.32f); break;
                    case TripleCataclysm.Cineravortex: p.DisplayName = "Cineravortex (Tornado Chama Negra)"; p.UnquenchableManaBurn = true; p.SilencesTarget = true; p.PrimaryColor = new Color(0.75f, 0.08f, 0.35f); break;
                    case TripleCataclysm.Ignisfera:    p.DisplayName = "Ignisfera (Vórtice Estelar)"; p.PullsObjects = true; p.PushesTargets = true; p.PrimaryColor = new Color(1f, 0.55f, 0.12f); break;
                    case TripleCataclysm.Coronam:      p.DisplayName = "Coronam (Eclipse de Chamas Negras)"; p.NegatesSpells = true; p.UnquenchableManaBurn = true; p.PrimaryColor = new Color(0.28f, 0.04f, 0.44f); break;
                    case TripleCataclysm.Hypernova:    p.DisplayName = "Hypernova (Estrela Colapsante)"; p.PullsObjects = true; p.BlindsTarget = true; p.PrimaryColor = new Color(0.56f, 0.88f, 1.00f); break;
                    case TripleCataclysm.Oblivion:     p.DisplayName = "Oblivion (Buraco Negro Ígneo)"; p.PullsObjects = true; p.UnquenchableManaBurn = true; p.PrimaryColor = new Color(0.92f, 0.12f, 0.52f); break;
                    case TripleCataclysm.Sirocco:      p.DisplayName = "Sirocco (Tempestade Elétrica Areia)"; p.ChainLightning = true; p.BlindsTarget = true; p.PrimaryColor = new Color(0.95f, 0.82f, 0.42f); break;
                    case TripleCataclysm.Desolatio:    p.DisplayName = "Desolatio (Tempestade Obsidiana)"; p.BreaksShields = true; p.SilencesTarget = true; p.BlindsTarget = true; p.PrimaryColor = new Color(0.42f, 0.18f, 0.62f); break;
                    case TripleCataclysm.Obsilux:      p.DisplayName = "Obsilux (Selo Prismático Sombrio)"; p.NegatesSpells = true; p.ReflectsProjectiles = true; p.PrimaryColor = new Color(0.72f, 0.52f, 1f); break;
                    case TripleCataclysm.Astralith:    p.DisplayName = "Astralith (Meteoro de Cristal)"; p.PullsObjects = true; p.BreaksShields = true; p.PrimaryColor = new Color(0.55f, 0.98f, 1f); break;
                    case TripleCataclysm.Erebus:       p.DisplayName = "Erebus (Colapso de Obsidiana)"; p.PullsObjects = true; p.BreaksShields = true; p.GroundsFlyingTargets = true; p.PrimaryColor = new Color(0.32f, 0.10f, 0.55f); break;
                    case TripleCataclysm.Noxfulgur:    p.DisplayName = "Noxfulgur (Relâmpago do Eclipse)"; p.ChainLightning = true; p.NegatesSpells = true; p.SilencesTarget = true; p.PrimaryColor = new Color(0.58f, 0.42f, 1f); break;
                    case TripleCataclysm.Aetherstorm:  p.DisplayName = "Aetherstorm (Tornado de Relâmpagos)"; p.ChainLightning = true; p.PullsObjects = true; p.PrimaryColor = new Color(0.42f, 0.82f, 1f); break;
                    case TripleCataclysm.Voidstorm:    p.DisplayName = "Voidstorm (Furacão do Vazio)"; p.PullsObjects = true; p.SilencesTarget = true; p.DrainsMana = true; p.PrimaryColor = new Color(0.45f, 0.18f, 0.95f); break;
                }
                p.EmissiveColor = p.PrimaryColor * 3.8f;
            }
            else if (p.Catalyst != ThirdCircleCatalyst.None)
            {
                p.DialectWord = $"{p.DialectWord} [{third}]";
                p.DisplayName = $"{p.DisplayName} ({p.Catalyst})";
            }
        }

        private static ResolvedElementProfile Make(
            MagicElement baseElem, ElementalFusion fusion, string name, string dialect, Color col, float hdrMult,
            float mana, float speed, float dmg, float radius,
            bool freezes = false, bool ice = false, bool mud = false, bool magma = false,
            bool pulls = false, bool pushes = false, bool pierces = false, bool negates = false,
            bool drains = false, bool blinds = false, bool reflects = false, bool highDurability = false,
            bool splits = false, bool chain = false, bool corrodes = false, bool obscures = false,
            bool breaksShields = false, bool groundsFlying = false, bool silences = false,
            bool manaBurn = false, bool rhythmicPulses = false, bool prePull = false, bool absorbsMana = false)
        {
            return new ResolvedElementProfile
            {
                BaseElement = baseElem,
                Fusion = fusion,
                VisualArchetype = ResolveFluxArchetype(baseElem, fusion),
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
                ObscuresVision = obscures,
                BreaksShields = breaksShields,
                GroundsFlyingTargets = groundsFlying,
                SilencesTarget = silences,
                UnquenchableManaBurn = manaBurn,
                EmitsRhythmicPulses = rhythmicPulses,
                PreImpactPull = prePull,
                AbsorbsManaOnBlock = absorbsMana
            };
        }
        public static FluxVisualArchetype ResolveFluxArchetype(MagicElement baseElem, ElementalFusion fusion)
        {
            if (fusion != ElementalFusion.None)
            {
                switch (fusion)
                {
                    // Beam: Solis, Fulgur, Quasar, Prisma
                    case ElementalFusion.Solis:
                    case ElementalFusion.Fulgur:
                    case ElementalFusion.Quasar:
                    case ElementalFusion.Prisma:
                        return FluxVisualArchetype.Beam;

                    // Vortex: Vortex, Inferna, Arena, Abyssus
                    case ElementalFusion.Vortex:
                    case ElementalFusion.Inferna:
                    case ElementalFusion.Arena:
                    case ElementalFusion.Abyssus:
                        return FluxVisualArchetype.Vortex;

                    // Storm: Glacies, Nebula, Venenum, Cineris, Lutum
                    case ElementalFusion.Glacies:
                    case ElementalFusion.Nebula:
                    case ElementalFusion.Venenum:
                    case ElementalFusion.Cineris:
                    case ElementalFusion.Lutum:
                        return FluxVisualArchetype.Storm;

                    // Singularity: Nihil, Vacuus, Eclipsa
                    case ElementalFusion.Nihil:
                    case ElementalFusion.Vacuus:
                    case ElementalFusion.Eclipsa:
                        return FluxVisualArchetype.Singularity;

                    // Eruption: Vulcan, Crysta, Obside, Seismos, Stella
                    case ElementalFusion.Vulcan:
                    case ElementalFusion.Crysta:
                    case ElementalFusion.Obside:
                    case ElementalFusion.Seismos:
                    case ElementalFusion.Stella:
                        return FluxVisualArchetype.Eruption;
                }
            }

            switch (baseElem)
            {
                case MagicElement.Ventus: return FluxVisualArchetype.Vortex;
                case MagicElement.Aqua:   return FluxVisualArchetype.Storm;
                case MagicElement.Gravis:
                case MagicElement.Umbra:  return FluxVisualArchetype.Singularity;
                case MagicElement.Terra:  return FluxVisualArchetype.Eruption;
                default:                  return FluxVisualArchetype.Beam; // Lux, Ignis
            }
        }
    }
}
