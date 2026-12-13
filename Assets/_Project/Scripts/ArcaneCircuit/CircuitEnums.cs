namespace MagicWorld.ArcaneCircuit
{
    public enum CircuitWordCategory
    {
        Element = 0,
        Vector = 1,
        Modifier = 2,
        Trigger = 3
    }

    public enum ArcaneVector
    {
        None = 0,
        Pressio = 1,  // Comprimir
        Expando = 2,  // Expandir
        Impello = 3,  // Impulsionar
        Sisto = 4,    // Fixar / Solidificar
        Gyrum = 5,    // Girar / Vórtice / Órbita
        Caelum = 6,   // Queda Vertical
        Reficio = 7   // Restaurar
    }

    public enum ArcaneModifier
    {
        None = 0,
        Parva = 1,    // Fraca / Rápida
        Magna = 2,    // Colossal / Alto custo
        Diu = 3       // Persistente / 5s
    }

    public enum CircuitTrigger
    {
        None = 0,
        Tactus = 1,   // Ao tocar
        Mora = 2      // Após espera (1.5s)
    }

    public enum CircuitValidationStatus
    {
        Stable = 0,
        Unstable = 1,
        PhysicalConflict = 2,
        Paradox = 3
    }
}
