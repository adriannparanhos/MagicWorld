using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using MagicWorld.Magic.Core;
using UnityEngine;

namespace MagicWorld.Magic.Voice
{
    [Serializable]
    public sealed class SpellDictionaryEntry
    {
        public string customName;
        public SpellBlueprint blueprint;
    }

    [Serializable]
    internal sealed class SpellDictionaryFileData
    {
        public List<SpellDictionaryEntry> entries = new List<SpellDictionaryEntry>();
    }

    /// <summary>
    /// Dicionário persistente de magias (JSON em Application.persistentDataPath/spell_dictionary.json)
    /// com normalização, busca fuzzy por Distância de Levenshtein e geração de gramática JSON dinâmica para Vosk.
    /// </summary>
    public sealed class SpellDictionary
    {
        private static SpellDictionary _shared;
        public static SpellDictionary Shared
        {
            get
            {
                if (_shared == null)
                {
                    _shared = new SpellDictionary();
                    _shared.Load();
                }
                return _shared;
            }
        }

        public static event Action OnDictionaryChanged;
        public static event Action OnDictionaryUpdated;

        private readonly List<SpellDictionaryEntry> _entries = new List<SpellDictionaryEntry>();
        private static string SaveFilePath => Path.Combine(Application.persistentDataPath, "spell_dictionary.json");

        public int Count => _entries.Count;

        public SpellDictionary() { }

        public bool SaveSpell(string customName, SpellBlueprint blueprint)
        {
            string cleanName = CleanDisplayName(customName);
            if (string.IsNullOrEmpty(cleanName) || blueprint == null || blueprint.IsEmpty)
                return false;

            SpellBlueprint copy = blueprint.Clone();
            copy.Sanitize();

            string key = NormalizeKey(cleanName);
            bool replaced = false;
            for (int i = 0; i < _entries.Count; i++)
            {
                if (NormalizeKey(_entries[i].customName) == key)
                {
                    _entries[i].customName = cleanName;
                    _entries[i].blueprint = copy;
                    replaced = true;
                    break;
                }
            }

            if (!replaced)
            {
                _entries.Add(new SpellDictionaryEntry
                {
                    customName = cleanName,
                    blueprint = copy
                });
            }

            Save();
            NotifyUpdated();
            Debug.Log($"[SpellVoiceDictionary] Magia {(replaced ? "atualizada" : "salva")}: \"{cleanName}\" (Total={_entries.Count})");
            return true;
        }

        public bool TryGetSpell(string name, out SpellBlueprint blueprint)
        {
            blueprint = null;
            string key = NormalizeKey(name);
            if (string.IsNullOrEmpty(key) || key == "unk") return false;

            for (int i = 0; i < _entries.Count; i++)
            {
                if (NormalizeKey(_entries[i].customName) == key && _entries[i].blueprint != null)
                {
                    blueprint = _entries[i].blueprint.Clone();
                    blueprint.Sanitize();
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Busca exata ou aproximada (Distância de Levenshtein: similaridade >= 75% ou distância <= 2).
        /// </summary>
        public bool TryFindSpellFuzzy(string rawTranscript, out string matchedName, out SpellBlueprint blueprint, bool allowFuzzy = true)
        {
            matchedName = null;
            blueprint = null;

            string norm = NormalizeKey(rawTranscript);
            if (string.IsNullOrEmpty(norm) || norm == "unk") return false;

            // 0. Easter Egg Secreto: Magia Proibida "DOOM" (sem precisar registrar no dicionário!)
            if (norm == "doom" || norm == "perdicao" || (allowFuzzy && (norm == "dum" || norm == "duum")))
            {
                matchedName = "DOOM";
                blueprint = SpellBlueprint.CreateDoomBlueprint();
                return true;
            }

            // 1. Match exato (ou frase contendo o nome exato da magia)
            for (int i = 0; i < _entries.Count; i++)
            {
                string entryNorm = NormalizeKey(_entries[i].customName);
                if (string.IsNullOrEmpty(entryNorm)) continue;
                if (norm == entryNorm || norm.Contains(entryNorm))
                {
                    matchedName = _entries[i].customName;
                    blueprint = _entries[i].blueprint.Clone();
                    blueprint.Sanitize();
                    return true;
                }
            }

            if (!allowFuzzy) return false;

            // 2. Fuzzy Match por Distância de Levenshtein (similaridade >= 75% ou distância <= 2)
            int bestDist = int.MaxValue;
            float bestSim = 0f;
            SpellDictionaryEntry bestEntry = null;

            for (int i = 0; i < _entries.Count; i++)
            {
                string entryNorm = NormalizeKey(_entries[i].customName);
                if (string.IsNullOrEmpty(entryNorm) || _entries[i].blueprint == null) continue;

                int dist = ComputeLevenshteinDistance(norm, entryNorm);
                int maxLen = Mathf.Max(norm.Length, entryNorm.Length);
                float sim = maxLen > 0 ? 1f - (dist / (float)maxLen) : 0f;

                if ((sim >= 0.75f || (dist <= 2 && maxLen >= 4)) && (sim > bestSim || (Mathf.Approximately(sim, bestSim) && dist < bestDist)))
                {
                    bestDist = dist;
                    bestSim = sim;
                    bestEntry = _entries[i];
                }
            }

            if (bestEntry != null)
            {
                matchedName = bestEntry.customName;
                blueprint = bestEntry.blueprint.Clone();
                blueprint.Sanitize();
                return true;
            }

            return false;
        }

        public bool RemoveSpell(string name)
        {
            string key = NormalizeKey(name);
            if (string.IsNullOrEmpty(key)) return false;

            for (int i = 0; i < _entries.Count; i++)
            {
                if (NormalizeKey(_entries[i].customName) == key)
                {
                    string removed = _entries[i].customName;
                    _entries.RemoveAt(i);
                    Save();
                    NotifyUpdated();
                    Debug.Log($"[SpellVoiceDictionary] Magia removida: \"{removed}\" (Restantes={_entries.Count})");
                    return true;
                }
            }

            return false;
        }

        public void Clear()
        {
            if (_entries.Count > 0)
            {
                _entries.Clear();
                Save();
            }
            NotifyUpdated();
        }

        public List<string> GetAllSpellNames()
        {
            List<string> names = new List<string>(_entries.Count);
            for (int i = 0; i < _entries.Count; i++)
            {
                if (!string.IsNullOrWhiteSpace(_entries[i].customName))
                    names.Add(_entries[i].customName);
            }
            return names;
        }

        public IReadOnlyList<SpellDictionaryEntry> GetAllEntries() => _entries;

        /// <summary>
        /// Gera o array JSON de gramática restrita para o VoskRecognizer:
        /// ex: ["bola de fogo", "meteoro", "escudo", "[unk]"].
        /// </summary>
        public string BuildVoskGrammarJson()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append('[');
            HashSet<string> unique = new HashSet<string>();
            // Easter Egg Secreto sempre presente na gramática do Vosk
            string[] builtIns = { "doom", "perdicao" };
            for (int i = 0; i < builtIns.Length; i++)
            {
                if (unique.Add(builtIns[i]))
                    sb.Append('"').Append(builtIns[i]).Append("\", ");
            }
            for (int i = 0; i < _entries.Count; i++)
            {
                string norm = NormalizeKey(_entries[i].customName);
                if (string.IsNullOrEmpty(norm) || !unique.Add(norm)) continue;
                sb.Append('"').Append(norm.Replace("\"", string.Empty)).Append("\", ");
            }
            sb.Append("\"[unk]\"]");
            return sb.ToString();
        }

        public void Load()
        {
            try
            {
                string path = SaveFilePath;
                if (!File.Exists(path)) return;
                string json = File.ReadAllText(path, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(json)) return;

                SpellDictionaryFileData data = JsonUtility.FromJson<SpellDictionaryFileData>(json);
                _entries.Clear();
                if (data != null && data.entries != null)
                {
                    for (int i = 0; i < data.entries.Count; i++)
                    {
                        SpellDictionaryEntry e = data.entries[i];
                        if (e != null && !string.IsNullOrWhiteSpace(e.customName) && e.blueprint != null && !e.blueprint.IsEmpty)
                        {
                            e.blueprint.Sanitize();
                            _entries.Add(e);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SpellVoiceDictionary] Falha ao carregar spell_dictionary.json: {ex.Message}");
            }
        }

        public void Save()
        {
            try
            {
                SpellDictionaryFileData data = new SpellDictionaryFileData { entries = new List<SpellDictionaryEntry>(_entries) };
                string json = JsonUtility.ToJson(data, prettyPrint: true);
                File.WriteAllText(SaveFilePath, json, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SpellVoiceDictionary] Falha ao salvar spell_dictionary.json: {ex.Message}");
            }
        }

        private static void NotifyUpdated()
        {
            OnDictionaryChanged?.Invoke();
            OnDictionaryUpdated?.Invoke();
        }

        public static string CleanDisplayName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            string trimmed = raw.Trim();
            StringBuilder sb = new StringBuilder(trimmed.Length);
            bool lastSpace = false;
            for (int i = 0; i < trimmed.Length; i++)
            {
                char c = trimmed[i];
                if (char.IsLetterOrDigit(c) || c == ' ' || c == '-')
                {
                    if (c == ' ')
                    {
                        if (!lastSpace) sb.Append(' ');
                        lastSpace = true;
                    }
                    else
                    {
                        sb.Append(c);
                        lastSpace = false;
                    }
                }
            }
            string cleaned = sb.ToString().Trim();
            if (cleaned.Length > 28) cleaned = cleaned.Substring(0, 28).Trim();
            return cleaned;
        }

        public static string NormalizeKey(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return string.Empty;
            string cleaned = input.Replace("[unk]", string.Empty).Trim().ToLowerInvariant();
            string formD = cleaned.Normalize(NormalizationForm.FormD);
            StringBuilder sb = new StringBuilder(formD.Length);
            bool lastSpace = false;
            for (int i = 0; i < formD.Length; i++)
            {
                char c = formD[i];
                UnicodeCategory cat = CharUnicodeInfo.GetUnicodeCategory(c);
                if (cat == UnicodeCategory.NonSpacingMark) continue;

                if (char.IsLetterOrDigit(c))
                {
                    sb.Append(c);
                    lastSpace = false;
                }
                else if (char.IsWhiteSpace(c))
                {
                    if (sb.Length > 0 && !lastSpace)
                    {
                        sb.Append(' ');
                        lastSpace = true;
                    }
                }
            }
            return sb.ToString().Trim();
        }

        public static int ComputeLevenshteinDistance(string a, string b)
        {
            if (string.IsNullOrEmpty(a)) return string.IsNullOrEmpty(b) ? 0 : b.Length;
            if (string.IsNullOrEmpty(b)) return a.Length;

            int n = a.Length;
            int m = b.Length;
            int[] prev = new int[m + 1];
            int[] curr = new int[m + 1];

            for (int j = 0; j <= m; j++) prev[j] = j;

            for (int i = 1; i <= n; i++)
            {
                curr[0] = i;
                for (int j = 1; j <= m; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    int del = prev[j] + 1;
                    int ins = curr[j - 1] + 1;
                    int sub = prev[j - 1] + cost;
                    curr[j] = Mathf.Min(Mathf.Min(del, ins), sub);
                }
                int[] tmp = prev;
                prev = curr;
                curr = tmp;
            }
            return prev[m];
        }
    }
}
