using System;
using System.Collections.Generic;
using UnityEngine;

namespace MagicWorld.Spells.Sculpture
{
    [Serializable]
    public sealed class SculptedSpellBlueprint
    {
        public string spellName = "Invocação Arcana";
        public string normalizedPhrase = "invocacao arcana";
        public string spawnMode = "InFrontOfCaster";
        public float duration = 8f;
        public float manaCost = 35f;
        public float cooldown = 5f;
        public List<SculpturePart> parts = new List<SculpturePart>();
        public List<string> behaviors = new List<string>();
        public float moveSpeed = 5f;
        public float fireRate = 2f;
        public float damage = 12f;
        public float radius = 4f;
        public string effectColor = "#FF8800";

        public Color ResolveEffectColor()
        {
            if (!string.IsNullOrWhiteSpace(effectColor) && ColorUtility.TryParseHtmlString(effectColor.Trim(), out Color c))
            {
                return c;
            }
            return new Color(1f, 0.55f, 0.1f, 1f);
        }

        public SculptedSpellBlueprint Clone()
        {
            SculptedSpellBlueprint copy = new SculptedSpellBlueprint
            {
                spellName = spellName,
                normalizedPhrase = normalizedPhrase,
                spawnMode = spawnMode,
                duration = duration,
                manaCost = manaCost,
                cooldown = cooldown,
                parts = new List<SculpturePart>(),
                behaviors = behaviors != null ? new List<string>(behaviors) : new List<string>(),
                moveSpeed = moveSpeed,
                fireRate = fireRate,
                damage = damage,
                radius = radius,
                effectColor = effectColor
            };

            if (parts != null)
            {
                for (int i = 0; i < parts.Count; i++)
                {
                    if (parts[i] != null) copy.parts.Add(parts[i].Clone());
                }
            }

            return copy;
        }
    }
}
