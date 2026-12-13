using MagicWorld.Networking;
using MagicWorld.Player;
using MagicWorld.Spells.Lua;
using UnityEngine;

namespace MagicWorld.VoxelWorld.Interactive
{
    /// <summary>
    /// Altar de Velocidade (cristal âmbar/dourado):
    /// concede +40% velocidade e +25% altura de pulo por 15s com rastro dourado, apagando por 30s.
    /// </summary>
    public sealed class SpeedAltar : MonoBehaviour
    {
        [SerializeField] private float interactRadius = 2.5f;
        [SerializeField] private float speedMultiplier = 1.40f;
        [SerializeField] private float jumpMultiplier = 1.25f;
        [SerializeField] private float buffDuration = 15.0f;
        [SerializeField] private float rechargeDuration = 30.0f;

        private Transform _crystalTransform;
        private FirstPersonController _playerFpc;
        private bool _isReady = true;
        private float _rechargeTimer;
        private Vector3 _crystalBaseLocalPos;

        public bool IsReady => _isReady;

        public void Initialize(Transform crystalTransform)
        {
            _crystalTransform = crystalTransform;
            if (_crystalTransform != null) _crystalBaseLocalPos = _crystalTransform.localPosition;
        }

        private void Update()
        {
            if (_crystalTransform != null && _isReady)
            {
                _crystalTransform.Rotate(Vector3.up, 75f * Time.deltaTime, Space.Self);
                _crystalTransform.localPosition = _crystalBaseLocalPos + new Vector3(0f, Mathf.Sin(Time.time * 3f) * 0.12f, 0f);
            }

            if (!_isReady)
            {
                _rechargeTimer -= Time.deltaTime;
                if (_rechargeTimer <= 0f)
                {
                    _isReady = true;
                    if (_crystalTransform != null) _crystalTransform.gameObject.SetActive(true);
                }
                return;
            }

            if (NetworkAuthorityContext.IsOnline)
            {
                if (!NetworkAuthorityContext.IsAuthoritative) return;
                for (int i = 0; i < NetworkMagePlayer.AllPlayers.Count; i++)
                {
                    NetworkMagePlayer np = NetworkMagePlayer.AllPlayers[i];
                    if (np == null) continue;
                    if ((np.transform.position - transform.position).sqrMagnitude <= interactRadius * interactRadius)
                    {
                        _isReady = false;
                        _rechargeTimer = rechargeDuration;
                        if (_crystalTransform != null) _crystalTransform.gameObject.SetActive(false);
                        np.ApplySpeedAltarBuff(speedMultiplier, jumpMultiplier, buffDuration);
                        if (NetworkWorldSync.Instance != null)
                            NetworkWorldSync.Instance.RPC_PlaySpeedAltarFeedback(transform.position + Vector3.up * 1.5f);
                        return;
                    }
                }
                return;
            }

            if (_playerFpc == null)
            {
                GameObject p = GameObject.Find("Player");
                if (p != null) _playerFpc = p.GetComponent<FirstPersonController>();
                if (NetworkAuthorityContext.IsOnline)
            {
                if (!NetworkAuthorityContext.IsAuthoritative) return;
                for (int i = 0; i < NetworkMagePlayer.AllPlayers.Count; i++)
                {
                    NetworkMagePlayer np = NetworkMagePlayer.AllPlayers[i];
                    if (np == null) continue;
                    if ((np.transform.position - transform.position).sqrMagnitude <= interactRadius * interactRadius)
                    {
                        _isReady = false;
                        _rechargeTimer = rechargeDuration;
                        if (_crystalTransform != null) _crystalTransform.gameObject.SetActive(false);
                        np.ApplySpeedAltarBuff(speedMultiplier, jumpMultiplier, buffDuration);
                        if (NetworkWorldSync.Instance != null)
                            NetworkWorldSync.Instance.RPC_PlaySpeedAltarFeedback(transform.position + Vector3.up * 1.5f);
                        return;
                    }
                }
                return;
            }

            if (_playerFpc == null) return;
            }

            if ((_playerFpc.transform.position - transform.position).sqrMagnitude <= interactRadius * interactRadius)
            {
                GrantBuff(_playerFpc);
            }
        }

        public void GrantBuff(FirstPersonController target)
        {
            if (!_isReady || target == null) return;
            _isReady = false;
            _rechargeTimer = rechargeDuration;
            if (_crystalTransform != null) _crystalTransform.gameObject.SetActive(false);

            target.ApplySpeedAltarBuff(speedMultiplier, jumpMultiplier, buffDuration);
            VoxelAudioManager.Instance?.PlayAltarBuff(transform.position + Vector3.up * 1.5f);

            // Rastro dourado temporário no Player durante os 15s de buff
            GameObject trail = new GameObject("SpeedAltarTrail");
            trail.transform.SetParent(target.transform, false);
            trail.transform.localPosition = new Vector3(0f, -0.5f, 0f);
            ProceduralShapeFactory.AttachProceduralVfx(trail, "sparks", new Color(1.0f, 0.82f, 0.22f));
            Destroy(trail, buffDuration);

            Debug.Log("[SpeedAltar] Buff de Velocidade (+40% Vel, +25% Pulo) ativo por 15s!");
        }
    }
}
