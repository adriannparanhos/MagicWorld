using MagicWorld.Magic.Core;
using UnityEngine;

namespace MagicWorld.Magic.Visuals
{
    public enum TriasShaderFamily : byte
    {
        Energy = 0,
        Solid = 1,
        Viscous = 2,
        Crystal = 3,
        Void = 4
    }

    public enum ImpactArchetype : byte
    {
        FireballBurst = 0,     // Explosão de fogo em camadas + fumaça/brasas (Ignis, Vulcan, Inferna, Cineris, Stella)
        WindCyclone = 1,       // Turbilhão espiral de vento (Ventus, Vortex, Arena, Nebula)
        EarthRupture = 2,      // Coroa de rochas saltando do chão + poeira baixa (Terra, Seismos, Obside, Monolith)
        LiquidSplash = 3,      // Coroa de respingo líquido/lama em arco (Aqua, Lutum, Venenum, Abyssus, Miasma)
        IceShatter = 4,        // Estacas de gelo/cristal brotando + flocos (Glacies, Crysta)
        SkyPillar = 5,         // Pilar vertical pro céu (Lux, Solis, Fulgur, Prisma, Quasar, Aurora)
        GravityImplosion = 6   // Anéis puxando para dentro + núcleo escuro + distorção (Gravis, Nihil, Umbra, Vacuus, Eclipsa, Singularis)
    }

    /// <summary>
    /// Perfil visual modular por elemento/fusão (Camada 2) para o chassi VFX_Chassis_Trias e derivados.
    /// Suporta 5 famílias de shader estilizado (Energy, Solid, Viscous, Crystal, Void),
    /// cores HDR (Shell/Core/Trail), movimento secundário e prefab visual dedicado.
    /// </summary>
    [CreateAssetMenu(fileName = "EVP_NewElement", menuName = "MagicWorld/VFX/Element Visual Profile")]
    public sealed class ElementVisualProfile : ScriptableObject
    {
        [Header("Element Identity")]
        public MagicElement elementType = MagicElement.Ignis;
        public ElementalFusion fusionType = ElementalFusion.None;

        public bool IsFusionProfile => fusionType != ElementalFusion.None;

        [Header("Stylized Concept Shader")]
        public TriasShaderFamily shaderFamily = TriasShaderFamily.Energy;
        public Color surfaceBaseColor = new Color(0.45f, 0.35f, 0.25f, 1f);
        public Color surfaceShadowColor = new Color(0.18f, 0.12f, 0.08f, 1f);
        [ColorUsage(true, true)]
        public Color surfaceAccentHdrColor = new Color(3.0f, 1.0f, 0.1f, 1f);
        public float crackOrWobbleIntensity = 0.0f;
        public bool suppressPointLight = false;

        [Header("HDR Colors (Bloom / Energy / Trail)")]
        [ColorUsage(true, true)]
        public Color shellHdrColor = new Color(6.0f, 1.62f, 0.0f, 1.0f);

        [ColorUsage(true, true)]
        public Color coreHdrColor = new Color(2.2f, 2.09f, 1.52f, 1.0f);

        [Header("Lighting")]
        public Color lightColor = new Color(1.0f, 0.45f, 0.1f, 1.0f);

        [Header("Shell Shader Parameters (SG_ModularSpell_Shell)")]
        public float scrollSpeed = -2.5f;
        public float noiseScale = 10f;

        [Header("Optional Signature VFX")]
        public GameObject elementalParticlePrefab;
        public GameObject impactVfxPrefab;

        [Header("TRIAS Elemental Visual")]
        public GameObject triasVisualPrefab;

        [Header("Custom Impact & Particle Appearance (100% Editable)")]
        public ImpactArchetype impactArchetype = ImpactArchetype.FireballBurst;
        public Texture2D particleTexture;
        [Min(1)] public int particleSheetTilesX = 1;
        [Min(1)] public int particleSheetTilesY = 1;
        public bool particleAdditiveBlend = true;
        public bool hasPersistentAftermath = false;

        [Header("Secondary Motion")]
        public float fastSpinSpeed = 540f;
        public float counterSpinSpeed = 240f;
        public Vector3 spawnPunchScale = new Vector3(0.35f, 0.35f, 1.75f);
        public float spawnPunchDuration = 0.08f;
    }
}
