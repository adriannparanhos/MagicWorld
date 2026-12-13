using System;
using System.Collections.Generic;
using MagicWorld.Core;
using MagicWorld.Profile;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MagicWorld.Lobby
{
    /// <summary>
    /// Implementação local/mock de ILobbyService com geração de ID único curto (ex: MW-7K9P),
    /// salas simuladas para o buscador, controle de senha, bots para teste e validação estrita 1x1/2x2/3x3.
    /// </summary>
    public sealed class MockLobbyService : ILobbyService
    {
        private static readonly string[] BotNames =
        {
            "Mago Ignis", "Bruxa Luna", "Arquimago Sol", "Aprendiz Kael", "Sábia Lyra", "Feiticeiro Orin"
        };

        private const string IdChars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

        private readonly List<LobbyRoomData> _rooms = new List<LobbyRoomData>();
        private readonly System.Random _rng = new System.Random();
        private LobbyRoomData _currentRoom;
        private int _botCounter;

        public LobbyRoomData CurrentRoom => _currentRoom;

        public MockLobbyService()
        {
            SeedMockRooms();
        }

        public LobbyRoomData CreateRoom(string roomName, string password, MageProfileData hostProfile)
        {
            string cleanName = string.IsNullOrWhiteSpace(roomName) ? "Arena Arcana" : roomName.Trim();
            string cleanPass = string.IsNullOrWhiteSpace(password) ? string.Empty : password.Trim();

            LobbyRoomData room = new LobbyRoomData
            {
                roomId = GenerateUniqueRoomId(),
                roomName = cleanName,
                password = cleanPass,
                hasPassword = !string.IsNullOrEmpty(cleanPass)
            };

            string hostName = hostProfile != null && !string.IsNullOrWhiteSpace(hostProfile.mageName)
                ? hostProfile.mageName
                : "Aprendiz";

            room.teamASlots[0].isOccupied = true;
            room.teamASlots[0].isLocalPlayer = true;
            room.teamASlots[0].playerName = hostName;

            _rooms.Insert(0, room);
            _currentRoom = room;
            return room;
        }

        public bool JoinRoomById(string roomId, string password, MageProfileData playerProfile, out string errorMessage)
        {
            errorMessage = null;
            if (string.IsNullOrWhiteSpace(roomId))
            {
                errorMessage = "Digite um ID de sala válido.";
                return false;
            }

            string key = roomId.Trim().ToUpperInvariant();
            LobbyRoomData target = _rooms.Find(r => string.Equals(r.roomId, key, StringComparison.OrdinalIgnoreCase));
            if (target == null)
            {
                errorMessage = $"Sala '{key}' não encontrada.";
                return false;
            }

            if (target.hasPassword && !string.Equals(target.password, (password ?? string.Empty).Trim(), StringComparison.Ordinal))
            {
                errorMessage = "Senha incorreta.";
                return false;
            }

            if (target.TotalPlayers >= 6)
            {
                errorMessage = "Sala cheia (6/6).";
                return false;
            }

            // Coloca o jogador no time com menos jogadores para manter equilíbrio
            LobbySlotData[] preferred = target.TeamACount <= target.TeamBCount ? target.teamASlots : target.teamBSlots;
            LobbySlotData[] fallback = preferred == target.teamASlots ? target.teamBSlots : target.teamASlots;
            LobbySlotData slot = FindFirstEmpty(preferred) ?? FindFirstEmpty(fallback);
            if (slot == null)
            {
                errorMessage = "Sem vagas disponíveis.";
                return false;
            }

            ClearLocalPlayerFromRoom(target);
            slot.isOccupied = true;
            slot.isBot = false;
            slot.isLocalPlayer = true;
            slot.playerName = playerProfile != null ? playerProfile.mageName : "Aprendiz";

            _currentRoom = target;
            return true;
        }

        public IReadOnlyList<LobbyRoomData> GetAvailableRooms() => _rooms;

        public void LeaveRoom()
        {
            if (_currentRoom == null) return;
            ClearLocalPlayerFromRoom(_currentRoom);
            if (_currentRoom.TotalPlayers == 0) _rooms.Remove(_currentRoom);
            _currentRoom = null;
        }

        public bool SwitchTeam()
        {
            if (_currentRoom == null) return false;

            LobbySlotData currentSlot = null;
            bool inTeamA = false;
            for (int i = 0; i < 3; i++)
            {
                if (_currentRoom.teamASlots[i].isLocalPlayer) { currentSlot = _currentRoom.teamASlots[i]; inTeamA = true; break; }
                if (_currentRoom.teamBSlots[i].isLocalPlayer) { currentSlot = _currentRoom.teamBSlots[i]; inTeamA = false; break; }
            }

            if (currentSlot == null) return false;
            LobbySlotData targetSlot = FindFirstEmpty(inTeamA ? _currentRoom.teamBSlots : _currentRoom.teamASlots);
            if (targetSlot == null) return false;

            string pName = currentSlot.playerName;
            currentSlot.Clear();
            targetSlot.isOccupied = true;
            targetSlot.isBot = false;
            targetSlot.isLocalPlayer = true;
            targetSlot.playerName = pName;
            return true;
        }

        public bool AddMockBot(TeamId team, int slotIndex)
        {
            if (_currentRoom == null || slotIndex < 0 || slotIndex >= 3) return false;
            LobbySlotData[] slots = team == TeamId.TeamA ? _currentRoom.teamASlots : _currentRoom.teamBSlots;
            if (slots[slotIndex].isOccupied) return false;

            slots[slotIndex].isOccupied = true;
            slots[slotIndex].isBot = true;
            slots[slotIndex].isLocalPlayer = false;
            slots[slotIndex].playerName = BotNames[(_botCounter++) % BotNames.Length] + " [BOT]";
            return true;
        }

        public bool RemoveMockBot(TeamId team, int slotIndex)
        {
            if (_currentRoom == null || slotIndex < 0 || slotIndex >= 3) return false;
            LobbySlotData[] slots = team == TeamId.TeamA ? _currentRoom.teamASlots : _currentRoom.teamBSlots;
            if (!slots[slotIndex].isOccupied || !slots[slotIndex].isBot) return false;

            slots[slotIndex].Clear();
            return true;
        }

        public bool CanStartMatch(out string reason)
        {
            if (_currentRoom == null)
            {
                reason = "Nenhuma sala ativa.";
                return false;
            }

            if (!_currentRoom.CanStartBalancedMatch)
            {
                reason = $"Necessário 1x1, 2x2 ou 3x3 equilibrado para iniciar (Atual: {_currentRoom.TeamACount}x{_currentRoom.TeamBCount}).";
                return false;
            }

            reason = $"Pronto para iniciar ({_currentRoom.TeamACount}x{_currentRoom.TeamBCount})!";
            return true;
        }

        public bool StartMatch(MageProfileData localProfile, out string errorMessage)
        {
            if (!CanStartMatch(out errorMessage)) return false;

            TeamId localTeam = TeamId.TeamA;
            for (int i = 0; i < 3; i++)
                if (_currentRoom.teamBSlots[i].isLocalPlayer) { localTeam = TeamId.TeamB; break; }

            MatchSessionBridge bridge = MatchSessionBridge.GetOrCreate();
            bridge.SetSession(_currentRoom, localProfile ?? MageProfileRepository.Load(), localTeam);
            SceneManager.LoadScene("SampleScene");
            return true;
        }

        private string GenerateUniqueRoomId()
        {
            for (int attempt = 0; attempt < 30; attempt++)
            {
                char[] code = new char[4];
                for (int i = 0; i < 4; i++) code[i] = IdChars[_rng.Next(IdChars.Length)];
                string candidate = "MW-" + new string(code);
                if (!_rooms.Exists(r => r.roomId == candidate)) return candidate;
            }
            return "MW-9999";
        }

        private void SeedMockRooms()
        {
            _rooms.Clear();
            _rooms.Add(CreateMockRoom("MW-7K9P", "Vale dos Cristais 3v3", "", 2, 2));
            _rooms.Add(CreateMockRoom("MW-4X2A", "Duelo de Aprendizes 1v1", "", 1, 0));
            _rooms.Add(CreateMockRoom("MW-8R5Q", "Torneio Privado", "1234", 2, 1));
            _rooms.Add(CreateMockRoom("MW-3M8Z", "Noite Mágica Livre", "", 1, 1));
        }

        private LobbyRoomData CreateMockRoom(string id, string name, string pass, int countA, int countB)
        {
            LobbyRoomData r = new LobbyRoomData
            {
                roomId = id,
                roomName = name,
                password = pass,
                hasPassword = !string.IsNullOrEmpty(pass)
            };

            for (int i = 0; i < countA && i < 3; i++)
            {
                r.teamASlots[i].isOccupied = true;
                r.teamASlots[i].isBot = true;
                r.teamASlots[i].playerName = BotNames[(_botCounter++) % BotNames.Length];
            }
            for (int i = 0; i < countB && i < 3; i++)
            {
                r.teamBSlots[i].isOccupied = true;
                r.teamBSlots[i].isBot = true;
                r.teamBSlots[i].playerName = BotNames[(_botCounter++) % BotNames.Length];
            }
            return r;
        }

        private static LobbySlotData FindFirstEmpty(LobbySlotData[] slots)
        {
            for (int i = 0; i < slots.Length; i++)
                if (!slots[i].isOccupied) return slots[i];
            return null;
        }

        private static void ClearLocalPlayerFromRoom(LobbyRoomData room)
        {
            for (int i = 0; i < 3; i++)
            {
                if (room.teamASlots[i].isLocalPlayer) room.teamASlots[i].Clear();
                if (room.teamBSlots[i].isLocalPlayer) room.teamBSlots[i].Clear();
            }
        }
    }
}
