using Fusion;
using MagicWorld.VoxelWorld;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace MagicWorld.Networking
{
    /// <summary>
    /// Sincroniza o Ciclo Dia/Noite (NormalizedTimeOfDay controlado pelo Host + atalho N/F8 do Host)
    /// e os efeitos visuais/sonoros dos Props Interativos (Portais, WindLaunchPad, Sinos, Altar de Velocidade).
    /// </summary>
    public sealed class NetworkWorldSync : NetworkBehaviour
    {
        public static NetworkWorldSync Instance { get; private set; }

        [SerializeField] private float cycleDurationSeconds = 240f;

        [Networked] public float NormalizedTimeOfDay { get; set; }

        public override void Spawned()
        {
            Instance = this;
            if (HasStateAuthority)
            {
                NormalizedTimeOfDay = DayNightCycleController.Instance != null
                    ? DayNightCycleController.Instance.TimeOfDay
                    : 0.22f;
            }

            if (DayNightCycleController.Instance != null)
            {
                DayNightCycleController.Instance.IsExternallySynced = true;
                DayNightCycleController.Instance.SetNetworkedTimeOfDay(NormalizedTimeOfDay);
            }
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (DayNightCycleController.Instance != null)
                DayNightCycleController.Instance.IsExternallySynced = false;
            if (Instance == this) Instance = null;
        }

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority) return;

            if (cycleDurationSeconds > 5f)
            {
                NormalizedTimeOfDay = (NormalizedTimeOfDay + Runner.DeltaTime / cycleDurationSeconds) % 1f;
            }
        }

        public override void Render()
        {
            // Atalho de teste N / F8 somente para o Host
            if (HasStateAuthority)
            {
                Keyboard kb = Keyboard.current;
                if (kb != null && (EventSystem.current == null || EventSystem.current.currentSelectedGameObject == null))
                {
                    if (kb.nKey.wasPressedThisFrame || kb.f8Key.wasPressedThisFrame)
                    {
                        bool currentlyNight = NormalizedTimeOfDay >= 0.5f;
                        NormalizedTimeOfDay = currentlyNight ? 0.22f : 0.75f;
                    }
                }
            }

            if (DayNightCycleController.Instance != null)
            {
                DayNightCycleController.Instance.IsExternallySynced = true;
                DayNightCycleController.Instance.SetNetworkedTimeOfDay(NormalizedTimeOfDay);
            }
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        public void RPC_PlayWindLaunchFeedback(Vector3 pos)
        {
            VoxelAudioManager.Instance?.PlayWindLaunch(pos);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        public void RPC_PlayPortalTeleportFeedback(Vector3 entryPos, Vector3 exitPos)
        {
            VoxelAudioManager.Instance?.PlayPortalWarp(entryPos);
            VoxelAudioManager.Instance?.PlayPortalWarp(exitPos);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        public void RPC_PlayChimeFeedback(Vector3 chimePos)
        {
            VoxelAudioManager.Instance?.PlayResonanceChime(chimePos);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        public void RPC_PlaySpeedAltarFeedback(Vector3 altarPos)
        {
            VoxelAudioManager.Instance?.PlayAltarBuff(altarPos);
        }
    }
}
