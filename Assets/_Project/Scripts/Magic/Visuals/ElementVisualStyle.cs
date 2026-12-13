using MagicWorld.Magic.Core;
using UnityEngine;

namespace MagicWorld.Magic.Visuals
{
    public enum VisualArchetypeMotif
    {
        Flame,      // Ignis, Inferna
        Water,      // Aqua, Abyssus, Nebula
        Rock,       // Terra, Lutum, Arena, Seismos
        WindBlade,  // Ventus, Vacuus
        LightLance, // Lux, Prisma, Solis, Quasar
        ShadowVoid, // Umbra, Cineris, Venenum
        GravityOrb, // Gravis
        IceShard,   // Glacies
        Lightning,  // Fulgur
        MagmaRock,  // Vulcan, Stella
        BlackHole,  // Nihil
        Crystal,    // Crysta
        Obsidian,   // Obside
        Tornado,    // Vortex
        Eclipse     // Eclipsa
    }

    /// <summary>
    /// Perfil visual completo de identidade física por Elemento (7) e Fusão (21) no estilo Voxel Anime URP.
    /// Garante shaders URP válidos (zero materiais rosa/nulos).
    /// </summary>
    public sealed class ElementVisualStyle
    {
        public VisualArchetypeMotif Motif;
        public Color CoreColor;
        public Color OuterColor;
        public Color ParticleColor;
        public float CoreEmission;
        public float OuterEmission;
        public bool HasPointLight;
        public float LightIntensity;
        public float LightRange;
        public bool IsElectricZigZag;
        public bool ParticlesPullInward;
        public bool ParticlesRise;
        public bool OuterJitter;
        public bool HasAccretionRing;

        private static Shader _cachedToonShader;
        private static Shader _cachedUnlitShader;
        private static Shader _cachedParticleShader;
        private static Shader _cachedArcaneScrollShader;

        public static Shader ArcaneScrollShader => _cachedArcaneScrollShader != null
            ? _cachedArcaneScrollShader
            : (_cachedArcaneScrollShader = Shader.Find("MagicWorld/ArcaneVfxScroll") ?? ParticleShader);

        public static Shader ToonShader => _cachedToonShader != null
            ? _cachedToonShader
            : (_cachedToonShader = Shader.Find("MagicWorld/CharacterAnimeToon")
                ?? Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Universal Render Pipeline/Simple Lit"));

        public static Shader UnlitShader => _cachedUnlitShader != null
            ? _cachedUnlitShader
            : (_cachedUnlitShader = Shader.Find("Universal Render Pipeline/Unlit")
                ?? Shader.Find("Universal Render Pipeline/Particles/Unlit"));

        public static Shader ParticleShader => _cachedParticleShader != null
            ? _cachedParticleShader
            : (_cachedParticleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                ?? Shader.Find("Universal Render Pipeline/Unlit"));

        public Material CreateCoreMaterial()
        {
            return CreateToonMaterial(CoreColor, Mathf.Clamp(CoreEmission, 0f, 2.2f));
        }

        public Material CreateOuterMaterial()
        {
            return CreateToonMaterial(OuterColor, Mathf.Clamp(OuterEmission, 0f, 2.0f));
        }

        public Material CreateUnlitMaterial(Color col, float hdrMult = 1.85f)
        {
            Shader sh = UnlitShader;
            Material m = new Material(sh);
            float clampedHdr = Mathf.Clamp(hdrMult, 0.1f, 2.4f);
            Color hdr = new Color(col.r * clampedHdr, col.g * clampedHdr, col.b * clampedHdr, col.a);
            m.color = hdr;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", hdr);
            if (m.HasProperty("_Color")) m.SetColor("_Color", hdr);
            return m;
        }

        /// <summary>
        /// Cria material URP Particles/Unlit em modo Additive ou Alpha Blended com HDR controlado (1.5..2.4)
        /// para feixes, anéis de choque, espirais e círculos mágicos estilo anime (Zoltraak).
        /// </summary>
        public Material CreateParticlesUnlitMaterial(Color col, float hdrMult = 1.9f, bool additive = true, float alpha = 0.92f)
        {
            Shader sh = ParticleShader ?? UnlitShader;
            Material m = new Material(sh);
            float clampedHdr = Mathf.Clamp(hdrMult, 0.1f, 2.4f);
            Color hdr = new Color(col.r * clampedHdr, col.g * clampedHdr, col.b * clampedHdr, Mathf.Clamp01(alpha));

            // Configura modo transparente/aditivo no URP Particles/Unlit
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f); // 1 = Transparent
            if (m.HasProperty("_Blend")) m.SetFloat("_Blend", additive ? 2f : 0f); // 0 = Alpha, 2 = Additive
            if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f); // Double-sided para anéis e círculos mágicos
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            if (additive) m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;

            m.color = hdr;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", hdr);
            if (m.HasProperty("_Color")) m.SetColor("_Color", hdr);
            return m;
        }

        /// <summary>
        /// Cria material usando o shader customizado URP MagicWorld/ArcaneVfxScroll para as 6 malhas Blender VFX.
        /// Suporta modo Additive (energia/feixes/cones/anéis) e AlphaBlend (escudos Orbis / cristais Quadra) + Fresnel.
        /// </summary>
        public Material CreateArcaneScrollMaterial(
            Color baseCol,
            Color rimCol,
            bool additive = true,
            float alpha = 0.85f,
            float scrollX = 0.35f,
            float scrollY = -2.4f,
            float fresnelPower = 2.6f,
            float fresnelIntensity = 1.25f,
            float centerAlpha = 0.65f,
            float hdrClamp = 2.0f,
            float edgeFadeBottom = 0.14f,
            float edgeFadeTop = 0.14f)
        {
            Shader sh = ArcaneScrollShader;
            Material m = new Material(sh);

            if (sh != null && sh.name == "MagicWorld/ArcaneVfxScroll")
            {
                m.SetColor("_BaseColor", new Color(baseCol.r * 1.6f, baseCol.g * 1.6f, baseCol.b * 1.6f, 1f));
                m.SetColor("_RimColor", new Color(rimCol.r * 2.0f, rimCol.g * 2.0f, rimCol.b * 2.0f, 1f));
                m.SetFloat("_Alpha", Mathf.Clamp01(alpha));
                m.SetFloat("_HdrClamp", Mathf.Clamp(hdrClamp, 0.8f, 2.4f));
                m.SetFloat("_ScrollSpeedX", scrollX);
                m.SetFloat("_ScrollSpeedY", scrollY);
                m.SetFloat("_FresnelPower", fresnelPower);
                m.SetFloat("_FresnelIntensity", fresnelIntensity);
                m.SetFloat("_CenterAlpha", Mathf.Clamp01(centerAlpha));
                m.SetFloat("_EdgeFadeBottom", edgeFadeBottom);
                m.SetFloat("_EdgeFadeTop", edgeFadeTop);
                m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                return m;
            }

            return CreateParticlesUnlitMaterial(baseCol, hdrClamp, additive, alpha);
        }

        public static Material CreateToonMaterial(Color col, float emissionMult)
        {
            Material m = new Material(ToonShader);
            m.color = col;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
            if (m.HasProperty("_EmissionColor"))
            {
                if (emissionMult > 0.01f)
                {
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", col * emissionMult);
                }
                else
                {
                    m.DisableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", Color.black);
                }
            }
            return m;
        }

        public static ElementVisualStyle FromProfile(ResolvedElementProfile prof)
        {
            if (prof == null) prof = ElementalFusionResolver.GetBaseProfile(MagicElement.Ignis);

            // Fusões em destaque com identidade própria
            switch (prof.Fusion)
            {
                case ElementalFusion.Glacies:
                    return new ElementVisualStyle
                    {
                        Motif = VisualArchetypeMotif.IceShard,
                        CoreColor = new Color(0.86f, 0.98f, 1.0f),
                        OuterColor = new Color(0.32f, 0.88f, 1.0f),
                        ParticleColor = new Color(0.75f, 0.96f, 1.0f),
                        CoreEmission = 2.0f, OuterEmission = 1.1f,
                        HasPointLight = true, LightIntensity = 2.4f, LightRange = 6f
                    };
                case ElementalFusion.Fulgur:
                    return new ElementVisualStyle
                    {
                        Motif = VisualArchetypeMotif.Lightning,
                        CoreColor = Color.white,
                        OuterColor = new Color(1.0f, 0.96f, 0.25f),
                        ParticleColor = new Color(0.75f, 0.94f, 1.0f),
                        CoreEmission = 3.2f, OuterEmission = 2.6f,
                        HasPointLight = true, LightIntensity = 3.8f, LightRange = 8f,
                        IsElectricZigZag = true
                    };
                case ElementalFusion.Vulcan:
                    return new ElementVisualStyle
                    {
                        Motif = VisualArchetypeMotif.MagmaRock,
                        CoreColor = new Color(1.0f, 0.34f, 0.04f),
                        OuterColor = new Color(0.22f, 0.16f, 0.14f),
                        ParticleColor = new Color(1.0f, 0.45f, 0.10f),
                        CoreEmission = 2.8f, OuterEmission = 0.25f,
                        HasPointLight = true, LightIntensity = 3.2f, LightRange = 7f,
                        ParticlesRise = true
                    };
                case ElementalFusion.Nihil:
                    return new ElementVisualStyle
                    {
                        Motif = VisualArchetypeMotif.BlackHole,
                        CoreColor = new Color(0.02f, 0.01f, 0.04f),
                        OuterColor = new Color(0.58f, 0.12f, 0.98f),
                        ParticleColor = new Color(0.62f, 0.20f, 1.0f),
                        CoreEmission = 0f, OuterEmission = 3.0f,
                        HasPointLight = true, LightIntensity = 3.0f, LightRange = 8f,
                        ParticlesPullInward = true, HasAccretionRing = true
                    };
                case ElementalFusion.Crysta:
                    return new ElementVisualStyle
                    {
                        Motif = VisualArchetypeMotif.Crystal,
                        CoreColor = new Color(0.85f, 1.0f, 0.96f),
                        OuterColor = new Color(0.45f, 0.95f, 0.90f),
                        ParticleColor = new Color(0.78f, 1.0f, 0.98f),
                        CoreEmission = 2.4f, OuterEmission = 1.4f,
                        HasPointLight = true, LightIntensity = 2.6f, LightRange = 6f
                    };
                case ElementalFusion.Obside:
                    return new ElementVisualStyle
                    {
                        Motif = VisualArchetypeMotif.Obsidian,
                        CoreColor = new Color(0.10f, 0.07f, 0.16f),
                        OuterColor = new Color(0.48f, 0.18f, 0.85f),
                        ParticleColor = new Color(0.45f, 0.16f, 0.78f),
                        CoreEmission = 0.1f, OuterEmission = 1.6f,
                        HasPointLight = false
                    };
                case ElementalFusion.Vortex:
                    return new ElementVisualStyle
                    {
                        Motif = VisualArchetypeMotif.Tornado,
                        CoreColor = new Color(0.65f, 0.98f, 0.90f),
                        OuterColor = new Color(0.32f, 0.86f, 0.76f),
                        ParticleColor = new Color(0.72f, 0.98f, 0.92f),
                        CoreEmission = 1.8f, OuterEmission = 1.2f,
                        HasPointLight = true, LightIntensity = 2.2f, LightRange = 7f,
                        ParticlesPullInward = true, HasAccretionRing = true
                    };
                case ElementalFusion.Eclipsa:
                    return new ElementVisualStyle
                    {
                        Motif = VisualArchetypeMotif.Eclipse,
                        CoreColor = new Color(0.03f, 0.02f, 0.06f),
                        OuterColor = new Color(1.0f, 0.84f, 0.32f),
                        ParticleColor = new Color(0.95f, 0.78f, 0.30f),
                        CoreEmission = 0f, OuterEmission = 3.0f,
                        HasPointLight = true, LightIntensity = 3.2f, LightRange = 7f,
                        HasAccretionRing = true
                    };
            }

            // Se for outra fusão, mistura automaticamente os 2 elementos componentes
            if (prof.IsFusion && ElementalFusionResolver.TryGetFusionComponents(prof.Fusion, out MagicElement a, out MagicElement b))
            {
                ElementVisualStyle sA = FromBaseElement(a);
                ElementVisualStyle sB = FromBaseElement(b);
                return new ElementVisualStyle
                {
                    Motif = sA.Motif,
                    CoreColor = Color.Lerp(sA.CoreColor, sB.CoreColor, 0.5f),
                    OuterColor = prof.PrimaryColor,
                    ParticleColor = Color.Lerp(sA.ParticleColor, sB.ParticleColor, 0.5f),
                    CoreEmission = Mathf.Max(sA.CoreEmission, sB.CoreEmission),
                    OuterEmission = Mathf.Max(sA.OuterEmission, sB.OuterEmission),
                    HasPointLight = sA.HasPointLight || sB.HasPointLight,
                    LightIntensity = Mathf.Max(sA.LightIntensity, sB.LightIntensity),
                    LightRange = Mathf.Max(sA.LightRange, sB.LightRange),
                    ParticlesPullInward = prof.PullsObjects || sA.ParticlesPullInward || sB.ParticlesPullInward,
                    ParticlesRise = sA.ParticlesRise || sB.ParticlesRise,
                    OuterJitter = sA.OuterJitter || sB.OuterJitter,
                    HasAccretionRing = sA.HasAccretionRing || sB.HasAccretionRing
                };
            }

            return FromBaseElement(prof.BaseElement);
        }

        private static ElementVisualStyle FromBaseElement(MagicElement elem)
        {
            switch (elem)
            {
                case MagicElement.Ignis:
                    return new ElementVisualStyle
                    {
                        Motif = VisualArchetypeMotif.Flame,
                        CoreColor = new Color(1.0f, 0.94f, 0.52f),
                        OuterColor = new Color(1.0f, 0.36f, 0.06f),
                        ParticleColor = new Color(1.0f, 0.55f, 0.12f),
                        CoreEmission = 2.8f, OuterEmission = 2.0f,
                        HasPointLight = true, LightIntensity = 3.2f, LightRange = 7f,
                        ParticlesRise = true, OuterJitter = true
                    };
                case MagicElement.Aqua:
                    return new ElementVisualStyle
                    {
                        Motif = VisualArchetypeMotif.Water,
                        CoreColor = new Color(0.75f, 0.97f, 1.0f),
                        OuterColor = new Color(0.12f, 0.72f, 0.96f),
                        ParticleColor = new Color(0.86f, 0.98f, 1.0f),
                        CoreEmission = 1.4f, OuterEmission = 0.8f,
                        HasPointLight = true, LightIntensity = 1.8f, LightRange = 5f
                    };
                case MagicElement.Terra:
                    return new ElementVisualStyle
                    {
                        Motif = VisualArchetypeMotif.Rock,
                        CoreColor = new Color(0.56f, 0.42f, 0.28f),
                        OuterColor = new Color(0.42f, 0.38f, 0.34f),
                        ParticleColor = new Color(0.64f, 0.52f, 0.36f),
                        CoreEmission = 0f, OuterEmission = 0f,
                        HasPointLight = false
                    };
                case MagicElement.Ventus:
                    return new ElementVisualStyle
                    {
                        Motif = VisualArchetypeMotif.WindBlade,
                        CoreColor = new Color(0.76f, 1.0f, 0.88f),
                        OuterColor = new Color(0.28f, 0.95f, 0.64f),
                        ParticleColor = new Color(0.72f, 1.0f, 0.86f),
                        CoreEmission = 1.8f, OuterEmission = 1.2f,
                        HasPointLight = true, LightIntensity = 1.8f, LightRange = 5f,
                        HasAccretionRing = true
                    };
                case MagicElement.Lux:
                    return new ElementVisualStyle
                    {
                        Motif = VisualArchetypeMotif.LightLance,
                        CoreColor = Color.white,
                        OuterColor = new Color(1.0f, 0.92f, 0.45f),
                        ParticleColor = new Color(1.0f, 0.96f, 0.65f),
                        CoreEmission = 3.4f, OuterEmission = 2.4f,
                        HasPointLight = true, LightIntensity = 4.0f, LightRange = 8f
                    };
                case MagicElement.Umbra:
                    return new ElementVisualStyle
                    {
                        Motif = VisualArchetypeMotif.ShadowVoid,
                        CoreColor = new Color(0.02f, 0.01f, 0.04f),
                        OuterColor = new Color(0.62f, 0.14f, 0.96f),
                        ParticleColor = new Color(0.52f, 0.12f, 0.88f),
                        CoreEmission = 0f, OuterEmission = 2.6f,
                        HasPointLight = true, LightIntensity = 2.4f, LightRange = 6f
                    };
                default: // Gravis
                    return new ElementVisualStyle
                    {
                        Motif = VisualArchetypeMotif.GravityOrb,
                        CoreColor = new Color(0.24f, 0.10f, 0.52f),
                        OuterColor = new Color(0.56f, 0.28f, 1.0f),
                        ParticleColor = new Color(0.66f, 0.40f, 1.0f),
                        CoreEmission = 1.8f, OuterEmission = 2.4f,
                        HasPointLight = true, LightIntensity = 2.8f, LightRange = 7f,
                        ParticlesPullInward = true, HasAccretionRing = true
                    };
            }
        }
    }
}
