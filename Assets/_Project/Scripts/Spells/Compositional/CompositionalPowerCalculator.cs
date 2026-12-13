using System;

namespace MagicWorld.Spells.Compositional
{
    /// <summary>
    /// Pure C# authoritative PvP stat balancer for CompositionalSpellRecipe.
    /// Safe to run identically on a dedicated 3v3 server.
    /// </summary>
    public static class CompositionalPowerCalculator
    {
        public static void ApplyStats(CompositionalSpellRecipe recipe)
        {
            if (recipe == null) return;

            float mana = 14f;
            float cooldown = 1.0f;
            float damage = 18f;
            float radius = 2.5f;
            float speed = 26f;
            float duration = 4.0f;

            // 1. Anchor weights
            switch (recipe.anchor)
            {
                case SpellAnchor.Orb:
                    mana = 14f; cooldown = 0.8f; damage = 20f; radius = 1.8f; speed = 28f; duration = 3.5f;
                    break;
                case SpellAnchor.Beam:
                    mana = 22f; cooldown = 1.8f; damage = 24f; radius = 1.0f; speed = 60f; duration = 0.4f;
                    break;
                case SpellAnchor.Wall:
                    mana = 24f; cooldown = 3.5f; damage = 0f; radius = 4.2f; speed = 0f; duration = 5.5f;
                    break;
                case SpellAnchor.Cage:
                    mana = 32f; cooldown = 5.0f; damage = 8f; radius = 2.6f; speed = 0f; duration = 5.0f;
                    break;
                case SpellAnchor.MeteorShower:
                    mana = 44f; cooldown = 6.5f; damage = 18f; radius = 4.5f; speed = 18f; duration = 4.0f;
                    break;
                case SpellAnchor.Vortex:
                    mana = 42f; cooldown = 6.0f; damage = 10f; radius = 8.0f; speed = 0f; duration = 5.0f;
                    break;
                case SpellAnchor.Pillar:
                    mana = 26f; cooldown = 2.8f; damage = 26f; radius = 2.2f; speed = 32f; duration = 4.0f;
                    break;
                case SpellAnchor.Nova:
                    mana = 30f; cooldown = 4.0f; damage = 28f; radius = 6.5f; speed = 0f; duration = 1.0f;
                    break;
                case SpellAnchor.SelfBuff:
                    mana = 26f; cooldown = 4.0f; damage = 32f; radius = 3.0f; speed = 0f; duration = 2.5f;
                    break;
            }

            // 2. Element weights
            switch (recipe.element)
            {
                case SpellElement.Fire:
                    damage *= 1.25f; mana += 4f;
                    break;
                case SpellElement.Ice:
                    damage *= 0.95f; duration += 0.8f; mana += 3f;
                    break;
                case SpellElement.Lightning:
                    speed *= 1.45f; cooldown *= 0.85f; mana += 4f;
                    break;
                case SpellElement.Gravity:
                    radius += 1.2f; mana += 6f; cooldown += 0.8f;
                    break;
                case SpellElement.Stone:
                    damage *= 1.1f; duration += 1.0f; speed *= 0.85f; mana += 4f;
                    break;
                case SpellElement.Light:
                    mana += 4f;
                    break;
            }

            // 3. Modifier weights (up to 3)
            if (recipe.modifiers != null)
            {
                int count = Math.Min(3, recipe.modifiers.Count);
                for (int i = 0; i < count; i++)
                {
                    switch (recipe.modifiers[i])
                    {
                        case CompositionalModifier.Giant:
                            mana += 12f; cooldown += 1.2f; damage *= 1.3f; radius *= 1.45f;
                            break;
                        case CompositionalModifier.Triple:
                            mana += 12f; cooldown += 1.0f; damage *= 0.65f;
                            break;
                        case CompositionalModifier.Homing:
                            mana += 8f; cooldown += 0.7f; speed *= 0.85f;
                            break;
                        case CompositionalModifier.Bouncing:
                            mana += 6f; cooldown += 0.4f; duration += 1.0f;
                            break;
                        case CompositionalModifier.Growing:
                            mana += 8f; cooldown += 0.8f; damage *= 1.15f;
                            break;
                        case CompositionalModifier.Explosive:
                            mana += 10f; cooldown += 1.0f; radius += 1.5f;
                            break;
                        case CompositionalModifier.Pull:
                            mana += 6f; cooldown += 0.6f;
                            break;
                        case CompositionalModifier.Push:
                            mana += 6f; cooldown += 0.6f;
                            break;
                        case CompositionalModifier.Swap:
                            mana += 10f; cooldown += 1.5f;
                            break;
                    }
                }
            }

            // Strict PvP clamps
            recipe.manaCost = Clamp(mana, 8f, 80f);
            recipe.cooldown = Clamp(cooldown, 0.4f, 12f);
            recipe.damage = recipe.anchor == SpellAnchor.Wall ? 0f : Clamp(damage, 6f, 55f);
            recipe.radius = Clamp(radius, 0.8f, 10f);
            recipe.speed = Clamp(speed, 0f, 60f);
            recipe.duration = Clamp(duration, 0.4f, 8.5f);
        }

        private static float Clamp(float v, float min, float max) => v < min ? min : (v > max ? max : v);
    }
}
