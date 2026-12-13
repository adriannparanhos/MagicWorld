using System.Collections.Generic;
using MagicWorld.Combat;
using MagicWorld.Magic.Core;
using UnityEngine;
using UnityEngine.Pool;

namespace MagicWorld.Magic.Visuals
{
    /// <summary>
    /// Object Pooling centralizado baseado em UnityEngine.Pool.ObjectPool<GameObject>
    /// para projéteis frequentes (LMB Fireball) e impactos/VFX do Free Quick Effects Vol. 1.
    /// Elimina picos de Instantiate/Destroy e GC durante o combate PvP.
    /// </summary>
    public static class SpellObjectPool
    {
        private static readonly Dictionary<GameObject, ObjectPool<GameObject>> Pools = new Dictionary<GameObject, ObjectPool<GameObject>>();
        private static readonly Dictionary<GameObject, GameObject> InstanceToPrefab = new Dictionary<GameObject, GameObject>();
        private static Transform _poolRoot;
        private static GameObject _pentaOrbTemplate;

        public static int TotalPoolGets { get; private set; }
        public static int TotalPoolReleases { get; private set; }
        public static int PoolBucketCount => Pools.Count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Pools.Clear();
            InstanceToPrefab.Clear();
            _poolRoot = null;
            _pentaOrbTemplate = null;
            TotalPoolGets = 0;
            TotalPoolReleases = 0;
        }

        private static Transform GetPoolRoot()
        {
            if (_poolRoot == null)
            {
                GameObject go = new GameObject("SpellObjectPool_Root");
                Object.DontDestroyOnLoad(go);
                _poolRoot = go.transform;
            }
            return _poolRoot;
        }

        private static ObjectPool<GameObject> GetOrCreatePool(GameObject prefab, int defaultCapacity = 8, int maxSize = 48)
        {
            if (Pools.TryGetValue(prefab, out ObjectPool<GameObject> existing))
                return existing;

            ObjectPool<GameObject> pool = new ObjectPool<GameObject>(
                createFunc: () =>
                {
                    GameObject inst = Object.Instantiate(prefab, GetPoolRoot());
                    inst.SetActive(false);
                    InstanceToPrefab[inst] = prefab;
                    return inst;
                },
                actionOnGet: go =>
                {
                    if (go != null) go.SetActive(true);
                },
                actionOnRelease: go =>
                {
                    if (go != null)
                    {
                        go.SetActive(false);
                        go.transform.SetParent(GetPoolRoot(), false);
                    }
                },
                actionOnDestroy: go =>
                {
                    if (go != null)
                    {
                        InstanceToPrefab.Remove(go);
                        Object.Destroy(go);
                    }
                },
                collectionCheck: false,
                defaultCapacity: defaultCapacity,
                maxSize: maxSize);

            Pools[prefab] = pool;
            return pool;
        }

        public static GameObject SpawnPooledVfx(
            GameObject prefab,
            Vector3 position,
            Quaternion rotation,
            float scale,
            float lifetimeSeconds,
            ResolvedElementProfile profile)
        {
            if (prefab == null) return null;

            ObjectPool<GameObject> pool = GetOrCreatePool(prefab, 6, 36);
            GameObject inst = pool.Get();
            if (inst == null) return null;

            TotalPoolGets++;
            inst.transform.SetParent(null, false);
            inst.transform.SetPositionAndRotation(position, rotation);
            inst.transform.localScale = Vector3.one * scale;

            // Se o prefab usa o sistema VFX Modular, aplica ElementVFXProfile sem clonar materiais
            ModularVFXApplier modularApplier = inst.GetComponent<ModularVFXApplier>();
            ElementVFXProfile modularProfile = modularApplier != null ? SpellVfxLibrary.Load()?.GetModularElementProfile(profile) : null;
            if (modularApplier != null && modularProfile != null)
            {
                modularApplier.ApplyProfile(modularProfile);
                ParticleSystem[] modularSystems = inst.GetComponentsInChildren<ParticleSystem>(true);
                for (int i = 0; i < modularSystems.Length; i++)
                {
                    modularSystems[i].Clear(true);
                    modularSystems[i].Play(true);
                }
            }
            else
            {
                // Reinicia ParticleSystems reutilizados e aplica cor Flyweight sem clonar materiais
                SpellElementFlyweight fw = SpellElementFlyweight.Get(profile);
                ParticleSystem[] systems = inst.GetComponentsInChildren<ParticleSystem>(true);
                for (int i = 0; i < systems.Length; i++)
                {
                    var main = systems[i].main;
                    main.startColor = fw.PrimaryColor;
                    systems[i].Clear(true);
                    systems[i].Play(true);
                }

                Renderer[] renderers = inst.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    SpellElementFlyweight.ApplyColorWithPropertyBlock(renderers[i], fw.PrimaryColor, fw.HdrCoreColor);
                }
            }

            PooledAutoRelease autoRel = inst.GetComponent<PooledAutoRelease>() ?? inst.AddComponent<PooledAutoRelease>();
            autoRel.Arm(lifetimeSeconds);
            return inst;
        }

        public static SpellProjectile SpawnPooledProjectile(SpellProjectile prefab, Vector3 position, Quaternion rotation)
        {
            if (prefab == null) return null;

            ObjectPool<GameObject> pool = GetOrCreatePool(prefab.gameObject, 10, 40);
            GameObject inst = pool.Get();
            if (inst == null) return null;

            TotalPoolGets++;
            inst.transform.SetParent(null, false);
            inst.transform.SetPositionAndRotation(position, rotation);
            return inst.GetComponent<SpellProjectile>();
        }

        /// <summary>
        /// Sub-projétil leve em Object Pool para Pluvia e Spargo (zero clonagem de material via Flyweight MaterialPropertyBlock).
        /// </summary>
        public static GameObject SpawnPooledPentaOrb(Vector3 position, float scale, float lifetimeSeconds, ResolvedElementProfile profile)
        {
            if (_pentaOrbTemplate == null)
            {
                _pentaOrbTemplate = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                _pentaOrbTemplate.name = "PooledPentaSubOrb_Template";
                _pentaOrbTemplate.SetActive(false);
                Collider c = _pentaOrbTemplate.GetComponent<Collider>();
                if (c != null) Object.Destroy(c);
                Renderer r = _pentaOrbTemplate.GetComponent<Renderer>();
                if (r != null) r.sharedMaterial = SpellElementFlyweight.GetSharedUnlitMaterial();

                TrailRenderer tr = _pentaOrbTemplate.AddComponent<TrailRenderer>();
                tr.time = 0.28f;
                tr.startWidth = 0.45f;
                tr.endWidth = 0.04f;
                tr.numCapVertices = 0;
                tr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
                tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                _pentaOrbTemplate.transform.SetParent(GetPoolRoot(), false);
            }

            ObjectPool<GameObject> pool = GetOrCreatePool(_pentaOrbTemplate, 16, 64);
            GameObject inst = pool.Get();
            if (inst == null) return null;

            TotalPoolGets++;
            inst.transform.SetParent(null, false);
            inst.transform.SetPositionAndRotation(position, Quaternion.identity);
            inst.transform.localScale = Vector3.one * scale;

            SpellElementFlyweight fw = SpellElementFlyweight.Get(profile);
            Renderer rend = inst.GetComponent<Renderer>();
            if (rend != null)
            {
                rend.sharedMaterial = SpellElementFlyweight.GetSharedUnlitMaterial();
                SpellElementFlyweight.ApplyColorWithPropertyBlock(rend, fw.PrimaryColor, fw.HdrCoreColor);
            }

            TrailRenderer trail = inst.GetComponent<TrailRenderer>();
            if (trail != null)
            {
                trail.Clear();
                trail.startColor = fw.HdrCoreColor;
                trail.endColor = new Color(fw.PrimaryColor.r, fw.PrimaryColor.g, fw.PrimaryColor.b, 0f);
                SpellElementFlyweight.ApplyColorWithPropertyBlock(trail, fw.PrimaryColor, fw.HdrCoreColor);
            }

            PooledAutoRelease autoRel = inst.GetComponent<PooledAutoRelease>() ?? inst.AddComponent<PooledAutoRelease>();
            autoRel.Arm(lifetimeSeconds);
            return inst;
        }

        public static bool Release(GameObject instance)
        {
            if (instance == null) return false;
            if (!instance.activeSelf) return true;

            if (InstanceToPrefab.TryGetValue(instance, out GameObject prefab) && Pools.TryGetValue(prefab, out ObjectPool<GameObject> pool))
            {
                TotalPoolReleases++;
                pool.Release(instance);
                return true;
            }

            return false;
        }
    }

    public sealed class PooledAutoRelease : MonoBehaviour
    {
        private float _remaining;
        private bool _armed;

        public void Arm(float lifetimeSeconds)
        {
            _remaining = Mathf.Max(0.15f, lifetimeSeconds);
            _armed = true;
        }

        private void Update()
        {
            if (!_armed) return;
            _remaining -= Time.deltaTime;
            if (_remaining <= 0f)
            {
                _armed = false;
                if (!SpellObjectPool.Release(gameObject))
                    Destroy(gameObject);
            }
        }
    }
}
