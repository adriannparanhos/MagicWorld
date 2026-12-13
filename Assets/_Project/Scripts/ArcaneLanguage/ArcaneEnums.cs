namespace MagicWorld.ArcaneLanguage
{
    public enum ArcaneWordCategory
    {
        Element = 0,
        Form = 1,
        Power = 2,
        Direction = 3,
        Duration = 4,
        Verb = 5
    }

    public enum ArcaneElement { None = 0, Ignis, Glacies, Fulmen, Gravis, Petra, Lux }
    public enum ArcaneForm { None = 0, Sphaera, Hasta, Murus, Carcer, Vortex, Pluvia }
    public enum ArcanePower { None = 0, Parva, Media, Magna }
    public enum ArcaneDirection { None = 0, Antea, Ibi, Caelum, Ego }
    public enum ArcaneDuration { None = 0, Brevis, Diu, Aeterna }
    public enum ArcaneVerb { None = 0, Expando, Ligo, Impello, Reficio, Muta }

    public enum ElementalReactionKind
    {
        None = 0,
        Pure = 1,
        Magma = 2,
        Vapor = 3,
        Cristal = 4,
        Supercondutor = 5,
        Estrela = 6,
        Lente = 7,
        Magnetismo = 8,
        Plasma = 9,
        CaosPrimordial = 10
    }

    public enum SpellLawStatus
    {
        Stable = 0,
        Unstable = 1,
        Paradox = 2,
        SelfDamageDanger = 3
    }
}
