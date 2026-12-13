using System.Collections.Generic;
using MagicWorld.ArcaneLanguage;
using MagicWorld.Networking;
using UnityEngine;

namespace MagicWorld.VoxelWorld.Interactive
{
    /// <summary>
    /// Portal Par em blocos: teleporta o Player instantaneamente para a saída do portal parceiro
    /// (ligeiramente à frente do arco) com cooldown individual de 2.5s, partículas e som procedural.
    /// </summary>
    public sealed class LinkedPortal : MonoBehaviour
    {
        [SerializeField] private float triggerRadius = 1.5f;
        [SerializeField] private float cooldownSeconds = 2.5f;

        private LinkedPortal _partner;
        private Color _portalColor = new Color(0.71f, 0.30f, 1.0f);
        private Transform _coreQuad;
        private Transform _playerTransform;
        private CharacterController _playerCc;
        private static float _playerNextPortalTime;
        private static readonly Dictionary<NetworkMagePlayer, float> _netPlayerCooldowns = new Dictionary<NetworkMagePlayer, float>();

        public LinkedPortal Partner => _partner;
        public Vector3 ExitPosition => transform.position + transform.forward * 2.4f + Vector3.up * 1.15f;

        public void Initialize(LinkedPortal partner, Color color, Transform coreQuad)
        {
            _partner = partner;
            _portalColor = color;
            _coreQuad = coreQuad;
        }

        private void Update()
        {
            if (_coreQuad != null)
            {
                float pulse = 1.0f + Mathf.Sin(Time.time * 4.2f) * 0.06f;
                _coreQuad.localScale = new Vector3(1.8f * pulse, 2.7f * pulse, 0.14f);
            }

            if (_partner == null) return;

            if (NetworkAuthorityContext.IsOnline)
            {
                if (!NetworkAuthorityContext.IsAuthoritative) return;
                Vector3 center = transform.position + Vector3.up * 1.5f;
                for (int i = 0; i < NetworkMagePlayer.AllPlayers.Count; i++)
                {
                    NetworkMagePlayer np = NetworkMagePlayer.AllPlayers[i];
                    if (np == null) continue;
                    if (_netPlayerCooldowns.TryGetValue(np, out float nextT) && Time.time < nextT) continue;
                    if ((np.transform.position - center).sqrMagnitude <= triggerRadius * triggerRadius)
                    {
                        _netPlayerCooldowns[np] = Time.time + cooldownSeconds;
                        Vector3 exitPos = _partner.ExitPosition;
                        np.TeleportAuthoritative(exitPos);
                        if (NetworkWorldSync.Instance != null)
                            NetworkWorldSync.Instance.RPC_PlayPortalTeleportFeedback(center, exitPos);
                        else
                        {
                            VoxelAudioManager.Instance?.PlayPortalWarp(center);
                            VoxelAudioManager.Instance?.PlayPortalWarp(exitPos);
                        }
                    }
                }
                return;
            }

            if (Time.time < _playerNextPortalTime) return;

            if (_playerTransform == null)
            {
                GameObject p = GameObject.Find("Player");
                if (p != null)
                {
                    _playerTransform = p.transform;
                    _playerCc = p.GetComponent<CharacterController>();
                }
                if (_playerTransform == null) return;
            }

            Vector3 portalCenter = transform.position + Vector3.up * 1.5f;
            if ((_playerTransform.position - portalCenter).sqrMagnitude <= triggerRadius * triggerRadius)
            {
                TeleportPlayer();
            }
        }

        private void TeleportPlayer()
        {
            _playerNextPortalTime = Time.time + cooldownSeconds;
            Vector3 exitPos = _partner.ExitPosition;

            ArcaneCombatUtils.SpawnBurst(transform.position + Vector3.up * 1.5f, 2.4f, _portalColor, null);
            VoxelAudioManager.Instance?.PlayPortalWarp(transform.position);

            if (_playerCc != null)
            {
                _playerCc.enabled = false;
                _playerTransform.position = exitPos;
                _playerCc.enabled = true;
            }
            else
            {
                _playerTransform.position = exitPos;
            }

            ArcaneCombatUtils.SpawnBurst(exitPos, 2.4f, _portalColor, null);
            VoxelAudioManager.Instance?.PlayPortalWarp(exitPos);
        }
    }
}
