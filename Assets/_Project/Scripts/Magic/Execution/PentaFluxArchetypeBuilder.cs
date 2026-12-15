using System.Collections.Generic;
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
            float totalWidth)
        {
            if (archetype == FluxVisualArchetype.Beam)
            {
                PentaVerticalBeamVfxBinder.TrySpawnUnder(parent, totalWidth);
                return null;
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
                case FluxVisualArchetype.Vortex:
                    BuildVortexVisual(root.transform, runtime, profile, baseRadius);
                    break;
                case FluxVisualArchetype.Storm:
                    BuildStormVisual(root.transform, profile, baseRadius);
                    break;
                case FluxVisualArchetype.Singularity:
                    BuildSingularityVisual(root.transform, runtime, profile, baseRadius);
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

        // ==================== 1. VORTEX (TORNADO / TEMPESTADE DE FOGO / AREIA) ====================
        private static void BuildVortexVisual(Transform root, PentaFluxArchetypeRuntime runtime, ResolvedElementProfile profile, float baseRadius)
        {
            SpellElementFlyweight fw = SpellElementFlyweight.Get(profile);
            Color primary = fw != null ? fw.HdrCoreColor : Color.cyan;
            Color secondary = fw != null ? fw.HdrOuterColor : Color.white;

            Mesh funnel = ProceduralSpellMeshCache.GetInvertedFunnelMesh();
            float radialScale = Mathf.Clamp(baseRadius * 0.42f, 0.9f, 2.2f);

            // Camada externa mais larga e translúcida
            GameObject outer = CreateMeshChild(root, "VortexOuterFunnel", funnel, Vector3.zero, Quaternion.identity,
                new Vector3(radialScale, 1.0f, radialScale), GetSharedVortexScrollMaterial());
            ApplyVortexMpb(outer.GetComponent<Renderer>(), primary, secondary, new Vector4(0.95f, -1.8f, 0f, 0f), 4.2f, 2.2f, 0.62f);

            // Camada interna mais estreita girando mais rápido
            GameObject inner = CreateMeshChild(root, "VortexInnerFunnel", funnel, Vector3.zero, Quaternion.identity,
                new Vector3(radialScale * 0.54f, 0.95f, radialScale * 0.54f), GetSharedVortexScrollMaterial());
            ApplyVortexMpb(inner.GetComponent<Renderer>(), secondary, Color.white * 1.6f, new Vector4(-1.65f, -2.6f, 0f, 0f), 5.6f, 1.8f, 0.80f);

            // Anel de poeira/vento girando na base no chão
            GameObject dustRing = CreateMeshChild(root, "VortexBaseDustRing", ProceduralSpellMeshCache.GetAccretionDiskMesh(),
                Vector3.up * 0.14f, Quaternion.identity, Vector3.one * (radialScale * 0.72f), GetSharedVortexScrollMaterial());
            ApplyVortexMpb(dustRing.GetComponent<Renderer>(), primary * 0.85f, secondary, new Vector4(1.4f, 0.35f, 0f, 0f), 3.6f, 1.6f, 0.55f);

            runtime.SetVortexSpinners(outer.transform, inner.transform, dustRing.transform);

            // ParticleSystem orbital (orbitalY) + subida vertical
            ParticleSystem ps = CreateBaseParticles(root, "VortexSpiralParticles", fw != null ? fw.PrimaryColor : Color.cyan,
                maxParticles: 60, rate: 36f, lifetime: 1.35f, size: 0.22f, speed: 0.35f, additive: true);
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.radius = Mathf.Clamp(baseRadius * 0.28f, 0.6f, 2.2f);
            sh.angle = 20f;
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.orbitalY = 6.2f;
            vel.y = 5.5f;
        }

        // ==================== 2. STORM (NEVASCA / NEBLINA / NUVEM TÓXICA) ====================
        private static void BuildStormVisual(Transform root, ResolvedElementProfile profile, float baseRadius)
        {
            SpellElementFlyweight fw = SpellElementFlyweight.Get(profile);
            Color baseCol = fw != null ? fw.PrimaryColor : Color.cyan;
            Color hdrCol = fw != null ? fw.HdrCoreColor : Color.white;

            float stormRadius = baseRadius * 1.2f;
            const float stormHeight = 4.5f;

            if (profile != null && profile.ObscuresVision)
            {
                // Nebula / neblina espessa: partículas grandes, macias e lentas preenchendo o volume
                ParticleSystem fog = CreateBaseParticles(root, "StormFogVolume", new Color(baseCol.r, baseCol.g, baseCol.b, 0.52f),
                    maxParticles: 56, rate: 24f, lifetime: 2.5f, size: 3.1f, speed: 0.35f, additive: false);
                fog.transform.localPosition = Vector3.up * (stormHeight * 0.45f);
                var sh = fog.shape;
                sh.shapeType = ParticleSystemShapeType.Box;
                sh.scale = new Vector3(stormRadius * 1.8f, stormHeight * 0.85f, stormRadius * 1.8f);
                var noise = fog.noise;
                noise.enabled = true;
                noise.strength = 0.45f;
                noise.frequency = 0.35f;
            }
            else if (profile != null && (profile.FreezesTarget || profile.CorrodesBlocks))
            {
                // Glacies / Venenum: partículas caindo rápido na diagonal com vento lateral + névoa baixa no chão
                ParticleSystem precip = CreateBaseParticles(root, "StormDiagonalPrecipitation", hdrCol,
                    maxParticles: 110, rate: 68f, lifetime: 0.72f, size: 0.16f, speed: 0.4f, additive: true);
                precip.transform.localPosition = Vector3.up * stormHeight;
                var sh = precip.shape;
                sh.shapeType = ParticleSystemShapeType.Circle;
                sh.radius = stormRadius;
                sh.rotation = new Vector3(90f, 0f, 0f);
                var vel = precip.velocityOverLifetime;
                vel.enabled = true;
                vel.x = 3.4f;
                vel.y = -9.5f;
                vel.z = 1.2f;
                var psr = precip.GetComponent<ParticleSystemRenderer>();
                psr.renderMode = ParticleSystemRenderMode.Stretch;
                psr.lengthScale = 2.6f;

                ParticleSystem groundMist = CreateBaseParticles(root, "StormGroundMist", new Color(baseCol.r, baseCol.g, baseCol.b, 0.38f),
                    maxParticles: 32, rate: 14f, lifetime: 1.8f, size: 1.8f, speed: 0.25f, additive: false);
                groundMist.transform.localPosition = Vector3.up * 0.45f;
                var gsh = groundMist.shape;
                gsh.shapeType = ParticleSystemShapeType.Circle;
                gsh.radius = stormRadius * 0.95f;
                gsh.rotation = new Vector3(-90f, 0f, 0f);
            }
            else
            {
                // Aqua / Cineris / Lutum: chuva/cinzas densas no volume + névoa baixa
                ParticleSystem rain = CreateBaseParticles(root, "StormPrecipitationVolume", baseCol,
                    maxParticles: 95, rate: 55f, lifetime: 0.85f, size: 0.18f, speed: 0.5f, additive: true);
                rain.transform.localPosition = Vector3.up * stormHeight;
                var sh = rain.shape;
                sh.shapeType = ParticleSystemShapeType.Circle;
                sh.radius = stormRadius;
                sh.rotation = new Vector3(90f, 0f, 0f);
                var vel = rain.velocityOverLifetime;
                vel.enabled = true;
                vel.y = -7.8f;

                ParticleSystem lowMist = CreateBaseParticles(root, "StormGroundMist", new Color(baseCol.r, baseCol.g, baseCol.b, 0.35f),
                    maxParticles: 28, rate: 12f, lifetime: 1.7f, size: 1.6f, speed: 0.2f, additive: false);
                lowMist.transform.localPosition = Vector3.up * 0.4f;
                var lsh = lowMist.shape;
                lsh.shapeType = ParticleSystemShapeType.Circle;
                lsh.radius = stormRadius * 0.9f;
                lsh.rotation = new Vector3(-90f, 0f, 0f);
            }
        }

        // ==================== 3. SINGULARITY (BURACO NEGRO + DISCO DE ACREÇÃO) ====================
        private static void BuildSingularityVisual(Transform root, PentaFluxArchetypeRuntime runtime, ResolvedElementProfile profile, float baseRadius)
        {
            SpellElementFlyweight fw = SpellElementFlyweight.Get(profile);
            Color rimCol = fw != null ? fw.HdrCoreColor : new Color(0.75f, 0.18f, 1.6f, 1f);
            Color diskPrimary = fw != null ? fw.HdrCoreColor : new Color(0.55f, 0.12f, 1.3f, 1f);
            Color diskSecondary = new Color(1.2f, 0.65f, 1.8f, 1f);

            Vector3 corePos = new Vector3(0f, 2.2f, 0f);
            float sphereDiam = Mathf.Clamp(baseRadius * 0.42f, 1.55f, 2.9f);

            // Esfera central suspensa a 2.2m usando Custom/MagicWorld/SingularityCore
            GameObject core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            core.name = "SingularityCoreSphere";
            Collider c = core.GetComponent<Collider>();
            if (c != null) Object.Destroy(c);
            core.transform.SetParent(root, false);
            core.transform.localPosition = corePos;
            core.transform.localScale = Vector3.one * sphereDiam;

            Renderer coreR = core.GetComponent<Renderer>();
            if (coreR != null)
            {
                coreR.sharedMaterial = GetSharedSingularityMaterial();
                coreR.shadowCastingMode = ShadowCastingMode.Off;
                coreR.receiveShadows = false;
                SharedMpb.Clear();
                SharedMpb.SetColor(RimColorId, rimCol);
                SharedMpb.SetFloat(RimPowerId, 3.8f);
                coreR.SetPropertyBlock(SharedMpb);
            }

            // Disco de acreção inclinado (18°) usando GetAccretionDiskMesh() + VortexScroll
            float diskScale = Mathf.Clamp(baseRadius * 0.34f, 0.9f, 1.85f);
            GameObject disk = CreateMeshChild(root, "SingularityAccretionDisk", ProceduralSpellMeshCache.GetAccretionDiskMesh(),
                corePos, Quaternion.Euler(18f, 0f, 0f), Vector3.one * diskScale, GetSharedVortexScrollMaterial());
            ApplyVortexMpb(disk.GetComponent<Renderer>(), diskPrimary, diskSecondary, new Vector4(2.1f, -0.45f, 0f, 0f), 4.8f, 1.8f, 0.92f);

            runtime.SetSingularityParts(core.transform, disk.transform);

            // ParticleSystem esférico com velocidade radial negativa (-6f) puxando de fora para o núcleo
            ParticleSystem pullPs = CreateBaseParticles(root, "SingularityPullParticles", rimCol,
                maxParticles: 64, rate: 42f, lifetime: 0.75f, size: 0.14f, speed: 0.05f, additive: true);
            pullPs.transform.localPosition = corePos;
            var sh = pullPs.shape;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = baseRadius;
            sh.radiusThickness = 0.25f;
            var vel = pullPs.velocityOverLifetime;
            vel.enabled = true;
            vel.radial = -6.0f;
            vel.orbitalY = 2.2f;
        }

        // ==================== 4. ERUPTION (VULCÃO / MAGMA / TERRA / CRISTAL) ====================
        private static void BuildEruptionVisual(Transform root, PentaFluxArchetypeRuntime runtime, ResolvedElementProfile profile, float baseRadius)
        {
            SpellElementFlyweight fw = SpellElementFlyweight.Get(profile);
            Color baseCol = fw != null ? fw.PrimaryColor : new Color(0.85f, 0.35f, 0.12f, 1f);
            Color hdrCol = fw != null ? fw.HdrCoreColor : new Color(1.8f, 0.65f, 0.15f, 1f);

            bool isVulcan = profile != null && (profile.CreatesMagma || profile.Fusion == ElementalFusion.Vulcan);
            bool isCrysta = profile != null && profile.Fusion == ElementalFusion.Crysta;

            Color spikePrimary = isVulcan ? new Color(0.16f, 0.07f, 0.05f, 1f) : (isCrysta ? baseCol * 1.1f : baseCol * 0.72f);
            Color spikeSecondary = isVulcan ? new Color(2.4f, 0.55f, 0.08f, 1f) : hdrCol;
            float spikeAlpha = isCrysta ? 0.72f : 0.96f;

            Mesh spikeMesh = ProceduralSpellMeshCache.GetCrystalSpikeMesh();
            const int spikeCount = 7;

            for (int i = 0; i < spikeCount; i++)
            {
                float angle = (i / (float)spikeCount) * Mathf.PI * 2f + ((i % 2 == 0) ? 0.14f : -0.18f);
                float dist = baseRadius * (i % 2 == 0 ? 0.48f : 0.78f);
                Vector3 pos = new Vector3(Mathf.Cos(angle) * dist, 0f, Mathf.Sin(angle) * dist);

                // Inclinado para fora
                Vector3 outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 tiltAxis = Vector3.Cross(Vector3.up, outward);
                float tiltAngle = 15f + (i % 3) * 6f;
                Quaternion rot = Quaternion.AngleAxis(tiltAngle, tiltAxis) * Quaternion.Euler(0f, angle * Mathf.Rad2Deg, 0f);

                float w = Mathf.Clamp(baseRadius * (i % 2 == 0 ? 0.42f : 0.32f), 0.9f, 2.2f);
                float h = Mathf.Clamp(baseRadius * (i % 2 == 0 ? 1.10f : 0.78f), 2.4f, 5.8f);
                Vector3 targetScale = new Vector3(w, h, w);

                GameObject spike = CreateMeshChild(root, $"EruptionSpike_{i}", spikeMesh, pos, rot,
                    new Vector3(w, 0.05f, w), GetSharedVortexScrollMaterial());
                ApplyVortexMpb(spike.GetComponent<Renderer>(), spikePrimary, spikeSecondary, new Vector4(0.15f, -0.85f, 0f, 0f), 3.4f, 2.6f, spikeAlpha);
                runtime.RegisterEruptionSpike(spike.transform, targetScale);
            }

            // ParticleSystem central jorrando brasas/fragmentos para cima com gravidade (1.2f)
            ParticleSystem embers = CreateBaseParticles(root, "EruptionEmbers", hdrCol,
                maxParticles: 64, rate: 38f, lifetime: 1.25f, size: 0.22f, speed: 8.5f, additive: true);
            var emMain = embers.main;
            emMain.gravityModifier = 1.2f;
            var emSh = embers.shape;
            emSh.shapeType = ParticleSystemShapeType.Cone;
            emSh.radius = baseRadius * 0.38f;
            emSh.angle = 26f;

            // Fumaça densa subindo do centro
            ParticleSystem smoke = CreateBaseParticles(root, "EruptionSmoke", new Color(0.22f, 0.18f, 0.16f, 0.55f),
                maxParticles: 36, rate: 16f, lifetime: 2.0f, size: 1.9f, speed: 2.2f, additive: false);
            var smSh = smoke.shape;
            smSh.shapeType = ParticleSystemShapeType.Cone;
            smSh.radius = baseRadius * 0.45f;
            smSh.angle = 18f;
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
            go.transform.SetParent(parent, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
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
            return ps;
        }
    }

    /// <summary>
    /// Componente leve de animação por frame para os arquétipos procedurais construídos pelo PentaFluxArchetypeBuilder.
    /// </summary>
    public sealed class PentaFluxArchetypeRuntime : MonoBehaviour
    {
        private const float EruptionRiseDuration = 0.25f;

        private FluxVisualArchetype _archetype;
        private Transform _outerFunnel;
        private Transform _innerFunnel;
        private Transform _baseDustRing;
        private Transform _singularityCore;
        private Transform _accretionDisk;
        private readonly List<Transform> _spikes = new List<Transform>();
        private readonly List<Vector3> _spikeTargets = new List<Vector3>();
        private float _age;
        private float _closeScale = 1f;

        public FluxVisualArchetype Archetype => _archetype;

        public void Configure(FluxVisualArchetype archetype)
        {
            _archetype = archetype;
        }

        public void SetVortexSpinners(Transform outer, Transform inner, Transform dustRing)
        {
            _outerFunnel = outer;
            _innerFunnel = inner;
            _baseDustRing = dustRing;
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
                if (_outerFunnel != null) _outerFunnel.Rotate(0f, 190f * dt, 0f, Space.Self);
                if (_innerFunnel != null) _innerFunnel.Rotate(0f, -360f * dt, 0f, Space.Self);
                if (_baseDustRing != null) _baseDustRing.Rotate(0f, 240f * dt, 0f, Space.Self);
                float pulse = (1f + Mathf.Sin(_age * 7.5f) * 0.045f) * _closeScale;
                transform.localScale = Vector3.one * Mathf.Max(0.001f, pulse);
            }
            else if (_archetype == FluxVisualArchetype.Singularity)
            {
                if (_accretionDisk != null) _accretionDisk.Rotate(0f, 240f * dt, 0f, Space.Self);
                float pulse = (1f + Mathf.Sin(_age * 6.0f) * 0.06f) * _closeScale;
                transform.localScale = Vector3.one * Mathf.Max(0.001f, pulse);
            }
            else if (_archetype == FluxVisualArchetype.Eruption)
            {
                float rise = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_age / EruptionRiseDuration)) * _closeScale;
                for (int i = 0; i < _spikes.Count; i++)
                {
                    if (_spikes[i] == null) continue;
                    Vector3 target = _spikeTargets[i];
                    _spikes[i].localScale = new Vector3(target.x, target.y * Mathf.Max(0.01f, rise), target.z);
                }
            }
            else
            {
                transform.localScale = Vector3.one * Mathf.Max(0.001f, _closeScale);
            }
        }
    }
}
