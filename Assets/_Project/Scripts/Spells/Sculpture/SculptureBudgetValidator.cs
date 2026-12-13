using System;
using System.Collections.Generic;

namespace MagicWorld.Spells.Sculpture
{
    /// <summary>
    /// Authoritative PvP validator & clamper for SculptedSpellBlueprint.
    /// Ensures AI-generated blueprints cannot exceed part counts, scale limits, damage, or mana bounds.
    /// </summary>
    public static class SculptureBudgetValidator
    {
        private static readonly HashSet<string> ValidBehaviors = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "WalkTowardsEnemy",
            "FlyTowardsEnemy",
            "RapidFireTurret",
            "LaserBeamAttack",
            "ExplodeOnContact",
            "GravityPull",
            "SolidBarrier",
            "BounceProjectile",
            "OrbitCaster",
            "GrowOverTime",
            "HealCaster"
        };

        public static bool ValidateAndClamp(SculptedSpellBlueprint bp, out string error)
        {
            error = null;
            if (bp == null)
            {
                error = "Blueprint nulo.";
                return false;
            }

            if (bp.parts == null || bp.parts.Count == 0)
            {
                error = "Escultura sem blocos (parts vazio).";
                return false;
            }

            bp.spellName = string.IsNullOrWhiteSpace(bp.spellName) ? "Criacao Arcana" : bp.spellName.Trim();
            bp.duration = Clamp(bp.duration, 2f, 12f);
            bp.cooldown = Clamp(bp.cooldown, 1f, 12f);
            bp.moveSpeed = Clamp(bp.moveSpeed, 0f, 18f);
            bp.fireRate = Clamp(bp.fireRate, 0.5f, 8f);
            bp.damage = Clamp(bp.damage, 5f, 40f);
            bp.radius = Clamp(bp.radius, 1.5f, 10f);

            // Cap parts to 16 and clamp each part's transform
            if (bp.parts.Count > 16)
            {
                bp.parts.RemoveRange(16, bp.parts.Count - 16);
            }

            for (int i = 0; i < bp.parts.Count; i++)
            {
                SculpturePart p = bp.parts[i];
                if (p == null) continue;
                p.px = Clamp(p.px, -5f, 5f);
                p.py = Clamp(p.py, -5f, 5f);
                p.pz = Clamp(p.pz, -5f, 5f);
                p.sx = Clamp(p.sx, 0.1f, 4.0f);
                p.sy = Clamp(p.sy, 0.1f, 4.0f);
                p.sz = Clamp(p.sz, 0.1f, 4.0f);
            }

            // Filter & cap behaviors to 1..3
            List<string> cleanBehaviors = new List<string>(3);
            if (bp.behaviors != null)
            {
                for (int i = 0; i < bp.behaviors.Count && cleanBehaviors.Count < 3; i++)
                {
                    string b = bp.behaviors[i]?.Trim();
                    if (!string.IsNullOrEmpty(b) && ValidBehaviors.Contains(b) && !cleanBehaviors.Contains(b))
                    {
                        cleanBehaviors.Add(b);
                    }
                }
            }

            if (cleanBehaviors.Count == 0)
            {
                cleanBehaviors.Add("ExplodeOnContact");
            }
            bp.behaviors = cleanBehaviors;

            // Authoritative mana calculation clamped [15..85]
            float computedMana = 18f + (cleanBehaviors.Count * 10f) + (bp.damage * 0.45f) + (bp.duration * 1.2f);
            bp.manaCost = Clamp(bp.manaCost > 0f ? (bp.manaCost + computedMana) * 0.5f : computedMana, 15f, 85f);

            return true;
        }

        private static float Clamp(float v, float min, float max)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return min;
            return v < min ? min : (v > max ? max : v);
        }
    }
}
