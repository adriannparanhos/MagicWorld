using System.Collections.Generic;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Visuals;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.VFX;

namespace MagicWorld.Magic.Execution
{
    /// <summary>
    /// Factory procedural de arquétipos visuais para Penta + Flux com regra de override por Prefab em Resources:
    /// - Verifica Resources.Load("VFX/PF_VFX_{archetype}") (ou VFX/PF_VFX_VerticalBeam para Beam) com cache estático.
    /// - Se não houver prefab, constrói visual procedural com ProceduralSpellMeshCache + shaders HLSL URP
    ///   (Custom/MagicWorld/VortexScroll e Custom/MagicWorld/SingularityCore) + MaterialPropertyBlock (zero clonagem).
    /// </summary>
    public static class PentaFluxArchetypeBuilder
    {
        private static readonly Dictionary<FluxVisualArchetype, GameObject> PrefabCache = new Dictionary<FluxVisualArchetype, GameObject>();
        private static readonly HashSet<FluxVisualArchetype> MissingPrefabCache = new HashSet<FluxVisualArchetype>();

        private static Material _sharedVortexMaterial;
        private static Material _sharedSingularityMaterial;
        private static MaterialPropertyBlock _sharedMpb;
        private static MaterialPropertyBlock SharedMpb => _sharedMpb ?? (_sharedMpb = new MaterialPropertyBlock());

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int SecondaryColorId = Shader.PropertyToID("_SecondaryColor");
        private static readonly int ScrollSpeedId = Shader.PropertyToID("_ScrollSpeed");
        private static readonly int NoiseScaleId = Shader.PropertyToID("_NoiseScale");
        private static readonly int FresnelPowerId = Shader.PropertyToID("_FresnelPower");
        private static readonly int AlphaFadeId = Shader.PropertyToID("_AlphaFade");
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        private static readonly int RimPowerId = Shader.PropertyToID("_RimPower");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            PrefabCache.Clear();
            MissingPrefabCache.Clear();
            _sharedVortexMaterial = null;
            _sharedSingularityMaterial = null;
        }

        public static Material GetSharedVortexScrollMaterial()
        {
            if (_sharedVortexMaterial == null)
            {
                Shader sh = Shader.Find("Custom/MagicWorld/VortexScroll")
                    ?? Shader.Find("Universal Render Pipeline/Unlit");
                _sharedVortexMaterial = new Material(sh) { name = "MAT_MagicVortexScroll_Shared", enableInstancing = true };
            }
            return _sharedVortexMaterial;
        }

        public static Material GetSharedSingularityMaterial()
        {
            if (_sharedSingularityMaterial == null)
            {
                Shader sh = Shader.Find("Custom/MagicWorld/SingularityCore")
                    ?? Shader.Find("Universal Render Pipeline/Unlit");
                _sharedSingularityMaterial = new Material(sh) { name = "MAT_MagicSingularityCore_Shared", enableInstancing = true };
            }
            return _sharedSingularityMaterial;
        }

        public static PentaFluxArchetypeRuntime Build(
            FluxVisualArchetype archetype,
            Transform parent,
            ResolvedElementProfile profile,
            float baseRadius,
            float totalWidth,
            PentaSpec spec = null,
            bool isCado = false,
            CombatantIdentity owner = null)
        {
            // Silhuetas especiais dedicadas (Eclipse de Chamas Negras e Estrela Colapsante — nunca confundir com Buraco Negro!)
            if (spec != null && spec.IsEclipse)
            {
                GameObject ecRoot = new GameObject("FluxArchetype_Eclipse");
                ecRoot.transform.SetParent(parent, false);
                PentaFluxArchetypeRuntime ecRuntime = ecRoot.AddComponent<PentaFluxArchetypeRuntime>();
                ecRuntime.Configure(FluxVisualArchetype.Singularity);
                BuildEclipseVisual(ecRoot.transform, ecRuntime, spec, baseRadius);
                return ecRuntime;
            }

            if (spec != null && spec.IsCollapsingStar)
            {
                GameObject stRoot = new GameObject("FluxArchetype_CollapsingStar");
                stRoot.transform.SetParent(parent, false);
                PentaFluxArchetypeRuntime stRuntime = stRoot.AddComponent<PentaFluxArchetypeRuntime>();
                stRuntime.Configure(FluxVisualArchetype.Singularity);
                BuildCollapsingStarVisual(stRoot.transform, stRuntime, profile, spec, baseRadius, owner);
                return stRuntime;
            }

            // Regra de Override por Prefab: Resources/VFX/PF_VFX_{archetype}
            GameObject overridePrefab = TryLoadOverridePrefab(archetype);
            if (overridePrefab != null)
            {
                GameObject inst = Object.Instantiate(overridePrefab, parent, false);
                inst.name = $"PF_VFX_{archetype}_Instance";
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = Quaternion.identity;
                VisualEffect vfx = inst.GetComponentInChildren<VisualEffect>();
                if (vfx != null) { vfx.Reinit(); vfx.Play(); }

                PentaFluxArchetypeRuntime overrideRuntime = inst.AddComponent<PentaFluxArchetypeRuntime>();
                overrideRuntime.Configure(archetype);
                return overrideRuntime;
            }

            GameObject root = new GameObject($"FluxArchetype_{archetype}");
            root.transform.SetParent(parent, false);
            PentaFluxArchetypeRuntime runtime = root.AddComponent<PentaFluxArchetypeRuntime>();
            runtime.Configure(archetype);

            switch (archetype)
            {
                case FluxVisualArchetype.Beam:
                    BuildBeamVisual(root.transform, runtime, profile, spec, baseRadius, totalWidth, isCado);
                    break;
                case FluxVisualArchetype.Vortex:
                    BuildVortexVisual(root.transform, runtime, profile, spec, baseRadius, isCado);
                    break;
                case FluxVisualArchetype.Storm:
                    BuildStormVisual(root.transform, runtime, profile, spec, baseRadius, owner);
                    break;
                case FluxVisualArchetype.Singularity:
                    BuildSingularityVisual(root.transform, runtime, profile, spec, baseRadius);
                    break;
                case FluxVisualArchetype.Eruption:
                    BuildEruptionVisual(root.transform, runtime, profile, baseRadius);
                    break;
            }

            return runtime;
        }

        private static GameObject TryLoadOverridePrefab(FluxVisualArchetype archetype)
        {
            if (PrefabCache.TryGetValue(archetype, out GameObject cached) && cached != null)
                return cached;
            if (MissingPrefabCache.Contains(archetype))
                return null;

            GameObject loaded = Resources.Load<GameObject>($"VFX/PF_VFX_{archetype}");
            if (loaded != null)
                PrefabCache[archetype] = loaded;
            else
                MissingPrefabCache.Add(archetype);

            return loaded;
        }

        // ==================== 0. BEAM (PILAR CELESTIAL / JULGAMENTO 3D BLENDER + DISTORÇÃO DE CALOR!) ====================
        private static void BuildBeamVisual(Transform root, PentaFluxArchetypeRuntime runtime, ResolvedElementProfile profile, PentaSpec spec, float baseRadius, float totalWidth, bool isCado)
        {
            BeamVisualBuilder.BeamParts parts = BeamVisualBuilder.BuildVerticalPillar(root, profile, spec, baseRadius, totalWidth, isCadoFromSky: isCado);
            runtime.SetBeamParts(parts);
        }

        // ==================== 1. VORTEX (TORNADO 3D BLENDER + PARTÍCULAS MULTI-ELEMENTO!) ====================
        private static void BuildVortexVisual(Transform root, PentaFluxArchetypeRuntime runtime, ResolvedElementProfile profile, PentaSpec spec, float baseRadius, bool isCado)
        {
            TornadoVisualBuilder.TornadoParts parts = TornadoVisualBuilder.BuildTornado(root, profile, spec, baseRadius, addGroundCircle: true, isCadoFromSky: isCado);
            runtime.SetTornadoParts(parts);
        }

        // ==================== 2. STORM (EXPANSÃO DE DOMÍNIO / SANTUÁRIO RÚNICO 3D!) ====================
        private static void BuildStormVisual(Transform root, PentaFluxArchetypeRuntime runtime, ResolvedElementProfile profile, PentaSpec spec, float baseRadius, CombatantIdentity owner)
        {
            StormVisualBuilder.StormParts parts = StormVisualBuilder.BuildStormDomain(
                root, profile, spec, fluxSpec: null, baseRadius: baseRadius, compactGuidedMode: false, owner: owner);
            runtime.SetStormParts(parts);
        }

        // ==================== 3. SINGULARITY (BURACO NEGRO GARGANTUA 3x COLOSSAL + DISCO GIGANTE + SUCÇÃO DO CENÁRIO!) ====================
        private static void BuildSingularityVisual(Transform root, PentaFluxArchetypeRuntime runtime, ResolvedElementProfile profile, PentaSpec spec, float baseRadius)
        {
            float hoverHeight = Mathf.Clamp(baseRadius * 1.25f, 9.5f, 15.5f);
            SingularityVisualBuilder.SingularityParts parts = SingularityVisualBuilder.BuildSingularity(
                root, profile, spec, baseRadius, hoverHeight: hoverHeight, addGroundCircle: true, compactMode: false);
            runtime.SetSingularityParts(parts);
        }

        // ==================== 3B. ECLIPSE LUA CRESCENTE / MINGUANTE 3D GIGANTE TEXTURIZADA (DIESIRAE / ECLIPSA / LETHAEUS) ====================
        private static void BuildEclipseVisual(Transform root, PentaFluxArchetypeRuntime runtime, PentaSpec spec, float baseRadius)
        {
            // ~2.1x maior e mais alta no céu para dominar o horizonte com crateras lunares bem visíveis!
            Vector3 eclipseCenter = new Vector3(0f, Mathf.Clamp(baseRadius * 1.48f, 11.5f, 19.5f), 0f);
            float moonDiam = Mathf.Clamp(baseRadius * 2.15f, 12.5f, 26.5f);

            CrescentMoonDynamicAnimator moonAnim = PentaVisualExtensions.BuildBleachCrescentEclipse(
                root, spec, moonDiam, eclipseCenter, addGroundCircle: true, groundRadius: baseRadius * 1.08f);

            runtime.SetCrescentMoonAnimator(moonAnim);
        }

        // ==================== 3C. ESTRELA COLAPSANTE 3D BLENDER (COLLAPSUS — HIPERGIGANTE AZUL-BRANCO/DOURADO + SUPERNOVA!) ====================
        private static void BuildCollapsingStarVisual(Transform root, PentaFluxArchetypeRuntime runtime, ResolvedElementProfile profile, PentaSpec spec, float baseRadius, CombatantIdentity owner)
        {
            CollapsingStarVisualBuilder.StarParts parts = CollapsingStarVisualBuilder.BuildCollapsingStar(
                root, profile, spec, null,
                baseRadius: baseRadius,
                hoverHeight: -1f,
                addGroundCircle: true,
                compactMode: false,
                owner: owner);

            runtime.SetCollapsingStarAnimator(parts.Animator);
        }

        // ==================== 4. ERUPTION (CASTELO DE CRISTAL / VULCÃO / OBSIDIANA / TERRA 3D BLENDER!) ====================
        private static void BuildEruptionVisual(Transform root, PentaFluxArchetypeRuntime runtime, ResolvedElementProfile profile, float baseRadius)
        {
            SpellElementFlyweight fw = SpellElementFlyweight.Get(profile);
            Color baseCol = fw != null ? fw.PrimaryColor : new Color(0.85f, 0.35f, 0.12f, 1f);
            Color hdrCol = fw != null ? fw.HdrCoreColor : new Color(1.8f, 0.65f, 0.15f, 1f);

            bool isVulcan = profile != null && (profile.CreatesMagma || profile.Fusion == ElementalFusion.Vulcan || profile.Cataclysm == TripleCataclysm.Vitrifica || profile.Cataclysm == TripleCataclysm.Cataclysmus);
            bool isObsidian = profile != null && (profile.Fusion == ElementalFusion.Obside || profile.Cataclysm == TripleCataclysm.Erebus || profile.Cataclysm == TripleCataclysm.Obsilux);
            bool isObsidianCastle = profile != null && (profile.Cataclysm == TripleCataclysm.Erebus || profile.Fusion == ElementalFusion.Obside);
            bool isCrystalCastle = profile != null && (profile.Cataclysm == TripleCataclysm.Opalis || profile.Fusion == ElementalFusion.Crysta);
            bool isCrysta = profile != null && !isObsidian && (isCrystalCastle || profile.Cataclysm == TripleCataclysm.Astralith);
            bool isIce = profile != null && (profile.FreezesTarget || profile.Fusion == ElementalFusion.Glacies);

            SpellVfxLibrary lib = SpellVfxLibrary.Load();

            // Onda de choque inicial rasgando o chão no momento em que a Erupção / Castelo emerge!
            Color eruptCol = LuminousAoECircleBuilder.ResolveExactElementColor(profile, MagicElement.Terra);
            LuminousAoECircleBuilder.CreateGroundMagicCircle(root, "EruptionGroundGlyph", baseRadius * 1.08f, eruptCol, out _, intensity: 3.1f);
            AnimeImpactFX.SpawnFlightMachRing(root.position + Vector3.up * 0.2f, Vector3.up, eruptCol * 2.2f, baseRadius * 0.9f);

            // CRYSTALLUM / CRYSTA: Ergue o CASTELO DE CRISTAL REFLEXIVO SEMI-TRANSPARENTE bem no centro!
            bool hasCenterCastle = false;
            if (isCrystalCastle && lib != null && lib.cadoCrystalCastleMesh != null)
            {
                float castleScale = Mathf.Clamp(baseRadius * 0.32f, 2.0f, 4.4f);
                GameObject castle = PentaVisualExtensions.BuildCrystalCastleObject(root, lib.cadoCrystalCastleMesh, castleScale, baseCol, Color.Lerp(baseCol, Color.white, 0.55f), Vector3.zero);
                castle.transform.localScale = new Vector3(castleScale, 0.05f, castleScale);
                runtime.RegisterEruptionSpike(castle.transform, Vector3.one * castleScale);
                hasCenterCastle = true;
            }
            // ORCUS / OBSIDE: Ergue a CATEDRAL / CASTELO DE OBSIDIANA GÓTICA com veios violetas bem no centro!
            else if (isObsidianCastle && lib != null && lib.cadoCrystalCastleMesh != null)
            {
                float castleScale = Mathf.Clamp(baseRadius * 0.32f, 2.0f, 4.4f);
                GameObject obsCastle = PentaVisualExtensions.BuildObsidianCastleObject(root, lib.cadoCrystalCastleMesh, castleScale, baseCol, Vector3.zero);
                obsCastle.transform.localScale = new Vector3(castleScale, 0.05f, castleScale);
                runtime.RegisterEruptionSpike(obsCastle.transform, Vector3.one * castleScale);
                hasCenterCastle = true;
            }

            Mesh eruptMesh;
            bool flipTipUp = false;
            bool isRockBoulder = false;

            if (isIce && lib != null && lib.cadoGiantIcebergMesh != null)
            {
                eruptMesh = lib.cadoGiantIcebergMesh;
                flipTipUp = true;
            }
            else if ((isCrysta || isObsidian) && lib != null && lib.cadoCrystalCathedralMesh != null)
            {
                eruptMesh = lib.cadoCrystalCathedralMesh;
                flipTipUp = true;
            }
            else if (lib != null && lib.cadoFloatingMountainMesh != null && !isVulcan)
            {
                eruptMesh = lib.cadoFloatingMountainMesh;
                isRockBoulder = true;
            }
            else if (lib != null && lib.cadoCrystalCathedralMesh != null)
            {
                eruptMesh = lib.cadoCrystalCathedralMesh;
                flipTipUp = true;
            }
            else
            {
                eruptMesh = ProceduralSpellMeshCache.GetCrystalSpikeMesh();
            }

            Material eruptMat = (isCrysta || isIce) ? PentaVisualExtensions.CrystalMat : PentaVisualExtensions.SolidMat;
            int spikeCount = hasCenterCastle ? 6 : 7;

            for (int i = 0; i < spikeCount; i++)
            {
                float angle = (i / (float)spikeCount) * Mathf.PI * 2f + ((i % 2 == 0) ? 0.14f : -0.18f);
                float dist = hasCenterCastle
                    ? baseRadius * 0.88f
                    : baseRadius * (i == 0 ? 0.12f : (i % 2 == 0 ? 0.48f : 0.78f));
                float yBase = flipTipUp ? 1.6f : (isRockBoulder ? 0.85f : 0f);
                Vector3 pos = new Vector3(Mathf.Cos(angle) * dist, yBase, Mathf.Sin(angle) * dist);

                Vector3 outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 tiltAxis = Vector3.Cross(Vector3.up, outward);
                float tiltAngle = (!hasCenterCastle && i == 0) ? 4f : (14f + (i % 3) * 6f);
                Quaternion baseFlip = flipTipUp ? Quaternion.Euler(180f, 0f, 0f) : Quaternion.identity;
                Quaternion rot = Quaternion.AngleAxis(tiltAngle, tiltAxis) * Quaternion.Euler(0f, angle * Mathf.Rad2Deg, 0f) * baseFlip;

                float sc = Mathf.Clamp(baseRadius * ((!hasCenterCastle && i == 0) ? 0.36f : (i % 2 == 0 ? 0.25f : 0.19f)), 0.85f, 2.5f);
                Vector3 targetScale = (flipTipUp || isRockBoulder)
                    ? new Vector3(sc, sc * ((!hasCenterCastle && i == 0) ? 1.40f : 1.05f), sc)
                    : new Vector3(sc, sc * 2.8f, sc);

                GameObject spike = CreateMeshChild(root, $"EruptionSculptedSpire_{i}", eruptMesh, pos, rot,
                    new Vector3(targetScale.x, 0.05f, targetScale.z), eruptMat);

                if (isRockBoulder)
                {
                    PentaVisualExtensions.ApplyRockMountainMpb(spike.GetComponent<Renderer>(),
                        new Color(0.44f, 0.35f, 0.24f, 1f), new Color(0.18f, 0.14f, 0.10f, 1f),
                        new Color(0.28f, 0.20f, 0.12f, 1f), baseCol, crackIntensity: 0.12f, noiseScale: 3.6f);
                }
                else if (isVulcan)
                {
                    PentaVisualExtensions.ApplySolidOrCrystalMpb(spike.GetComponent<Renderer>(), false,
                        new Color(0.14f, 0.06f, 0.04f, 1f), new Color(1.0f, 0.38f, 0.06f, 1f), crackIntensity: 1.50f, noiseScale: 4.5f);
                }
                else if (isObsidian)
                {
                    PentaVisualExtensions.ApplySolidOrCrystalMpb(spike.GetComponent<Renderer>(), false,
                        new Color(0.08f, 0.03f, 0.15f, 1f), new Color(0.76f, 0.32f, 1.0f, 1f), crackIntensity: 0.92f, noiseScale: 4.8f);
                }
                else
                {
                    PentaVisualExtensions.ApplySolidOrCrystalMpb(spike.GetComponent<Renderer>(), isCrysta || isIce,
                        baseCol, Color.Lerp(baseCol, Color.white, 0.55f), crackIntensity: 0.35f, noiseScale: 4.5f);
                }
                runtime.RegisterEruptionSpike(spike.transform, targetScale);
            }

            // Configura o perfil de encerramento cinematográfico da Erupção (Shatter p/ Cristal, Resfriar+Crumble p/ Vulcan, Crumble p/ Orcus/Terra!)
            runtime.ConfigureEruptionStyle(baseRadius, baseCol, hdrCol, isCrystal: isCrysta || isIce, isVulcan: isVulcan, isDark: isObsidian);

            // ParticleSystem central jorrando brasas/fragmentos para cima com gravidade (1.2f)
            ParticleSystem embers = CreateBaseParticles(root, "EruptionEmbers", hdrCol,
                maxParticles: 64, rate: 38f, lifetime: 1.25f, size: 0.22f, speed: 8.5f, additive: true);
            var emMain = embers.main;
            emMain.gravityModifier = 1.2f;
            var emSh = embers.shape;
            emSh.shapeType = ParticleSystemShapeType.Cone;
            emSh.radius = baseRadius * 0.38f;
            emSh.angle = 26f;

            // Fumaça densa subindo do centro (GetSharedSmokeMaterial)
            GameObject smGo = new GameObject("EruptionSmoke");
            smGo.SetActive(false);
            smGo.transform.SetParent(root, false);
            ParticleSystem smoke = smGo.AddComponent<ParticleSystem>();
            var smMain = smoke.main;
            smMain.playOnAwake = false;
            smMain.loop = true;
            smMain.duration = 2.0f;
            smMain.startLifetime = 2.0f;
            smMain.startSpeed = 2.4f;
            smMain.startSize = new ParticleSystem.MinMaxCurve(1.4f, 2.6f);
            smMain.startColor = isObsidian ? new Color(0.14f, 0.05f, 0.24f, 0.55f) : new Color(0.24f, 0.20f, 0.16f, 0.52f);
            smMain.maxParticles = 40;
            var smEm = smoke.emission;
            smEm.rateOverTime = 16f;
            var smSh = smoke.shape;
            smSh.shapeType = ParticleSystemShapeType.Cone;
            smSh.radius = baseRadius * 0.45f;
            smSh.angle = 18f;
            ParticleSystemRenderer smPsr = smGo.GetComponent<ParticleSystemRenderer>();
            if (smPsr != null)
            {
                smPsr.sharedMaterial = SpellElementFlyweight.GetSharedSmokeMaterial();
                smPsr.shadowCastingMode = ShadowCastingMode.Off;
                smPsr.receiveShadows = false;
            }
            smGo.SetActive(true);
            smoke.Play(true);
        }

        // ==================== HELPERS ====================
        private static GameObject CreateMeshChild(Transform parent, string name, Mesh mesh, Vector3 localPos, Quaternion localRot, Vector3 localScale, Material sharedMat)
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

        private static void ApplyVortexMpb(Renderer r, Color baseCol, Color secCol, Vector4 scrollSpeed, float noiseScale, float fresnelPower, float alphaFade)
        {
            if (r == null) return;
            SharedMpb.Clear();
            SharedMpb.SetColor(BaseColorId, baseCol);
            SharedMpb.SetColor(SecondaryColorId, secCol);
            SharedMpb.SetVector(ScrollSpeedId, scrollSpeed);
            SharedMpb.SetFloat(NoiseScaleId, noiseScale);
            SharedMpb.SetFloat(FresnelPowerId, fresnelPower);
            SharedMpb.SetFloat(AlphaFadeId, alphaFade);
            r.SetPropertyBlock(SharedMpb);
        }

        private static ParticleSystem CreateBaseParticles(Transform parent, string name, Color col, int maxParticles, float rate, float lifetime, float size, float speed, bool additive)
        {
            GameObject go = new GameObject(name);
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = 2.0f;
            main.startLifetime = lifetime;
            main.startSpeed = speed;
            main.startSize = size;
            main.startColor = col;
            main.maxParticles = maxParticles;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;

            var em = ps.emission;
            em.rateOverTime = rate;

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: additive);
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            SpellElementFlyweight.ApplyColorWithPropertyBlock(psr, col, col * 1.4f);

            go.SetActive(true);
            ps.Play(true);
            return ps;
        }
    }

    /// <summary>
    /// Componente leve de animação por frame para os arquétipos procedurais construídos pelo PentaFluxArchetypeBuilder.
    /// </summary>
    public sealed class PentaFluxArchetypeRuntime : MonoBehaviour
    {
        private const float EruptionRiseDuration = 0.42f;
        private static readonly int CrackIntensityPropId = Shader.PropertyToID("_CrackIntensity");

        private FluxVisualArchetype _archetype;
        private Transform _outerFunnel;
        private Transform _innerFunnel;
        private Transform _baseDustRing;
        private Transform _tornadoRibbons;
        private Transform _tornadoUpperCloud;
        private Transform _tornadoAirDistortion;
        private TornadoDynamicAnimator _tornadoAnim;
        private SingularityDynamicAnimator _singularityAnim;
        private BeamDynamicAnimator _beamAnim;
        private CrescentMoonDynamicAnimator _crescentAnim;
        private CollapsingStarDynamicAnimator _starAnim;
        private Transform _singularityCore;
        private Transform _accretionDisk;
        private readonly List<Transform> _spikes = new List<Transform>();
        private readonly List<Vector3> _spikeTargets = new List<Vector3>();
        private float _age;
        private float _closeScale = 1f;

        // Estado cinematográfico de encerramento de Eruption (Resfriamento Vulcan + Shatter/Crumble real!)
        private bool _eruptClosing;
        private float _eruptCloseElapsed;
        private float _eruptCloseDur = 0.92f;
        private bool _eruptShattered;
        private float _eruptRadius = 6f;
        private Color _eruptPrimary = Color.white;
        private Color _eruptAccent = Color.white;
        private bool _eruptIsCrystal;
        private bool _eruptIsVulcan;
        private bool _eruptIsDark;
        private MaterialPropertyBlock _eruptMpb;

        public FluxVisualArchetype Archetype => _archetype;
        public bool HasSingularityAnimator => _singularityAnim != null;
        public bool HasBeamAnimator => _beamAnim != null;
        public bool HasCrescentMoonAnimator => _crescentAnim != null;
        public bool HasCollapsingStarAnimator => _starAnim != null;

        public void Configure(FluxVisualArchetype archetype)
        {
            _archetype = archetype;
        }

        public void ConfigureEruptionStyle(float radius, Color primary, Color accent, bool isCrystal, bool isVulcan, bool isDark)
        {
            _eruptRadius = radius;
            _eruptPrimary = primary;
            _eruptAccent = accent;
            _eruptIsCrystal = isCrystal;
            _eruptIsVulcan = isVulcan;
            _eruptIsDark = isDark;
            _eruptMpb = new MaterialPropertyBlock();
        }

        public void SetCrescentMoonAnimator(CrescentMoonDynamicAnimator anim)
        {
            _crescentAnim = anim;
        }

        public void SetCollapsingStarAnimator(CollapsingStarDynamicAnimator anim)
        {
            _starAnim = anim;
        }

        public void SetVortexSpinners(Transform outer, Transform inner, Transform dustRing)
        {
            _outerFunnel = outer;
            _innerFunnel = inner;
            _baseDustRing = dustRing;
        }

        public void SetTornadoParts(TornadoVisualBuilder.TornadoParts parts)
        {
            if (parts == null) return;
            _innerFunnel = parts.Core;
            _outerFunnel = parts.OuterSwirl;
            _tornadoRibbons = parts.Ribbons;
            _baseDustRing = parts.BaseCloud;
            _tornadoUpperCloud = parts.UpperCloud;
            _tornadoAirDistortion = parts.AirDistortion;
            _tornadoAnim = parts.DynamicAnimator;
        }

        private StormDynamicAnimator _stormAnim;

        public void SetStormParts(StormVisualBuilder.StormParts parts)
        {
            if (parts == null) return;
            _stormAnim = parts.DynamicAnimator;
        }

        public void BeginDissipation(float duration = 0.90f)
        {
            _tornadoAnim?.BeginDissipation(duration);
            _singularityAnim?.BeginCollapse(duration);
            _beamAnim?.BeginShutdown(duration);
            _stormAnim?.BeginDissipation(duration);
            _crescentAnim?.BeginSlashDissipate(duration);
            _starAnim?.BeginDissipation(duration);
            if (_archetype == FluxVisualArchetype.Eruption && !_eruptClosing)
            {
                _eruptClosing = true;
                _eruptCloseElapsed = 0f;
                _eruptCloseDur = Mathf.Max(0.45f, duration);
                _eruptShattered = false;
                ParticleSystem[] pss = GetComponentsInChildren<ParticleSystem>(true);
                for (int i = 0; i < pss.Length; i++)
                    pss[i]?.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        public void SetBeamParts(BeamVisualBuilder.BeamParts parts)
        {
            if (parts == null) return;
            _beamAnim = parts.DynamicAnimator;
        }

        public void SetSingularityParts(SingularityVisualBuilder.SingularityParts parts)
        {
            if (parts == null) return;
            _singularityCore = parts.Core;
            _accretionDisk = parts.AccretionDisk;
            _singularityAnim = parts.DynamicAnimator;
        }

        public void SetSingularityParts(Transform core, Transform disk)
        {
            _singularityCore = core;
            _accretionDisk = disk;
        }

        public void RegisterEruptionSpike(Transform spike, Vector3 targetScale)
        {
            _spikes.Add(spike);
            _spikeTargets.Add(targetScale);
        }

        public void SetCloseScale(float closeScale)
        {
            _closeScale = Mathf.Clamp01(closeScale);
        }

        public void TickVisual(float dt)
        {
            _age += dt;

            if (_archetype == FluxVisualArchetype.Vortex)
            {
                // Rotação multi-camada com aceleração no spawn e desaceleração no Rope-Out (sem encolher artificialmente!)
                float spinMult = _tornadoAnim != null ? _tornadoAnim.CurrentSpinMultiplier : 1f;
                if (_innerFunnel != null) _innerFunnel.Rotate(0f, 320f * spinMult * dt, 0f, Space.Self);
                if (_outerFunnel != null) _outerFunnel.Rotate(0f, -210f * spinMult * dt, 0f, Space.Self);
                if (_tornadoRibbons != null) _tornadoRibbons.Rotate(0f, 430f * spinMult * dt, 0f, Space.Self);
                if (_baseDustRing != null) _baseDustRing.Rotate(0f, 260f * spinMult * dt, 0f, Space.Self);
                if (_tornadoUpperCloud != null) _tornadoUpperCloud.Rotate(0f, 130f * spinMult * dt, 0f, Space.Self);
                if (_tornadoAirDistortion != null) _tornadoAirDistortion.Rotate(0f, -290f * spinMult * dt, 0f, Space.Self);

                float breath = 1f + Mathf.Sin(_age * 6.0f) * 0.03f;
                transform.localScale = Vector3.one * breath;
            }
            else if (_archetype == FluxVisualArchetype.Singularity)
            {
                if (_singularityAnim == null && _crescentAnim == null && _starAnim == null)
                {
                    if (_accretionDisk != null) _accretionDisk.Rotate(0f, 240f * dt, 0f, Space.Self);
                    float pulse = (1f + Mathf.Sin(_age * 6.0f) * 0.06f) * _closeScale;
                    transform.localScale = Vector3.one * Mathf.Max(0.001f, pulse);
                }
            }
            else if (_archetype == FluxVisualArchetype.Beam)
            {
                // BeamDynamicAnimator controla nascimento (0.75s guia + BOOM), sustentação e fio vibrante (0.75s)!
                if (_beamAnim == null)
                    transform.localScale = Vector3.one * Mathf.Max(0.001f, _closeScale);
            }
            else if (_archetype == FluxVisualArchetype.Storm)
            {
                // StormDynamicAnimator controla condensação em espiral, relâmpagos internos e dissolução em bruma!
                if (_stormAnim == null)
                    transform.localScale = Vector3.one * Mathf.Max(0.001f, _closeScale);
            }
            else if (_archetype == FluxVisualArchetype.Eruption)
            {
                if (!_eruptClosing)
                {
                    // Invocação explosiva com overshoot (brota do chão rachando a terra!)
                    float rp = Mathf.Clamp01(_age / EruptionRiseDuration);
                    float overshoot = rp < 0.72f
                        ? Mathf.SmoothStep(0f, 1.09f, rp / 0.72f)
                        : Mathf.Lerp(1.09f, 1.0f, (rp - 0.72f) / 0.28f);
                    for (int i = 0; i < _spikes.Count; i++)
                    {
                        if (_spikes[i] == null) continue;
                        Vector3 target = _spikeTargets[i];
                        _spikes[i].localScale = new Vector3(target.x, target.y * Mathf.Max(0.01f, overshoot), target.z);
                    }
                }
                else
                {
                    // Encerramento dramático (ZERO encolher!): Vulcan esfria lava->basalto escuro -> tudo estilhaça/desmorona em blocos 3D!
                    _eruptCloseElapsed += dt;
                    float cp = Mathf.Clamp01(_eruptCloseElapsed / _eruptCloseDur);
                    float shatterAt = _eruptIsVulcan ? 0.58f : 0.30f;

                    if (cp < shatterAt)
                    {
                        float coolNorm = Mathf.Clamp01(cp / shatterAt);
                        float shiver = coolNorm * 0.18f;
                        for (int i = 0; i < _spikes.Count; i++)
                        {
                            Transform s = _spikes[i];
                            if (s == null) continue;
                            s.localPosition += new Vector3(Mathf.Sin(_eruptCloseElapsed * 120f + i) * shiver * dt * 8f, 0f, Mathf.Cos(_eruptCloseElapsed * 110f + i) * shiver * dt * 8f);
                            if (_eruptIsVulcan && _eruptMpb != null)
                            {
                                Renderer r = s.GetComponent<Renderer>();
                                if (r != null)
                                {
                                    r.GetPropertyBlock(_eruptMpb);
                                    _eruptMpb.SetFloat(CrackIntensityPropId, Mathf.Lerp(1.50f, 0.0f, coolNorm));
                                    r.SetPropertyBlock(_eruptMpb);
                                }
                            }
                        }
                    }
                    else if (!_eruptShattered)
                    {
                        _eruptShattered = true;
                        for (int i = 0; i < _spikes.Count; i++)
                            if (_spikes[i] != null) _spikes[i].gameObject.SetActive(false);

                        PentaVisualExtensions.SpawnShatterOrCrumbleDebris(
                            transform.position + Vector3.up * 2.5f,
                            _eruptIsCrystal ? _eruptPrimary : (_eruptIsDark ? new Color(0.09f, 0.03f, 0.16f, 1f) : (_eruptIsVulcan ? new Color(0.15f, 0.11f, 0.10f, 1f) : new Color(0.42f, 0.34f, 0.25f, 1f))),
                            _eruptAccent,
                            isCrystal: _eruptIsCrystal,
                            isDark: _eruptIsDark,
                            chunkCount: 28,
                            radius: Mathf.Clamp(_eruptRadius * 0.72f, 2.5f, 7.5f),
                            speed: 14.5f,
                            chunkScale: 1.15f);
                    }
                }
            }
            else
            {
                transform.localScale = Vector3.one * Mathf.Max(0.001f, _closeScale);
            }
        }
    }

    /// <summary>Mantém a corona fina do Eclipse sempre voltada para a câmera principal (silhueta autêntica de eclipse solar).</summary>
    public sealed class EclipseBillboardCorona : MonoBehaviour
    {
        private void LateUpdate()
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            Vector3 toCam = cam.transform.position - transform.position;
            if (toCam.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.LookRotation(toCam.normalized, Vector3.up);
        }
    }
}
