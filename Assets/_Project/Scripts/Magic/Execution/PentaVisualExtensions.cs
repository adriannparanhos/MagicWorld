using System.Collections;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Magic.Audio;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Visuals;
using MagicWorld.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace MagicWorld.Magic.Execution
{
    public enum ColossusEndingStyle : byte
    {
        SwordEmberDissolve = 0,
        CrystalShatter = 1,
        RockCrumble = 2
    }

    /// <summary>
    /// Extensões visuais e físicas modulares para PENTA (Solo, Duplo e 35 Triplos em Latim):
    /// - Espada Celestial Colossal (~60m) com aura elemental e dissolução em brasas da ponta ao pomo.
    /// - Castelo de Cristal Gótico 3D (Crystallum) com estilhaçamento real em 30 cacos 3D.
    /// - Lua Crescente / Minguante 3D real (Diesirae / Eclipsa / Lethaeus) com invocação por corte e encerramento dividido em cinzas.
    /// - Relâmpago Titânico Instantâneo de 120m (Olympus / Fulgur / Tenebrae) com nuvem de carga e teia elétrica no solo.
    /// - Montanha Rochosa, Meteoro Vulcânico, Iceberg Hexagonal e Catedral de Obsidiana com Shatter/Crumble físico real.
    /// 100% sharedMaterial + MaterialPropertyBlock (ZERO clonagem) e ShadowCastingMode.Off.
    /// </summary>
    public static class PentaVisualExtensions
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ShadowColorId = Shader.PropertyToID("_ShadowColor");
        private static readonly int CrackColorId = Shader.PropertyToID("_CrackColor");
        private static readonly int CrackIntensityId = Shader.PropertyToID("_CrackIntensity");
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        private static readonly int RimPowerId = Shader.PropertyToID("_RimPower");
        private static readonly int SecondaryColorId = Shader.PropertyToID("_SecondaryColor");
        private static readonly int ScrollSpeedId = Shader.PropertyToID("_ScrollSpeed");
        private static readonly int NoiseScaleId = Shader.PropertyToID("_NoiseScale");
        private static readonly int AlphaFadeId = Shader.PropertyToID("_AlphaFade");
        private static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
        private static readonly int CoronaColorId = Shader.PropertyToID("_CoronaColor");
        private static readonly int DarkTintId = Shader.PropertyToID("_DarkTint");
        private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
        private static readonly int DissolveId = Shader.PropertyToID("_Dissolve");
        private static readonly int DissolveAmountId = Shader.PropertyToID("_DissolveAmount");
        private static readonly int DissolveRangeId = Shader.PropertyToID("_DissolveRange");

        private static Material _solidMat;
        private static Material _crystalMat;
        private static Material _viscousMat;
        private static Material _singularityMat;
        private static Material _vortexMat;
        private static Material _bleachEclipseMat;
        private static MaterialPropertyBlock _mpb;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _solidMat = null;
            _crystalMat = null;
            _viscousMat = null;
            _singularityMat = null;
            _vortexMat = null;
            _bleachEclipseMat = null;
            _mpb = null;
        }

        public static Material SolidMat => _solidMat ?? (_solidMat = new Material(Shader.Find("Custom/MagicWorld/StylizedSolidSpell") ?? Shader.Find("Universal Render Pipeline/Unlit")) { name = "MAT_PentaExt_Solid", enableInstancing = true });
        public static Material CrystalMat => _crystalMat ?? (_crystalMat = new Material(Shader.Find("Custom/MagicWorld/StylizedCrystalSpell") ?? Shader.Find("Universal Render Pipeline/Unlit")) { name = "MAT_PentaExt_Crystal", enableInstancing = true });
        public static Material ViscousMat => _viscousMat ?? (_viscousMat = new Material(Shader.Find("Custom/MagicWorld/StylizedViscousSpell") ?? Shader.Find("Universal Render Pipeline/Unlit")) { name = "MAT_PentaExt_Viscous", enableInstancing = true });
        public static Material SingularityMat => _singularityMat ?? (_singularityMat = new Material(Shader.Find("Custom/MagicWorld/SingularityCore") ?? Shader.Find("Universal Render Pipeline/Unlit")) { name = "MAT_PentaExt_Singularity", enableInstancing = true });
        public static Material VortexMat => _vortexMat ?? (_vortexMat = new Material(Shader.Find("Custom/MagicWorld/VortexScroll") ?? Shader.Find("Universal Render Pipeline/Particles/Unlit")) { name = "MAT_PentaExt_Vortex", enableInstancing = true });
        public static Material BleachEclipseMat => _bleachEclipseMat ?? (_bleachEclipseMat = new Material(Shader.Find("Custom/MagicWorld/BleachEclipseMoon") ?? Shader.Find("Universal Render Pipeline/Particles/Unlit")) { name = "MAT_PentaExt_BleachEclipse", enableInstancing = true });
        private static MaterialPropertyBlock Mpb => _mpb ?? (_mpb = new MaterialPropertyBlock());

        public static bool IsCrystalCastleSpec(PentaSpec spec)
        {
            if (spec == null) return false;
            return spec.PentaName == "Crystallum" || spec.Key == TripleCataclysm.Opalis;
        }

        public static bool IsObsidianCastleSpec(PentaSpec spec)
        {
            if (spec == null) return false;
            return spec.PentaName == "Orcus" || spec.Key == TripleCataclysm.Erebus;
        }

        public static bool IsAnyCastleSpec(PentaSpec spec) => IsCrystalCastleSpec(spec) || IsObsidianCastleSpec(spec);

        // ==================== 1. COLOSSOS DE CADO (8 SILHUETAS 3D ESCULPIDAS NO BLENDER) ====================

        public static Transform BuildCadoColossus(PentaSpec spec, ResolvedElementProfile profile, Vector3 startPos, bool isThirdCircle, bool isFragor)
        {
            float baseScale = isThirdCircle ? 18.5f : (isFragor ? 8.8f : 5.6f);
            Color primary = spec != null ? spec.PrimaryColor : (profile != null ? profile.PrimaryColor : new Color(1f, 0.48f, 0.10f));
            Color secondary = spec != null ? spec.SecondaryColor : Color.white;
            PentaCadoDropVisual visual = spec != null ? spec.CadoVisual : PentaCadoDropVisual.MagmaMeteor;
            SpellVfxLibrary lib = SpellVfxLibrary.Load();

            GameObject root = new GameObject($"PentaCadoColossus_{visual}");
            root.transform.position = startPos;

            // Rastro de queda (suprimido em Espadas Celestiais, Eclipse, Estrela Colapsante, Relâmpago e Castelos para evitar fita reta/chapada!)
            bool wantsTrail = visual != PentaCadoDropVisual.TitanicLightning
                && visual != PentaCadoDropVisual.CelestialSpear
                && !(visual == PentaCadoDropVisual.BlackHoleMoon && spec != null && spec.IsEclipse)
                && !(spec != null && spec.IsCollapsingStar)
                && !IsAnyCastleSpec(spec);
            if (wantsTrail)
            {
                Material trailMat = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
                TrailRenderer tr = root.AddComponent<TrailRenderer>();
                tr.time = isThirdCircle ? 0.90f : 0.48f;
                tr.startWidth = visual == PentaCadoDropVisual.FloatingMountain ? baseScale * 0.30f
                    : (visual == PentaCadoDropVisual.CelestialSpear ? baseScale * 0.38f : baseScale * 0.48f);
                tr.endWidth = baseScale * 0.05f;
                tr.numCapVertices = 0;
                tr.sharedMaterial = trailMat;
                Color trailCol = visual == PentaCadoDropVisual.FloatingMountain
                    ? new Color(0.55f, 0.44f, 0.30f, 0.55f)
                    : primary * 1.35f;
                tr.startColor = trailCol;
                tr.endColor = new Color(trailCol.r, trailCol.g, trailCol.b, 0f);
                tr.shadowCastingMode = ShadowCastingMode.Off;
            }

            switch (visual)
            {
                case PentaCadoDropVisual.BlackHoleMoon:
                {
                    if (spec != null && spec.IsEclipse)
                    {
                        // Lua Crescente / Minguante 3D gigante e texturizada (~2x maior!)
                        BuildBleachCrescentEclipse(root.transform, spec, moonDiameter: baseScale * 2.05f, localCenter: Vector3.zero, addGroundCircle: false, groundRadius: 0f);
                    }
                    else
                    {
                        SingularityVisualBuilder.BuildSingularity(
                            root.transform, profile, spec,
                            baseRadius: baseScale * 0.85f,
                            hoverHeight: 0f,
                            addGroundCircle: false,
                            compactMode: true);
                    }
                    break;
                }

                case PentaCadoDropVisual.GiantIceberg:
                {
                    Mesh icebergMesh = lib != null && lib.cadoGiantIcebergMesh != null
                        ? lib.cadoGiantIcebergMesh
                        : ProceduralSpellMeshCache.GetCrystalSpikeMesh();
                    float sc = baseScale * 0.50f;
                    Color frostBase = Color.Lerp(primary, new Color(0.58f, 0.94f, 1.0f), 0.45f);
                    Color frostRim = Color.Lerp(secondary, Color.white, 0.45f);

                    GameObject glacier = CreateMeshChild("CadoGiantIcebergMesh", root.transform, icebergMesh,
                        Vector3.zero, Quaternion.identity, Vector3.one * sc, CrystalMat);
                    ApplySolidOrCrystalMpb(glacier.GetComponent<Renderer>(), isCrystal: true, frostBase, frostRim, 0f);

                    GameObject innerIce = CreateMeshChild("CadoIcebergInnerCore", root.transform, icebergMesh,
                        Vector3.up * (sc * 0.12f), Quaternion.Euler(0f, 30f, 0f), Vector3.one * (sc * 0.72f), SolidMat);
                    ApplySolidOrCrystalMpb(innerIce.GetComponent<Renderer>(), isCrystal: false, new Color(0.32f, 0.76f, 0.96f, 1f), new Color(0.78f, 0.98f, 1.0f, 1f), 0.32f);

                    SpawnColossusTrailParticles(root.transform, "IcebergFrostMist",
                        new Color(0.75f, 0.96f, 1.0f, 0.65f), new Color(0.38f, 0.85f, 1.0f, 0.45f),
                        radius: baseScale * 0.45f, rate: 36f, sizeMin: 0.7f, sizeMax: 1.9f, useSmoke: true);
                    break;
                }

                case PentaCadoDropVisual.CrystalCathedral:
                {
                    // CRYSTALLUM = Castelo de Cristal Reflexivo Semi-Transparente (~40m!)
                    if (IsCrystalCastleSpec(spec) && lib != null && lib.cadoCrystalCastleMesh != null)
                    {
                        float castleScale = isThirdCircle ? 5.2f : 3.0f;
                        BuildCrystalCastleObject(root.transform, lib.cadoCrystalCastleMesh, castleScale, primary, secondary, Vector3.zero);
                        SpawnColossusTrailParticles(root.transform, "CastlePrismaticDust",
                            new Color(primary.r, primary.g, primary.b, 0.72f), secondary,
                            radius: castleScale * 1.9f, rate: 48f, sizeMin: 0.55f, sizeMax: 1.65f, useSmoke: false);
                        break;
                    }

                    // ORCUS = Catedral / Castelo Gótico de Obsidiana com veios violetas (~40m!)
                    if (IsObsidianCastleSpec(spec) && lib != null && lib.cadoCrystalCastleMesh != null)
                    {
                        float castleScale = isThirdCircle ? 5.2f : 3.2f;
                        BuildObsidianCastleObject(root.transform, lib.cadoCrystalCastleMesh, castleScale, primary, Vector3.zero);
                        SpawnColossusTrailParticles(root.transform, "OrcusCastleDarkMist",
                            new Color(0.10f, 0.02f, 0.18f, 0.88f), new Color(0.55f, 0.18f, 0.95f, 0.65f),
                            radius: castleScale * 2.0f, rate: 56f, sizeMin: 1.2f, sizeMax: 3.0f, useSmoke: true);
                        break;
                    }

                    bool isObsidian = spec != null && spec.IsDarkStyle;
                    Mesh cathMesh = lib != null && lib.cadoCrystalCathedralMesh != null
                        ? lib.cadoCrystalCathedralMesh
                        : ProceduralSpellMeshCache.GetCrystalSpikeMesh();
                    float sc = baseScale * 0.48f;
                    Material mainMat = isObsidian ? SolidMat : CrystalMat;
                    Color baseCol = isObsidian ? new Color(0.08f, 0.03f, 0.15f, 1f) : primary;
                    Color crackCol = isObsidian ? primary * 1.4f : secondary;

                    GameObject cathedral = CreateMeshChild("CadoCrystalCathedralMesh", root.transform, cathMesh,
                        Vector3.zero, Quaternion.identity, Vector3.one * sc, mainMat);
                    ApplySolidOrCrystalMpb(cathedral.GetComponent<Renderer>(), !isObsidian, baseCol, crackCol, isObsidian ? 0.88f : 0f, noiseScale: 4.5f);

                    if (!isObsidian)
                    {
                        GameObject innerCore = CreateMeshChild("CadoCathedralSolidCore", root.transform, cathMesh,
                            Vector3.zero, Quaternion.Euler(0f, 30f, 0f), Vector3.one * (sc * 0.68f), SolidMat);
                        ApplySolidOrCrystalMpb(innerCore.GetComponent<Renderer>(), false, primary * 0.85f, secondary, 0.35f, noiseScale: 4.0f);
                    }

                    SpawnColossusTrailParticles(root.transform, "CathedralSparks",
                        isObsidian ? new Color(0.14f, 0.04f, 0.24f, 0.82f) : new Color(primary.r, primary.g, primary.b, 0.72f),
                        secondary,
                        radius: baseScale * 0.42f, rate: 34f, sizeMin: 0.45f, sizeMax: 1.35f, useSmoke: isObsidian);
                    break;
                }

                case PentaCadoDropVisual.CelestialSpear:
                {
                    // ESPADA COLOSSAL (~60m em 3º círculo, ~35m em 2º!) estilo referência Emily Stepp + aura elemental abraçando a lâmina!
                    Mesh swordMesh = lib != null && lib.cadoCelestialSwordMesh != null
                        ? lib.cadoCelestialSwordMesh
                        : ProceduralSpellMeshCache.GetCrystalSpikeMesh();
                    bool isDark = spec != null && spec.IsDarkStyle;
                    bool isFireSword = !isDark && (spec == null || spec.PentaName == "Solstitium" || spec.PentaName == "Solis" || spec.SurfacePaint == SurfaceState.Burning);
                    bool isElectricSword = !isDark && spec != null && (spec.HasLightningInsideDomain || spec.PentaName == "Aurelia" || spec.PentaName == "Quasar");

                    float swordScale = isThirdCircle ? 6.2f : (isFragor ? 3.8f : 2.8f); // 6.2 * 9.78m = ~60.6 METROS DE ALTURA!
                    Vector3 swordOffset = Vector3.up * (swordScale * 4.45f);

                    // 1) Lâmina forjada sólida + sulco luminoso
                    Color forgedBase = isDark
                        ? new Color(0.08f, 0.03f, 0.16f, 1f)
                        : (isFireSword ? new Color(0.95f, 0.72f, 0.32f, 1f) : Color.Lerp(primary, new Color(0.96f, 0.98f, 1.0f), 0.35f));
                    Color forgedAccent = isDark
                        ? new Color(0.82f, 0.42f, 1.0f, 1f)
                        : (isFireSword ? new Color(1.0f, 0.48f, 0.08f, 1f) : Color.Lerp(primary, Color.white, 0.65f));

                    GameObject blade = CreateMeshChild("CelestialGiantSword", root.transform, swordMesh,
                        swordOffset, Quaternion.identity, Vector3.one * swordScale, SolidMat);
                    ApplySolidOrCrystalMpb(blade.GetComponent<Renderer>(), isCrystal: false, forgedBase, forgedAccent, isDark ? 0.72f : 0.48f, noiseScale: 4.5f);

                    // 2) Aura translúcida fluindo pela lâmina inteira
                    GameObject aura = CreateMeshChild("CelestialSwordAura", root.transform, swordMesh,
                        swordOffset, Quaternion.identity, Vector3.one * (swordScale * 1.07f), VortexMat);
                    ApplyVortexMpb(aura.GetComponent<Renderer>(), primary * 1.85f, forgedAccent * 1.75f, 1.4f, -4.8f, isDark ? 0.44f : 0.38f);

                    // 3) Halo rúnico gigante girando na guarda alada (z = +0.92 no mesh -> localY = (4.45 + 0.92) * swordScale)
                    GameObject guardHalo = new GameObject("SwordRunicGuardHalo");
                    guardHalo.transform.SetParent(root.transform, false);
                    guardHalo.transform.localPosition = Vector3.up * (swordScale * 5.37f);
                    LuminousAoECircleBuilder.CreateGroundMagicCircle(guardHalo.transform, "SwordHiltSeal", swordScale * 2.15f, primary, out _, intensity: 2.8f);

                    // 4) Aura elemental vertical abraçando toda a lâmina (Chamas vivas em Solstitium, Raios em Aurelia, Sombras em Sepulcrum!)
                    SpawnSwordBladeAuraParticles(root.transform, swordScale, swordOffset, primary, forgedAccent, isFireSword, isDark, isElectricSword);
                    break;
                }

                case PentaCadoDropVisual.ViscousBomb:
                {
                    GameObject blob = CreateNoColPrimitive("ViscousColossus", PrimitiveType.Sphere, root.transform, Vector3.zero, Quaternion.identity, Vector3.one * (baseScale * 0.85f), ViscousMat);
                    ApplySolidOrCrystalMpb(blob.GetComponent<Renderer>(), false, primary, secondary, 0.12f);

                    SpawnColossusTrailParticles(root.transform, "ViscousDrips",
                        new Color(primary.r, primary.g, primary.b, 0.85f), secondary,
                        radius: baseScale * 0.42f, rate: 36f, sizeMin: 0.35f, sizeMax: 0.95f, useSmoke: false, useFluid: true);
                    break;
                }

                case PentaCadoDropVisual.TitanicLightning:
                {
                    // TELEGRAPH NO CÉU: Nuvem tempestuosa carregada lá no portal + fios elétricos (stepped leaders) tateando o ar antes do raio instantâneo de 120m!
                    bool isDarkBolt = spec != null && spec.IsDarkStyle;
                    Color boltPrimary = isDarkBolt ? new Color(0.68f, 0.36f, 1.0f) : primary;
                    Color boltHotCore = isDarkBolt ? new Color(0.92f, 0.86f, 1.0f) : Color.Lerp(primary, Color.white, 0.84f);

                    // Nuvem escura elétrica girando no portal lá no alto
                    SpawnColossusTrailParticles(root.transform, "StormChargeClouds",
                        new Color(0.08f, 0.09f, 0.14f, 0.88f), new Color(boltPrimary.r * 0.4f, boltPrimary.g * 0.4f, boltPrimary.b * 0.55f, 0.65f),
                        radius: baseScale * 0.95f, rate: 42f, sizeMin: 3.5f, sizeMax: 7.5f, useSmoke: true);

                    TitanicStormTelegraphBehaviour stormTel = root.AddComponent<TitanicStormTelegraphBehaviour>();
                    stormTel.Configure(boltPrimary, boltHotCore, baseScale, isThirdCircle);
                    break;
                }

                case PentaCadoDropVisual.FloatingMountain:
                {
                    Mesh rockMesh = lib != null && lib.cadoFloatingMountainMesh != null
                        ? lib.cadoFloatingMountainMesh
                        : ProceduralSpellMeshCache.GetCrystalSpikeMesh();
                    float rockScale = baseScale * 0.54f;

                    bool isSandy = spec != null && spec.PentaName == "Arena";
                    Color rockBase = isSandy ? new Color(0.68f, 0.54f, 0.32f, 1f) : new Color(0.42f, 0.34f, 0.25f, 1f);
                    Color rockShadow = isSandy ? new Color(0.32f, 0.24f, 0.14f, 1f) : new Color(0.16f, 0.13f, 0.10f, 1f);
                    Color fissureCol = isSandy ? new Color(0.44f, 0.32f, 0.18f, 1f) : new Color(0.24f, 0.18f, 0.13f, 1f);
                    Color rimTint = Color.Lerp(new Color(0.75f, 0.66f, 0.52f, 1f), primary, 0.30f);

                    GameObject mainMountain = CreateMeshChild("CadoFloatingMountainMesh", root.transform, rockMesh,
                        Vector3.zero, Quaternion.identity, Vector3.one * rockScale, SolidMat);
                    ApplyRockMountainMpb(mainMountain.GetComponent<Renderer>(), rockBase, rockShadow, fissureCol, rimTint, crackIntensity: 0.08f, noiseScale: 3.2f);

                    for (int i = 0; i < 4; i++)
                    {
                        float ang = (i / 4f) * Mathf.PI * 2f + 0.35f;
                        Vector3 off = new Vector3(Mathf.Cos(ang) * baseScale * 0.72f, Random.Range(-baseScale * 0.22f, baseScale * 0.32f), Mathf.Sin(ang) * baseScale * 0.72f);
                        float satScale = rockScale * Random.Range(0.20f, 0.30f);
                        GameObject sat = CreateMeshChild($"MountainSatellite_{i}", root.transform, rockMesh,
                            off, Random.rotation, Vector3.one * satScale, SolidMat);
                        ApplyRockMountainMpb(sat.GetComponent<Renderer>(), rockBase * 0.88f, rockShadow, fissureCol, rimTint, crackIntensity: 0.05f, noiseScale: 4.0f);
                    }

                    SpawnColossusTrailParticles(root.transform, "MountainDustPlume",
                        new Color(0.46f, 0.38f, 0.28f, 0.65f), new Color(0.28f, 0.23f, 0.18f, 0.45f),
                        radius: baseScale * 0.55f, rate: 34f, sizeMin: 1.2f, sizeMax: 2.8f, useSmoke: true);
                    break;
                }

                default: // MagmaMeteor (ou Estrela Colapsante azul-branca/dourada para Collapsus!)
                {
                    if (spec != null && spec.IsCollapsingStar)
                    {
                        CollapsingStarVisualBuilder.BuildCollapsingStar(
                            root.transform, null, spec, null,
                            baseRadius: baseScale * 1.15f,
                            hoverHeight: 0f,
                            addGroundCircle: false,
                            compactMode: true,
                            owner: null);

                        // Cauda de cometa feita 100% com pequenas partículas estelares redondas brilhantes (ZERO fita chapada!)
                        GameObject tailGo = new GameObject("CollapsingStarCometTail");
                        tailGo.SetActive(false);
                        tailGo.transform.SetParent(root.transform, false);
                        ParticleSystem tps = tailGo.AddComponent<ParticleSystem>();
                        var tm = tps.main;
                        tm.playOnAwake = false;
                        tm.loop = true;
                        tm.duration = 2.0f;
                        tm.simulationSpace = ParticleSystemSimulationSpace.World;
                        tm.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
                        tm.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 3.2f);
                        tm.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.52f);
                        tm.startColor = new ParticleSystem.MinMaxGradient(Color.Lerp(primary, Color.white, 0.35f), secondary);
                        tm.maxParticles = 180;
                        var tem = tps.emission;
                        tem.rateOverTime = 135f;
                        var tsh = tps.shape;
                        tsh.shapeType = ParticleSystemShapeType.Sphere;
                        tsh.radius = baseScale * 0.24f;
                        var tsz = tps.sizeOverLifetime;
                        tsz.enabled = true;
                        tsz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                            new Keyframe(0f, 1.0f), new Keyframe(1f, 0.02f)));
                        var tpsr = tailGo.GetComponent<ParticleSystemRenderer>();
                        if (tpsr != null)
                        {
                            tpsr.sharedMaterial = CollapsingStarVisualBuilder.GetSharedStarMoteMaterial();
                            tpsr.renderMode = ParticleSystemRenderMode.Billboard;
                            tpsr.shadowCastingMode = ShadowCastingMode.Off;
                            tpsr.receiveShadows = false;
                        }
                        tailGo.SetActive(true);
                        tps.Play(true);
                    }
                    else
                    {
                        Mesh meteorMesh = lib != null && lib.cadoMagmaMeteorMesh != null
                            ? lib.cadoMagmaMeteorMesh
                            : ProceduralSpellMeshCache.GetCrystalSpikeMesh();
                        float mScale = baseScale * 0.54f;
                        bool isDark = spec != null && spec.IsDarkStyle;
                        Color rockBase = isDark ? new Color(0.08f, 0.02f, 0.12f, 1f) : new Color(0.16f, 0.06f, 0.04f, 1f);

                        GameObject meteor = CreateMeshChild("MagmaMeteorSculpted", root.transform, meteorMesh,
                            Vector3.zero, Quaternion.identity, Vector3.one * mScale, SolidMat);
                        ApplySolidOrCrystalMpb(meteor.GetComponent<Renderer>(), false, rockBase, primary * 1.55f, 1.55f, noiseScale: 4.2f);

                        GameObject flameShell = CreateMeshChild("MeteorReentryShell", root.transform, meteorMesh,
                            Vector3.zero, Quaternion.identity, Vector3.one * (mScale * 1.12f), VortexMat);
                        ApplyVortexMpb(flameShell.GetComponent<Renderer>(), primary * 2.1f, secondary * 1.7f, 2.2f, -5.0f, 0.45f);

                        SpawnColossusTrailParticles(root.transform, "MeteorVolcanicSmoke",
                            isDark ? new Color(0.06f, 0.01f, 0.10f, 0.85f) : new Color(0.16f, 0.12f, 0.10f, 0.72f),
                            primary,
                            radius: baseScale * 0.45f, rate: 42f, sizeMin: 1.1f, sizeMax: 2.6f, useSmoke: true);
                        SpawnColossusTrailParticles(root.transform, "MeteorReentryFire",
                            primary, secondary,
                            radius: baseScale * 0.38f, rate: 48f, sizeMin: 0.85f, sizeMax: 1.9f, useSmoke: false, useFire: true);
                    }
                    break;
                }
            }

            return root.transform;
        }

        public static GameObject BuildCrystalCastleObject(Transform parent, Mesh castleMesh, float scale, Color primary, Color secondary, Vector3 localPos)
        {
            GameObject holder = new GameObject("CrystallumGothicCastle");
            holder.transform.SetParent(parent, false);
            holder.transform.localPosition = localPos;
            holder.transform.localScale = Vector3.one * scale;

            // 100% Cristal Vidro Reflexivo e Semi-Transparente (sem núcleo opaco escondendo a refração!)
            GameObject shell = CreateMeshChild("CrystalCastle_ReflectiveGlass", holder.transform, castleMesh,
                Vector3.zero, Quaternion.identity, Vector3.one, CrystalMat);
            Renderer r = shell.GetComponent<Renderer>();
            if (r != null)
            {
                Mpb.Clear();
                Mpb.SetColor(BaseColorId, Color.Lerp(primary, new Color(0.55f, 0.94f, 1.0f), 0.50f));
                Mpb.SetColor(RimColorId, Color.Lerp(secondary, new Color(0.75f, 0.98f, 1.0f), 0.55f) * 2.1f);
                Mpb.SetFloat(AlphaId, 0.42f);
                r.SetPropertyBlock(Mpb);
            }

            return holder;
        }

        public static GameObject BuildObsidianCastleObject(Transform parent, Mesh castleMesh, float scale, Color accentCol, Vector3 localPos)
        {
            GameObject holder = new GameObject("OrcusObsidianCastle");
            holder.transform.SetParent(parent, false);
            holder.transform.localPosition = localPos;
            holder.transform.localScale = Vector3.one * scale;

            // Catedral / Castelo de Obsidiana vulcânica negra com veios rúnicos violetas incandescentes!
            GameObject obsidian = CreateMeshChild("OrcusCastle_Obsidian", holder.transform, castleMesh,
                Vector3.zero, Quaternion.identity, Vector3.one, SolidMat);
            ApplySolidOrCrystalMpb(obsidian.GetComponent<Renderer>(), false,
                new Color(0.06f, 0.02f, 0.12f, 1f),
                Color.Lerp(accentCol, new Color(0.78f, 0.28f, 1.0f), 0.6f),
                crackIntensity: 0.92f, noiseScale: 4.4f);

            return holder;
        }

        // ==================== 1B. LUA CRESCENTE / MINGUANTE 3D REAL TEXTURIZADA (DIESIRAE / ECLIPSA / LETHAEUS) ====================

        public static CrescentMoonDynamicAnimator BuildBleachCrescentEclipse(
            Transform parent, PentaSpec spec, float moonDiameter, Vector3 localCenter, bool addGroundCircle, float groundRadius)
        {
            SpellVfxLibrary lib = SpellVfxLibrary.Load();
            bool isCrimsonEclipse = spec != null && spec.PentaName == "Diesirae";

            // Cores lunares ricas com alto contraste de crateras & mares escuros (NUNCA cor chapada nem estourada!)
            Color bodyCol = isCrimsonEclipse
                ? new Color(0.92f, 0.24f, 0.30f, 1f)       // Lua de sangue texturizada com crateras escuras (Diesirae)
                : new Color(0.90f, 0.94f, 1.08f, 1f);      // Lua prateada astral com mares azul-ardósia (Eclipsa / Lethaeus)
            Color rimGlow = isCrimsonEclipse
                ? new Color(1.65f, 0.22f, 0.34f, 1f)
                : new Color(1.30f, 1.42f, 2.05f, 1f);
            Color darkInk = isCrimsonEclipse
                ? new Color(0.05f, 0.01f, 0.06f, 1f)
                : new Color(0.14f, 0.14f, 0.26f, 1f);

            GameObject eclipseRoot = new GameObject("CrescentEclipseMoonRoot");
            eclipseRoot.transform.SetParent(parent, false);
            eclipseRoot.transform.localPosition = localCenter;

            // Orientação FIXA no mundo (alinhada 1x para a câmera no spawn — NÃO gira acompanhando a rotação do jogador!)
            GameObject moonAnchor = new GameObject("CrescentEclipseFixedAnchor");
            moonAnchor.transform.SetParent(eclipseRoot.transform, false);
            Camera cam = Camera.main;
            if (cam != null)
            {
                Vector3 toCam = cam.transform.position - eclipseRoot.transform.position;
                toCam.y = 0f;
                if (toCam.sqrMagnitude > 0.01f)
                    moonAnchor.transform.rotation = Quaternion.LookRotation(toCam.normalized, Vector3.up);
            }

            // 1) Véu escuro sutil atrás da concavidade da lua (lado apagado — ZERO brilho branco!)
            GameObject darkVeil = CreateNoColPrimitive("CrescentUnlitShadowVeil", PrimitiveType.Quad, moonAnchor.transform,
                new Vector3(0f, 0f, -moonDiameter * 0.08f), Quaternion.identity, Vector3.one * (moonDiameter * 1.18f), BleachEclipseMat);
            Renderer veilR = darkVeil.GetComponent<Renderer>();
            if (veilR != null)
            {
                Mpb.Clear();
                Mpb.SetColor(CoreColorId, darkInk);
                Mpb.SetColor(CoronaColorId, rimGlow);
                Mpb.SetColor(DarkTintId, new Color(0.015f, 0.008f, 0.025f, 1f));
                Mpb.SetVector(ScrollSpeedId, new Vector4(0.16f, 0.10f, 4.0f, 1.0f));
                Mpb.SetFloat(AlphaId, 0.54f);
                Mpb.SetFloat(DissolveId, 0f);
                veilR.SetPropertyBlock(Mpb);
            }

            // 2) Meia-Lua Crescente / Minguante 3D gigante com textura lunar de crateras & mares!
            Mesh crescentMesh = lib != null && lib.cadoCrescentEclipseMoonMesh != null
                ? lib.cadoCrescentEclipseMoonMesh
                : ProceduralSpellMeshCache.GetAccretionDiskMesh();
            float sickleScale = moonDiameter * 0.64f;

            GameObject sickle = CreateMeshChild("TrueCrescentMoonSickle3D", moonAnchor.transform, crescentMesh,
                Vector3.zero, Quaternion.identity, Vector3.one * sickleScale, BleachEclipseMat);
            Renderer sickleR = sickle.GetComponent<Renderer>();
            if (sickleR != null)
            {
                Mpb.Clear();
                Mpb.SetColor(CoreColorId, bodyCol);
                Mpb.SetColor(CoronaColorId, rimGlow);
                Mpb.SetColor(DarkTintId, darkInk);
                Mpb.SetVector(ScrollSpeedId, new Vector4(0.14f, 0.09f, 5.4f, 0.0f)); // Crateras e relevo lunar reais!
                Mpb.SetFloat(AlphaId, 0.99f);
                Mpb.SetFloat(DissolveId, 0f);
                sickleR.SetPropertyBlock(Mpb);
            }

            // 3) Fumaça negra espiritual & chamas saindo pelas pontas da meia-lua
            ParticleSystem hornSmoke = CreateEclipseSmokeParticles(eclipseRoot.transform, "CrescentHornDarkSmoke",
                Vector3.zero, radius: moonDiameter * 0.56f, rate: 62f,
                sizeMin: moonDiameter * 0.14f, sizeMax: moonDiameter * 0.34f,
                startCol: new Color(0.03f, 0.01f, 0.05f, 0.88f),
                midCol: isCrimsonEclipse ? new Color(0.36f, 0.04f, 0.14f, 0.68f) : new Color(0.14f, 0.10f, 0.28f, 0.62f),
                endCol: new Color(0.01f, 0.01f, 0.02f, 0f),
                riseSpeed: 2.2f, radialOut: 1.6f);

            if (addGroundCircle && groundRadius > 0.5f)
            {
                Color groundCol = isCrimsonEclipse ? new Color(0.82f, 0.14f, 0.28f) : new Color(0.55f, 0.42f, 0.95f);
                LuminousAoECircleBuilder.CreateGroundMagicCircle(parent, "EclipseCursedGroundCircle", groundRadius, groundCol, out _, intensity: 2.5f);

                CreateEclipseSmokeParticles(parent, "EclipseGroundBlackFlames",
                    Vector3.up * 0.35f, radius: groundRadius * 0.88f, rate: 68f,
                    sizeMin: 1.1f, sizeMax: 2.5f,
                    startCol: new Color(0.03f, 0.01f, 0.05f, 0.92f),
                    midCol: isCrimsonEclipse ? new Color(0.45f, 0.05f, 0.16f, 0.72f) : new Color(0.24f, 0.14f, 0.52f, 0.68f),
                    endCol: new Color(0.01f, 0.01f, 0.02f, 0f),
                    riseSpeed: 3.8f, radialOut: 0.45f);
            }

            CrescentMoonDynamicAnimator anim = eclipseRoot.AddComponent<CrescentMoonDynamicAnimator>();
            anim.Configure(sickle.transform, sickleR, veilR, hornSmoke, moonDiameter, bodyCol, rimGlow, darkInk, isCrimsonEclipse);
            return anim;
        }

        // ==================== 1C. IMPACTOS PERSISTENTES & ENCERRAMENTOS CINEMATOGRÁFICOS (ZERO ENCOLHER!) ====================

        public static bool ShouldStayImpaledOnImpact(PentaSpec spec)
        {
            if (spec == null) return false;
            return spec.CadoVisual == PentaCadoDropVisual.CelestialSpear
                || spec.CadoVisual == PentaCadoDropVisual.CrystalCathedral
                || spec.CadoVisual == PentaCadoDropVisual.GiantIceberg
                || spec.CadoVisual == PentaCadoDropVisual.FloatingMountain;
        }

        public static void ImpaleColossusOnImpact(Transform colossus, PentaSpec spec, Vector3 impactCenter, bool isThirdCircle)
        {
            if (colossus == null) return;
            colossus.SetParent(null, true);
            TrailRenderer tr = colossus.GetComponent<TrailRenderer>();
            if (tr != null) tr.emitting = false;

            bool isSword = spec != null && spec.CadoVisual == PentaCadoDropVisual.CelestialSpear;
            bool isCastle = IsAnyCastleSpec(spec);
            bool isIce = spec != null && spec.CadoVisual == PentaCadoDropVisual.GiantIceberg;
            bool isDark = spec != null && spec.IsDarkStyle;

            float yOff = isSword ? 0.0f
                : (isCastle ? 0.0f : (isThirdCircle ? 2.4f : 1.1f));
            Vector3 landedPos = impactCenter + Vector3.up * yOff;
            colossus.position = landedPos;

            ColossusEndingStyle endStyle = isSword
                ? ColossusEndingStyle.SwordEmberDissolve
                : ((isIce || IsCrystalCastleSpec(spec) || (!isDark && spec != null && spec.CadoVisual == PentaCadoDropVisual.CrystalCathedral))
                    ? ColossusEndingStyle.CrystalShatter
                    : ColossusEndingStyle.RockCrumble);

            Color pCol = spec != null ? spec.PrimaryColor : new Color(1f, 0.65f, 0.2f);
            Color sCol = spec != null ? spec.SecondaryColor : Color.white;

            // ONDA DE CHOQUE COLOSSAL DE IMPACTO PARA ESPADAS GIGANTES (Solstitium / Sepulcrum / Lux / Solis)!
            if (isSword)
            {
                SpawnGiantSwordImpactShockwave(landedPos, pCol, sCol, isDark, isThirdCircle);
            }

            PentaImpaledColossusBehaviour beh = colossus.gameObject.AddComponent<PentaImpaledColossusBehaviour>();
            beh.Configure(landedPos, endStyle, pCol, sCol, isDark, isThirdCircle, holdDuration: isThirdCircle ? 2.55f : 1.85f);
        }

        private static void SpawnGiantSwordImpactShockwave(Vector3 center, Color primary, Color secondary, bool isDark, bool isThirdCircle)
        {
            float scale = isThirdCircle ? 1.55f : 1.0f;
            Color ringCol = isDark ? new Color(0.85f, 0.25f, 1.85f) : (primary * 2.2f);
            Color hotCol = isDark ? new Color(1.5f, 0.7f, 2.2f) : Color.Lerp(primary, Color.white, 0.55f) * 2.4f;

            // 1) 3 Ondas de Choque colossais varrendo o terreno até 36 metros!
            AnimeImpactFX.TriggerAnimeImpactFrame(isThirdCircle ? 3 : 2, isThirdCircle ? 0.95f : 0.65f);
            AnimeImpactFX.SpawnFlightMachRing(center + Vector3.up * 0.28f, Vector3.up, hotCol, 14.0f * scale);
            AnimeImpactFX.SpawnFlightMachRing(center + Vector3.up * 0.65f, Vector3.up, ringCol, 22.0f * scale);
            AnimeImpactFX.SpawnFlightMachRing(center + Vector3.up * 1.45f, Vector3.up, ringCol * 0.85f, 10.0f * scale);

            // 2) Anel de fogo / chamas negras rugindo violentamente da cratera ao redor da lâmina cravada!
            GameObject blastRoot = new GameObject(isDark ? "SepulcrumBlackFlameImpactBlast" : "SolstitiumFireImpactBlast");
            blastRoot.transform.position = center;

            GameObject fireRing = new GameObject("SwordCraterFireBurst");
            fireRing.SetActive(false);
            fireRing.transform.SetParent(blastRoot.transform, false);
            fireRing.transform.localPosition = Vector3.up * 0.45f;
            ParticleSystem fps = fireRing.AddComponent<ParticleSystem>();
            var fm = fps.main;
            fm.playOnAwake = false;
            fm.loop = false;
            fm.duration = 0.6f;
            fm.simulationSpace = ParticleSystemSimulationSpace.World;
            fm.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.85f);
            fm.startSpeed = new ParticleSystem.MinMaxCurve(14f * scale, 28f * scale);
            fm.startSize = new ParticleSystem.MinMaxCurve(2.2f * scale, 5.2f * scale);
            fm.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            fm.startColor = isDark
                ? new ParticleSystem.MinMaxGradient(new Color(0.05f, 0.01f, 0.10f, 0.95f), new Color(0.58f, 0.14f, 0.92f, 0.82f))
                : new ParticleSystem.MinMaxGradient(new Color(1.0f, 0.42f, 0.06f, 0.95f), new Color(1.0f, 0.84f, 0.22f, 0.90f));
            fm.gravityModifier = -0.35f;
            fm.maxParticles = 160;
            var fem = fps.emission;
            fem.rateOverTime = 0f;
            fem.SetBursts(new[] { new ParticleSystem.Burst(0f, isThirdCircle ? (short)120 : (short)75) });
            var fsh = fps.shape;
            fsh.shapeType = ParticleSystemShapeType.Circle;
            fsh.radius = 2.8f * scale;
            fsh.rotation = new Vector3(-90f, 0f, 0f);
            var fvel = fps.velocityOverLifetime;
            fvel.enabled = true;
            fvel.radial = 12f * scale;
            fvel.y = new ParticleSystem.MinMaxCurve(3.5f * scale, 11.0f * scale);
            var fsz = fps.sizeOverLifetime;
            fsz.enabled = true;
            fsz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.65f), new Keyframe(0.35f, 1.35f), new Keyframe(1f, 0.08f)));
            var fpsr = fireRing.GetComponent<ParticleSystemRenderer>();
            if (fpsr != null)
            {
                fpsr.sharedMaterial = isDark ? SpellElementFlyweight.GetSharedSmokeMaterial() : SpellElementFlyweight.GetSharedFireMaterial();
                fpsr.shadowCastingMode = ShadowCastingMode.Off;
                fpsr.receiveShadows = false;
            }
            fireRing.SetActive(true);
            fps.Play(true);

            // 3) Estilhaços reais de terra/obsidiana voando da cratera
            SpawnShatterOrCrumbleDebris(
                center + Vector3.up * 1.2f,
                isDark ? new Color(0.08f, 0.03f, 0.15f, 1f) : new Color(0.32f, 0.22f, 0.14f, 1f),
                primary,
                isCrystal: false, isDark: isDark,
                chunkCount: isThirdCircle ? 18 : 12,
                radius: 3.8f * scale,
                speed: 20f * scale,
                chunkScale: 0.95f * scale);

            Object.Destroy(blastRoot, 3.0f);
        }

        /// <summary>
        /// Dispara o Relâmpago Titânico 3D INSTANTÂNEO de 120m do céu até o solo + 14 galhos + teia elétrica de 26m!
        /// </summary>
        public static void DetonateTitanicLightningImpact(Transform telegraphObj, PentaSpec spec, Vector3 impactCenter, float radius, bool isThirdCircle)
        {
            if (telegraphObj != null) Object.Destroy(telegraphObj.gameObject, 0.9f);

            bool isDarkBolt = spec != null && spec.IsDarkStyle;
            Color primary = isDarkBolt ? new Color(0.68f, 0.34f, 1.0f) : (spec != null ? spec.PrimaryColor : new Color(0.98f, 0.96f, 0.30f));
            Color hotCore = isDarkBolt ? new Color(0.94f, 0.88f, 1.0f) : Color.Lerp(primary, Color.white, 0.85f);

            SpellVfxLibrary lib = SpellVfxLibrary.Load();
            Mesh boltMesh = lib != null && lib.cadoTitanicLightningMesh != null
                ? lib.cadoTitanicLightningMesh
                : ProceduralSpellMeshCache.GetCrystalSpikeMesh();

            GameObject strikeRoot = new GameObject("TitanicLightningInstantStrike");
            strikeRoot.transform.position = impactCenter;

            // Malha 3D colossal conectando o chão (0m) ao céu (120m) INSTANTANEAMENTE!
            float boltH = isThirdCircle ? 19.2f : 14.5f;  // 19.2 * 6.43 ≈ 123m!
            float boltW = isThirdCircle ? 4.8f : 3.2f;    // Tronco grosso e imponente!
            Vector3 meshOff = Vector3.up * (boltH * 3.0f);

            GameObject outerA = CreateMeshChild("TitanicBolt_OuterA", strikeRoot.transform, boltMesh,
                meshOff, Quaternion.identity, new Vector3(boltW, boltH, boltW), VortexMat);
            ApplyVortexMpb(outerA.GetComponent<Renderer>(), primary * 2.5f, hotCore * 2.2f, 5.0f, -16.0f, 0.92f);

            GameObject core = CreateMeshChild("TitanicBolt_WhiteHotCore", strikeRoot.transform, boltMesh,
                meshOff, Quaternion.identity, new Vector3(boltW * 0.48f, boltH * 1.02f, boltW * 0.48f), VortexMat);
            ApplyVortexMpb(core.GetComponent<Renderer>(), hotCore * 3.6f, Color.white * 3.4f, -7.0f, -20.0f, 0.98f);

            GameObject outerB = CreateMeshChild("TitanicBolt_CrossBranch", strikeRoot.transform, boltMesh,
                meshOff, Quaternion.Euler(0f, 118f, 0f), new Vector3(boltW * 0.85f, boltH * 0.96f, boltW * 0.85f), VortexMat);
            ApplyVortexMpb(outerB.GetComponent<Renderer>(), primary * 2.2f, hotCore * 1.9f, -6.0f, -15.0f, 0.78f);

            // Anel de impacto + 10 relâmpagos gigantes rastejando 26m pelo chão + 8 ramificações caindo do céu!
            AnimeImpactFX.TriggerAnimeImpactFrame(isThirdCircle ? 3 : 2, isThirdCircle ? 0.95f : 0.65f);
            AnimeImpactFX.SpawnFlightMachRing(impactCenter + Vector3.up * 0.25f, Vector3.up, hotCore * 2.6f, isThirdCircle ? 9.5f : 5.5f);

            int groundBranches = isThirdCircle ? 10 : 6;
            float webLen = Mathf.Clamp(radius * 1.85f, 12.0f, 28.0f);
            for (int i = 0; i < groundBranches; i++)
            {
                float ang = (i / (float)groundBranches) * Mathf.PI * 2f + Random.Range(-0.22f, 0.22f);
                Vector3 endPt = impactCenter + new Vector3(Mathf.Cos(ang) * webLen, 0.30f, Mathf.Sin(ang) * webLen);
                SpawnBranchingLightningBolt(impactCenter + Vector3.up * 0.7f, endPt, primary, hotCore, width: isThirdCircle ? 0.72f : 0.44f, duration: 0.62f, subForks: 3);
            }

            int skyForks = isThirdCircle ? 8 : 5;
            for (int i = 0; i < skyForks; i++)
            {
                float hStart = Random.Range(28f, 92f);
                float ang = (i / (float)skyForks) * Mathf.PI * 2f + Random.Range(-0.3f, 0.3f);
                float spread = Random.Range(7f, 22f);
                Vector3 forkStart = impactCenter + Vector3.up * hStart;
                Vector3 forkEnd = impactCenter + new Vector3(Mathf.Cos(ang) * spread, Random.Range(0.2f, 14f), Mathf.Sin(ang) * spread);
                SpawnBranchingLightningBolt(forkStart, forkEnd, primary, hotCore, width: isThirdCircle ? 0.65f : 0.40f, duration: 0.55f, subForks: 2);
            }

            // Fumaça de ozônio + faíscas elétricas voando da cratera
            SpawnColossusTrailParticles(strikeRoot.transform, "LightningOzoneSmoke",
                new Color(0.16f, 0.18f, 0.24f, 0.68f), new Color(primary.r * 0.5f, primary.g * 0.5f, primary.b * 0.6f, 0.45f),
                radius: isThirdCircle ? 5.5f : 3.2f, rate: 48f, sizeMin: 1.4f, sizeMax: 3.4f, useSmoke: true);

            // Estrobo realista de 4 piscadas em alta tensão (0.85s) até apagar!
            TitanicLightningStrikeAnimator strikeAnim = strikeRoot.AddComponent<TitanicLightningStrikeAnimator>();
            strikeAnim.Configure(outerA.transform, core.transform, outerB.transform, impactCenter, primary, hotCore, isThirdCircle);
        }

        // ==================== 1D. SHATTER / CRUMBLE DE ESTILHAÇOS 3D COM GRAVIDADE (ZERO ENCOLHER!) ====================

        public static void SpawnShatterOrCrumbleDebris(
            Vector3 center, Color baseCol, Color accentCol,
            bool isCrystal, bool isDark, int chunkCount, float radius, float speed, float chunkScale = 1.0f)
        {
            SpellVfxLibrary lib = SpellVfxLibrary.Load();
            Mesh chunkMesh = isCrystal
                ? (lib != null && lib.crystalSpikeMesh != null ? lib.crystalSpikeMesh : ProceduralSpellMeshCache.GetCrystalSpikeMesh())
                : (lib != null && lib.cadoFloatingMountainMesh != null ? lib.cadoFloatingMountainMesh : ProceduralSpellMeshCache.GetCrystalSpikeMesh());
            Material mat = isCrystal ? CrystalMat : SolidMat;

            GameObject root = new GameObject(isCrystal ? "ShatterCrystalDebrisGroup" : "CrumbleRockDebrisGroup");
            root.transform.position = center;

            ShatterDebrisGroupBehaviour group = root.AddComponent<ShatterDebrisGroupBehaviour>();
            Transform[] chunks = new Transform[chunkCount];
            Vector3[] vels = new Vector3[chunkCount];
            Vector3[] angVels = new Vector3[chunkCount];

            for (int i = 0; i < chunkCount; i++)
            {
                Vector3 offset = Random.insideUnitSphere * radius;
                offset.y = Mathf.Abs(offset.y) * 1.35f + 0.35f;
                float s = chunkScale * Random.Range(0.45f, 1.15f);
                Vector3 sc = isCrystal
                    ? new Vector3(s * 0.42f, s * 1.15f, s * 0.42f)
                    : new Vector3(s * Random.Range(0.75f, 1.25f), s * Random.Range(0.65f, 1.15f), s * Random.Range(0.75f, 1.25f));

                GameObject ch = CreateMeshChild($"DebrisChunk_{i}", root.transform, chunkMesh, offset, Random.rotation, sc, mat);
                if (isCrystal)
                {
                    ApplySolidOrCrystalMpb(ch.GetComponent<Renderer>(), true, baseCol, accentCol, 0f);
                }
                else if (isDark)
                {
                    ApplySolidOrCrystalMpb(ch.GetComponent<Renderer>(), false, new Color(0.08f, 0.03f, 0.14f, 1f), accentCol, 0.65f, noiseScale: 4.5f);
                }
                else
                {
                    ApplyRockMountainMpb(ch.GetComponent<Renderer>(), baseCol, baseCol * 0.42f, baseCol * 0.65f, accentCol, crackIntensity: 0.12f, noiseScale: 3.8f);
                }

                Vector3 outDir = offset.sqrMagnitude > 0.05f ? offset.normalized : Random.onUnitSphere;
                outDir.y = Mathf.Abs(outDir.y) * 0.85f + 0.45f;
                chunks[i] = ch.transform;
                vels[i] = outDir.normalized * Random.Range(speed * 0.55f, speed * 1.25f);
                angVels[i] = new Vector3(Random.Range(-320f, 320f), Random.Range(-320f, 320f), Random.Range(-320f, 320f));
            }

            // Nuvem de poeira / névoa brilhante na explosão do estilhaçamento
            GameObject mistGo = new GameObject("ShatterMistBurst");
            mistGo.SetActive(false);
            mistGo.transform.SetParent(root.transform, false);
            ParticleSystem ps = mistGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.4f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.65f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3.2f, 9.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.4f * chunkScale, 3.2f * chunkScale);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = isCrystal
                ? new Color(baseCol.r, baseCol.g, baseCol.b, 0.58f)
                : (isDark ? new Color(0.12f, 0.04f, 0.22f, 0.72f) : new Color(0.36f, 0.30f, 0.24f, 0.68f));
            main.maxParticles = 36;
            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 26) });
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = Mathf.Max(0.8f, radius * 0.75f);
            var psr = mistGo.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = SpellElementFlyweight.GetSharedSmokeMaterial();
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }
            mistGo.SetActive(true);
            ps.Play(true);

            group.Launch(chunks, vels, angVels, lifetime: 1.85f);
        }

        // ==================== 2. CHUVA TIPADA DE PULSUS (8 ESTILOS) ====================

        public static GameObject SpawnTypedRainDrop(PentaSpec spec, Vector3 startPos, Vector3 groundTarget, float travelTime, bool isThirdCircle)
        {
            Color primary = spec != null ? spec.PrimaryColor : Color.cyan;
            Color secondary = spec != null ? spec.SecondaryColor : Color.white;
            PentaRainDropStyle style = spec != null ? spec.RainStyle : PentaRainDropStyle.Meteors;
            float sz = isThirdCircle ? 1.55f : 1.0f;

            if (style == PentaRainDropStyle.LightningBolts)
            {
                SpawnBranchingLightningBolt(
                    startPos, groundTarget, primary, secondary,
                    width: isThirdCircle ? 0.24f : 0.16f,
                    duration: 0.26f,
                    subForks: 3,
                    spawnTopCircle: true,
                    fallTravelDuration: Mathf.Clamp(travelTime * 0.72f, 0.13f, 0.22f),
                    impactProfile: null,
                    owner: null,
                    carveTerrain: false);
                GameObject dummy = new GameObject("RainLightningAnchor");
                dummy.transform.position = groundTarget;
                Object.Destroy(dummy, travelTime + 0.25f);
                return dummy;
            }

            GameObject go = new GameObject($"PentaRainDrop_{style}");
            go.transform.position = startPos;
            Vector3 fallDir = (groundTarget - startPos).normalized;
            Quaternion lookDown = ModularSpellVfxController.ComputeSafeLookRotation(fallDir);
            SpellVfxLibrary lib = SpellVfxLibrary.Load();

            switch (style)
            {
                case PentaRainDropStyle.IceLances:
                case PentaRainDropStyle.ObsidianBlades:
                case PentaRainDropStyle.LightSpears:
                {
                    bool dark = style == PentaRainDropStyle.ObsidianBlades && (spec != null && spec.IsDarkStyle);
                    Material mat = dark ? SolidMat : CrystalMat;
                    go.transform.rotation = lookDown * Quaternion.Euler(90f, 0f, 0f);
                    Mesh dropMesh = style == PentaRainDropStyle.LightSpears && lib != null && lib.cadoCelestialSwordMesh != null
                        ? lib.cadoCelestialSwordMesh
                        : ProceduralSpellMeshCache.GetCrystalSpikeMesh();
                    Vector3 dropScale = style == PentaRainDropStyle.LightSpears && lib != null && lib.cadoCelestialSwordMesh != null
                        ? Vector3.one * (0.55f * sz)
                        : new Vector3(0.55f * sz, 2.8f * sz, 0.55f * sz);
                    GameObject sp = CreateMeshChild("RainSpear", go.transform, dropMesh,
                        Vector3.zero, Quaternion.identity, dropScale, style == PentaRainDropStyle.LightSpears ? SolidMat : mat);
                    ApplySolidOrCrystalMpb(sp.GetComponent<Renderer>(), !dark && style != PentaRainDropStyle.LightSpears,
                        dark ? new Color(0.10f, 0.05f, 0.18f, 1f) : primary, secondary, dark ? 0.9f : 0.35f);
                    break;
                }

                case PentaRainDropStyle.MicroSingularities:
                {
                    GameObject orb = CreateNoColPrimitive("MicroSingularity", PrimitiveType.Sphere, go.transform, Vector3.zero, Quaternion.identity, Vector3.one * (1.25f * sz), SingularityMat);
                    ApplySingularityMpb(orb.GetComponent<Renderer>(), primary * 2.8f, 2.2f);
                    break;
                }

                case PentaRainDropStyle.AcidSludge:
                {
                    GameObject blob = CreateNoColPrimitive("RainViscousDrop", PrimitiveType.Sphere, go.transform, Vector3.zero, Quaternion.identity, new Vector3(0.95f, 1.45f, 0.95f) * sz, ViscousMat);
                    ApplySolidOrCrystalMpb(blob.GetComponent<Renderer>(), false, primary, secondary, 0.1f);
                    break;
                }

                case PentaRainDropStyle.FlameEmbers:
                {
                    GameObject ember = CreateNoColPrimitive("RainFlameCore", PrimitiveType.Sphere, go.transform, Vector3.zero, Quaternion.identity, Vector3.one * (1.15f * sz), VortexMat);
                    ApplyVortexMpb(ember.GetComponent<Renderer>(), primary * 2.2f, secondary * 1.6f, 2.8f, -4.5f, 0.92f);
                    break;
                }

                default: // Meteors
                {
                    Mesh meteorMesh = lib != null && lib.cadoMagmaMeteorMesh != null
                        ? lib.cadoMagmaMeteorMesh
                        : null;
                    if (meteorMesh != null)
                    {
                        GameObject rock = CreateMeshChild("RainMeteorRock", go.transform, meteorMesh, Vector3.zero, Random.rotation, Vector3.one * (0.85f * sz), SolidMat);
                        ApplySolidOrCrystalMpb(rock.GetComponent<Renderer>(), false, new Color(0.18f, 0.08f, 0.05f, 1f), primary * 1.8f, 1.35f);
                    }
                    else
                    {
                        GameObject rock = CreateNoColPrimitive("RainMeteorRock", PrimitiveType.Sphere, go.transform, Vector3.zero, Random.rotation, Vector3.one * (1.35f * sz), SolidMat);
                        ApplySolidOrCrystalMpb(rock.GetComponent<Renderer>(), false, new Color(0.24f, 0.12f, 0.07f, 1f), primary * 2.4f, 1.35f);
                    }
                    break;
                }
            }

            TrailRenderer tr = go.AddComponent<TrailRenderer>();
            tr.time = 0.28f;
            tr.startWidth = 0.65f * sz;
            tr.endWidth = 0.05f;
            tr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            tr.startColor = primary * 1.4f;
            tr.endColor = new Color(primary.r, primary.g, primary.b, 0f);
            tr.shadowCastingMode = ShadowCastingMode.Off;

            Object.Destroy(go, travelTime + 0.45f);
            return go;
        }

        // ==================== 3. ORNAMENTOS DE DOMÍNIO (SURGO / SEQUOR) ====================

        public static void AttachDomainExtras(Transform pillarRoot, PentaSpec spec, float baseRadius)
        {
            if (pillarRoot == null || spec == null) return;
            SpellVfxLibrary lib = SpellVfxLibrary.Load();

            // Em domínios Eruption (como Orcus/Crystallum/Vulcan), o PentaFluxArchetypeBuilder já controla toda a erupção e o colapso Shatter/Crumble!
            if (spec.HasPillarCrown && spec.DomainArchetype != FluxVisualArchetype.Eruption)
            {
                int count = spec.CircleTier >= 3 ? 8 : 6;
                bool isIce = spec.SurfacePaint == SurfaceState.Frozen;
                bool isCrystal = !spec.IsDarkStyle && (isIce || spec.SurfacePaint == SurfaceState.Wet || spec.RainStyle == PentaRainDropStyle.LightSpears || spec.CadoVisual == PentaCadoDropVisual.CrystalCathedral);
                bool isRock = spec.CadoVisual == PentaCadoDropVisual.FloatingMountain;

                Mesh crownMesh;
                bool invertY = false;
                if (isIce && lib != null && lib.cadoGiantIcebergMesh != null)
                {
                    crownMesh = lib.cadoGiantIcebergMesh;
                    invertY = true;
                }
                else if (isRock && lib != null && lib.cadoFloatingMountainMesh != null)
                {
                    crownMesh = lib.cadoFloatingMountainMesh;
                }
                else if (lib != null && lib.cadoCrystalCathedralMesh != null)
                {
                    crownMesh = lib.cadoCrystalCathedralMesh;
                    invertY = true;
                }
                else
                {
                    crownMesh = ProceduralSpellMeshCache.GetCrystalSpikeMesh();
                }

                Material mat = isCrystal ? CrystalMat : SolidMat;

                for (int i = 0; i < count; i++)
                {
                    float a = (i / (float)count) * Mathf.PI * 2f;
                    float r = baseRadius * 0.92f;
                    Vector3 pos = new Vector3(Mathf.Cos(a) * r, invertY ? 1.4f : -0.15f, Mathf.Sin(a) * r);
                    Quaternion rot = Quaternion.Euler((invertY ? 180f : 0f) + Random.Range(-10f, 10f), a * Mathf.Rad2Deg, Random.Range(-10f, 10f));
                    float sc = (spec.CircleTier >= 3 ? 1.35f : 0.95f) * Random.Range(0.82f, 1.22f);
                    Vector3 finalScale = (invertY || isRock) ? Vector3.one * sc : new Vector3(sc, sc * 3.4f, sc);

                    GameObject spire = CreateMeshChild($"DomainCrownSpire_{i}", pillarRoot, crownMesh, pos, rot, finalScale, mat);
                    if (isRock)
                    {
                        ApplyRockMountainMpb(spire.GetComponent<Renderer>(), new Color(0.42f, 0.34f, 0.25f, 1f), new Color(0.16f, 0.13f, 0.10f, 1f), new Color(0.24f, 0.18f, 0.13f, 1f), spec.PrimaryColor, crackIntensity: 0.08f, noiseScale: 3.5f);
                    }
                    else
                    {
                        Color baseCol = spec.IsDarkStyle ? new Color(0.09f, 0.04f, 0.16f, 1f) : spec.PrimaryColor;
                        ApplySolidOrCrystalMpb(spire.GetComponent<Renderer>(), isCrystal, baseCol, spec.SecondaryColor, spec.IsDarkStyle ? 0.92f : 0.42f, noiseScale: 4.5f);
                    }
                    spire.AddComponent<RiseFromGround>().Configure(0.26f);
                }
            }

            // Nota: Não spawna mais a antiga esfera GravityLensingSphere_Pooled em AttachDomainExtras (ZERO bolhas redondas!)
        }

        public static void SpawnVerticalLightningBolt(Vector3 top, Vector3 bottom, Color primary, Color secondary, float width, float duration)
        {
            SpawnBranchingLightningBolt(top, bottom, primary, secondary, width, duration, subForks: 2);
        }

        private static float _lastLightningSfxTime = -10f;

        public static void SpawnBranchingLightningBolt(
            Vector3 start, Vector3 end, Color primary, Color secondary, float width, float duration,
            int subForks = 2,
            bool spawnTopCircle = false,
            float fallTravelDuration = 0f,
            ResolvedElementProfile impactProfile = null,
            CombatantIdentity owner = null,
            bool carveTerrain = false,
            float carveRadius = 1.45f)
        {
            GameObject bolt = new GameObject("PentaLightningBolt");
            Material addMat = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            float dist = Vector3.Distance(start, end);
            float jitterScale = Mathf.Clamp(dist * 0.075f, 0.45f, 3.2f);

            // Garante saturação vibrante para que o raio nunca fique branco lavado!
            Color vividPrimary = EnsureVibrantLightningHue(primary);
            Color vividSecondary = EnsureVibrantLightningHue(secondary.a > 0.1f && (secondary.r + secondary.g + secondary.b) < 2.65f ? secondary : vividPrimary);
            Color hotTintedCore = Color.Lerp(vividPrimary, Color.white, 0.38f);

            const int segs = 18;
            Vector3[] pts = new Vector3[segs];
            Vector3 dir = (end - start).sqrMagnitude > 0.01f ? (end - start).normalized : Vector3.down;
            Vector3 perpA = Vector3.Cross(dir, Vector3.up);
            if (perpA.sqrMagnitude < 0.01f) perpA = Vector3.right;
            perpA.Normalize();
            Vector3 perpB = Vector3.Cross(dir, perpA).normalized;

            for (int i = 0; i < segs; i++)
            {
                float t = i / (float)(segs - 1);
                Vector3 p = Vector3.Lerp(start, end, t);
                if (i > 0 && i < segs - 1)
                {
                    float env = Mathf.Sin(t * Mathf.PI);
                    p += (perpA * Random.Range(-1f, 1f) + perpB * Random.Range(-1f, 1f)) * (jitterScale * env);
                }
                pts[i] = p;
            }

            // Círculo mágico de conjuração no topo do raio (virado para baixo de onde o relâmpago dispara!)
            Transform topCircleTr = null;
            if (spawnTopCircle)
            {
                GameObject topCircleGo = LuminousAoECircleBuilder.CreateGroundMagicCircle(
                    bolt.transform, "LightningSkySummonCircle",
                    radius: Mathf.Clamp(3.0f + width * 9.5f, 3.2f, 5.2f),
                    elementColor: vividPrimary,
                    out _,
                    intensity: 2.85f);
                if (topCircleGo != null)
                {
                    topCircleGo.transform.position = start;
                    topCircleGo.transform.rotation = Quaternion.Euler(180f, Random.Range(0f, 360f), 0f);
                    topCircleGo.transform.localScale = Vector3.one * 0.05f;
                    topCircleTr = topCircleGo.transform;
                }
            }

            // 3 camadas finas e ultra-luminosas com HDR via MaterialPropertyBlock (ZERO branco lavado!)
            LineRenderer haloLr = CreateLightningLine(bolt.transform, "MainBoltHalo", pts, width * 1.45f, width * 0.65f,
                new Color(vividPrimary.r, vividPrimary.g, vividPrimary.b, 0.40f),
                new Color(vividSecondary.r, vividSecondary.g, vividSecondary.b, 0.30f),
                vividPrimary * 2.4f, addMat);

            LineRenderer bodyLr = CreateLightningLine(bolt.transform, "MainBoltBody", pts, width * 0.56f, width * 0.24f,
                vividPrimary, vividSecondary,
                vividPrimary * 4.0f, addMat);

            LineRenderer coreLr = CreateLightningLine(bolt.transform, "MainBoltCore", pts, width * 0.18f, width * 0.07f,
                hotTintedCore, vividPrimary,
                hotTintedCore * 3.4f, addMat);

            LineRenderer[] forkLrs = new LineRenderer[subForks];
            Vector3[][] forkPts = new Vector3[subForks][];
            float[] forkTriggerNorm = new float[subForks];

            for (int f = 0; f < subForks; f++)
            {
                int startIdx = Random.Range(2, segs - 4);
                Vector3 forkStart = pts[startIdx];
                Vector3 forkDir = (dir * 1.35f + perpA * Random.Range(-0.75f, 0.75f) + perpB * Random.Range(-0.75f, 0.75f)).normalized;
                float forkLen = dist * Random.Range(0.18f, 0.36f);
                const int fSegs = 7;
                Vector3[] fPts = new Vector3[fSegs];
                for (int j = 0; j < fSegs; j++)
                {
                    float ft = j / (float)(fSegs - 1);
                    Vector3 fp = forkStart + forkDir * (forkLen * ft);
                    if (j > 0) fp += (perpA * Random.Range(-1f, 1f) + perpB * Random.Range(-1f, 1f)) * (jitterScale * 0.36f * ft);
                    fPts[j] = fp;
                }
                forkPts[f] = fPts;
                forkTriggerNorm[f] = startIdx / (float)(segs - 1);
                forkLrs[f] = CreateLightningLine(bolt.transform, $"Fork_{f}", fPts, width * 0.34f, width * 0.05f,
                    vividPrimary, new Color(vividSecondary.r, vividSecondary.g, vividSecondary.b, 0.55f),
                    vividPrimary * 3.4f, addMat);
            }

            // Luz própria dinâmica do raio (acompanha a ponta caindo e brilha forte no impacto!)
            GameObject flashLightGo = new GameObject("BoltSelfLight");
            flashLightGo.transform.SetParent(bolt.transform, false);
            flashLightGo.transform.position = fallTravelDuration > 0.01f ? start : (end + Vector3.up * 2.2f);
            Light l = flashLightGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = vividPrimary;
            l.intensity = Mathf.Clamp(7.5f + width * 16f, 8f, 18f);
            l.range = Mathf.Clamp(11f + width * 14f, 12f, 22f);
            l.shadows = LightShadows.None;

            if (fallTravelDuration > 0.01f || spawnTopCircle)
            {
                DescendingLightningBoltAnimator anim = bolt.AddComponent<DescendingLightningBoltAnimator>();
                anim.Initialize(
                    pts, haloLr, bodyLr, coreLr,
                    forkLrs, forkPts, forkTriggerNorm,
                    topCircleTr, l,
                    vividPrimary, vividSecondary, width,
                    Mathf.Max(0.01f, fallTravelDuration),
                    Mathf.Max(0.12f, duration),
                    impactProfile, owner, carveTerrain, carveRadius);
            }
            else
            {
                AnimeImpactFX.SpawnFlightMachRing(end + Vector3.up * 0.16f, Vector3.up, vividPrimary * 2.8f, Mathf.Clamp(width * 5.5f, 0.9f, 2.2f));
                Object.Destroy(bolt, duration);
            }
        }

        internal static void TriggerLightningGroundImpactFX(
            Vector3 groundPos, Color vividPrimary, Color vividSecondary, float width,
            ResolvedElementProfile profile, CombatantIdentity owner, bool carveTerrain, float carveRadius)
        {
            // 1) Anel de choque luminoso no chão
            AnimeImpactFX.SpawnFlightMachRing(groundPos + Vector3.up * 0.16f, Vector3.up, vividPrimary * 3.0f, Mathf.Clamp(width * 8.5f, 1.35f, 3.0f));

            // 2) Som de impacto 3D (com throttle de 0.09s para não saturar canais quando 4 raios caem juntos!)
            if (Time.unscaledTime - _lastLightningSfxTime >= 0.09f)
            {
                _lastLightningSfxTime = Time.unscaledTime;
                SpellAudioLibrary.PlayImpact(profile, groundPos);
            }

            // 3) Destruição real de terreno (esculpe pequenas crateras fumegantes onde cada raio acerta!)
            if (carveTerrain)
            {
                ModularSpellExecutor.CarveVoxelsAuthoritative(groundPos, Mathf.Clamp(carveRadius, 0.9f, 2.4f), 0.28f, owner);
            }

            // 4) Efeito de Hit Dinâmico personalizado por elemento (Faíscas + Fumaça/Fluidos/Chamas/Gelo/Rocha!)
            bool isFrost = profile != null && (profile.FreezesTarget || profile.Fusion == ElementalFusion.Glacies
                || profile.Cataclysm == TripleCataclysm.Aurora || profile.Cataclysm == TripleCataclysm.Noxgelu);
            bool isToxic = profile != null && (profile.CorrodesBlocks || profile.Fusion == ElementalFusion.Venenum
                || profile.Cataclysm == TripleCataclysm.Sulfur || profile.Cataclysm == TripleCataclysm.Miasma);
            bool isFire = profile != null && !isFrost && !isToxic && (profile.CreatesMagma || profile.UnquenchableManaBurn || profile.BaseElement == MagicElement.Ignis
                || profile.Fusion == ElementalFusion.Vulcan || profile.Fusion == ElementalFusion.Inferna || profile.Fusion == ElementalFusion.Cineris);
            bool isWater = profile != null && !isFrost && !isToxic && !isFire && (profile.BaseElement == MagicElement.Aqua
                || profile.Cataclysm == TripleCataclysm.Tempestas);
            bool isDark = profile != null && (profile.BaseElement == MagicElement.Umbra || profile.Cataclysm == TripleCataclysm.Noxfulgur
                || profile.Cataclysm == TripleCataclysm.Noxgelu || profile.Fusion == ElementalFusion.Cineris);
            bool isEarth = profile != null && !isFrost && !isToxic && !isFire && !isWater && profile.BaseElement == MagicElement.Terra;

            // Explosão principal de faíscas/estilhaços/labaredas/gotas na cor do elemento
            GameObject hitGo = new GameObject("LightningElementalImpactHit");
            hitGo.SetActive(false);
            hitGo.transform.position = groundPos + Vector3.up * 0.25f;
            ParticleSystem ps = hitGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.25f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.72f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(6.0f, 15.5f);
            main.startSize = (isFrost || isToxic || isFire)
                ? new ParticleSystem.MinMaxCurve(0.45f, 1.15f)
                : new ParticleSystem.MinMaxCurve(0.22f, 0.58f);
            main.startColor = isFire
                ? new ParticleSystem.MinMaxGradient(new Color(1f, 0.45f, 0.08f, 0.95f), new Color(1f, 0.88f, 0.25f, 0.90f))
                : new ParticleSystem.MinMaxGradient(vividPrimary, Color.Lerp(vividSecondary, Color.white, 0.35f));
            main.gravityModifier = isWater ? 1.20f : (isEarth ? 1.35f : (isFire ? -0.35f : (isFrost ? 0.65f : 0.35f)));
            main.maxParticles = 36;
            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 26) });
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Hemisphere;
            sh.radius = 0.62f;
            ParticleSystemRenderer psr = hitGo.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                if (isToxic || isFire)
                    psr.sharedMaterial = SpellElementFlyweight.GetSharedFireMaterial();
                else if (isWater)
                    psr.sharedMaterial = SpellElementFlyweight.GetSharedFluidMaterial();
                else
                    psr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
                if (!isToxic && !isWater && !isFire)
                {
                    psr.renderMode = ParticleSystemRenderMode.Stretch;
                    psr.lengthScale = 3.0f;
                }
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }
            hitGo.SetActive(true);
            ps.Play(true);
            Object.Destroy(hitGo, 1.3f);

            // Pluma secundária de fumaça/ozônio/neve/ácido/poeira subindo da cratera do impacto!
            GameObject puffGo = new GameObject("LightningImpactCraterPuff");
            puffGo.SetActive(false);
            puffGo.transform.position = groundPos + Vector3.up * 0.35f;
            ParticleSystem pps = puffGo.AddComponent<ParticleSystem>();
            var pmain = pps.main;
            pmain.playOnAwake = false;
            pmain.loop = false;
            pmain.duration = 0.25f;
            pmain.simulationSpace = ParticleSystemSimulationSpace.World;
            pmain.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.15f);
            pmain.startSpeed = new ParticleSystem.MinMaxCurve(1.8f, 5.4f);
            pmain.startSize = new ParticleSystem.MinMaxCurve(0.95f, 2.35f);
            Color puffCol = isDark
                ? new Color(0.14f, 0.04f, 0.24f, 0.82f)
                : (isToxic ? new Color(0.45f, 0.92f, 0.16f, 0.74f)
                : (isFrost ? new Color(0.75f, 0.96f, 1.00f, 0.74f)
                : (isFire ? new Color(0.95f, 0.36f, 0.08f, 0.68f)
                : (isEarth ? new Color(0.42f, 0.34f, 0.24f, 0.76f)
                : new Color(vividPrimary.r * 0.65f, vividPrimary.g * 0.65f, vividPrimary.b * 0.75f, 0.64f)))));
            pmain.startColor = new ParticleSystem.MinMaxGradient(puffCol, new Color(puffCol.r, puffCol.g, puffCol.b, 0.22f));
            pmain.gravityModifier = -0.22f;
            pmain.maxParticles = 18;
            var pem = pps.emission;
            pem.rateOverTime = 0f;
            pem.SetBursts(new[] { new ParticleSystem.Burst(0f, 12) });
            var psh = pps.shape;
            psh.shapeType = ParticleSystemShapeType.Circle;
            psh.radius = 0.80f;
            psh.rotation = new Vector3(-90f, 0f, 0f);
            var ppsr = puffGo.GetComponent<ParticleSystemRenderer>();
            if (ppsr != null)
            {
                ppsr.sharedMaterial = SpellElementFlyweight.GetSharedSmokeMaterial();
                ppsr.shadowCastingMode = ShadowCastingMode.Off;
                ppsr.receiveShadows = false;
            }
            puffGo.SetActive(true);
            pps.Play(true);
            Object.Destroy(puffGo, 1.55f);
        }

        private static Color EnsureVibrantLightningHue(Color c)
        {
            Color.RGBToHSV(c, out float h, out float s, out float v);
            if (s < 0.58f) s = 0.72f;
            if (v < 0.85f) v = 1.0f;
            Color res = Color.HSVToRGB(h, s, v);
            res.a = 1f;
            return res;
        }

        private static readonly int LightningBaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int LightningColorId = Shader.PropertyToID("_Color");

        private static LineRenderer CreateLightningLine(Transform parent, string name, Vector3[] pts, float startW, float endW, Color cStart, Color cEnd, Color hdrMpbColor, Material mat)
        {
            GameObject g = new GameObject(name);
            g.transform.SetParent(parent, false);
            LineRenderer lr = g.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.sharedMaterial = mat;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.startColor = cStart;
            lr.endColor = cEnd;
            lr.startWidth = startW;
            lr.endWidth = endW;
            lr.positionCount = pts.Length;
            lr.SetPositions(pts);

            MaterialPropertyBlock b = Mpb;
            b.Clear();
            b.SetColor(LightningBaseColorId, hdrMpbColor);
            b.SetColor(LightningColorId, hdrMpbColor);
            lr.SetPropertyBlock(b);
            return lr;
        }

        public static void DispelEnemySpellsInRadius(Vector3 center, float radius, CombatantIdentity owner, Color fxColor)
        {
            Collider[] hits = Physics.OverlapSphere(center + Vector3.up * 1.2f, radius, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i];
                if (col == null) continue;
                SpellTrap trap = col.GetComponentInParent<SpellTrap>();
                if (trap != null && trap.IsArmed)
                {
                    AnimeImpactFX.SpawnFlightMachRing(col.transform.position, Vector3.up, fxColor * 2.2f, 1.4f);
                    Object.Destroy(trap.gameObject);
                    continue;
                }
                IClashableProjectile proj = col.GetComponentInParent<IClashableProjectile>();
                if (proj != null && proj.IsClashActive && proj.OwnerIdentity != owner)
                {
                    proj.ShatterFromClash(col.transform.position);
                }
            }
        }

        public static void PaintPentaSurface(Vector3 pos, float radius, PentaSpec spec, ResolvedElementProfile profile, Fusion.PlayerRef ownerRef, Vector3 fwd, CombatantIdentity owner = null)
        {
            if (spec == null || spec.SurfacePaint == SurfaceState.Normal) return;
            MagicElement elem = spec.SurfacePaint == SurfaceState.Burning || spec.SurfacePaint == SurfaceState.Molten ? MagicElement.Ignis
                : (spec.SurfacePaint == SurfaceState.Frozen || spec.SurfacePaint == SurfaceState.Wet ? MagicElement.Aqua : MagicElement.Terra);
            ElementalFusion fus = spec.SurfacePaint == SurfaceState.Frozen ? ElementalFusion.Glacies
                : (spec.SurfacePaint == SurfaceState.Molten ? ElementalFusion.Vulcan
                : (spec.SurfacePaint == SurfaceState.Muddy ? ElementalFusion.Lutum
                : (spec.SurfacePaint == SurfaceState.Obsidian ? ElementalFusion.Obside : (profile != null ? profile.Fusion : ElementalFusion.None))));
            VoxelSurfaceStateManager.EnsureInstance().ApplyElementToSurface(pos, radius, elem, ownerRef, fus, fwd);

            float volMult = spec.CircleTier >= 3 ? 1.45f : (spec.CircleTier == 2 ? 1.15f : 0.90f);
            bool poured = MagicFluidSimulationManager.TryPourFromProfile(pos, radius * 0.75f, profile, owner, ownerRef, volMult, fwd);
            if (!poured && spec.SurfacePaint == SurfaceState.Frozen)
            {
                MagicFluidSimulationManager.PourFluid(pos, Mathf.Clamp(radius * 0.72f, 1.8f, 5.5f), 0.25f,
                    MagicFluidType.FrozenIce, owner, ownerRef, MagicFluidSimulationManager.DefaultFluidLifetime);
            }
        }

        // ==================== HELPERS ====================

        private static void SpawnSwordBladeAuraParticles(
            Transform parent, float swordScale, Vector3 swordOffset,
            Color primary, Color accent, bool isFire, bool isDark, bool isElectric)
        {
            // Aura translúcida elegante abraçando a lâmina sem esconder o modelo da espada (fogo mais transparente em Solstitium!)
            GameObject go = new GameObject("SwordElementalBladeAura");
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = swordOffset + Vector3.down * (swordScale * 1.4f);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = 2.0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.05f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.0f, 6.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(swordScale * 0.34f, swordScale * 0.78f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = isDark
                ? new ParticleSystem.MinMaxGradient(new Color(0.05f, 0.01f, 0.10f, 0.52f), new Color(0.60f, 0.18f, 0.96f, 0.42f))
                : new ParticleSystem.MinMaxGradient(new Color(1.0f, 0.40f, 0.06f, 0.36f), new Color(1.0f, 0.78f, 0.22f, 0.30f));
            main.maxParticles = 180;

            var em = ps.emission;
            em.rateOverTime = 95f;

            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = new Vector3(swordScale * 1.10f, swordScale * 6.8f, swordScale * 0.45f);

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.y = isFire ? 9.5f : 6.5f;
            vel.orbitalY = isElectric ? 5.2f : 1.4f;

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 1.4f;
            noise.frequency = 0.6f;

            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            Gradient fg = new Gradient();
            fg.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.22f), new GradientAlphaKey(0.65f, 0.65f), new GradientAlphaKey(0f, 1f) });
            colLife.color = fg;

            var sz = ps.sizeOverLifetime;
            sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.55f), new Keyframe(0.4f, 1.15f), new Keyframe(1f, 0.05f)));

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = isDark
                    ? SpellElementFlyweight.GetSharedSmokeMaterial()
                    : (isFire ? SpellElementFlyweight.GetSharedFireMaterial() : SpellElementFlyweight.GetSharedParticlesMaterial(additive: true));
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }
            go.SetActive(true);
            ps.Play(true);

            // Segunda camada de fagulhas alongadas (Stretch + textura suave, ZERO quadrados flutuando!)
            GameObject spGo = new GameObject("SwordElementalRisingSparks");
            spGo.SetActive(false);
            spGo.transform.SetParent(parent, false);
            spGo.transform.localPosition = swordOffset + Vector3.down * (swordScale * 1.2f);
            ParticleSystem sps = spGo.AddComponent<ParticleSystem>();
            var sm = sps.main;
            sm.playOnAwake = false;
            sm.loop = true;
            sm.duration = 2.0f;
            sm.simulationSpace = ParticleSystemSimulationSpace.World;
            sm.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
            sm.startSpeed = new ParticleSystem.MinMaxCurve(6f, 15f);
            sm.startSize = new ParticleSystem.MinMaxCurve(swordScale * 0.07f, swordScale * 0.16f);
            sm.startColor = isDark ? new Color(0.85f, 0.35f, 1.0f, 0.85f) : new Color(1.0f, 0.80f, 0.28f, 0.82f);
            sm.gravityModifier = -0.55f;
            sm.maxParticles = 140;
            var sem = sps.emission;
            sem.rateOverTime = 78f;
            var ssh = sps.shape;
            ssh.shapeType = ParticleSystemShapeType.Box;
            ssh.scale = new Vector3(swordScale * 1.8f, swordScale * 6.8f, swordScale * 1.2f);
            var spsr = spGo.GetComponent<ParticleSystemRenderer>();
            if (spsr != null)
            {
                spsr.renderMode = ParticleSystemRenderMode.Stretch;
                spsr.lengthScale = 3.4f;
                spsr.velocityScale = 0.08f;
                spsr.sharedMaterial = SpellElementFlyweight.GetSharedFireMaterial();
                spsr.shadowCastingMode = ShadowCastingMode.Off;
                spsr.receiveShadows = false;
            }
            spGo.SetActive(true);
            sps.Play(true);
        }

        private static void SpawnColossusTrailParticles(
            Transform parent, string name, Color colA, Color colB,
            float radius, float rate, float sizeMin, float sizeMax,
            bool useSmoke = false, bool useFire = false, bool useFluid = false)
        {
            GameObject go = new GameObject(name);
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = 2.0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 1.05f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 2.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(colA, colB);
            main.maxParticles = 96;

            var em = ps.emission;
            em.rateOverTime = rate;

            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = Mathf.Max(0.4f, radius);

            var sz = ps.sizeOverLifetime;
            sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.75f), new Keyframe(0.45f, 1.15f), new Keyframe(1f, 0.08f)));

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = useSmoke
                    ? SpellElementFlyweight.GetSharedSmokeMaterial()
                    : (useFire ? SpellElementFlyweight.GetSharedFireMaterial()
                    : (useFluid ? SpellElementFlyweight.GetSharedFluidMaterial() : SpellElementFlyweight.GetSharedParticlesMaterial(additive: true)));
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }
            go.SetActive(true);
            ps.Play(true);
        }

        private static ParticleSystem CreateEclipseSmokeParticles(
            Transform parent, string name, Vector3 localPos, float radius, float rate,
            float sizeMin, float sizeMax, Color startCol, Color midCol, Color endCol, float riseSpeed, float radialOut)
        {
            GameObject go = new GameObject(name);
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = 2.0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.65f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = startCol;
            main.maxParticles = 150;

            var em = ps.emission;
            em.rateOverTime = rate;

            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Circle;
            sh.radius = radius;
            sh.radiusThickness = 0.28f;
            sh.rotation = new Vector3(-90f, 0f, 0f);

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.y = riseSpeed;
            vel.radial = radialOut;

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.85f;
            noise.frequency = 0.45f;

            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(startCol, 0f), new GradientColorKey(midCol, 0.45f), new GradientColorKey(endCol, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(startCol.a, 0.16f), new GradientAlphaKey(midCol.a, 0.58f), new GradientAlphaKey(0f, 1f) });
            colLife.color = g;

            var sz = ps.sizeOverLifetime;
            sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.55f), new Keyframe(0.55f, 1.30f), new Keyframe(1f, 0.35f)));

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = SpellElementFlyweight.GetSharedSmokeMaterial();
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }

            go.SetActive(true);
            ps.Play(true);
            return ps;
        }

        private static GameObject CreateNoColPrimitive(string name, PrimitiveType type, Transform parent, Vector3 localPos, Quaternion localRot, Vector3 localScale, Material sharedMat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Collider c = go.GetComponent<Collider>();
            if (c != null) Object.Destroy(c);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = sharedMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            return go;
        }

        private static GameObject CreateMeshChild(string name, Transform parent, Mesh mesh, Vector3 localPos, Quaternion localRot, Vector3 localScale, Material sharedMat)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;
            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = sharedMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        public static void ApplySolidOrCrystalMpb(Renderer r, bool isCrystal, Color baseCol, Color accentCol, float crackIntensity, float noiseScale = 6.0f, float dissolveAmount = 0f)
        {
            if (r == null) return;
            Mpb.Clear();
            Mpb.SetColor(BaseColorId, baseCol);
            Mpb.SetColor(ShadowColorId, baseCol * 0.42f);
            Mpb.SetColor(RimColorId, accentCol * 2.2f);
            if (!isCrystal)
            {
                Mpb.SetColor(CrackColorId, accentCol * 2.4f);
                Mpb.SetFloat(CrackIntensityId, crackIntensity);
                Mpb.SetFloat(NoiseScaleId, noiseScale);
                Mpb.SetFloat(DissolveAmountId, dissolveAmount);
                Mpb.SetVector(DissolveRangeId, new Vector4(-5.6f, 4.2f, 0.22f, 0f));
            }
            r.SetPropertyBlock(Mpb);
        }

        public static void ApplyRockMountainMpb(Renderer r, Color baseCol, Color shadowCol, Color fissureCol, Color rimCol, float crackIntensity, float noiseScale = 3.5f)
        {
            if (r == null) return;
            Mpb.Clear();
            Mpb.SetColor(BaseColorId, baseCol);
            Mpb.SetColor(ShadowColorId, shadowCol);
            Mpb.SetColor(CrackColorId, fissureCol);
            Mpb.SetFloat(CrackIntensityId, crackIntensity);
            Mpb.SetColor(RimColorId, rimCol);
            Mpb.SetFloat(NoiseScaleId, noiseScale);
            Mpb.SetFloat(DissolveAmountId, 0f);
            r.SetPropertyBlock(Mpb);
        }

        private static void ApplySingularityMpb(Renderer r, Color rimHdr, float rimPower)
        {
            if (r == null) return;
            Mpb.Clear();
            Mpb.SetColor(RimColorId, rimHdr);
            Mpb.SetFloat(RimPowerId, rimPower);
            r.SetPropertyBlock(Mpb);
        }

        private static void ApplyVortexMpb(Renderer r, Color c1, Color c2, float rot, float rise, float alpha)
        {
            if (r == null) return;
            Mpb.Clear();
            Mpb.SetColor(BaseColorId, c1);
            Mpb.SetColor(SecondaryColorId, c2);
            Mpb.SetVector(ScrollSpeedId, new Vector4(rot, rise, 0f, 0f));
            Mpb.SetFloat(AlphaFadeId, alpha);
            r.SetPropertyBlock(Mpb);
        }
    }

    // ==================== ANIMADOR DE INVOCAÇÃO ÉPICA & CORTE FINAL DA LUA CRESCENTE (DIESIRAE / ECLIPSA) ====================
    public sealed class CrescentMoonDynamicAnimator : MonoBehaviour
    {
        public const float SpawnDuration = 1.25f;
        public const float DefaultSlashCloseDuration = 1.05f;

        private static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
        private static readonly int CoronaColorId = Shader.PropertyToID("_CoronaColor");
        private static readonly int DarkTintId = Shader.PropertyToID("_DarkTint");
        private static readonly int ScrollSpeedId = Shader.PropertyToID("_ScrollSpeed");
        private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
        private static readonly int DissolveId = Shader.PropertyToID("_Dissolve");

        private Transform _sickleTransform;
        private Renderer _sickleRenderer;
        private Renderer _veilRenderer;
        private ParticleSystem _hornSmoke;
        private Vector3 _baseSickleScale;
        private float _moonDiameter;
        private Color _bodyCol;
        private Color _rimGlow;
        private Color _darkInk;
        private bool _isCrimson;

        private float _age;
        private bool _spawnSlashFired;
        private bool _closing;
        private float _closeElapsed;
        private float _closeDuration = DefaultSlashCloseDuration;
        private bool _slashFired;
        private int _penumbraToken = -1;
        private MaterialPropertyBlock _mpb;

        public void Configure(
            Transform sickle, Renderer sickleR, Renderer veilR, ParticleSystem hornSmoke,
            float moonDiameter, Color bodyCol, Color rimGlow, Color darkInk, bool isCrimson)
        {
            _sickleTransform = sickle;
            _sickleRenderer = sickleR;
            _veilRenderer = veilR;
            _hornSmoke = hornSmoke;
            _baseSickleScale = sickle != null ? sickle.localScale : Vector3.one;
            _moonDiameter = moonDiameter;
            _bodyCol = bodyCol;
            _rimGlow = rimGlow;
            _darkInk = darkInk;
            _isCrimson = isCrimson;
            _mpb = new MaterialPropertyBlock();

            // 1) Mergulha TODO o céu, nuvens, sol, luz ambiente e névoa do jogo em PENUMBRA de Eclipse!
            _penumbraToken = EclipsePenumbraAtmosphereController.Acquire(_isCrimson);

            // 2) Fase 1 de surgimento: Vórtice de fumaça negra + anel de pressão celeste condensando no céu!
            SpawnAshDissolveBurst(transform.position, _moonDiameter * 0.72f, _darkInk, _rimGlow);
            AnimeImpactFX.SpawnFlightMachRing(transform.position, Vector3.up, _rimGlow * 1.4f, _moonDiameter * 0.85f);

            if (_sickleTransform != null)
                _sickleTransform.localScale = Vector3.one * 0.01f;
        }

        public void HoldThenSlashDissipate(float holdSeconds, GameObject rootToDestroy, float slashDuration = DefaultSlashCloseDuration)
        {
            StartCoroutine(HoldThenSlashRoutine(Mathf.Max(0.2f, holdSeconds), rootToDestroy, slashDuration));
        }

        private IEnumerator HoldThenSlashRoutine(float holdSeconds, GameObject rootToDestroy, float slashDuration)
        {
            yield return new WaitForSeconds(holdSeconds);
            BeginSlashDissipate(slashDuration);
            yield return new WaitForSeconds(slashDuration + 0.15f);
            if (rootToDestroy != null) Destroy(rootToDestroy);
            else Destroy(gameObject);
        }

        public void BeginSlashDissipate(float duration = DefaultSlashCloseDuration)
        {
            if (_closing) return;
            _closing = true;
            _closeElapsed = 0f;
            _closeDuration = Mathf.Max(0.45f, duration);
            _slashFired = false;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _age += dt;

            if (!_closing)
            {
                EclipsePenumbraAtmosphereController.SetWeight(_penumbraToken, Mathf.Clamp01(_age / 0.85f), _isCrimson);

                // INVOCAÇÃO ÉPICA EM 2 ETAPAS (1.25s):
                // 0.00s..0.42s: Nuvens negras e pressão convergem no céu ->
                // 0.42s: CORTE COLOSSAL rasga o céu + duplo anel de choque -> Lua Crescente gigante emerge majestosamente!
                if (!_spawnSlashFired && _age >= 0.42f)
                {
                    _spawnSlashFired = true;
                    SpawnMoonSlashBeam(transform.position, _moonDiameter * 2.8f, angleDeg: 18f, Color.Lerp(_rimGlow, Color.white, 0.40f) * 1.6f, 0.48f);
                    SpawnMoonSlashBeam(transform.position, _moonDiameter * 2.1f, angleDeg: -14f, _rimGlow * 1.4f, 0.38f);
                    AnimeImpactFX.SpawnFlightMachRing(transform.position, Vector3.up, _rimGlow * 1.8f, _moonDiameter * 1.15f);
                    SpawnAshDissolveBurst(transform.position, _moonDiameter * 0.55f, _darkInk, _rimGlow);
                }

                if (_age < 0.42f)
                {
                    float chargeP = Mathf.Clamp01(_age / 0.42f);
                    if (_sickleTransform != null)
                        _sickleTransform.localScale = new Vector3(_baseSickleScale.x * 0.04f, _baseSickleScale.y * Mathf.Lerp(0.05f, 1.35f, chargeP * chargeP), _baseSickleScale.z);
                    return;
                }

                float revealP = Mathf.Clamp01((_age - 0.42f) / (SpawnDuration - 0.42f));
                float ease = 1f - Mathf.Pow(1f - revealP, 3f);
                float overshoot = revealP < 0.70f ? Mathf.Lerp(0.06f, 1.08f, ease / 0.70f) : Mathf.Lerp(1.08f, 1.0f, (revealP - 0.70f) / 0.30f);

                if (_sickleTransform != null)
                {
                    float breathe = revealP >= 1f ? (1f + Mathf.Sin(_age * 2.8f) * 0.025f) : 1f;
                    _sickleTransform.localScale = new Vector3(
                        _baseSickleScale.x * Mathf.Clamp(overshoot, 0.05f, 1.12f) * breathe,
                        _baseSickleScale.y * Mathf.Lerp(1.30f, 1.0f, ease) * breathe,
                        _baseSickleScale.z);
                    _sickleTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(-44f, 0f, ease));
                }
                return;
            }

            // Fase de Encerramento: Corte diagonal luminoso rasga a meia-lua -> dissolve em cinzas espirituais subindo!
            _closeElapsed += dt;
            float cp = Mathf.Clamp01(_closeElapsed / _closeDuration);

            if (!_slashFired && cp >= 0.12f)
            {
                _slashFired = true;
                SpawnMoonSlashBeam(transform.position, _moonDiameter * 2.8f, angleDeg: -32f, Color.Lerp(_rimGlow, Color.white, 0.45f) * 1.55f, 0.45f);
                SpawnAshDissolveBurst(transform.position, _moonDiameter * 0.72f, _darkInk, _rimGlow);
                if (_hornSmoke != null) _hornSmoke.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }

            float dissolve = Mathf.Clamp01((cp - 0.12f) / 0.85f);
            if (_sickleTransform != null)
            {
                _sickleTransform.localScale = _baseSickleScale * (1f + dissolve * 0.14f);
                _sickleTransform.localPosition = new Vector3(0f, dissolve * 1.4f, 0f);
            }

            if (_sickleRenderer != null)
            {
                _mpb.Clear();
                _mpb.SetColor(CoreColorId, _bodyCol * (1f + (1f - dissolve) * 0.5f));
                _mpb.SetColor(CoronaColorId, _rimGlow * 1.5f);
                _mpb.SetColor(DarkTintId, _darkInk);
                _mpb.SetVector(ScrollSpeedId, new Vector4(0.32f, 0.22f, 5.4f, 0.0f));
                _mpb.SetFloat(AlphaId, 1f - dissolve * 0.35f);
                _mpb.SetFloat(DissolveId, dissolve);
                _sickleRenderer.SetPropertyBlock(_mpb);
            }

            if (_veilRenderer != null)
            {
                _mpb.Clear();
                _mpb.SetColor(CoreColorId, _darkInk);
                _mpb.SetColor(CoronaColorId, _rimGlow);
                _mpb.SetColor(DarkTintId, new Color(0.015f, 0.008f, 0.025f, 1f));
                _mpb.SetVector(ScrollSpeedId, new Vector4(0.25f, 0.18f, 4.0f, 1.0f));
                _mpb.SetFloat(AlphaId, 0.54f * (1f - dissolve));
                _mpb.SetFloat(DissolveId, dissolve);
                _veilRenderer.SetPropertyBlock(_mpb);
            }

            if (cp >= 1f)
            {
                RestoreAmbient();
            }
            else
            {
                EclipsePenumbraAtmosphereController.SetWeight(_penumbraToken, 1f - cp, _isCrimson);
            }
        }

        private void OnDestroy() => RestoreAmbient();

        private void RestoreAmbient()
        {
            if (_penumbraToken >= 0)
            {
                EclipsePenumbraAtmosphereController.Release(_penumbraToken);
                _penumbraToken = -1;
            }
        }

        private static void SpawnMoonSlashBeam(Vector3 center, float length, float angleDeg, Color col, float dur)
        {
            GameObject go = new GameObject("CrescentMoonSlashFlash");
            go.transform.position = center;
            Camera cam = Camera.main;
            Vector3 right = cam != null ? cam.transform.right : Vector3.right;
            Vector3 up = cam != null ? cam.transform.up : Vector3.up;
            Vector3 slashDir = (right * Mathf.Cos(angleDeg * Mathf.Deg2Rad) + up * Mathf.Sin(angleDeg * Mathf.Deg2Rad)).normalized;

            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 3;
            lr.SetPosition(0, center - slashDir * (length * 0.5f));
            lr.SetPosition(1, center);
            lr.SetPosition(2, center + slashDir * (length * 0.5f));
            lr.startWidth = 0.08f;
            lr.endWidth = 0.08f;
            AnimationCurve widthCurve = new AnimationCurve(new Keyframe(0f, 0.05f), new Keyframe(0.5f, 1.2f), new Keyframe(1f, 0.05f));
            lr.widthCurve = widthCurve;
            lr.widthMultiplier = Mathf.Clamp(length * 0.085f, 0.65f, 2.2f);
            lr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            lr.startColor = col;
            lr.endColor = col;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            Destroy(go, dur);
        }

        private static void SpawnAshDissolveBurst(Vector3 center, float radius, Color darkCol, Color accentCol)
        {
            GameObject go = new GameObject("CrescentAshDissipateBurst");
            go.SetActive(false);
            go.transform.position = center;
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.5f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.95f, 1.85f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 6.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.65f, 2.2f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.03f, 0.01f, 0.05f, 0.92f), new Color(accentCol.r * 0.6f, accentCol.g * 0.25f, accentCol.b * 0.45f, 0.78f));
            main.gravityModifier = -0.35f;
            main.maxParticles = 64;
            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 48) });
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = radius;
            var psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = SpellElementFlyweight.GetSharedSmokeMaterial();
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }
            go.SetActive(true);
            ps.Play(true);
            Destroy(go, 2.3f);
        }
    }

    // ==================== CONTROLADOR GLOBAL DE PENUMBRA NO CÉU E AMBIENTE (DIESIRAE / ECLIPSA) ====================
    public sealed class EclipsePenumbraAtmosphereController : MonoBehaviour
    {
        private static readonly int ZenithColorId = Shader.PropertyToID("_ZenithColor");
        private static readonly int MidSkyColorId = Shader.PropertyToID("_MidSkyColor");
        private static readonly int HorizonColorId = Shader.PropertyToID("_HorizonColor");
        private static readonly int GroundColorId = Shader.PropertyToID("_GroundColor");
        private static readonly int SunColorId = Shader.PropertyToID("_SunColor");
        private static readonly int SunHaloIntensityId = Shader.PropertyToID("_SunHaloIntensity");
        private static readonly int CloudColorId = Shader.PropertyToID("_CloudColor");

        private static EclipsePenumbraAtmosphereController _instance;
        private static int _nextToken = 1;
        private readonly System.Collections.Generic.Dictionary<int, (float weight, bool crimson)> _activeTokens =
            new System.Collections.Generic.Dictionary<int, (float, bool)>();

        private bool _captured;
        private Material _skyMat;
        private Color _origZenith, _origMidSky, _origHorizon, _origGround, _origSunCol, _origCloudCol;
        private float _origSunHalo;
        private Light _sunLight;
        private Color _origDirColor;
        private float _origDirIntensity;
        private Color _origAmbSky, _origAmbEq, _origAmbGnd;
        private float _origAmbIntensity;
        private bool _origFog;
        private Color _origFogCol;
        private float _origFogStart, _origFogEnd;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _instance = null;
            _nextToken = 1;
        }

        private static EclipsePenumbraAtmosphereController Ensure()
        {
            if (_instance != null) return _instance;
            GameObject go = new GameObject("EclipsePenumbraAtmosphereController");
            _instance = go.AddComponent<EclipsePenumbraAtmosphereController>();
            return _instance;
        }

        public static int Acquire(bool isCrimson)
        {
            var ctrl = Ensure();
            ctrl.CaptureOriginalsIfNeeded();
            int token = _nextToken++;
            ctrl._activeTokens[token] = (0.01f, isCrimson);
            return token;
        }

        public static void SetWeight(int token, float weight, bool isCrimson)
        {
            if (_instance == null || token < 0 || !_instance._activeTokens.ContainsKey(token)) return;
            _instance._activeTokens[token] = (Mathf.Clamp01(weight), isCrimson);
        }

        public static void Release(int token)
        {
            if (_instance == null || token < 0) return;
            _instance._activeTokens.Remove(token);
            if (_instance._activeTokens.Count == 0)
                _instance.RestoreOriginals();
        }

        private void CaptureOriginalsIfNeeded()
        {
            if (_captured) return;
            _skyMat = RenderSettings.skybox;
            if (_skyMat != null)
            {
                if (_skyMat.HasProperty(ZenithColorId)) _origZenith = _skyMat.GetColor(ZenithColorId);
                if (_skyMat.HasProperty(MidSkyColorId)) _origMidSky = _skyMat.GetColor(MidSkyColorId);
                if (_skyMat.HasProperty(HorizonColorId)) _origHorizon = _skyMat.GetColor(HorizonColorId);
                if (_skyMat.HasProperty(GroundColorId)) _origGround = _skyMat.GetColor(GroundColorId);
                if (_skyMat.HasProperty(SunColorId)) _origSunCol = _skyMat.GetColor(SunColorId);
                if (_skyMat.HasProperty(SunHaloIntensityId)) _origSunHalo = _skyMat.GetFloat(SunHaloIntensityId);
                if (_skyMat.HasProperty(CloudColorId)) _origCloudCol = _skyMat.GetColor(CloudColorId);
            }

            _sunLight = RenderSettings.sun;
            if (_sunLight == null)
            {
                Light[] lights = FindObjectsByType<Light>();
                for (int i = 0; i < lights.Length; i++)
                    if (lights[i] != null && lights[i].type == LightType.Directional) { _sunLight = lights[i]; break; }
            }
            if (_sunLight != null)
            {
                _origDirColor = _sunLight.color;
                _origDirIntensity = _sunLight.intensity;
            }

            _origAmbSky = RenderSettings.ambientSkyColor;
            _origAmbEq = RenderSettings.ambientEquatorColor;
            _origAmbGnd = RenderSettings.ambientGroundColor;
            _origAmbIntensity = RenderSettings.ambientIntensity;
            _origFog = RenderSettings.fog;
            _origFogCol = RenderSettings.fogColor;
            _origFogStart = RenderSettings.fogStartDistance;
            _origFogEnd = RenderSettings.fogEndDistance;
            _captured = true;
        }

        private void LateUpdate()
        {
            if (!_captured || _activeTokens.Count == 0) return;

            float maxW = 0f;
            bool anyCrimson = false;
            foreach (var kv in _activeTokens)
            {
                if (kv.Value.weight > maxW) maxW = kv.Value.weight;
                if (kv.Value.crimson && kv.Value.weight > 0.05f) anyCrimson = true;
            }

            // Penumbra de Eclipse: crepúsculo carmesim-sombrio (Diesirae) ou índigo-lunar (Eclipsa)
            Color pZenith = anyCrimson ? new Color(0.03f, 0.01f, 0.05f, 1f) : new Color(0.02f, 0.03f, 0.09f, 1f);
            Color pMid = anyCrimson ? new Color(0.11f, 0.025f, 0.09f, 1f) : new Color(0.06f, 0.07f, 0.19f, 1f);
            Color pHorizon = anyCrimson ? new Color(0.32f, 0.065f, 0.12f, 1f) : new Color(0.15f, 0.14f, 0.30f, 1f);
            Color pGround = anyCrimson ? new Color(0.03f, 0.01f, 0.04f, 1f) : new Color(0.03f, 0.03f, 0.07f, 1f);
            Color pSun = anyCrimson ? new Color(0.55f, 0.10f, 0.16f, 1f) : new Color(0.38f, 0.44f, 0.78f, 1f);
            Color pCloud = anyCrimson ? new Color(0.16f, 0.06f, 0.12f, 1f) : new Color(0.14f, 0.15f, 0.26f, 1f);

            if (_skyMat != null)
            {
                if (_skyMat.HasProperty(ZenithColorId)) _skyMat.SetColor(ZenithColorId, Color.Lerp(_origZenith, pZenith, maxW));
                if (_skyMat.HasProperty(MidSkyColorId)) _skyMat.SetColor(MidSkyColorId, Color.Lerp(_origMidSky, pMid, maxW));
                if (_skyMat.HasProperty(HorizonColorId)) _skyMat.SetColor(HorizonColorId, Color.Lerp(_origHorizon, pHorizon, maxW));
                if (_skyMat.HasProperty(GroundColorId)) _skyMat.SetColor(GroundColorId, Color.Lerp(_origGround, pGround, maxW));
                if (_skyMat.HasProperty(SunColorId)) _skyMat.SetColor(SunColorId, Color.Lerp(_origSunCol, pSun, maxW));
                if (_skyMat.HasProperty(SunHaloIntensityId)) _skyMat.SetFloat(SunHaloIntensityId, Mathf.Lerp(_origSunHalo, 0.22f, maxW));
                if (_skyMat.HasProperty(CloudColorId)) _skyMat.SetColor(CloudColorId, Color.Lerp(_origCloudCol, pCloud, maxW));
            }

            if (_sunLight != null)
            {
                _sunLight.color = Color.Lerp(_origDirColor, anyCrimson ? new Color(0.65f, 0.24f, 0.34f, 1f) : new Color(0.45f, 0.52f, 0.85f, 1f), maxW);
                _sunLight.intensity = Mathf.Lerp(_origDirIntensity, 0.28f, maxW);
            }

            RenderSettings.ambientSkyColor = Color.Lerp(_origAmbSky, anyCrimson ? new Color(0.15f, 0.05f, 0.14f, 1f) : new Color(0.10f, 0.12f, 0.25f, 1f), maxW);
            RenderSettings.ambientEquatorColor = Color.Lerp(_origAmbEq, anyCrimson ? new Color(0.24f, 0.07f, 0.13f, 1f) : new Color(0.14f, 0.14f, 0.26f, 1f), maxW);
            RenderSettings.ambientGroundColor = Color.Lerp(_origAmbGnd, new Color(0.05f, 0.02f, 0.06f, 1f), maxW);
            RenderSettings.ambientIntensity = Mathf.Lerp(_origAmbIntensity, 0.34f, maxW);

            RenderSettings.fog = true;
            RenderSettings.fogColor = Color.Lerp(_origFogCol, anyCrimson ? new Color(0.18f, 0.05f, 0.10f, 1f) : new Color(0.09f, 0.10f, 0.22f, 1f), maxW);
            RenderSettings.fogStartDistance = Mathf.Lerp(_origFogStart, 24f, maxW);
            RenderSettings.fogEndDistance = Mathf.Lerp(_origFogEnd, 165f, maxW);
        }

        private void RestoreOriginals()
        {
            if (!_captured) return;
            if (_skyMat != null)
            {
                if (_skyMat.HasProperty(ZenithColorId)) _skyMat.SetColor(ZenithColorId, _origZenith);
                if (_skyMat.HasProperty(MidSkyColorId)) _skyMat.SetColor(MidSkyColorId, _origMidSky);
                if (_skyMat.HasProperty(HorizonColorId)) _skyMat.SetColor(HorizonColorId, _origHorizon);
                if (_skyMat.HasProperty(GroundColorId)) _skyMat.SetColor(GroundColorId, _origGround);
                if (_skyMat.HasProperty(SunColorId)) _skyMat.SetColor(SunColorId, _origSunCol);
                if (_skyMat.HasProperty(SunHaloIntensityId)) _skyMat.SetFloat(SunHaloIntensityId, _origSunHalo);
                if (_skyMat.HasProperty(CloudColorId)) _skyMat.SetColor(CloudColorId, _origCloudCol);
            }
            if (_sunLight != null)
            {
                _sunLight.color = _origDirColor;
                _sunLight.intensity = _origDirIntensity;
            }
            RenderSettings.ambientSkyColor = _origAmbSky;
            RenderSettings.ambientEquatorColor = _origAmbEq;
            RenderSettings.ambientGroundColor = _origAmbGnd;
            RenderSettings.ambientIntensity = _origAmbIntensity;
            RenderSettings.fog = _origFog;
            RenderSettings.fogColor = _origFogCol;
            RenderSettings.fogStartDistance = _origFogStart;
            RenderSettings.fogEndDistance = _origFogEnd;
            _captured = false;
        }

        private void OnDestroy()
        {
            RestoreOriginals();
            if (_instance == this) _instance = null;
        }
    }

    // ==================== IMPACTO & ENCERRAMENTO SEM ENCOLHER (DISSOLVE / SHATTER / CRUMBLE!) ====================
    public sealed class PentaImpaledColossusBehaviour : MonoBehaviour
    {
        private static readonly int DissolveAmountId = Shader.PropertyToID("_DissolveAmount");
        private static readonly int DissolveRangeId = Shader.PropertyToID("_DissolveRange");
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");

        private Vector3 _impaledPos;
        private ColossusEndingStyle _endStyle;
        private Color _primary;
        private Color _secondary;
        private bool _isDark;
        private bool _isThirdCircle;
        private float _holdDuration;
        private float _elapsed;
        private bool _endingStarted;
        private float _endElapsed;
        private Renderer[] _renderers;
        private MaterialPropertyBlock _mpb;

        public void Configure(
            Vector3 impaledPos, ColossusEndingStyle endStyle,
            Color primary, Color secondary, bool isDark, bool isThirdCircle, float holdDuration = 2.2f)
        {
            _impaledPos = impaledPos;
            _endStyle = endStyle;
            _primary = primary;
            _secondary = secondary;
            _isDark = isDark;
            _isThirdCircle = isThirdCircle;
            _holdDuration = Mathf.Max(0.6f, holdDuration);
            _elapsed = 0f;
            _renderers = GetComponentsInChildren<Renderer>(true);
            _mpb = new MaterialPropertyBlock();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _elapsed += dt;

            // Tremor violento inicial de impacto ao cravar na terra!
            if (_elapsed < 0.28f)
            {
                float vib = (1f - _elapsed / 0.28f) * (_isThirdCircle ? 0.55f : 0.32f);
                transform.position = _impaledPos + new Vector3(
                    Mathf.Sin(_elapsed * 95f) * vib,
                    Mathf.Cos(_elapsed * 110f) * vib * 0.25f,
                    Mathf.Sin(_elapsed * 82f) * vib);
                return;
            }

            if (!_endingStarted)
            {
                transform.position = _impaledPos;
                if (_elapsed >= _holdDuration)
                {
                    _endingStarted = true;
                    _endElapsed = 0f;
                    // Para partículas contínuas antes de estilhaçar/dissolver
                    ParticleSystem[] pss = GetComponentsInChildren<ParticleSystem>(true);
                    for (int i = 0; i < pss.Length; i++)
                        pss[i]?.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
                return;
            }

            _endElapsed += dt;

            if (_endStyle == ColossusEndingStyle.SwordEmberDissolve)
            {
                // Espada Celestial queima e dissolve de baixo para cima (da ponta cravada ao pomo) virando brasas luminosas!
                const float dissolveDur = 1.20f;
                float p = Mathf.Clamp01(_endElapsed / dissolveDur);

                if (_renderers != null)
                {
                    for (int i = 0; i < _renderers.Length; i++)
                    {
                        Renderer r = _renderers[i];
                        if (r == null) continue;
                        if (r.name == "CelestialGiantSword")
                        {
                            r.GetPropertyBlock(_mpb);
                            _mpb.SetFloat(DissolveAmountId, p);
                            _mpb.SetVector(DissolveRangeId, new Vector4(-5.6f, 4.2f, 0.25f, 0f));
                            r.SetPropertyBlock(_mpb);
                        }
                        else if (r.name == "CelestialSwordAura" || r.name.Contains("Circle") || r.name.Contains("Rune"))
                        {
                            if (p > 0.25f) r.enabled = false;
                        }
                    }
                }

                if (_endElapsed - dt <= 0.02f)
                {
                    SpawnSwordDissolveEmbers(_impaledPos, _primary, _secondary, _isDark, _isThirdCircle);
                }

                if (p >= 1f) Destroy(gameObject);
            }
            else
            {
                // CrystalShatter (Hyperborea / Crystallum) ou RockCrumble (Orcus / Colossus):
                // Vibra 0.26s com brilho de fratura -> EXPLODE em 28-34 estilhaços 3D reais caindo com gravidade (ZERO encolher!)
                if (_endElapsed < 0.26f)
                {
                    float shiver = (_endElapsed / 0.26f) * 0.42f;
                    transform.position = _impaledPos + new Vector3(
                        Mathf.Sin(_endElapsed * 140f) * shiver,
                        0f,
                        Mathf.Cos(_endElapsed * 125f) * shiver);
                    if (_endStyle == ColossusEndingStyle.CrystalShatter && _renderers != null)
                    {
                        for (int i = 0; i < _renderers.Length; i++)
                        {
                            if (_renderers[i] == null) continue;
                            _renderers[i].GetPropertyBlock(_mpb);
                            _mpb.SetColor(RimColorId, Color.white * (2.5f + _endElapsed * 12f));
                            _renderers[i].SetPropertyBlock(_mpb);
                        }
                    }
                    return;
                }

                bool isCrys = _endStyle == ColossusEndingStyle.CrystalShatter;
                PentaVisualExtensions.SpawnShatterOrCrumbleDebris(
                    _impaledPos + Vector3.up * (_isThirdCircle ? 6.5f : 3.2f),
                    isCrys ? _primary : (_isDark ? new Color(0.10f, 0.04f, 0.18f, 1f) : new Color(0.42f, 0.34f, 0.25f, 1f)),
                    _secondary,
                    isCrystal: isCrys,
                    isDark: _isDark,
                    chunkCount: _isThirdCircle ? 32 : 20,
                    radius: _isThirdCircle ? 6.5f : 3.4f,
                    speed: _isThirdCircle ? 18.5f : 12.5f,
                    chunkScale: _isThirdCircle ? 1.55f : 0.95f);

                AnimeImpactFX.SpawnFlightMachRing(_impaledPos + Vector3.up * 0.5f, Vector3.up, _primary * 2.0f, _isThirdCircle ? 8.5f : 4.5f);
                Destroy(gameObject);
            }
        }

        private static void SpawnSwordDissolveEmbers(Vector3 basePos, Color primary, Color accent, bool isDark, bool isThirdCircle)
        {
            GameObject go = new GameObject("SwordDissolveRisingEmbers");
            go.SetActive(false);
            go.transform.position = basePos + Vector3.up * (isThirdCircle ? 16f : 8f);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 1.15f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.75f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3.5f, 11.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.45f, 1.45f);
            main.startColor = isDark
                ? new ParticleSystem.MinMaxGradient(new Color(0.65f, 0.22f, 1.0f, 0.95f), new Color(0.14f, 0.03f, 0.24f, 0.85f))
                : new ParticleSystem.MinMaxGradient(primary, Color.Lerp(accent, Color.white, 0.5f));
            main.gravityModifier = -0.55f; // Brasas sobem para o céu!
            main.maxParticles = 140;
            var em = ps.emission;
            em.rateOverTime = 95f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = isThirdCircle ? new Vector3(5.5f, 34f, 3.5f) : new Vector3(3.0f, 18f, 2.0f);
            var psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = isDark
                    ? SpellElementFlyweight.GetSharedSmokeMaterial()
                    : SpellElementFlyweight.GetSharedFireMaterial();
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }
            go.SetActive(true);
            ps.Play(true);
            Destroy(go, 3.2f);
        }
    }

    // ==================== FÍSICA LEVE DOS ESTILHAÇOS 3D (SHATTER / CRUMBLE) ====================
    public sealed class ShatterDebrisGroupBehaviour : MonoBehaviour
    {
        private Transform[] _chunks;
        private Vector3[] _vels;
        private Vector3[] _angVels;
        private float _lifetime;
        private float _elapsed;

        public void Launch(Transform[] chunks, Vector3[] vels, Vector3[] angVels, float lifetime)
        {
            _chunks = chunks;
            _vels = vels;
            _angVels = angVels;
            _lifetime = lifetime;
        }

        private void Update()
        {
            if (_chunks == null) return;
            float dt = Time.deltaTime;
            _elapsed += dt;
            float fadeStart = _lifetime * 0.65f;
            float scaleMult = _elapsed > fadeStart ? Mathf.Clamp01(1f - (_elapsed - fadeStart) / (_lifetime - fadeStart)) : 1f;

            for (int i = 0; i < _chunks.Length; i++)
            {
                Transform t = _chunks[i];
                if (t == null) continue;
                _vels[i] += Vector3.down * (26f * dt);
                t.position += _vels[i] * dt;
                t.Rotate(_angVels[i] * dt, Space.Self);
                if (scaleMult < 0.99f)
                    t.localScale *= Mathf.Lerp(1f, 0.92f, dt * 8f);
            }

            if (_elapsed >= _lifetime)
                Destroy(gameObject);
        }
    }

    // ==================== TELEGRAPH DE TEMPESTADE ELÉTRICA (ANTES DO RAIO INSTANTÂNEO!) ====================
    public sealed class TitanicStormTelegraphBehaviour : MonoBehaviour
    {
        private Color _primary;
        private Color _hotCore;
        private float _baseScale;
        private bool _isThirdCircle;
        private float _leaderTimer;

        public void Configure(Color primary, Color hotCore, float baseScale, bool isThirdCircle)
        {
            _primary = primary;
            _hotCore = hotCore;
            _baseScale = baseScale;
            _isThirdCircle = isThirdCircle;
            _leaderTimer = 0.08f;
        }

        private void Update()
        {
            _leaderTimer -= Time.deltaTime;
            if (_leaderTimer <= 0f)
            {
                _leaderTimer = _isThirdCircle ? 0.16f : 0.24f;
                // Pequenos raios-guia (stepped leaders) tateando o ar lá no alto carregando a descarga!
                Vector3 top = transform.position + new Vector3(Random.Range(-10f, 10f), Random.Range(-4f, 4f), Random.Range(-10f, 10f));
                Vector3 bot = top + new Vector3(Random.Range(-12f, 12f), -Random.Range(18f, 42f), Random.Range(-12f, 12f));
                PentaVisualExtensions.SpawnBranchingLightningBolt(top, bot, _primary, _hotCore, width: 0.28f, duration: 0.14f, subForks: 1);
            }
        }
    }

    // ==================== ESTROBO REALISTA DO RELÂMPAGO TITÂNICO DE 120M ====================
    public sealed class TitanicLightningStrikeAnimator : MonoBehaviour
    {
        private Transform _outerA;
        private Transform _core;
        private Transform _outerB;
        private Vector3 _baseOuterAScale;
        private Vector3 _baseCoreScale;
        private Vector3 _baseOuterBScale;
        private Vector3 _impactCenter;
        private Color _primary;
        private Color _hotCore;
        private bool _isThirdCircle;
        private float _elapsed;
        private float _strobeTimer;

        public void Configure(Transform outerA, Transform core, Transform outerB, Vector3 impactCenter, Color primary, Color hotCore, bool isThirdCircle)
        {
            _outerA = outerA;
            _core = core;
            _outerB = outerB;
            _baseOuterAScale = outerA != null ? outerA.localScale : Vector3.one;
            _baseCoreScale = core != null ? core.localScale : Vector3.one;
            _baseOuterBScale = outerB != null ? outerB.localScale : Vector3.one;
            _impactCenter = impactCenter;
            _primary = primary;
            _hotCore = hotCore;
            _isThirdCircle = isThirdCircle;
            _strobeTimer = 0.06f;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _elapsed += dt;
            const float totalDur = 0.85f;
            float p = Mathf.Clamp01(_elapsed / totalDur);

            // 4 piscadas rápidas de alta voltagem com afinamento até apagar!
            float flicker = 0.45f + 0.55f * Mathf.Abs(Mathf.Sin(_elapsed * 32f));
            float env = (1f - p * p) * flicker;
            float wMult = Mathf.Max(0.02f, env * 1.25f);

            if (_outerA != null) _outerA.localScale = new Vector3(_baseOuterAScale.x * wMult, _baseOuterAScale.y, _baseOuterAScale.z * wMult);
            if (_core != null) _core.localScale = new Vector3(_baseCoreScale.x * wMult, _baseCoreScale.y, _baseCoreScale.z * wMult);
            if (_outerB != null) _outerB.localScale = new Vector3(_baseOuterBScale.x * wMult, _baseOuterBScale.y, _baseOuterBScale.z * wMult);

            _strobeTimer -= dt;
            if (_strobeTimer <= 0f && p < 0.72f)
            {
                _strobeTimer = 0.085f;
                float snapY = Random.Range(0f, 360f);
                if (_outerA != null) _outerA.localRotation = Quaternion.Euler(0f, snapY, 0f);
                if (_core != null) _core.localRotation = Quaternion.Euler(0f, snapY, 0f);
                if (_outerB != null) _outerB.localRotation = Quaternion.Euler(0f, snapY + 118f, 0f);

                // Dispara uma descarga secundária rápida durante o estrobo
                Vector3 top = _impactCenter + new Vector3(Random.Range(-8f, 8f), Random.Range(35f, 85f), Random.Range(-8f, 8f));
                Vector3 bot = _impactCenter + new Vector3(Random.Range(-14f, 14f), 0.25f, Random.Range(-14f, 14f));
                PentaVisualExtensions.SpawnBranchingLightningBolt(top, bot, _primary, _hotCore, width: _isThirdCircle ? 0.50f : 0.32f, duration: 0.14f, subForks: 1);
            }

            if (_elapsed >= totalDur)
                Destroy(gameObject);
        }
    }

    // ==================== TRAJETÓRIA ANIMADA DO RAIO CAINDO DO CÍRCULO NO CÉU ATÉ O CHÃO ====================
    public sealed class DescendingLightningBoltAnimator : MonoBehaviour
    {
        private Vector3[] _fullPts;
        private LineRenderer _haloLr;
        private LineRenderer _bodyLr;
        private LineRenderer _coreLr;
        private LineRenderer[] _forkLrs;
        private Vector3[][] _forkPts;
        private float[] _forkTriggerNorm;
        private Transform _topCircleTr;
        private Light _boltLight;

        private Color _vividPrimary;
        private Color _vividSecondary;
        private float _width;
        private float _fallDur;
        private float _holdDur;
        private ResolvedElementProfile _profile;
        private CombatantIdentity _owner;
        private bool _carveTerrain;
        private float _carveRadius;

        private float _elapsed;
        private bool _impacted;
        private readonly Vector3[] _scratchMain = new Vector3[18];
        private readonly Vector3[] _scratchFork = new Vector3[7];

        public void Initialize(
            Vector3[] fullPts,
            LineRenderer haloLr, LineRenderer bodyLr, LineRenderer coreLr,
            LineRenderer[] forkLrs, Vector3[][] forkPts, float[] forkTriggerNorm,
            Transform topCircleTr, Light boltLight,
            Color vividPrimary, Color vividSecondary, float width,
            float fallDur, float holdDur,
            ResolvedElementProfile profile, CombatantIdentity owner, bool carveTerrain, float carveRadius)
        {
            _fullPts = fullPts;
            _haloLr = haloLr;
            _bodyLr = bodyLr;
            _coreLr = coreLr;
            _forkLrs = forkLrs;
            _forkPts = forkPts;
            _forkTriggerNorm = forkTriggerNorm;
            _topCircleTr = topCircleTr;
            _boltLight = boltLight;
            _vividPrimary = vividPrimary;
            _vividSecondary = vividSecondary;
            _width = width;
            _fallDur = Mathf.Max(0.02f, fallDur);
            _holdDur = Mathf.Max(0.10f, holdDur);
            _profile = profile;
            _owner = owner;
            _carveTerrain = carveTerrain;
            _carveRadius = carveRadius;

            // Começa oculto enquanto o círculo mágico no céu abre rapidamente (0.045s) antes do raio disparar!
            if (_haloLr != null) _haloLr.positionCount = 0;
            if (_bodyLr != null) _bodyLr.positionCount = 0;
            if (_coreLr != null) _coreLr.positionCount = 0;
            if (_forkLrs != null)
            {
                for (int i = 0; i < _forkLrs.Length; i++)
                    if (_forkLrs[i] != null) _forkLrs[i].positionCount = 0;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _elapsed += dt;

            const float preOpen = 0.045f;
            float strikeEnd = preOpen + _fallDur;
            float totalDur = strikeEnd + _holdDur;

            // 1) Círculo de conjuração no topo abre com brilho antes do disparo, gira intenso e fecha ao terminar!
            if (_topCircleTr != null)
            {
                float openScale = Mathf.Clamp01(_elapsed / 0.055f);
                float closeStart = strikeEnd + _holdDur * 0.42f;
                float closeScale = _elapsed > closeStart
                    ? 1f - Mathf.Clamp01((_elapsed - closeStart) / Mathf.Max(0.05f, _holdDur * 0.58f))
                    : 1f;
                float s = Mathf.Max(0.01f, openScale * closeScale);
                _topCircleTr.localScale = Vector3.one * s;
                _topCircleTr.Rotate(0f, 210f * dt, 0f, Space.Self);
            }

            if (_elapsed < preOpen)
            {
                if (_boltLight != null && _fullPts != null && _fullPts.Length > 0)
                {
                    _boltLight.transform.position = _fullPts[0];
                    _boltLight.intensity = Mathf.Lerp(4f, 14f, _elapsed / preOpen);
                }
                return;
            }

            float fallProg = Mathf.Clamp01((_elapsed - preOpen) / _fallDur);
            // Queda acelerada (rápida e visceral, mas bem legível ao olho humano!)
            float easeFall = fallProg * (0.45f + 0.55f * fallProg);

            if (!_impacted)
            {
                Vector3 headPos = ApplyMainProgress(easeFall);
                UpdateForks(easeFall);

                if (_boltLight != null)
                {
                    _boltLight.transform.position = headPos;
                    _boltLight.intensity = Mathf.Lerp(10f, 18f, easeFall);
                }

                // Atingiu o chão! Dispara som 3D, efeito elemental dinâmico e destruição real de terreno!
                if (fallProg >= 1f)
                {
                    _impacted = true;
                    ApplyMainProgress(1f);
                    UpdateForks(1f);

                    Vector3 groundPt = _fullPts[_fullPts.Length - 1];
                    if (_boltLight != null)
                    {
                        _boltLight.transform.position = groundPt + Vector3.up * 2.0f;
                        _boltLight.intensity = 22f;
                    }

                    PentaVisualExtensions.TriggerLightningGroundImpactFX(
                        groundPt, _vividPrimary, _vividSecondary, _width,
                        _profile, _owner, _carveTerrain, _carveRadius);
                }
            }
            else
            {
                // Pós-impacto: piscada elétrica nítida + afinamento até sumir!
                float postU = Mathf.Clamp01((_elapsed - strikeEnd) / _holdDur);
                float flicker = 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(_elapsed * 52f));
                float wMul = Mathf.Max(0.01f, (1f - postU * postU) * flicker);

                ScaleLineWidth(_haloLr, _width * 1.45f * wMul, _width * 0.65f * wMul);
                ScaleLineWidth(_bodyLr, _width * 0.56f * wMul, _width * 0.24f * wMul);
                ScaleLineWidth(_coreLr, _width * 0.18f * wMul, _width * 0.07f * wMul);
                if (_forkLrs != null)
                {
                    for (int i = 0; i < _forkLrs.Length; i++)
                        ScaleLineWidth(_forkLrs[i], _width * 0.34f * wMul, _width * 0.05f * wMul);
                }
                if (_boltLight != null)
                    _boltLight.intensity = Mathf.Lerp(20f, 0f, postU);
            }

            if (_elapsed >= totalDur + 0.04f)
                Destroy(gameObject);
        }

        private Vector3 ApplyMainProgress(float progress)
        {
            if (_fullPts == null || _fullPts.Length < 2) return transform.position;
            int lastIdx = _fullPts.Length - 1;
            float fIdx = Mathf.Clamp01(progress) * lastIdx;
            int whole = Mathf.FloorToInt(fIdx);
            float frac = fIdx - whole;

            int count;
            Vector3 head;
            if (whole >= lastIdx)
            {
                count = _fullPts.Length;
                for (int i = 0; i < count; i++) _scratchMain[i] = _fullPts[i];
                head = _fullPts[lastIdx];
            }
            else
            {
                count = Mathf.Max(2, whole + 2);
                for (int i = 0; i <= whole; i++) _scratchMain[i] = _fullPts[i];
                head = Vector3.Lerp(_fullPts[whole], _fullPts[whole + 1], frac);
                _scratchMain[count - 1] = head;
            }

            SetPositionsFast(_haloLr, _scratchMain, count);
            SetPositionsFast(_bodyLr, _scratchMain, count);
            SetPositionsFast(_coreLr, _scratchMain, count);
            return head;
        }

        private void UpdateForks(float mainProgress)
        {
            if (_forkLrs == null || _forkPts == null) return;
            for (int f = 0; f < _forkLrs.Length; f++)
            {
                LineRenderer lr = _forkLrs[f];
                Vector3[] pts = _forkPts[f];
                if (lr == null || pts == null || pts.Length < 2) continue;

                float trig = _forkTriggerNorm[f];
                if (mainProgress < trig)
                {
                    lr.positionCount = 0;
                    continue;
                }

                float fp = Mathf.Clamp01((mainProgress - trig) / Mathf.Max(0.12f, 0.42f));
                int lastI = pts.Length - 1;
                float fi = fp * lastI;
                int whole = Mathf.FloorToInt(fi);
                float frac = fi - whole;

                int count;
                if (whole >= lastI)
                {
                    count = pts.Length;
                    for (int j = 0; j < count; j++) _scratchFork[j] = pts[j];
                }
                else
                {
                    count = Mathf.Max(2, whole + 2);
                    for (int j = 0; j <= whole; j++) _scratchFork[j] = pts[j];
                    _scratchFork[count - 1] = Vector3.Lerp(pts[whole], pts[whole + 1], frac);
                }
                SetPositionsFast(lr, _scratchFork, count);
            }
        }

        private static void SetPositionsFast(LineRenderer lr, Vector3[] buf, int count)
        {
            if (lr == null) return;
            lr.positionCount = count;
            for (int i = 0; i < count; i++)
                lr.SetPosition(i, buf[i]);
        }

        private static void ScaleLineWidth(LineRenderer lr, float startW, float endW)
        {
            if (lr == null) return;
            lr.startWidth = startW;
            lr.endWidth = endW;
        }
    }
}
