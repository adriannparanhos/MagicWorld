using System;
using System.Collections.Generic;
using MagicWorld.Spells.Cache;
using UnityEngine;

namespace MagicWorld.ArcaneLanguage
{
    /// <summary>
    /// Parser 100% livre (0ms): coleta TODAS as palavras arcanas em listas sem descartar combinações extras,
    /// resolve Fusões Elementais e valida Leis Físicas / Paradoxos.
    /// </summary>
    public static class ArcaneGrammarParser
    {
        public static ArcaneSpellSentence Parse(string rawPhrase)
        {
            ArcaneSpellSentence s = CreateEmpty(rawPhrase);

            string normalized = SpellPhraseNormalizer.Normalize(rawPhrase);
            if (!string.IsNullOrEmpty(normalized))
            {
                string[] tokens = normalized.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < tokens.Length; i++)
                {
                    if (!ArcaneDictionary.TryResolve(tokens[i], out ArcaneWordDefinition def))
                    {
                        if (i + 1 < tokens.Length && ArcaneDictionary.TryResolve(tokens[i] + tokens[i + 1], out def))
                        {
                            i++;
                        }
                        else
                        {
                            continue;
                        }
                    }

                    AddWord(ref s, def);
                }
            }

            return Evaluate(s);
        }

        public static ArcaneSpellSentence CreateEmpty(string rawPhrase = "")
        {
            return new ArcaneSpellSentence
            {
                rawPhrase = rawPhrase != null ? rawPhrase.Trim() : string.Empty,
                recognizedWords = new List<string>(),
                elements = new List<ArcaneElement>(),
                forms = new List<ArcaneForm>(),
                powers = new List<ArcanePower>(),
                directions = new List<ArcaneDirection>(),
                durations = new List<ArcaneDuration>(),
                verbs = new List<ArcaneVerb>()
            };
        }

        private static void AddWord(ref ArcaneSpellSentence s, ArcaneWordDefinition def)
        {
            switch (def.category)
            {
                case ArcaneWordCategory.Element:
                    s.elements.Add((ArcaneElement)def.enumValue);
                    break;
                case ArcaneWordCategory.Form:
                    s.forms.Add((ArcaneForm)def.enumValue);
                    break;
                case ArcaneWordCategory.Power:
                    s.powers.Add((ArcanePower)def.enumValue);
                    break;
                case ArcaneWordCategory.Direction:
                    s.directions.Add((ArcaneDirection)def.enumValue);
                    break;
                case ArcaneWordCategory.Duration:
                    s.durations.Add((ArcaneDuration)def.enumValue);
                    break;
                case ArcaneWordCategory.Verb:
                    s.verbs.Add((ArcaneVerb)def.enumValue);
                    break;
            }

            s.recognizedWords.Add(def.arcaneWord);
        }

        public static ArcaneSpellSentence Evaluate(ArcaneSpellSentence s)
        {
            EnsureLists(ref s);

            s.incantation = s.recognizedWords.Count > 0
                ? string.Join(" ", s.recognizedWords)
                : BuildCanonicalIncantation(s);

            s.reaction = ElementalReactionResolver.Resolve(s.elements);
            s.lawReport = ArcaneLawValidator.Evaluate(s);
            ComputeStats(ref s);
            s.displayName = BuildDisplayName(s);
            return s;
        }

        private static void EnsureLists(ref ArcaneSpellSentence s)
        {
            if (s.recognizedWords == null) s.recognizedWords = new List<string>();
            if (s.elements == null) s.elements = new List<ArcaneElement>();
            if (s.forms == null) s.forms = new List<ArcaneForm>();
            if (s.powers == null) s.powers = new List<ArcanePower>();
            if (s.directions == null) s.directions = new List<ArcaneDirection>();
            if (s.durations == null) s.durations = new List<ArcaneDuration>();
            if (s.verbs == null) s.verbs = new List<ArcaneVerb>();
        }

        private static void ComputeStats(ref ArcaneSpellSentence s)
        {
            float dmg = 10f;
            float mana = 8f;
            float cd = 0.8f;
            float radius = 2.4f;
            float speed = 26f;
            float scale = 1f;
            float dur = 3.5f;

            // Forms (combináveis)
            for (int i = 0; i < s.forms.Count; i++)
            {
                switch (s.forms[i])
                {
                    case ArcaneForm.Sphaera: dmg += 10f; mana += 8f; cd += 0.5f; break;
                    case ArcaneForm.Hasta: dmg += 14f; mana += 10f; cd += 0.6f; speed = Mathf.Max(speed, 40f); break;
                    case ArcaneForm.Murus: mana += 12f; cd += 1.5f; radius += 0.8f; break;
                    case ArcaneForm.Carcer: mana += 16f; cd += 2.2f; radius += 0.5f; break;
                    case ArcaneForm.Vortex: dmg += 6f; mana += 18f; cd += 2.6f; radius += 3.5f; break;
                    case ArcaneForm.Pluvia: dmg += 8f; mana += 20f; cd += 3.0f; radius += 2.0f; break;
                }
            }

            // Elements + Fusion modifiers
            if (s.elements.Count == 0)
            {
                dmg *= 0.45f; // Cinética pura
            }
            else
            {
                mana += s.elements.Count * 6f;
                switch (s.reaction.kind)
                {
                    case ElementalReactionKind.Magma: dmg *= 1.35f; speed *= 0.75f; mana += 8f; break;
                    case ElementalReactionKind.Vapor: radius += 2.5f; mana += 6f; break;
                    case ElementalReactionKind.Cristal: dur += 1.5f; dmg *= 1.1f; mana += 6f; break;
                    case ElementalReactionKind.Supercondutor: speed *= 1.35f; dmg *= 1.2f; mana += 8f; break;
                    case ElementalReactionKind.Estrela: dmg *= 1.3f; radius += 2f; mana += 10f; break;
                    case ElementalReactionKind.Lente: radius += 2f; mana += 6f; break;
                    case ElementalReactionKind.Magnetismo: radius += 1.5f; mana += 8f; break;
                    case ElementalReactionKind.Plasma: speed *= 1.6f; dmg *= 1.45f; mana += 14f; break;
                    case ElementalReactionKind.CaosPrimordial:
                        dmg *= 1.65f;
                        radius += 2.5f;
                        mana *= Mathf.Pow(1.45f, Mathf.Min(4, s.elements.Count - 1)); // Custo exponencial
                        cd += 3.0f;
                        break;
                    default:
                        if (s.HasElementType(ArcaneElement.Ignis)) dmg *= 1.25f;
                        if (s.HasElementType(ArcaneElement.Fulmen)) speed *= 1.35f;
                        if (s.HasElementType(ArcaneElement.Petra)) { dmg *= 1.15f; speed *= 0.85f; }
                        if (s.HasElementType(ArcaneElement.Gravis)) radius += 1.4f;
                        break;
                }
            }

            // Powers (múltiplos acumulam!)
            for (int i = 0; i < s.powers.Count; i++)
            {
                switch (s.powers[i])
                {
                    case ArcanePower.Parva: dmg *= 0.75f; mana *= 0.8f; scale *= 0.8f; break;
                    case ArcanePower.Media: dmg *= 1.05f; mana += 3f; break;
                    case ArcanePower.Magna: dmg *= 1.35f; mana *= 1.45f; cd += 1.4f; radius *= 1.25f; scale *= 1.55f; break;
                }
            }

            // Directions (múltiplas direções custam mana extra)
            if (s.directions.Count > 1)
            {
                mana += (s.directions.Count - 1) * 10f;
                cd += (s.directions.Count - 1) * 0.8f;
            }

            // Durations
            if (s.durations.Count > 0)
            {
                dur = 0f;
                for (int i = 0; i < s.durations.Count; i++)
                {
                    switch (s.durations[i])
                    {
                        case ArcaneDuration.Brevis: dur += 1.5f; break;
                        case ArcaneDuration.Diu: dur += 5f; mana += 5f; break;
                        case ArcaneDuration.Aeterna: dur += 9f; mana += 10f; cd += 1.5f; break;
                    }
                }
            }

            // Physical Verbs
            for (int i = 0; i < s.verbs.Count; i++)
            {
                switch (s.verbs[i])
                {
                    case ArcaneVerb.Expando: mana += 8f; radius += 1.4f; break;
                    case ArcaneVerb.Ligo: mana += 6f; break;
                    case ArcaneVerb.Impello: mana += 6f; break;
                    case ArcaneVerb.Reficio: mana += 8f; break;
                    case ArcaneVerb.Muta: mana += 10f; cd += 1.2f; break;
                }
            }

            s.manaCost = Mathf.Clamp(mana, 6f, 95f);
            s.cooldown = Mathf.Clamp(cd, 0.5f, 14f);
            s.damage = Mathf.Clamp(dmg, 4f, 65f);
            s.radius = Mathf.Clamp(radius, 1.2f, 11f);
            s.speed = Mathf.Clamp(speed, 10f, 60f);
            s.durationSeconds = Mathf.Clamp(dur, 1.5f, 11f);
            s.scale = Mathf.Clamp(scale, 0.5f, 2.8f);
        }

        private static string BuildCanonicalIncantation(ArcaneSpellSentence s)
        {
            List<string> w = new List<string>();
            foreach (ArcaneElement e in s.elements) w.Add(e.ToString());
            foreach (ArcaneForm f in s.forms) w.Add(f.ToString());
            foreach (ArcanePower p in s.powers) w.Add(p.ToString());
            foreach (ArcaneDirection d in s.directions) w.Add(d.ToString());
            foreach (ArcaneDuration t in s.durations) w.Add(t.ToString());
            foreach (ArcaneVerb v in s.verbs) w.Add(v.ToString());
            return string.Join(" ", w);
        }

        private static string BuildDisplayName(ArcaneSpellSentence s)
        {
            if (s.IsEmpty) return "Silêncio Arcano";

            string formPart = s.HasForm
                ? ArcaneDictionary.Find(s.PrimaryForm.ToString())?.meaningPt ?? s.PrimaryForm.ToString()
                : "Descarga";
            if (s.forms.Count > 1) formPart += " Composta";

            string elemPart = s.reaction.isFusion
                ? s.reaction.reactionName
                : (s.HasElement ? ArcaneDictionary.Find(s.PrimaryElement.ToString())?.meaningPt : "Cinética");

            return $"{formPart} de {elemPart}";
        }
    }
}
