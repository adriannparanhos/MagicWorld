using System.Collections.Generic;
using MagicWorld.Magic.Visuals;
using MagicWorld.VoxelWorld;
using UnityEngine;
using UnityEngine.Rendering;

namespace MagicWorld.World
{
    /// <summary>
    /// Gerador Determinístico do Santuário Arcano com Assets Low Poly Environment - Nature Free (Polytope Studio):
    /// - Árvores naturais (PT_Fruit_Tree_01_green/apples/pears/plums, PT_Pine_Tree_03_green) com FlammableTreeVisual
    /// - Rochas e Menires (PT_Generic_Rock_01, PT_Menhir_Rock_02, PT_Ore_Rock_01, PT_River_Rock_Pile_02) com DestructibleArcaneProp
    /// - Arbustos, flores e cogumelos (PT_Generic_Shrub_01_green, PT_Poppy_02, PT_Caesars_Mushroom_01, tocos e troncos)
    /// - Lago Cristalino Interativo (InteractiveWaterZone) com Ponte de Madeira (PT_Wooden_Bridge_02) e rochas de margem
    /// - Ruínas Arcanas e Ilhas Flutuantes no céu com amplo espaço aéreo livre para voo Mach 1 / Mach 2!
    /// - 100% determinístico via VoxelWorldManager.FIXED_WORLD_SEED para sincronia no Photon Fusion 2 (GameMode.Shared).
    /// </summary>
    public sealed class StylizedNatureGenerator : MonoBehaviour
    {
        public static StylizedNatureGenerator Instance { get; private set; }

        [SerializeField] private int treeClusterCount = 12;
        [SerializeField] private int rockCount = 24;
        [SerializeField] private int shrubCount = 26;
        [SerializeField] private int detailPropCount = 34;
        [SerializeField] private float scatterRadius = 86f;

        // Polytope Nature Free Prefabs (Resources/Environment/NatureFree/)
        private GameObject[] _natureTreePrefabs;
        private GameObject[] _natureRockPrefabs;
        private GameObject _menhirPrefab;
        private GameObject _riverRockPilePrefab;
        private GameObject _shrubPrefab;
        private GameObject _poppyPrefab;
        private GameObject _mushroomPrefab;
        private GameObject _grassClumpPrefab;
        private GameObject _stumpPrefab;
        private GameObject _logsPrefab;
        private GameObject _bridgePrefab;

        // Arcane Landmarks (kept for floating verticality & sanctuary arches)
        private GameObject _ruinArchPrefab;
        private GameObject _ruinPillarPrefab;
        private GameObject _ruinBrokenPillarPrefab;
        private GameObject _floatingIslandPrefab;
        private GameObject _floatingCrystalPrefab;

        private bool _generated;

        public int SpawnedTreeCount { get; private set; }
        public int SpawnedRockCount { get; private set; }
        public int SpawnedShrubCount { get; private set; }
        public int SpawnedRuinCount { get; private set; }
        public int SpawnedIslandCount { get; private set; }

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
        }

        private void Update()
        {
            if (_generated) return;
            if (VoxelWorldManager.Instance != null && !VoxelWorldManager.Instance.IsWorldReady) return;
            GenerateNature();
        }

        private void LoadEnvironmentPrefabs()
        {
            if (_natureTreePrefabs == null)
            {
                List<GameObject> trees = new List<GameObject>();
                TryAddRes(trees, "Environment/NatureFree/PT_Fruit_Tree_01_green");
                TryAddRes(trees, "Environment/NatureFree/PT_Pine_Tree_03_green");
                TryAddRes(trees, "Environment/NatureFree/PT_Fruit_Tree_01_apples");
                TryAddRes(trees, "Environment/NatureFree/PT_Fruit_Tree_01_plums");
                TryAddRes(trees, "Environment/NatureFree/PT_Fruit_Tree_01_pears");
                _natureTreePrefabs = trees.ToArray();
            }

            if (_natureRockPrefabs == null)
            {
                List<GameObject> rocks = new List<GameObject>();
                TryAddRes(rocks, "Environment/NatureFree/PT_Generic_Rock_01");
                TryAddRes(rocks, "Environment/NatureFree/PT_Ore_Rock_01");
                TryAddRes(rocks, "Environment/NatureFree/PT_Ore_Rock_01_split");
                TryAddRes(rocks, "Environment/NatureFree/PT_Menhir_Rock_02");
                _natureRockPrefabs = rocks.ToArray();
            }

            if (_menhirPrefab == null) _menhirPrefab = Resources.Load<GameObject>("Environment/NatureFree/PT_Menhir_Rock_02");
            if (_riverRockPilePrefab == null) _riverRockPilePrefab = Resources.Load<GameObject>("Environment/NatureFree/PT_River_Rock_Pile_02");
            if (_shrubPrefab == null) _shrubPrefab = Resources.Load<GameObject>("Environment/NatureFree/PT_Generic_Shrub_01_green");
            if (_poppyPrefab == null) _poppyPrefab = Resources.Load<GameObject>("Environment/NatureFree/PT_Poppy_02");
            if (_mushroomPrefab == null) _mushroomPrefab = Resources.Load<GameObject>("Environment/NatureFree/PT_Caesars_Mushroom_01");
            if (_grassClumpPrefab == null) _grassClumpPrefab = Resources.Load<GameObject>("Environment/NatureFree/PT_Grass_02");
            if (_stumpPrefab == null) _stumpPrefab = Resources.Load<GameObject>("Environment/NatureFree/PT_Fruit_Tree_01_stump");
            if (_logsPrefab == null) _logsPrefab = Resources.Load<GameObject>("Environment/NatureFree/PT_Pine_Tree_03_logs");
            if (_bridgePrefab == null) _bridgePrefab = Resources.Load<GameObject>("Environment/NatureFree/PT_Wooden_Bridge_02");

            if (_ruinArchPrefab == null) _ruinArchPrefab = Resources.Load<GameObject>("Environment/PF_ArcaneRuin_Arch");
            if (_ruinPillarPrefab == null) _ruinPillarPrefab = Resources.Load<GameObject>("Environment/PF_ArcaneRuin_Pillar");
            if (_ruinBrokenPillarPrefab == null) _ruinBrokenPillarPrefab = Resources.Load<GameObject>("Environment/PF_ArcaneRuin_BrokenPillar");
            if (_floatingIslandPrefab == null) _floatingIslandPrefab = Resources.Load<GameObject>("Environment/PF_FloatingIsland");
            if (_floatingCrystalPrefab == null) _floatingCrystalPrefab = Resources.Load<GameObject>("Environment/PF_FloatingCrystal");
        }

        private static void TryAddRes(List<GameObject> list, string resPath)
        {
            GameObject go = Resources.Load<GameObject>(resPath);
            if (go != null) list.Add(go);
        }

        public void GenerateNature()
        {
            if (_generated) return;
            _generated = true;
            LoadEnvironmentPrefabs();

            System.Random rng = new System.Random(VoxelWorldManager.FIXED_WORLD_SEED + 777);

            // 1. Lago Cristalino Interativo + Ponte de Madeira + Pedras de Margem
            SetupInteractiveLakeZone(rng);

            // 2. Santuário Arcano (Arcos + Menires / Pilares Destrutíveis) com centro aberto para combate PvP!
            SpawnArcaneRuinsSanctuary(rng);

            // 3. Ilhas Flutuantes e Cristais no Céu (Verticalidade limpa para Mach 1 / Mach 2)
            SpawnFloatingSkyIslands(rng);

            // 4. Bosques Naturais em Clusters (mantendo linhas de visão abertas no centro da arena!)
            SpawnNaturalTreeGroves(rng);

            // 5. Rochas e Afloramentos Destrutíveis (PT_Generic_Rock_01, PT_Ore_Rock_01, PT_Menhir_Rock_02)
            for (int i = 0; i < rockCount; i++)
            {
                float angle = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float dist = 16f + (float)(rng.NextDouble() * (scatterRadius - 16f));
                float wx = Mathf.Cos(angle) * dist;
                float wz = Mathf.Sin(angle) * dist;

                if (!TrySampleGround(wx, wz, out Vector3 groundPos, out Vector3 normal)) continue;
                if (normal.y < 0.65f) continue;
                if (VoxelWorldManager.Instance != null && VoxelWorldManager.Instance.IsInsideLakeProtectedZone(wx, wz, 1.5f)) continue;

                SpawnRock(groundPos, normal, rng);
                SpawnedRockCount++;
            }

            // 6. Arbustos Inflamáveis (PT_Generic_Shrub_01_green) + Flores, Cogumelos e Tocos
            SpawnShrubsAndForestFloorDetails(rng);
        }

        private void SetupInteractiveLakeZone(System.Random rng)
        {
            VoxelWorldManager vwm = VoxelWorldManager.Instance;
            Vector3 lakePos = vwm != null ? vwm.LakeCenterWorld : new Vector3(-24f, 6.95f, -12f);
            float lakeRadius = vwm != null ? vwm.LakeRadiusWorld + 1.5f : 13.0f;

            if (FindAnyObjectByType<InteractiveWaterZone>() == null)
            {
                GameObject waterRoot = new GameObject("InteractiveCrystalLakeZone");
                waterRoot.transform.SetParent(transform, false);
                waterRoot.transform.position = new Vector3(lakePos.x, lakePos.y - 0.08f, lakePos.z);

                GameObject disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                disc.name = "CrystalLakeSurface";
                Collider col = disc.GetComponent<Collider>();
                if (col != null) Destroy(col);
                disc.transform.SetParent(waterRoot.transform, false);
                disc.transform.localPosition = Vector3.zero;
                disc.transform.localScale = new Vector3(lakeRadius * 2f, 0.04f, lakeRadius * 2f);

                MeshRenderer mr = disc.GetComponent<MeshRenderer>();
                if (mr != null)
                {
                    Shader wSh = Shader.Find("MagicWorld/VoxelAnimeWater") ?? Shader.Find("Universal Render Pipeline/Unlit");
                    Material wMat = new Material(wSh) { name = "MAT_CrystalLakeSurface" };
                    mr.sharedMaterial = wMat;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                }

                InteractiveWaterZone zone = waterRoot.AddComponent<InteractiveWaterZone>();
                zone.Configure(waterRoot.transform.position, lakeRadius, mr);
            }

            // Decora a margem do lago com pedras de rio (PT_River_Rock_Pile_02) e ponte de madeira (PT_Wooden_Bridge_02)
            if (_riverRockPilePrefab != null)
            {
                for (int i = 0; i < 8; i++)
                {
                    float ang = (i / 8f) * Mathf.PI * 2f + 0.25f;
                    float wx = lakePos.x + Mathf.Cos(ang) * (lakeRadius + 0.5f);
                    float wz = lakePos.z + Mathf.Sin(ang) * (lakeRadius + 0.5f);
                    if (!TrySampleGround(wx, wz, out Vector3 gp, out _)) continue;

                    GameObject pile = Instantiate(_riverRockPilePrefab, transform);
                    pile.name = $"LakeRiverRockPile_{i}";
                    pile.transform.position = gp - Vector3.up * 0.12f;
                    pile.transform.rotation = Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f);
                    pile.transform.localScale = Vector3.one * (0.95f + (float)rng.NextDouble() * 0.55f);
                    EnsureDestructible(pile);
                }
            }

            if (_bridgePrefab != null)
            {
                // Ponte de madeira na margem leste voltada para o centro da arena
                Vector3 bridgePos = new Vector3(lakePos.x + lakeRadius * 0.85f, lakePos.y + 0.22f, lakePos.z + 2.0f);
                GameObject bridge = Instantiate(_bridgePrefab, transform);
                bridge.name = "LakeWoodenBridge";
                bridge.transform.position = bridgePos;
                bridge.transform.rotation = Quaternion.Euler(0f, 75f, 0f);
                bridge.transform.localScale = Vector3.one * 1.15f;
            }
        }

        private void SpawnArcaneRuinsSanctuary(System.Random rng)
        {
            // 4 Arcos Monumentais em anel amplo (28m..42m) deixando o centro aberto para duelos rápidos!
            Vector2[] archCoords =
            {
                new Vector2(0f, 30f),
                new Vector2(0f, -30f),
                new Vector2(30f, 0f),
                new Vector2(-44f, 12f)
            };

            for (int i = 0; i < archCoords.Length; i++)
            {
                float wx = archCoords[i].x;
                float wz = archCoords[i].y;
                if (VoxelWorldManager.Instance != null && VoxelWorldManager.Instance.IsInsideLakeProtectedZone(wx, wz, 2.5f)) continue;
                if (!TrySampleGround(wx, wz, out Vector3 gp, out _)) continue;

                if (_ruinArchPrefab != null)
                {
                    GameObject arch = Instantiate(_ruinArchPrefab, transform);
                    arch.name = $"ArcaneSanctuaryArch_{i}";
                    arch.transform.position = gp - Vector3.up * 0.25f;
                    Vector3 toCenter = new Vector3(-wx, 0f, -wz);
                    if (toCenter.sqrMagnitude > 0.01f)
                        arch.transform.rotation = Quaternion.LookRotation(toCenter.normalized, Vector3.up);
                    arch.transform.localScale = Vector3.one * 1.15f;
                    SpawnedRuinCount++;
                }
            }

            // 10 Menires / Pilares Arcanos Destrutíveis em anel tático
            for (int i = 0; i < 10; i++)
            {
                float ang = (i / 10f) * Mathf.PI * 2f + 0.31f;
                float dist = (i % 2 == 0) ? 22.0f : 42.0f;
                float wx = Mathf.Cos(ang) * dist;
                float wz = Mathf.Sin(ang) * dist;
                if (VoxelWorldManager.Instance != null && VoxelWorldManager.Instance.IsInsideLakeProtectedZone(wx, wz, 2.5f)) continue;
                if (!TrySampleGround(wx, wz, out Vector3 gp, out _)) continue;

                GameObject prefab = (i % 3 == 0 && _menhirPrefab != null)
                    ? _menhirPrefab
                    : ((i % 2 == 0) ? _ruinPillarPrefab : _ruinBrokenPillarPrefab);
                if (prefab == null) continue;

                GameObject pillar = Instantiate(prefab, transform);
                pillar.name = prefab == _menhirPrefab ? $"ArcaneMenhir_{i}" : $"ArcanePillar_{i}";
                pillar.transform.position = gp - Vector3.up * 0.20f;
                pillar.transform.rotation = Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f);
                pillar.transform.localScale = Vector3.one * (0.95f + (float)rng.NextDouble() * 0.35f);
                EnsureDestructible(pillar);
                SpawnedRuinCount++;
            }
        }

        private void SpawnFloatingSkyIslands(System.Random rng)
        {
            // Ilhas Flutuantes altas (26m..80m) com amplo corredor central de voo Mach 1 / Mach 2!
            (Vector3 pos, float scale, bool withArch)[] islands =
            {
                (new Vector3(38f, 28f, 34f),  1.15f, true),
                (new Vector3(-40f, 32f, 36f), 1.08f, false),
                (new Vector3(44f, 36f, -36f), 1.25f, true),
                (new Vector3(-52f, 30f, -42f),1.12f, false),
                (new Vector3(0f, 56f, 60f),   1.65f, true),
                (new Vector3(68f, 66f, 12f),  1.50f, false),
                (new Vector3(-66f, 70f, -10f),1.55f, true),
                (new Vector3(14f, 80f, -68f), 1.75f, false),
            };

            GameObject pineTree = _natureTreePrefabs != null && _natureTreePrefabs.Length > 1
                ? _natureTreePrefabs[1]
                : (_natureTreePrefabs != null && _natureTreePrefabs.Length > 0 ? _natureTreePrefabs[0] : null);

            for (int i = 0; i < islands.Length; i++)
            {
                if (_floatingIslandPrefab == null) break;
                GameObject isl = Instantiate(_floatingIslandPrefab, transform);
                isl.name = $"FloatingSkyIsland_{i}";
                isl.transform.position = islands[i].pos;
                isl.transform.rotation = Quaternion.Euler(0f, i * 47f, 0f);
                isl.transform.localScale = Vector3.one * islands[i].scale;

                FloatingRockMover mover = isl.GetComponent<FloatingRockMover>() ?? isl.AddComponent<FloatingRockMover>();
                mover.Initialize(bobSpeed: 0.42f + (i % 3) * 0.11f, bobAmp: 0.80f, rotSpeed: 1.5f * (i % 2 == 0 ? 1f : -1f), phase: i * 1.15f);

                if (islands[i].withArch && _ruinArchPrefab != null)
                {
                    GameObject topArch = Instantiate(_ruinArchPrefab, isl.transform, false);
                    topArch.transform.localPosition = new Vector3(0f, 0.9f, 0f);
                    topArch.transform.localScale = Vector3.one * 0.85f;
                }
                else if (pineTree != null)
                {
                    GameObject topTree = Instantiate(pineTree, isl.transform, false);
                    topTree.transform.localPosition = new Vector3(0f, 0.85f, 0f);
                    topTree.transform.localScale = Vector3.one * 0.85f;
                    WireFlammable(topTree, 4.5f);
                }
                SpawnedIslandCount++;
            }

            if (_floatingCrystalPrefab != null)
            {
                for (int i = 0; i < 8; i++)
                {
                    float ang = (i / 8f) * Mathf.PI * 2f + 0.18f;
                    float dist = 34f + (i % 3) * 22f;
                    float y = 24f + (i % 4) * 16f;
                    GameObject cr = Instantiate(_floatingCrystalPrefab, transform);
                    cr.name = $"SkyArcaneCrystal_{i}";
                    cr.transform.position = new Vector3(Mathf.Cos(ang) * dist, y, Mathf.Sin(ang) * dist);
                    cr.transform.localScale = Vector3.one * (1.2f + (i % 3) * 0.45f);
                    FloatingRockMover mover = cr.GetComponent<FloatingRockMover>() ?? cr.AddComponent<FloatingRockMover>();
                    mover.Initialize(bobSpeed: 0.85f, bobAmp: 1.0f, rotSpeed: 12f, phase: i * 0.9f);
                }
            }
        }

        private void SpawnNaturalTreeGroves(System.Random rng)
        {
            if (_natureTreePrefabs == null || _natureTreePrefabs.Length == 0) return;

            // 12 bosques naturais ao redor da arena (deixando o anel central 0..22m livre para combate!)
            for (int g = 0; g < treeClusterCount; g++)
            {
                float groveAngle = (g / (float)treeClusterCount) * Mathf.PI * 2f + (float)(rng.NextDouble() * 0.35 - 0.175);
                float groveDist = 26f + (float)(rng.NextDouble() * (scatterRadius - 32f));
                float gx = Mathf.Cos(groveAngle) * groveDist;
                float gz = Mathf.Sin(groveAngle) * groveDist;

                int treesInGrove = 2 + rng.Next(3); // 2..4 árvores por bosque
                bool pineGrove = (g % 2 == 0);

                for (int t = 0; t < treesInGrove; t++)
                {
                    float ox = (float)(rng.NextDouble() * 14.0 - 7.0);
                    float oz = (float)(rng.NextDouble() * 14.0 - 7.0);
                    float wx = gx + ox;
                    float wz = gz + oz;

                    if (wx * wx + wz * wz < 20f * 20f) continue; // mantém o centro da arena limpo
                    if (!TrySampleGround(wx, wz, out Vector3 groundPos, out Vector3 normal)) continue;
                    if (normal.y < 0.76f) continue;
                    if (VoxelWorldManager.Instance != null && VoxelWorldManager.Instance.IsInsideLakeProtectedZone(wx, wz, 3.2f)) continue;

                    SpawnTree(groundPos, pineGrove, rng);
                    SpawnedTreeCount++;
                }

                // Toco ou tronco caído próximo ao bosque para realismo orgânico
                if (_stumpPrefab != null || _logsPrefab != null)
                {
                    float sx = gx + (float)(rng.NextDouble() * 10.0 - 5.0);
                    float sz = gz + (float)(rng.NextDouble() * 10.0 - 5.0);
                    if (TrySampleGround(sx, sz, out Vector3 sp, out Vector3 sn) && sn.y > 0.78f &&
                        (VoxelWorldManager.Instance == null || !VoxelWorldManager.Instance.IsInsideLakeProtectedZone(sx, sz, 2.5f)))
                    {
                        GameObject propPrefab = (g % 2 == 0 && _stumpPrefab != null) ? _stumpPrefab : (_logsPrefab ?? _stumpPrefab);
                        if (propPrefab != null)
                        {
                            GameObject prop = Instantiate(propPrefab, transform);
                            prop.name = $"ForestWoodProp_{g}";
                            prop.transform.position = sp - Vector3.up * 0.08f;
                            prop.transform.rotation = Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f);
                            prop.transform.localScale = Vector3.one * (0.95f + (float)rng.NextDouble() * 0.30f);
                            WireFlammable(prop, 1.1f);
                        }
                    }
                }
            }
        }

        private void SpawnShrubsAndForestFloorDetails(System.Random rng)
        {
            if (_shrubPrefab != null)
            {
                for (int i = 0; i < shrubCount; i++)
                {
                    float angle = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                    float dist = 14f + (float)(rng.NextDouble() * (scatterRadius - 16f));
                    float wx = Mathf.Cos(angle) * dist;
                    float wz = Mathf.Sin(angle) * dist;

                    if (!TrySampleGround(wx, wz, out Vector3 gp, out Vector3 normal) || normal.y < 0.72f) continue;
                    if (VoxelWorldManager.Instance != null && VoxelWorldManager.Instance.IsInsideLakeProtectedZone(wx, wz, 1.8f)) continue;

                    GameObject shrub = Instantiate(_shrubPrefab, transform);
                    shrub.name = $"NatureShrub_{i}";
                    shrub.transform.position = gp - Vector3.up * 0.08f;
                    shrub.transform.rotation = Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f);
                    shrub.transform.localScale = Vector3.one * (0.85f + (float)rng.NextDouble() * 0.65f);
                    WireFlammable(shrub, 1.2f);
                    SpawnedShrubCount++;
                }
            }

            // Papoulas vermelhas (matching anime meadow reference!), cogumelos e tufos de grama estilizados
            for (int i = 0; i < detailPropCount; i++)
            {
                float angle = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float dist = 9f + (float)(rng.NextDouble() * (scatterRadius - 14f));
                float wx = Mathf.Cos(angle) * dist;
                float wz = Mathf.Sin(angle) * dist;

                if (!TrySampleGround(wx, wz, out Vector3 gp, out Vector3 normal) || normal.y < 0.78f) continue;
                if (VoxelWorldManager.Instance != null && VoxelWorldManager.Instance.IsInsideLakeProtectedZone(wx, wz, 1.5f)) continue;

                int pick = i % 3;
                GameObject pf = pick == 0 ? _poppyPrefab : (pick == 1 ? _grassClumpPrefab : _mushroomPrefab);
                if (pf == null) pf = _poppyPrefab ?? _grassClumpPrefab ?? _mushroomPrefab;
                if (pf == null) continue;

                GameObject det = Instantiate(pf, transform);
                det.name = $"NatureFloorDetail_{i}";
                det.transform.position = gp - Vector3.up * 0.04f;
                det.transform.rotation = Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f);
                float s = pick == 2 ? (0.85f + (float)rng.NextDouble() * 0.55f) : (1.1f + (float)rng.NextDouble() * 0.85f);
                det.transform.localScale = Vector3.one * s;
            }
        }

        public GameObject SpawnTree(Vector3 groundPos, bool preferPine, System.Random rng = null)
        {
            LoadEnvironmentPrefabs();
            if (rng == null) rng = new System.Random(groundPos.GetHashCode());

            if (_natureTreePrefabs != null && _natureTreePrefabs.Length > 0)
            {
                GameObject prefab;
                if (preferPine && _natureTreePrefabs.Length > 1 && rng.NextDouble() < 0.68)
                    prefab = _natureTreePrefabs[1]; // PT_Pine_Tree_03_green
                else
                    prefab = _natureTreePrefabs[rng.Next(_natureTreePrefabs.Length)];

                GameObject treeRoot = Instantiate(prefab, transform);
                treeRoot.name = $"{prefab.name}_Wood";
                treeRoot.transform.position = groundPos - Vector3.up * 0.14f;
                treeRoot.transform.rotation = Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f);
                float scale = 0.95f + (float)(rng.NextDouble() * 0.55f);
                treeRoot.transform.localScale = Vector3.one * scale;

                if (treeRoot.GetComponentInChildren<Collider>() == null)
                {
                    CapsuleCollider trunkCol = treeRoot.AddComponent<CapsuleCollider>();
                    trunkCol.center = new Vector3(0f, 2.8f, 0f);
                    trunkCol.radius = 0.58f;
                    trunkCol.height = 5.6f;
                }

                WireFlammable(treeRoot, 4.8f);
                return treeRoot;
            }

            return null;
        }

        public GameObject SpawnRock(Vector3 groundPos, Vector3 normal, System.Random rng = null)
        {
            LoadEnvironmentPrefabs();
            if (rng == null) rng = new System.Random(groundPos.GetHashCode());

            if (_natureRockPrefabs != null && _natureRockPrefabs.Length > 0)
            {
                GameObject prefab = _natureRockPrefabs[rng.Next(_natureRockPrefabs.Length)];
                GameObject rock = Instantiate(prefab, transform);
                rock.name = $"{prefab.name}_Rock";
                rock.transform.position = groundPos - Vector3.up * 0.15f;
                rock.transform.rotation = Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f);
                float s = 0.90f + (float)(rng.NextDouble() * 0.85f);
                rock.transform.localScale = new Vector3(s, s * (0.85f + (float)rng.NextDouble() * 0.35f), s);

                if (rock.GetComponentInChildren<Collider>() == null)
                {
                    BoxCollider col = rock.AddComponent<BoxCollider>();
                    col.size = Vector3.one * 1.4f;
                }

                EnsureDestructible(rock);
                return rock;
            }

            return null;
        }

        private static void WireFlammable(GameObject go, float canopyLocalY)
        {
            if (go == null) return;
            Renderer[] allRends = go.GetComponentsInChildren<Renderer>(true);
            FlammableTreeVisual burnHook = go.GetComponent<FlammableTreeVisual>() ?? go.AddComponent<FlammableTreeVisual>();
            burnHook.Initialize(allRends, new Vector3(0f, canopyLocalY, 0f));
        }

        private static void EnsureDestructible(GameObject go)
        {
            if (go == null) return;
            if (go.GetComponent<DestructibleArcaneProp>() == null)
                go.AddComponent<DestructibleArcaneProp>();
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
    }
}
