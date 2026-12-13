using System;

namespace MagicWorld.Lobby
{
    [Serializable]
    public sealed class LobbySlotData
    {
        public bool isOccupied;
        public bool isBot;
        public bool isLocalPlayer;
        public string playerName = string.Empty;

        public void Clear()
        {
            isOccupied = false;
            isBot = false;
            isLocalPlayer = false;
            playerName = string.Empty;
        }
    }

    [Serializable]
    public sealed class LobbyRoomData
    {
        public string roomId;
        public string roomName;
        public string password;
        public bool hasPassword;
        public int maxKills = 5;
        public LobbySlotData[] teamASlots = new LobbySlotData[3];
        public LobbySlotData[] teamBSlots = new LobbySlotData[3];

        public LobbyRoomData()
        {
            for (int i = 0; i < 3; i++)
            {
                teamASlots[i] = new LobbySlotData();
                teamBSlots[i] = new LobbySlotData();
            }
        }

        public int TeamACount => CountOccupied(teamASlots);
        public int TeamBCount => CountOccupied(teamBSlots);
        public int TotalPlayers => TeamACount + TeamBCount;

        /// <summary>
        /// Permite iniciar Deathmatch PvP com 1+ jogadores (ou com Bots) para facilitar testes online com amigos.
        /// </summary>
        public bool CanStartBalancedMatch => TotalPlayers >= 1 && TotalPlayers <= 6;

        private static int CountOccupied(LobbySlotData[] slots)
        {
            int count = 0;
            if (slots == null) return 0;
            for (int i = 0; i < slots.Length; i++)
                if (slots[i] != null && slots[i].isOccupied) count++;
            return count;
        }
    }
}
