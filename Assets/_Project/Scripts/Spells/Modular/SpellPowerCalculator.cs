using System;
using System.Collections.Generic;

namespace MagicWorld.Spells.Modular
{
    /// <summary>
    /// Pure C# authoritative balancer. Safe to run identically on a dedicated 3v3 server.
    /// Enforces hard clamps so AI output can never produce infinite damage, zero cost, or absurd radii.
    /// </summary>
    public static class SpellPowerCalculator
    {
        public const int MinPowerLevel = 1;
        public const int MaxPowerLevel = 100;

        public const float MinManaCost = 6f;
        public const float MaxManaCost = 75f;
        public const float MinCooldown = 0.35f;
        public const float MaxCooldown = 12f;
        public const float MinCastTime = 0.1f;
        public const float MaxCastTime = 2.0f;
        public const float MinDamage = 4f;
        public const float MaxDamage = 55f;
        public const float MinRadius = 0.5f;
        public const float MaxRadius = 8.5f;
        public const float MinSpeed = 10f;
        public const float MaxSpeed = 50f;
        public const float MinDuration = 1.5f;
        public const float MaxDuration = 8.0f;

        public static SpellStats Calculate(SpellBlueprint blueprint)
        {
            if (blueprint == null)
            {
                return new SpellStats(12f, 1.0f, 0.25f, 15f, 1.0f, 24f, 3.0f);
            }

            int clampedPower = Math.Clamp(blueprint.powerLevel, MinPowerLevel, MaxPowerLevel);
            float t = (clampedPower - MinPowerLevel) / (float)(MaxPowerLevel - MinPowerLevel);

            float mana = Lerp(10f, 45f, t);
            float cooldown = Lerp(0.5f, 5.5f, t);
            float castTime = Lerp(0.15f, 0.9f, t);
            float damage = Lerp(8f, 38f, t);
            float radius = Lerp(1.2f, 4.5f, t);
            float speed = Lerp(32f, 18f, t);
            float duration = Lerp(2.5f, 5.5f, t);

            // Delivery adjustments
            switch (blueprint.delivery)
            {
                case SpellDelivery.HitscanBeam:
                    mana += 6f;
                    cooldown += 0.6f;
                    damage *= 0.9f;
                    speed = MaxSpeed;
                    break;
                case SpellDelivery.AreaOfEffect:
                    mana += 14f;
                    cooldown += 2.2f;
                    castTime += 0.3f;
                    damage *= 0.55f; // Applied per second over duration
                    radius += 1.6f;
                    break;
                case SpellDelivery.BarrierWall:
                    mana += 10f;
                    cooldown += 2.0f;
                    damage = 0f;
                    duration += 1.5f;
                    break;
                case SpellDelivery.SelfCast:
                    mana += 12f;
                    cooldown += 2.5f;
                    damage = Lerp(15f, 40f, t); // Heal magnitude when payload is Heal
                    break;
            }

            // Payload adjustments
            switch (blueprint.payload)
            {
                case SpellPayload.GravityPull:
                    mana += 10f;
                    cooldown += 1.8f;
                    radius += 1.2f;
                    break;
                case SpellPayload.Knockback:
                    mana += 5f;
                    cooldown += 0.7f;
                    break;
                case SpellPayload.DamageOverTime:
                    mana += 6f;
                    duration += 1.0f;
                    break;
                case SpellPayload.Heal:
                    mana += 8f;
                    cooldown += 1.5f;
                    break;
            }

            // Deduplicated modifier adjustments (max 3 modifiers considered)
            if (blueprint.modifiers != null && blueprint.modifiers.Count > 0)
            {
                var seen = new HashSet<SpellModifier>();
                for (int i = 0; i < blueprint.modifiers.Count && seen.Count < 3; i++)
                {
                    SpellModifier mod = blueprint.modifiers[i];
                    if (!seen.Add(mod)) continue;

                    switch (mod)
                    {
                        case SpellModifier.SplitThree:
                            mana += 10f;
                            cooldown += 1.0f;
                            damage *= 0.65f; // Per projectile so 3 hits reward aim without one-shotting
                            break;
                        case SpellModifier.Homing:
                            mana += 8f;
                            cooldown += 0.8f;
                            speed *= 0.85f;
                            break;
                        case SpellModifier.Bounce:
                            mana += 5f;
                            cooldown += 0.4f;
                            break;
                        case SpellModifier.ExplodeOnEnd:
                            mana += 10f;
                            cooldown += 1.2f;
                            radius += 1.4f;
                            break;
                    }
                }
            }

            float finalDamage = blueprint.delivery == SpellDelivery.BarrierWall
                ? 0f
                : Clamp(damage, MinDamage, MaxDamage);

            return new SpellStats(
                manaCost: Clamp(mana, MinManaCost, MaxManaCost),
                cooldown: Clamp(cooldown, MinCooldown, MaxCooldown),
                castTime: Clamp(castTime, MinCastTime, MaxCastTime),
                damage: finalDamage,
                radius: Clamp(radius, MinRadius, MaxRadius),
                speed: Clamp(speed, MinSpeed, MaxSpeed),
                duration: Clamp(duration, MinDuration, MaxDuration));
        }

        private static float Lerp(float a, float b, float t) => a + (b - a) * t;
        private static float Clamp(float value, float min, float max) => value < min ? min : (value > max ? max : value);
    }
}
