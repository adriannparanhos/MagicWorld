using MagicWorld.Core;
using MagicWorld.Profile;
using UnityEngine;

namespace MagicWorld.Lobby
{
    /// <summary>
    /// Ponte persistente (DontDestroyOnLoad) que carrega os dados da sala, WorldSeed e do Mago
    /// da StartMenuScene para a SampleScene.
    /// </summary>
    public sealed class MatchSessionBridge : MonoBehaviour
    {
        public static MatchSessionBridge Instance { get; private set; }

        public LobbyRoomData ActiveRoom { get; private set; }
        public MageProfileData LocalMageProfile { get; private set; }
        public TeamId LocalTeam { get; private set; } = TeamId.TeamA;
        public int WorldSeed { get; private set; } = 1337;

        public static MatchSessionBridge GetOrCreate()
        {
            if (Instance != null) return Instance;
            GameObject go = new GameObject("MatchSessionBridge");
            Instance = go.AddComponent<MatchSessionBridge>();
            DontDestroyOnLoad(go);
            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        public void SetSession(LobbyRoomData room, MageProfileData profile, TeamId team, int worldSeed = 1337)
        {
            ActiveRoom = room;
            LocalMageProfile = profile != null ? profile.Clone() : MageProfileRepository.Load();
            LocalTeam = team;
            WorldSeed = worldSeed;
        }
    }
}
