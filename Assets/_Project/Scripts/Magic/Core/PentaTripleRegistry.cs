using System.Collections.Generic;
using MagicWorld.World;
using UnityEngine;

namespace MagicWorld.Magic.Core
{
    /// <summary>Silhueta 3D do colosso que desce do céu em PENTA + CADO.</summary>
    public enum PentaCadoDropVisual : byte
    {
        MagmaMeteor = 0,       // Meteoro vulcânico facetado com rachaduras HDR e rastro ígneo
        GiantIceberg = 1,      // Glaciar / bloco de cristais de gelo agrupados
        CelestialSpear = 2,    // Espada / Lança gigante vertical de luz ou energia
        BlackHoleMoon = 3,     // Esfera negra absoluta (SingularityCore) + disco de acreção + lente
        ViscousBomb = 4,       // Esfera fluida/viscosa colossal (lama, ácido, vapor, água abissal)
        TitanicLightning = 5,  // Relâmpago titânico descendo do portal celeste
        FloatingMountain = 6,  // Montanha / bloco colossal de rocha ou arenito giratório
        CrystalCathedral = 7   // Candelabro / monólito de cristais ou obsidiana afiada
    }

    /// <summary>Estilo visual dos impactos múltiplos na chuva de PENTA + PULSUS.</summary>
    public enum PentaRainDropStyle : byte
    {
        Meteors = 0,            // Rochas/meteoros flamejantes caindo em ângulo
        IceLances = 1,          // Estacas afiadas de gelo congelando o solo
        LightningBolts = 2,     // Relâmpagos verticais ziguezagueantes caindo da nuvem
        MicroSingularities = 3, // Micro-buracos negros implosivos puxando alvos
        LightSpears = 4,        // Lanças/raios luminosos verticais de alta velocidade
        AcidSludge = 5,         // Gotas grossas de lama/ácido/vapor pintando o terreno
        ObsidianBlades = 6,     // Lâminas/obeliscos de obsidiana ou cristal cravando no chão
        FlameEmbers = 7         // Bolas de fogo / chamas negras / brasas ciclônicas
    }

    /// <summary>Especificação completa de qualquer PENTA (Solo, Duplo ou Triplo) nos 4 modos.</summary>
    public sealed class PentaSpec
    {
        public TripleCataclysm Key;
        public int CircleTier = 3;
        public string PentaName;
        public string Subtitle;
        public FluxVisualArchetype DomainArchetype;
        public PentaCadoDropVisual CadoVisual;
        public PentaRainDropStyle RainStyle;
        public Color PrimaryColor;
        public Color SecondaryColor;
        public SurfaceState SurfacePaint = SurfaceState.Normal;
        public float RadiusMultiplier = 1.0f;
        public bool HasLensing;
        public bool HasDispelRing;
        public bool HasLightningInsideDomain;
        public bool HasPillarCrown;
        public bool IsDarkStyle;
        public bool IsEclipse;
        public bool IsCollapsingStar;
    }

    /// <summary>
    /// Registro unificado de TODOS os PENTA (7 Solo + 21 Duplas + 35 Triplas em Latim puro):
    /// - 35 nomes próprios exclusivos de PENTA (100% distintos dos 35 TRIAS e 35 FLUX).
    /// - Define silhueta exata para SURGO (domínio), CADO (colosso do céu), PULSUS (chuva) e SEQUOR (caçador).
    /// </summary>
    public static class PentaTripleRegistry
    {
        private static readonly Dictionary<TripleCataclysm, PentaSpec> TripleSpecs = BuildTripleTable();
        private static readonly Dictionary<ElementalFusion, PentaSpec> DoubleSpecs = BuildDoubleTable();
        private static readonly Dictionary<MagicElement, PentaSpec> SoloSpecs = BuildSoloTable();

        public static bool TryGetSpec(TripleCataclysm cataclysm, out PentaSpec spec)
        {
            if (cataclysm == TripleCataclysm.None)
            {
                spec = null;
                return false;
            }
            return TripleSpecs.TryGetValue(cataclysm, out spec);
        }

        public static PentaSpec ResolveForAnyPenta(ResolvedElementProfile profile, MagicElement fallbackElem)
        {
            if (profile != null && profile.IsCataclysm && TryGetSpec(profile.Cataclysm, out PentaSpec tri))
                return tri;
            if (profile != null && profile.IsFusion && DoubleSpecs.TryGetValue(profile.Fusion, out PentaSpec dbl))
                return dbl;
            MagicElement elem = (profile != null && profile.BaseElement != MagicElement.None) ? profile.BaseElement : fallbackElem;
            if (SoloSpecs.TryGetValue(elem, out PentaSpec solo))
                return solo;
            return SoloSpecs[MagicElement.Ignis];
        }

        public static void ApplyPentaIdentityToProfile(ResolvedElementProfile profile)
        {
            if (profile == null || !profile.IsCataclysm) return;
            if (!TryGetSpec(profile.Cataclysm, out PentaSpec spec)) return;

            profile.IsPentaTriple = true;
            profile.PentaTripleName = spec.PentaName;
            profile.DialectWord = spec.PentaName;
            profile.DisplayName = $"{spec.PentaName} ({spec.Subtitle})";
            profile.PrimaryColor = spec.PrimaryColor;
            profile.EmissiveColor = spec.PrimaryColor * 2.8f;
            profile.VisualArchetype = spec.DomainArchetype;
            if (spec.HasDispelRing) profile.NegatesSpells = true;
            if (spec.HasLensing) profile.PullsObjects = true;
        }

        private static PentaSpec Make(
            int tier, TripleCataclysm key, string name, string subtitle,
            FluxVisualArchetype domain, PentaCadoDropVisual cado, PentaRainDropStyle rain,
            Color primary, Color secondary,
            SurfaceState surface = SurfaceState.Normal, float radiusMult = 1.0f,
            bool lensing = false, bool dispel = false, bool lightning = false, bool pillars = false,
            bool dark = false, bool eclipse = false, bool collapsingStar = false)
        {
            return new PentaSpec
            {
                CircleTier = tier,
                Key = key,
                PentaName = name,
                Subtitle = subtitle,
                DomainArchetype = domain,
                CadoVisual = cado,
                RainStyle = rain,
                PrimaryColor = primary,
                SecondaryColor = secondary,
                SurfacePaint = surface,
                RadiusMultiplier = radiusMult,
                HasLensing = lensing,
                HasDispelRing = dispel,
                HasLightningInsideDomain = lightning,
                HasPillarCrown = pillars,
                IsDarkStyle = dark,
                IsEclipse = eclipse,
                IsCollapsingStar = collapsingStar
            };
        }

        // ==================== 7 SOLO ====================
        private static Dictionary<MagicElement, PentaSpec> BuildSoloTable()
        {
            return new Dictionary<MagicElement, PentaSpec>(7)
            {
                [MagicElement.Aqua] = Make(1, TripleCataclysm.None, "Aqua", "Tempestade de Água",
                    FluxVisualArchetype.Storm, PentaCadoDropVisual.ViscousBomb, PentaRainDropStyle.AcidSludge,
                    new Color(0.16f, 0.72f, 1.00f), new Color(0.68f, 0.94f, 1.00f), surface: SurfaceState.Wet),

                [MagicElement.Ignis] = Make(1, TripleCataclysm.None, "Ignis", "Pilar de Fogo",
                    FluxVisualArchetype.Beam, PentaCadoDropVisual.MagmaMeteor, PentaRainDropStyle.FlameEmbers,
                    new Color(1.00f, 0.36f, 0.08f), new Color(1.00f, 0.78f, 0.24f), surface: SurfaceState.Burning),

                [MagicElement.Terra] = Make(1, TripleCataclysm.None, "Terra", "Erupção Rochosa",
                    FluxVisualArchetype.Eruption, PentaCadoDropVisual.FloatingMountain, PentaRainDropStyle.Meteors,
                    new Color(0.66f, 0.48f, 0.28f), new Color(0.42f, 0.30f, 0.18f), pillars: true),

                [MagicElement.Ventus] = Make(1, TripleCataclysm.None, "Ventus", "Tornado de Vento",
                    FluxVisualArchetype.Vortex, PentaCadoDropVisual.FloatingMountain, PentaRainDropStyle.IceLances,
                    new Color(0.34f, 0.96f, 0.64f), new Color(0.84f, 1.00f, 0.92f)),

                [MagicElement.Lux] = Make(1, TripleCataclysm.None, "Lux", "Julgamento Celestial",
                    FluxVisualArchetype.Beam, PentaCadoDropVisual.CelestialSpear, PentaRainDropStyle.LightSpears,
                    new Color(1.00f, 0.94f, 0.50f), new Color(1.00f, 1.00f, 0.85f)),

                [MagicElement.Umbra] = Make(1, TripleCataclysm.None, "Umbra", "Domínio Sombrio",
                    FluxVisualArchetype.Singularity, PentaCadoDropVisual.BlackHoleMoon, PentaRainDropStyle.MicroSingularities,
                    new Color(0.48f, 0.14f, 0.82f), new Color(0.14f, 0.04f, 0.28f), dark: true),

                [MagicElement.Gravis] = Make(1, TripleCataclysm.None, "Gravis", "Poço Gravitacional",
                    FluxVisualArchetype.Singularity, PentaCadoDropVisual.BlackHoleMoon, PentaRainDropStyle.MicroSingularities,
                    new Color(0.60f, 0.28f, 1.00f), new Color(0.28f, 0.10f, 0.64f), lensing: true, dark: true)
            };
        }

        // ==================== 21 DUPLAS ====================
        private static Dictionary<ElementalFusion, PentaSpec> BuildDoubleTable()
        {
            return new Dictionary<ElementalFusion, PentaSpec>(21)
            {
                [ElementalFusion.Glacies] = Make(2, TripleCataclysm.None, "Glacies", "Domínio Glacial",
                    FluxVisualArchetype.Storm, PentaCadoDropVisual.GiantIceberg, PentaRainDropStyle.IceLances,
                    new Color(0.45f, 0.92f, 1.00f), new Color(0.85f, 0.98f, 1.00f), surface: SurfaceState.Frozen, pillars: true),

                [ElementalFusion.Nebula] = Make(2, TripleCataclysm.None, "Nebula", "Domo de Vapor",
                    FluxVisualArchetype.Storm, PentaCadoDropVisual.ViscousBomb, PentaRainDropStyle.AcidSludge,
                    new Color(0.84f, 0.90f, 0.96f), new Color(1.00f, 0.72f, 0.45f), surface: SurfaceState.Wet),

                [ElementalFusion.Lutum] = Make(2, TripleCataclysm.None, "Lutum", "Pântano de Lama",
                    FluxVisualArchetype.Storm, PentaCadoDropVisual.ViscousBomb, PentaRainDropStyle.AcidSludge,
                    new Color(0.42f, 0.28f, 0.16f), new Color(0.26f, 0.16f, 0.08f), surface: SurfaceState.Muddy),

                [ElementalFusion.Prisma] = Make(2, TripleCataclysm.None, "Prisma", "Obelisco Prismático",
                    FluxVisualArchetype.Beam, PentaCadoDropVisual.CrystalCathedral, PentaRainDropStyle.LightSpears,
                    new Color(0.65f, 0.96f, 1.00f), new Color(1.00f, 0.88f, 0.48f), pillars: true),

                [ElementalFusion.Venenum] = Make(2, TripleCataclysm.None, "Venenum", "Caldeirão Ácido",
                    FluxVisualArchetype.Storm, PentaCadoDropVisual.ViscousBomb, PentaRainDropStyle.AcidSludge,
                    new Color(0.42f, 0.95f, 0.22f), new Color(0.36f, 0.14f, 0.56f), surface: SurfaceState.Muddy),

                [ElementalFusion.Abyssus] = Make(2, TripleCataclysm.None, "Abyssus", "Maremoto Abissal",
                    FluxVisualArchetype.Vortex, PentaCadoDropVisual.ViscousBomb, PentaRainDropStyle.AcidSludge,
                    new Color(0.08f, 0.38f, 0.90f), new Color(0.36f, 0.72f, 1.00f), surface: SurfaceState.Wet, lensing: true),

                [ElementalFusion.Vulcan] = Make(2, TripleCataclysm.None, "Vulcan", "Vulcão de Magma",
                    FluxVisualArchetype.Eruption, PentaCadoDropVisual.MagmaMeteor, PentaRainDropStyle.Meteors,
                    new Color(1.00f, 0.26f, 0.04f), new Color(1.00f, 0.72f, 0.14f), surface: SurfaceState.Molten, pillars: true),

                [ElementalFusion.Inferna] = Make(2, TripleCataclysm.None, "Inferna", "Tornado de Fogo",
                    FluxVisualArchetype.Vortex, PentaCadoDropVisual.MagmaMeteor, PentaRainDropStyle.FlameEmbers,
                    new Color(1.00f, 0.48f, 0.10f), new Color(1.00f, 0.86f, 0.26f), surface: SurfaceState.Burning),

                [ElementalFusion.Solis] = Make(2, TripleCataclysm.None, "Solis", "Pilar de Plasma Solar",
                    FluxVisualArchetype.Beam, PentaCadoDropVisual.CelestialSpear, PentaRainDropStyle.LightSpears,
                    new Color(1.00f, 0.92f, 0.34f), new Color(1.00f, 0.48f, 0.08f), surface: SurfaceState.Burning),

                [ElementalFusion.Cineris] = Make(2, TripleCataclysm.None, "Cineris", "Fogueira de Chama Negra",
                    FluxVisualArchetype.Storm, PentaCadoDropVisual.MagmaMeteor, PentaRainDropStyle.FlameEmbers,
                    new Color(0.68f, 0.10f, 0.48f), new Color(0.16f, 0.02f, 0.26f), surface: SurfaceState.Burning, dark: true),

                [ElementalFusion.Stella] = Make(2, TripleCataclysm.None, "Stella", "Estrela Cadente",
                    FluxVisualArchetype.Eruption, PentaCadoDropVisual.MagmaMeteor, PentaRainDropStyle.Meteors,
                    new Color(1.00f, 0.62f, 0.18f), new Color(1.00f, 0.92f, 0.46f), surface: SurfaceState.Burning, lensing: true),

                [ElementalFusion.Arena] = Make(2, TripleCataclysm.None, "Arena", "Tempestade de Areia",
                    FluxVisualArchetype.Vortex, PentaCadoDropVisual.FloatingMountain, PentaRainDropStyle.Meteors,
                    new Color(0.88f, 0.74f, 0.40f), new Color(0.66f, 0.50f, 0.24f)),

                [ElementalFusion.Crysta] = Make(2, TripleCataclysm.None, "Crysta", "Santuário de Cristal",
                    FluxVisualArchetype.Eruption, PentaCadoDropVisual.CrystalCathedral, PentaRainDropStyle.ObsidianBlades,
                    new Color(0.54f, 0.96f, 0.92f), new Color(0.92f, 1.00f, 0.98f), pillars: true),

                [ElementalFusion.Obside] = Make(2, TripleCataclysm.None, "Obside", "Prisão de Obsidiana",
                    FluxVisualArchetype.Eruption, PentaCadoDropVisual.CrystalCathedral, PentaRainDropStyle.ObsidianBlades,
                    new Color(0.28f, 0.12f, 0.48f), new Color(0.72f, 0.34f, 1.00f), surface: SurfaceState.Obsidian, pillars: true, dark: true),

                [ElementalFusion.Seismos] = Make(2, TripleCataclysm.None, "Seismos", "Terremoto Circular",
                    FluxVisualArchetype.Eruption, PentaCadoDropVisual.FloatingMountain, PentaRainDropStyle.Meteors,
                    new Color(0.76f, 0.46f, 0.22f), new Color(0.45f, 0.30f, 0.18f), pillars: true),

                [ElementalFusion.Fulgur] = Make(2, TripleCataclysm.None, "Fulgur", "Tempestade de Relâmpagos",
                    FluxVisualArchetype.Beam, PentaCadoDropVisual.TitanicLightning, PentaRainDropStyle.LightningBolts,
                    new Color(0.95f, 0.95f, 0.26f), new Color(0.65f, 0.90f, 1.00f), lightning: true),

                [ElementalFusion.Vacuus] = Make(2, TripleCataclysm.None, "Vacuus", "Domo de Vácuo",
                    FluxVisualArchetype.Singularity, PentaCadoDropVisual.BlackHoleMoon, PentaRainDropStyle.MicroSingularities,
                    new Color(0.34f, 0.56f, 0.72f), new Color(0.22f, 0.08f, 0.44f), lensing: true, dark: true),

                [ElementalFusion.Vortex] = Make(2, TripleCataclysm.None, "Vortex", "Tornado Colossal",
                    FluxVisualArchetype.Vortex, PentaCadoDropVisual.FloatingMountain, PentaRainDropStyle.IceLances,
                    new Color(0.36f, 0.90f, 0.82f), new Color(0.80f, 1.00f, 0.96f), lensing: true),

                [ElementalFusion.Eclipsa] = Make(2, TripleCataclysm.None, "Eclipsa", "Anel de Eclipse",
                    FluxVisualArchetype.Singularity, PentaCadoDropVisual.BlackHoleMoon, PentaRainDropStyle.LightSpears,
                    new Color(0.34f, 0.10f, 0.62f), new Color(0.92f, 0.94f, 1.00f), dispel: true, dark: true, eclipse: true),

                [ElementalFusion.Quasar] = Make(2, TripleCataclysm.None, "Quasar", "Pilar Pulsar",
                    FluxVisualArchetype.Beam, PentaCadoDropVisual.CelestialSpear, PentaRainDropStyle.LightSpears,
                    new Color(0.78f, 0.92f, 1.00f), new Color(0.46f, 0.68f, 1.00f), lensing: true),

                [ElementalFusion.Nihil] = Make(2, TripleCataclysm.None, "Nihil", "Buraco Negro",
                    FluxVisualArchetype.Singularity, PentaCadoDropVisual.BlackHoleMoon, PentaRainDropStyle.MicroSingularities,
                    new Color(0.48f, 0.12f, 0.86f), new Color(0.10f, 0.02f, 0.22f), lensing: true, dark: true)
            };
        }

        // ==================== 35 TRIPLAS EM LATIM PURO (100% DISTINTAS DE TRIAS E FLUX) ====================
        private static Dictionary<TripleCataclysm, PentaSpec> BuildTripleTable()
        {
            var d = new Dictionary<TripleCataclysm, PentaSpec>(35);
            void Add(PentaSpec s) => d[s.Key] = s;

            // ---- A. 15 DOMÍNIOS SOLARES, PRISMÁTICOS & CELESTIAIS (com LUX) ----
            // 1+2+5 Aqua + Ignis + Lux
            Add(Make(3, TripleCataclysm.Mirage, "Iridis", "Domo Solar Arco-Íris",
                FluxVisualArchetype.Storm, PentaCadoDropVisual.ViscousBomb, PentaRainDropStyle.LightSpears,
                new Color(1.00f, 0.92f, 0.66f), new Color(0.68f, 0.96f, 1.00f),
                surface: SurfaceState.Burning, radiusMult: 1.25f));

            // 1+3+5 Aqua + Terra + Lux
            Add(Make(3, TripleCataclysm.Opalis, "Crystallum", "Catedral de Cristais",
                FluxVisualArchetype.Eruption, PentaCadoDropVisual.CrystalCathedral, PentaRainDropStyle.ObsidianBlades,
                new Color(0.50f, 0.98f, 0.94f), new Color(1.00f, 0.90f, 0.52f),
                surface: SurfaceState.Wet, radiusMult: 1.25f, pillars: true));

            // 1+4+5 Aqua + Ventus + Lux
            Add(Make(3, TripleCataclysm.Aurora, "Hyperborea", "Domínio da Aurora Glacial",
                FluxVisualArchetype.Storm, PentaCadoDropVisual.GiantIceberg, PentaRainDropStyle.IceLances,
                new Color(0.32f, 0.95f, 1.00f), new Color(0.98f, 0.90f, 0.44f),
                surface: SurfaceState.Frozen, radiusMult: 1.35f, pillars: true));

            // 1+5+6 Aqua + Lux + Umbra
            Add(Make(3, TripleCataclysm.Styx, "Lethaeus", "Lago do Crepúsculo",
                FluxVisualArchetype.Singularity, PentaCadoDropVisual.BlackHoleMoon, PentaRainDropStyle.LightSpears,
                new Color(0.28f, 0.14f, 0.66f), new Color(0.86f, 0.94f, 1.00f),
                surface: SurfaceState.Wet, radiusMult: 1.25f, dispel: true, dark: true, eclipse: true));

            // 1+5+7 Aqua + Lux + Gravis
            Add(Make(3, TripleCataclysm.Tidalux, "Pelagus", "Maremoto Pulsar",
                FluxVisualArchetype.Vortex, PentaCadoDropVisual.ViscousBomb, PentaRainDropStyle.LightSpears,
                new Color(0.30f, 0.86f, 1.00f), new Color(1.00f, 0.90f, 0.45f),
                surface: SurfaceState.Wet, radiusMult: 1.30f, lensing: true));

            // 2+3+5 Ignis + Terra + Lux
            Add(Make(3, TripleCataclysm.Vitrifica, "Solarium", "Forja Solar de Lava",
                FluxVisualArchetype.Eruption, PentaCadoDropVisual.MagmaMeteor, PentaRainDropStyle.Meteors,
                new Color(1.00f, 0.84f, 0.30f), new Color(1.00f, 0.30f, 0.04f),
                surface: SurfaceState.Molten, radiusMult: 1.35f, pillars: true));

            // 2+4+5 Ignis + Ventus + Lux
            Add(Make(3, TripleCataclysm.Supernova, "Solstitium", "Julgamento Solar Supremo",
                FluxVisualArchetype.Beam, PentaCadoDropVisual.CelestialSpear, PentaRainDropStyle.LightSpears,
                new Color(1.00f, 0.68f, 0.12f), new Color(1.00f, 0.32f, 0.04f),
                surface: SurfaceState.Burning, radiusMult: 1.40f));

            // 2+5+6 Ignis + Lux + Umbra
            Add(Make(3, TripleCataclysm.Coronam, "Diesirae", "Eclipse de Chamas Negras",
                FluxVisualArchetype.Singularity, PentaCadoDropVisual.BlackHoleMoon, PentaRainDropStyle.FlameEmbers,
                new Color(0.24f, 0.04f, 0.40f), new Color(0.95f, 0.20f, 0.36f),
                surface: SurfaceState.Burning, radiusMult: 1.35f, dispel: true, dark: true, eclipse: true));

            // 2+5+7 Ignis + Lux + Gravis
            Add(Make(3, TripleCataclysm.Hypernova, "Collapsus", "Estrela Colapsante",
                FluxVisualArchetype.Singularity, PentaCadoDropVisual.MagmaMeteor, PentaRainDropStyle.Meteors,
                new Color(0.56f, 0.88f, 1.00f), new Color(1.00f, 0.80f, 0.30f),
                surface: SurfaceState.Burning, radiusMult: 1.40f, lensing: true, collapsingStar: true));

            // 3+4+5 Terra + Ventus + Lux
            Add(Make(3, TripleCataclysm.Sirocco, "Aurelia", "Tempestade Elétrica Dourada",
                FluxVisualArchetype.Vortex, PentaCadoDropVisual.CelestialSpear, PentaRainDropStyle.LightningBolts,
                new Color(1.00f, 0.86f, 0.34f), new Color(0.84f, 0.64f, 0.28f),
                radiusMult: 1.25f, lightning: true));

            // 3+5+6 Terra + Lux + Umbra
            Add(Make(3, TripleCataclysm.Obsilux, "Sepulcrum", "Catedral de Luz Negra",
                FluxVisualArchetype.Eruption, PentaCadoDropVisual.CelestialSpear, PentaRainDropStyle.ObsidianBlades,
                new Color(0.86f, 0.70f, 1.00f), new Color(0.16f, 0.04f, 0.32f),
                surface: SurfaceState.Obsidian, radiusMult: 1.30f, dispel: true, pillars: true, dark: true));

            // 3+5+7 Terra + Lux + Gravis
            Add(Make(3, TripleCataclysm.Astralith, "Firmamentum", "Abóbada de Meteoros de Cristal",
                FluxVisualArchetype.Eruption, PentaCadoDropVisual.CrystalCathedral, PentaRainDropStyle.Meteors,
                new Color(0.92f, 0.94f, 0.72f), new Color(0.52f, 0.92f, 1.00f),
                radiusMult: 1.35f, lensing: true, pillars: true));

            // 4+5+6 Ventus + Lux + Umbra
            Add(Make(3, TripleCataclysm.Noxfulgur, "Tenebrae", "Trovoada do Eclipse",
                FluxVisualArchetype.Storm, PentaCadoDropVisual.TitanicLightning, PentaRainDropStyle.LightningBolts,
                new Color(0.84f, 0.78f, 1.00f), new Color(0.14f, 0.04f, 0.28f),
                radiusMult: 1.30f, dispel: true, lightning: true, dark: true));

            // 4+5+7 Ventus + Lux + Gravis
            Add(Make(3, TripleCataclysm.Aetherstorm, "Olympus", "Tempestade Celeste Orbital",
                FluxVisualArchetype.Vortex, PentaCadoDropVisual.TitanicLightning, PentaRainDropStyle.LightningBolts,
                new Color(0.52f, 0.94f, 1.00f), new Color(0.98f, 0.92f, 0.46f),
                radiusMult: 1.35f, lensing: true, lightning: true));

            // 5+6+7 Lux + Umbra + Gravis
            Add(Make(3, TripleCataclysm.Singularis, "Ultima", "Horizonte de Eventos Supremo",
                FluxVisualArchetype.Singularity, PentaCadoDropVisual.BlackHoleMoon, PentaRainDropStyle.MicroSingularities,
                new Color(0.52f, 0.14f, 0.96f), new Color(0.95f, 0.96f, 1.00f),
                radiusMult: 1.45f, lensing: true, dispel: true, dark: true));

            // ---- B. 10 CATACLISMOS GRAVITACIONAIS & COLAPSOS (com GRAVIS sem LUX) ----
            // 1+2+7 Aqua + Ignis + Gravis
            Add(Make(3, TripleCataclysm.Hydroflare, "Vorago", "Caldeira Hidrotermal",
                FluxVisualArchetype.Vortex, PentaCadoDropVisual.ViscousBomb, PentaRainDropStyle.AcidSludge,
                new Color(0.36f, 0.88f, 1.00f), new Color(1.00f, 0.48f, 0.14f),
                surface: SurfaceState.Wet, radiusMult: 1.30f, lensing: true));

            // 1+3+7 Aqua + Terra + Gravis
            Add(Make(3, TripleCataclysm.Tectonis, "Submersio", "Fossa Tectônica de Lama",
                FluxVisualArchetype.Eruption, PentaCadoDropVisual.ViscousBomb, PentaRainDropStyle.AcidSludge,
                new Color(0.36f, 0.28f, 0.18f), new Color(0.24f, 0.48f, 0.76f),
                surface: SurfaceState.Muddy, radiusMult: 1.30f, lensing: true, pillars: true));

            // 1+4+7 Aqua + Ventus + Gravis
            Add(Make(3, TripleCataclysm.Maelstrom, "Charybdis", "Redemoinho Glacial Abissal",
                FluxVisualArchetype.Vortex, PentaCadoDropVisual.GiantIceberg, PentaRainDropStyle.IceLances,
                new Color(0.38f, 0.90f, 1.00f), new Color(0.16f, 0.54f, 0.96f),
                surface: SurfaceState.Frozen, radiusMult: 1.35f, lensing: true));

            // 1+6+7 Aqua + Umbra + Gravis
            Add(Make(3, TripleCataclysm.Leviathan, "Profundum", "Abismo Oceânico Esmagador",
                FluxVisualArchetype.Singularity, PentaCadoDropVisual.BlackHoleMoon, PentaRainDropStyle.AcidSludge,
                new Color(0.14f, 0.34f, 0.92f), new Color(0.46f, 0.10f, 0.80f),
                surface: SurfaceState.Wet, radiusMult: 1.35f, lensing: true, dark: true));

            // 2+3+7 Ignis + Terra + Gravis
            Add(Make(3, TripleCataclysm.Cataclysmus, "Exitium", "Meteoro Planetário de Magma",
                FluxVisualArchetype.Eruption, PentaCadoDropVisual.MagmaMeteor, PentaRainDropStyle.Meteors,
                new Color(1.00f, 0.30f, 0.04f), new Color(1.00f, 0.72f, 0.14f),
                surface: SurfaceState.Molten, radiusMult: 1.45f, lensing: true, pillars: true));

            // 2+4+7 Ignis + Ventus + Gravis
            Add(Make(3, TripleCataclysm.Ignisfera, "Cometa", "Vórtice do Cometa Flamejante",
                FluxVisualArchetype.Vortex, PentaCadoDropVisual.MagmaMeteor, PentaRainDropStyle.FlameEmbers,
                new Color(1.00f, 0.52f, 0.10f), new Color(1.00f, 0.24f, 0.04f),
                surface: SurfaceState.Burning, radiusMult: 1.35f, lensing: true));

            // 2+6+7 Ignis + Umbra + Gravis
            Add(Make(3, TripleCataclysm.Oblivion, "Perditio", "Buraco Negro em Chamas",
                FluxVisualArchetype.Singularity, PentaCadoDropVisual.BlackHoleMoon, PentaRainDropStyle.MicroSingularities,
                new Color(0.92f, 0.14f, 0.48f), new Color(0.18f, 0.03f, 0.30f),
                surface: SurfaceState.Burning, radiusMult: 1.40f, lensing: true, dark: true));

            // 3+4+7 Terra + Ventus + Gravis
            Add(Make(3, TripleCataclysm.Monolith, "Colossus", "Montanha & Tornado de Monólitos",
                FluxVisualArchetype.Vortex, PentaCadoDropVisual.FloatingMountain, PentaRainDropStyle.Meteors,
                new Color(0.72f, 0.52f, 0.32f), new Color(0.45f, 0.88f, 0.72f),
                radiusMult: 1.40f, lensing: true, pillars: true));

            // 3+6+7 Terra + Umbra + Gravis
            Add(Make(3, TripleCataclysm.Erebus, "Orcus", "Cratera Abissal de Obsidiana",
                FluxVisualArchetype.Eruption, PentaCadoDropVisual.CrystalCathedral, PentaRainDropStyle.ObsidianBlades,
                new Color(0.44f, 0.16f, 0.78f), new Color(0.14f, 0.05f, 0.26f),
                surface: SurfaceState.Obsidian, radiusMult: 1.35f, lensing: true, pillars: true, dark: true));

            // 4+6+7 Ventus + Umbra + Gravis
            Add(Make(3, TripleCataclysm.Voidstorm, "Vacuitas", "Furacão do Vazio Absoluto",
                FluxVisualArchetype.Singularity, PentaCadoDropVisual.BlackHoleMoon, PentaRainDropStyle.MicroSingularities,
                new Color(0.48f, 0.18f, 0.94f), new Color(0.12f, 0.04f, 0.24f),
                radiusMult: 1.35f, lensing: true, dark: true));

            // ---- C. 10 DOMÍNIOS ELEMENTAIS CLÁSSICOS & SOMBRIOS ----
            // 1+2+3 Aqua + Ignis + Terra
            Add(Make(3, TripleCataclysm.Caldera, "Crateris", "Caldeira de Gêiseres Vulcânicos",
                FluxVisualArchetype.Eruption, PentaCadoDropVisual.MagmaMeteor, PentaRainDropStyle.Meteors,
                new Color(1.00f, 0.44f, 0.12f), new Color(0.86f, 0.92f, 0.96f),
                surface: SurfaceState.Molten, radiusMult: 1.30f, pillars: true));

            // 1+2+4 Aqua + Ignis + Ventus
            Add(Make(3, TripleCataclysm.Tempestas, "Nimbus", "Tufão Torrencial de Vapor",
                FluxVisualArchetype.Storm, PentaCadoDropVisual.ViscousBomb, PentaRainDropStyle.LightningBolts,
                new Color(0.88f, 0.86f, 0.78f), new Color(0.38f, 0.86f, 1.00f),
                surface: SurfaceState.Wet, radiusMult: 1.35f, lightning: true));

            // 1+2+6 Aqua + Ignis + Umbra
            Add(Make(3, TripleCataclysm.Sulfur, "Pestilentia", "Domínio de Enxofre Ácido",
                FluxVisualArchetype.Storm, PentaCadoDropVisual.ViscousBomb, PentaRainDropStyle.AcidSludge,
                new Color(0.64f, 0.92f, 0.14f), new Color(0.46f, 0.14f, 0.72f),
                surface: SurfaceState.Muddy, radiusMult: 1.30f));

            // 1+3+4 Aqua + Terra + Ventus
            Add(Make(3, TripleCataclysm.Avalanche, "Glaciarium", "Avalanche de Montanha Glacial",
                FluxVisualArchetype.Eruption, PentaCadoDropVisual.GiantIceberg, PentaRainDropStyle.IceLances,
                new Color(0.62f, 0.92f, 1.00f), new Color(0.86f, 0.96f, 1.00f),
                surface: SurfaceState.Frozen, radiusMult: 1.35f, pillars: true));

            // 1+3+6 Aqua + Terra + Umbra
            Add(Make(3, TripleCataclysm.Miasma, "Putredo", "Pântano Ácido Colossal",
                FluxVisualArchetype.Storm, PentaCadoDropVisual.ViscousBomb, PentaRainDropStyle.AcidSludge,
                new Color(0.42f, 0.86f, 0.20f), new Color(0.34f, 0.14f, 0.54f),
                surface: SurfaceState.Muddy, radiusMult: 1.35f));

            // 1+4+6 Aqua + Ventus + Umbra
            Add(Make(3, TripleCataclysm.Noxgelu, "Bruma", "Nevasca das Trevas",
                FluxVisualArchetype.Storm, PentaCadoDropVisual.GiantIceberg, PentaRainDropStyle.IceLances,
                new Color(0.48f, 0.38f, 0.96f), new Color(0.56f, 0.92f, 1.00f),
                surface: SurfaceState.Frozen, radiusMult: 1.30f, dark: true));

            // 2+3+4 Ignis + Terra + Ventus
            Add(Make(3, TripleCataclysm.Pyroclast, "Incendium", "Erupção Piroclástica",
                FluxVisualArchetype.Vortex, PentaCadoDropVisual.MagmaMeteor, PentaRainDropStyle.FlameEmbers,
                new Color(1.00f, 0.36f, 0.06f), new Color(0.30f, 0.22f, 0.20f),
                surface: SurfaceState.Burning, radiusMult: 1.35f));

            // 2+3+6 Ignis + Terra + Umbra
            Add(Make(3, TripleCataclysm.Tartarus, "Gehenna", "Fenda Infernal de Obsidiana",
                FluxVisualArchetype.Eruption, PentaCadoDropVisual.MagmaMeteor, PentaRainDropStyle.ObsidianBlades,
                new Color(0.86f, 0.16f, 0.28f), new Color(0.18f, 0.05f, 0.24f),
                surface: SurfaceState.Molten, radiusMult: 1.35f, pillars: true, dark: true));

            // 2+4+6 Ignis + Ventus + Umbra
            Add(Make(3, TripleCataclysm.Cineravortex, "Purgatorium", "Tornado de Chamas Negras",
                FluxVisualArchetype.Vortex, PentaCadoDropVisual.MagmaMeteor, PentaRainDropStyle.FlameEmbers,
                new Color(0.28f, 0.04f, 0.14f), new Color(1.00f, 0.28f, 0.06f),
                surface: SurfaceState.Burning, radiusMult: 1.35f, dark: true));

            // 3+4+6 Terra + Ventus + Umbra
            Add(Make(3, TripleCataclysm.Desolatio, "Vastitas", "Tempestade de Areia Negra",
                FluxVisualArchetype.Vortex, PentaCadoDropVisual.FloatingMountain, PentaRainDropStyle.ObsidianBlades,
                new Color(0.46f, 0.22f, 0.68f), new Color(0.20f, 0.14f, 0.20f),
                radiusMult: 1.30f, dark: true));

            return d;
        }
    }
}
