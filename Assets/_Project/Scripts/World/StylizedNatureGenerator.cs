using System.Collections.Generic;
using MagicWorld.Magic.Visuals;
using MagicWorld.VoxelWorld;
using UnityEngine;

namespace MagicWorld.World
{
    /// <summary>
    /// Gerador Procedural de Árvores Estilizadas ("Fluffy Trees" estilo Ghibli/BotW) e Pedras com Musgo:
    /// - Determinístico (usa VoxelWorldManager.FIXED_WORLD_SEED) para consistência 100% no GameMode.Shared.
    /// - 2 silhuetas de árvores: Carvalho de Copa Larga (6 clusters de esferas com normais esféricas) e Pinheiro Estilizado.
    /// - Mantém Collider + nome Wood/Tree + FlammableTreeVisual para combustão com Ignis e propagação com Ventus.
    /// </summary>
    public sealed class StylizedNatureGenerator : MonoBehaviour
    {
        public static StylizedNatureGenerator Instance { get; private set; }

        [SerializeField] private int treeCount = 26;
        [SerializeField] private int rockCount = 24;
        [SerializeField] private float scatterRadius = 62f;

        private Material _foliageMat;
        private Material _barkMat;
        private Material _rockMat;
        private Mesh _rockMesh;
        private bool _generated;

        public int SpawnedTreeCount { get; private set; }
        public int SpawnedRockCount { get; private set; }

        public static StylizedNatureGenerator EnsureInstance()
        {
            if (Instance != null) return Instance;
            Instance = FindAnyObjectByType<StylizedNatureGenerator>();
            if (Instance == null)
            {
                GameObject go = new GameObject("StylizedNatureGenerator");
                Instance = go.AddComponent<StylizedNatureGenerator>();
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
            if (Instance == this) Instance = null;
            if (_foliageMat != null) Destroy(_foliageMat);
            if (_barkMat != null) Destroy(_barkMat);
            if (_rockMat != null) Destroy(_rockMat);
            if (_rockMesh != null) Destroy(_rockMesh);
        }

        private void Update()
        {
            if (_generated) return;
            if (VoxelWorldManager.Instance != null && !VoxelWorldManager.Instance.IsWorldReady) return;
            GenerateNature();
        }

        public void GenerateNature()
        {
            if (_generated) return;
            _generated = true;
            EnsureMaterials();

            System.Random rng = new System.Random(VoxelWorldManager.FIXED_WORLD_SEED + 777);
            Vector3 origin = Vector3.zero;

            // 1. Árvores Estilizadas (Carvalho Fluffy + Pinheiro em camadas)
            for (int i = 0; i < treeCount; i++)
            {
                float angle = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float dist = 12f + (float)(rng.NextDouble() * (scatterRadius - 12f));
                float wx = origin.x + Mathf.Cos(angle) * dist;
                float wz = origin.z + Mathf.Sin(angle) * dist;

                if (!TrySampleGround(wx, wz, out Vector3 groundPos, out Vector3 normal)) continue;
                if (normal.y < 0.78f) continue;
                if (VoxelWorldManager.Instance != null && VoxelWorldManager.Instance.IsInsideLakeProtectedZone(wx, wz, 2.0f)) continue;

                bool isPine = dist > scatterRadius * 0.55f || (i % 3 == 0);
                SpawnTree(groundPos, isPine, rng);
                SpawnedTreeCount++;
            }

            // 2. Pedras Estilizadas com Musgo
            for (int i = 0; i < rockCount; i++)
            {
                float angle = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float dist = 8f + (float)(rng.NextDouble() * (scatterRadius - 8f));
                float wx = origin.x + Mathf.Cos(angle) * dist;
                float wz = origin.z + Mathf.Sin(angle) * dist;

                if (!TrySampleGround(wx, wz, out Vector3 groundPos, out Vector3 normal)) continue;
                if (normal.y < 0.65f) continue;

                SpawnRock(groundPos, normal, rng);
                SpawnedRockCount++;
            }
        }

        public GameObject SpawnTree(Vector3 groundPos, bool isPine, System.Random rng = null)
        {
            EnsureMaterials();
            if (rng == null) rng = new System.Random(groundPos.GetHashCode());

            GameObject treeRoot = new GameObject(isPine ? "StylizedPineTree_Wood" : "StylizedOakTree_Wood");
            treeRoot.transform.SetParent(transform, false);
            treeRoot.transform.position = groundPos;
            treeRoot.transform.rotation = Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f);

            float scale = 0.85f + (float)(rng.NextDouble() * 0.45f);
            treeRoot.transform.localScale = Vector3.one * scale;

            // Collider principal no tronco (mantém interatividade com Ignis/Ventus/Nihil)
            CapsuleCollider trunkCol = treeRoot.AddComponent<CapsuleCollider>();
            trunkCol.center = new Vector3(0f, 2.4f, 0f);
            trunkCol.radius = 0.52f;
            trunkCol.height = 4.8f;

            // Tronco orgânico afunilado com leve curvatura
            float trunkH = isPine ? 4.4f : 3.6f;
            GameObject trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            trunk.name = "TreeTrunk_Wood";
            Destroy(trunk.GetComponent<Collider>());
            trunk.transform.SetParent(treeRoot.transform, false);
            trunk.transform.localPosition = new Vector3(0f, trunkH * 0.5f, 0f);
            trunk.transform.localRotation = Quaternion.Euler((float)(rng.NextDouble() - 0.5) * 6f, 0f, (float)(rng.NextDouble() - 0.5) * 6f);
            trunk.transform.localScale = new Vector3(0.56f, trunkH * 0.5f, 0.56f);
            Renderer trunkR = trunk.GetComponent<Renderer>();
            if (trunkR != null) trunkR.sharedMaterial = _barkMat;

            List<Renderer> foliageRends = new List<Renderer>(8);
            Vector3 canopyCenter = new Vector3(0f, trunkH + 1.2f, 0f);

            if (isPine)
            {
                // Pinheiro estilizado em 3 camadas fofas
                float[] layerY = { 2.4f, 3.8f, 5.1f };
                float[] layerR = { 2.4f, 1.85f, 1.25f };
                for (int l = 0; l < 3; l++)
                {
                    GameObject cluster = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    cluster.name = $"PineCanopyLayer_{l}";
                    Destroy(cluster.GetComponent<Collider>());
                    cluster.transform.SetParent(treeRoot.transform, false);
                    cluster.transform.localPosition = new Vector3(0f, layerY[l], 0f);
                    cluster.transform.localScale = new Vector3(layerR[l], layerR[l] * 0.68f, layerR[l]);
                    Renderer r = cluster.GetComponent<Renderer>();
                    if (r != null)
                    {
                        r.sharedMaterial = _foliageMat;
                        foliageRends.Add(r);
                    }
                }
            }
            else
            {
                // 2 galhos saindo do topo do tronco
                for (int b = 0; b < 2; b++)
                {
                    GameObject branch = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    branch.name = $"TreeBranch_{b}";
                    Destroy(branch.GetComponent<Collider>());
                    branch.transform.SetParent(treeRoot.transform, false);
                    float bAngle = b * 160f + (float)(rng.NextDouble() * 40.0);
                    branch.transform.localPosition = new Vector3(0f, trunkH * 0.78f, 0f);
                    branch.transform.localRotation = Quaternion.Euler(32f, bAngle, 0f);
                    branch.transform.localScale = new Vector3(0.24f, 0.95f, 0.24f);
                    Renderer br = branch.GetComponent<Renderer>();
                    if (br != null) br.sharedMaterial = _barkMat;
                }

                // Copa "Fofa" (6 clusters de esferas deslocadas com normais esféricas)
                Vector3[] offsets =
                {
                    new Vector3(0f, 0.45f, 0f),
                    new Vector3(1.15f, 0.05f, 0.40f),
                    new Vector3(-1.10f, 0.10f, 0.55f),
                    new Vector3(0.35f, -0.05f, -1.15f),
                    new Vector3(-0.65f, 0.25f, -0.85f),
                    new Vector3(0.15f, 1.05f, 0.10f)
                };
                float[] sizes = { 2.55f, 1.95f, 1.90f, 1.85f, 1.75f, 1.80f };

                for (int c = 0; c < offsets.Length; c++)
                {
                    GameObject puff = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    puff.name = $"OakCanopyPuff_{c}";
                    Destroy(puff.GetComponent<Collider>());
                    puff.transform.SetParent(treeRoot.transform, false);
                    puff.transform.localPosition = canopyCenter + offsets[c];
                    puff.transform.localScale = new Vector3(sizes[c], sizes[c] * 0.84f, sizes[c]);
                    Renderer r = puff.GetComponent<Renderer>();
                    if (r != null)
                    {
                        r.sharedMaterial = _foliageMat;
                        foliageRends.Add(r);
                    }
                }
            }

            FlammableTreeVisual burnHook = treeRoot.AddComponent<FlammableTreeVisual>();
            burnHook.Initialize(foliageRends.ToArray(), canopyCenter);
            return treeRoot;
        }

        public GameObject SpawnRock(Vector3 groundPos, Vector3 normal, System.Random rng = null)
        {
            EnsureMaterials();
            if (rng == null) rng = new System.Random(groundPos.GetHashCode());

            GameObject rock = new GameObject("StylizedMossRock");
            rock.transform.SetParent(transform, false);
            rock.transform.position = groundPos - Vector3.up * 0.15f;
            rock.transform.rotation = Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f);
            rock.transform.localScale = new Vector3(
                0.9f + (float)rng.NextDouble() * 1.4f,
                0.65f + (float)rng.NextDouble() * 0.9f,
                0.9f + (float)rng.NextDouble() * 1.3f);

            MeshFilter mf = rock.AddComponent<MeshFilter>();
            mf.sharedMesh = _rockMesh;
            MeshRenderer mr = rock.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _rockMat;
            BoxCollider col = rock.AddComponent<BoxCollider>();
            col.size = Vector3.one * 1.35f;
            return rock;
        }

        private void EnsureMaterials()
        {
            if (_foliageMat == null)
            {
                Shader sh = Shader.Find("Custom/Environment/StylizedFoliage") ?? Shader.Find("Universal Render Pipeline/Lit");
                _foliageMat = new Material(sh) { name = "MAT_StylizedFoliage" };
            }
            if (_barkMat == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");
                _barkMat = new Material(sh) { name = "MAT_StylizedBark" };
                Color barkCol = new Color(0.361f, 0.251f, 0.200f, 1f); // #5C4033
                if (_barkMat.HasProperty("_BaseColor")) _barkMat.SetColor("_BaseColor", barkCol);
                if (_barkMat.HasProperty("_Smoothness")) _barkMat.SetFloat("_Smoothness", 0.08f);
            }
            if (_rockMat == null)
            {
                // Usa StylizedVoxelTerrain (que já pinta musgo/grama verde no topo normal.y > 0.7 e pedra estilizada nas laterais!)
                Shader sh = Shader.Find("Custom/Environment/StylizedVoxelTerrain") ?? Shader.Find("Universal Render Pipeline/Lit");
                _rockMat = new Material(sh) { name = "MAT_StylizedMossRock" };
                if (_rockMat.HasProperty("_SlopeThreshold")) _rockMat.SetFloat("_SlopeThreshold", 0.70f);
                if (_rockMat.HasProperty("_VertexColorBlend")) _rockMat.SetFloat("_VertexColorBlend", 0.0f);
            }
            if (_rockMesh == null)
            {
                _rockMesh = BuildFacetedRockMesh();
            }
        }

        private static bool TrySampleGround(float wx, float wz, out Vector3 point, out Vector3 normal)
        {
            point = Vector3.zero;
            normal = Vector3.up;
            if (Physics.Raycast(new Vector3(wx, 60f, wz), Vector3.down, out RaycastHit hit, 120f, ~0, QueryTriggerInteraction.Ignore))
            {
                point = hit.point;
                normal = hit.normal;
                return true;
            }
            return false;
        }

        private static Mesh BuildFacetedRockMesh()
        {
            // Rocha low-poly facetada (esfera de baixa resolução com ruído determinístico nos vértices)
            GameObject tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Mesh src = tmp.GetComponent<MeshFilter>().sharedMesh;
            Mesh m = Instantiate(src);
            m.name = "ProceduralFacetedRockMesh";
            Destroy(tmp);

            Vector3[] verts = m.vertices;
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 v = verts[i];
                float n = Mathf.Sin(v.x * 7.3f + v.y * 5.1f) * Mathf.Cos(v.z * 6.7f);
                verts[i] = v * (0.88f + n * 0.16f);
            }
            m.vertices = verts;
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }
}
