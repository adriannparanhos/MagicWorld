using System.Collections.Generic;
using MagicWorld.Networking;
using MagicWorld.VoxelWorld;
using UnityEngine;
using UnityEngine.Rendering;

namespace MagicWorld.World
{
    /// <summary>
    /// Renderizador de Grama Densa em GPU via Graphics.DrawMeshInstanced (60+ FPS):
    /// - Gera malha procedural de tufo (4 lâminas cruzadas = 16 triângulos por tufo).
    /// - Distribui tufos em um raio de 45m ao redor da câmera principal (normal.y > 0.78) com ~5% de flores pontuais.
    /// - Reage em tempo real ao VoxelSurfaceStateManager (Normal, Wet, Frozen, Burning, Muddy, Molten, Obsidian)
    ///   e oculta automaticamente tufos cujo voxel de apoio foi destruído.
    /// </summary>
    public sealed class ProceduralGrassRenderer : MonoBehaviour
    {
        public static ProceduralGrassRenderer Instance { get; private set; }

        private const int MaxInstancesPerBatch = 1023;
        private const int MaxBatches = 3; // Até 3069 tufos ativos ao redor da câmera
        private const float GrassRadius = 45.0f;
        private const float StateUpdateInterval = 0.15f;
        private const float RebuildMoveThreshold = 10.0f;

        private static readonly int PlayerWorldPosId = Shader.PropertyToID("_PlayerWorldPos");
        private static readonly int SurfaceTintId = Shader.PropertyToID("_SurfaceTint");
        private static readonly int SurfaceStateIdProp = Shader.PropertyToID("_SurfaceStateId");

        private sealed class GrassBatch
        {
            public readonly Matrix4x4[] Matrices = new Matrix4x4[MaxInstancesPerBatch];
            public readonly Vector3[] Positions = new Vector3[MaxInstancesPerBatch];
            public readonly Vector3[] BaseScales = new Vector3[MaxInstancesPerBatch];
            public readonly Quaternion[] Rotations = new Quaternion[MaxInstancesPerBatch];
            public readonly Vector4[] Tints = new Vector4[MaxInstancesPerBatch];
            public readonly float[] StateIds = new float[MaxInstancesPerBatch];
            public MaterialPropertyBlock Mpb;
            public int Count;
        }

        private Mesh _tuftMesh;
        private Material _grassMaterial;
        private readonly List<GrassBatch> _batches = new List<GrassBatch>(MaxBatches);
        private Vector3 _lastBuildCenter;
        private bool _hasBuiltOnce;
        private float _stateTimer;

        public int TotalActiveTufts
        {
            get
            {
                int sum = 0;
                for (int i = 0; i < _batches.Count; i++) sum += _batches[i].Count;
                return sum;
            }
        }
        public int TuftTriangleCount => _tuftMesh != null ? _tuftMesh.triangles.Length / 3 : 0;
        public int FrozenTuftCount { get; private set; }
        public int BurningTuftCount { get; private set; }
        public int WetTuftCount { get; private set; }

        public static ProceduralGrassRenderer EnsureInstance()
        {
            if (Instance != null) return Instance;
            Instance = FindAnyObjectByType<ProceduralGrassRenderer>();
            if (Instance != null) return Instance;

            GameObject go = new GameObject("ProceduralGrassRenderer");
            Instance = go.AddComponent<ProceduralGrassRenderer>();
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
            InitializeResources();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_tuftMesh != null) Destroy(_tuftMesh);
            if (_grassMaterial != null) Destroy(_grassMaterial);
        }

        private void InitializeResources()
        {
            if (_tuftMesh == null) _tuftMesh = BuildGrassTuftMesh();
            if (_grassMaterial == null)
            {
                Shader sh = Shader.Find("Custom/Environment/StylizedInteractiveGrass");
                if (sh != null)
                {
                    _grassMaterial = new Material(sh)
                    {
                        name = "MAT_StylizedInteractiveGrass",
                        enableInstancing = true
                    };
                }
            }
        }

        private void Update()
        {
            if (_tuftMesh == null || _grassMaterial == null)
            {
                InitializeResources();
                if (_tuftMesh == null || _grassMaterial == null) return;
            }

            // Atualiza posição mundial do jogador para dobrar a grama onde ele pisa
            Vector3 playerPos = NetworkMagePlayer.LocalPlayer != null
                ? NetworkMagePlayer.LocalPlayer.transform.position
                : (Camera.main != null ? Camera.main.transform.position : Vector3.zero);
            Shader.SetGlobalVector(PlayerWorldPosId, new Vector4(playerPos.x, playerPos.y, playerPos.z, 1f));

            // Reconstrói distribuição de tufos quando o mundo fica pronto ou a câmera anda > 10m
            Vector3 center = Camera.main != null ? Camera.main.transform.position : playerPos;
            bool worldReady = VoxelWorldManager.Instance == null || VoxelWorldManager.Instance.IsWorldReady;
            if (worldReady && (!_hasBuiltOnce || Vector3.SqrMagnitude(new Vector3(center.x - _lastBuildCenter.x, 0f, center.z - _lastBuildCenter.z)) > RebuildMoveThreshold * RebuildMoveThreshold))
            {
                RebuildGrassAround(center);
            }

            // Atualiza estados de superfície (Frozen / Burning / Wet / Muddy) a cada 0.15s
            _stateTimer -= Time.deltaTime;
            if (_stateTimer <= 0f)
            {
                _stateTimer = StateUpdateInterval;
                RefreshSurfaceStates();
            }

            // Renderização em GPU via DrawMeshInstanced (sem lançar sombras para 60+ FPS)
            for (int b = 0; b < _batches.Count; b++)
            {
                GrassBatch batch = _batches[b];
                if (batch.Count <= 0) continue;
                Graphics.DrawMeshInstanced(
                    _tuftMesh,
                    0,
                    _grassMaterial,
                    batch.Matrices,
                    batch.Count,
                    batch.Mpb,
                    ShadowCastingMode.Off,
                    receiveShadows: true);
            }
        }

        public void RebuildGrassAround(Vector3 center)
        {
            _lastBuildCenter = center;
            _hasBuiltOnce = true;

            for (int i = 0; i < _batches.Count; i++) _batches[i].Count = 0;
            while (_batches.Count < MaxBatches)
            {
                _batches.Add(new GrassBatch { Mpb = new MaterialPropertyBlock() });
            }

            // Amostragem determinística em anéis concêntricos (densa perto da câmera, fade na borda de 45m)
            int totalTarget = MaxInstancesPerBatch * MaxBatches;
            int batchIdx = 0;
            Vector4[] flowerPalette =
            {
                new Vector4(0.45f, 0.78f, 1.00f, 1f), // Flor azul celeste
                new Vector4(1.00f, 0.98f, 0.90f, 1f), // Flor branca
                new Vector4(1.00f, 0.86f, 0.24f, 1f)  // Flor amarela
            };

            for (int i = 0; i < totalTarget; i++)
            {
                if (batchIdx >= _batches.Count) break;
                GrassBatch batch = _batches[batchIdx];
                if (batch.Count >= MaxInstancesPerBatch)
                {
                    batchIdx++;
                    if (batchIdx >= _batches.Count) break;
                    batch = _batches[batchIdx];
                }

                // Espiral de Vogel para distribuição orgânica uniforme sem grade artificial
                float t = (i + 0.5f) / totalTarget;
                float r = Mathf.Pow(t, 0.62f) * GrassRadius;
                float theta = i * 2.39996323f; // Golden angle

                float wx = Mathf.Floor(center.x) + Mathf.Cos(theta) * r;
                float wz = Mathf.Floor(center.z) + Mathf.Sin(theta) * r;

                Vector3 rayOrigin = new Vector3(wx, center.y + 28f, wz);
                if (!Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, 75f, ~0, QueryTriggerInteraction.Ignore))
                    continue;
                if (hit.normal.y <= 0.78f) continue;

                // Não nasce sobre água nem sobre estruturas/jogadores
                if (VoxelWorldManager.Instance != null)
                {
                    BlockType blk = VoxelWorldManager.Instance.GetBlockAt(hit.point - Vector3.up * 0.15f);
                    if (blk == BlockType.Water || blk == BlockType.Air || blk == BlockType.Wood || blk == BlockType.Leaves)
                        continue;
                }

                int slot = batch.Count++;
                float edgeFade = Mathf.Clamp01(1.0f - Mathf.InverseLerp(GrassRadius * 0.75f, GrassRadius, r));
                float scaleH = Mathf.Lerp(0.55f, 1.05f, Hash01(wx, wz)) * Mathf.Lerp(0.45f, 1.0f, edgeFade);
                float scaleW = Mathf.Lerp(0.75f, 1.20f, Hash01(wz, wx));
                Quaternion rot = Quaternion.FromToRotation(Vector3.up, hit.normal) * Quaternion.Euler(0f, Hash01(wx * 1.7f, wz * 1.3f) * 360f, 0f);
                Vector3 scale = new Vector3(scaleW, scaleH, scaleW);

                batch.Positions[slot] = hit.point;
                batch.Rotations[slot] = rot;
                batch.BaseScales[slot] = scale;
                batch.Matrices[slot] = Matrix4x4.TRS(hit.point, rot, scale);

                // ~5% de flores pontuais
                float flowerRoll = Hash01(wx * 3.1f, wz * 2.7f);
                if (flowerRoll > 0.95f)
                    batch.Tints[slot] = flowerPalette[i % flowerPalette.Length];
                else
                    batch.Tints[slot] = Vector4.zero;
                batch.StateIds[slot] = 0f;
            }

            RefreshSurfaceStates();
        }

        public void RefreshSurfaceStates()
        {
            FrozenTuftCount = 0;
            BurningTuftCount = 0;
            WetTuftCount = 0;

            VoxelSurfaceStateManager surfMgr = VoxelSurfaceStateManager.Instance;
            VoxelWorldManager worldMgr = VoxelWorldManager.Instance;

            for (int b = 0; b < _batches.Count; b++)
            {
                GrassBatch batch = _batches[b];
                if (batch.Count <= 0) continue;

                for (int i = 0; i < batch.Count; i++)
                {
                    Vector3 pos = batch.Positions[i];

                    // Se o voxel abaixo da grama foi destruído/escavado, oculta o tufo (escala 0)!
                    if (worldMgr != null && worldMgr.GetBlockAt(pos - Vector3.up * 0.25f) == BlockType.Air)
                    {
                        batch.Matrices[i] = Matrix4x4.TRS(pos, batch.Rotations[i], Vector3.zero);
                        continue;
                    }

                    SurfaceState st = surfMgr != null ? surfMgr.GetSurfaceStateAt(pos) : SurfaceState.Normal;
                    batch.StateIds[i] = (float)st;

                    if (st == SurfaceState.Frozen) FrozenTuftCount++;
                    else if (st == SurfaceState.Burning || st == SurfaceState.Molten) BurningTuftCount++;
                    else if (st == SurfaceState.Wet) WetTuftCount++;
                }

                batch.Mpb.SetVectorArray(SurfaceTintId, batch.Tints);
                batch.Mpb.SetFloatArray(SurfaceStateIdProp, batch.StateIds);
            }
        }

        private static float Hash01(float x, float z)
        {
            float h = Mathf.Sin(x * 12.9898f + z * 78.233f) * 43758.5453f;
            return h - Mathf.Floor(h);
        }

        /// <summary>
        /// Gera uma malha procedural de tufo cheio com 4 lâminas cruzadas (16 triângulos) afinando na ponta.
        /// </summary>
        private static Mesh BuildGrassTuftMesh()
        {
            const int bladeCount = 4;
            Vector3[] verts = new Vector3[bladeCount * 5];
            Vector3[] norms = new Vector3[bladeCount * 5];
            Vector2[] uvs = new Vector2[bladeCount * 5];
            int[] tris = new int[bladeCount * 9]; // 3 triângulos por lâmina = 12 triângulos

            float[] angles = { 0f, 45f, 90f, 135f };
            float halfW = 0.11f;
            float midW = 0.065f;
            float midH = 0.34f;
            float tipH = 0.68f;

            for (int b = 0; b < bladeCount; b++)
            {
                Quaternion rot = Quaternion.Euler(0f, angles[b], 0f);
                Vector3 offset = rot * new Vector3(0f, 0f, (b - 1.5f) * 0.045f);
                int v = b * 5;
                int t = b * 9;

                verts[v + 0] = offset + rot * new Vector3(-halfW, 0f, 0f);
                verts[v + 1] = offset + rot * new Vector3(halfW, 0f, 0f);
                verts[v + 2] = offset + rot * new Vector3(-midW, midH, 0.04f);
                verts[v + 3] = offset + rot * new Vector3(midW, midH, 0.04f);
                verts[v + 4] = offset + rot * new Vector3(0f, tipH, 0.11f);

                for (int k = 0; k < 5; k++) norms[v + k] = Vector3.up;

                uvs[v + 0] = new Vector2(0f, 0f);
                uvs[v + 1] = new Vector2(1f, 0f);
                uvs[v + 2] = new Vector2(0f, 0.5f);
                uvs[v + 3] = new Vector2(1f, 0.5f);
                uvs[v + 4] = new Vector2(0.5f, 1f);

                tris[t + 0] = v + 0; tris[t + 1] = v + 2; tris[t + 2] = v + 1;
                tris[t + 3] = v + 1; tris[t + 4] = v + 2; tris[t + 5] = v + 3;
                tris[t + 6] = v + 2; tris[t + 7] = v + 4; tris[t + 8] = v + 3;
            }

            Mesh m = new Mesh { name = "ProceduralGrassTuftMesh" };
            m.vertices = verts;
            m.normals = norms;
            m.uv = uvs;
            m.triangles = tris;
            m.RecalculateBounds();
            return m;
        }
    }
}
