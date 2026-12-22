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

        [Header("Secondary Motion")]
        public float fastSpinSpeed = 540f;
        public float counterSpinSpeed = 240f;
        public Vector3 spawnPunchScale = new Vector3(0.35f, 0.35f, 1.75f);
        public float spawnPunchDuration = 0.08f;
    }
}
