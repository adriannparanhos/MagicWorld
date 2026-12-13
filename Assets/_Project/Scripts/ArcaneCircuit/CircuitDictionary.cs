using System;
using System.Collections.Generic;
using MagicWorld.ArcaneLanguage;
using MagicWorld.Spells.Cache;

namespace MagicWorld.ArcaneCircuit
{
    [Serializable]
    public sealed class CircuitWordDefinition
    {
        public string word;
        public string meaningPt;
        public CircuitWordCategory category;
        public int enumValue;
        public string[] aliases;

        public CircuitWordDefinition(string word, string meaningPt, CircuitWordCategory category, int enumValue, string[] aliases)
        {
            this.word = word;
            this.meaningPt = meaningPt;
            this.category = category;
            this.enumValue = enumValue;
            this.aliases = aliases ?? Array.Empty<string>();
        }
    }

    public static class CircuitDictionary
    {
        private static readonly List<CircuitWordDefinition> AllWords = new List<CircuitWordDefinition>();
        private static readonly Dictionary<string, CircuitWordDefinition> AliasMap = new Dictionary<string, CircuitWordDefinition>(StringComparer.Ordinal);
        private static readonly Dictionary<string, CircuitWordDefinition> ByWord = new Dictionary<string, CircuitWordDefinition>(StringComparer.OrdinalIgnoreCase);

        public static IReadOnlyList<CircuitWordDefinition> All => AllWords;

        static CircuitDictionary()
        {
            // Matéria (Elements)
            Add("Ignis", "Fogo", CircuitWordCategory.Element, (int)ArcaneElement.Ignis, "igines", "iginis", "ines", "ignes", "fogo");
            Add("Glacies", "Gelo", CircuitWordCategory.Element, (int)ArcaneElement.Glacies, "glacias", "glasses", "glacis", "gelo");
            Add("Petra", "Pedra", CircuitWordCategory.Element, (int)ArcaneElement.Petra, "petro", "pedra", "pietra");
            Add("Fulmen", "Raio", CircuitWordCategory.Element, (int)ArcaneElement.Fulmen, "fume", "filme", "fulme", "raio");
            Add("Lux", "Luz", CircuitWordCategory.Element, (int)ArcaneElement.Lux, "luz", "lucs", "luks");
            Add("Gravis", "Gravidade", CircuitWordCategory.Element, (int)ArcaneElement.Gravis, "gravi", "graves", "gravidade");

            // Vetores Físicos (Vectors)
            Add("Pressio", "Comprimir", CircuitWordCategory.Vector, (int)ArcaneVector.Pressio, "presio", "pressao", "precio", "comprimir");
            Add("Expando", "Expandir", CircuitWordCategory.Vector, (int)ArcaneVector.Expando, "espando", "expandir", "explode");
            Add("Impello", "Impulsionar", CircuitWordCategory.Vector, (int)ArcaneVector.Impello, "impelo", "impelir", "impulso", "empurra");
            Add("Sisto", "Fixar/Solidificar", CircuitWordCategory.Vector, (int)ArcaneVector.Sisto, "cisto", "sistu", "fixar", "parede");
            Add("Gyrum", "Girar/Vórtice", CircuitWordCategory.Vector, (int)ArcaneVector.Gyrum, "girum", "giro", "girar", "vortice");
            Add("Caelum", "Queda Vertical", CircuitWordCategory.Vector, (int)ArcaneVector.Caelum, "celum", "celo", "ceu", "celu");
            Add("Reficio", "Restaurar", CircuitWordCategory.Vector, (int)ArcaneVector.Reficio, "refisio", "refisso", "restaurar", "cura");

            // Intensidade / Duração (Modifiers)
            Add("Parva", "Fraca/Rápida", CircuitWordCategory.Modifier, (int)ArcaneModifier.Parva, "parba", "parvo");
            Add("Magna", "Colossal", CircuitWordCategory.Modifier, (int)ArcaneModifier.Magna, "manha", "magma", "magno");
            Add("Diu", "Persistente 5s", CircuitWordCategory.Modifier, (int)ArcaneModifier.Diu, "dio", "dil", "diuh");

            // Gatilhos de Transição (Triggers)
            Add("Tactus", "Ao tocar", CircuitWordCategory.Trigger, (int)CircuitTrigger.Tactus, "tactos", "tato", "tactu", "tocar");
            Add("Mora", "Após 1.5s", CircuitWordCategory.Trigger, (int)CircuitTrigger.Mora, "morra", "espera", "demora");
        }

        private static void Add(string word, string meaning, CircuitWordCategory cat, int value, params string[] aliases)
        {
            List<string> all = new List<string>(aliases.Length + 1) { word };
            all.AddRange(aliases);

            CircuitWordDefinition def = new CircuitWordDefinition(word, meaning, cat, value, all.ToArray());
            AllWords.Add(def);
            ByWord[word] = def;

            for (int i = 0; i < all.Count; i++)
            {
                string key = SpellPhraseNormalizer.Normalize(all[i]);
                if (!string.IsNullOrEmpty(key) && !AliasMap.ContainsKey(key))
                {
                    AliasMap[key] = def;
                }
            }
        }

        public static bool TryResolve(string normalizedToken, out CircuitWordDefinition def)
        {
            if (string.IsNullOrEmpty(normalizedToken)) { def = null; return false; }
            return AliasMap.TryGetValue(normalizedToken, out def);
        }

        public static List<CircuitWordDefinition> GetByCategory(CircuitWordCategory cat)
        {
            List<CircuitWordDefinition> list = new List<CircuitWordDefinition>();
            for (int i = 0; i < AllWords.Count; i++)
            {
                if (AllWords[i].category == cat) list.Add(AllWords[i]);
            }
            return list;
        }
    }
}
