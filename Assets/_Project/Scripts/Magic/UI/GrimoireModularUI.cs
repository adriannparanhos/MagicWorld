using System;
using System.Collections.Generic;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Visuals;
using MagicWorld.Menu;
using MagicWorld.Networking;
using MagicWorld.UI;
using MagicWorld.Voice;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace MagicWorld.Magic.UI
{
    /// <summary>
    /// Novo Grimório Modular (Tecla G) estilo Anime Arcano (#0B1020 + bordas douradas/ciano):
    /// - Posicionado à esquerda (~38% da tela) para deixar o LiveSpellSculptor 3D 100% visível ao vivo.
    /// - Abas para até 3 Círculos + toggle Interligar + banner automático das 21 Fusões.
    /// - Seletores de 7 Elementos, 4 Formas, 4 Direções, 5 Localizações, 3 Efeitos, Timing e Clavis/Porta.
    /// - Botão "Conjurar / Testar" limpa foco do EventSystem, trava o cursor e devolve a câmera/movimento imediatamente!
    /// </summary>
    public sealed class GrimoireModularUI : MonoBehaviour
    {
        public static GrimoireModularUI Instance { get; private set; }

        public event Action<SpellBlueprint> OnModularSpellCastRequested;

        private GameObject _panelRoot;
        private SpellBlueprint _draft;
        private int _selectedCircleIndex;
        private bool _isOpen;

        private TMP_Text _fusionBannerText;
        private TMP_Text _statsText;
        private Image _linkToggleBg;
        private TMP_Text _linkToggleLabel;
        private readonly List<Image> _circleTabBgs = new List<Image>();
        private readonly List<TMP_Text> _circleTabLabels = new List<TMP_Text>();

        private readonly Dictionary<MagicElement, Image> _elemBtns = new Dictionary<MagicElement, Image>();
        private readonly Dictionary<InvocationShape, Image> _shapeBtns = new Dictionary<InvocationShape, Image>();
        private readonly Dictionary<SpellTrajectory, Image> _trajBtns = new Dictionary<SpellTrajectory, Image>();
        private readonly Dictionary<CastLocation, Image> _locBtns = new Dictionary<CastLocation, Image>();
        private readonly Dictionary<SpellEffectMode, Image> _effBtns = new Dictionary<SpellEffectMode, Image>();
        private readonly Dictionary<OuterRingTrigger, Image> _triggerBtns = new Dictionary<OuterRingTrigger, Image>();

        public bool IsOpen => _isOpen;
        public SpellBlueprint CurrentDraft => _draft;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            _draft = SpellBlueprint.CreateDefault();

            // Desativa o GrimoireHudView legado na cena para evitar conflito na tecla G
            GrimoireHudView legacy = FindAnyObjectByType<GrimoireHudView>(FindObjectsInactive.Include);
            if (legacy != null)
            {
                legacy.SetOpen(false);
                legacy.enabled = false;
            }

            BuildUI();
            SetOpen(false);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (kb.gKey.wasPressedThisFrame)
            {
                SetOpen(!_isOpen);
            }
            else if (_isOpen && kb.escapeKey.wasPressedThisFrame)
            {
                SetOpen(false);
            }
        }

        public void SetOpen(bool open)
        {
            _isOpen = open;
            if (_panelRoot != null) _panelRoot.SetActive(open);

            VoiceSpellRecorder voice = FindAnyObjectByType<VoiceSpellRecorder>();
            if (voice != null) voice.IsVoiceInputBlocked = open;

            if (open)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                RefreshUI();
                PushLiveSculpt();
            }
            else
            {
                if (EventSystem.current != null)
                    EventSystem.current.SetSelectedGameObject(null);

                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;

                if (NetworkMagePlayer.LocalPlayer != null)
                {
                    NetworkMagePlayer.LocalPlayer.RestoreControlFromUI(0.20f);
                    LiveSpellSculptor sculptor = NetworkMagePlayer.LocalPlayer.GetComponent<LiveSpellSculptor>();
                    if (sculptor != null) sculptor.ClearSculptLocal();
                }
            }
        }

        private void BuildUI()
        {
            Canvas canvas = GetComponentInParent<Canvas>() ?? FindAnyObjectByType<Canvas>();
            Transform parent = canvas != null ? canvas.transform : transform;

            _panelRoot = MenuUIHelpers.CreateBorderedPanel(parent, "GrimoireModularPanel",
                new Vector2(0.015f, 0.03f), new Vector2(0.415f, 0.97f),
                MenuUIHelpers.PanelBg, MenuUIHelpers.GoldAccent, cornerOrnaments: true);

            MenuUIHelpers.AddVBox(_panelRoot, spacing: 8f, padding: 16);

            MenuUIHelpers.CreateLabel(_panelRoot.transform, "GRIMÓRIO ARCANO [G]", 26f, MenuUIHelpers.GoldAccent, TextAlignmentOptions.Center, FontStyles.Bold, 34f);
            MenuUIHelpers.CreateArcaneDivider(_panelRoot.transform, MenuUIHelpers.GoldAccent, 12f);

            // Abas de até 3 Círculos + Interligar
            GameObject tabRow = MenuUIHelpers.CreateRow(_panelRoot.transform, 38f, 6f);
            for (int i = 0; i < SpellBlueprint.MaxCircles; i++)
            {
                int idx = i;
                MenuUIHelpers.CreateButton(tabRow.transform, $"Círculo {i + 1}", MenuUIHelpers.TabInactive,
                    () => SelectOrAddCircle(idx), 38f, 15f, out TMP_Text lbl, out Image bg, MenuUIHelpers.GoldAccent);
                _circleTabBgs.Add(bg);
                _circleTabLabels.Add(lbl);
            }
            MenuUIHelpers.CreateButton(tabRow.transform, "Interligar: ON", MenuUIHelpers.BtnActive, ToggleLinked, 38f, 14f, out _linkToggleLabel, out _linkToggleBg, MenuUIHelpers.CyanBorder);

            // Banner da Fusão / Elemento Ativo
            _fusionBannerText = MenuUIHelpers.CreateLabel(_panelRoot.transform, "", 17f, MenuUIHelpers.CyanBorder, TextAlignmentOptions.Center, FontStyles.Bold, 26f);

            // 1. Elementos Base (7)
            MenuUIHelpers.CreateLabel(_panelRoot.transform, "ELEMENTO DO CÍRCULO (7):", 14f, MenuUIHelpers.SoftText, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, 20f);
            GameObject elRow1 = MenuUIHelpers.CreateRow(_panelRoot.transform, 34f, 5f);
            GameObject elRow2 = MenuUIHelpers.CreateRow(_panelRoot.transform, 34f, 5f);
            AddElemBtn(elRow1.transform, MagicElement.Aqua, "💧 Aqua");
            AddElemBtn(elRow1.transform, MagicElement.Ignis, "🔥 Ignis");
            AddElemBtn(elRow1.transform, MagicElement.Terra, "◆ Terra");
            AddElemBtn(elRow1.transform, MagicElement.Ventus, "🌀 Ventus");
            AddElemBtn(elRow2.transform, MagicElement.Lux, "✦ Lux");
            AddElemBtn(elRow2.transform, MagicElement.Umbra, "☾ Umbra");
            AddElemBtn(elRow2.transform, MagicElement.Gravis, "◎ Gravis");

            // 2. Formas (4)
            MenuUIHelpers.CreateLabel(_panelRoot.transform, "FORMA / CÍRCULO (4):", 14f, MenuUIHelpers.SoftText, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, 20f);
            GameObject shapeRow = MenuUIHelpers.CreateRow(_panelRoot.transform, 34f, 5f);
            AddShapeBtn(shapeRow.transform, InvocationShape.Trias, "△ Trias");
            AddShapeBtn(shapeRow.transform, InvocationShape.Penta, "☆ Penta");
            AddShapeBtn(shapeRow.transform, InvocationShape.Quadra, "□ Quadra");
            AddShapeBtn(shapeRow.transform, InvocationShape.Custos, "♜ Custos");

            // 3. Trajetórias (5)
            MenuUIHelpers.CreateLabel(_panelRoot.transform, "TRAJETÓRIA (5):", 14f, MenuUIHelpers.SoftText, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, 20f);
            GameObject trajRow1 = MenuUIHelpers.CreateRow(_panelRoot.transform, 32f, 5f);
            GameObject trajRow2 = MenuUIHelpers.CreateRow(_panelRoot.transform, 32f, 5f);
            AddTrajBtn(trajRow1.transform, SpellTrajectory.Vor, "↑ Vor");
            AddTrajBtn(trajRow1.transform, SpellTrajectory.Sequor, "◎ Sequor");
            AddTrajBtn(trajRow1.transform, SpellTrajectory.Spargo, "⋔ Spargo");
            AddTrajBtn(trajRow2.transform, SpellTrajectory.Reverbero, "⚡ Reverbero");
            AddTrajBtn(trajRow2.transform, SpellTrajectory.Redeo, "↩ Redeo");

            // 4. Localização (3)
            MenuUIHelpers.CreateLabel(_panelRoot.transform, "LOCALIZAÇÃO (3):", 14f, MenuUIHelpers.SoftText, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, 20f);
            GameObject locRow = MenuUIHelpers.CreateRow(_panelRoot.transform, 32f, 5f);
            AddLocBtn(locRow.transform, CastLocation.Locus, "• Locus");
            AddLocBtn(locRow.transform, CastLocation.Surgo, "↑ Surgo");
            AddLocBtn(locRow.transform, CastLocation.Cado, "↓ Cado");

            // 5. Efeito (4)
            MenuUIHelpers.CreateLabel(_panelRoot.transform, "MODO DE DISPARO (4):", 14f, MenuUIHelpers.SoftText, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, 20f);
            GameObject effRow = MenuUIHelpers.CreateRow(_panelRoot.transform, 34f, 5f);
            AddEffBtn(effRow.transform, SpellEffectMode.Flux, "~ Flux");
            AddEffBtn(effRow.transform, SpellEffectMode.Pulsus, "••• Pulsus");
            AddEffBtn(effRow.transform, SpellEffectMode.Fragor, "✸ Fragor");
            AddEffBtn(effRow.transform, SpellEffectMode.Muta, "⏱ Muta");

            // 6. Anel Externo
            MenuUIHelpers.CreateLabel(_panelRoot.transform, "ANEL EXTERNO:", 14f, MenuUIHelpers.SoftText, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, 20f);
            GameObject trigRow = MenuUIHelpers.CreateRow(_panelRoot.transform, 34f, 5f);
            AddTriggerBtn(trigRow.transform, OuterRingTrigger.Clavis, "◯ Clavis");
            AddTriggerBtn(trigRow.transform, OuterRingTrigger.Porta, "◌ Porta");

            // Stats
            _statsText = MenuUIHelpers.CreateLabel(_panelRoot.transform, "", 15f, MenuUIHelpers.SoftText, TextAlignmentOptions.Center, FontStyles.Normal, 26f);

            // Rodapé: Conjurar / Testar + Limpar
            MenuUIHelpers.CreateArcaneDivider(_panelRoot.transform, MenuUIHelpers.CyanBorder, 10f);
            GameObject footRow = MenuUIHelpers.CreateRow(_panelRoot.transform, 46f, 10f);
            MenuUIHelpers.CreateButton(footRow.transform, "✦  Conjurar / Testar", MenuUIHelpers.BtnPrimary, HandleCastAndClose, 46f, 18f, out _, out _, MenuUIHelpers.GoldAccent);
            MenuUIHelpers.CreateButton(footRow.transform, "Limpar", MenuUIHelpers.BtnDanger, HandleClear, 46f, 17f, out _, out _, new Color(1f, 0.45f, 0.45f));
        }

        private void AddElemBtn(Transform parent, MagicElement e, string lbl)
        {
            MenuUIHelpers.CreateButton(parent, lbl, MenuUIHelpers.BtnNormal, () => { ActiveCircle().element = e; OnDraftEdited(); }, 34f, 14f, out _, out Image bg, MenuUIHelpers.CyanBorder);
            _elemBtns[e] = bg;
        }
        private void AddShapeBtn(Transform parent, InvocationShape s, string lbl)
        {
            MenuUIHelpers.CreateButton(parent, lbl, MenuUIHelpers.BtnNormal, () => { ActiveCircle().shape = s; OnDraftEdited(); }, 34f, 14f, out _, out Image bg, MenuUIHelpers.GoldAccent);
            _shapeBtns[s] = bg;
        }
        private void AddTrajBtn(Transform parent, SpellTrajectory t, string lbl)
        {
            MenuUIHelpers.CreateButton(parent, lbl, MenuUIHelpers.BtnNormal, () => { ActiveCircle().trajectory = t; OnDraftEdited(); }, 32f, 13f, out _, out Image bg, MenuUIHelpers.CyanBorder);
            _trajBtns[t] = bg;
        }
        private void AddLocBtn(Transform parent, CastLocation l, string lbl)
        {
            MenuUIHelpers.CreateButton(parent, lbl, MenuUIHelpers.BtnNormal, () => { ActiveCircle().location = l; OnDraftEdited(); }, 32f, 13f, out _, out Image bg, MenuUIHelpers.CyanBorder);
            _locBtns[l] = bg;
        }
        private void AddEffBtn(Transform parent, SpellEffectMode m, string lbl)
        {
            MenuUIHelpers.CreateButton(parent, lbl, MenuUIHelpers.BtnNormal, () => { ActiveCircle().effectMode = m; OnDraftEdited(); }, 34f, 14f, out _, out Image bg, MenuUIHelpers.GoldAccent);
            _effBtns[m] = bg;
        }
        private void AddTriggerBtn(Transform parent, OuterRingTrigger tr, string lbl)
        {
            MenuUIHelpers.CreateButton(parent, lbl, MenuUIHelpers.BtnNormal, () => { _draft.outerTrigger = tr; OnDraftEdited(); }, 34f, 14f, out _, out Image bg, MenuUIHelpers.GoldAccent);
            _triggerBtns[tr] = bg;
        }

        private MagicCircleData ActiveCircle()
        {
            _draft.Sanitize();
            _selectedCircleIndex = Mathf.Clamp(_selectedCircleIndex, 0, _draft.circles.Count - 1);
            return _draft.circles[_selectedCircleIndex];
        }

        private void SelectOrAddCircle(int index)
        {
            if (index >= _draft.circles.Count && _draft.circles.Count < SpellBlueprint.MaxCircles)
            {
                MagicCircleData clone = ActiveCircle().Clone();
                _draft.circles.Add(clone);
                _selectedCircleIndex = _draft.circles.Count - 1;
            }
            else if (index < _draft.circles.Count)
            {
                _selectedCircleIndex = index;
            }
            OnDraftEdited();
        }

        private void ToggleLinked()
        {
            _draft.combineMode = (CircleCombineMode)(((int)_draft.combineMode + 1) % 3);
            OnDraftEdited();
        }

        private void OnDraftEdited()
        {
            RefreshUI();
            PushLiveSculpt();
        }

        private void PushLiveSculpt()
        {
            if (NetworkMagePlayer.LocalPlayer == null) return;
            LiveSpellSculptor sculptor = NetworkMagePlayer.LocalPlayer.GetComponent<LiveSpellSculptor>();
            if (sculptor != null) sculptor.SetDraftLocal(_draft);
        }

        public void HandleCastAndClose()
        {
            SpellBlueprint toCast = _draft.Clone();
            toCast.Sanitize();
            SetOpen(false);
            OnModularSpellCastRequested?.Invoke(toCast);
        }

        private void HandleClear()
        {
            _draft = SpellBlueprint.CreateDefault();
            _selectedCircleIndex = 0;
            OnDraftEdited();
        }

        private void RefreshUI()
        {
            MagicCircleData cur = ActiveCircle();
            ResolvedElementProfile prof = ElementalFusionResolver.Resolve(_draft);

            for (int i = 0; i < _circleTabBgs.Count; i++)
            {
                bool exists = i < _draft.circles.Count;
                _circleTabBgs[i].color = (exists && i == _selectedCircleIndex) ? MenuUIHelpers.TabActive : MenuUIHelpers.TabInactive;
                _circleTabLabels[i].text = exists ? $"Círculo {i + 1}" : $"Círculo {i + 1} (+)";
            }

            if (_linkToggleLabel != null)
            {
                _linkToggleLabel.text = _draft.combineMode == CircleCombineMode.Fusion
                    ? "Modo: Fusão"
                    : (_draft.combineMode == CircleCombineMode.OnHitTrigger ? "Modo: Gatilho" : "Modo: Hospedeiro");
            }
            if (_linkToggleBg != null)
                _linkToggleBg.color = _draft.HasMultipleCircles ? MenuUIHelpers.BtnActive : MenuUIHelpers.BtnNormal;

            if (_fusionBannerText != null)
            {
                _fusionBannerText.text = prof.IsFusion
                    ? $"✦ FUSÃO ATIVA: {prof.DialectWord} ({prof.DisplayName})!"
                    : $"Elemento Base: {prof.DialectWord} ({prof.DisplayName})";
                _fusionBannerText.color = prof.PrimaryColor;
            }

            if (_statsText != null)
            {
                _statsText.text = $"Círculos: {_draft.circles.Count}/3  |  Custo: {Mathf.CeilToInt(prof.ManaCost)} MP  |  Dano Base: {Mathf.RoundToInt(prof.BaseDamage)}  |  Gatilho: {_draft.outerTrigger}";
            }

            foreach (var kvp in _elemBtns) kvp.Value.color = kvp.Key == cur.element ? MenuUIHelpers.BtnActive : MenuUIHelpers.BtnNormal;
            foreach (var kvp in _shapeBtns) kvp.Value.color = kvp.Key == cur.shape ? MenuUIHelpers.BtnActive : MenuUIHelpers.BtnNormal;
            foreach (var kvp in _trajBtns) kvp.Value.color = kvp.Key == cur.trajectory ? MenuUIHelpers.BtnActive : MenuUIHelpers.BtnNormal;
            foreach (var kvp in _locBtns) kvp.Value.color = kvp.Key == cur.location ? MenuUIHelpers.BtnActive : MenuUIHelpers.BtnNormal;
            foreach (var kvp in _effBtns) kvp.Value.color = kvp.Key == cur.effectMode ? MenuUIHelpers.BtnActive : MenuUIHelpers.BtnNormal;
            foreach (var kvp in _triggerBtns) kvp.Value.color = kvp.Key == _draft.outerTrigger ? MenuUIHelpers.BtnActive : MenuUIHelpers.BtnNormal;
        }
    }
}
