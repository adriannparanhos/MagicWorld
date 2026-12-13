using System.Collections.Generic;
using UnityEngine;

namespace MagicWorld.VoxelWorld
{
    public sealed class PooledLightEmitter
    {
        public int id;
        public Vector3 position;
        public Transform followTarget;
        public Color color;
        public float baseIntensity;
        public float baseRange;
        public bool flicker;
        public float flickerSeed;
        public bool boundToManaCrystal;
        public Vector3Int supportBlockCoord;
        public bool hasSupportBlock;
        public bool active = true;

        public Vector3 CurrentPos => followTarget != null ? followTarget.position : position;
    }

    /// <summary>
    /// Pool de PointLights reais por distância (mantém as 14 luzes mais próximas do Player ativas no URP),
    /// com cintilação em tochas, amplificação noturna via DayNightCycleController.NightFactor
    /// e remoção automática se um ManaCrystal ou bloco de suporte for destruído.
    /// </summary>
    public sealed class MagicalLightPool : MonoBehaviour
    {
        public static MagicalLightPool Instance { get; private set; }

        [SerializeField] private int maxActiveLights = 16;
        [SerializeField] private float maxActivationDistance = 58f;

        private readonly List<PooledLightEmitter> _emitters = new List<PooledLightEmitter>();
        private readonly List<Light> _pool = new List<Light>();
        private readonly List<PooledLightEmitter> _sorted = new List<PooledLightEmitter>();
        private Transform _playerTransform;
        private int _nextId = 1;
        private float _refreshTimer;

        public int EmitterCount => _emitters.Count;
        public int ActivePoolSize => _pool.Count;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            CreatePool();
        }

        private void Start()
        {
            GameObject p = GameObject.Find("Player");
            if (p != null) _playerTransform = p.transform;

            if (VoxelWorldManager.Instance != null)
            {
                VoxelWorldManager.Instance.OnManaCrystalBroken += HandleManaCrystalBroken;
                VoxelWorldManager.Instance.OnBlocksExploded += HandleBlocksExploded;
            }
        }

        private void OnDestroy()
        {
            if (VoxelWorldManager.Instance != null)
            {
                VoxelWorldManager.Instance.OnManaCrystalBroken -= HandleManaCrystalBroken;
                VoxelWorldManager.Instance.OnBlocksExploded -= HandleBlocksExploded;
            }
            if (Instance == this) Instance = null;
        }

        public int RegisterEmitter(
            Vector3 pos,
            Color color,
            float intensity,
            float range,
            bool flicker = false,
            bool boundToManaCrystal = false,
            Transform followTarget = null,
            bool hasSupportBlock = false,
            Vector3Int supportCoord = default)
        {
            int id = _nextId++;
            _emitters.Add(new PooledLightEmitter
            {
                id = id,
                position = pos,
                followTarget = followTarget,
                color = color,
                baseIntensity = intensity,
                baseRange = range,
                flicker = flicker,
                flickerSeed = id * 1.73f,
                boundToManaCrystal = boundToManaCrystal,
                hasSupportBlock = hasSupportBlock,
                supportBlockCoord = supportCoord,
                active = true
            });
            return id;
        }

        public void UnregisterEmitter(int id)
        {
            for (int i = _emitters.Count - 1; i >= 0; i--)
            {
                if (_emitters[i].id == id)
                {
                    _emitters.RemoveAt(i);
                    return;
                }
            }
        }

        public void ClearAllEmitters()
        {
            _emitters.Clear();
            for (int i = 0; i < _pool.Count; i++)
                if (_pool[i] != null) _pool[i].enabled = false;
        }

        private void Update()
        {
            if (_playerTransform == null)
            {
                GameObject p = GameObject.Find("Player");
                if (p != null) _playerTransform = p.transform;
                else return;
            }

            _refreshTimer -= Time.deltaTime;
            if (_refreshTimer <= 0f)
            {
                _refreshTimer = 0.08f;
                RefreshSortedList();
            }

            float nightFactor = DayNightCycleController.Instance != null ? DayNightCycleController.Instance.NightFactor : 0f;
            float nightIntMult = Mathf.Lerp(1.0f, 2.35f, nightFactor);
            float nightRangeMult = Mathf.Lerp(1.0f, 1.45f, nightFactor);
            float maxDistSqr = maxActivationDistance * maxActivationDistance;
            Vector3 refPos = _playerTransform.position;

            int assigned = 0;
            for (int i = 0; i < _sorted.Count && assigned < _pool.Count; i++)
            {
                PooledLightEmitter em = _sorted[i];
                if (!em.active) continue;
                Vector3 pos = em.CurrentPos;
                if ((pos - refPos).sqrMagnitude > maxDistSqr) break;

                Light l = _pool[assigned++];
                l.enabled = true;
                l.transform.position = pos;
                l.color = em.color;
                float flick = em.flicker
                    ? 0.88f + 0.18f * Mathf.PerlinNoise(Time.time * 7.5f, em.flickerSeed)
                    : 1f;
                l.intensity = em.baseIntensity * nightIntMult * flick;
                l.range = em.baseRange * nightRangeMult;
            }

            for (int i = assigned; i < _pool.Count; i++)
                _pool[i].enabled = false;
        }

        private void RefreshSortedList()
        {
            _sorted.Clear();
            for (int i = _emitters.Count - 1; i >= 0; i--)
            {
                if (_emitters[i].followTarget == null && !_emitters[i].active)
                {
                    _emitters.RemoveAt(i);
                    continue;
                }
                _sorted.Add(_emitters[i]);
            }

            Vector3 refPos = _playerTransform.position;
            _sorted.Sort((a, b) =>
                (a.CurrentPos - refPos).sqrMagnitude.CompareTo((b.CurrentPos - refPos).sqrMagnitude));
        }

        private void HandleManaCrystalBroken(Vector3 brokenPos)
        {
            VoxelWorldManager world = VoxelWorldManager.Instance;
            for (int i = _emitters.Count - 1; i >= 0; i--)
            {
                PooledLightEmitter em = _emitters[i];
                if (!em.boundToManaCrystal) continue;
                if ((em.position - brokenPos).sqrMagnitude <= 4.5f)
                {
                    // Remove luz se não houver mais nenhum ManaCrystal naquela coordenada
                    if (world == null || world.GetBlockAt(em.position) != BlockType.ManaCrystal)
                        _emitters.RemoveAt(i);
                }
            }
        }

        private void HandleBlocksExploded(Vector3 center, int count)
        {
            VoxelWorldManager world = VoxelWorldManager.Instance;
            if (world == null) return;

            for (int i = _emitters.Count - 1; i >= 0; i--)
            {
                PooledLightEmitter em = _emitters[i];
                if (em.hasSupportBlock && !VoxelBlockColors.IsSolid(world.GetBlockWorld(em.supportBlockCoord.x, em.supportBlockCoord.y, em.supportBlockCoord.z)))
                {
                    if (em.followTarget != null && em.followTarget.parent != null)
                        Destroy(em.followTarget.parent.gameObject);
                    _emitters.RemoveAt(i);
                }
            }
        }

        private void CreatePool()
        {
            GameObject holder = new GameObject("PooledMagicalLights");
            holder.transform.SetParent(transform, false);
            for (int i = 0; i < maxActiveLights; i++)
            {
                GameObject go = new GameObject($"MagicPointLight_{i}");
                go.transform.SetParent(holder.transform, false);
                Light l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.shadows = LightShadows.None; // URP performance: sem custo de shadowmap por point light
                l.enabled = false;
                _pool.Add(l);
            }
        }
    }
}
