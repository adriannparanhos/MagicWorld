using System;
using System.Collections;
using System.Collections.Generic;
using MagicWorld.ArcaneLanguage;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Lobby;
using MagicWorld.Match;
using MagicWorld.Networking;
using UnityEngine;

namespace MagicWorld.VoxelWorld
{
    /// <summary>
    /// Gerenciador do mundo Voxel destrutível (6x6 chunks = 96x96 blocos, 16x32x16 por chunk).
    /// Gera vales centrais de combate 3v3, montanhas, árvores em blocos e ruínas de pedra via Perlin Noise,
    /// posiciona Player/Dummy/Spawns na superfície e fornece API de destruição/explosão com estilhaços físicos.
    /// </summary>
    public sealed class VoxelWorldManager : MonoBehaviour
    {
        public static VoxelWorldManager Instance { get; private set; }

        public const int FIXED_WORLD_SEED = 42069;

        [Header("World Generation")]
        [SerializeField] private int chunksX = 16;
        [SerializeField] private int chunksZ = 16;
        [SerializeField] private float blockSize = 1.0f;
        [SerializeField] private int worldSeed = FIXED_WORLD_SEED;
        [SerializeField] private int initialChunkRadius = 3;
        [SerializeField] private int chunksBuiltPerFrame = 6;
        [SerializeField] private Material voxelMaterial;
        [SerializeField] private Material waterMaterial;

        [Header("Destruction & Debris")]
        [SerializeField] private Material debrisMaterial;
        [SerializeField] private int maxActiveDebris = 48;
        [SerializeField] private float debrisLifetime = 2.0f;
        [SerializeField] private bool bedrockDestructible = false;

        private const int MaxChunksRebuiltPerFrame = 2;

        private readonly Dictionary<Vector2Int, VoxelChunk> _chunks = new Dictionary<Vector2Int, VoxelChunk>();
        private readonly Dictionary<Color32, Material> _debrisMatCache = new Dictionary<Color32, Material>();
        private readonly HashSet<VoxelChunk> _dirtyChunks = new HashSet<VoxelChunk>();
        private readonly Queue<VoxelChunk> _rebuildQueue = new Queue<VoxelChunk>();
        private readonly HashSet<VoxelChunk> _queuedChunks = new HashSet<VoxelChunk>();
        private int _activeDebrisCount;
        private int _halfChunksX;
        private int _halfChunksZ;

        private const int LakeCenterBlockX = -24;
        private const int LakeCenterBlockZ = -12;
        private const float LakeRadiusBlocks = 11.5f;
        private const float LakeProtectedMargin = 5.5f;
        private const int LakeWaterLevelBlocks = 7;

        public float BlockSize => blockSize;
        public int ChunkCount => _chunks.Count;
        public float WorldHalfExtent => Mathf.Min(chunksX, chunksZ) * 0.5f * VoxelChunk.SizeX * blockSize;
        public Vector3 LakeCenterWorld { get; private set; }
        public float LakeRadiusWorld => LakeRadiusBlocks * blockSize;
        public float LakeProtectedRadiusWorld => (LakeRadiusBlocks + LakeProtectedMargin) * blockSize;
        public float LakeWaterLevelY { get; private set; } = LakeWaterLevelBlocks;
        public bool IsWorldReady { get; private set; }
        public int CurrentWorldSeed => worldSeed;

        public event Action OnWorldGenerated;
        public event Action OnAllChunksReady;
        public event Action<Vector3> OnTerrainChunkRebuilt;
        public event Action<Vector3, int> OnBlocksExploded;
        public event Action<Vector3> OnManaCrystalBroken;
        public event Action<Vector3> OnMagmaVolatileDetonated;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void Start()
        {
            // Seed fixa determinística (FIXED_WORLD_SEED = 42069) garante terreno e MeshColliders 100% idênticos em todos os jogadores desde o frame 0!
            worldSeed = FIXED_WORLD_SEED;
            StylizedAtmosphereSetup.EnsureApplied();
            GenerateWorld();
            SnapSceneEntitiesToSurface();
            MagicWorld.World.StylizedNatureGenerator.EnsureInstance();
        }

        public void GenerateWorldWithSeed(int seed)
        {
            // Sempre usa FIXED_WORLD_SEED para consistência absoluta em GameMode.Shared
            int targetSeed = FIXED_WORLD_SEED;
            if (IsWorldReady && worldSeed == targetSeed) return;
            worldSeed = targetSeed;
            GenerateWorld();
            SnapSceneEntitiesToSurface();

            for (int i = 0; i < NetworkMagePlayer.AllPlayers.Count; i++)
            {
                NetworkMagePlayer p = NetworkMagePlayer.AllPlayers[i];
                if (p != null) EnsureChunkColliderReadyAt(p.transform.position.x, p.transform.position.z);
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public bool IsInsideLakeProtectedZone(float worldX, float worldZ, float extraMargin = 0f)
        {
            float dx = worldX - LakeCenterWorld.x;
            float dz = worldZ - LakeCenterWorld.z;
            float r = LakeProtectedRadiusWorld + extraMargin;
            return dx * dx + dz * dz <= r * r;
        }

        public void GenerateWorld()
        {
            StopAllCoroutines();
            ClearExistingChunks();
            IsWorldReady = false;

            Material pbrTerrainMat = Resources.Load<Material>("Environment/MAT_StylizedVoxelTerrain_PBR");
            if (pbrTerrainMat != null)
            {
                voxelMaterial = pbrTerrainMat;
            }
            else
            {
                Shader stylizedTerrainSh = Shader.Find("Custom/Environment/StylizedVoxelTerrain");
                Shader triplanarSh = stylizedTerrainSh ?? Shader.Find("MagicWorld/StylizedTerrainTriplanar");
                if (voxelMaterial == null)
                {
                    Shader sh = triplanarSh ?? Shader.Find("MagicWorld/VoxelAnimeToon") ?? Shader.Find("Universal Render Pipeline/Lit");
                    voxelMaterial = new Material(sh);
                }
                else if (triplanarSh != null && voxelMaterial.shader != triplanarSh)
                {
                    voxelMaterial = new Material(triplanarSh);
                }
            }

            if (waterMaterial == null)
            {
                Shader wSh = Shader.Find("MagicWorld/VoxelAnimeWater") ?? Shader.Find("Universal Render Pipeline/Unlit");
                waterMaterial = new Material(wSh);
            }

            _halfChunksX = chunksX / 2;
            _halfChunksZ = chunksZ / 2;
            LakeCenterWorld = new Vector3(LakeCenterBlockX * blockSize, LakeWaterLevelBlocks * blockSize, LakeCenterBlockZ * blockSize);
            LakeWaterLevelY = LakeWaterLevelBlocks * blockSize;

            // 1. Criar chunks centrados em (0, 0)
            for (int cx = -_halfChunksX; cx < chunksX - _halfChunksX; cx++)
            {
                for (int cz = -_halfChunksZ; cz < chunksZ - _halfChunksZ; cz++)
                {
                    Vector2Int coord = new Vector2Int(cx, cz);
                    GameObject go = new GameObject($"Chunk_{cx}_{cz}");
                    int terrainLayer = LayerMask.NameToLayer("Terrain");
                    if (terrainLayer >= 0) go.layer = terrainLayer;
                    go.transform.SetParent(transform, false);
                    go.transform.position = new Vector3(cx * VoxelChunk.SizeX * blockSize, 0f, cz * VoxelChunk.SizeZ * blockSize);

                    VoxelChunk chunk = go.AddComponent<VoxelChunk>();
                    chunk.Initialize(this, coord, blockSize, voxelMaterial, waterMaterial);
                    _chunks[coord] = chunk;
                }
            }

            // 2. Preencher terreno amplo (256x256) respeitando a zona protegida do lago!
            float offsetX = (worldSeed % 997) * 1.37f + 120f;
            float offsetZ = (worldSeed % 733) * 2.13f + 340f;

            int minWx = -_halfChunksX * VoxelChunk.SizeX;
            int maxWx = (chunksX - _halfChunksX) * VoxelChunk.SizeX;
            int minWz = -_halfChunksZ * VoxelChunk.SizeZ;
            int maxWz = (chunksZ - _halfChunksZ) * VoxelChunk.SizeZ;

            for (int wx = minWx; wx < maxWx; wx++)
            {
                for (int wz = minWz; wz < maxWz; wz++)
                {
                    float hFloat = ComputeContinuousTerrainHeight(wx, wz, offsetX, offsetZ);
                    int hInt = Mathf.FloorToInt(hFloat);
                    for (int wy = 0; wy < VoxelChunk.SizeY; wy++)
                    {
                        float density;
                        if (wy == 0) density = 1f;
                        else if (wy >= VoxelChunk.SizeY - 1) density = 0f;
                        else
                        {
                            // Campo escalar contínuo: IsoLevel = 0.5 na superfície hFloat
                            float signedDist = hFloat - wy;
                            density = Mathf.Clamp01(0.5f + signedDist * 0.45f);
                        }

                        SetDensityInternal(wx, wy, wz, density);

                        BlockType b;
                        if (density < MarchingCubesMesher.IsoLevel)
                            b = BlockType.Air;
                        else if (wy == 0)
                            b = BlockType.Bedrock;
                        else if (wy >= hInt)
                            b = hInt >= 15 ? BlockType.Stone : (hInt <= 5 ? BlockType.Sand : BlockType.Grass);
                        else if (wy >= hInt - 2)
                            b = hInt >= 15 ? BlockType.Stone : BlockType.Dirt;
                        else if (wy <= 2)
                            b = BlockType.DarkStone;
                        else
                            b = BlockType.Stone;

                        SetBlockOnlyInternal(wx, wy, wz, b);
                    }
                }
            }

            // 3. Escavar lago fundo na zona protegida, depois árvores, pilares e blocos interativos (NADA dentro do lago!)
            CarveDeepLake(offsetX, offsetZ);
            PopulateTreesAndRuins(minWx, maxWx, minWz, maxWz, offsetX, offsetZ);
            PopulateInteractiveBlocks(minWx, maxWx, minWz, maxWz, offsetX, offsetZ);

            // 4. Construção imediata dos chunks centrais (raio 3) para o Player nascer em chão firme sem congelar a Unity!
            List<VoxelChunk> deferredChunks = new List<VoxelChunk>(_chunks.Count);
            foreach (KeyValuePair<Vector2Int, VoxelChunk> kvp in _chunks)
            {
                Vector2Int c = kvp.Key;
                if (Mathf.Abs(c.x) <= initialChunkRadius && Mathf.Abs(c.y) <= initialChunkRadius)
                    kvp.Value.RebuildMesh();
                else
                    deferredChunks.Add(kvp.Value);
            }

            // Ordena os chunks restantes do centro para fora para carregamento progressivo suave
            deferredChunks.Sort((a, b) => a.ChunkCoord.sqrMagnitude.CompareTo(b.ChunkCoord.sqrMagnitude));
            Physics.SyncTransforms();
            IsWorldReady = true;
            OnWorldGenerated?.Invoke();

            if (deferredChunks.Count > 0)
                StartCoroutine(BuildDeferredChunksRoutine(deferredChunks));
            else
                OnAllChunksReady?.Invoke();
        }

        private IEnumerator BuildDeferredChunksRoutine(List<VoxelChunk> chunks)
        {
            int perFrame = Mathf.Max(2, chunksBuiltPerFrame);
            int idx = 0;
            while (idx < chunks.Count)
            {
                int end = Mathf.Min(chunks.Count, idx + perFrame);
                for (int i = idx; i < end; i++)
                {
                    if (chunks[i] != null) chunks[i].RebuildMesh();
                }
                idx = end;
                yield return null;
            }
            Physics.SyncTransforms();
            OnAllChunksReady?.Invoke();
        }

        private void CarveDeepLake(float ox, float oz)
        {
            int rInt = Mathf.CeilToInt(LakeRadiusBlocks + 3f);
            for (int wx = LakeCenterBlockX - rInt; wx <= LakeCenterBlockX + rInt; wx++)
            {
                for (int wz = LakeCenterBlockZ - rInt; wz <= LakeCenterBlockZ + rInt; wz++)
                {
                    float n = Mathf.PerlinNoise((wx + ox) * 0.12f, (wz + oz) * 0.12f) * 2.0f - 1.0f;
                    float dist = Vector2.Distance(new Vector2(wx, wz), new Vector2(LakeCenterBlockX, LakeCenterBlockZ)) + n;
                    if (dist > LakeRadiusBlocks + 2.0f) continue;

                    if (dist <= LakeRadiusBlocks)
                    {
                        float t = Mathf.Clamp01(1f - dist / LakeRadiusBlocks);
                        int depth = Mathf.RoundToInt(Mathf.Lerp(2f, 6.5f, Mathf.Sqrt(t)));
                        int floorY = Mathf.Max(1, LakeWaterLevelBlocks - depth);

                        for (int wy = floorY; wy < VoxelChunk.SizeY; wy++)
                        {
                            if (wy == floorY) SetBlockInternal(wx, wy, wz, dist > LakeRadiusBlocks - 2.5f ? BlockType.Sand : BlockType.Dirt);
                            else if (wy < LakeWaterLevelBlocks) SetBlockInternal(wx, wy, wz, BlockType.Water);
                            else SetBlockInternal(wx, wy, wz, BlockType.Air);
                        }
                    }
                    else
                    {
                        int surf = ComputeTerrainHeight(wx, wz, ox, oz);
                        if (surf <= LakeWaterLevelBlocks + 2) SetBlockInternal(wx, surf, wz, BlockType.Sand);
                    }
                }
            }
        }

        private float ComputeContinuousTerrainHeight(float wx, float wz, float ox, float oz)
        {
            float distFromCenter = Mathf.Sqrt(wx * wx + wz * wz);
            float distFromLake = Vector2.Distance(new Vector2(wx, wz), new Vector2(LakeCenterBlockX, LakeCenterBlockZ));

            // Centro jogável nivelado para PvP (~26m de raio) + colinas suaves e penhascos nas bordas da arena
            float valleyFactor = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(24f, 88f, distFromCenter));
            float lakeFlatMask = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(LakeRadiusBlocks + 2f, LakeRadiusBlocks + 14f, distFromLake));

            float n1 = Mathf.PerlinNoise((wx + ox) * 0.018f, (wz + oz) * 0.018f);
            float n2 = Mathf.PerlinNoise((wx + ox) * 0.048f, (wz + oz) * 0.048f) * 0.45f;
            float n3 = Mathf.PerlinNoise((wx + ox) * 0.11f, (wz + oz) * 0.11f) * 0.15f;
            float combined = (n1 + n2 + n3) / 1.6f;

            // Centro nivelado (~6.2..7.2) com ondulação suave + formações rochosas naturais nas bordas
            float centerBase = 6.0f + combined * 1.4f;
            float mountainHeight = valleyFactor * lakeFlatMask * (combined * 18.5f + 2.8f);
            float rimBoost = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(104f, 126f, distFromCenter)) * 8.0f;

            float finalH = centerBase + mountainHeight + rimBoost;
            if (distFromLake <= LakeRadiusBlocks + 3f)
                finalH = Mathf.Min(finalH, LakeWaterLevelBlocks + 0.8f);

            return Mathf.Clamp(finalH, 2.0f, VoxelChunk.SizeY - 5.0f);
        }

        private int ComputeTerrainHeight(int wx, int wz, float ox, float oz)
        {
            return Mathf.RoundToInt(ComputeContinuousTerrainHeight(wx, wz, ox, oz));
        }

        private void PopulateTreesAndRuins(int minWx, int maxWx, int minWz, int maxWz, float ox, float oz)
        {
            System.Random rng = new System.Random(worldSeed);

            // 4 formações rochosas orgânicas simétricas no vale central para cover PvP
            Vector2Int[] pillarSpots =
            {
                new Vector2Int(11, 11), new Vector2Int(-11, 11),
                new Vector2Int(11, -11), new Vector2Int(-11, -11)
            };

            for (int i = 0; i < pillarSpots.Length; i++)
            {
                int px = pillarSpots[i].x;
                int pz = pillarSpots[i].y;
                if (IsInsideLakeProtectedZone(px * blockSize, pz * blockSize)) continue;
                float baseH = ComputeContinuousTerrainHeight(px, pz, ox, oz);
                AddOrganicRockFormation(px, baseH, pz, radiusXZ: 2.4f, heightY: 4.8f);
            }

            // Formações rochosas naturais espalhadas pelo mapa (NUNCA dentro ou perto do lago!)
            for (int i = 0; i < 65; i++)
            {
                int tx = rng.Next(minWx + 8, maxWx - 8);
                int tz = rng.Next(minWz + 8, maxWz - 8);
                if (tx * tx + tz * tz < 18 * 18) continue;
                if (IsInsideLakeProtectedZone(tx * blockSize, tz * blockSize)) continue;

                float groundY = ComputeContinuousTerrainHeight(tx, tz, ox, oz);
                if (groundY >= 17f || groundY <= 5f) continue;

                float rad = 1.8f + (float)rng.NextDouble() * 2.2f;
                float h = 2.6f + (float)rng.NextDouble() * 4.2f;
                AddOrganicRockFormation(tx, groundY, tz, rad, h);
            }
        }

        private void AddOrganicRockFormation(int cx, float baseY, int cz, float radiusXZ, float heightY)
        {
            int rInt = Mathf.CeilToInt(radiusXZ) + 1;
            int minY = Mathf.Max(1, Mathf.FloorToInt(baseY - 1f));
            int maxY = Mathf.Min(VoxelChunk.SizeY - 2, Mathf.CeilToInt(baseY + heightY + 1f));

            for (int dx = -rInt; dx <= rInt; dx++)
            {
                for (int dz = -rInt; dz <= rInt; dz++)
                {
                    int wx = cx + dx;
                    int wz = cz + dz;
                    float horizDist = Mathf.Sqrt(dx * dx + dz * dz);
                    for (int wy = minY; wy <= maxY; wy++)
                    {
                        float tY = Mathf.Clamp01((wy - baseY) / Mathf.Max(0.5f, heightY));
                        float taperR = radiusXZ * Mathf.Lerp(1.0f, 0.25f, tY * tY);
                        float d = 1.0f - (horizDist / Mathf.Max(0.25f, taperR));
                        if (d <= 0f) continue;

                        float addDensity = Mathf.Clamp01(0.5f + d * 0.75f);
                        float cur = GetDensityWorld(wx, wy, wz);
                        if (addDensity > cur)
                        {
                            SetDensityInternal(wx, wy, wz, addDensity);
                            if (addDensity >= MarchingCubesMesher.IsoLevel)
                                SetBlockOnlyInternal(wx, wy, wz, BlockType.Stone);
                        }
                    }
                }
            }
        }

        private void PopulateInteractiveBlocks(int minWx, int maxWx, int minWz, int maxWz, float ox, float oz)
        {
            System.Random rng = new System.Random(worldSeed + 404);

            // 1. Placas de Gelo (Ice) em pontos estratégicos do vale
            Vector2Int[] icePatches =
            {
                new Vector2Int(7, 0), new Vector2Int(-8, 3), new Vector2Int(2, -9), new Vector2Int(-5, -12)
            };
            for (int i = 0; i < icePatches.Length; i++)
            {
                int cx = icePatches[i].x;
                int cz = icePatches[i].y;
                for (int dx = -2; dx <= 2; dx++)
                {
                    for (int dz = -2; dz <= 2; dz++)
                    {
                        if (dx * dx + dz * dz > 6) continue;
                        if (IsInsideLakeProtectedZone((cx + dx) * blockSize, (cz + dz) * blockSize)) continue;
                        int h = ComputeTerrainHeight(cx + dx, cz + dz, ox, oz);
                        if (GetBlockWorld(cx + dx, h, cz + dz) != BlockType.Water)
                            SetBlockInternal(cx + dx, h, cz + dz, BlockType.Ice);
                    }
                }
            }

            // 2. Poças de Lama (Mud) nas partes mais baixas do vale (fora do lago)
            for (int wx = minWx + 4; wx < maxWx - 4; wx++)
            {
                for (int wz = minWz + 4; wz < maxWz - 4; wz++)
                {
                    if (wx * wx + wz * wz > 36 * 36) continue;
                    if (IsInsideLakeProtectedZone(wx * blockSize, wz * blockSize, -3f)) continue;
                    int h = ComputeTerrainHeight(wx, wz, ox, oz);
                    BlockType top = GetBlockWorld(wx, h, wz);
                    if (h <= 6 && (top == BlockType.Grass || top == BlockType.Sand))
                    {
                        float mudNoise = Mathf.PerlinNoise((wx + ox) * 0.16f + 77f, (wz + oz) * 0.16f + 33f);
                        if (mudNoise > 0.62f) SetBlockInternal(wx, h, wz, BlockType.Mud);
                    }
                }
            }

            // 3. Aglomerados de Cristal de Mana (ManaCrystal) em pontos estratégicos e colinas (fora do lago!)
            Vector2Int[] crystalSpots =
            {
                new Vector2Int(0, 8), new Vector2Int(14, -4), new Vector2Int(-10, 14),
                new Vector2Int(26, 20), new Vector2Int(28, -24), new Vector2Int(-32, 26),
                new Vector2Int(46, 8), new Vector2Int(-44, -36), new Vector2Int(16, 48),
                new Vector2Int(-8, -46)
            };
            for (int i = 0; i < crystalSpots.Length; i++)
            {
                int cx = crystalSpots[i].x;
                int cz = crystalSpots[i].y;
                if (IsInsideLakeProtectedZone(cx * blockSize, cz * blockSize)) continue;
                int h = ComputeTerrainHeight(cx, cz, ox, oz);
                SetBlockInternal(cx, h + 1, cz, BlockType.ManaCrystal);
                SetBlockInternal(cx, h + 2, cz, BlockType.ManaCrystal);
                SetBlockInternal(cx + 1, h + 1, cz, BlockType.ManaCrystal);
                SetBlockInternal(cx, h + 1, cz + 1, BlockType.ManaCrystal);
            }

            // 4. Veios/bolsões de Magma Volátil (MagmaVolatile) nas encostas das montanhas (fora do lago!)
            for (int i = 0; i < 48; i++)
            {
                int mx = rng.Next(minWx + 8, maxWx - 8);
                int mz = rng.Next(minWz + 8, maxWz - 8);
                float dist = Mathf.Sqrt(mx * mx + mz * mz);
                if (dist < 24f || dist > 115f) continue;
                if (IsInsideLakeProtectedZone(mx * blockSize, mz * blockSize)) continue;

                int h = ComputeTerrainHeight(mx, mz, ox, oz);
                if (h < 8) continue;

                for (int dx = 0; dx <= 1; dx++)
                {
                    for (int dy = 0; dy <= 1; dy++)
                    {
                        for (int dz = 0; dz <= 1; dz++)
                        {
                            if (rng.NextDouble() < 0.72)
                                SetBlockInternal(mx + dx, Mathf.Max(2, h - dy), mz + dz, BlockType.MagmaVolatile);
                        }
                    }
                }
            }
        }

        public float GetSurfaceHeight(float worldX, float worldZ)
        {
            int wx = Mathf.FloorToInt(worldX / blockSize);
            int wz = Mathf.FloorToInt(worldZ / blockSize);
            return GetColumnIsoHeight(wx, wz);
        }

        /// <summary>
        /// Altura exata interpolada bilinearmente sobre os 4 cantos de densidade Marching Cubes (suave em encostas e crateras).
        /// </summary>
        public float GetSurfaceHeightBilinear(float worldX, float worldZ)
        {
            float fx = worldX / blockSize;
            float fz = worldZ / blockSize;
            int x0 = Mathf.FloorToInt(fx);
            int z0 = Mathf.FloorToInt(fz);
            float tx = fx - x0;
            float tz = fz - z0;

            float h00 = GetColumnIsoHeight(x0, z0);
            float h10 = GetColumnIsoHeight(x0 + 1, z0);
            float h01 = GetColumnIsoHeight(x0, z0 + 1);
            float h11 = GetColumnIsoHeight(x0 + 1, z0 + 1);

            float hx0 = Mathf.Lerp(h00, h10, tx);
            float hx1 = Mathf.Lerp(h01, h11, tx);
            return Mathf.Lerp(hx0, hx1, tz);
        }

        private float GetColumnIsoHeight(int wx, int wz)
        {
            // Interpolação exata da iso-superfície (IsoLevel = 0.5) do campo de densidade Marching Cubes
            for (int wy = VoxelChunk.SizeY - 2; wy >= 0; wy--)
            {
                float dBelow = GetDensityWorld(wx, wy, wz);
                float dAbove = GetDensityWorld(wx, wy + 1, wz);
                if (dBelow >= MarchingCubesMesher.IsoLevel && dAbove < MarchingCubesMesher.IsoLevel)
                {
                    float denom = dBelow - dAbove;
                    float frac = denom > 0.0001f ? Mathf.Clamp01((dBelow - MarchingCubesMesher.IsoLevel) / denom) : 0.5f;
                    return (wy + frac) * blockSize;
                }
            }
            return 1.5f * blockSize;
        }

        /// <summary>
        /// Corrosão agressiva em lote (Ácido / Lava escorrendo): subtrai densidade do terreno Marching Cubes
        /// sem disparar rebuild a cada célula — chame FlushCorrosionRebuilds() uma vez ao final do tick do fluido!
        /// </summary>
        public int CorrodeDensityBatch(Vector3 surfacePos, float radius, float strength)
        {
            if (radius <= 0.1f || strength <= 0.001f) return 0;
            float clampedR = Mathf.Clamp(radius, 0.5f, 3.5f);

            int minX = Mathf.FloorToInt((surfacePos.x - clampedR) / blockSize);
            int maxX = Mathf.CeilToInt((surfacePos.x + clampedR) / blockSize);
            int minY = Mathf.Max(bedrockDestructible ? 0 : 2, Mathf.FloorToInt((surfacePos.y - clampedR * 1.35f) / blockSize));
            int maxY = Mathf.Min(VoxelChunk.SizeY - 2, Mathf.CeilToInt((surfacePos.y + 0.65f) / blockSize));
            int minZ = Mathf.FloorToInt((surfacePos.z - clampedR) / blockSize);
            int maxZ = Mathf.CeilToInt((surfacePos.z + clampedR) / blockSize);

            int carved = 0;
            for (int wx = minX; wx <= maxX; wx++)
            {
                for (int wy = minY; wy <= maxY; wy++)
                {
                    for (int wz = minZ; wz <= maxZ; wz++)
                    {
                        BlockType existing = GetBlockWorld(wx, wy, wz);
                        if (existing == BlockType.Bedrock && !bedrockDestructible) continue;
                        if (existing == BlockType.Water) continue;

                        Vector3 samplePos = new Vector3(wx * blockSize, wy * blockSize, wz * blockSize);
                        // Peso maior para baixo (corrosão perfurando o chão sob o líquido!)
                        float dx = samplePos.x - surfacePos.x;
                        float dz = samplePos.z - surfacePos.z;
                        float dy = (samplePos.y - surfacePos.y) * 0.72f;
                        float dist = Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
                        if (dist >= clampedR) continue;

                        float curDensity = GetDensityWorld(wx, wy, wz);
                        if (curDensity <= 0.001f) continue;

                        float falloff = Mathf.Clamp01(1f - dist / clampedR);
                        float newDensity = Mathf.Clamp01(curDensity - falloff * strength);
                        if (Mathf.Abs(newDensity - curDensity) < 0.002f) continue;

                        SetDensityAndMarkDirty(wx, wy, wz, newDensity);
                        carved++;

                        if (curDensity >= MarchingCubesMesher.IsoLevel && newDensity < MarchingCubesMesher.IsoLevel)
                        {
                            SetBlockOnlyAndMarkDirty(wx, wy, wz, BlockType.Air);
                        }
                    }
                }
            }
            return carved;
        }

        /// <summary>
        /// Reconstrói em lote todos os chunks marcados pela corrosão de fluidos (chamado 1x por tick -> 60+ FPS!).
        /// </summary>
        public void FlushCorrosionRebuilds()
        {
            if (_dirtyChunks.Count > 0)
            {
                RebuildDirtyChunks();
            }
        }

        public float GetDensityWorld(int wx, int wy, int wz)
        {
            if (wy <= 0) return 1f;
            if (wy >= VoxelChunk.SizeY - 1) return 0f;
            int cx = FloorDiv(wx, VoxelChunk.SizeX);
            int cz = FloorDiv(wz, VoxelChunk.SizeZ);
            if (!_chunks.TryGetValue(new Vector2Int(cx, cz), out VoxelChunk chunk)) return 0f;

            int lx = wx - cx * VoxelChunk.SizeX;
            int lz = wz - cz * VoxelChunk.SizeZ;
            return chunk.GetLocalDensity(lx, wy, lz);
        }

        public void EnsureChunkColliderReadyAt(float worldX, float worldZ)
        {
            int wx = Mathf.FloorToInt(worldX / blockSize);
            int wz = Mathf.FloorToInt(worldZ / blockSize);
            int cx = FloorDiv(wx, VoxelChunk.SizeX);
            int cz = FloorDiv(wz, VoxelChunk.SizeZ);

            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dz = -1; dz <= 1; dz++)
                {
                    if (_chunks.TryGetValue(new Vector2Int(cx + dx, cz + dz), out VoxelChunk chunk) && chunk != null)
                    {
                        MeshCollider mc = chunk.GetComponent<MeshCollider>();
                        if (mc == null || mc.sharedMesh == null)
                            chunk.RebuildMesh();
                    }
                }
            }
        }

        /// <summary>
        /// Escolhe um ponto de spawn aleatório seguro na superfície do terreno voxel:
        /// - Garante que o mundo e o MeshCollider do chunk local já existam
        /// - Nunca nasce dentro do lago, água, folhas/árvores ou abaixo do terreno
        /// - Mantém distância mínima obrigatória de todos os outros magos/spawns já escolhidos
        /// </summary>
        private int _spawnRngCounter;

        public Vector3 FindSafeRandomSpawnPoint(IReadOnlyList<Vector3> occupiedPositions, float minSpacing = 26f, float maxRadius = 72f)
        {
            if (!IsWorldReady) GenerateWorld();

            System.Random rng = new System.Random(FIXED_WORLD_SEED + (++_spawnRngCounter) * 7919);
            float usableRadius = Mathf.Min(maxRadius, WorldHalfExtent - 10f);
            float[] spacingPasses = { minSpacing, minSpacing * 0.65f, 10f, 0f };

            for (int pass = 0; pass < spacingPasses.Length; pass++)
            {
                float reqDistSqr = spacingPasses[pass] * spacingPasses[pass];
                for (int attempt = 0; attempt < 90; attempt++)
                {
                    float wx = (float)(rng.NextDouble() * 2.0 - 1.0) * usableRadius;
                    float wz = (float)(rng.NextDouble() * 2.0 - 1.0) * usableRadius;

                    if (IsInsideLakeProtectedZone(wx, wz, 2.5f)) continue;

                    int bx = Mathf.FloorToInt(wx / blockSize);
                    int bz = Mathf.FloorToInt(wz / blockSize);

                    int solidY = -1;
                    BlockType topBlock = BlockType.Air;
                    for (int wy = VoxelChunk.SizeY - 4; wy >= 1; wy--)
                    {
                        BlockType b = GetBlockWorld(bx, wy, bz);
                        if (b == BlockType.Air) continue;
                        if (b == BlockType.Water || b == BlockType.Leaves || b == BlockType.Wood || b == BlockType.MagmaVolatile)
                        {
                            solidY = -1;
                            break;
                        }
                        if (VoxelBlockColors.IsSolid(b))
                        {
                            solidY = wy;
                            topBlock = b;
                            break;
                        }
                    }

                    if (solidY < 2 || topBlock == BlockType.Air) continue;

                    // Garante 3 blocos livres de ar acima da superfície
                    if (GetBlockWorld(bx, solidY + 1, bz) != BlockType.Air ||
                        GetBlockWorld(bx, solidY + 2, bz) != BlockType.Air ||
                        GetBlockWorld(bx, solidY + 3, bz) != BlockType.Air)
                        continue;

                    Vector3 candidate = new Vector3((bx + 0.5f) * blockSize, (solidY + 1) * blockSize + 0.35f, (bz + 0.5f) * blockSize);

                    bool tooClose = false;
                    if (occupiedPositions != null)
                    {
                        for (int i = 0; i < occupiedPositions.Count; i++)
                        {
                            Vector3 d = occupiedPositions[i] - candidate;
                            d.y = 0f;
                            if (d.sqrMagnitude < reqDistSqr)
                            {
                                tooClose = true;
                                break;
                            }
                        }
                    }
                    if (tooClose) continue;

                    EnsureChunkColliderReadyAt(candidate.x, candidate.z);
                    return candidate;
                }
            }

            // Fallback seguro no centro do vale
            EnsureChunkColliderReadyAt(0f, 0f);
            return new Vector3(0.5f, GetSurfaceHeight(0.5f, 0.5f) + 0.5f, 0.5f);
        }

        public bool IsWaterAt(Vector3 worldPos)
        {
            return GetBlockAt(worldPos) == BlockType.Water;
        }

        public List<Vector3> GetBlockPositionsOfType(BlockType targetType)
        {
            List<Vector3> results = new List<Vector3>();
            int minWx = -_halfChunksX * VoxelChunk.SizeX;
            int maxWx = (chunksX - _halfChunksX) * VoxelChunk.SizeX;
            int minWz = -_halfChunksZ * VoxelChunk.SizeZ;
            int maxWz = (chunksZ - _halfChunksZ) * VoxelChunk.SizeZ;

            for (int wx = minWx; wx < maxWx; wx++)
                for (int wz = minWz; wz < maxWz; wz++)
                    for (int wy = 1; wy < VoxelChunk.SizeY - 1; wy++)
                        if (GetBlockWorld(wx, wy, wz) == targetType)
                            results.Add(new Vector3((wx + 0.5f) * blockSize, (wy + 0.5f) * blockSize, (wz + 0.5f) * blockSize));
            return results;
        }

        public BlockType GetBlockAt(Vector3 worldPos)
        {
            if (blockSize <= 0.0001f) return BlockType.Air;
            int wx = Mathf.FloorToInt(worldPos.x / blockSize);
            int wy = Mathf.FloorToInt(worldPos.y / blockSize);
            int wz = Mathf.FloorToInt(worldPos.z / blockSize);
            return GetBlockWorld(wx, wy, wz);
        }

        public BlockType GetBlockWorld(int wx, int wy, int wz)
        {
            if (wy < 0 || wy >= VoxelChunk.SizeY) return BlockType.Air;
            int cx = FloorDiv(wx, VoxelChunk.SizeX);
            int cz = FloorDiv(wz, VoxelChunk.SizeZ);
            if (!_chunks.TryGetValue(new Vector2Int(cx, cz), out VoxelChunk chunk)) return BlockType.Air;

            int lx = wx - cx * VoxelChunk.SizeX;
            int lz = wz - cz * VoxelChunk.SizeZ;
            return chunk.GetLocalBlock(lx, wy, lz);
        }

        public bool DestroyBlockAt(Vector3 worldPos)
        {
            if (VoxelNetworkManager.Instance != null &&
                VoxelNetworkManager.Instance.Object != null &&
                VoxelNetworkManager.Instance.Object.IsValid)
            {
                return VoxelNetworkManager.Instance.RequestDestroyBlockAt(worldPos);
            }
            return DestroyBlockAtLocal(worldPos);
        }

        public bool DestroyBlockAtLocal(Vector3 worldPos)
        {
            int wx = Mathf.FloorToInt(worldPos.x / blockSize);
            int wy = Mathf.FloorToInt(worldPos.y / blockSize);
            int wz = Mathf.FloorToInt(worldPos.z / blockSize);

            BlockType existing = GetBlockWorld(wx, wy, wz);
            if (existing == BlockType.Air) return false;
            if (existing == BlockType.Bedrock && !bedrockDestructible) return false;

            Vector3 blockCenter = new Vector3((wx + 0.5f) * blockSize, (wy + 0.5f) * blockSize, (wz + 0.5f) * blockSize);
            _dirtyChunks.Clear();
            SetBlockAndMarkDirty(wx, wy, wz, BlockType.Air);
            RebuildDirtyChunks();
            SpawnDebris(blockCenter, existing, worldPos, 2f);
            HandleSpecialBlockDestroyed(existing, blockCenter);
            return true;
        }

        public int ExplodeRadius(Vector3 center, float radius, float debrisChance = 0.35f)
        {
            if (VoxelNetworkManager.Instance != null &&
                VoxelNetworkManager.Instance.Object != null &&
                VoxelNetworkManager.Instance.Object.IsValid)
            {
                return VoxelNetworkManager.Instance.RequestExplodeRadius(center, radius, debrisChance);
            }
            return ExplodeRadiusLocal(center, radius, debrisChance);
        }

        public int ExplodeRadiusLocal(Vector3 center, float radius, float debrisChance = 0.35f)
        {
            if (radius <= 0.1f) return 0;
            float clampedR = Mathf.Clamp(radius, 0.5f, 8.5f);

            int minX = Mathf.FloorToInt((center.x - clampedR) / blockSize) - 1;
            int maxX = Mathf.CeilToInt((center.x + clampedR) / blockSize) + 1;
            int minY = Mathf.Max(bedrockDestructible ? 0 : 1, Mathf.FloorToInt((center.y - clampedR) / blockSize) - 1);
            int maxY = Mathf.Min(VoxelChunk.SizeY - 2, Mathf.CeilToInt((center.y + clampedR) / blockSize) + 1);
            int minZ = Mathf.FloorToInt((center.z - clampedR) / blockSize) - 1;
            int maxZ = Mathf.CeilToInt((center.z + clampedR) / blockSize) + 1;

            _dirtyChunks.Clear();
            int carvedSamples = 0;
            List<Vector3> brokenCrystals = null;
            List<Vector3> triggeredMagma = null;

            for (int wx = minX; wx <= maxX; wx++)
            {
                for (int wy = minY; wy <= maxY; wy++)
                {
                    for (int wz = minZ; wz <= maxZ; wz++)
                    {
                        Vector3 samplePos = new Vector3(wx * blockSize, wy * blockSize, wz * blockSize);
                        float dist = Vector3.Distance(samplePos, center);
                        if (dist >= clampedR) continue;

                        BlockType existing = GetBlockWorld(wx, wy, wz);
                        if (existing == BlockType.Bedrock && !bedrockDestructible) continue;

                        float curDensity = GetDensityWorld(wx, wy, wz);
                        if (curDensity <= 0.001f && existing == BlockType.Air) continue;

                        // Subtrai densidade com falloff suave baseado na distância -> crateras orgânicas arredondadas!
                        float falloff = Mathf.Clamp01(1f - dist / clampedR);
                        float newDensity = Mathf.Clamp01(curDensity - falloff * 1.20f);
                        if (Mathf.Abs(newDensity - curDensity) < 0.001f) continue;

                        SetDensityAndMarkDirty(wx, wy, wz, newDensity);
                        carvedSamples++;

                        if (curDensity >= MarchingCubesMesher.IsoLevel && newDensity < MarchingCubesMesher.IsoLevel)
                        {
                            if (existing != BlockType.Water)
                                SetBlockOnlyAndMarkDirty(wx, wy, wz, BlockType.Air);

                            if (existing == BlockType.ManaCrystal)
                            {
                                if (brokenCrystals == null) brokenCrystals = new List<Vector3>();
                                brokenCrystals.Add(samplePos);
                            }
                            else if (existing == BlockType.MagmaVolatile)
                            {
                                if (triggeredMagma == null) triggeredMagma = new List<Vector3>();
                                triggeredMagma.Add(samplePos);
                            }

                            if (_activeDebrisCount < maxActiveDebris && UnityEngine.Random.value <= debrisChance)
                            {
                                SpawnDebris(samplePos, existing != BlockType.Air ? existing : BlockType.Stone, center, clampedR);
                            }
                        }
                    }
                }
            }

            if (carvedSamples > 0)
            {
                RebuildDirtyChunks();
                OnBlocksExploded?.Invoke(center, carvedSamples);
            }

            if (brokenCrystals != null)
            {
                for (int i = 0; i < brokenCrystals.Count; i++)
                    HandleSpecialBlockDestroyed(BlockType.ManaCrystal, brokenCrystals[i]);
            }

            if (triggeredMagma != null)
            {
                int count = Mathf.Min(triggeredMagma.Count, 6);
                for (int i = 0; i < count; i++)
                    HandleSpecialBlockDestroyed(BlockType.MagmaVolatile, triggeredMagma[i]);
            }

            return carvedSamples;
        }

        private void HandleSpecialBlockDestroyed(BlockType type, Vector3 pos)
        {
            if (type == BlockType.ManaCrystal)
            {
                GrantManaCrystalBonus(pos);
                ArcaneCombatUtils.SpawnBurst(pos, 2.2f, new Color(0.3f, 0.95f, 1f), debrisMaterial);
                OnManaCrystalBroken?.Invoke(pos);
            }
            else if (type == BlockType.MagmaVolatile)
            {
                StartCoroutine(DelayedMagmaChainExplosion(pos));
            }
        }

        private void GrantManaCrystalBonus(Vector3 pos)
        {
            if (!NetworkAuthorityContext.IsAuthoritative) return;
            CombatantIdentity[] all = FindObjectsByType<CombatantIdentity>();
            CombatantIdentity best = null;
            float bestSqr = 12f * 12f;

            for (int i = 0; i < all.Length; i++)
            {
                float sqr = (all[i].transform.position - pos).sqrMagnitude;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    best = all[i];
                }
            }

            // Fallback: se nenhum combatente estiver a <= 12m, concede ao Player
            if (best == null)
            {
                GameObject playerGo = GameObject.Find("Player");
                if (playerGo != null) best = playerGo.GetComponent<CombatantIdentity>();
            }

            if (best != null)
            {
                ManaComponent mana = best.GetComponent<ManaComponent>();
                if (mana != null) mana.Restore(25f);
                HealthComponent hp = best.GetComponent<HealthComponent>();
                if (hp != null) hp.Heal(10f);
            }
        }

        private IEnumerator DelayedMagmaChainExplosion(Vector3 pos)
        {
            yield return new WaitForSeconds(0.15f);
            ArcaneCombatUtils.SpawnBurst(pos, 3.8f, new Color(1f, 0.35f, 0.08f), debrisMaterial);
            OnMagmaVolatileDetonated?.Invoke(pos);

            if (!NetworkAuthorityContext.IsAuthoritative) yield break;

            // Dano em área nos combatentes próximos (somente no Host/Autoridade)
            CombatantIdentity[] all = FindObjectsByType<CombatantIdentity>();
            float dmgRadius = 4.2f;
            for (int i = 0; i < all.Length; i++)
            {
                float d = Vector3.Distance(all[i].transform.position, pos);
                if (d <= dmgRadius)
                {
                    HealthComponent hp = all[i].GetComponent<HealthComponent>();
                    if (hp != null)
                    {
                        DamageContext ctx = new DamageContext("MagmaVolatile", TeamId.None, 18f, all[i].transform.position + Vector3.up, "MagmaChain");
                        hp.TakeDamage(ctx);
                    }
                    PhysicsImpulseReceiver imp = all[i].GetComponent<PhysicsImpulseReceiver>();
                    if (imp != null)
                    {
                        Vector3 push = (all[i].transform.position - pos).normalized;
                        imp.AddImpulse((push + Vector3.up * 0.65f).normalized * 12f);
                    }
                }
            }

            ExplodeRadius(pos, 3.0f, 0.35f);
        }

        /// <summary>
        /// Coloca blocos reais no terreno voxel (usado por SolidWall e StoneCage) que podem ser destruídos
        /// por outras magias ou removidos automaticamente após a duração.
        /// </summary>
        public List<Vector3Int> PlaceBlocksBatch(List<Vector3Int> coords, BlockType type, float autoRemoveAfterSeconds = 0f)
        {
            List<Vector3Int> placed = new List<Vector3Int>();
            if (coords == null || coords.Count == 0) return placed;

            _dirtyChunks.Clear();
            for (int i = 0; i < coords.Count; i++)
            {
                Vector3Int p = coords[i];
                if (p.y <= 0 || p.y >= VoxelChunk.SizeY) continue;
                if (GetBlockWorld(p.x, p.y, p.z) == BlockType.Air)
                {
                    SetBlockAndMarkDirty(p.x, p.y, p.z, type);
                    placed.Add(p);
                }
            }

            if (placed.Count > 0)
            {
                RebuildDirtyChunks();
                if (autoRemoveAfterSeconds > 0.1f)
                    StartCoroutine(RemovePlacedBlocksAfter(placed, type, autoRemoveAfterSeconds));
            }
            return placed;
        }

        private IEnumerator RemovePlacedBlocksAfter(List<Vector3Int> placed, BlockType expectedType, float delay)
        {
            yield return new WaitForSeconds(delay);
            _dirtyChunks.Clear();
            bool any = false;
            for (int i = 0; i < placed.Count; i++)
            {
                Vector3Int p = placed[i];
                if (GetBlockWorld(p.x, p.y, p.z) == expectedType)
                {
                    SetBlockAndMarkDirty(p.x, p.y, p.z, BlockType.Air);
                    any = true;
                }
            }
            if (any) RebuildDirtyChunks();
        }

        private void SnapSceneEntitiesToSurface()
        {
            // Posiciona todos os TeamSpawnPoints na superfície
            TeamSpawnPoint[] spawns = FindObjectsByType<TeamSpawnPoint>();
            for (int i = 0; i < spawns.Length; i++)
            {
                Vector3 p = spawns[i].transform.position;
                float sy = GetSurfaceHeight(p.x, p.z);
                spawns[i].transform.position = new Vector3(p.x, sy + 1.1f, p.z);
            }

            // Posiciona Combatants (Player e TrainingDummy) na superfície para não nascerem presos em blocos
            CombatantIdentity[] combatants = FindObjectsByType<CombatantIdentity>();
            for (int i = 0; i < combatants.Length; i++)
            {
                Transform tr = combatants[i].transform;
                CharacterController cc = tr.GetComponent<CharacterController>();
                Vector3 p = tr.position;
                float sy = GetSurfaceHeight(p.x, p.z);
                Vector3 target = new Vector3(p.x, sy + 1.5f, p.z);

                if (cc != null)
                {
                    cc.enabled = false;
                    tr.position = target;
                    cc.enabled = true;
                }
                else
                {
                    tr.position = new Vector3(p.x, sy + 1.0f, p.z);
                }
            }
        }

        private void SetDensityInternal(int wx, int wy, int wz, float density)
        {
            if (wy < 0 || wy >= VoxelChunk.SizeY) return;
            int cx = FloorDiv(wx, VoxelChunk.SizeX);
            int cz = FloorDiv(wz, VoxelChunk.SizeZ);
            if (!_chunks.TryGetValue(new Vector2Int(cx, cz), out VoxelChunk chunk)) return;
            chunk.SetLocalDensity(wx - cx * VoxelChunk.SizeX, wy, wz - cz * VoxelChunk.SizeZ, density);
        }

        private void SetBlockOnlyInternal(int wx, int wy, int wz, BlockType type)
        {
            if (wy < 0 || wy >= VoxelChunk.SizeY) return;
            int cx = FloorDiv(wx, VoxelChunk.SizeX);
            int cz = FloorDiv(wz, VoxelChunk.SizeZ);
            if (!_chunks.TryGetValue(new Vector2Int(cx, cz), out VoxelChunk chunk)) return;
            chunk.SetLocalBlock(wx - cx * VoxelChunk.SizeX, wy, wz - cz * VoxelChunk.SizeZ, type);
        }

        private void SetBlockInternal(int wx, int wy, int wz, BlockType type)
        {
            if (wy < 0 || wy >= VoxelChunk.SizeY) return;
            int cx = FloorDiv(wx, VoxelChunk.SizeX);
            int cz = FloorDiv(wz, VoxelChunk.SizeZ);
            if (!_chunks.TryGetValue(new Vector2Int(cx, cz), out VoxelChunk chunk)) return;
            int lx = wx - cx * VoxelChunk.SizeX;
            int lz = wz - cz * VoxelChunk.SizeZ;
            chunk.SetLocalBlock(lx, wy, lz, type);
            chunk.SetLocalDensity(lx, wy, lz, VoxelBlockColors.IsSolid(type) ? 0.92f : 0.0f);
        }

        private void SetDensityAndMarkDirty(int wx, int wy, int wz, float density)
        {
            if (wy < 0 || wy >= VoxelChunk.SizeY) return;
            int cx = FloorDiv(wx, VoxelChunk.SizeX);
            int cz = FloorDiv(wz, VoxelChunk.SizeZ);
            if (!_chunks.TryGetValue(new Vector2Int(cx, cz), out VoxelChunk chunk)) return;

            int lx = wx - cx * VoxelChunk.SizeX;
            int lz = wz - cz * VoxelChunk.SizeZ;
            chunk.SetLocalDensity(lx, wy, lz, density);
            MarkChunkAndBorderNeighborsDirty(chunk, cx, cz, lx, lz);
        }

        private void SetBlockOnlyAndMarkDirty(int wx, int wy, int wz, BlockType type)
        {
            if (wy < 0 || wy >= VoxelChunk.SizeY) return;
            int cx = FloorDiv(wx, VoxelChunk.SizeX);
            int cz = FloorDiv(wz, VoxelChunk.SizeZ);
            if (!_chunks.TryGetValue(new Vector2Int(cx, cz), out VoxelChunk chunk)) return;

            int lx = wx - cx * VoxelChunk.SizeX;
            int lz = wz - cz * VoxelChunk.SizeZ;
            chunk.SetLocalBlock(lx, wy, lz, type);
            MarkChunkAndBorderNeighborsDirty(chunk, cx, cz, lx, lz);
        }

        private void SetBlockAndMarkDirty(int wx, int wy, int wz, BlockType type)
        {
            if (wy < 0 || wy >= VoxelChunk.SizeY) return;
            int cx = FloorDiv(wx, VoxelChunk.SizeX);
            int cz = FloorDiv(wz, VoxelChunk.SizeZ);
            if (!_chunks.TryGetValue(new Vector2Int(cx, cz), out VoxelChunk chunk)) return;

            int lx = wx - cx * VoxelChunk.SizeX;
            int lz = wz - cz * VoxelChunk.SizeZ;
            chunk.SetLocalBlock(lx, wy, lz, type);
            chunk.SetLocalDensity(lx, wy, lz, VoxelBlockColors.IsSolid(type) ? 0.92f : 0.0f);
            MarkChunkAndBorderNeighborsDirty(chunk, cx, cz, lx, lz);
        }

        private void MarkChunkAndBorderNeighborsDirty(VoxelChunk chunk, int cx, int cz, int lx, int lz)
        {
            _dirtyChunks.Add(chunk);

            // Marching Cubes amostra (x+1, y+1, z+1): alterações em lx==0 ou lz==0 afetam os vizinhos -X, -Z e (-X,-Z)!
            if (lx == 0 && _chunks.TryGetValue(new Vector2Int(cx - 1, cz), out VoxelChunk left)) _dirtyChunks.Add(left);
            else if (lx == VoxelChunk.SizeX - 1 && _chunks.TryGetValue(new Vector2Int(cx + 1, cz), out VoxelChunk right)) _dirtyChunks.Add(right);

            if (lz == 0 && _chunks.TryGetValue(new Vector2Int(cx, cz - 1), out VoxelChunk back)) _dirtyChunks.Add(back);
            else if (lz == VoxelChunk.SizeZ - 1 && _chunks.TryGetValue(new Vector2Int(cx, cz + 1), out VoxelChunk front)) _dirtyChunks.Add(front);

            if (lx == 0 && lz == 0 && _chunks.TryGetValue(new Vector2Int(cx - 1, cz - 1), out VoxelChunk diag)) _dirtyChunks.Add(diag);
        }

        private void LateUpdate()
        {
            if (_rebuildQueue.Count == 0) return;
            int rebuilt = 0;
            while (_rebuildQueue.Count > 0 && rebuilt < MaxChunksRebuiltPerFrame)
            {
                VoxelChunk c = _rebuildQueue.Dequeue();
                _queuedChunks.Remove(c);
                if (c != null)
                {
                    c.RebuildMesh();
                    rebuilt++;
                    Physics.SyncTransforms();
                    Vector3 chunkCenter = c.transform.position + new Vector3(VoxelChunk.SizeX * blockSize * 0.5f, 0f, VoxelChunk.SizeZ * blockSize * 0.5f);
                    OnTerrainChunkRebuilt?.Invoke(chunkCenter);
                }
            }
        }

        private void RebuildDirtyChunks()
        {
            // Enfileira chunks sujos para reconstrução amortizada (máx. 2 chunks por frame em LateUpdate)
            foreach (VoxelChunk c in _dirtyChunks)
            {
                if (c != null && _queuedChunks.Add(c))
                    _rebuildQueue.Enqueue(c);
            }
            _dirtyChunks.Clear();
        }

        private void SpawnDebris(Vector3 pos, BlockType type, Vector3 explosionCenter, float radius)
        {
            _activeDebrisCount++;
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "VoxelDebris";
            go.transform.position = pos;
            go.transform.localScale = Vector3.one * UnityEngine.Random.Range(0.22f, 0.36f);
            go.transform.rotation = UnityEngine.Random.rotation;

            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr != null) mr.sharedMaterial = GetCachedDebrisMaterial(VoxelBlockColors.GetDebrisColor(type));

            Rigidbody rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.25f;
            Vector3 outDir = (pos - explosionCenter).normalized;
            if (outDir.sqrMagnitude < 0.01f) outDir = UnityEngine.Random.onUnitSphere;
            rb.AddForce((outDir + Vector3.up * 0.85f).normalized * UnityEngine.Random.Range(5f, 11f + radius), ForceMode.VelocityChange);
            rb.angularVelocity = UnityEngine.Random.insideUnitSphere * 8f;

            StartCoroutine(DestroyDebrisAfter(go, debrisLifetime));
        }

        private IEnumerator DestroyDebrisAfter(GameObject go, float delay)
        {
            yield return new WaitForSeconds(delay);
            if (go != null) Destroy(go);
            _activeDebrisCount = Mathf.Max(0, _activeDebrisCount - 1);
        }

        private Material GetCachedDebrisMaterial(Color col)
        {
            Color32 key = col;
            if (_debrisMatCache.TryGetValue(key, out Material cached) && cached != null) return cached;

            Material mat = debrisMaterial != null
                ? new Material(debrisMaterial)
                : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            mat.color = col;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
            _debrisMatCache[key] = mat;
            return mat;
        }

        private void ClearExistingChunks()
        {
            foreach (KeyValuePair<Vector2Int, VoxelChunk> kvp in _chunks)
                if (kvp.Value != null) Destroy(kvp.Value.gameObject);
            _chunks.Clear();
        }

        private static int FloorDiv(int a, int b)
        {
            int q = a / b;
            int r = a % b;
            if (r != 0 && (a < 0) != (b < 0)) q--;
            return q;
        }
    }
}
