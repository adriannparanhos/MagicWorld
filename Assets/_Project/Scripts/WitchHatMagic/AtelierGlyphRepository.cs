using System;
using System.Collections.Generic;
using System.IO;
using MagicWorld.Spells.Cache;
using UnityEngine;

namespace MagicWorld.WitchHatMagic
{
    [Serializable]
    public sealed class AtelierGrimoireEntry
    {
        public AtelierSpellBlueprint blueprint;
        public CompiledAtelierSpell compiledSpell;

        public AtelierGrimoireEntry Clone()
        {
            AtelierSpellBlueprint bpClone = blueprint != null ? blueprint.Clone() : new AtelierSpellBlueprint();
            CompiledAtelierSpell compClone = compiledSpell != null ? compiledSpell.Clone() : AtelierSpellCompiler.Compile(bpClone);
            compClone.source = bpClone;
            return new AtelierGrimoireEntry
            {
                blueprint = bpClone,
                compiledSpell = compClone
            };
        }
    }

    /// <summary>
    /// Persistência local do Grimório em Application.persistentDataPath/grimoire_glyphs.json.
    /// Salva cada feitiço como { blueprint, compiledSpell } para execução 100% local (0ms) no combate 3v3.
    /// </summary>
    public sealed class AtelierGlyphRepository
    {
        [Serializable]
        private sealed class GlyphFileWrapper
        {
            public List<AtelierGrimoireEntry> entries = new List<AtelierGrimoireEntry>();
        }

        private readonly string _filePath;
        private readonly List<AtelierGrimoireEntry> _entries = new List<AtelierGrimoireEntry>();

        public string FilePath => _filePath;
        public IReadOnlyList<AtelierGrimoireEntry> Entries => _entries;

        public AtelierGlyphRepository(string customPath = null)
        {
            _filePath = string.IsNullOrEmpty(customPath)
                ? Path.Combine(Application.persistentDataPath, "grimoire_glyphs.json")
                : customPath;
            LoadOrSeed();
        }

        public bool TryGetEntryByTrigger(string rawPhrase, out AtelierGrimoireEntry entry)
        {
            string key = SpellPhraseNormalizer.Normalize(rawPhrase);
            if (!string.IsNullOrEmpty(key))
            {
                for (int i = 0; i < _entries.Count; i++)
                {
                    if (_entries[i]?.blueprint != null &&
                        string.Equals(_entries[i].blueprint.normalizedTrigger, key, StringComparison.Ordinal))
                    {
                        entry = _entries[i].Clone();
                        return true;
                    }
                }
            }
            entry = null;
            return false;
        }

        public bool TryGetByTrigger(string rawPhrase, out AtelierSpellBlueprint blueprint)
        {
            if (TryGetEntryByTrigger(rawPhrase, out AtelierGrimoireEntry entry))
            {
                blueprint = entry.blueprint;
                return true;
            }
            blueprint = null;
            return false;
        }

        public void Save(AtelierSpellBlueprint bp, CompiledAtelierSpell compiled = null)
        {
            if (bp == null || string.IsNullOrWhiteSpace(bp.spellName)) return;

            AtelierSpellBlueprint copy = bp.Clone();
            copy.spellName = copy.spellName.Trim();
            copy.SyncTriggerFromName();
            copy.RecalculateNesting();
            if (string.IsNullOrEmpty(copy.normalizedTrigger)) return;

            CompiledAtelierSpell compCopy = compiled != null
                ? compiled.Clone()
                : AtelierSpellCompiler.Compile(copy);
            compCopy.source = copy;
            compCopy.ValidateAndClamp();

            AtelierGrimoireEntry entry = new AtelierGrimoireEntry
            {
                blueprint = copy,
                compiledSpell = compCopy
            };

            int idx = _entries.FindIndex(e =>
                e?.blueprint != null &&
                string.Equals(e.blueprint.normalizedTrigger, copy.normalizedTrigger, StringComparison.Ordinal));
            if (idx >= 0) _entries[idx] = entry;
            else _entries.Add(entry);

            PersistToDisk();
        }

        public bool Delete(string normalizedTrigger)
        {
            int idx = _entries.FindIndex(e =>
                e?.blueprint != null &&
                string.Equals(e.blueprint.normalizedTrigger, normalizedTrigger, StringComparison.Ordinal));
            if (idx < 0) return false;
            _entries.RemoveAt(idx);
            PersistToDisk();
            return true;
        }

        private void LoadOrSeed()
        {
            _entries.Clear();
            if (File.Exists(_filePath))
            {
                try
                {
                    GlyphFileWrapper data = JsonUtility.FromJson<GlyphFileWrapper>(File.ReadAllText(_filePath));
                    if (data?.entries != null)
                    {
                        for (int i = 0; i < data.entries.Count; i++)
                        {
                            AtelierGrimoireEntry e = data.entries[i];
                            if (e?.blueprint != null && !string.IsNullOrEmpty(e.blueprint.normalizedTrigger))
                            {
                                if (e.compiledSpell == null || string.IsNullOrEmpty(e.compiledSpell.manifestationType))
                                    e.compiledSpell = AtelierSpellCompiler.Compile(e.blueprint);
                                e.compiledSpell.source = e.blueprint;
                                e.compiledSpell.ValidateAndClamp();
                                _entries.Add(e);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[AtelierGlyphRepository] Read failed, re-seeding: {ex.Message}");
                }
            }

            if (_entries.Count == 0)
            {
                SeedDefaults();
                PersistToDisk();
            }
        }

        private void SeedDefaults()
        {
            // 1. "jato de agua" — Water + Column simétrico (90°) + Anel Fechado (0ms pronto!)
            AddSeeded(new AtelierSpellBlueprint
            {
                spellName = "Jato de Agua",
                normalizedTrigger = "jato de agua",
                glyphs = new List<MagicGlyphNode>
                {
                    new MagicGlyphNode
                    {
                        id = 1,
                        centerPos = Vector2.zero,
                        ringRadius = 0.58f,
                        isRingClosed = true,
                        centralSigil = SigilElement.Water,
                        parentGlyphId = -1,
                        keystones = new List<PlacedKeystone>
                        {
                            new PlacedKeystone(KeystoneType.Column, false, 90f, 0.72f)
                        }
                    }
                }
            });

            // 2. "muro flamejante" — Glifo interno Earth+Expansion aninhado em glifo externo Fire+Dispersion
            AtelierSpellBlueprint fireWall = new AtelierSpellBlueprint
            {
                spellName = "Muro Flamejante",
                normalizedTrigger = "muro flamejante",
                glyphs = new List<MagicGlyphNode>
                {
                    new MagicGlyphNode
                    {
                        id = 1,
                        centerPos = Vector2.zero,
                        ringRadius = 0.36f,
                        isRingClosed = true,
                        centralSigil = SigilElement.Earth,
                        parentGlyphId = 2,
                        keystones = new List<PlacedKeystone>
                        {
                            new PlacedKeystone(KeystoneType.Expansion, false, 90f, 0.72f),
                            new PlacedKeystone(KeystoneType.Expansion, false, 270f, 0.72f)
                        }
                    },
                    new MagicGlyphNode
                    {
                        id = 2,
                        centerPos = Vector2.zero,
                        ringRadius = 0.76f,
                        isRingClosed = true,
                        centralSigil = SigilElement.Fire,
                        parentGlyphId = -1,
                        keystones = new List<PlacedKeystone>
                        {
                            new PlacedKeystone(KeystoneType.Dispersion, false, 0f, 0.76f),
                            new PlacedKeystone(KeystoneType.Dispersion, false, 180f, 0.76f)
                        }
                    }
                }
            };
            fireWall.RecalculateNesting();
            AddSeeded(fireWall);

            // 3. "armadilha de fogo" — Fire + Dispersion simétrico (0°, 120°, 240°) + Anel ABERTO
            AddSeeded(new AtelierSpellBlueprint
            {
                spellName = "Armadilha de Fogo",
                normalizedTrigger = "armadilha de fogo",
                glyphs = new List<MagicGlyphNode>
                {
                    new MagicGlyphNode
                    {
                        id = 1,
                        centerPos = Vector2.zero,
                        ringRadius = 0.62f,
                        isRingClosed = false,
                        centralSigil = SigilElement.Fire,
                        parentGlyphId = -1,
                        keystones = new List<PlacedKeystone>
                        {
                            new PlacedKeystone(KeystoneType.Dispersion, false, 0f, 0.72f),
                            new PlacedKeystone(KeystoneType.Dispersion, false, 120f, 0.72f),
                            new PlacedKeystone(KeystoneType.Dispersion, false, 240f, 0.72f)
                        }
                    }
                }
            });
        }

        private void AddSeeded(AtelierSpellBlueprint bp)
        {
            CompiledAtelierSpell comp = AtelierSpellCompiler.Compile(bp);
            comp.source = bp;
            _entries.Add(new AtelierGrimoireEntry { blueprint = bp, compiledSpell = comp });
        }

        private void PersistToDisk()
        {
            try
            {
                string dir = Path.GetDirectoryName(_filePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(_filePath, JsonUtility.ToJson(new GlyphFileWrapper { entries = _entries }, prettyPrint: true));
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[AtelierGlyphRepository] Write failed: {ex.Message}");
            }
        }
    }
}
