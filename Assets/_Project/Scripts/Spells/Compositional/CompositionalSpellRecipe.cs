using System;
using System.Collections.Generic;
using UnityEngine;

namespace MagicWorld.Spells.Compositional
{
    /// <summary>
    /// Lightweight, network-serializable spell recipe for 0ms local execution and 3v3 server authority.
    /// </summary>
    [Serializable]
    public sealed class CompositionalSpellRecipe
    {
        public string rawPhrase = string.Empty;
        public string normalizedPhrase = string.Empty;
        public string displayName = "Orbe Arcano";

        public SpellAnchor anchor = SpellAnchor.Orb;
        public SpellElement element = SpellElement.Arcane;
        public List<CompositionalModifier> modifiers = new List<CompositionalModifier>();
        public bool isTeleport;

        // Authoritative computed PvP stats
        public float manaCost;
        public float cooldown;
        public float damage;
        public float radius;
        public float speed;
        public float duration;

        public bool HasModifier(CompositionalModifier modifier)
        {
            return modifiers != null && modifiers.Contains(modifier);
        }

        public Color GetElementColor()
        {
            switch (element)
            {
                case SpellElement.Fire: return new Color(1.0f, 0.32f, 0.05f, 1f);
                case SpellElement.Ice: return new Color(0.25f, 0.88f, 1.0f, 1f);
                case SpellElement.Lightning: return new Color(1.0f, 0.90f, 0.20f, 1f);
                case SpellElement.Gravity: return new Color(0.54f, 0.12f, 0.92f, 1f);
                case SpellElement.Stone: return new Color(0.55f, 0.48f, 0.40f, 1f);
                case SpellElement.Light: return new Color(1.0f, 0.92f, 0.55f, 1f);
                default: return new Color(0.75f, 0.25f, 1.0f, 1f);
            }
        }

        public string GetVfxType()
        {
            switch (element)
            {
                case SpellElement.Fire: return "fire";
                case SpellElement.Gravity: return "vortex";
                case SpellElement.Stone: return "smoke";
                case SpellElement.Lightning: return "sparks";
                case SpellElement.Ice: return "trail";
                case SpellElement.Light: return "sparks";
                default: return "trail";
            }
        }

        public string FormatTags()
        {
            if (modifiers != null && modifiers.Count > 0)
            {
                string modStr = string.Join(" + ", modifiers);
                return $"[{anchor} | {element} | {modStr}] - 0ms";
            }

            return $"[{anchor} | {element}] - 0ms";
        }
    }
}
