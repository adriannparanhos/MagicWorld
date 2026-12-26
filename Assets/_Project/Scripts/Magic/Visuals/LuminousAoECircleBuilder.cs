using MagicWorld.Magic.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace MagicWorld.Magic.Visuals
{
    /// <summary>
    /// Constrói e atualiza círculos mágicos HDR ornamentados (Runas Externas HD, Estrela Interna HD e Rosácea Zoltraak)
    /// com MagicCircleModular.shader + MaterialPropertyBlock (ZERO clonagem de materiais):
    /// - Círculos no chão (2–3 camadas contra-rotativas)
    /// - Rosácea vertical Zoltraak (bloom de múltiplos círculos atrás do mago em Trias/Pulsus)
    /// - Torre vertical de 4–5 círculos gigantes empilhados no céu (Penta / Cado / Ritual de 3º Círculo)
    /// - Halo rúnico inclinado para Singularidades (Gravis / Nihil / Singularis)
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
        private static Material _sharedRoseMat;
        private static MaterialPropertyBlock _sharedMpb;

        private static MaterialPropertyBlock SharedMpb => _sharedMpb ?? (_sharedMpb = new MaterialPropertyBlock());

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _sharedOuterMat = null;
            _sharedInnerMat = null;
            _sharedRoseMat = null;
            _sharedMpb = null;
        }

        public static void EnsureMaterials()
        {
            Shader fallbackSh = Shader.Find("MagicWorld/VFX/MagicCircleModular") ?? Shader.Find("Universal Render Pipeline/Unlit");

            if (_sharedOuterMat == null)
            {
                _sharedOuterMat = Resources.Load<Material>("VFX/MAT_MagicCircle_Outer");
                if (_sharedOuterMat == null && fallbackSh != null)
                {
                    _sharedOuterMat = new Material(fallbackSh) { name = "MAT_MagicCircle_Outer_Runtime" };
                    Texture2D tex = Resources.Load<Texture2D>("VFX/T_Circle_OuterRunes_HD")
                                 ?? Resources.Load<Texture2D>("VFX/T_Circle_OuterRunes");
                    if (tex != null) _sharedOuterMat.SetTexture(MainTexId, tex);
                }
            }

            if (_sharedInnerMat == null)
            {
                _sharedInnerMat = Resources.Load<Material>("VFX/MAT_MagicCircle_Inner");
                if (_sharedInnerMat == null && fallbackSh != null)
                {
                    _sharedInnerMat = new Material(fallbackSh) { name = "MAT_MagicCircle_Inner_Runtime" };
                    Texture2D tex = Resources.Load<Texture2D>("VFX/T_Circle_InnerStar_HD")
                                 ?? Resources.Load<Texture2D>("VFX/T_Circle_InnerStar");
                    if (tex != null) _sharedInnerMat.SetTexture(MainTexId, tex);
                }
            }

            if (_sharedRoseMat == null)
            {
                _sharedRoseMat = Resources.Load<Material>("VFX/MAT_MagicCircle_ZoltraakRose");
                if (_sharedRoseMat == null && fallbackSh != null)
                {
                    _sharedRoseMat = new Material(fallbackSh) { name = "MAT_MagicCircle_ZoltraakRose_Runtime" };
                    Texture2D tex = Resources.Load<Texture2D>("VFX/T_Circle_ZoltraakRose")
                                 ?? Resources.Load<Texture2D>("VFX/T_Circle_InnerStar_HD");
                    if (tex != null) _sharedRoseMat.SetTexture(MainTexId, tex);
                }
            }
        }

        /// <summary>
        /// Cria um círculo mágico luminoso de 3 camadas (Runas Externas + Estrela Interna + Rosácea Central) deitado no chão.
        /// Retorna o Transform do disco interno para animação de carga (ex: Cado/Meteoro).
        /// </summary>
        public static GameObject CreateGroundMagicCircle(
            Transform parent,
            string name,
            float radius,
            Color elementColor,
            out Transform innerStarLayer,
            float intensity = 2.8f)
        {
            EnsureMaterials();

            GameObject root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;

            float diameter = Mathf.Max(0.5f, radius * 2.0f);

            // Camada 1: Anel externo com runas HD (rotação horária)
            GameObject outerQuad = CreateLayerQuad(root.transform, "OuterRunesQuad", diameter, 0.06f, _sharedOuterMat, horizontal: true);
            ApplyElementColor(outerQuad.GetComponent<Renderer>(), elementColor, intensity, rotSpeed: 0.34f, pulseSpeed: 2.2f);

            // Camada 2: Estrela / geometria interna HD (rotação anti-horária)
            GameObject innerQuad = CreateLayerQuad(root.transform, "InnerStarQuad", diameter * 0.86f, 0.11f, _sharedInnerMat, horizontal: true);
            ApplyElementColor(innerQuad.GetComponent<Renderer>(), elementColor, intensity * 1.18f, rotSpeed: -0.52f, pulseSpeed: 2.8f);
            innerStarLayer = innerQuad.transform;

            // Camada 3: Rosácea central de alto brilho (rotação lenta)
            GameObject roseQuad = CreateLayerQuad(root.transform, "ZoltraakRoseCoreQuad", diameter * 0.62f, 0.15f, _sharedRoseMat ?? _sharedInnerMat, horizontal: true);
            ApplyElementColor(roseQuad.GetComponent<Renderer>(), Color.Lerp(elementColor, Color.white, 0.35f), intensity * 1.30f, rotSpeed: 0.24f, pulseSpeed: 3.4f);

            return root;
        }

        /// <summary>
        /// Cria um círculo mágico vertical estilo Frieren / Zoltraak (6 pétalas góticas + halo rúnico) no plano XY.
        /// 100% MaterialPropertyBlock sobre materiais compartilhados (zero clonagem).
        /// </summary>
        public static GameObject CreateZoltraakBloomCircle(
            Transform parent,
            string name,
            float radius,
            Color elementColor,
            float intensity = 2.15f)
        {
            EnsureMaterials();

            GameObject root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;

            float diam = Mathf.Max(0.28f, radius * 2.0f);

            GameObject rose = CreateLayerQuad(root.transform, "ZoltraakRoseQuad", diam, 0f, _sharedRoseMat ?? _sharedInnerMat, horizontal: false);
            ApplyElementColor(rose.GetComponent<Renderer>(), Color.Lerp(elementColor, Color.white, 0.22f), intensity, rotSpeed: 0.55f, pulseSpeed: 3.0f, alpha: 0.94f);

            GameObject outer = CreateLayerQuad(root.transform, "ZoltraakOuterRingQuad", diam * 1.10f, -0.02f, _sharedOuterMat, horizontal: false);
            ApplyElementColor(outer.GetComponent<Renderer>(), elementColor, intensity * 0.85f, rotSpeed: -0.42f, pulseSpeed: 2.2f, alpha: 0.82f);

            return root;
        }

        /// <summary>
        /// Cria uma torre monumental de 4–5 círculos mágicos gigantes empilhados no céu girando em sentidos opostos
        /// + partículas de runas ascendentes (estilo Explosion / Ritual de 3º Círculo / Cado).
        /// </summary>
        public static GameObject CreateStackedRitualSkyCircles(
            Transform parent,
            string name,
            float baseRadius,
            Color elementColor,
            int tiers = 5,
            float heightStep = 5.2f,
            float intensity = 3.1f)
        {
            EnsureMaterials();

            GameObject root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;

            tiers = Mathf.Clamp(tiers, 2, 6);
            // Escala dramática em cálice/espiral ascendente (base média -> topo colossal no céu, igual à referência Explosion)
            float[] tierRadiusMults = { 0.85f, 1.05f, 1.35f, 1.75f, 2.25f, 2.75f };

            for (int t = 0; t < tiers; t++)
            {
                float r = Mathf.Max(1.0f, baseRadius * tierRadiusMults[t]);
                float diam = r * 2.0f;
                float y = 0.18f + t * heightStep;
                float dir = (t % 2 == 0) ? 1f : -1f;
                float speed = (0.28f + t * 0.10f) * dir;
                Material mat = (t == 0 || t == tiers - 1) ? _sharedOuterMat : ((t % 2 == 1) ? (_sharedRoseMat ?? _sharedInnerMat) : _sharedInnerMat);
                Color tierCol = t == tiers - 1 ? Color.Lerp(elementColor, Color.white, 0.22f) : elementColor;

                GameObject layer = CreateLayerQuad(root.transform, $"SkyTierCircle_{t}", diam, y, mat, horizontal: true);
                ApplyElementColor(layer.GetComponent<Renderer>(), tierCol, intensity * (1.0f + t * 0.08f), rotSpeed: speed, pulseSpeed: 2.2f + t * 0.4f);

                // Camada dupla contra-rotativa nos 2 círculos maiores do topo para máxima riqueza geométrica
                if (t >= tiers - 2)
                {
                    Material accentMat = mat == _sharedOuterMat ? (_sharedRoseMat ?? _sharedInnerMat) : _sharedOuterMat;
                    GameObject sub = CreateLayerQuad(root.transform, $"SkyTierAccent_{t}", diam * 0.82f, y + 0.12f, accentMat, horizontal: true);
                    ApplyElementColor(sub.GetComponent<Renderer>(), Color.Lerp(elementColor, Color.white, 0.35f), intensity * 1.15f, rotSpeed: -speed * 1.35f, pulseSpeed: 3.1f);
                }
            }

            SpawnDriftingRunesParticles(root.transform, baseRadius * 1.1f, heightStep * (tiers - 1), elementColor);
            return root;
        }

        /// <summary>
        /// Cria o halo rúnico gigante inclinado ao redor de uma Singularidade / Buraco Negro (estilo imagem de referência Singularity).
        /// </summary>
        public static GameObject CreateTiltedSingularityHalo(
            Transform parent,
            string name,
            float radius,
            Color elementColor,
            float intensity = 3.4f,
            Vector3 tiltEuler = default)
        {
            EnsureMaterials();

            GameObject root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.Euler(tiltEuler == default ? new Vector3(18f, 0f, -12f) : tiltEuler);

            float diam = Mathf.Max(1.5f, radius * 2.0f);

            GameObject outer = CreateLayerQuad(root.transform, "SingularityOuterRunes", diam, 0f, _sharedOuterMat, horizontal: true);
            ApplyElementColor(outer.GetComponent<Renderer>(), elementColor, intensity, rotSpeed: 0.42f, pulseSpeed: 2.6f);

            GameObject inner = CreateLayerQuad(root.transform, "SingularityInnerStar", diam * 0.78f, 0.08f, _sharedInnerMat, horizontal: true);
            ApplyElementColor(inner.GetComponent<Renderer>(), Color.Lerp(elementColor, new Color(1f, 0.72f, 1f), 0.35f), intensity * 1.25f, rotSpeed: -0.68f, pulseSpeed: 3.4f);

            return root;
        }

        public static void UpdateGroundMagicCircle(GameObject root, float radius, Color elementColor, float intensity = 2.8f)
        {
            if (root == null) return;
            EnsureMaterials();

            float diameter = Mathf.Max(0.5f, radius * 2.0f);
            Transform outer = root.transform.Find("OuterRunesQuad");
            Transform inner = root.transform.Find("InnerStarQuad");
            Transform rose = root.transform.Find("ZoltraakRoseCoreQuad");

            if (outer != null)
            {
                outer.localScale = new Vector3(diameter, diameter, 1f);
                ApplyElementColor(outer.GetComponent<Renderer>(), elementColor, intensity, rotSpeed: 0.34f, pulseSpeed: 2.2f);
            }
            if (inner != null)
            {
                inner.localScale = new Vector3(diameter * 0.86f, diameter * 0.86f, 1f);
                ApplyElementColor(inner.GetComponent<Renderer>(), elementColor, intensity * 1.18f, rotSpeed: -0.52f, pulseSpeed: 2.8f);
            }
            if (rose != null)
            {
                rose.localScale = new Vector3(diameter * 0.62f, diameter * 0.62f, 1f);
                ApplyElementColor(rose.GetComponent<Renderer>(), Color.Lerp(elementColor, Color.white, 0.35f), intensity * 1.30f, rotSpeed: 0.24f, pulseSpeed: 3.4f);
            }
        }

        public static Color ResolveExactElementColor(ResolvedElementProfile profile, MagicElement fallbackElem = MagicElement.Ignis)
        {
            if (profile != null && (profile.IsFusion || profile.IsCataclysm))
                return profile.PrimaryColor;

            MagicElement elem = profile != null && profile.BaseElement != MagicElement.None ? profile.BaseElement : fallbackElem;
            switch (elem)
            {
                case MagicElement.Aqua:   return new Color(0.05f, 0.86f, 1.00f, 1f);
                case MagicElement.Ignis:  return new Color(1.00f, 0.38f, 0.10f, 1f);
                case MagicElement.Terra:  return new Color(0.82f, 0.56f, 0.20f, 1f);
                case MagicElement.Ventus: return new Color(0.45f, 1.00f, 0.86f, 1f);
                case MagicElement.Lux:    return new Color(1.00f, 0.88f, 0.16f, 1f);
                case MagicElement.Umbra:  return new Color(0.64f, 0.20f, 1.00f, 1f);
                case MagicElement.Gravis: return new Color(0.46f, 0.24f, 1.00f, 1f);
                default:                  return profile != null ? profile.PrimaryColor : Color.white;
            }
        }

        private static GameObject CreateLayerQuad(Transform parent, string name, float scaleXY, float localOffset, Material sharedMat, bool horizontal)
        {
            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = name;
            Collider c = quad.GetComponent<Collider>();
            if (c != null) Object.Destroy(c);

            quad.transform.SetParent(parent, false);
            quad.transform.localPosition = horizontal ? new Vector3(0f, localOffset, 0f) : new Vector3(0f, 0f, localOffset);
            quad.transform.localRotation = horizontal ? Quaternion.Euler(90f, 0f, 0f) : Quaternion.identity;
            quad.transform.localScale = new Vector3(scaleXY, scaleXY, 1f);

            Renderer r = quad.GetComponent<Renderer>();
            if (r != null)
            {
                if (sharedMat != null) r.sharedMaterial = sharedMat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            return quad;
        }

        private static void SpawnDriftingRunesParticles(Transform parent, float radius, float heightSpan, Color elemCol)
        {
            GameObject psGo = new GameObject("DriftingArcaneRunes");
            psGo.SetActive(false);
            psGo.transform.SetParent(parent, false);
            psGo.transform.localPosition = Vector3.up * 0.4f;

            ParticleSystem ps = psGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = 2.0f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 3.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.65f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = Color.Lerp(elemCol, Color.white, 0.35f);
            main.gravityModifier = -0.18f;
            main.maxParticles = 48;

            var em = ps.emission;
            em.rateOverTime = 18f;

            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Circle;
            sh.radius = Mathf.Clamp(radius, 1.5f, 18f);
            sh.rotation = new Vector3(-90f, 0f, 0f);

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.orbitalY = 1.6f;
            vel.y = Mathf.Clamp(heightSpan * 0.25f, 1.8f, 6.0f);

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0f), new Keyframe(0.2f, 1f), new Keyframe(0.8f, 1f), new Keyframe(1f, 0f)));

            ParticleSystemRenderer psr = psGo.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            Color hdr = new Color(elemCol.r * 3.2f, elemCol.g * 3.2f, elemCol.b * 3.2f, 1f);
            AnimeImpactFX.ApplyParticleVisualBlock(psr, hdr, null);

            psGo.SetActive(true);
            ps.Play(true);
        }

        private static void ApplyElementColor(Renderer r, Color col, float intensity, float rotSpeed, float pulseSpeed, float alpha = 0.88f)
        {
            if (r == null) return;
            MaterialPropertyBlock mpb = SharedMpb;
            r.GetPropertyBlock(mpb);
            // Não multiplicar _BaseColor por intensity porque MagicCircleModular.shader já multiplica _BaseColor * _Intensity!
            float clampedIntensity = Mathf.Clamp(intensity, 0.35f, 3.5f);
            Color baseCol = new Color(col.r, col.g, col.b, Mathf.Clamp01(alpha));
            mpb.SetColor(BaseColorId, baseCol);
            mpb.SetFloat(IntensityId, clampedIntensity);
            mpb.SetFloat(RotationSpeedId, rotSpeed);
            mpb.SetFloat(PulseSpeedId, pulseSpeed);
            r.SetPropertyBlock(mpb);
        }
    }
}
