using System;
using System.Collections.Generic;
using UnityEngine;

namespace MagicWorld.ArcaneLanguage
{
    /// <summary>
    /// Resolve reações físicas entre 1, 2 ou 3+ elementos e persiste Fusões Descobertas em PlayerPrefs.
    /// </summary>
    public static class ElementalReactionResolver
    {
        private const string PrefsKey = "MagicWorld_DiscoveredFusions_v1";
        private static HashSet<ElementalReactionKind> _discovered;

        public static ElementalReactionResult Resolve(List<ArcaneElement> elements)
        {
            if (elements == null || elements.Count == 0)
            {
                return new ElementalReactionResult
                {
                    kind = ElementalReactionKind.None,
                    reactionName = "Cinética Pura",
                    reactionDescription = "Força física sem elemento."
                };
            }

            HashSet<ArcaneElement> unique = new HashSet<ArcaneElement>();
            for (int i = 0; i < elements.Count; i++)
            {
                if (elements[i] != ArcaneElement.None) unique.Add(elements[i]);
            }

            if (unique.Count == 0)
            {
                return new ElementalReactionResult { kind = ElementalReactionKind.None, reactionName = "Cinética Pura" };
            }

            if (unique.Count == 1)
            {
                ArcaneElement single = elements[0];
                string pt = ArcaneDictionary.Find(single.ToString())?.meaningPt ?? single.ToString();
                return new ElementalReactionResult
                {
                    kind = ElementalReactionKind.Pure,
                    reactionName = $"Elemento Puro: {pt}",
                    reactionDescription = $"Natureza pura de {single}."
                };
            }

            if (unique.Count >= 3)
            {
                return new ElementalReactionResult
                {
                    kind = ElementalReactionKind.CaosPrimordial,
                    reactionName = "CAOS PRIMORDIAL",
                    reactionDescription = "3+ elementos colidem: poder extremo, custo exponencial e recuo caótico!",
                    isFusion = true,
                    isPrimordialChaos = true
                };
            }

            // Exatamente 2 elementos únicos: matriz de fusões físicas
            if (HasPair(unique, ArcaneElement.Ignis, ArcaneElement.Petra))
                return Fusion(ElementalReactionKind.Magma, "MAGMA", "Pesado com alto dano contínuo e poça incandescente.");
            if (HasPair(unique, ArcaneElement.Ignis, ArcaneElement.Glacies))
                return Fusion(ElementalReactionKind.Vapor, "VAPOR", "Nuvem escaldante gigante que obscurece a visão.");
            if (HasPair(unique, ArcaneElement.Petra, ArcaneElement.Glacies))
                return Fusion(ElementalReactionKind.Cristal, "CRISTAL", "Estruturas reforçadas que refletem e empurram.");
            if (HasPair(unique, ArcaneElement.Fulmen, ArcaneElement.Glacies))
                return Fusion(ElementalReactionKind.Supercondutor, "SUPERCONDUTOR", "Descarga em cadeia entre inimigos + lentidão.");
            if (HasPair(unique, ArcaneElement.Gravis, ArcaneElement.Ignis))
                return Fusion(ElementalReactionKind.Estrela, "ESTRELA", "Puxa inimigos continuamente enquanto incinera.");
            if (HasPair(unique, ArcaneElement.Gravis, ArcaneElement.Lux))
                return Fusion(ElementalReactionKind.Lente, "LENTE", "Distorção luminosa que cega/ofusca ao redor.");
            if (HasPair(unique, ArcaneElement.Fulmen, ArcaneElement.Petra))
                return Fusion(ElementalReactionKind.Magnetismo, "MAGNETISMO", "Atrai/desvia alvos com pulso magnético.");
            if (HasPair(unique, ArcaneElement.Lux, ArcaneElement.Ignis))
                return Fusion(ElementalReactionKind.Plasma, "PLASMA", "Velocidade extrema, alto dano e alto custo.");

            return new ElementalReactionResult
            {
                kind = ElementalReactionKind.Pure,
                reactionName = "Duplo Elemento",
                reactionDescription = "Dois elementos atuando em conjunto.",
                isFusion = false
            };
        }

        public static bool IsDiscovered(ElementalReactionKind kind)
        {
            if (kind == ElementalReactionKind.None || kind == ElementalReactionKind.Pure) return true;
            EnsureLoaded();
            return _discovered.Contains(kind);
        }

        public static bool MarkDiscovered(ElementalReactionKind kind)
        {
            if (kind == ElementalReactionKind.None || kind == ElementalReactionKind.Pure) return false;
            EnsureLoaded();
            if (!_discovered.Add(kind)) return false;

            List<string> names = new List<string>(_discovered.Count);
            foreach (ElementalReactionKind k in _discovered) names.Add(k.ToString());
            PlayerPrefs.SetString(PrefsKey, string.Join(",", names));
            PlayerPrefs.Save();
            return true;
        }

        public static int DiscoveredCount
        {
            get
            {
                EnsureLoaded();
                return _discovered.Count;
            }
        }

        public static string FormatGrimoireReaction(ElementalReactionResult r)
        {
            if (r.kind == ElementalReactionKind.None || r.kind == ElementalReactionKind.Pure)
            {
                return r.reactionName;
            }

            if (!IsDiscovered(r.kind))
            {
                return "Fusão: ??? (Conjure para descobrir)";
            }

            return r.isPrimordialChaos
                ? $"CAOS PRIMORDIAL — {r.reactionDescription}"
                : $"Fusão: {r.reactionName} — {r.reactionDescription}";
        }

        private static void EnsureLoaded()
        {
            if (_discovered != null) return;
            _discovered = new HashSet<ElementalReactionKind>();

            string saved = PlayerPrefs.GetString(PrefsKey, string.Empty);
            if (string.IsNullOrEmpty(saved)) return;

            string[] parts = saved.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                if (Enum.TryParse(parts[i], out ElementalReactionKind parsed))
                {
                    _discovered.Add(parsed);
                }
            }
        }

        private static bool HasPair(HashSet<ArcaneElement> set, ArcaneElement a, ArcaneElement b)
        {
            return set.Contains(a) && set.Contains(b);
        }

        private static ElementalReactionResult Fusion(ElementalReactionKind kind, string name, string desc)
        {
            return new ElementalReactionResult
            {
                kind = kind,
                reactionName = name,
                reactionDescription = desc,
                isFusion = true
            };
        }
    }
}
