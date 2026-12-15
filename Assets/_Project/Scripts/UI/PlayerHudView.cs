using MagicWorld.Core;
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

        private void Awake()
        {
            _healthProvider = healthProviderSource as IHealthProvider;
            _manaProvider = manaProviderSource as IManaProvider;
            _spellProvider = spellProviderSource as ISpellCooldownProvider;
            ApplyCustomBarFrames();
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

            // Ajusta levemente o preenchimento interno para encaixar dentro da moldura metálica
            RectTransform fillRt = fillImg.rectTransform;
            fillRt.offsetMin = new Vector2(8f, 5f);
            fillRt.offsetMax = new Vector2(-8f, -5f);

            Transform existing = barRoot.Find(frameName);
            GameObject frameGo = existing != null ? existing.gameObject : new GameObject(frameName, typeof(RectTransform), typeof(Image));
            if (existing == null) frameGo.transform.SetParent(barRoot, false);

            RectTransform fRt = frameGo.GetComponent<RectTransform>();
            fRt.anchorMin = Vector2.zero;
            fRt.anchorMax = Vector2.one;
            fRt.offsetMin = new Vector2(-4f, -4f);
            fRt.offsetMax = new Vector2(4f, 4f);

            Image fImg = frameGo.GetComponent<Image>();
            fImg.sprite = frameSprite;
            fImg.type = Image.Type.Sliced;
            fImg.color = Color.white;
            fImg.raycastTarget = false;

            // Garante que o texto de HP/MP fique sempre por cima da moldura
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
            {
                _healthProvider.OnHealthChanged -= HandleHealthChanged;
            }

            if (_manaProvider != null)
            {
                _manaProvider.OnManaChanged -= HandleManaChanged;
            }

            if (_spellProvider != null)
            {
                _spellProvider.OnSpellCooldownChanged -= HandleSpellCooldownChanged;
            }
        }

        private void HandleHealthChanged(float current, float max)
        {
            float normalized = max > 0f ? Mathf.Clamp01(current / max) : 0f;
            if (healthFillImage != null)
            {
                healthFillImage.fillAmount = normalized;
            }

            if (healthValueText != null)
            {
                healthValueText.text = $"HP {Mathf.CeilToInt(current)}/{Mathf.CeilToInt(max)}";
            }
        }

        private void HandleManaChanged(float current, float max)
        {
            float normalized = max > 0f ? Mathf.Clamp01(current / max) : 0f;
            if (manaFillImage != null)
            {
                manaFillImage.fillAmount = normalized;
            }

            if (manaValueText != null)
            {
                manaValueText.text = $"MP {Mathf.FloorToInt(current)}/{Mathf.CeilToInt(max)}";
            }
        }

        private void HandleSpellCooldownChanged(int slotIndex, float remaining, float duration)
        {
            if (_spellProvider == null)
            {
                return;
            }

            string keyLabel = slotIndex == 0 ? "[LMB]" : "[RMB]";
            string spellName = _spellProvider.GetSpellName(slotIndex);
            string status = remaining > 0.05f ? $"{remaining:0.0}s" : "READY";
            string formatted = $"{keyLabel} {spellName}: {status}";

            if (slotIndex == 0 && primarySpellText != null)
            {
                primarySpellText.text = formatted;
            }
            else if (slotIndex == 1 && secondarySpellText != null)
            {
                // Slot secundário agora exibe o indicador de Parry Arcano ([Q / Voz: Veto])
                secondarySpellText.gameObject.SetActive(true);
                if (string.IsNullOrEmpty(secondarySpellText.text))
                    secondarySpellText.text = "[Q / Voz: Veto] READY";
            }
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
