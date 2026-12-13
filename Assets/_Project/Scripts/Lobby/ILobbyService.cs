using System.Collections.Generic;
using MagicWorld.Core;
using MagicWorld.Profile;

namespace MagicWorld.Lobby
{
    /// <summary>
    /// Interface desacoplada de Lobby (pronta para trocar MockLobbyService por Photon Fusion / NGO depois).
    /// </summary>
    public interface ILobbyService
    {
        LobbyRoomData CurrentRoom { get; }
        LobbyRoomData CreateRoom(string roomName, string password, MageProfileData hostProfile);
        bool JoinRoomById(string roomId, string password, MageProfileData playerProfile, out string errorMessage);
        IReadOnlyList<LobbyRoomData> GetAvailableRooms();
        void LeaveRoom();
        bool SwitchTeam();
        bool AddMockBot(TeamId team, int slotIndex);
        bool RemoveMockBot(TeamId team, int slotIndex);
        bool CanStartMatch(out string reason);
        bool StartMatch(MageProfileData localProfile, out string errorMessage);
    }
}
