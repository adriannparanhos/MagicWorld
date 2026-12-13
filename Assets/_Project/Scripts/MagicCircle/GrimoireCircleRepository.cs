using System;
using System.Collections.Generic;
using System.IO;
using MagicWorld.ArcaneLanguage;
using MagicWorld.Spells.Cache;
using UnityEngine;

namespace MagicWorld.MagicCircle
{
    public sealed class GrimoireCircleRepository
    {
        [Serializable]
        private sealed class CircleFileWrapper
        {
            public List<MagicCircleBlueprint> circles = new List<MagicCircleBlueprint>();
        }

        private readonly string _filePath;
        private readonly List<MagicCircleBlueprint> _circles = new List<MagicCircleBlueprint>();

        public string FilePath => _filePath;
        public IReadOnlyList<MagicCircleBlueprint> Circles => _circles;

        public GrimoireCircleRepository(string customPath = null)
        {
            _filePath = string.IsNullOrEmpty(customPath)
                ? Path.Combine(Application.persistentDataPath, "grimoire_circles.json")
                : customPath;

            LoadOrSeed();
        }

        public bool TryGetByTrigger(string rawPhrase, out MagicCircleBlueprint blueprint)
        {
            string key = SpellPhraseNormalizer.Normalize(rawPhrase);
            if (!string.IsNullOrEmpty(key))
            {
                for (int i = 0; i < _circles.Count; i++)
                {
                    if (string.Equals(_circles[i].normalizedTrigger, key, StringComparison.Ordinal))
                    {
                        blueprint = _circles[i].Clone();
                        return true;
                    }
                }
            }

            blueprint = null;
            return false;
        }

        public void Save(MagicCircleBlueprint blueprint)
        {
            if (blueprint == null || string.IsNullOrWhiteSpace(blueprint.spellName)) return;

            MagicCircleBlueprint copy = blueprint.Clone();
            copy.spellName = copy.spellName.Trim();
            copy.SyncTriggerFromName();
            if (string.IsNullOrEmpty(copy.normalizedTrigger)) return;

            int existingIdx = _circles.FindIndex(c => string.Equals(c.normalizedTrigger, copy.normalizedTrigger, StringComparison.Ordinal));
            if (existingIdx >= 0) _circles[existingIdx] = copy;
            else _circles.Add(copy);

            PersistToDisk();
        }

        public bool Delete(string normalizedTrigger)
        {
            int idx = _circles.FindIndex(c => string.Equals(c.normalizedTrigger, normalizedTrigger, StringComparison.Ordinal));
            if (idx < 0) return false;

            _circles.RemoveAt(idx);
            PersistToDisk();
            return true;
        }

        private void LoadOrSeed()
        {
            _circles.Clear();
            if (File.Exists(_filePath))
            {
                try
                {
                    CircleFileWrapper data = JsonUtility.FromJson<CircleFileWrapper>(File.ReadAllText(_filePath));
                    if (data?.circles != null)
                    {
                        for (int i = 0; i < data.circles.Count; i++)
                        {
                            if (data.circles[i] != null && !string.IsNullOrEmpty(data.circles[i].normalizedTrigger))
                            {
                                _circles.Add(data.circles[i]);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[GrimoireCircleRepository] Read failed, re-seeding: {ex.Message}");
                }
            }

            if (_circles.Count == 0)
            {
                SeedDefaults();
                PersistToDisk();
            }
        }

        private void SeedDefaults()
        {
            // 1. "ignis sphaera" — Anel fechado + Ignis no centro + Seta para cima
            _circles.Add(new MagicCircleBlueprint
            {
                spellName = "Ignis Sphaera",
                normalizedTrigger = "ignis sphaera",
                ring = new ContainmentRingData
                {
                    exists = true,
                    radius = 0.75f,
                    isClosed = true,
                    startAngleDeg = 0f,
                    arcAngleDeg = 360f
                },
                glyphs = new List<PlacedElementGlyph>
                {
                    new PlacedElementGlyph(ArcaneElement.Ignis, Vector2.zero)
                },
                arrows = new List<VectorArrowStroke>
                {
                    new VectorArrowStroke(new Vector2(0f, -0.25f), new Vector2(0f, 0.60f))
                },
                connections = new List<ConnectionLineStroke>(),
                spirals = new List<SpiralStroke>()
            });

            // 2. "magma jato" — Anel aberto no topo + Ignis e Petra conectados por linha
            _circles.Add(new MagicCircleBlueprint
            {
                spellName = "Magma Jato",
                normalizedTrigger = "magma jato",
                ring = new ContainmentRingData
                {
                    exists = true,
                    radius = 0.78f,
                    isClosed = false,
                    startAngleDeg = 115f,
                    arcAngleDeg = 310f
                },
                glyphs = new List<PlacedElementGlyph>
                {
                    new PlacedElementGlyph(ArcaneElement.Ignis, new Vector2(-0.24f, 0.0f)),
                    new PlacedElementGlyph(ArcaneElement.Petra, new Vector2(0.24f, 0.0f))
                },
                arrows = new List<VectorArrowStroke>(),
                connections = new List<ConnectionLineStroke>
                {
                    new ConnectionLineStroke(0, 1)
                },
                spirals = new List<SpiralStroke>()
            });
        }

        private void PersistToDisk()
        {
            try
            {
                string dir = Path.GetDirectoryName(_filePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

                CircleFileWrapper wrapper = new CircleFileWrapper { circles = _circles };
                File.WriteAllText(_filePath, JsonUtility.ToJson(wrapper, prettyPrint: true));
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GrimoireCircleRepository] Write failed: {ex.Message}");
            }
        }
    }
}
