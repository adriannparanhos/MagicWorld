using System;
using MagicWorld.ArcaneLanguage;
using MagicWorld.Spells.Cache;
using UnityEngine;

namespace MagicWorld.ArcaneCircuit
{
    /// <summary>
    /// Lê a frase sequencialmente (0ms): tudo antes de Tactus/Mora entra na primaryStage;
    /// tudo após o gatilho entra na secondaryStage.
    /// </summary>
    public static class CircuitGrammarParser
    {
        public static ArcaneCircuitBlueprint Parse(string rawPhrase)
        {
            ArcaneCircuitBlueprint bp = new ArcaneCircuitBlueprint
            {
                rawPhrase = rawPhrase != null ? rawPhrase.Trim() : string.Empty,
                primaryStage = new CircuitStage(),
                secondaryStage = new CircuitStage(),
                trigger = CircuitTrigger.None
            };

            string normalized = SpellPhraseNormalizer.Normalize(rawPhrase);
            if (!string.IsNullOrEmpty(normalized))
            {
                string[] tokens = normalized.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                bool inSecondary = false;

                for (int i = 0; i < tokens.Length; i++)
                {
                    if (!CircuitDictionary.TryResolve(tokens[i], out CircuitWordDefinition def))
                    {
                        if (i + 1 < tokens.Length && CircuitDictionary.TryResolve(tokens[i] + tokens[i + 1], out def))
                        {
                            i++;
                        }
                        else
                        {
                            continue;
                        }
                    }

                    if (def.category == CircuitWordCategory.Trigger)
                    {
                        if (!inSecondary)
                        {
                            bp.trigger = (CircuitTrigger)def.enumValue;
                            inSecondary = true;
                        }
                        continue;
                    }

                    CircuitStage target = inSecondary ? bp.secondaryStage : bp.primaryStage;
                    AddWordToStage(target, def);
                }
            }

            return Evaluate(bp);
        }

        public static ArcaneCircuitBlueprint Evaluate(ArcaneCircuitBlueprint bp)
        {
            if (bp == null) bp = new ArcaneCircuitBlueprint();
            if (bp.primaryStage == null) bp.primaryStage = new CircuitStage();
            if (bp.secondaryStage == null) bp.secondaryStage = new CircuitStage();

            bp.primaryStage.reaction = ElementalReactionResolver.Resolve(bp.primaryStage.elements);
            bp.secondaryStage.reaction = ElementalReactionResolver.Resolve(bp.secondaryStage.elements);

            bp.validation = CircuitPhysicsValidator.Validate(bp);
            ComputeStats(bp);

            string p1 = bp.primaryStage.FormatWords();
            string p2 = bp.secondaryStage.FormatWords();
            bp.incantation = bp.trigger != CircuitTrigger.None
                ? (string.IsNullOrEmpty(p2) ? $"{p1} {bp.trigger}" : $"{p1} {bp.trigger} {p2}").Trim()
                : p1;

            bp.displayName = BuildDisplayName(bp);
            return bp;
        }

        private static void AddWordToStage(CircuitStage stage, CircuitWordDefinition def)
        {
            switch (def.category)
            {
                case CircuitWordCategory.Element:
                    ArcaneElement el = (ArcaneElement)def.enumValue;
                    if (!stage.elements.Contains(el)) stage.elements.Add(el);
                    break;
                case CircuitWordCategory.Vector:
                    ArcaneVector vec = (ArcaneVector)def.enumValue;
                    if (!stage.vectors.Contains(vec)) stage.vectors.Add(vec);
                    break;
                case CircuitWordCategory.Modifier:
                    ArcaneModifier mod = (ArcaneModifier)def.enumValue;
                    if (!stage.modifiers.Contains(mod)) stage.modifiers.Add(mod);
                    break;
            }
        }

        private static void ComputeStats(ArcaneCircuitBlueprint bp)
        {
            float mana = 10f;
            float cd = 0.9f;
            float dmg = 16f;
            float radius = 3.2f;
            float speed = 28f;
            float duration = 3.2f;
            float scale = 0.6f;

            ApplyStageStats(bp.primaryStage, ref mana, ref cd, ref dmg, ref radius, ref speed, ref duration, ref scale);

            if (bp.HasSecondaryStage)
            {
                mana += 10f;
                cd += 0.8f;
                ApplyStageStats(bp.secondaryStage, ref mana, ref cd, ref dmg, ref radius, ref speed, ref duration, ref scale);
            }

            bp.manaCost = Mathf.Clamp(mana, 8f, 95f);
            bp.cooldown = Mathf.Clamp(cd, 0.5f, 14f);
            bp.damage = Mathf.Clamp(dmg, 6f, 65f);
            bp.radius = Mathf.Clamp(radius, 1.5f, 10f);
            bp.speed = Mathf.Clamp(speed, 12f, 58f);
            bp.durationSeconds = Mathf.Clamp(duration, 1.5f, 9f);
            bp.coreScale = Mathf.Clamp(scale, 0.35f, 2.8f);
        }

        private static void ApplyStageStats(
            CircuitStage stage,
            ref float mana, ref float cd, ref float dmg, ref float radius, ref float speed, ref float duration, ref float scale)
        {
            if (stage == null) return;

            mana += stage.elements.Count * 5f + stage.vectors.Count * 5f;
            cd += stage.vectors.Count * 0.4f;

            if (stage.reaction.isPrimordialChaos)
            {
                dmg *= 1.6f;
                mana *= 1.85f;
                cd += 2.5f;
                radius += 2f;
            }
            else if (stage.reaction.isFusion)
            {
                dmg *= 1.25f;
                mana += 8f;
                if (stage.reaction.kind == ElementalReactionKind.Plasma) speed *= 1.45f;
                if (stage.reaction.kind == ElementalReactionKind.Vapor) radius += 2.2f;
            }

            if (stage.HasVector(ArcaneVector.Pressio)) { dmg *= 1.25f; scale *= 0.72f; speed *= 1.2f; }
            if (stage.HasVector(ArcaneVector.Expando)) { radius += 2.4f; scale *= 1.45f; mana += 6f; }
            if (stage.HasVector(ArcaneVector.Sisto)) { duration += 1.5f; scale *= 1.5f; }
            if (stage.HasVector(ArcaneVector.Gyrum)) { radius += 1.8f; duration += 1.2f; }

            if (stage.HasModifier(ArcaneModifier.Parva)) { dmg *= 0.7f; mana *= 0.75f; speed *= 1.25f; scale *= 0.75f; }
            if (stage.HasModifier(ArcaneModifier.Magna)) { dmg *= 1.45f; mana *= 1.5f; cd += 1.5f; radius *= 1.35f; scale *= 1.65f; }
            if (stage.HasModifier(ArcaneModifier.Diu)) { duration = Mathf.Max(duration, 5f); mana += 6f; }
        }

        private static string BuildDisplayName(ArcaneCircuitBlueprint bp)
        {
            if (bp.IsEmpty) return "Núcleo Vazio";
            string mat = bp.primaryStage.reaction.isFusion
                ? bp.primaryStage.reaction.reactionName
                : (bp.primaryStage.elements.Count > 0 ? bp.primaryStage.elements[0].ToString() : "Cinético");

            return bp.HasSecondaryStage ? $"Circuito de {mat} ({bp.trigger})" : $"Núcleo de {mat}";
        }
    }
}
