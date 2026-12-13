using MagicWorld.Audio;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Magic.Voice;
using MagicWorld.Player;
using MagicWorld.Profile;
using MagicWorld.UI;
using MagicWorld.Voice;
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

            // Garante livro de palavras zerado no início de toda partida
            SpellDictionary.Shared.Clear();

            // Garante música ambiente de fantasia e ScoreboardHUD na arena
            if (ArenaMusicManager.Instance == null)
                new GameObject("ArenaMusicManager").AddComponent<ArenaMusicManager>();

            if (ScoreboardHUD.Instance == null)
                new GameObject("ScoreboardHUD").AddComponent<ScoreboardHUD>();

            if (VoiceSpellController.Instance == null)
                new GameObject("VoiceSpellController").AddComponent<VoiceSpellController>();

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

            // Se VoiceSpellRecorder estiver no Player legado, mantém o GameObject ativo apenas como host do gravador
            // e desativa toda física/câmera/movimento/combate/tag do Player legado para não ser alvejado nem duplicar com o NetworkMagePlayer.
            legacyPlayer.tag = "Untagged";

            if (legacyPlayer.GetComponent<VoiceSpellRecorder>() != null)
            {
                CharacterController cc = legacyPlayer.GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;

                Collider col = legacyPlayer.GetComponent<Collider>();
                if (col != null) col.enabled = false;

                HealthComponent hp = legacyPlayer.GetComponent<HealthComponent>();
                if (hp != null) hp.enabled = false;

                CombatantIdentity cid = legacyPlayer.GetComponent<CombatantIdentity>();
                if (cid != null) cid.enabled = false;

                PlayerRespawnController prc = legacyPlayer.GetComponent<PlayerRespawnController>();
                if (prc != null) prc.enabled = false;

                FirstPersonController fpc = legacyPlayer.GetComponent<FirstPersonController>();
                if (fpc != null) fpc.enabled = false;

                PlayerInputHandler pih = legacyPlayer.GetComponent<PlayerInputHandler>();
                if (pih != null) pih.enabled = false;

                PlayerObstacleTraversal pot = legacyPlayer.GetComponent<PlayerObstacleTraversal>();
                if (pot != null) pot.enabled = false;

                PlayerSwimmingController psc = legacyPlayer.GetComponent<PlayerSwimmingController>();
                if (psc != null) psc.enabled = false;

                for (int i = 0; i < legacyPlayer.transform.childCount; i++)
                    legacyPlayer.transform.GetChild(i).gameObject.SetActive(false);
            }
            else
            {
                legacyPlayer.SetActive(false);
            }
        }
    }
}
