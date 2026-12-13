using System.Collections.Generic;
using UnityEngine;

namespace MagicWorld.VoxelWorld
{
    /// <summary>
    /// Chunk Voxel 16x32x16 otimizado com Face Culling, UVs locais (0..1) para contorno de nanquim,
    /// UV2 de emissão para blocos mágicos e Ambient Occlusion (AO) por vértice no canal Color.a
    /// (com inversão automática de diagonal para evitar artefatos de sombreamento).
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider))]
    public sealed class VoxelChunk : MonoBehaviour
    {
        public const int SizeX = 16;
        public const int SizeY = 32;
        public const int SizeZ = 16;

        private readonly BlockType[,,] _blocks = new BlockType[SizeX, SizeY, SizeZ];
        private readonly float[,,] _densities = new float[SizeX, SizeY, SizeZ];
        private VoxelWorldManager _world;
        private Vector2Int _chunkCoord;
        private float _blockSize = 1f;

        private MeshFilter _meshFilter;
        private MeshRenderer _meshRenderer;
        private MeshCollider _meshCollider;
        private Mesh _mesh;

        private MeshFilter _waterMeshFilter;
        private MeshRenderer _waterMeshRenderer;
        private Mesh _waterMesh;

        private readonly List<Vector3> _verts = new List<Vector3>(4096);
        private readonly List<int> _tris = new List<int>(6144);
        private readonly List<Vector3> _normals = new List<Vector3>(4096);
        private readonly List<Color> _colors = new List<Color>(4096);
        private readonly List<Vector2> _uvs = new List<Vector2>(4096);
        private readonly List<Vector2> _uv2s = new List<Vector2>(4096);

        private readonly List<Vector3> _wVerts = new List<Vector3>(512);
        private readonly List<int> _wTris = new List<int>(768);
        private readonly List<Vector3> _wNormals = new List<Vector3>(512);
        private readonly List<Color> _wColors = new List<Color>(512);
        private readonly List<Vector2> _wUvs = new List<Vector2>(512);

        private static readonly Vector3Int[] FaceDirs =
        {
            new Vector3Int(0, 1, 0),   // 0: +Y Top
            new Vector3Int(0, -1, 0),  // 1: -Y Bottom
            new Vector3Int(1, 0, 0),   // 2: +X Right
            new Vector3Int(-1, 0, 0),  // 3: -X Left
            new Vector3Int(0, 0, 1),   // 4: +Z Front
            new Vector3Int(0, 0, -1)   // 5: -Z Back
        };

        private static readonly Vector3[,] FaceVertices =
        {
            // +Y Top
            { new Vector3(0, 1, 0), new Vector3(0, 1, 1), new Vector3(1, 1, 1), new Vector3(1, 1, 0) },
            // -Y Bottom
            { new Vector3(0, 0, 1), new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(1, 0, 1) },
            // +X Right
            { new Vector3(1, 0, 0), new Vector3(1, 1, 0), new Vector3(1, 1, 1), new Vector3(1, 0, 1) },
            // -X Left
            { new Vector3(0, 0, 1), new Vector3(0, 1, 1), new Vector3(0, 1, 0), new Vector3(0, 0, 0) },
            // +Z Front
            { new Vector3(1, 0, 1), new Vector3(1, 1, 1), new Vector3(0, 1, 1), new Vector3(0, 0, 1) },
            // -Z Back
            { new Vector3(0, 0, 0), new Vector3(0, 1, 0), new Vector3(1, 1, 0), new Vector3(1, 0, 0) }
        };

        // Tangentes (uAxis, vAxis) por face para cálculo exato de AO por vértice
        private static readonly Vector3Int[] FaceUAxes =
        {
            new Vector3Int(1, 0, 0),   // +Y
            new Vector3Int(1, 0, 0),   // -Y
            new Vector3Int(0, 0, 1),   // +X
            new Vector3Int(0, 0, -1),  // -X
            new Vector3Int(-1, 0, 0),  // +Z
            new Vector3Int(1, 0, 0)    // -Z
        };

        private static readonly Vector3Int[] FaceVAxes =
        {
            new Vector3Int(0, 0, 1),   // +Y
            new Vector3Int(0, 0, -1),  // -Y
            new Vector3Int(0, 1, 0),   // +X
            new Vector3Int(0, 1, 0),   // -X
            new Vector3Int(0, 1, 0),   // +Z
            new Vector3Int(0, 1, 0)    // -Z
        };

        private static readonly Vector2[] QuadUVs =
        {
            new Vector2(0f, 0f),
            new Vector2(0f, 1f),
            new Vector2(1f, 1f),
            new Vector2(1f, 0f)
        };

        // Sinais (du, dv) correspondentes aos 4 vértices de cada face em FaceVertices
        private static readonly Vector2Int[] VertexTangentSigns =
        {
            new Vector2Int(-1, -1),
            new Vector2Int(-1,  1),
            new Vector2Int( 1,  1),
            new Vector2Int( 1, -1)
        };

        private static readonly float[] AoLookup = { 1.0f, 0.82f, 0.65f, 0.50f };

        public Vector2Int ChunkCoord => _chunkCoord;

        public void Initialize(VoxelWorldManager world, Vector2Int coord, float blockSize, Material sharedMaterial, Material waterMaterial = null)
        {
            _world = world;
            _chunkCoord = coord;
            _blockSize = blockSize;

            _meshFilter = GetComponent<MeshFilter>();
            _meshRenderer = GetComponent<MeshRenderer>();
            _meshCollider = GetComponent<MeshCollider>();

            if (sharedMaterial != null) _meshRenderer.sharedMaterial = sharedMaterial;

            _mesh = new Mesh { name = $"VoxelChunk_{coord.x}_{coord.y}" };
            _mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            _meshFilter.sharedMesh = _mesh;

            // Malha de água separada SEM MeshCollider (permite mergulhar e nadar!)
            GameObject waterGo = new GameObject("WaterMesh");
            waterGo.transform.SetParent(transform, false);
            _waterMeshFilter = waterGo.AddComponent<MeshFilter>();
            _waterMeshRenderer = waterGo.AddComponent<MeshRenderer>();
            _waterMeshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _waterMeshRenderer.receiveShadows = false;
            if (waterMaterial != null) _waterMeshRenderer.sharedMaterial = waterMaterial;

            _waterMesh = new Mesh { name = $"VoxelWater_{coord.x}_{coord.y}" };
            _waterMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            _waterMeshFilter.sharedMesh = _waterMesh;
        }

        public BlockType GetLocalBlock(int lx, int ly, int lz)
        {
            if (lx < 0 || lx >= SizeX || ly < 0 || ly >= SizeY || lz < 0 || lz >= SizeZ)
                return BlockType.Air;
            return _blocks[lx, ly, lz];
        }

        public void SetLocalBlock(int lx, int ly, int lz, BlockType type)
        {
            if (lx < 0 || lx >= SizeX || ly < 0 || ly >= SizeY || lz < 0 || lz >= SizeZ)
                return;
            _blocks[lx, ly, lz] = type;
        }

        public float GetLocalDensity(int lx, int ly, int lz)
        {
            if (lx < 0 || lx >= SizeX || ly < 0 || ly >= SizeY || lz < 0 || lz >= SizeZ)
                return 0f;
            return _densities[lx, ly, lz];
        }

        public void SetLocalDensity(int lx, int ly, int lz, float density)
        {
            if (lx < 0 || lx >= SizeX || ly < 0 || ly >= SizeY || lz < 0 || lz >= SizeZ)
                return;
            _densities[lx, ly, lz] = Mathf.Clamp01(density);
        }

        public void RebuildMesh()
        {
            // 1. Malha orgânica Marching Cubes a partir do campo escalar de densidade (0..1, IsoLevel = 0.5)
            MarchingCubesMesher.BuildChunkMesh(_world, _chunkCoord, _densities, _blockSize, _verts, _tris, _normals);

            _mesh.Clear();
            if (_verts.Count > 0)
            {
                _mesh.SetVertices(_verts);
                _mesh.SetTriangles(_tris, 0);
                _mesh.SetNormals(_normals);
                _mesh.RecalculateBounds();
            }

            _meshCollider.sharedMesh = null;
            if (_verts.Count > 0)
                _meshCollider.sharedMesh = _mesh;

            // 2. Malha de água separada (sem collider, permite mergulhar e nadar no lago)
            _wVerts.Clear();
            _wTris.Clear();
            _wNormals.Clear();
            _wColors.Clear();
            _wUvs.Clear();

            int baseWx = _chunkCoord.x * SizeX;
            int baseWz = _chunkCoord.y * SizeZ;

            for (int x = 0; x < SizeX; x++)
            {
                for (int y = 0; y < SizeY; y++)
                {
                    for (int z = 0; z < SizeZ; z++)
                    {
                        if (_blocks[x, y, z] != BlockType.Water) continue;
                        int wx = baseWx + x;
                        int wz = baseWz + z;
                        for (int f = 0; f < 6; f++)
                        {
                            Vector3Int d = FaceDirs[f];
                            if (GetBlockAtLocalOrWorld(x + d.x, y + d.y, z + d.z, wx + d.x, wz + d.z) == BlockType.Air)
                                AddWaterFace(x, y, z, f, wx, wz);
                        }
                    }
                }
            }

            if (_waterMesh != null)
            {
                _waterMesh.Clear();
                if (_wVerts.Count > 0)
                {
                    _waterMesh.SetVertices(_wVerts);
                    _waterMesh.SetTriangles(_wTris, 0);
                    _waterMesh.SetNormals(_wNormals);
                    _waterMesh.SetColors(_wColors);
                    _waterMesh.SetUVs(0, _wUvs);
                    _waterMesh.RecalculateBounds();
                }
            }
        }

        private BlockType GetBlockAtLocalOrWorld(int lx, int ly, int lz, int wx, int wz)
        {
            if (ly < 0 || ly >= SizeY) return BlockType.Air;
            if (lx >= 0 && lx < SizeX && lz >= 0 && lz < SizeZ)
                return _blocks[lx, ly, lz];
            return _world != null ? _world.GetBlockWorld(wx, ly, wz) : BlockType.Air;
        }

        private bool IsSolidAt(int lx, int ly, int lz, int wx, int wz)
        {
            return VoxelBlockColors.IsSolid(GetBlockAtLocalOrWorld(lx, ly, lz, wx, wz));
        }

        private void AddWaterFace(int lx, int ly, int lz, int faceDir, int wx, int wz)
        {
            int startIdx = _wVerts.Count;
            Vector3 origin = new Vector3(lx * _blockSize, ly * _blockSize, lz * _blockSize);
            Vector3 normal = FaceDirs[faceDir];

            // Detecta se encosta em bloco sólido na margem para ativar espuma clara no shader!
            bool touchesShore =
                IsSolidAt(lx + 1, ly, lz, wx + 1, wz) ||
                IsSolidAt(lx - 1, ly, lz, wx - 1, wz) ||
                IsSolidAt(lx, ly, lz + 1, wx, wz + 1) ||
                IsSolidAt(lx, ly, lz - 1, wx, wz - 1);
            Color wCol = new Color(1f, 1f, 1f, touchesShore ? 1f : 0f);

            for (int i = 0; i < 4; i++)
            {
                Vector3 v = FaceVertices[faceDir, i] * _blockSize;
                if (faceDir == 0 && v.y > 0.5f * _blockSize) v.y -= 0.12f * _blockSize; // Superfície ligeiramente abaixo da borda
                _wVerts.Add(origin + v);
                _wNormals.Add(normal);
                _wColors.Add(wCol);
                _wUvs.Add(QuadUVs[i]);
            }

            _wTris.Add(startIdx);
            _wTris.Add(startIdx + 1);
            _wTris.Add(startIdx + 2);
            _wTris.Add(startIdx);
            _wTris.Add(startIdx + 2);
            _wTris.Add(startIdx + 3);
        }

        private float ComputeVertexAO(int lx, int ly, int lz, int wx, int wz, Vector3Int n, Vector3Int u, Vector3Int v, Vector2Int sign)
        {
            // Verifica os 3 blocos vizinhos no plano adjacente (side1, side2 e corner diagonal)
            Vector3Int s1 = n + u * sign.x;
            Vector3Int s2 = n + v * sign.y;
            Vector3Int cr = n + u * sign.x + v * sign.y;

            bool b1 = IsSolidAt(lx + s1.x, ly + s1.y, lz + s1.z, wx + s1.x, wz + s1.z);
            bool b2 = IsSolidAt(lx + s2.x, ly + s2.y, lz + s2.z, wx + s2.x, wz + s2.z);

            int occluders;
            if (b1 && b2)
            {
                occluders = 3;
            }
            else
            {
                bool bc = IsSolidAt(lx + cr.x, ly + cr.y, lz + cr.z, wx + cr.x, wz + cr.z);
                occluders = (b1 ? 1 : 0) + (b2 ? 1 : 0) + (bc ? 1 : 0);
            }

            return AoLookup[occluders];
        }

        private void AddFace(int lx, int ly, int lz, int faceDir, BlockType type, int wx, int wy, int wz)
        {
            int startIdx = _verts.Count;
            Vector3 origin = new Vector3(lx * _blockSize, ly * _blockSize, lz * _blockSize);
            Vector3Int normal = FaceDirs[faceDir];
            Vector3Int uAxis = FaceUAxes[faceDir];
            Vector3Int vAxis = FaceVAxes[faceDir];

            Color baseCol = VoxelBlockColors.GetFaceColor(type, faceDir, wx, wy, wz);
            Vector2 emissiveUv2 = VoxelBlockColors.IsEmissive(type) ? new Vector2(1f, 0f) : Vector2.zero;

            float ao0 = ComputeVertexAO(lx, ly, lz, wx, wz, normal, uAxis, vAxis, VertexTangentSigns[0]);
            float ao1 = ComputeVertexAO(lx, ly, lz, wx, wz, normal, uAxis, vAxis, VertexTangentSigns[1]);
            float ao2 = ComputeVertexAO(lx, ly, lz, wx, wz, normal, uAxis, vAxis, VertexTangentSigns[2]);
            float ao3 = ComputeVertexAO(lx, ly, lz, wx, wz, normal, uAxis, vAxis, VertexTangentSigns[3]);

            float[] aos = { ao0, ao1, ao2, ao3 };

            for (int i = 0; i < 4; i++)
            {
                _verts.Add(origin + FaceVertices[faceDir, i] * _blockSize);
                _normals.Add(normal);
                _colors.Add(new Color(baseCol.r, baseCol.g, baseCol.b, aos[i]));
                _uvs.Add(QuadUVs[i]);
                _uv2s.Add(emissiveUv2);
            }

            // Inverte a diagonal do quad quando necessário para evitar artefatos de interpolação de AO!
            if (ao0 + ao2 < ao1 + ao3)
            {
                _tris.Add(startIdx + 1);
                _tris.Add(startIdx + 2);
                _tris.Add(startIdx + 3);
                _tris.Add(startIdx + 1);
                _tris.Add(startIdx + 3);
                _tris.Add(startIdx);
            }
            else
            {
                _tris.Add(startIdx);
                _tris.Add(startIdx + 1);
                _tris.Add(startIdx + 2);
                _tris.Add(startIdx);
                _tris.Add(startIdx + 2);
                _tris.Add(startIdx + 3);
            }
        }

        private void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
            if (_waterMesh != null) Destroy(_waterMesh);
        }
    }
}
