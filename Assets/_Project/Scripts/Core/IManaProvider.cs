using System;

namespace MagicWorld.Core
{
    public interface IManaProvider
    {
        float CurrentMana { get; }
        float MaxMana { get; }

        event Action<float, float> OnManaChanged;
    }
}
