using System;

namespace MagicWorld.Magic.Curated.Domain
{
    /// <summary>7 Elementos Base oficiais do Sistema de Magia Curada.</summary>
    public enum ElementType : byte
    {
        Ignis = 0,  // Fogo
        Aqua = 1,   // Água
        Terra = 2,  // Terra
        Ventus = 3, // Vento
        Gravis = 4, // Gravidade
        Lux = 5,    // Luz
        Umbra = 6   // Sombra
    }

    /// <summary>Tags sistêmicas para resolução de interações elementais (Camada 2).</summary>
    [Flags]
    public enum SpellInteractionTag
    {
        None         = 0,
        Heat         = 1 << 0,
        Water        = 1 << 1,
        Earth        = 1 << 2,
        Wind         = 1 << 3,
        GravityPull  = 1 << 4,
        GravityPush  = 1 << 5,
        Cutting      = 1 << 6,
        Sliceable    = 1 << 7,
        Shield       = 1 << 8,
        Projectile   = 1 << 9,
        Burning      = 1 << 10,
        Frozen       = 1 << 11,
        Conductive   = 1 << 12,
        Blinding     = 1 << 13,
        Stealth      = 1 << 14,
        Reflective   = 1 << 15,
        Piercing     = 1 << 16,
        AreaOfEffect = 1 << 17
    }

    /// <summary>9 Arquétipos mecânicos oficiais (Strategy Pattern).</summary>
    public enum SpellArchetype : byte
    {
        Projectile   = 0,
        Beam         = 1,
        AreaGround   = 2,
        Barrier      = 3,
        Singularity  = 4,
        DashMovement = 5,
        SelfBuff     = 6,
        Summon       = 7,
        Nova         = 8
    }

    /// <summary>Resultado de um Clash Icônico (Camada 1).</summary>
    public enum ClashOutcome : byte
    {
        None = 0,
        AnnihilateWithShockwave = 1,
        WinnerDestroysLoser = 2,
        SpawnCompositeEffect = 3
    }
}
