using System.Collections;
using MagicWorld.Core;
using MagicWorld.Networking;
using UnityEngine;

namespace MagicWorld.VoxelWorld.Interactive
{
    /// <summary>
    /// Sino / Cristal de Ressonância: quando qualquer combatente passa a menos de 6.5m,
    /// pisca intensamente, emite um anel de luz expansivo subindo e toca um sino cristalino alto em 3D (alerta de emboscada).
    /// </summary>
    public sealed class ResonanceChime : MonoBehaviour
    {
        [SerializeField] private float detectRadius = 6.5f;
        [SerializeField] private float cooldownSeconds = 8.0f;

        private Renderer _crystalRenderer;
        private float _nextTriggerTime;
        private float _scanTimer;
        private CombatantIdentity[] _combatants;
        private Color _baseEmission = new Color(0.20f, 0.85f, 1.0f);

        public void Initialize(Renderer crystalRenderer)
        {
            _crystalRenderer = crystalRenderer;
        }

        private void Update()
        {
            if (Time.time < _nextTriggerTime) return;

            _scanTimer -= Time.deltaTime;
            if (_scanTimer <= 0f || _combatants == null)
            {
                _scanTimer = 0.25f;
                _combatants = FindObjectsByType<CombatantIdentity>();
            }

            float sqrR = detectRadius * detectRadius;
            for (int i = 0; i < _combatants.Length; i++)
            {
                CombatantIdentity c = _combatants[i];
                if (c == null) continue;
                if ((c.transform.position - transform.position).sqrMagnitude <= sqrR)
                {
                    TriggerChime();
                    return;
                }
            }
        }

        private void TriggerChime()
        {
            _nextTriggerTime = Time.time + cooldownSeconds;
            if (NetworkAuthorityContext.IsOnline && NetworkAuthorityContext.IsAuthoritative && NetworkWorldSync.Instance != null)
                NetworkWorldSync.Instance.RPC_PlayChimeFeedback(transform.position + Vector3.up * 1.8f);
            else if (!NetworkAuthorityContext.IsOnline)
                VoxelAudioManager.Instance?.PlayResonanceChime(transform.position + Vector3.up * 1.8f);
            StartCoroutine(PulseAndRingRoutine());
        }

        private IEnumerator PulseAndRingRoutine()
        {
            // Anel visual expansivo subindo no ar como alerta de emboscada!
            GameObject ringGo = new GameObject("ChimeAlertRing");
            ringGo.transform.position = transform.position + Vector3.up * 1.8f;
            LineRenderer lr = ringGo.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            lr.positionCount = 24;
            lr.startWidth = 0.16f;
            lr.endWidth = 0.16f;
            lr.material = new Material(Shader.Find("Sprites/Default"));
            lr.startColor = new Color(0.55f, 0.96f, 1.0f, 1f);
            lr.endColor = new Color(0.55f, 0.96f, 1.0f, 1f);

            float elapsed = 0f;
            const float dur = 1.2f;
            while (elapsed < dur)
            {
                elapsed += Time.deltaTime;
                float t = elapsed / dur;
                float r = Mathf.Lerp(0.6f, 7.5f, t);
                ringGo.transform.position = transform.position + Vector3.up * (1.8f + t * 3.5f);

                for (int i = 0; i < 24; i++)
                {
                    float a = i * (Mathf.PI * 2f / 24f);
                    lr.SetPosition(i, new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r));
                }

                Color fadeCol = new Color(0.55f, 0.96f, 1.0f, 1f - t);
                lr.startColor = fadeCol;
                lr.endColor = fadeCol;

                if (_crystalRenderer != null && _crystalRenderer.material != null && _crystalRenderer.material.HasProperty("_EmissionColor"))
                {
                    float flash = Mathf.Lerp(4.2f, 1.0f, t);
                    _crystalRenderer.material.SetColor("_EmissionColor", _baseEmission * flash);
                }

                yield return null;
            }

            Destroy(ringGo);
        }
    }
}
