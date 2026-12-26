using System.Collections.Generic;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Execution;
using MagicWorld.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace MagicWorld.Magic.Visuals
{
    public enum DomainCollapseStyle : byte
    {
        DominoCrystalConvergence = 0, // Opção 1: Barreira estilhaça + Dominó + 8 Cristais convergem no centro
        TectonicSinkIntoEarth = 1     // Opção 2: Energia escorre p/ chão + Barreira desce + 8 Monólitos afundam na terra com poeira!
    }

    public enum DomainSanctuaryStyle : byte
    {
        AquaSanctuary = 0,       // Aqua (Santuário de Safira + gêiseres d'água + arcos líquidos)
        NimbusTempestCage = 1,   // Nimbus, Procella (Gaiola de Relâmpagos + chuva torrencial)
        TenebraeEclipseCage = 2, // Tenebrae (Santuário de Obsidiana do Eclipse + gaiola elétrica sombria)
        IridisLaserDome = 3,     // Iridis (Coliseu de Mármore Dourado + feixes arco-íris cruzando entre pilares!)
        GlaciesFrostDome = 4,    // Glacies (8 Obeliscos Cristalinos + nevasca horizontal cortante)
        HyperboreaAuroraDome = 5,// Hyperborea (Santuário Glacial Aurora + raios de gelo entre pilares + nevasca)
        BrumaDarkFrostDome = 6,  // Bruma (Monólitos das Trevas + nevasca violeta + raios sombrios)
        NebulaSteamSanctuary = 7,// Nebula (Santuário de Bronze Termal + gêiseres de vapor branco)
        LutumSwampSanctuary = 8, // Lutum (Monólitos Terrosos + gêiseres viscosos de lama)
        VenenumAcidSanctuary = 9,// Venenum, Putredo (Santuário Alquímico Tóxico + gêiseres ácidos + fumaça)
        PestilentiaSulfurDome = 10,// Pestilentia, Fumigatio (Santuário de Enxofre Inflamável + arcos + labaredas)
        CinerisBlackFlameDome = 11 // Cineris (Monólitos Carbonizados + fogueira de chamas negras + arcos magenta)
    }

    /// <summary>
    /// Construtor AAA de Expansão de Domínio / Santuário Rúnico (Arquétipo #4 Storm — Ideia 2, estilo Jujutsu Kaisen / Bleach!):
    /// - 8 Monólitos Góticos Rúnicos 3D (SM_VFX_Domain_SanctuaryPillar.fbx) brotando do solo em círculo ao redor da área,
    ///   cada um com canaletas rúnicas verticais luminosas, pontas góticas e um cristal elemental flutuante no topo!
    /// - Cúpula / Barreira Translúcida de Expansão de Domínio (SM_VFX_Domain_BarrierVeil.fbx + DomainBarrierVeil.shader)
    ///   subindo do chão para enclausurar a arena sem obstruir a visão PvP — e estilhaçando como vidro ao encerrar!
    /// - Ecossistema vivo entre os 8 pilares: gaiola de relâmpagos pilar-a-pilar, feixes arco-íris cruzados,
    ///   nevasca horizontal cortante ou gêiseres de vapor/lama/ácido/chama negra jorrando dentro do santuário!
    /// 100% sharedMaterial + MaterialPropertyBlock (ZERO clonagem) e ShadowCastingMode.Off.
    /// </summary>
    public static class StormVisualBuilder
    {
        private static readonly int StoneColorId = Shader.PropertyToID("_StoneColor");
        private static readonly int ShadowColorId = Shader.PropertyToID("_ShadowColor");
        private static readonly int RuneGlowColorId = Shader.PropertyToID("_RuneGlowColor");
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        private static readonly int MonolithParamsId = Shader.PropertyToID("_MonolithParams");
        private static readonly int DissolveAmountId = Shader.PropertyToID("_DissolveAmount");

        private static readonly int LatticeColorId = Shader.PropertyToID("_LatticeColor");
        private static readonly int VeilTintId = Shader.PropertyToID("_VeilTint");
        private static readonly int BarrierParamsId = Shader.PropertyToID("_BarrierParams");

        public static DomainCollapseStyle ActiveCollapseStyle = DomainCollapseStyle.DominoCrystalConvergence;

        private static Material _sharedMonolithMat;
        private static Material _sharedBarrierMat;
        private static MaterialPropertyBlock _mpb;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _sharedMonolithMat = null;
            _sharedBarrierMat = null;
            _mpb = null;
        }

        private static MaterialPropertyBlock Mpb => _mpb ?? (_mpb = new MaterialPropertyBlock());

        public static Material GetSharedMonolithMaterial()
        {
            if (_sharedMonolithMat == null)
            {
                Shader sh = Shader.Find("Custom/MagicWorld/DomainMonolith")
                    ?? Shader.Find("Custom/MagicWorld/ArcaneAstrolabeRing")
                    ?? Shader.Find("Universal Render Pipeline/Unlit");
                _sharedMonolithMat = new Material(sh) { name = "MAT_DomainMonolith_Shared", enableInstancing = true };
            }
            return _sharedMonolithMat;
        }

        public static Material GetSharedBarrierMaterial()
        {
            if (_sharedBarrierMat == null)
            {
                Shader sh = Shader.Find("Custom/MagicWorld/DomainBarrierVeil")
                    ?? Shader.Find("Custom/MagicWorld/VortexScroll")
                    ?? Shader.Find("Universal Render Pipeline/Particles/Unlit");
                _sharedBarrierMat = new Material(sh) { name = "MAT_DomainBarrierVeil_Shared", enableInstancing = true };
            }
            return _sharedBarrierMat;
        }

        public struct SanctuaryPalette
        {
            public DomainSanctuaryStyle Style;
            public Color StoneBase;
            public Color StoneShadow;
            public Color RuneGlowHdr;
            public Color RimHdr;
            public Color BarrierLatticeHdr;
            public Color BarrierTint;
            public Color EffectPrimary;
            public Color EffectSecondary;
            public Color MistColor;
            public float PrismShift;
            public float CrystalMode;
            public float ActionInterval;
            public bool HasLightningCage;
            public bool HasPrismaticLasers;
            public bool HasBlizzardWind;
            public bool HasFloorGeysers;
            public bool UsesFireParticles;
            public bool UsesFluidParticles;
            public bool HasTwilightPenumbra;
            public bool IsCrimsonPenumbra;
            public bool IsDarkStyle;
        }

        public sealed class StormParts
        {
            public Transform Root;
            public StormDynamicAnimator DynamicAnimator;
        }

        public static SanctuaryPalette ResolvePalette(ResolvedElementProfile profile, PentaSpec pentaSpec, FluxTripleSpec fluxSpec)
        {
            DomainSanctuaryStyle style = ResolveStyle(profile, pentaSpec, fluxSpec);
            bool isThird = (pentaSpec != null && pentaSpec.CircleTier >= 3)
                || (fluxSpec != null && fluxSpec.CircleTier >= 3)
                || (profile != null && profile.IsCataclysm);

            switch (style)
            {
                case DomainSanctuaryStyle.IridisLaserDome:
                    return new SanctuaryPalette
                    {
                        Style = style,
                        StoneBase = new Color(0.86f, 0.80f, 0.68f, 1f),      // Mármore Celestial Dourado
                        StoneShadow = new Color(0.32f, 0.24f, 0.16f, 1f),
                        RuneGlowHdr = new Color(2.35f, 1.95f, 1.05f, 1f),
                        RimHdr = new Color(1.65f, 1.45f, 0.90f, 1f),
                        BarrierLatticeHdr = new Color(2.10f, 1.85f, 1.15f, 1f),
                        BarrierTint = new Color(0.28f, 0.42f, 0.56f, 1f),
                        EffectPrimary = new Color(1.00f, 0.88f, 0.42f, 1f),
                        EffectSecondary = new Color(0.45f, 0.96f, 1.00f, 1f),
                        MistColor = new Color(0.96f, 0.92f, 0.78f, 0.34f),
                        PrismShift = 1.0f,
                        CrystalMode = 0.85f,
                        ActionInterval = 0.24f,
                        HasPrismaticLasers = true
                    };

                case DomainSanctuaryStyle.TenebraeEclipseCage:
                    return new SanctuaryPalette
                    {
                        Style = style,
                        StoneBase = new Color(0.14f, 0.10f, 0.24f, 1f),      // Obsidiana do Eclipse
                        StoneShadow = new Color(0.03f, 0.02f, 0.07f, 1f),
                        RuneGlowHdr = new Color(1.90f, 1.10f, 3.40f, 1f),
                        RimHdr = new Color(1.15f, 0.82f, 2.00f, 1f),
                        BarrierLatticeHdr = new Color(1.65f, 0.95f, 3.10f, 1f),
                        BarrierTint = new Color(0.12f, 0.04f, 0.26f, 1f),
                        EffectPrimary = new Color(0.66f, 0.14f, 1.00f, 1f),
                        EffectSecondary = new Color(0.92f, 0.32f, 1.00f, 1f),
                        MistColor = new Color(0.18f, 0.08f, 0.36f, 0.48f),
                        ActionInterval = 0.15f,
                        HasLightningCage = true,
                        HasTwilightPenumbra = true,
                        IsDarkStyle = true
                    };

                case DomainSanctuaryStyle.NimbusTempestCage:
                    return new SanctuaryPalette
                    {
                        Style = style,
                        StoneBase = new Color(0.28f, 0.38f, 0.52f, 1f),      // Basalto-Aço de Tempestade
                        StoneShadow = new Color(0.08f, 0.12f, 0.20f, 1f),
                        RuneGlowHdr = new Color(0.75f, 2.30f, 3.40f, 1f),
                        RimHdr = new Color(1.05f, 1.65f, 2.20f, 1f),
                        BarrierLatticeHdr = new Color(0.65f, 2.10f, 3.10f, 1f),
                        BarrierTint = new Color(0.10f, 0.24f, 0.42f, 1f),
                        EffectPrimary = new Color(0.10f, 0.86f, 1.00f, 1f),
                        EffectSecondary = new Color(0.28f, 0.55f, 1.00f, 1f),
                        MistColor = new Color(0.55f, 0.82f, 0.96f, 0.44f),
                        ActionInterval = 0.16f,
                        HasLightningCage = true,
                        UsesFluidParticles = true,
                        HasTwilightPenumbra = isThird
                    };

                case DomainSanctuaryStyle.HyperboreaAuroraDome:
                    return new SanctuaryPalette
                    {
                        Style = style,
                        StoneBase = new Color(0.56f, 0.84f, 0.92f, 1f),      // Cristal Glacial de Aurora
                        StoneShadow = new Color(0.14f, 0.28f, 0.44f, 1f),
                        RuneGlowHdr = new Color(0.55f, 2.45f, 2.10f, 1f),
                        RimHdr = new Color(1.50f, 1.45f, 0.82f, 1f),
                        BarrierLatticeHdr = new Color(0.50f, 2.35f, 1.95f, 1f),
                        BarrierTint = new Color(0.10f, 0.36f, 0.48f, 1f),
                        EffectPrimary = new Color(0.14f, 1.00f, 0.82f, 1f),
                        EffectSecondary = new Color(0.98f, 0.88f, 0.24f, 1f),
                        MistColor = new Color(0.70f, 0.94f, 1.00f, 0.46f),
                        PrismShift = 0.40f,
                        CrystalMode = 1.0f,
                        ActionInterval = 0.20f,
                        HasLightningCage = true,
                        HasBlizzardWind = true,
                        HasTwilightPenumbra = true
                    };

                case DomainSanctuaryStyle.GlaciesFrostDome:
                    return new SanctuaryPalette
                    {
                        Style = style,
                        StoneBase = new Color(0.50f, 0.80f, 0.94f, 1f),      // Obeliscos de Gelo Cristalino
                        StoneShadow = new Color(0.14f, 0.28f, 0.46f, 1f),
                        RuneGlowHdr = new Color(0.65f, 2.15f, 3.00f, 1f),
                        RimHdr = new Color(1.15f, 1.75f, 2.20f, 1f),
                        BarrierLatticeHdr = new Color(0.65f, 1.95f, 2.80f, 1f),
                        BarrierTint = new Color(0.14f, 0.34f, 0.52f, 1f),
                        EffectPrimary = new Color(0.52f, 0.94f, 1.00f, 1f),
                        EffectSecondary = new Color(0.88f, 0.98f, 1.00f, 1f),
                        MistColor = new Color(0.72f, 0.95f, 1.00f, 0.46f),
                        CrystalMode = 1.0f,
                        ActionInterval = 0.38f,
                        HasBlizzardWind = true
                    };

                case DomainSanctuaryStyle.BrumaDarkFrostDome:
                    return new SanctuaryPalette
                    {
                        Style = style,
                        StoneBase = new Color(0.16f, 0.14f, 0.34f, 1f),      // Obeliscos de Gelo Sombrio
                        StoneShadow = new Color(0.04f, 0.03f, 0.12f, 1f),
                        RuneGlowHdr = new Color(1.15f, 1.25f, 3.20f, 1f),
                        RimHdr = new Color(0.85f, 1.35f, 2.15f, 1f),
                        BarrierLatticeHdr = new Color(0.95f, 0.90f, 2.85f, 1f),
                        BarrierTint = new Color(0.10f, 0.06f, 0.28f, 1f),
                        EffectPrimary = new Color(0.38f, 0.22f, 1.00f, 1f),
                        EffectSecondary = new Color(0.16f, 0.82f, 1.00f, 1f),
                        MistColor = new Color(0.24f, 0.18f, 0.48f, 0.52f),
                        CrystalMode = 0.65f,
                        ActionInterval = 0.18f,
                        HasLightningCage = true,
                        HasBlizzardWind = true,
                        HasTwilightPenumbra = true,
                        IsDarkStyle = true
                    };

                case DomainSanctuaryStyle.NebulaSteamSanctuary:
                    return new SanctuaryPalette
                    {
                        Style = style,
                        StoneBase = new Color(0.52f, 0.42f, 0.32f, 1f),      // Pedra-Bronze Termal
                        StoneShadow = new Color(0.18f, 0.14f, 0.12f, 1f),
                        RuneGlowHdr = new Color(2.25f, 1.45f, 0.72f, 1f),
                        RimHdr = new Color(1.45f, 1.20f, 0.92f, 1f),
                        BarrierLatticeHdr = new Color(1.65f, 1.75f, 1.95f, 1f),
                        BarrierTint = new Color(0.42f, 0.46f, 0.52f, 1f),
                        EffectPrimary = new Color(0.92f, 0.96f, 1.00f, 1f),
                        EffectSecondary = new Color(1.00f, 0.68f, 0.32f, 1f),
                        MistColor = new Color(0.88f, 0.92f, 0.98f, 0.64f),
                        ActionInterval = 0.42f,
                        HasFloorGeysers = true
                    };

                case DomainSanctuaryStyle.LutumSwampSanctuary:
                    return new SanctuaryPalette
                    {
                        Style = style,
                        StoneBase = new Color(0.36f, 0.26f, 0.16f, 1f),      // Monólitos Lamacentos Antigos
                        StoneShadow = new Color(0.12f, 0.08f, 0.04f, 1f),
                        RuneGlowHdr = new Color(1.75f, 1.08f, 0.38f, 1f),
                        RimHdr = new Color(1.05f, 0.76f, 0.42f, 1f),
                        BarrierLatticeHdr = new Color(1.35f, 0.85f, 0.35f, 1f),
                        BarrierTint = new Color(0.24f, 0.16f, 0.08f, 1f),
                        EffectPrimary = new Color(0.50f, 0.34f, 0.18f, 1f),
                        EffectSecondary = new Color(0.75f, 0.50f, 0.24f, 1f),
                        MistColor = new Color(0.36f, 0.24f, 0.14f, 0.56f),
                        ActionInterval = 0.40f,
                        HasFloorGeysers = true,
                        UsesFluidParticles = true
                    };

                case DomainSanctuaryStyle.PestilentiaSulfurDome:
                    return new SanctuaryPalette
                    {
                        Style = style,
                        StoneBase = new Color(0.20f, 0.22f, 0.14f, 1f),      // Obeliscos Corroídos de Enxofre
                        StoneShadow = new Color(0.07f, 0.04f, 0.14f, 1f),
                        RuneGlowHdr = new Color(1.90f, 2.75f, 0.28f, 1f),
                        RimHdr = new Color(1.25f, 1.65f, 0.42f, 1f),
                        BarrierLatticeHdr = new Color(1.65f, 2.35f, 0.25f, 1f),
                        BarrierTint = new Color(0.22f, 0.12f, 0.32f, 1f),
                        EffectPrimary = new Color(0.68f, 1.00f, 0.08f, 1f),
                        EffectSecondary = new Color(0.56f, 0.12f, 0.96f, 1f),
                        MistColor = new Color(0.50f, 0.82f, 0.16f, 0.58f),
                        ActionInterval = 0.20f,
                        HasLightningCage = true,
                        HasFloorGeysers = true,
                        UsesFireParticles = true,
                        HasTwilightPenumbra = isThird,
                        IsDarkStyle = true
                    };

                case DomainSanctuaryStyle.CinerisBlackFlameDome:
                    return new SanctuaryPalette
                    {
                        Style = style,
                        StoneBase = new Color(0.11f, 0.05f, 0.14f, 1f),      // Monólitos Carbonizados Negros
                        StoneShadow = new Color(0.02f, 0.01f, 0.04f, 1f),
                        RuneGlowHdr = new Color(2.85f, 0.26f, 1.15f, 1f),
                        RimHdr = new Color(1.75f, 0.32f, 0.95f, 1f),
                        BarrierLatticeHdr = new Color(2.45f, 0.24f, 1.05f, 1f),
                        BarrierTint = new Color(0.16f, 0.02f, 0.22f, 1f),
                        EffectPrimary = new Color(0.88f, 0.14f, 0.52f, 1f),
                        EffectSecondary = new Color(0.14f, 0.02f, 0.22f, 1f),
                        MistColor = new Color(0.12f, 0.02f, 0.18f, 0.66f),
                        ActionInterval = 0.32f,
                        HasFloorGeysers = true,
                        UsesFireParticles = true,
                        HasTwilightPenumbra = true,
                        IsCrimsonPenumbra = true,
                        IsDarkStyle = true
                    };

                case DomainSanctuaryStyle.VenenumAcidSanctuary:
                    return new SanctuaryPalette
                    {
                        Style = style,
                        StoneBase = new Color(0.16f, 0.20f, 0.18f, 1f),      // Monólitos Alquímicos Corroídos
                        StoneShadow = new Color(0.07f, 0.04f, 0.14f, 1f),
                        RuneGlowHdr = new Color(0.85f, 2.75f, 0.38f, 1f),
                        RimHdr = new Color(0.75f, 1.75f, 0.52f, 1f),
                        BarrierLatticeHdr = new Color(0.72f, 2.40f, 0.34f, 1f),
                        BarrierTint = new Color(0.14f, 0.24f, 0.16f, 1f),
                        EffectPrimary = new Color(0.42f, 0.96f, 0.22f, 1f),
                        EffectSecondary = new Color(0.42f, 0.14f, 0.72f, 1f),
                        MistColor = new Color(0.32f, 0.86f, 0.20f, 0.58f),
                        ActionInterval = 0.36f,
                        HasFloorGeysers = true,
                        UsesFluidParticles = true,
                        HasTwilightPenumbra = isThird,
                        IsDarkStyle = true
                    };

                default: // AquaSanctuary
                    return new SanctuaryPalette
                    {
                        Style = style,
                        StoneBase = new Color(0.28f, 0.46f, 0.66f, 1f),      // Pedra-Safira Oceânica
                        StoneShadow = new Color(0.07f, 0.14f, 0.26f, 1f),
                        RuneGlowHdr = new Color(0.35f, 1.95f, 3.10f, 1f),
                        RimHdr = new Color(0.95f, 1.55f, 2.15f, 1f),
                        BarrierLatticeHdr = new Color(0.35f, 1.75f, 2.85f, 1f),
                        BarrierTint = new Color(0.08f, 0.26f, 0.46f, 1f),
                        EffectPrimary = new Color(0.18f, 0.78f, 1.00f, 1f),
                        EffectSecondary = new Color(0.72f, 0.96f, 1.00f, 1f),
                        MistColor = new Color(0.45f, 0.82f, 1.00f, 0.44f),
                        CrystalMode = 0.45f,
                        ActionInterval = 0.36f,
                        HasFloorGeysers = true,
                        UsesFluidParticles = true
                    };
            }
        }

        private static DomainSanctuaryStyle ResolveStyle(ResolvedElementProfile profile, PentaSpec pentaSpec, FluxTripleSpec fluxSpec)
        {
            TripleCataclysm cat = pentaSpec != null && pentaSpec.Key != TripleCataclysm.None
                ? pentaSpec.Key
                : (fluxSpec != null && fluxSpec.Key != TripleCataclysm.None
                    ? fluxSpec.Key
                    : (profile != null ? profile.Cataclysm : TripleCataclysm.None));

            switch (cat)
            {
                case TripleCataclysm.Mirage:    return DomainSanctuaryStyle.IridisLaserDome;
                case TripleCataclysm.Aurora:    return DomainSanctuaryStyle.HyperboreaAuroraDome;
                case TripleCataclysm.Noxfulgur: return DomainSanctuaryStyle.TenebraeEclipseCage;
                case TripleCataclysm.Tempestas: return DomainSanctuaryStyle.NimbusTempestCage;
                case TripleCataclysm.Sulfur:    return DomainSanctuaryStyle.PestilentiaSulfurDome;
                case TripleCataclysm.Miasma:    return DomainSanctuaryStyle.VenenumAcidSanctuary;
                case TripleCataclysm.Noxgelu:   return DomainSanctuaryStyle.BrumaDarkFrostDome;
            }

            if (profile != null && profile.IsFusion)
            {
                switch (profile.Fusion)
                {
                    case ElementalFusion.Glacies: return DomainSanctuaryStyle.GlaciesFrostDome;
                    case ElementalFusion.Nebula:  return DomainSanctuaryStyle.NebulaSteamSanctuary;
                    case ElementalFusion.Lutum:   return DomainSanctuaryStyle.LutumSwampSanctuary;
                    case ElementalFusion.Venenum: return DomainSanctuaryStyle.VenenumAcidSanctuary;
                    case ElementalFusion.Cineris: return DomainSanctuaryStyle.CinerisBlackFlameDome;
                    case ElementalFusion.Fulgur:  return DomainSanctuaryStyle.TenebraeEclipseCage;
                    case ElementalFusion.Prisma:  return DomainSanctuaryStyle.IridisLaserDome;
                }
            }

            if (profile != null)
            {
                if (profile.FreezesTarget) return DomainSanctuaryStyle.GlaciesFrostDome;
                if (profile.CorrodesBlocks) return DomainSanctuaryStyle.VenenumAcidSanctuary;
                if (profile.CreatesMud) return DomainSanctuaryStyle.LutumSwampSanctuary;
                if (profile.ObscuresVision) return DomainSanctuaryStyle.NebulaSteamSanctuary;
            }
            return DomainSanctuaryStyle.AquaSanctuary;
        }

        // ==================== CONSTRUTOR PRINCIPAL: EXPANSÃO DE DOMÍNIO / SANTUÁRIO RÚNICO ====================

        public static StormParts BuildStormDomain(
            Transform parent,
            ResolvedElementProfile profile,
            PentaSpec pentaSpec,
            FluxTripleSpec fluxSpec,
            float baseRadius,
            bool compactGuidedMode = false,
            CombatantIdentity owner = null)
        {
            SanctuaryPalette pal = ResolvePalette(profile, pentaSpec, fluxSpec);
            SpellVfxLibrary lib = SpellVfxLibrary.Load();

            Mesh pillarMesh = lib != null && lib.domainSanctuaryPillarMesh != null
                ? lib.domainSanctuaryPillarMesh
                : ProceduralSpellMeshCache.GetCrystalSpikeMesh();
            Mesh veilMesh = lib != null && lib.domainBarrierVeilMesh != null
                ? lib.domainBarrierVeilMesh
                : null;
            Material monolithMat = GetSharedMonolithMaterial();
            Material barrierMat = GetSharedBarrierMaterial();

            float domainRadius = compactGuidedMode
                ? Mathf.Clamp(baseRadius * 1.45f, 3.6f, 6.2f)
                : Mathf.Clamp(baseRadius * 1.28f, 6.2f, 17.5f);
            float pillarScale = compactGuidedMode
                ? Mathf.Clamp(domainRadius * 0.11f, 0.45f, 0.70f)
                : Mathf.Clamp(domainRadius * 0.105f, 0.72f, 1.55f);
            // SM_VFX_Domain_SanctuaryPillar tem 11.4m de altura base -> altura final entre ~8.2m e ~17.5m!
            float crownHeight = 10.35f * pillarScale;
            float barrierHeight = crownHeight * 1.38f;

            GameObject root = new GameObject($"DomainSanctuary_{pal.Style}");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;

            // 1) Anel Monumental de 8 Monólitos Góticos Rúnicos (4 em modo FLUX compacto)
            int pillarCount = compactGuidedMode ? 4 : 8;
            Transform[] pillars = new Transform[pillarCount];
            Renderer[] pillarRenderers = new Renderer[pillarCount];
            Vector3[] pillarTargetScales = new Vector3[pillarCount];

            for (int i = 0; i < pillarCount; i++)
            {
                float ang = (i / (float)pillarCount) * Mathf.PI * 2f;
                Vector3 localPos = new Vector3(Mathf.Cos(ang) * domainRadius, -0.25f, Mathf.Sin(ang) * domainRadius);
                // Face voltada para o centro do santuário
                Quaternion rot = Quaternion.Euler(0f, -ang * Mathf.Rad2Deg, 0f);
                Vector3 targetS = Vector3.one * pillarScale;

                GameObject pilGo = CreateMeshLayer(root.transform, $"SanctuaryMonolith_{i}", pillarMesh,
                    localPos, rot, new Vector3(targetS.x, 0.02f, targetS.z), monolithMat, out Renderer pilR);
                ApplyMonolithMpb(pilR, pal, pillarIndex: i, pulse: 1.0f, dissolve: 0f);
                pillars[i] = pilGo.transform;
                pillarRenderers[i] = pilR;
                pillarTargetScales[i] = targetS;
            }

            // 2) Cúpula / Barreira Translúcida de Expansão de Domínio subindo do solo!
            Renderer barrierR = null;
            Transform barrierTr = null;
            if (veilMesh != null)
            {
                GameObject veilGo = CreateMeshLayer(root.transform, "DomainBarrierVeil", veilMesh,
                    Vector3.zero, Quaternion.identity, new Vector3(domainRadius * 1.04f, barrierHeight, domainRadius * 1.04f), barrierMat, out barrierR);
                ApplyBarrierMpb(barrierR, pal, rise: 0.02f, shatter: 0f, alphaBase: compactGuidedMode ? 0.28f : 0.40f);
                barrierTr = veilGo.transform;
            }

            // 3) Selo Rúnico no Solo + Anel de Choque de Expansão!
            Transform groundSealTr = null;
            if (!compactGuidedMode)
            {
                GameObject gSeal = LuminousAoECircleBuilder.CreateGroundMagicCircle(
                    root.transform, "DomainSanctuaryFloorSeal",
                    radius: domainRadius * 1.02f,
                    elementColor: pal.EffectPrimary,
                    out _,
                    intensity: 2.15f);
                if (gSeal != null)
                {
                    gSeal.transform.localPosition = Vector3.up * 0.14f;
                    groundSealTr = gSeal.transform;
                }
            }
            AnimeImpactFX.SpawnFlightMachRing(parent.position + Vector3.up * 0.35f, Vector3.up, pal.RuneGlowHdr, domainRadius * 0.95f);

            // 4) Luz Central do Santuário (sem sombras)
            GameObject lightGo = new GameObject("DomainSanctuaryLight");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = Vector3.up * (crownHeight * 0.45f);
            Light domLight = lightGo.AddComponent<Light>();
            domLight.type = LightType.Point;
            domLight.color = pal.EffectPrimary;
            domLight.intensity = 7.5f;
            domLight.range = Mathf.Clamp(domainRadius * 2.6f, 18f, 46f);
            domLight.shadows = LightShadows.None;

            // 5) Clima / Atmosfera Interna dentro do Santuário
            List<ParticleSystem> pss = new List<ParticleSystem>(2);
            if (pal.HasBlizzardWind)
                pss.Add(SpawnSanctuaryBlizzard(root.transform, pal, domainRadius, crownHeight, compactGuidedMode));
            else
                pss.Add(SpawnSanctuaryAmbientParticles(root.transform, pal, domainRadius, crownHeight, compactGuidedMode));
            pss.Add(SpawnSanctuaryFloorMist(root.transform, pal, domainRadius, compactGuidedMode));

            StormDynamicAnimator anim = root.AddComponent<StormDynamicAnimator>();
            anim.Configure(
                pal,
                profile,
                owner,
                pillars, pillarRenderers, pillarTargetScales,
                barrierTr, barrierR,
                groundSealTr, domLight,
                pss.ToArray(),
                domainRadius, crownHeight, compactGuidedMode);

            return new StormParts
            {
                Root = root.transform,
                DynamicAnimator = anim
            };
        }

        // ==================== HELPERS DE MALHA, MPB & PARTÍCULAS ====================

        private static GameObject CreateMeshLayer(Transform parent, string name, Mesh mesh, Vector3 localPos, Quaternion localRot, Vector3 localScale, Material mat, out Renderer rend)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;
            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            rend = mr;
            return go;
        }

        public static void ApplyMonolithMpb(Renderer r, in SanctuaryPalette pal, int pillarIndex, float pulse, float dissolve, float flowSpeed = 2.6f)
        {
            if (r == null) return;
            Color runeCol = pal.RuneGlowHdr;
            if (pal.PrismShift > 0.7f)
            {
                // Cada um dos 8 monólitos de Iridis brilha em uma cor distinta do arco-íris!
                Color hue = Color.HSVToRGB((pillarIndex / 8f) % 1f, 0.78f, 1.0f);
                runeCol = hue * 2.4f;
            }
            MaterialPropertyBlock b = Mpb;
            b.Clear();
            b.SetColor(StoneColorId, pal.StoneBase);
            b.SetColor(ShadowColorId, pal.StoneShadow);
            b.SetColor(RuneGlowColorId, runeCol);
            b.SetColor(RimColorId, pal.RimHdr);
            b.SetVector(MonolithParamsId, new Vector4(flowSpeed, pulse, pal.PrismShift, pal.CrystalMode));
            b.SetFloat(DissolveAmountId, Mathf.Clamp01(dissolve));
            r.SetPropertyBlock(b);
        }

        public static void ApplyBarrierMpb(Renderer r, in SanctuaryPalette pal, float rise, float shatter, float alphaBase)
        {
            if (r == null) return;
            MaterialPropertyBlock b = Mpb;
            b.Clear();
            b.SetColor(LatticeColorId, pal.BarrierLatticeHdr);
            b.SetColor(VeilTintId, pal.BarrierTint);
            b.SetVector(BarrierParamsId, new Vector4(Mathf.Clamp01(rise), Mathf.Clamp01(shatter), pal.PrismShift, alphaBase));
            r.SetPropertyBlock(b);
        }

        private static ParticleSystem SpawnSanctuaryBlizzard(Transform root, in SanctuaryPalette pal, float radius, float height, bool compact)
        {
            GameObject go = new GameObject("SanctuarySwirlingBlizzard");
            go.SetActive(false);
            go.transform.SetParent(root, false);
            go.transform.localPosition = Vector3.up * (height * 0.45f);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.65f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.52f);
            main.startColor = new ParticleSystem.MinMaxGradient(pal.EffectPrimary, pal.EffectSecondary);
            main.maxParticles = compact ? 90 : 190;
            var em = ps.emission;
            em.rateOverTime = compact ? 65f : 135f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = new Vector3(radius * 1.9f, height * 0.85f, radius * 1.9f);
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.orbitalY = 5.5f;
            vel.y = -2.2f;
            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
                psr.renderMode = ParticleSystemRenderMode.Stretch;
                psr.lengthScale = 2.6f;
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }
            go.SetActive(true);
            ps.Play(true);
            return ps;
        }

        private static ParticleSystem SpawnSanctuaryAmbientParticles(Transform root, in SanctuaryPalette pal, float radius, float height, bool compact)
        {
            GameObject go = new GameObject("SanctuaryElementalSwirl");
            go.SetActive(false);
            go.transform.SetParent(root, false);
            go.transform.localPosition = Vector3.up * (height * 0.35f);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 4.5f);
            main.startSize = pal.UsesFireParticles
                ? new ParticleSystem.MinMaxCurve(0.45f, 1.35f)
                : new ParticleSystem.MinMaxCurve(0.20f, 0.55f);
            main.startColor = new ParticleSystem.MinMaxGradient(pal.EffectPrimary, pal.EffectSecondary);
            main.gravityModifier = pal.HasFloorGeysers && !pal.UsesFluidParticles ? -0.35f : 0.15f;
            main.maxParticles = compact ? 75 : 145;
            var em = ps.emission;
            em.rateOverTime = compact ? 45f : 90f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Circle;
            sh.radius = radius * 0.92f;
            sh.rotation = new Vector3(-90f, 0f, 0f);
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.orbitalY = 2.4f;
            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                if (pal.UsesFireParticles)
                    psr.sharedMaterial = SpellElementFlyweight.GetSharedFireMaterial();
                else if (pal.UsesFluidParticles)
                    psr.sharedMaterial = SpellElementFlyweight.GetSharedFluidMaterial();
                else
                    psr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }
            go.SetActive(true);
            ps.Play(true);
            return ps;
        }

        private static ParticleSystem SpawnSanctuaryFloorMist(Transform root, in SanctuaryPalette pal, float radius, bool compact)
        {
            GameObject go = new GameObject("SanctuaryFloorMist");
            go.SetActive(false);
            go.transform.SetParent(root, false);
            go.transform.localPosition = Vector3.up * 0.55f;
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(compact ? 1.3f : 2.1f, compact ? 2.8f : 4.4f);
            main.startColor = new ParticleSystem.MinMaxGradient(pal.MistColor, new Color(pal.MistColor.r, pal.MistColor.g, pal.MistColor.b, pal.MistColor.a * 0.45f));
            main.gravityModifier = pal.HasFloorGeysers ? -0.18f : 0.02f;
            main.maxParticles = compact ? 38 : 76;
            var em = ps.emission;
            em.rateOverTime = compact ? 20f : 38f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Circle;
            sh.radius = radius * 0.92f;
            sh.rotation = new Vector3(-90f, 0f, 0f);
            var colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.85f, 0.25f), new GradientAlphaKey(0f, 1f) });
            colOverLife.color = g;
            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = SpellElementFlyweight.GetSharedSmokeMaterial();
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }
            go.SetActive(true);
            ps.Play(true);
            return ps;
        }
    }

    /// <summary>
    /// Animador da Expansão de Domínio / Santuário Rúnico:
    /// - Abertura (0.85s): 8 monólitos brotam em onda ao redor da arena enquanto a cúpula rúnica sobe do chão fechando o domínio!
    /// - Sustentação: arcos de relâmpago ou feixes arco-íris saltam de pilar em pilar e cruzam a arena, ou gêiseres explodem no chão!
    /// - Encerramento (1.45s — Ideia 1: Colapso em Dominó + Convergência dos Cristais estilo Jujutsu Kaisen!):
    ///   1) A cúpula racha como vidro e estilhaça em fragmentos luminosos flutuando no ar;
    ///   2) Os 8 monólitos dissolvem em efeito dominó da base ao topo com borda incandescente e cinzas subindo;
    ///   3) Os 8 cristais do topo se soltam, voam em espiral para o centro e se apagam em um pulso final de faíscas!
    /// </summary>
    public sealed class StormDynamicAnimator : MonoBehaviour
    {
        public const float DefaultCollapseDuration = 1.45f;

        private StormVisualBuilder.SanctuaryPalette _pal;
        private ResolvedElementProfile _profile;
        private CombatantIdentity _owner;
        private Transform[] _pillars;
        private Renderer[] _pillarRenderers;
        private Vector3[] _pillarTargets;
        private Vector3[] _pillarBasePositions;
        private Quaternion[] _pillarBaseRots;
        private bool[] _pillarCrystalDetached;
        private bool _tectonicDustSpawned;
        private DomainCollapseStyle _collapseStyle;
        private Transform _barrierTr;
        private Renderer _barrierR;
        private Transform _groundSeal;
        private Light _light;
        private ParticleSystem[] _particles;

        private float _radius;
        private float _crownHeight;
        private bool _compact;

        private float _age;
        private bool _dissipating;
        private float _dissElapsed;
        private float _dissDuration = DefaultCollapseDuration;
        private bool _barrierShardsSpawned;
        private DomainCrystalConvergenceFinisher _convergenceFinisher;
        private float _actionTimer;
        private int _actionIdx;
        private float _grassTimer;
        private int _penumbraToken = -1;

        public void Configure(
            StormVisualBuilder.SanctuaryPalette pal,
            ResolvedElementProfile profile,
            CombatantIdentity owner,
            Transform[] pillars, Renderer[] pillarRenderers, Vector3[] pillarTargets,
            Transform barrierTr, Renderer barrierR,
            Transform groundSeal, Light light,
            ParticleSystem[] particles,
            float radius, float crownHeight, bool compact)
        {
            _pal = pal;
            _profile = profile;
            _owner = owner;
            _pillars = pillars;
            _pillarRenderers = pillarRenderers;
            _pillarTargets = pillarTargets;
            _barrierTr = barrierTr;
            _barrierR = barrierR;
            _groundSeal = groundSeal;
            _light = light;
            _particles = particles;
            _radius = radius;
            _crownHeight = crownHeight;
            _compact = compact;
            _actionTimer = 0.35f;

            if (_pillars != null)
            {
                _pillarBasePositions = new Vector3[_pillars.Length];
                _pillarBaseRots = new Quaternion[_pillars.Length];
                _pillarCrystalDetached = new bool[_pillars.Length];
                for (int i = 0; i < _pillars.Length; i++)
                {
                    _pillarBasePositions[i] = _pillars[i] != null ? _pillars[i].localPosition : Vector3.zero;
                    _pillarBaseRots[i] = _pillars[i] != null ? _pillars[i].localRotation : Quaternion.identity;
                }
            }

            if (_pal.HasTwilightPenumbra && !_compact)
            {
                _penumbraToken = EclipsePenumbraAtmosphereController.Acquire(_pal.IsCrimsonPenumbra);
                EclipsePenumbraAtmosphereController.SetWeight(_penumbraToken, 0.05f, _pal.IsCrimsonPenumbra);
            }
        }

        public void BeginDissipation(float duration = DefaultCollapseDuration)
        {
            if (_dissipating) return;
            _dissipating = true;
            _dissElapsed = 0f;
            _dissDuration = Mathf.Max(0.85f, duration);
            _collapseStyle = StormVisualBuilder.ActiveCollapseStyle;

            if (_particles != null)
            {
                for (int i = 0; i < _particles.Length; i++)
                    _particles[i]?.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }

            if (_collapseStyle == DomainCollapseStyle.DominoCrystalConvergence)
            {
                // Opção 1: Inicializa o controlador independente de Convergência dos Cristais
                GameObject finGo = new GameObject("DomainCrystalConvergenceFinisher");
                finGo.transform.position = transform.position + Vector3.up * (_crownHeight * 0.62f);
                _convergenceFinisher = finGo.AddComponent<DomainCrystalConvergenceFinisher>();
                _convergenceFinisher.Initialize(
                    transform.position + Vector3.up * (_crownHeight * 0.62f),
                    _pal.EffectPrimary,
                    _pal.RuneGlowHdr,
                    _pal.PrismShift > 0.7f,
                    _radius,
                    Mathf.Max(0.75f, _dissDuration * 0.85f));
            }
        }

        private void OnDestroy()
        {
            if (_penumbraToken >= 0)
            {
                EclipsePenumbraAtmosphereController.Release(_penumbraToken);
                _penumbraToken = -1;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _age += dt;

            if (!_dissipating)
            {
                _grassTimer -= dt;
                if (_grassTimer <= 0f)
                {
                    _grassTimer = 0.45f;
                    float tint = _pal.HasBlizzardWind ? 2f : (_pal.Style == DomainSanctuaryStyle.CinerisBlackFlameDome ? 1f : 0f);
                    EnvironmentalReactionHub.RegisterField(transform.position, _radius * 1.15f, forceSign: 1.0f, tintType: tint, duration: 0.65f);
                }
            }

            if (_compact && !_dissipating)
                transform.Rotate(0f, 36f * dt, 0f, Space.Self);

            float barrierRise = Mathf.Clamp01(_age / 0.72f);
            float riseEase = 1f - (1f - barrierRise) * (1f - barrierRise);
            float barrierShatter = 0f;
            float fadeOut = 1f;

            if (_dissipating)
            {
                _dissElapsed += dt;
                float dp = Mathf.Clamp01(_dissElapsed / _dissDuration);
                fadeOut = 1f - Mathf.SmoothStep(0.35f, 1.0f, dp);

                if (_collapseStyle == DomainCollapseStyle.TectonicSinkIntoEarth)
                {
                    // OPÇÃO 2 (Afundamento Tectônico): a cúpula desce de volta ao chão fechando ao contrário!
                    float retract = Mathf.Clamp01(_dissElapsed / (_dissDuration * 0.45f));
                    riseEase = 1f - Mathf.SmoothStep(0f, 1f, retract);
                    barrierShatter = 0f;

                    if (!_tectonicDustSpawned && _dissElapsed >= 0.16f)
                    {
                        _tectonicDustSpawned = true;
                        SpawnTectonicSinkDustRings();
                    }
                }
                else
                {
                    // OPÇÃO 1 (Colapso Dominó): cúpula racha como vidro e solta 52 cacos luminosos!
                    barrierShatter = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_dissElapsed / (_dissDuration * 0.46f)));
                    if (!_barrierShardsSpawned && barrierShatter >= 0.35f)
                    {
                        _barrierShardsSpawned = true;
                        SpawnBarrierGlassShards();
                    }
                }
            }

            if (_penumbraToken >= 0)
            {
                float w = _dissipating ? fadeOut * 0.46f : riseEase * 0.46f;
                EclipsePenumbraAtmosphereController.SetWeight(_penumbraToken, w, _pal.IsCrimsonPenumbra);
            }

            if (_barrierTr != null)
            {
                float bSpin = _dissipating ? (_collapseStyle == DomainCollapseStyle.TectonicSinkIntoEarth ? -18f : 22f) : 8f;
                _barrierTr.Rotate(0f, bSpin * dt, 0f, Space.Self);
                bool hideBarrier = (_collapseStyle == DomainCollapseStyle.TectonicSinkIntoEarth && _dissipating && riseEase <= 0.01f)
                    || barrierShatter >= 0.99f;
                if (hideBarrier && _barrierTr.gameObject.activeSelf)
                    _barrierTr.gameObject.SetActive(false);
            }
            StormVisualBuilder.ApplyBarrierMpb(_barrierR, _pal, riseEase, barrierShatter, _compact ? 0.28f : 0.40f);

            if (_groundSeal != null)
            {
                _groundSeal.Rotate(0f, (_dissipating ? -65f : -16f) * dt, 0f, Space.Self);
                if (_dissipating) _groundSeal.localScale = Vector3.one * Mathf.Max(0.01f, fadeOut);
            }

            if (_light != null)
            {
                float pulse = 0.85f + 0.25f * Mathf.Sin(_age * 7.0f);
                _light.intensity = 7.5f * pulse * riseEase * fadeOut;
            }

            // 2) Animação dos 8 Monólitos (Abertura em onda -> Sustentação -> Colapso em Efeito Dominó da base ao topo!)
            if (_pillars != null && _pillarTargets != null)
            {
                int n = _pillars.Length;
                float pulseVal = 1.0f + 0.28f * Mathf.Sin(_age * 5.2f);
                if (!_dissipating)
                {
                    for (int i = 0; i < n; i++)
                    {
                        Transform p = _pillars[i];
                        if (p == null) continue;
                        float localP = Mathf.Clamp01((_age - i * 0.045f) / 0.40f);
                        float overshoot = localP < 0.75f
                            ? Mathf.SmoothStep(0f, 1.08f, localP / 0.75f)
                            : Mathf.Lerp(1.08f, 1.0f, (localP - 0.75f) / 0.25f);
                        Vector3 t = _pillarTargets[i];
                        p.localScale = new Vector3(t.x, t.y * Mathf.Max(0.01f, overshoot), t.z);
                        StormVisualBuilder.ApplyMonolithMpb(_pillarRenderers[i], _pal, i, pulseVal, dissolve: 0f);
                    }
                }
                else if (_collapseStyle == DomainCollapseStyle.TectonicSinkIntoEarth)
                {
                    // OPÇÃO 2 — AFUNDAMENTO TECTÔNICO ("Santuário Retornando à Terra"):
                    // 0.00..0.24: Energia escorre das runas de cima para baixo (flowSpeed negativo!) + tremor forte;
                    // 0.18..1.00: Os 8 monólitos afundam pesadamente de volta sob a terra levantando nuvens de poeira/névoa!
                    float drainP = Mathf.Clamp01(_dissElapsed / (_dissDuration * 0.30f));
                    float sinkDelay = _dissDuration * 0.15f;
                    float sinkDur = Mathf.Max(0.45f, _dissDuration - sinkDelay);
                    float sinkP = Mathf.Clamp01((_dissElapsed - sinkDelay) / sinkDur);
                    float heavySink = sinkP * sinkP * (1.8f - 0.8f * sinkP); // Acelera com peso de rocha afundando!
                    float sinkDepth = _crownHeight + 2.4f;

                    // Tremor tectônico sutil na câmera de quem estiver perto
                    if (MagicWorld.Networking.NetworkMagePlayer.LocalPlayer != null
                        && Vector3.Distance(MagicWorld.Networking.NetworkMagePlayer.LocalPlayer.transform.position, transform.position) <= _radius + 16f
                        && sinkP > 0.02f && sinkP < 0.88f)
                    {
                        MagicWorld.Networking.NetworkMagePlayer.LocalPlayer.TriggerCameraMicroShake(0.055f * (1f - sinkP * 0.5f), 0.08f);
                    }

                    for (int i = 0; i < n; i++)
                    {
                        Transform p = _pillars[i];
                        if (p == null || !p.gameObject.activeSelf) continue;

                        Vector3 basePos = (_pillarBasePositions != null && i < _pillarBasePositions.Length) ? _pillarBasePositions[i] : p.localPosition;
                        // Pequena defasagem orgânica para parecer arquitetura real cedendo no solo
                        float localSink = Mathf.Clamp01((sinkP - (i % 3) * 0.045f) / 0.86f);
                        float localEase = localSink * localSink * (2.0f - localSink);
                        float tremor = (1f - localEase * 0.7f) * 0.16f;
                        Vector3 shakeOff = new Vector3(
                            Mathf.Sin(_dissElapsed * 135f + i * 2.1f) * tremor,
                            0f,
                            Mathf.Cos(_dissElapsed * 120f + i * 1.7f) * tremor);

                        p.localPosition = basePos + shakeOff + Vector3.down * (sinkDepth * localEase);

                        // Luz das runas drena de cima para baixo (flowSpeed = -6.5) e apaga ao entrar na terra!
                        float runePulse = Mathf.Lerp(1.8f, 0.22f, Mathf.Clamp01(drainP * 0.6f + localEase * 0.85f));
                        StormVisualBuilder.ApplyMonolithMpb(_pillarRenderers[i], _pal, i, runePulse, dissolve: 0f, flowSpeed: -6.5f);

                        if (localEase >= 0.99f)
                            p.gameObject.SetActive(false);
                    }
                }
                else
                {
                    // OPÇÃO 1 — Efeito Dominó ao redor do círculo: cada pilar inicia sua dissolução escalonado!
                    float staggerSpan = _dissDuration * 0.42f;
                    float pillarBurnDur = Mathf.Max(0.32f, _dissDuration * 0.40f);

                    for (int i = 0; i < n; i++)
                    {
                        Transform p = _pillars[i];
                        if (p == null || !p.gameObject.activeSelf) continue;

                        float startDelay = 0.06f + (n > 1 ? (i / (float)(n - 1)) * staggerSpan : 0f);
                        float localT = _dissElapsed - startDelay;
                        if (localT < 0f)
                        {
                            // Aguardando a onda de dominó chegar: runas pulsam em sobrecarga!
                            StormVisualBuilder.ApplyMonolithMpb(_pillarRenderers[i], _pal, i, 1.85f, dissolve: 0f);
                            continue;
                        }

                        float burnProg = Mathf.Clamp01(localT / pillarBurnDur);

                        // Inclinação sutil para fora enquanto a onda de cinzas sobe da base até a coroa!
                        if (_pillarBaseRots != null && i < _pillarBaseRots.Length)
                        {
                            p.localRotation = _pillarBaseRots[i] * Quaternion.Euler(0f, 0f, burnProg * 7.5f);
                        }

                        StormVisualBuilder.ApplyMonolithMpb(_pillarRenderers[i], _pal, i, Mathf.Lerp(2.2f, 3.2f, burnProg), dissolve: burnProg);

                        // Quando a dissolução atinge ~30% no monólito, solta o Cristal do Topo voando em espiral para o centro + cinzas subindo!
                        if (_pillarCrystalDetached != null && !_pillarCrystalDetached[i] && burnProg >= 0.25f)
                        {
                            _pillarCrystalDetached[i] = true;
                            Vector3 crownWorld = p.position + Vector3.up * _crownHeight;
                            Color crystalCol = _pal.PrismShift > 0.7f
                                ? Color.HSVToRGB((i / (float)n) % 1f, 0.78f, 1.0f)
                                : _pal.EffectPrimary;

                            SpawnMonolithDissolveEmbers(p.position, _crownHeight, crystalCol);
                            _convergenceFinisher?.AddFlyingCrystal(crownWorld, crystalCol, i, n);
                        }

                        if (burnProg >= 0.995f)
                            p.gameObject.SetActive(false);
                    }
                }
            }

            if (!_dissipating && riseEase > 0.65f)
            {
                _actionTimer -= dt;
                if (_actionTimer <= 0f)
                {
                    _actionTimer = _pal.ActionInterval * Random.Range(0.75f, 1.25f);
                    TriggerSanctuaryAction();
                }
            }
        }

        private void SpawnTectonicSinkDustRings()
        {
            if (_pillars == null) return;
            for (int i = 0; i < _pillars.Length; i++)
            {
                Transform p = _pillars[i];
                if (p == null) continue;
                Vector3 basePos = p.position + Vector3.up * 0.35f;

                // Anel de impacto/pressão na base de cada pilar afundando
                AnimeImpactFX.SpawnFlightMachRing(basePos, Vector3.up, _pal.RuneGlowHdr * 0.65f, _compact ? 1.5f : 2.6f);

                // Nuvem densa de poeira + névoa elemental subindo da fenda enquanto o monólito afunda!
                GameObject dustGo = new GameObject($"TectonicSinkDust_{i}");
                dustGo.SetActive(false);
                dustGo.transform.position = basePos;
                ParticleSystem ps = dustGo.AddComponent<ParticleSystem>();
                var main = ps.main;
                main.playOnAwake = false;
                main.loop = false;
                main.duration = 0.85f;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.55f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(1.8f, 5.2f);
                main.startSize = new ParticleSystem.MinMaxCurve(_compact ? 1.2f : 1.8f, _compact ? 2.6f : 3.9f);
                Color dustCol = Color.Lerp(new Color(0.42f, 0.36f, 0.28f, 0.72f), _pal.MistColor, 0.55f);
                main.startColor = new ParticleSystem.MinMaxGradient(dustCol, new Color(dustCol.r, dustCol.g, dustCol.b, 0.35f));
                main.gravityModifier = -0.08f;
                main.maxParticles = 24;
                var em = ps.emission;
                em.rateOverTime = 22f;
                em.SetBursts(new[] { new ParticleSystem.Burst(0f, 10) });
                var sh = ps.shape;
                sh.shapeType = ParticleSystemShapeType.Circle;
                sh.radius = _compact ? 0.9f : 1.65f;
                sh.rotation = new Vector3(-90f, 0f, 0f);
                var colLife = ps.colorOverLifetime;
                colLife.enabled = true;
                Gradient g = new Gradient();
                g.SetKeys(
                    new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.88f, 0.22f), new GradientAlphaKey(0f, 1f) });
                colLife.color = g;
                var psr = dustGo.GetComponent<ParticleSystemRenderer>();
                if (psr != null)
                {
                    psr.sharedMaterial = SpellElementFlyweight.GetSharedSmokeMaterial();
                    psr.shadowCastingMode = ShadowCastingMode.Off;
                    psr.receiveShadows = false;
                }
                dustGo.SetActive(true);
                ps.Play(true);
                Destroy(dustGo, 2.5f);
            }
        }

        private void SpawnBarrierGlassShards()
        {
            GameObject go = new GameObject("DomainBarrierGlassShards");
            go.SetActive(false);
            go.transform.position = transform.position + Vector3.up * (_crownHeight * 0.52f);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.45f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 1.25f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 6.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.32f, 0.95f);
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                Color.Lerp(_pal.EffectPrimary, Color.white, 0.45f),
                _pal.EffectSecondary);
            main.gravityModifier = -0.06f; // Cacos flutuam em câmera lenta antes de apagar!
            main.maxParticles = 64;

            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, _compact ? (short)26 : (short)52) });

            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Circle;
            sh.radius = _radius * 1.02f;
            sh.radiusThickness = 0.08f; // Apenas na parede externa da barreira!
            sh.rotation = new Vector3(-90f, 0f, 0f);

            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.85f, 0.45f), new GradientAlphaKey(0f, 1f) });
            colLife.color = g;

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }
            go.SetActive(true);
            ps.Play(true);
            Destroy(go, 2.0f);
        }

        private static void SpawnMonolithDissolveEmbers(Vector3 basePos, float height, Color col)
        {
            GameObject go = new GameObject("MonolithDominoDissolveEmbers");
            go.SetActive(false);
            go.transform.position = basePos + Vector3.up * (height * 0.45f);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.40f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.15f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.8f, 5.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.65f);
            main.startColor = new ParticleSystem.MinMaxGradient(Color.Lerp(col, Color.white, 0.4f), col);
            main.gravityModifier = -0.55f; // Brasas rúnicas sobem suavemente para o céu!
            main.maxParticles = 28;
            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 22) });
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = new Vector3(1.5f, height * 0.85f, 1.5f);
            var psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }
            go.SetActive(true);
            ps.Play(true);
            Destroy(go, 1.8f);
        }

        private void TriggerSanctuaryAction()
        {
            if (_pillars == null || _pillars.Length < 2) return;
            int n = _pillars.Length;
            int idxA = _actionIdx % n;
            int idxB = (_actionIdx + 1) % n;
            int idxOpp = (_actionIdx + n / 2) % n;
            _actionIdx++;

            Vector3 crownA = _pillars[idxA] != null ? _pillars[idxA].position + Vector3.up * _crownHeight : transform.position + Vector3.up * _crownHeight;
            Vector3 crownB = _pillars[idxB] != null ? _pillars[idxB].position + Vector3.up * _crownHeight : transform.position + Vector3.up * _crownHeight;
            Vector3 crownOpp = _pillars[idxOpp] != null ? _pillars[idxOpp].position + Vector3.up * _crownHeight : transform.position + Vector3.up * _crownHeight;

            if (_pal.HasLightningCage)
            {
                // Tempestade densa de raios VERTICAIS finos caindo de círculos de conjuração no céu até o chão
                // com som de impacto, efeito de hit dinâmico por elemento e destruição real de terreno!
                int boltCount = _compact ? 2 : Random.Range(3, 5);
                for (int b = 0; b < boltCount; b++)
                {
                    bool hitCrown = (b == 0 && _actionIdx % 4 == 0 && _pillars[idxA] != null);
                    Vector3 targetPos;
                    if (hitCrown)
                    {
                        targetPos = crownA;
                    }
                    else
                    {
                        float ang = Random.Range(0f, Mathf.PI * 2f);
                        float d = Mathf.Sqrt(Random.value) * (_radius * 0.92f);
                        Vector3 rawTarget = transform.position + new Vector3(Mathf.Cos(ang) * d, 0.16f, Mathf.Sin(ang) * d);
                        targetPos = SnapLightningTargetToGround(rawTarget);
                    }

                    // Círculo de conjuração bem visível no topo de cada raio (logo acima da cúpula do domínio, sempre vertical!)
                    float minSkyH = _compact ? Mathf.Max(_crownHeight * 1.32f, 13.5f) : Mathf.Max(_crownHeight * 1.42f, 18.5f);
                    float skyAlt = minSkyH + (_compact ? Random.Range(1.2f, 5.5f) : Random.Range(2.0f, 8.5f));
                    Vector3 skyOrigin = targetPos + new Vector3(Random.Range(-1.8f, 1.8f), skyAlt, Random.Range(-1.8f, 1.8f));
                    float boltWidth = _compact ? Random.Range(0.08f, 0.12f) : Random.Range(0.10f, 0.16f);
                    float fallDur = Random.Range(0.15f, 0.22f);
                    float holdDur = Random.Range(0.18f, 0.26f);

                    PentaVisualExtensions.SpawnBranchingLightningBolt(
                        skyOrigin, targetPos, _pal.EffectPrimary, _pal.EffectSecondary,
                        width: boltWidth, duration: holdDur, subForks: Random.Range(2, 4),
                        spawnTopCircle: true,
                        fallTravelDuration: fallDur,
                        impactProfile: _profile,
                        owner: _owner,
                        carveTerrain: !hitCrown,
                        carveRadius: _compact ? 1.25f : 1.65f);
                }
            }
            else if (_pal.HasPrismaticLasers)
            {
                // Coliseu Laser Arco-Íris: feixes prismáticos cruzando entre pilares opostos e descendo ao centro!
                Color hueA = Color.HSVToRGB((idxA / (float)n) % 1f, 0.78f, 1.0f);
                Color hueB = Color.HSVToRGB(((idxA + 3) / (float)n) % 1f, 0.78f, 1.0f);
                SpawnConduitBeam(crownA, crownOpp, hueA, width: 0.32f, duration: 0.30f);
                SpawnConduitBeam(crownA, crownB, hueB, width: 0.20f, duration: 0.28f);

                float ang = Random.Range(0f, Mathf.PI * 2f);
                Vector3 gHit = transform.position + new Vector3(Mathf.Cos(ang) * (_radius * 0.5f), 0.16f, Mathf.Sin(ang) * (_radius * 0.5f));
                SpawnConduitBeam(crownA, gHit, hueA, width: 0.26f, duration: 0.26f);
                AnimeImpactFX.SpawnFlightMachRing(gHit, Vector3.up, hueA * 1.9f, 2.0f);
            }
            else
            {
                // Conector energético sutil entre as coroas dos pilares vizinhos
                SpawnConduitBeam(crownA, crownB, _pal.EffectPrimary, width: 0.18f, duration: 0.28f);
            }

            if (_pal.HasFloorGeysers)
            {
                SpawnInteriorFloorGeyser();
            }
        }

        private static Vector3 SnapLightningTargetToGround(Vector3 pos)
        {
            Vector3 probe = new Vector3(pos.x, pos.y + 18f, pos.z);
            if (Physics.Raycast(probe, Vector3.down, out RaycastHit hit, 48f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider != null && hit.collider.GetComponentInParent<CombatantIdentity>() == null)
                    return hit.point + Vector3.up * 0.12f;
            }
            return pos;
        }

        private void SpawnInteriorFloorGeyser()
        {
            float ang = Random.Range(0f, Mathf.PI * 2f);
            float dist = Random.Range(0.4f, _radius * 0.76f);
            Vector3 gPos = transform.position + new Vector3(Mathf.Cos(ang) * dist, 0.15f, Mathf.Sin(ang) * dist);
            AnimeImpactFX.SpawnFlightMachRing(gPos, Vector3.up, _pal.RuneGlowHdr * 0.9f, _compact ? 1.1f : 2.1f);

            GameObject gGo = new GameObject($"SanctuaryFloorGeyser_{_pal.Style}");
            gGo.SetActive(false);
            gGo.transform.position = gPos;
            ParticleSystem ps = gGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.52f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.10f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(9f, 18f);
            main.startSize = _pal.Style == DomainSanctuaryStyle.NebulaSteamSanctuary
                ? new ParticleSystem.MinMaxCurve(1.4f, 3.0f)
                : new ParticleSystem.MinMaxCurve(0.65f, 1.75f);
            main.startColor = new ParticleSystem.MinMaxGradient(_pal.EffectPrimary, _pal.EffectSecondary);
            main.gravityModifier = _pal.UsesFluidParticles ? 1.10f : -0.25f;
            main.maxParticles = 30;
            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, _compact ? (short)12 : (short)22) });
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 11f;
            sh.radius = _compact ? 0.45f : 0.80f;
            sh.rotation = new Vector3(-90f, 0f, 0f);
            ParticleSystemRenderer psr = gGo.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                if (_pal.UsesFireParticles)
                    psr.sharedMaterial = SpellElementFlyweight.GetSharedFireMaterial();
                else if (_pal.UsesFluidParticles)
                    psr.sharedMaterial = SpellElementFlyweight.GetSharedFluidMaterial();
                else
                    psr.sharedMaterial = SpellElementFlyweight.GetSharedSmokeMaterial();
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }
            gGo.SetActive(true);
            ps.Play(true);
            Destroy(gGo, 2.0f);
        }

        private static void SpawnConduitBeam(Vector3 start, Vector3 end, Color col, float width, float duration)
        {
            GameObject go = new GameObject("SanctuaryConduitBeam");
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.SetPosition(0, start);
            lr.SetPosition(1, end);
            lr.startWidth = width;
            lr.endWidth = width;
            lr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            lr.startColor = Color.Lerp(col, Color.white, 0.55f);
            lr.endColor = col;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            go.AddComponent<SkyLanceFadeOut>().Begin(lr, width, duration);
        }
    }

    public sealed class SkyLanceFadeOut : MonoBehaviour
    {
        private LineRenderer _lr;
        private float _startW;
        private float _dur;
        private float _elapsed;

        public void Begin(LineRenderer lr, float startW, float dur)
        {
            _lr = lr;
            _startW = startW;
            _dur = Mathf.Max(0.08f, dur);
        }

        private void Update()
        {
            _elapsed += Time.deltaTime;
            float u = Mathf.Clamp01(_elapsed / _dur);
            if (_lr != null)
            {
                float w = _startW * (1f - u);
                _lr.startWidth = w;
                _lr.endWidth = w;
            }
            if (u >= 1f) Destroy(gameObject);
        }
    }

    /// <summary>
    /// Controlador independente (world-space) de Convergência dos 8 Cristais do Topo no Colapso da Expansão de Domínio:
    /// Cada cristal solto durante o efeito dominó voa em espiral acelerada com rastro luminoso até o centro do santuário,
    /// fundindo-se em uma descarga final limpa de anéis de energia e faíscas (ZERO bola sólida!).
    /// </summary>
    public sealed class DomainCrystalConvergenceFinisher : MonoBehaviour
    {
        private sealed class FlyingCrystal
        {
            public Transform Tr;
            public Vector3 StartOffset;
            public float StartRadius;
            public float StartAngle;
            public float StartY;
            public float FlightAge;
            public float FlightDur;
            public bool Arrived;
        }

        private readonly List<FlyingCrystal> _crystals = new List<FlyingCrystal>(8);
        private Vector3 _center;
        private Color _primary;
        private Color _hdrGlow;
        private bool _isPrism;
        private float _radius;
        private float _convergeTime;
        private float _elapsed;
        private bool _finalPulseFired;

        public void Initialize(Vector3 center, Color primary, Color hdrGlow, bool isPrism, float radius, float convergeTime)
        {
            _center = center;
            _primary = primary;
            _hdrGlow = hdrGlow;
            _isPrism = isPrism;
            _radius = radius;
            _convergeTime = Mathf.Max(0.65f, convergeTime);
        }

        public void AddFlyingCrystal(Vector3 worldPos, Color crystalColor, int index, int totalCount)
        {
            SpellVfxLibrary lib = SpellVfxLibrary.Load();
            Mesh mesh = lib != null && lib.astrolabeCoreMesh != null
                ? lib.astrolabeCoreMesh
                : ProceduralSpellMeshCache.GetCrystalSpikeMesh();

            GameObject go = new GameObject($"ConvergingDomainCrystal_{index}");
            go.transform.SetParent(transform, true);
            go.transform.position = worldPos;
            go.transform.localScale = Vector3.one * 0.42f;

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = PentaVisualExtensions.CrystalMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            PentaVisualExtensions.ApplySolidOrCrystalMpb(mr, isCrystal: true, crystalColor, Color.Lerp(crystalColor, Color.white, 0.55f), 0f);

            // Rastro luminoso em espiral atrás do cristal voando para o centro!
            TrailRenderer tr = go.AddComponent<TrailRenderer>();
            tr.time = 0.34f;
            tr.startWidth = 0.42f;
            tr.endWidth = 0.02f;
            tr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            tr.startColor = Color.Lerp(crystalColor, Color.white, 0.45f);
            tr.endColor = new Color(crystalColor.r, crystalColor.g, crystalColor.b, 0f);
            tr.shadowCastingMode = ShadowCastingMode.Off;
            tr.receiveShadows = false;

            Vector3 rel = worldPos - _center;
            float r = Mathf.Max(0.5f, new Vector2(rel.x, rel.z).magnitude);
            float ang = Mathf.Atan2(rel.z, rel.x);
            float remTime = Mathf.Clamp(_convergeTime - _elapsed + 0.16f, 0.32f, 0.65f);

            _crystals.Add(new FlyingCrystal
            {
                Tr = go.transform,
                StartOffset = rel,
                StartRadius = r,
                StartAngle = ang,
                StartY = rel.y,
                FlightAge = 0f,
                FlightDur = remTime,
                Arrived = false
            });
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _elapsed += dt;

            int arrivedCount = 0;
            for (int i = 0; i < _crystals.Count; i++)
            {
                FlyingCrystal c = _crystals[i];
                if (c == null || c.Tr == null) continue;
                if (c.Arrived) { arrivedCount++; continue; }

                c.FlightAge += dt;
                float u = Mathf.Clamp01(c.FlightAge / c.FlightDur);
                // Aceleração gravitacional em espiral elegante até convergir no ponto central!
                float easeIn = u * u * (2.2f - 1.2f * u);
                float curR = Mathf.Lerp(c.StartRadius, 0f, easeIn);
                float curAng = c.StartAngle + easeIn * 2.85f; // Quase meia volta em espiral até o núcleo!
                float curY = Mathf.Lerp(c.StartY, 0f, easeIn) + Mathf.Sin(u * Mathf.PI) * 1.4f;

                c.Tr.position = _center + new Vector3(Mathf.Cos(curAng) * curR, curY, Mathf.Sin(curAng) * curR);
                c.Tr.Rotate(new Vector3(180f, 340f, 120f) * dt, Space.Self);
                float sc = Mathf.Lerp(0.42f, 0.16f, u);
                c.Tr.localScale = Vector3.one * sc;

                if (u >= 1f)
                {
                    c.Arrived = true;
                    arrivedCount++;
                    // Desativa apenas a malha e deixa o rastro esvanecer suavemente
                    MeshRenderer mr = c.Tr.GetComponent<MeshRenderer>();
                    if (mr != null) mr.enabled = false;
                }
            }

            // Dispara o pulso final de convergência assim que todos os cristais se chocam no centro!
            if (!_finalPulseFired && _crystals.Count > 0 && (arrivedCount == _crystals.Count || _elapsed >= _convergeTime + 0.35f))
            {
                _finalPulseFired = true;
                FireFinalConvergencePulse();
            }

            if (_elapsed >= _convergeTime + 0.95f)
                Destroy(gameObject);
        }

        private void FireFinalConvergencePulse()
        {
            // 2 anéis arcanos finos expandindo em planos cruzados + explosão de faíscas (ZERO bola sólida!)
            AnimeImpactFX.SpawnFlightMachRing(_center, Vector3.up, _hdrGlow, Mathf.Clamp(_radius * 0.55f, 3.2f, 8.5f));
            AnimeImpactFX.SpawnFlightMachRing(_center, Vector3.right, Color.Lerp(_primary, Color.white, 0.5f) * 2.0f, Mathf.Clamp(_radius * 0.40f, 2.5f, 6.2f));

            GameObject sparkGo = new GameObject("DomainConvergenceFinalSparks");
            sparkGo.SetActive(false);
            sparkGo.transform.position = _center;
            ParticleSystem ps = sparkGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.25f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(6f, 18f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.65f);
            main.startColor = new ParticleSystem.MinMaxGradient(Color.Lerp(_primary, Color.white, 0.5f), _primary);
            main.gravityModifier = 0.15f;
            main.maxParticles = 64;
            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 52) });
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = 0.45f;
            var psr = sparkGo.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
                psr.renderMode = ParticleSystemRenderMode.Stretch;
                psr.lengthScale = 2.6f;
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }
            sparkGo.SetActive(true);
            ps.Play(true);
            Destroy(sparkGo, 1.6f);

            // Pulso rápido de luz no ponto da fusão dos cristais
            GameObject lGo = new GameObject("DomainConvergenceFlashLight");
            lGo.transform.position = _center;
            Light l = lGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = _primary;
            l.intensity = 18f;
            l.range = Mathf.Clamp(_radius * 2.2f, 16f, 36f);
            l.shadows = LightShadows.None;
            Destroy(lGo, 0.22f);
        }
    }
}
