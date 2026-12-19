using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace MagicWorld.Infrastructure.Audio
{
    /// <summary>
    /// Serviço profissional de Pool de Áudio (zero AudioSource.PlayClipAtPoint / zero GC em combate PvP):
    /// - Pool de AudioSources reutilizáveis para som 3D espacial (Logarithmic 3m..35m) e 2D local.
    /// - Variação nativa de pitch (minPitch..maxPitch) para evitar fadiga auditiva.
    /// - Suporte a Loops anexados a entidades com fade-out suave ao encerrar.
    /// </summary>
    public sealed class AudioPoolService : MonoBehaviour
    {
        public static AudioPoolService Instance { get; private set; }

        [Header("Pool Settings")]
        [SerializeField] private int initialPoolSize = 24;
        [SerializeField] private int maxPoolSize = 48;
        [SerializeField] private float defaultMinDistance = 3f;
        [SerializeField] private float defaultMaxDistance = 35f;

        private readonly Queue<AudioSource> _available = new Queue<AudioSource>(32);
        private readonly List<ActivePooledSource> _activeOneShots = new List<ActivePooledSource>(32);
        private readonly List<ActiveLoopSource> _activeLoops = new List<ActiveLoopSource>(16);
        private int _totalCreated;

        private struct ActivePooledSource
        {
            public AudioSource Source;
            public float ReturnAtTime;
        }

        private sealed class ActiveLoopSource
        {
            public AudioSource Source;
            public Transform FollowTarget;
            public bool IsFadingOut;
        }

        public int AvailableCount => _available.Count;
        public int ActiveOneShotCount => _activeOneShots.Count;
        public int ActiveLoopCount => _activeLoops.Count;

        public static AudioPoolService EnsureInstance()
        {
            if (Instance != null) return Instance;
            Instance = FindAnyObjectByType<AudioPoolService>();
            if (Instance != null) return Instance;
            GameObject go = new GameObject("AudioPoolService");
            Instance = go.AddComponent<AudioPoolService>();
            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            WarmPool(initialPoolSize);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            float now = Time.unscaledTime;

            for (int i = _activeOneShots.Count - 1; i >= 0; i--)
            {
                ActivePooledSource item = _activeOneShots[i];
                if (item.Source == null)
                {
                    _activeOneShots.RemoveAt(i);
                    continue;
                }

                if (now >= item.ReturnAtTime || !item.Source.isPlaying)
                {
                    ReturnToPool(item.Source);
                    _activeOneShots.RemoveAt(i);
                }
            }

            for (int i = _activeLoops.Count - 1; i >= 0; i--)
            {
                ActiveLoopSource loop = _activeLoops[i];
                if (loop.Source == null)
                {
                    _activeLoops.RemoveAt(i);
                    continue;
                }

                if (loop.FollowTarget != null)
                {
                    loop.Source.transform.position = loop.FollowTarget.position;
                }
                else if (!loop.IsFadingOut)
                {
                    loop.IsFadingOut = true;
                    StartCoroutine(FadeOutAndReturnRoutine(loop, 0.25f));
                }
            }
        }

        public void Play3D(AudioClip clip, Vector3 worldPos, float volume = 0.85f, float minPitch = 0.92f, float maxPitch = 1.08f, float minDist = -1f, float maxDist = -1f)
        {
            if (clip == null) return;
            AudioSource src = RentSource();
            if (src == null) return;

            src.transform.position = worldPos;
            src.clip = clip;
            src.loop = false;
            src.volume = Mathf.Clamp01(volume);
            src.pitch = Random.Range(Mathf.Min(minPitch, maxPitch), Mathf.Max(minPitch, maxPitch));
            src.spatialBlend = 1f;
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            src.minDistance = minDist > 0f ? minDist : defaultMinDistance;
            src.maxDistance = maxDist > 0f ? maxDist : defaultMaxDistance;
            src.Play();

            float estDuration = clip.length / Mathf.Max(0.25f, Mathf.Abs(src.pitch));
            _activeOneShots.Add(new ActivePooledSource
            {
                Source = src,
                ReturnAtTime = Time.unscaledTime + estDuration + 0.08f
            });
        }

        public void Play2D(AudioClip clip, float volume = 0.80f, float minPitch = 0.95f, float maxPitch = 1.05f)
        {
            if (clip == null) return;
            AudioSource src = RentSource();
            if (src == null) return;

            src.clip = clip;
            src.loop = false;
            src.volume = Mathf.Clamp01(volume);
            src.pitch = Random.Range(Mathf.Min(minPitch, maxPitch), Mathf.Max(minPitch, maxPitch));
            src.spatialBlend = 0f;
            src.Play();

            float estDuration = clip.length / Mathf.Max(0.25f, Mathf.Abs(src.pitch));
            _activeOneShots.Add(new ActivePooledSource
            {
                Source = src,
                ReturnAtTime = Time.unscaledTime + estDuration + 0.08f
            });
        }

        /// <summary>Anexa um som em loop 3D acompanhando followTarget (ex: SpellEntity ativa).</summary>
        public AudioSource AttachLoop3D(AudioClip clip, Transform followTarget, float volume = 0.55f, float minPitch = 0.94f, float maxPitch = 1.06f)
        {
            if (clip == null || followTarget == null) return null;
            AudioSource src = RentSource();
            if (src == null) return null;

            src.transform.position = followTarget.position;
            src.clip = clip;
            src.loop = true;
            src.volume = Mathf.Clamp01(volume);
            src.pitch = Random.Range(Mathf.Min(minPitch, maxPitch), Mathf.Max(minPitch, maxPitch));
            src.spatialBlend = 1f;
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            src.minDistance = defaultMinDistance;
            src.maxDistance = defaultMaxDistance;
            src.Play();

            _activeLoops.Add(new ActiveLoopSource
            {
                Source = src,
                FollowTarget = followTarget,
                IsFadingOut = false
            });
            return src;
        }

        /// <summary>Encerra um loop ativo com fade-out suave e devolve o AudioSource ao pool.</summary>
        public void StopLoopWithFade(AudioSource src, float fadeSeconds = 0.30f)
        {
            if (src == null) return;
            for (int i = 0; i < _activeLoops.Count; i++)
            {
                if (_activeLoops[i].Source == src)
                {
                    if (!_activeLoops[i].IsFadingOut)
                    {
                        _activeLoops[i].IsFadingOut = true;
                        StartCoroutine(FadeOutAndReturnRoutine(_activeLoops[i], Mathf.Max(0.05f, fadeSeconds)));
                    }
                    return;
                }
            }
            ReturnToPool(src);
        }

        private IEnumerator FadeOutAndReturnRoutine(ActiveLoopSource loop, float fadeSeconds)
        {
            float startVol = loop.Source != null ? loop.Source.volume : 0f;
            float elapsed = 0f;
            while (elapsed < fadeSeconds && loop.Source != null)
            {
                elapsed += Time.unscaledDeltaTime;
                loop.Source.volume = Mathf.Lerp(startVol, 0f, Mathf.Clamp01(elapsed / fadeSeconds));
                yield return null;
            }
            if (loop.Source != null) ReturnToPool(loop.Source);
            _activeLoops.Remove(loop);
        }

        private void WarmPool(int count)
        {
            for (int i = 0; i < count; i++)
            {
                AudioSource s = CreatePooledSource();
                _available.Enqueue(s);
            }
        }

        private AudioSource RentSource()
        {
            while (_available.Count > 0)
            {
                AudioSource s = _available.Dequeue();
                if (s != null)
                {
                    s.gameObject.SetActive(true);
                    return s;
                }
            }

            if (_totalCreated < maxPoolSize)
            {
                AudioSource s = CreatePooledSource();
                s.gameObject.SetActive(true);
                return s;
            }

            // Recicla o one-shot mais antigo se atingir o teto
            if (_activeOneShots.Count > 0)
            {
                AudioSource recycled = _activeOneShots[0].Source;
                _activeOneShots.RemoveAt(0);
                if (recycled != null)
                {
                    recycled.Stop();
                    return recycled;
                }
            }
            return null;
        }

        private AudioSource CreatePooledSource()
        {
            _totalCreated++;
            GameObject go = new GameObject($"PooledAudio_{_totalCreated}");
            go.transform.SetParent(transform, false);
            AudioSource src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.dopplerLevel = 0f;
            go.SetActive(false);
            return src;
        }

        private void ReturnToPool(AudioSource src)
        {
            if (src == null) return;
            src.Stop();
            src.clip = null;
            src.loop = false;
            src.gameObject.SetActive(false);
            _available.Enqueue(src);
        }
    }
}
