using System.Collections.Generic;
using Fusion;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Curated.Application;
using MagicWorld.Magic.Execution;
using MagicWorld.Magic.Visuals;
using MagicWorld.Networking;
using MagicWorld.VoxelWorld;
using UnityEngine;

namespace MagicWorld.World
{
    public enum SurfaceState : byte
    {
        Normal = 0,
        Wet = 1,      // Molhado (conduz raio, congela rápido)
        Frozen = 2,   // Gelo (atrito quase zero / escorregadio)
        Burning = 3,  // Em chamas (DPS ao contato, espalha com Ventus)
        Muddy = 4,    // Lama (reduz velocidade e altura do pulo)
        Molten = 5,   // Lava/Magma (DPS alto, esfria virando Obsidian)
        Obsidian = 6  // Rocha endurecida (alta resistência)
    }

    public sealed class SurfaceCellData
    {
        public Vector3Int CellCoord;
        public SurfaceState State;
        public float ExpireTime;
        public PlayerRef Owner;
        public GameObject VisualOverlay;
        public GameObject SolidPlatform;
        public bool IsTreeOrWood;
        public Vector3 SurfacePoint;
        public Vector3 SurfaceNormal = Vector3.up;
    }

    /// <summary>
    /// Marcador leve para nuvens ambientais (Nebula / Venenum) que podem ser empurradas ou dissipadas por Ventus.
    /// </summary>
    public sealed class EnvironmentalCloudTag : MonoBehaviour
    {
        private Vector3 _pushVelocity;
        private float _dissipateTimer = -1f;
        private Vector3 _initialScale;

        public bool IsBeingDissipated => _dissipateTimer >= 0f;

        private void Awake()
        {
            _initialScale = transform.localScale;
        }

        public void PushAndDissipate(Vector3 windDir, float speed = 14f, float dissipateDuration = 0.45f)
        {
            _pushVelocity = (windDir.sqrMagnitude > 0.001f ? windDir.normalized : Vector3.forward) * speed;
            if (_dissipateTimer < 0f)
            {
                _dissipateTimer = Mathf.Max(0.15f, dissipateDuration);
                _initialScale = transform.localScale;
            }
        }

        private void Update()
        {
            if (_dissipateTimer < 0f) return;
            float dt = Time.deltaTime;
            transform.position += _pushVelocity * dt;
            _dissipateTimer -= dt;
            float norm = Mathf.Clamp01(_dissipateTimer / 0.45f);
            transform.localScale = _initialScale * Mathf.Max(0.01f, norm);
            if (_dissipateTimer <= 0f)
            {
                Destroy(gameObject);
            }
        }
    }

    /// <summary>
    /// Gerenciador central de estados de superfície e química ambiental de terreno (Voxels):
    /// - Armazena estados ativos em Dictionary&lt;Vector3Int, SurfaceCellData&gt; com expiração em lotes leves (sem iterar o mapa inteiro por frame).
    /// - Sincroniza via VoxelNetworkManager em GameMode.Shared (com fallback offline).
    /// - Implementa toda a tabela de reações: Glacies, Ignis, Aqua, Ventus, Fulgur (BFS até 25 células) e Lux (reflexão).
    /// </summary>
    public sealed class VoxelSurfaceStateManager : MonoBehaviour, ISurfaceReactionReceiver
    {
        public static VoxelSurfaceStateManager Instance { get; private set; }

        public const int MaxExpirationChecksPerFrame = 24;
        public const int MaxFulgurBfsCells = 25;
        public const float MoltenDurationSeconds = 6.0f;
        public const float BurningDps = 6.0f;
        public const float MoltenDps = 14.0f;

        private readonly Dictionary<Vector3Int, SurfaceCellData> _cells = new Dictionary<Vector3Int, SurfaceCellData>();
        private readonly List<Vector3Int> _cellKeys = new List<Vector3Int>();
        private readonly Collider[] _overlapBuffer = new Collider[32];
        private readonly HashSet<int> _dpsHitIds = new HashSet<int>();
        private int _expiryBatchCursor;
        private float _surfaceDpsTimer;

        // Métricas úteis para debug e validação automatizada
        public int ActiveCellCount => _cells.Count;
        public int LastFulgurChainCount { get; private set; }
        public int LastVentusSpreadCount { get; private set; }
        public int LastCloudsDissipatedCount { get; private set; }
        public int NebulaCloudsSpawnedCount { get; private set; }

        public static VoxelSurfaceStateManager EnsureInstance()
        {
            if (Instance != null) return Instance;
            Instance = FindAnyObjectByType<VoxelSurfaceStateManager>();
            if (Instance != null) return Instance;

            GameObject go = new GameObject("VoxelSurfaceStateManager");
            Instance = go.AddComponent<VoxelSurfaceStateManager>();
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
            if (Instance == this) Instance = null;
        }

        public static Vector3Int WorldToCell(Vector3 worldPos)
        {
            float bs = VoxelWorldManager.Instance != null ? Mathf.Max(0.25f, VoxelWorldManager.Instance.BlockSize) : 1.0f;
            return new Vector3Int(
                Mathf.FloorToInt(worldPos.x / bs),
                Mathf.FloorToInt(worldPos.y / bs),
                Mathf.FloorToInt(worldPos.z / bs));
        }

        public static Vector3 CellToWorldCenter(Vector3Int cell)
        {
            float bs = VoxelWorldManager.Instance != null ? Mathf.Max(0.25f, VoxelWorldManager.Instance.BlockSize) : 1.0f;
            return new Vector3((cell.x + 0.5f) * bs, (cell.y + 0.5f) * bs, (cell.z + 0.5f) * bs);
        }

        public SurfaceState GetSurfaceStateAt(Vector3 worldPos)
        {
            Vector3Int cell = WorldToCell(worldPos);
            if (_cells.TryGetValue(cell, out SurfaceCellData data))
                return data.State;

            Vector3Int below = new Vector3Int(cell.x, cell.y - 1, cell.z);
            if (_cells.TryGetValue(below, out SurfaceCellData belowData))
                return belowData.State;

            Vector3Int above = new Vector3Int(cell.x, cell.y + 1, cell.z);
            if (_cells.TryGetValue(above, out SurfaceCellData aboveData))
                return aboveData.State;

            if (VoxelWorldManager.Instance != null)
            {
                BlockType blk = VoxelWorldManager.Instance.GetBlockAt(worldPos);
                if (blk == BlockType.Air)
                    blk = VoxelWorldManager.Instance.GetBlockAt(worldPos + Vector3.down * 0.5f);

                if (blk == BlockType.Ice) return SurfaceState.Frozen;
                if (blk == BlockType.Mud) return SurfaceState.Muddy;
                if (blk == BlockType.MagmaVolatile) return SurfaceState.Molten;
            }

            return SurfaceState.Normal;
        }

        public bool TryGetCellData(Vector3Int cell, out SurfaceCellData data)
        {
            return _cells.TryGetValue(cell, out data);
        }

        /// <summary>
        /// Verifica se um ponto/collider corresponde a superfície refletiva (Frozen / Ice / Crysta) para feixes e projéteis de Lux.
        /// </summary>
        public static bool IsReflectiveSurfaceAt(Vector3 worldPos, Collider hitCollider = null)
        {
            if (Instance != null && Instance.GetSurfaceStateAt(worldPos) == SurfaceState.Frozen)
                return true;

            if (VoxelWorldManager.Instance != null)
            {
                BlockType blk = VoxelWorldManager.Instance.GetBlockAt(worldPos);
                if (blk == BlockType.Ice || blk == BlockType.ManaCrystal) return true;
            }

            if (hitCollider != null)
            {
                string n = hitCollider.gameObject.name;
                if (n.IndexOf("Crysta", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Frozen", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("IcePlatform", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;

                Transform root = hitCollider.transform.root;
                if (root != null && root.name.IndexOf("Crysta", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }

            return false;
        }

        /// <summary>
        /// API principal: aplica um elemento (ou fusão) sobre o terreno/superfície em uma área,
        /// sincronizando automaticamente via VoxelNetworkManager em GameMode.Shared.
        /// </summary>
        public void ApplyElementToSurface(
            Vector3 worldPos,
            float radius,
            MagicElement element,
            PlayerRef caster,
            ElementalFusion fusion = ElementalFusion.None,
            Vector3 windDir = default)
        {
            if (VoxelNetworkManager.Instance != null &&
                VoxelNetworkManager.Instance.Object != null &&
                VoxelNetworkManager.Instance.Object.IsValid &&
                VoxelNetworkManager.Instance.Runner != null &&
                VoxelNetworkManager.Instance.Runner.IsRunning)
            {
                VoxelNetworkManager.Instance.RequestApplyElementToSurface(worldPos, radius, (byte)element, (byte)fusion, windDir, caster);
                return;
            }

            ApplyElementToSurfaceLocal(worldPos, radius, element, fusion, windDir, caster);
        }

        /// <summary>
        /// Execução local da tabela de reações químicas de terreno (invocada pelo RPC ou diretamente offline).
        /// </summary>
        public void ApplyElementToSurfaceLocal(
            Vector3 worldPos,
            float radius,
            MagicElement element,
            ElementalFusion fusion,
            Vector3 windDir,
            PlayerRef caster)
        {
            float clampedR = Mathf.Clamp(radius, 0.8f, 8.0f);
            int cellRad = Mathf.Clamp(Mathf.CeilToInt(clampedR), 1, 5);
            Vector3Int centerCell = WorldToCell(worldPos);

            // 1) VENTUS em Nuvens (Nebula / Venenum) -> empurra e dissipa rapidamente!
            if (element == MagicElement.Ventus || fusion == ElementalFusion.Vortex)
            {
                DissipateNearbyClouds(worldPos, clampedR + 2.5f, windDir);
            }

            // 2) FULGUR em Wet -> BFS conectado (limite 25 células) com choque elétrico + stun!
            if (fusion == ElementalFusion.Fulgur)
            {
                PropagateFulgurThroughWet(worldPos, clampedR, caster);
                return;
            }

            // 3) Detecção de árvores/madeira ou paredes de Terra no raio
            bool hitEarthWall = DetectEarthStructureInRadius(worldPos, clampedR);
            bool hitTreeCollider = DetectWoodOrTreeInRadius(worldPos, clampedR);

            // 4) VENTUS em Burning -> propaga incêndio na direção do vento!
            if (element == MagicElement.Ventus || fusion == ElementalFusion.Vortex)
            {
                PropagateBurningWithWind(centerCell, cellRad, windDir, caster);
                return;
            }

            bool spawnedObsidianNebula = false;
            float rSqr = clampedR * clampedR;

            for (int dx = -cellRad; dx <= cellRad; dx++)
            {
                for (int dz = -cellRad; dz <= cellRad; dz++)
                {
                    if (dx * dx + dz * dz > rSqr + 0.5f) continue;

                    Vector3 probeWorld = new Vector3(worldPos.x + dx * GetBlockSize(), worldPos.y, worldPos.z + dz * GetBlockSize());
                    Vector3 surfacePt;
                    Vector3 surfaceNormal;
                    bool hasRealGround = TryFindGroundSurface(probeWorld, out surfacePt, out surfaceNormal, maxDropDistance: 36f);

                    Vector3Int cell = hasRealGround
                        ? WorldToCell(surfacePt - Vector3.up * 0.08f)
                        : ResolveSurfaceCellAtXZ(centerCell.x + dx, centerCell.y, centerCell.z + dz);

                    SurfaceState current = _cells.TryGetValue(cell, out SurfaceCellData existing) ? existing.State : SurfaceState.Normal;
                    BlockType voxelBlock = VoxelWorldManager.Instance != null
                        ? VoxelWorldManager.Instance.GetBlockWorld(cell.x, cell.y, cell.z)
                        : BlockType.Air;
                    bool isWater = voxelBlock == BlockType.Water || IsWaterCell(cell);
                    bool isWood = voxelBlock == BlockType.Wood || voxelBlock == BlockType.Leaves ||
                                  (existing != null && existing.IsTreeOrWood) || (hitTreeCollider && dx == 0 && dz == 0);

                    // Gravidade de superfície: nunca cria fogo/água/lama flutuando no ar se não houver terreno real abaixo
                    // (exceção: Glacies na água cria plataforma, e testes sem terreno físico quando VoxelWorldManager == null)
                    if (!hasRealGround && !isWater && VoxelWorldManager.Instance != null)
                        continue;

                    if (!hasRealGround)
                    {
                        surfacePt = CellToWorldCenter(cell) + Vector3.up * (GetBlockSize() * 0.48f);
                        surfaceNormal = Vector3.up;
                    }

                    // === GLACIES (Gelo) ===
                    if (fusion == ElementalFusion.Glacies)
                    {
                        if (isWater)
                        {
                            // Congela a superfície da água criando plataforma sólida transitável temporária!
                            SetCellStateInternal(cell, SurfaceState.Frozen, 18f, caster, createSolidPlatform: true, isTreeOrWood: false, surfacePt, surfaceNormal);
                        }
                        else
                        {
                            SetCellStateInternal(cell, SurfaceState.Frozen, 16f, caster, createSolidPlatform: false, isTreeOrWood: isWood, surfacePt, surfaceNormal);
                        }
                        continue;
                    }

                    // === IGNIS (Fogo) / VULCAN (Magma) ===
                    if (element == MagicElement.Ignis || fusion == ElementalFusion.Vulcan || fusion == ElementalFusion.Inferna)
                    {
                        if (current == SurfaceState.Frozen || voxelBlock == BlockType.Ice)
                        {
                            // Derrete gelo de volta para Wet!
                            SetCellStateInternal(cell, SurfaceState.Wet, 10f, caster, createSolidPlatform: false, isTreeOrWood: false, surfacePt, surfaceNormal);
                        }
                        else if (isWood)
                        {
                            // Árvores / Madeira pegam fogo (Burning com DPS ao contato)
                            SetCellStateInternal(cell, SurfaceState.Burning, 12f, caster, createSolidPlatform: false, isTreeOrWood: true, surfacePt, surfaceNormal);
                        }
                        else if (fusion == ElementalFusion.Vulcan || hitEarthWall)
                        {
                            // Paredes de Terra (ou Vulcan) derretem para Molten por 6s e ao esfriar viram Obsidian!
                            SetCellStateInternal(cell, SurfaceState.Molten, MoltenDurationSeconds, caster, createSolidPlatform: false, isTreeOrWood: false, surfacePt, surfaceNormal);
                        }
                        else if (current != SurfaceState.Obsidian)
                        {
                            SetCellStateInternal(cell, SurfaceState.Burning, 7f, caster, createSolidPlatform: false, isTreeOrWood: false, surfacePt, surfaceNormal);
                        }
                        continue;
                    }

                    // === AQUA (Água) ===
                    if (element == MagicElement.Aqua || fusion == ElementalFusion.Abyssus)
                    {
                        if (current == SurfaceState.Molten || voxelBlock == BlockType.MagmaVolatile)
                        {
                            // Solidifica lava instantaneamente em plataforma de pedra/Obsidian + nuvem de vapor Nebula!
                            SetCellStateInternal(cell, SurfaceState.Obsidian, 60f, caster, createSolidPlatform: true, isTreeOrWood: false, surfacePt, surfaceNormal);
                            if (!spawnedObsidianNebula)
                            {
                                spawnedObsidianNebula = true;
                                SpawnNebulaSteamCloud(surfacePt + Vector3.up * 0.8f);
                            }
                        }
                        else if (current == SurfaceState.Burning)
                        {
                            SetCellStateInternal(cell, SurfaceState.Wet, 10f, caster, createSolidPlatform: false, isTreeOrWood: false, surfacePt, surfaceNormal);
                        }
                        else if (voxelBlock == BlockType.Dirt || voxelBlock == BlockType.Grass || voxelBlock == BlockType.Sand)
                        {
                            // Aqua em chão de terra -> Muddy (lama pesada)!
                            SetCellStateInternal(cell, SurfaceState.Muddy, 14f, caster, createSolidPlatform: false, isTreeOrWood: false, surfacePt, surfaceNormal);
                        }
                        else if (current != SurfaceState.Obsidian && current != SurfaceState.Frozen)
                        {
                            SetCellStateInternal(cell, SurfaceState.Wet, 12f, caster, createSolidPlatform: false, isTreeOrWood: false, surfacePt, surfaceNormal);
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Define explicitamente o estado de uma célula (útil para sincronização e cenários diretos).
        /// </summary>
        public void SetCellState(Vector3 worldPos, SurfaceState state, float durationSeconds, PlayerRef owner, bool createSolidPlatform = false, bool isTreeOrWood = false)
        {
            Vector3 pt;
            Vector3 norm;
            if (!TryFindGroundSurface(worldPos, out pt, out norm, maxDropDistance: 12f))
            {
                pt = CellToWorldCenter(WorldToCell(worldPos)) + Vector3.up * (GetBlockSize() * 0.48f);
                norm = Vector3.up;
            }
            SetCellStateInternal(WorldToCell(worldPos), state, durationSeconds, owner, createSolidPlatform, isTreeOrWood, pt, norm);
        }

        private void SetCellStateInternal(
            Vector3Int cell,
            SurfaceState state,
            float durationSeconds,
            PlayerRef owner,
            bool createSolidPlatform,
            bool isTreeOrWood,
            Vector3? surfacePoint = null,
            Vector3? surfaceNormal = null)
        {
            if (state == SurfaceState.Normal)
            {
                RemoveCell(cell);
                return;
            }

            if (!_cells.TryGetValue(cell, out SurfaceCellData data))
            {
                data = new SurfaceCellData { CellCoord = cell };
                _cells[cell] = data;
                _cellKeys.Add(cell);
            }

            bool stateChanged = data.State != state;
            data.State = state;
            data.ExpireTime = Time.time + Mathf.Max(0.5f, durationSeconds);
            data.Owner = owner;
            data.IsTreeOrWood = isTreeOrWood || data.IsTreeOrWood;
            if (surfacePoint.HasValue) data.SurfacePoint = surfacePoint.Value;
            else if (data.SurfacePoint.sqrMagnitude < 0.001f)
                data.SurfacePoint = CellToWorldCenter(cell) + Vector3.up * (GetBlockSize() * 0.48f);
            if (surfaceNormal.HasValue && surfaceNormal.Value.sqrMagnitude > 0.01f)
                data.SurfaceNormal = surfaceNormal.Value.normalized;

            if (stateChanged || data.VisualOverlay == null)
            {
                RebuildCellVisual(data);
            }
            else if (data.VisualOverlay != null)
            {
                data.VisualOverlay.transform.position = data.SurfacePoint + data.SurfaceNormal * 0.05f;
                data.VisualOverlay.transform.rotation = Quaternion.FromToRotation(Vector3.up, data.SurfaceNormal);
            }

            if (createSolidPlatform)
            {
                EnsureSolidPlatform(data);
            }
            else if (stateChanged && data.SolidPlatform != null && state != SurfaceState.Frozen && state != SurfaceState.Obsidian)
            {
                Destroy(data.SolidPlatform);
                data.SolidPlatform = null;
            }
        }

        private void RemoveCell(Vector3Int cell)
        {
            if (!_cells.TryGetValue(cell, out SurfaceCellData data)) return;
            if (data.VisualOverlay != null) Destroy(data.VisualOverlay);
            if (data.SolidPlatform != null) Destroy(data.SolidPlatform);
            _cells.Remove(cell);
            _cellKeys.Remove(cell);
        }

        private void Update()
        {
            ProcessExpirationBatch();
            TickSurfaceContactDps();
        }

        private void ProcessExpirationBatch()
        {
            int count = _cellKeys.Count;
            if (count == 0) return;

            int checks = Mathf.Min(MaxExpirationChecksPerFrame, count);
            float now = Time.time;

            for (int i = 0; i < checks; i++)
            {
                if (_cellKeys.Count == 0) break;
                if (_expiryBatchCursor >= _cellKeys.Count) _expiryBatchCursor = 0;

                Vector3Int key = _cellKeys[_expiryBatchCursor];
                if (!_cells.TryGetValue(key, out SurfaceCellData data))
                {
                    _cellKeys.RemoveAt(_expiryBatchCursor);
                    continue;
                }

                if (now >= data.ExpireTime)
                {
                    if (data.State == SurfaceState.Molten)
                    {
                        // Molten ao esfriar converte automaticamente para Obsidian!
                        data.State = SurfaceState.Obsidian;
                        data.ExpireTime = now + 60f;
                        RebuildCellVisual(data);
                        _expiryBatchCursor++;
                    }
                    else
                    {
                        if (data.VisualOverlay != null) Destroy(data.VisualOverlay);
                        if (data.SolidPlatform != null) Destroy(data.SolidPlatform);
                        _cells.Remove(key);
                        _cellKeys.RemoveAt(_expiryBatchCursor);
                    }
                }
                else
                {
                    // Se o terreno destrutível foi escavado abaixo desta célula, re-adapta o overlay para o novo relevo!
                    if (data.SolidPlatform == null && data.VisualOverlay != null && VoxelWorldManager.Instance != null)
                    {
                        if (TryFindGroundSurface(data.SurfacePoint + Vector3.up * 0.4f, out Vector3 newPt, out Vector3 newNorm, maxDropDistance: 12f))
                        {
                            if ((newPt - data.SurfacePoint).sqrMagnitude > 0.04f)
                            {
                                data.SurfacePoint = newPt;
                                data.SurfaceNormal = newNorm;
                                data.VisualOverlay.transform.position = newPt + newNorm * 0.05f;
                                data.VisualOverlay.transform.rotation = Quaternion.FromToRotation(Vector3.up, newNorm);
                            }
                        }
                    }
                    _expiryBatchCursor++;
                }
            }
        }

        private void TickSurfaceContactDps()
        {
            if (_cells.Count == 0) return;
            _surfaceDpsTimer -= Time.deltaTime;
            if (_surfaceDpsTimer > 0f) return;
            _surfaceDpsTimer = 0.50f;

            _dpsHitIds.Clear();
            CombatantIdentity[] combatants = FindObjectsByType<CombatantIdentity>();
            for (int i = 0; i < combatants.Length; i++)
            {
                CombatantIdentity cid = combatants[i];
                if (cid == null || !cid.gameObject.activeInHierarchy) continue;

                // NetworkMagePlayer online aplica o próprio DPS autoritativo em FixedUpdateNetwork;
                // aqui cobrimos dummies, NPCs e jogadores sem Runner ativo!
                NetworkMagePlayer mage = cid.GetComponent<NetworkMagePlayer>();
                if (mage != null && mage.Object != null && mage.Object.IsValid && mage.Runner != null && mage.Runner.IsRunning)
                    continue;

                SurfaceState under = GetSurfaceStateAt(cid.transform.position);
                if (under == SurfaceState.Normal)
                    under = GetSurfaceStateAt(cid.transform.position + Vector3.up * 0.6f);

                float dps = under == SurfaceState.Molten ? MoltenDps : (under == SurfaceState.Burning ? BurningDps : 0f);
                if (dps <= 0f) continue;
                if (!_dpsHitIds.Add(cid.gameObject.GetHashCode())) continue;

                HealthComponent hp = cid.GetComponent<HealthComponent>();
                if (hp != null && !hp.IsDead)
                {
                    hp.TakeDamage(new DamageContext("SurfaceHazard", TeamId.None, dps * 0.50f, cid.transform.position + Vector3.up, under.ToString()));
                }
            }
        }

        // ==================== REAÇÕES ESPECÍFICAS ====================

        private void PropagateBurningWithWind(Vector3Int centerCell, int cellRad, Vector3 windDir, PlayerRef caster)
        {
            LastVentusSpreadCount = 0;
            Vector3 flatWind = new Vector3(windDir.x, 0f, windDir.z);
            if (flatWind.sqrMagnitude < 0.01f) flatWind = Vector3.forward;
            flatWind.Normalize();

            List<Vector3Int> burningSeeds = new List<Vector3Int>();
            for (int dx = -cellRad; dx <= cellRad; dx++)
            {
                for (int dz = -cellRad; dz <= cellRad; dz++)
                {
                    Vector3Int c = ResolveSurfaceCellAtXZ(centerCell.x + dx, centerCell.y, centerCell.z + dz);
                    if (_cells.TryGetValue(c, out SurfaceCellData d) && d.State == SurfaceState.Burning)
                        burningSeeds.Add(c);
                }
            }

            if (burningSeeds.Count == 0) return;

            int stepX = Mathf.RoundToInt(flatWind.x);
            int stepZ = Mathf.RoundToInt(flatWind.z);
            if (stepX == 0 && stepZ == 0) stepZ = 1;

            HashSet<Vector3Int> newBurnCells = new HashSet<Vector3Int>();
            for (int i = 0; i < burningSeeds.Count; i++)
            {
                Vector3Int seed = burningSeeds[i];
                for (int dist = 1; dist <= 3; dist++)
                {
                    for (int side = -1; side <= 1; side++)
                    {
                        int nx = seed.x + stepX * dist + (-stepZ) * side;
                        int nz = seed.z + stepZ * dist + stepX * side;
                        Vector3Int target = ResolveSurfaceCellAtXZ(nx, seed.y, nz);
                        if (_cells.TryGetValue(target, out SurfaceCellData existing) &&
                            (existing.State == SurfaceState.Wet || existing.State == SurfaceState.Frozen || existing.State == SurfaceState.Obsidian))
                            continue;
                        newBurnCells.Add(target);
                    }
                }
            }

            foreach (Vector3Int target in newBurnCells)
            {
                SetCellStateInternal(target, SurfaceState.Burning, 8.5f, caster, createSolidPlatform: false, isTreeOrWood: false);
                LastVentusSpreadCount++;
            }
        }

        private void DissipateNearbyClouds(Vector3 worldPos, float radius, Vector3 windDir)
        {
            LastCloudsDissipatedCount = 0;
            Vector3 dir = windDir.sqrMagnitude > 0.01f ? windDir.normalized : Vector3.forward;
            EnvironmentalCloudTag[] clouds = FindObjectsByType<EnvironmentalCloudTag>();
            for (int i = 0; i < clouds.Length; i++)
            {
                if (clouds[i] == null) continue;
                if (Vector3.Distance(clouds[i].transform.position, worldPos) <= radius)
                {
                    clouds[i].PushAndDissipate(dir, speed: 15f, dissipateDuration: 0.40f);
                    LastCloudsDissipatedCount++;
                }
            }
        }

        private void PropagateFulgurThroughWet(Vector3 worldPos, float radius, PlayerRef caster)
        {
            LastFulgurChainCount = 0;
            Vector3Int originCell = WorldToCell(worldPos);
            int searchR = Mathf.Clamp(Mathf.CeilToInt(radius), 1, 4);

            Queue<Vector3Int> queue = new Queue<Vector3Int>();
            HashSet<Vector3Int> visited = new HashSet<Vector3Int>();

            // Encontra sementes Wet no raio do impacto
            for (int dx = -searchR; dx <= searchR; dx++)
            {
                for (int dz = -searchR; dz <= searchR; dz++)
                {
                    Vector3Int c = ResolveSurfaceCellAtXZ(originCell.x + dx, originCell.y, originCell.z + dz);
                    if (_cells.TryGetValue(c, out SurfaceCellData d) && d.State == SurfaceState.Wet && visited.Add(c))
                    {
                        queue.Enqueue(c);
                    }
                }
            }

            if (queue.Count == 0) return;

            List<Vector3Int> conducted = new List<Vector3Int>(MaxFulgurBfsCells);
            int[] dirsX = { 1, -1, 0, 0, 1, -1, 1, -1 };
            int[] dirsZ = { 0, 0, 1, -1, 1, -1, -1, 1 };

            while (queue.Count > 0 && conducted.Count < MaxFulgurBfsCells)
            {
                Vector3Int cur = queue.Dequeue();
                conducted.Add(cur);

                for (int d = 0; d < dirsX.Length; d++)
                {
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        Vector3Int nb = new Vector3Int(cur.x + dirsX[d], cur.y + dy, cur.z + dirsZ[d]);
                        if (visited.Contains(nb)) continue;
                        if (_cells.TryGetValue(nb, out SurfaceCellData nData) && nData.State == SurfaceState.Wet)
                        {
                            visited.Add(nb);
                            queue.Enqueue(nb);
                        }
                    }
                }
            }

            LastFulgurChainCount = conducted.Count;
            SpawnElectricChainVisual(conducted);

            // Aplica dano elétrico + stun em quem estiver pisando nas células conduzidas
            HashSet<int> shockedIds = new HashSet<int>();
            for (int i = 0; i < conducted.Count; i++)
            {
                Vector3 cellWorld = CellToWorldCenter(conducted[i]);
                int hitCount = Physics.OverlapSphereNonAlloc(cellWorld + Vector3.up * 0.6f, 1.15f, _overlapBuffer, ~0, QueryTriggerInteraction.Collide);
                for (int h = 0; h < hitCount; h++)
                {
                    CombatantIdentity cid = _overlapBuffer[h].GetComponentInParent<CombatantIdentity>();
                    if (cid == null || !shockedIds.Add(cid.gameObject.GetHashCode())) continue;

                    NetworkCombatant nc = cid.GetComponent<NetworkCombatant>();
                    if (nc != null && nc.Object != null && nc.Object.IsValid && !nc.HasStateAuthority)
                    {
                        nc.RPC_TakeDamage(18f, caster, cellWorld + Vector3.up);
                    }
                    else
                    {
                        HealthComponent hp = cid.GetComponent<HealthComponent>();
                        if (hp != null && !hp.IsDead)
                            hp.TakeDamage(new DamageContext("FulgurWetChain", TeamId.None, 18f, cellWorld + Vector3.up, "Fulgur"));
                    }

                    NetworkMagePlayer mage = cid.GetComponent<NetworkMagePlayer>();
                    if (mage != null)
                        mage.RequestApplyStun(1.4f);

                    ElementalStatusTracker tracker = cid.GetComponent<ElementalStatusTracker>();
                    if (tracker == null) tracker = cid.gameObject.AddComponent<ElementalStatusTracker>();
                    tracker.ApplyStun(1.4f);
                    tracker.RecordReaction("WetFulgurConduction");
                }
            }
        }

        private void SpawnNebulaSteamCloud(Vector3 pos)
        {
            NebulaCloudsSpawnedCount++;
            GameObject steam = new GameObject("NebulaSteamCloud");
            steam.transform.position = pos;
            steam.AddComponent<EnvironmentalCloudTag>();

            GameObject puff = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(puff.GetComponent<Collider>());
            puff.transform.SetParent(steam.transform, false);
            puff.transform.localScale = Vector3.one * 5.2f;

            Renderer r = puff.GetComponent<Renderer>();
            if (r != null)
            {
                r.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: false);
                SpellElementFlyweight.ApplyColorWithPropertyBlock(r, new Color(0.86f, 0.91f, 0.96f, 0.42f));
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            Destroy(steam, 6.0f);
        }

        private void SpawnElectricChainVisual(List<Vector3Int> cells)
        {
            if (cells == null || cells.Count == 0) return;
            GameObject arcGo = new GameObject("FulgurWetChainArc");
            LineRenderer lr = arcGo.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = cells.Count;
            lr.startWidth = 0.22f;
            lr.endWidth = 0.16f;
            lr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            Color elecCol = new Color(0.95f, 0.98f, 0.30f, 0.95f);
            lr.startColor = elecCol;
            lr.endColor = elecCol * 2.2f;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            SpellElementFlyweight.ApplyColorWithPropertyBlock(lr, elecCol, elecCol * 2.2f);

            for (int i = 0; i < cells.Count; i++)
                lr.SetPosition(i, CellToWorldCenter(cells[i]) + Vector3.up * 0.35f);

            Destroy(arcGo, 0.55f);
        }

        // ==================== HELPERS DE CÉLULA E VISUAIS ====================

        private Vector3Int ResolveSurfaceCellAtXZ(int cx, int refY, int cz)
        {
            if (VoxelWorldManager.Instance != null)
            {
                float bs = Mathf.Max(0.25f, VoxelWorldManager.Instance.BlockSize);
                float wx = (cx + 0.5f) * bs;
                float wz = (cz + 0.5f) * bs;
                BlockType curBlk = VoxelWorldManager.Instance.GetBlockWorld(cx, refY, cz);
                if (curBlk == BlockType.Air)
                {
                    float sy = VoxelWorldManager.Instance.GetSurfaceHeight(wx, wz);
                    if (sy > 0.5f && Mathf.Abs(sy - refY * bs) <= 4.0f)
                        return new Vector3Int(cx, Mathf.FloorToInt((sy - 0.1f) / bs), cz);
                }
            }
            return new Vector3Int(cx, refY, cz);
        }

        private static bool IsWaterCell(Vector3Int cell)
        {
            if (VoxelWorldManager.Instance == null) return false;
            Vector3 wp = CellToWorldCenter(cell);
            return VoxelWorldManager.Instance.IsWaterAt(wp) || VoxelWorldManager.Instance.IsWaterAt(wp + Vector3.down * 0.5f);
        }

        private bool DetectEarthStructureInRadius(Vector3 worldPos, float radius)
        {
            int count = Physics.OverlapSphereNonAlloc(worldPos, radius + 0.5f, _overlapBuffer, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                if (_overlapBuffer[i] == null) continue;
                QuadraZoneBehaviour qz = _overlapBuffer[i].GetComponentInParent<QuadraZoneBehaviour>();
                if (qz != null && qz.Element == MagicElement.Terra) return true;
                if (_overlapBuffer[i].gameObject.name.IndexOf("TerraSolidWall", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    _overlapBuffer[i].gameObject.name.IndexOf("TerraPrisonWall", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private bool DetectWoodOrTreeInRadius(Vector3 worldPos, float radius)
        {
            int count = Physics.OverlapSphereNonAlloc(worldPos, radius + 0.5f, _overlapBuffer, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                if (_overlapBuffer[i] == null) continue;
                string n = _overlapBuffer[i].gameObject.name;
                if (n.IndexOf("Tree", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Wood", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Trunk", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private static float GetBlockSize()
        {
            return VoxelWorldManager.Instance != null ? Mathf.Max(0.25f, VoxelWorldManager.Instance.BlockSize) : 1.0f;
        }

        /// <summary>
        /// Encontra a superfície real do terreno (Marching Cubes / MeshCollider / Quadra) abaixo de probeWorld,
        /// ignorando jogadores e triggers de magia, para que fogo/água/gelo/lama acompanhem exatamente o relevo.
        /// </summary>
        private static bool TryFindGroundSurface(Vector3 probeWorld, out Vector3 hitPoint, out Vector3 hitNormal, float maxDropDistance = 36f)
        {
            hitPoint = probeWorld;
            hitNormal = Vector3.up;

            Vector3 rayStart = probeWorld + Vector3.up * 1.8f;
            RaycastHit[] hits = Physics.RaycastAll(rayStart, Vector3.down, maxDropDistance + 1.8f, ~0, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            bool found = false;

            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col == null) continue;
                if (col.GetComponentInParent<CombatantIdentity>() != null) continue;
                if (col.GetComponent<SpellCollisionVolume>() != null) continue;

                if (hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    hitPoint = hits[i].point;
                    hitNormal = hits[i].normal.sqrMagnitude > 0.01f ? hits[i].normal.normalized : Vector3.up;
                    found = true;
                }
            }

            return found;
        }

        private void RebuildCellVisual(SurfaceCellData data)
        {
            if (data.VisualOverlay != null) Destroy(data.VisualOverlay);

            float bs = GetBlockSize();
            Vector3 surfPt = data.SurfacePoint.sqrMagnitude > 0.001f
                ? data.SurfacePoint
                : CellToWorldCenter(data.CellCoord) + Vector3.up * (bs * 0.48f);
            Vector3 surfNorm = data.SurfaceNormal.sqrMagnitude > 0.01f ? data.SurfaceNormal.normalized : Vector3.up;

            GameObject overlay = GameObject.CreatePrimitive(PrimitiveType.Cube);
            overlay.name = $"SurfaceState_{data.State}_{data.CellCoord.x}_{data.CellCoord.y}_{data.CellCoord.z}";
            Collider col = overlay.GetComponent<Collider>();
            if (col != null) Destroy(col);
            overlay.transform.SetParent(transform, false);
            overlay.transform.position = surfPt + surfNorm * 0.05f;
            overlay.transform.rotation = Quaternion.FromToRotation(Vector3.up, surfNorm);
            overlay.transform.localScale = new Vector3(bs * 1.04f, 0.05f, bs * 1.04f);

            Renderer r = overlay.GetComponent<Renderer>();
            if (r != null)
            {
                bool additive = data.State == SurfaceState.Burning || data.State == SurfaceState.Molten || data.State == SurfaceState.Frozen;
                r.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: additive);
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                Color colState = GetStateColor(data.State);
                SpellElementFlyweight.ApplyColorWithPropertyBlock(r, colState, additive ? colState * 1.8f : colState);
            }

            data.VisualOverlay = overlay;
        }

        private void EnsureSolidPlatform(SurfaceCellData data)
        {
            if (data.SolidPlatform != null) Destroy(data.SolidPlatform);

            float bs = VoxelWorldManager.Instance != null ? Mathf.Max(0.25f, VoxelWorldManager.Instance.BlockSize) : 1.0f;
            Vector3 center = CellToWorldCenter(data.CellCoord);

            GameObject plat = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plat.name = data.State == SurfaceState.Frozen ? "IcePlatformSolid" : "ObsidianPlatformSolid";
            plat.transform.SetParent(transform, false);
            plat.transform.position = new Vector3(center.x, center.y + bs * 0.35f, center.z);
            plat.transform.localScale = new Vector3(bs * 1.02f, 0.32f, bs * 1.02f);

            Renderer r = plat.GetComponent<Renderer>();
            if (r != null)
            {
                r.sharedMaterial = SpellElementFlyweight.GetSharedUnlitMaterial();
                Color c = data.State == SurfaceState.Frozen
                    ? new Color(0.58f, 0.92f, 1.0f, 0.92f)
                    : new Color(0.14f, 0.10f, 0.22f, 1.0f);
                SpellElementFlyweight.ApplyColorWithPropertyBlock(r, c);
            }

            data.SolidPlatform = plat;
        }

        // ==================== ISurfaceReactionReceiver (NOVO SISTEMA CURADO) ====================

        public void ApplySurfaceStateArea(Vector3 center, float radius, SurfaceState state, float durationSeconds, PlayerRef owner)
        {
            float bs = GetBlockSize();
            int cellRad = Mathf.Clamp(Mathf.CeilToInt(radius / bs), 1, 5);
            for (int dx = -cellRad; dx <= cellRad; dx++)
            {
                for (int dz = -cellRad; dz <= cellRad; dz++)
                {
                    if (dx * dx + dz * dz > cellRad * cellRad) continue;
                    Vector3 probe = new Vector3(center.x + dx * bs, center.y, center.z + dz * bs);
                    if (TryFindGroundSurface(probe, out Vector3 surfPt, out Vector3 surfNorm, maxDropDistance: 24f))
                    {
                        Vector3Int cell = WorldToCell(surfPt - Vector3.up * 0.08f);
                        SetCellStateInternal(cell, state, durationSeconds, owner, createSolidPlatform: false, isTreeOrWood: false, surfPt, surfNorm);
                    }
                    else
                    {
                        Vector3Int cell = WorldToCell(probe);
                        SetCellStateInternal(cell, state, durationSeconds, owner, createSolidPlatform: false, isTreeOrWood: false, probe, Vector3.up);
                    }
                }
            }
        }

        public bool TryExtinguishBurningArea(Vector3 center, float radius, out Vector3 extinguishedPos)
        {
            extinguishedPos = center;
            bool any = false;
            float rSqr = (radius + 1.0f) * (radius + 1.0f);
            List<Vector3Int> toClear = null;

            foreach (KeyValuePair<Vector3Int, SurfaceCellData> kvp in _cells)
            {
                if (kvp.Value.State != SurfaceState.Burning && kvp.Value.State != SurfaceState.Molten) continue;
                Vector3 wp = CellToWorldCenter(kvp.Key);
                Vector2 flat = new Vector2(wp.x - center.x, wp.z - center.z);
                if (flat.sqrMagnitude <= rSqr)
                {
                    if (toClear == null) toClear = new List<Vector3Int>();
                    toClear.Add(kvp.Key);
                    extinguishedPos = wp;
                    any = true;
                }
            }

            if (toClear != null)
            {
                for (int i = 0; i < toClear.Count; i++)
                {
                    if (_cells.TryGetValue(toClear[i], out SurfaceCellData data))
                    {
                        if (data.VisualOverlay != null) Destroy(data.VisualOverlay);
                        if (data.SolidPlatform != null) Destroy(data.SolidPlatform);
                        _cells.Remove(toClear[i]);
                    }
                }
            }

            return any;
        }

        private static Color GetStateColor(SurfaceState state)
        {
            switch (state)
            {
                case SurfaceState.Wet:      return new Color(0.18f, 0.58f, 0.95f, 0.45f);
                case SurfaceState.Frozen:   return new Color(0.55f, 0.92f, 1.0f, 0.65f);
                case SurfaceState.Burning:  return new Color(1.0f, 0.42f, 0.08f, 0.78f);
                case SurfaceState.Muddy:    return new Color(0.30f, 0.20f, 0.10f, 0.75f);
                case SurfaceState.Molten:   return new Color(1.0f, 0.26f, 0.02f, 0.88f);
                case SurfaceState.Obsidian: return new Color(0.16f, 0.10f, 0.24f, 0.90f);
                default:                    return Color.clear;
            }
        }
    }
}
