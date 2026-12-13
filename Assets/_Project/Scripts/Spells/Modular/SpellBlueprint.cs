using System;
using System.Collections.Generic;
using UnityEngine;

namespace MagicWorld.Spells.Modular
{
    [Serializable]
    public sealed class SpellBlueprint
    {
        public string spellName = "Arcane Surge";
        public string normalizedPhrase = "arcane surge";
        public SpellDelivery delivery = SpellDelivery.Projectile;
        public SpellPayload payload = SpellPayload.DirectDamage;
        public List<SpellModifier> modifiers = new List<SpellModifier>();
        public string hexColor = "#55CCFF";
        public int powerLevel = 45;

        public Color ResolveColor()
        {
            if (!string.IsNullOrWhiteSpace(hexColor) && ColorUtility.TryParseHtmlString(hexColor, out Color parsed))
            {
                return parsed;
            }

            return new Color(0.35f, 0.8f, 1f, 1f);
        }

        public bool HasModifier(SpellModifier modifier)
        {
            return modifiers != null && modifiers.Contains(modifier);
        }

        public SpellBlueprint Clone()
        {
            return new SpellBlueprint
            {
                spellName = spellName,
                normalizedPhrase = normalizedPhrase,
                delivery = delivery,
                payload = payload,
                modifiers = modifiers != null ? new List<SpellModifier>(modifiers) : new List<SpellModifier>(),
                hexColor = hexColor,
                powerLevel = powerLevel
            };
        }
    }
}
