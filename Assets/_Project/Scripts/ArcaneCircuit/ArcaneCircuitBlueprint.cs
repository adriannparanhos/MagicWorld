using System;
using System.Collections.Generic;
using MagicWorld.ArcaneLanguage;
using UnityEngine;

namespace MagicWorld.ArcaneCircuit
{
    [Serializable]
    public sealed class CircuitStage
    {
        public List<ArcaneElement> elements = new List<ArcaneElement>();
        public List<ArcaneVector> vectors = new List<ArcaneVector>();
        public List<ArcaneModifier> modifiers = new List<ArcaneModifier>();
        public ElementalReactionResult reaction;

        public bool IsEmpty =>
            (elements == null || elements.Count == 0) &&
            (vectors == null || vectors.Count == 0) &&
            (modifiers == null || modifiers.Count == 0);

        public bool HasElement(ArcaneElement e) => elements != null && elements.Contains(e);
        public bool HasVector(ArcaneVector v) => vectors != null && vectors.Contains(v);
        public bool HasModifier(ArcaneModifier m) => modifiers != null && modifiers.Contains(m);
        public bool HasDirectionVector => HasVector(ArcaneVector.Impello) || HasVector(ArcaneVector.Caelum) || HasVector(ArcaneVector.Sisto);

        public int UniqueVectorCount()
        {
            if (vectors == null) return 0;
            HashSet<ArcaneVector> set = new HashSet<ArcaneVector>();
            for (int i = 0; i < vectors.Count; i++) if (vectors[i] != ArcaneVector.None) set.Add(vectors[i]);
            return set.Count;
        }

        public string FormatWords()
        {
            List<string> w = new List<string>();
            if (elements != null) foreach (ArcaneElement e in elements) w.Add(e.ToString());
            if (vectors != null) foreach (ArcaneVector v in vectors) w.Add(v.ToString());
            if (modifiers != null) foreach (ArcaneModifier m in modifiers) w.Add(m.ToString());
            return string.Join(" ", w);
        }
    }

    [Serializable]
    public struct CircuitValidationReport
    {
        public CircuitValidationStatus status;
        public string reason;
        public bool collapsesInHand;
        public bool manifestsOnCaster;
        public bool isPureHeal;
        public bool isStoneArmor;
        public bool triggersOverloadRecoil;

        public string GetSeal()
        {
            switch (status)
            {
                case CircuitValidationStatus.Stable: return "[ESTÁVEL]";
                case CircuitValidationStatus.Unstable: return "[INSTÁVEL]";
                case CircuitValidationStatus.PhysicalConflict: return "[CONFLITO FÍSICO]";
                default: return "[PARADOXO]";
            }
        }

        public Color GetStatusColor()
        {
            switch (status)
            {
                case CircuitValidationStatus.Stable: return new Color(0.35f, 0.96f, 0.50f, 1f);
                case CircuitValidationStatus.Unstable: return new Color(1.0f, 0.88f, 0.28f, 1f);
                case CircuitValidationStatus.PhysicalConflict: return new Color(1.0f, 0.28f, 0.25f, 1f);
                default: return new Color(1.0f, 0.56f, 0.16f, 1f);
            }
        }
    }

    /// <summary>
    /// Circuito físico serializável (Etapa 1 -> Gatilho -> Etapa 2) pronto para servidor autoritativo 3v3.
    /// </summary>
    [Serializable]
    public sealed class ArcaneCircuitBlueprint
    {
        public string rawPhrase = string.Empty;
        public string incantation = string.Empty;
        public string displayName = "Núcleo Arcano";

        public CircuitStage primaryStage = new CircuitStage();
        public CircuitTrigger trigger = CircuitTrigger.None;
        public CircuitStage secondaryStage = new CircuitStage();

        public CircuitValidationReport validation;

        public float manaCost;
        public float cooldown;
        public float damage;
        public float radius;
        public float speed;
        public float durationSeconds;
        public float coreScale;

        public bool IsEmpty => (primaryStage == null || primaryStage.IsEmpty) && (secondaryStage == null || secondaryStage.IsEmpty);
        public bool HasSecondaryStage => trigger != CircuitTrigger.None && secondaryStage != null && !secondaryStage.IsEmpty;

        public Color ResolveStageColor(CircuitStage stage)
        {
            CircuitStage active = stage != null && stage.elements != null && stage.elements.Count > 0 ? stage : primaryStage;
            if (active == null || active.elements == null || active.elements.Count == 0)
            {
                return ArcaneVisuals.GetColor(ArcaneElement.None);
            }

            switch (active.reaction.kind)
            {
                case ElementalReactionKind.Magma: return new Color(1.0f, 0.22f, 0.02f, 1f);
                case ElementalReactionKind.Vapor: return new Color(0.85f, 0.92f, 0.96f, 0.8f);
                case ElementalReactionKind.Cristal: return new Color(0.45f, 0.96f, 0.92f, 1f);
                case ElementalReactionKind.Supercondutor: return new Color(0.25f, 0.75f, 1.0f, 1f);
                case ElementalReactionKind.Estrela: return new Color(1.0f, 0.62f, 0.12f, 1f);
                case ElementalReactionKind.Lente: return new Color(0.95f, 0.90f, 1.0f, 0.88f);
                case ElementalReactionKind.Magnetismo: return new Color(0.52f, 0.60f, 0.95f, 1f);
                case ElementalReactionKind.Plasma: return new Color(1.0f, 0.95f, 0.45f, 1f);
                case ElementalReactionKind.CaosPrimordial: return new Color(1.0f, 0.18f, 0.85f, 1f);
                default: return ArcaneVisuals.GetColor(active.elements[0]);
            }
        }
    }
}
