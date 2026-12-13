using System;
using System.Collections.Generic;
using System.IO;
using MagicWorld.Spells.Sculpture;
using UnityEngine;

namespace MagicWorld.Spells.Cache
{
    public sealed class JsonSpellCacheRepository : ISpellCacheRepository
    {
        [Serializable]
        private sealed class CacheEntry
        {
            public string key;
            public SculptedSpellBlueprint blueprint;
        }

        [Serializable]
        private sealed class CacheFileData
        {
            public List<CacheEntry> entries = new List<CacheEntry>();
        }

        private readonly string _filePath;
        private readonly Dictionary<string, SculptedSpellBlueprint> _cache = new Dictionary<string, SculptedSpellBlueprint>(StringComparer.Ordinal);

        public string FilePath => _filePath;
        public int Count => _cache.Count;

        public JsonSpellCacheRepository(string customFilePath = null)
        {
            _filePath = string.IsNullOrEmpty(customFilePath)
                ? Path.Combine(Application.persistentDataPath, "sculpture_spell_cache.json")
                : customFilePath;

            LoadOrSeed();
        }

        public bool TryGet(string normalizedPhrase, out SculptedSpellBlueprint blueprint)
        {
            string key = SpellPhraseNormalizer.Normalize(normalizedPhrase);
            if (!string.IsNullOrEmpty(key) && _cache.TryGetValue(key, out SculptedSpellBlueprint stored) && stored != null)
            {
                blueprint = stored.Clone();
                return true;
            }

            blueprint = null;
            return false;
        }

        public void Save(string normalizedPhrase, SculptedSpellBlueprint blueprint)
        {
            string key = SpellPhraseNormalizer.Normalize(normalizedPhrase);
            if (string.IsNullOrEmpty(key) || blueprint == null) return;

            if (!SculptureBudgetValidator.ValidateAndClamp(blueprint, out _)) return;

            SculptedSpellBlueprint copy = blueprint.Clone();
            copy.normalizedPhrase = key;
            _cache[key] = copy;
            PersistToDisk();
        }

        private void LoadOrSeed()
        {
            _cache.Clear();

            if (File.Exists(_filePath))
            {
                try
                {
                    string json = File.ReadAllText(_filePath);
                    CacheFileData data = JsonUtility.FromJson<CacheFileData>(json);
                    if (data?.entries != null)
                    {
                        for (int i = 0; i < data.entries.Count; i++)
                        {
                            CacheEntry entry = data.entries[i];
                            if (entry != null && !string.IsNullOrEmpty(entry.key) && entry.blueprint != null)
                            {
                                _cache[entry.key] = entry.blueprint;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[JsonSpellCacheRepository] Failed to read sculpture cache, re-seeding: {ex.Message}");
                }
            }

            if (_cache.Count == 0)
            {
                SeedDefaultSculptures();
                PersistToDisk();
            }
        }

        private void SeedDefaultSculptures()
        {
            _cache["elefante com metralhadora"] = new SculptedSpellBlueprint
            {
                spellName = "Elefante de Guerra",
                normalizedPhrase = "elefante com metralhadora",
                spawnMode = "InFrontOfCaster",
                duration = 10f,
                manaCost = 52f,
                cooldown = 6f,
                moveSpeed = 4.5f,
                fireRate = 5.5f,
                damage = 14f,
                radius = 4f,
                effectColor = "#FF7700",
                behaviors = new List<string> { "WalkTowardsEnemy", "RapidFireTurret" },
                parts = new List<SculpturePart>
                {
                    // Body
                    new SculpturePart { shape = "cube", px = 0f, py = 1.25f, pz = 0f, sx = 1.35f, sy = 1.15f, sz = 2.0f, hexColor = "#7E848C" },
                    // 4 cylindrical legs
                    new SculpturePart { shape = "cylinder", px = -0.46f, py = 0.45f, pz = 0.65f, sx = 0.36f, sy = 0.55f, sz = 0.36f, hexColor = "#6E747C" },
                    new SculpturePart { shape = "cylinder", px =  0.46f, py = 0.45f, pz = 0.65f, sx = 0.36f, sy = 0.55f, sz = 0.36f, hexColor = "#6E747C" },
                    new SculpturePart { shape = "cylinder", px = -0.46f, py = 0.45f, pz = -0.65f, sx = 0.36f, sy = 0.55f, sz = 0.36f, hexColor = "#6E747C" },
                    new SculpturePart { shape = "cylinder", px =  0.46f, py = 0.45f, pz = -0.65f, sx = 0.36f, sy = 0.55f, sz = 0.36f, hexColor = "#6E747C" },
                    // Head
                    new SculpturePart { shape = "sphere", px = 0f, py = 1.6f, pz = 1.15f, sx = 1.05f, sy = 1.0f, sz = 1.0f, hexColor = "#858B94" },
                    // Trunk
                    new SculpturePart { shape = "cylinder", px = 0f, py = 1.12f, pz = 1.72f, rx = 20f, sx = 0.26f, sy = 0.68f, sz = 0.26f, hexColor = "#7A8088" },
                    // 2 Wide Ears
                    new SculpturePart { shape = "cube", px = -0.74f, py = 1.65f, pz = 1.02f, ry = -22f, sx = 0.14f, sy = 0.88f, sz = 0.72f, hexColor = "#70767F" },
                    new SculpturePart { shape = "cube", px =  0.74f, py = 1.65f, pz = 1.02f, ry =  22f, sx = 0.14f, sy = 0.88f, sz = 0.72f, hexColor = "#70767F" },
                    // 2 White Tusks
                    new SculpturePart { shape = "capsule", px = -0.28f, py = 1.25f, pz = 1.62f, rx = 58f, ry = -12f, sx = 0.12f, sy = 0.40f, sz = 0.12f, hexColor = "#F5F2E6" },
                    new SculpturePart { shape = "capsule", px =  0.28f, py = 1.25f, pz = 1.62f, rx = 58f, ry =  12f, sx = 0.12f, sy = 0.40f, sz = 0.12f, hexColor = "#F5F2E6" },
                    // Mounted Black Machine Gun Receiver + Barrel + Glowing Muzzle
                    new SculpturePart { shape = "cube", px = 0f, py = 2.02f, pz = 0.15f, sx = 0.42f, sy = 0.34f, sz = 0.85f, hexColor = "#1E2024" },
                    new SculpturePart { shape = "cylinder", px = 0f, py = 2.05f, pz = 0.95f, rx = 90f, sx = 0.14f, sy = 0.72f, sz = 0.14f, hexColor = "#121417" },
                    new SculpturePart { shape = "sphere", px = 0f, py = 2.05f, pz = 1.66f, sx = 0.20f, sy = 0.20f, sz = 0.20f, hexColor = "#FF6600", emissive = true }
                }
            };

            _cache["buraco negro"] = new SculptedSpellBlueprint
            {
                spellName = "Singularidade Abissal",
                normalizedPhrase = "buraco negro",
                spawnMode = "AboveAimPoint",
                duration = 6f,
                manaCost = 55f,
                cooldown = 7f,
                moveSpeed = 0f,
                fireRate = 1f,
                damage = 24f,
                radius = 9f,
                effectColor = "#8A2BE2",
                behaviors = new List<string> { "GravityPull", "ExplodeOnContact" },
                parts = new List<SculpturePart>
                {
                    new SculpturePart { shape = "sphere", px = 0f, py = 0f, pz = 0f, sx = 1.4f, sy = 1.4f, sz = 1.4f, hexColor = "#0B0014", emissive = false },
                    new SculpturePart { shape = "ring", px = 0f, py = 0f, pz = 0f, rx = 25f, ry = 10f, sx = 2.8f, sy = 0.35f, sz = 2.8f, hexColor = "#8A2BE2", emissive = true },
                    new SculpturePart { shape = "ring", px = 0f, py = 0f, pz = 0f, rx = -35f, rz = 40f, sx = 3.6f, sy = 0.35f, sz = 3.6f, hexColor = "#C71585", emissive = true },
                    new SculpturePart { shape = "sphere", px = 0f, py = 0f, pz = 0f, sx = 0.65f, sy = 0.65f, sz = 0.65f, hexColor = "#D870FF", emissive = true }
                }
            };
        }

        private void PersistToDisk()
        {
            try
            {
                string dir = Path.GetDirectoryName(_filePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                CacheFileData data = new CacheFileData();
                foreach (KeyValuePair<string, SculptedSpellBlueprint> kvp in _cache)
                {
                    data.entries.Add(new CacheEntry { key = kvp.Key, blueprint = kvp.Value });
                }

                File.WriteAllText(_filePath, JsonUtility.ToJson(data, prettyPrint: true));
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[JsonSpellCacheRepository] Failed to write sculpture cache: {ex.Message}");
            }
        }
    }
}
