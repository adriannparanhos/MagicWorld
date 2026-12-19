using System.Collections.Generic;
using MagicWorld.Magic.Curated.Application;
using MagicWorld.Magic.Curated.Domain;
using UnityEngine;

namespace MagicWorld.Magic.Curated.Infrastructure
{
    /// <summary>
    /// Catálogo central de Magias Curadas (63 combinações × 3 = 189 magias) e Receitas de Clash.
    /// </summary>
    [CreateAssetMenu(fileName = "CuratedSpellCatalog", menuName = "MagicWorld/Curated Magic/Spell Catalog")]
    public sealed class SpellCatalog : ScriptableObject, ISpellClashRecipeProvider
    {
        public const int MaxSpellsPerCombination = 3;

        [Header("Catálogo Completo (até 189 magias: 63 combinações × 3)")]
        public List<SpellData> spells = new List<SpellData>();

        [Header("Receitas de Clash Icônico (Camada 1)")]
        public List<SpellClashRecipe> clashRecipes = new List<SpellClashRecipe>();

        private Dictionary<ElementCombinationKey, List<SpellData>> _byCombination;
        private Dictionary<string, SpellData> _byId;
        private bool _indexed;

        public int CombinationCount
        {
            get
            {
                EnsureIndexed();
                return _byCombination.Count;
            }
        }

        public void RebuildIndex()
        {
            _byCombination = new Dictionary<ElementCombinationKey, List<SpellData>>(64);
            _byId = new Dictionary<string, SpellData>(System.StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < spells.Count; i++)
            {
                SpellData s = spells[i];
                if (s == null) continue;

                if (!string.IsNullOrWhiteSpace(s.spellId))
                    _byId[s.spellId.Trim()] = s;

                ElementCombinationKey key = s.GetCombinationKey();
                if (!key.IsValid) continue;

                if (!_byCombination.TryGetValue(key, out List<SpellData> list))
                {
                    list = new List<SpellData>(MaxSpellsPerCombination);
                    _byCombination[key] = list;
                }

                if (list.Count < MaxSpellsPerCombination && !list.Contains(s))
                    list.Add(s);
            }

            _indexed = true;
        }

        private void EnsureIndexed()
        {
            if (!_indexed || _byCombination == null || _byId == null)
                RebuildIndex();
        }

        public IReadOnlyList<SpellData> GetSpellsForCombination(ElementCombinationKey key)
        {
            EnsureIndexed();
            if (key.IsValid && _byCombination.TryGetValue(key, out List<SpellData> list))
                return list;
            return System.Array.Empty<SpellData>();
        }

        public SpellData FindById(string spellId)
        {
            if (string.IsNullOrWhiteSpace(spellId)) return null;
            EnsureIndexed();
            return _byId.TryGetValue(spellId.Trim(), out SpellData data) ? data : null;
        }

        public SpellData FindByVoiceAlias(string spokenPhrase)
        {
            if (string.IsNullOrWhiteSpace(spokenPhrase)) return null;
            for (int i = 0; i < spells.Count; i++)
            {
                if (spells[i] != null && spells[i].MatchesVoiceAlias(spokenPhrase))
                    return spells[i];
            }
            return null;
        }

        public bool TryGetClashRecipe(string spellIdA, string spellIdB, out ClashRecipeInfo recipe)
        {
            for (int i = 0; i < clashRecipes.Count; i++)
            {
                SpellClashRecipe r = clashRecipes[i];
                if (r != null && r.Matches(spellIdA, spellIdB))
                {
                    recipe = r.ToInfo();
                    return true;
                }
            }
            recipe = default;
            return false;
        }
    }
}
