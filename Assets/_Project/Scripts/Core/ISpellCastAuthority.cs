using System;
using MagicWorld.ArcaneCircuit;
using MagicWorld.MagicCircle;
using MagicWorld.WitchHatMagic;
using UnityEngine;

namespace MagicWorld.Core
{
    public interface ISpellCastAuthority
    {
        bool HasArmedAtelierSpell { get; }

        bool RequestCast(SpellCastRequest request);
        bool ExecuteCircuitSpell(ArcaneCircuitBlueprint blueprint, Vector3 origin, Vector3 direction, Vector3 aimPoint, out string errorMessage);
        bool ExecuteMagicCircle(MagicCircleBlueprint blueprint, Vector3 origin, Vector3 direction, Vector3 aimPoint, out CompiledCircleSpell compiled, out string errorMessage);
        bool ExecuteAtelierGraph(AtelierSpellBlueprint blueprint, Transform staffSpawnPoint, Vector3 origin, Vector3 direction, Vector3 aimPoint, out CompiledSpellGraph graph, out bool wasArmed, out string errorMessage);
        bool ReleaseArmedAtelierGraph(Vector3 origin, Vector3 direction, Vector3 aimPoint, out CompiledSpellGraph graph, out string errorMessage);

        event Action<int, Vector3, Vector3> OnSpellCastApproved;
    }
}
