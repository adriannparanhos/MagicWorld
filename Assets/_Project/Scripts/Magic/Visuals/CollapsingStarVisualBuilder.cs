using MagicWorld.Core;
using MagicWorld.Magic.Audio;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Execution;
using MagicWorld.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace MagicWorld.Magic.Visuals
{
    /// <summary>
    /// Shape #5 — CollapsingStar: ESTRELA FRAGMENTADA / CASCA RACHADA ESTILO DYSON SPHERE (Ideia 4 — ZERO BOLA SÓLIDA!):
    /// - 14 placas de armadura obsidiana-dourada flutuando separadas em torno de uma estrela aprisionada, com grandes frestas luminosas.
    /// - 14 feixes volumétricos de luz (god-rays) vazando pelas rachaduras (SM_VFX_Dyson_CrackBeams + DysonCrackLightShaft.shader).
    /// - 2 anéis giroscópicos entalhados (SM_VFX_Dyson_GyroRing) tentando conter a pressão interna.
    /// - Núcleo estelar cristalino ofuscante escondido atrás das placas (SM_VFX_Dyson_InnerStar).
    /// - Ciclo dramático: Selamento (placas fecham do exterior) -> Sobrecarga instável tremendo -> RUPTURA DA CONTENÇÃO:
    ///   todas as 14 placas são arremessadas fisicamente para fora em 3D girando e dissolvem em brasas na Supernova!
    /// 100% sharedMaterial + MaterialPropertyBlock (ZERO clonagem) e ShadowCastingMode.Off.
    /// </summary>
    public static class CollapsingStarVisualBuilder
    {
        private static readonly int ArmorColorId = Shader.PropertyToID("_ArmorColor");
        private static readonly int GoldTrimColorId = Shader.PropertyToID("_GoldTrimColor");
        private static readonly int EdgeGlowColorId = Shader.PropertyToID("_EdgeGlowColor");
        private static readonly int OverloadColorId = Shader.PropertyToID("_OverloadColor");
        private static readonly int OverloadPhaseId = Shader.PropertyToID("_OverloadPhase");
        private static readonly int DissolveId = Shader.PropertyToID("_Dissolve");

        private static readonly int PrimaryColorId = Shader.PropertyToID("_PrimaryColor");
        private static readonly int SecondaryColorId = Shader.PropertyToID("_SecondaryColor");
        private static readonly int FlowSpeedId = Shader.PropertyToID("_FlowSpeed");
        private static readonly int OpacityId = Shader.PropertyToID("_Opacity");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private static Material _sharedArmorMat;
        private static Material _sharedShaftMat;
        private static Material _sharedInnerCoreMat;
        private static Material _sharedStarMoteMat;
        private static Texture2D _sharedStarMoteTex;
        private static MaterialPropertyBlock _mpb;

        private static MaterialPropertyBlock Mpb => _mpb ?? (_mpb = new MaterialPropertyBlock());

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _sharedArmorMat = null;
            _sharedShaftMat = null;
            _sharedInnerCoreMat = null;
            _sharedStarMoteMat = null;
            _sharedStarMoteTex = null;
            _mpb = null;
        }

        private static Material GetSharedArmorMaterial()
        {
            if (_sharedArmorMat != null) return _sharedArmorMat;
            Shader sh = Shader.Find("Custom/MagicWorld/DysonContainmentArmor")
                        ?? Shader.Find("Universal Render Pipeline/Lit");
            _sharedArmorMat = new Material(sh) { name = "MAT_Dyson_ContainmentArmor_Shared" };
            return _sharedArmorMat;
        }

        private static Material GetSharedShaftMaterial()
        {
            if (_sharedShaftMat != null) return _sharedShaftMat;
            Shader sh = Shader.Find("Custom/MagicWorld/DysonCrackLightShaft")
                        ?? Shader.Find("Universal Render Pipeline/Unlit");
            _sharedShaftMat = new Material(sh) { name = "MAT_Dyson_CrackLightShaft_Shared" };
            return _sharedShaftMat;
        }

        private static Material GetSharedInnerCoreMaterial()
        {
            if (_sharedInnerCoreMat != null) return _sharedInnerCoreMat;
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
            _sharedInnerCoreMat = new Material(sh) { name = "MAT_Dyson_InnerStarSeed_Shared" };
            return _sharedInnerCoreMat;
        }

        /// <summary>
        /// Material de partícula aditiva circular super suave (faíscas estelares redondas — ZERO quadrados e ZERO fitas chapadas!).
        /// </summary>
        public static Material GetSharedStarMoteMaterial()
        {
            if (_sharedStarMoteMat != null) return _sharedStarMoteMat;

            if (_sharedStarMoteTex == null)
            {
                const int sz = 64;
                Texture2D tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                };
                float half = sz * 0.5f;
                Color[] px = new Color[sz * sz];
                for (int y = 0; y < sz; y++)
                {
                    float ny = (y + 0.5f - half) / half;
                    for (int x = 0; x < sz; x++)
                    {
                        float nx = (x + 0.5f - half) / half;
                        float r = Mathf.Sqrt(nx * nx + ny * ny);
                        float core = Mathf.Pow(Mathf.Clamp01(1f - r * 1.45f), 2.4f);
                        float halo = Mathf.Pow(Mathf.Clamp01(1f - r), 2.8f) * 0.65f;
                        float a = Mathf.Clamp01(core + halo);
                        px[y * sz + x] = new Color(1f, 1f, 1f, a);
                    }
                }
                tex.SetPixels(px);
                tex.Apply(false, true);
                _sharedStarMoteTex = tex;
            }

            Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Universal Render Pipeline/Unlit");
            Material mat = new Material(sh) { name = "MAT_Dyson_StarMote_Shared" };
            mat.SetTexture("_BaseMap", _sharedStarMoteTex);
            mat.SetTexture("_MainTex", _sharedStarMoteTex);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 2f);
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)BlendMode.One);
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.renderQueue = 3020;
            _sharedStarMoteMat = mat;
            return _sharedStarMoteMat;
        }

        public struct StarPalette
        {
            public Color Primary;
            public Color Secondary;
            public Color ArmorDark;
            public Color GoldTrim;
            public Color OverloadHdr;
            public Color FlareHdr;
            public Color NebulaTint;
        }

        public struct StarParts
        {
            public Transform Root;
            public CollapsingStarDynamicAnimator Animator;
        }

        public static StarPalette ResolvePalette(ResolvedElementProfile profile, PentaSpec pentaSpec, FluxTripleSpec fluxSpec)
        {
            // Fervor (1+2+7 Aqua+Ignis+Gravis): Casca de Basalto Abissal contendo núcleo hidrotermal ciano-laranja!
            bool isHydrothermal = (profile != null && profile.Cataclysm == TripleCataclysm.Hydroflare)
                || (fluxSpec != null && fluxSpec.Key == TripleCataclysm.Hydroflare);
            if (isHydrothermal)
            {
                return new StarPalette
                {
                    Primary = new Color(0.28f, 0.94f, 1.00f),
                    Secondary = new Color(1.00f, 0.50f, 0.14f),
                    ArmorDark = new Color(0.05f, 0.10f, 0.14f),
                    GoldTrim = new Color(0.86f, 0.58f, 0.28f),
                    OverloadHdr = new Color(1.50f, 2.30f, 2.60f),
                    FlareHdr = new Color(0.55f, 1.75f, 2.30f),
                    NebulaTint = new Color(0.32f, 0.90f, 1.00f, 0.65f)
                };
            }

            // Sideralis (FLUX 2+5+7) ou Stella (FLUX 2+7): Esfera Dyson Dourada-Obsidiana contendo Sol Dourado!
            bool isGoldenSolar = fluxSpec != null && (fluxSpec.Key == TripleCataclysm.Hypernova
                || (profile != null && profile.Fusion == ElementalFusion.Stella));
            if (isGoldenSolar)
            {
                return new StarPalette
                {
                    Primary = new Color(1.00f, 0.86f, 0.34f),
                    Secondary = new Color(1.00f, 0.46f, 0.10f),
                    ArmorDark = new Color(0.09f, 0.06f, 0.05f),
                    GoldTrim = new Color(1.00f, 0.78f, 0.26f),
                    OverloadHdr = new Color(2.60f, 2.20f, 1.25f),
                    FlareHdr = new Color(2.35f, 1.72f, 0.50f),
                    NebulaTint = new Color(1.00f, 0.72f, 0.24f, 0.65f)
                };
            }

            // Collapsus (PENTA 2+5+7 Hypernova): Esfera Dyson Obsidiana-Ouro contendo Hiperestrela Azul-Branco prestes a estourar!
            Color p = pentaSpec != null ? pentaSpec.PrimaryColor : (profile != null ? profile.PrimaryColor : new Color(0.48f, 0.92f, 1.00f));
            Color s = pentaSpec != null ? pentaSpec.SecondaryColor : new Color(1.00f, 0.80f, 0.30f);
            return new StarPalette
            {
                Primary = p,
                Secondary = s,
                ArmorDark = new Color(0.05f, 0.07f, 0.13f),
                GoldTrim = new Color(0.92f, 0.74f, 0.30f),
                OverloadHdr = new Color(1.75f, 2.25f, 2.85f),
                FlareHdr = new Color(0.80f, 1.80f, 2.45f),
                NebulaTint = new Color(0.42f, 0.88f, 1.00f, 0.66f)
            };
        }

        public static StarParts BuildCollapsingStar(
            Transform parent,
            ResolvedElementProfile profile,
            PentaSpec pentaSpec,
            FluxTripleSpec fluxSpec,
            float baseRadius,
            float hoverHeight = -1f,
            bool addGroundCircle = true,
            bool compactMode = false,
            CombatantIdentity owner = null)
        {
            StarPalette pal = ResolvePalette(profile, pentaSpec, fluxSpec);
            SpellVfxLibrary lib = SpellVfxLibrary.Load();

            // starPlasmaCoreMesh -> SM_VFX_Dyson_ShellPlate
            // starCoronalLoopsMesh -> SM_VFX_Dyson_GyroRing
            // starMagneticCrownMesh -> SM_VFX_Dyson_CrackBeams
            // dysonInnerStarMesh -> SM_VFX_Dyson_InnerStar
            Mesh plateMesh = lib != null && lib.starPlasmaCoreMesh != null
                ? lib.starPlasmaCoreMesh
                : ProceduralSpellMeshCache.GetCrystalSpikeMesh();
            Mesh ringMesh = lib != null && lib.starCoronalLoopsMesh != null
                ? lib.starCoronalLoopsMesh
                : ProceduralSpellMeshCache.GetAccretionDiskMesh();
            Mesh beamsMesh = lib != null && lib.starMagneticCrownMesh != null
                ? lib.starMagneticCrownMesh
                : null;
            Mesh innerStarMesh = lib != null && lib.dysonInnerStarMesh != null
                ? lib.dysonInnerStarMesh
                : ProceduralSpellMeshCache.GetCrystalSpikeMesh();

            Material armorMat = GetSharedArmorMaterial();
            Material shaftMat = GetSharedShaftMaterial();
            Material innerMat = GetSharedInnerCoreMaterial();

            float shellRadius = compactMode
                ? Mathf.Clamp(baseRadius * 0.50f, 1.25f, 2.55f)
                : Mathf.Clamp(baseRadius * 0.48f, 3.60f, 6.20f);
            float actualHover = hoverHeight >= 0f
                ? hoverHeight
                : (compactMode ? 0f : Mathf.Clamp(baseRadius * 0.80f, 6.2f, 10.4f));

            GameObject root = new GameObject(compactMode ? "DysonStar_Compact" : "DysonStar_FracturedSphere");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.zero;

            GameObject dysonPivot = new GameObject("DysonCorePivot");
            dysonPivot.transform.SetParent(root.transform, false);
            dysonPivot.transform.localPosition = Vector3.up * actualHover;

            // Contêiner que gira lentamente as placas + feixes juntos
            GameObject shellSpinRoot = new GameObject("DysonFracturedShellRoot");
            shellSpinRoot.transform.SetParent(dysonPivot.transform, false);

            // 1) Pequena semente estelar ofuscante presa no interior (visível apenas pelas frestas!)
            GameObject innerGo = CreateMeshChild("DysonTrappedStarSeed", dysonPivot.transform, innerStarMesh,
                Vector3.zero, Quaternion.identity, Vector3.one * (shellRadius * 0.72f), innerMat);
            Renderer innerR = innerGo.GetComponent<Renderer>();
            ApplyInnerStarMpb(innerR, Color.Lerp(pal.Primary, Color.white, 0.65f) * 2.6f);

            // 2) 14 Placas de Armadura Obsidiana-Dourada flutuando separadas em esfera rachada (muito espaço negativo!)
            int plateCount = compactMode ? 10 : 14;
            CollapsingStarDynamicAnimator.DysonPlate[] plates = new CollapsingStarDynamicAnimator.DysonPlate[plateCount];
            float goldenAngle = Mathf.PI * (3f - Mathf.Sqrt(5f));
            float plateUnitScale = shellRadius * (compactMode ? 0.95f : 0.88f);

            for (int i = 0; i < plateCount; i++)
            {
                float y = 1f - (i / (float)(plateCount - 1)) * 2f;
                float rXz = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y));
                float theta = goldenAngle * i;
                Vector3 dir = new Vector3(Mathf.Cos(theta) * rXz, y, Mathf.Sin(theta) * rXz).normalized;

                // Placa fica ligeiramente afastada (1.08x) criando frestas abertas largas entre todas as placas!
                float restDist = shellRadius * (1.06f + (i % 3) * 0.05f);
                Quaternion baseRot = Quaternion.LookRotation(dir, Vector3.up) * Quaternion.Euler(0f, 0f, i * 37f);

                GameObject pGo = CreateMeshChild($"DysonShellPlate_{i}", shellSpinRoot.transform, plateMesh,
                    dir * (restDist * 2.2f), baseRot, Vector3.one * plateUnitScale, armorMat);
                Renderer pR = pGo.GetComponent<Renderer>();
                ApplyArmorMpb(pR, pal, overloadPhase: 0f, dissolve: 0f);

                plates[i] = new CollapsingStarDynamicAnimator.DysonPlate
                {
                    Transform = pGo.transform,
                    Renderer = pR,
                    RadialDir = dir,
                    RestDistance = restDist,
                    BaseRotation = baseRot,
                    BaseScale = plateUnitScale * Random.Range(0.90f, 1.12f),
                    Phase = i * 1.15f + Random.Range(0f, 2f)
                };
            }

            // 3) 14 Feixes Volumétricos de Luz (God-Rays) vazando pelas frestas entre as placas!
            Transform beamsTr = null;
            Renderer beamsR = null;
            if (beamsMesh != null)
            {
                GameObject bGo = CreateMeshChild("DysonCrackLightShafts", shellSpinRoot.transform, beamsMesh,
                    Vector3.zero, Quaternion.identity, Vector3.one * (shellRadius * 1.18f), shaftMat);
                beamsTr = bGo.transform;
                beamsR = bGo.GetComponent<Renderer>();
                ApplyShaftMpb(beamsR, pal.Primary * 1.65f, pal.Secondary * 1.35f, overloadPhase: 0f, opacity: 0.44f);
            }

            // 4) 2 Anéis Giroscópicos de Contenção entalhados tentando segurar a estrela!
            GameObject ringAGo = CreateMeshChild("DysonGyroRing_Outer", dysonPivot.transform, ringMesh,
                Vector3.zero, Quaternion.Euler(24f, 0f, -18f), Vector3.one * (shellRadius * 1.02f), armorMat);
            Renderer ringAR = ringAGo.GetComponent<Renderer>();
            ApplyArmorMpb(ringAR, pal, overloadPhase: 0.15f, dissolve: 0f);

            GameObject ringBGo = CreateMeshChild("DysonGyroRing_Inner", dysonPivot.transform, ringMesh,
                Vector3.zero, Quaternion.Euler(-34f, 52f, 24f), Vector3.one * (shellRadius * 0.92f), armorMat);
            Renderer ringBR = ringBGo.GetComponent<Renderer>();
            ApplyArmorMpb(ringBR, pal, overloadPhase: 0.15f, dissolve: 0f);

            // 5) Lente Gravitacional Transparente + Pequenas Faíscas Redondas escapando pelas frestas!
            Transform lensTr = null;
            GameObject lensGo = EnvironmentalReactionHub.SpawnLensingDistortion(
                dysonPivot.transform, dysonPivot.transform.position,
                scale: shellRadius * 2.15f,
                ringHdrColor: pal.FlareHdr * 0.85f,
                strength: compactMode ? 0.06f : 0.085f,
                swirlSpeed: 4.8f,
                duration: 0f);
            if (lensGo != null)
            {
                lensGo.transform.localPosition = Vector3.zero;
                lensTr = lensGo.transform;
            }

            ParticleSystem leakSparksPs = SpawnFissureLeakingMotes(dysonPivot.transform, pal, shellRadius, compactMode);

            // 6) Selo Rúnico no chão (PENTA domínio)
            Transform groundSealTr = null;
            if (addGroundCircle && !compactMode)
            {
                GameObject seal = LuminousAoECircleBuilder.CreateGroundMagicCircle(
                    root.transform, "DysonGroundSeal",
                    radius: Mathf.Clamp(baseRadius * 1.05f, 5.5f, 15.5f),
                    elementColor: pal.Primary,
                    out _,
                    intensity: 2.65f);
                if (seal != null)
                {
                    seal.transform.localPosition = Vector3.up * 0.08f;
                    groundSealTr = seal.transform;
                }
            }

            // 7) Luz dinâmica pulsando através das rachaduras (sem sombras)
            GameObject lightGo = new GameObject("DysonTrappedStarLight");
            lightGo.transform.SetParent(dysonPivot.transform, false);
            Light starLight = lightGo.AddComponent<Light>();
            starLight.type = LightType.Point;
            starLight.color = Color.Lerp(pal.Primary, pal.Secondary, 0.30f);
            starLight.intensity = compactMode ? 8.5f : 16.5f;
            starLight.range = compactMode ? 18f : Mathf.Clamp(baseRadius * 3.2f, 24f, 44f);
            starLight.shadows = LightShadows.None;

            CollapsingStarDynamicAnimator anim = root.AddComponent<CollapsingStarDynamicAnimator>();
            anim.Configure(
                pal, profile, owner,
                dysonPivot.transform, shellSpinRoot.transform,
                innerGo.transform, innerR,
                plates,
                beamsTr, beamsR,
                ringAGo.transform, ringAR,
                ringBGo.transform, ringBR,
                lensTr, groundSealTr,
                starLight, leakSparksPs,
                shellRadius, baseRadius, compactMode);

            return new StarParts { Root = root.transform, Animator = anim };
        }

        public static void ApplyArmorMpb(Renderer r, StarPalette pal, float overloadPhase, float dissolve)
        {
            if (r == null) return;
            MaterialPropertyBlock b = Mpb;
            b.Clear();
            b.SetColor(ArmorColorId, pal.ArmorDark);
            b.SetColor(GoldTrimColorId, pal.GoldTrim);
            b.SetColor(EdgeGlowColorId, pal.Primary * 1.65f);
            b.SetColor(OverloadColorId, pal.OverloadHdr);
            b.SetFloat(OverloadPhaseId, Mathf.Clamp01(overloadPhase));
            b.SetFloat(DissolveId, Mathf.Clamp01(dissolve));
            r.SetPropertyBlock(b);
        }

        public static void ApplyShaftMpb(Renderer r, Color primaryHdr, Color secondaryHdr, float overloadPhase, float opacity)
        {
            if (r == null) return;
            MaterialPropertyBlock b = Mpb;
            b.Clear();
            b.SetColor(PrimaryColorId, primaryHdr);
            b.SetColor(SecondaryColorId, secondaryHdr);
            b.SetFloat(FlowSpeedId, 2.8f);
            b.SetFloat(OverloadPhaseId, Mathf.Clamp01(overloadPhase));
            b.SetFloat(OpacityId, Mathf.Clamp01(opacity));
            r.SetPropertyBlock(b);
        }

        public static void ApplyInnerStarMpb(Renderer r, Color hdrCol)
        {
            if (r == null) return;
            MaterialPropertyBlock b = Mpb;
            b.Clear();
            b.SetColor(BaseColorId, hdrCol);
            r.SetPropertyBlock(b);
        }

        private static GameObject CreateMeshChild(string name, Transform parent, Mesh mesh, Vector3 pos, Quaternion rot, Vector3 scale, Material mat)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        private static ParticleSystem SpawnFissureLeakingMotes(Transform parent, StarPalette pal, float shellRadius, bool compact)
        {
            // Pequenas partículas estelares redondas vazando pelas rachaduras da Dyson Sphere (ZERO fitas chapadas!)
            GameObject go = new GameObject("DysonFissureLeakingMotes");
            go.SetActive(false);
            go.transform.SetParent(parent, false);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = 2.0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.15f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(compact ? 1.8f : 3.2f, compact ? 4.8f : 8.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(compact ? 0.08f : 0.12f, compact ? 0.22f : 0.34f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                Color.Lerp(pal.Primary, Color.white, 0.38f),
                pal.Secondary);
            main.maxParticles = compact ? 110 : 220;

            var em = ps.emission;
            em.rateOverTime = compact ? 62f : 125f;

            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = shellRadius * 0.92f;
            sh.radiusThickness = 0.22f;

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.85f;
            noise.frequency = 0.95f;

            var sz = ps.sizeOverLifetime;
            sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.2f), new Keyframe(0.25f, 1.0f), new Keyframe(1f, 0.02f)));

            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.95f, 0.20f), new GradientAlphaKey(0f, 1f) });
            colLife.color = g;

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = GetSharedStarMoteMaterial();
                psr.renderMode = ParticleSystemRenderMode.Billboard;
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }

            go.SetActive(true);
            ps.Play(true);
            return ps;
        }
    }

    /// <summary>
    /// Controlador dramático da Esfera Dyson Rachada:
    /// - Selamento (0..0.58s): placas voam de fora para dentro travando a estrela; feixes de luz estouram pelas frestas!
    /// - Sustentação: placas respiram e tremem sob pressão crescente enquanto god-rays varrem a arena e arcos saltam entre placas.
    /// - Ruptura da Contenção -> Supernova (1.45s): placas tremem violentamente + frestas alargam (0..0.56), então
    ///   EXPLODEM FISICAMENTE EM 3D girando no ar com gravidade e dissolvem em brasas incandescentes!
    /// </summary>
    public sealed class CollapsingStarDynamicAnimator : MonoBehaviour
    {
        public const float DefaultSupernovaCollapseDuration = 1.45f;

        public struct DysonPlate
        {
            public Transform Transform;
            public Renderer Renderer;
            public Vector3 RadialDir;
            public float RestDistance;
            public Quaternion BaseRotation;
            public float BaseScale;
            public float Phase;
            // Física de estilhaçamento na ruptura!
            public Vector3 BlastVelocity;
            public Vector3 BlastAngVel;
        }

        private CollapsingStarVisualBuilder.StarPalette _pal;
        private ResolvedElementProfile _profile;
        private CombatantIdentity _owner;

        private Transform _dysonPivot;
        private Transform _shellSpinRoot;
        private Transform _innerStarTr;
        private Renderer _innerStarR;
        private DysonPlate[] _plates;
        private Transform _beamsTr;
        private Renderer _beamsR;
        private Transform _ringATr;
        private Renderer _ringAR;
        private Transform _ringBTr;
        private Renderer _ringBR;
        private Transform _lensTr;
        private Transform _groundSealTr;
        private Light _starLight;
        private ParticleSystem _leakSparksPs;

        private float _shellRadius;
        private float _baseRadius;
        private bool _compact;

        private float _age;
        private bool _lockFlashSpawned;
        private float _crackArcTimer;
        private float _grassTimer;

        private bool _dissipating;
        private float _dissElapsed;
        private float _dissDuration = DefaultSupernovaCollapseDuration;
        private bool _preBreachFlashDone;
        private bool _breachDetonated;

        public void Configure(
            CollapsingStarVisualBuilder.StarPalette pal,
            ResolvedElementProfile profile,
            CombatantIdentity owner,
            Transform dysonPivot, Transform shellSpinRoot,
            Transform innerStarTr, Renderer innerStarR,
            DysonPlate[] plates,
            Transform beamsTr, Renderer beamsR,
            Transform ringATr, Renderer ringAR,
            Transform ringBTr, Renderer ringBR,
            Transform lensTr, Transform groundSealTr,
            Light starLight, ParticleSystem leakSparksPs,
            float shellRadius, float baseRadius, bool compact)
        {
            _pal = pal;
            _profile = profile;
            _owner = owner;
            _dysonPivot = dysonPivot;
            _shellSpinRoot = shellSpinRoot;
            _innerStarTr = innerStarTr;
            _innerStarR = innerStarR;
            _plates = plates;
            _beamsTr = beamsTr;
            _beamsR = beamsR;
            _ringATr = ringATr;
            _ringAR = ringAR;
            _ringBTr = ringBTr;
            _ringBR = ringBR;
            _lensTr = lensTr;
            _groundSealTr = groundSealTr;
            _starLight = starLight;
            _leakSparksPs = leakSparksPs;
            _shellRadius = shellRadius;
            _baseRadius = baseRadius;
            _compact = compact;
            _crackArcTimer = 0.65f;

            if (_beamsTr != null) _beamsTr.localScale = Vector3.zero;
            if (_ringATr != null) _ringATr.localScale = Vector3.zero;
            if (_ringBTr != null) _ringBTr.localScale = Vector3.zero;
        }

        public void BeginDissipation(float duration = DefaultSupernovaCollapseDuration)
        {
            if (_dissipating) return;
            _dissipating = true;
            _dissElapsed = 0f;
            _dissDuration = Mathf.Max(0.95f, duration);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _age += dt;

            if (_dissipating)
            {
                UpdateContainmentBreach(dt);
                return;
            }

            // 1) Selamento de Entrada (0..0.58s): placas voam de fora para dentro aprisionando a estrela!
            const float lockDur = 0.58f;
            float lockT = Mathf.Clamp01(_age / lockDur);
            float lockEase = 1f - Mathf.Pow(1f - lockT, 3.2f);

            // Pressão interna cresce gradualmente durante a sustentação (0 -> 0.40) fazendo as placas tremerem cada vez mais!
            float sustainPressure = Mathf.Clamp01((_age - lockDur) / 5.5f) * 0.42f;

            if (_shellSpinRoot != null)
                _shellSpinRoot.Rotate(7f * dt, 22f * dt, 5f * dt, Space.Self);

            if (_innerStarTr != null)
            {
                float seedPulse = (0.72f + 0.10f * Mathf.Sin(_age * 9.5f)) * Mathf.Lerp(0.15f, 1.0f, lockEase);
                _innerStarTr.localScale = Vector3.one * (_shellRadius * seedPulse);
                _innerStarTr.Rotate(45f * dt, -68f * dt, 30f * dt, Space.Self);
            }

            // Anéis giroscópicos travam e giram em sentidos opostos
            float ringScale = Mathf.Lerp(1.65f, 1.0f, lockEase) * Mathf.Clamp01(lockT * 2.2f);
            if (_ringATr != null)
            {
                _ringATr.localScale = Vector3.one * (_shellRadius * 1.02f * ringScale);
                _ringATr.Rotate(16f * dt, 54f * dt, -12f * dt, Space.Self);
            }
            if (_ringBTr != null)
            {
                _ringBTr.localScale = Vector3.one * (_shellRadius * 0.92f * ringScale);
                _ringBTr.Rotate(-22f * dt, -66f * dt, 18f * dt, Space.Self);
            }

            // Feixes volumétricos de luz estouram pelas frestas assim que a casca trava!
            if (_beamsTr != null)
            {
                float beamOpen = Mathf.Clamp01((_age - 0.18f) / 0.35f);
                float beamPulse = 1.0f + 0.12f * Mathf.Sin(_age * 6.5f) + sustainPressure * 0.35f;
                _beamsTr.localScale = Vector3.one * (_shellRadius * 1.18f * beamOpen * beamPulse);
            }

            if (!_lockFlashSpawned && _age >= 0.38f && _dysonPivot != null)
            {
                _lockFlashSpawned = true;
                AnimeImpactFX.SpawnFlightMachRing(_dysonPivot.position, Vector3.up, _pal.FlareHdr, _shellRadius * 1.95f);
            }

            // Atualiza as 14 placas flutuando com respiração e tremor crescente!
            if (_plates != null)
            {
                for (int i = 0; i < _plates.Length; i++)
                {
                    DysonPlate pl = _plates[i];
                    if (pl.Transform == null) continue;

                    float hoverWave = Mathf.Sin(_age * 3.4f + pl.Phase) * (_shellRadius * 0.065f);
                    float pressurePush = sustainPressure * (_shellRadius * 0.16f);
                    float dist = Mathf.Lerp(pl.RestDistance * 2.25f, pl.RestDistance + hoverWave + pressurePush, lockEase);

                    Vector3 tremble = Vector3.zero;
                    if (sustainPressure > 0.05f)
                    {
                        float amp = sustainPressure * _shellRadius * 0.045f;
                        tremble = new Vector3(
                            Mathf.Sin(_age * 52f + pl.Phase),
                            Mathf.Cos(_age * 61f + pl.Phase * 1.3f),
                            Mathf.Sin(_age * 47f - pl.Phase)) * amp;
                    }

                    pl.Transform.localPosition = pl.RadialDir * dist + tremble;
                    pl.Transform.localScale = Vector3.one * (pl.BaseScale * Mathf.Clamp01(lockT * 2.4f));

                    if (sustainPressure > 0.02f)
                        CollapsingStarVisualBuilder.ApplyArmorMpb(pl.Renderer, _pal, overloadPhase: sustainPressure, dissolve: 0f);
                }
            }

            if (_groundSealTr != null)
                _groundSealTr.Rotate(0f, 24f * dt, 0f, Space.Self);

            if (_starLight != null)
            {
                float targetInt = _compact ? 8.5f : 16.5f;
                _starLight.intensity = targetInt * lockEase * (0.90f + 0.16f * Mathf.Sin(_age * 7.0f));
            }

            if (!_compact)
            {
                _grassTimer -= dt;
                if (_grassTimer <= 0f)
                {
                    _grassTimer = 0.25f;
                    EnvironmentalReactionHub.RegisterField(transform.position, Mathf.Max(6f, _baseRadius * 1.25f), forceSign: -1.35f, tintType: 1, duration: 0.45f);
                }

                // Arcos elétricos/solares escapando entre placas vizinhas!
                _crackArcTimer -= dt;
                if (_crackArcTimer <= 0f && _plates != null && _plates.Length > 3)
                {
                    _crackArcTimer = Random.Range(0.38f, 0.72f);
                    int a = Random.Range(0, _plates.Length);
                    int b = (a + Random.Range(1, 4)) % _plates.Length;
                    if (_plates[a].Transform != null && _plates[b].Transform != null)
                    {
                        PentaVisualExtensions.SpawnBranchingLightningBolt(
                            _plates[a].Transform.position, _plates[b].Transform.position,
                            _pal.Primary, _pal.Secondary,
                            width: 0.08f, duration: 0.18f, subForks: 1);
                    }
                }
            }
        }

        private void UpdateContainmentBreach(float dt)
        {
            _dissElapsed += dt;
            float u = Mathf.Clamp01(_dissElapsed / _dissDuration);
            const float breachAt = 0.54f;

            if (u < breachAt)
            {
                // FASE A: SOBRECARGA CRÍTICA — placas tremem violentamente sendo empurradas para fora, feixes de luz cegantes!
                float c = Mathf.Clamp01(u / breachAt);
                float cEase = c * c;
                float overload = Mathf.Lerp(0.42f, 1.0f, c);

                if (_shellSpinRoot != null)
                    _shellSpinRoot.Rotate(24f * (1f + c * 3f) * dt, 65f * (1f + c * 4f) * dt, 15f * dt, Space.Self);

                if (_innerStarTr != null)
                {
                    float coreExpand = Mathf.Lerp(0.75f, 1.25f, cEase);
                    _innerStarTr.localScale = Vector3.one * (_shellRadius * coreExpand);
                    CollapsingStarVisualBuilder.ApplyInnerStarMpb(_innerStarR, Color.Lerp(_pal.Primary, Color.white, 0.7f + c * 0.3f) * (2.6f + c * 3.0f));
                }

                // Anéis giroscópicos giram freneticamente tentando segurar a ruptura!
                if (_ringATr != null)
                {
                    _ringATr.Rotate(45f * (1f + cEase * 7f) * dt, 140f * (1f + cEase * 8f) * dt, -35f * dt, Space.Self);
                    CollapsingStarVisualBuilder.ApplyArmorMpb(_ringAR, _pal, overloadPhase: overload, dissolve: 0f);
                }
                if (_ringBTr != null)
                {
                    _ringBTr.Rotate(-55f * (1f + cEase * 7f) * dt, -165f * (1f + cEase * 8f) * dt, 48f * dt, Space.Self);
                    CollapsingStarVisualBuilder.ApplyArmorMpb(_ringBR, _pal, overloadPhase: overload, dissolve: 0f);
                }

                // Feixes de luz rasgam muito mais longos e brilhantes pelas rachaduras alargadas!
                if (_beamsTr != null && _beamsR != null)
                {
                    float beamGrow = Mathf.Lerp(1.22f, 2.05f, cEase);
                    _beamsTr.localScale = Vector3.one * (_shellRadius * beamGrow);
                    CollapsingStarVisualBuilder.ApplyShaftMpb(_beamsR, _pal.Primary * (1.8f + c * 1.8f), _pal.Secondary * (1.6f + c * 1.4f), overloadPhase: overload, opacity: 0.48f + c * 0.42f);
                }

                if (_plates != null)
                {
                    for (int i = 0; i < _plates.Length; i++)
                    {
                        DysonPlate pl = _plates[i];
                        if (pl.Transform == null) continue;
                        float dist = pl.RestDistance * Mathf.Lerp(1.12f, 1.44f, cEase);
                        float amp = _shellRadius * (0.04f + cEase * 0.14f);
                        Vector3 shake = new Vector3(
                            Mathf.Sin(_dissElapsed * 95f + pl.Phase),
                            Mathf.Cos(_dissElapsed * 108f + pl.Phase * 1.4f),
                            Mathf.Sin(_dissElapsed * 88f - pl.Phase)) * amp;
                        pl.Transform.localPosition = pl.RadialDir * dist + shake;
                        CollapsingStarVisualBuilder.ApplyArmorMpb(pl.Renderer, _pal, overloadPhase: overload, dissolve: 0f);
                    }
                }

                if (_starLight != null)
                    _starLight.intensity = (_compact ? 14f : 28f) * (1f + cEase * 1.3f);

                if (!_preBreachFlashDone && c >= 0.78f && _dysonPivot != null)
                {
                    _preBreachFlashDone = true;
                    AnimeImpactFX.SpawnFlightMachRing(_dysonPivot.position, Vector3.up, Color.white * 3.0f, _shellRadius * 1.55f);
                }
            }
            else
            {
                // FASE B & C: RUPTURA TOTAL — AS 14 PLACAS SÃO ARREMESSADAS EM 3D + DISSOLVEM EM BRASAS NA SUPERNOVA!
                if (!_breachDetonated)
                {
                    _breachDetonated = true;
                    DetonateDysonBreach();
                }

                float post = Mathf.Clamp01((u - breachAt) / (1f - breachAt));
                float fade = 1f - post * post;
                float dissolveT = Mathf.Clamp01((post - 0.18f) / 0.80f);

                if (_innerStarTr != null) _innerStarTr.localScale = Vector3.zero;
                if (_lensTr != null) _lensTr.localScale = Vector3.zero;
                if (_groundSealTr != null) _groundSealTr.localScale = Vector3.one * Mathf.Max(0.01f, fade);

                // Feixes de luz expandem num clarão final e se apagam
                if (_beamsTr != null && _beamsR != null)
                {
                    _beamsTr.localScale = Vector3.one * (_shellRadius * Mathf.Lerp(2.1f, 4.2f, post));
                    CollapsingStarVisualBuilder.ApplyShaftMpb(_beamsR, Color.white * (2.6f * fade), _pal.Primary * (2.2f * fade), overloadPhase: 1f, opacity: fade * 0.85f);
                }

                // Anéis giroscópicos estouram para fora e dissolvem em brasas!
                if (_ringATr != null)
                {
                    _ringATr.localScale = Vector3.one * (_shellRadius * Mathf.Lerp(1.05f, 2.35f, post));
                    _ringATr.Rotate(0f, 220f * dt, 90f * dt, Space.Self);
                    CollapsingStarVisualBuilder.ApplyArmorMpb(_ringAR, _pal, overloadPhase: 1f, dissolve: dissolveT);
                }
                if (_ringBTr != null)
                {
                    _ringBTr.localScale = Vector3.one * (_shellRadius * Mathf.Lerp(0.95f, 2.15f, post));
                    _ringBTr.Rotate(110f * dt, -240f * dt, 0f, Space.Self);
                    CollapsingStarVisualBuilder.ApplyArmorMpb(_ringBR, _pal, overloadPhase: 1f, dissolve: dissolveT);
                }

                // Física real de arremesso nas 14 placas de armadura estilhaçadas (voam girando + gravidade + dissolvem em brasas!)
                if (_plates != null)
                {
                    for (int i = 0; i < _plates.Length; i++)
                    {
                        DysonPlate pl = _plates[i];
                        if (pl.Transform == null) continue;
                        pl.BlastVelocity += Vector3.down * (14.5f * dt);
                        pl.Transform.position += pl.BlastVelocity * dt;
                        pl.Transform.Rotate(pl.BlastAngVel * dt, Space.Self);
                        CollapsingStarVisualBuilder.ApplyArmorMpb(pl.Renderer, _pal, overloadPhase: 1f, dissolve: dissolveT);
                        _plates[i] = pl;
                    }
                }

                if (_starLight != null)
                    _starLight.intensity = (_compact ? 22f : 46f) * fade;
            }
        }

        private void DetonateDysonBreach()
        {
            if (_leakSparksPs != null)
                _leakSparksPs.Stop(true, ParticleSystemStopBehavior.StopEmitting);

            Vector3 center = _dysonPivot != null ? _dysonPivot.position : transform.position;
            float blastScale = _compact ? 0.65f : 1.0f;

            // Desvincula todas as 14 placas da rotação pai e dispara velocidade radial explosiva + giro caótico!
            if (_plates != null)
            {
                for (int i = 0; i < _plates.Length; i++)
                {
                    DysonPlate pl = _plates[i];
                    if (pl.Transform == null) continue;
                    Vector3 worldDir = (pl.Transform.position - center).sqrMagnitude > 0.01f
                        ? (pl.Transform.position - center).normalized
                        : Random.onUnitSphere;
                    pl.Transform.SetParent(_dysonPivot, true);
                    pl.BlastVelocity = worldDir * Random.Range(16f * blastScale, 32f * blastScale) + Vector3.up * Random.Range(2f, 7f);
                    pl.BlastAngVel = new Vector3(Random.Range(-360f, 360f), Random.Range(-360f, 360f), Random.Range(-360f, 360f));
                    _plates[i] = pl;
                }
            }

            if (!_compact)
                AnimeImpactFX.TriggerAnimeImpactFrame(3, 0.85f);

            SpellAudioLibrary.PlayImpact(_profile, center);

            // 3 Ondas de Choque Astronômicas em planos inclinados (ZERO bola sólida!)
            AnimeImpactFX.SpawnFlightMachRing(center, Vector3.up, Color.white * 3.4f, _shellRadius * 3.2f * blastScale);
            AnimeImpactFX.SpawnFlightMachRing(center, (Vector3.up + Vector3.right * 0.45f).normalized, _pal.FlareHdr * 1.4f, _shellRadius * 2.7f * blastScale);
            AnimeImpactFX.SpawnFlightMachRing(center, (Vector3.up - Vector3.forward * 0.45f).normalized, _pal.Secondary * 2.6f, _shellRadius * 2.3f * blastScale);

            if (!_compact)
            {
                Vector3 groundPt = transform.position;
                ModularSpellExecutor.CarveVoxelsAuthoritative(groundPt, Mathf.Clamp(_baseRadius * 0.48f, 2.4f, 4.8f), 0.35f, _owner);
                EnvironmentalReactionHub.RegisterField(groundPt, Mathf.Max(8f, _baseRadius * 1.85f), forceSign: 2.5f, tintType: 1, duration: 0.75f);
            }

            // 1) 160 faíscas estelares redondas brilhantes explodindo da ruptura!
            GameObject burstGo = new GameObject("DysonSupernovaStarMotes");
            burstGo.SetActive(false);
            burstGo.transform.position = center;
            ParticleSystem rps = burstGo.AddComponent<ParticleSystem>();
            var rm = rps.main;
            rm.playOnAwake = false;
            rm.loop = false;
            rm.duration = 0.35f;
            rm.simulationSpace = ParticleSystemSimulationSpace.World;
            rm.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 1.45f);
            rm.startSpeed = new ParticleSystem.MinMaxCurve(14f * blastScale, 36f * blastScale);
            rm.startSize = new ParticleSystem.MinMaxCurve(0.14f * blastScale, 0.42f * blastScale);
            rm.startColor = new ParticleSystem.MinMaxGradient(Color.Lerp(_pal.Primary, Color.white, 0.5f), _pal.Secondary);
            rm.maxParticles = 170;
            var rem = rps.emission;
            rem.rateOverTime = 0f;
            rem.SetBursts(new[] { new ParticleSystem.Burst(0f, _compact ? (short)75 : (short)155) });
            var rsh = rps.shape;
            rsh.shapeType = ParticleSystemShapeType.Sphere;
            rsh.radius = _shellRadius * 0.45f;
            var rsz = rps.sizeOverLifetime;
            rsz.enabled = true;
            rsz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 1.0f), new Keyframe(0.75f, 0.7f), new Keyframe(1f, 0.02f)));
            var rpsr = burstGo.GetComponent<ParticleSystemRenderer>();
            if (rpsr != null)
            {
                rpsr.sharedMaterial = CollapsingStarVisualBuilder.GetSharedStarMoteMaterial();
                rpsr.renderMode = ParticleSystemRenderMode.Billboard;
                rpsr.shadowCastingMode = ShadowCastingMode.Off;
                rpsr.receiveShadows = false;
            }
            burstGo.SetActive(true);
            rps.Play(true);
            Destroy(burstGo, 2.0f);

            // 2) Nuvem Nebular Translúcida expandindo no céu
            GameObject nebGo = new GameObject("DysonSupernovaNebula");
            nebGo.SetActive(false);
            nebGo.transform.position = center;
            ParticleSystem nps = nebGo.AddComponent<ParticleSystem>();
            var nm = nps.main;
            nm.playOnAwake = false;
            nm.loop = false;
            nm.duration = 0.45f;
            nm.simulationSpace = ParticleSystemSimulationSpace.World;
            nm.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 2.2f);
            nm.startSpeed = new ParticleSystem.MinMaxCurve(6.5f * blastScale, 16.0f * blastScale);
            nm.startSize = new ParticleSystem.MinMaxCurve(2.2f * blastScale, 5.2f * blastScale);
            nm.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            nm.startColor = new ParticleSystem.MinMaxGradient(
                _pal.NebulaTint,
                new Color(_pal.Secondary.r, _pal.Secondary.g, _pal.Secondary.b, 0.45f));
            nm.maxParticles = 36;
            var nem = nps.emission;
            nem.rateOverTime = 0f;
            nem.SetBursts(new[] { new ParticleSystem.Burst(0f, _compact ? (short)14 : (short)28) });
            var nsh = nps.shape;
            nsh.shapeType = ParticleSystemShapeType.Sphere;
            nsh.radius = _shellRadius * 0.5f;
            var ncl = nps.colorOverLifetime;
            ncl.enabled = true;
            Gradient ng = new Gradient();
            ng.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.85f, 0.18f), new GradientAlphaKey(0f, 1f) });
            ncl.color = ng;
            var npsr = nebGo.GetComponent<ParticleSystemRenderer>();
            if (npsr != null)
            {
                npsr.sharedMaterial = SpellElementFlyweight.GetSharedSmokeMaterial();
                npsr.shadowCastingMode = ShadowCastingMode.Off;
                npsr.receiveShadows = false;
            }
            nebGo.SetActive(true);
            nps.Play(true);
            Destroy(nebGo, 2.8f);

            // 3) 6 Raios finos de energia escapando da ruptura!
            int arcs = _compact ? 3 : 6;
            for (int i = 0; i < arcs; i++)
            {
                Vector3 dir = Random.onUnitSphere;
                Vector3 endPt = center + dir * (_shellRadius * Random.Range(2.4f, 4.0f));
                PentaVisualExtensions.SpawnBranchingLightningBolt(
                    center, endPt, _pal.Primary, _pal.Secondary,
                    width: _compact ? 0.09f : 0.15f, duration: 0.26f, subForks: 2);
            }
        }
    }
}
