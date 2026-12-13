using System;

namespace MagicWorld.Spells.Lua
{
    [Serializable]
    public sealed class LuaSpellBlueprint
    {
        public string spellName = "Arcane Construct";
        public string normalizedPhrase = "arcane construct";
        public float manaCost = 20f;
        public float cooldown = 2f;
        public float duration = 4f;
        public string luaCode = string.Empty;

        public LuaSpellBlueprint Clone()
        {
            return new LuaSpellBlueprint
            {
                spellName = spellName,
                normalizedPhrase = normalizedPhrase,
                manaCost = manaCost,
                cooldown = cooldown,
                duration = duration,
                luaCode = luaCode
            };
        }
    }
}
