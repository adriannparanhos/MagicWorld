using System;

namespace MagicWorld.Core
{
    public interface IHealthProvider
    {
        float CurrentHealth { get; }
        float MaxHealth { get; }
        bool IsDead { get; }

        event Action<float, float> OnHealthChanged;
        event Action<DamageContext> OnDamaged;
        event Action OnDeath;
    }
}
