using System.Collections;
using UnityEngine;

namespace MagicWorld.Audio
{
    /// <summary>
    /// Controlador persistente de música ambiente de fantasia para a arena PvP e menus.
    /// Configurado em 2D (spatialBlend = 0f), loop contínuo e volume suave (0.12f)
    /// para não atrapalhar os efeitos das magias nem a comunicação dos jogadores.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ArenaMusicManager : MonoBehaviour
    {
        public static ArenaMusicManager Instance { get; private set; }

        [Header("Fantasy Arena Soundtrack")]
        [SerializeField] private AudioClip musicClip;
        [SerializeField, Range(0f, 1f)] private float musicVolume = 0.12f;

        private AudioSource _audioSource;
        private Coroutine _duckRoutine;

        public AudioClip MusicClip => musicClip;
        public float Volume => _audioSource != null ? _audioSource.volume : musicVolume;
        public bool IsPlaying => _audioSource != null && _audioSource.isPlaying;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

            if (musicClip == null)
            {
                ArenaMusicCatalog catalog = Resources.Load<ArenaMusicCatalog>("Audio/ArenaMusicCatalog");
                if (catalog != null && catalog.defaultArenaTrack != null)
                {
                    musicClip = catalog.defaultArenaTrack;
                    musicVolume = catalog.defaultVolume;
                }
            }

            _audioSource = GetComponent<AudioSource>();
            if (_audioSource == null)
                _audioSource = gameObject.AddComponent<AudioSource>();

            _audioSource.clip = musicClip;
            _audioSource.loop = true;
            _audioSource.playOnAwake = true;
            _audioSource.spatialBlend = 0f; // 2D
            _audioSource.volume = musicVolume;

            if (_audioSource.clip != null && !_audioSource.isPlaying)
            {
                _audioSource.Play();
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void SetVolume(float volume)
        {
            musicVolume = Mathf.Clamp01(volume);
            if (_audioSource != null)
                _audioSource.volume = musicVolume;
        }

        public void SetClipAndPlay(AudioClip clip, float volume = 0.12f)
        {
            musicClip = clip;
            musicVolume = Mathf.Clamp01(volume);
            if (_audioSource == null) return;
            _audioSource.clip = musicClip;
            _audioSource.loop = true;
            _audioSource.spatialBlend = 0f;
            _audioSource.volume = musicVolume;
            if (musicClip != null) _audioSource.Play();
        }

        /// <summary>
        /// Silencia abruptamente a trilha da arena para momentos de terror psicológico (ex: ritual DOOM 6-6-6),
        /// mantendo silêncio absoluto durante o ritual e restaurando suavemente após o clímax.
        /// </summary>
        public void DuckForSeconds(float silenceDuration, float fadeOutSec = 0.14f, float fadeInSec = 1.9f)
        {
            if (_audioSource == null) return;
            if (_duckRoutine != null) StopCoroutine(_duckRoutine);
            _duckRoutine = StartCoroutine(DuckRoutine(Mathf.Max(0.2f, silenceDuration), Mathf.Max(0.02f, fadeOutSec), Mathf.Max(0.15f, fadeInSec)));
        }

        public void CancelDuckAndRestore(float fadeInSec = 1.2f)
        {
            if (_audioSource == null) return;
            if (_duckRoutine != null) StopCoroutine(_duckRoutine);
            _duckRoutine = StartCoroutine(RestoreOnlyRoutine(Mathf.Max(0.15f, fadeInSec)));
        }

        private IEnumerator DuckRoutine(float silenceDuration, float fadeOutSec, float fadeInSec)
        {
            float startVol = _audioSource.volume;
            float t = 0f;
            while (t < fadeOutSec && _audioSource != null)
            {
                t += Time.unscaledDeltaTime;
                _audioSource.volume = Mathf.Lerp(startVol, 0f, Mathf.Clamp01(t / fadeOutSec));
                yield return null;
            }
            if (_audioSource != null) _audioSource.volume = 0f;

            yield return new WaitForSecondsRealtime(silenceDuration);
            yield return RestoreOnlyRoutine(fadeInSec);
        }

        private IEnumerator RestoreOnlyRoutine(float fadeInSec)
        {
            float startVol = _audioSource != null ? _audioSource.volume : 0f;
            float t = 0f;
            while (t < fadeInSec && _audioSource != null)
            {
                t += Time.unscaledDeltaTime;
                _audioSource.volume = Mathf.Lerp(startVol, musicVolume, Mathf.Clamp01(t / fadeInSec));
                yield return null;
            }
            if (_audioSource != null) _audioSource.volume = musicVolume;
            _duckRoutine = null;
        }
    }
}
