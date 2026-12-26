using System.Collections.Generic;
using MagicWorld.Magic.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace MagicWorld.Magic.Visuals
{
    /// <summary>
    /// Construtor AAA de Pilares Celestiais e Feixes Cortantes 3D (arquétipo Beam — PENTA + FLUX):
    /// - 5 Malhas 3D do Blender: Core (núcleo canelado), OuterSheath (manto espiralado),
    ///   HelixRibbons (4 fitas helicoidais), ImpactCrown (cálice de choque na base/ponta) e AccelRing (anéis aceleradores).
    /// - 2 Shaders URP: Custom/MagicWorld/StylizedBeamVFX (4 modos + dispersão prismática) e
    ///   Custom/MagicWorld/BeamHeatDistortion (refração transparente de calor/energia via _CameraOpaqueTexture).
    /// - Direção fiel: SURGO sobe do chão para o céu, CADO desce do céu para o chão, FLUX segue a mira do mago!
    /// - Personalização completa por elemento: Solar/Ignis (chamas+calor), Lux (rosáceas góticas Zoltraak),
    ///   Prisma (dispersão arco-íris + cristais), Fulgur (arcos de relâmpago 3D), Quasar/Aetherius (anéis railgun).
    /// - Nascimento (~0.75s: feixe-guia fino + runas carregando -> BOOM largura colossal + onda de choque)
    ///   e Encerramento (~0.75s: afina em fio vibrante + runas desligam em sequência + cinzas/faíscas na cratera).
    /// 100% sharedMaterial + MaterialPropertyBlock (ZERO clonagem) e ShadowCastingMode.Off.
    /// </summary>
    public static class BeamVisualBuilder
    {
        private static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
        private static readonly int BodyColorId = Shader.PropertyToID("_BodyColor");
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        private static readonly int FlowParamsId = Shader.PropertyToID("_FlowParams");
        private static readonly int BeamParamsId = Shader.PropertyToID("_BeamParams");
        private static readonly int LifecycleParamsId = Shader.PropertyToID("_LifecycleParams");

        private static readonly int DistortionStrengthId = Shader.PropertyToID("_DistortionStrength");
        private static readonly int ScrollSpeedId = Shader.PropertyToID("_ScrollSpeed");
        private static readonly int NoiseScaleId = Shader.PropertyToID("_NoiseScale");
        private static readonly int GlintColorId = Shader.PropertyToID("_GlintColor");
        private static readonly int AlphaFadeId = Shader.PropertyToID("_AlphaFade");

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
        private static readonly int RotationSpeedId = Shader.PropertyToID("_RotationSpeed");
        private static readonly int PulseSpeedId = Shader.PropertyToID("_PulseSpeed");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");

        private static Material _sharedBeamMat;
        private static Material _sharedHeatMat;
        private static Material _sharedRuneOuterMat;
        private static Material _sharedRuneRoseMat;
        private static Material _sharedCrystalMat;
        private static MaterialPropertyBlock _mpb;
        private static readonly List<Transform> ActiveBeams = new List<Transform>(8);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _sharedBeamMat = null;
            _sharedHeatMat = null;
            _sharedRuneOuterMat = null;
            _sharedRuneRoseMat = null;
            _sharedCrystalMat = null;
            _mpb = null;
            ActiveBeams.Clear();
        }

        public static void RegisterActiveBeam(Transform tr)
        {
            if (tr != null && !ActiveBeams.Contains(tr))
                ActiveBeams.Add(tr);
        }

        public static void UnregisterActiveBeam(Transform tr)
        {
            if (tr != null) ActiveBeams.Remove(tr);
        }

        public static bool IsNearActiveBeam(Vector3 worldPos, float maxDist = 18f)
        {
            float rSq = maxDist * maxDist;
            for (int i = ActiveBeams.Count - 1; i >= 0; i--)
            {
                Transform t = ActiveBeams[i];
                if (t == null)
                {
                    ActiveBeams.RemoveAt(i);
                    continue;
                }
                Vector3 d = t.position - worldPos;
                d.y = 0f; // Bloqueia sobre toda a coluna vertical do Beam!
                if (d.sqrMagnitude <= rSq) return true;
            }
            return false;
        }

        public static Material GetSharedBeamMaterial()
        {
            if (_sharedBeamMat == null)
            {
                Shader sh = Shader.Find("Custom/MagicWorld/StylizedBeamVFX")
                    ?? Shader.Find("Custom/MagicWorld/VortexScroll")
                    ?? Shader.Find("Universal Render Pipeline/Unlit");
                _sharedBeamMat = new Material(sh) { name = "MAT_StylizedBeamVFX_Shared", enableInstancing = true };
            }
            return _sharedBeamMat;
        }

        public static Material GetSharedHeatDistortionMaterial()
        {
            if (_sharedHeatMat == null)
            {
                Shader sh = Shader.Find("Custom/MagicWorld/BeamHeatDistortion");
                if (sh != null)
                    _sharedHeatMat = new Material(sh) { name = "MAT_BeamHeatDistortion_Shared", enableInstancing = true };
            }
            return _sharedHeatMat;
        }

        private static Material GetSharedBeamRuneMaterial(bool roseStyle)
        {
            if (roseStyle && _sharedRuneRoseMat != null) return _sharedRuneRoseMat;
            if (!roseStyle && _sharedRuneOuterMat != null) return _sharedRuneOuterMat;

            Shader sh = Shader.Find("MagicWorld/VFX/MagicCircleModular") ?? Shader.Find("Universal Render Pipeline/Unlit");
            Material mat = new Material(sh)
            {
                name = roseStyle ? "MAT_BeamRunes_Rose_Shared" : "MAT_BeamRunes_Outer_Shared",
                enableInstancing = true,
                renderQueue = 3022 // Transparent+22: visível nítido sobre o feixe (+15) e distorção (-5)!
            };

            Texture2D tex = roseStyle
                ? (Resources.Load<Texture2D>("VFX/T_Circle_ZoltraakRose") ?? Resources.Load<Texture2D>("VFX/T_Circle_InnerStar_HD"))
                : (Resources.Load<Texture2D>("VFX/T_Circle_OuterRunes_HD") ?? Resources.Load<Texture2D>("VFX/T_Circle_OuterRunes"));
            if (tex != null) mat.SetTexture(MainTexId, tex);

            if (roseStyle) _sharedRuneRoseMat = mat;
            else _sharedRuneOuterMat = mat;
            return mat;
        }

        private static Material GetSharedCrystalMaterial()
        {
            if (_sharedCrystalMat == null)
            {
                Shader sh = Shader.Find("Custom/MagicWorld/StylizedCrystalSpell") ?? Shader.Find("Universal Render Pipeline/Unlit");
                _sharedCrystalMat = new Material(sh) { name = "MAT_BeamPrismShard_Shared", enableInstancing = true };
            }
            return _sharedCrystalMat;
        }

        public enum BeamElementStyle : byte
        {
            SolarFire = 0, // Solstitium, Solis, Ignis
            PureLux = 1,   // Lux
            Prismatic = 2, // Prisma, Vitrilux, Aequorlux
            Lightning = 3, // Fulgur
            Railgun = 4    // Quasar, Aetherius
        }

        public struct BeamPalette
        {
            public BeamElementStyle Style;
            public Color CoreHdr;
            public Color BodyHdr;
            public Color RimHdr;
            public Color RuneColor;
            public Color LightColor;
            public float PrismShift;
            public float DistortionStrength;
            public float FlowSpeed;
            public bool HasLightningArcs;
            public bool HasFlames;
            public bool HasPrismShards;
            public bool HasExtraRailRings;
        }

        public sealed class BeamParts
        {
            public Transform Root;
            public Transform Core;
            public Transform OuterSheath;
            public Transform HelixRibbons;
            public Transform ImpactCrown;
            public BeamDynamicAnimator DynamicAnimator;
        }

        // ==================== 1. PILAR VERTICAL 3D PARA PENTA (SURGO SOBE / CADO DESCE!) ====================

        public static BeamParts BuildVerticalPillar(
            Transform parent,
            ResolvedElementProfile profile,
            PentaSpec spec,
            float baseRadius,
            float beamWidth,
            bool isCadoFromSky)
        {
            BeamPalette pal = ResolvePalette(profile, spec, null);
            SpellVfxLibrary lib = SpellVfxLibrary.Load();

            Mesh coreMesh = lib != null && lib.beamCoreMesh != null ? lib.beamCoreMesh : CreateFallbackCylinder();
            Mesh sheathMesh = lib != null && lib.beamOuterSheathMesh != null ? lib.beamOuterSheathMesh : coreMesh;
            Mesh ribbonsMesh = lib != null && lib.beamHelixRibbonsMesh != null ? lib.beamHelixRibbonsMesh : null;
            Mesh crownMesh = lib != null && lib.beamImpactCrownMesh != null ? lib.beamImpactCrownMesh : null;
            Mesh ringMesh = lib != null && lib.beamAccelRingMesh != null ? lib.beamAccelRingMesh : null;

            Material beamMat = GetSharedBeamMaterial();
            Material heatMat = GetSharedHeatDistortionMaterial();

            float shaftRadius = Mathf.Clamp(beamWidth * 0.56f, 1.35f, 3.85f);
            float shaftHeight = isCadoFromSky ? 92f : 86f;
            float flowDir = isCadoFromSky ? -1f : 1f;

            GameObject root = new GameObject($"BeamPillar3D_{pal.Style}");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;

            // 1) Núcleo 3D Esculpido (SM_VFX_Beam_Core)
            GameObject coreGo = CreateMeshLayer(root.transform, "Beam_Core", coreMesh, Vector3.zero, Quaternion.identity,
                new Vector3(shaftRadius * 0.12f, shaftHeight, shaftRadius * 0.12f), beamMat, out Renderer coreR);
            ApplyBeamMpb(coreR, pal.CoreHdr, pal.BodyHdr, pal.RimHdr,
                new Vector4(pal.FlowSpeed * 1.15f, 1.4f, 4.2f, 2.8f),
                new Vector4(2.2f, 0.96f, pal.PrismShift * 0.45f, 0f),
                new Vector4(0.05f, 1f, 0f, flowDir));

            // 2) Manto Externo Espiralado (SM_VFX_Beam_OuterSheath)
            GameObject sheathGo = CreateMeshLayer(root.transform, "Beam_OuterSheath", sheathMesh, Vector3.zero, Quaternion.identity,
                new Vector3(shaftRadius * 0.01f, shaftHeight, shaftRadius * 0.01f), beamMat, out Renderer sheathR);
            ApplyBeamMpb(sheathR, pal.CoreHdr * 0.85f, pal.BodyHdr, pal.RimHdr,
                new Vector4(pal.FlowSpeed, -1.6f, 3.8f, 2.2f),
                new Vector4(1.8f, 0.68f, pal.PrismShift, 1f),
                new Vector4(0f, 0f, 0f, flowDir));

            // 3) 4 Fitas Helicoidais de Plasma/Relâmpago (SM_VFX_Beam_HelixRibbons)
            Transform ribbonsTr = null;
            Renderer ribbonsR = null;
            if (ribbonsMesh != null)
            {
                GameObject ribGo = CreateMeshLayer(root.transform, "Beam_HelixRibbons", ribbonsMesh, Vector3.zero, Quaternion.identity,
                    new Vector3(shaftRadius * 0.01f, shaftHeight, shaftRadius * 0.01f), beamMat, out ribbonsR);
                ApplyBeamMpb(ribbonsR, pal.CoreHdr, pal.BodyHdr * 1.15f, pal.RimHdr,
                    new Vector4(pal.FlowSpeed * 1.45f, 0.5f, 4.4f, 2.5f),
                    new Vector4(1.5f, 0.88f, pal.PrismShift, 2f),
                    new Vector4(0f, 0f, 0f, flowDir));
                ribbonsTr = ribGo.transform;
            }

            // 4) Coroa de Impacto / Cálice de Energia na Base do Solo (SM_VFX_Beam_ImpactCrown)
            Transform crownTr = null;
            Renderer crownR = null;
            if (crownMesh != null)
            {
                GameObject crGo = CreateMeshLayer(root.transform, "Beam_ImpactCrown", crownMesh, Vector3.up * 0.08f, Quaternion.identity,
                    Vector3.zero, beamMat, out crownR);
                ApplyBeamMpb(crownR, pal.CoreHdr, pal.BodyHdr * 1.1f, pal.RimHdr,
                    new Vector4(pal.FlowSpeed * 0.9f, 1.8f, 3.6f, 1.0f),
                    new Vector4(1.6f, 0.86f, pal.PrismShift, 3f),
                    new Vector4(0f, 0f, 0f, 1f));
                crownTr = crGo.transform;
            }

            // 5) Distorção Real de Calor / Energia ao Redor do Pilar (_CameraOpaqueTexture)
            Transform heatTr = null;
            Renderer heatR = null;
            if (heatMat != null)
            {
                GameObject heatGo = CreateMeshLayer(root.transform, "Beam_HeatDistortion", sheathMesh, Vector3.zero, Quaternion.identity,
                    new Vector3(shaftRadius * 1.55f, shaftHeight, shaftRadius * 1.55f), heatMat, out heatR);
                ApplyHeatMpb(heatR, pal.DistortionStrength, pal.FlowSpeed * 1.3f * flowDir, 6.2f, pal.RimHdr, 0f);
                heatTr = heatGo.transform;
            }

            // 6) Anéis Aceleradores / Ondas de Choque viajando ao longo do pilar (SM_VFX_Beam_AccelRing)
            int accelCount = pal.HasExtraRailRings ? 6 : 4;
            Transform[] accelRings = null;
            Renderer[] accelRenderers = null;
            if (ringMesh != null)
            {
                accelRings = new Transform[accelCount];
                accelRenderers = new Renderer[accelCount];
                for (int i = 0; i < accelCount; i++)
                {
                    GameObject rGo = CreateMeshLayer(root.transform, $"Beam_AccelRing_{i}", ringMesh, Vector3.zero, Quaternion.identity,
                        Vector3.zero, beamMat, out accelRenderers[i]);
                    ApplyBeamMpb(accelRenderers[i], pal.CoreHdr, pal.BodyHdr, pal.RimHdr,
                        new Vector4(pal.FlowSpeed * 0.8f, 2.2f, 4.0f, 1.0f),
                        new Vector4(1.5f, 0.82f, pal.PrismShift, 3f),
                        new Vector4(0f, 0f, 0f, 1f));
                    accelRings[i] = rGo.transform;
                }
            }

            // 7) 4 Círculos Rúnicos Arcanos Alinhados ao Longo do Pilar + SELO DE CONJURAÇÃO GIGANTE NO TOPO!
            float[] runeHeights = isCadoFromSky
                ? new[] { 46f, 26f, 11f, 2.2f }
                : new[] { 1.4f, 9.5f, 24.0f, 44.0f };
            float[] runeDiams = isCadoFromSky
                ? new[] { shaftRadius * 6.4f, shaftRadius * 5.0f, shaftRadius * 4.2f, shaftRadius * 5.2f }
                : new[] { shaftRadius * 5.4f, shaftRadius * 4.4f, shaftRadius * 5.2f, shaftRadius * 6.6f };

            Transform[] runeTrs = new Transform[4];
            Renderer[] runeRends = new Renderer[4];
            for (int i = 0; i < 4; i++)
            {
                bool useRose = (pal.Style == BeamElementStyle.PureLux || pal.Style == BeamElementStyle.Prismatic) ? (i % 2 == 1) : (i == 1);
                GameObject rq = CreateRuneQuad(root.transform, $"Beam_AlignedRune_{i}",
                    GetSharedBeamRuneMaterial(useRose),
                    Vector3.up * runeHeights[i], Quaternion.Euler(90f, 0f, 0f),
                    runeDiams[i], pal.RuneColor, intensity: 0f, rotSpeed: (i % 2 == 0 ? 0.55f : -0.72f), out runeRends[i]);
                runeTrs[i] = rq.transform;
            }

            // 7B) ANEL DE CONJURAÇÃO MÁGICA GIGANTE NO TOPO (2 camadas contra-rotativas + Coroa Invertida para NUNCA terminar seco!)
            float topOuterDiam = Mathf.Clamp(shaftRadius * 14.5f, 22f, 52f);
            float topInnerDiam = topOuterDiam * 0.72f;
            GameObject topSealRoot = new GameObject("Beam_TopSkyConjurationSeal");
            topSealRoot.transform.SetParent(root.transform, false);
            topSealRoot.transform.localPosition = Vector3.up * shaftHeight;

            GameObject topOuterRune = CreateRuneQuad(topSealRoot.transform, "TopSkySeal_OuterRunes",
                GetSharedBeamRuneMaterial(roseStyle: false),
                Vector3.zero, Quaternion.Euler(90f, 0f, 0f),
                topOuterDiam, pal.RuneColor, intensity: 0f, rotSpeed: 0.34f, out Renderer topOuterR);
            GameObject topInnerRune = CreateRuneQuad(topSealRoot.transform, "TopSkySeal_InnerRose",
                GetSharedBeamRuneMaterial(roseStyle: true),
                Vector3.down * 0.25f, Quaternion.Euler(90f, 0f, 0f),
                topInnerDiam, Color.Lerp(pal.RuneColor, Color.white, 0.30f), intensity: 0f, rotSpeed: -0.56f, out Renderer topInnerR);

            Transform topCrownTr = null;
            Renderer topCrownR = null;
            if (crownMesh != null)
            {
                GameObject topCrGo = CreateMeshLayer(topSealRoot.transform, "TopSkySeal_InvertedCrown", crownMesh,
                    Vector3.up * 0.15f, Quaternion.Euler(180f, 0f, 0f), Vector3.zero, beamMat, out topCrownR);
                ApplyBeamMpb(topCrGo.GetComponent<Renderer>(), pal.CoreHdr, pal.BodyHdr * 1.1f, pal.RimHdr,
                    new Vector4(pal.FlowSpeed * 0.9f, -1.6f, 3.6f, 1.0f),
                    new Vector4(1.6f, 0.86f, pal.PrismShift, 3f),
                    new Vector4(0f, 0f, 0f, 1f));
                topCrownTr = topCrGo.transform;
            }

            // Círculo mágico rúnico no solo
            LuminousAoECircleBuilder.CreateGroundMagicCircle(root.transform, "BeamGroundCircle", Mathf.Max(baseRadius * 1.15f, shaftRadius * 2.2f), pal.RuneColor, out _, intensity: 2.5f);

            // 8) Partículas Elementais do Pilar (Chamas subindo toda a coluna em Solar/Ignis, Faíscas/Luz em Lux/Quasar, Prismáticas em Prisma)
            SpawnPillarElementalParticles(root.transform, pal, shaftRadius, isCadoFromSky);

            // 9) Animador Cinemático (0.75s Guide Laser + Runas + Selo no Topo -> BOOM -> 0.75s Fio Vibrante + Cratera!)
            BeamDynamicAnimator anim = root.AddComponent<BeamDynamicAnimator>();
            anim.InitializeVertical(
                pal, shaftRadius, shaftHeight, isCadoFromSky,
                coreGo.transform, coreR,
                sheathGo.transform, sheathR,
                ribbonsTr, ribbonsR,
                crownTr, crownR,
                heatTr, heatR,
                accelRings, accelRenderers,
                runeTrs, runeRends, runeDiams,
                topOuterRune.transform, topOuterR, topOuterDiam,
                topInnerRune.transform, topInnerR, topInnerDiam,
                topCrownTr, topCrownR,
                GetSharedCrystalMaterial());

            return new BeamParts
            {
                Root = root.transform,
                Core = coreGo.transform,
                OuterSheath = sheathGo.transform,
                HelixRibbons = ribbonsTr,
                ImpactCrown = crownTr,
                DynamicAnimator = anim
            };
        }

        // ==================== 2. FEIXE MIRADO 3D PARA FLUX (PRISMATIC CUTTING BEAM / RAILGUN / TRIDENT!) ====================

        public static AimedBeamHandle BuildAimedBeam(
            Transform parent,
            ResolvedElementProfile profile,
            FluxTripleSpec spec,
            float beamRadius,
            bool isSecondaryTridentBranch = false)
        {
            BeamPalette pal = ResolvePalette(profile, null, spec);
            SpellVfxLibrary lib = SpellVfxLibrary.Load();

            Mesh coreMesh = lib != null && lib.beamCoreMesh != null ? lib.beamCoreMesh : CreateFallbackCylinder();
            Mesh sheathMesh = lib != null && lib.beamOuterSheathMesh != null ? lib.beamOuterSheathMesh : coreMesh;
            Mesh ribbonsMesh = lib != null && lib.beamHelixRibbonsMesh != null ? lib.beamHelixRibbonsMesh : null;
            Mesh crownMesh = lib != null && lib.beamImpactCrownMesh != null ? lib.beamImpactCrownMesh : null;
            Mesh ringMesh = lib != null && lib.beamAccelRingMesh != null ? lib.beamAccelRingMesh : null;

            Material beamMat = GetSharedBeamMaterial();
            Material heatMat = GetSharedHeatDistortionMaterial();

            GameObject root = new GameObject($"FluxAimedBeam3D_{pal.Style}");
            root.transform.SetParent(parent, false);

            // Sub-pivô apontando +Y ao longo de +Z para as malhas do Blender (eixo local +Y = comprimento do feixe!)
            GameObject axisPivot = new GameObject("BeamAxisPivot");
            axisPivot.transform.SetParent(root.transform, false);
            axisPivot.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            float rad = Mathf.Clamp(beamRadius * (isSecondaryTridentBranch ? 0.42f : 0.62f), 0.38f, 1.85f);

            GameObject coreGo = CreateMeshLayer(axisPivot.transform, "FluxBeam_Core", coreMesh, Vector3.zero, Quaternion.identity,
                new Vector3(rad * 0.55f, 10f, rad * 0.55f), beamMat, out Renderer coreR);
            ApplyBeamMpb(coreR, pal.CoreHdr, pal.BodyHdr, pal.RimHdr,
                new Vector4(pal.FlowSpeed * 1.4f, 1.8f, 4.0f, 2.2f),
                new Vector4(2.0f, 0.96f, pal.PrismShift * 0.5f, 0f),
                new Vector4(1f, 1f, 0f, 1f));

            GameObject sheathGo = CreateMeshLayer(axisPivot.transform, "FluxBeam_OuterSheath", sheathMesh, Vector3.zero, Quaternion.identity,
                new Vector3(rad, 10f, rad), beamMat, out Renderer sheathR);
            ApplyBeamMpb(sheathR, pal.CoreHdr * 0.85f, pal.BodyHdr, pal.RimHdr,
                new Vector4(pal.FlowSpeed * 1.25f, -2.2f, 3.8f, 2.0f),
                new Vector4(1.8f, 0.65f, pal.PrismShift, 1f),
                new Vector4(1f, 1f, 0f, 1f));

            Transform ribbonsTr = null;
            Renderer ribbonsR = null;
            if (ribbonsMesh != null)
            {
                GameObject ribGo = CreateMeshLayer(axisPivot.transform, "FluxBeam_HelixRibbons", ribbonsMesh, Vector3.zero, Quaternion.identity,
                    new Vector3(rad * 0.95f, 10f, rad * 0.95f), beamMat, out ribbonsR);
                ApplyBeamMpb(ribbonsR, pal.CoreHdr, pal.BodyHdr * 1.15f, pal.RimHdr,
                    new Vector4(pal.FlowSpeed * 1.6f, 0.8f, 4.2f, 2.2f),
                    new Vector4(1.5f, 0.85f, pal.PrismShift, 2f),
                    new Vector4(1f, 1f, 0f, 1f));
                ribbonsTr = ribGo.transform;
            }

            // Coroa de impacto invertida na ponta onde o feixe corta o terreno/alvo!
            Transform tipCrownTr = null;
            Renderer tipCrownR = null;
            if (crownMesh != null && !isSecondaryTridentBranch)
            {
                GameObject tipGo = CreateMeshLayer(root.transform, "FluxBeam_TipImpactCrown", crownMesh, Vector3.zero, Quaternion.Euler(-90f, 0f, 0f),
                    Vector3.one * (rad * 0.85f), beamMat, out tipCrownR);
                ApplyBeamMpb(tipCrownR, pal.CoreHdr, pal.BodyHdr, pal.RimHdr,
                    new Vector4(pal.FlowSpeed, 2.4f, 3.6f, 1.0f),
                    new Vector4(1.5f, 0.86f, pal.PrismShift, 3f),
                    new Vector4(1f, 1f, 0f, 1f));
                tipCrownTr = tipGo.transform;
            }

            Transform heatTr = null;
            Renderer heatR = null;
            if (heatMat != null && !isSecondaryTridentBranch)
            {
                GameObject heatGo = CreateMeshLayer(axisPivot.transform, "FluxBeam_HeatDistortion", sheathMesh, Vector3.zero, Quaternion.identity,
                    new Vector3(rad * 1.55f, 10f, rad * 1.55f), heatMat, out heatR);
                ApplyHeatMpb(heatR, pal.DistortionStrength * 0.85f, pal.FlowSpeed * 1.5f, 6.0f, pal.RimHdr, 0.85f);
                heatTr = heatGo.transform;
            }

            // Anéis aceleradores viajando pelo eixo (Railgun / Quasar / Aetherius / Lux)
            Transform[] accelRings = null;
            Renderer[] accelRenderers = null;
            if (ringMesh != null && !isSecondaryTridentBranch)
            {
                int rCount = (spec != null && spec.IsRailgunRings) || pal.HasExtraRailRings ? 5 : 3;
                accelRings = new Transform[rCount];
                accelRenderers = new Renderer[rCount];
                for (int i = 0; i < rCount; i++)
                {
                    GameObject rGo = CreateMeshLayer(axisPivot.transform, $"FluxBeam_AccelRing_{i}", ringMesh, Vector3.zero, Quaternion.identity,
                        Vector3.one * (rad * 0.85f), beamMat, out accelRenderers[i]);
                    ApplyBeamMpb(accelRenderers[i], pal.CoreHdr, pal.BodyHdr, pal.RimHdr,
                        new Vector4(pal.FlowSpeed, 2.6f, 4.0f, 1.0f),
                        new Vector4(1.5f, 0.85f, pal.PrismShift, 3f),
                        new Vector4(1f, 1f, 0f, 1f));
                    accelRings[i] = rGo.transform;
                }
            }

            // 2 Anéis Rúnicos alinhados no disparo (boca do cajado + 3.2m à frente)
            Transform[] muzzleRunes = null;
            if (!isSecondaryTridentBranch)
            {
                muzzleRunes = new Transform[2];
                for (int i = 0; i < 2; i++)
                {
                    GameObject rq = CreateRuneQuad(root.transform, $"FluxBeam_RuneGate_{i}",
                        GetSharedBeamRuneMaterial(i == 0),
                        Vector3.forward * (i == 0 ? 0.65f : 3.4f), Quaternion.identity,
                        rad * (i == 0 ? 3.2f : 4.2f), pal.RuneColor, intensity: 2.6f, rotSpeed: i == 0 ? 0.85f : -0.62f, out _);
                    muzzleRunes[i] = rq.transform;
                }
            }

            AimedBeamHandle handle = root.AddComponent<AimedBeamHandle>();
            handle.Initialize(pal, rad, coreGo.transform, coreR, sheathGo.transform, sheathR, ribbonsTr, ribbonsR,
                tipCrownTr, tipCrownR, heatTr, heatR, accelRings, accelRenderers, muzzleRunes);
            return handle;
        }

        // ==================== PALETAS E IDENTIDADE POR ELEMENTO ====================

        public static BeamPalette ResolvePalette(ResolvedElementProfile profile, PentaSpec pentaSpec, FluxTripleSpec fluxSpec)
        {
            var pal = new BeamPalette
            {
                Style = BeamElementStyle.PureLux,
                FlowSpeed = 5.2f,
                DistortionStrength = 0.040f
            };

            bool isFulgur = (profile != null && (profile.Fusion == ElementalFusion.Fulgur || profile.ChainLightning))
                || (pentaSpec != null && pentaSpec.HasLightningInsideDomain)
                || (fluxSpec != null && fluxSpec.HasLightningArcs);
            bool isPrisma = (profile != null && (profile.Fusion == ElementalFusion.Prisma || profile.Cataclysm == TripleCataclysm.Mirage || profile.Cataclysm == TripleCataclysm.Opalis))
                || (fluxSpec != null && fluxSpec.IsPrismTrident);
            bool isQuasar = (profile != null && (profile.Fusion == ElementalFusion.Quasar || profile.Cataclysm == TripleCataclysm.Aetherstorm || profile.Cataclysm == TripleCataclysm.Tidalux))
                || (fluxSpec != null && fluxSpec.IsRailgunRings);
            bool isSolarFire = profile != null && (profile.BaseElement == MagicElement.Ignis || profile.Fusion == ElementalFusion.Solis
                || profile.Cataclysm == TripleCataclysm.Supernova || profile.Cataclysm == TripleCataclysm.Vitrifica);

            if (isFulgur)
            {
                // FULGUR (Relâmpago): amarelo elétrico saturado + ciano-azul de alta voltagem (NUNCA branco lavado!)
                pal.Style = BeamElementStyle.Lightning;
                pal.CoreHdr = new Color(2.15f, 2.20f, 1.05f, 1f);
                pal.BodyHdr = new Color(2.25f, 1.85f, 0.14f, 1f);
                pal.RimHdr = new Color(0.24f, 1.45f, 2.55f, 1f);
                pal.RuneColor = new Color(1.0f, 0.92f, 0.18f, 1f);
                pal.LightColor = new Color(1.0f, 0.94f, 0.35f);
                pal.FlowSpeed = 8.2f;
                pal.DistortionStrength = 0.046f;
                pal.HasLightningArcs = true;
            }
            else if (isSolarFire)
            {
                // SOLAR / FOGO (Solstitium, Solis, Ignis): ouro derretido + laranja ígneo + borda carmesim profunda!
                pal.Style = BeamElementStyle.SolarFire;
                pal.CoreHdr = new Color(2.45f, 1.85f, 0.72f, 1f);
                pal.BodyHdr = new Color(2.35f, 0.72f, 0.08f, 1f);
                pal.RimHdr = new Color(1.85f, 0.20f, 0.03f, 1f);
                pal.RuneColor = new Color(1.0f, 0.52f, 0.10f, 1f);
                pal.LightColor = new Color(1.0f, 0.48f, 0.10f);
                pal.FlowSpeed = 5.8f;
                pal.DistortionStrength = 0.054f;
                pal.HasFlames = true;
            }
            else if (isPrisma)
            {
                // PRISMA (Cristal / Arco-íris): ciano cristalino saturado + ouro + magenta prismático vívido!
                pal.Style = BeamElementStyle.Prismatic;
                pal.CoreHdr = new Color(1.65f, 2.25f, 2.45f, 1f);
                pal.BodyHdr = new Color(0.22f, 1.75f, 2.25f, 1f);
                pal.RimHdr = new Color(2.05f, 0.72f, 1.95f, 1f);
                pal.RuneColor = new Color(0.42f, 0.96f, 1.0f, 1f);
                pal.LightColor = new Color(0.55f, 0.95f, 1.0f);
                pal.PrismShift = 0.95f;
                pal.FlowSpeed = 5.2f;
                pal.DistortionStrength = 0.042f;
                pal.HasPrismShards = true;
            }
            else if (isQuasar)
            {
                // QUASAR / AETHERIUS (Railgun Cósmico): azul safira elétrico + violeta profundo!
                pal.Style = BeamElementStyle.Railgun;
                pal.CoreHdr = new Color(1.85f, 2.15f, 2.65f, 1f);
                pal.BodyHdr = new Color(0.28f, 0.85f, 2.45f, 1f);
                pal.RimHdr = new Color(1.35f, 0.25f, 2.45f, 1f);
                pal.RuneColor = new Color(0.48f, 0.82f, 1.0f, 1f);
                pal.LightColor = new Color(0.45f, 0.78f, 1.0f);
                pal.FlowSpeed = 8.4f;
                pal.DistortionStrength = 0.056f;
                pal.HasExtraRailRings = true;
                pal.HasLightningArcs = fluxSpec != null && fluxSpec.HasLightningArcs;
            }
            else
            {
                // LUX (Julgamento Celestial): dourado imperial quente e nítido (sem estourar em branco puro!)
                Color prim = fluxSpec != null ? fluxSpec.PrimaryColor : (pentaSpec != null ? pentaSpec.PrimaryColor : (profile != null ? profile.PrimaryColor : new Color(1f, 0.88f, 0.34f)));
                pal.Style = BeamElementStyle.PureLux;
                pal.CoreHdr = Color.Lerp(prim, Color.white, 0.36f) * 2.35f;
                pal.BodyHdr = prim * 2.05f;
                pal.RimHdr = new Color(1.85f, 1.12f, 0.14f, 1f);
                pal.RuneColor = prim;
                pal.LightColor = prim;
                pal.PrismShift = 0.28f;
                pal.FlowSpeed = 5.6f;
                pal.DistortionStrength = 0.042f;
            }

            pal.CoreHdr.a = 1f;
            pal.BodyHdr.a = 1f;
            pal.RimHdr.a = 1f;
            return pal;
        }

        // ==================== HELPERS ====================

        private static GameObject CreateMeshLayer(
            Transform parent, string name, Mesh mesh, Vector3 localPos, Quaternion localRot, Vector3 localScale,
            Material sharedMat, out Renderer rend)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = sharedMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            rend = mr;
            return go;
        }

        private static GameObject CreateRuneQuad(
            Transform parent, string name, Material mat, Vector3 localPos, Quaternion localRot,
            float diameter, Color color, float intensity, float rotSpeed, out Renderer rend)
        {
            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = name;
            Collider c = quad.GetComponent<Collider>();
            if (c != null) Object.Destroy(c);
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
            _mpb.SetFloat(PulseSpeedId, 2.8f);
            rend.SetPropertyBlock(_mpb);
            return quad;
        }

        private static void ApplyBeamMpb(Renderer r, Color core, Color body, Color rim, Vector4 flow, Vector4 beam, Vector4 life)
        {
            if (r == null) return;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            _mpb.Clear();
            _mpb.SetColor(CoreColorId, core);
            _mpb.SetColor(BodyColorId, body);
            _mpb.SetColor(RimColorId, rim);
            _mpb.SetVector(FlowParamsId, flow);
            _mpb.SetVector(BeamParamsId, beam);
            _mpb.SetVector(LifecycleParamsId, life);
            r.SetPropertyBlock(_mpb);
        }

        private static void ApplyHeatMpb(Renderer r, float strength, float scrollSpeed, float noiseScale, Color glint, float alpha)
        {
            if (r == null) return;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            _mpb.Clear();
            _mpb.SetFloat(DistortionStrengthId, strength);
            _mpb.SetFloat(ScrollSpeedId, scrollSpeed);
            _mpb.SetFloat(NoiseScaleId, noiseScale);
            _mpb.SetColor(GlintColorId, glint);
            _mpb.SetFloat(AlphaFadeId, alpha);
            r.SetPropertyBlock(_mpb);
        }

        private static void SpawnPillarElementalParticles(Transform parent, BeamPalette pal, float shaftRadius, bool isCado)
        {
            Material windWispMat = TornadoVisualBuilder.GetSharedWindWispMaterial();

            // 1) Faiscas/fios de energia subindo ao redor do pilar (ZERO quadrados — WindRibbonWisp!)
            GameObject spGo = new GameObject("Beam_EnergyStreaks");
            spGo.SetActive(false);
            spGo.transform.SetParent(parent, false);
            spGo.transform.localPosition = Vector3.up * 0.4f;
            ParticleSystem ps = spGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = 2.0f;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 1.35f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(10f, 22f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.72f);
            main.startColor = new Color(Mathf.Min(1f, pal.BodyHdr.r), Mathf.Min(1f, pal.BodyHdr.g), Mathf.Min(1f, pal.BodyHdr.b), 0.90f);
            main.maxParticles = 85;
            var em = ps.emission;
            em.rateOverTime = 52f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Circle;
            sh.radius = shaftRadius * 1.65f;
            sh.radiusThickness = 0.4f;
            sh.rotation = new Vector3(-90f, 0f, 0f);
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.orbitalY = isCado ? -4.5f : 5.5f;
            ParticleSystemRenderer psr = spGo.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = windWispMat;
            psr.renderMode = ParticleSystemRenderMode.Stretch;
            psr.velocityScale = 0.08f;
            psr.lengthScale = 3.2f;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            spGo.SetActive(true);
            ps.Play(true);

            // 2) Chamas vivas espiralando ao longo de toda a coluna para Solstitium / Solis / Ignis!
            if (pal.HasFlames)
            {
                GameObject fireGo = new GameObject("Beam_SolarFireColumn");
                fireGo.SetActive(false);
                fireGo.transform.SetParent(parent, false);
                fireGo.transform.localPosition = Vector3.up * 0.35f;
                ParticleSystem fps = fireGo.AddComponent<ParticleSystem>();
                var fMain = fps.main;
                fMain.playOnAwake = false;
                fMain.loop = true;
                fMain.duration = 2.0f;
                fMain.simulationSpace = ParticleSystemSimulationSpace.Local;
                fMain.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.65f);
                fMain.startSpeed = new ParticleSystem.MinMaxCurve(6f, 14f);
                fMain.startSize = new ParticleSystem.MinMaxCurve(1.4f, 3.2f);
                fMain.startColor = new Color(1.0f, 0.42f, 0.06f, 0.92f);
                fMain.maxParticles = 96;
                var fEm = fps.emission;
                fEm.rateOverTime = 58f;
                var fSh = fps.shape;
                fSh.shapeType = ParticleSystemShapeType.Circle;
                fSh.radius = shaftRadius * 1.85f;
                fSh.rotation = new Vector3(-90f, 0f, 0f);
                var fVel = fps.velocityOverLifetime;
                fVel.enabled = true;
                fVel.y = 14.5f;
                fVel.orbitalY = 6.5f;
                ParticleSystemRenderer fPsr = fireGo.GetComponent<ParticleSystemRenderer>();
                fPsr.sharedMaterial = SpellElementFlyweight.GetSharedFireMaterial();
                fPsr.shadowCastingMode = ShadowCastingMode.Off;
                fPsr.receiveShadows = false;
                fireGo.SetActive(true);
                fps.Play(true);
            }
        }

        private static Mesh CreateFallbackCylinder()
        {
            GameObject tmp = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Mesh m = tmp.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(tmp);
            return m;
        }
    }

    /// <summary>
    /// Controlador cinemático de Pilares Verticais de PENTA (SURGO sobe / CADO desce):
    /// - Nascimento (0.75s): 0.00->0.56s feixe-guia fino + 4 anéis rúnicos carregando -> 0.56s BOOM largura colossal + onda de choque!
    /// - Sustentação: anéis aceleradores viajando no eixo, arcos elétricos 3D (Fulgur), cristais orbitantes (Prisma), luz pulsante e grama GPU!
    /// - Encerramento (0.75s): núcleo afina em fio vibrante + runas desligam em sequência + fumaça/faíscas subindo da cratera!
    /// </summary>
    public sealed class BeamDynamicAnimator : MonoBehaviour
    {
        public const float BirthDuration = 0.75f;
        public const float BoomMoment = 0.56f;
        public const float ShutdownDuration = 0.75f;

        private static readonly int LifecycleParamsId = Shader.PropertyToID("_LifecycleParams");
        private static readonly int AlphaFadeId = Shader.PropertyToID("_AlphaFade");
        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");

        private BeamVisualBuilder.BeamPalette _pal;
        private float _shaftRadius;
        private float _shaftHeight;
        private bool _isCadoFromSky;
        private float _flowDir;

        private Transform _coreTr;
        private Renderer _coreR;
        private Transform _sheathTr;
        private Renderer _sheathR;
        private Transform _ribbonsTr;
        private Renderer _ribbonsR;
        private Transform _crownTr;
        private Renderer _crownR;
        private Transform _heatTr;
        private Renderer _heatR;
        private Transform[] _accelRings;
        private Renderer[] _accelRenderers;
        private Transform[] _runeTrs;
        private Renderer[] _runeRends;
        private float[] _runeDiams;
        private Transform _topOuterTr;
        private Renderer _topOuterR;
        private float _topOuterDiam;
        private Transform _topInnerTr;
        private Renderer _topInnerR;
        private float _topInnerDiam;
        private Transform _topCrownTr;
        private Renderer _topCrownR;

        private LineRenderer[] _lightningArcs;
        private Transform[] _prismShards;
        private Light _impactLight;
        private MaterialPropertyBlock _mpb;

        private float _age;
        private float _grassTimer;
        private float _lightningRefreshTimer;
        private float _randomStrikeTimer;
        private bool _boomFired;
        private bool _isShuttingDown;
        private bool _aftermathSpawned;
        private float _shutdownElapsed;
        private float _shutdownDur = ShutdownDuration;

        private void OnEnable()
        {
            BeamVisualBuilder.RegisterActiveBeam(transform);
        }

        private void OnDisable()
        {
            BeamVisualBuilder.UnregisterActiveBeam(transform);
        }

        public void InitializeVertical(
            BeamVisualBuilder.BeamPalette pal, float shaftRadius, float shaftHeight, bool isCadoFromSky,
            Transform coreTr, Renderer coreR,
            Transform sheathTr, Renderer sheathR,
            Transform ribbonsTr, Renderer ribbonsR,
            Transform crownTr, Renderer crownR,
            Transform heatTr, Renderer heatR,
            Transform[] accelRings, Renderer[] accelRenderers,
            Transform[] runeTrs, Renderer[] runeRends, float[] runeDiams,
            Transform topOuterTr, Renderer topOuterR, float topOuterDiam,
            Transform topInnerTr, Renderer topInnerR, float topInnerDiam,
            Transform topCrownTr, Renderer topCrownR,
            Material crystalMat)
        {
            _pal = pal;
            _shaftRadius = shaftRadius;
            _shaftHeight = shaftHeight;
            _isCadoFromSky = isCadoFromSky;
            _flowDir = isCadoFromSky ? -1f : 1f;

            _coreTr = coreTr; _coreR = coreR;
            _sheathTr = sheathTr; _sheathR = sheathR;
            _ribbonsTr = ribbonsTr; _ribbonsR = ribbonsR;
            _crownTr = crownTr; _crownR = crownR;
            _heatTr = heatTr; _heatR = heatR;
            _accelRings = accelRings; _accelRenderers = accelRenderers;
            _runeTrs = runeTrs; _runeRends = runeRends; _runeDiams = runeDiams;
            _topOuterTr = topOuterTr; _topOuterR = topOuterR; _topOuterDiam = topOuterDiam;
            _topInnerTr = topInnerTr; _topInnerR = topInnerR; _topInnerDiam = topInnerDiam;
            _topCrownTr = topCrownTr; _topCrownR = topCrownR;
            _mpb = new MaterialPropertyBlock();

            if (_pal.HasLightningArcs) BuildLightningArcs();
            if (_pal.HasPrismShards) BuildPrismShards(crystalMat);
            BuildDynamicLight();
        }

        public void BeginShutdown(float duration = ShutdownDuration)
        {
            if (_isShuttingDown) return;
            _isShuttingDown = true;
            _shutdownElapsed = 0f;
            _shutdownDur = Mathf.Max(0.45f, duration);

            ParticleSystem[] pss = GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < pss.Length; i++)
                if (pss[i] != null) pss[i].Stop(true, ParticleSystemStopBehavior.StopEmitting);

            if (!_aftermathSpawned)
            {
                _aftermathSpawned = true;
                SpawnCraterAftermathPlume();
            }
        }

        private void BuildLightningArcs()
        {
            // 5 arcos grossos de alta voltagem chicoteando BEM FORA da coluna para máximo destaque em Fulgur!
            const int arcCount = 5;
            _lightningArcs = new LineRenderer[arcCount];
            Material addMat = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            for (int i = 0; i < arcCount; i++)
            {
                GameObject go = new GameObject($"Beam_LightningArc_{i}");
                go.transform.SetParent(transform, false);
                LineRenderer lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = false;
                lr.positionCount = 22;
                lr.startWidth = 0.48f;
                lr.endWidth = 0.22f;
                lr.sharedMaterial = addMat;
                lr.shadowCastingMode = ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.startColor = i % 2 == 0 ? new Color(2.6f, 2.35f, 0.35f, 1f) : new Color(0.45f, 2.15f, 2.95f, 1f);
                lr.endColor = i % 2 == 0 ? new Color(0.45f, 2.0f, 2.8f, 1f) : new Color(2.5f, 2.2f, 0.3f, 1f);
                lr.enabled = false;
                _lightningArcs[i] = lr;
            }
        }

        private void BuildPrismShards(Material crystalMat)
        {
            const int count = 14;
            _prismShards = new Transform[count];
            Mesh spikeMesh = ProceduralSpellMeshCache.GetCrystalSpikeMesh();
            for (int i = 0; i < count; i++)
            {
                GameObject go = new GameObject($"Beam_PrismShard_{i}");
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = spikeMesh;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = crystalMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                Color facetCol = Color.HSVToRGB((i / (float)count) % 1f, 0.65f, 1.0f);
                _mpb.Clear();
                _mpb.SetColor(BaseColorId, facetCol);
                _mpb.SetColor(RimColorId, facetCol * 2.4f);
                mr.SetPropertyBlock(_mpb);
                go.transform.localScale = Vector3.zero;
                _prismShards[i] = go.transform;
            }
        }

        private void BuildDynamicLight()
        {
            GameObject go = new GameObject("Beam_ImpactLight");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = Vector3.up * 2.5f;
            _impactLight = go.AddComponent<Light>();
            _impactLight.type = LightType.Point;
            _impactLight.color = _pal.LightColor;
            _impactLight.range = Mathf.Clamp(_shaftRadius * 9.5f, 18f, 36f);
            _impactLight.intensity = 0f;
            _impactLight.shadows = LightShadows.None;
        }

        private void TriggerBoomImpact()
        {
            // BOOM aos 0.56s: dupla onda de choque radial no solo + micro-shake na câmera!
            AnimeImpactFX.SpawnFlightMachRing(transform.position + Vector3.up * 0.25f, Vector3.up, _pal.BodyHdr * 1.4f, _shaftRadius * 4.2f);
            AnimeImpactFX.SpawnFlightMachRing(transform.position + Vector3.up * 0.65f, Vector3.up, _pal.CoreHdr * 1.2f, _shaftRadius * 2.8f);
            SpellCameraFeedback.LocalInstance?.TriggerKick(0.28f, 2.8f, 0.0f);
        }

        private void SpawnCraterAftermathPlume()
        {
            // Nuvem de calor/cinzas + faíscas subindo da cratera fumegante no encerramento!
            GameObject smoke = new GameObject("Beam_ShutdownCraterPlume");
            smoke.SetActive(false);
            smoke.transform.position = transform.position + Vector3.up * 0.35f;
            ParticleSystem ps = smoke.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 1.1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 2.1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 5.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.4f, 3.2f);
            main.startColor = new Color(0.22f, 0.20f, 0.22f, 0.55f);
            main.gravityModifier = -0.25f;
            main.maxParticles = 32;
            var em = ps.emission;
            em.rateOverTime = 22f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 12) });
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Circle;
            sh.radius = _shaftRadius * 1.6f;
            sh.rotation = new Vector3(-90f, 0f, 0f);
            ParticleSystemRenderer psr = smoke.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = SpellElementFlyweight.GetSharedSmokeMaterial();
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            smoke.SetActive(true);
            ps.Play(true);
            Destroy(smoke, 3.4f);

            // Faíscas residuais subindo
            GameObject sparks = new GameObject("Beam_ShutdownEmbers");
            sparks.SetActive(false);
            sparks.transform.position = transform.position + Vector3.up * 0.4f;
            ParticleSystem sps = sparks.AddComponent<ParticleSystem>();
            var sm = sps.main;
            sm.playOnAwake = false;
            sm.loop = false;
            sm.duration = 0.85f;
            sm.startLifetime = new ParticleSystem.MinMaxCurve(0.75f, 1.5f);
            sm.startSpeed = new ParticleSystem.MinMaxCurve(4f, 11f);
            sm.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.52f);
            sm.startColor = new Color(Mathf.Min(1f, _pal.BodyHdr.r), Mathf.Min(1f, _pal.BodyHdr.g), Mathf.Min(1f, _pal.BodyHdr.b), 0.92f);
            sm.maxParticles = 38;
            var sem = sps.emission;
            sem.rateOverTime = 28f;
            sem.SetBursts(new[] { new ParticleSystem.Burst(0f, 18) });
            var ssh = sps.shape;
            ssh.shapeType = ParticleSystemShapeType.Cone;
            ssh.radius = _shaftRadius * 1.4f;
            ssh.angle = 26f;
            ParticleSystemRenderer spsr = sparks.GetComponent<ParticleSystemRenderer>();
            spsr.sharedMaterial = TornadoVisualBuilder.GetSharedWindWispMaterial();
            spsr.renderMode = ParticleSystemRenderMode.Stretch;
            spsr.lengthScale = 2.8f;
            spsr.shadowCastingMode = ShadowCastingMode.Off;
            spsr.receiveShadows = false;
            sparks.SetActive(true);
            sps.Play(true);
            Destroy(sparks, 2.6f);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _age += dt;

            float coreWidthMult;
            float sheathWidthMult;
            float reveal01;
            float alpha;
            float surgeFlash;
            float crownScaleMult;
            float heatAlpha;
            float lightMult;

            if (_isShuttingDown)
            {
                _shutdownElapsed += dt;
                float sp = Mathf.Clamp01(_shutdownElapsed / _shutdownDur);

                // Fio vibrante afinando rapidamente até desaparecer!
                float flicker = 0.82f + 0.35f * Mathf.Sin(_age * 52f);
                coreWidthMult = Mathf.Lerp(1.0f, 0.02f, Mathf.Pow(sp, 0.65f)) * flicker;
                sheathWidthMult = Mathf.Lerp(1.0f, 0.01f, Mathf.Pow(sp, 0.45f));
                reveal01 = 1f;
                alpha = 1f - Mathf.SmoothStep(0.35f, 1.0f, sp);
                surgeFlash = (1f - sp) * 0.45f;
                crownScaleMult = Mathf.Lerp(1f, 0.05f, sp);
                heatAlpha = (1f - sp) * 0.7f;
                lightMult = (1f - sp) * 0.9f;

                // Anéis rúnicos + Selo Gigante no Topo desligam em sequência!
                UpdateShutdownRunes(sp);
                UpdateTopSkySeal(Mathf.Lerp(1f, 0.02f, Mathf.SmoothStep(0.25f, 1.0f, sp)), (1f - sp) * 3.0f, alpha * (1f - sp), surgeFlash);
            }
            else if (_age < BoomMoment)
            {
                // FASE 1 DO NASCIMENTO (0.00 -> 0.56s): Feixe-guia fino + círculos rúnicos + Selo no Topo carregando!
                float bp = Mathf.Clamp01(_age / BoomMoment);
                float guidePulse = 0.08f + 0.04f * Mathf.Sin(_age * 45f);
                coreWidthMult = guidePulse * Mathf.Lerp(0.6f, 1.35f, bp);
                sheathWidthMult = 0.001f;
                reveal01 = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(bp * 2.4f));
                alpha = Mathf.Clamp01(bp * 2.5f);
                surgeFlash = bp * bp * 1.1f;
                crownScaleMult = 0.001f;
                heatAlpha = bp * 0.35f;
                lightMult = bp * 0.65f;

                UpdateChargeRunes(bp);
                UpdateTopSkySeal(Mathf.SmoothStep(0.05f, 0.92f, bp), bp * 3.4f, bp * 0.35f, surgeFlash);
            }
            else if (_age < BirthDuration)
            {
                // FASE 2 DO NASCIMENTO (0.56 -> 0.75s): BOOM!! Explosão para largura colossal (overshoot 1.42x -> 1.0x)!
                if (!_boomFired)
                {
                    _boomFired = true;
                    TriggerBoomImpact();
                }
                float ep = Mathf.Clamp01((_age - BoomMoment) / (BirthDuration - BoomMoment));
                float boomCurve = ep < 0.35f
                    ? Mathf.Lerp(0.14f, 1.42f, ep / 0.35f)
                    : Mathf.Lerp(1.42f, 1.0f, (ep - 0.35f) / 0.65f);
                coreWidthMult = boomCurve;
                sheathWidthMult = boomCurve;
                reveal01 = 1f;
                alpha = 1f;
                surgeFlash = (1f - ep) * 1.85f;
                crownScaleMult = Mathf.Lerp(0.25f, 1.25f, ep);
                heatAlpha = Mathf.SmoothStep(0.35f, 1f, ep);
                lightMult = 1f + (1f - ep) * 1.8f;

                UpdateActiveRunes(1f + (1f - ep) * 0.45f);
                UpdateTopSkySeal(1f + (1f - ep) * 0.32f, 3.6f, 1f, surgeFlash);
            }
            else
            {
                // SUSTENTAÇÃO PODEROSA E VIVA
                float pulse = 1.0f + Mathf.Sin(_age * 22f) * 0.075f;
                coreWidthMult = pulse;
                sheathWidthMult = 1.0f + Mathf.Cos(_age * 16f) * 0.09f;
                reveal01 = 1f;
                alpha = 1f;
                surgeFlash = Mathf.Max(0f, Mathf.Sin(_age * 14f) * 0.12f);
                crownScaleMult = 1.0f + Mathf.Sin(_age * 11f) * 0.06f;
                heatAlpha = 1f;
                lightMult = 1f;

                UpdateActiveRunes(1f);
                UpdateTopSkySeal(1f + Mathf.Sin(_age * 4.5f) * 0.04f, 3.15f + Mathf.Sin(_age * 7f) * 0.35f, 1f, surgeFlash);
            }

            // Aplica escala & ciclo de vida às malhas 3D do Blender
            if (_coreTr != null)
            {
                float r = Mathf.Max(0.01f, _shaftRadius * coreWidthMult);
                _coreTr.localScale = new Vector3(r, _shaftHeight, r);
                _coreTr.Rotate(0f, 180f * dt, 0f, Space.Self);
                SetBeamLifecycle(_coreR, reveal01, alpha, surgeFlash);
            }
            if (_sheathTr != null)
            {
                float r = Mathf.Max(0.005f, _shaftRadius * sheathWidthMult);
                _sheathTr.localScale = new Vector3(r, _shaftHeight, r);
                _sheathTr.Rotate(0f, -240f * dt, 0f, Space.Self);
                SetBeamLifecycle(_sheathR, reveal01, alpha * (sheathWidthMult > 0.05f ? 1f : 0f), surgeFlash);
            }
            if (_ribbonsTr != null)
            {
                float r = Mathf.Max(0.005f, _shaftRadius * sheathWidthMult);
                _ribbonsTr.localScale = new Vector3(r, _shaftHeight, r);
                _ribbonsTr.Rotate(0f, 340f * dt, 0f, Space.Self);
                SetBeamLifecycle(_ribbonsR, reveal01, alpha * (sheathWidthMult > 0.05f ? 1f : 0f), surgeFlash);
            }
            if (_crownTr != null)
            {
                float cs = Mathf.Max(0.001f, _shaftRadius * 1.15f * crownScaleMult);
                _crownTr.localScale = new Vector3(cs, cs * 0.85f, cs);
                _crownTr.Rotate(0f, 130f * dt, 0f, Space.Self);
                SetBeamLifecycle(_crownR, crownScaleMult > 0.05f ? 1f : 0f, alpha * (crownScaleMult > 0.05f ? 1f : 0f), surgeFlash);
            }
            if (_heatR != null)
            {
                _heatR.GetPropertyBlock(_mpb);
                _mpb.SetFloat(AlphaFadeId, heatAlpha);
                _heatR.SetPropertyBlock(_mpb);
            }

            // Anéis aceleradores viajando ao longo do pilar (SURGO sobem / CADO descem!)
            UpdateAccelRings(dt, _boomFired && !_isShuttingDown ? alpha : 0f);

            // Arcos elétricos 3D (Fulgur)
            if (_lightningArcs != null)
                UpdateLightningArcs(dt, _boomFired && !_isShuttingDown);

            // Cristais prismáticos orbitando (Prisma)
            if (_prismShards != null)
                UpdatePrismShards(dt, _boomFired && !_isShuttingDown ? alpha : 0f);

            // Luz pulsante no chão
            if (_impactLight != null)
            {
                float flicker = 0.88f + 0.12f * Mathf.Sin(_age * 18f);
                _impactLight.intensity = 10.5f * flicker * lightMult;
            }

            // Grama GPU empurrada radialmente para fora pelo impacto do pilar!
            if (_boomFired && !_isShuttingDown)
            {
                _grassTimer -= dt;
                if (_grassTimer <= 0f)
                {
                    _grassTimer = 0.25f;
                    float tint = _pal.HasFlames ? 1f : 0f;
                    EnvironmentalReactionHub.RegisterField(transform.position, Mathf.Clamp(_shaftRadius * 5.2f, 9f, 22f), forceSign: 2.2f, tintType: tint, duration: 0.55f);
                }
            }
        }

        private void UpdateChargeRunes(float bp)
        {
            if (_runeTrs == null) return;
            for (int i = 0; i < _runeTrs.Length; i++)
            {
                if (_runeTrs[i] == null || _runeRends[i] == null) continue;
                float delay = i * 0.14f;
                float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((bp - delay) / (1f - delay)));
                float d = _runeDiams[i] * Mathf.Lerp(1.35f, 0.85f, t);
                _runeTrs[i].localScale = new Vector3(d, d, 1f);
                _runeRends[i].enabled = t > 0.02f;
                if (_runeRends[i].enabled)
                {
                    _runeRends[i].GetPropertyBlock(_mpb);
                    _mpb.SetFloat(IntensityId, t * 3.2f);
                    _runeRends[i].SetPropertyBlock(_mpb);
                }
            }
        }

        private void UpdateActiveRunes(float boost)
        {
            if (_runeTrs == null) return;
            for (int i = 0; i < _runeTrs.Length; i++)
            {
                if (_runeTrs[i] == null || _runeRends[i] == null) continue;
                float d = _runeDiams[i] * (1f + Mathf.Sin(_age * 6f + i) * 0.04f) * boost;
                _runeTrs[i].localScale = new Vector3(d, d, 1f);
                _runeRends[i].enabled = true;
                _runeRends[i].GetPropertyBlock(_mpb);
                _mpb.SetFloat(IntensityId, (2.8f + Mathf.Sin(_age * 8f + i) * 0.35f) * boost);
                _runeRends[i].SetPropertyBlock(_mpb);
            }
        }

        private void UpdateShutdownRunes(float sp)
        {
            if (_runeTrs == null) return;
            for (int i = 0; i < _runeTrs.Length; i++)
            {
                if (_runeTrs[i] == null || _runeRends[i] == null) continue;
                // Desligam sequencialmente um após o outro!
                float start = i * 0.18f;
                float localP = Mathf.Clamp01((sp - start) / 0.38f);
                float remain = 1f - Mathf.SmoothStep(0f, 1f, localP);
                float d = _runeDiams[i] * Mathf.Max(0.01f, remain);
                _runeTrs[i].localScale = new Vector3(d, d, 1f);
                _runeRends[i].enabled = remain > 0.02f;
                if (_runeRends[i].enabled)
                {
                    _runeRends[i].GetPropertyBlock(_mpb);
                    _mpb.SetFloat(IntensityId, remain * 2.8f);
                    _runeRends[i].SetPropertyBlock(_mpb);
                }
            }
        }

        private void UpdateAccelRings(float dt, float alpha)
        {
            if (_accelRings == null) return;
            float travelSpan = 48f;
            float speed = _pal.HasExtraRailRings ? 1.55f : 1.05f;
            for (int i = 0; i < _accelRings.Length; i++)
            {
                Transform tr = _accelRings[i];
                Renderer r = _accelRenderers[i];
                if (tr == null || r == null) continue;
                if (alpha <= 0.02f)
                {
                    tr.localScale = Vector3.zero;
                    continue;
                }
                float p = Mathf.Repeat(_age * speed + i / (float)_accelRings.Length, 1f);
                float y = _isCadoFromSky ? Mathf.Lerp(travelSpan, 0.5f, p) : Mathf.Lerp(0.5f, travelSpan, p);
                float ringS = _shaftRadius * Mathf.Lerp(0.85f, 1.55f, p);
                tr.localPosition = Vector3.up * y;
                tr.localScale = new Vector3(ringS, ringS * 0.9f, ringS);
                tr.Rotate(0f, 240f * dt * (i % 2 == 0 ? 1f : -1f), 0f, Space.Self);
                float fade = Mathf.Sin(p * Mathf.PI) * alpha;
                SetBeamLifecycle(r, 1f, fade, 0.3f);
            }
        }

        private void UpdateTopSkySeal(float scaleMult, float runeIntensity, float crownAlpha, float surgeFlash)
        {
            float s = Mathf.Max(0.001f, scaleMult);
            if (_topOuterTr != null)
            {
                float d = _topOuterDiam * s;
                _topOuterTr.localScale = new Vector3(d, d, 1f);
            }
            if (_topOuterR != null)
            {
                _topOuterR.enabled = runeIntensity > 0.02f;
                if (_topOuterR.enabled)
                {
                    _topOuterR.GetPropertyBlock(_mpb);
                    _mpb.SetFloat(IntensityId, runeIntensity);
                    _topOuterR.SetPropertyBlock(_mpb);
                }
            }
            if (_topInnerTr != null)
            {
                float d = _topInnerDiam * s;
                _topInnerTr.localScale = new Vector3(d, d, 1f);
            }
            if (_topInnerR != null)
            {
                _topInnerR.enabled = runeIntensity > 0.02f;
                if (_topInnerR.enabled)
                {
                    _topInnerR.GetPropertyBlock(_mpb);
                    _mpb.SetFloat(IntensityId, runeIntensity * 1.15f);
                    _topInnerR.SetPropertyBlock(_mpb);
                }
            }
            if (_topCrownTr != null)
            {
                float cs = Mathf.Max(0.001f, _shaftRadius * 1.85f * s);
                _topCrownTr.localScale = new Vector3(cs, cs * 1.15f, cs);
                _topCrownTr.Rotate(0f, -110f * Time.deltaTime, 0f, Space.Self);
                SetBeamLifecycle(_topCrownR, crownAlpha > 0.03f ? 1f : 0f, crownAlpha, surgeFlash);
            }
        }

        private void UpdateLightningArcs(float dt, bool active)
        {
            _lightningRefreshTimer -= dt;
            for (int i = 0; i < _lightningArcs.Length; i++)
            {
                LineRenderer lr = _lightningArcs[i];
                if (lr == null) continue;
                lr.enabled = active;
                if (!active || _lightningRefreshTimer > 0f) continue;

                // Arcos elétricos largos e selvagens chicoteando BEM FORA do pilar (1.6x a 3.6x do raio)!
                float baseAng = Random.Range(0f, Mathf.PI * 2f);
                int segs = lr.positionCount;
                for (int s = 0; s < segs; s++)
                {
                    float t = s / (float)(segs - 1);
                    float y = t * Mathf.Min(_shaftHeight, 76f);
                    float ang = baseAng + t * (5.5f + i * 1.2f) + Random.Range(-0.55f, 0.55f);
                    float rad = _shaftRadius * Random.Range(1.55f, 3.65f) * (t < 0.14f ? 1.55f : 1.0f);
                    lr.SetPosition(s, new Vector3(Mathf.Cos(ang) * rad, y, Mathf.Sin(ang) * rad));
                }
            }
            if (_lightningRefreshTimer <= 0f) _lightningRefreshTimer = 0.055f;

            // RAIOS RAMIFICADOS ALEATÓRIOS CHAMATIVOS saltando do pilar para o solo e para o céu ao redor!
            if (!active) return;
            _randomStrikeTimer -= dt;
            if (_randomStrikeTimer <= 0f)
            {
                _randomStrikeTimer = Random.Range(0.08f, 0.15f);
                SpawnRandomFulgurBranchBolt();
                if (Random.value < 0.55f) SpawnRandomFulgurBranchBolt();
            }
        }

        private void SpawnRandomFulgurBranchBolt()
        {
            bool strikeGround = Random.value < 0.65f;
            float startAng = Random.Range(0f, Mathf.PI * 2f);
            float startH = strikeGround ? Random.Range(8f, 38f) : Random.Range(6f, 58f);
            Vector3 startWorld = transform.position + new Vector3(Mathf.Cos(startAng) * _shaftRadius * 1.15f, startH, Mathf.Sin(startAng) * _shaftRadius * 1.15f);

            float outAng = startAng + Random.Range(-0.9f, 0.9f);
            float outDist = Random.Range(Mathf.Max(5.5f, _shaftRadius * 2.6f), Mathf.Max(13.5f, _shaftRadius * 5.8f));
            Vector3 endWorld;
            if (strikeGround)
            {
                Vector3 probe = transform.position + new Vector3(Mathf.Cos(outAng) * outDist, startH + 10f, Mathf.Sin(outAng) * outDist);
                endWorld = Physics.Raycast(probe, Vector3.down, out RaycastHit hit, startH + 35f, ~0, QueryTriggerInteraction.Ignore)
                    ? hit.point + Vector3.up * 0.12f
                    : new Vector3(probe.x, transform.position.y + 0.12f, probe.z);
            }
            else
            {
                endWorld = transform.position + new Vector3(Mathf.Cos(outAng) * outDist, startH + Random.Range(-10f, 18f), Mathf.Sin(outAng) * outDist);
            }

            Color colA = Random.value < 0.5f ? new Color(2.6f, 2.3f, 0.25f, 1f) : new Color(0.40f, 2.25f, 3.0f, 1f);
            Color colB = new Color(2.8f, 2.8f, 1.8f, 1f);
            Vector3 midForkPt = CreateJaggedBoltObject("Fulgur_RandomBolt", startWorld, endWorld, width: Random.Range(0.32f, 0.58f), jitter: 1.85f, colA, colB, duration: Random.Range(0.14f, 0.24f));

            // Ramificação secundária (galho do raio!) para silhueta elétrica cinematográfica
            Vector3 forkEnd = midForkPt + new Vector3(Random.Range(-5.5f, 5.5f), Random.Range(-5.5f, 3.5f), Random.Range(-5.5f, 5.5f));
            CreateJaggedBoltObject("Fulgur_RandomBoltFork", midForkPt, forkEnd, width: 0.20f, jitter: 1.1f, colB, colA, duration: 0.16f);

            if (strikeGround)
            {
                AnimeImpactFX.SpawnFlightMachRing(endWorld + Vector3.up * 0.15f, Vector3.up, colA * 1.3f, Random.Range(2.2f, 4.2f));
            }
        }

        private static Vector3 CreateJaggedBoltObject(string name, Vector3 a, Vector3 b, float width, float jitter, Color startCol, Color endCol, float duration)
        {
            GameObject go = new GameObject(name);
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            const int segs = 11;
            lr.positionCount = segs;
            lr.startWidth = width;
            lr.endWidth = width * 0.30f;
            lr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.startColor = startCol;
            lr.endColor = endCol;

            Vector3 midPt = Vector3.Lerp(a, b, 0.5f);
            for (int i = 0; i < segs; i++)
            {
                float t = i / (float)(segs - 1);
                Vector3 p = Vector3.Lerp(a, b, t);
                if (i > 0 && i < segs - 1)
                {
                    float env = Mathf.Sin(t * Mathf.PI);
                    p += Random.insideUnitSphere * (jitter * env);
                }
                lr.SetPosition(i, p);
                if (i == segs / 2) midPt = p;
            }
            Destroy(go, duration);
            return midPt;
        }

        private void UpdatePrismShards(float dt, float alpha)
        {
            for (int i = 0; i < _prismShards.Length; i++)
            {
                Transform sh = _prismShards[i];
                if (sh == null) continue;
                float ang = _age * (2.6f + (i % 3) * 0.5f) + (i / (float)_prismShards.Length) * Mathf.PI * 2f;
                float h = Mathf.Repeat(_age * 11f + i * 4.5f, 52f) + 1.5f;
                float rad = _shaftRadius * (1.85f + (i % 2) * 0.55f);
                sh.localPosition = new Vector3(Mathf.Cos(ang) * rad, h, Mathf.Sin(ang) * rad);
                sh.Rotate(0f, 340f * dt, 190f * dt, Space.Self);
                float vis = Mathf.Sin((h / 54f) * Mathf.PI) * alpha;
                sh.localScale = new Vector3(0.42f, 2.05f, 0.42f) * Mathf.Clamp01(vis * 1.5f);
            }
        }

        private void SetBeamLifecycle(Renderer r, float reveal01, float alpha, float surgeFlash)
        {
            if (r == null) return;
            r.GetPropertyBlock(_mpb);
            _mpb.SetVector(LifecycleParamsId, new Vector4(reveal01, alpha, surgeFlash, _flowDir));
            r.SetPropertyBlock(_mpb);
        }
    }

    /// <summary>
    /// Controlador em tempo real para o Feixe 3D Mirado de FLUX (PrismaticCuttingBeam / Railgun / Trident):
    /// atualiza posição, direção, comprimento exato do raycast e anéis aceleradores a cada frame!
    /// </summary>
    public sealed class AimedBeamHandle : MonoBehaviour
    {
        private static readonly int LifecycleParamsId = Shader.PropertyToID("_LifecycleParams");
        private static readonly int AlphaFadeId = Shader.PropertyToID("_AlphaFade");

        private BeamVisualBuilder.BeamPalette _pal;
        private float _baseRadius;
        private Transform _coreTr;
        private Renderer _coreR;
        private Transform _sheathTr;
        private Renderer _sheathR;
        private Transform _ribbonsTr;
        private Renderer _ribbonsR;
        private Transform _tipCrownTr;
        private Renderer _tipCrownR;
        private Transform _heatTr;
        private Renderer _heatR;
        private Transform[] _accelRings;
        private Renderer[] _accelRenderers;
        private Transform[] _muzzleRunes;
        private MaterialPropertyBlock _mpb;
        private float _age;

        private void OnEnable()
        {
            BeamVisualBuilder.RegisterActiveBeam(transform);
        }

        private void OnDisable()
        {
            BeamVisualBuilder.UnregisterActiveBeam(transform);
        }

        public void Initialize(
            BeamVisualBuilder.BeamPalette pal, float baseRadius,
            Transform coreTr, Renderer coreR,
            Transform sheathTr, Renderer sheathR,
            Transform ribbonsTr, Renderer ribbonsR,
            Transform tipCrownTr, Renderer tipCrownR,
            Transform heatTr, Renderer heatR,
            Transform[] accelRings, Renderer[] accelRenderers,
            Transform[] muzzleRunes)
        {
            _pal = pal;
            _baseRadius = baseRadius;
            _coreTr = coreTr; _coreR = coreR;
            _sheathTr = sheathTr; _sheathR = sheathR;
            _ribbonsTr = ribbonsTr; _ribbonsR = ribbonsR;
            _tipCrownTr = tipCrownTr; _tipCrownR = tipCrownR;
            _heatTr = heatTr; _heatR = heatR;
            _accelRings = accelRings; _accelRenderers = accelRenderers;
            _muzzleRunes = muzzleRunes;
            _mpb = new MaterialPropertyBlock();
        }

        public void UpdateAim(Vector3 origin, Vector3 dir, float length, float widthFade, float dt)
        {
            _age += dt;
            if (dir.sqrMagnitude < 0.0001f) dir = Vector3.forward;
            dir.Normalize();

            transform.position = origin;
            transform.rotation = ModularSpellVfxController.ComputeSafeLookRotation(dir);

            // Entrada rápida de carga -> BOOM nos primeiros 0.22s!
            float bootCurve = _age < 0.14f
                ? Mathf.Lerp(0.18f, 1.32f, _age / 0.14f)
                : (_age < 0.26f ? Mathf.Lerp(1.32f, 1.0f, (_age - 0.14f) / 0.12f) : 1.0f);
            float surgeFlash = _age < 0.24f ? (1f - _age / 0.24f) * 1.4f : 0f;
            float pulse = 1.0f + Mathf.Sin(_age * 26f) * 0.07f;
            float r = Mathf.Max(0.02f, _baseRadius * Mathf.Clamp01(widthFade) * bootCurve * pulse);
            float len = Mathf.Max(1.5f, length);
            float alpha = Mathf.Clamp01(widthFade * 1.25f);

            if (_coreTr != null)
            {
                _coreTr.localScale = new Vector3(r * 0.62f, len, r * 0.62f);
                _coreTr.Rotate(0f, 220f * dt, 0f, Space.Self);
                SetLife(_coreR, 1f, alpha, surgeFlash);
            }
            if (_sheathTr != null)
            {
                _sheathTr.localScale = new Vector3(r * 1.12f, len, r * 1.12f);
                _sheathTr.Rotate(0f, -260f * dt, 0f, Space.Self);
                SetLife(_sheathR, 1f, alpha, surgeFlash);
            }
            if (_ribbonsTr != null)
            {
                _ribbonsTr.localScale = new Vector3(r * 1.18f, len, r * 1.18f);
                _ribbonsTr.Rotate(0f, 380f * dt, 0f, Space.Self);
                SetLife(_ribbonsR, 1f, alpha, surgeFlash);
            }
            if (_heatTr != null && _heatR != null)
            {
                _heatTr.localScale = new Vector3(r * 1.65f, len, r * 1.65f);
                _heatR.GetPropertyBlock(_mpb);
                _mpb.SetFloat(AlphaFadeId, alpha * 0.85f);
                _heatR.SetPropertyBlock(_mpb);
            }
            if (_tipCrownTr != null)
            {
                _tipCrownTr.localPosition = Vector3.forward * len;
                float cs = r * 1.15f;
                _tipCrownTr.localScale = new Vector3(cs, cs * 0.8f, cs);
                _tipCrownTr.Rotate(0f, 220f * dt, 0f, Space.Self);
                SetLife(_tipCrownR, 1f, alpha, surgeFlash);
            }
            if (_accelRings != null)
            {
                float speed = _pal.HasExtraRailRings ? 2.4f : 1.6f;
                for (int i = 0; i < _accelRings.Length; i++)
                {
                    if (_accelRings[i] == null) continue;
                    float p = Mathf.Repeat(_age * speed + i / (float)_accelRings.Length, 1f);
                    _accelRings[i].localPosition = Vector3.up * (p * len);
                    float rs = r * Mathf.Lerp(0.9f, 1.45f, p);
                    _accelRings[i].localScale = new Vector3(rs, rs * 0.85f, rs);
                    _accelRings[i].Rotate(0f, 280f * dt * (i % 2 == 0 ? 1f : -1f), 0f, Space.Self);
                    SetLife(_accelRenderers[i], 1f, Mathf.Sin(p * Mathf.PI) * alpha, 0.25f);
                }
            }
            if (_muzzleRunes != null)
            {
                for (int i = 0; i < _muzzleRunes.Length; i++)
                {
                    if (_muzzleRunes[i] == null) continue;
                    float d = _baseRadius * (i == 0 ? 3.2f : 4.2f) * Mathf.Clamp01(widthFade);
                    _muzzleRunes[i].localScale = new Vector3(d, d, 1f);
                }
            }
        }

        private void SetLife(Renderer r, float reveal01, float alpha, float surgeFlash)
        {
            if (r == null) return;
            r.GetPropertyBlock(_mpb);
            _mpb.SetVector(LifecycleParamsId, new Vector4(reveal01, alpha, surgeFlash, 1f));
            r.SetPropertyBlock(_mpb);
        }
    }
}
