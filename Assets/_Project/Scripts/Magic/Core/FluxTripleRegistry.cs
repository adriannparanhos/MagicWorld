using System.Collections.Generic;
using MagicWorld.World;
using UnityEngine;

namespace MagicWorld.Magic.Core
{
    /// <summary>Os 12 Arquétipos Visuais Únicos de FLUX (7 Solo + 21 Duplas + 35 Triplas).</summary>
    public enum FluxVisualForm : byte
    {
        ElementalSerpent = 0,      // A: Dragão/Serpente vivo serpenteando no ar até a mira
        CrescentSlashWave = 1,     // B: Rajada contínua de Cortes de Meia-Lua (Getsuga Tensho!)
        CircleBarrageGatling = 2,  // C: 3–5 Mini-Círculos disparando metralhadora contínua de estacas/rochas
        GroundGeyserTrail = 3,     // D: Fileira de Gêiseres / Pilares / Chamas explodindo do chão seguindo a mira
        GuidedCelestialOrb = 4,    // E: Astro Portátil (Mini-Sol, Buraco Negro, Orbe) guiado à frente da mira
        GuidedStormCloud = 5,      // F: Nuvem de Tempestade Guiada chovendo raios/ácido/gás acima da mira
        SpiralDrillTunnel = 6,     // G: Broca / Furadeira Espiral girando no eixo da mira com anéis avançando
        GroundTidalWave = 7,       // H: Onda / Maré Rasteira deslizando colada ao terreno
        LivingTendrilsWeb = 8,     // I: 3–5 Tentáculos Vivos ou Teia de Relâmpagos chicoteando alvos
        PrismaticCuttingBeam = 9,  // J: Feixe Cortante Reto / Tridente Prismático / Railgun com anéis
        EtherealAuroraCurtain = 10,// K: Cortina Etérea / 3 Fitas de Aurora ondulando no ar + cristais/vapor
        ClassicFlamethrower = 11   // L: Lança-Chamas clássico (exclusivo Ignis solo!)
    }

    /// <summary>Tipo de estacas/cristais que brotam ao longo do terreno varrido pelo FLUX.</summary>
    public enum FluxGroundSpikeType : byte
    {
        None = 0,
        Crystal = 1,
        Ice = 2,
        Stone = 3,
        Obsidian = 4
    }

    /// <summary>Clímax temático opcional ao encerrar o FLUX Triplo (somente nas 9 combinações temáticas).</summary>
    public enum FluxClimaxType : byte
    {
        None = 0,
        VolcanicTrenchEruption = 1, // Fornax
        SolarSupernova = 2,         // Solaris
        StellarCollapse = 3,        // Sideralis
        EventHorizonCollapse = 4,   // Eventus
        HydrothermalImplosion = 5,  // Fervor
        MagmaCataclysm = 6,         // Eruptio
        CyclonicEmberBurst = 7,     // Turboignis
        VoidAshCollapse = 8,        // Infernus
        PyroclasticShockwave = 9    // Cinerator
    }

    /// <summary>Família de partícula/textura usada em complementos do FLUX.</summary>
    public enum FluxParticleKind : byte
    {
        Fire = 0,
        Smoke = 1,
        Fluid = 2,
        Ice = 3,
        Spark = 4,
        Wind = 5,
        Dark = 6
    }

    /// <summary>Especificação unificada para qualquer FLUX (Solo, Duplo ou Triplo).</summary>
    public sealed class FluxTripleSpec
    {
        public TripleCataclysm Key;
        public int CircleTier = 3; // 1 = Solo, 2 = Duplo, 3 = Triplo
        public string FluxName;
        public string Subtitle;
        public FluxVisualForm Form;
        public FluxParticleKind ParticleKind;
        public Color PrimaryColor;
        public Color SecondaryColor;

        // Modificadores visuais específicos por combinação
        public bool HasLuxCutting;       // Corta projéteis/escudos/magias inimigas + sulco no terreno
        public bool HasGravisLensing;    // Lente gravitacional (_CameraOpaqueTexture) + puxão
        public bool HasDarkCore;         // Núcleo preto absoluto (SingularityCore)
        public bool HasLightningArcs;    // Raios elétricos ziguezagueantes
        public bool HasOrbitingDebris;   // Detritos rochosos/cristais
        public bool TwinSerpent;         // Crepusculum: 2 serpentes entrelaçadas (Luz + Abismo)
        public bool HasCentralBeam;      // Solaris / Eventus / Borealis / Solivapor / Fulminaris / Crysta: combina arquétipo + feixe central!
        public bool IsPrismTrident;      // Prisma / Vitrilux: 3 feixes em leque
        public bool IsRailgunRings;      // Quasar / Aetherius / Aequorlux: anéis aceleradores avançando no eixo
        public bool HasEclipseHalo;      // Umbrisol: anel de eclipse girando na frente disparando cortes!
        public bool IsFlameGeyser;       // Cineris / Aestuarium / Avernus / Fornax: gêiseres com colunas de chama/vapor!
        public bool PullsInward;         // Puxa alvos para o centro/eixo
        public bool PushesOutward;       // Empurra alvos para fora/frente
        public bool IsVentusJetpack;     // Ventus solo: propulsor ao mirar pro chão

        public float Range = 38f;
        public float BeamRadius = 1.45f;
        public int SubCount = 3;         // Qtd de círculos, tentáculos, fitas, etc.
        public FluxGroundSpikeType GroundSpikes = FluxGroundSpikeType.None;
        public SurfaceState SurfacePaint = SurfaceState.Normal;
        public FluxClimaxType Climax = FluxClimaxType.None;
    }

    /// <summary>
    /// Registro unificado de TODOS os 63 FLUX do MagicWorld:
    /// - 7 Elementos Solo (1º Círculo)
    /// - 21 Fusões Duplas (2º Círculo)
    /// - 35 Fusões Triplas em Latim puro (3º Círculo, nomes 100% distintos do TRIAS)
    /// Mapeados nos 12 Arquétipos Visuais Criativos!
    /// </summary>
    public static class FluxTripleRegistry
    {
        private static readonly Dictionary<TripleCataclysm, FluxTripleSpec> TripleSpecs = BuildTripleTable();
        private static readonly Dictionary<ElementalFusion, FluxTripleSpec> DoubleSpecs = BuildDoubleTable();
        private static readonly Dictionary<MagicElement, FluxTripleSpec> SoloSpecs = BuildSoloTable();

        public static bool TryGetSpec(TripleCataclysm cataclysm, out FluxTripleSpec spec)
        {
            if (cataclysm == TripleCataclysm.None)
            {
                spec = null;
                return false;
            }
            return TripleSpecs.TryGetValue(cataclysm, out spec);
        }

        public static FluxTripleSpec GetSpec(TripleCataclysm cataclysm)
        {
            return TryGetSpec(cataclysm, out FluxTripleSpec spec) ? spec : null;
        }

        /// <summary>Resolve a especificação criativa de FLUX para qualquer receita (Solo, Dupla ou Tripla).</summary>
        public static FluxTripleSpec ResolveForAnyFlux(ResolvedElementProfile profile, MagicElement fallbackElem)
        {
            if (profile != null && profile.IsCataclysm && TryGetSpec(profile.Cataclysm, out FluxTripleSpec tri))
                return tri;
            if (profile != null && profile.IsFusion && DoubleSpecs.TryGetValue(profile.Fusion, out FluxTripleSpec dbl))
                return dbl;
            MagicElement elem = (profile != null && profile.BaseElement != MagicElement.None) ? profile.BaseElement : fallbackElem;
            if (SoloSpecs.TryGetValue(elem, out FluxTripleSpec solo))
                return solo;
            return SoloSpecs[MagicElement.Ignis];
        }

        public static void ApplyFluxIdentityToProfile(ResolvedElementProfile profile)
        {
            if (profile == null || !profile.IsCataclysm) return;
            if (!TryGetSpec(profile.Cataclysm, out FluxTripleSpec spec)) return;

            profile.IsFluxTriple = true;
            profile.FluxTripleName = spec.FluxName;
            profile.DialectWord = spec.FluxName;
            profile.DisplayName = $"{spec.FluxName} ({spec.Subtitle})";
            profile.PrimaryColor = spec.PrimaryColor;
            profile.EmissiveColor = spec.PrimaryColor * 2.5f;
            if (spec.HasLuxCutting)
            {
                profile.PiercesWalls = true;
                profile.NegatesSpells = true;
            }
            if (spec.HasGravisLensing)
            {
                profile.PullsObjects = true;
            }
        }

        private static FluxTripleSpec Make(
            int tier, TripleCataclysm key, string name, string subtitle,
            FluxVisualForm form, FluxParticleKind particleKind,
            Color primary, Color secondary,
            bool luxCut = false, bool gravisLens = false, bool darkCore = false,
            bool lightning = false, bool debris = false, bool twinSerpent = false,
            bool centralBeam = false, bool prismTrident = false, bool railgunRings = false,
            bool eclipseHalo = false, bool flameGeyser = false,
            bool pull = false, bool push = false, bool jetpack = false,
            float range = 36f, float radius = 1.45f, int subCount = 3,
            FluxGroundSpikeType spikes = FluxGroundSpikeType.None,
            SurfaceState surface = SurfaceState.Normal,
            FluxClimaxType climax = FluxClimaxType.None)
        {
            return new FluxTripleSpec
            {
                CircleTier = tier,
                Key = key,
                FluxName = name,
                Subtitle = subtitle,
                Form = form,
                ParticleKind = particleKind,
                PrimaryColor = primary,
                SecondaryColor = secondary,
                HasLuxCutting = luxCut,
                HasGravisLensing = gravisLens,
                HasDarkCore = darkCore,
                HasLightningArcs = lightning,
                HasOrbitingDebris = debris,
                TwinSerpent = twinSerpent,
                HasCentralBeam = centralBeam,
                IsPrismTrident = prismTrident,
                IsRailgunRings = railgunRings,
                HasEclipseHalo = eclipseHalo,
                IsFlameGeyser = flameGeyser,
                PullsInward = pull,
                PushesOutward = push,
                IsVentusJetpack = jetpack,
                Range = range,
                BeamRadius = radius,
                SubCount = subCount,
                GroundSpikes = spikes,
                SurfacePaint = surface,
                Climax = climax
            };
        }

        // ==================== 1. OS 7 ELEMENTOS SOLO (1º CÍRCULO) ====================
        private static Dictionary<MagicElement, FluxTripleSpec> BuildSoloTable()
        {
            return new Dictionary<MagicElement, FluxTripleSpec>(7)
            {
                // 1. Aqua -> H: Onda / Arco Fluido
                [MagicElement.Aqua] = Make(1, TripleCataclysm.None, "Aqua", "Onda de Água",
                    FluxVisualForm.GroundTidalWave, FluxParticleKind.Fluid,
                    new Color(0.16f, 0.72f, 1.00f), new Color(0.70f, 0.94f, 1.00f),
                    push: true, range: 24f, radius: 1.85f, surface: SurfaceState.Wet),

                // 2. Ignis -> L: Lança-Chamas Clássico (ÚNICO lança-chamas puro!)
                [MagicElement.Ignis] = Make(1, TripleCataclysm.None, "Ignis", "Lança-Chamas",
                    FluxVisualForm.ClassicFlamethrower, FluxParticleKind.Fire,
                    new Color(1.00f, 0.38f, 0.08f), new Color(1.00f, 0.75f, 0.22f),
                    range: 16f, radius: 1.65f, surface: SurfaceState.Burning),

                // 3. Terra -> D: Fileira de Gêiseres de Rocha
                [MagicElement.Terra] = Make(1, TripleCataclysm.None, "Terra", "Gêiseres de Rocha",
                    FluxVisualForm.GroundGeyserTrail, FluxParticleKind.Smoke,
                    new Color(0.66f, 0.48f, 0.28f), new Color(0.42f, 0.32f, 0.20f),
                    debris: true, range: 24f, radius: 1.45f, spikes: FluxGroundSpikeType.Stone),

                // 4. Ventus -> B: Cortes de Vento em Meia-Lua (+ Jetpack ao mirar pro chão!)
                [MagicElement.Ventus] = Make(1, TripleCataclysm.None, "Ventus", "Cortes de Vento",
                    FluxVisualForm.CrescentSlashWave, FluxParticleKind.Wind,
                    new Color(0.36f, 0.96f, 0.68f), new Color(0.84f, 1.00f, 0.94f),
                    push: true, jetpack: true, range: 28f, radius: 1.45f),

                // 5. Lux -> J: Feixe Cortante Dourado
                [MagicElement.Lux] = Make(1, TripleCataclysm.None, "Lux", "Feixe Solar",
                    FluxVisualForm.PrismaticCuttingBeam, FluxParticleKind.Spark,
                    new Color(1.00f, 0.92f, 0.48f), new Color(1.00f, 0.98f, 0.85f),
                    range: 36f, radius: 0.72f),

                // 6. Umbra -> I: 3 Tentáculos Sombrios
                [MagicElement.Umbra] = Make(1, TripleCataclysm.None, "Umbra", "Tentáculos Sombrios",
                    FluxVisualForm.LivingTendrilsWeb, FluxParticleKind.Dark,
                    new Color(0.48f, 0.14f, 0.80f), new Color(0.14f, 0.04f, 0.26f),
                    darkCore: true, range: 24f, radius: 1.25f, subCount: 3),

                // 7. Gravis -> E: Orbe Gravitacional Guiado
                [MagicElement.Gravis] = Make(1, TripleCataclysm.None, "Gravis", "Orbe Gravitacional",
                    FluxVisualForm.GuidedCelestialOrb, FluxParticleKind.Dark,
                    new Color(0.58f, 0.28f, 1.00f), new Color(0.28f, 0.10f, 0.62f),
                    gravisLens: true, debris: true, pull: true, range: 26f, radius: 1.40f)
            };
        }

        // ==================== 2. AS 21 FUSÕES DUPLAS (2º CÍRCULO) ====================
        private static Dictionary<ElementalFusion, FluxTripleSpec> BuildDoubleTable()
        {
            return new Dictionary<ElementalFusion, FluxTripleSpec>(21)
            {
                [ElementalFusion.Glacies] = Make(2, TripleCataclysm.None, "Glacies", "Barragem Glacial",
                    FluxVisualForm.CircleBarrageGatling, FluxParticleKind.Ice,
                    new Color(0.45f, 0.92f, 1.00f), new Color(0.85f, 0.98f, 1.00f),
                    range: 34f, radius: 1.35f, subCount: 3, spikes: FluxGroundSpikeType.Ice, surface: SurfaceState.Frozen),

                [ElementalFusion.Nebula] = Make(2, TripleCataclysm.None, "Nebula", "Cortina de Vapor",
                    FluxVisualForm.EtherealAuroraCurtain, FluxParticleKind.Smoke,
                    new Color(0.84f, 0.90f, 0.96f), new Color(1.00f, 0.72f, 0.45f),
                    push: true, range: 28f, radius: 1.90f, subCount: 3, surface: SurfaceState.Wet),

                [ElementalFusion.Lutum] = Make(2, TripleCataclysm.None, "Lutum", "Maré de Lama",
                    FluxVisualForm.GroundTidalWave, FluxParticleKind.Fluid,
                    new Color(0.42f, 0.28f, 0.16f), new Color(0.28f, 0.18f, 0.10f),
                    push: true, range: 26f, radius: 2.15f, surface: SurfaceState.Muddy),

                [ElementalFusion.Prisma] = Make(2, TripleCataclysm.None, "Prisma", "Tridente Prismático",
                    FluxVisualForm.PrismaticCuttingBeam, FluxParticleKind.Spark,
                    new Color(0.62f, 0.96f, 1.00f), new Color(1.00f, 0.86f, 0.48f),
                    prismTrident: true, range: 38f, radius: 0.90f),

                [ElementalFusion.Venenum] = Make(2, TripleCataclysm.None, "Venenum", "Nuvem Ácida",
                    FluxVisualForm.GuidedStormCloud, FluxParticleKind.Fluid,
                    new Color(0.42f, 0.94f, 0.22f), new Color(0.38f, 0.14f, 0.56f),
                    range: 30f, radius: 2.20f, surface: SurfaceState.Muddy),

                [ElementalFusion.Abyssus] = Make(2, TripleCataclysm.None, "Abyssus", "Serpente Abissal",
                    FluxVisualForm.ElementalSerpent, FluxParticleKind.Fluid,
                    new Color(0.10f, 0.40f, 0.92f), new Color(0.32f, 0.72f, 1.00f),
                    gravisLens: true, pull: true, range: 32f, radius: 1.55f, surface: SurfaceState.Wet),

                [ElementalFusion.Vulcan] = Make(2, TripleCataclysm.None, "Vulcan", "Rio de Lava",
                    FluxVisualForm.GroundTidalWave, FluxParticleKind.Fire,
                    new Color(1.00f, 0.28f, 0.04f), new Color(1.00f, 0.72f, 0.14f),
                    debris: true, range: 26f, radius: 2.05f, surface: SurfaceState.Molten),

                [ElementalFusion.Inferna] = Make(2, TripleCataclysm.None, "Inferna", "Serpente de Fogo",
                    FluxVisualForm.ElementalSerpent, FluxParticleKind.Fire,
                    new Color(1.00f, 0.46f, 0.08f), new Color(1.00f, 0.86f, 0.25f),
                    push: true, range: 34f, radius: 1.55f, surface: SurfaceState.Burning),

                [ElementalFusion.Solis] = Make(2, TripleCataclysm.None, "Solis", "Lança Solar",
                    FluxVisualForm.PrismaticCuttingBeam, FluxParticleKind.Fire,
                    new Color(1.00f, 0.90f, 0.34f), new Color(1.00f, 0.48f, 0.08f),
                    range: 42f, radius: 0.92f, surface: SurfaceState.Burning),

                [ElementalFusion.Cineris] = Make(2, TripleCataclysm.None, "Cineris", "Muralha de Chamas Negras",
                    FluxVisualForm.GroundGeyserTrail, FluxParticleKind.Fire,
                    new Color(0.68f, 0.10f, 0.48f), new Color(0.16f, 0.02f, 0.24f),
                    darkCore: true, flameGeyser: true, range: 28f, radius: 1.75f, surface: SurfaceState.Burning),

                [ElementalFusion.Stella] = Make(2, TripleCataclysm.None, "Stella", "Mini-Sol Guiado",
                    FluxVisualForm.GuidedCelestialOrb, FluxParticleKind.Fire,
                    new Color(1.00f, 0.62f, 0.16f), new Color(1.00f, 0.92f, 0.45f),
                    gravisLens: true, pull: true, range: 32f, radius: 1.85f, surface: SurfaceState.Burning),

                [ElementalFusion.Arena] = Make(2, TripleCataclysm.None, "Arena", "Lâminas de Areia",
                    FluxVisualForm.CrescentSlashWave, FluxParticleKind.Smoke,
                    new Color(0.88f, 0.72f, 0.38f), new Color(0.66f, 0.50f, 0.24f),
                    push: true, range: 30f, radius: 1.65f),

                [ElementalFusion.Crysta] = Make(2, TripleCataclysm.None, "Crysta", "Trilha de Cristais",
                    FluxVisualForm.GroundGeyserTrail, FluxParticleKind.Spark,
                    new Color(0.52f, 0.96f, 0.92f), new Color(0.90f, 1.00f, 0.98f),
                    centralBeam: true, range: 32f, radius: 1.45f, spikes: FluxGroundSpikeType.Crystal),

                [ElementalFusion.Obside] = Make(2, TripleCataclysm.None, "Obside", "Barragem de Obsidiana",
                    FluxVisualForm.CircleBarrageGatling, FluxParticleKind.Dark,
                    new Color(0.28f, 0.12f, 0.48f), new Color(0.72f, 0.32f, 1.00f),
                    darkCore: true, range: 32f, radius: 1.45f, subCount: 3, spikes: FluxGroundSpikeType.Obsidian, surface: SurfaceState.Obsidian),

                [ElementalFusion.Seismos] = Make(2, TripleCataclysm.None, "Seismos", "Terremoto Linear",
                    FluxVisualForm.GroundGeyserTrail, FluxParticleKind.Smoke,
                    new Color(0.74f, 0.46f, 0.22f), new Color(0.45f, 0.30f, 0.18f),
                    debris: true, range: 30f, radius: 1.95f, spikes: FluxGroundSpikeType.Stone),

                [ElementalFusion.Fulgur] = Make(2, TripleCataclysm.None, "Fulgur", "Teia de Relâmpagos",
                    FluxVisualForm.LivingTendrilsWeb, FluxParticleKind.Spark,
                    new Color(0.95f, 0.95f, 0.28f), new Color(0.65f, 0.90f, 1.00f),
                    lightning: true, range: 36f, radius: 1.45f, subCount: 3),

                [ElementalFusion.Vacuus] = Make(2, TripleCataclysm.None, "Vacuus", "Broca de Vácuo",
                    FluxVisualForm.SpiralDrillTunnel, FluxParticleKind.Dark,
                    new Color(0.36f, 0.56f, 0.72f), new Color(0.22f, 0.08f, 0.44f),
                    darkCore: true, pull: true, range: 34f, radius: 1.55f),

                [ElementalFusion.Vortex] = Make(2, TripleCataclysm.None, "Vortex", "Broca Ciclônica",
                    FluxVisualForm.SpiralDrillTunnel, FluxParticleKind.Wind,
                    new Color(0.36f, 0.90f, 0.82f), new Color(0.80f, 1.00f, 0.96f),
                    gravisLens: true, pull: true, range: 34f, radius: 1.75f),

                [ElementalFusion.Eclipsa] = Make(2, TripleCataclysm.None, "Eclipsa", "Cortes de Eclipse",
                    FluxVisualForm.CrescentSlashWave, FluxParticleKind.Dark,
                    new Color(0.90f, 0.80f, 1.00f), new Color(0.16f, 0.04f, 0.32f),
                    luxCut: true, darkCore: true, range: 36f, radius: 1.75f),

                [ElementalFusion.Quasar] = Make(2, TripleCataclysm.None, "Quasar", "Canhão Pulsar",
                    FluxVisualForm.PrismaticCuttingBeam, FluxParticleKind.Spark,
                    new Color(0.76f, 0.92f, 1.00f), new Color(0.45f, 0.68f, 1.00f),
                    railgunRings: true, push: true, range: 42f, radius: 1.15f),

                [ElementalFusion.Nihil] = Make(2, TripleCataclysm.None, "Nihil", "Buraco Negro Portátil",
                    FluxVisualForm.GuidedCelestialOrb, FluxParticleKind.Dark,
                    new Color(0.48f, 0.12f, 0.86f), new Color(0.10f, 0.02f, 0.22f),
                    gravisLens: true, darkCore: true, debris: true, pull: true, range: 32f, radius: 2.15f)
            };
        }

        // ==================== 3. AS 35 FUSÕES TRIPLAS EM LATIM (3º CÍRCULO) ====================
        private static Dictionary<TripleCataclysm, FluxTripleSpec> BuildTripleTable()
        {
            var d = new Dictionary<TripleCataclysm, FluxTripleSpec>(35);
            void Add(FluxTripleSpec s) => d[s.Key] = s;

            // ---- A. 15 COMBOS COM LUX (Cortam magias + esculpem sulcos no terreno) ----
            // 1+2+5 Aqua + Ignis + Lux -> K: Cortina Luminosa de Vapor + Feixe Cortante
            Add(Make(3, TripleCataclysm.Mirage, "Solivapor", "Cortina Solar de Vapor",
                FluxVisualForm.EtherealAuroraCurtain, FluxParticleKind.Smoke,
                new Color(1.00f, 0.90f, 0.62f), new Color(0.76f, 0.94f, 1.00f),
                luxCut: true, centralBeam: true, range: 50f, radius: 1.85f, subCount: 3, surface: SurfaceState.Burning));

            // 1+3+5 Aqua + Terra + Lux -> J: Tridente Prismático + Cristais no Solo
            Add(Make(3, TripleCataclysm.Opalis, "Vitrilux", "Tridente Prismático de Cristal",
                FluxVisualForm.PrismaticCuttingBeam, FluxParticleKind.Spark,
                new Color(0.48f, 0.96f, 0.94f), new Color(1.00f, 0.88f, 0.48f),
                luxCut: true, prismTrident: true, range: 52f, radius: 1.45f, spikes: FluxGroundSpikeType.Crystal, surface: SurfaceState.Wet));

            // 1+4+5 Aqua + Ventus + Lux -> K: 3 Fitas Gigantes de Aurora Polar + Feixe Cortante
            Add(Make(3, TripleCataclysm.Aurora, "Borealis", "Cortina de Aurora Polar",
                FluxVisualForm.EtherealAuroraCurtain, FluxParticleKind.Ice,
                new Color(0.32f, 0.94f, 1.00f), new Color(0.98f, 0.88f, 0.40f),
                luxCut: true, centralBeam: true, range: 54f, radius: 1.95f, subCount: 3, spikes: FluxGroundSpikeType.Ice, surface: SurfaceState.Frozen));

            // 1+5+6 Aqua + Lux + Umbra -> A: Serpentes Gêmeas (Luz Branca + Abismo Roxo)
            Add(Make(3, TripleCataclysm.Styx, "Crepusculum", "Serpentes Gêmeas do Crepúsculo",
                FluxVisualForm.ElementalSerpent, FluxParticleKind.Fluid,
                new Color(0.90f, 0.96f, 1.00f), new Color(0.52f, 0.14f, 0.94f),
                luxCut: true, twinSerpent: true, range: 48f, radius: 1.80f, surface: SurfaceState.Wet));

            // 1+5+7 Aqua + Lux + Gravis -> G: Broca Oceânica Relativística + Feixe Cortante
            Add(Make(3, TripleCataclysm.Tidalux, "Aequorlux", "Broca Oceânica de Luz",
                FluxVisualForm.SpiralDrillTunnel, FluxParticleKind.Fluid,
                new Color(0.28f, 0.84f, 1.00f), new Color(1.00f, 0.88f, 0.42f),
                luxCut: true, gravisLens: true, centralBeam: true, railgunRings: true, range: 54f, radius: 1.85f, surface: SurfaceState.Wet));

            // 2+3+5 Ignis + Terra + Lux -> D: Sulco Vulcânico + Feixe Solar -> Clímax: Erupção em Cadeia!
            Add(Make(3, TripleCataclysm.Vitrifica, "Fornax", "Sulco Solar de Magma",
                FluxVisualForm.GroundGeyserTrail, FluxParticleKind.Fire,
                new Color(1.00f, 0.82f, 0.30f), new Color(1.00f, 0.30f, 0.04f),
                luxCut: true, centralBeam: true, flameGeyser: true, range: 52f, radius: 1.85f,
                surface: SurfaceState.Molten, climax: FluxClimaxType.VolcanicTrenchEruption));

            // 2+4+5 Ignis + Ventus + Lux -> A + J: Dragão Solar envolvendo Feixe Colossal -> Clímax: Supernova!
            Add(Make(3, TripleCataclysm.Supernova, "Solaris", "Dragão de Plasma Solar",
                FluxVisualForm.ElementalSerpent, FluxParticleKind.Fire,
                new Color(1.00f, 0.88f, 0.28f), new Color(1.00f, 0.42f, 0.06f),
                luxCut: true, centralBeam: true, push: true, range: 56f, radius: 2.05f,
                surface: SurfaceState.Burning, climax: FluxClimaxType.SolarSupernova));

            // 2+5+6 Ignis + Lux + Umbra -> B: Halo de Eclipse disparando Cortes de Chama Negra!
            Add(Make(3, TripleCataclysm.Coronam, "Umbrisol", "Halo de Cortes do Eclipse",
                FluxVisualForm.CrescentSlashWave, FluxParticleKind.Fire,
                new Color(1.00f, 0.72f, 0.16f), new Color(0.28f, 0.04f, 0.42f),
                luxCut: true, darkCore: true, eclipseHalo: true, range: 48f, radius: 2.15f, surface: SurfaceState.Burning));

            // 2+5+7 Ignis + Lux + Gravis -> E: Mini-Sol Colapsante Guiado -> Clímax: Colapso Estelar!
            Add(Make(3, TripleCataclysm.Hypernova, "Sideralis", "Estrela Colapsante Guiada",
                FluxVisualForm.GuidedCelestialOrb, FluxParticleKind.Fire,
                new Color(1.00f, 0.92f, 0.52f), new Color(1.00f, 0.46f, 0.10f),
                luxCut: true, gravisLens: true, centralBeam: true, debris: true, pull: true, range: 46f, radius: 2.65f,
                surface: SurfaceState.Burning, climax: FluxClimaxType.StellarCollapse));

            // 3+4+5 Terra + Ventus + Lux -> I: Feixe Cortante + 3 Relâmpagos Dourados de Areia
            Add(Make(3, TripleCataclysm.Sirocco, "Fulminaris", "Tempestade Elétrica Dourada",
                FluxVisualForm.LivingTendrilsWeb, FluxParticleKind.Spark,
                new Color(1.00f, 0.86f, 0.34f), new Color(0.84f, 0.64f, 0.26f),
                luxCut: true, centralBeam: true, lightning: true, range: 52f, radius: 1.75f, subCount: 4));

            // 3+5+6 Terra + Lux + Umbra -> B: Rajada Colossal de Meias-Luas Negras (4m!) + Obsidiana
            Add(Make(3, TripleCataclysm.Obsilux, "Noxlamina", "Meias-Luas de Luz Negra",
                FluxVisualForm.CrescentSlashWave, FluxParticleKind.Dark,
                new Color(0.88f, 0.74f, 1.00f), new Color(0.16f, 0.04f, 0.32f),
                luxCut: true, darkCore: true, range: 50f, radius: 2.60f, spikes: FluxGroundSpikeType.Obsidian, surface: SurfaceState.Obsidian));

            // 3+5+7 Terra + Lux + Gravis -> C: 5 Círculos Orbitais disparando Chuva Horizontal de Meteoritos!
            Add(Make(3, TripleCataclysm.Astralith, "Caelestis", "Barragem Orbital de Meteoritos",
                FluxVisualForm.CircleBarrageGatling, FluxParticleKind.Spark,
                new Color(0.94f, 0.94f, 0.70f), new Color(0.52f, 0.92f, 1.00f),
                luxCut: true, gravisLens: true, debris: true, range: 52f, radius: 1.85f, subCount: 5, spikes: FluxGroundSpikeType.Crystal));

            // 4+5+6 Ventus + Lux + Umbra -> I: 4 Raios Gigantes Brancos e Negros!
            Add(Make(3, TripleCataclysm.Noxfulgur, "Tonitruum", "Relâmpagos do Eclipse",
                FluxVisualForm.LivingTendrilsWeb, FluxParticleKind.Spark,
                new Color(0.86f, 0.80f, 1.00f), new Color(0.12f, 0.03f, 0.26f),
                luxCut: true, darkCore: true, lightning: true, range: 54f, radius: 1.85f, subCount: 4));

            // 4+5+7 Ventus + Lux + Gravis -> J: Railgun Celestial com 6 Anéis Aceleradores!
            Add(Make(3, TripleCataclysm.Aetherstorm, "Aetherius", "Railgun Celestial",
                FluxVisualForm.PrismaticCuttingBeam, FluxParticleKind.Wind,
                new Color(0.52f, 0.94f, 1.00f), new Color(0.98f, 0.92f, 0.46f),
                luxCut: true, gravisLens: true, railgunRings: true, lightning: true, range: 58f, radius: 1.65f));

            // 5+6+7 Lux + Umbra + Gravis -> E + J: Buraco Negro Guiado + Cilindro Preto/Branco -> Clímax!
            Add(Make(3, TripleCataclysm.Singularis, "Eventus", "Horizonte de Eventos",
                FluxVisualForm.GuidedCelestialOrb, FluxParticleKind.Dark,
                new Color(0.96f, 0.92f, 1.00f), new Color(0.46f, 0.12f, 0.92f),
                luxCut: true, gravisLens: true, darkCore: true, centralBeam: true, debris: true, pull: true,
                range: 46f, radius: 2.95f, climax: FluxClimaxType.EventHorizonCollapse));

            // ---- B. 10 COMBOS COM GRAVIS SEM LUX (Lente gravitacional + Detritos) ----
            // 1+2+7 Aqua + Ignis + Gravis -> E: Esfera Hidrotermal em Ebulição -> Clímax!
            Add(Make(3, TripleCataclysm.Hydroflare, "Fervor", "Esfera Hidrotermal",
                FluxVisualForm.GuidedCelestialOrb, FluxParticleKind.Smoke,
                new Color(0.36f, 0.88f, 1.00f), new Color(1.00f, 0.48f, 0.14f),
                gravisLens: true, pull: true, range: 38f, radius: 2.45f,
                surface: SurfaceState.Wet, climax: FluxClimaxType.HydrothermalImplosion));

            // 1+3+7 Aqua + Terra + Gravis -> H: Tsunami de Lama e Rochas!
            Add(Make(3, TripleCataclysm.Tectonis, "Diluvium", "Tsunami de Lama e Rochas",
                FluxVisualForm.GroundTidalWave, FluxParticleKind.Fluid,
                new Color(0.38f, 0.28f, 0.18f), new Color(0.24f, 0.48f, 0.74f),
                gravisLens: true, debris: true, push: true, range: 36f, radius: 2.85f, surface: SurfaceState.Muddy));

            // 1+4+7 Aqua + Ventus + Gravis -> G: Broca Glacial Giratória!
            Add(Make(3, TripleCataclysm.Maelstrom, "Brumalis", "Broca Glacial Gravitacional",
                FluxVisualForm.SpiralDrillTunnel, FluxParticleKind.Ice,
                new Color(0.42f, 0.92f, 1.00f), new Color(0.18f, 0.56f, 0.96f),
                gravisLens: true, pull: true, range: 42f, radius: 2.15f, spikes: FluxGroundSpikeType.Ice, surface: SurfaceState.Frozen));

            // 1+6+7 Aqua + Umbra + Gravis -> I: 5 Tentáculos Gigantes de Água Negra Abissal!
            Add(Make(3, TripleCataclysm.Leviathan, "Abyssalis", "Tentáculos Abissais",
                FluxVisualForm.LivingTendrilsWeb, FluxParticleKind.Fluid,
                new Color(0.14f, 0.34f, 0.92f), new Color(0.46f, 0.10f, 0.80f),
                gravisLens: true, darkCore: true, pull: true, range: 38f, radius: 2.00f, subCount: 5, surface: SurfaceState.Wet));

            // 2+3+7 Ignis + Terra + Gravis -> C: 4 Círculos Vulcânicos disparando Metralhadora de Meteoros!
            Add(Make(3, TripleCataclysm.Cataclysmus, "Eruptio", "Barragem de Meteoros Vulcânicos",
                FluxVisualForm.CircleBarrageGatling, FluxParticleKind.Fire,
                new Color(1.00f, 0.32f, 0.04f), new Color(1.00f, 0.70f, 0.14f),
                gravisLens: true, debris: true, range: 44f, radius: 2.00f, subCount: 4,
                surface: SurfaceState.Molten, climax: FluxClimaxType.MagmaCataclysm));

            // 2+4+7 Ignis + Ventus + Gravis -> G: Broca de Fogo Espiral!
            Add(Make(3, TripleCataclysm.Ignisfera, "Turboignis", "Broca Espiral de Chamas",
                FluxVisualForm.SpiralDrillTunnel, FluxParticleKind.Fire,
                new Color(1.00f, 0.48f, 0.08f), new Color(1.00f, 0.22f, 0.03f),
                gravisLens: true, debris: true, push: true, range: 42f, radius: 2.15f,
                surface: SurfaceState.Burning, climax: FluxClimaxType.CyclonicEmberBurst));

            // 2+6+7 Ignis + Umbra + Gravis -> E: Sol Negro em Chamas Magenta Guiado!
            Add(Make(3, TripleCataclysm.Oblivion, "Infernus", "Sol Negro em Chamas",
                FluxVisualForm.GuidedCelestialOrb, FluxParticleKind.Fire,
                new Color(0.92f, 0.14f, 0.48f), new Color(0.18f, 0.03f, 0.30f),
                gravisLens: true, darkCore: true, pull: true, range: 38f, radius: 2.55f,
                surface: SurfaceState.Burning, climax: FluxClimaxType.VoidAshCollapse));

            // 3+4+7 Terra + Ventus + Gravis -> C: Catapulta de Monólitos arranca pedras do solo!
            Add(Make(3, TripleCataclysm.Monolith, "Ruina", "Catapulta de Monólitos",
                FluxVisualForm.CircleBarrageGatling, FluxParticleKind.Smoke,
                new Color(0.70f, 0.52f, 0.32f), new Color(0.45f, 0.88f, 0.70f),
                gravisLens: true, debris: true, range: 44f, radius: 2.00f, subCount: 4, spikes: FluxGroundSpikeType.Stone));

            // 3+6+7 Terra + Umbra + Gravis -> D: Fileira de Pilares Gigantes de Obsidiana!
            Add(Make(3, TripleCataclysm.Erebus, "Barathrum", "Pilares do Abismo",
                FluxVisualForm.GroundGeyserTrail, FluxParticleKind.Dark,
                new Color(0.44f, 0.16f, 0.78f), new Color(0.14f, 0.05f, 0.26f),
                gravisLens: true, darkCore: true, debris: true, range: 42f, radius: 2.10f,
                spikes: FluxGroundSpikeType.Obsidian, surface: SurfaceState.Obsidian));

            // 4+6+7 Ventus + Umbra + Gravis -> G: Túnel de Vácuo com Anéis Implosivos!
            Add(Make(3, TripleCataclysm.Voidstorm, "Inanitas", "Túnel de Vácuo Absoluto",
                FluxVisualForm.SpiralDrillTunnel, FluxParticleKind.Dark,
                new Color(0.48f, 0.18f, 0.94f), new Color(0.12f, 0.04f, 0.24f),
                gravisLens: true, darkCore: true, pull: true, range: 44f, radius: 2.15f));

            // ---- C. 10 COMBOS ELEMENTAIS CLÁSSICOS & SOMBRIOS (Zero lança-chamas genérico!) ----
            // 1+2+3 Aqua + Ignis + Terra -> D: Fileira de Gêiseres Vulcânicos de Vapor e Magma!
            Add(Make(3, TripleCataclysm.Caldera, "Aestuarium", "Fileira de Gêiseres Vulcânicos",
                FluxVisualForm.GroundGeyserTrail, FluxParticleKind.Smoke,
                new Color(1.00f, 0.44f, 0.10f), new Color(0.86f, 0.92f, 0.96f),
                flameGeyser: true, range: 36f, radius: 2.20f, surface: SurfaceState.Molten));

            // 1+2+4 Aqua + Ignis + Ventus -> F: Nuvem de Tufão Guiada chovendo Raios e Vapor!
            Add(Make(3, TripleCataclysm.Tempestas, "Procella", "Tufão Guiado de Relâmpagos",
                FluxVisualForm.GuidedStormCloud, FluxParticleKind.Smoke,
                new Color(0.88f, 0.86f, 0.78f), new Color(0.38f, 0.86f, 1.00f),
                lightning: true, push: true, range: 38f, radius: 2.85f, surface: SurfaceState.Wet));

            // 1+2+6 Aqua + Ignis + Umbra -> F: Nuvem Tóxica de Enxofre com Combustão Verde-Roxa!
            Add(Make(3, TripleCataclysm.Sulfur, "Fumigatio", "Nuvem Inflamável de Enxofre",
                FluxVisualForm.GuidedStormCloud, FluxParticleKind.Fire,
                new Color(0.64f, 0.92f, 0.14f), new Color(0.46f, 0.14f, 0.72f),
                flameGeyser: true, range: 36f, radius: 2.65f, surface: SurfaceState.Muddy));

            // 1+3+4 Aqua + Terra + Ventus -> C: 5 Círculos disparando Barragem Colossal de Granizo & Gelo!
            Add(Make(3, TripleCataclysm.Avalanche, "Grandinis", "Barragem de Granizo Glacial",
                FluxVisualForm.CircleBarrageGatling, FluxParticleKind.Ice,
                new Color(0.62f, 0.92f, 1.00f), new Color(0.86f, 0.96f, 1.00f),
                debris: true, range: 44f, radius: 2.00f, subCount: 5, spikes: FluxGroundSpikeType.Ice, surface: SurfaceState.Frozen));

            // 1+3+6 Aqua + Terra + Umbra -> H: Maré de Pântano Ácido Borbulhante!
            Add(Make(3, TripleCataclysm.Miasma, "Paludis", "Maré de Pântano Ácido",
                FluxVisualForm.GroundTidalWave, FluxParticleKind.Fluid,
                new Color(0.42f, 0.86f, 0.20f), new Color(0.34f, 0.14f, 0.54f),
                range: 34f, radius: 2.75f, surface: SurfaceState.Muddy));

            // 1+4+6 Aqua + Ventus + Umbra -> K: Cortina de Geada Negra!
            Add(Make(3, TripleCataclysm.Noxgelu, "Algor", "Cortina de Geada Sombria",
                FluxVisualForm.EtherealAuroraCurtain, FluxParticleKind.Ice,
                new Color(0.48f, 0.38f, 0.96f), new Color(0.56f, 0.92f, 1.00f),
                darkCore: true, range: 40f, radius: 2.15f, subCount: 3, spikes: FluxGroundSpikeType.Ice, surface: SurfaceState.Frozen));

            // 2+3+4 Ignis + Terra + Ventus -> H: Muralha Piroclástica Rolante -> Clímax!
            Add(Make(3, TripleCataclysm.Pyroclast, "Cinerator", "Onda Piroclástica Rolante",
                FluxVisualForm.GroundTidalWave, FluxParticleKind.Fire,
                new Color(1.00f, 0.36f, 0.06f), new Color(0.28f, 0.22f, 0.20f),
                debris: true, push: true, range: 36f, radius: 2.95f,
                surface: SurfaceState.Burning, climax: FluxClimaxType.PyroclasticShockwave));

            // 2+3+6 Ignis + Terra + Umbra -> D: Fileira de Obsidiana Ardente + Colunas de Fogo Negro!
            Add(Make(3, TripleCataclysm.Tartarus, "Avernus", "Erupção de Obsidiana Ardente",
                FluxVisualForm.GroundGeyserTrail, FluxParticleKind.Fire,
                new Color(0.86f, 0.16f, 0.28f), new Color(0.18f, 0.05f, 0.24f),
                darkCore: true, flameGeyser: true, debris: true, range: 38f, radius: 2.15f,
                spikes: FluxGroundSpikeType.Obsidian, surface: SurfaceState.Molten));

            // 2+4+6 Ignis + Ventus + Umbra -> A: Dragão de Chama Negra serpenteando no ar!
            Add(Make(3, TripleCataclysm.Cineravortex, "Maleflamma", "Dragão de Chama Negra",
                FluxVisualForm.ElementalSerpent, FluxParticleKind.Fire,
                new Color(0.78f, 0.10f, 0.46f), new Color(1.00f, 0.38f, 0.10f),
                darkCore: true, range: 44f, radius: 2.00f, surface: SurfaceState.Burning));

            // 3+4+6 Terra + Ventus + Umbra -> B: Tempestade de Lâminas Negras em Meia-Lua!
            Add(Make(3, TripleCataclysm.Desolatio, "Caligo", "Tempestade de Lâminas Negras",
                FluxVisualForm.CrescentSlashWave, FluxParticleKind.Dark,
                new Color(0.46f, 0.22f, 0.68f), new Color(0.20f, 0.14f, 0.20f),
                darkCore: true, debris: true, range: 42f, radius: 2.25f, spikes: FluxGroundSpikeType.Obsidian));

            return d;
        }
    }
}
