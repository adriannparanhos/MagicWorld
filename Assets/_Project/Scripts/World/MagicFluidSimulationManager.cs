using System.Collections.Generic;
using Fusion;
using MagicWorld.ArcaneLanguage;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Magic.Audio;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Visuals;
using MagicWorld.Networking;
using MagicWorld.VoxelWorld;
using UnityEngine;
using UnityEngine.Rendering;

namespace MagicWorld.World
{
    public enum MagicFluidType : byte
    {
        Water = 0,
        Acid = 1,
        Lava = 2,
        Mud = 3,
        AbyssalWater = 4,
        FrozenIce = 5
    }

    /// <summary>
    /// Simulador 3D real de fluidos sobre o terreno destrutível Marching Cubes (VoxelWorldManager):
    /// - Escorre por gravidade morro abaixo (Shallow Water em 8 vizinhos) acompanhando colinas, vales e crateras.
    /// - Se o chão quebrar ou for corroído embaixo, o líquido NUNCA flutua: despenca em queda livre/cascata até o novo fundo!
    /// - Corrosão agressiva real: Ácido (Venenum/Miasma/Putredo/Pestilentia) e Lava (Vulcan/Exitium/Solarium) escavam o terreno
    ///   por onde escorrem (respeitando Bedrock), abrindo sulcos/crateras e escorrendo para dentro do buraco que criaram.
    /// - Duração padrão de 20 segundos para TODOS os líquidos, com evaporação gradual nos últimos 4.5s.
    /// - Malha 3D contínua dinâmica por tipo de líquido (máx. 6 draw calls, ZERO clonagem de material, 60+ FPS).
    /// - Reações químicas ao vivo: Lava+Água -> Obsidiana+Vapor, Glacies -> congela o rio inteiro, Ignis -> derrete,
    ///   Fulgur -> cadeia elétrica ao longo de todo o rio conectado, Ventus -> empurra ondas, Gravis -> suga líquido morro acima!
    /// </summary>
    public sealed class MagicFluidSimulationManager : MonoBehaviour
    {
        public const float DefaultFluidLifetime = 20.0f;
        public const float CellSize = 0.85f;
        public const int MaxActiveCells = 720;
        private const float SimTickInterval = 0.065f;
        private const float PlayerContactInterval = 0.22f;
        private const float FadeOutWindow = 4.5f;

        private static readonly Vector2Int[] NeighborOffsets =
        {
            new Vector2Int(1, 0), new Vector2Int(-1, 0), new Vector2Int(0, 1), new Vector2Int(0, -1),
            new Vector2Int(1, 1), new Vector2Int(-1, 1), new Vector2Int(1, -1), new Vector2Int(-1, -1)
        };
        private static readonly float[] NeighborWeights = { 1f, 1f, 1f, 1f, 0.707f, 0.707f, 0.707f, 0.707f };

        private static readonly int ShallowColorId = Shader.PropertyToID("_ShallowColor");
        private static readonly int DeepColorId = Shader.PropertyToID("_DeepColor");
        private static readonly int FoamColorId = Shader.PropertyToID("_FoamColor");
        private static readonly int WaveScaleId = Shader.PropertyToID("_WaveScale");
        private static readonly int FlowMultiplierId = Shader.PropertyToID("_FlowMultiplier");
        private static readonly int GlossinessId = Shader.PropertyToID("_Glossiness");
        private static readonly int EmissionStrengthId = Shader.PropertyToID("_EmissionStrength");
        private static readonly int BubbleIntensityId = Shader.PropertyToID("_BubbleIntensity");
        private static readonly int OpacityId = Shader.PropertyToID("_Opacity");

        private sealed class FluidCell
        {
            public Vector2Int Coord;
            public MagicFluidType Type;
            public float Volume;
            public float TerrainY;
            public float FloorY;
            public float FallVelY;
            public Vector2 FlowVel;
            public float RemainingLife;
            public float MaxLife;
            public float CorrosionCooldown;
            public float SurfaceSyncCooldown;
            public CombatantIdentity Owner;
            public PlayerRef OwnerRef;
            public bool IsOwnerAuthority;
        }

        private struct FluidFlux
        {
            public Vector2Int ToCoord;
            public MagicFluidType Type;
            public float Volume;
            public float RemainingLife;
            public float MaxLife;
            public float SourceSurfaceY;
            public Vector2 Dir;
            public CombatantIdentity Owner;
            public PlayerRef OwnerRef;
            public bool IsOwnerAuthority;
        }

        public static MagicFluidSimulationManager Instance { get; private set; }

        private readonly Dictionary<Vector2Int, FluidCell> _cells = new Dictionary<Vector2Int, FluidCell>(MaxActiveCells);
        private readonly List<Vector2Int> _keyList = new List<Vector2Int>(MaxActiveCells);
        private readonly List<FluidFlux> _pendingFluxes = new List<FluidFlux>(1024);
        private readonly List<Vector2Int> _toRemove = new List<Vector2Int>(128);
        private readonly float[] _neighborHeadDiffs = new float[8];
        private readonly float[] _neighborGrounds = new float[8];

        // Buffers reutilizáveis para geração de malha 3D contínua (zero GC por frame!)
        private readonly Mesh[] _typeMeshes = new Mesh[6];
        private readonly MaterialPropertyBlock[] _typeMpbs = new MaterialPropertyBlock[6];
        private readonly bool[] _typeHasGeometry = new bool[6];
        private readonly List<FluidCell>[] _cellsByType = new List<FluidCell>[6];
        private readonly Dictionary<Vector2Int, int> _cornerIndexMap = new Dictionary<Vector2Int, int>(1024);
        private readonly List<Vector3> _verts = new List<Vector3>(1024);
        private readonly List<Vector2> _uvFlow = new List<Vector2>(1024);
        private readonly List<Vector2> _uvDepthFall = new List<Vector2>(1024);
        private readonly List<int> _tris = new List<int>(2048);

        private static Material _sharedFluidMaterial;

        private float _simTimer;
        private float _playerTimer;
        private float _fxTimer;
        private bool _meshDirty;

        public int ActiveCellCount => _cells.Count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _sharedFluidMaterial = null;
        }

        public static MagicFluidSimulationManager EnsureInstance()
        {
            if (Instance != null) return Instance;
            Instance = FindAnyObjectByType<MagicFluidSimulationManager>();
            if (Instance == null)
            {
                GameObject go = new GameObject("MagicFluidSimulationManager");
                Instance = go.AddComponent<MagicFluidSimulationManager>();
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

            for (int i = 0; i < 6; i++)
            {
                Mesh m = new Mesh { name = $"DynamicFluidMesh_{(MagicFluidType)i}" };
                m.MarkDynamic();
                _typeMeshes[i] = m;
                _typeMpbs[i] = BuildMpbForType((MagicFluidType)i);
                _cellsByType[i] = new List<FluidCell>(256);
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            for (int i = 0; i < 6; i++)
            {
                if (_typeMeshes[i] != null) Destroy(_typeMeshes[i]);
            }
        }

        // ==================== API PÚBLICA ====================

        /// <summary>
        /// Despeja volume real de líquido sobre o terreno — escorre pela inclinação das colinas, cai em buracos,
        /// corrói agressivamente (Ácido/Lava) e dura 20 segundos por padrão!
        /// </summary>
        public static void PourFluid(
            Vector3 worldPos,
            float radius,
            float depthVolume,
            MagicFluidType type,
            CombatantIdentity owner = null,
            PlayerRef ownerRef = default,
            float lifetime = DefaultFluidLifetime)
        {
            MagicFluidSimulationManager mgr = EnsureInstance();
            mgr.PourFluidInternal(worldPos, radius, depthVolume, type, owner, ownerRef, lifetime);
        }

        /// <summary>
        /// Resolve se um ResolvedElementProfile é líquido/semilíquido e despeja o fluido correspondente automaticamente.
        /// Retorna true se despejou fluido real (ou reagiu com fluido existente).
        /// </summary>
        public static bool TryPourFromProfile(
            Vector3 worldPos,
            float radius,
            ResolvedElementProfile prof,
            CombatantIdentity owner = null,
            PlayerRef ownerRef = default,
            float volumeMultiplier = 1.0f,
            Vector3 windDir = default)
        {
            if (prof == null) return false;
            MagicFluidSimulationManager mgr = EnsureInstance();

            // Reações elementais sobre fluidos JÁ escorrendo no chão (Gelo, Fogo, Raio, Vento, Gravidade)
            mgr.ReactElementWithFluidsInternal(worldPos, radius * 1.35f, prof.BaseElement, prof.Fusion, prof.Cataclysm, windDir, owner, ownerRef);

            if (!TryResolveFluidType(prof, out MagicFluidType fluidType, out float baseDepth))
                return false;

            float tierMult = prof.IsCataclysm ? 1.85f : (prof.IsFusion ? 1.35f : 1.0f);
            float pourRadius = Mathf.Clamp(radius * (prof.IsCataclysm ? 0.85f : 0.72f), 1.0f, 6.5f);
            float depth = Mathf.Clamp(baseDepth * tierMult * volumeMultiplier, 0.28f, 2.2f);
            mgr.PourFluidInternal(worldPos, pourRadius, depth, fluidType, owner, ownerRef, DefaultFluidLifetime);
            return true;
        }

        public static bool TryResolveFluidType(ResolvedElementProfile prof, out MagicFluidType type, out float baseDepth)
        {
            type = MagicFluidType.Water;
            baseDepth = 0.70f;
            if (prof == null) return false;

            // 1) Ácido / Veneno / Miasma / Enxofre -> Ácido altamente corrosivo!
            if (prof.CorrodesBlocks
                || prof.Fusion == ElementalFusion.Venenum
                || prof.Cataclysm == TripleCataclysm.Miasma
                || prof.Cataclysm == TripleCataclysm.Sulfur)
            {
                type = MagicFluidType.Acid;
                baseDepth = 0.85f;
                return true;
            }

            // 2) Magma / Lava -> Viscoso e agressivamente derretedor!
            if (prof.CreatesMagma
                || prof.Fusion == ElementalFusion.Vulcan
                || prof.Cataclysm == TripleCataclysm.Cataclysmus
                || prof.Cataclysm == TripleCataclysm.Caldera
                || prof.Cataclysm == TripleCataclysm.Vitrifica
                || prof.Cataclysm == TripleCataclysm.Tartarus)
            {
                type = MagicFluidType.Lava;
                baseDepth = 0.82f;
                return true;
            }

            // 3) Lama / Pântano -> Lama viscosa pesada!
            if (prof.CreatesMud
                || prof.Fusion == ElementalFusion.Lutum
                || prof.Cataclysm == TripleCataclysm.Tectonis)
            {
                type = MagicFluidType.Mud;
                baseDepth = 0.78f;
                return true;
            }

            // 4) Água Abissal / Maremoto / Lago Sombrio
            if (prof.Fusion == ElementalFusion.Abyssus
                || prof.Cataclysm == TripleCataclysm.Leviathan
                || prof.Cataclysm == TripleCataclysm.Styx
                || prof.Cataclysm == TripleCataclysm.Tidalux
                || prof.Cataclysm == TripleCataclysm.Hydroflare)
            {
                type = MagicFluidType.AbyssalWater;
                baseDepth = 0.90f;
                return true;
            }

            // 5) Água pura / Tempestade de Vapor / Chuva
            if (prof.BaseElement == MagicElement.Aqua && !prof.FreezesTarget && prof.Fusion != ElementalFusion.Glacies && prof.Fusion != ElementalFusion.Prisma)
            {
                type = MagicFluidType.Water;
                baseDepth = 0.76f;
                return true;
            }

            return false;
        }

        private void PourFluidInternal(
            Vector3 worldPos, float radius, float depthVolume, MagicFluidType type,
            CombatantIdentity owner, PlayerRef ownerRef, float lifetime)
        {
            int cellRad = Mathf.Clamp(Mathf.CeilToInt(radius / CellSize), 1, 7);
            Vector2Int centerCoord = WorldToGrid(worldPos.x, worldPos.z);
            bool isAuth = CheckIsOwnerAuthority(owner);
            float clampedLife = Mathf.Clamp(lifetime, 4f, 30f);

            for (int dx = -cellRad; dx <= cellRad; dx++)
            {
                for (int dz = -cellRad; dz <= cellRad; dz++)
                {
                    float distCells = Mathf.Sqrt(dx * dx + dz * dz);
                    if (distCells > cellRad + 0.35f) continue;

                    Vector2Int coord = new Vector2Int(centerCoord.x + dx, centerCoord.y + dz);
                    float falloff = Mathf.Clamp01(1f - distCells / (cellRad + 0.85f));
                    float addVol = depthVolume * (0.35f + 0.65f * falloff);
                    if (addVol <= 0.04f) continue;

                    AddOrMergeCell(coord, type, addVol, worldPos.y, Vector2.zero, clampedLife, clampedLife, owner, ownerRef, isAuth);
                }
            }

            _meshDirty = true;
        }

        // ==================== LOOP DE SIMULAÇÃO & RENDER ====================

        private void Update()
        {
            if (_cells.Count == 0) return;

            float dt = Time.deltaTime;
            _simTimer += dt;
            if (_simTimer >= SimTickInterval)
            {
                float stepDt = Mathf.Min(_simTimer, 0.14f);
                _simTimer = 0f;
                StepFluidSimulation(stepDt);
                _meshDirty = true;
            }

            _playerTimer += dt;
            if (_playerTimer >= PlayerContactInterval)
            {
                _playerTimer = 0f;
                EvaluatePlayerFluidContacts(PlayerContactInterval);
            }

            if (_meshDirty)
            {
                RebuildAllTypeMeshes();
                _meshDirty = false;
            }

            RenderAllTypeMeshes();
        }

        private void StepFluidSimulation(float dt)
        {
            _keyList.Clear();
            foreach (Vector2Int k in _cells.Keys) _keyList.Add(k);

            _pendingFluxes.Clear();
            _toRemove.Clear();

            int corrosionBudgetAcid = 20;
            int corrosionBudgetLava = 14;
            bool corrodedAnyTerrain = false;

            _fxTimer += dt;
            bool allowFxThisTick = _fxTimer >= 0.24f;
            if (allowFxThisTick) _fxTimer = 0f;
            int fxBudget = 5;

            VoxelWorldManager vwm = VoxelWorldManager.Instance;
            VoxelSurfaceStateManager surfaceMgr = VoxelSurfaceStateManager.Instance;

            for (int i = 0; i < _keyList.Count; i++)
            {
                Vector2Int coord = _keyList[i];
                if (!_cells.TryGetValue(coord, out FluidCell cell)) continue;

                // 1) Atualiza altura REAL ATUAL do terreno (nunca fica flutuando se abrir buraco embaixo!)
                Vector2 wp = GridToWorldXZ(coord);
                float liveGroundY = SampleGroundHeight(wp.x, wp.y);
                cell.TerrainY = liveGroundY;

                // 2) Gravidade vertical real em buracos/crateras recém-abertas!
                if (cell.FloorY > liveGroundY + 0.05f)
                {
                    cell.FallVelY = Mathf.Min(cell.FallVelY + 26.0f * dt, 24.0f);
                    cell.FloorY -= cell.FallVelY * dt;
                    if (cell.FloorY <= liveGroundY)
                    {
                        if (cell.FallVelY > 4.2f && allowFxThisTick && fxBudget > 0)
                        {
                            SpawnFluidFxPuff(new Vector3(wp.x, liveGroundY + 0.25f, wp.y), cell.Type, isWaterfallSplash: true);
                            fxBudget--;
                        }
                        cell.FloorY = liveGroundY;
                        cell.FallVelY = 0f;
                    }
                }
                else
                {
                    cell.FloorY = liveGroundY;
                    cell.FallVelY = 0f;
                }

                // 3) Vida útil de 20 segundos + evaporação suave nos últimos 4.5s (vale para TODOS os líquidos!)
                cell.RemainingLife -= dt;
                if (cell.RemainingLife <= FadeOutWindow)
                {
                    float evapFactor = Mathf.Clamp01(dt / Mathf.Max(0.25f, cell.RemainingLife + 0.15f));
                    cell.Volume *= Mathf.Clamp01(1f - evapFactor * 0.65f);
                }

                if (cell.RemainingLife <= 0f || cell.Volume <= 0.025f)
                {
                    _toRemove.Add(coord);
                    continue;
                }

                // 4) Sincroniza estado químico de superfície para física do NetworkMagePlayer (atrito/gelo/lama/molhado/lava)
                cell.SurfaceSyncCooldown -= dt;
                if (surfaceMgr != null && cell.SurfaceSyncCooldown <= 0f)
                {
                    cell.SurfaceSyncCooldown = 0.65f;
                    SurfaceState st = MapFluidToSurfaceState(cell.Type);
                    if (st != SurfaceState.Normal)
                        surfaceMgr.SetCellState(new Vector3(wp.x, cell.FloorY, wp.y), st, Mathf.Min(2.2f, cell.RemainingLife), cell.OwnerRef);
                }

                // 5) CORROSÃO AGRESSIVA REAL DE TERRENO (Ácido e Lava escavam o solo por onde passam e abrem canais!)
                if (vwm != null && cell.IsOwnerAuthority && cell.FloorY <= liveGroundY + 0.25f)
                {
                    cell.CorrosionCooldown -= dt;
                    if (cell.Type == MagicFluidType.Acid && cell.Volume >= 0.08f && cell.CorrosionCooldown <= 0f && corrosionBudgetAcid > 0)
                    {
                        cell.CorrosionCooldown = 0.22f;
                        // Corrosão agressiva: escava fundo rapidamente onde o ácido corre ou acumula!
                        float acidStrength = Mathf.Lerp(0.55f, 0.92f, Mathf.Clamp01(cell.Volume / 0.85f));
                        int carved = vwm.CorrodeDensityBatch(new Vector3(wp.x, liveGroundY - 0.12f, wp.y), radius: 1.48f, strength: acidStrength);
                        if (carved > 0)
                        {
                            corrodedAnyTerrain = true;
                            corrosionBudgetAcid--;
                            if (allowFxThisTick && fxBudget > 0)
                            {
                                SpawnFluidFxPuff(new Vector3(wp.x, liveGroundY + 0.22f, wp.y), MagicFluidType.Acid, isWaterfallSplash: false);
                                fxBudget--;
                            }
                        }
                    }
                    else if (cell.Type == MagicFluidType.Lava && cell.Volume >= 0.12f && cell.CorrosionCooldown <= 0f && corrosionBudgetLava > 0)
                    {
                        cell.CorrosionCooldown = 0.34f;
                        // Lava derrete o terreno em canais vulcânicos profundos!
                        float lavaStrength = Mathf.Lerp(0.40f, 0.72f, Mathf.Clamp01(cell.Volume / 0.90f));
                        int carved = vwm.CorrodeDensityBatch(new Vector3(wp.x, liveGroundY - 0.12f, wp.y), radius: 1.52f, strength: lavaStrength);
                        if (carved > 0)
                        {
                            corrodedAnyTerrain = true;
                            corrosionBudgetLava--;
                            if (allowFxThisTick && fxBudget > 0)
                            {
                                SpawnFluidFxPuff(new Vector3(wp.x, liveGroundY + 0.25f, wp.y), MagicFluidType.Lava, isWaterfallSplash: false);
                                fxBudget--;
                            }
                        }
                    }
                }

                // Gelo congelado não escorre (só cai se abrirem buraco embaixo!)
                if (cell.Type == MagicFluidType.FrozenIce)
                {
                    cell.FlowVel *= 0.8f;
                    continue;
                }

                // 6) Escoamento por gravidade (Shallow Water) em 8 vizinhos (morro abaixo, contornando obstáculos e enchendo buracos!)
                GetFlowParams(cell.Type, out float flowRate, out float minSlope);
                float selfHead = cell.FloorY + cell.Volume;
                float totalPositiveDiff = 0f;
                int lowerCount = 0;

                for (int n = 0; n < 8; n++)
                {
                    Vector2Int nCoord = coord + NeighborOffsets[n];
                    float nGround;
                    float nVol = 0f;
                    if (_cells.TryGetValue(nCoord, out FluidCell nCell))
                    {
                        nGround = nCell.FloorY;
                        nVol = nCell.Volume;
                    }
                    else
                    {
                        Vector2 nwp = GridToWorldXZ(nCoord);
                        nGround = SampleGroundHeight(nwp.x, nwp.y);
                    }

                    _neighborGrounds[n] = nGround;
                    float diff = selfHead - (nGround + nVol);
                    if (diff > minSlope)
                    {
                        float weighted = diff * NeighborWeights[n];
                        _neighborHeadDiffs[n] = weighted;
                        totalPositiveDiff += weighted;
                        lowerCount++;
                    }
                    else
                    {
                        _neighborHeadDiffs[n] = 0f;
                    }
                }

                Vector2 tickVel = Vector2.zero;
                if (lowerCount > 0 && totalPositiveDiff > 0.001f)
                {
                    // Limita escoamento máximo por tick para manter estabilidade absoluta e fluidez orgânica
                    float maxOutflow = cell.Volume * Mathf.Clamp(flowRate * (dt / SimTickInterval), 0.12f, 0.78f);
                    float desiredOutflow = Mathf.Min(maxOutflow, totalPositiveDiff * 0.42f);
                    float actualRemoved = 0f;

                    for (int n = 0; n < 8; n++)
                    {
                        if (_neighborHeadDiffs[n] <= 0f) continue;
                        float share = desiredOutflow * (_neighborHeadDiffs[n] / totalPositiveDiff);
                        if (share < 0.008f) continue;

                        Vector2Int off = NeighborOffsets[n];
                        Vector2 dirXZ = new Vector2(off.x, off.y).normalized;
                        float drop = cell.FloorY - _neighborGrounds[n];

                        _pendingFluxes.Add(new FluidFlux
                        {
                            ToCoord = coord + off,
                            Type = cell.Type,
                            Volume = share,
                            RemainingLife = cell.RemainingLife,
                            MaxLife = cell.MaxLife,
                            SourceSurfaceY = cell.FloorY,
                            Dir = dirXZ * (1f + Mathf.Clamp(drop * 0.65f, 0f, 3.5f)),
                            Owner = cell.Owner,
                            OwnerRef = cell.OwnerRef,
                            IsOwnerAuthority = cell.IsOwnerAuthority
                        });

                        actualRemoved += share;
                        tickVel += dirXZ * (share * (4.5f + Mathf.Clamp(drop * 2.2f, 0f, 8f)));

                        // Respingo de cascata quando o líquido despenca numa borda/cratera íngreme!
                        if (drop > 1.25f && allowFxThisTick && fxBudget > 0)
                        {
                            Vector2 nwp = GridToWorldXZ(coord + off);
                            SpawnFluidFxPuff(new Vector3(nwp.x, _neighborGrounds[n] + 0.25f, nwp.y), cell.Type, isWaterfallSplash: true);
                            fxBudget--;
                        }
                    }

                    cell.Volume = Mathf.Max(0f, cell.Volume - actualRemoved);
                }

                cell.FlowVel = Vector2.Lerp(cell.FlowVel, tickVel, 0.48f);
                if (cell.FlowVel.sqrMagnitude > 36f) cell.FlowVel = cell.FlowVel.normalized * 6f;
            }

            // Aplica fluxos pendentes (e executa reação química Lava + Água -> Obsidiana + Vapor!)
            for (int i = 0; i < _pendingFluxes.Count; i++)
            {
                FluidFlux f = _pendingFluxes[i];
                AddOrMergeCell(f.ToCoord, f.Type, f.Volume, f.SourceSurfaceY, f.Dir, f.RemainingLife, f.MaxLife, f.Owner, f.OwnerRef, f.IsOwnerAuthority);
            }

            for (int i = 0; i < _toRemove.Count; i++)
                _cells.Remove(_toRemove[i]);

            // Se ultrapassar MaxActiveCells, acelera evaporação das células mais finas nas pontas
            if (_cells.Count > MaxActiveCells)
                TrimThinOldestCells(_cells.Count - MaxActiveCells);

            // Reconstrói chunks corroídos UMA única vez por tick (amortizado no VoxelWorldManager -> 60+ FPS!)
            if (corrodedAnyTerrain && vwm != null)
                vwm.FlushCorrosionRebuilds();
        }

        private void AddOrMergeCell(
            Vector2Int coord, MagicFluidType type, float addVol, float incomingY, Vector2 flowDir,
            float remLife, float maxLife, CombatantIdentity owner, PlayerRef ownerRef, bool isAuth)
        {
            if (_cells.TryGetValue(coord, out FluidCell existing))
            {
                // Reação Química Real: ÁGUA + LAVA -> Solidifica em Obsidiana + Nuvem de Vapor!
                bool isWaterLike = type == MagicFluidType.Water || type == MagicFluidType.AbyssalWater;
                bool existingWaterLike = existing.Type == MagicFluidType.Water || existing.Type == MagicFluidType.AbyssalWater;
                if ((isWaterLike && existing.Type == MagicFluidType.Lava) || (type == MagicFluidType.Lava && existingWaterLike))
                {
                    Vector2 wp = GridToWorldXZ(coord);
                    Vector3 reactPos = new Vector3(wp.x, existing.FloorY + 0.35f, wp.y);
                    SpawnSteamBurst(reactPos);
                    VoxelSurfaceStateManager.Instance?.SetCellState(reactPos, SurfaceState.Obsidian, 18f, ownerRef);
                    existing.Volume = Mathf.Max(0f, existing.Volume - addVol * 1.4f);
                    if (existing.Volume <= 0.08f) existing.RemainingLife = 0.05f;
                    return;
                }

                // Se já está congelado, água que chega por cima congela parcialmente
                if (existing.Type == MagicFluidType.FrozenIce && isWaterLike)
                {
                    existing.Volume = Mathf.Min(2.4f, existing.Volume + addVol * 0.6f);
                    existing.RemainingLife = Mathf.Max(existing.RemainingLife, remLife * 0.85f);
                    return;
                }

                float totalV = existing.Volume + addVol;
                // Tipo dominante se o novo volume for substancial (ex: ácido misturando em água contamina a poça!)
                if (type != existing.Type && (type == MagicFluidType.Acid || type == MagicFluidType.Lava || addVol > existing.Volume * 0.65f))
                    existing.Type = type;

                existing.Volume = Mathf.Min(3.2f, totalV);
                existing.RemainingLife = Mathf.Max(existing.RemainingLife, remLife);
                existing.MaxLife = Mathf.Max(existing.MaxLife, maxLife);
                existing.FlowVel = Vector2.Lerp(existing.FlowVel, flowDir, 0.35f);
                if (owner != null) { existing.Owner = owner; existing.OwnerRef = ownerRef; existing.IsOwnerAuthority = isAuth; }
                return;
            }

            if (_cells.Count >= MaxActiveCells + 64) return;

            Vector2 newWp = GridToWorldXZ(coord);
            float groundY = SampleGroundHeight(newWp.x, newWp.y);
            // Se chegou caindo de um ponto mais alto (>0.6m acima do chão), começa caindo em cascata!
            float startFloorY = incomingY > groundY + 0.65f ? Mathf.Min(incomingY, groundY + 4.5f) : groundY;

            _cells[coord] = new FluidCell
            {
                Coord = coord,
                Type = type,
                Volume = Mathf.Min(3.2f, addVol),
                TerrainY = groundY,
                FloorY = startFloorY,
                FallVelY = startFloorY > groundY + 0.1f ? 3.5f : 0f,
                FlowVel = flowDir,
                RemainingLife = remLife,
                MaxLife = maxLife,
                CorrosionCooldown = 0.08f,
                SurfaceSyncCooldown = 0f,
                Owner = owner,
                OwnerRef = ownerRef,
                IsOwnerAuthority = isAuth
            };
        }

        // ==================== REAÇÕES ELEMENTAIS EM RIOS / POÇAS ATIVAS ====================

        private void ReactElementWithFluidsInternal(
            Vector3 pos, float radius, MagicElement element, ElementalFusion fusion, TripleCataclysm cataclysm,
            Vector3 windDir, CombatantIdentity owner, PlayerRef ownerRef)
        {
            if (_cells.Count == 0) return;

            bool isFreeze = fusion == ElementalFusion.Glacies || cataclysm == TripleCataclysm.Aurora
                || cataclysm == TripleCataclysm.Avalanche || cataclysm == TripleCataclysm.Noxgelu || cataclysm == TripleCataclysm.Maelstrom;
            bool isElectric = fusion == ElementalFusion.Fulgur || cataclysm == TripleCataclysm.Aetherstorm
                || cataclysm == TripleCataclysm.Sirocco || cataclysm == TripleCataclysm.Noxfulgur;
            bool isFire = element == MagicElement.Ignis && !isFreeze;
            bool isWind = element == MagicElement.Ventus || fusion == ElementalFusion.Vortex;
            bool isGravity = element == MagicElement.Gravis || fusion == ElementalFusion.Nihil || cataclysm == TripleCataclysm.Singularis;

            if (!isFreeze && !isElectric && !isFire && !isWind && !isGravity) return;

            float rSq = radius * radius;

            // 1) GLACIES: Congela o rio conectado inteiro (BFS até 65 células!)
            if (isFreeze)
            {
                Queue<Vector2Int> q = new Queue<Vector2Int>();
                HashSet<Vector2Int> visited = new HashSet<Vector2Int>();
                foreach (var kv in _cells)
                {
                    if (kv.Value.Type == MagicFluidType.FrozenIce || kv.Value.Type == MagicFluidType.Lava) continue;
                    Vector2 wp = GridToWorldXZ(kv.Key);
                    float dx = wp.x - pos.x, dz = wp.y - pos.z;
                    if (dx * dx + dz * dz <= rSq && visited.Add(kv.Key)) q.Enqueue(kv.Key);
                }

                int frozenCount = 0;
                while (q.Count > 0 && frozenCount < 65)
                {
                    Vector2Int cur = q.Dequeue();
                    if (!_cells.TryGetValue(cur, out FluidCell c)) continue;
                    c.Type = MagicFluidType.FrozenIce;
                    c.RemainingLife = DefaultFluidLifetime;
                    c.FlowVel = Vector2.zero;
                    frozenCount++;

                    for (int n = 0; n < 4; n++)
                    {
                        Vector2Int nb = cur + NeighborOffsets[n];
                        if (visited.Add(nb) && _cells.TryGetValue(nb, out FluidCell nc) && nc.Type != MagicFluidType.FrozenIce && nc.Type != MagicFluidType.Lava)
                            q.Enqueue(nb);
                    }
                }
                if (frozenCount > 0) _meshDirty = true;
                return;
            }

            // 2) FULGUR: Conduz corrente elétrica ao longo de TODO o rio de água conectado (BFS até 70 células!)
            if (isElectric)
            {
                Queue<Vector2Int> q = new Queue<Vector2Int>();
                HashSet<Vector2Int> visited = new HashSet<Vector2Int>();
                foreach (var kv in _cells)
                {
                    if (kv.Value.Type != MagicFluidType.Water && kv.Value.Type != MagicFluidType.AbyssalWater) continue;
                    Vector2 wp = GridToWorldXZ(kv.Key);
                    float dx = wp.x - pos.x, dz = wp.y - pos.z;
                    if (dx * dx + dz * dz <= rSq && visited.Add(kv.Key)) q.Enqueue(kv.Key);
                }

                int shockedCount = 0;
                bool isAuth = CheckIsOwnerAuthority(owner);
                HashSet<int> hitPlayers = new HashSet<int>();

                while (q.Count > 0 && shockedCount < 70)
                {
                    Vector2Int cur = q.Dequeue();
                    if (!_cells.TryGetValue(cur, out FluidCell c)) continue;
                    shockedCount++;
                    Vector2 wp = GridToWorldXZ(cur);
                    Vector3 cellPos = new Vector3(wp.x, c.FloorY + 0.35f, wp.y);

                    if (shockedCount % 5 == 1)
                        AnimeImpactFX.SpawnFlightMachRing(cellPos, Vector3.up, new Color(1.5f, 1.8f, 2.8f), 1.0f);

                    if (isAuth)
                    {
                        for (int p = 0; p < NetworkMagePlayer.AllPlayers.Count; p++)
                        {
                            NetworkMagePlayer pl = NetworkMagePlayer.AllPlayers[p];
                            if (pl == null) continue;
                            CombatantIdentity cid = pl.GetComponent<CombatantIdentity>();
                            if (cid == null || cid == owner || !hitPlayers.Add(cid.gameObject.GetHashCode())) continue;
                            if ((pl.transform.position - cellPos).sqrMagnitude <= 4.5f)
                            {
                                DealFluidDamage(cid, 22f, cellPos, owner, ownerRef, "FulgurRiverShock");
                                pl.RequestApplyStun(1.35f);
                            }
                        }
                    }

                    for (int n = 0; n < 4; n++)
                    {
                        Vector2Int nb = cur + NeighborOffsets[n];
                        if (visited.Add(nb) && _cells.TryGetValue(nb, out FluidCell nc) &&
                            (nc.Type == MagicFluidType.Water || nc.Type == MagicFluidType.AbyssalWater))
                            q.Enqueue(nb);
                    }
                }
                return;
            }

            // 3) IGNIS derrete FrozenIce de volta em água corrente | VENTUS empurra ondas | GRAVIS suga líquido!
            Vector2 wDirXZ = new Vector2(windDir.x, windDir.z);
            if (wDirXZ.sqrMagnitude < 0.01f) wDirXZ = Vector2.up;
            else wDirXZ.Normalize();

            foreach (var kv in _cells)
            {
                Vector2 wp = GridToWorldXZ(kv.Key);
                Vector2 delta = wp - new Vector2(pos.x, pos.z);
                if (delta.sqrMagnitude > rSq) continue;
                FluidCell c = kv.Value;

                if (isFire && c.Type == MagicFluidType.FrozenIce)
                {
                    c.Type = MagicFluidType.Water;
                    c.RemainingLife = DefaultFluidLifetime;
                    _meshDirty = true;
                }
                else if (isWind && c.Type != MagicFluidType.FrozenIce)
                {
                    c.FlowVel += wDirXZ * 4.5f;
                }
                else if (isGravity && c.Type != MagicFluidType.FrozenIce)
                {
                    if (delta.sqrMagnitude > 0.25f)
                        c.FlowVel += (-delta.normalized) * 5.2f;
                }
            }
        }

        // ==================== FÍSICA E DANO EM JOGADORES DENTRO DO LÍQUIDO ====================

        private void EvaluatePlayerFluidContacts(float interval)
        {
            if (_cells.Count == 0) return;

            for (int i = 0; i < NetworkMagePlayer.AllPlayers.Count; i++)
            {
                NetworkMagePlayer player = NetworkMagePlayer.AllPlayers[i];
                if (player == null || !player.gameObject.activeInHierarchy) continue;

                Vector3 pPos = player.transform.position;
                Vector2Int coord = WorldToGrid(pPos.x, pPos.z);
                if (!_cells.TryGetValue(coord, out FluidCell cell) || cell.Volume <= 0.04f) continue;

                float topY = cell.FloorY + Mathf.Clamp(cell.Volume * 0.55f + 0.35f, 0.35f, 1.6f);
                if (pPos.y > topY + 0.55f || pPos.y < cell.FloorY - 1.5f) continue;

                CombatantIdentity cid = player.GetComponent<CombatantIdentity>();
                NetworkCombatant nc = player.GetComponent<NetworkCombatant>();

                // Empurrão real da correnteza ladeira abaixo!
                if (cell.Type != MagicFluidType.FrozenIce && cell.FlowVel.sqrMagnitude > 0.05f)
                {
                    Vector3 currentPush = new Vector3(cell.FlowVel.x, 0f, cell.FlowVel.y) * 2.8f;
                    player.RequestApplyExternalPull(currentPush);
                }

                switch (cell.Type)
                {
                    case MagicFluidType.Acid:
                        player.RequestApplyControlDebuff(0.68f, 0.72f, 0.5f);
                        player.RequestForceGroundFlight(14f);
                        if (cell.IsOwnerAuthority && cid != null && cid != cell.Owner)
                            DealFluidDamage(cid, 16f * interval, pPos + Vector3.up * 0.5f, cell.Owner, cell.OwnerRef, "AcidFlow");
                        break;

                    case MagicFluidType.Lava:
                        if (nc != null && cid != cell.Owner)
                            nc.RequestApplyBurn(10f, 2.5f, cell.OwnerRef, "LavaFlow");
                        if (cell.IsOwnerAuthority && cid != null && cid != cell.Owner)
                            DealFluidDamage(cid, 18f * interval, pPos + Vector3.up * 0.5f, cell.Owner, cell.OwnerRef, "LavaFlow");
                        break;

                    case MagicFluidType.Mud:
                        player.RequestApplyControlDebuff(0.50f, 0.55f, 0.55f);
                        player.RequestForceGroundFlight(16f);
                        break;

                    case MagicFluidType.AbyssalWater:
                        if (nc != null) nc.RequestApplyWet(4.0f);
                        player.RequestForceGroundFlight(12f);
                        if (cell.IsOwnerAuthority && cid != null && cid != cell.Owner)
                            DealFluidDamage(cid, 8f * interval, pPos + Vector3.up * 0.5f, cell.Owner, cell.OwnerRef, "AbyssalFlow");
                        break;

                    case MagicFluidType.Water:
                        if (nc != null) nc.RequestApplyWet(4.0f);
                        break;
                }
            }
        }

        // ==================== MALHA 3D CONTÍNUA + CASCATAS POR TIPO DE LÍQUIDO ====================

        private void RebuildAllTypeMeshes()
        {
            for (int t = 0; t < 6; t++)
            {
                _cellsByType[t].Clear();
                _typeHasGeometry[t] = false;
            }

            foreach (FluidCell c in _cells.Values)
            {
                if (c.Volume > 0.025f)
                    _cellsByType[(int)c.Type].Add(c);
            }

            for (int t = 0; t < 6; t++)
            {
                List<FluidCell> list = _cellsByType[t];
                if (list.Count == 0) continue;

                BuildContinuousFluidMesh((MagicFluidType)t, list, _typeMeshes[t]);
                _typeHasGeometry[t] = _verts.Count > 0 && _tris.Count > 0;
            }
        }

        private void BuildContinuousFluidMesh(MagicFluidType type, List<FluidCell> cells, Mesh targetMesh)
        {
            _cornerIndexMap.Clear();
            _verts.Clear();
            _uvFlow.Clear();
            _uvDepthFall.Clear();
            _tris.Clear();

            for (int i = 0; i < cells.Count; i++)
            {
                FluidCell c = cells[i];
                int gx = c.Coord.x;
                int gz = c.Coord.y;

                int i00 = GetOrCreateCornerVertex(type, gx, gz);
                int i10 = GetOrCreateCornerVertex(type, gx + 1, gz);
                int i01 = GetOrCreateCornerVertex(type, gx, gz + 1);
                int i11 = GetOrCreateCornerVertex(type, gx + 1, gz + 1);

                // Se houver queda brusca (cascata / borda de cratera), marca os vértices desse quad com fator cascata!
                float y00 = _verts[i00].y, y10 = _verts[i10].y, y01 = _verts[i01].y, y11 = _verts[i11].y;
                float minY = Mathf.Min(Mathf.Min(y00, y10), Mathf.Min(y01, y11));
                float maxY = Mathf.Max(Mathf.Max(y00, y10), Mathf.Max(y01, y11));
                if (maxY - minY > 0.65f || c.FloorY > c.TerrainY + 0.18f)
                {
                    float fallVal = Mathf.Clamp01((maxY - minY - 0.35f) * 0.9f + (c.FloorY > c.TerrainY + 0.18f ? 0.65f : 0f));
                    MarkCornerWaterfall(i00, fallVal);
                    MarkCornerWaterfall(i10, fallVal);
                    MarkCornerWaterfall(i01, fallVal);
                    MarkCornerWaterfall(i11, fallVal);
                }

                _tris.Add(i00); _tris.Add(i01); _tris.Add(i10);
                _tris.Add(i10); _tris.Add(i01); _tris.Add(i11);
            }

            targetMesh.Clear();
            targetMesh.SetVertices(_verts);
            targetMesh.SetUVs(0, _uvFlow);
            targetMesh.SetUVs(1, _uvDepthFall);
            targetMesh.SetTriangles(_tris, 0, true);
            targetMesh.RecalculateNormals();
            targetMesh.RecalculateBounds();
        }

        private int GetOrCreateCornerVertex(MagicFluidType type, int vx, int vz)
        {
            Vector2Int key = new Vector2Int(vx, vz);
            if (_cornerIndexMap.TryGetValue(key, out int existing))
                return existing;

            float wx = vx * CellSize;
            float wz = vz * CellSize;
            float cornerTerrainY = SampleGroundHeight(wx, wz);

            // Amostra até 4 células vizinhas tocando este vértice (canto compartilhado -> superfície 100% contínua!)
            int sameTypeCount = 0;
            float sumFloorY = 0f;
            float sumVol = 0f;
            Vector2 sumFlow = Vector2.zero;

            for (int ox = -1; ox <= 0; ox++)
            {
                for (int oz = -1; oz <= 0; oz++)
                {
                    if (_cells.TryGetValue(new Vector2Int(vx + ox, vz + oz), out FluidCell nb) && nb.Type == type && nb.Volume > 0.025f)
                    {
                        sameTypeCount++;
                        sumFloorY += nb.FloorY;
                        sumVol += nb.Volume;
                        sumFlow += nb.FlowVel;
                    }
                }
            }

            float avgVol = sameTypeCount > 0 ? (sumVol / sameTypeCount) : 0f;
            float avgFloor = sameTypeCount > 0 ? (sumFloorY / sameTypeCount) : cornerTerrainY;
            Vector2 avgFlow = sameTypeCount > 0 ? (sumFlow / sameTypeCount) : Vector2.zero;

            // Margem externa (borda do rio/poça): afina e cola no relevo real do terreno sem borda dura flutuante!
            bool isOuterShore = sameTypeCount <= 1;
            float visualY;
            float depth01;
            if (isOuterShore)
            {
                // Usa sempre a altura real do terreno no canto da margem + fina película molhada (0.04m)
                visualY = Mathf.Lerp(cornerTerrainY + 0.04f, Mathf.Max(cornerTerrainY, avgFloor) + 0.08f, 0.35f);
                depth01 = Mathf.Clamp01(avgVol * 0.25f);
            }
            else
            {
                float thickness = Mathf.Clamp(avgVol * 0.50f + 0.08f, 0.08f, 1.35f);
                // Mantém colado no solo quando não está em queda livre
                float baseFloor = Mathf.Max(cornerTerrainY, avgFloor);
                visualY = baseFloor + thickness;
                depth01 = Mathf.Clamp01(avgVol / 0.75f);
            }

            int idx = _verts.Count;
            _verts.Add(new Vector3(wx, visualY, wz));
            _uvFlow.Add(avgFlow);
            _uvDepthFall.Add(new Vector2(depth01, 0f));
            _cornerIndexMap[key] = idx;
            return idx;
        }

        private void MarkCornerWaterfall(int idx, float val)
        {
            Vector2 cur = _uvDepthFall[idx];
            if (val > cur.y)
                _uvDepthFall[idx] = new Vector2(Mathf.Max(cur.x, 0.45f), val);
        }

        private void RenderAllTypeMeshes()
        {
            Material mat = GetSharedFluidMaterial();
            if (mat == null) return;

            for (int t = 0; t < 6; t++)
            {
                if (!_typeHasGeometry[t]) continue;
                Graphics.DrawMesh(
                    _typeMeshes[t], Matrix4x4.identity, mat, 0, null, 0,
                    _typeMpbs[t], ShadowCastingMode.Off, receiveShadows: false);
            }
        }

        // ==================== HELPERS ====================

        private static Material GetSharedFluidMaterial()
        {
            if (_sharedFluidMaterial == null)
            {
                Shader sh = Shader.Find("Custom/MagicWorld/DynamicFlowingFluid")
                    ?? Shader.Find("Universal Render Pipeline/Unlit");
                _sharedFluidMaterial = new Material(sh) { name = "MAT_MagicDynamicFluid_Shared" };
            }
            return _sharedFluidMaterial;
        }

        private static MaterialPropertyBlock BuildMpbForType(MagicFluidType type)
        {
            MaterialPropertyBlock mpb = new MaterialPropertyBlock();
            switch (type)
            {
                case MagicFluidType.Acid:
                    mpb.SetColor(ShallowColorId, new Color(0.24f, 0.88f, 0.14f, 0.80f));
                    mpb.SetColor(DeepColorId, new Color(0.08f, 0.48f, 0.06f, 0.95f));
                    mpb.SetColor(FoamColorId, new Color(0.85f, 1.95f, 0.25f, 1.0f));
                    mpb.SetFloat(WaveScaleId, 1.9f);
                    mpb.SetFloat(FlowMultiplierId, 1.45f);
                    mpb.SetFloat(GlossinessId, 0.82f);
                    mpb.SetFloat(EmissionStrengthId, 0.65f);
                    mpb.SetFloat(BubbleIntensityId, 0.95f);
                    mpb.SetFloat(OpacityId, 0.94f);
                    break;

                case MagicFluidType.Lava:
                    mpb.SetColor(ShallowColorId, new Color(0.85f, 0.20f, 0.03f, 0.92f));
                    mpb.SetColor(DeepColorId, new Color(0.18f, 0.04f, 0.02f, 0.98f));
                    mpb.SetColor(FoamColorId, new Color(2.45f, 0.82f, 0.10f, 1.0f));
                    mpb.SetFloat(WaveScaleId, 1.4f);
                    mpb.SetFloat(FlowMultiplierId, 0.65f);
                    mpb.SetFloat(GlossinessId, 0.35f);
                    mpb.SetFloat(EmissionStrengthId, 1.35f);
                    mpb.SetFloat(BubbleIntensityId, 1.25f);
                    mpb.SetFloat(OpacityId, 0.98f);
                    break;

                case MagicFluidType.Mud:
                    mpb.SetColor(ShallowColorId, new Color(0.38f, 0.26f, 0.14f, 0.86f));
                    mpb.SetColor(DeepColorId, new Color(0.18f, 0.12f, 0.06f, 0.97f));
                    mpb.SetColor(FoamColorId, new Color(0.54f, 0.40f, 0.24f, 1.0f));
                    mpb.SetFloat(WaveScaleId, 1.3f);
                    mpb.SetFloat(FlowMultiplierId, 0.72f);
                    mpb.SetFloat(GlossinessId, 0.58f);
                    mpb.SetFloat(EmissionStrengthId, 0.04f);
                    mpb.SetFloat(BubbleIntensityId, 0.45f);
                    mpb.SetFloat(OpacityId, 0.96f);
                    break;

                case MagicFluidType.AbyssalWater:
                    mpb.SetColor(ShallowColorId, new Color(0.14f, 0.54f, 0.98f, 0.78f));
                    mpb.SetColor(DeepColorId, new Color(0.05f, 0.14f, 0.54f, 0.95f));
                    mpb.SetColor(FoamColorId, new Color(0.58f, 1.15f, 1.85f, 1.0f));
                    mpb.SetFloat(WaveScaleId, 1.75f);
                    mpb.SetFloat(FlowMultiplierId, 1.75f);
                    mpb.SetFloat(GlossinessId, 0.90f);
                    mpb.SetFloat(EmissionStrengthId, 0.48f);
                    mpb.SetFloat(BubbleIntensityId, 0.72f);
                    mpb.SetFloat(OpacityId, 0.92f);
                    break;

                case MagicFluidType.FrozenIce:
                    mpb.SetColor(ShallowColorId, new Color(0.62f, 0.92f, 1.00f, 0.84f));
                    mpb.SetColor(DeepColorId, new Color(0.32f, 0.74f, 0.96f, 0.94f));
                    mpb.SetColor(FoamColorId, new Color(1.15f, 1.38f, 1.50f, 1.0f));
                    mpb.SetFloat(WaveScaleId, 2.2f);
                    mpb.SetFloat(FlowMultiplierId, 0.08f);
                    mpb.SetFloat(GlossinessId, 0.96f);
                    mpb.SetFloat(EmissionStrengthId, 0.30f);
                    mpb.SetFloat(BubbleIntensityId, 0.60f);
                    mpb.SetFloat(OpacityId, 0.90f);
                    break;

                default: // Water
                    mpb.SetColor(ShallowColorId, new Color(0.18f, 0.74f, 0.98f, 0.72f));
                    mpb.SetColor(DeepColorId, new Color(0.05f, 0.36f, 0.74f, 0.92f));
                    mpb.SetColor(FoamColorId, new Color(1.05f, 1.28f, 1.42f, 1.0f));
                    mpb.SetFloat(WaveScaleId, 1.65f);
                    mpb.SetFloat(FlowMultiplierId, 1.55f);
                    mpb.SetFloat(GlossinessId, 0.88f);
                    mpb.SetFloat(EmissionStrengthId, 0.16f);
                    mpb.SetFloat(BubbleIntensityId, 0.65f);
                    mpb.SetFloat(OpacityId, 0.88f);
                    break;
            }
            return mpb;
        }

        private static void GetFlowParams(MagicFluidType type, out float flowRate, out float minSlope)
        {
            switch (type)
            {
                case MagicFluidType.Water:        flowRate = 0.68f; minSlope = 0.015f; break;
                case MagicFluidType.AbyssalWater: flowRate = 0.72f; minSlope = 0.012f; break;
                case MagicFluidType.Acid:         flowRate = 0.56f; minSlope = 0.018f; break;
                case MagicFluidType.Mud:          flowRate = 0.30f; minSlope = 0.042f; break;
                case MagicFluidType.Lava:         flowRate = 0.24f; minSlope = 0.050f; break;
                default:                          flowRate = 0.0f;  minSlope = 99f;    break;
            }
        }

        private static SurfaceState MapFluidToSurfaceState(MagicFluidType type)
        {
            switch (type)
            {
                case MagicFluidType.Water:
                case MagicFluidType.AbyssalWater: return SurfaceState.Wet;
                case MagicFluidType.Lava:         return SurfaceState.Molten;
                case MagicFluidType.Mud:
                case MagicFluidType.Acid:         return SurfaceState.Muddy;
                case MagicFluidType.FrozenIce:    return SurfaceState.Frozen;
                default:                          return SurfaceState.Normal;
            }
        }

        private static float SampleGroundHeight(float wx, float wz)
        {
            if (VoxelWorldManager.Instance != null)
                return VoxelWorldManager.Instance.GetSurfaceHeightBilinear(wx, wz);

            if (Physics.Raycast(new Vector3(wx, 60f, wz), Vector3.down, out RaycastHit hit, 140f, ~0, QueryTriggerInteraction.Ignore))
                return hit.point.y;
            return 0f;
        }

        private static Vector2Int WorldToGrid(float wx, float wz)
        {
            return new Vector2Int(Mathf.FloorToInt(wx / CellSize), Mathf.FloorToInt(wz / CellSize));
        }

        private static Vector2 GridToWorldXZ(Vector2Int c)
        {
            return new Vector2((c.x + 0.5f) * CellSize, (c.y + 0.5f) * CellSize);
        }

        private void TrimThinOldestCells(int excess)
        {
            // Remove apenas as pontas mais finas/expirando para manter 60+ FPS constantes
            for (int step = 0; step < excess; step++)
            {
                Vector2Int worstKey = default;
                float worstScore = float.MaxValue;
                bool found = false;
                foreach (var kv in _cells)
                {
                    float score = kv.Value.Volume * 4f + kv.Value.RemainingLife;
                    if (score < worstScore)
                    {
                        worstScore = score;
                        worstKey = kv.Key;
                        found = true;
                    }
                }
                if (!found) break;
                _cells.Remove(worstKey);
            }
        }

        private static void SpawnFluidFxPuff(Vector3 pos, MagicFluidType type, bool isWaterfallSplash)
        {
            Color col;
            switch (type)
            {
                case MagicFluidType.Acid:         col = new Color(0.36f, 0.96f, 0.18f, 0.72f); break;
                case MagicFluidType.Lava:         col = new Color(1.00f, 0.42f, 0.08f, 0.80f); break;
                case MagicFluidType.Mud:          col = new Color(0.42f, 0.28f, 0.14f, 0.65f); break;
                case MagicFluidType.AbyssalWater: col = new Color(0.24f, 0.64f, 1.00f, 0.72f); break;
                default:                          col = new Color(0.68f, 0.94f, 1.00f, 0.68f); break;
            }
            ArcaneCombatUtils.SpawnBurst(pos, isWaterfallSplash ? 1.55f : 1.15f, col, null);
        }

        private static void SpawnSteamBurst(Vector3 pos)
        {
            ArcaneCombatUtils.SpawnBurst(pos, 2.4f, new Color(0.88f, 0.94f, 1.00f, 0.68f), null);
        }

        private static void DealFluidDamage(CombatantIdentity target, float dmg, Vector3 hitPt, CombatantIdentity owner, PlayerRef ownerRef, string source)
        {
            if (target == null || dmg <= 0f) return;
            NetworkCombatant nc = target.GetComponent<NetworkCombatant>();
            if (nc != null && nc.Object != null && nc.Object.IsValid && !nc.HasStateAuthority)
            {
                nc.RPC_TakeDamage(dmg, ownerRef, hitPt);
            }
            else
            {
                HealthComponent hp = target.GetComponent<HealthComponent>();
                if (hp != null && !hp.IsDead)
                {
                    hp.TakeDamage(new DamageContext(
                        owner != null ? owner.PlayerId : source,
                        owner != null ? owner.TeamId : TeamId.None,
                        dmg, hitPt, source));
                }
            }
        }

        private static bool CheckIsOwnerAuthority(CombatantIdentity owner)
        {
            if (!NetworkAuthorityContext.IsOnline) return true;
            if (owner == null) return NetworkAuthorityContext.IsAuthoritative;
            NetworkObject no = owner.GetComponent<NetworkObject>();
            if (no == null || !no.IsValid) return NetworkAuthorityContext.IsAuthoritative;
            return no.HasStateAuthority;
        }
    }
}
