using MagicWorld.Core;
using MagicWorld.Magic.Core;
using UnityEngine;

namespace MagicWorld.Magic.Execution.Fields
{
    /// <summary>
    /// Interface base para campos físicos elementais acopláveis a qualquer forma mágica
    /// (Penta, Quadra, Orbis, Custos, etc.) com zero alocação GC em FixedUpdate.
    /// </summary>
    public interface ISpellField
    {
        float FieldRadius { get; }
        bool IsFieldActive { get; }

        void ConfigureField(
            ResolvedElementProfile profile,
            CombatantIdentity owner,
            float radius,
            float strength,
            Vector3 flowDirection,
            bool affectOwner = false);

        void SetFieldActive(bool active);
    }
}
