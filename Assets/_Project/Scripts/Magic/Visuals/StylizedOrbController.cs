using MagicWorld.Magic.Core;
using UnityEngine;

namespace MagicWorld.Magic.Visuals
{
    /// <summary>
    /// Controlador do Prefab Hero VFX_Hero_StylizedOrb (4 camadas empilhadas estilo anime):
    /// 1) CoreGlow (Additive quente + PointLight controlada)
    /// 2) EnergyShell (Additive com Fresnel + scroll contínuo)
    /// 3) DarkRibbons (AlphaBlend com recorte duro girando em 2 eixos)
    /// 4) OuterHalo (VFX_Shockwave_Ring inclinado) + OrbSparks
    /// </summary>
    public sealed class StylizedOrbController : MonoBehaviour
    {
        public const string ResourcePath = "VFX/VFX_Hero_StylizedOrb";

        [Header("Animação e Recorte (Ajuste Fino no Inspector)")]
        [SerializeField] private float rotationSpeed = 145f;
        [SerializeField] private float pulseSpeed = 7.5f;
        [Range(0.2f, 0.85f)]
        [SerializeField] private float ribbonErosion = 0.55f;

        [Header("Paleta de 3 Tons (Core / Shell / Dark Ribbons)")]
        [SerializeField] private Color coreColor = new Color(0.92f, 0.82f, 1.0f, 1f);
        [SerializeField] private Color shellColor = new Color(0.58f, 0.22f, 1.0f, 1f);
        [SerializeField] private Color darkRibbonColor = new Color(0.08f, 0.024f, 0.14f, 1f);

        [Header("Referências do Prefab (Preenchidas pelo StylizedOrbPrefabBuilder)")]
        public Transform coreGlow;
        public MeshRenderer coreRenderer;
        public Transform energyShell;
        public MeshRenderer shellRenderer;
        public Transform darkRibbons;
        public MeshRenderer darkRibbonsRenderer;
        public Transform outerHalo;
        public MeshRenderer haloRenderer;
        public Light orbLight;
        public ParticleSystem orbSparks;

        private static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
        private static readonly int ErosionId = Shader.PropertyToID("_Erosion");

        private Material _coreMatInst;
        private Material _shellMatInst;
        private Material _ribbonMatInst;
        private Material _haloMatInst;
        private Material _sparksMatInst;

        private Vector3 _baseCoreScale = Vector3.one * 0.48f;
        private bool _capturedBase;

        public static StylizedOrbController LoadPrefab()
        {
            return Resources.Load<StylizedOrbController>(ResourcePath);
        }

        private void Awake()
        {
            if (coreGlow != null)
            {
                _baseCoreScale = coreGlow.localScale;
                _capturedBase = true;
            }
        }

        /// <summary>
        /// Aplica automaticamente a paleta de 3 tons para qualquer um dos 7 Elementos ou 21 Fusões.
        /// Se isSurroundingPlayer = true, reduz luz e alpha para preservar visibilidade em 1ª pessoa.
        /// </summary>
        public void Configure(ResolvedElementProfile profile, bool isSurroundingPlayer = false)
        {
            if (!_capturedBase && coreGlow != null)
            {
                _baseCoreScale = coreGlow.localScale;
                _capturedBase = true;
            }

            ResolveThreeTonePalette(profile, out coreColor, out shellColor, out darkRibbonColor);

            float hdrCoreMult = isSurroundingPlayer ? 1.30f : 1.95f;
            float hdrShellMult = isSurroundingPlayer ? 1.35f : 1.85f;
            Color hdrCore = new Color(coreColor.r * hdrCoreMult, coreColor.g * hdrCoreMult, coreColor.b * hdrCoreMult, 1f);
            Color hdrShell = new Color(shellColor.r * hdrShellMult, shellColor.g * hdrShellMult, shellColor.b * hdrShellMult, 1f);
            Color darkRim = Color.Lerp(darkRibbonColor, shellColor, 0.35f);

            float coreAlpha = isSurroundingPlayer ? 0.36f : 0.92f;
            float shellAlpha = isSurroundingPlayer ? 0.30f : 0.78f;
            float ribbonAlpha = isSurroundingPlayer ? 0.36f : 0.94f;
            float haloAlpha = isSurroundingPlayer ? 0.30f : 0.80f;

            _coreMatInst = CloneAndApply(coreRenderer, hdrCore, hdrShell, coreAlpha, -1f);
            _shellMatInst = CloneAndApply(shellRenderer, hdrCore, hdrShell, shellAlpha, -1f);
            _ribbonMatInst = CloneAndApply(darkRibbonsRenderer, darkRibbonColor, darkRim, ribbonAlpha, ribbonErosion);
            _haloMatInst = CloneAndApply(haloRenderer, hdrCore, hdrShell, haloAlpha, -1f);

            if (orbSparks != null)
            {
                var main = orbSparks.main;
                Color c1 = new Color(coreColor.r, coreColor.g, coreColor.b, isSurroundingPlayer ? 0.35f : 0.90f);
                Color c2 = new Color(shellColor.r, shellColor.g, shellColor.b, isSurroundingPlayer ? 0.35f : 0.90f);
                main.startColor = new ParticleSystem.MinMaxGradient(c1, c2);

                ParticleSystemRenderer psr = orbSparks.GetComponent<ParticleSystemRenderer>();
                if (psr != null)
                    _sparksMatInst = CloneAndApply(psr, hdrCore, hdrShell, isSurroundingPlayer ? 0.34f : 0.88f, -1f);

                if (Application.isPlaying && !orbSparks.isPlaying)
                    orbSparks.Play();
            }

            if (orbLight != null)
            {
                orbLight.color = shellColor;
                orbLight.intensity = isSurroundingPlayer ? 0.65f : 2.0f;
                orbLight.range = isSurroundingPlayer ? 4.5f : 6.8f;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            float t = Time.time;

            // Pulso suave no núcleo
            if (coreGlow != null)
            {
                float pulse = 1.0f + Mathf.Sin(t * pulseSpeed) * 0.10f;
                coreGlow.localScale = _baseCoreScale * pulse;
            }

            // Casca de energia girando suavemente
            if (energyShell != null)
                energyShell.Rotate(new Vector3(-rotationSpeed * 0.28f, -rotationSpeed * 0.55f, 0f) * dt, Space.Self);

            // Fitas escuras girando em 2 eixos (movimento hipnótico estilo anime)
            if (darkRibbons != null)
                darkRibbons.Rotate(new Vector3(rotationSpeed * 0.65f, rotationSpeed, 0f) * dt, Space.Self);

            // Halo inclinado girando rápido ao redor do orbe
            if (outerHalo != null)
                outerHalo.Rotate(new Vector3(0f, rotationSpeed * 1.45f, 0f) * dt, Space.Self);

            if (_ribbonMatInst != null && _ribbonMatInst.HasProperty(ErosionId))
                _ribbonMatInst.SetFloat(ErosionId, ribbonErosion);
        }

        public static void ResolveThreeTonePalette(
            ResolvedElementProfile profile, out Color core, out Color shell, out Color darkRibbon)
        {
            if (profile == null)
            {
                core = new Color(0.92f, 0.82f, 1.0f);
                shell = new Color(0.58f, 0.22f, 1.0f);
                darkRibbon = new Color(0.08f, 0.024f, 0.14f);
                return;
            }

            // Fusões específicas com identidade de 3 tons marcante
            if (profile.IsFusion)
            {
                switch (profile.Fusion)
                {
                    case ElementalFusion.Nihil:
                        core = new Color(0.86f, 0.72f, 1.0f);
                        shell = new Color(0.52f, 0.14f, 0.96f);
                        darkRibbon = new Color(0.05f, 0.01f, 0.09f);
                        return;
                    case ElementalFusion.Glacies:
                        core = new Color(0.92f, 0.99f, 1.0f);
                        shell = new Color(0.32f, 0.88f, 1.0f);
                        darkRibbon = new Color(0.04f, 0.16f, 0.28f);
                        return;
                    case ElementalFusion.Fulgur:
                        core = Color.white;
                        shell = new Color(1.0f, 0.94f, 0.24f);
                        darkRibbon = new Color(0.14f, 0.10f, 0.26f);
                        return;
                    case ElementalFusion.Vulcan:
                        core = new Color(1.0f, 0.86f, 0.35f);
                        shell = new Color(1.0f, 0.28f, 0.04f);
                        darkRibbon = new Color(0.14f, 0.05f, 0.03f);
                        return;
                    case ElementalFusion.Solis:
                        core = Color.white;
                        shell = new Color(1.0f, 0.82f, 0.22f);
                        darkRibbon = new Color(0.28f, 0.12f, 0.02f);
                        return;
                    case ElementalFusion.Eclipsa:
                        core = new Color(1.0f, 0.92f, 0.65f);
                        shell = new Color(0.95f, 0.72f, 0.20f);
                        darkRibbon = new Color(0.04f, 0.02f, 0.08f);
                        return;
                    case ElementalFusion.Quasar:
                        core = Color.white;
                        shell = new Color(0.68f, 0.86f, 1.0f);
                        darkRibbon = new Color(0.08f, 0.06f, 0.24f);
                        return;
                    case ElementalFusion.Cineris:
                        core = new Color(0.96f, 0.62f, 0.86f);
                        shell = new Color(0.64f, 0.12f, 0.44f);
                        darkRibbon = new Color(0.07f, 0.02f, 0.06f);
                        return;
                    case ElementalFusion.Venenum:
                        core = new Color(0.86f, 1.0f, 0.68f);
                        shell = new Color(0.32f, 0.92f, 0.18f);
                        darkRibbon = new Color(0.05f, 0.16f, 0.04f);
                        return;
                    case ElementalFusion.Crysta:
                        core = new Color(0.92f, 1.0f, 0.98f);
                        shell = new Color(0.38f, 0.94f, 0.88f);
                        darkRibbon = new Color(0.06f, 0.22f, 0.24f);
                        return;
                    case ElementalFusion.Obside:
                        core = new Color(0.82f, 0.62f, 1.0f);
                        shell = new Color(0.46f, 0.18f, 0.82f);
                        darkRibbon = new Color(0.05f, 0.03f, 0.09f);
                        return;
                    case ElementalFusion.Vortex:
                        core = new Color(0.86f, 1.0f, 0.94f);
                        shell = new Color(0.28f, 0.88f, 0.76f);
                        darkRibbon = new Color(0.04f, 0.18f, 0.16f);
                        return;
                    default:
                        Color baseCol = profile.PrimaryColor;
                        core = Color.Lerp(baseCol, Color.white, 0.72f);
                        shell = baseCol;
                        darkRibbon = new Color(baseCol.r * 0.16f, baseCol.g * 0.14f, baseCol.b * 0.18f);
                        return;
                }
            }

            // 7 Elementos Base
            switch (profile.BaseElement)
            {
                case MagicElement.Ignis:
                    core = new Color(1.0f, 0.95f, 0.62f);
                    shell = new Color(1.0f, 0.38f, 0.06f);
                    darkRibbon = new Color(0.18f, 0.04f, 0.01f);
                    break;
                case MagicElement.Aqua:
                    core = new Color(0.82f, 0.98f, 1.0f);
                    shell = new Color(0.12f, 0.68f, 1.0f);
                    darkRibbon = new Color(0.02f, 0.10f, 0.24f);
                    break;
                case MagicElement.Terra:
                    core = new Color(0.96f, 0.84f, 0.58f);
                    shell = new Color(0.72f, 0.50f, 0.22f);
                    darkRibbon = new Color(0.14f, 0.09f, 0.04f);
                    break;
                case MagicElement.Ventus:
                    core = new Color(0.86f, 1.0f, 0.90f);
                    shell = new Color(0.24f, 0.94f, 0.58f);
                    darkRibbon = new Color(0.03f, 0.18f, 0.10f);
                    break;
                case MagicElement.Lux:
                    core = Color.white;
                    shell = new Color(1.0f, 0.86f, 0.34f);
                    darkRibbon = new Color(0.26f, 0.16f, 0.03f);
                    break;
                case MagicElement.Umbra:
                    core = new Color(0.88f, 0.72f, 1.0f);
                    shell = new Color(0.56f, 0.16f, 0.94f);
                    darkRibbon = new Color(0.08f, 0.024f, 0.14f);
                    break;
                default: // Gravis
                    core = new Color(0.82f, 0.74f, 1.0f);
                    shell = new Color(0.46f, 0.24f, 0.98f);
                    darkRibbon = new Color(0.06f, 0.03f, 0.18f);
                    break;
            }
        }

        private static Material CloneAndApply(Renderer r, Color core, Color rim, float alpha, float erosion)
        {
            if (r == null || r.sharedMaterial == null) return null;
            Material inst = new Material(r.sharedMaterial);
            if (inst.HasProperty(CoreColorId)) inst.SetColor(CoreColorId, core);
            if (inst.HasProperty(RimColorId)) inst.SetColor(RimColorId, rim);
            if (inst.HasProperty(AlphaId)) inst.SetFloat(AlphaId, Mathf.Clamp01(alpha));
            if (erosion >= 0f && inst.HasProperty(ErosionId)) inst.SetFloat(ErosionId, erosion);
            r.sharedMaterial = inst;
            return inst;
        }

        private void OnDestroy()
        {
            DestroyMatSafe(_coreMatInst);
            DestroyMatSafe(_shellMatInst);
            DestroyMatSafe(_ribbonMatInst);
            DestroyMatSafe(_haloMatInst);
            DestroyMatSafe(_sparksMatInst);
        }

        private static void DestroyMatSafe(Material m)
        {
            if (m == null) return;
            if (Application.isPlaying) Destroy(m);
            else DestroyImmediate(m);
        }
    }
}
