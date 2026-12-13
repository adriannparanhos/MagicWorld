using System;
using Fusion;
using MagicWorld.Core;
using MagicWorld.Lobby;
using UnityEngine;

namespace MagicWorld.Networking
{
    public struct NetworkLobbySlot : INetworkStruct
    {
        public NetworkBool IsOccupied;
        public NetworkBool IsBot;
        public PlayerRef Player;
        public NetworkString<_32> PlayerName;

        public void Clear()
        {
            IsOccupied = false;
            IsBot = false;
            Player = PlayerRef.None;
            PlayerName = default;
        }
    }

    /// <summary>
    /// Estado sincronizado em rede da Sala 3x3 (Time A Azul vs Time B Vermelho).
    /// Somente o Host (StateAuthority) modifica os slots; clientes enviam pedidos via RPC.
    /// </summary>
    public sealed class NetworkLobbyState : NetworkBehaviour
    {
        public static NetworkLobbyState Instance { get; private set; }

        private static readonly string[] BotNames =
        {
            "Mago Ignis", "Bruxa Luna", "Arquimago Sol", "Aprendiz Kael", "Sábia Lyra", "Feiticeiro Orin"
        };

        [Networked, Capacity(3)] public NetworkArray<NetworkLobbySlot> TeamASlots => default;
        [Networked, Capacity(3)] public NetworkArray<NetworkLobbySlot> TeamBSlots => default;

        [Networked] public NetworkString<_32> RoomName { get; set; }
        [Networked] public NetworkString<_16> RoomId { get; set; }
        [Networked] public NetworkBool HasPassword { get; set; }
        [Networked] public int WorldSeed { get; set; }
        [Networked] public int MaxKills { get; set; }

        private ChangeDetector _changes;
        private int _botCounter;

        public static event Action OnLobbyStateChanged;

        public override void Spawned()
        {
            Instance = this;
            _changes = GetChangeDetector(ChangeDetector.Source.SimulationState);
            DontDestroyOnLoad(gameObject);
            OnLobbyStateChanged?.Invoke();
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (Instance == this) Instance = null;
            OnLobbyStateChanged?.Invoke();
        }

        public override void Render()
        {
            if (_changes == null) return;
            bool changed = false;
            foreach (string _ in _changes.DetectChanges(this))
            {
                changed = true;
                break;
            }
            if (changed) OnLobbyStateChanged?.Invoke();
        }

        public void InitializeAsHost(string roomId, string roomName, bool hasPassword, int worldSeed, PlayerRef hostPlayer, string hostName, int maxKills = 5)
        {
            if (!HasStateAuthority) return;

            RoomId = roomId ?? "MW-0000";
            RoomName = string.IsNullOrWhiteSpace(roomName) ? "Arena Arcana" : roomName.Trim();
            HasPassword = hasPassword;
            WorldSeed = worldSeed;
            MaxKills = Mathf.Clamp(maxKills, 1, 50);

            for (int i = 0; i < 3; i++)
            {
                TeamASlots.Set(i, default);
                TeamBSlots.Set(i, default);
            }

            RegisterPlayerOnHost(hostPlayer, hostName);
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_RegisterPlayer(PlayerRef player, NetworkString<_32> playerName)
        {
            RegisterPlayerOnHost(player, playerName.ToString());
        }

        public void RegisterPlayerOnHost(PlayerRef player, string playerName)
        {
            if (!HasStateAuthority) return;

            string cleanName = string.IsNullOrWhiteSpace(playerName) ? $"Mago {player.PlayerId}" : playerName.Trim();

            // Se já estiver em algum slot, apenas atualiza o nome
            for (int i = 0; i < 3; i++)
            {
                NetworkLobbySlot a = TeamASlots[i];
                if (a.IsOccupied && !a.IsBot && a.Player == player)
                {
                    a.PlayerName = cleanName;
                    TeamASlots.Set(i, a);
                    OnLobbyStateChanged?.Invoke();
                    return;
                }

                NetworkLobbySlot b = TeamBSlots[i];
                if (b.IsOccupied && !b.IsBot && b.Player == player)
                {
                    b.PlayerName = cleanName;
                    TeamBSlots.Set(i, b);
                    OnLobbyStateChanged?.Invoke();
                    return;
                }
            }

            // Aloca no time com menos jogadores para manter equilíbrio
            int countA = CountOccupied(TeamASlots);
            int countB = CountOccupied(TeamBSlots);
            bool preferA = countA <= countB;

            if (TryPlacePlayer(preferA ? TeamASlots : TeamBSlots, player, cleanName) ||
                TryPlacePlayer(preferA ? TeamBSlots : TeamASlots, player, cleanName))
            {
                OnLobbyStateChanged?.Invoke();
            }
        }

        public void RemovePlayerOnHost(PlayerRef player)
        {
            if (!HasStateAuthority) return;
            for (int i = 0; i < 3; i++)
            {
                if (TeamASlots[i].IsOccupied && !TeamASlots[i].IsBot && TeamASlots[i].Player == player)
                {
                    TeamASlots.Set(i, default);
                    OnLobbyStateChanged?.Invoke();
                    return;
                }
                if (TeamBSlots[i].IsOccupied && !TeamBSlots[i].IsBot && TeamBSlots[i].Player == player)
                {
                    TeamBSlots.Set(i, default);
                    OnLobbyStateChanged?.Invoke();
                    return;
                }
            }
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_RequestSwitchTeam(PlayerRef player)
        {
            if (!HasStateAuthority) return;

            bool foundInA = false;
            int foundIdx = -1;
            NetworkLobbySlot existing = default;

            for (int i = 0; i < 3; i++)
            {
                if (TeamASlots[i].IsOccupied && !TeamASlots[i].IsBot && TeamASlots[i].Player == player)
                {
                    foundInA = true; foundIdx = i; existing = TeamASlots[i]; break;
                }
                if (TeamBSlots[i].IsOccupied && !TeamBSlots[i].IsBot && TeamBSlots[i].Player == player)
                {
                    foundInA = false; foundIdx = i; existing = TeamBSlots[i]; break;
                }
            }

            if (foundIdx < 0) return;

            NetworkArray<NetworkLobbySlot> targetArr = foundInA ? TeamBSlots : TeamASlots;
            int emptyIdx = FindFirstEmpty(targetArr);
            if (emptyIdx < 0) return;

            if (foundInA) TeamASlots.Set(foundIdx, default);
            else TeamBSlots.Set(foundIdx, default);

            targetArr.Set(emptyIdx, existing);
            OnLobbyStateChanged?.Invoke();
        }

        public bool AddBotOnHost(TeamId team, int slotIndex)
        {
            if (!HasStateAuthority || slotIndex < 0 || slotIndex >= 3) return false;
            NetworkArray<NetworkLobbySlot> arr = team == TeamId.TeamA ? TeamASlots : TeamBSlots;
            if (arr[slotIndex].IsOccupied) return false;

            NetworkLobbySlot bot = new NetworkLobbySlot
            {
                IsOccupied = true,
                IsBot = true,
                Player = PlayerRef.None,
                PlayerName = BotNames[(_botCounter++) % BotNames.Length] + " [BOT]"
            };
            arr.Set(slotIndex, bot);
            OnLobbyStateChanged?.Invoke();
            return true;
        }

        public bool RemoveBotOnHost(TeamId team, int slotIndex)
        {
            if (!HasStateAuthority || slotIndex < 0 || slotIndex >= 3) return false;
            NetworkArray<NetworkLobbySlot> arr = team == TeamId.TeamA ? TeamASlots : TeamBSlots;
            if (!arr[slotIndex].IsOccupied || !arr[slotIndex].IsBot) return false;

            arr.Set(slotIndex, default);
            OnLobbyStateChanged?.Invoke();
            return true;
        }

        public TeamId GetTeamForPlayer(PlayerRef player)
        {
            for (int i = 0; i < 3; i++)
            {
                if (TeamASlots[i].IsOccupied && !TeamASlots[i].IsBot && TeamASlots[i].Player == player)
                    return TeamId.TeamA;
                if (TeamBSlots[i].IsOccupied && !TeamBSlots[i].IsBot && TeamBSlots[i].Player == player)
                    return TeamId.TeamB;
            }
            return TeamId.TeamA;
        }

        public LobbyRoomData ToLobbyRoomData(PlayerRef localPlayer)
        {
            LobbyRoomData data = new LobbyRoomData
            {
                roomId = RoomId.ToString(),
                roomName = RoomName.ToString(),
                hasPassword = HasPassword,
                maxKills = MaxKills > 0 ? MaxKills : 5
            };

            for (int i = 0; i < 3; i++)
            {
                NetworkLobbySlot a = TeamASlots[i];
                data.teamASlots[i].isOccupied = a.IsOccupied;
                data.teamASlots[i].isBot = a.IsBot;
                data.teamASlots[i].isLocalPlayer = a.IsOccupied && !a.IsBot && a.Player == localPlayer;
                data.teamASlots[i].playerName = a.IsOccupied ? a.PlayerName.ToString() : string.Empty;

                NetworkLobbySlot b = TeamBSlots[i];
                data.teamBSlots[i].isOccupied = b.IsOccupied;
                data.teamBSlots[i].isBot = b.IsBot;
                data.teamBSlots[i].isLocalPlayer = b.IsOccupied && !b.IsBot && b.Player == localPlayer;
                data.teamBSlots[i].playerName = b.IsOccupied ? b.PlayerName.ToString() : string.Empty;
            }

            return data;
        }

        private static bool TryPlacePlayer(NetworkArray<NetworkLobbySlot> arr, PlayerRef player, string name)
        {
            int idx = FindFirstEmpty(arr);
            if (idx < 0) return false;
            arr.Set(idx, new NetworkLobbySlot
            {
                IsOccupied = true,
                IsBot = false,
                Player = player,
                PlayerName = name
            });
            return true;
        }

        private static int FindFirstEmpty(NetworkArray<NetworkLobbySlot> arr)
        {
            for (int i = 0; i < 3; i++)
                if (!arr[i].IsOccupied) return i;
            return -1;
        }

        private static int CountOccupied(NetworkArray<NetworkLobbySlot> arr)
        {
            int c = 0;
            for (int i = 0; i < 3; i++)
                if (arr[i].IsOccupied) c++;
            return c;
        }
    }
}
