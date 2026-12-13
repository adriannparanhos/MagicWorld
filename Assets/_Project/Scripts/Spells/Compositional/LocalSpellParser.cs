using System.Collections.Generic;
using MagicWorld.Spells.Cache;

namespace MagicWorld.Spells.Compositional
{
    /// <summary>
    /// Zero-latency (0ms) Portuguese semantic parser that transforms any spoken or typed phrase
    /// into a balanced CompositionalSpellRecipe.
    /// </summary>
    public static class LocalSpellParser
    {
        private const int MaxModifiers = 3;

        public static CompositionalSpellRecipe Parse(string rawPhrase)
        {
            string normalized = SpellPhraseNormalizer.Normalize(rawPhrase);
            if (string.IsNullOrEmpty(normalized))
            {
                return null;
            }

            CompositionalSpellRecipe recipe = new CompositionalSpellRecipe
            {
                rawPhrase = rawPhrase.Trim(),
                normalizedPhrase = normalized
            };

            bool hasExplicitAnchor = DetectAnchor(normalized, out SpellAnchor anchor, out bool isTeleport);
            bool hasExplicitElement = DetectElement(normalized, out SpellElement element);
            List<CompositionalModifier> mods = DetectModifiers(normalized);

            // Smart inference rules
            if (normalized.Contains("buraco negro"))
            {
                anchor = SpellAnchor.Vortex;
                element = SpellElement.Gravity;
                AddUniqueModifier(mods, CompositionalModifier.Pull);
                AddUniqueModifier(mods, CompositionalModifier.Explosive);
                hasExplicitAnchor = true;
                hasExplicitElement = true;
            }
            else if (normalized.Contains("prisao de pedra") || normalized.Contains("jaula de pedra"))
            {
                anchor = SpellAnchor.Cage;
                element = SpellElement.Stone;
                hasExplicitAnchor = true;
                hasExplicitElement = true;
            }
            else if (normalized.Contains("chuva de meteoros") || normalized.Contains("meteoro"))
            {
                anchor = SpellAnchor.MeteorShower;
                if (!hasExplicitElement) element = SpellElement.Fire;
                AddUniqueModifier(mods, CompositionalModifier.Explosive);
                hasExplicitAnchor = true;
            }

            if (!hasExplicitAnchor)
            {
                // If user only said "trocar" or "cura", infer SelfBuff; otherwise default to Orb
                if (mods.Contains(CompositionalModifier.Swap) || isTeleport)
                {
                    anchor = SpellAnchor.SelfBuff;
                }
                else
                {
                    anchor = SpellAnchor.Orb;
                }
            }

            if (!hasExplicitElement)
            {
                if (anchor == SpellAnchor.SelfBuff && !isTeleport) element = SpellElement.Light;
                else if (anchor == SpellAnchor.Vortex) element = SpellElement.Gravity;
                else if (anchor == SpellAnchor.Cage || anchor == SpellAnchor.Wall) element = SpellElement.Stone;
                else if (anchor == SpellAnchor.Beam) element = SpellElement.Lightning;
                else element = SpellElement.Arcane;
            }

            recipe.anchor = anchor;
            recipe.element = element;
            recipe.modifiers = mods;
            recipe.isTeleport = isTeleport;
            recipe.displayName = BuildDynamicName(recipe);

            CompositionalPowerCalculator.ApplyStats(recipe);
            return recipe;
        }

        private static bool DetectAnchor(string text, out SpellAnchor anchor, out bool isTeleport)
        {
            isTeleport = ContainsAny(text, "teleporte", "teleportar", "blink", "piscar");
            if (isTeleport || ContainsAny(text, "cura", "curar", "regenerar", "regeneracao", "vida"))
            {
                anchor = SpellAnchor.SelfBuff;
                return true;
            }

            if (ContainsAny(text, "buraco negro", "vortice", "tornado", "redemoinho", "singularidade"))
            {
                anchor = SpellAnchor.Vortex;
                return true;
            }

            if (ContainsAny(text, "meteoro", "chuva", "queda", "ceu"))
            {
                anchor = SpellAnchor.MeteorShower;
                return true;
            }

            if (ContainsAny(text, "prisao", "jaula", "cela", "cercar", "prender"))
            {
                anchor = SpellAnchor.Cage;
                return true;
            }

            if (ContainsAny(text, "parede", "muro", "muralha", "barreira", "escudo"))
            {
                anchor = SpellAnchor.Wall;
                return true;
            }

            if (ContainsAny(text, "pilar", "torre", "estaca", "lanca", "espinho"))
            {
                anchor = SpellAnchor.Pillar;
                return true;
            }

            if (ContainsAny(text, "onda", "pulso", "area", "nova") ||
                (ContainsAny(text, "explosao") && !ContainsAny(text, "bola", "esfera", "tiro", "projetil", "raio")))
            {
                anchor = SpellAnchor.Nova;
                return true;
            }

            if (ContainsAny(text, "raio", "feixe", "laser", "relampago"))
            {
                anchor = SpellAnchor.Beam;
                return true;
            }

            if (ContainsAny(text, "bola", "esfera", "projetil", "tiro", "orbe"))
            {
                anchor = SpellAnchor.Orb;
                return true;
            }

            anchor = SpellAnchor.Orb;
            return false;
        }

        private static bool DetectElement(string text, out SpellElement element)
        {
            if (ContainsAny(text, "fogo", "chama", "lava", "igneo", "ignea", "inferno", "flamejante"))
            {
                element = SpellElement.Fire;
                return true;
            }

            if (ContainsAny(text, "gelo", "gelado", "gelada", "neve", "congelar", "glacial"))
            {
                element = SpellElement.Ice;
                return true;
            }

            if (ContainsAny(text, "trovao", "eletrico", "eletrica", "relampago", "choque", "raio"))
            {
                element = SpellElement.Lightning;
                return true;
            }

            if (ContainsAny(text, "gravidade", "buraco negro", "vazio", "sombrio", "sombria", "abismo", "trevas"))
            {
                element = SpellElement.Gravity;
                return true;
            }

            if (ContainsAny(text, "pedra", "rocha", "terra", "rochoso", "terremoto"))
            {
                element = SpellElement.Stone;
                return true;
            }

            if (ContainsAny(text, "luz", "cura", "curar", "sagrado", "sagrada", "solar", "divino"))
            {
                element = SpellElement.Light;
                return true;
            }

            if (ContainsAny(text, "arcano", "arcana", "magia", "mistico"))
            {
                element = SpellElement.Arcane;
                return true;
            }

            element = SpellElement.Arcane;
            return false;
        }

        private static List<CompositionalModifier> DetectModifiers(string text)
        {
            List<CompositionalModifier> mods = new List<CompositionalModifier>(MaxModifiers);

            if (ContainsAny(text, "gigante", "grande", "enorme", "colossal", "colosal"))
                AddUniqueModifier(mods, CompositionalModifier.Giant);

            if (ContainsAny(text, "triplo", "tripla", "tres", "multiplo", "multipla", "varios", "varias"))
                AddUniqueModifier(mods, CompositionalModifier.Triple);

            if (ContainsAny(text, "teleguiado", "teleguiada", "perseguidor", "perseguidora", "busca", "segue", "persegue"))
                AddUniqueModifier(mods, CompositionalModifier.Homing);

            if (ContainsAny(text, "ricochete", "quica", "quicando", "rebate", "rebatendo"))
                AddUniqueModifier(mods, CompositionalModifier.Bouncing);

            if (ContainsAny(text, "crescente", "cresce", "crescendo"))
                AddUniqueModifier(mods, CompositionalModifier.Growing);

            if (ContainsAny(text, "explosivo", "explosiva", "explosao", "explode", "explodindo"))
                AddUniqueModifier(mods, CompositionalModifier.Explosive);

            if (ContainsAny(text, "puxa", "puxao", "atrai", "suga", "sugando"))
                AddUniqueModifier(mods, CompositionalModifier.Pull);

            if (ContainsAny(text, "empurra", "empurrao", "joga", "arremessa", "repulsa"))
                AddUniqueModifier(mods, CompositionalModifier.Push);

            if (ContainsAny(text, "trocar", "troca"))
                AddUniqueModifier(mods, CompositionalModifier.Swap);

            return mods;
        }

        private static void AddUniqueModifier(List<CompositionalModifier> mods, CompositionalModifier mod)
        {
            if (mods.Count < MaxModifiers && !mods.Contains(mod))
            {
                mods.Add(mod);
            }
        }

        private static string BuildDynamicName(CompositionalSpellRecipe recipe)
        {
            if (recipe.anchor == SpellAnchor.SelfBuff)
            {
                if (recipe.HasModifier(CompositionalModifier.Swap)) return "Troca Espacial";
                if (recipe.isTeleport) return "Teleporte Arcano";
                return recipe.element == SpellElement.Light ? "Cura Sagrada" : "Restauração Arcana";
            }

            string anchorPt = recipe.anchor switch
            {
                SpellAnchor.Orb => "Orbe",
                SpellAnchor.Beam => "Raio",
                SpellAnchor.Wall => "Parede",
                SpellAnchor.Cage => "Prisão",
                SpellAnchor.MeteorShower => "Chuva de Meteoros",
                SpellAnchor.Vortex => "Vórtice",
                SpellAnchor.Pillar => "Pilar",
                SpellAnchor.Nova => "Explosão",
                _ => "Magia"
            };

            string elementPt = recipe.element switch
            {
                SpellElement.Fire => "de Fogo",
                SpellElement.Ice => "de Gelo",
                SpellElement.Lightning => "Elétrico",
                SpellElement.Gravity => "de Gravidade",
                SpellElement.Stone => "de Pedra",
                SpellElement.Light => "de Luz",
                _ => "Arcano"
            };

            string name = $"{anchorPt} {elementPt}";

            if (recipe.modifiers != null && recipe.modifiers.Count > 0)
            {
                List<string> modNames = new List<string>();
                for (int i = 0; i < recipe.modifiers.Count; i++)
                {
                    modNames.Add(recipe.modifiers[i] switch
                    {
                        CompositionalModifier.Giant => "Gigante",
                        CompositionalModifier.Triple => "Triplo",
                        CompositionalModifier.Homing => "Teleguiado",
                        CompositionalModifier.Bouncing => "Ricochete",
                        CompositionalModifier.Growing => "Crescente",
                        CompositionalModifier.Explosive => "Explosivo",
                        CompositionalModifier.Pull => "Atractor",
                        CompositionalModifier.Push => "Repulsor",
                        CompositionalModifier.Swap => "Transpositor",
                        _ => string.Empty
                    });
                }

                name += " " + string.Join(" ", modNames);
            }

            return name;
        }

        private static bool ContainsAny(string text, params string[] terms)
        {
            for (int i = 0; i < terms.Length; i++)
            {
                if (text.Contains(terms[i])) return true;
            }
            return false;
        }
    }
}
