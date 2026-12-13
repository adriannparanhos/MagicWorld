using System;
using System.Collections.Generic;

namespace MagicWorld.ArcaneLanguage
{
    [Serializable]
    public struct SpellLawReport
    {
        public SpellLawStatus status;
        public string reason;
        public bool triggersSelfDamage;
        public bool triggersOverloadRecoil;
        public bool triggersReficioParadox;
        public bool isDefensiveEgoMantle;
        public bool isStoneArmor;
        public bool isIceStasis;
        public bool isPureHeal;

        public string GetSeal()
        {
            switch (status)
            {
                case SpellLawStatus.Stable: return "[ESTÁVEL]";
                case SpellLawStatus.Unstable: return "[INSTÁVEL]";
                case SpellLawStatus.Paradox: return "[PARADOXO]";
                default: return "[PERIGO: AUTO-DANO]";
            }
        }
    }

    [Serializable]
    public struct ElementalReactionResult
    {
        public ElementalReactionKind kind;
        public string reactionName;
        public string reactionDescription;
        public bool isFusion;
        public bool isPrimordialChaos;
    }

    /// <summary>
    /// Frase arcana 100% livre (listas em todas as 6 categorias), pronta para sincronização autoritativa 3v3.
    /// </summary>
    [Serializable]
    public struct ArcaneSpellSentence
    {
        public string rawPhrase;
        public string incantation;
        public string displayName;
        public List<string> recognizedWords;

        public List<ArcaneElement> elements;
        public List<ArcaneForm> forms;
        public List<ArcanePower> powers;
        public List<ArcaneDirection> directions;
        public List<ArcaneDuration> durations;
        public List<ArcaneVerb> verbs;

        public ElementalReactionResult reaction;
        public SpellLawReport lawReport;

        public float manaCost;
        public float cooldown;
        public float damage;
        public float radius;
        public float speed;
        public float durationSeconds;
        public float scale;

        public bool HasElement => elements != null && elements.Count > 0;
        public bool HasForm => forms != null && forms.Count > 0;
        public bool HasPower => powers != null && powers.Count > 0;
        public bool HasDirection => directions != null && directions.Count > 0;
        public bool HasDuration => durations != null && durations.Count > 0;
        public bool HasVerb => verbs != null && verbs.Count > 0;

        public ArcaneElement PrimaryElement => HasElement ? elements[0] : ArcaneElement.None;
        public ArcaneForm PrimaryForm => HasForm ? forms[0] : ArcaneForm.None;

        public int WordCount =>
            (elements?.Count ?? 0) + (forms?.Count ?? 0) + (powers?.Count ?? 0) +
            (directions?.Count ?? 0) + (durations?.Count ?? 0) + (verbs?.Count ?? 0);

        public bool IsEmpty => WordCount == 0;

        public bool HasElementType(ArcaneElement e) => elements != null && elements.Contains(e);
        public bool HasFormType(ArcaneForm f) => forms != null && forms.Contains(f);
        public bool HasDirectionType(ArcaneDirection d) => directions != null && directions.Contains(d);
        public bool HasVerbType(ArcaneVerb v) => verbs != null && verbs.Contains(v);

        public int CountPower(ArcanePower p)
        {
            if (powers == null) return 0;
            int c = 0;
            for (int i = 0; i < powers.Count; i++) if (powers[i] == p) c++;
            return c;
        }

        public bool HasDestructiveElement()
        {
            if (!HasElement) return false;
            if (reaction.kind == ElementalReactionKind.Magma ||
                reaction.kind == ElementalReactionKind.Plasma ||
                reaction.kind == ElementalReactionKind.Estrela ||
                reaction.kind == ElementalReactionKind.CaosPrimordial)
                return true;

            return HasElementType(ArcaneElement.Ignis) ||
                   HasElementType(ArcaneElement.Fulmen) ||
                   HasElementType(ArcaneElement.Petra) ||
                   HasElementType(ArcaneElement.Gravis) ||
                   HasElementType(ArcaneElement.Glacies);
        }

        public string GetSeal() => lawReport.GetSeal();
    }
}
