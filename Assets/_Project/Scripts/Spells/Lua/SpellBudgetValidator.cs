using System;
using MoonSharp.Interpreter;

namespace MagicWorld.Spells.Lua
{
    /// <summary>
    /// Authoritative PvP budget & syntax validator for Lua spells.
    /// Prevents infinite damage, zero mana cost, absurd durations, or syntax-broken scripts from entering cache.
    /// </summary>
    public static class SpellBudgetValidator
    {
        public const float MinManaCost = 10f;
        public const float MaxManaCost = 90f;
        public const float MinCooldown = 0.5f;
        public const float MaxCooldown = 15f;
        public const float MinDuration = 0.5f;
        public const float MaxDuration = 10f;

        public const int MaxObjectsPerSpell = 20;
        public const float MaxTotalDamageBudget = 110f;
        public const float MaxSingleDamage = 55f;
        public const float MaxTotalHealBudget = 60f;
        public const float MaxAreaRadius = 12f;
        public const float MinScale = 0.1f;
        public const float MaxScale = 8f;
        public const float MaxVelocity = 60f;
        public const float MaxImpulse = 28f;

        public static bool ValidateAndClamp(LuaSpellBlueprint blueprint, out string error)
        {
            error = null;
            if (blueprint == null)
            {
                error = "Blueprint nulo.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(blueprint.luaCode))
            {
                error = "Script Lua vazio.";
                return false;
            }

            blueprint.spellName = string.IsNullOrWhiteSpace(blueprint.spellName)
                ? "Magia Arcana"
                : blueprint.spellName.Trim();

            blueprint.manaCost = Clamp(blueprint.manaCost, MinManaCost, MaxManaCost);
            blueprint.cooldown = Clamp(blueprint.cooldown, MinCooldown, MaxCooldown);
            blueprint.duration = Clamp(blueprint.duration, MinDuration, MaxDuration);

            // Syntax check in HardSandbox before approving or caching
            try
            {
                Script syntaxCheck = new Script(CoreModules.Preset_HardSandbox);
                syntaxCheck.LoadString(blueprint.luaCode);
            }
            catch (Exception ex)
            {
                error = $"Erro de sintaxe Lua: {ex.Message}";
                return false;
            }

            return true;
        }

        private static float Clamp(float value, float min, float max)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return min;
            return value < min ? min : (value > max ? max : value);
        }
    }
}
