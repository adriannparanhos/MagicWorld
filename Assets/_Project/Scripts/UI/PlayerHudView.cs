using MagicWorld.Core;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.UI;
using UnityEngine;
using UnityEngine.UI;

namespace MagicWorld.UI
{
    public sealed class PlayerHudView : MonoBehaviour
    {
        [Header("Data Sources")]
        [SerializeField] private MonoBehaviour healthProviderSource;
        [SerializeField] private MonoBehaviour manaProviderSource;
        [SerializeField] private MonoBehaviour spellProviderSource;

        [Header("Vitals UI")]
        [SerializeField] private Image healthFillImage;
        [SerializeField] private Text healthValueText;
        [SerializeField] private Image manaFillImage;
        [SerializeField] private Text manaValueText;

        [Header("Spell Cooldown UI")]
        [SerializeField] private Text primarySpellText;
        [SerializeField] private Text secondarySpellText;

        private IHealthProvider _healthProvider;
        private IManaProvider _manaProvider;
        private ISpellCooldownProvider _spellProvider;

        private Image _primaryElementIcon;
        private Image _rightPanelFrame;
        private Text _recastSpellText;
        private MagicElement _lastIconElement = MagicElement.None;

        private void Awake()
        {
            _healthProvider = healthProviderSource as IHealthProvider;
            _manaProvider = manaProviderSource as IManaProvider;
            _spellProvider = spellProviderSource as ISpellCooldownProvider;
            EnsureCanvasScalerCrisp();
            ApplyCustomBarFrames();
            ApplyCleanTargetLayoutPolish();
        }

        private void EnsureCanvasScalerCrisp()
        {
            Canvas canvas = GetComponentInParent<Canvas>();
            if (canvas == null) return;
            CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
            if (scaler == null) scaler = canvas.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            // Remove qualquer indicador de marcha Mach antigo caso exista na cena
            Transform oldFlight = canvas.transform.Find("FlightGearIndicator");
            if (oldFlight != null) oldFlight.gameObject.SetActive(false);
        }

        private void ApplyCleanTargetLayoutPolish()
        {
            // Cores fiéis ao layout alvo (Screenshot 2): HP vermelho vivo + MP azul safira
            if (healthFillImage != null)
                healthFillImage.color = new Color(0.88f, 0.22f, 0.24f, 0.96f);
            if (manaFillImage != null)
                manaFillImage.color = new Color(0.18f, 0.48f, 0.96f, 0.96f);

            AddReadabilityShadow(healthValueText);
            AddReadabilityShadow(manaValueText);
            AddReadabilityShadow(primarySpellText);
            AddReadabilityShadow(secondarySpellText);

            StyleBottomRightSpellsPanel();
        }

        private void StyleBottomRightSpellsPanel()
        {
            if (primarySpellText == null) return;
            Transform panelTr = primarySpellText.transform.parent;
            if (panelTr == null) return;

            // Painel Vidro Arcano chanfrado unificado com o novo Grimório
            Image panelImg = panelTr.GetComponent<Image>();
            if (panelImg != null)
            {
                panelImg.sprite = ArcaneUiSpriteLibrary.PillBodySprite;
                panelImg.type = Image.Type.Sliced;
                panelImg.color = new Color(0.05f, 0.08f, 0.14f, 0.84f);
                panelImg.raycastTarget = false;
            }

            Outline existingOl = panelTr.GetComponent<Outline>();
            if (existingOl != null) existingOl.enabled = false;

            // Moldura chanfrada luminosa sutil
            Transform existingFrame = panelTr.Find("ArcanePanelFrame");
            GameObject frameGo = existingFrame != null ? existingFrame.gameObject : new GameObject("ArcanePanelFrame", typeof(RectTransform), typeof(Image));
            if (existingFrame == null) frameGo.transform.SetParent(panelTr, false);
            RectTransform frt = frameGo.GetComponent<RectTransform>();
            frt.anchorMin = Vector2.zero;
            frt.anchorMax = Vector2.one;
            frt.offsetMin = Vector2.zero;
            frt.offsetMax = Vector2.zero;
            _rightPanelFrame = frameGo.GetComponent<Image>();
            _rightPanelFrame.sprite = ArcaneUiSpriteLibrary.PillFrameSprite;
            _rightPanelFrame.type = Image.Type.Sliced;
            _rightPanelFrame.color = new Color(0.86f, 0.72f, 0.38f, 0.72f);
            _rightPanelFrame.raycastTarget = false;

            RectTransform prt = panelTr as RectTransform;
            if (prt != null)
            {
                prt.anchorMin = new Vector2(1f, 0f);
                prt.anchorMax = new Vector2(1f, 0f);
                prt.pivot = new Vector2(1f, 0f);
                prt.anchoredPosition = new Vector2(-24f, 18f);
                prt.sizeDelta = new Vector2(338f, 96f);
            }

            // Ícone elemental dinâmico ao lado do LMB
            Transform existingIcon = panelTr.Find("PrimaryElementIcon");
            GameObject iconGo = existingIcon != null ? existingIcon.gameObject : new GameObject("PrimaryElementIcon", typeof(RectTransform), typeof(Image));
            if (existingIcon == null) iconGo.transform.SetParent(panelTr, false);
            RectTransform icRt = iconGo.GetComponent<RectTransform>();
            icRt.anchorMin = new Vector2(0f, 0.68f);
            icRt.anchorMax = new Vector2(0f, 0.68f);
            icRt.pivot = new Vector2(0f, 0.5f);
            icRt.anchoredPosition = new Vector2(14f, 6f);
            icRt.sizeDelta = new Vector2(22f, 22f);
            _primaryElementIcon = iconGo.GetComponent<Image>();
            _primaryElementIcon.sprite = GrimoireIconGenerator.GetIcon(GrimoireIconId.Ignis);
            _primaryElementIcon.color = new Color(1f, 0.56f, 0.22f, 1f);
            _primaryElementIcon.raycastTarget = false;

            if (primarySpellText != null)
            {
                primarySpellText.color = new Color(1.0f, 0.64f, 0.26f, 1.0f);
                primarySpellText.fontSize = 15;
                primarySpellText.alignment = TextAnchor.MiddleLeft;
                primarySpellText.horizontalOverflow = HorizontalWrapMode.Overflow;
                RectTransform rt1 = primarySpellText.rectTransform;
                rt1.anchorMin = new Vector2(0f, 0.64f);
                rt1.anchorMax = new Vector2(1f, 0.96f);
                rt1.offsetMin = new Vector2(42f, 0f);
                rt1.offsetMax = new Vector2(-12f, 0f);
            }
            if (secondarySpellText != null)
            {
                secondarySpellText.color = new Color(0.32f, 0.88f, 1.0f, 1.0f);
                secondarySpellText.fontSize = 14;
                secondarySpellText.alignment = TextAnchor.MiddleLeft;
                secondarySpellText.horizontalOverflow = HorizontalWrapMode.Overflow;
                RectTransform rt2 = secondarySpellText.rectTransform;
                rt2.anchorMin = new Vector2(0f, 0.34f);
                rt2.anchorMax = new Vector2(1f, 0.65f);
                rt2.offsetMin = new Vector2(16f, 0f);
                rt2.offsetMax = new Vector2(-12f, 0f);
            }

            // 3ª linha: Indicador de Recast Rápido ([R] Recast: Última Magia)
            Transform existingRecast = panelTr.Find("RecastSpellText");
            GameObject rcGo = existingRecast != null ? existingRecast.gameObject : new GameObject("RecastSpellText", typeof(RectTransform), typeof(Text));
            if (existingRecast == null) rcGo.transform.SetParent(panelTr, false);
            _recastSpellText = rcGo.GetComponent<Text>();
            _recastSpellText.font = primarySpellText != null ? primarySpellText.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _recastSpellText.fontStyle = FontStyle.Bold;
            _recastSpellText.fontSize = 13;
            _recastSpellText.alignment = TextAnchor.MiddleLeft;
            _recastSpellText.horizontalOverflow = HorizontalWrapMode.Overflow;
            _recastSpellText.color = new Color(0.70f, 0.82f, 0.96f, 0.88f);
            _recastSpellText.text = "[G] Grimório 1-7 · Montar Magia";
            _recastSpellText.raycastTarget = false;
            AddReadabilityShadow(_recastSpellText);
            RectTransform rt3 = _recastSpellText.rectTransform;
            rt3.anchorMin = new Vector2(0f, 0.06f);
            rt3.anchorMax = new Vector2(1f, 0.35f);
            rt3.offsetMin = new Vector2(16f, 0f);
            rt3.offsetMax = new Vector2(-12f, 0f);
        }

        private static void AddReadabilityShadow(Text txt)
        {
            if (txt == null) return;
            Shadow sh = txt.GetComponent<Shadow>() ?? txt.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0f, 0f, 0.90f);
            sh.effectDistance = new Vector2(1.2f, -1.2f);
        }

        private void ApplyCustomBarFrames()
        {
            Sprite frameSprite = Resources.Load<Sprite>("UI/UI_Bar_Frame_Empty");
            if (frameSprite == null)
            {
                Texture2D tex = Resources.Load<Texture2D>("UI/UI_Bar_Frame_Empty");
                if (tex != null)
                    frameSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
            }
            if (frameSprite == null) return;

            AttachFrameToBar(healthFillImage, healthValueText, frameSprite, "HpBarFrameOverlay");
            AttachFrameToBar(manaFillImage, manaValueText, frameSprite, "MpBarFrameOverlay");
        }

        private static void AttachFrameToBar(Image fillImg, Text valueText, Sprite frameSprite, string frameName)
        {
            if (fillImg == null || fillImg.transform.parent == null) return;
            Transform barRoot = fillImg.transform.parent;

            RectTransform fillRt = fillImg.rectTransform;
            fillRt.offsetMin = new Vector2(4f, 4f);
            fillRt.offsetMax = new Vector2(-4f, -4f);

            Transform existing = barRoot.Find(frameName);
            GameObject frameGo = existing != null ? existing.gameObject : new GameObject(frameName, typeof(RectTransform), typeof(Image));
            if (existing == null) frameGo.transform.SetParent(barRoot, false);

            RectTransform fRt = frameGo.GetComponent<RectTransform>();
            fRt.anchorMin = Vector2.zero;
            fRt.anchorMax = Vector2.one;
            fRt.offsetMin = new Vector2(-2f, -2f);
            fRt.offsetMax = new Vector2(2f, 2f);

            Image fImg = frameGo.GetComponent<Image>();
            fImg.sprite = frameSprite;
            fImg.type = Image.Type.Sliced;
            fImg.color = Color.white;
            fImg.raycastTarget = false;

            if (valueText != null && valueText.transform.parent == barRoot)
                valueText.transform.SetAsLastSibling();
        }

        public void RebindProviders(IHealthProvider hp, IManaProvider mp, ISpellCooldownProvider spells)
        {
            if (_healthProvider != null) _healthProvider.OnHealthChanged -= HandleHealthChanged;
            if (_manaProvider != null) _manaProvider.OnManaChanged -= HandleManaChanged;
            if (_spellProvider != null) _spellProvider.OnSpellCooldownChanged -= HandleSpellCooldownChanged;

            _healthProvider = hp;
            _manaProvider = mp;
            _spellProvider = spells;

            if (_healthProvider != null)
            {
                _healthProvider.OnHealthChanged += HandleHealthChanged;
                HandleHealthChanged(_healthProvider.CurrentHealth, _healthProvider.MaxHealth);
            }
            if (_manaProvider != null)
            {
                _manaProvider.OnManaChanged += HandleManaChanged;
                HandleManaChanged(_manaProvider.CurrentMana, _manaProvider.MaxMana);
            }
            if (_spellProvider != null)
            {
                _spellProvider.OnSpellCooldownChanged += HandleSpellCooldownChanged;
                HandleSpellCooldownChanged(0, _spellProvider.GetCooldownRemaining(0), _spellProvider.GetCooldownDuration(0));
                HandleSpellCooldownChanged(1, _spellProvider.GetCooldownRemaining(1), _spellProvider.GetCooldownDuration(1));
            }
        }

        private void OnEnable()
        {
            if (_healthProvider != null)
            {
                _healthProvider.OnHealthChanged += HandleHealthChanged;
                HandleHealthChanged(_healthProvider.CurrentHealth, _healthProvider.MaxHealth);
            }

            if (_manaProvider != null)
            {
                _manaProvider.OnManaChanged += HandleManaChanged;
                HandleManaChanged(_manaProvider.CurrentMana, _manaProvider.MaxMana);
            }

            if (_spellProvider != null)
            {
                _spellProvider.OnSpellCooldownChanged += HandleSpellCooldownChanged;
                HandleSpellCooldownChanged(0, _spellProvider.GetCooldownRemaining(0), _spellProvider.GetCooldownDuration(0));
                HandleSpellCooldownChanged(1, _spellProvider.GetCooldownRemaining(1), _spellProvider.GetCooldownDuration(1));
            }
        }

        private void OnDisable()
        {
            if (_healthProvider != null)
                _healthProvider.OnHealthChanged -= HandleHealthChanged;
            if (_manaProvider != null)
                _manaProvider.OnManaChanged -= HandleManaChanged;
            if (_spellProvider != null)
                _spellProvider.OnSpellCooldownChanged -= HandleSpellCooldownChanged;
        }

        private void HandleHealthChanged(float current, float max)
        {
            float normalized = max > 0f ? Mathf.Clamp01(current / max) : 0f;
            if (healthFillImage != null)
                healthFillImage.fillAmount = normalized;
            if (healthValueText != null)
                healthValueText.text = $"HP {Mathf.CeilToInt(current)}/{Mathf.CeilToInt(max)}";
        }

        private void HandleManaChanged(float current, float max)
        {
            float normalized = max > 0f ? Mathf.Clamp01(current / max) : 0f;
            if (manaFillImage != null)
                manaFillImage.fillAmount = normalized;
            if (manaValueText != null)
                manaValueText.text = $"MP {Mathf.FloorToInt(current)}/{Mathf.CeilToInt(max)}";
        }

        private bool _hasCustomPrimaryHud;

        private void HandleSpellCooldownChanged(int slotIndex, float remaining, float duration)
        {
            if (_spellProvider == null) return;

            string keyLabel = slotIndex == 0 ? "[LMB]" : "[RMB]";
            string spellName = _spellProvider.GetSpellName(slotIndex);
            string status = remaining > 0.05f ? $"{remaining:0.0}s" : "READY";
            string formatted = $"{keyLabel} {spellName}: {status}";

            if (slotIndex == 0 && primarySpellText != null && !_hasCustomPrimaryHud)
            {
                primarySpellText.text = formatted;
            }
            else if (slotIndex == 1 && secondarySpellText != null)
            {
                secondarySpellText.gameObject.SetActive(true);
                if (string.IsNullOrEmpty(secondarySpellText.text))
                    secondarySpellText.text = "[Q / Voz: Veto] READY";
            }
        }

        public void UpdatePrimaryElementHud(string formattedText, Color color, MagicElement elem = MagicElement.None)
        {
            if (primarySpellText == null) return;
            _hasCustomPrimaryHud = true;
            if (!primarySpellText.gameObject.activeSelf)
                primarySpellText.gameObject.SetActive(true);
            if (primarySpellText.text != formattedText)
                primarySpellText.text = formattedText;
            primarySpellText.color = color;

            if (_primaryElementIcon != null && elem != MagicElement.None)
            {
                if (_lastIconElement != elem)
                {
                    _lastIconElement = elem;
                    _primaryElementIcon.sprite = GrimoireIconGenerator.GetIcon(GrimoireIconGenerator.FromElement(elem));
                }
                _primaryElementIcon.color = color;
            }
            if (_rightPanelFrame != null)
                _rightPanelFrame.color = new Color(color.r, color.g, color.b, 0.62f);
        }

        public void UpdateRecastHud(string formattedText, Color color)
        {
            if (_recastSpellText == null) return;
            if (_recastSpellText.text != formattedText)
                _recastSpellText.text = formattedText;
            _recastSpellText.color = color;
        }

        public void UpdateParryHud(string formattedText, Color color)
        {
            if (secondarySpellText == null) return;
            if (!secondarySpellText.gameObject.activeSelf)
                secondarySpellText.gameObject.SetActive(true);
            if (secondarySpellText.text != formattedText)
                secondarySpellText.text = formattedText;
            secondarySpellText.color = color;
        }
    }
}
