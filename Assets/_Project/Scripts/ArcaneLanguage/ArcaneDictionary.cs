using System;
using System.Collections.Generic;
using MagicWorld.Spells.Cache;

namespace MagicWorld.ArcaneLanguage
{
    public static class ArcaneDictionary
    {
        private static readonly List<ArcaneWordDefinition> AllWords = new List<ArcaneWordDefinition>();
        private static readonly Dictionary<string, ArcaneWordDefinition> AliasMap = new Dictionary<string, ArcaneWordDefinition>(StringComparer.Ordinal);
        private static readonly Dictionary<string, ArcaneWordDefinition> ByWord = new Dictionary<string, ArcaneWordDefinition>(StringComparer.OrdinalIgnoreCase);

        public static IReadOnlyList<ArcaneWordDefinition> All => AllWords;

        static ArcaneDictionary()
        {
            // --- Element ---
            Add("Ignis", "Fogo", ArcaneWordCategory.Element, (int)ArcaneElement.Ignis, "igines", "iginis", "ines", "ignes", "iguinis", "ignez", "iginez", "fogo");
            Add("Glacies", "Gelo", ArcaneWordCategory.Element, (int)ArcaneElement.Glacies, "glacias", "glasses", "glacis", "glaciis", "glacys", "glaces", "gelo");
            Add("Fulmen", "Raio", ArcaneWordCategory.Element, (int)ArcaneElement.Fulmen, "fume", "filme", "fulme", "fulmem", "fulmin", "fumen", "raio");
            Add("Gravis", "Gravidade", ArcaneWordCategory.Element, (int)ArcaneElement.Gravis, "gravi", "graves", "gravys", "grevis", "gravez", "gravidade");
            Add("Petra", "Pedra", ArcaneWordCategory.Element, (int)ArcaneElement.Petra, "petro", "pedra", "petrah", "pietra", "petera");
            Add("Lux", "Luz", ArcaneWordCategory.Element, (int)ArcaneElement.Lux, "luz", "lucs", "luks", "luxe", "lukes");

            // --- Form ---
            Add("Sphaera", "Esfera", ArcaneWordCategory.Form, (int)ArcaneForm.Sphaera, "esfera", "sfera", "esfira", "sfaera", "esferas", "sfeira");
            Add("Hasta", "Lança", ArcaneWordCategory.Form, (int)ArcaneForm.Hasta, "asta", "haste", "rasta", "asda", "hastah", "lanca");
            Add("Murus", "Parede", ArcaneWordCategory.Form, (int)ArcaneForm.Murus, "muros", "murros", "muru", "mourus", "muro", "parede");
            Add("Carcer", "Prisão", ArcaneWordCategory.Form, (int)ArcaneForm.Carcer, "carcere", "carser", "cancer", "carce", "karcer", "prisao");
            Add("Vortex", "Vórtice", ArcaneWordCategory.Form, (int)ArcaneForm.Vortex, "vortice", "vortexe", "vortec", "vortes", "vortix");
            Add("Pluvia", "Chuva", ArcaneWordCategory.Form, (int)ArcaneForm.Pluvia, "pluvial", "pluvio", "pluvya", "fluvia", "pluvias", "chuva");

            // --- Power ---
            Add("Parva", "Fraca", ArcaneWordCategory.Power, (int)ArcanePower.Parva, "parba", "parvo", "parvah", "parfa");
            Add("Media", "Média", ArcaneWordCategory.Power, (int)ArcanePower.Media, "midia", "medio", "medya", "medea");
            Add("Magna", "Colossal", ArcaneWordCategory.Power, (int)ArcanePower.Magna, "manha", "magma", "magno", "magnah", "manya");

            // --- Direction ---
            Add("Antea", "Para frente", ArcaneWordCategory.Direction, (int)ArcaneDirection.Antea, "anteia", "antes", "ante", "antia");
            Add("Ibi", "No ponto mirado", ArcaneWordCategory.Direction, (int)ArcaneDirection.Ibi, "ibe", "ivi", "hibi", "ibii", "ibih");
            Add("Caelum", "Do céu", ArcaneWordCategory.Direction, (int)ArcaneDirection.Caelum, "celum", "celo", "ceu", "celu", "selum", "caelo", "celun");
            Add("Ego", "Em si mesmo", ArcaneWordCategory.Direction, (int)ArcaneDirection.Ego, "egu", "egos");

            // --- Duration ---
            Add("Brevis", "Instantânea", ArcaneWordCategory.Duration, (int)ArcaneDuration.Brevis, "brevi", "breves", "brevys", "brevez");
            Add("Diu", "Longa", ArcaneWordCategory.Duration, (int)ArcaneDuration.Diu, "dio", "dil", "diuh", "dyu");
            Add("Aeterna", "Muito longa", ArcaneWordCategory.Duration, (int)ArcaneDuration.Aeterna, "eterna", "eterno", "aeternah", "aiterna");

            // --- Physical Verbs ---
            Add("Expando", "Expandir/Explodir", ArcaneWordCategory.Verb, (int)ArcaneVerb.Expando, "espando", "expandir", "expanda", "explodo", "explode");
            Add("Ligo", "Conter/Prender", ArcaneWordCategory.Verb, (int)ArcaneVerb.Ligo, "ligar", "liga", "ligou", "selar", "prender");
            Add("Impello", "Impulsionar", ArcaneWordCategory.Verb, (int)ArcaneVerb.Impello, "impelo", "impelir", "impel", "impulso", "empurra");
            Add("Reficio", "Restaurar", ArcaneWordCategory.Verb, (int)ArcaneVerb.Reficio, "refisio", "refisso", "refizio", "restaurar", "refazer");
            Add("Muta", "Alterar/Trocar", ArcaneWordCategory.Verb, (int)ArcaneVerb.Muta, "mutta", "muda", "mutah", "moota", "trocar", "troca");
        }

        private static void Add(string word, string meaning, ArcaneWordCategory category, int value, params string[] aliases)
        {
            List<string> allAliases = new List<string>(aliases.Length + 1) { word };
            allAliases.AddRange(aliases);

            ArcaneWordDefinition def = new ArcaneWordDefinition(word, meaning, category, value, allAliases.ToArray());
            AllWords.Add(def);
            ByWord[word] = def;

            for (int i = 0; i < allAliases.Count; i++)
            {
                string key = SpellPhraseNormalizer.Normalize(allAliases[i]);
                if (!string.IsNullOrEmpty(key) && !AliasMap.ContainsKey(key))
                {
                    AliasMap[key] = def;
                }
            }
        }

        public static bool TryResolve(string normalizedToken, out ArcaneWordDefinition definition)
        {
            if (string.IsNullOrEmpty(normalizedToken))
            {
                definition = null;
                return false;
            }
            return AliasMap.TryGetValue(normalizedToken, out definition);
        }

        public static ArcaneWordDefinition Find(string arcaneWord)
        {
            return !string.IsNullOrEmpty(arcaneWord) && ByWord.TryGetValue(arcaneWord, out ArcaneWordDefinition def) ? def : null;
        }

        public static List<ArcaneWordDefinition> GetByCategory(ArcaneWordCategory category)
        {
            List<ArcaneWordDefinition> result = new List<ArcaneWordDefinition>();
            for (int i = 0; i < AllWords.Count; i++)
            {
                if (AllWords[i].category == category) result.Add(AllWords[i]);
            }
            return result;
        }
    }
}
