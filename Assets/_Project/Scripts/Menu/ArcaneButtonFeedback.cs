using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MagicWorld.Menu
{
    /// <summary>
    /// Feedback visual e sonoro estilo Anime Arcano para botões da UI:
    /// escala suave (1.04x) no hover, brilho de borda e som sutil procedural de hover/clique.
    /// </summary>
    public sealed class ArcaneButtonFeedback : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler,
        IPointerDownHandler, IPointerUpHandler, IPointerClickHandler
    {
        [SerializeField] private float hoverScale = 1.04f;
        [SerializeField] private float pressScale = 0.97f;
        [SerializeField] private float lerpSpeed = 14f;
        [SerializeField] private Image hoverGlowImage;
        [SerializeField] private Color hoverGlowColor = new Color(0.22f, 0.91f, 1.0f, 0.95f);

        private bool _isHovered;
        private bool _isPressed;
        private Button _button;

        private static AudioSource _uiAudioSource;
        private static AudioClip _hoverClip;
        private static AudioClip _clickClip;

        public void Configure(Image glowOverlay, Color glowColor, float customHoverScale = 1.04f)
        {
            hoverGlowImage = glowOverlay;
            hoverGlowColor = glowColor;
            hoverScale = customHoverScale;
            if (hoverGlowImage != null)
            {
                Color c = hoverGlowColor;
                c.a = 0f;
                hoverGlowImage.color = c;
            }
        }

        private void Awake()
        {
            _button = GetComponent<Button>();
            EnsureUiAudio();
        }

        private void OnDisable()
        {
            _isHovered = false;
            _isPressed = false;
            transform.localScale = Vector3.one;
            if (hoverGlowImage != null)
            {
                Color c = hoverGlowColor;
                c.a = 0f;
                hoverGlowImage.color = c;
            }
        }

        private void Update()
        {
            bool interactable = _button == null || _button.interactable;
            float targetScale = 1f;
            if (interactable)
            {
                if (_isPressed) targetScale = pressScale;
                else if (_isHovered) targetScale = hoverScale;
            }

            float dt = Time.unscaledDeltaTime * lerpSpeed;
            transform.localScale = Vector3.Lerp(transform.localScale, Vector3.one * targetScale, dt);

            if (hoverGlowImage != null)
            {
                float targetAlpha = (interactable && _isHovered) ? hoverGlowColor.a : 0f;
                Color c = hoverGlowImage.color;
                c.r = hoverGlowColor.r;
                c.g = hoverGlowColor.g;
                c.b = hoverGlowColor.b;
                c.a = Mathf.Lerp(c.a, targetAlpha, dt);
                hoverGlowImage.color = c;
            }
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (_button != null && !_button.interactable) return;
            _isHovered = true;
            PlayClip(_hoverClip, 0.22f, Random.Range(0.96f, 1.05f));
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _isHovered = false;
            _isPressed = false;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (_button != null && !_button.interactable) return;
            _isPressed = true;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            _isPressed = false;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (_button != null && !_button.interactable) return;
            PlayClip(_clickClip, 0.32f, Random.Range(0.95f, 1.04f));
        }

        private static void EnsureUiAudio()
        {
            if (_hoverClip == null)
                _hoverClip = BuildToneClip("UI_Hover", 0.045f, 920f, 1280f, 0.35f);
            if (_clickClip == null)
                _clickClip = BuildToneClip("UI_Click", 0.075f, 640f, 1040f, 0.50f);

            if (_uiAudioSource == null)
            {
                GameObject go = new GameObject("ArcaneUIAudio");
                _uiAudioSource = go.AddComponent<AudioSource>();
                _uiAudioSource.playOnAwake = false;
                _uiAudioSource.spatialBlend = 0f;
            }
        }

        private static void PlayClip(AudioClip clip, float volume, float pitch)
        {
            if (clip == null) return;
            EnsureUiAudio();
            if (_uiAudioSource == null) return;
            _uiAudioSource.pitch = pitch;
            _uiAudioSource.PlayOneShot(clip, volume);
        }

        private static AudioClip BuildToneClip(string name, float duration, float freqStart, float freqEnd, float gain)
        {
            int sr = 22050;
            int samples = Mathf.Max(64, Mathf.RoundToInt(sr * duration));
            float[] data = new float[samples];
            float phase = 0f;
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / samples;
                float freq = Mathf.Lerp(freqStart, freqEnd, t);
                phase += 2f * Mathf.PI * freq / sr;
                float env = Mathf.Sin(t * Mathf.PI) * (1f - t * 0.45f);
                data[i] = (Mathf.Sin(phase) * 0.72f + Mathf.Sin(phase * 2f) * 0.28f) * env * gain;
            }

            AudioClip clip = AudioClip.Create(name, samples, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
