using UnityEngine;

namespace MagicWorld.ArcaneLanguage
{
    public static class ArcaneVisuals
    {
        public static Color GetColor(ArcaneElement element)
        {
            switch (element)
            {
                case ArcaneElement.Ignis: return new Color(1.0f, 0.30f, 0.0f, 1f);
                case ArcaneElement.Glacies: return new Color(0.35f, 0.90f, 1.0f, 1f);
                case ArcaneElement.Fulmen: return new Color(1.0f, 0.88f, 0.25f, 1f);
                case ArcaneElement.Gravis: return new Color(0.54f, 0.17f, 0.89f, 1f);
                case ArcaneElement.Petra: return new Color(0.55f, 0.48f, 0.40f, 1f);
                case ArcaneElement.Lux: return new Color(1.0f, 0.95f, 0.68f, 1f);
                default: return new Color(0.60f, 0.85f, 1.0f, 0.32f);
            }
        }

        public static Color GetReactionColor(ArcaneSpellSentence s)
        {
            switch (s.reaction.kind)
            {
                case ElementalReactionKind.Magma: return new Color(1.0f, 0.22f, 0.02f, 1f);
                case ElementalReactionKind.Vapor: return new Color(0.85f, 0.92f, 0.96f, 0.72f);
                case ElementalReactionKind.Cristal: return new Color(0.45f, 0.96f, 0.92f, 1f);
                case ElementalReactionKind.Supercondutor: return new Color(0.25f, 0.75f, 1.0f, 1f);
                case ElementalReactionKind.Estrela: return new Color(1.0f, 0.62f, 0.12f, 1f);
                case ElementalReactionKind.Lente: return new Color(0.95f, 0.90f, 1.0f, 0.85f);
                case ElementalReactionKind.Magnetismo: return new Color(0.52f, 0.60f, 0.95f, 1f);
                case ElementalReactionKind.Plasma: return new Color(1.0f, 0.95f, 0.45f, 1f);
                case ElementalReactionKind.CaosPrimordial: return new Color(1.0f, 0.18f, 0.85f, 1f);
                default: return GetColor(s.PrimaryElement);
            }
        }

        public static string GetVfx(ArcaneSpellSentence s)
        {
            switch (s.reaction.kind)
            {
                case ElementalReactionKind.Magma: return "fire";
                case ElementalReactionKind.Vapor: return "smoke";
                case ElementalReactionKind.Cristal: return "sparks";
                case ElementalReactionKind.Supercondutor: return "sparks";
                case ElementalReactionKind.Estrela: return "fire";
                case ElementalReactionKind.Lente: return "sparks";
                case ElementalReactionKind.Magnetismo: return "vortex";
                case ElementalReactionKind.Plasma: return "fire";
                case ElementalReactionKind.CaosPrimordial: return "vortex";
                default: return GetVfx(s.PrimaryElement);
            }
        }

        public static string GetVfx(ArcaneElement element)
        {
            switch (element)
            {
                case ArcaneElement.Ignis: return "fire";
                case ArcaneElement.Glacies: return "trail";
                case ArcaneElement.Fulmen: return "sparks";
                case ArcaneElement.Gravis: return "vortex";
                case ArcaneElement.Petra: return "smoke";
                case ArcaneElement.Lux: return "sparks";
                default: return "trail";
            }
        }

        public static Color GetLawColor(SpellLawStatus status)
        {
            switch (status)
            {
                case SpellLawStatus.Stable: return new Color(0.35f, 0.96f, 0.50f, 1f);       // Verde
                case SpellLawStatus.Unstable: return new Color(1.0f, 0.88f, 0.28f, 1f);       // Amarelo
                case SpellLawStatus.Paradox: return new Color(1.0f, 0.56f, 0.16f, 1f);        // Laranja
                default: return new Color(1.0f, 0.28f, 0.25f, 1f);                             // Vermelho
            }
        }
    }
}
