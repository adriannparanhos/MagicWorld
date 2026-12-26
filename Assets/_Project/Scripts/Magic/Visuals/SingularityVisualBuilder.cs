using System.Collections.Generic;
using MagicWorld.Magic.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace MagicWorld.Magic.Visuals
{
    /// <summary>
    /// Construtor AAA de Buraco Negro estilo Gargantua (Interstellar) em 360° reais:
    /// - Shader volumétrico com curvatura gravitacional real de Schwarzschild (Custom/MagicWorld/GargantuaBlackHole):
    ///   faixa equatorial fibrosa cortando na frente da sombra negra + arcos superior/inferior curvados pela gravidade
    ///   + anel de fótons ultrafino + distorção gravitacional real do cenário (_CameraOpaqueTexture + _CameraDepthTexture).
    /// - SEM pulsares verticais, SEM bola sólida opaca e SEM billboard plano!
    /// - Paleta, partículas e formas 3D adaptadas dinamicamente ao elemento principal da magia
    ///   (Perditio = fogo/brasas, Ultima = lanças/estilhaços de luz, Profundum = correntes de água,
    ///    Vacuitas = fitas de vento, Nihil/Gravis = névoa abissal e rochas espaguetificadas).
    /// - Sucção REAL de árvores, ruínas, pilares, rochas e blocos do terreno via SingularityWorldConsumer!
    /// - Aparição (0.85s: distorção espacial -> rasgo de luz -> horizonte abrindo + disco acendendo)
    ///   e Saída (1.05s: disco engolido para o centro -> ponto branco singular -> onda de choque gravitacional
    ///   que arremessa árvores/estruturas/torrões para fora!).
    /// 100% sharedMaterial + MaterialPropertyBlock (ZERO clonagem) e ShadowCastingMode.Off.
    /// </summary>
    public static class SingularityVisualBuilder
    {
        private static readonly int HotColorId = Shader.PropertyToID("_HotColor");
        private static readonly int MidColorId = Shader.PropertyToID("_MidColor");
        private static readonly int OuterColorId = Shader.PropertyToID("_OuterColor");
        private static readonly int DiskParamsId = Shader.PropertyToID("_DiskParams");
        private static readonly int LifecycleParamsId = Shader.PropertyToID("_LifecycleParams");
        private static readonly int InnerHotColorId = Shader.PropertyToID("_InnerHotColor");
        private static readonly int OuterDarkColorId = Shader.PropertyToID("_OuterDarkColor");
        private static readonly int FlowParamsId = Shader.PropertyToID("_FlowParams");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
        private static readonly int RotationSpeedId = Shader.PropertyToID("_RotationSpeed");
        private static readonly int PulseSpeedId = Shader.PropertyToID("_PulseSpeed");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");

        private static Material _sharedGargantuaMat;
        private static Material _sharedOuterDiskMat;
        private static Material _sharedRuneOuterMat;
        private static Material _sharedRuneInnerMat;
        private static Material _sharedRockMat;
        private static Material _sharedCrystalMat;
        private static MaterialPropertyBlock _mpb;
        private static readonly List<Transform> ActiveSingularities = new List<Transform>(8);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _sharedGargantuaMat = null;
            _sharedOuterDiskMat = null;
            _sharedRuneOuterMat = null;
            _sharedRuneInnerMat = null;
            _sharedRockMat = null;
            _sharedCrystalMat = null;
            _mpb = null;
            ActiveSingularities.Clear();
        }

        public static Material GetSharedOuterDiskMaterial()
        {
            if (_sharedOuterDiskMat == null)
            {
                Shader sh = Shader.Find("Custom/MagicWorld/StylizedSingularityDisk")
                    ?? Shader.Find("Custom/MagicWorld/VortexScroll")
                    ?? Shader.Find("Universal Render Pipeline/Unlit");
                _sharedOuterDiskMat = new Material(sh) { name = "MAT_GargantuaOuterDisk_Shared", enableInstancing = true };
            }
            return _sharedOuterDiskMat;
        }

        private static Material GetSharedRuneMaterial(bool outerRunes)
        {
            if (outerRunes && _sharedRuneOuterMat != null) return _sharedRuneOuterMat;
            if (!outerRunes && _sharedRuneInnerMat != null) return _sharedRuneInnerMat;

            Shader sh = Shader.Find("MagicWorld/VFX/MagicCircleModular") ?? Shader.Find("Universal Render Pipeline/Unlit");
            Material mat = new Material(sh)
            {
                name = outerRunes ? "MAT_SingularityRunes_Outer_Shared" : "MAT_SingularityRunes_Inner_Shared",
                enableInstancing = true,
                renderQueue = 3030 // Transparent+30: sempre visível acima do Gargantua (+20) e dos anéis de Saturno (+25)!
            };

            Texture2D tex = outerRunes
                ? (Resources.Load<Texture2D>("VFX/T_Circle_OuterRunes_HD") ?? Resources.Load<Texture2D>("VFX/T_Circle_OuterRunes"))
                : (Resources.Load<Texture2D>("VFX/T_Circle_InnerStar_HD") ?? Resources.Load<Texture2D>("VFX/T_Circle_InnerStar"));
            if (tex != null) mat.SetTexture(MainTexId, tex);

            if (outerRunes) _sharedRuneOuterMat = mat;
            else _sharedRuneInnerMat = mat;
            return mat;
        }

        public static void RegisterActiveSingularity(Transform tr)
        {
            if (tr != null && !ActiveSingularities.Contains(tr))
                ActiveSingularities.Add(tr);
        }

        public static void UnregisterActiveSingularity(Transform tr)
        {
            if (tr != null) ActiveSingularities.Remove(tr);
        }

        public static bool IsNearActiveSingularity(Vector3 worldPos, float maxDist = 16f)
        {
            float rSq = maxDist * maxDist;
            for (int i = ActiveSingularities.Count - 1; i >= 0; i--)
            {
                Transform t = ActiveSingularities[i];
                if (t == null)
                {
                    ActiveSingularities.RemoveAt(i);
                    continue;
                }
                Vector3 d = t.position - worldPos;
                d.y *= 0.45f;
                if (d.sqrMagnitude <= rSq) return true;
            }
            return false;
        }

        public static Material GetSharedGargantuaMaterial()
        {
            if (_sharedGargantuaMat == null)
            {
                Shader sh = Shader.Find("Custom/MagicWorld/GargantuaBlackHole")
                    ?? Shader.Find("Custom/MagicWorld/SingularityCore")
                    ?? Shader.Find("Universal Render Pipeline/Unlit");
                _sharedGargantuaMat = new Material(sh) { name = "MAT_GargantuaBlackHole_Shared", enableInstancing = true };
            }
            return _sharedGargantuaMat;
        }

        private static Material GetSharedRockMaterial()
        {
            if (_sharedRockMat == null)
            {
                Shader sh = Shader.Find("Custom/MagicWorld/StylizedSolidSpell") ?? Shader.Find("Universal Render Pipeline/Lit");
                _sharedRockMat = new Material(sh) { name = "MAT_SingularityDebrisRock_Shared", enableInstancing = true };
            }
            return _sharedRockMat;
        }

        private static Material GetSharedCrystalMaterial()
        {
            if (_sharedCrystalMat == null)
            {
                Shader sh = Shader.Find("Custom/MagicWorld/StylizedCrystalSpell") ?? Shader.Find("Universal Render Pipeline/Unlit");
                _sharedCrystalMat = new Material(sh) { name = "MAT_SingularityElementalShard_Shared", enableInstancing = true };
            }
            return _sharedCrystalMat;
        }

        public struct ElementMask
        {
            public bool HasFire;
            public bool HasWind;
            public bool HasWater;
            public bool HasLight;
            public bool HasEarth;
            public bool HasUmbra;
            public bool HasGravis;
        }

        public sealed class SingularityParts
        {
            public Transform TiltPivot;
            public Transform Core;
            public Transform AccretionDisk;
            public Transform LensedHalo;
            public Transform PolarJets;
            public Transform PhotonCage;
            public Transform GravityLens;
            public SingularityDynamicAnimator DynamicAnimator;
        }

        /// <summary>
        /// Constrói um Buraco Negro Gargantua volumétrico 360° real.
        /// compactMode = true para CADO falling moon ou FLUX GuidedCelestialOrb (sem arrancar árvores nem círculo no solo).
        /// </summary>
        public static SingularityParts BuildSingularity(
            Transform parent,
            ResolvedElementProfile profile,
            PentaSpec spec,
            float baseRadius,
            float hoverHeight = 3.2f,
            bool addGroundCircle = true,
            bool compactMode = false)
        {
            ElementMask mask = AnalyzeComposition(profile, spec);
            ResolveGargantuaPalette(profile, spec, mask,
                out Color hotColor, out Color midColor, out Color outerColor, out Color lightColor);

            SpellVfxLibrary lib = SpellVfxLibrary.Load();
            Mesh sphereMesh = lib != null && lib.singularityCoreMesh != null ? lib.singularityCoreMesh : null;
            Mesh outerDiskMesh = lib != null && lib.singularityAccretionDiskMesh != null
                ? lib.singularityAccretionDiskMesh
                : ProceduralSpellMeshCache.GetAccretionDiskMesh();
            Material gargantuaMat = GetSharedGargantuaMaterial();
            Material outerDiskMat = GetSharedOuterDiskMaterial();

            // ESCALA COLOSSAL 3x em TODAS as magias Singularity (PENTA, CADO, FLUX e Cataclismos)!
            float boundingRadius = compactMode
                ? Mathf.Clamp(baseRadius * 3.15f, 7.2f, 24.0f)
                : Mathf.Clamp(baseRadius * 2.35f, 13.8f, 22.5f);
            float approxHorizonRadius = boundingRadius * 0.24f;

            GameObject pivotGo = new GameObject("Gargantua_CenterPivot");
            pivotGo.transform.SetParent(parent, false);
            pivotGo.transform.localPosition = new Vector3(0f, hoverHeight, 0f);

            // Inclinação suave (16°, 0, -8°) para exibir o disco gigantesco + arcos dobrados superior/inferior!
            GameObject tiltGo = new GameObject("Gargantua_TiltAxis");
            tiltGo.transform.SetParent(pivotGo.transform, false);
            tiltGo.transform.localRotation = Quaternion.Euler(16f, 0f, -8f);

            // 1) Esfera delimitadora única com Raymarching Gargantua 360° + Esfera de Distorção na cor do elemento
            float meshScale = sphereMesh != null ? boundingRadius : boundingRadius * 2f;
            GameObject volumeGo = CreateMeshOrSphere(tiltGo.transform, "Gargantua_RaymarchVolume", sphereMesh, Vector3.one * meshScale, gargantuaMat);
            Renderer volumeR = volumeGo.GetComponent<Renderer>();

            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            _mpb.Clear();
            _mpb.SetColor(HotColorId, hotColor);
            _mpb.SetColor(MidColorId, midColor);
            _mpb.SetColor(OuterColorId, outerColor);
            _mpb.SetVector(DiskParamsId, new Vector4(
                mask.HasWind ? 2.15f : (mask.HasFire ? 1.85f : 1.55f), // spinSpeed
                0.036f,                                                  // diskHalfThickness
                1.08f,                                                   // lensStrength
                1.0f));
            _mpb.SetVector(LifecycleParamsId, new Vector4(compactMode ? 1f : 0f, 0f, 0f, 0f));
            volumeR.SetPropertyBlock(_mpb);

            // 2) DISCOS DE ACREÇÃO GIGANTESCOS ESTILO SATURNO (2 bandas planetárias concêntricas — até 4.7x o raio do volume!)
            float saturnInnerScale = boundingRadius * (compactMode ? 0.44f : 0.54f); // alcança ~3.0x boundingRadius!
            float saturnOuterScale = boundingRadius * (compactMode ? 0.68f : 0.86f); // alcança ~4.8x boundingRadius (anéis gigantes de Saturno!)

            GameObject outerDiskGo = CreateDiskLayer(
                tiltGo.transform, "Gargantua_SaturnDiskInner", outerDiskMesh, outerDiskMat,
                compactMode ? saturnInnerScale : 0.001f,
                hotColor * 1.08f, midColor * 1.22f, new Color(outerColor.r, outerColor.g, outerColor.b, 0.94f),
                new Vector4(mask.HasWind ? 3.2f : 2.5f, 1.45f, 4.8f, 3.8f),
                compactMode ? 1f : 0f, compactMode ? 0.95f : 0f, out MeshRenderer outerDiskR);

            GameObject saturnOuterGo = CreateDiskLayer(
                tiltGo.transform, "Gargantua_SaturnDiskOuterBand", outerDiskMesh, outerDiskMat,
                compactMode ? saturnOuterScale : 0.001f,
                hotColor * 0.92f, midColor * 1.05f, new Color(outerColor.r, outerColor.g, outerColor.b, 0.85f),
                new Vector4(mask.HasWind ? -2.2f : -1.65f, 0.85f, 6.4f, 4.6f),
                compactMode ? 1f : 0f, compactMode ? 0.78f : 0f, out MeshRenderer saturnOuterR);

            // 3) 3 ANÉIS DE RUNAS ARCANAS LUMINOSAS (identidade inequívoca de Singularidade Mágica!)
            Color runePrimary = new Color(Mathf.Clamp01(midColor.r * 0.82f), Mathf.Clamp01(midColor.g * 0.82f), Mathf.Clamp01(midColor.b * 0.82f), 1f);
            Color runeBright = Color.Lerp(runePrimary, Color.white, 0.32f);
            float runeScale1 = boundingRadius * (compactMode ? 3.8f : 4.6f); // gravado sobre a banda interna de Saturno!
            float runeScale2 = boundingRadius * (compactMode ? 6.0f : 7.8f); // gigantesco anel rúnico externo!
            float runeScale3 = boundingRadius * (compactMode ? 3.0f : 3.6f); // selo inclinado 3D em volta do núcleo!

            GameObject runeRing1Go = CreateArcaneRuneRing(
                tiltGo.transform, "Gargantua_ArcaneRunes_Mid", GetSharedRuneMaterial(outerRunes: true),
                Vector3.up * 0.12f, Quaternion.Euler(90f, 0f, 0f), compactMode ? runeScale1 : 0.001f,
                runeBright, compactMode ? 2.8f : 0f, rotSpeed: -0.26f, pulseSpeed: 2.4f, out Renderer runeR1);

            GameObject runeRing2Go = CreateArcaneRuneRing(
                tiltGo.transform, "Gargantua_ArcaneRunes_Outer", GetSharedRuneMaterial(outerRunes: true),
                Vector3.up * 0.18f, Quaternion.Euler(90f, 0f, 0f), compactMode ? runeScale2 : 0.001f,
                runePrimary, compactMode ? 2.5f : 0f, rotSpeed: 0.17f, pulseSpeed: 1.9f, out Renderer runeR2);

            GameObject runeRing3Go = CreateArcaneRuneRing(
                tiltGo.transform, "Gargantua_ArcaneRunes_TiltedSeal", GetSharedRuneMaterial(outerRunes: false),
                Vector3.zero, Quaternion.Euler(62f, 22f, -18f), compactMode ? runeScale3 : 0.001f,
                runeBright, compactMode ? 2.4f : 0f, rotSpeed: 0.34f, pulseSpeed: 3.1f, out Renderer runeR3);

            var runeTransforms = new[] { runeRing1Go.transform, runeRing2Go.transform, runeRing3Go.transform };
            var runeRenderers = new[] { runeR1, runeR2, runeR3 };
            var runeBaseScales = new[] { runeScale1, runeScale2, runeScale3 };

            var parts = new SingularityParts
            {
                TiltPivot = tiltGo.transform,
                Core = volumeGo.transform,
                AccretionDisk = outerDiskGo.transform,
                GravityLens = volumeGo.transform
            };

            if (compactMode)
            {
                SingularityDynamicAnimator compactAnim = pivotGo.AddComponent<SingularityDynamicAnimator>();
                compactAnim.InitializeCompact(
                    tiltGo.transform, volumeR,
                    outerDiskGo.transform, outerDiskR, saturnInnerScale,
                    saturnOuterGo.transform, saturnOuterR, saturnOuterScale,
                    runeTransforms, runeRenderers, runeBaseScales, runePrimary,
                    boundingRadius, hotColor, midColor);
                parts.DynamicAnimator = compactAnim;
                return parts;
            }

            // Círculo rúnico no solo proporcional à escala colossal 3x
            if (addGroundCircle)
            {
                Color groundCol = new Color(Mathf.Clamp01(midColor.r * 0.58f), Mathf.Clamp01(midColor.g * 0.58f), Mathf.Clamp01(midColor.b * 0.58f), 1f);
                LuminousAoECircleBuilder.CreateGroundMagicCircle(parent, "SingularityGroundCircle", baseRadius * 2.25f, groundCol, out _, intensity: 1.85f);
            }

            // ==================== PARTÍCULAS E FORMAS ELEMENTAIS ORBITANDO O DISCO COLOSSAL ====================
            Material windWispMat = TornadoVisualBuilder.GetSharedWindWispMaterial();
            Material smokeMat = SpellElementFlyweight.GetSharedSmokeMaterial();
            float pullRadius = Mathf.Clamp(boundingRadius * 1.55f, 20f, 36f);

            // 1) Fios sutis de luz/poeira cósmica sugados no plano do disco (ZERO quadrados — WindRibbonWisp!)
            Color streakStart = new Color(Mathf.Min(1f, midColor.r), Mathf.Min(1f, midColor.g), Mathf.Min(1f, midColor.b), 0.78f);
            Color streakEnd = new Color(Mathf.Min(1f, hotColor.r), Mathf.Min(1f, hotColor.g), Mathf.Min(1f, hotColor.b), 0f);
            SpawnInwardDiskParticles(tiltGo.transform, "Gargantua_InwardLightThreads", windWispMat,
                pullRadius, maxP: 90, rate: 52f, lifeMin: 0.85f, lifeMax: 1.55f, sizeMin: 0.48f, sizeMax: 1.25f,
                radialSpeed: -14.5f, orbitalY: 7.5f, startCol: streakStart, endCol: streakEnd, stretched: true, lengthScale: 3.6f);

            // 2) Partículas específicas do ELEMENTO PRINCIPAL / COMPOSIÇÃO
            if (mask.HasFire)
            {
                SpawnInwardDiskParticles(tiltGo.transform, "Gargantua_FireSpirals", SpellElementFlyweight.GetSharedFireMaterial(),
                    pullRadius * 0.95f, maxP: 105, rate: 62f, lifeMin: 0.80f, lifeMax: 1.50f, sizeMin: 1.65f, sizeMax: 3.85f,
                    radialSpeed: -13.5f, orbitalY: 8.8f,
                    startCol: new Color(1.0f, 0.42f, 0.08f, 0.94f), endCol: new Color(0.28f, 0.03f, 0.06f, 0f),
                    stretched: false, lengthScale: 1f);
            }
            if (mask.HasWater)
            {
                SpawnInwardDiskParticles(tiltGo.transform, "Gargantua_AbyssalCurrents", SpellElementFlyweight.GetSharedFluidMaterial(),
                    pullRadius * 0.98f, maxP: 96, rate: 58f, lifeMin: 0.80f, lifeMax: 1.45f, sizeMin: 1.10f, sizeMax: 2.65f,
                    radialSpeed: -14.5f, orbitalY: 9.2f,
                    startCol: new Color(0.18f, 0.72f, 1.0f, 0.88f), endCol: new Color(0.04f, 0.14f, 0.48f, 0f),
                    stretched: true, lengthScale: 2.8f);
            }
            if (mask.HasWind)
            {
                SpawnInwardDiskParticles(tiltGo.transform, "Gargantua_VacuumGales", windWispMat,
                    pullRadius * 1.15f, maxP: 95, rate: 58f, lifeMin: 0.70f, lifeMax: 1.35f, sizeMin: 0.95f, sizeMax: 2.35f,
                    radialSpeed: -18.5f, orbitalY: 11.5f,
                    startCol: new Color(0.76f, 0.95f, 1.0f, 0.78f), endCol: new Color(0.45f, 0.35f, 0.92f, 0f),
                    stretched: true, lengthScale: 4.2f);
            }
            if (mask.HasLight)
            {
                SpawnInwardDiskParticles(tiltGo.transform, "Gargantua_StarlightDust", windWispMat,
                    pullRadius * 1.08f, maxP: 90, rate: 54f, lifeMin: 0.70f, lifeMax: 1.35f, sizeMin: 0.58f, sizeMax: 1.55f,
                    radialSpeed: -16.5f, orbitalY: 9.8f,
                    startCol: new Color(1.0f, 0.98f, 1.0f, 0.94f), endCol: new Color(0.65f, 0.45f, 1.0f, 0f),
                    stretched: true, lengthScale: 4.5f);
            }
            if (!mask.HasFire && !mask.HasLight)
            {
                SpawnInwardDiskParticles(tiltGo.transform, "Gargantua_VoidMist", smokeMat,
                    pullRadius * 0.94f, maxP: 55, rate: 26f, lifeMin: 1.05f, lifeMax: 1.85f, sizeMin: 2.2f, sizeMax: 4.6f,
                    radialSpeed: -9.5f, orbitalY: -5.5f,
                    startCol: new Color(0.04f, 0.01f, 0.08f, 0.68f), endCol: new Color(0.02f, 0.01f, 0.04f, 0f),
                    stretched: false, lengthScale: 1f);
            }

            // ==================== CONSUMIDOR REAL DO CENÁRIO (ÁRVORES, ESTRUTURAS, RUÍNAS E CHÃO EM RAIO 3x!) ====================
            SingularityWorldConsumer worldConsumer = pivotGo.AddComponent<SingularityWorldConsumer>();
            worldConsumer.Initialize(
                tiltGo.transform,
                pullRadius: Mathf.Clamp(baseRadius * 3.8f, 28f, 48f),
                horizonRadius: approxHorizonRadius,
                crackGlowColor: midColor,
                sharedRockMat: GetSharedRockMaterial());

            // ==================== ANIMADOR CINEMÁTICO (1.5s CONTORÇÃO + RUNAS -> IMPLOSÃO -> SATURNO -> TV CRT 1.25s!) ====================
            SingularityDynamicAnimator dyn = pivotGo.AddComponent<SingularityDynamicAnimator>();
            dyn.InitializeFull(
                mask, approxHorizonRadius, boundingRadius, baseRadius,
                hotColor, midColor, lightColor, runePrimary,
                GetSharedRockMaterial(), GetSharedCrystalMaterial(), windWispMat,
                tiltGo.transform, volumeR,
                outerDiskGo.transform, outerDiskR, saturnInnerScale,
                saturnOuterGo.transform, saturnOuterR, saturnOuterScale,
                runeTransforms, runeRenderers, runeBaseScales,
                worldConsumer);
            parts.DynamicAnimator = dyn;

            return parts;
        }

        private static ElementMask AnalyzeComposition(ResolvedElementProfile profile, PentaSpec spec)
        {
            var m = new ElementMask { HasGravis = true };
            if (profile == null) return m;

            TripleCataclysm cat = profile.Cataclysm;
            ElementalFusion fus = profile.Fusion;
            MagicElement baseEl = profile.BaseElement;
            MagicElement third = profile.CatalystElement;

            m.HasFire = baseEl == MagicElement.Ignis || third == MagicElement.Ignis || cat == TripleCataclysm.Oblivion || profile.CreatesMagma;
            m.HasWind = baseEl == MagicElement.Ventus || third == MagicElement.Ventus || fus == ElementalFusion.Vacuus || cat == TripleCataclysm.Voidstorm;
            m.HasWater = baseEl == MagicElement.Aqua || third == MagicElement.Aqua || cat == TripleCataclysm.Leviathan;
            m.HasLight = baseEl == MagicElement.Lux || third == MagicElement.Lux || cat == TripleCataclysm.Singularis;
            m.HasEarth = baseEl == MagicElement.Terra || third == MagicElement.Terra || fus == ElementalFusion.Obside || fus == ElementalFusion.Seismos;
            m.HasUmbra = baseEl == MagicElement.Umbra || third == MagicElement.Umbra || fus == ElementalFusion.Nihil || fus == ElementalFusion.Vacuus || cat != TripleCataclysm.None;
            return m;
        }

        private static void ResolveGargantuaPalette(
            ResolvedElementProfile profile, PentaSpec spec, ElementMask mask,
            out Color hotCol, out Color midCol, out Color outerCol, out Color lightCol)
        {
            if (mask.HasFire)
            {
                // PERDITIO (Fogo + Abismo + Gravidade): Gargantua dourado-laranja-carmesim (sem estourar em branco!)
                hotCol = new Color(2.65f, 2.20f, 1.50f, 1f);
                midCol = new Color(2.15f, 0.78f, 0.16f, 1f);
                outerCol = new Color(0.45f, 0.08f, 0.02f, 1f);
                lightCol = new Color(1.0f, 0.42f, 0.12f);
            }
            else if (mask.HasLight)
            {
                // ULTIMA (Luz + Abismo + Gravidade): Branco-prata nítido + índigo-violeta celeste!
                hotCol = new Color(2.75f, 2.70f, 2.95f, 1f);
                midCol = new Color(1.40f, 1.08f, 2.50f, 1f);
                outerCol = new Color(0.16f, 0.08f, 0.38f, 1f);
                lightCol = new Color(0.84f, 0.78f, 1.0f);
            }
            else if (mask.HasWater)
            {
                // PROFUNDUM (Água + Abismo + Gravidade): Ciano-branco nítido + azul abissal profundo!
                hotCol = new Color(1.85f, 2.65f, 2.95f, 1f);
                midCol = new Color(0.18f, 0.85f, 2.35f, 1f);
                outerCol = new Color(0.03f, 0.10f, 0.34f, 1f);
                lightCol = new Color(0.18f, 0.65f, 1.0f);
            }
            else if (mask.HasWind)
            {
                // VACUITAS / VACUUS (Vento + Abismo + Gravidade): Menta-branco cortante + turquesa-lavanda!
                hotCol = new Color(2.05f, 2.75f, 2.75f, 1f);
                midCol = new Color(0.45f, 1.75f, 1.95f, 1f);
                outerCol = new Color(0.08f, 0.18f, 0.30f, 1f);
                lightCol = new Color(0.46f, 0.88f, 1.0f);
            }
            else if (mask.HasEarth)
            {
                // TERRA / OBSIDE / GRAVIS: Âmbar-ouro incandescente + rocha obsidiana violeta!
                hotCol = new Color(2.60f, 2.15f, 1.45f, 1f);
                midCol = new Color(1.65f, 0.88f, 0.32f, 1f);
                outerCol = new Color(0.24f, 0.10f, 0.28f, 1f);
                lightCol = new Color(0.88f, 0.56f, 0.24f);
            }
            else
            {
                // NIHIL / GRAVIS / UMBRA: Gargantua cósmico violeta-prata com anel de fótons branco-lilás!
                hotCol = new Color(2.55f, 2.05f, 2.95f, 1f);
                midCol = new Color(1.45f, 0.34f, 2.45f, 1f);
                outerCol = new Color(0.14f, 0.03f, 0.28f, 1f);
                lightCol = new Color(0.62f, 0.28f, 1.0f);
            }
        }

        private static GameObject CreateDiskLayer(
            Transform parent, string name, Mesh mesh, Material mat, float scale,
            Color hotCol, Color midCol, Color outerDarkCol, Vector4 flowParams,
            float initReveal, float initAlpha, out MeshRenderer mr)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one * scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            _mpb.Clear();
            _mpb.SetColor(InnerHotColorId, hotCol);
            _mpb.SetColor(MidColorId, midCol);
            _mpb.SetColor(OuterDarkColorId, outerDarkCol);
            _mpb.SetVector(FlowParamsId, flowParams);
            _mpb.SetVector(LifecycleParamsId, new Vector4(initReveal, initAlpha, 0f, 0f));
            mr.SetPropertyBlock(_mpb);
            return go;
        }

        private static GameObject CreateArcaneRuneRing(
            Transform parent, string name, Material mat, Vector3 localPos, Quaternion localRot, float diameter,
            Color color, float intensity, float rotSpeed, float pulseSpeed, out Renderer rend)
        {
            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = name;
            Collider col = quad.GetComponent<Collider>();
            if (col != null) Object.Destroy(col);
            quad.transform.SetParent(parent, false);
            quad.transform.localPosition = localPos;
            quad.transform.localRotation = localRot;
            quad.transform.localScale = new Vector3(diameter, diameter, 1f);
            rend = quad.GetComponent<Renderer>();
            rend.sharedMaterial = mat;
            rend.shadowCastingMode = ShadowCastingMode.Off;
            rend.receiveShadows = false;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            _mpb.Clear();
            _mpb.SetColor(BaseColorId, color);
            _mpb.SetFloat(IntensityId, intensity);
            _mpb.SetFloat(RotationSpeedId, rotSpeed);
            _mpb.SetFloat(PulseSpeedId, pulseSpeed);
            rend.SetPropertyBlock(_mpb);
            return quad;
        }

        private static GameObject CreateMeshOrSphere(Transform parent, string name, Mesh mesh, Vector3 localScale, Material sharedMat)
        {
            GameObject go;
            if (mesh != null)
            {
                go = new GameObject(name);
                go.transform.SetParent(parent, false);
                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.identity;
                go.transform.localScale = localScale;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = sharedMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                return go;
            }

            go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            Collider c = go.GetComponent<Collider>();
            if (c != null) Object.Destroy(c);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = localScale;
            MeshRenderer mr2 = go.GetComponent<MeshRenderer>();
            mr2.sharedMaterial = sharedMat;
            mr2.shadowCastingMode = ShadowCastingMode.Off;
            mr2.receiveShadows = false;
            return go;
        }

        private static void SpawnInwardDiskParticles(
            Transform parent, string name, Material mat,
            float radius, int maxP, float rate,
            float lifeMin, float lifeMax, float sizeMin, float sizeMax,
            float radialSpeed, float orbitalY,
            Color startCol, Color endCol, bool stretched, float lengthScale)
        {
            GameObject go = new GameObject(name);
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = 2.5f;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
            main.startSpeed = 0.08f;
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = startCol;
            main.maxParticles = maxP;

            var em = ps.emission;
            em.rateOverTime = rate;

            // Emissão em disco achatado alinhado ao plano equatorial do Gargantua!
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Circle;
            sh.radius = radius;
            sh.radiusThickness = 0.42f;
            sh.rotation = new Vector3(-90f, 0f, 0f);

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.Local;
            vel.radial = radialSpeed;
            vel.orbitalY = orbitalY;

            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(startCol, 0f), new GradientColorKey(endCol, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(startCol.a, 0.22f), new GradientAlphaKey(startCol.a * 0.65f, 0.72f), new GradientAlphaKey(0f, 1f) });
            colLife.color = g;

            var sz = ps.sizeOverLifetime;
            sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.35f), new Keyframe(0.32f, 1.0f), new Keyframe(1f, 0.08f)));

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = mat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            if (stretched)
            {
                psr.renderMode = ParticleSystemRenderMode.Stretch;
                psr.velocityScale = 0.07f;
                psr.lengthScale = lengthScale;
            }

            go.SetActive(true);
            ps.Play(true);
        }
    }

    /// <summary>
    /// Controlador cinemático do Gargantua:
    /// - Aparição (0.85s): distorção espacial prévia -> fenda fina de luz -> abertura orgânica do horizonte + disco acendendo!
    /// - Formas 3D orbitantes específicas do elemento (lanças prismáticas em Ultima, brasas/rochas ígneas em Perditio,
    ///   fitas orgânicas em espiral mergulhando no plano do disco).
    /// - Saída (1.05s): disco sugado inteiro para dentro -> ponto singular branco cegante -> Onda de Choque Gravitacional
    ///   3D no próprio shader distorcendo o cenário + arremesso de TODAS as árvores, estruturas e torrões arrancados!
    /// </summary>
    public sealed class SingularityDynamicAnimator : MonoBehaviour
    {
        public const float SpawnDuration = 1.50f;
        public const float DefaultCollapseDuration = 1.25f;
        public const float CollapseSnapRatio = 0.78f;

        private static readonly int LifecycleParamsId = Shader.PropertyToID("_LifecycleParams");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");

        private void OnEnable()
        {
            SingularityVisualBuilder.RegisterActiveSingularity(transform);
        }

        private void OnDisable()
        {
            SingularityVisualBuilder.UnregisterActiveSingularity(transform);
        }

        private struct ElementalOrbitShard
        {
            public Transform Tr;
            public Vector3 BaseScale;
            public float Angle;
            public float Radius;
            public float AngSpeed;
            public float YOffset;
            public Vector3 SpinAxis;
            public Vector3 FlingVel;
            public bool AlignToVelocity;
        }

        private struct PlungingStream
        {
            public Transform Tr;
            public TrailRenderer Trail;
            public float Progress;
            public float Speed;
            public float BaseAngle;
            public float TiltY;
            public float MaxRadius;
        }

        private bool _compactMode;
        private SingularityVisualBuilder.ElementMask _mask;
        private float _horizonRadius;
        private float _boundingRadius;
        private float _baseRadius;
        private Color _hotColor;
        private Color _midColor;

        private Transform _tiltPivot;
        private Renderer _gargantuaRenderer;
        private Transform _outerDiskTr;
        private Renderer _outerDiskRenderer;
        private float _outerDiskBaseScale;
        private Transform _saturnOuterTr;
        private Renderer _saturnOuterRenderer;
        private float _saturnOuterBaseScale;
        private Transform[] _runeTransforms;
        private Renderer[] _runeRenderers;
        private float[] _runeBaseScales;
        private Color _runeColor;
        private SingularityWorldConsumer _worldConsumer;
        private MaterialPropertyBlock _mpb;

        private ElementalOrbitShard[] _elementalShards;
        private PlungingStream[] _streams;
        private Light _groundLight;
        private float _baseLightIntensity;
        private float _grassTimer;
        private float _age;

        private bool _isCollapsing;
        private bool _collapseSnapFired;
        private bool _birthImplosionFired;
        private float _collapseElapsed;
        private float _collapseDuration = DefaultCollapseDuration;

        public void InitializeCompact(
            Transform tiltPivot, Renderer gargantuaRenderer,
            Transform outerDiskTr, Renderer outerDiskRenderer, float outerDiskBaseScale,
            Transform saturnOuterTr, Renderer saturnOuterRenderer, float saturnOuterBaseScale,
            Transform[] runeTransforms, Renderer[] runeRenderers, float[] runeBaseScales, Color runeColor,
            float boundingRadius, Color hotCol, Color midCol)
        {
            _compactMode = true;
            _tiltPivot = tiltPivot;
            _gargantuaRenderer = gargantuaRenderer;
            _outerDiskTr = outerDiskTr;
            _outerDiskRenderer = outerDiskRenderer;
            _outerDiskBaseScale = outerDiskBaseScale;
            _saturnOuterTr = saturnOuterTr;
            _saturnOuterRenderer = saturnOuterRenderer;
            _saturnOuterBaseScale = saturnOuterBaseScale;
            _runeTransforms = runeTransforms;
            _runeRenderers = runeRenderers;
            _runeBaseScales = runeBaseScales;
            _runeColor = runeColor;
            _boundingRadius = boundingRadius;
            _hotColor = hotCol;
            _midColor = midCol;
            _mpb = new MaterialPropertyBlock();
            SetGargantuaLifecycle(1f, 0f, 0f, 0f);
            SetSaturnDisksLifecycle(1f, 0.95f, 0f, 1f);
            SetArcaneRunesLifecycle(1f, 2.7f);
        }

        public void InitializeFull(
            SingularityVisualBuilder.ElementMask mask,
            float horizonRadius,
            float boundingRadius,
            float baseRadius,
            Color hotCol,
            Color midCol,
            Color lightCol,
            Color runeColor,
            Material rockMat,
            Material crystalMat,
            Material windWispMat,
            Transform tiltPivot,
            Renderer gargantuaRenderer,
            Transform outerDiskTr,
            Renderer outerDiskRenderer,
            float outerDiskBaseScale,
            Transform saturnOuterTr,
            Renderer saturnOuterRenderer,
            float saturnOuterBaseScale,
            Transform[] runeTransforms,
            Renderer[] runeRenderers,
            float[] runeBaseScales,
            SingularityWorldConsumer worldConsumer)
        {
            _compactMode = false;
            _mask = mask;
            _horizonRadius = horizonRadius;
            _boundingRadius = boundingRadius;
            _baseRadius = baseRadius;
            _hotColor = hotCol;
            _midColor = midCol;
            _runeColor = runeColor;
            _tiltPivot = tiltPivot;
            _gargantuaRenderer = gargantuaRenderer;
            _outerDiskTr = outerDiskTr;
            _outerDiskRenderer = outerDiskRenderer;
            _outerDiskBaseScale = outerDiskBaseScale;
            _saturnOuterTr = saturnOuterTr;
            _saturnOuterRenderer = saturnOuterRenderer;
            _saturnOuterBaseScale = saturnOuterBaseScale;
            _runeTransforms = runeTransforms;
            _runeRenderers = runeRenderers;
            _runeBaseScales = runeBaseScales;
            _worldConsumer = worldConsumer;
            _mpb = new MaterialPropertyBlock();

            BuildElementalOrbitShapes(rockMat, crystalMat);
            BuildPlungingMatterStreams(windWispMat);
            BuildDynamicLight(lightCol);

            // Inicia do zero absoluto (1.5s de contorção + runas acendendo -> implosão -> Saturno + Runas!)
            SetGargantuaLifecycle(0f, 0f, 0f, 0.35f);
            SetSaturnDisksLifecycle(0f, 0f, 0f, 0.001f);
            SetArcaneRunesLifecycle(0.001f, 0f);
        }

        public void BeginCollapse(float duration = DefaultCollapseDuration)
        {
            if (_isCollapsing || _compactMode) return;
            _isCollapsing = true;
            _collapseElapsed = 0f;
            _collapseDuration = Mathf.Max(0.75f, duration);
            _collapseSnapFired = false;

            ParticleSystem[] pss = GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < pss.Length; i++)
                if (pss[i] != null) pss[i].Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        private void BuildElementalOrbitShapes(Material rockMat, Material crystalMat)
        {
            // Formas 3D sutis adaptadas ao elemento orbitando na periferia do disco (sem tapar o Gargantua!)
            int count = _mask.HasLight || _mask.HasFire || _mask.HasWater ? 10 : 8;
            _elementalShards = new ElementalOrbitShard[count];
            Mesh spikeMesh = ProceduralSpellMeshCache.GetCrystalSpikeMesh();

            for (int i = 0; i < count; i++)
            {
                GameObject go;
                Vector3 baseScale;
                bool alignVel = false;

                if (_mask.HasLight)
                {
                    // ULTIMA: estilhaços prismáticos finos de luz orbitando em alta velocidade!
                    go = new GameObject($"Gargantua_LightShard_{i}");
                    go.transform.SetParent(_tiltPivot, false);
                    go.AddComponent<MeshFilter>().sharedMesh = spikeMesh;
                    MeshRenderer mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = crystalMat;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    ApplyCrystalMpb(mr, Color.Lerp(_midColor, Color.white, 0.55f), _hotColor);
                    float sz = Random.Range(0.45f, 0.95f);
                    baseScale = new Vector3(sz * 0.42f, sz * 2.4f, sz * 0.42f);
                    alignVel = true;
                }
                else if (_mask.HasWater)
                {
                    // PROFUNDUM: cristais/espinhos de água abissal orbitando o disco!
                    go = new GameObject($"Gargantua_WaterShard_{i}");
                    go.transform.SetParent(_tiltPivot, false);
                    go.AddComponent<MeshFilter>().sharedMesh = spikeMesh;
                    MeshRenderer mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = crystalMat;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    ApplyCrystalMpb(mr, new Color(0.16f, 0.68f, 1.0f, 1f), _hotColor);
                    float sz = Random.Range(0.50f, 1.05f);
                    baseScale = new Vector3(sz * 0.6f, sz * 1.8f, sz * 0.6f);
                    alignVel = true;
                }
                else if (_mask.HasFire)
                {
                    // PERDITIO: fragmentos vulcânicos incandescentes em brasa orbitando o disco!
                    go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    go.name = $"Gargantua_MoltenShard_{i}";
                    Destroy(go.GetComponent<Collider>());
                    go.transform.SetParent(_tiltPivot, false);
                    MeshRenderer mr = go.GetComponent<MeshRenderer>();
                    mr.sharedMaterial = rockMat;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    TornadoVisualBuilder.ApplySolidRockMpb(mr, new Color(0.16f, 0.05f, 0.04f, 1f), new Color(3.2f, 0.95f, 0.16f, 1f), 1.35f);
                    float sz = Random.Range(0.48f, 1.05f);
                    baseScale = new Vector3(sz * Random.Range(0.75f, 1.35f), sz * Random.Range(0.65f, 1.25f), sz * Random.Range(0.75f, 1.35f));
                }
                else
                {
                    // NIHIL / GRAVIS / VACUITAS: fragmentos angulares de obsidiana/rocha com fissuras do elemento!
                    go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    go.name = $"Gargantua_VoidShard_{i}";
                    Destroy(go.GetComponent<Collider>());
                    go.transform.SetParent(_tiltPivot, false);
                    MeshRenderer mr = go.GetComponent<MeshRenderer>();
                    mr.sharedMaterial = rockMat;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    TornadoVisualBuilder.ApplySolidRockMpb(mr, new Color(0.12f, 0.08f, 0.18f, 1f), _midColor * 1.2f, 0.72f);
                    float sz = Random.Range(0.45f, 0.95f);
                    baseScale = new Vector3(sz * Random.Range(0.75f, 1.35f), sz * Random.Range(0.65f, 1.25f), sz * Random.Range(0.75f, 1.35f));
                }

                go.transform.localScale = Vector3.zero;
                go.transform.localRotation = Random.rotation;

                _elementalShards[i] = new ElementalOrbitShard
                {
                    Tr = go.transform,
                    BaseScale = baseScale,
                    Angle = (i / (float)count) * Mathf.PI * 2f,
                    Radius = Random.Range(_boundingRadius * 0.65f, _boundingRadius * 1.50f),
                    AngSpeed = Random.Range(1.8f, 3.6f),
                    YOffset = Random.Range(-1.45f, 1.45f),
                    SpinAxis = Random.onUnitSphere,
                    AlignToVelocity = alignVel
                };
            }
        }

        private void BuildPlungingMatterStreams(Material windWispMat)
        {
            // 4 fios finos e delicados de matéria do elemento mergulhando em espiral no plano do disco!
            const int count = 4;
            _streams = new PlungingStream[count];
            Material fireMat = SpellElementFlyweight.GetSharedFireMaterial();
            Material fluidMat = SpellElementFlyweight.GetSharedFluidMaterial();

            AnimationCurve curve = new AnimationCurve(
                new Keyframe(0.0f, 0.06f), new Keyframe(0.25f, 1.0f), new Keyframe(0.78f, 0.35f), new Keyframe(1.0f, 0.0f));

            for (int i = 0; i < count; i++)
            {
                GameObject go = new GameObject($"Gargantua_ElementStream_{i}");
                go.transform.SetParent(_tiltPivot, false);
                TrailRenderer tr = go.AddComponent<TrailRenderer>();
                tr.shadowCastingMode = ShadowCastingMode.Off;
                tr.receiveShadows = false;
                tr.widthCurve = curve;
                tr.minVertexDistance = 0.20f;
                tr.time = 0.42f;

                if (_mask.HasFire && i % 2 == 0)
                {
                    tr.sharedMaterial = fireMat;
                    tr.widthMultiplier = 1.25f;
                    tr.startColor = new Color(1.0f, 0.45f, 0.10f, 0.90f);
                    tr.endColor = new Color(0.32f, 0.04f, 0.04f, 0f);
                }
                else if (_mask.HasWater && i % 2 == 0)
                {
                    tr.sharedMaterial = fluidMat;
                    tr.widthMultiplier = 1.15f;
                    tr.startColor = new Color(0.22f, 0.78f, 1.0f, 0.85f);
                    tr.endColor = new Color(0.06f, 0.18f, 0.58f, 0f);
                }
                else
                {
                    tr.sharedMaterial = windWispMat;
                    tr.widthMultiplier = 0.98f;
                    tr.startColor = new Color(Mathf.Min(1f, _hotColor.r), Mathf.Min(1f, _hotColor.g), Mathf.Min(1f, _hotColor.b), 0.78f);
                    tr.endColor = new Color(Mathf.Min(1f, _midColor.r), Mathf.Min(1f, _midColor.g), Mathf.Min(1f, _midColor.b), 0f);
                }

                float p = i / (float)count;
                _streams[i] = new PlungingStream
                {
                    Tr = go.transform,
                    Trail = tr,
                    Progress = p,
                    Speed = 0.40f + (i % 2) * 0.12f,
                    BaseAngle = p * Mathf.PI * 2f,
                    TiltY = ((i % 2 == 0) ? 1f : -1f) * 1.15f,
                    MaxRadius = _boundingRadius * 1.65f
                };
                go.transform.localPosition = EvaluateStreamPos(_streams[i], p);
                tr.Clear();
            }
        }

        private void BuildDynamicLight(Color lightCol)
        {
            GameObject go = new GameObject("Gargantua_DynamicLight");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = Vector3.zero;
            _groundLight = go.AddComponent<Light>();
            _groundLight.type = LightType.Point;
            _groundLight.color = lightCol;
            _groundLight.range = Mathf.Clamp(_boundingRadius * 2.5f, 32f, 58f);
            _baseLightIntensity = 9.5f;
            _groundLight.intensity = 0f;
            _groundLight.shadows = LightShadows.None;
        }

        private void TriggerCollapseShockwaveRelease()
        {
            // Libera TODAS as árvores, estruturas, ruínas e torrões do chão para voarem radialmente para fora!
            _worldConsumer?.ReleaseAndFlingAll();
            SpellCameraFeedback.LocalInstance?.TriggerKick(0.35f, 3.6f, 0.0f);

            // Arremessa os fragmentos elementais orbitantes para fora
            if (_elementalShards != null)
            {
                for (int i = 0; i < _elementalShards.Length; i++)
                {
                    ElementalOrbitShard sh = _elementalShards[i];
                    if (sh.Tr == null) continue;
                    Vector3 outDir = sh.Tr.localPosition.sqrMagnitude > 0.01f ? sh.Tr.localPosition.normalized : Random.onUnitSphere;
                    sh.FlingVel = outDir * Random.Range(18f, 30f) + Vector3.up * Random.Range(2f, 7f);
                    _elementalShards[i] = sh;
                }
            }

            // Rajada radial nítida de fios de luz elementais saindo do ponto singular
            GameObject burst = new GameObject("Gargantua_CollapseSparkBurst");
            burst.SetActive(false);
            burst.transform.position = transform.position;
            ParticleSystem ps = burst.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.65f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.40f, 0.85f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(14f, 26f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.38f, 0.92f);
            Color c = new Color(Mathf.Min(1f, _hotColor.r), Mathf.Min(1f, _hotColor.g), Mathf.Min(1f, _hotColor.b), 0.95f);
            main.startColor = c;
            main.maxParticles = 48;
            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 44) });
            var shP = ps.shape;
            shP.shapeType = ParticleSystemShapeType.Sphere;
            shP.radius = _horizonRadius * 0.35f;
            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(c, 0f), new GradientColorKey(new Color(Mathf.Min(1f, _midColor.r), Mathf.Min(1f, _midColor.g), Mathf.Min(1f, _midColor.b)), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            colLife.color = g;
            ParticleSystemRenderer psr = burst.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = TornadoVisualBuilder.GetSharedWindWispMaterial();
            psr.renderMode = ParticleSystemRenderMode.Stretch;
            psr.lengthScale = 4.2f;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            burst.SetActive(true);
            ps.Play(true);
            Destroy(burst, 1.5f);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _age += dt;

            if (_compactMode)
            {
                // Precessão lenta + rotação contínua dos anéis gigantes de Saturno em CADO / FLUX
                if (_tiltPivot != null) _tiltPivot.Rotate(0f, 16f * dt, 0f, Space.Self);
                if (_outerDiskTr != null) _outerDiskTr.Rotate(0f, 155f * dt, 0f, Space.Self);
                if (_saturnOuterTr != null) _saturnOuterTr.Rotate(0f, -80f * dt, 0f, Space.Self);
                return;
            }

            float spinMult = 1f;
            float lightMult = 1f;

            if (_isCollapsing)
            {
                _collapseElapsed += dt;
                float cp = Mathf.Clamp01(_collapseElapsed / _collapseDuration);

                // Passa cp (0..1) direto para o shader:
                // 0.00 -> 0.44: Contorção em ponto minúsculo (anéis de Saturno + runas sugados para dentro!)
                // 0.44 -> 0.84: TV antiga apagando (linhas horizontais fechando num feixe de luz na cor do elemento!)
                // 0.84 -> 1.00: Ponto de fósforo pisca e apaga!
                float flash = cp < 0.44f ? (cp / 0.44f) * 1.4f : Mathf.Clamp01((1f - cp) * 2.2f);
                SetGargantuaLifecycle(spawn01: 1f, collapse01: cp, shock01: 0f, flashBoost: flash);
                spinMult = cp < 0.44f ? Mathf.Lerp(1.0f, 4.5f, (cp / 0.44f) * (cp / 0.44f)) : 0.25f;

                if (cp < 0.44f)
                {
                    float c1 = cp / 0.44f;
                    float eased = c1 * c1;
                    SetSaturnDisksLifecycle(reveal01: Mathf.Lerp(1f, 0.2f, eased), alpha: Mathf.Lerp(0.95f, 0f, eased), flashBoost: eased * 2.0f, scaleMult: Mathf.Lerp(1f, 0.04f, eased));
                    SetArcaneRunesLifecycle(scaleMult: Mathf.Lerp(1f, 0.03f, eased), intensity: Mathf.Lerp(2.8f, 0f, eased));
                }
                else
                {
                    SetSaturnDisksLifecycle(0f, 0f, 0f, 0.001f);
                    SetArcaneRunesLifecycle(0.001f, 0f);
                }

                if (!_collapseSnapFired && cp >= CollapseSnapRatio)
                {
                    _collapseSnapFired = true;
                    TriggerCollapseShockwaveRelease();
                }

                lightMult = cp < 0.80f ? (1f + Mathf.Sin(cp * Mathf.PI) * 2.2f) : Mathf.Clamp01((1f - cp) / 0.20f) * 2.0f;
            }
            else if (_age < SpawnDuration)
            {
                // APARIÇÃO (1.50s):
                // 0.00 -> 1.29s (0..0.86): Suga e contorce o espaço-tempo + selos rúnicos se acendendo em espiral!
                // 1.29s -> 1.50s (0.86..1.00): IMPLODE na Singularidade Gargantua + explode nos Anéis Gigantes de Saturno!
                float sp = Mathf.Clamp01(_age / SpawnDuration);
                if (!_birthImplosionFired && sp >= 0.86f)
                {
                    _birthImplosionFired = true;
                    SpellCameraFeedback.LocalInstance?.TriggerKick(0.24f, 2.4f, 0.0f);
                }
                float implFlash = sp >= 0.86f ? Mathf.Sin(((sp - 0.86f) / 0.14f) * Mathf.PI) * 1.4f : 0f;
                SetGargantuaLifecycle(spawn01: sp, collapse01: 0f, shock01: 0f, flashBoost: implFlash);

                if (sp < 0.86f)
                {
                    SetSaturnDisksLifecycle(0f, 0f, 0f, 0.001f);
                    // Runas arcanas se materializam e comprimem durante o 1.3s de contorção como um selo proibitivo!
                    float wT = sp / 0.86f;
                    float runeIntroScale = Mathf.Lerp(0.45f, 0.18f, wT * wT);
                    float runeIntroGlow = Mathf.SmoothStep(0f, 1f, wT) * 2.4f;
                    SetArcaneRunesLifecycle(runeIntroScale, runeIntroGlow);
                }
                else
                {
                    float imp = Mathf.Clamp01((sp - 0.86f) / 0.14f);
                    float easedImp = Mathf.SmoothStep(0f, 1f, imp);
                    SetSaturnDisksLifecycle(reveal01: easedImp, alpha: easedImp * 0.95f, flashBoost: implFlash, scaleMult: Mathf.Lerp(0.16f, 1.0f, easedImp));
                    SetArcaneRunesLifecycle(Mathf.Lerp(0.18f, 1.0f, easedImp), Mathf.Lerp(3.8f, 2.8f, easedImp));
                }

                spinMult = sp < 0.86f ? Mathf.Lerp(0.35f, 2.8f, sp / 0.86f) : 1.0f;
                lightMult = sp < 0.86f ? Mathf.Pow(sp / 0.86f, 2.2f) * 0.65f : Mathf.Lerp(1.8f, 1.0f, (sp - 0.86f) / 0.14f);
            }
            else
            {
                // Sustentação viva com anéis gigantes de Saturno + runas arcanas pulsando!
                float breathFlash = Mathf.Sin(_age * 3.8f) * 0.06f;
                SetGargantuaLifecycle(spawn01: 1f, collapse01: 0f, shock01: 0f, flashBoost: Mathf.Max(0f, breathFlash));
                SetSaturnDisksLifecycle(1f, 0.95f, Mathf.Max(0f, breathFlash), 1f + Mathf.Sin(_age * 2.4f) * 0.025f);
                SetArcaneRunesLifecycle(1f, 2.75f + Mathf.Sin(_age * 3.2f) * 0.35f);
            }

            // Precessão suave + rotação diferencial dos 2 anéis gigantes de Saturno!
            if (_tiltPivot != null && !_collapseSnapFired)
                _tiltPivot.Rotate(0f, 5f * spinMult * dt, 0f, Space.Self);
            if (_outerDiskTr != null && !_collapseSnapFired)
                _outerDiskTr.Rotate(0f, 145f * spinMult * dt, 0f, Space.Self);
            if (_saturnOuterTr != null && !_collapseSnapFired)
                _saturnOuterTr.Rotate(0f, -72f * spinMult * dt, 0f, Space.Self);

            // 1) Atualiza os 4 fios espaguetificados mergulhando no plano do disco
            if (_streams != null)
            {
                for (int i = 0; i < _streams.Length; i++)
                {
                    PlungingStream s = _streams[i];
                    if (s.Tr == null) continue;
                    if (_collapseSnapFired || (_isCollapsing && (_collapseElapsed / _collapseDuration) >= 0.40f))
                    {
                        if (s.Trail != null) s.Trail.emitting = false;
                        continue;
                    }
                    s.Progress += s.Speed * spinMult * dt;
                    if (s.Progress >= 1f)
                    {
                        s.Progress -= 1f;
                        s.BaseAngle = Random.Range(0f, Mathf.PI * 2f);
                        s.Tr.localPosition = EvaluateStreamPos(s, s.Progress);
                        if (s.Trail != null) s.Trail.Clear();
                    }
                    else
                    {
                        s.Tr.localPosition = EvaluateStreamPos(s, s.Progress);
                        if (s.Trail != null) s.Trail.emitting = _age > 0.20f;
                    }
                    _streams[i] = s;
                }
            }

            // 2) Atualiza as formas 3D elementais orbitando o disco (aparecem na implosão aos 1.29s e somem antes do feixe CRT!)
            if (_elementalShards != null)
            {
                float shardVis = _collapseSnapFired
                    ? 1f - Mathf.Clamp01((_collapseElapsed - _collapseDuration * CollapseSnapRatio) / (_collapseDuration * (1f - CollapseSnapRatio)))
                    : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((_age - (SpawnDuration * 0.82f)) / 0.25f));

                for (int i = 0; i < _elementalShards.Length; i++)
                {
                    ElementalOrbitShard sh = _elementalShards[i];
                    if (sh.Tr == null) continue;
                    if (_collapseSnapFired)
                    {
                        sh.FlingVel += Vector3.down * (12f * dt);
                        sh.Tr.localPosition += sh.FlingVel * dt;
                        sh.Tr.localScale = sh.BaseScale * Mathf.Clamp01(shardVis * 1.4f);
                        sh.Tr.Rotate(sh.SpinAxis, 480f * dt, Space.Self);
                    }
                    else
                    {
                        float prevAng = sh.Angle;
                        sh.Angle += sh.AngSpeed * spinMult * dt;
                        float collapseP = _isCollapsing ? Mathf.Clamp01(_collapseElapsed / (_collapseDuration * 0.44f)) : 0f;
                        float rShrink = Mathf.Lerp(1f, 0.14f, collapseP * collapseP);
                        float crtHide = _isCollapsing ? (1f - Mathf.SmoothStep(0.38f, 0.50f, _collapseElapsed / _collapseDuration)) : 1f;
                        float curR = sh.Radius * rShrink;
                        Vector3 newPos = new Vector3(Mathf.Cos(sh.Angle) * curR, sh.YOffset * rShrink + Mathf.Sin(sh.Angle * 2f) * 0.25f, Mathf.Sin(sh.Angle) * curR);
                        Vector3 prevPos = new Vector3(Mathf.Cos(prevAng) * curR, sh.YOffset * rShrink + Mathf.Sin(prevAng * 2f) * 0.25f, Mathf.Sin(prevAng) * curR);
                        sh.Tr.localPosition = newPos;
                        sh.Tr.localScale = sh.BaseScale * shardVis * crtHide;
                        if (sh.AlignToVelocity && (newPos - prevPos).sqrMagnitude > 0.0001f)
                            sh.Tr.localRotation = Quaternion.LookRotation((newPos - prevPos).normalized, Vector3.up) * Quaternion.Euler(90f, 0f, 0f);
                        else
                            sh.Tr.Rotate(sh.SpinAxis, 260f * spinMult * dt, Space.Self);
                    }
                    _elementalShards[i] = sh;
                }
            }

            // 3) Luz dinâmica no cenário
            if (_groundLight != null)
            {
                float flicker = 0.88f + 0.12f * Mathf.Sin(_age * 9.5f);
                _groundLight.intensity = _baseLightIntensity * flicker * lightMult;
            }

            // 4) Sucção contínua forte na grama GPU ao redor do Gargantua!
            if (!_collapseSnapFired)
            {
                _grassTimer -= dt;
                if (_grassTimer <= 0f)
                {
                    _grassTimer = 0.24f;
                    EnvironmentalReactionHub.RegisterField(transform.position, Mathf.Clamp(_baseRadius * 2.5f, 12f, 28f), forceSign: -2.4f, tintType: 4f, duration: 0.55f);
                }
            }
        }

        private void SetGargantuaLifecycle(float spawn01, float collapse01, float shock01, float flashBoost)
        {
            if (_gargantuaRenderer == null) return;
            _gargantuaRenderer.GetPropertyBlock(_mpb);
            _mpb.SetVector(LifecycleParamsId, new Vector4(spawn01, collapse01, shock01, flashBoost));
            _gargantuaRenderer.SetPropertyBlock(_mpb);
        }

        private void SetSaturnDisksLifecycle(float reveal01, float alpha, float flashBoost, float scaleMult)
        {
            if (_outerDiskTr != null)
                _outerDiskTr.localScale = Vector3.one * (_outerDiskBaseScale * Mathf.Max(0.001f, scaleMult));
            if (_outerDiskRenderer != null)
            {
                _outerDiskRenderer.GetPropertyBlock(_mpb);
                _mpb.SetVector(LifecycleParamsId, new Vector4(reveal01, alpha, flashBoost, 0f));
                _outerDiskRenderer.SetPropertyBlock(_mpb);
            }

            if (_saturnOuterTr != null)
                _saturnOuterTr.localScale = Vector3.one * (_saturnOuterBaseScale * Mathf.Max(0.001f, scaleMult));
            if (_saturnOuterRenderer != null)
            {
                _saturnOuterRenderer.GetPropertyBlock(_mpb);
                _mpb.SetVector(LifecycleParamsId, new Vector4(reveal01, alpha * 0.80f, flashBoost * 0.85f, 0f));
                _saturnOuterRenderer.SetPropertyBlock(_mpb);
            }
        }

        private void SetArcaneRunesLifecycle(float scaleMult, float intensity)
        {
            if (_runeTransforms == null || _runeRenderers == null || _runeBaseScales == null) return;
            float clampedScale = Mathf.Max(0.001f, scaleMult);
            for (int i = 0; i < _runeTransforms.Length; i++)
            {
                Transform t = _runeTransforms[i];
                if (t != null)
                {
                    float d = _runeBaseScales[i] * clampedScale;
                    t.localScale = new Vector3(d, d, 1f);
                }
                Renderer r = _runeRenderers[i];
                if (r != null)
                {
                    r.enabled = intensity > 0.02f;
                    if (r.enabled)
                    {
                        r.GetPropertyBlock(_mpb);
                        _mpb.SetColor(BaseColorId, i == 1 ? _runeColor : Color.Lerp(_runeColor, Color.white, 0.28f));
                        _mpb.SetFloat(IntensityId, intensity * (i == 2 ? 0.85f : 1.0f));
                        r.SetPropertyBlock(_mpb);
                    }
                }
            }
        }

        private void ApplyCrystalMpb(Renderer r, Color baseCol, Color rimCol)
        {
            if (r == null) return;
            _mpb.Clear();
            _mpb.SetColor(BaseColorId, baseCol);
            _mpb.SetColor(RimColorId, rimCol);
            r.SetPropertyBlock(_mpb);
        }

        private Vector3 EvaluateStreamPos(PlungingStream s, float t)
        {
            float rad = Mathf.Lerp(s.MaxRadius, _horizonRadius * 0.88f, Mathf.Pow(t, 1.35f));
            float ang = s.BaseAngle + t * Mathf.PI * 2f * 2.5f + _age * 2.1f;
            float y = Mathf.Sin(ang * 0.9f) * s.TiltY * (1f - t * 0.85f);
            return new Vector3(Mathf.Cos(ang) * rad, y, Mathf.Sin(ang) * rad);
        }
    }
}
