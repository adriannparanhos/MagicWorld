using MagicWorld.Magic.Core;
using UnityEngine;

namespace MagicWorld.Magic.Visuals
{
    /// <summary>
    /// Perfil visual modular por elemento (Camada 2) para o chassi VFX_Chassis_Trias e derivados.
    /// Controla cores HDR (Shell/Core/Trail), velocidade de scroll, escala de ruído, luz e partículas opcionais.
    /// </summary>
    [CreateAssetMenu(fileName = "EVP_NewElement", menuName = "MagicWorld/VFX/Element Visual Profile")]
    public sealed class ElementVisualProfile : ScriptableObject
    {
        [Header("Element Identity")]
        public MagicElement elementType = MagicElement.Ignis;

        [Header("HDR Colors (Bloom)")]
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
    }
}
