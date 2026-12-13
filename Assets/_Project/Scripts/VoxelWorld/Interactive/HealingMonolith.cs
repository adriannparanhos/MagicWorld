using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Networking;
using UnityEngine;

namespace MagicWorld.VoxelWorld.Interactive
{
    public enum MonolithType
    {
        Mana,
        Health
    }

    /// <summary>
    /// Monólito interativo de Mana (Ciano #22E5FF: +8 MP/s) ou HP (Vermelho Rubi #FF2E4C: +6 HP/s)
    /// dentro de 5.5m, com partículas subindo e som suave contínuo enquanto regenera.
    /// </summary>
    public sealed class HealingMonolith : MonoBehaviour
    {
        [SerializeField] private MonolithType monolithType = MonolithType.Mana;
        [SerializeField] private float effectRadius = 5.5f;
        [SerializeField] private float manaPerSecond = 8f;
        [SerializeField] private float healthPerSecond = 6f;

        private ParticleSystem _risingParticles;
        private AudioSource _humAudioSource;
        private float _scanTimer;
        private CombatantIdentity[] _cachedCombatants;

        public MonolithType Type => monolithType;

        public void Initialize(MonolithType type, ParticleSystem risingParticles)
        {
            monolithType = type;
            _risingParticles = risingParticles;
            if (_risingParticles != null) _risingParticles.Stop();
            Ensure3DHumAudioSource();
        }

        private void Ensure3DHumAudioSource()
        {
            if (_humAudioSource != null) return;
            _humAudioSource = GetComponent<AudioSource>();
            if (_humAudioSource == null) _humAudioSource = gameObject.AddComponent<AudioSource>();
            _humAudioSource.playOnAwake = false;
            _humAudioSource.loop = true;
            _humAudioSource.spatialBlend = 1.0f;
            _humAudioSource.rolloffMode = AudioRolloffMode.Linear;
            _humAudioSource.minDistance = 2.5f;
            _humAudioSource.maxDistance = 12.0f;
            _humAudioSource.volume = 0f;
            _humAudioSource.pitch = monolithType == MonolithType.Mana ? 1.08f : 0.88f;
            if (VoxelAudioManager.Instance != null)
                _humAudioSource.clip = VoxelAudioManager.Instance.MonolithHumClip;
        }

        private void Update()
        {
            _scanTimer -= Time.deltaTime;
            if (_scanTimer <= 0f || _cachedCombatants == null)
            {
                _scanTimer = 0.75f;
                _cachedCombatants = FindObjectsByType<CombatantIdentity>();
            }

            float dt = Time.deltaTime;
            float sqrR = effectRadius * effectRadius;
            bool anyRestored = false;

            for (int i = 0; i < _cachedCombatants.Length; i++)
            {
                CombatantIdentity c = _cachedCombatants[i];
                if (c == null) continue;
                if ((c.transform.position - transform.position).sqrMagnitude > sqrR) continue;

                if (monolithType == MonolithType.Mana)
                {
                    ManaComponent mana = c.GetComponent<ManaComponent>();
                    if (mana != null && mana.CurrentMana < mana.MaxMana - 0.05f)
                    {
                        if (NetworkAuthorityContext.IsAuthoritative)
                            mana.Restore(manaPerSecond * dt);
                        anyRestored = true;
                    }
                }
                else
                {
                    HealthComponent hp = c.GetComponent<HealthComponent>();
                    if (hp != null && hp.CurrentHealth > 0f && hp.CurrentHealth < hp.MaxHealth - 0.05f)
                    {
                        if (NetworkAuthorityContext.IsAuthoritative)
                            hp.Heal(healthPerSecond * dt);
                        anyRestored = true;
                    }
                }
            }

            if (_risingParticles != null)
            {
                if (anyRestored && !_risingParticles.isPlaying) _risingParticles.Play();
                else if (!anyRestored && _risingParticles.isPlaying) _risingParticles.Stop();
            }

            if (anyRestored)
            {
                Ensure3DHumAudioSource();
                if (_humAudioSource != null && _humAudioSource.clip == null && VoxelAudioManager.Instance != null)
                    _humAudioSource.clip = VoxelAudioManager.Instance.MonolithHumClip;

                if (_humAudioSource != null && _humAudioSource.clip != null)
                {
                    if (!_humAudioSource.isPlaying) _humAudioSource.Play();
                    _humAudioSource.volume = Mathf.MoveTowards(_humAudioSource.volume, 0.28f, dt * 1.8f);
                }
            }
            else if (_humAudioSource != null && _humAudioSource.isPlaying)
            {
                _humAudioSource.volume = Mathf.MoveTowards(_humAudioSource.volume, 0f, dt * 3.0f);
                if (_humAudioSource.volume <= 0.005f)
                {
                    _humAudioSource.volume = 0f;
                    _humAudioSource.Stop();
                }
            }
        }
    }
}
