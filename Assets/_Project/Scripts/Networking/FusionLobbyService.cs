using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Fusion;
using Fusion.Sockets;
using MagicWorld.Core;
using MagicWorld.Lobby;
using MagicWorld.Profile;
using MagicWorld.VoxelWorld;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace MagicWorld.Networking
{
    /// <summary>
    /// Implementação real de ILobbyService usando Photon Fusion 2 (Host Mode):
    /// - Busca de salas online via SessionLobby.ClientServer (OnSessionListUpdated)
    /// - Criação de sala em GameMode.Host com ID de 6 caracteres e SessionProperties
    /// - Entrada por clique ou ID de 6 caracteres com validação de senha
    /// - Sincronização 3x3 via NetworkLobbyState e carga da SampleScene via Runner.LoadScene
    /// - Spawn de VoxelNetworkManager, NetworkWorldSync e NetworkMagePlayer para cada jogador na SampleScene
    /// </summary>
    public sealed class FusionLobbyService : MonoBehaviour, ILobbyService, INetworkRunnerCallbacks
    {
        public static FusionLobbyService Instance { get; private set; }

        private const string PropRoomName = "roomName";
        private const string PropHasPassword = "hasPassword";
        private const string PropPassword = "password";
        private const string PropWorldSeed = "worldSeed";
        private const string PropMaxKills = "maxKills";
        private const string IdChars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

        [Header("Network Prefabs (auto-loaded from Resources/Fusion if null)")]
        [SerializeField] private NetworkObject lobbyStatePrefab;
        [SerializeField] private NetworkObject voxelNetworkManagerPrefab;
        [SerializeField] private NetworkObject worldSyncPrefab;
        [SerializeField] private NetworkObject magePlayerPrefab;
        [SerializeField] private NetworkObject matchManagerPrefab;

        private int _configuredMaxKills = 5;

        private NetworkRunner _runner;
        private readonly List<LobbyRoomData> _availableRooms = new List<LobbyRoomData>();
        private readonly Dictionary<PlayerRef, NetworkObject> _spawnedPlayers = new Dictionary<PlayerRef, NetworkObject>();
        private readonly System.Random _rng = new System.Random();

        private MageProfileData _localProfile;
        private bool _isConnecting;
        private bool _hasSpawnedSceneObjects;

        public event Action OnLobbyUpdated;
        public event Action OnSessionListChanged;
        public event Action<string> OnLobbyError;

        public bool IsConnecting => _isConnecting;
        public bool IsHost => _runner != null && _runner.IsRunning && (_runner.IsSharedModeMasterClient || _runner.IsServer || _runner.GameMode == GameMode.Single);
        public NetworkRunner Runner => _runner;

        public LobbyRoomData CurrentRoom
        {
            get
            {
                if (NetworkLobbyState.Instance != null && _runner != null && _runner.IsRunning)
                    return NetworkLobbyState.Instance.ToLobbyRoomData(_runner.LocalPlayer);
                return null;
            }
        }

        public static FusionLobbyService GetOrCreate()
        {
            if (Instance != null) return Instance;
            GameObject go = new GameObject("FusionLobbyService");
            Instance = go.AddComponent<FusionLobbyService>();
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
            EnsurePrefabsLoaded();
            NetworkLobbyState.OnLobbyStateChanged += HandleLobbyStateChanged;
        }

        private void OnDestroy()
        {
            NetworkLobbyState.OnLobbyStateChanged -= HandleLobbyStateChanged;
            if (Instance == this) Instance = null;
        }

        private void HandleLobbyStateChanged()
        {
            OnLobbyUpdated?.Invoke();
        }

        private void EnsurePrefabsLoaded()
        {
            if (lobbyStatePrefab == null) lobbyStatePrefab = Resources.Load<NetworkObject>("Fusion/NetworkLobbyState");
            if (voxelNetworkManagerPrefab == null) voxelNetworkManagerPrefab = Resources.Load<NetworkObject>("Fusion/VoxelNetworkManager");
            if (worldSyncPrefab == null) worldSyncPrefab = Resources.Load<NetworkObject>("Fusion/NetworkWorldSync");
            if (magePlayerPrefab == null) magePlayerPrefab = Resources.Load<NetworkObject>("Fusion/NetworkMagePlayer");
            if (matchManagerPrefab == null) matchManagerPrefab = Resources.Load<NetworkObject>("Fusion/NetworkMatchManager");
        }

        private NetworkRunner RecreateRunner()
        {
            if (_runner != null)
            {
                _runner.RemoveCallbacks(this);
                Destroy(_runner.gameObject);
                _runner = null;
            }

            GameObject runnerGo = new GameObject("FusionNetworkRunner");
            DontDestroyOnLoad(runnerGo);
            _runner = runnerGo.AddComponent<NetworkRunner>();
            _runner.ProvideInput = true;
            _runner.AddCallbacks(this);
            runnerGo.AddComponent<NetworkSceneManagerDefault>();

            NetworkAuthorityContext.ActiveRunner = _runner;
            _spawnedPlayers.Clear();
            _hasSpawnedSceneObjects = false;
            return _runner;
        }

        public async void ConnectToSessionLobbyAsync()
        {
            if (_isConnecting) return;
            _isConnecting = true;
            try
            {
                NetworkRunner runner = RecreateRunner();
                StartGameResult result = await runner.JoinSessionLobby(SessionLobby.Shared);
                if (!result.Ok)
                {
                    OnLobbyError?.Invoke($"Falha ao conectar ao Lobby Photon: {result.ShutdownReason}");
                }
            }
            catch (Exception ex)
            {
                OnLobbyError?.Invoke($"Erro de conexão: {ex.Message}");
            }
            finally
            {
                _isConnecting = false;
                OnSessionListChanged?.Invoke();
            }
        }

        public LobbyRoomData CreateRoom(string roomName, string password, MageProfileData hostProfile)
        {
            return CreateRoom(roomName, password, hostProfile, 5);
        }

        public LobbyRoomData CreateRoom(string roomNameOrCode, string password, MageProfileData hostProfile, int maxKills)
        {
            _localProfile = hostProfile != null ? hostProfile.Clone() : MageProfileRepository.Load();
            _configuredMaxKills = Mathf.Clamp(maxKills, 1, 50);

            string cleanName = string.IsNullOrWhiteSpace(roomNameOrCode) ? "Arena Arcana" : roomNameOrCode.Trim();
            string cleanPass = string.IsNullOrWhiteSpace(password) ? string.Empty : password.Trim();

            // Se o jogador digitou um nome/código curto (ex: "SALA1" ou "AMIGOS"), usa como SessionName diretamente
            string roomId = BuildRoomCodeFromInput(roomNameOrCode);
            int worldSeed = VoxelWorldManager.FIXED_WORLD_SEED;

            _ = CreateRoomAsync(roomId, cleanName, cleanPass, worldSeed, _configuredMaxKills);

            LobbyRoomData placeholder = new LobbyRoomData
            {
                roomId = roomId,
                roomName = cleanName,
                password = cleanPass,
                hasPassword = !string.IsNullOrEmpty(cleanPass),
                maxKills = _configuredMaxKills
            };
            placeholder.teamASlots[0].isOccupied = true;
            placeholder.teamASlots[0].isLocalPlayer = true;
            placeholder.teamASlots[0].playerName = _localProfile.mageName;
            return placeholder;
        }

        private string BuildRoomCodeFromInput(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return GenerateSixCharRoomId();
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            string trimmed = input.Trim().ToUpperInvariant();
            for (int i = 0; i < trimmed.Length && sb.Length < 12; i++)
            {
                char c = trimmed[i];
                if (char.IsLetterOrDigit(c) || c == '-' || c == '_') sb.Append(c);
            }
            return sb.Length >= 3 ? sb.ToString() : GenerateSixCharRoomId();
        }

        private async Task CreateRoomAsync(string roomId, string roomName, string password, int worldSeed, int maxKills)
        {
            if (_isConnecting) return;
            _isConnecting = true;
            try
            {
                EnsurePrefabsLoaded();
                NetworkRunner runner = RecreateRunner();

                Dictionary<string, SessionProperty> props = new Dictionary<string, SessionProperty>
                {
                    { PropRoomName, roomName },
                    { PropHasPassword, !string.IsNullOrEmpty(password) ? 1 : 0 },
                    { PropPassword, password },
                    { PropWorldSeed, worldSeed },
                    { PropMaxKills, maxKills }
                };

                StartGameResult res = await runner.StartGame(new StartGameArgs
                {
                    GameMode = GameMode.Shared,
                    SessionName = roomId,
                    PlayerCount = 6,
                    SessionProperties = props,
                    SceneManager = runner.GetComponent<NetworkSceneManagerDefault>()
                });

                if (!res.Ok)
                {
                    OnLobbyError?.Invoke($"Erro ao criar sala: {res.ShutdownReason}");
                    return;
                }

                if (lobbyStatePrefab != null && (runner.IsSharedModeMasterClient || NetworkLobbyState.Instance == null))
                {
                    NetworkObject stateObj = runner.Spawn(lobbyStatePrefab, Vector3.zero, Quaternion.identity);
                    NetworkLobbyState lobbyState = stateObj.GetComponent<NetworkLobbyState>();
                    if (lobbyState != null)
                    {
                        lobbyState.InitializeAsHost(roomId, roomName, !string.IsNullOrEmpty(password), worldSeed,
                            runner.LocalPlayer, _localProfile.mageName, maxKills);
                    }
                }
                else
                {
                    Debug.LogError("[FusionLobbyService] Prefab Resources/Fusion/NetworkLobbyState não encontrado!");
                }

                OnLobbyUpdated?.Invoke();
            }
            catch (Exception ex)
            {
                OnLobbyError?.Invoke($"Exceção ao criar sala: {ex.Message}");
            }
            finally
            {
                _isConnecting = false;
            }
        }

        public bool JoinRoomById(string roomId, string password, MageProfileData playerProfile, out string errorMessage)
        {
            errorMessage = null;
            if (string.IsNullOrWhiteSpace(roomId))
            {
                errorMessage = "Digite o ID da sala (6 caracteres).";
                return false;
            }

            string cleanId = roomId.Trim().ToUpperInvariant();
            string cleanPass = (password ?? string.Empty).Trim();

            // Valida senha localmente se a sala estiver na lista recebida do SessionLobby
            LobbyRoomData known = _availableRooms.Find(r => string.Equals(r.roomId, cleanId, StringComparison.OrdinalIgnoreCase));
            if (known != null)
            {
                if (known.hasPassword && !string.Equals(known.password, cleanPass, StringComparison.Ordinal))
                {
                    errorMessage = "Senha incorreta.";
                    return false;
                }
                if (known.TotalPlayers >= 6)
                {
                    errorMessage = "Sala cheia (6/6).";
                    return false;
                }
            }

            _localProfile = playerProfile != null ? playerProfile.Clone() : MageProfileRepository.Load();
            _ = JoinRoomAsync(cleanId);
            return true;
        }

        private async Task JoinRoomAsync(string roomId)
        {
            if (_isConnecting) return;
            _isConnecting = true;
            try
            {
                EnsurePrefabsLoaded();
                NetworkRunner runner = RecreateRunner();
                StartGameResult res = await runner.StartGame(new StartGameArgs
                {
                    GameMode = GameMode.Shared,
                    SessionName = roomId,
                    SceneManager = runner.GetComponent<NetworkSceneManagerDefault>()
                });

                if (!res.Ok)
                {
                    OnLobbyError?.Invoke($"Não foi possível entrar na sala '{roomId}': {res.ShutdownReason}");
                    return;
                }

                // Aguarda NetworkLobbyState replicar e envia o nome do jogador local
                for (int i = 0; i < 40 && NetworkLobbyState.Instance == null; i++)
                    await Task.Delay(50);

                if (NetworkLobbyState.Instance != null)
                {
                    NetworkLobbyState.Instance.RPC_RegisterPlayer(runner.LocalPlayer, _localProfile.mageName);
                }
                OnLobbyUpdated?.Invoke();
            }
            catch (Exception ex)
            {
                OnLobbyError?.Invoke($"Exceção ao entrar na sala: {ex.Message}");
            }
            finally
            {
                _isConnecting = false;
            }
        }

        /// <summary>
        /// Inicia uma sessão local rápida (GameMode.Single) quando a SampleScene é executada diretamente no Editor.
        /// </summary>
        public async Task StartSoloDebugSessionAsync(MageProfileData localProfile)
        {
            _localProfile = localProfile != null ? localProfile.Clone() : MageProfileRepository.Load();
            EnsurePrefabsLoaded();
            NetworkRunner runner = RecreateRunner();

            StartGameResult res = await runner.StartGame(new StartGameArgs
            {
                GameMode = GameMode.Shared,
                SessionName = "SOLO_DEBUG_" + UnityEngine.SystemInfo.deviceUniqueIdentifier.GetHashCode().ToString("X"),
                SceneManager = runner.GetComponent<NetworkSceneManagerDefault>()
            });

            if (!res.Ok)
            {
                // Fallback offline se não houver conexão com a nuvem Photon
                runner = RecreateRunner();
                res = await runner.StartGame(new StartGameArgs
                {
                    GameMode = GameMode.Single,
                    SessionName = "SOLO_DEBUG",
                    SceneManager = runner.GetComponent<NetworkSceneManagerDefault>()
                });
            }

            if (res.Ok)
            {
                SpawnGameplayWorldAndPlayers(runner);
            }
        }

        public IReadOnlyList<LobbyRoomData> GetAvailableRooms() => _availableRooms;

        public async void LeaveRoom()
        {
            if (_runner != null)
            {
                NetworkRunner r = _runner;
                _runner = null;
                NetworkAuthorityContext.ActiveRunner = null;
                await r.Shutdown();
                if (r != null) Destroy(r.gameObject);
            }
            _spawnedPlayers.Clear();
            _hasSpawnedSceneObjects = false;
            OnLobbyUpdated?.Invoke();
        }

        public bool SwitchTeam()
        {
            if (NetworkLobbyState.Instance == null || _runner == null || !_runner.IsRunning) return false;
            NetworkLobbyState.Instance.RPC_RequestSwitchTeam(_runner.LocalPlayer);
            return true;
        }

        public bool AddMockBot(TeamId team, int slotIndex)
        {
            if (!IsHost || NetworkLobbyState.Instance == null) return false;
            return NetworkLobbyState.Instance.AddBotOnHost(team, slotIndex);
        }

        public bool RemoveMockBot(TeamId team, int slotIndex)
        {
            if (!IsHost || NetworkLobbyState.Instance == null) return false;
            return NetworkLobbyState.Instance.RemoveBotOnHost(team, slotIndex);
        }

        public bool CanStartMatch(out string reason)
        {
            LobbyRoomData room = CurrentRoom;
            if (room == null)
            {
                reason = _isConnecting ? "Conectando à sala Photon..." : "Aguardando sincronização da sala...";
                return false;
            }

            if (!IsHost)
            {
                reason = $"Aguardando o Host iniciar a partida ({room.TeamACount}x{room.TeamBCount})...";
                return false;
            }

            if (!room.CanStartBalancedMatch)
            {
                reason = $"Necessário pelo menos 1 jogador na sala (Atual: {room.TotalPlayers}/6).";
                return false;
            }

            reason = $"Pronto para iniciar! ({room.TotalPlayers}/6 jogadores | Meta: {room.maxKills} abates)";
            return true;
        }

        public bool StartMatch(MageProfileData localProfile, out string errorMessage)
        {
            if (!CanStartMatch(out errorMessage)) return false;
            if (_runner == null || !IsHost)
            {
                errorMessage = "Apenas o líder da sala pode iniciar a partida.";
                return false;
            }

            int seed = VoxelWorldManager.FIXED_WORLD_SEED;
            TeamId localTeam = NetworkLobbyState.Instance != null
                ? NetworkLobbyState.Instance.GetTeamForPlayer(_runner.LocalPlayer)
                : TeamId.TeamA;

            MatchSessionBridge.GetOrCreate().SetSession(CurrentRoom, localProfile ?? _localProfile, localTeam, seed);

            if (_runner.SessionInfo.IsValid) _runner.SessionInfo.IsOpen = false;
            _hasSpawnedSceneObjects = false;
            _runner.LoadScene(SceneRef.FromIndex(1), LoadSceneMode.Single);
            return true;
        }

        private string GenerateSixCharRoomId()
        {
            char[] code = new char[6];
            for (int i = 0; i < 6; i++)
                code[i] = IdChars[_rng.Next(IdChars.Length)];
            return new string(code);
        }

        private void SpawnGameplayWorldAndPlayers(NetworkRunner runner)
        {
            if (runner == null || !runner.IsRunning) return;
            EnsurePrefabsLoaded();

            // Garante terreno determinístico (FIXED_WORLD_SEED = 42069) e colliders prontos antes de spawnar!
            if (VoxelWorldManager.Instance != null)
            {
                VoxelWorldManager.Instance.GenerateWorldWithSeed(VoxelWorldManager.FIXED_WORLD_SEED);
            }

            bool isMaster = runner.IsSharedModeMasterClient || runner.IsServer || runner.GameMode == GameMode.Single;
            if (isMaster && !_hasSpawnedSceneObjects)
            {
                _hasSpawnedSceneObjects = true;

                if (VoxelNetworkManager.Instance == null && voxelNetworkManagerPrefab != null)
                {
                    NetworkObject vObj = runner.Spawn(voxelNetworkManagerPrefab, Vector3.zero, Quaternion.identity);
                    vObj.GetComponent<VoxelNetworkManager>()?.InitializeSeedOnHost(VoxelWorldManager.FIXED_WORLD_SEED);
                }

                if (NetworkWorldSync.Instance == null && worldSyncPrefab != null)
                {
                    runner.Spawn(worldSyncPrefab, Vector3.zero, Quaternion.identity);
                }

                int maxKills = NetworkLobbyState.Instance != null && NetworkLobbyState.Instance.MaxKills > 0
                    ? NetworkLobbyState.Instance.MaxKills
                    : _configuredMaxKills;
                if (NetworkMatchManager.Instance == null && matchManagerPrefab != null)
                {
                    NetworkObject mmObj = runner.Spawn(matchManagerPrefab, Vector3.zero, Quaternion.identity);
                    mmObj.GetComponent<NetworkMatchManager>()?.InitializeMatchOnHost(maxKills);
                }
                else if (NetworkMatchManager.Instance != null && NetworkMatchManager.Instance.HasStateAuthority)
                {
                    NetworkMatchManager.Instance.InitializeMatchOnHost(maxKills);
                }

                // Spawna Bots configurados no Lobby (se houver)
                if (NetworkLobbyState.Instance != null)
                {
                    List<Vector3> botSpawns = CollectActivePlayerPositions();
                    LobbyRoomData room = NetworkLobbyState.Instance.ToLobbyRoomData(runner.LocalPlayer);
                    int botSeed = 1;
                    for (int i = 0; i < 3; i++)
                    {
                        if (room.teamASlots[i].isOccupied && room.teamASlots[i].isBot)
                        {
                            Vector3 bPos = FindSafeRandomSpawnPosition(botSpawns, 20f);
                            botSpawns.Add(bPos);
                            MagicWorld.Combat.BotMageController.SpawnBot(room.teamASlots[i].playerName.Replace(" [BOT]", ""), TeamId.TeamA, bPos, botSeed++);
                        }
                        if (room.teamBSlots[i].isOccupied && room.teamBSlots[i].isBot)
                        {
                            Vector3 bPos = FindSafeRandomSpawnPosition(botSpawns, 20f);
                            botSpawns.Add(bPos);
                            MagicWorld.Combat.BotMageController.SpawnBot(room.teamBSlots[i].playerName.Replace(" [BOT]", ""), TeamId.TeamB, bPos, botSeed++);
                        }
                    }
                }
            }

            // Em GameMode.Shared, cada cliente local spawna EXCLUSIVAMENTE o seu próprio avatar (HasStateAuthority = true)!
            SpawnLocalPlayerIfNeeded(runner);
        }

        private void SpawnLocalPlayerIfNeeded(NetworkRunner runner)
        {
            if (runner == null || !runner.IsRunning) return;
            PlayerRef local = runner.LocalPlayer;
            if (local == PlayerRef.None || _spawnedPlayers.ContainsKey(local)) return;
            if (NetworkMagePlayer.LocalPlayer != null) return;

            List<Vector3> occupied = CollectActivePlayerPositions();
            SpawnPlayerFor(runner, local, occupied);
        }

        private void SpawnPlayerFor(NetworkRunner runner, PlayerRef player, List<Vector3> occupiedSpawns = null)
        {
            if (_spawnedPlayers.ContainsKey(player) || magePlayerPrefab == null) return;

            TeamId team = NetworkLobbyState.Instance != null
                ? NetworkLobbyState.Instance.GetTeamForPlayer(player)
                : TeamId.TeamA;

            if (occupiedSpawns == null)
            {
                occupiedSpawns = CollectActivePlayerPositions();
            }

            Vector3 spawnPos = FindSafeRandomSpawnPosition(occupiedSpawns, 26f);
            occupiedSpawns.Add(spawnPos);

            // Olha inicialmente para o centro do mapa (ou direção aleatória se muito perto do centro)
            Vector3 toCenter = new Vector3(-spawnPos.x, 0f, -spawnPos.z);
            Quaternion spawnRot = toCenter.sqrMagnitude > 4f
                ? Quaternion.LookRotation(toCenter.normalized, Vector3.up)
                : Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);

            NetworkObject pObj = runner.Spawn(magePlayerPrefab, spawnPos, spawnRot, player);
            _spawnedPlayers[player] = pObj;

            NetworkCombatant combatant = pObj.GetComponent<NetworkCombatant>();
            if (combatant != null) combatant.InitializeOnHost(team, spawnPos, spawnRot);
        }

        public static List<Vector3> CollectActivePlayerPositions(NetworkMagePlayer exclude = null)
        {
            List<Vector3> list = new List<Vector3>();
            for (int i = 0; i < NetworkMagePlayer.AllPlayers.Count; i++)
            {
                NetworkMagePlayer p = NetworkMagePlayer.AllPlayers[i];
                if (p != null && p != exclude) list.Add(p.transform.position);
            }
            return list;
        }

        public static Vector3 FindSafeRandomSpawnPosition(IReadOnlyList<Vector3> occupiedPositions = null, float minDistance = 26f)
        {
            if (VoxelWorldManager.Instance != null)
            {
                return VoxelWorldManager.Instance.FindSafeRandomSpawnPoint(occupiedPositions, minDistance, 72f);
            }
            return new Vector3(UnityEngine.Random.Range(-18f, 18f), 14f, UnityEngine.Random.Range(-18f, 18f));
        }

        // ==================== INetworkRunnerCallbacks ====================
        public void OnSessionListUpdated(NetworkRunner runner, List<SessionInfo> sessionList)
        {
            _availableRooms.Clear();
            for (int i = 0; i < sessionList.Count; i++)
            {
                SessionInfo s = sessionList[i];
                if (!s.IsVisible) continue;

                string rName = s.Name;
                if (s.Properties != null && s.Properties.TryGetValue(PropRoomName, out SessionProperty pName))
                    rName = (string)pName;

                bool hasPass = false;
                if (s.Properties != null && s.Properties.TryGetValue(PropHasPassword, out SessionProperty pHas))
                    hasPass = (int)pHas != 0;

                string pass = string.Empty;
                if (s.Properties != null && s.Properties.TryGetValue(PropPassword, out SessionProperty pPass))
                    pass = (string)pPass;

                LobbyRoomData room = new LobbyRoomData
                {
                    roomId = s.Name,
                    roomName = string.IsNullOrWhiteSpace(rName) ? s.Name : rName,
                    hasPassword = hasPass,
                    password = pass
                };

                // Preenche contagem para exibição (PlayerCount / MaxPlayers)
                int count = Mathf.Clamp(s.PlayerCount, 0, 6);
                for (int k = 0; k < count; k++)
                {
                    if (k < 3) room.teamASlots[k].isOccupied = true;
                    else room.teamBSlots[k - 3].isOccupied = true;
                }
                _availableRooms.Add(room);
            }

            OnSessionListChanged?.Invoke();
        }

        public void OnPlayerJoined(NetworkRunner runner, PlayerRef player)
        {
            if (IsHost && NetworkLobbyState.Instance != null)
            {
                string defaultName = player == runner.LocalPlayer && _localProfile != null
                    ? _localProfile.mageName
                    : $"Mago {player.PlayerId}";
                NetworkLobbyState.Instance.RegisterPlayerOnHost(player, defaultName);
            }

            // Em GameMode.Shared, cada jogador instancia apenas o próprio avatar quando entra na SampleScene
            if (SceneManager.GetActiveScene().name == "SampleScene" && player == runner.LocalPlayer)
            {
                SpawnGameplayWorldAndPlayers(runner);
            }
        }

        public void OnPlayerLeft(NetworkRunner runner, PlayerRef player)
        {
            if (IsHost && NetworkLobbyState.Instance != null)
            {
                NetworkLobbyState.Instance.RemovePlayerOnHost(player);
            }

            if (_spawnedPlayers.TryGetValue(player, out NetworkObject obj))
            {
                if (obj != null && obj.HasStateAuthority) runner.Despawn(obj);
                _spawnedPlayers.Remove(player);
            }
        }

        public void OnSceneLoadDone(NetworkRunner runner)
        {
            if (SceneManager.GetActiveScene().name == "SampleScene")
            {
                SpawnGameplayWorldAndPlayers(runner);
            }
        }

        public void OnInput(NetworkRunner runner, NetworkInput input)
        {
            NetworkInputData data = new NetworkInputData();
            NetworkMagePlayer localPlayer = NetworkMagePlayer.LocalPlayer;
            if (localPlayer != null)
            {
                data = localPlayer.SampleLocalInput();
            }
            input.Set(data);
        }

        public void OnShutdown(NetworkRunner runner, ShutdownReason shutdownReason)
        {
            if (_runner == runner)
            {
                _runner = null;
                NetworkAuthorityContext.ActiveRunner = null;
            }
            _spawnedPlayers.Clear();
            _hasSpawnedSceneObjects = false;
            if (shutdownReason != ShutdownReason.Ok)
            {
                OnLobbyError?.Invoke($"Desconectado: {shutdownReason}");
            }
        }

        public void OnInputMissing(NetworkRunner runner, PlayerRef player, NetworkInput input) { }
        public void OnConnectedToServer(NetworkRunner runner) { }
        public void OnDisconnectedFromServer(NetworkRunner runner, NetDisconnectReason reason) { }
        public void OnConnectRequest(NetworkRunner runner, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token) { }
        public void OnConnectFailed(NetworkRunner runner, NetAddress remoteAddress, NetConnectFailedReason reason) { }
        public void OnUserSimulationMessage(NetworkRunner runner, SimulationMessagePtr message) { }
        public void OnCustomAuthenticationResponse(NetworkRunner runner, Dictionary<string, object> data) { }
        public void OnHostMigration(NetworkRunner runner, HostMigrationToken hostMigrationToken) { }
        public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, ReadOnlySpan<byte> data){}
        public void OnReliableDataProgress(NetworkRunner runner, PlayerRef player, ReliableKey key, float progress) { }
        public void OnSceneLoadStart(NetworkRunner runner) { }
        public void OnObjectExitAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
        public void OnObjectEnterAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
    }
}
