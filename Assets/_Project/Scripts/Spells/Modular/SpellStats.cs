namespace MagicWorld.Spells.Modular
{
    public readonly struct SpellStats
    {
        public float ManaCost { get; }
        public float Cooldown { get; }
        public float CastTime { get; }
        public float Damage { get; }
        public float Radius { get; }
        public float Speed { get; }
        public float Duration { get; }

        public SpellStats(
            float manaCost,
            float cooldown,
            float castTime,
            float damage,
            float radius,
            float speed,
            float duration)
        {
            ManaCost = manaCost;
            Cooldown = cooldown;
            CastTime = castTime;
            Damage = damage;
            Radius = radius;
            Speed = speed;
            Duration = duration;
        }
    }
}
