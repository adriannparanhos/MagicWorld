using MagicWorld.Audio;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Magic.Voice;
using MagicWorld.Player;
using MagicWorld.Profile;
using MagicWorld.UI;
using UnityEngine;

namespace MagicWorld.Networking
{
    /// <summary>
    /// Garante que iniciar diretamente pela SampleScene no Editor continue 100% jogável:
    /// se não houver NetworkRunner ativo (não veio do Lobby da StartMenuScene),
    /// inicia automaticamente uma sessão local em GameMode.Single via FusionLobbyService.
    /// </summary>
    public sealed class SampleSceneNetworkBootstrap : MonoBehaviour
    {
        private void Start()
        {
            DisableLegacyOfflinePlayer();

            // Garante exatamente 1 AudioListener ativo antes do NetworkMagePlayer spawnar
            EnsureFallbackAudioListener();

            // Garante música ambiente de fantasia e ScoreboardHUD na arena
            if (ArenaMusicManager.Instance == null)
                new GameObject("ArenaMusicManager").AddComponent<ArenaMusicManager>();

            if (ScoreboardHUD.Instance == null)
                new GameObject("ScoreboardHUD").AddComponent<ScoreboardHUD>();

            VoiceSpellController.EnsureInstance();

            if (NetworkAuthorityContext.IsOnline)
            {
                return;
            }

            FusionLobbyService lobby = FusionLobbyService.GetOrCreate();
            _ = lobby.StartSoloDebugSessionAsync(MageProfileRepository.Load());
        }

        private static void DisableLegacyOfflinePlayer()
        {
            GameObject legacyPlayer = GameObject.Find("Player");
            if (legacyPlayer == null || legacyPlayer.GetComponent<NetworkMagePlayer>() != null) return;

            legacyPlayer.tag = "Untagged";
            legacyPlayer.SetActive(false);
        }

        private void EnsureFallbackAudioListener()
        {
            AudioListener[] existing = FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude);
            for (int i = 0; i < existing.Length; i++)
            {
                if (existing[i] != null && existing[i].enabled && existing[i].gameObject.activeInHierarchy)
                    return;
            }
            AudioListener fallback = GetComponent<AudioListener>();
            if (fallback == null) fallback = gameObject.AddComponent<AudioListener>();
            fallback.enabled = true;
        }
    }
}
