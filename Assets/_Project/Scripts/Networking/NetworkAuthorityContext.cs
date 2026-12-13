using Fusion;

namespace MagicWorld.Networking
{
    /// <summary>
    /// Helper global leve para que qualquer sistema verifique o modo de rede atual (GameMode.Shared / Single / Offline).
    /// </summary>
    public static class NetworkAuthorityContext
    {
        public static NetworkRunner ActiveRunner { get; set; }

        public static bool IsOnline =>
            ActiveRunner != null && ActiveRunner.IsRunning;

        public static bool IsSharedMode =>
            IsOnline && ActiveRunner.GameMode == GameMode.Shared;

        /// <summary>
        /// True se estiver offline, em GameMode.Single, sendo Server/Host ou sendo SharedModeMasterClient.
        /// Para ações de jogador em GameMode.Shared (movimento, disparo, destruição), cheque HasStateAuthority no objeto do jogador.
        /// </summary>
        public static bool IsAuthoritative =>
            !IsOnline || ActiveRunner.IsServer || ActiveRunner.IsSharedModeMasterClient || ActiveRunner.GameMode == GameMode.Single;
    }
}
