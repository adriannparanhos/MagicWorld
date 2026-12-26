using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MagicWorld.World
{
    public class OrganicGrassFieldRenderer : MonoBehaviour
    {
        private const int MaxInstancesPerBatch = 1023;

        [Header("Referências de Arte")]
        [SerializeField] private Mesh commonGrassMesh;
        [SerializeField] private Mesh tallGrassMesh;
        [SerializeField] private Mesh flowerGrassMesh;
        [SerializeField] private Material grassMaterial;

        [Header("Área e Terreno")]
        [SerializeField] private LayerMask terrainLayer = ~0;
        [SerializeField] private Vector2 fieldSize = new Vector2(136f, 136f);
        [SerializeField] private float chunkSize = 18f;
        [SerializeField] private float raycastStartHeight = 55f;
        [SerializeField] private float raycastMaxDistance = 130f;
        [SerializeField] [Range(0.5f, 1f)] private float minSurfaceNormalY = 0.76f;

        [Header("Distribuição Orgânica")]
        [SerializeField] private int randomSeed = 1337;
        [SerializeField] [Range(0.25f, 2.0f)] private float spacing = 0.58f;
        [SerializeField] [Range(0f, 0.5f)] private float positionJitter = 0.44f;
        [SerializeField] [Range(0.01f, 0.25f)] private float clumpingScale = 0.055f;
        [SerializeField] [Range(0f, 0.8f)] private float clumpingThreshold = 0.22f;

        [Header("Proporção dos Estilos")]
        [SerializeField] [Range(0f, 1f)] private float tallGrassChance = 0.30f;
        [SerializeField] [Range(0f, 1f)] private float flowerChance = 0.15f;
        [SerializeField] private Vector2 scaleRange = new Vector2(0.85f, 1.48f);
        [SerializeField] [Range(0f, 1f)] private float terrainNormalAlignment = 0.35f;

        [Header("Performance e Culling")]
        [SerializeField] private Camera targetCamera;
        [SerializeField] private float maxRenderDistance = 90f;
        [SerializeField] private bool receiveShadows = true;

        private readonly List<GrassChunk> chunks = new List<GrassChunk>();
        private readonly Plane[] frustumPlanes = new Plane[6];
        private MaterialPropertyBlock propertyBlock;
        private int chunksX;
        private int chunksZ;
        private Vector3 fieldOrigin;
        private bool _voxelEventsBound;

        public int ActiveChunkCount => chunks.Count;
        public int TotalInstanceCount { get; private set; }

        private class GrassChunk
        {
            public Bounds Bounds;
            public Matrix4x4[][] CommonBatches;
            public Matrix4x4[][] TallBatches;
            public Matrix4x4[][] FlowerBatches;
            public bool HasInstances;
        }

        private void Awake()
        {
            propertyBlock = new MaterialPropertyBlock();
            if (grassMaterial != null)
            {
                grassMaterial.enableInstancing = true;
            }
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
            }
        }

        private void Start()
        {
            BindVoxelWorldEvents();
            var vwm = MagicWorld.VoxelWorld.VoxelWorldManager.Instance;
            if (vwm == null)
            {
                BuildGrassField();
            }
            else if (vwm.IsWorldReady)
            {
                BuildGrassField();
            }
        }

        private void OnDestroy()
        {
            UnbindVoxelWorldEvents();
        }

        private void BindVoxelWorldEvents()
        {
            if (_voxelEventsBound) return;
            var vwm = MagicWorld.VoxelWorld.VoxelWorldManager.Instance;
            if (vwm == null) return;

            vwm.OnWorldGenerated += HandleWorldGenerated;
            vwm.OnAllChunksReady += HandleWorldGenerated;
            vwm.OnTerrainChunkRebuilt += RebuildChunkAt;
            _voxelEventsBound = true;
        }

        private void UnbindVoxelWorldEvents()
        {
            if (!_voxelEventsBound) return;
            var vwm = MagicWorld.VoxelWorld.VoxelWorldManager.Instance;
            if (vwm != null)
            {
                vwm.OnWorldGenerated -= HandleWorldGenerated;
                vwm.OnAllChunksReady -= HandleWorldGenerated;
                vwm.OnTerrainChunkRebuilt -= RebuildChunkAt;
            }
            _voxelEventsBound = false;
        }

        private void HandleWorldGenerated()
        {
            BuildGrassField();
        }

        private void Update()
        {
            if (!_voxelEventsBound && MagicWorld.VoxelWorld.VoxelWorldManager.Instance != null)
            {
                BindVoxelWorldEvents();
            }

            if (TotalInstanceCount == 0 && MagicWorld.VoxelWorld.VoxelWorldManager.Instance != null && MagicWorld.VoxelWorld.VoxelWorldManager.Instance.IsWorldReady)
            {
                BuildGrassField();
            }

            if (grassMaterial == null || chunks.Count == 0)
            {
                return;
            }

            if (targetCamera == null || !targetCamera.isActiveAndEnabled)
            {
                targetCamera = Camera.main;
                if (targetCamera == null || !targetCamera.isActiveAndEnabled)
                {
                    return;
                }
            }

            GeometryUtility.CalculateFrustumPlanes(targetCamera, frustumPlanes);
            Vector3 camPos = targetCamera.transform.position;
            float maxDistSqr = maxRenderDistance * maxRenderDistance;

            for (int i = 0; i < chunks.Count; i++)
            {
                GrassChunk chunk = chunks[i];
                if (!chunk.HasInstances)
                {
                    continue;
                }

                float sqrDist = chunk.Bounds.SqrDistance(camPos);
                if (sqrDist > maxDistSqr)
                {
                    continue;
                }

                if (!GeometryUtility.TestPlanesAABB(frustumPlanes, chunk.Bounds))
                {
                    continue;
                }

                DrawBatches(commonGrassMesh, chunk.CommonBatches);
                DrawBatches(tallGrassMesh, chunk.TallBatches);
                DrawBatches(flowerGrassMesh, chunk.FlowerBatches);
            }
        }

        [ContextMenu("Rebuild Grass Field")]
        public void BuildGrassField()
        {
            chunks.Clear();
            TotalInstanceCount = 0;

            if (grassMaterial == null || (commonGrassMesh == null && tallGrassMesh == null && flowerGrassMesh == null))
            {
                return;
            }

            grassMaterial.enableInstancing = true;
            Physics.SyncTransforms();

            chunksX = Mathf.Max(1, Mathf.CeilToInt(fieldSize.x / chunkSize));
            chunksZ = Mathf.Max(1, Mathf.CeilToInt(fieldSize.y / chunkSize));
            fieldOrigin = transform.position - new Vector3(fieldSize.x * 0.5f, 0f, fieldSize.y * 0.5f);

            for (int cx = 0; cx < chunksX; cx++)
            {
                for (int cz = 0; cz < chunksZ; cz++)
                {
                    GrassChunk c = BuildSingleChunk(cx, cz);
                    chunks.Add(c);
                    TotalInstanceCount += CountChunkInstances(c);
                }
            }
        }

        private static int CountChunkInstances(GrassChunk c)
        {
            if (c == null || !c.HasInstances) return 0;
            int total = 0;
            if (c.CommonBatches != null) for (int i = 0; i < c.CommonBatches.Length; i++) total += c.CommonBatches[i].Length;
            if (c.TallBatches != null) for (int i = 0; i < c.TallBatches.Length; i++) total += c.TallBatches[i].Length;
            if (c.FlowerBatches != null) for (int i = 0; i < c.FlowerBatches.Length; i++) total += c.FlowerBatches[i].Length;
            return total;
        }

        public void RebuildChunkAt(Vector3 worldPosition)
        {
            if (chunks.Count == 0)
            {
                return;
            }

            Physics.SyncTransforms();

            int cx = Mathf.FloorToInt((worldPosition.x - fieldOrigin.x) / chunkSize);
            int cz = Mathf.FloorToInt((worldPosition.z - fieldOrigin.z) / chunkSize);

            if (cx < 0 || cx >= chunksX || cz < 0 || cz >= chunksZ)
            {
                return;
            }

            int index = cx * chunksZ + cz;
            if (index >= 0 && index < chunks.Count)
            {
                chunks[index] = BuildSingleChunk(cx, cz);
            }
        }

        private GrassChunk BuildSingleChunk(int cx, int cz)
        {
            List<Matrix4x4> commonList = new List<Matrix4x4>();
            List<Matrix4x4> tallList = new List<Matrix4x4>();
            List<Matrix4x4> flowerList = new List<Matrix4x4>();

            float minX = fieldOrigin.x + cx * chunkSize;
            float maxX = Mathf.Min(minX + chunkSize, fieldOrigin.x + fieldSize.x);
            float minZ = fieldOrigin.z + cz * chunkSize;
            float maxZ = Mathf.Min(minZ + chunkSize, fieldOrigin.z + fieldSize.y);

            Vector3 minBounds = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 maxBounds = new Vector3(float.MinValue, float.MinValue, float.MinValue);

            Random.State previousState = Random.state;
            Random.InitState(randomSeed ^ (cx * 73856093) ^ (cz * 19349663));

            for (float x = minX; x < maxX; x += spacing)
            {
                for (float z = minZ; z < maxZ; z += spacing)
                {
                    float jitterX = Random.Range(-positionJitter, positionJitter) * spacing;
                    float jitterZ = Random.Range(-positionJitter, positionJitter) * spacing;
                    float sampleX = x + jitterX;
                    float sampleZ = z + jitterZ;

                    float clumpNoise = Mathf.PerlinNoise(sampleX * clumpingScale + 100f, sampleZ * clumpingScale + 100f);
                    if (clumpNoise < clumpingThreshold)
                    {
                        continue;
                    }

                    Vector3 rayOrigin = new Vector3(sampleX, transform.position.y + raycastStartHeight, sampleZ);
                    if (!Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, raycastMaxDistance, terrainLayer, QueryTriggerInteraction.Ignore))
                    {
                        continue;
                    }

                    if (hit.normal.y < minSurfaceNormalY)
                    {
                        continue;
                    }

                    // Nunca plantar grama dentro do lago cristalino ou sobre pilares/ruinas
                    var vwmCheck = MagicWorld.VoxelWorld.VoxelWorldManager.Instance;
                    if (vwmCheck != null && hit.point.y <= vwmCheck.LakeWaterLevelY + 0.25f &&
                        vwmCheck.IsInsideLakeProtectedZone(sampleX, sampleZ, -2.0f))
                    {
                        continue;
                    }

                    Quaternion tilt = Quaternion.FromToRotation(Vector3.up, Vector3.Slerp(Vector3.up, hit.normal, terrainNormalAlignment));
                    Quaternion yaw = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                    Quaternion rotation = tilt * yaw;

                    float densityScale = Mathf.Lerp(scaleRange.x, scaleRange.y, clumpNoise);
                    float finalScale = densityScale * Random.Range(0.85f, 1.15f);
                    Vector3 scale = new Vector3(finalScale, finalScale * Random.Range(0.85f, 1.2f), finalScale);

                    Matrix4x4 matrix = Matrix4x4.TRS(hit.point, rotation, scale);

                    float roll = Random.value;
                    if (flowerGrassMesh != null && roll < flowerChance)
                    {
                        flowerList.Add(matrix);
                    }
                    else if (tallGrassMesh != null && roll < flowerChance + tallGrassChance && clumpNoise > 0.55f)
                    {
                        tallList.Add(matrix);
                    }
                    else if (commonGrassMesh != null)
                    {
                        commonList.Add(matrix);
                    }

                    minBounds = Vector3.Min(minBounds, hit.point);
                    maxBounds = Vector3.Max(maxBounds, hit.point + Vector3.up * 1.5f);
                }
            }

            Random.state = previousState;

            GrassChunk chunk = new GrassChunk();
            chunk.CommonBatches = SplitIntoBatches(commonList);
            chunk.TallBatches = SplitIntoBatches(tallList);
            chunk.FlowerBatches = SplitIntoBatches(flowerList);
            chunk.HasInstances = commonList.Count > 0 || tallList.Count > 0 || flowerList.Count > 0;

            if (chunk.HasInstances)
            {
                Bounds bounds = new Bounds();
                bounds.SetMinMax(minBounds, maxBounds);
                chunk.Bounds = bounds;
            }

            return chunk;
        }

        private Matrix4x4[][] SplitIntoBatches(List<Matrix4x4> matrices)
        {
            if (matrices.Count == 0)
            {
                return null;
            }

            int batchCount = Mathf.CeilToInt(matrices.Count / (float)MaxInstancesPerBatch);
            Matrix4x4[][] batches = new Matrix4x4[batchCount][];

            for (int b = 0; b < batchCount; b++)
            {
                int startIndex = b * MaxInstancesPerBatch;
                int count = Mathf.Min(MaxInstancesPerBatch, matrices.Count - startIndex);
                Matrix4x4[] batch = new Matrix4x4[count];
                matrices.CopyTo(startIndex, batch, 0, count);
                batches[b] = batch;
            }

            return batches;
        }

        private void DrawBatches(Mesh mesh, Matrix4x4[][] batches)
        {
            if (mesh == null || batches == null)
            {
                return;
            }

            for (int i = 0; i < batches.Length; i++)
            {
                Graphics.DrawMeshInstanced(
                    mesh,
                    0,
                    grassMaterial,
                    batches[i],
                    batches[i].Length,
                    propertyBlock,
                    ShadowCastingMode.Off,
                    receiveShadows,
                    gameObject.layer,
                    null,
                    LightProbeUsage.Off
                );
            }
        }
    }
}