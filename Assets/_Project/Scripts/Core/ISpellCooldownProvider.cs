using System;

namespace MagicWorld.Core
{
    public interface ISpellCooldownProvider
    {
        string GetSpellName(int slotIndex);
        float GetCooldownRemaining(int slotIndex);
        float GetCooldownDuration(int slotIndex);

        event Action<int, float, float> OnSpellCooldownChanged;
    }
}
