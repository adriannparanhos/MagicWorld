using System.Collections.Generic;
using MagicWorld.Magic.Core;
using UnityEngine;

namespace MagicWorld.Magic.Visuals
{
    /// <summary>
    /// Padrão Flyweight para dados intrínsecos e imutáveis de cada Elemento/Fusão + Materiais Compartilhados URP.
    /// Evita clonagem de materiais em runtime (renderer.material) usando sharedMaterial + MaterialPropertyBlock.
    /// </summary>
    public sealed class SpellElementFlyweight
    {
        private static readonly Dictionary<int, SpellElementFlyweight> Cache = new Dictionary<int, SpellElementFlyweight>();

        private static Material _sharedUnlitMaterial;
        private static Material _sharedParticlesAdditiveMaterial;
        private static Material _sharedParticlesAlphaMaterial;
        private static Material _sharedFireMaterial;
        private static Material _sharedSmokeMaterial;
        private static Material _sharedFluidMaterial;
        private static readonly MaterialPropertyBlock SharedMpb = new MaterialPropertyBlock();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetFlyweightMaterials()
        {
            _sharedUnlitMaterial = null;
            _sharedParticlesAdditiveMaterial = null;
            _sharedParticlesAlphaMaterial = null;
            _sharedFireMaterial = null;
            _sharedSmokeMaterial = null;
            _sharedFluidMaterial = null;
        }

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        public MagicElement BaseElement { get; }
        public ElementalFusion Fusion { get; }
        public Color PrimaryColor { get; }
        public Color SecondaryColor { get; }
        public Color HdrCoreColor { get; }
        public Color HdrOuterColor { get; }

        private SpellElementFlyweight(ResolvedElementProfile profile)
        {
            BaseElement = profile.BaseElement;
            Fusion = profile.Fusion;
            PrimaryColor = profile.PrimaryColor;
            SecondaryColor = Color.Lerp(PrimaryColor, Color.white, 0.35f);
            HdrCoreColor = new Color(
                Mathf.Clamp(PrimaryColor.r * 1.85f, 0f, 2.2f),
                Mathf.Clamp(PrimaryColor.g * 1.85f, 0f, 2.2f),
                Mathf.Clamp(PrimaryColor.b * 1.85f, 0f, 2.2f),
                1f);
            HdrOuterColor = new Color(
                Mathf.Clamp(SecondaryColor.r * 1.6f, 0f, 2.0f),
                Mathf.Clamp(SecondaryColor.g * 1.6f, 0f, 2.0f),
                Mathf.Clamp(SecondaryColor.b * 1.6f, 0f, 2.0f),
                0.85f);
        }

        public static SpellElementFlyweight Get(ResolvedElementProfile profile)
        {
            if (profile == null)
                profile = ElementalFusionResolver.GetBaseProfile(MagicElement.Ignis);

            int key = ((int)profile.BaseElement << 8) | (int)profile.Fusion;
            if (!Cache.TryGetValue(key, out SpellElementFlyweight fw))
            {
                fw = new SpellElementFlyweight(profile);
                Cache[key] = fw;
            }
            return fw;
        }

        public static Material GetSharedUnlitMaterial()
        {
            if (_sharedUnlitMaterial == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
                _sharedUnlitMaterial = new Material(sh) { name = "Flyweight_URP_Unlit", enableInstancing = true };
            }
            return _sharedUnlitMaterial;
        }

        public static Material GetSharedParticlesMaterial(bool additive)
        {
            if (additive)
            {
                if (_sharedParticlesAdditiveMaterial == null)
                {
                    Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Universal Render Pipeline/Unlit");
                    _sharedParticlesAdditiveMaterial = new Material(sh) { name = "Flyweight_URP_Particles_Add", enableInstancing = true };
                    ConfigureUrpParticleMaterial(_sharedParticlesAdditiveMaterial, additive: true);
                }
                return _sharedParticlesAdditiveMaterial;
            }

            if (_sharedParticlesAlphaMaterial == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Universal Render Pipeline/Unlit");
                _sharedParticlesAlphaMaterial = new Material(sh) { name = "Flyweight_URP_Particles_Alpha", enableInstancing = true };
                ConfigureUrpParticleMaterial(_sharedParticlesAlphaMaterial, additive: false);
            }
            return _sharedParticlesAlphaMaterial;
        }

        private static void ConfigureUrpParticleMaterial(Material mat, bool additive)
        {
            if (mat == null) return;
            mat.SetFloat("_Surface", 1f); // Transparent
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Cull", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;

            if (additive)
            {
                mat.SetFloat("_Blend", 2f); // Additive
                mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
                mat.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
                mat.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
                mat.EnableKeyword("_BLENDMODE_ADD");
            }
            else
            {
                mat.SetFloat("_Blend", 0f); // Alpha
                mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
                mat.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.DisableKeyword("_BLENDMODE_ADD");
            }
        }

        public static Material GetSharedFireMaterial()
        {
            if (_sharedFireMaterial == null)
            {
                _sharedFireMaterial = Resources.Load<Material>("VFX/MAT_VFX_StylizedFire");
                if (_sharedFireMaterial == null)
                {
                    Shader sh = Shader.Find("MagicWorld/VFX/StylizedFire") ?? Shader.Find("Universal Render Pipeline/Particles/Unlit");
                    _sharedFireMaterial = new Material(sh) { name = "Flyweight_StylizedFire", enableInstancing = true };
                }
            }
            return _sharedFireMaterial;
        }

        public static Material GetSharedSmokeMaterial()
        {
            if (_sharedSmokeMaterial == null)
            {
                _sharedSmokeMaterial = Resources.Load<Material>("VFX/MAT_VFX_StylizedSmoke");
                if (_sharedSmokeMaterial == null)
                {
                    Shader sh = Shader.Find("MagicWorld/VFX/StylizedSmoke") ?? Shader.Find("Universal Render Pipeline/Particles/Unlit");
                    _sharedSmokeMaterial = new Material(sh) { name = "Flyweight_StylizedSmoke", enableInstancing = true };
                }
            }
            return _sharedSmokeMaterial;
        }

        public static Material GetSharedFluidMaterial()
        {
            if (_sharedFluidMaterial == null)
            {
                _sharedFluidMaterial = Resources.Load<Material>("VFX/MAT_VFX_StylizedFluid");
                if (_sharedFluidMaterial == null)
                {
                    Shader sh = Shader.Find("MagicWorld/VFX/StylizedFluid") ?? Shader.Find("Universal Render Pipeline/Particles/Unlit");
                    _sharedFluidMaterial = new Material(sh) { name = "Flyweight_StylizedFluid", enableInstancing = true };
                }
            }
            return _sharedFluidMaterial;
        }

        /// <summary>
        /// Aplica cor e emissão via MaterialPropertyBlock sem jamais clonar renderer.material!
        /// </summary>
        public static void ApplyColorWithPropertyBlock(Renderer renderer, Color baseColor, Color? emissionColor = null)
        {
            if (renderer == null) return;
            renderer.GetPropertyBlock(SharedMpb);
            SharedMpb.SetColor(BaseColorId, baseColor);
            SharedMpb.SetColor(ColorId, baseColor);
            if (emissionColor.HasValue)
                SharedMpb.SetColor(EmissionColorId, emissionColor.Value);
            renderer.SetPropertyBlock(SharedMpb);
        }
    }
}
