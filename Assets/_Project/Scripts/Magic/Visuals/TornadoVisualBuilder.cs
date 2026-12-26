using MagicWorld.Magic.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace MagicWorld.Magic.Visuals
{
    /// <summary>
    /// Construtor AAA de Tornados 3D (arquétipo Vortex) com as 5 malhas do Blender + Refração de Vento + Fitas Orgânicas + Spawn/Rope-Out Cinemático:
    /// - Fitas e partículas de vento orgânicas/soltas (Custom/MagicWorld/WindRibbonWisp — ZERO palitos retos e ZERO quadrados!).
    /// - Aparição progressiva em espiral via shader (_RevealParams): sobe tecendo do chão em SURGO ou desce das nuvens em CADO com sucção de poeira.
    /// - Dissipação cinemática (Rope-Out): a base descola do chão primeiro, o funil afina, desacelera e arremessa as rochas/detritos para fora em espiral aberta!
    /// 100% sharedMaterial + MaterialPropertyBlock (ZERO clonagem) e ShadowCastingMode.Off.
    /// </summary>
    public static class TornadoVisualBuilder
    {
        private static readonly int BodyColorId = Shader.PropertyToID("_BodyColor");
        private static readonly int StreakColorId = Shader.PropertyToID("_StreakColor");
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        private static readonly int ScrollParamsId = Shader.PropertyToID("_ScrollParams");
        private static readonly int SwayParamsId = Shader.PropertyToID("_SwayParams");
        private static readonly int RevealParamsId = Shader.PropertyToID("_RevealParams");
        private static readonly int RibbonModeId = Shader.PropertyToID("_RibbonMode");
        private static readonly int DistortionStrengthId = Shader.PropertyToID("_DistortionStrength");
        private static readonly int GlintColorId = Shader.PropertyToID("_GlintColor");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ShadowColorId = Shader.PropertyToID("_ShadowColor");
        private static readonly int CrackColorId = Shader.PropertyToID("_CrackColor");
        private static readonly int CrackIntensityId = Shader.PropertyToID("_CrackIntensity");
        private static readonly int SecondaryColorId = Shader.PropertyToID("_SecondaryColor");
        private static readonly int ScrollSpeedId = Shader.PropertyToID("_ScrollSpeed");
        private static readonly int AlphaFadeId = Shader.PropertyToID("_AlphaFade");

        private static Material _sharedTornadoMat;
        private static Material _sharedAirDistortionMat;
        private static Material _sharedWindWispMat;
        private static Material _sharedSolidRockMat;
        private static Material _sharedRingVortexMat;
        private static MaterialPropertyBlock _mpb;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _sharedTornadoMat = null;
            _sharedAirDistortionMat = null;
            _sharedWindWispMat = null;
            _sharedSolidRockMat = null;
            _sharedRingVortexMat = null;
            _mpb = null;
        }

        public static Material GetSharedTornadoMaterial()
        {
            if (_sharedTornadoMat == null)
            {
                Shader sh = Shader.Find("Custom/MagicWorld/StylizedTornadoVFX")
                    ?? Shader.Find("Custom/MagicWorld/VortexScroll")
                    ?? Shader.Find("Universal Render Pipeline/Unlit");
                _sharedTornadoMat = new Material(sh) { name = "MAT_StylizedTornadoVFX_Shared", enableInstancing = true };
            }
            return _sharedTornadoMat;
        }

        public static Material GetSharedAirDistortionMaterial()
        {
            if (_sharedAirDistortionMat == null)
            {
                Shader sh = Shader.Find("Custom/MagicWorld/TornadoAirDistortion");
                if (sh != null)
                    _sharedAirDistortionMat = new Material(sh) { name = "MAT_TornadoAirDistortion_Shared", enableInstancing = true };
            }
            return _sharedAirDistortionMat;
        }

        public static Material GetSharedWindWispMaterial()
        {
            if (_sharedWindWispMat == null)
            {
                Shader sh = Shader.Find("Custom/MagicWorld/WindRibbonWisp")
                    ?? Shader.Find("Universal Render Pipeline/Particles/Unlit");
                _sharedWindWispMat = new Material(sh) { name = "MAT_WindRibbonWisp_Shared", enableInstancing = true };
            }
            return _sharedWindWispMat;
        }

        private static Material GetSharedSolidRockMaterial()
        {
            if (_sharedSolidRockMat == null)
            {
                Shader sh = Shader.Find("Custom/MagicWorld/StylizedSolidSpell") ?? Shader.Find("Universal Render Pipeline/Lit");
                _sharedSolidRockMat = new Material(sh) { name = "MAT_TornadoDebrisRock_Shared", enableInstancing = true };
            }
            return _sharedSolidRockMat;
        }

        private static Material GetSharedRingVortexMaterial()
        {
            if (_sharedRingVortexMat == null)
            {
                Shader sh = Shader.Find("Custom/MagicWorld/VortexScroll") ?? Shader.Find("Universal Render Pipeline/Particles/Unlit");
                _sharedRingVortexMat = new Material(sh) { name = "MAT_TornadoWindRing_Shared", enableInstancing = true };
            }
            return _sharedRingVortexMat;
        }

        public sealed class TornadoParts
        {
            public Transform Core;
            public Transform OuterSwirl;
            public Transform Ribbons;
            public Transform BaseCloud;
            public Transform UpperCloud;
            public Transform AirDistortion;
            public TornadoDynamicAnimator DynamicAnimator;
        }

        public struct ElementMask
        {
            public bool HasFire;
            public bool HasUmbra;
            public bool HasBlackFire;
            public bool HasEarth;
            public bool HasWater;
            public bool HasIce;
            public bool HasLightOrLightning;
            public bool HasGravis;
            public bool IsDark;
        }

        public static TornadoParts BuildTornado(
            Transform root,
            ResolvedElementProfile profile,
            PentaSpec spec,
            float baseRadius,
            bool addGroundCircle = true,
            bool isCadoFromSky = false)
        {
            ElementMask mask = AnalyzeComposition(profile, spec);
            ResolvePalette(profile, spec, mask,
                out Color coreBody, out Color coreStreak, out Color coreRim,
                out Color outerBody, out Color ribbonBody, out Color ribbonStreak,
                out Color cloudBody, out Color cloudRim, out Color lightCol);

            SpellVfxLibrary lib = SpellVfxLibrary.Load();
            Mesh coreMesh = lib != null && lib.tornadoCoreMesh != null ? lib.tornadoCoreMesh : ProceduralSpellMeshCache.GetInvertedFunnelMesh();
            Mesh outerMesh = lib != null && lib.tornadoOuterSwirlMesh != null ? lib.tornadoOuterSwirlMesh : coreMesh;
            Mesh ribbonsMesh = lib != null && lib.tornadoRibbonsMesh != null ? lib.tornadoRibbonsMesh : null;
            Mesh baseCloudMesh = lib != null && lib.tornadoBaseCloudMesh != null ? lib.tornadoBaseCloudMesh : (lib != null && lib.blenderAccretionDiskMesh != null ? lib.blenderAccretionDiskMesh : ProceduralSpellMeshCache.GetAccretionDiskMesh());
            Mesh upperCloudMesh = lib != null && lib.tornadoUpperCloudMesh != null ? lib.tornadoUpperCloudMesh : null;

            Material tornadoMat = GetSharedTornadoMaterial();
            Material windWispMat = GetSharedWindWispMaterial();

            float widthScale = Mathf.Clamp(baseRadius * 0.24f, 0.72f, 1.85f);
            float heightScale = Mathf.Clamp(0.85f + baseRadius * 0.055f, 0.85f, 1.45f);
            Vector3 funnelScale = new Vector3(widthScale, heightScale, widthScale);
            float tornadoHeight = 17.5f * heightScale;
            float funnelMidRadius = Mathf.Clamp(baseRadius * 0.48f, 1.4f, 4.2f);

            var parts = new TornadoParts();

            // 1) Funil Principal (Core)
            GameObject coreGo = CreateMeshLayer(root, "Tornado_Core", coreMesh, Vector3.zero, funnelScale, tornadoMat);
            Renderer coreR = coreGo.GetComponent<Renderer>();
            ApplyTornadoMpb(coreR, coreBody, coreStreak, coreRim,
                spinSpeed: 3.2f, riseSpeed: 2.4f, twist: 3.1f, noiseScale: 3.8f,
                swayAmp: 0.44f, swaySpeed: 3.4f, cutout: mask.IsDark ? 0.14f : 0.22f, alphaScale: mask.IsDark ? 0.96f : 0.84f, mode: 0f);
            parts.Core = coreGo.transform;

            // 2) Envelope Externo Contra-Rotativo (OuterSwirl)
            GameObject outerGo = CreateMeshLayer(root, "Tornado_OuterSwirl", outerMesh, Vector3.zero, funnelScale, tornadoMat);
            Renderer outerR = outerGo.GetComponent<Renderer>();
            ApplyTornadoMpb(outerR, outerBody, coreRim, coreStreak,
                spinSpeed: -2.6f, riseSpeed: 2.9f, twist: -2.6f, noiseScale: 4.4f,
                swayAmp: 0.56f, swaySpeed: 2.9f, cutout: 0.30f, alphaScale: mask.HasBlackFire ? 0.78f : 0.58f, mode: 0f);
            parts.OuterSwirl = outerGo.transform;

            // 3) 5 Fitas Espirais de Vento / Fogo / Chamas Negras (com erosão mais solta!)
            Renderer ribbonsR = null;
            if (ribbonsMesh != null)
            {
                GameObject ribGo = CreateMeshLayer(root, "Tornado_SpiralRibbons", ribbonsMesh, Vector3.zero, funnelScale, tornadoMat);
                ribbonsR = ribGo.GetComponent<Renderer>();
                ApplyTornadoMpb(ribbonsR, ribbonBody, ribbonStreak, coreRim * 1.15f,
                    spinSpeed: 4.4f, riseSpeed: 3.5f, twist: 2.4f, noiseScale: 4.2f,
                    swayAmp: 0.62f, swaySpeed: 3.8f, cutout: 0.26f, alphaScale: 0.82f, mode: 1f);
                parts.Ribbons = ribGo.transform;
            }

            // 4) Colar de Poeira / Fumaça / Chamas na Base (Touchdown)
            GameObject baseGo = CreateMeshLayer(root, "Tornado_BaseCloud", baseCloudMesh, Vector3.up * 0.05f,
                new Vector3(widthScale * 1.18f, heightScale * 0.92f, widthScale * 1.18f), tornadoMat);
            Renderer baseR = baseGo.GetComponent<Renderer>();
            ApplyTornadoMpb(baseR, cloudBody, coreStreak * 0.75f, cloudRim,
                spinSpeed: 2.9f, riseSpeed: 1.6f, twist: 1.9f, noiseScale: 3.8f,
                swayAmp: 0.08f, swaySpeed: 2.5f, cutout: 0.22f, alphaScale: 0.84f, mode: 2f);
            parts.BaseCloud = baseGo.transform;

            // 5) Nuvem de Tempestade no Topo
            Renderer upperR = null;
            if (upperCloudMesh != null)
            {
                GameObject topGo = CreateMeshLayer(root, "Tornado_UpperCloud", upperCloudMesh, Vector3.zero, funnelScale, tornadoMat);
                upperR = topGo.GetComponent<Renderer>();
                ApplyTornadoMpb(upperR, cloudBody, coreStreak * 0.60f, cloudRim * 0.85f,
                    spinSpeed: 1.9f, riseSpeed: 1.0f, twist: 1.6f, noiseScale: 4.4f,
                    swayAmp: 0.36f, swaySpeed: 2.4f, cutout: 0.28f, alphaScale: 0.76f, mode: 2f);
                parts.UpperCloud = topGo.transform;
            }

            // 6) DISTORÇÃO REAL DE AR / VENTO AO REDOR DO FUNIL (Refração transparente via _CameraOpaqueTexture!)
            Renderer airR = null;
            Material airMat = GetSharedAirDistortionMaterial();
            if (airMat != null)
            {
                GameObject airGo = CreateMeshLayer(root, "Tornado_AirDistortion", outerMesh, Vector3.zero,
                    new Vector3(widthScale * 1.24f, heightScale * 1.04f, widthScale * 1.24f), airMat);
                airR = airGo.GetComponent<Renderer>();
                if (_mpb == null) _mpb = new MaterialPropertyBlock();
                _mpb.Clear();
                _mpb.SetFloat(DistortionStrengthId, 0.036f);
                _mpb.SetVector(ScrollParamsId, new Vector4(3.8f, 2.8f, 3.0f, 3.8f));
                _mpb.SetColor(GlintColorId, new Color(coreRim.r * 0.45f, coreRim.g * 0.45f, coreRim.b * 0.45f, 0.14f));
                _mpb.SetVector(SwayParamsId, new Vector4(0.54f, 3.1f, 0f, 0f));
                _mpb.SetVector(RevealParamsId, new Vector4(0f, 0.05f, 1f, 1f));
                airR.SetPropertyBlock(_mpb);
                parts.AirDistortion = airGo.transform;
            }

            // Círculo mágico sutil na base do tornado
            if (addGroundCircle)
            {
                Color circleCol = mask.HasBlackFire
                    ? new Color(0.58f, 0.08f, 0.26f)
                    : LuminousAoECircleBuilder.ResolveExactElementColor(profile, MagicElement.Ventus);
                LuminousAoECircleBuilder.CreateGroundMagicCircle(root, "TornadoGroundGlyph", baseRadius * 0.95f, circleCol, out _, intensity: mask.IsDark ? 1.9f : 2.3f);
            }

            // ==================== PARTÍCULAS ORGÂNICAS (ZERO PALITOS RETOS E ZERO QUADRADOS!) ====================

            // A1. Rajadas de VENTO macias e onduladas com WindRibbonWisp (substitui os antigos palitos brancos!)
            Color windCol = mask.HasBlackFire
                ? new Color(0.24f, 0.08f, 0.26f, 0.72f)
                : (mask.IsDark ? new Color(0.38f, 0.18f, 0.54f, 0.70f) : new Color(Mathf.Min(1f, coreRim.r * 0.65f + 0.35f), Mathf.Min(1f, coreRim.g * 0.65f + 0.35f), Mathf.Min(1f, coreRim.b * 0.65f + 0.35f), 0.64f));
            SpawnOrbitingParticles(root, "Tornado_WindWisps",
                windWispMat,
                baseRadius: funnelMidRadius * 0.85f, coneAngle: 18f, maxP: 75, rate: 42f,
                lifeMin: 0.65f, lifeMax: 1.20f, sizeMin: 0.48f, sizeMax: 1.15f,
                orbitalY: 9.2f, riseY: tornadoHeight * 0.58f, radial: 0.85f,
                startCol: windCol, endCol: new Color(windCol.r, windCol.g, windCol.b, 0f),
                stretched: true, lengthScale: 2.6f, turbulence: 1.35f);

            // A2. POEIRA RASTEIRA & NÉVOA girando ao redor da base
            Color dustBaseCol = mask.HasBlackFire ? new Color(0.09f, 0.04f, 0.08f, 0.65f)
                : (mask.HasIce ? new Color(0.76f, 0.92f, 1.0f, 0.52f)
                : (mask.HasWater ? new Color(0.66f, 0.86f, 0.98f, 0.50f)
                : new Color(0.56f, 0.48f, 0.36f, 0.52f)));
            SpawnOrbitingFireOrSmoke(root, "Tornado_GroundDustCollar",
                SpellElementFlyweight.GetSharedSmokeMaterial(),
                baseRadius: Mathf.Clamp(baseRadius * 0.74f, 2.2f, 6.2f), coneAngle: 26f, maxP: 65, rate: 32f,
                lifeMin: 0.95f, lifeMax: 1.75f, sizeMin: 1.05f, sizeMax: 2.45f,
                orbitalY: 6.2f, riseY: 2.5f, radial: 0.95f,
                cStart: dustBaseCol, cMid: dustBaseCol * 0.85f, cEnd: new Color(dustBaseCol.r, dustBaseCol.g, dustBaseCol.b, 0f));

            // A3. Poeira fina & névoa leve solta subindo em espiral (usa Smoke macio — ZERO quadradinhos brancos!)
            Color speckCol = mask.HasBlackFire ? new Color(0.88f, 0.22f, 0.08f, 0.72f)
                : (mask.HasFire ? new Color(1.0f, 0.65f, 0.16f, 0.74f)
                : (mask.HasIce ? new Color(0.82f, 0.96f, 1.0f, 0.62f)
                : new Color(0.66f, 0.74f, 0.58f, 0.54f)));
            SpawnOrbitingFireOrSmoke(root, "Tornado_FineDustAndMist",
                SpellElementFlyweight.GetSharedSmokeMaterial(),
                baseRadius: Mathf.Clamp(baseRadius * 0.70f, 1.8f, 5.4f), coneAngle: 23f, maxP: 68, rate: 36f,
                lifeMin: 1.05f, lifeMax: 2.05f, sizeMin: 0.32f, sizeMax: 0.85f,
                orbitalY: 8.2f, riseY: tornadoHeight * 0.46f, radial: 1.05f,
                cStart: speckCol, cMid: speckCol * 0.82f, cEnd: new Color(speckCol.r, speckCol.g, speckCol.b, 0f));

            // A4. NUVENS VOLUMOSAS GIRANDO NO TOPO
            Color upperPuffCol = new Color(cloudBody.r, cloudBody.g, cloudBody.b, mask.IsDark ? 0.82f : 0.56f);
            SpawnUpperStormPuffs(root, tornadoHeight * 0.92f, widthScale * 4.4f, upperPuffCol, cloudRim);

            // B. FOGO / CHAMAS RODANDO + BRASAS (Inferna, Purgatorium, Cometa, Incendium, Vorago)
            if (mask.HasFire || mask.HasBlackFire)
            {
                Color fireStart = mask.HasBlackFire ? new Color(0.92f, 0.16f, 0.06f, 0.92f) : new Color(1.00f, 0.66f, 0.12f, 0.94f);
                Color fireMid = mask.HasBlackFire ? new Color(0.28f, 0.02f, 0.14f, 0.88f) : new Color(1.00f, 0.22f, 0.04f, 0.82f);
                Color fireEnd = new Color(0.03f, 0.01f, 0.04f, 0f);

                SpawnOrbitingFireOrSmoke(root, "Tornado_OrbitingFlames",
                    SpellElementFlyweight.GetSharedFireMaterial(),
                    baseRadius: funnelMidRadius * 0.95f, coneAngle: 17f, maxP: 90, rate: 48f,
                    lifeMin: 0.80f, lifeMax: 1.45f, sizeMin: 0.72f, sizeMax: 1.75f,
                    orbitalY: 8.2f, riseY: tornadoHeight * 0.54f, radial: 0.65f,
                    cStart: fireStart, cMid: fireMid, cEnd: fireEnd);

                SpawnOrbitingParticles(root, "Tornado_FireEmbers",
                    windWispMat,
                    baseRadius: funnelMidRadius * 1.10f, coneAngle: 21f, maxP: 80, rate: 46f,
                    lifeMin: 0.90f, lifeMax: 1.75f, sizeMin: 0.16f, sizeMax: 0.38f,
                    orbitalY: 9.4f, riseY: tornadoHeight * 0.60f, radial: 1.05f,
                    startCol: mask.HasBlackFire ? new Color(1.0f, 0.30f, 0.08f, 1f) : new Color(1.0f, 0.85f, 0.25f, 1f),
                    endCol: new Color(0.85f, 0.10f, 0.04f, 0f),
                    stretched: true, lengthScale: 2.2f, turbulence: 1.5f);
            }

            // C. UMBRA / CHAMAS NEGRAS
            if (mask.HasUmbra || mask.HasBlackFire)
            {
                SpawnOrbitingFireOrSmoke(root, "Tornado_BlackFlamesSmoke",
                    SpellElementFlyweight.GetSharedSmokeMaterial(),
                    baseRadius: funnelMidRadius * 0.86f, coneAngle: 17f, maxP: 110, rate: 62f,
                    lifeMin: 0.95f, lifeMax: 1.80f, sizeMin: 1.35f, sizeMax: 3.10f,
                    orbitalY: -7.4f, riseY: tornadoHeight * 0.50f, radial: 0.58f,
                    cStart: new Color(0.02f, 0.005f, 0.04f, 0.96f),
                    cMid: mask.HasBlackFire ? new Color(0.10f, 0.01f, 0.12f, 0.90f) : new Color(0.08f, 0.02f, 0.16f, 0.86f),
                    cEnd: new Color(0.01f, 0.005f, 0.02f, 0f));
            }

            // D. TERRA / AREIA
            if (mask.HasEarth)
            {
                Color sandCol = mask.IsDark ? new Color(0.12f, 0.08f, 0.16f, 0.84f) : new Color(0.68f, 0.52f, 0.30f, 0.78f);
                SpawnOrbitingFireOrSmoke(root, "Tornado_SandDustSwirl",
                    SpellElementFlyweight.GetSharedSmokeMaterial(),
                    baseRadius: funnelMidRadius * 0.96f, coneAngle: 18f, maxP: 75, rate: 42f,
                    lifeMin: 1.0f, lifeMax: 1.85f, sizeMin: 1.25f, sizeMax: 2.75f,
                    orbitalY: 6.8f, riseY: tornadoHeight * 0.44f, radial: 0.72f,
                    cStart: sandCol, cMid: sandCol * 0.85f, cEnd: new Color(sandCol.r, sandCol.g, sandCol.b, 0f));
            }

            // E. ÁGUA / GELO
            if (mask.HasWater || mask.HasIce)
            {
                Color dropCol = mask.HasIce ? new Color(0.75f, 0.96f, 1.0f, 0.85f) : new Color(0.28f, 0.82f, 1.0f, 0.82f);
                SpawnOrbitingParticles(root, mask.HasIce ? "Tornado_IceShards" : "Tornado_WaterSpray",
                    windWispMat,
                    baseRadius: funnelMidRadius * 0.90f, coneAngle: 17f, maxP: 85, rate: 48f,
                    lifeMin: 0.80f, lifeMax: 1.45f, sizeMin: 0.35f, sizeMax: 0.82f,
                    orbitalY: 8.6f, riseY: tornadoHeight * 0.56f, radial: 0.75f,
                    startCol: dropCol, endCol: new Color(dropCol.r, dropCol.g, dropCol.b, 0f),
                    stretched: true, lengthScale: 2.4f, turbulence: 1.2f);
            }

            // F. LUX / RELÂMPAGO
            if (mask.HasLightOrLightning)
            {
                SpawnOrbitingParticles(root, "Tornado_SolarLightningSparks",
                    windWispMat,
                    baseRadius: funnelMidRadius * 0.95f, coneAngle: 16f, maxP: 70, rate: 42f,
                    lifeMin: 0.45f, lifeMax: 0.95f, sizeMin: 0.24f, sizeMax: 0.55f,
                    orbitalY: 11.4f, riseY: tornadoHeight * 0.65f, radial: 0.85f,
                    startCol: new Color(1.0f, 0.92f, 0.45f, 0.95f), endCol: new Color(0.55f, 0.92f, 1.0f, 0f),
                    stretched: true, lengthScale: 3.2f, turbulence: 1.6f);
            }

            // G. GRAVIS
            if (mask.HasGravis)
            {
                SpawnOrbitingParticles(root, "Tornado_GravityOrbitMotes",
                    windWispMat,
                    baseRadius: funnelMidRadius * 1.30f, coneAngle: 14f, maxP: 56, rate: 34f,
                    lifeMin: 0.85f, lifeMax: 1.45f, sizeMin: 0.28f, sizeMax: 0.62f,
                    orbitalY: -9.8f, riseY: tornadoHeight * 0.48f, radial: -1.7f,
                    startCol: new Color(0.62f, 0.38f, 1.0f, 0.88f), endCol: new Color(0.32f, 0.12f, 0.88f, 0f),
                    stretched: true, lengthScale: 2.6f, turbulence: 1.1f);
            }

            // ==================== COMPONENTE DINÂMICO: SPAWN ESPIRAL, ÓRBITAS SOLTAS & ROPE-OUT FINAL ====================
            TornadoDynamicAnimator dyn = root.gameObject.AddComponent<TornadoDynamicAnimator>();
            dyn.Initialize(
                mask, widthScale, heightScale, baseRadius, isCadoFromSky,
                coreStreak, coreRim, lightCol,
                GetSharedSolidRockMaterial(), GetSharedRingVortexMaterial(), windWispMat,
                coreR, outerR, ribbonsR, baseR, upperR, airR);
            parts.DynamicAnimator = dyn;

            return parts;
        }

        private static ElementMask AnalyzeComposition(ResolvedElementProfile profile, PentaSpec spec)
        {
            var m = new ElementMask();
            if (profile == null) return m;

            TripleCataclysm cat = profile.Cataclysm;
            ElementalFusion fus = profile.Fusion;
            MagicElement baseEl = profile.BaseElement;
            MagicElement third = profile.CatalystElement;

            m.HasFire = baseEl == MagicElement.Ignis || third == MagicElement.Ignis
                || fus == ElementalFusion.Inferna || fus == ElementalFusion.Cineris || fus == ElementalFusion.Vulcan || fus == ElementalFusion.Stella
                || cat == TripleCataclysm.Cineravortex || cat == TripleCataclysm.Ignisfera || cat == TripleCataclysm.Pyroclast
                || cat == TripleCataclysm.Hydroflare || cat == TripleCataclysm.Coronam || cat == TripleCataclysm.Supernova;

            m.HasUmbra = baseEl == MagicElement.Umbra || third == MagicElement.Umbra
                || fus == ElementalFusion.Cineris || fus == ElementalFusion.Vacuus || fus == ElementalFusion.Obside || fus == ElementalFusion.Nihil
                || cat == TripleCataclysm.Cineravortex || cat == TripleCataclysm.Desolatio || cat == TripleCataclysm.Voidstorm
                || cat == TripleCataclysm.Oblivion || cat == TripleCataclysm.Noxgelu || cat == TripleCataclysm.Noxfulgur;

            m.HasBlackFire = (m.HasFire && m.HasUmbra) || fus == ElementalFusion.Cineris || cat == TripleCataclysm.Cineravortex;

            m.HasEarth = baseEl == MagicElement.Terra || third == MagicElement.Terra
                || fus == ElementalFusion.Arena || fus == ElementalFusion.Seismos || fus == ElementalFusion.Obside || fus == ElementalFusion.Vulcan
                || cat == TripleCataclysm.Monolith || cat == TripleCataclysm.Pyroclast || cat == TripleCataclysm.Desolatio
                || cat == TripleCataclysm.Sirocco || cat == TripleCataclysm.Avalanche;

            m.HasIce = profile.FreezesTarget || fus == ElementalFusion.Glacies
                || cat == TripleCataclysm.Maelstrom || cat == TripleCataclysm.Aurora || cat == TripleCataclysm.Avalanche || cat == TripleCataclysm.Noxgelu;

            m.HasWater = (!m.HasIce) && (baseEl == MagicElement.Aqua || third == MagicElement.Aqua
                || fus == ElementalFusion.Abyssus || fus == ElementalFusion.Nebula
                || cat == TripleCataclysm.Tidalux || cat == TripleCataclysm.Hydroflare || cat == TripleCataclysm.Tempestas);

            m.HasLightOrLightning = baseEl == MagicElement.Lux || third == MagicElement.Lux || profile.ChainLightning
                || fus == ElementalFusion.Fulgur || fus == ElementalFusion.Solis || fus == ElementalFusion.Quasar
                || cat == TripleCataclysm.Sirocco || cat == TripleCataclysm.Aetherstorm || cat == TripleCataclysm.Tidalux;

            m.HasGravis = profile.PullsObjects || baseEl == MagicElement.Gravis || third == MagicElement.Gravis
                || fus == ElementalFusion.Vortex || fus == ElementalFusion.Abyssus || fus == ElementalFusion.Nihil
                || (spec != null && spec.HasLensing);

            m.IsDark = m.HasBlackFire || m.HasUmbra || (spec != null && spec.IsDarkStyle);
            return m;
        }

        private static void ResolvePalette(
            ResolvedElementProfile profile, PentaSpec spec, ElementMask mask,
            out Color coreBody, out Color coreStreak, out Color coreRim,
            out Color outerBody, out Color ribbonBody, out Color ribbonStreak,
            out Color cloudBody, out Color cloudRim, out Color lightCol)
        {
            Color prim = spec != null ? spec.PrimaryColor : (profile != null ? profile.PrimaryColor : new Color(0.36f, 0.94f, 0.72f));
            Color sec = spec != null ? spec.SecondaryColor : Color.white;

            if (mask.HasBlackFire)
            {
                coreBody = new Color(0.025f, 0.008f, 0.042f, 0.96f);
                coreStreak = new Color(0.85f, 0.08f, 0.14f, 1.0f);
                coreRim = new Color(1.55f, 0.16f, 0.08f, 1.0f);
                outerBody = new Color(0.03f, 0.008f, 0.055f, 0.86f);
                ribbonBody = new Color(0.03f, 0.008f, 0.045f, 0.94f);
                ribbonStreak = new Color(1.95f, 0.24f, 0.05f, 1.0f);
                cloudBody = new Color(0.025f, 0.008f, 0.040f, 0.95f);
                cloudRim = new Color(1.10f, 0.12f, 0.10f, 1.0f);
                lightCol = new Color(1.0f, 0.18f, 0.08f);
            }
            else if (mask.IsDark)
            {
                coreBody = new Color(0.06f, 0.03f, 0.12f, 0.94f);
                coreStreak = new Color(0.62f, 0.22f, 1.25f, 1.0f);
                coreRim = new Color(0.95f, 0.42f, 1.85f, 1.0f);
                outerBody = new Color(0.10f, 0.04f, 0.18f, 0.72f);
                ribbonBody = new Color(0.08f, 0.03f, 0.16f, 0.88f);
                ribbonStreak = new Color(1.10f, 0.45f, 2.00f, 1.0f);
                cloudBody = new Color(0.06f, 0.03f, 0.10f, 0.92f);
                cloudRim = new Color(0.75f, 0.28f, 1.45f, 1.0f);
                lightCol = new Color(0.55f, 0.18f, 1.0f);
            }
            else if (mask.HasFire)
            {
                coreBody = mask.HasEarth ? new Color(0.16f, 0.10f, 0.08f, 0.92f) : new Color(0.52f, 0.12f, 0.03f, 0.88f);
                coreStreak = new Color(2.25f, 0.72f, 0.10f, 1.0f);
                coreRim = new Color(2.50f, 1.15f, 0.22f, 1.0f);
                outerBody = new Color(0.85f, 0.24f, 0.04f, 0.54f);
                ribbonBody = new Color(0.95f, 0.28f, 0.05f, 0.86f);
                ribbonStreak = new Color(2.60f, 1.45f, 0.32f, 1.0f);
                cloudBody = mask.HasEarth ? new Color(0.14f, 0.10f, 0.08f, 0.90f) : new Color(0.24f, 0.07f, 0.04f, 0.85f);
                cloudRim = new Color(2.00f, 0.62f, 0.12f, 1.0f);
                lightCol = new Color(1.0f, 0.44f, 0.08f);
            }
            else if (mask.HasEarth && !mask.HasLightOrLightning)
            {
                coreBody = new Color(0.54f, 0.40f, 0.22f, 0.90f);
                coreStreak = new Color(1.15f, 0.88f, 0.48f, 1.0f);
                coreRim = new Color(1.25f, 1.02f, 0.62f, 1.0f);
                outerBody = new Color(0.48f, 0.36f, 0.20f, 0.60f);
                ribbonBody = new Color(0.64f, 0.48f, 0.26f, 0.82f);
                ribbonStreak = new Color(1.40f, 1.12f, 0.68f, 1.0f);
                cloudBody = new Color(0.42f, 0.30f, 0.18f, 0.88f);
                cloudRim = new Color(1.00f, 0.82f, 0.48f, 1.0f);
                lightCol = new Color(0.95f, 0.68f, 0.28f);
            }
            else if (mask.HasIce || mask.HasWater)
            {
                coreBody = mask.HasIce ? new Color(0.26f, 0.68f, 0.88f, 0.86f) : new Color(0.08f, 0.36f, 0.72f, 0.88f);
                coreStreak = mask.HasIce ? new Color(1.35f, 2.05f, 2.35f, 1.0f) : new Color(0.65f, 1.65f, 2.25f, 1.0f);
                coreRim = new Color(1.15f, 1.95f, 2.40f, 1.0f);
                outerBody = new Color(0.18f, 0.58f, 0.88f, 0.52f);
                ribbonBody = new Color(0.42f, 0.84f, 1.00f, 0.80f);
                ribbonStreak = new Color(1.55f, 2.15f, 2.45f, 1.0f);
                cloudBody = new Color(0.22f, 0.52f, 0.78f, 0.80f);
                cloudRim = new Color(1.05f, 1.75f, 2.20f, 1.0f);
                lightCol = mask.HasIce ? new Color(0.48f, 0.92f, 1.0f) : new Color(0.18f, 0.68f, 1.0f);
            }
            else
            {
                coreBody = new Color(prim.r * 0.44f, prim.g * 0.54f, prim.b * 0.54f, 0.76f);
                coreStreak = Color.Lerp(prim, Color.white, 0.48f) * 1.70f;
                coreRim = Color.Lerp(sec, Color.white, 0.38f) * 1.80f;
                outerBody = new Color(prim.r * 0.60f, prim.g * 0.70f, prim.b * 0.70f, 0.44f);
                ribbonBody = new Color(prim.r * 0.85f, prim.g * 0.92f, prim.b * 0.92f, 0.76f);
                ribbonStreak = Color.Lerp(prim, Color.white, 0.58f) * 2.00f;
                cloudBody = new Color(prim.r * 0.36f, prim.g * 0.44f, prim.b * 0.46f, 0.70f);
                cloudRim = coreStreak * 0.85f;
                lightCol = prim;
            }
        }

        private static GameObject CreateMeshLayer(Transform parent, string name, Mesh mesh, Vector3 localPos, Vector3 localScale, Material sharedMat)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = localScale;

            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = sharedMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        private static void ApplyTornadoMpb(
            Renderer r, Color bodyCol, Color streakCol, Color rimCol,
            float spinSpeed, float riseSpeed, float twist, float noiseScale,
            float swayAmp, float swaySpeed, float cutout, float alphaScale, float mode)
        {
            if (r == null) return;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            _mpb.Clear();
            _mpb.SetColor(BodyColorId, bodyCol);
            _mpb.SetColor(StreakColorId, streakCol);
            _mpb.SetColor(RimColorId, rimCol);
            _mpb.SetVector(ScrollParamsId, new Vector4(spinSpeed, riseSpeed, twist, noiseScale));
            _mpb.SetVector(SwayParamsId, new Vector4(swayAmp, swaySpeed, cutout, alphaScale));
            _mpb.SetVector(RevealParamsId, new Vector4(0f, 0.05f, 0f, 0.65f));
            _mpb.SetFloat(RibbonModeId, mode);
            r.SetPropertyBlock(_mpb);
        }

        private static void SpawnUpperStormPuffs(Transform parent, float topY, float cloudRadius, Color puffCol, Color rimCol)
        {
            GameObject go = new GameObject("Tornado_UpperCloudPuffs");
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, topY, 0f);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = 2.0f;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(3.4f, 6.2f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = puffCol;
            main.maxParticles = 48;

            var em = ps.emission;
            em.rateOverTime = 24f;

            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Donut;
            sh.radius = Mathf.Clamp(cloudRadius, 2.8f, 7.5f);
            sh.donutRadius = 1.45f;
            sh.rotation = new Vector3(90f, 0f, 0f);

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.orbitalY = 3.2f;
            vel.y = 0.65f;

            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            Gradient g = new Gradient();
            Color mid = Color.Lerp(puffCol, new Color(Mathf.Min(1f, rimCol.r), Mathf.Min(1f, rimCol.g), Mathf.Min(1f, rimCol.b), puffCol.a), 0.18f);
            g.SetKeys(
                new[] { new GradientColorKey(puffCol, 0f), new GradientColorKey(mid, 0.5f), new GradientColorKey(puffCol, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(puffCol.a, 0.25f), new GradientAlphaKey(puffCol.a * 0.7f, 0.7f), new GradientAlphaKey(0f, 1f) });
            colLife.color = g;

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = SpellElementFlyweight.GetSharedSmokeMaterial();
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;

            go.SetActive(true);
            ps.Play(true);
        }

        private static void SpawnOrbitingParticles(
            Transform parent, string name, Material sharedMat,
            float baseRadius, float coneAngle, int maxP, float rate,
            float lifeMin, float lifeMax, float sizeMin, float sizeMax,
            float orbitalY, float riseY, float radial,
            Color startCol, Color endCol, bool stretched, float lengthScale, float turbulence = 0f)
        {
            GameObject go = new GameObject(name);
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.up * 0.35f;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = 2.0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.9f);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startColor = startCol;
            main.maxParticles = maxP;

            var em = ps.emission;
            em.rateOverTime = rate;

            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.radius = Mathf.Max(0.45f, baseRadius);
            sh.radiusThickness = 0.32f;
            sh.angle = coneAngle;
            sh.rotation = new Vector3(-90f, 0f, 0f);

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.orbitalY = orbitalY;
            vel.y = riseY;
            vel.radial = radial;

            if (turbulence > 0.01f)
            {
                var noise = ps.noise;
                noise.enabled = true;
                noise.strength = turbulence;
                noise.frequency = 0.85f;
                noise.scrollSpeed = 1.4f;
                noise.octaveCount = 2;
            }

            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(startCol, 0f), new GradientColorKey(endCol, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(startCol.a, 0.16f), new GradientAlphaKey(0f, 1f) });
            colLife.color = g;

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = sharedMat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            if (stretched)
            {
                psr.renderMode = ParticleSystemRenderMode.Stretch;
                psr.lengthScale = lengthScale;
                psr.velocityScale = 0.06f;
            }

            go.SetActive(true);
            ps.Play(true);
        }

        private static void SpawnOrbitingFireOrSmoke(
            Transform parent, string name, Material sharedMat,
            float baseRadius, float coneAngle, int maxP, float rate,
            float lifeMin, float lifeMax, float sizeMin, float sizeMax,
            float orbitalY, float riseY, float radial,
            Color cStart, Color cMid, Color cEnd)
        {
            GameObject go = new GameObject(name);
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.up * 0.35f;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = 2.0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.9f);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = cStart;
            main.maxParticles = maxP;

            var em = ps.emission;
            em.rateOverTime = rate;

            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.radius = Mathf.Max(0.55f, baseRadius);
            sh.radiusThickness = 0.26f;
            sh.angle = coneAngle;
            sh.rotation = new Vector3(-90f, 0f, 0f);

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.orbitalY = orbitalY;
            vel.y = riseY;
            vel.radial = radial;

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.9f;
            noise.frequency = 0.65f;
            noise.scrollSpeed = 1.0f;

            var rotLife = ps.rotationOverLifetime;
            rotLife.enabled = true;
            rotLife.z = new ParticleSystem.MinMaxCurve(-2.5f, 2.5f);

            var sz = ps.sizeOverLifetime;
            sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.45f), new Keyframe(0.45f, 1.35f), new Keyframe(1f, 0.30f)));

            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(cStart, 0f), new GradientColorKey(cMid, 0.45f), new GradientColorKey(cEnd, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(cStart.a, 0.14f), new GradientAlphaKey(cMid.a, 0.58f), new GradientAlphaKey(0f, 1f) });
            colLife.color = g;

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = sharedMat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;

            go.SetActive(true);
            ps.Play(true);
        }

        internal static void ApplySolidRockMpb(Renderer r, Color baseCol, Color accentCol, float crack)
        {
            if (r == null) return;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            _mpb.Clear();
            _mpb.SetColor(BaseColorId, baseCol);
            _mpb.SetColor(ShadowColorId, baseCol * 0.4f);
            _mpb.SetColor(CrackColorId, accentCol);
            _mpb.SetFloat(CrackIntensityId, crack);
            _mpb.SetColor(RimColorId, accentCol);
            r.SetPropertyBlock(_mpb);
        }

        internal static void ApplyWindRingMpb(Renderer r, Color c1, Color c2, float alpha)
        {
            if (r == null) return;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            _mpb.Clear();
            _mpb.SetColor(BaseColorId, c1);
            _mpb.SetColor(SecondaryColorId, c2);
            _mpb.SetVector(ScrollSpeedId, new Vector4(3.2f, 0.4f, 0f, 0f));
            _mpb.SetFloat(AlphaFadeId, alpha);
            r.SetPropertyBlock(_mpb);
        }
    }

    /// <summary>
    /// Animador cinemático completo do Tornado 3D:
    /// 1) APARIÇÃO (0.72s): sucção radial de poeira/vento no chão -> funil tecido em espiral de baixo para cima (SURGO) ou descendo do céu (CADO)!
    /// 2) SUSTENTAÇÃO: 6 fitas de vento/fogo soltas com turbulência orgânica (WindRibbonWisp) + rochas 3D + anéis de pressão + raios + luz pulsante.
    /// 3) DISSIPAÇÃO / ROPE-OUT (0.90s): base descola do chão subindo pelo shader, funil afina e desacelera, e todas as pedras/poeira são
    ///    arremessadas para fora em espiral aberta com onda de vento final (zero corte seco!).
    /// </summary>
    public sealed class TornadoDynamicAnimator : MonoBehaviour
    {
        private const float SpawnDuration = 0.72f;
        private static readonly int RevealParamsId = Shader.PropertyToID("_RevealParams");

        private struct OrbitalStream
        {
            public Transform Tr;
            public TrailRenderer Trail;
            public float Phase;
            public float Progress;
            public float Speed;
            public float RadialBias;
            public float SpinDir;
            public float FlutterFreq;
            public float FlutterAmp;
        }

        private struct OrbitingRock
        {
            public Transform Tr;
            public Vector3 BaseScale;
            public float Angle;
            public float HeightFrac;
            public float RadialMult;
            public float AngSpeed;
            public Vector3 TumblingAxis;
            public Vector3 FlingVelocity;
        }

        private TornadoVisualBuilder.ElementMask _mask;
        private float _widthScale;
        private float _heightScale;
        private float _baseRadius;
        private float _tornadoHeight;
        private bool _isCadoFromSky;
        private Color _rimColor;

        private Renderer _coreR;
        private Renderer _outerR;
        private Renderer _ribbonsR;
        private Renderer _baseCloudR;
        private Renderer _upperCloudR;
        private Renderer _airDistortionR;
        private MaterialPropertyBlock _revealMpb;

        private OrbitalStream[] _streams;
        private OrbitingRock[] _rocks;
        private Transform[] _pressureRings;
        private float[] _ringProgress;
        private LineRenderer[] _lightningBolts;
        private float _lightningTimer;
        private Light _groundLight;
        private float _baseLightIntensity;
        private float _grassFieldTimer;
        private float _age;
        private bool _spawnBurstFired;

        private bool _isDissipating;
        private float _dissipateElapsed;
        private float _dissipateDuration = 0.90f;

        public float CurrentSpinMultiplier { get; private set; } = 0.35f;

        public void Initialize(
            TornadoVisualBuilder.ElementMask mask,
            float widthScale,
            float heightScale,
            float baseRadius,
            bool isCadoFromSky,
            Color streakCol,
            Color rimCol,
            Color lightCol,
            Material solidRockMat,
            Material ringVortexMat,
            Material windWispMat,
            Renderer coreR,
            Renderer outerR,
            Renderer ribbonsR,
            Renderer baseCloudR,
            Renderer upperCloudR,
            Renderer airDistortionR)
        {
            _mask = mask;
            _widthScale = widthScale;
            _heightScale = heightScale;
            _baseRadius = baseRadius;
            _tornadoHeight = 17.5f * heightScale;
            _isCadoFromSky = isCadoFromSky;
            _rimColor = rimCol;
            _coreR = coreR;
            _outerR = outerR;
            _ribbonsR = ribbonsR;
            _baseCloudR = baseCloudR;
            _upperCloudR = upperCloudR;
            _airDistortionR = airDistortionR;
            _revealMpb = new MaterialPropertyBlock();

            BuildOrbitalElementStreams(streakCol, rimCol, windWispMat);
            BuildOrbiting3DRocks(solidRockMat, rimCol);
            BuildRisingPressureRings(ringVortexMat, streakCol, rimCol);
            if (_mask.HasLightOrLightning)
                BuildHelicalLightningBolts(streakCol, rimCol);
            BuildPulsingGroundLight(lightCol);

            // Efeito imediato de sucção de nascimento no chão!
            SpawnBirthSuctionBurst(rimCol);
            ApplyShaderRevealState(0f, 0.04f, 0.1f, 0.65f, baseAlpha: 0.1f, upperAlpha: isCadoFromSky ? 0.5f : 0f);
        }

        /// <summary>
        /// Inicia a dissipação cinemática (Rope-Out): base descola do chão, funil afina e desacelera,
        /// partículas encerram emissão suavemente e as rochas são arremessadas para fora em espiral aberta!
        /// </summary>
        public void BeginDissipation(float duration = 0.90f)
        {
            if (_isDissipating) return;
            _isDissipating = true;
            _dissipateElapsed = 0f;
            _dissipateDuration = Mathf.Max(0.45f, duration);

            // Para emissão contínua de partículas (as já emitidas terminam de subir e sumir suavemente!)
            ParticleSystem[] pss = GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < pss.Length; i++)
            {
                if (pss[i] != null)
                    pss[i].Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }

            // Calcula velocidade de arremesso centrífugo para todas as rochas 3D que estavam orbitando!
            if (_rocks != null)
            {
                for (int i = 0; i < _rocks.Length; i++)
                {
                    OrbitingRock rk = _rocks[i];
                    if (rk.Tr == null) continue;
                    Vector3 pos = rk.Tr.localPosition;
                    Vector3 outHoriz = new Vector3(pos.x, 0f, pos.z);
                    if (outHoriz.sqrMagnitude < 0.01f) outHoriz = Vector3.right;
                    outHoriz.Normalize();
                    Vector3 tang = new Vector3(-outHoriz.z, 0f, outHoriz.x);
                    rk.FlingVelocity = outHoriz * Random.Range(9f, 16f) + tang * Random.Range(5f, 10f) + Vector3.up * Random.Range(3f, 8f);
                    _rocks[i] = rk;
                }
            }

            // Explosão suave de liberação de vento radial no chão!
            SpawnEndOutwardReleaseBurst();
        }

        private void SpawnBirthSuctionBurst(Color rimCol)
        {
            GameObject go = new GameObject("Tornado_BirthSuctionBurst");
            go.SetActive(false);
            go.transform.position = transform.position + Vector3.up * 0.35f;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.65f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.55f);
            main.startSpeed = 0.2f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.85f, 1.85f);
            Color c = _mask.HasBlackFire ? new Color(0.08f, 0.02f, 0.10f, 0.85f)
                : new Color(Mathf.Min(1f, rimCol.r * 0.7f + 0.3f), Mathf.Min(1f, rimCol.g * 0.7f + 0.3f), Mathf.Min(1f, rimCol.b * 0.7f + 0.3f), 0.58f);
            main.startColor = c;
            main.maxParticles = 42;

            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 34) });

            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Circle;
            sh.radius = Mathf.Clamp(_baseRadius * 1.15f, 3.5f, 9.5f);
            sh.radiusThickness = 0.25f;
            sh.rotation = new Vector3(-90f, 0f, 0f);

            // Puxa o vento e poeira rapidamente de fora PARA DENTRO girando!
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.radial = -13.5f;
            vel.orbitalY = 7.5f;
            vel.y = 2.8f;

            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(c, 0f), new GradientColorKey(c, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(c.a, 0.20f), new GradientAlphaKey(0f, 1f) });
            colLife.color = g;

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = SpellElementFlyweight.GetSharedSmokeMaterial();
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;

            go.SetActive(true);
            ps.Play(true);
            Destroy(go, 1.4f);
        }

        private void SpawnEndOutwardReleaseBurst()
        {
            AnimeImpactFX.SpawnFlightMachRing(transform.position + Vector3.up * 0.45f, Vector3.up, _rimColor * 1.4f, Mathf.Clamp(_baseRadius * 0.85f, 3.0f, 8.5f));

            GameObject go = new GameObject("Tornado_EndWindReleaseBurst");
            go.SetActive(false);
            go.transform.position = transform.position + Vector3.up * 1.4f;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.8f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 1.35f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(4.5f, 10.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.4f, 3.2f);
            Color c = _mask.HasBlackFire ? new Color(0.06f, 0.01f, 0.08f, 0.88f)
                : (_mask.HasFire ? new Color(1.0f, 0.45f, 0.12f, 0.72f)
                : new Color(0.80f, 0.92f, 0.90f, 0.55f));
            main.startColor = c;
            main.maxParticles = 45;

            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 36) });

            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Circle;
            sh.radius = Mathf.Clamp(_baseRadius * 0.45f, 1.2f, 3.8f);
            sh.rotation = new Vector3(-90f, 0f, 0f);

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.radial = 9.5f;
            vel.orbitalY = 4.2f;
            vel.y = 3.2f;

            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(c, 0f), new GradientColorKey(c, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(c.a, 0.15f), new GradientAlphaKey(0f, 1f) });
            colLife.color = g;

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = SpellElementFlyweight.GetSharedSmokeMaterial();
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;

            go.SetActive(true);
            ps.Play(true);
            Destroy(go, 2.2f);
        }

        private void BuildOrbitalElementStreams(Color streakCol, Color rimCol, Material windWispMat)
        {
            const int count = 6;
            _streams = new OrbitalStream[count];

            Material fireTrailMat = SpellElementFlyweight.GetSharedFireMaterial();
            Material smokeTrailMat = SpellElementFlyweight.GetSharedSmokeMaterial();

            AnimationCurve organicWidthCurve = new AnimationCurve(
                new Keyframe(0.00f, 0.12f),
                new Keyframe(0.18f, 1.00f),
                new Keyframe(0.65f, 0.58f),
                new Keyframe(1.00f, 0.00f));

            for (int i = 0; i < count; i++)
            {
                GameObject go = new GameObject($"Tornado_ElementOrbiter_{i}");
                go.transform.SetParent(transform, false);

                TrailRenderer tr = go.AddComponent<TrailRenderer>();
                tr.shadowCastingMode = ShadowCastingMode.Off;
                tr.receiveShadows = false;
                tr.numCapVertices = 0;
                tr.minVertexDistance = 0.26f;
                tr.widthCurve = organicWidthCurve;

                if (_mask.HasBlackFire)
                {
                    bool isBlackBand = (i % 2 == 0);
                    tr.sharedMaterial = isBlackBand ? smokeTrailMat : fireTrailMat;
                    tr.time = isBlackBand ? 0.55f : 0.48f;
                    tr.widthMultiplier = isBlackBand ? 1.25f : 0.85f;
                    tr.startColor = isBlackBand ? new Color(0.03f, 0.008f, 0.05f, 0.96f) : new Color(1.0f, 0.26f, 0.06f, 0.94f);
                    tr.endColor = isBlackBand ? new Color(0.02f, 0.005f, 0.04f, 0f) : new Color(0.32f, 0.02f, 0.14f, 0f);
                }
                else if (_mask.HasFire)
                {
                    tr.sharedMaterial = fireTrailMat;
                    tr.time = 0.50f;
                    tr.widthMultiplier = 0.98f;
                    tr.startColor = new Color(1.0f, 0.78f, 0.18f, 0.95f);
                    tr.endColor = new Color(1.0f, 0.16f, 0.02f, 0f);
                }
                else if (_mask.HasEarth)
                {
                    tr.sharedMaterial = smokeTrailMat;
                    tr.time = 0.54f;
                    tr.widthMultiplier = 1.05f;
                    tr.startColor = _mask.IsDark ? new Color(0.14f, 0.08f, 0.22f, 0.85f) : new Color(0.66f, 0.50f, 0.28f, 0.80f);
                    tr.endColor = new Color(0.42f, 0.32f, 0.18f, 0f);
                }
                else
                {
                    // Vento / Água / Gelo / Luz / Gravis: usa WindRibbonWisp (ondulado, solto e desfiado — ZERO fita reta dura!)
                    tr.sharedMaterial = windWispMat;
                    tr.time = 0.46f;
                    tr.widthMultiplier = _mask.HasIce || _mask.HasWater ? 0.88f : 0.96f;
                    Color wCol = _mask.HasIce ? new Color(0.80f, 0.97f, 1.0f, 0.78f)
                        : (_mask.HasWater ? new Color(0.28f, 0.84f, 1.0f, 0.76f)
                        : new Color(Mathf.Min(1f, rimCol.r * 0.6f + 0.4f), Mathf.Min(1f, rimCol.g * 0.6f + 0.4f), Mathf.Min(1f, rimCol.b * 0.6f + 0.4f), 0.62f));
                    tr.startColor = wCol;
                    tr.endColor = new Color(streakCol.r, streakCol.g, streakCol.b, 0f);
                }

                float startProg = i / (float)count;
                _streams[i] = new OrbitalStream
                {
                    Tr = go.transform,
                    Trail = tr,
                    Phase = (i / (float)count) * Mathf.PI * 2f + Random.Range(-0.4f, 0.4f),
                    Progress = startProg,
                    Speed = 0.36f + (i % 3) * 0.11f,
                    RadialBias = 1.24f + (i % 3) * 0.22f,
                    SpinDir = (i % 3 == 0 && _mask.HasBlackFire) ? -1f : 1f,
                    FlutterFreq = 4.2f + i * 1.15f,
                    FlutterAmp = 0.45f + (i % 2) * 0.35f
                };

                go.transform.localPosition = EvaluateFunnelOrbit(startProg, _streams[i].Phase, _streams[i].RadialBias);
                tr.Clear();
            }
        }

        private void BuildOrbiting3DRocks(Material solidRockMat, Color rimCol)
        {
            int rockCount = _mask.HasEarth ? 14 : 10;
            _rocks = new OrbitingRock[rockCount];

            Color rockCol = _mask.HasBlackFire || _mask.IsDark ? new Color(0.14f, 0.08f, 0.18f, 1f)
                : (_mask.HasIce ? new Color(0.62f, 0.90f, 1.0f, 1f) : new Color(0.46f, 0.36f, 0.24f, 1f));
            float crack = _mask.HasFire || _mask.HasBlackFire ? 0.85f : 0.20f;

            for (int i = 0; i < rockCount; i++)
            {
                GameObject rock = GameObject.CreatePrimitive(PrimitiveType.Cube);
                rock.name = $"Tornado_OrbitDebris_{i}";
                Destroy(rock.GetComponent<Collider>());
                rock.transform.SetParent(transform, false);

                float sz = _mask.HasEarth ? Random.Range(0.45f, 1.05f) : Random.Range(0.16f, 0.34f);
                Vector3 sc = new Vector3(sz * Random.Range(0.75f, 1.35f), sz * Random.Range(0.65f, 1.25f), sz * Random.Range(0.75f, 1.35f));
                rock.transform.localScale = Vector3.zero; // Cresce junto com o spawn do tornado!
                rock.transform.localRotation = Random.rotation;

                MeshRenderer mr = rock.GetComponent<MeshRenderer>();
                mr.sharedMaterial = solidRockMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                TornadoVisualBuilder.ApplySolidRockMpb(mr, rockCol, rimCol, crack);

                _rocks[i] = new OrbitingRock
                {
                    Tr = rock.transform,
                    BaseScale = sc,
                    Angle = (i / (float)rockCount) * Mathf.PI * 2f + Random.Range(-0.2f, 0.2f),
                    HeightFrac = Random.Range(0.06f, 0.82f),
                    RadialMult = Random.Range(1.25f, 1.85f),
                    AngSpeed = Random.Range(4.2f, 7.6f),
                    TumblingAxis = Random.onUnitSphere
                };
            }
        }

        private void BuildRisingPressureRings(Material ringVortexMat, Color streakCol, Color rimCol)
        {
            const int ringCount = 3;
            _pressureRings = new Transform[ringCount];
            _ringProgress = new float[ringCount];
            Mesh diskMesh = ProceduralSpellMeshCache.GetAccretionDiskMesh();

            Color rColA = _mask.HasBlackFire ? new Color(0.18f, 0.02f, 0.08f, 1f) : streakCol * 0.72f;
            Color rColB = _mask.HasBlackFire ? new Color(1.55f, 0.20f, 0.08f, 1f) : Color.Lerp(rimCol, Color.white, 0.30f);

            for (int i = 0; i < ringCount; i++)
            {
                GameObject ring = new GameObject($"Tornado_WindPressureRing_{i}");
                ring.transform.SetParent(transform, false);
                ring.AddComponent<MeshFilter>().sharedMesh = diskMesh;
                MeshRenderer mr = ring.AddComponent<MeshRenderer>();
                mr.sharedMaterial = ringVortexMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                TornadoVisualBuilder.ApplyWindRingMpb(mr, rColA, rColB, alpha: 0.34f);

                _pressureRings[i] = ring.transform;
                _ringProgress[i] = i / (float)ringCount;
            }
        }

        private void BuildHelicalLightningBolts(Color streakCol, Color rimCol)
        {
            const int boltCount = 3;
            _lightningBolts = new LineRenderer[boltCount];
            Material addMat = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);

            for (int i = 0; i < boltCount; i++)
            {
                GameObject go = new GameObject($"Tornado_LightningArc_{i}");
                go.transform.SetParent(transform, false);
                LineRenderer lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = false;
                lr.positionCount = 14;
                lr.startWidth = 0.22f;
                lr.endWidth = 0.09f;
                lr.sharedMaterial = addMat;
                lr.startColor = Color.Lerp(streakCol, Color.white, 0.6f) * 1.9f;
                lr.endColor = rimCol * 1.8f;
                lr.shadowCastingMode = ShadowCastingMode.Off;
                _lightningBolts[i] = lr;
            }
            RefreshLightningBolts();
        }

        private void BuildPulsingGroundLight(Color lightCol)
        {
            GameObject lGo = new GameObject("Tornado_DynamicLight");
            lGo.transform.SetParent(transform, false);
            lGo.transform.localPosition = new Vector3(0f, 2.8f, 0f);
            _groundLight = lGo.AddComponent<Light>();
            _groundLight.type = LightType.Point;
            _groundLight.color = lightCol;
            _groundLight.range = Mathf.Clamp(_baseRadius * 2.4f, 10f, 22f);
            _baseLightIntensity = _mask.HasFire || _mask.HasBlackFire || _mask.HasLightOrLightning ? 5.2f : 3.2f;
            _groundLight.intensity = 0f;
            _groundLight.shadows = LightShadows.None;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _age += dt;

            float lifeEnvelope;
            if (_isDissipating)
            {
                _dissipateElapsed += dt;
                float dp = Mathf.Clamp01(_dissipateElapsed / _dissipateDuration);
                lifeEnvelope = 1f - dp;
                CurrentSpinMultiplier = Mathf.Lerp(1.0f, 0.22f, dp);

                // ROPE-OUT: a base descola do chão subindo (minH: 0 -> 1.12), cintura afina (pinch: 1 -> 0.25) e dissolve suavemente!
                float minH = Mathf.SmoothStep(0f, 1.12f, Mathf.Clamp01(dp * 1.15f));
                float alpha = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((dp - 0.15f) / 0.85f));
                float pinch = Mathf.Lerp(1.0f, 0.26f, dp);
                float baseAlpha = 1f - Mathf.Clamp01(dp / 0.42f);
                float upperAlpha = 1f - Mathf.Clamp01((dp - 0.35f) / 0.65f);
                ApplyShaderRevealState(minH, 1.05f, alpha, pinch, baseAlpha, upperAlpha);
            }
            else if (_age < SpawnDuration)
            {
                float sp = Mathf.Clamp01(_age / SpawnDuration);
                float eased = Mathf.SmoothStep(0f, 1f, sp);
                lifeEnvelope = eased;
                CurrentSpinMultiplier = Mathf.Lerp(0.35f, 1.0f, eased);

                if (_isCadoFromSky)
                {
                    // CADO: desce das nuvens até tocar o chão e estoura anel de touchdown!
                    float minH = Mathf.Lerp(1.02f, -0.05f, Mathf.Clamp01(sp / 0.82f));
                    float upperA = Mathf.Clamp01(sp / 0.30f);
                    float baseA = Mathf.Clamp01((sp - 0.62f) / 0.38f);
                    ApplyShaderRevealState(minH, 1.05f, Mathf.Clamp01(sp * 2.2f), Mathf.Lerp(0.55f, 1.0f, eased), baseA, upperA);
                    if (!_spawnBurstFired && sp >= 0.76f)
                    {
                        _spawnBurstFired = true;
                        AnimeImpactFX.SpawnFlightMachRing(transform.position + Vector3.up * 0.35f, Vector3.up, _rimColor * 1.6f, Mathf.Clamp(_baseRadius * 0.78f, 2.8f, 7.5f));
                    }
                }
                else
                {
                    // SURGO: colar da base acelera primeiro -> funil sobe tecendo em espiral do chão ao céu -> nuvem do topo condensa!
                    float baseA = Mathf.Clamp01(sp / 0.32f);
                    float maxH = Mathf.Lerp(0.02f, 1.08f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((sp - 0.08f) / 0.78f)));
                    float upperA = Mathf.Clamp01((sp - 0.52f) / 0.48f);
                    ApplyShaderRevealState(-0.04f, maxH, Mathf.Clamp01(sp * 2.4f), Mathf.Lerp(0.58f, 1.0f, eased), baseA, upperA);
                    if (!_spawnBurstFired && sp >= 0.24f)
                    {
                        _spawnBurstFired = true;
                        AnimeImpactFX.SpawnFlightMachRing(transform.position + Vector3.up * 0.35f, Vector3.up, _rimColor * 1.5f, Mathf.Clamp(_baseRadius * 0.72f, 2.5f, 7.0f));
                    }
                }
            }
            else
            {
                lifeEnvelope = 1f;
                CurrentSpinMultiplier = 1f;
                ApplyShaderRevealState(-0.04f, 1.08f, 1.0f, 1.0f, 1.0f, 1.0f);
            }

            // 1) Atualiza as 6 Serpentes/Fitas de Vento/Fogo com turbulência solta e natural!
            if (_streams != null)
            {
                for (int i = 0; i < _streams.Length; i++)
                {
                    OrbitalStream s = _streams[i];
                    if (s.Tr == null) continue;
                    if (_isDissipating)
                    {
                        if (s.Trail != null) s.Trail.emitting = false;
                        continue;
                    }
                    s.Progress += s.Speed * CurrentSpinMultiplier * dt;
                    if (s.Progress >= 1f)
                    {
                        s.Progress -= 1f;
                        s.Phase = Random.Range(0f, Mathf.PI * 2f);
                        s.Tr.localPosition = EvaluateTurbulentOrbit(s, s.Progress, s.Phase);
                        if (s.Trail != null) s.Trail.Clear();
                    }
                    else
                    {
                        float angle = s.Phase + s.SpinDir * (s.Progress * Mathf.PI * 2f * 3.1f + _age * 3.5f);
                        s.Tr.localPosition = EvaluateTurbulentOrbit(s, s.Progress, angle);
                        if (s.Trail != null) s.Trail.emitting = _age > 0.18f && s.Progress <= Mathf.Clamp01((_age - 0.10f) / (SpawnDuration * 0.85f) + 0.1f);
                    }
                    _streams[i] = s;
                }
            }

            // 2) Pedrinhas/Rochas 3D: giram em órbita durante a skill e são ARREMESSADAS PARA FORA na dissipação!
            if (_rocks != null)
            {
                for (int i = 0; i < _rocks.Length; i++)
                {
                    OrbitingRock rk = _rocks[i];
                    if (rk.Tr == null) continue;
                    if (_isDissipating)
                    {
                        rk.FlingVelocity += Vector3.down * (14f * dt);
                        rk.Tr.localPosition += rk.FlingVelocity * dt;
                        rk.Tr.localScale = rk.BaseScale * Mathf.Clamp01(lifeEnvelope * 1.25f);
                        rk.Tr.Rotate(rk.TumblingAxis, 420f * dt, Space.Self);
                    }
                    else
                    {
                        rk.Angle += rk.AngSpeed * CurrentSpinMultiplier * dt;
                        rk.HeightFrac += 0.24f * CurrentSpinMultiplier * dt;
                        if (rk.HeightFrac > 0.88f) rk.HeightFrac = 0.05f;
                        rk.Tr.localPosition = EvaluateFunnelOrbit(rk.HeightFrac, rk.Angle, rk.RadialMult);
                        rk.Tr.localScale = rk.BaseScale * lifeEnvelope;
                        rk.Tr.Rotate(rk.TumblingAxis, 290f * dt, Space.Self);
                    }
                    _rocks[i] = rk;
                }
            }

            // 3) Anéis de pressão de vento subindo pela parede do funil!
            if (_pressureRings != null)
            {
                for (int i = 0; i < _pressureRings.Length; i++)
                {
                    if (_pressureRings[i] == null) continue;
                    _ringProgress[i] += 0.85f * CurrentSpinMultiplier * dt;
                    if (_ringProgress[i] >= 1f) _ringProgress[i] -= 1f;
                    float t = _ringProgress[i];
                    float y = t * (_tornadoHeight * 0.86f) + 0.35f;
                    float r = ComputeFunnelRadiusAt(t) * 0.54f * lifeEnvelope;
                    _pressureRings[i].localPosition = new Vector3(0f, y, 0f);
                    _pressureRings[i].localScale = new Vector3(r, r, r);
                    _pressureRings[i].Rotate(0f, 380f * dt, 0f, Space.Self);
                }
            }

            // 4) Arcos elétricos helicoidais
            if (_lightningBolts != null)
            {
                if (_isDissipating)
                {
                    for (int b = 0; b < _lightningBolts.Length; b++)
                        if (_lightningBolts[b] != null) _lightningBolts[b].enabled = false;
                }
                else
                {
                    _lightningTimer -= dt;
                    if (_lightningTimer <= 0f)
                    {
                        _lightningTimer = 0.085f;
                        RefreshLightningBolts();
                    }
                }
            }

            // 5) Luz dinâmica pulsante no chão acompanhando spawn & dissipação
            if (_groundLight != null)
            {
                float flicker = 0.84f + 0.16f * Mathf.Sin(_age * 16f) + 0.10f * Mathf.Cos(_age * 27f);
                _groundLight.intensity = _baseLightIntensity * flicker * lifeEnvelope;
            }

            // 6) Campo GPU puxando a grama ao redor da base
            if (!_isDissipating)
            {
                _grassFieldTimer -= dt;
                if (_grassFieldTimer <= 0f)
                {
                    _grassFieldTimer = 0.28f;
                    float tint = _mask.HasFire || _mask.HasBlackFire ? 1f : (_mask.HasIce ? 2f : (_mask.IsDark ? 4f : 0f));
                    EnvironmentalReactionHub.RegisterField(transform.position, Mathf.Clamp(_baseRadius * 2.0f, 8f, 22f), forceSign: -1.65f, tintType: tint, duration: 0.55f);
                }
            }
        }

        private void ApplyShaderRevealState(float minH, float maxH, float alpha, float pinch, float baseAlpha, float upperAlpha)
        {
            SetRevealOnRenderer(_coreR, minH, maxH, alpha, pinch);
            SetRevealOnRenderer(_outerR, minH, maxH, alpha, pinch);
            SetRevealOnRenderer(_ribbonsR, minH, maxH, alpha, pinch);
            SetRevealOnRenderer(_airDistortionR, minH, maxH, alpha, 1f);
            SetRevealOnRenderer(_baseCloudR, 0f, 1.1f, baseAlpha, 1f);
            SetRevealOnRenderer(_upperCloudR, 0f, 1.1f, upperAlpha, 1f);
        }

        private void SetRevealOnRenderer(Renderer r, float minH, float maxH, float alpha, float pinch)
        {
            if (r == null) return;
            r.GetPropertyBlock(_revealMpb);
            _revealMpb.SetVector(RevealParamsId, new Vector4(minH, maxH, alpha, pinch));
            r.SetPropertyBlock(_revealMpb);
        }

        private Vector3 EvaluateTurbulentOrbit(OrbitalStream s, float t, float angle)
        {
            // Ondulação orgânica no raio e altura para as rajadas de vento/fogo parecerem soltas e fluidas!
            float radWave = 1f + Mathf.Sin(_age * s.FlutterFreq + t * 9.5f) * 0.22f * s.FlutterAmp;
            float yWave = Mathf.Cos(_age * (s.FlutterFreq * 0.75f) + t * 7.2f) * 0.75f * s.FlutterAmp;
            float angDrift = Mathf.Sin(_age * 3.1f + s.Phase) * 0.28f;
            Vector3 p = EvaluateFunnelOrbit(t, angle + angDrift, s.RadialBias * radWave);
            p.y = Mathf.Max(0.25f, p.y + yWave);
            return p;
        }

        private void RefreshLightningBolts()
        {
            for (int b = 0; b < _lightningBolts.Length; b++)
            {
                LineRenderer lr = _lightningBolts[b];
                if (lr == null) continue;
                float startAng = Random.Range(0f, Mathf.PI * 2f);
                int segs = lr.positionCount;
                for (int s = 0; s < segs; s++)
                {
                    float t = s / (float)(segs - 1);
                    float ang = startAng + t * Mathf.PI * 3.6f;
                    Vector3 p = EvaluateFunnelOrbit(t * 0.90f, ang, 1.18f);
                    if (s > 0 && s < segs - 1)
                        p += new Vector3(Random.Range(-0.55f, 0.55f), Random.Range(-0.35f, 0.35f), Random.Range(-0.55f, 0.55f));
                    lr.SetPosition(s, p);
                }
            }
        }

        private float ComputeFunnelRadiusAt(float t)
        {
            float baseR = 0.32f + 0.85f * Mathf.Pow(t, 1.15f) + 3.00f * Mathf.Pow(t, 3.6f);
            return baseR * _widthScale;
        }

        private Vector3 EvaluateFunnelOrbit(float t, float angle, float radialMult)
        {
            float r = ComputeFunnelRadiusAt(t) * radialMult + 0.25f;
            float y = t * _tornadoHeight;
            return new Vector3(Mathf.Cos(angle) * r, y, Mathf.Sin(angle) * r);
        }
    }
}
