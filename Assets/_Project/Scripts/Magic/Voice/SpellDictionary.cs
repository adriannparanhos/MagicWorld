using System;
using System.Collections.Generic;
using System.Globalization;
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

    /// <summary>
    /// Dicionário pessoal de magias 100% EM MEMÓRIA (sem leitura/gravação em disco).
    /// Cada instância local de jogador possui seu próprio livro completamente isolado,
    /// zerado automaticamente ao iniciar, encerrar, reiniciar a partida ou voltar ao MainMenu.
    /// </summary>
    public sealed class SpellDictionary
    {
        private static SpellDictionary _shared;
        public static SpellDictionary Shared => _shared ??= new SpellDictionary();

        public static event Action OnDictionaryChanged;

        private readonly List<SpellDictionaryEntry> _entries = new List<SpellDictionaryEntry>();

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

            OnDictionaryChanged?.Invoke();
            Debug.Log($"[SpellDictionary] Magia {(replaced ? "atualizada" : "salva")} em memória: \"{cleanName}\" (Total={_entries.Count})");
            return true;
        }

        public bool TryGetSpell(string name, out SpellBlueprint blueprint)
        {
            blueprint = null;
            string key = NormalizeKey(name);
            if (string.IsNullOrEmpty(key)) return false;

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
                    OnDictionaryChanged?.Invoke();
                    Debug.Log($"[SpellDictionary] Magia removida: \"{removed}\" (Restantes={_entries.Count})");
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Zera completamente o livro de palavras em memória e recarrega o KeywordRecognizer apenas com o dialeto base.
        /// </summary>
        public void Clear()
        {
            if (_entries.Count > 0)
            {
                _entries.Clear();
                Debug.Log("[SpellDictionary] Livro de palavras zerado para nova partida.");
            }
            OnDictionaryChanged?.Invoke();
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

        // Mantidos como no-op apenas por compatibilidade de assinatura (zero I/O em disco)
        public void Load() { }
        public void Save() { }

        public static string CleanDisplayName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            string trimmed = raw.Trim();
            StringBuilder sb = new StringBuilder(trimmed.Length);
            bool lastSpace = false;
            for (int i = 0; i < trimmed.Length && sb.Length < 40; i++)
            {
                char c = trimmed[i];
                if (char.IsLetterOrDigit(c) || c == '-' || c == '\'')
                {
                    sb.Append(c);
                    lastSpace = false;
                }
                else if (char.IsWhiteSpace(c) && !lastSpace && sb.Length > 0)
                {
                    sb.Append(' ');
                    lastSpace = true;
                }
            }
            return sb.ToString().Trim();
        }

        public static string NormalizeKey(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;
            string formD = text.Normalize(NormalizationForm.FormD);
            StringBuilder sb = new StringBuilder(formD.Length);
            bool lastSpace = false;
            for (int i = 0; i < formD.Length; i++)
            {
                char ch = formD[i];
                if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
                if (char.IsLetterOrDigit(ch))
                {
                    sb.Append(char.ToLowerInvariant(ch));
                    lastSpace = false;
                }
                else if (!lastSpace && sb.Length > 0)
                {
                    sb.Append(' ');
                    lastSpace = true;
                }
            }
            return sb.ToString().Trim();
        }
    }
}
