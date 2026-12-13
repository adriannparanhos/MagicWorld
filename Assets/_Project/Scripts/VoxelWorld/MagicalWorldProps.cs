using System.Collections.Generic;
using MagicWorld.Spells.Lua;
using MagicWorld.VoxelWorld.Interactive;
using UnityEngine;

namespace MagicWorld.VoxelWorld
{
    public sealed class FloatingRockMover : MonoBehaviour
    {
        private Vector3 _basePos;
        private float _bobSpeed;
        private float _bobAmp;
        private float _rotSpeed;
        private float _phase;

        public void Initialize(float bobSpeed, float bobAmp, float rotSpeed, float phase)
        {
            _basePos = transform.position;
            _bobSpeed = bobSpeed;
            _bobAmp = bobAmp;
            _rotSpeed = rotSpeed;
            _phase = phase;
        }

        private void Update()
        {
            float yOff = Mathf.Sin(Time.time * _bobSpeed + _phase) * _bobAmp;
            transform.position = _basePos + new Vector3(0f, yOff, 0f);
            transform.Rotate(Vector3.up, _rotSpeed * Time.deltaTime, Space.World);
        }
    }

    /// <summary>
    /// Espalha todos os Elementos Mágicos e Interativos em blocos (CharacterAnimeToon) sobre o terreno voxel:
    /// - Monólitos de Mana (Ciano #22E5FF) e HP (Vermelho Rubi #FF2E4C) com regeneração
    /// - Pedestais de Impulso / Correntes de Vento (#2BFF88)
    /// - 2 Pares de Portais Ligados (Roxo #B44CFF e Dourado #FFD046)
    /// - Cogumelos Trampolim e Plantas de Esporos
    /// - Sinos de Ressonância (alerta de emboscada) e Altares de Velocidade
    /// - Tochas, Pedras Flutuantes e luzes reais nos aglomerados de ManaCrystal via MagicalLightPool.
    /// Todas as posições respeitam a zona protegida do lago, superfície sólida e espaçamento mínimo!
    /// </summary>
    public sealed class MagicalWorldProps : MonoBehaviour
    {
        private GameObject _propsRoot;
        private Shader _toonShader;

        private void Start()
        {
            _toonShader = Shader.Find("MagicWorld/CharacterAnimeToon") ?? Shader.Find("Universal Render Pipeline/Lit");

            if (VoxelWorldManager.Instance != null)
            {
                VoxelWorldManager.Instance.OnWorldGenerated += RebuildProps;
                if (VoxelWorldManager.Instance.ChunkCount > 0) RebuildProps();
            }
        }

        private void OnDestroy()
        {
            if (VoxelWorldManager.Instance != null)
                VoxelWorldManager.Instance.OnWorldGenerated -= RebuildProps;
        }

        public void RebuildProps()
        {
            VoxelWorldManager world = VoxelWorldManager.Instance;
            MagicalLightPool pool = MagicalLightPool.Instance;
            if (world == null) return;

            if (_propsRoot != null) Destroy(_propsRoot);
            _propsRoot = new GameObject("MagicalPropsRoot");
            _propsRoot.transform.SetParent(transform, false);
            pool?.ClearAllEmitters();

            List<Vector3> occupied = new List<Vector3>();

            Material woodMat = CreateToonMat(new Color(0.42f, 0.26f, 0.14f), Color.black);
            Material darkStoneMat = CreateToonMat(new Color(0.24f, 0.27f, 0.36f), Color.black);
            Material stoneMat = CreateToonMat(new Color(0.54f, 0.60f, 0.70f), Color.black);
            Material flameMat = CreateToonMat(new Color(1.0f, 0.62f, 0.16f), new Color(1.4f, 0.65f, 0.12f));
            Material cyanMat = CreateToonMat(new Color(0.133f, 0.898f, 1.0f), new Color(0.20f, 1.25f, 1.45f));
            Material rubyMat = CreateToonMat(new Color(1.0f, 0.18f, 0.30f), new Color(1.40f, 0.22f, 0.38f));
            Material windMat = CreateToonMat(new Color(0.17f, 1.0f, 0.53f), new Color(0.22f, 1.35f, 0.65f));
            Material purplePortalMat = CreateToonMat(new Color(0.71f, 0.30f, 1.0f), new Color(0.95f, 0.40f, 1.40f));
            Material goldMat = CreateToonMat(new Color(1.0f, 0.82f, 0.27f), new Color(1.35f, 1.05f, 0.28f));

            // 1. Monólitos Interativos: 3 de Mana (Ciano #22E5FF) + 3 de HP (Vermelho Rubi #FF2E4C)
            Vector2[] manaSpots = { new Vector2(18f, 3f), new Vector2(-4f, 22f), new Vector2(-46f, 6f) };
            Vector2[] hpSpots = { new Vector2(8f, -26f), new Vector2(38f, 24f), new Vector2(-34f, -38f) };

            for (int i = 0; i < manaSpots.Length; i++)
                if (TryValidatePlacement(world, manaSpots[i].x, manaSpots[i].y, occupied, 10f, out Vector3 p))
                    SpawnHealingMonolith(p, MonolithType.Mana, darkStoneMat, cyanMat, new Color(0.133f, 0.898f, 1.0f), pool);

            for (int i = 0; i < hpSpots.Length; i++)
                if (TryValidatePlacement(world, hpSpots[i].x, hpSpots[i].y, occupied, 10f, out Vector3 p))
                    SpawnHealingMonolith(p, MonolithType.Health, darkStoneMat, rubyMat, new Color(1.0f, 0.18f, 0.30f), pool);

            // 2. Pedestais de Impulso / Correntes de Vento (#2BFF88)
            Vector2[] windSpots =
            {
                new Vector2(12f, -10f), new Vector2(-10f, 12f), new Vector2(28f, -2f),
                new Vector2(-28f, 20f), new Vector2(4f, 34f)
            };
            for (int i = 0; i < windSpots.Length; i++)
                if (TryValidatePlacement(world, windSpots[i].x, windSpots[i].y, occupied, 9f, out Vector3 p))
                    SpawnWindLaunchPad(p, stoneMat, windMat, pool);

            // 3. 2 Pares de Portais Ligados (Par A Roxo #B44CFF, Par B Dourado #FFD046)
            SpawnPortalPair(world, occupied, new Vector2(22f, -18f), new Vector2(-24f, 28f),
                darkStoneMat, purplePortalMat, new Color(0.71f, 0.30f, 1.0f), "Purple", pool);
            SpawnPortalPair(world, occupied, new Vector2(-42f, -28f), new Vector2(42f, 16f),
                darkStoneMat, goldMat, new Color(1.0f, 0.82f, 0.27f), "Gold", pool);

            // 4. 2 Altares de Velocidade (Cristal Âmbar/Dourado)
            Vector2[] altarSpots = { new Vector2(26f, 12f), new Vector2(-14f, -36f) };
            for (int i = 0; i < altarSpots.Length; i++)
                if (TryValidatePlacementOrNearby(world, altarSpots[i].x, altarSpots[i].y, occupied, 10f, out Vector3 p))
                    SpawnSpeedAltar(p, darkStoneMat, goldMat, pool);

            // 5. 6 Sinos / Cristais de Ressonância (passagens e bordas do vale)
            Vector2[] chimeSpots =
            {
                new Vector2(32f, 0f), new Vector2(-34f, 12f), new Vector2(0f, 30f),
                new Vector2(0f, -32f), new Vector2(26f, -30f), new Vector2(-26f, 36f)
            };
            for (int i = 0; i < chimeSpots.Length; i++)
                if (TryValidatePlacement(world, chimeSpots[i].x, chimeSpots[i].y, occupied, 9f, out Vector3 p))
                    SpawnResonanceChime(p, stoneMat, cyanMat, pool);

            // 6. Tochas em blocos perto de trilhas e ruínas
            Vector2[] torchCoords =
            {
                new Vector2(-4f, -8f), new Vector2(6f, -7f), new Vector2(-6f, 6f), new Vector2(9f, 7f),
                new Vector2(-8f, -24f), new Vector2(-42f, -12f), new Vector2(-24f, 8f), new Vector2(16f, -14f)
            };
            for (int i = 0; i < torchCoords.Length; i++)
                if (TryValidatePlacement(world, torchCoords[i].x, torchCoords[i].y, occupied, 7f, out Vector3 p))
                    SpawnTorch(p, woodMat, flameMat, pool, world);

            // 9. Pedras Flutuantes com ManaCrystal levitando no céu
            Vector3[] floatingSpots =
            {
                new Vector3(16f, world.GetSurfaceHeight(16f, 16f) + 6.5f, 16f),
                new Vector3(-16f, world.GetSurfaceHeight(-16f, 24f) + 7.0f, 24f),
                new Vector3(24f, world.GetSurfaceHeight(24f, -18f) + 6.5f, -18f),
                new Vector3(-44f, world.GetSurfaceHeight(-44f, -22f) + 7.0f, -22f)
            };
            for (int i = 0; i < floatingSpots.Length; i++)
                SpawnFloatingRock(floatingSpots[i], stoneMat, cyanMat, i * 1.3f, pool);

            // 10. Luz real ciano (#22E5FF) nos aglomerados de ManaCrystal do terreno
            if (pool != null)
            {
                List<Vector3> crystals = world.GetBlockPositionsOfType(BlockType.ManaCrystal);
                List<Vector3> registeredCenters = new List<Vector3>();
                Color crystalLightCol = new Color(0.133f, 0.898f, 1.0f);

                for (int i = 0; i < crystals.Count; i++)
                {
                    bool nearExisting = false;
                    for (int j = 0; j < registeredCenters.Count; j++)
                        if ((crystals[i] - registeredCenters[j]).sqrMagnitude < 6.0f) { nearExisting = true; break; }
                    if (nearExisting) continue;

                    registeredCenters.Add(crystals[i]);
                    pool.RegisterEmitter(crystals[i] + Vector3.up * 0.5f, crystalLightCol, 6.2f, 12.5f, flicker: false, boundToManaCrystal: true);
                }
            }
        }

        private bool TryValidatePlacementOrNearby(VoxelWorldManager world, float x, float z, List<Vector3> occupied, float minSpacing, out Vector3 pos)
        {
            if (TryValidatePlacement(world, x, z, occupied, minSpacing, out pos)) return true;
            for (float r = 4f; r <= 18f; r += 3.5f)
            {
                for (int k = 0; k < 12; k++)
                {
                    float ang = k * (Mathf.PI * 2f / 12f);
                    if (TryValidatePlacement(world, x + Mathf.Cos(ang) * r, z + Mathf.Sin(ang) * r, occupied, minSpacing, out pos))
                        return true;
                }
            }
            pos = Vector3.zero;
            return false;
        }

        private bool TryValidatePlacement(VoxelWorldManager world, float x, float z, List<Vector3> occupied, float minSpacing, out Vector3 pos)
        {
            pos = Vector3.zero;
            if (world.IsInsideLakeProtectedZone(x, z)) return false;
            if (world.IsWaterAt(new Vector3(x, world.LakeWaterLevelY - 0.5f, z))) return false;

            float y = world.GetSurfaceHeight(x, z);
            BlockType surface = world.GetBlockAt(new Vector3(x, y - 0.25f, z));
            if (surface != BlockType.Grass && surface != BlockType.Dirt && surface != BlockType.Stone && surface != BlockType.Sand)
                return false;

            Vector3 cand = new Vector3(x, y, z);
            float minSqr = minSpacing * minSpacing;
            for (int i = 0; i < occupied.Count; i++)
            {
                Vector3 d = cand - occupied[i];
                d.y = 0f;
                if (d.sqrMagnitude < minSqr) return false;
            }

            occupied.Add(cand);
            pos = cand;
            return true;
        }

        private bool TryFindRandomValidSpot(VoxelWorldManager world, System.Random rng, List<Vector3> occupied, float minSpacing, float minRadius, float maxRadius, out Vector3 pos)
        {
            for (int attempt = 0; attempt < 40; attempt++)
            {
                float ang = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float r = Mathf.Lerp(minRadius, maxRadius, (float)rng.NextDouble());
                float x = Mathf.Cos(ang) * r;
                float z = Mathf.Sin(ang) * r;
                if (TryValidatePlacement(world, x, z, occupied, minSpacing, out pos)) return true;
            }
            pos = Vector3.zero;
            return false;
        }

        private void SpawnHealingMonolith(Vector3 basePos, MonolithType type, Material stoneMat, Material runeMat, Color lightCol, MagicalLightPool pool)
        {
            GameObject root = new GameObject(type == MonolithType.Mana ? "ManaMonolith" : "HealthMonolith");
            root.transform.SetParent(_propsRoot.transform, false);
            root.transform.position = basePos;

            CreatePropBlock("Base", root.transform, new Vector3(0f, 0.25f, 0f), new Vector3(1.6f, 0.5f, 1.6f), stoneMat);
            CreatePropBlock("Pillar", root.transform, new Vector3(0f, 2.2f, 0f), new Vector3(1.05f, 3.6f, 1.05f), stoneMat);
            CreatePropBlock("RuneStripA", root.transform, new Vector3(0f, 2.5f, 0f), new Vector3(1.12f, 0.24f, 1.12f), runeMat);
            CreatePropBlock("RuneStripB", root.transform, new Vector3(0f, 1.4f, 0f), new Vector3(1.12f, 0.18f, 1.12f), runeMat);

            ParticleSystem ps = CreateRisingParticles(root.transform, new Vector3(0f, 0.5f, 0f), lightCol, 1.4f);
            root.AddComponent<HealingMonolith>().Initialize(type, ps);

            pool?.RegisterEmitter(basePos + Vector3.up * 2.4f, lightCol, 6.8f, 13.5f, flicker: false);
        }

        private void SpawnWindLaunchPad(Vector3 basePos, Material stoneMat, Material windMat, MagicalLightPool pool)
        {
            GameObject root = new GameObject("WindLaunchPad");
            root.transform.SetParent(_propsRoot.transform, false);
            root.transform.position = basePos;

            CreatePropBlock("PadBase", root.transform, new Vector3(0f, 0.10f, 0f), new Vector3(2.2f, 0.20f, 2.2f), stoneMat);
            CreatePropBlock("RuneRing", root.transform, new Vector3(0f, 0.22f, 0f), new Vector3(1.6f, 0.08f, 1.6f), windMat, noCollider: true);

            ParticleSystem ps = CreateRisingParticles(root.transform, new Vector3(0f, 0.25f, 0f), new Color(0.17f, 1.0f, 0.53f), 0.9f);
            ps.Play();

            root.AddComponent<WindLaunchPad>();
            pool?.RegisterEmitter(basePos + Vector3.up * 0.8f, new Color(0.17f, 1.0f, 0.53f), 5.5f, 11.0f, flicker: false);
        }

        private void SpawnPortalPair(VoxelWorldManager world, List<Vector3> occupied, Vector2 spotA, Vector2 spotB, Material stoneMat, Material coreMat, Color col, string label, MagicalLightPool pool)
        {
            if (!TryValidatePlacementOrNearby(world, spotA.x, spotA.y, occupied, 10f, out Vector3 posA)) return;
            if (!TryValidatePlacementOrNearby(world, spotB.x, spotB.y, occupied, 10f, out Vector3 posB)) return;

            LinkedPortal pA = BuildSinglePortal($"LinkedPortal_{label}_A", posA, (posB - posA), stoneMat, coreMat, col, pool, out Transform coreA);
            LinkedPortal pB = BuildSinglePortal($"LinkedPortal_{label}_B", posB, (posA - posB), stoneMat, coreMat, col, pool, out Transform coreB);
            pA.Initialize(pB, col, coreA);
            pB.Initialize(pA, col, coreB);
        }

        private LinkedPortal BuildSinglePortal(string name, Vector3 basePos, Vector3 lookDir, Material stoneMat, Material coreMat, Color col, MagicalLightPool pool, out Transform coreQuad)
        {
            GameObject root = new GameObject(name);
            root.transform.SetParent(_propsRoot.transform, false);
            root.transform.position = basePos;
            lookDir.y = 0f;
            if (lookDir.sqrMagnitude > 0.01f) root.transform.rotation = Quaternion.LookRotation(lookDir.normalized, Vector3.up);

            CreatePropBlock("PillarL", root.transform, new Vector3(-1.15f, 1.6f, 0f), new Vector3(0.55f, 3.2f, 0.65f), stoneMat);
            CreatePropBlock("PillarR", root.transform, new Vector3(1.15f, 1.6f, 0f), new Vector3(0.55f, 3.2f, 0.65f), stoneMat);
            CreatePropBlock("ArchTop", root.transform, new Vector3(0f, 3.35f, 0f), new Vector3(2.9f, 0.55f, 0.72f), stoneMat);
            GameObject core = CreatePropBlock("PortalCore", root.transform, new Vector3(0f, 1.65f, 0f), new Vector3(1.8f, 2.7f, 0.14f), coreMat, noCollider: true);
            coreQuad = core.transform;

            pool?.RegisterEmitter(basePos + Vector3.up * 1.8f, col, 7.0f, 13.5f, flicker: false);
            return root.AddComponent<LinkedPortal>();
        }

        private void SpawnSpeedAltar(Vector3 basePos, Material stoneMat, Material goldMat, MagicalLightPool pool)
        {
            GameObject root = new GameObject("SpeedAltar");
            root.transform.SetParent(_propsRoot.transform, false);
            root.transform.position = basePos;

            CreatePropBlock("AltarStep", root.transform, new Vector3(0f, 0.2f, 0f), new Vector3(2.0f, 0.4f, 2.0f), stoneMat);
            CreatePropBlock("AltarPedestal", root.transform, new Vector3(0f, 0.9f, 0f), new Vector3(0.95f, 1.0f, 0.95f), stoneMat);
            GameObject crystal = CreatePropBlock("AmberCrystal", root.transform, new Vector3(0f, 2.0f, 0f), new Vector3(0.52f, 0.72f, 0.52f), goldMat, noCollider: true);

            root.AddComponent<SpeedAltar>().Initialize(crystal.transform);
            pool?.RegisterEmitter(basePos + Vector3.up * 2.1f, new Color(1.0f, 0.80f, 0.22f), 6.5f, 12.5f, flicker: false, followTarget: crystal.transform);
        }

        private void SpawnResonanceChime(Vector3 basePos, Material stoneMat, Material cyanMat, MagicalLightPool pool)
        {
            GameObject root = new GameObject("ResonanceChime");
            root.transform.SetParent(_propsRoot.transform, false);
            root.transform.position = basePos;

            CreatePropBlock("ChimeBase", root.transform, new Vector3(0f, 0.45f, 0f), new Vector3(0.7f, 0.9f, 0.7f), stoneMat);
            GameObject crystal = CreatePropBlock("ChimeCrystal", root.transform, new Vector3(0f, 1.65f, 0f), new Vector3(0.42f, 1.3f, 0.42f), cyanMat);

            root.AddComponent<ResonanceChime>().Initialize(crystal.GetComponent<Renderer>());
            pool?.RegisterEmitter(basePos + Vector3.up * 1.8f, new Color(0.35f, 0.92f, 1.0f), 4.8f, 10.5f, flicker: false);
        }

        private void SpawnBouncyMushroom(Vector3 basePos, Material stalkMat, Material capMat, Material spotMat)
        {
            GameObject root = new GameObject("BouncyMushroom");
            root.transform.SetParent(_propsRoot.transform, false);
            root.transform.position = basePos;

            CreatePropBlock("Stalk", root.transform, new Vector3(0f, 0.65f, 0f), new Vector3(0.75f, 1.3f, 0.75f), stalkMat);
            GameObject cap = CreatePropBlock("Cap", root.transform, new Vector3(0f, 1.45f, 0f), new Vector3(2.3f, 0.55f, 2.3f), capMat);
            CreatePropBlock("Spot1", cap.transform, new Vector3(0.28f, 0.52f, 0.20f), new Vector3(0.18f, 0.12f, 0.18f), spotMat, noCollider: true);
            CreatePropBlock("Spot2", cap.transform, new Vector3(-0.26f, 0.52f, -0.18f), new Vector3(0.16f, 0.12f, 0.16f), spotMat, noCollider: true);
            CreatePropBlock("Spot3", cap.transform, new Vector3(-0.18f, 0.52f, 0.28f), new Vector3(0.14f, 0.12f, 0.14f), spotMat, noCollider: true);

            root.AddComponent<BouncyMushroom>().Initialize(cap.transform);
        }

        private void SpawnSporePlant(Vector3 basePos, Material stemMat, Material bulbMat)
        {
            GameObject root = new GameObject("SporePlant");
            root.transform.SetParent(_propsRoot.transform, false);
            root.transform.position = basePos;

            CreatePropBlock("Stem", root.transform, new Vector3(0f, 0.15f, 0f), new Vector3(0.30f, 0.30f, 0.30f), stemMat, noCollider: true);
            GameObject bulb = CreatePropBlock("SporeBulb", root.transform, new Vector3(0f, 0.45f, 0f), new Vector3(0.55f, 0.48f, 0.55f), bulbMat, noCollider: true);
            root.AddComponent<SporePlant>().Initialize(bulb);
        }

        private void SpawnTorch(Vector3 basePos, Material woodMat, Material flameMat, MagicalLightPool pool, VoxelWorldManager world)
        {
            GameObject root = new GameObject("BlockyTorch");
            root.transform.SetParent(_propsRoot.transform, false);
            root.transform.position = basePos;

            CreatePropBlock("Post", root.transform, new Vector3(0f, 0.75f, 0f), new Vector3(0.22f, 1.5f, 0.22f), woodMat);
            CreatePropBlock("Bracket", root.transform, new Vector3(0f, 1.48f, 0f), new Vector3(0.34f, 0.14f, 0.34f), woodMat);
            GameObject flame = CreatePropBlock("Flame", root.transform, new Vector3(0f, 1.72f, 0f), new Vector3(0.26f, 0.34f, 0.26f), flameMat, noCollider: true);
            ProceduralShapeFactory.AttachProceduralVfx(flame, "fire", new Color(1f, 0.55f, 0.12f));

            if (pool != null)
            {
                Vector3Int support = new Vector3Int(
                    Mathf.FloorToInt(basePos.x / world.BlockSize),
                    Mathf.FloorToInt((basePos.y - 0.2f) / world.BlockSize),
                    Mathf.FloorToInt(basePos.z / world.BlockSize));
                pool.RegisterEmitter(
                    flame.transform.position + Vector3.up * 0.25f,
                    new Color(1.0f, 0.62f, 0.24f),
                    7.2f,
                    13.5f,
                    flicker: true,
                    boundToManaCrystal: false,
                    followTarget: flame.transform,
                    hasSupportBlock: true,
                    supportCoord: support);
            }
        }

        private void SpawnFloatingRock(Vector3 pos, Material stoneMat, Material crystalMat, float phase, MagicalLightPool pool)
        {
            GameObject root = new GameObject("FloatingRock");
            root.transform.SetParent(_propsRoot.transform, false);
            root.transform.position = pos;

            CreatePropBlock("RockCore", root.transform, Vector3.zero, new Vector3(1.4f, 1.0f, 1.4f), stoneMat);
            CreatePropBlock("RockBottom", root.transform, new Vector3(0f, -0.75f, 0f), new Vector3(0.85f, 0.65f, 0.85f), stoneMat);
            GameObject crystal = CreatePropBlock("FloatingCrystal", root.transform, new Vector3(0f, 0.85f, 0f), new Vector3(0.55f, 0.85f, 0.55f), crystalMat);

            root.AddComponent<FloatingRockMover>().Initialize(1.1f, 0.45f, 16f, phase);
            pool?.RegisterEmitter(pos, new Color(0.133f, 0.898f, 1.0f), 5.0f, 11.5f, flicker: false, followTarget: crystal.transform);
        }

        private static ParticleSystem CreateRisingParticles(Transform parent, Vector3 localPos, Color col, float radius)
        {
            GameObject go = new GameObject("RisingParticles");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.startLifetime = 1.4f;
            main.startSpeed = 2.6f;
            main.startSize = 0.22f;
            main.startColor = col;
            main.maxParticles = 32;

            var em = ps.emission;
            em.rateOverTime = 16f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = radius;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var rend = ps.GetComponent<ParticleSystemRenderer>();
            if (rend != null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
                Material m = new Material(sh);
                m.color = col;
                rend.sharedMaterial = m;
            }
            return ps;
        }

        private GameObject CreatePropBlock(string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat, bool noCollider = false)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            if (noCollider)
            {
                Collider col = go.GetComponent<Collider>();
                if (col != null) Destroy(col);
            }
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr != null && mat != null) mr.sharedMaterial = mat;
            return go;
        }

        private Material CreateToonMat(Color baseCol, Color emissionCol)
        {
            Material m = new Material(_toonShader);
            m.color = baseCol;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseCol);
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", emissionCol);
            return m;
        }
    }
}
