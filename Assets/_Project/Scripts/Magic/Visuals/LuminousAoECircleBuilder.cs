using MagicWorld.Magic.Core;
using UnityEngine;

namespace MagicWorld.Magic.Visuals
{
    /// <summary>
    /// Constrói e atualiza círculos mágicos luminosos em camadas no chão (usando T_Circle_OuterRunes e T_Circle_InnerStar
    /// com MagicCircleModular.shader + MaterialPropertyBlock sem clonar materiais) na cor exata do elemento conjurado.
    /// </summary>
    public static class LuminousAoECircleBuilder
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
        private static readonly int RotationSpeedId = Shader.PropertyToID("_RotationSpeed");
        private static readonly int PulseSpeedId = Shader.PropertyToID("_PulseSpeed");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");

        private static Material _sharedOuterMat;
        private static Material _sharedInnerMat;
        private static MaterialPropertyBlock _sharedMpb;

        private static MaterialPropertyBlock SharedMpb => _sharedMpb ?? (_sharedMpb = new MaterialPropertyBlock());

        public static void EnsureMaterials()
        {
            if (_sharedOuterMat == null)
            {
                _sharedOuterMat = Resources.Load<Material>("VFX/MAT_MagicCircle_Outer");
                if (_sharedOuterMat == null)
                {
                    Shader sh = Shader.Find("MagicWorld/VFX/MagicCircleModular") ?? Shader.Find("Universal Render Pipeline/Unlit");
                    if (sh != null)
                    {
                        _sharedOuterMat = new Material(sh);
                        Texture2D tex = Resources.Load<Texture2D>("VFX/T_Circle_OuterRunes");
                        if (tex != null) _sharedOuterMat.SetTexture(MainTexId, tex);
                    }
                }
            }

            if (_sharedInnerMat == null)
            {
                _sharedInnerMat = Resources.Load<Material>("VFX/MAT_MagicCircle_Inner");
                if (_sharedInnerMat == null)
                {
                    Shader sh = Shader.Find("MagicWorld/VFX/MagicCircleModular") ?? Shader.Find("Universal Render Pipeline/Unlit");
                    if (sh != null)
                    {
                        _sharedInnerMat = new Material(sh);
                        Texture2D tex = Resources.Load<Texture2D>("VFX/T_Circle_InnerStar");
                        if (tex != null) _sharedInnerMat.SetTexture(MainTexId, tex);
                    }
                }
            }
        }

        /// <summary>
        /// Cria um círculo mágico luminoso de 2 camadas (Runas Externas + Estrela Interna) deitado no chão.
        /// Retorna o Transform do disco interno para permitir animação de carga (ex: Cado/Meteoro).
        /// </summary>
        public static GameObject CreateGroundMagicCircle(
            Transform parent,
            string name,
            float radius,
            Color elementColor,
            out Transform innerStarLayer,
            float intensity = 2.6f)
        {
            EnsureMaterials();

            GameObject root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;

            float diameter = Mathf.Max(0.5f, radius * 2.0f);

            // Camada 1: Anel externo com runas (rotação horária)
            GameObject outerQuad = CreateLayerQuad(root.transform, "OuterRunesQuad", diameter, 0.06f, _sharedOuterMat);
            ApplyElementColor(outerQuad.GetComponent<Renderer>(), elementColor, intensity, rotSpeed: 0.32f, pulseSpeed: 2.2f);

            // Camada 2: Estrela / geometria interna (rotação anti-horária)
            GameObject innerQuad = CreateLayerQuad(root.transform, "InnerStarQuad", diameter * 0.86f, 0.10f, _sharedInnerMat);
            ApplyElementColor(innerQuad.GetComponent<Renderer>(), elementColor, intensity * 1.15f, rotSpeed: -0.48f, pulseSpeed: 2.8f);
            innerStarLayer = innerQuad.transform;

            return root;
        }

        public static void UpdateGroundMagicCircle(GameObject root, float radius, Color elementColor, float intensity = 2.6f)
        {
            if (root == null) return;
            EnsureMaterials();

            float diameter = Mathf.Max(0.5f, radius * 2.0f);
            Transform outer = root.transform.Find("OuterRunesQuad");
            Transform inner = root.transform.Find("InnerStarQuad");

            if (outer != null)
            {
                outer.localScale = new Vector3(diameter, diameter, 1f);
                ApplyElementColor(outer.GetComponent<Renderer>(), elementColor, intensity, rotSpeed: 0.32f, pulseSpeed: 2.2f);
            }
            if (inner != null)
            {
                inner.localScale = new Vector3(diameter * 0.86f, diameter * 0.86f, 1f);
                ApplyElementColor(inner.GetComponent<Renderer>(), elementColor, intensity * 1.15f, rotSpeed: -0.48f, pulseSpeed: 2.8f);
            }
        }

        public static Color ResolveExactElementColor(ResolvedElementProfile profile, MagicElement fallbackElem = MagicElement.Ignis)
        {
            if (profile != null && profile.IsFusion)
                return profile.PrimaryColor;

            MagicElement elem = profile != null && profile.BaseElement != MagicElement.None ? profile.BaseElement : fallbackElem;
            switch (elem)
            {
                case MagicElement.Aqua:   return new Color(0.00f, 0.831f, 1.00f, 1f); // Ciano
                case MagicElement.Ignis:  return new Color(1.00f, 0.353f, 0.122f, 1f); // Laranja vibrante
                case MagicElement.Terra:  return new Color(0.761f, 0.522f, 0.220f, 1f); // Âmbar terroso
                case MagicElement.Ventus: return new Color(0.659f, 1.00f, 0.941f, 1f); // Verde-água
                case MagicElement.Lux:    return new Color(1.00f, 0.843f, 0.00f, 1f); // Amarelo dourado
                case MagicElement.Umbra:  return new Color(0.541f, 0.169f, 0.886f, 1f); // Roxo sombrio
                case MagicElement.Gravis: return new Color(0.294f, 0.212f, 1.00f, 1f); // Índigo profundo
                default:                  return profile != null ? profile.PrimaryColor : Color.white;
            }
        }

        private static GameObject CreateLayerQuad(Transform parent, string name, float scaleXY, float localY, Material sharedMat)
        {
            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = name;
            Collider c = quad.GetComponent<Collider>();
            if (c != null) Object.Destroy(c);

            quad.transform.SetParent(parent, false);
            quad.transform.localPosition = new Vector3(0f, localY, 0f);
            quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            quad.transform.localScale = new Vector3(scaleXY, scaleXY, 1f);

            Renderer r = quad.GetComponent<Renderer>();
            if (r != null)
            {
                if (sharedMat != null) r.sharedMaterial = sharedMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            return quad;
        }

        private static void ApplyElementColor(Renderer r, Color col, float intensity, float rotSpeed, float pulseSpeed)
        {
            if (r == null) return;
            MaterialPropertyBlock mpb = SharedMpb;
            r.GetPropertyBlock(mpb);
            Color hdr = new Color(col.r * intensity, col.g * intensity, col.b * intensity, 1f);
            mpb.SetColor(BaseColorId, hdr);
            mpb.SetFloat(IntensityId, intensity);
            mpb.SetFloat(RotationSpeedId, rotSpeed);
            mpb.SetFloat(PulseSpeedId, pulseSpeed);
            r.SetPropertyBlock(mpb);
        }
    }
}
