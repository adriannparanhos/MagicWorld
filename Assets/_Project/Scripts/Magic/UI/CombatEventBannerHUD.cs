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

        private CanvasGroup _doomGroup;
        private RectTransform _doomRect;
        private TMP_Text _doomTitle;
        private Coroutine _doomRoutine;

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

        public static void ShowCataclysmBanner(TripleCataclysm cataclysm, string displayName, Color accentColor, string titleOverride = null)
        {
            CombatEventBannerHUD hud = EnsureInstance();
            if (hud != null)
                hud.DisplayCataclysmBanner(cataclysm, displayName, accentColor, titleOverride);
        }

        public static void ShowStatusToast(string message, Color color, float duration = 1.65f)
        {
            CombatEventBannerHUD hud = EnsureInstance();
            if (hud != null)
                hud.DisplayStatusToast(message, color, duration);
        }

        /// <summary>
        /// Banner minimalista aterrorizante exclusivo da magia proibida DOOM (6-6-6):
        /// faixa preta absoluta + linhas carmesins finas + letras gigantes tremendo "D  O  O  M", sem nenhuma explicação.
        /// </summary>
        public static void ShowDoomBanner(float duration = 3.5f)
        {
            CombatEventBannerHUD hud = EnsureInstance();
            if (hud != null)
                hud.DisplayDoomBanner(duration);
        }

        public static void HideDoomBannerImmediate()
        {
            if (Instance != null)
                Instance.CancelDoomBanner();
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

            // 1. Epic Center Banner de Cataclismo Triplo (2.0s de cast — estilo título épico de fantasia anime!)
            GameObject bannerGo = new GameObject("CataclysmBanner");
            bannerGo.transform.SetParent(canvasGo.transform, false);
            _bannerRect = bannerGo.AddComponent<RectTransform>();
            _bannerRect.anchorMin = new Vector2(0.5f, 0.72f);
            _bannerRect.anchorMax = new Vector2(0.5f, 0.72f);
            _bannerRect.pivot = new Vector2(0.5f, 0.5f);
            _bannerRect.anchoredPosition = Vector2.zero;
            _bannerRect.sizeDelta = new Vector2(780f, 126f);

            Image bg = bannerGo.AddComponent<Image>();
            bg.color = new Color(0.03f, 0.03f, 0.07f, 0.74f);
            bg.raycastTarget = false;

            _bannerGroup = bannerGo.AddComponent<CanvasGroup>();
            _bannerGroup.alpha = 0f;
            _bannerGroup.blocksRaycasts = false;

            _bannerTopLine = CreateBar(bannerGo.transform, "TopLine", new Vector2(0.5f, 1f), new Vector2(0f, -2f), new Vector2(720f, 2.5f));
            _bannerBottomLine = CreateBar(bannerGo.transform, "BottomLine", new Vector2(0.5f, 0f), new Vector2(0f, 2f), new Vector2(720f, 2.5f));

            _bannerTitle = CreateLabel(bannerGo.transform, "Title", new Vector2(0f, 16f), new Vector2(760f, 58f), 44, FontStyles.Bold | FontStyles.UpperCase);
            _bannerTitle.characterSpacing = 12f;
            _bannerSubtitle = CreateLabel(bannerGo.transform, "Subtitle", new Vector2(0f, -28f), new Vector2(720f, 30f), 17, FontStyles.UpperCase | FontStyles.Bold);
            _bannerSubtitle.characterSpacing = 5f;
            _bannerSubtitle.color = new Color(0.95f, 0.90f, 0.76f, 0.94f);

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

            // 4. Banner Minimalista de Terror Psicológico: D O O M (sem subtítulo, faixa preta absoluta)
            GameObject doomGo = new GameObject("DoomForbiddenBanner");
            doomGo.transform.SetParent(canvasGo.transform, false);
            _doomRect = doomGo.AddComponent<RectTransform>();
            _doomRect.anchorMin = new Vector2(0f, 0.64f);
            _doomRect.anchorMax = new Vector2(1f, 0.64f);
            _doomRect.pivot = new Vector2(0.5f, 0.5f);
            _doomRect.anchoredPosition = Vector2.zero;
            _doomRect.sizeDelta = new Vector2(0f, 152f);

            Image doomBg = doomGo.AddComponent<Image>();
            doomBg.color = new Color(0.01f, 0.004f, 0.014f, 0.90f);
            doomBg.raycastTarget = false;

            _doomGroup = doomGo.AddComponent<CanvasGroup>();
            _doomGroup.alpha = 0f;
            _doomGroup.blocksRaycasts = false;

            Image doomTop = CreateBar(doomGo.transform, "DoomTopLine", new Vector2(0.5f, 1f), new Vector2(0f, -1.5f), new Vector2(1920f, 2.2f));
            doomTop.color = new Color(0.86f, 0.05f, 0.12f, 0.94f);
            Image doomBot = CreateBar(doomGo.transform, "DoomBotLine", new Vector2(0.5f, 0f), new Vector2(0f, 1.5f), new Vector2(1920f, 2.2f));
            doomBot.color = new Color(0.86f, 0.05f, 0.12f, 0.94f);

            _doomTitle = CreateLabel(doomGo.transform, "DoomTitle", Vector2.zero, new Vector2(1400f, 120f), 84, FontStyles.Bold | FontStyles.UpperCase);
            _doomTitle.text = "DOOM";
            _doomTitle.characterSpacing = 28f;
            _doomTitle.color = new Color(0.98f, 0.92f, 0.92f, 1f);
        }

        private void DisplayCataclysmBanner(TripleCataclysm cataclysm, string displayName, Color accentColor, string titleOverride = null)
        {
            if (_bannerGroup == null) return;

            string rawTitle = !string.IsNullOrEmpty(titleOverride) ? titleOverride : cataclysm.ToString();
            string title = rawTitle.ToUpperInvariant();
            string cleanSub = displayName;
            if (!string.IsNullOrEmpty(cleanSub))
            {
                int parenOpen = cleanSub.IndexOf('(');
                int parenClose = cleanSub.LastIndexOf(')');
                if (parenOpen >= 0 && parenClose > parenOpen)
                    cleanSub = cleanSub.Substring(parenOpen + 1, parenClose - parenOpen - 1).Trim();
            }
            string sub = string.IsNullOrEmpty(cleanSub) ? "CATACLISMO DE 3º CÍRCULO" : $"— {cleanSub.ToUpperInvariant()} —";
            _bannerTitle.text = $"—  {title}  —";
            _bannerTitle.color = Color.Lerp(accentColor, new Color(1f, 0.97f, 0.88f), 0.52f);
            _bannerSubtitle.text = sub;
            Color goldLine = Color.Lerp(accentColor, new Color(0.95f, 0.78f, 0.36f), 0.45f);
            _bannerTopLine.color = goldLine;
            _bannerBottomLine.color = goldLine;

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

        private void DisplayDoomBanner(float duration)
        {
            if (_doomGroup == null || _doomTitle == null) return;
            // Oculta banner comum para a tela ficar 100% focada no pavor do DOOM
            if (_bannerRoutine != null) { StopCoroutine(_bannerRoutine); _bannerRoutine = null; }
            if (_bannerGroup != null) _bannerGroup.alpha = 0f;

            if (_doomRoutine != null) StopCoroutine(_doomRoutine);
            _doomRoutine = StartCoroutine(AnimateDoomBannerRoutine(Mathf.Max(1.5f, duration)));
        }

        private void CancelDoomBanner()
        {
            if (_doomRoutine != null) { StopCoroutine(_doomRoutine); _doomRoutine = null; }
            if (_doomGroup != null) _doomGroup.alpha = 0f;
        }

        private IEnumerator AnimateDoomBannerRoutine(float totalDuration)
        {
            float elapsed = 0f;
            const float inDur = 0.14f;
            const float outDur = 0.45f;
            float holdEnd = Mathf.Max(inDur + 0.5f, totalDuration - outDur);
            RectTransform titleRt = _doomTitle.rectTransform;

            while (elapsed < totalDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(elapsed / totalDuration);

                if (elapsed < inDur)
                    _doomGroup.alpha = elapsed / inDur;
                else if (elapsed > holdEnd)
                    _doomGroup.alpha = 1f - Mathf.Clamp01((elapsed - holdEnd) / outDur);
                else
                    _doomGroup.alpha = 1f;

                // Espaçamento expandindo lentamente + tremor sinistro nas letras (terror psicológico!)
                _doomTitle.characterSpacing = Mathf.Lerp(24f, 48f, u);
                float jitterMag = Mathf.Lerp(1.6f, 4.2f, u);
                titleRt.anchoredPosition = new Vector2(
                    Mathf.Sin(elapsed * 71f) * jitterMag,
                    Mathf.Cos(elapsed * 89f) * jitterMag * 0.65f);

                // Pulsa entre branco pálido fantasmagórico e carmesim-sangue nos momentos das badaladas
                float crimsonPulse = Mathf.Clamp01(Mathf.Pow(Mathf.Abs(Mathf.Sin(elapsed * Mathf.PI)), 6f));
                _doomTitle.color = Color.Lerp(new Color(0.96f, 0.90f, 0.91f, 1f), new Color(1.0f, 0.18f, 0.24f, 1f), crimsonPulse * 0.65f);

                yield return null;
            }

            titleRt.anchoredPosition = Vector2.zero;
            _doomGroup.alpha = 0f;
            _doomRoutine = null;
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
            Shadow sh = go.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0f, 0f, 0.92f);
            sh.effectDistance = new Vector2(2f, -2.2f);
            return txt;
        }
    }
}
