using System.Collections.Generic;
using MagicWorld.Core;
using MagicWorld.Magic.Core;
using MagicWorld.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace MagicWorld.Magic.Visuals
{
    /// <summary>
    /// Hub central de Interacao Ambiental de Magias (60+ FPS, zero clonagem de material — 100% MaterialPropertyBlock):
    /// 1. Envia ate 4 campos ativos para shaders GPU de grama/vegetacao (_SpellFieldPos / _SpellFieldParams).
    /// 2. Propaga reacoes fisicas/quimicas reais para Arvores Inflamaveis (Ignis/Ventus/Aqua->Nebula),
    ///    Ruinas/Pilares Destrutiveis (Terra/Seismos/Gravis), e Lago Interativo (Wet, Fulgur cadeia eletrica, Glacies ponte de gelo).
    /// 3. Gera Superficies Elementais Persistentes no terreno (Molten->Obsidian+Nebula, Lutum, Miasma, Frozen, Crysta refletor, Obside).
    /// 4. Spawna esferas de lente gravitacional / calor (_CameraOpaqueTexture) e detritos orbitais do terreno em pool.
    /// </summary>
    public sealed class EnvironmentalReactionHub : MonoBehaviour
    {
        public const int MaxGpuFields = 4;

        private static readonly int SpellFieldPosId = Shader.PropertyToID("_SpellFieldPos");
        private static readonly int SpellFieldParamsId = Shader.PropertyToID("_SpellFieldParams");
        private static readonly int DistortionStrengthId = Shader.PropertyToID("_DistortionStrength");
        private static readonly int SwirlSpeedId = Shader.PropertyToID("_SwirlSpeed");
        private static readonly int RingColorId = Shader.PropertyToID("_RingColor");
        private static readonly int RingIntensityId = Shader.PropertyToID("_RingIntensity");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EdgeColorId = Shader.PropertyToID("_EdgeColor");
        private static readonly int FlowSpeedId = Shader.PropertyToID("_FlowSpeed");
        private static readonly int NoiseScaleId = Shader.PropertyToID("_NoiseScale");
        private static readonly int VeinIntensityId = Shader.PropertyToID("_VeinIntensity");
        private static readonly int ShadowColorId = Shader.PropertyToID("_ShadowColor");
        private static readonly int CrackColorId = Shader.PropertyToID("_CrackColor");
        private static readonly int CrackIntensityId = Shader.PropertyToID("_CrackIntensity");
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        private static readonly int AlphaId = Shader.PropertyToID("_Alpha");

        public static EnvironmentalReactionHub Instance { get; private set; }

        private struct ActiveGpuField
        {
            public Vector3 position;
            public float radius;
            public float forceSign;
            public float tintType;
            public float startTime;
            public float expireTime;
        }

        private sealed class ActiveSurfaceMark
        {
            public GameObject go;
            public MeshRenderer renderer;
            public SurfaceState state;
            public Vector3 position;
            public float radius;
            public float expireAt;
        }

        private readonly ActiveGpuField[] _fields = new ActiveGpuField[MaxGpuFields];
        private readonly Vector4[] _gpuPos = new Vector4[MaxGpuFields];
        private readonly Vector4[] _gpuParams = new Vector4[MaxGpuFields];
        private readonly List<ActiveSurfaceMark> _activeSurfaces = new List<ActiveSurfaceMark>(24);

        private static Material _sharedLensingMat;
        private static Material _sharedDebrisMat;
        private static Material _sharedCrystalMat;
        private static Material _sharedViscousMat;
        private static Material _sharedTerrainLiquidMat;
        private static readonly Queue<GameObject> LensingPool = new Queue<GameObject>(16);
        private static readonly Queue<OrbitingTerrainDebris> DebrisPool = new Queue<OrbitingTerrainDebris>(48);
        private static MaterialPropertyBlock _mpb;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticMaterials()
        {
            _sharedLensingMat = null;
            _sharedDebrisMat = null;
            _sharedCrystalMat = null;
            _sharedViscousMat = null;
            _sharedTerrainLiquidMat = null;
            _mpb = null;
            LensingPool.Clear();
            DebrisPool.Clear();
        }

        /// <summary>
        /// API pública para qualquer magia criar áreas de status no solo:
        /// - TODOS os líquidos (Água, Ácido, Lava, Lama) e Gelo usam simulação real 3D (MagicFluidSimulationManager, 20s)
        ///   que escorre morro abaixo, cai em buracos/crateras e corrói agressivamente o terreno (ZERO placas flutuantes!).
        /// - Fogo (Burning) usa apenas chamas/brasas + fumaça moldadas ao terreno.
        /// </summary>
        public static void SpawnGroundLiquidPatch(
            Vector3 worldPos, float radius, SurfaceState state, float duration,
            Color? overrideBase = null, Color? overrideEdge = null,
            CombatantIdentity owner = null, Fusion.PlayerRef ownerRef = default)
        {
            if (!TrySampleRealTerrainPoint(worldPos, out Vector3 groundPt))
                groundPt = worldPos;

            float fluidLife = MagicFluidSimulationManager.DefaultFluidLifetime; // 20s para todos os líquidos!

            switch (state)
            {
                case SurfaceState.Wet:
                    MagicFluidSimulationManager.PourFluid(groundPt, Mathf.Clamp(radius * 0.78f, 1.2f, 6.2f), 0.90f, MagicFluidType.Water, owner, ownerRef, fluidLife);
                    return;

                case SurfaceState.Molten:
                    MagicFluidSimulationManager.PourFluid(groundPt, Mathf.Clamp(radius * 0.78f, 1.2f, 6.2f), 0.95f, MagicFluidType.Lava, owner, ownerRef, fluidLife);
                    return;

                case SurfaceState.Muddy:
                {
                    bool isAcid = overrideBase.HasValue && overrideBase.Value.g > overrideBase.Value.r * 1.15f && overrideBase.Value.g > overrideBase.Value.b * 1.15f;
                    MagicFluidType fType = isAcid ? MagicFluidType.Acid : MagicFluidType.Mud;
                    MagicFluidSimulationManager.PourFluid(groundPt, Mathf.Clamp(radius * 0.80f, 1.2f, 6.5f), isAcid ? 1.05f : 0.90f, fType, owner, ownerRef, fluidLife);
                    return;
                }

                case SurfaceState.Frozen:
                    MagicFluidSimulationManager.PourFluid(groundPt, Mathf.Clamp(radius * 0.82f, 1.4f, 6.0f), 0.24f, MagicFluidType.FrozenIce, owner, ownerRef, fluidLife);
                    return;

                case SurfaceState.Burning:
                {
                    // Fogo no chão: brasas e chamas vivas sem placa chapada flutuante!
                    GameObject fire = new GameObject("GroundBurningEmbers");
                    fire.SetActive(false);
                    fire.transform.position = groundPt + Vector3.up * 0.12f;
                    ParticleSystem ps = fire.AddComponent<ParticleSystem>();
                    var main = ps.main;
                    main.playOnAwake = false;
                    main.loop = true;
                    main.duration = 2.0f;
                    main.simulationSpace = ParticleSystemSimulationSpace.World;
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 2.8f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.45f, 1.05f);
                    main.startColor = new Color(1.0f, 0.45f, 0.08f, 0.88f);
                    main.maxParticles = 32;
                    var em = ps.emission;
                    em.rateOverTime = 18f;
                    var sh = ps.shape;
                    sh.shapeType = ParticleSystemShapeType.Circle;
                    sh.radius = Mathf.Clamp(radius * 0.65f, 0.6f, 3.0f);
                    sh.rotation = new Vector3(-90f, 0f, 0f);
                    ParticleSystemRenderer psr = fire.GetComponent<ParticleSystemRenderer>();
                    if (psr != null)
                    {
                        psr.sharedMaterial = SpellElementFlyweight.GetSharedFireMaterial();
                        psr.shadowCastingMode = ShadowCastingMode.Off;
                        psr.receiveShadows = false;
                    }
                    fire.SetActive(true);
                    ps.Play(true);
                    Destroy(fire, Mathf.Clamp(duration, 1.5f, 8.0f));
                    return;
                }

                default: // Obsidian
                {
                    EnvironmentalReactionHub hub = EnsureInstance();
                    Color baseCol = overrideBase ?? new Color(0.10f, 0.05f, 0.18f, 1f);
                    Color edgeCol = overrideEdge ?? new Color(0.75f, 0.30f, 1.45f, 1f);
                    hub.SpawnTerrainConformingLiquidPatch(
                        groundPt, Mathf.Clamp(radius, 1.1f, 5.5f), state, duration,
                        baseCol, edgeCol, 0.18f, 3.0f, 0.75f, 0.86f, new Color(0.32f, 0.14f, 0.56f, 0.32f), 0.75f);
                    return;
                }
            }
        }

        public static EnvironmentalReactionHub EnsureInstance()
        {
            if (Instance != null) return Instance;
            Instance = FindAnyObjectByType<EnvironmentalReactionHub>();
            if (Instance == null)
            {
                GameObject go = new GameObject("EnvironmentalReactionHub");
                Instance = go.AddComponent<EnvironmentalReactionHub>();
            }
            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
                for (int i = 0; i < MaxGpuFields; i++)
                {
                    _gpuPos[i] = Vector4.zero;
                    _gpuParams[i] = Vector4.zero;
                }
                Shader.SetGlobalVectorArray(SpellFieldPosId, _gpuPos);
                Shader.SetGlobalVectorArray(SpellFieldParamsId, _gpuParams);
            }
        }

        private void Update()
        {
            float now = Time.time;
            for (int i = 0; i < MaxGpuFields; i++)
            {
                if (_fields[i].expireTime > now)
                {
                    float remaining = _fields[i].expireTime - now;
                    float total = Mathf.Max(0.1f, _fields[i].expireTime - _fields[i].startTime);
                    float fade = Mathf.Clamp01(remaining / Mathf.Min(0.9f, total * 0.35f));
                    _gpuPos[i] = new Vector4(_fields[i].position.x, _fields[i].position.y, _fields[i].position.z, _fields[i].radius);
                    _gpuParams[i] = new Vector4(_fields[i].forceSign, _fields[i].tintType, fade, 0f);
                }
                else
                {
                    _gpuPos[i] = Vector4.zero;
                    _gpuParams[i] = Vector4.zero;
                }
            }

            Shader.SetGlobalVectorArray(SpellFieldPosId, _gpuPos);
            Shader.SetGlobalVectorArray(SpellFieldParamsId, _gpuParams);

            // Limpeza de superficies elementais persistentes expiradas
            for (int i = _activeSurfaces.Count - 1; i >= 0; i--)
            {
                ActiveSurfaceMark m = _activeSurfaces[i];
                if (m == null || m.go == null || now >= m.expireAt)
                {
                    if (m != null && m.go != null) Destroy(m.go);
                    _activeSurfaces.RemoveAt(i);
                }
            }
        }

        public static void RegisterField(Vector3 pos, float radius, float forceSign, float tintType, float duration)
        {
            EnvironmentalReactionHub hub = EnsureInstance();
            if (hub == null) return;

            float now = Time.time;
            int slot = 0;
            float earliestExpire = float.MaxValue;
            for (int i = 0; i < MaxGpuFields; i++)
            {
                if (hub._fields[i].expireTime <= now)
                {
                    slot = i;
                    break;
                }
                if (hub._fields[i].expireTime < earliestExpire)
                {
                    earliestExpire = hub._fields[i].expireTime;
                    slot = i;
                }
            }

            hub._fields[slot] = new ActiveGpuField
            {
                position = pos,
                radius = Mathf.Clamp(radius, 1.5f, 26f),
                forceSign = forceSign,
                tintType = tintType,
                startTime = now,
                expireTime = now + Mathf.Clamp(duration, 0.45f, 9f)
            };
        }

        /// <summary>
        /// Dispara TODAS as reacoes fisicas e quimicas no mundo (Grama GPU, Arvores, Pilares, Lago, Superficies, Lente e Detritos).
        /// </summary>
        public static void TriggerElementEnvironmentalReaction(Vector3 pos, float radius, ResolvedElementProfile prof, CombatantIdentity owner = null, Vector3 windDir = default, bool skipGravityLens = false)
        {
            if (prof == null) return;
            EnvironmentalReactionHub hub = EnsureInstance();
            float envRadius = Mathf.Clamp(radius, 3.0f, 20.0f);

            // 1. Campo GPU na grama/vegetacao
            float forceSign = 0.75f;
            float tintType = 0f;
            float fieldDur = 4.2f;

            if (prof.PullsObjects || prof.BaseElement == MagicElement.Gravis || prof.Fusion == ElementalFusion.Nihil)
                forceSign = -1.55f;
            else if (prof.PushesTargets || prof.BaseElement == MagicElement.Ventus || prof.Fusion == ElementalFusion.Vortex)
                forceSign = 1.70f;

            if (prof.FreezesTarget || prof.CreatesIce || prof.Fusion == ElementalFusion.Glacies || prof.Cataclysm == TripleCataclysm.Aurora)
                tintType = 2f;
            else if (prof.CreatesMagma || prof.BaseElement == MagicElement.Ignis || prof.Fusion == ElementalFusion.Inferna || prof.Fusion == ElementalFusion.Solis || prof.Cataclysm == TripleCataclysm.Supernova)
                tintType = 1f;
            else if (prof.CreatesMud || prof.CorrodesBlocks || prof.Fusion == ElementalFusion.Lutum || prof.Fusion == ElementalFusion.Venenum || prof.Cataclysm == TripleCataclysm.Miasma)
                tintType = 3f;
            else if (prof.BaseElement == MagicElement.Umbra || prof.Fusion == ElementalFusion.Nihil || prof.Fusion == ElementalFusion.Cineris || prof.Cataclysm == TripleCataclysm.Singularis)
                tintType = 4f;

            RegisterField(pos, envRadius, forceSign, tintType, fieldDur);

            // 2. Arvores Inflamaveis (Ignis/Vulcan queima, Ventus propaga, Aqua apaga -> Nebula)
            float treeSearchR = envRadius + 2.5f;
            for (int i = 0; i < FlammableTreeVisual.AllTrees.Count; i++)
            {
                FlammableTreeVisual tree = FlammableTreeVisual.AllTrees[i];
                if (tree == null) continue;
                Vector3 d = tree.transform.position - pos;
                d.y *= 0.35f;
                if (d.sqrMagnitude <= treeSearchR * treeSearchR)
                    tree.ApplyElementReaction(prof, windDir);
            }

            // 3. Pilares & Ruinas Destrutiveis (Terra / Seismos / Gravis / Fragor arrancam detritos fisicos)
            bool damagesProps = prof.BaseElement == MagicElement.Terra
                || prof.BaseElement == MagicElement.Gravis
                || prof.Fusion == ElementalFusion.Seismos
                || prof.Fusion == ElementalFusion.Vulcan
                || prof.Fusion == ElementalFusion.Obside
                || prof.Fusion == ElementalFusion.Stella
                || prof.IsCataclysm;
            if (damagesProps)
            {
                for (int i = 0; i < DestructibleArcaneProp.AllProps.Count; i++)
                {
                    DestructibleArcaneProp prop = DestructibleArcaneProp.AllProps[i];
                    if (prop == null) continue;
                    if ((prop.transform.position - pos).sqrMagnitude <= (envRadius + 2.5f) * (envRadius + 2.5f))
                        prop.ApplyElementalImpact(pos, envRadius, prof);
                }
            }

            // 4. Lago / Rio Interativo (Wet, Fulgur cadeia eletrica, Glacies ponte de gelo solida)
            for (int i = 0; i < InteractiveWaterZone.AllZones.Count; i++)
            {
                InteractiveWaterZone wz = InteractiveWaterZone.AllZones[i];
                if (wz != null) wz.HandleElementalContact(pos, envRadius, prof, owner);
            }

            // 5. Superficies Elementais e Simulacao REAL 3D de Fluidos (escorrem morro abaixo, caem em buracos e corroem o chao por 20s!)
            hub?.ProcessPersistentSurfaceMark(pos, envRadius, prof, owner, windDir);

            // 6. Nota: Singularidades reais já possuem seu próprio shader Gargantua 360° dedicado;
            // suprimimos a antiga esfera de vidro genérica (GravityLensingSphere_Pooled) em impactos/explosões
            // para nunca mais gerar bolhas sólidas/redondas sobre Olympus, Exitium, Solstitium ou Colossus!

            // 7. Detritos do terreno arrancados e orbitando
            bool ripsDebris = prof.PullsObjects
                || prof.BaseElement == MagicElement.Gravis
                || prof.BaseElement == MagicElement.Terra
                || prof.Fusion == ElementalFusion.Vortex
                || prof.Fusion == ElementalFusion.Seismos
                || prof.Fusion == ElementalFusion.Vulcan
                || prof.Fusion == ElementalFusion.Stella
                || prof.Cataclysm == TripleCataclysm.Monolith
                || prof.Cataclysm == TripleCataclysm.Cataclysmus
                || prof.Cataclysm == TripleCataclysm.Singularis;

            if (ripsDebris)
            {
                int count = prof.IsCataclysm ? 16 : (prof.IsFusion ? 9 : 5);
                float orbitDur = prof.PullsObjects ? 2.3f : 1.4f;
                bool explodeOut = !prof.PullsObjects;
                SpawnOrbitingTerrainDebris(pos + Vector3.up * 1.6f, envRadius * 0.75f, count, orbitDur, explodeOut);
            }
        }

        private void ProcessPersistentSurfaceMark(Vector3 pos, float radius, ResolvedElementProfile prof, CombatantIdentity owner = null, Vector3 windDir = default)
        {
            if (!TrySampleRealTerrainPoint(pos, out Vector3 groundPos))
                groundPos = pos;

            Fusion.PlayerRef ownerRef = Fusion.PlayerRef.None;
            if (owner != null)
            {
                Fusion.NetworkObject no = owner.GetComponent<Fusion.NetworkObject>();
                if (no != null && no.IsValid)
                    ownerRef = no.StateAuthority != Fusion.PlayerRef.None ? no.StateAuthority : no.InputAuthority;
            }

            // 1) Simulação REAL de Fluido 3D (Água, Ácido corrosivo, Lava derretedora, Lama, Água Abissal — escorrem por colinas/buracos por 20s!)
            bool pouredLiquid = MagicFluidSimulationManager.TryPourFromProfile(groundPos, radius, prof, owner, ownerRef, volumeMultiplier: 1.0f, windDir: windDir);

            // 2) Gelo (Glacies / Aurora / Avalanche / Noxgelu / Maelstrom): congela rios existentes E forma camada de gelo dinâmica (cai em buracos, nunca flutua!)
            if (prof.Fusion == ElementalFusion.Glacies || prof.CreatesIce
                || prof.Cataclysm == TripleCataclysm.Aurora || prof.Cataclysm == TripleCataclysm.Avalanche
                || prof.Cataclysm == TripleCataclysm.Noxgelu || prof.Cataclysm == TripleCataclysm.Maelstrom)
            {
                MagicFluidSimulationManager.PourFluid(
                    groundPos, Mathf.Clamp(radius * 0.78f, 1.8f, 5.8f), 0.24f,
                    MagicFluidType.FrozenIce, owner, ownerRef, MagicFluidSimulationManager.DefaultFluidLifetime);
                return;
            }

            if (pouredLiquid) return;

            if (prof.Fusion == ElementalFusion.Crysta)
            {
                SpawnReflectiveCrystalCluster(groundPos, 10f);
            }
            else if (prof.Fusion == ElementalFusion.Obside)
            {
                SpawnTerrainConformingLiquidPatch(groundPos, Mathf.Clamp(radius * 0.75f, 2.0f, 5.0f), SurfaceState.Obsidian, 11f,
                    new Color(0.10f, 0.05f, 0.18f, 1f), new Color(0.58f, 0.20f, 1.05f, 1f),
                    flowSpeed: 0.15f, noiseScale: 2.20f, veinIntensity: 0.75f, alpha: 0.84f,
                    mistColor: new Color(0.32f, 0.12f, 0.55f, 0.32f), mistRiseSpeed: 0.9f);
            }
        }

        private static bool TrySampleRealTerrainPoint(Vector3 pos, out Vector3 groundPt)
        {
            groundPt = pos;
            RaycastHit[] hits = Physics.RaycastAll(new Vector3(pos.x, pos.y + 8.0f, pos.z), Vector3.down, 28f, ~0, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            bool found = false;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider c = hits[i].collider;
                if (c == null) continue;
                if (c.GetComponentInParent<CombatantIdentity>() != null) continue;
                string n = c.gameObject.name;
                if (n.StartsWith("SurfacePatch_") || n.StartsWith("FrozenIce") || n.StartsWith("Crysta") || n.StartsWith("Flux") || n.StartsWith("Penta"))
                    continue;
                if (hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    groundPt = hits[i].point;
                    found = true;
                }
            }
            return found;
        }

        private void SpawnTerrainConformingLiquidPatch(
            Vector3 groundPos, float patchRadius, SurfaceState state, float duration,
            Color baseCol, Color edgeCol, float flowSpeed, float noiseScale, float veinIntensity, float alpha,
            Color mistColor, float mistRiseSpeed)
        {
            // Se já existe uma poça/geada próxima no mesmo local, apenas renova/atualiza sem empilhar escadas!
            for (int i = 0; i < _activeSurfaces.Count; i++)
            {
                ActiveSurfaceMark existing = _activeSurfaces[i];
                if (existing == null || existing.go == null) continue;
                Vector2 deltaXZ = new Vector2(existing.position.x - groundPos.x, existing.position.z - groundPos.z);
                if (deltaXZ.sqrMagnitude <= (patchRadius * 0.58f) * (patchRadius * 0.58f))
                {
                    existing.state = state;
                    existing.expireAt = Time.time + duration;
                    ApplyLiquidSurfaceMpb(existing.renderer, baseCol, edgeCol, flowSpeed, noiseScale, veinIntensity, alpha);
                    return;
                }
            }

            if (_activeSurfaces.Count >= 16)
            {
                ActiveSurfaceMark oldest = _activeSurfaces[0];
                if (oldest != null && oldest.go != null) Destroy(oldest.go);
                _activeSurfaces.RemoveAt(0);
            }

            // Malha 7x7 moldada exatamente na altura real do terreno em cada vértice (ZERO placas planas flutuando, ZERO Collider!)
            GameObject patch = new GameObject($"SurfacePatch_{state}");
            patch.transform.position = groundPos;

            MeshFilter mf = patch.AddComponent<MeshFilter>();
            mf.sharedMesh = BuildTerrainConformingGridMesh(groundPos, patchRadius, gridSteps: 6);

            MeshRenderer mr = patch.AddComponent<MeshRenderer>();
            mr.sharedMaterial = GetSharedTerrainLiquidMaterial();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            ApplyLiquidSurfaceMpb(mr, baseCol, edgeCol, flowSpeed, noiseScale, veinIntensity, alpha);

            // Névoa / vapor / bolhas leves subindo da superfície líquida/congelada (estilo fumaça/líquido vivo!)
            GameObject mistGo = new GameObject("SurfaceMist");
            mistGo.SetActive(false);
            mistGo.transform.SetParent(patch.transform, false);
            mistGo.transform.localPosition = Vector3.up * 0.15f;
            ParticleSystem ps = mistGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = 2.0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 2.0f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(mistRiseSpeed * 0.55f, mistRiseSpeed);
            main.startSize = new ParticleSystem.MinMaxCurve(patchRadius * 0.28f, patchRadius * 0.58f);
            main.startColor = mistColor;
            main.maxParticles = 22;
            var em = ps.emission;
            em.rateOverTime = 8f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Circle;
            sh.radius = patchRadius * 0.72f;
            sh.rotation = new Vector3(-90f, 0f, 0f);
            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(mistColor, 0f), new GradientColorKey(mistColor, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(mistColor.a, 0.25f), new GradientAlphaKey(0f, 1f) });
            colLife.color = g;
            ParticleSystemRenderer psr = mistGo.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = SpellElementFlyweight.GetSharedSmokeMaterial();
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }
            mistGo.SetActive(true);
            ps.Play(true);

            _activeSurfaces.Add(new ActiveSurfaceMark
            {
                go = patch,
                renderer = mr,
                state = state,
                position = groundPos,
                radius = patchRadius,
                expireAt = Time.time + duration
            });
        }

        private static Mesh BuildTerrainConformingGridMesh(Vector3 center, float radius, int gridSteps)
        {
            int vPerSide = gridSteps + 1;
            Vector3[] verts = new Vector3[vPerSide * vPerSide];
            Vector2[] uvs = new Vector2[vPerSide * vPerSide];
            int[] tris = new int[gridSteps * gridSteps * 6];

            int idx = 0;
            for (int z = 0; z < vPerSide; z++)
            {
                float vz = z / (float)gridSteps;
                float localZ = (vz * 2f - 1f) * radius;
                for (int x = 0; x < vPerSide; x++)
                {
                    float vx = x / (float)gridSteps;
                    float localX = (vx * 2f - 1f) * radius;
                    Vector3 worldProbe = new Vector3(center.x + localX, center.y, center.z + localZ);
                    float localY = 0.08f;
                    if (TrySampleRealTerrainPoint(worldProbe, out Vector3 hitPt))
                    {
                        float dy = hitPt.y - center.y;
                        // Limita desníveis extremos de precipício para não esticar em penhascos
                        localY = Mathf.Clamp(dy, -2.5f, 2.5f) + 0.08f;
                    }
                    verts[idx] = new Vector3(localX, localY, localZ);
                    uvs[idx] = new Vector2(vx, vz);
                    idx++;
                }
            }

            int ti = 0;
            for (int z = 0; z < gridSteps; z++)
            {
                for (int x = 0; x < gridSteps; x++)
                {
                    int a = z * vPerSide + x;
                    int b = a + vPerSide;
                    int c = a + 1;
                    int d = b + 1;
                    tris[ti++] = a; tris[ti++] = b; tris[ti++] = c;
                    tris[ti++] = c; tris[ti++] = b; tris[ti++] = d;
                }
            }

            Mesh mesh = new Mesh { name = "TerrainConformingLiquidMesh" };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void ApplyLiquidSurfaceMpb(Renderer r, Color baseCol, Color edgeCol, float flowSpeed, float noiseScale, float veinIntensity, float alpha)
        {
            if (r == null) return;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            r.GetPropertyBlock(_mpb);
            _mpb.SetColor(BaseColorId, baseCol);
            _mpb.SetColor(EdgeColorId, edgeCol);
            _mpb.SetFloat(FlowSpeedId, flowSpeed);
            _mpb.SetFloat(NoiseScaleId, noiseScale);
            _mpb.SetFloat(VeinIntensityId, veinIntensity);
            _mpb.SetFloat(AlphaId, alpha);
            r.SetPropertyBlock(_mpb);
        }

        private void SpawnReflectiveCrystalCluster(Vector3 groundPos, float duration)
        {
            GameObject root = new GameObject("CrystaReflectorShard");
            root.transform.position = groundPos;
            Material mat = GetSharedCrystalMaterial();
            for (int i = 0; i < 3; i++)
            {
                float a = i * (Mathf.PI * 2f / 3f);
                GameObject shard = GameObject.CreatePrimitive(PrimitiveType.Cube);
                shard.name = $"CrystaShard_{i}";
                shard.transform.SetParent(root.transform, false);
                shard.transform.localPosition = new Vector3(Mathf.Cos(a) * 0.55f, 0.85f, Mathf.Sin(a) * 0.55f);
                shard.transform.localRotation = Quaternion.Euler(Random.Range(-18f, 18f), a * Mathf.Rad2Deg, Random.Range(-18f, 18f));
                shard.transform.localScale = new Vector3(0.45f, 1.95f, 0.45f);
                MeshRenderer mr = shard.GetComponent<MeshRenderer>();
                if (mr != null)
                {
                    mr.sharedMaterial = mat;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    ApplySolidMarkMpb(mr, new Color(0.55f, 0.96f, 0.92f, 1f), new Color(0.22f, 0.65f, 0.70f, 1f), new Color(1.6f, 3.6f, 3.4f, 1f), 0f);
                }
            }
            Destroy(root, duration);
        }

        private static void ApplySolidMarkMpb(Renderer mr, Color baseCol, Color shadowCol, Color accentCol, float crackOrWobble)
        {
            if (mr == null) return;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            mr.GetPropertyBlock(_mpb);
            _mpb.SetColor(BaseColorId, baseCol);
            _mpb.SetColor(ShadowColorId, shadowCol);
            _mpb.SetColor(CrackColorId, accentCol);
            _mpb.SetFloat(CrackIntensityId, crackOrWobble);
            _mpb.SetColor(RimColorId, accentCol);
            _mpb.SetFloat(AlphaId, 0.86f);
            mr.SetPropertyBlock(_mpb);
        }

        public static GameObject SpawnLensingDistortion(
            Transform parent, Vector3 worldPos, float scale, Color ringHdrColor, float strength = 0.09f, float swirlSpeed = 3.8f, float duration = 1.2f)
        {
            // NUNCA sobrepor a esfera legada (Transparent+50) em cima de um Buraco Negro Gargantua ou Pilar Beam 3D ativo!
            if (SingularityVisualBuilder.IsNearActiveSingularity(worldPos, 32f)
                || BeamVisualBuilder.IsNearActiveBeam(worldPos, 18f))
                return null;

            Material mat = GetSharedLensingMaterial();
            if (mat == null) return null;

            GameObject go = null;
            while (LensingPool.Count > 0 && go == null)
                go = LensingPool.Dequeue();

            if (go == null)
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = "GravityLensingSphere_Pooled";
                Collider c = go.GetComponent<Collider>();
                if (c != null) Destroy(c);
                MeshRenderer mrNew = go.GetComponent<MeshRenderer>();
                if (mrNew != null)
                {
                    mrNew.sharedMaterial = mat;
                    mrNew.shadowCastingMode = ShadowCastingMode.Off;
                    mrNew.receiveShadows = false;
                }
            }
            else
            {
                go.SetActive(true);
            }

            go.transform.SetParent(parent, false);
            if (parent != null)
                go.transform.localPosition = Vector3.zero;
            else
                go.transform.position = worldPos;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one * Mathf.Max(0.5f, scale);

            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                if (_mpb == null) _mpb = new MaterialPropertyBlock();
                mr.GetPropertyBlock(_mpb);
                _mpb.SetFloat(DistortionStrengthId, strength);
                _mpb.SetFloat(SwirlSpeedId, swirlSpeed);
                _mpb.SetColor(RingColorId, ringHdrColor);
                _mpb.SetFloat(RingIntensityId, 1.25f);
                mr.SetPropertyBlock(_mpb);
            }

            if (duration > 0f)
            {
                LensingReturnTimer timer = go.GetComponent<LensingReturnTimer>() ?? go.AddComponent<LensingReturnTimer>();
                timer.Arm(duration, () => ReturnLensing(go));
            }
            else
            {
                LensingReturnTimer timer = go.GetComponent<LensingReturnTimer>();
                if (timer != null) timer.Cancel();
            }

            return go;
        }

        public static void ReturnLensing(GameObject go)
        {
            if (go == null) return;
            go.transform.SetParent(null, false);
            go.SetActive(false);
            if (LensingPool.Count < 24) LensingPool.Enqueue(go);
            else Destroy(go);
        }

        public static void SpawnOrbitingTerrainDebris(Vector3 orbitCenter, float radius, int count, float duration, bool explodeOutward)
        {
            Material mat = GetSharedDebrisMaterial();
            Color groundColor = SampleGroundTint(orbitCenter);
            Color shadowColor = groundColor * 0.42f;
            shadowColor.a = 1f;

            int clamped = Mathf.Clamp(count, 1, 18);
            for (int i = 0; i < clamped; i++)
            {
                OrbitingTerrainDebris debris = null;
                while (DebrisPool.Count > 0 && debris == null)
                    debris = DebrisPool.Dequeue();

                GameObject go;
                if (debris == null)
                {
                    go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    go.name = "TerrainDebris_Pooled";
                    Collider col = go.GetComponent<Collider>();
                    if (col != null) Destroy(col);
                    MeshRenderer mrNew = go.GetComponent<MeshRenderer>();
                    if (mrNew != null)
                    {
                        mrNew.sharedMaterial = mat;
                        mrNew.shadowCastingMode = ShadowCastingMode.Off;
                        mrNew.receiveShadows = false;
                    }
                    debris = go.AddComponent<OrbitingTerrainDebris>();
                }
                else
                {
                    go = debris.gameObject;
                    go.SetActive(true);
                }

                float ang = (i / (float)clamped) * Mathf.PI * 2f + Random.Range(-0.25f, 0.25f);
                float dist = Random.Range(radius * 0.35f, radius);
                Vector3 startPos = orbitCenter + new Vector3(Mathf.Cos(ang) * dist, -1.4f, Mathf.Sin(ang) * dist);
                if (Physics.Raycast(startPos + Vector3.up * 4f, Vector3.down, out RaycastHit hit, 10f, ~0, QueryTriggerInteraction.Ignore))
                    startPos = hit.point + Vector3.up * 0.15f;

                go.transform.position = startPos;
                go.transform.rotation = Random.rotation;
                go.transform.localScale = new Vector3(Random.Range(0.22f, 0.55f), Random.Range(0.18f, 0.48f), Random.Range(0.22f, 0.55f));

                MeshRenderer mr = go.GetComponent<MeshRenderer>();
                if (mr != null)
                {
                    if (_mpb == null) _mpb = new MaterialPropertyBlock();
                    mr.GetPropertyBlock(_mpb);
                    _mpb.SetColor(BaseColorId, groundColor);
                    _mpb.SetColor(ShadowColorId, shadowColor);
                    _mpb.SetFloat(CrackIntensityId, 0f);
                    mr.SetPropertyBlock(_mpb);
                }

                debris.Launch(orbitCenter, startPos, ang, dist, duration, explodeOutward, d =>
                {
                    if (d == null) return;
                    d.gameObject.SetActive(false);
                    if (DebrisPool.Count < 56) DebrisPool.Enqueue(d);
                    else Destroy(d.gameObject);
                });
            }
        }

        private static Color SampleGroundTint(Vector3 pos)
        {
            if (Physics.Raycast(pos + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 12f, ~0, QueryTriggerInteraction.Ignore))
            {
                Renderer r = hit.collider.GetComponent<Renderer>();
                if (r != null && r.sharedMaterial != null && r.sharedMaterial.HasProperty(BaseColorId))
                    return r.sharedMaterial.GetColor(BaseColorId);
            }
            return new Color(0.42f, 0.34f, 0.24f, 1f);
        }

        private static Material GetSharedLensingMaterial()
        {
            if (_sharedLensingMat != null) return _sharedLensingMat;
            Shader sh = Shader.Find("Custom/MagicWorld/GravitationalLensingDistortion");
            if (sh == null) return null;
            _sharedLensingMat = new Material(sh) { name = "MAT_Runtime_GravitationalLensing" };
            return _sharedLensingMat;
        }

        private static Material GetSharedDebrisMaterial()
        {
            if (_sharedDebrisMat != null) return _sharedDebrisMat;
            Shader sh = Shader.Find("Custom/MagicWorld/StylizedSolidSpell") ?? Shader.Find("Universal Render Pipeline/Lit");
            _sharedDebrisMat = new Material(sh) { name = "MAT_Runtime_TerrainDebris" };
            return _sharedDebrisMat;
        }

        private static Material GetSharedCrystalMaterial()
        {
            if (_sharedCrystalMat != null) return _sharedCrystalMat;
            Shader sh = Shader.Find("Custom/MagicWorld/StylizedCrystalSpell") ?? Shader.Find("Universal Render Pipeline/Lit");
            _sharedCrystalMat = new Material(sh) { name = "MAT_Runtime_CrystalSurface" };
            return _sharedCrystalMat;
        }

        private static Material GetSharedTerrainLiquidMaterial()
        {
            if (_sharedTerrainLiquidMat != null) return _sharedTerrainLiquidMat;
            Shader sh = Shader.Find("Custom/MagicWorld/TerrainLiquidSurface") ?? Shader.Find("Universal Render Pipeline/Unlit");
            _sharedTerrainLiquidMat = new Material(sh) { name = "MAT_Runtime_TerrainLiquidSurface", enableInstancing = true };
            return _sharedTerrainLiquidMat;
        }

        private static Material GetSharedViscousMaterial()
        {
            if (_sharedViscousMat != null) return _sharedViscousMat;
            Shader sh = Shader.Find("Custom/MagicWorld/StylizedViscousSpell") ?? Shader.Find("Universal Render Pipeline/Lit");
            _sharedViscousMat = new Material(sh) { name = "MAT_Runtime_ViscousSurface" };
            return _sharedViscousMat;
        }
    }

    public sealed class LensingReturnTimer : MonoBehaviour
    {
        private float _expireAt;
        private System.Action _onReturn;
        private bool _armed;

        public void Arm(float duration, System.Action onReturn)
        {
            _expireAt = Time.time + duration;
            _onReturn = onReturn;
            _armed = true;
        }

        public void Cancel() => _armed = false;

        private void Update()
        {
            if (!_armed || Time.time < _expireAt) return;
            _armed = false;
            _onReturn?.Invoke();
        }
    }

    public sealed class OrbitingTerrainDebris : MonoBehaviour
    {
        private Vector3 _center;
        private float _angle;
        private float _startRadius;
        private float _startY;
        private float _elapsed;
        private float _duration;
        private bool _explodeOutward;
        private Vector3 _spinAxis;
        private Vector3 _baseScale;
        private System.Action<OrbitingTerrainDebris> _onDone;

        public void Launch(Vector3 center, Vector3 startPos, float startAngle, float startRadius, float duration, bool explodeOutward, System.Action<OrbitingTerrainDebris> onDone)
        {
            _center = center;
            _angle = startAngle;
            _startRadius = Mathf.Max(0.8f, startRadius);
            _startY = startPos.y;
            _elapsed = 0f;
            _duration = Mathf.Max(0.4f, duration);
            _explodeOutward = explodeOutward;
            _spinAxis = Random.onUnitSphere;
            _baseScale = transform.localScale;
            _onDone = onDone;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _elapsed += dt;
            float p = Mathf.Clamp01(_elapsed / _duration);

            if (p >= 1f)
            {
                _onDone?.Invoke(this);
                return;
            }

            float angularSpeed = Mathf.Lerp(2.8f, 9.5f, p);
            _angle += angularSpeed * dt;

            float radius = _explodeOutward
                ? Mathf.Lerp(_startRadius * 0.4f, _startRadius * 1.55f, p)
                : Mathf.Lerp(_startRadius, 0.35f, p * p);

            float y = _explodeOutward
                ? _startY + Mathf.Sin(p * Mathf.PI) * 3.8f
                : Mathf.Lerp(_startY, _center.y + Mathf.Sin(_angle * 2f) * 0.45f, Mathf.Clamp01(p * 1.4f));

            transform.position = new Vector3(_center.x + Mathf.Cos(_angle) * radius, y, _center.z + Mathf.Sin(_angle) * radius);
            transform.Rotate(_spinAxis, 240f * dt, Space.Self);

            float scaleFade = p > 0.80f ? Mathf.Lerp(1f, 0f, (p - 0.80f) / 0.20f) : 1f;
            transform.localScale = _baseScale * scaleFade;
        }
    }
}
