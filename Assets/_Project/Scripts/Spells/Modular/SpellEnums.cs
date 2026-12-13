namespace MagicWorld.Spells.Modular
{
    public enum SpellDelivery
    {
        Projectile = 0,
        HitscanBeam = 1,
        AreaOfEffect = 2,
        BarrierWall = 3,
        SelfCast = 4
    }

    public enum SpellPayload
    {
        DirectDamage = 0,
        GravityPull = 1,
        Knockback = 2,
        Heal = 3,
        DamageOverTime = 4
    }

    public enum SpellModifier
    {
        Bounce = 0,
        SplitThree = 1,
        Homing = 2,
        ExplodeOnEnd = 3
    }
}
