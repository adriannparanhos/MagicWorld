using System.Collections;
using MagicWorld.Magic.Core;
using MagicWorld.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MagicWorld.Magic.UI
{
    /// <summary>
    /// HUD global de eventos de combate PvP:
    /// - Banner épico no topo ao conjurar um dos 6 Cataclismos Triplos (2s de cast)
    /// - Toast compacto perto da mira para VOO INTERROMPIDO, ESCUDO QUEBRADO e SILENCIADO
    /// - Indicador persistente de SILENCIADO enquanto o jogador local estiver silenciado por Vacuus/Cursed.
    /// </summary>
    public sealed class CombatEventBannerHUD : MonoBehaviour
    {
        public static CombatEventBannerHUD Instance { get; private set; }

        private Canvas _canvas;
        private CanvasGroup _bannerGroup;
        private RectTransform _bannerRect;
        private TMP_Text _bannerTitle;
        private TMP_Text _bannerSubtitle;
        private Image _bannerTopLine;
        private Image _bannerBottomLine;

        private CanvasGroup _toastGroup;
        private TMP_Text _toastText;

        private GameObject _silenceBadgeRoot;
        private TMP_Text _silenceBadgeText;

        private Coroutine _bannerRoutine;
        private Coroutine _toastRoutine;

        public static CombatEventBannerHUD EnsureInstance()
        {
            if (Instance != null) return Instance;
            Instance = FindAnyObjectByType<CombatEventBannerHUD>();
            if (Instance == null)
            {
                GameObject go = new GameObject("CombatEventBannerHUD");
                Instance = go.AddComponent<CombatEventBannerHUD>();
            }
            return Instance;
        }

        public static void ShowCataclysmBanner(TripleCataclysm cataclysm, string displayName, Color accentColor)
        {
            CombatEventBannerHUD hud = EnsureInstance();
            if (hud != null)
                hud.DisplayCataclysmBanner(cataclysm, displayName, accentColor);
        }

        public static void ShowStatusToast(string message, Color color, float duration = 1.65f)
        {
            CombatEventBannerHUD hud = EnsureInstance();
            if (hud != null)
                hud.DisplayStatusToast(message, color, duration);
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            BuildUi();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (_silenceBadgeRoot == null) return;
            bool localSilenced = false;
            for (int i = 0; i < NetworkMagePlayer.AllPlayers.Count; i++)
            {
                NetworkMagePlayer p = NetworkMagePlayer.AllPlayers[i];
                if (p != null && p.HasStateAuthority && p.IsSilenced)
                {
                    localSilenced = true;
                    break;
                }
            }

            if (_silenceBadgeRoot.activeSelf != localSilenced)
                _silenceBadgeRoot.SetActive(localSilenced);

            if (localSilenced && _silenceBadgeText != null)
            {
                float pulse = 0.72f + 0.28f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 8f));
                _silenceBadgeText.color = new Color(0.82f, 0.45f, 1.0f, pulse);
            }
        }

        private void BuildUi()
        {
            GameObject canvasGo = new GameObject("CombatEventBannerCanvas");
            canvasGo.transform.SetParent(transform, false);
            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 160;

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // 1. Banner Épico de Cataclismo (Topo-Centro)
            GameObject bannerGo = new GameObject("CataclysmBanner");
            bannerGo.transform.SetParent(canvasGo.transform, false);
            _bannerRect = bannerGo.AddComponent<RectTransform>();
            _bannerRect.anchorMin = new Vector2(0.5f, 1f);
            _bannerRect.anchorMax = new Vector2(0.5f, 1f);
            _bannerRect.pivot = new Vector2(0.5f, 1f);
            _bannerRect.anchoredPosition = new Vector2(0f, -92f);
            _bannerRect.sizeDelta = new Vector2(640f, 96f);

            Image bg = bannerGo.AddComponent<Image>();
            bg.color = new Color(0.05f, 0.04f, 0.09f, 0.82f);
            bg.raycastTarget = false;

            _bannerGroup = bannerGo.AddComponent<CanvasGroup>();
            _bannerGroup.alpha = 0f;
            _bannerGroup.blocksRaycasts = false;

            _bannerTopLine = CreateBar(bannerGo.transform, "TopLine", new Vector2(0.5f, 1f), new Vector2(0f, 0f), new Vector2(640f, 3f));
            _bannerBottomLine = CreateBar(bannerGo.transform, "BottomLine", new Vector2(0.5f, 0f), new Vector2(0f, 0f), new Vector2(640f, 3f));

            _bannerTitle = CreateLabel(bannerGo.transform, "Title", new Vector2(0f, 12f), new Vector2(620f, 48f), 34, FontStyles.Bold);
            _bannerSubtitle = CreateLabel(bannerGo.transform, "Subtitle", new Vector2(0f, -22f), new Vector2(600f, 28f), 17, FontStyles.UpperCase);
            _bannerSubtitle.color = new Color(0.88f, 0.90f, 0.96f, 0.92f);

            // 2. Toast Compacto de Combate (abaixo da mira)
            GameObject toastGo = new GameObject("StatusToast");
            toastGo.transform.SetParent(canvasGo.transform, false);
            RectTransform toastRt = toastGo.AddComponent<RectTransform>();
            toastRt.anchorMin = new Vector2(0.5f, 0.5f);
            toastRt.anchorMax = new Vector2(0.5f, 0.5f);
            toastRt.anchoredPosition = new Vector2(0f, -72f);
            toastRt.sizeDelta = new Vector2(360f, 36f);

            _toastGroup = toastGo.AddComponent<CanvasGroup>();
            _toastGroup.alpha = 0f;
            _toastGroup.blocksRaycasts = false;

            _toastText = CreateLabel(toastGo.transform, "ToastText", Vector2.zero, new Vector2(360f, 36f), 20, FontStyles.Bold);

            // 3. Indicador Persistente de SILENCIADO (acima da mira)
            _silenceBadgeRoot = new GameObject("SilenceBadge");
            _silenceBadgeRoot.transform.SetParent(canvasGo.transform, false);
            RectTransform silRt = _silenceBadgeRoot.AddComponent<RectTransform>();
            silRt.anchorMin = new Vector2(0.5f, 0.5f);
            silRt.anchorMax = new Vector2(0.5f, 0.5f);
            silRt.anchoredPosition = new Vector2(0f, 64f);
            silRt.sizeDelta = new Vector2(260f, 34f);

            Image silBg = _silenceBadgeRoot.AddComponent<Image>();
            silBg.color = new Color(0.14f, 0.04f, 0.24f, 0.80f);
            silBg.raycastTarget = false;

            _silenceBadgeText = CreateLabel(_silenceBadgeRoot.transform, "SilenceText", Vector2.zero, new Vector2(250f, 32f), 18, FontStyles.Bold);
            _silenceBadgeText.text = "[X] SILENCIADO";
            _silenceBadgeRoot.SetActive(false);
        }

        private void DisplayCataclysmBanner(TripleCataclysm cataclysm, string displayName, Color accentColor)
        {
            if (_bannerGroup == null) return;

            string title = cataclysm.ToString().ToUpperInvariant();
            string sub = string.IsNullOrEmpty(displayName) ? "CATACLISMO DE 3º CÍRCULO" : displayName.ToUpperInvariant();
            _bannerTitle.text = $"*  {title}  *";
            _bannerTitle.color = Color.Lerp(accentColor, Color.white, 0.35f);
            _bannerSubtitle.text = sub;
            _bannerTopLine.color = accentColor;
            _bannerBottomLine.color = accentColor;

            if (_bannerRoutine != null) StopCoroutine(_bannerRoutine);
            _bannerRoutine = StartCoroutine(AnimateCataclysmBannerRoutine());
        }

        private IEnumerator AnimateCataclysmBannerRoutine()
        {
            float elapsed = 0f;
            const float inDur = 0.22f;
            const float holdDur = 1.65f;
            const float outDur = 0.35f;

            while (elapsed < inDur)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / inDur);
                _bannerGroup.alpha = t;
                float s = Mathf.Lerp(1.22f, 1.0f, 1f - (1f - t) * (1f - t));
                _bannerRect.localScale = new Vector3(s, s, 1f);
                yield return null;
            }

            _bannerGroup.alpha = 1f;
            _bannerRect.localScale = Vector3.one;
            yield return new WaitForSecondsRealtime(holdDur);

            elapsed = 0f;
            while (elapsed < outDur)
            {
                elapsed += Time.unscaledDeltaTime;
                _bannerGroup.alpha = 1f - Mathf.Clamp01(elapsed / outDur);
                yield return null;
            }
            _bannerGroup.alpha = 0f;
            _bannerRoutine = null;
        }

        private void DisplayStatusToast(string message, Color color, float duration)
        {
            if (_toastGroup == null || _toastText == null) return;
            _toastText.text = message;
            _toastText.color = color;

            if (_toastRoutine != null) StopCoroutine(_toastRoutine);
            _toastRoutine = StartCoroutine(AnimateToastRoutine(duration));
        }

        private IEnumerator AnimateToastRoutine(float duration)
        {
            _toastGroup.alpha = 1f;
            yield return new WaitForSecondsRealtime(Mathf.Max(0.4f, duration - 0.35f));

            float t = 0f;
            while (t < 0.35f)
            {
                t += Time.unscaledDeltaTime;
                _toastGroup.alpha = 1f - Mathf.Clamp01(t / 0.35f);
                yield return null;
            }
            _toastGroup.alpha = 0f;
            _toastRoutine = null;
        }

        private static Image CreateBar(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            Image img = go.AddComponent<Image>();
            img.raycastTarget = false;
            return img;
        }

        private static TMP_Text CreateLabel(Transform parent, string name, Vector2 pos, Vector2 size, float fontSize, FontStyles style)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            TextMeshProUGUI txt = go.AddComponent<TextMeshProUGUI>();
            txt.fontSize = fontSize;
            txt.fontStyle = style;
            txt.alignment = TextAlignmentOptions.Center;
            txt.raycastTarget = false;
            return txt;
        }
    }
}
