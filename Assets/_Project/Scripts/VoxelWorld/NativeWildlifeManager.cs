using System.Collections.Generic;
using UnityEngine;

namespace MagicWorld.VoxelWorld
{
    /// <summary>
    /// Vida nativa em blocos estilo anime (CharacterAnimeToon) com IA leve e 100% passiva:
    /// - Vagalumes mágicos (mais brilhantes e ativos à noite perto das árvores e lago)
    /// - Borboletas / Libélulas com asas batendo sobre o lago e a grama durante o dia
    /// - Besouros brilhantes caminhando sobre grama/pedra
    /// - Coelhos / Raposas em blocos (Descansar / Passear pulando 1 bloco / Fugir suavemente do Player ou explosões)
    /// - Pássaros em blocos voando em círculos entre as montanhas e nuvens.
    /// </summary>
    public sealed class NativeWildlifeManager : MonoBehaviour
    {
        private sealed class FireflyAgent
        {
            public Transform tr;
            public Vector3 home;
            public float phase;
            public float speed;
        }

        private sealed class ButterflyAgent
        {
            public Transform root;
            public Transform leftWing;
            public Transform rightWing;
            public Vector3 home;
            public float phase;
            public float radius;
        }

        private sealed class BeetleAgent
        {
            public Transform tr;
            public Vector3 dir;
            public float turnTimer;
        }

        private enum CritterState { Rest, Wander, Flee }

        private sealed class GroundCritterAgent
        {
            public Transform tr;
            public CritterState state;
            public Vector3 moveDir;
            public float stateTimer;
            public float hopPhase;
            public float baseSpeed;
        }

        private sealed class BirdAgent
        {
            public Transform root;
            public Transform leftWing;
            public Transform rightWing;
            public Vector3 center;
            public float radius;
            public float angle;
            public float speed;
            public float altitude;
        }

        [Header("Wildlife Counts & Spacing")]
        [SerializeField] private int fireflyCount = 24;
        [SerializeField] private int butterflyCount = 12;
        [SerializeField] private int beetleCount = 8;
        [SerializeField] private int critterCount = 6;
        [SerializeField] private int birdCount = 8;
        [SerializeField] private float minGroundAnimalSpacing = 16f;

        private readonly List<FireflyAgent> _fireflies = new List<FireflyAgent>();
        private readonly List<ButterflyAgent> _butterflies = new List<ButterflyAgent>();
        private readonly List<BeetleAgent> _beetles = new List<BeetleAgent>();
        private readonly List<GroundCritterAgent> _critters = new List<GroundCritterAgent>();
        private readonly List<BirdAgent> _birds = new List<BirdAgent>();

        private GameObject _wildlifeRoot;
        private Transform _playerTransform;
        private Shader _toonShader;

        public int TotalWildlifeCount =>
            _fireflies.Count + _butterflies.Count + _beetles.Count + _critters.Count + _birds.Count;

        private void Start()
        {
            _toonShader = Shader.Find("MagicWorld/CharacterAnimeToon") ?? Shader.Find("Universal Render Pipeline/Lit");
            GameObject p = GameObject.Find("Player");
            if (p != null) _playerTransform = p.transform;

            if (VoxelWorldManager.Instance != null)
            {
                VoxelWorldManager.Instance.OnWorldGenerated += SpawnAllWildlife;
                VoxelWorldManager.Instance.OnBlocksExploded += HandleNearbyExplosion;
                if (VoxelWorldManager.Instance.ChunkCount > 0) SpawnAllWildlife();
            }
        }

        private void OnDestroy()
        {
            if (VoxelWorldManager.Instance != null)
            {
                VoxelWorldManager.Instance.OnWorldGenerated -= SpawnAllWildlife;
                VoxelWorldManager.Instance.OnBlocksExploded -= HandleNearbyExplosion;
            }
        }

        private void SpawnAllWildlife()
        {
            VoxelWorldManager world = VoxelWorldManager.Instance;
            if (world == null) return;

            if (_wildlifeRoot != null) Destroy(_wildlifeRoot);
            _wildlifeRoot = new GameObject("NativeWildlifeRoot");
            _wildlifeRoot.transform.SetParent(transform, false);

            _fireflies.Clear();
            _butterflies.Clear();
            _beetles.Clear();
            _critters.Clear();
            _birds.Clear();

            Material fireflyMat = CreateToonMat(new Color(0.85f, 1.0f, 0.35f), new Color(1.2f, 1.5f, 0.4f));
            Material butterflyAMat = CreateToonMat(new Color(0.28f, 0.85f, 1.0f), new Color(0.15f, 0.45f, 0.6f));
            Material butterflyBMat = CreateToonMat(new Color(1.0f, 0.62f, 0.25f), new Color(0.55f, 0.25f, 0.1f));
            Material beetleBodyMat = CreateToonMat(new Color(0.14f, 0.16f, 0.24f), Color.black);
            Material beetleGlowMat = CreateToonMat(new Color(0.20f, 0.95f, 0.72f), new Color(0.35f, 1.1f, 0.85f));
            Material rabbitMat = CreateToonMat(new Color(0.95f, 0.92f, 0.88f), Color.black);
            Material foxMat = CreateToonMat(new Color(0.92f, 0.44f, 0.16f), Color.black);
            Material darkEyeMat = CreateToonMat(new Color(0.08f, 0.08f, 0.10f), Color.black);
            Material birdMat = CreateToonMat(new Color(0.86f, 0.92f, 1.0f), Color.black);

            // 1. Vagalumes Mágicos espalhados em diferentes regiões (margens do lago, florestas e vales)
            Vector3[] swarmRegions =
            {
                world.LakeCenterWorld,
                new Vector3(26f, 0f, 18f),
                new Vector3(-30f, 0f, 34f),
                new Vector3(32f, 0f, -28f)
            };

            for (int i = 0; i < fireflyCount; i++)
            {
                Vector3 region = swarmRegions[i % swarmRegions.Length];
                float ang = Random.Range(0f, Mathf.PI * 2f);
                float r = Random.Range(5f, 18f);
                float x = region.x + Mathf.Cos(ang) * r;
                float z = region.z + Mathf.Sin(ang) * r;
                float y = Mathf.Max(world.GetSurfaceHeight(x, z), world.LakeWaterLevelY) + Random.Range(0.9f, 2.8f);

                GameObject go = CreateBlock("MagicFirefly", _wildlifeRoot.transform, new Vector3(x, y, z), Vector3.one * 0.12f, fireflyMat);
                _fireflies.Add(new FireflyAgent { tr = go.transform, home = new Vector3(x, y, z), phase = Random.Range(0f, 6.28f), speed = Random.Range(1.2f, 2.3f) });
            }

            // 2. Borboletas / Libélulas espalhadas sobre o lago e campos
            for (int i = 0; i < butterflyCount; i++)
            {
                Vector3 region = swarmRegions[i % swarmRegions.Length];
                float x = region.x + Random.Range(-16f, 16f);
                float z = region.z + Random.Range(-16f, 16f);
                float y = Mathf.Max(world.GetSurfaceHeight(x, z), world.LakeWaterLevelY) + Random.Range(1.0f, 2.4f);
                Material wMat = i % 2 == 0 ? butterflyAMat : butterflyBMat;

                GameObject root = new GameObject($"Butterfly_{i}");
                root.transform.SetParent(_wildlifeRoot.transform, false);
                root.transform.position = new Vector3(x, y, z);

                CreateBlock("Body", root.transform, Vector3.zero, new Vector3(0.06f, 0.06f, 0.24f), beetleBodyMat);
                GameObject lw = CreateBlock("LeftWing", root.transform, new Vector3(-0.14f, 0f, 0f), new Vector3(0.24f, 0.02f, 0.22f), wMat);
                GameObject rw = CreateBlock("RightWing", root.transform, new Vector3(0.14f, 0f, 0f), new Vector3(0.24f, 0.02f, 0.22f), wMat);

                _butterflies.Add(new ButterflyAgent
                {
                    root = root.transform,
                    leftWing = lw.transform,
                    rightWing = rw.transform,
                    home = new Vector3(x, y, z),
                    phase = Random.Range(0f, 6.28f),
                    radius = Random.Range(2.5f, 5.5f)
                });
            }

            // Lista compartilhada de posições de animais terrestres para garantir distância mínima obrigatória!
            List<Vector3> occupiedGroundSpots = new List<Vector3>();
            float spawnExtent = Mathf.Min(82f, world.WorldHalfExtent - 18f);

            // 3. Besouros Brilhantes terrestres (com espaçamento mínimo e validação de superfície!)
            for (int i = 0; i < beetleCount; i++)
            {
                if (!TryFindValidGroundSpawn(world, occupiedGroundSpots, minGroundAnimalSpacing * 0.7f, spawnExtent, out Vector3 spawnPos))
                    continue;
                occupiedGroundSpots.Add(spawnPos);

                GameObject root = new GameObject($"GlowingBeetle_{i}");
                root.transform.SetParent(_wildlifeRoot.transform, false);
                root.transform.position = spawnPos + Vector3.up * 0.1f;
                CreateBlock("Shell", root.transform, Vector3.zero, new Vector3(0.20f, 0.14f, 0.28f), beetleBodyMat);
                CreateBlock("GlowStripe", root.transform, new Vector3(0f, 0.06f, 0f), new Vector3(0.12f, 0.05f, 0.20f), beetleGlowMat);

                Vector2 d = Random.insideUnitCircle.normalized;
                _beetles.Add(new BeetleAgent { tr = root.transform, dir = new Vector3(d.x, 0f, d.y), turnTimer = Random.Range(2f, 5f) });
            }

            // 4. Coelhos / Raposas em blocos (minSpacing >= 16m, superfície sólida, fora do lago, 2 blocos livres acima!)
            for (int i = 0; i < critterCount; i++)
            {
                if (!TryFindValidGroundSpawn(world, occupiedGroundSpots, minGroundAnimalSpacing, spawnExtent, out Vector3 spawnPos))
                    continue;
                occupiedGroundSpots.Add(spawnPos);

                bool isFox = i % 2 == 1;
                GameObject root = new GameObject(isFox ? $"BlockyFox_{i}" : $"BlockyRabbit_{i}");
                root.transform.SetParent(_wildlifeRoot.transform, false);
                root.transform.position = spawnPos;
                Material mainMat = isFox ? foxMat : rabbitMat;

                CreateBlock("Body", root.transform, new Vector3(0f, 0.30f, 0f), isFox ? new Vector3(0.42f, 0.34f, 0.68f) : new Vector3(0.36f, 0.30f, 0.46f), mainMat);
                CreateBlock("Head", root.transform, new Vector3(0f, 0.46f, isFox ? 0.36f : 0.24f), Vector3.one * (isFox ? 0.34f : 0.28f), mainMat);
                CreateBlock("EarL", root.transform, new Vector3(-0.09f, isFox ? 0.68f : 0.72f, isFox ? 0.34f : 0.22f), new Vector3(0.08f, isFox ? 0.14f : 0.26f, 0.08f), mainMat);
                CreateBlock("EarR", root.transform, new Vector3(0.09f, isFox ? 0.68f : 0.72f, isFox ? 0.34f : 0.22f), new Vector3(0.08f, isFox ? 0.14f : 0.26f, 0.08f), mainMat);
                CreateBlock("Tail", root.transform, new Vector3(0f, 0.32f, isFox ? -0.45f : -0.28f), isFox ? new Vector3(0.18f, 0.18f, 0.42f) : Vector3.one * 0.16f, rabbitMat);
                CreateBlock("EyeL", root.transform, new Vector3(-0.09f, 0.49f, isFox ? 0.535f : 0.385f), Vector3.one * 0.05f, darkEyeMat);
                CreateBlock("EyeR", root.transform, new Vector3(0.09f, 0.49f, isFox ? 0.535f : 0.385f), Vector3.one * 0.05f, darkEyeMat);

                _critters.Add(new GroundCritterAgent
                {
                    tr = root.transform,
                    state = CritterState.Rest,
                    stateTimer = Random.Range(1.5f, 4.0f),
                    baseSpeed = isFox ? 3.4f : 2.6f
                });
            }

            // 5. Pássaros em blocos espalhados pelo céu do mapa 256x256
            for (int i = 0; i < birdCount; i++)
            {
                GameObject root = new GameObject($"BlockyBird_{i}");
                root.transform.SetParent(_wildlifeRoot.transform, false);

                CreateBlock("Body", root.transform, Vector3.zero, new Vector3(0.24f, 0.20f, 0.52f), birdMat);
                GameObject lw = CreateBlock("LeftWing", root.transform, new Vector3(-0.42f, 0.02f, 0f), new Vector3(0.65f, 0.05f, 0.28f), birdMat);
                GameObject rw = CreateBlock("RightWing", root.transform, new Vector3(0.42f, 0.02f, 0f), new Vector3(0.65f, 0.05f, 0.28f), birdMat);

                _birds.Add(new BirdAgent
                {
                    root = root.transform,
                    leftWing = lw.transform,
                    rightWing = rw.transform,
                    center = new Vector3(Random.Range(-55f, 55f), 0f, Random.Range(-55f, 55f)),
                    radius = Random.Range(18f, 42f),
                    angle = Random.Range(0f, Mathf.PI * 2f),
                    speed = Random.Range(0.20f, 0.35f),
                    altitude = Random.Range(26f, 38f)
                });
            }
        }

        private static bool TryFindValidGroundSpawn(
            VoxelWorldManager world,
            List<Vector3> existing,
            float minSpacing,
            float maxExtent,
            out Vector3 result)
        {
            float minSqr = minSpacing * minSpacing;
            for (int attempt = 0; attempt < 60; attempt++)
            {
                float x = Random.Range(-maxExtent, maxExtent);
                float z = Random.Range(-maxExtent, maxExtent);

                // Evita lago e zona protegida
                if (world.IsInsideLakeProtectedZone(x, z)) continue;
                if (world.IsWaterAt(new Vector3(x, world.LakeWaterLevelY - 0.5f, z))) continue;

                float surfY = world.GetSurfaceHeight(x, z);
                BlockType surfaceBlock = world.GetBlockAt(new Vector3(x, surfY - 0.25f, z));
                if (surfaceBlock != BlockType.Grass && surfaceBlock != BlockType.Dirt &&
                    surfaceBlock != BlockType.Sand && surfaceBlock != BlockType.Stone)
                    continue;

                // Garante 2 blocos de espaço livre acima (sem árvores/teto)
                if (world.GetBlockAt(new Vector3(x, surfY + 0.5f, z)) != BlockType.Air) continue;
                if (world.GetBlockAt(new Vector3(x, surfY + 1.5f, z)) != BlockType.Air) continue;

                Vector3 cand = new Vector3(x, surfY, z);
                bool tooClose = false;
                for (int j = 0; j < existing.Count; j++)
                {
                    Vector3 d = cand - existing[j];
                    d.y = 0f;
                    if (d.sqrMagnitude < minSqr) { tooClose = true; break; }
                }
                if (tooClose) continue;

                result = cand;
                return true;
            }

            result = Vector3.zero;
            return false;
        }

        private void Update()
        {
            VoxelWorldManager world = VoxelWorldManager.Instance;
            if (world == null) return;

            float dt = Time.deltaTime;
            float t = Time.time;
            float nightFactor = DayNightCycleController.Instance != null ? DayNightCycleController.Instance.NightFactor : 0f;

            UpdateFireflies(t, nightFactor);
            UpdateButterflies(t, nightFactor);
            UpdateBeetles(dt, world);
            UpdateGroundCritters(dt, world);
            UpdateBirds(dt, t);
        }

        private void UpdateFireflies(float t, float nightFactor)
        {
            float scale = Mathf.Lerp(0.06f, 0.16f, nightFactor);
            for (int i = 0; i < _fireflies.Count; i++)
            {
                FireflyAgent f = _fireflies[i];
                if (f.tr == null) continue;
                Vector3 offset = new Vector3(
                    Mathf.Sin(t * f.speed + f.phase) * 1.4f,
                    Mathf.Sin(t * (f.speed * 1.3f) + f.phase * 2f) * 0.65f,
                    Mathf.Cos(t * (f.speed * 0.9f) + f.phase) * 1.4f);
                f.tr.position = f.home + offset;
                float pulse = 0.75f + 0.35f * Mathf.Sin(t * 5.0f + f.phase);
                f.tr.localScale = Vector3.one * (scale * pulse);
            }
        }

        private void UpdateButterflies(float t, float nightFactor)
        {
            bool visible = nightFactor < 0.75f;
            for (int i = 0; i < _butterflies.Count; i++)
            {
                ButterflyAgent b = _butterflies[i];
                if (b.root == null) continue;
                if (b.root.gameObject.activeSelf != visible) b.root.gameObject.SetActive(visible);
                if (!visible) continue;

                float a = t * 0.75f + b.phase;
                Vector3 nextPos = b.home + new Vector3(
                    Mathf.Cos(a) * b.radius,
                    Mathf.Sin(t * 2.8f + b.phase) * 0.45f,
                    Mathf.Sin(a * 0.8f) * b.radius);

                Vector3 moveDir = nextPos - b.root.position;
                if (moveDir.sqrMagnitude > 0.0001f)
                    b.root.rotation = Quaternion.LookRotation(moveDir.normalized, Vector3.up);
                b.root.position = nextPos;

                float flap = Mathf.Sin(t * 16f + b.phase) * 42f;
                if (b.leftWing != null) b.leftWing.localRotation = Quaternion.Euler(0f, 0f, flap);
                if (b.rightWing != null) b.rightWing.localRotation = Quaternion.Euler(0f, 0f, -flap);
            }
        }

        private void UpdateBeetles(float dt, VoxelWorldManager world)
        {
            for (int i = 0; i < _beetles.Count; i++)
            {
                BeetleAgent b = _beetles[i];
                if (b.tr == null) continue;
                b.turnTimer -= dt;
                if (b.turnTimer <= 0f)
                {
                    b.turnTimer = Random.Range(2.5f, 5.5f);
                    b.dir = Quaternion.Euler(0f, Random.Range(-75f, 75f), 0f) * b.dir;
                }

                Vector3 next = b.tr.position + b.dir * (0.9f * dt);
                float nextY = world.GetSurfaceHeight(next.x, next.z);
                bool blocked = Mathf.Abs(nextY - b.tr.position.y) > 1.15f || world.IsWaterAt(new Vector3(next.x, world.LakeWaterLevelY - 0.5f, next.z)) || next.sqrMagnitude > 32f * 32f;
                if (blocked)
                {
                    b.dir = -b.dir;
                }
                else
                {
                    b.tr.position = new Vector3(next.x, nextY + 0.08f, next.z);
                    b.tr.rotation = Quaternion.LookRotation(b.dir, Vector3.up);
                }
            }
        }

        private void UpdateGroundCritters(float dt, VoxelWorldManager world)
        {
            Vector3 playerPos = _playerTransform != null ? _playerTransform.position : new Vector3(999f, 0f, 999f);

            for (int i = 0; i < _critters.Count; i++)
            {
                GroundCritterAgent c = _critters[i];
                if (c.tr == null) continue;

                // Se Player chegar muito perto (< 6.5m), foge suavemente!
                Vector3 awayFromPlayer = c.tr.position - playerPos;
                awayFromPlayer.y = 0f;
                if (awayFromPlayer.magnitude < 6.5f && c.state != CritterState.Flee)
                {
                    c.state = CritterState.Flee;
                    c.moveDir = awayFromPlayer.sqrMagnitude > 0.01f ? awayFromPlayer.normalized : Vector3.forward;
                    c.stateTimer = 2.8f;
                }

                c.stateTimer -= dt;
                if (c.stateTimer <= 0f)
                {
                    if (c.state == CritterState.Rest)
                    {
                        c.state = CritterState.Wander;
                        Vector2 rnd = Random.insideUnitCircle.normalized;
                        c.moveDir = new Vector3(rnd.x, 0f, rnd.y);
                        c.stateTimer = Random.Range(2.5f, 5.0f);
                    }
                    else
                    {
                        c.state = CritterState.Rest;
                        c.stateTimer = Random.Range(2.0f, 4.5f);
                    }
                }

                if (c.state == CritterState.Rest) continue;

                float spd = c.state == CritterState.Flee ? c.baseSpeed * 1.85f : c.baseSpeed;
                Vector3 cand = c.tr.position + c.moveDir * (spd * dt);
                float surfY = world.GetSurfaceHeight(cand.x, cand.z);
                bool intoLake = world.IsWaterAt(new Vector3(cand.x, world.LakeWaterLevelY - 0.5f, cand.z)) || world.IsInsideLakeProtectedZone(cand.x, cand.z, -2f);
                bool tooSteep = Mathf.Abs(surfY - c.tr.position.y) > 1.25f;

                if (intoLake || tooSteep || cand.sqrMagnitude > 95f * 95f)
                {
                    c.moveDir = Quaternion.Euler(0f, Random.Range(100f, 220f), 0f) * c.moveDir;
                    continue;
                }

                c.hopPhase += dt * (c.state == CritterState.Flee ? 14f : 9f);
                float hopY = Mathf.Abs(Mathf.Sin(c.hopPhase)) * 0.28f;
                c.tr.position = new Vector3(cand.x, surfY + hopY, cand.z);
                c.tr.rotation = Quaternion.Slerp(c.tr.rotation, Quaternion.LookRotation(c.moveDir, Vector3.up), dt * 8f);
            }
        }

        private void UpdateBirds(float dt, float t)
        {
            for (int i = 0; i < _birds.Count; i++)
            {
                BirdAgent b = _birds[i];
                if (b.root == null) continue;
                b.angle += b.speed * dt;
                Vector3 pos = b.center + new Vector3(Mathf.Cos(b.angle) * b.radius, b.altitude + Mathf.Sin(t * 1.1f + i) * 1.5f, Mathf.Sin(b.angle) * b.radius);
                Vector3 tangent = new Vector3(-Mathf.Sin(b.angle), 0f, Mathf.Cos(b.angle));

                b.root.position = pos;
                b.root.rotation = Quaternion.LookRotation(tangent, Vector3.up);

                float flap = Mathf.Sin(t * 7.5f + i * 1.3f) * 26f;
                if (b.leftWing != null) b.leftWing.localRotation = Quaternion.Euler(0f, 0f, flap);
                if (b.rightWing != null) b.rightWing.localRotation = Quaternion.Euler(0f, 0f, -flap);
            }
        }

        private void HandleNearbyExplosion(Vector3 explosionPos, int count)
        {
            for (int i = 0; i < _critters.Count; i++)
            {
                GroundCritterAgent c = _critters[i];
                if (c.tr == null) continue;
                Vector3 away = c.tr.position - explosionPos;
                away.y = 0f;
                if (away.magnitude < 16f)
                {
                    c.state = CritterState.Flee;
                    c.moveDir = away.sqrMagnitude > 0.01f ? away.normalized : Vector3.forward;
                    c.stateTimer = 3.5f;
                }
            }
        }

        private GameObject CreateBlock(string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            Collider col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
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
