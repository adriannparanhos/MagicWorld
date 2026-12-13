using MagicWorld.Networking;
using MagicWorld.Player;
using UnityEngine;

namespace MagicWorld.VoxelWorld.Interactive
{
    /// <summary>
    /// Pedestal de Impulso / Corrente de Vento (#2BFF88):
    /// lança o Player ~10-12 blocos para cima preservando o momento horizontal, com cooldown de 0.8s.
    /// </summary>
    public sealed class WindLaunchPad : MonoBehaviour
    {
        [SerializeField] private float triggerRadius = 1.55f;
        [SerializeField] private float launchUpwardVelocity = 23.0f;
        [SerializeField] private float cooldownSeconds = 0.8f;

        private FirstPersonController _playerFpc;
        private float _nextLaunchTime;

        private void Update()
        {
            if (Time.time < _nextLaunchTime) return;

            if (NetworkAuthorityContext.IsOnline)
            {
                if (!NetworkAuthorityContext.IsAuthoritative) return;
                for (int i = 0; i < NetworkMagePlayer.AllPlayers.Count; i++)
                {
                    NetworkMagePlayer np = NetworkMagePlayer.AllPlayers[i];
                    if (np == null) continue;
                    Vector3 d = np.transform.position - transform.position;
                    if (new Vector2(d.x, d.z).magnitude <= triggerRadius && d.y >= -0.3f && d.y <= 1.8f)
                    {
                        _nextLaunchTime = Time.time + cooldownSeconds;
                        np.ApplyExternalVerticalLaunch(launchUpwardVelocity);
                        if (NetworkWorldSync.Instance != null)
                            NetworkWorldSync.Instance.RPC_PlayWindLaunchFeedback(transform.position);
                        else
                            VoxelAudioManager.Instance?.PlayWindLaunch(transform.position);
                        return;
                    }
                }
                return;
            }

            if (_playerFpc == null)
            {
                GameObject p = GameObject.Find("Player");
                if (p != null) _playerFpc = p.GetComponent<FirstPersonController>();
                if (_playerFpc == null) return;
            }

            if (_playerFpc.ExternalMovementOverride) return;

            Vector3 diff = _playerFpc.transform.position - transform.position;
            Vector2 flat = new Vector2(diff.x, diff.z);
            if (flat.magnitude <= triggerRadius && diff.y >= -0.3f && diff.y <= 1.8f)
            {
                _nextLaunchTime = Time.time + cooldownSeconds;
                _playerFpc.ApplyExternalVerticalLaunch(launchUpwardVelocity);
                VoxelAudioManager.Instance?.PlayWindLaunch(transform.position);
            }
        }
    }
}
