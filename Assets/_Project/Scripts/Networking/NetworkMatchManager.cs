using System;
using System.Collections.Generic;
using Fusion;
using MagicWorld.Combat;
using MagicWorld.Magic.Voice;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MagicWorld.Networking
{
    public struct NetworkPlayerScore : INetworkStruct
    {
        public NetworkBool IsActive;
        public NetworkBool IsBot;
        public NetworkString<_32> CombatantId;
        public NetworkString<_32> DisplayName;
        public int Kills;
        public int Deaths;
    }

    public struct ScoreboardEntry
    {
        public PlayerRef PlayerRef;
        public string CombatantId;
        public string DisplayName;
        public int Kills;
        public int Deaths;
        public bool IsBot;
    }

    /// <summary>
    /// Gerenciador de partida Deathmatch PvP (Photon Fusion 2 Shared Mode):
    /// - Indexa abates e mortes de jogadores humanos por PlayerRef (NetworkDictionary<PlayerRef, int>),
    ///   lendo o nome exibido diretamente do NetworkMagePlayer.PlayerName correspondente (suporta nomes repetidos sem colisão!).
    /// - Mantém suporte adicional para Bots em Scores.
    /// - Zera o SpellDictionary em memória ao encerrar, reiniciar ou voltar ao MainMenu.
    /// </summary>
    public sealed class NetworkMatchManager : NetworkBehaviour
    {
        public const int MaxTrackedCombatants = 12;

        public static NetworkMatchManager Instance { get; private set; }
        public static event Action OnScoreboardChanged;
        public static event Action<string, int> OnMatchEndedEvent;

        [Networked] public int MaxKills { get; set; }
        [Networked] public NetworkBool IsMatchEnded { get; set; }
        [Networked] public NetworkString<_32> WinnerName { get; set; }
        [Networked] public int WinnerKills { get; set; }

        // Placar oficial de jogadores indexado por PlayerRef (isolado mesmo com nomes idênticos)
        [Networked, Capacity(MaxTrackedCombatants)] public NetworkDictionary<PlayerRef, int> PlayerKills => default;
        [Networked, Capacity(MaxTrackedCombatants)] public NetworkDictionary<PlayerRef, int> PlayerDeaths => default;

        // Suporte a Bots (não possuem PlayerRef)
        [Networked, Capacity(6)] public NetworkArray<NetworkPlayerScore> BotScores => default;

        private ChangeDetector _changes;
        private bool _lastEndedState;

        public override void Spawned()
        {
            Instance = this;
            _changes = GetChangeDetector(ChangeDetector.Source.SimulationState);

            if (HasStateAuthority && MaxKills <= 0)
            {
                int configured = NetworkLobbyState.Instance != null && NetworkLobbyState.Instance.MaxKills > 0
                    ? NetworkLobbyState.Instance.MaxKills
                    : 5;
                MaxKills = Mathf.Clamp(configured, 1, 50);
                IsMatchEnded = false;
            }

            OnScoreboardChanged?.Invoke();
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (Instance == this) Instance = null;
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

            if (changed)
            {
                OnScoreboardChanged?.Invoke();
                if ((bool)IsMatchEnded && !_lastEndedState)
                {
                    _lastEndedState = true;
                    SpellDictionary.Shared.Clear();
                    OnMatchEndedEvent?.Invoke(WinnerName.ToString(), WinnerKills);
                }
                else if (!(bool)IsMatchEnded && _lastEndedState)
                {
                    _lastEndedState = false;
                }
            }
        }

        public void InitializeMatchOnHost(int maxKills)
        {
            if (!HasStateAuthority) return;
            MaxKills = Mathf.Clamp(maxKills, 1, 50);
            IsMatchEnded = false;
            WinnerName = default;
            WinnerKills = 0;
            _lastEndedState = false;

            PlayerKills.Clear();
            PlayerDeaths.Clear();
            for (int i = 0; i < BotScores.Length; i++)
                BotScores.Set(i, default);

            OnScoreboardChanged?.Invoke();
        }

        public void RequestRegisterPlayer(PlayerRef playerRef)
        {
            if (playerRef == PlayerRef.None) return;
            if (HasStateAuthority)
                RegisterPlayerOnAuthority(playerRef);
            else if (Object != null && Object.IsValid)
                RPC_RegisterPlayer(playerRef);
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void RPC_RegisterPlayer(PlayerRef playerRef)
        {
            RegisterPlayerOnAuthority(playerRef);
        }

        private void RegisterPlayerOnAuthority(PlayerRef playerRef)
        {
            if (!HasStateAuthority || playerRef == PlayerRef.None) return;
            if (!PlayerKills.ContainsKey(playerRef))
                PlayerKills.Add(playerRef, 0);
            if (!PlayerDeaths.ContainsKey(playerRef))
                PlayerDeaths.Add(playerRef, 0);
            OnScoreboardChanged?.Invoke();
        }

        // Compatibilidade para Bots e chamadas legadas
        public void RequestRegisterCombatant(string combatantId, string displayName, bool isBot = false)
        {
            if (TryParsePlayerRef(combatantId, out PlayerRef pr))
            {
                RequestRegisterPlayer(pr);
                return;
            }
            if (!isBot) return;
            if (HasStateAuthority) RegisterBotOnAuthority(combatantId, displayName);
            else if (Object != null && Object.IsValid) RPC_RegisterBot(combatantId, displayName ?? combatantId);
        }

        public void RegisterCombatantOnHost(string combatantId, string displayName, bool isBot = false)
        {
            RequestRegisterCombatant(combatantId, displayName, isBot);
        }

        public void UpdateCombatantNameOnHost(string combatantId, string displayName)
        {
            // Nomes humanos agora são lidos diretamente de NetworkMagePlayer.PlayerName!
            OnScoreboardChanged?.Invoke();
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void RPC_RegisterBot(NetworkString<_32> botId, NetworkString<_32> displayName)
        {
            RegisterBotOnAuthority(botId.ToString(), displayName.ToString());
        }

        private void RegisterBotOnAuthority(string botId, string displayName)
        {
            if (!HasStateAuthority || string.IsNullOrWhiteSpace(botId)) return;
            for (int i = 0; i < BotScores.Length; i++)
            {
                NetworkPlayerScore s = BotScores[i];
                if (s.IsActive && s.CombatantId.ToString() == botId)
                {
                    s.DisplayName = displayName;
                    BotScores.Set(i, s);
                    OnScoreboardChanged?.Invoke();
                    return;
                }
            }
            for (int i = 0; i < BotScores.Length; i++)
            {
                if (!BotScores[i].IsActive)
                {
                    BotScores.Set(i, new NetworkPlayerScore
                    {
                        IsActive = true,
                        IsBot = true,
                        CombatantId = botId,
                        DisplayName = displayName,
                        Kills = 0,
                        Deaths = 0
                    });
                    OnScoreboardChanged?.Invoke();
                    return;
                }
            }
        }

        public void RequestRecordKill(string attackerId, string victimId)
        {
            if (Object != null && Object.IsValid && Runner != null && Runner.IsRunning)
            {
                RPC_ReportKill(attackerId ?? string.Empty, victimId ?? string.Empty);
            }
            else if (HasStateAuthority)
            {
                RecordKillOnHost(attackerId, victimId);
            }
        }

        [Rpc(RpcSources.All, RpcTargets.All)]
        public void RPC_ReportKill(NetworkString<_32> attackerId, NetworkString<_32> victimId)
        {
            if (HasStateAuthority)
            {
                RecordKillOnHost(attackerId.ToString(), victimId.ToString());
            }
            OnScoreboardChanged?.Invoke();
        }

        public void RecordKillOnHost(string attackerId, string victimId)
        {
            if (!HasStateAuthority || IsMatchEnded) return;

            // 1. Incrementa morte da vítima
            if (TryParsePlayerRef(victimId, out PlayerRef victimRef))
            {
                int prevD = PlayerDeaths.ContainsKey(victimRef) ? PlayerDeaths[victimRef] : 0;
                PlayerDeaths.Set(victimRef, prevD + 1);
            }
            else if (!string.IsNullOrWhiteSpace(victimId))
            {
                for (int i = 0; i < BotScores.Length; i++)
                {
                    NetworkPlayerScore b = BotScores[i];
                    if (b.IsActive && b.CombatantId.ToString() == victimId)
                    {
                        b.Deaths++;
                        BotScores.Set(i, b);
                        break;
                    }
                }
            }

            // 2. Ignora suicídio / auto-dano / World
            if (string.IsNullOrWhiteSpace(attackerId) || attackerId == victimId || attackerId == "World")
            {
                OnScoreboardChanged?.Invoke();
                return;
            }

            // 3. Incrementa Kill do atacante (PlayerRef ou Bot)
            int newKills = 0;
            string winnerDisplay = attackerId;

            if (TryParsePlayerRef(attackerId, out PlayerRef attackerRef))
            {
                int prevK = PlayerKills.ContainsKey(attackerRef) ? PlayerKills[attackerRef] : 0;
                newKills = prevK + 1;
                PlayerKills.Set(attackerRef, newKills);
                if (!PlayerDeaths.ContainsKey(attackerRef)) PlayerDeaths.Add(attackerRef, 0);
                winnerDisplay = ResolvePlayerDisplayName(attackerRef);
            }
            else
            {
                int botIdx = -1;
                for (int i = 0; i < BotScores.Length; i++)
                {
                    if (BotScores[i].IsActive && BotScores[i].CombatantId.ToString() == attackerId)
                    {
                        botIdx = i;
                        break;
                    }
                }
                if (botIdx < 0)
                {
                    RegisterBotOnAuthority(attackerId, attackerId);
                    for (int i = 0; i < BotScores.Length; i++)
                        if (BotScores[i].IsActive && BotScores[i].CombatantId.ToString() == attackerId) { botIdx = i; break; }
                }
                if (botIdx >= 0)
                {
                    NetworkPlayerScore b = BotScores[botIdx];
                    b.Kills++;
                    newKills = b.Kills;
                    winnerDisplay = b.DisplayName.ToString();
                    BotScores.Set(botIdx, b);
                }
            }

            Debug.Log($"[NetworkMatchManager] ABATE! {winnerDisplay} ({attackerId}) eliminou {victimId} -> {newKills}/{MaxKills} Kills");

            if (newKills >= Mathf.Max(1, MaxKills))
            {
                IsMatchEnded = true;
                WinnerName = winnerDisplay;
                WinnerKills = newKills;
                _lastEndedState = true;
                Debug.Log($"[NetworkMatchManager] FIM DE PARTIDA! Vencedor: {WinnerName} ({WinnerKills} abates)");
                RPC_NotifyMatchEnded(WinnerName, WinnerKills);
            }

            OnScoreboardChanged?.Invoke();
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_NotifyMatchEnded(NetworkString<_32> winnerName, int winnerKills)
        {
            // Zera o livro de palavras local ao encerrar a partida!
            SpellDictionary.Shared.Clear();
            OnScoreboardChanged?.Invoke();
            OnMatchEndedEvent?.Invoke(winnerName.ToString(), winnerKills);
        }

        public void RestartMatchOnHost()
        {
            if (!HasStateAuthority) return;

            IsMatchEnded = false;
            WinnerName = default;
            WinnerKills = 0;
            _lastEndedState = false;

            // Zera abates/mortes mantendo todos os PlayerRefs registrados
            List<PlayerRef> keys = new List<PlayerRef>();
            foreach (var kvp in PlayerKills) keys.Add(kvp.Key);
            for (int i = 0; i < keys.Count; i++)
            {
                PlayerKills.Set(keys[i], 0);
                PlayerDeaths.Set(keys[i], 0);
            }

            for (int i = 0; i < BotScores.Length; i++)
            {
                NetworkPlayerScore b = BotScores[i];
                if (b.IsActive)
                {
                    b.Kills = 0;
                    b.Deaths = 0;
                    BotScores.Set(i, b);
                }
            }

            // Respawna bots locais
            List<Vector3> occupied = new List<Vector3>();
            BotMageController[] bots = FindObjectsByType<BotMageController>();
            for (int i = 0; i < bots.Length; i++)
            {
                if (bots[i] == null) continue;
                Vector3 pos = FusionLobbyService.FindSafeRandomSpawnPosition(occupied, 20f);
                occupied.Add(pos);
                bots[i].ForceRespawnAt(pos);
            }

            RPC_NotifyMatchRestarted();
            OnScoreboardChanged?.Invoke();
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_NotifyMatchRestarted()
        {
            // Zera o livro de palavras local ao reiniciar a partida!
            SpellDictionary.Shared.Clear();

            if (NetworkMagePlayer.LocalPlayer != null)
            {
                NetworkCombatant localC = NetworkMagePlayer.LocalPlayer.GetComponent<NetworkCombatant>();
                if (localC != null && localC.HasStateAuthority)
                {
                    var occ = FusionLobbyService.CollectActivePlayerPositions(NetworkMagePlayer.LocalPlayer);
                    Vector3 pos = FusionLobbyService.FindSafeRandomSpawnPosition(occ, 22f);
                    localC.ForceRespawnAtOnHost(pos);
                }

                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                NetworkMagePlayer.LocalPlayer.RestoreControlFromUI(0.15f);
            }
            OnScoreboardChanged?.Invoke();
        }

        public List<ScoreboardEntry> GetSortedScores()
        {
            List<ScoreboardEntry> list = new List<ScoreboardEntry>(MaxTrackedCombatants);
            if (Object == null || !Object.IsValid) return list;

            // 1. Jogadores humanos indexados exclusivamente por PlayerRef (lendo PlayerName do NetworkMagePlayer!)
            foreach (var kvp in PlayerKills)
            {
                PlayerRef pr = kvp.Key;
                int kills = kvp.Value;
                int deaths = PlayerDeaths.ContainsKey(pr) ? PlayerDeaths[pr] : 0;
                list.Add(new ScoreboardEntry
                {
                    PlayerRef = pr,
                    CombatantId = $"Player_{pr.PlayerId}",
                    DisplayName = ResolvePlayerDisplayName(pr),
                    Kills = kills,
                    Deaths = deaths,
                    IsBot = false
                });
            }

            // 2. Bots
            for (int i = 0; i < BotScores.Length; i++)
            {
                NetworkPlayerScore b = BotScores[i];
                if (!b.IsActive) continue;
                list.Add(new ScoreboardEntry
                {
                    PlayerRef = PlayerRef.None,
                    CombatantId = b.CombatantId.ToString(),
                    DisplayName = b.DisplayName.ToString(),
                    Kills = b.Kills,
                    Deaths = b.Deaths,
                    IsBot = true
                });
            }

            list.Sort((a, b) =>
            {
                int cmp = b.Kills.CompareTo(a.Kills);
                if (cmp != 0) return cmp;
                return a.Deaths.CompareTo(b.Deaths);
            });
            return list;
        }

        public static string ResolvePlayerDisplayName(PlayerRef pr)
        {
            for (int i = 0; i < NetworkMagePlayer.AllPlayers.Count; i++)
            {
                NetworkMagePlayer p = NetworkMagePlayer.AllPlayers[i];
                if (p == null || p.Object == null || !p.Object.IsValid) continue;
                PlayerRef ownerRef = p.Object.StateAuthority != PlayerRef.None ? p.Object.StateAuthority : p.Object.InputAuthority;
                if (ownerRef == pr)
                {
                    string n = !string.IsNullOrWhiteSpace(p.PlayerName.ToString()) ? p.PlayerName.ToString() : p.NetMageName.ToString();
                    if (!string.IsNullOrWhiteSpace(n)) return n;
                }
            }
            return $"Mago {pr.PlayerId}";
        }

        public static bool TryParsePlayerRef(string combatantId, out PlayerRef playerRef)
        {
            playerRef = PlayerRef.None;
            if (string.IsNullOrWhiteSpace(combatantId)) return false;
            if (combatantId.StartsWith("Player_") && int.TryParse(combatantId.Substring(7), out int pid))
            {
                playerRef = PlayerRef.FromEncoded(pid);
                return playerRef != PlayerRef.None;
            }
            return false;
        }

        public static void ReturnToStartMenu()
        {
            // Zera o livro de palavras local ao voltar ao MainMenu!
            SpellDictionary.Shared.Clear();

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (FusionLobbyService.Instance != null)
                FusionLobbyService.Instance.LeaveRoom();
            SceneManager.LoadScene(0);
        }
    }
}
