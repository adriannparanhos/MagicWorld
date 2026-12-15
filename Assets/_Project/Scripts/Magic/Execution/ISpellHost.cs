using System;
using UnityEngine;

namespace MagicWorld.Magic.Execution
{
    /// <summary>
    /// Interface para estruturas/corpos mágicos hospedeiros (Modo CircleCombineMode.Host):
    /// OrbisAuraBehaviour, QuadraZoneBehaviour, SpellSentinel e PentaAreaEffect.
    /// Emitem pontos/direções e disparam eventos de pulso/expiração para executar o Círculo N+1.
    /// </summary>
    public interface ISpellHost
    {
        Transform HostTransform { get; }
        Vector3 GetEmissionPoint(int index);
        Vector3 GetEmissionDirection(int index, Vector3 fallbackAim);
        event Action<Vector3, Vector3> OnHostPulse;
        event Action<Vector3> OnHostExpired;
    }
}
