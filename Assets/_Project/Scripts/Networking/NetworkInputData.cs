using Fusion;
using UnityEngine;

namespace MagicWorld.Networking
{
    public enum MageInputButton
    {
        Jump = 0,
        Dash = 1,
        SwimUp = 2,
        SwimDown = 3,
        CloseArmedRing = 4,
        PrimaryFire = 5,
        SecondaryFire = 6
    }

    /// <summary>
    /// Pacote de input enviado do cliente ao Host a cada tick do Photon Fusion 2.
    /// </summary>
    public struct NetworkInputData : INetworkInput
    {
        public Vector2 Move;
        public float Yaw;
        public float Pitch;
        public NetworkButtons Buttons;
    }
}
