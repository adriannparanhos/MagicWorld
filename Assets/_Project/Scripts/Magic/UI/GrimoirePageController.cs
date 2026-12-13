using System;
using System.Collections.Generic;
using System.Text;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Visuals;
using MagicWorld.Magic.Voice;
using MagicWorld.Menu;
using MagicWorld.Networking;
using MagicWorld.UI;
using MagicWorld.Voice;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace MagicWorld.Magic.UI
{
    /// <summary>
    /// Controlador do Grimório 3D Diegético (Tecla G) com navegação rápida por teclas 1–7:
    /// - NUNCA destrava o cursor nem bloqueia WASD, pulo ou câmera com o mouse.
    /// - Percorre 7 páginas guiadas virando a folha fisicamente no livro 3D e moldando o LiveSpellSculptor ao vivo.
    /// - Suporta Backspace / Botão Voltar do mouse para retroceder e até 3 círculos interligados com prévia de Fusões.
    /// </summary>
    public sealed class GrimoirePageController : MonoBehaviour
    {
        public static GrimoirePageController Instance { get; private set; }

        public event Action<SpellBlueprint> OnSpellCastRequested;

        private GameObject _overlayPanel;
        private TMP_Text _headerStepText;
        private TMP_Text _pageTitleText;
        private TMP_Text _summaryLineText;
        private TMP_Text _optionsBodyText;
        private TMP_Text _footerHintText;

        public const int TotalPages = 6;

        private SpellBlueprint _draft;
        private int _currentCircleIndex; // 0..2
        private int _currentPage = 1;    // 1..6
        private bool _isOpen;
        private bool _isDictionaryTab;
        private bool _dictionaryDeleteMode;

        public bool IsOpen => _isOpen;
        public bool IsDictionaryTab => _isDictionaryTab;
        public int CurrentPage => _currentPage;
        public int CurrentCircleIndex => _currentCircleIndex;
        public SpellBlueprint CurrentDraft => _draft;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            // Desativa Grimórios antigos em painel para evitar conflito na tecla G
            GrimoireHudView legacy1 = FindAnyObjectByType<GrimoireHudView>(FindObjectsInactive.Include);
            if (legacy1 != null) { legacy1.SetOpen(false); legacy1.enabled = false; }

            GrimoireModularUI legacy2 = FindAnyObjectByType<GrimoireModularUI>(FindObjectsInactive.Include);
            if (legacy2 != null) { legacy2.SetOpen(false); legacy2.enabled = false; }

            _draft = SpellBlueprint.CreateDefault();
            BuildDiegeticOverlay();
            SetOpen(false, notifyNetwork: false);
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
                return;
            }

            if (!_isOpen) return;

            if (kb.escapeKey.wasPressedThisFrame)
            {
                SetOpen(false);
                return;
            }

            if (kb.tabKey.wasPressedThisFrame)
            {
                _isDictionaryTab = !_isDictionaryTab;
                _dictionaryDeleteMode = false;
                TriggerPageFlip(forward: _isDictionaryTab);
                RefreshOverlayText();
                return;
            }

            if (_isDictionaryTab && kb.xKey.wasPressedThisFrame)
            {
                _dictionaryDeleteMode = !_dictionaryDeleteMode;
                RefreshOverlayText();
                return;
            }

            bool backPressed = kb.backspaceKey.wasPressedThisFrame ||
                               (Mouse.current != null && Mouse.current.backButton.wasPressedThisFrame);
            if (backPressed)
            {
                if (_isDictionaryTab)
                {
                    _isDictionaryTab = false;
                    _dictionaryDeleteMode = false;
                    TriggerPageFlip(forward: false);
                    RefreshOverlayText();
                }
                else
                {
                    GoPreviousPage();
                }
                return;
            }

            int digit = ReadPressedDigit1To10(kb);
            if (digit > 0)
            {
                if (_isDictionaryTab)
                {
                    if (digit <= 7) SelectDictionarySlot(digit);
                }
                else
                {
                    SelectOption(digit);
                }
            }
        }

        public void SetOpen(bool open, bool notifyNetwork = true)
        {
            _isOpen = open;
            if (_overlayPanel != null) _overlayPanel.SetActive(open);

            // Bloqueia apenas push-to-talk V enquanto folheia; WASD, Pulo, Mouse e Cursor permanecem 100% livres!
            VoiceSpellRecorder voice = FindAnyObjectByType<VoiceSpellRecorder>();
            if (voice != null) voice.IsVoiceInputBlocked = open;

            if (open)
            {
                _draft = SpellBlueprint.CreateDefault();
                _currentCircleIndex = 0;
                _currentPage = 1;
                _isDictionaryTab = false;
                _dictionaryDeleteMode = false;
                RefreshOverlayText();
                PushLiveSculpt();
            }
            else
            {
                ClearLiveSculpt();
            }

            if (notifyNetwork && NetworkMagePlayer.LocalPlayer != null)
            {
                NetworkMagePlayer.LocalPlayer.SetGrimoireOpenLocal(open);
            }
        }

        public void SelectOption(int num)
        {
            if (!_isOpen) return;
            MagicCircleData cur = GetActiveCircle();

            switch (_currentPage)
            {
                case 1: // Elemento (1..7)
                    if (num < 1 || num > 7) return;
                    cur.element = (MagicElement)num; // Aqua=1 .. Gravis=7
                    AdvancePage(2);
                    break;

                case 2: // Forma (1..7) — fluxo contextual inteligente!
                    if (num < 1 || num > 7) return;
                    cur.shape = (InvocationShape)(num - 1); // Orbis=0 .. Gladius=6
                    if (cur.shape == InvocationShape.Orbis || cur.shape == InvocationShape.Saltus || cur.shape == InvocationShape.Gladius)
                    {
                        // Orbis, Saltus e Gladius atuam no conjurador/corpo-a-corpo: pulam Trajetória (3) e Localização (4)
                        cur.trajectory = SpellTrajectory.Vor;
                        cur.location = CastLocation.Locus;
                        AdvancePage(5);
                    }
                    else if (cur.shape == InvocationShape.Quadra || cur.shape == InvocationShape.Custos)
                    {
                        // Quadra e Custos pulam Trajetória (3) e vão para Localização contextual (4)
                        cur.trajectory = SpellTrajectory.Vor;
                        AdvancePage(4);
                    }
                    else
                    {
                        AdvancePage(3);
                    }
                    break;

                case 3: // Trajetória (1..10: teclas 1-9 e 0) — apenas Trias/Penta
                    if (num < 1 || num > 10) return;
                    cur.trajectory = (SpellTrajectory)(num - 1); // Vor=0 .. Gyrus=9
                    AdvancePage(4);
                    break;

                case 4: // Localização (Quadra/Custos: 1..2 | Penta: 1..3 Surgo/Cado/Circum | Trias: 1..4 Locus/Surgo/Cado/Circum)
                    if (cur.shape == InvocationShape.Quadra || cur.shape == InvocationShape.Custos)
                    {
                        if (num < 1 || num > 2) return;
                        cur.location = num == 1 ? CastLocation.Locus : CastLocation.Surgo;
                        AdvancePage(5);
                    }
                    else if (cur.shape == InvocationShape.Penta)
                    {
                        if (num < 1 || num > 3) return;
                        cur.location = num == 1 ? CastLocation.Surgo : (num == 2 ? CastLocation.Cado : CastLocation.Circum);
                        AdvancePage(5);
                    }
                    else
                    {
                        if (num < 1 || num > 4) return;
                        cur.location = (CastLocation)(num - 1); // Locus=0 .. Circum=3
                        AdvancePage(5);
                    }
                    break;

                case 5: // Efeito (Penta: 1..7 | Trias: 1..5 Flux/Pulsus/Fragor/Fissura/Muta | Outros: 1..3)
                    if (cur.shape == InvocationShape.Penta)
                    {
                        if (num < 1 || num > 7) return;
                        cur.effectMode = (SpellEffectMode)(num - 1); // Flux=0 .. Muta=6
                    }
                    else if (cur.shape == InvocationShape.Trias)
                    {
                        if (num < 1 || num > 5) return;
                        cur.effectMode = num <= 3 ? (SpellEffectMode)(num - 1) : (num == 4 ? SpellEffectMode.Fissura : SpellEffectMode.Muta);
                    }
                    else
                    {
                        if (num < 1 || num > 3) return;
                        cur.effectMode = (SpellEffectMode)(num - 1);
                    }
                    AdvancePage(6);
                    break;

                case 6: // Selar (1), Armadilha (2), + Adicionar Círculo Fusão (3) ou Encadear no Impacto Trigger (4)
                    if (num == 1)
                    {
                        _draft.outerTrigger = OuterRingTrigger.Clavis;
                        FinalizeAndCast();
                    }
                    else if (num == 2)
                    {
                        _draft.outerTrigger = OuterRingTrigger.Porta;
                        FinalizeAndCast();
                    }
                    else if (num == 3 && _draft.circles.Count < SpellBlueprint.MaxCircles)
                    {
                        MagicCircleData next = cur.Clone();
                        _draft.circles.Add(next);
                        _draft.isLinked = true;
                        if (_draft.combineMode != CircleCombineMode.OnHitTrigger)
                            _draft.combineMode = CircleCombineMode.Fusion;
                        _currentCircleIndex = _draft.circles.Count - 1;
                        AdvancePage(1);
                    }
                    else if (num == 4 && _draft.circles.Count < SpellBlueprint.MaxCircles)
                    {
                        MagicCircleData next = new MagicCircleData();
                        _draft.circles.Add(next);
                        _draft.isLinked = true;
                        _draft.combineMode = CircleCombineMode.OnHitTrigger;
                        _currentCircleIndex = _draft.circles.Count - 1;
                        AdvancePage(1);
                    }
                    break;
            }
        }

        public void GoPreviousPage()
        {
            if (!_isOpen) return;

            MagicCircleData cur = GetActiveCircle();
            if (_currentPage > 1)
            {
                if (_currentPage == 5 && (cur.shape == InvocationShape.Orbis || cur.shape == InvocationShape.Saltus || cur.shape == InvocationShape.Gladius))
                    _currentPage = 2; // Pula Localização e Trajetória de volta para Forma
                else if (_currentPage == 4 && (cur.shape == InvocationShape.Quadra || cur.shape == InvocationShape.Custos))
                    _currentPage = 2; // Pula Trajetória de volta para Forma
                else
                    _currentPage--;
            }
            else if (_currentCircleIndex > 0)
            {
                // Volta para a Página 6 do círculo anterior removendo o círculo inacabado
                if (_draft.circles.Count > _currentCircleIndex)
                    _draft.circles.RemoveAt(_currentCircleIndex);
                _currentCircleIndex--;
                _draft.isLinked = _draft.circles.Count > 1;
                _currentPage = TotalPages;
            }
            else
            {
                return;
            }

            TriggerPageFlip(forward: false);
            PushLiveSculpt();
            RefreshOverlayText();
        }

        private static (int step, int total) GetContextualPageProgress(InvocationShape shape, int rawPage)
        {
            bool isFourStep = shape == InvocationShape.Orbis || shape == InvocationShape.Saltus || shape == InvocationShape.Gladius;
            bool isFiveStep = shape == InvocationShape.Quadra || shape == InvocationShape.Custos;

            if (rawPage <= 2)
                return (rawPage, isFourStep ? 4 : (isFiveStep ? 5 : TotalPages));

            if (isFourStep)
                return (rawPage == 5 ? 3 : 4, 4);

            if (isFiveStep)
                return (rawPage - 1, 5); // 4->3, 5->4, 6->5

            return (rawPage, TotalPages);
        }

        private void AdvancePage(int nextPage)
        {
            _currentPage = nextPage;
            TriggerPageFlip(forward: true);
            PushLiveSculpt();
            RefreshOverlayText();
        }

        private void SelectDictionarySlot(int slot1Based)
        {
            IReadOnlyList<SpellDictionaryEntry> entries = SpellDictionary.Shared.GetAllEntries();
            int idx = slot1Based - 1;
            if (idx < 0 || idx >= entries.Count) return;

            SpellDictionaryEntry chosen = entries[idx];
            if (_dictionaryDeleteMode)
            {
                SpellDictionary.Shared.RemoveSpell(chosen.customName);
                _dictionaryDeleteMode = false;
                RefreshOverlayText();
                return;
            }

            // Dispara a magia salva diretamente (sem abrir janela de nomeação, pois já está no dicionário)
            SpellBlueprint toCast = chosen.blueprint.Clone();
            toCast.Sanitize();
            SetOpen(false);
            DispatchCast(toCast, notifyNamingFlow: false);
        }

        private void FinalizeAndCast()
        {
            SpellBlueprint toCast = _draft.Clone();
            toCast.Sanitize();
            ResolvedElementProfile prof = ElementalFusionResolver.Resolve(toCast);
            Debug.Log($"[Grimoire] Finalizando magia: {prof.DialectWord} | Forma={toCast.PrimaryCircle.shape} | Efeito={toCast.PrimaryCircle.effectMode} | Gatilho={toCast.outerTrigger} | Circulos={toCast.circles.Count}");

            SetOpen(false);
            DispatchCast(toCast, notifyNamingFlow: true);
        }

        private void DispatchCast(SpellBlueprint toCast, bool notifyNamingFlow)
        {
            if (notifyNamingFlow)
            {
                // Fluxo B: inicia janela de 5s ("Segure [RMB] para nomear esta magia...")
                VoiceSpellController.Instance?.NotifyGrimoireSpellCast(toCast);
            }

            if (OnSpellCastRequested != null)
            {
                OnSpellCastRequested.Invoke(toCast);
                return;
            }

            // Fallback direto caso nenhum listener esteja conectado
            NetworkMagePlayer local = NetworkMagePlayer.LocalPlayer ?? FindAnyObjectByType<NetworkMagePlayer>();
            if (local != null)
            {
                NetworkSpellCaster caster = local.GetComponent<NetworkSpellCaster>();
                if (caster != null)
                {
                    Camera cam = local.PlayerCamera != null ? local.PlayerCamera : Camera.main;
                    Vector3 origin = local.SpellSpawnPoint != null ? local.SpellSpawnPoint.position : local.transform.position + Vector3.up * 1.45f;
                    Vector3 dir = cam != null ? cam.transform.forward : local.transform.forward;
                    Vector3 aimPt = origin + dir * 24f;
                    if (cam != null && Physics.Raycast(cam.transform.position, dir, out RaycastHit hit, 50f, ~0, QueryTriggerInteraction.Ignore))
                        aimPt = hit.point;
                    caster.RequestCastModularSpell(toCast, origin, dir, aimPt);
                }
            }
            else
            {
                Debug.LogWarning("[Grimoire] Nenhum NetworkMagePlayer local encontrado para conjurar!");
            }
        }

        private void TriggerPageFlip(bool forward)
        {
            if (NetworkMagePlayer.LocalPlayer != null)
            {
                NetworkMagePlayer.LocalPlayer.TriggerGrimoirePageFlipLocal(forward);
            }
        }

        private void PushLiveSculpt()
        {
            if (NetworkMagePlayer.LocalPlayer == null) return;
            LiveSpellSculptor sculptor = NetworkMagePlayer.LocalPlayer.GetComponent<LiveSpellSculptor>();
            if (sculptor != null) sculptor.SetDraftLocal(_draft);
        }

        private void ClearLiveSculpt()
        {
            if (NetworkMagePlayer.LocalPlayer == null) return;
            LiveSpellSculptor sculptor = NetworkMagePlayer.LocalPlayer.GetComponent<LiveSpellSculptor>();
            if (sculptor != null) sculptor.ClearSculptLocal();
        }

        private MagicCircleData GetActiveCircle()
        {
            _draft.Sanitize();
            _currentCircleIndex = Mathf.Clamp(_currentCircleIndex, 0, _draft.circles.Count - 1);
            return _draft.circles[_currentCircleIndex];
        }

        private void BuildDiegeticOverlay()
        {
            // Cria um Canvas ScreenSpaceOverlay dedicado para NUNCA cair por engano em um WorldSpace Canvas (ex: WorldHealthBar)
            GameObject canvasGo = new GameObject("GrimoireOverlayCanvas", typeof(Canvas), typeof(CanvasScaler));
            canvasGo.transform.SetParent(transform, false);
            Canvas canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 60;

            CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            // Painel limpo ancorado no canto inferior esquerdo sobre o livro 3D (sem bloquear mira nem cajado)
            _overlayPanel = MenuUIHelpers.CreateBorderedPanel(canvas.transform, "GrimoireDiegeticOverlay",
                new Vector2(0.015f, 0.08f), new Vector2(0.385f, 0.58f),
                new Color(0.043f, 0.063f, 0.125f, 0.90f), MenuUIHelpers.GoldAccent, cornerOrnaments: true);

            // Nunca intercepta cliques de mouse para manter combate/câmera 100% livres
            Image bgImg = _overlayPanel.GetComponent<Image>();
            if (bgImg != null) bgImg.raycastTarget = false;

            MenuUIHelpers.AddVBox(_overlayPanel, spacing: 6f, padding: 18);

            _headerStepText = MenuUIHelpers.CreateLabel(_overlayPanel.transform, "CIRCULO 1/3  |  PAGINA 1/6", 17f, MenuUIHelpers.CyanBorder, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, 24f);
            _pageTitleText = MenuUIHelpers.CreateLabel(_overlayPanel.transform, "1. ELEMENTO", 24f, MenuUIHelpers.GoldAccent, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, 32f);
            MenuUIHelpers.CreateArcaneDivider(_overlayPanel.transform, MenuUIHelpers.GoldAccent, 10f);

            _summaryLineText = MenuUIHelpers.CreateLabel(_overlayPanel.transform, "", 16f, MenuUIHelpers.SoftText, TextAlignmentOptions.MidlineLeft, FontStyles.Italic, 24f);

            _optionsBodyText = MenuUIHelpers.CreateLabel(_overlayPanel.transform, "", 20f, Color.white, TextAlignmentOptions.TopLeft, FontStyles.Normal, 250f);
            LayoutElement bodyLe = _optionsBodyText.GetComponent<LayoutElement>();
            bodyLe.flexibleHeight = 1f;
            _optionsBodyText.lineSpacing = 10f;

            MenuUIHelpers.CreateArcaneDivider(_overlayPanel.transform, MenuUIHelpers.CyanBorder, 8f);
            _footerHintText = MenuUIHelpers.CreateLabel(_overlayPanel.transform, "[1-9 / 0] Escolher  |  [Tab] Dicionario  |  [Backspace] Voltar  |  [G] Fechar", 14f, MenuUIHelpers.CyanBorder, TextAlignmentOptions.Center, FontStyles.Bold, 22f);
        }

        private void RefreshOverlayText()
        {
            if (_headerStepText == null) return;

            if (_isDictionaryTab)
            {
                IReadOnlyList<SpellDictionaryEntry> entries = SpellDictionary.Shared.GetAllEntries();
                _headerStepText.text = $"DICIONARIO PESSOAL  |  {entries.Count} MAGIA(S) SALVA(S)";
                _pageTitleText.text = _dictionaryDeleteMode ? "APAGAR MAGIA (ESCOLHA 1-7)" : "MAGIAS SALVAS (VOZ / ATALHO)";
                _summaryLineText.text = _dictionaryDeleteMode
                    ? "MODO APAGAR ATIVO: pressione [1-7] para remover ou [X] para cancelar"
                    : "Pressione [1-7] para conjurar  |  [X] Apagar  |  [Tab] Voltar ao Grimorio";
                _summaryLineText.color = _dictionaryDeleteMode ? new Color(1f, 0.42f, 0.42f) : MenuUIHelpers.CyanBorder;

                if (entries.Count == 0)
                {
                    _optionsBodyText.text = "<color=#A8C4E0>Nenhuma magia salva ainda.\n\nConjure uma magia pelo Grimorio ou Voz e pressione [N] nos 5s seguintes para dar um nome!</color>";
                }
                else
                {
                    StringBuilder sb = new StringBuilder();
                    int limit = Mathf.Min(7, entries.Count);
                    for (int i = 0; i < limit; i++)
                    {
                        SpellDictionaryEntry e = entries[i];
                        MagicCircleData p = e.blueprint.PrimaryCircle;
                        ResolvedElementProfile ep = ElementalFusionResolver.Resolve(e.blueprint);
                        string numCol = _dictionaryDeleteMode ? "#FF5555" : "#E6B85C";
                        sb.AppendLine($"<color={numCol}>[{i + 1}]</color> <b>{e.customName}</b>  <color=#A8C4E0>({ep.DialectWord} | {p.shape} | {p.trajectory} | {p.effectMode})</color>");
                    }
                    _optionsBodyText.text = sb.ToString().TrimEnd();
                }
                return;
            }

            ResolvedElementProfile prof = ElementalFusionResolver.Resolve(_draft);
            MagicCircleData activeCircle = GetActiveCircle();
            (int displayStep, int displayTotal) = GetContextualPageProgress(activeCircle.shape, _currentPage);
            _headerStepText.text = $"CIRCULO {_currentCircleIndex + 1}/{SpellBlueprint.MaxCircles}  |  PAGINA {displayStep}/{displayTotal}";

            if (_currentCircleIndex > 0)
            {
                string fusionInfo = prof.IsFusion ? $"* FUSAO: {prof.DialectWord} ({prof.DisplayName})" : $"Base: {_draft.circles[0].element}";
                _summaryLineText.text = $"{fusionInfo}  |  Custo Atual: {Mathf.CeilToInt(prof.ManaCost)} MP";
                _summaryLineText.color = prof.PrimaryColor;
            }
            else
            {
                _summaryLineText.text = $"Moldando em tempo real  |  Custo: {Mathf.CeilToInt(prof.ManaCost)} MP";
                _summaryLineText.color = MenuUIHelpers.SoftText;
            }

            switch (_currentPage)
            {
                case 1:
                    _pageTitleText.text = "1. ELEMENTO";
                    _optionsBodyText.text = BuildElementPageText();
                    break;
                case 2:
                    _pageTitleText.text = "2. FORMA DO CIRCULO";
                    _optionsBodyText.text =
                        "<color=#E6B85C>[1]</color> <b>Orbis (O)</b>  <color=#A8C4E0>(Ao Redor - Escudo/Aura)</color>\n" +
                        "<color=#E6B85C>[2]</color> <b>Trias /_\\</b>  <color=#A8C4E0>(Disparo - Projetil/Feixe)</color>\n" +
                        "<color=#E6B85C>[3]</color> <b>Penta [*]</b>  <color=#A8C4E0>(Em Area - Zona/Chuva)</color>\n" +
                        "<color=#E6B85C>[4]</color> <b>Quadra [ ]</b>  <color=#A8C4E0>(Cerco - Barreira/Prisao)</color>\n" +
                        "<color=#E6B85C>[5]</color> <b>Saltus >></b>  <color=#A8C4E0>(Mobilidade - Blink/Dash/Grapple)</color>\n" +
                        "<color=#E6B85C>[6]</color> <b>Custos (+)</b>  <color=#A8C4E0>(Sentinela / Invocacao Autonoma)</color>\n" +
                        "<color=#E6B85C>[7]</color> <b>Gladius /</b>  <color=#A8C4E0>(Lamina / Corte Elemental)</color>";
                    break;
                case 3:
                    _pageTitleText.text = "3. TRAJETORIA (1-9 / 0)";
                    _optionsBodyText.text =
                        "<color=#E6B85C>[1]</color> <b>Vor</b> <color=#A8C4E0>(Direto)</color>   <color=#E6B85C>[6]</color> <b>Helix</b> <color=#A8C4E0>(Espiral)</color>\n" +
                        "<color=#E6B85C>[2]</color> <b>Arcus</b> <color=#A8C4E0>(Curva)</color>   <color=#E6B85C>[7]</color> <b>Redeo</b> <color=#A8C4E0>(Bumerangue)</color>\n" +
                        "<color=#E6B85C>[3]</color> <b>Sequor</b> <color=#A8C4E0>(Homing)</color>  <color=#E6B85C>[8]</color> <b>Fulgur</b> <color=#A8C4E0>(Zigue-Zague)</color>\n" +
                        "<color=#E6B85C>[4]</color> <b>Spargo</b> <color=#A8C4E0>(Leque 3x)</color> <color=#E6B85C>[9]</color> <b>Subter</b> <color=#A8C4E0>(Subterraneo)</color>\n" +
                        "<color=#E6B85C>[5]</color> <b>Reverbero</b> <color=#A8C4E0>(Ricochete)</color> <color=#E6B85C>[0]</color> <b>Gyrus</b> <color=#A8C4E0>(Orbita 2s)</color>";
                    break;
                case 4:
                    if (activeCircle.shape == InvocationShape.Quadra)
                    {
                        _pageTitleText.text = $"{displayStep}. LOCALIZACAO DO CERCO";
                        _optionsBodyText.text =
                            "<color=#E6B85C>[1]</color> <b>Na Mira (Locus)</b>  <color=#A8C4E0>(Prisao / Zona sob o alvo)</color>\n" +
                            "<color=#E6B85C>[2]</color> <b>A Frente (Surgo)</b>  <color=#A8C4E0>(Muralha defensiva a frente)</color>";
                    }
                    else if (activeCircle.shape == InvocationShape.Custos)
                    {
                        _pageTitleText.text = $"{displayStep}. LOCALIZACAO DA SENTINELA";
                        _optionsBodyText.text =
                            "<color=#E6B85C>[1]</color> <b>Na Mira (Locus)</b>  <color=#A8C4E0>(Invoca onde voce mira)</color>\n" +
                            "<color=#E6B85C>[2]</color> <b>Ao Meu Lado (Surgo)</b>  <color=#A8C4E0>(Invoca junto ao mago)</color>";
                    }
                    else if (activeCircle.shape == InvocationShape.Penta)
                    {
                        _pageTitleText.text = "4. ORIGEM DA AREA (PENTA)";
                        _optionsBodyText.text =
                            "<color=#E6B85C>[1]</color> <b>Surgo</b>  <color=#A8C4E0>(Do Chao p/ Cima — Erupcao/Pilar imediato)</color>\n" +
                            "<color=#E6B85C>[2]</color> <b>Cado</b>  <color=#A8C4E0>(Do Ceu p/ Baixo — Telegrafo 1.3s +40% Dano)</color>\n" +
                            "<color=#E6B85C>[3]</color> <b>Circum</b>  <color=#A8C4E0>(Pinca Lateral — 2 Portais cruzando no alvo)</color>";
                    }
                    else
                    {
                        _pageTitleText.text = "4. LOCALIZACAO";
                        _optionsBodyText.text =
                            "<color=#E6B85C>[1]</color> <b>Locus</b>  <color=#A8C4E0>(Do Cajado)</color>\n" +
                            "<color=#E6B85C>[2]</color> <b>Surgo</b>  <color=#A8C4E0>(Do Chao p/ Cima)</color>\n" +
                            "<color=#E6B85C>[3]</color> <b>Cado</b>  <color=#A8C4E0>(Do Ceu p/ Baixo)</color>\n" +
                            "<color=#E6B85C>[4]</color> <b>Circum</b>  <color=#A8C4E0>(Pinca Lateral — 2 Portais laterais)</color>";
                    }
                    break;
                case 5:
                    if (activeCircle.shape == InvocationShape.Orbis)
                    {
                        _pageTitleText.text = $"{displayStep}. MODO DA AURA ({activeCircle.element})";
                        _optionsBodyText.text =
                            "<color=#E6B85C>[1]</color> <b>Flux</b>  <color=#A8C4E0>(Manter / Continuo — 5 a 6s)</color>\n" +
                            "<color=#E6B85C>[2]</color> <b>Pulsus</b>  <color=#A8C4E0>(Pulso / Repulsao ao redor)</color>\n" +
                            "<color=#E6B85C>[3]</color> <b>Fragor</b>  <color=#A8C4E0>(Retaliacao / Estouro ao expirar)</color>";
                    }
                    else if (activeCircle.shape == InvocationShape.Quadra)
                    {
                        _pageTitleText.text = $"{displayStep}. MODO DO CERCO ({activeCircle.element})";
                        _optionsBodyText.text =
                            "<color=#E6B85C>[1]</color> <b>Flux</b>  <color=#A8C4E0>(Prisao / Jaula com borda punitiva)</color>\n" +
                            "<color=#E6B85C>[2]</color> <b>Pulsus</b>  <color=#A8C4E0>(Zona de Controle pulsante)</color>\n" +
                            "<color=#E6B85C>[3]</color> <b>Fragor</b>  <color=#A8C4E0>(Barreira Solida — explode ao quebrar)</color>";
                    }
                    else if (activeCircle.shape == InvocationShape.Saltus)
                    {
                        _pageTitleText.text = $"{displayStep}. MODO DE MOBILIDADE ({activeCircle.element})";
                        _optionsBodyText.text =
                            "<color=#E6B85C>[1]</color> <b>Flux</b>  <color=#A8C4E0>(Deslocamento Fluido / Alcance)</color>\n" +
                            "<color=#E6B85C>[2]</color> <b>Pulsus</b>  <color=#A8C4E0>(Impulso Agil + Onda)</color>\n" +
                            "<color=#E6B85C>[3]</color> <b>Fragor</b>  <color=#A8C4E0>(Impacto Pesado no Destino)</color>";
                    }
                    else if (activeCircle.shape == InvocationShape.Custos)
                    {
                        _pageTitleText.text = $"{displayStep}. MODO DA SENTINELA ({activeCircle.element})";
                        _optionsBodyText.text =
                            "<color=#E6B85C>[1]</color> <b>Flux</b>  <color=#A8C4E0>(Sentinela Duradoura — 15s)</color>\n" +
                            "<color=#E6B85C>[2]</color> <b>Pulsus</b>  <color=#A8C4E0>(Disparos / Pulsos Rapidos — 12s)</color>\n" +
                            "<color=#E6B85C>[3]</color> <b>Fragor</b>  <color=#A8C4E0>(Detona ao Expirar — 12s)</color>";
                    }
                    else if (activeCircle.shape == InvocationShape.Gladius)
                    {
                        _pageTitleText.text = $"{displayStep}. MODO DA LAMINA ({activeCircle.element})";
                        _optionsBodyText.text =
                            "<color=#E6B85C>[1]</color> <b>Flux</b>  <color=#A8C4E0>(Corte Amplo / Alcance)</color>\n" +
                            "<color=#E6B85C>[2]</color> <b>Pulsus</b>  <color=#A8C4E0>(Combo Rapido em Sequencia)</color>\n" +
                            "<color=#E6B85C>[3]</color> <b>Fragor</b>  <color=#A8C4E0>(Golpe Pesado + Impacto)</color>";
                    }
                    else if (activeCircle.shape == InvocationShape.Penta)
                    {
                        _pageTitleText.text = $"5. EFEITO DE AREA ({activeCircle.element})";
                        _optionsBodyText.text =
                            "<color=#E6B85C>[1]</color> <b>Flux</b> <color=#A8C4E0>(Pilar 3.5s)</color>   <color=#E6B85C>[5]</color> <b>Ruptura</b> <color=#A8C4E0>(Cataclismo)</color>\n" +
                            "<color=#E6B85C>[2]</color> <b>Pulsus</b> <color=#A8C4E0>(Ondas)</color>   <color=#E6B85C>[6]</color> <b>Fissura</b> <color=#A8C4E0>(Fragmenta 5x)</color>\n" +
                            "<color=#E6B85C>[3]</color> <b>Fragor</b> <color=#A8C4E0>(Brutal)</color>  <color=#E6B85C>[7]</color> <b>Muta</b> <color=#A8C4E0>(Bomba 2.5s)</color>\n" +
                            "<color=#E6B85C>[4]</color> <b>Pluvia</b> <color=#A8C4E0>(Chuva 4s)</color>";
                    }
                    else
                    {
                        _pageTitleText.text = "5. EFEITO / DISPARO";
                        _optionsBodyText.text =
                            "<color=#E6B85C>[1]</color> <b>Flux</b>  <color=#A8C4E0>(Feixe Continuo)</color>\n" +
                            "<color=#E6B85C>[2]</color> <b>Pulsus</b>  <color=#A8C4E0>(Rajadas em Sequencia)</color>\n" +
                            "<color=#E6B85C>[3]</color> <b>Fragor</b>  <color=#A8C4E0>(Explosivo + Voxels)</color>\n" +
                            "<color=#E6B85C>[4]</color> <b>Fissura</b>  <color=#A8C4E0>(Fragmenta em 5 micro-projeteis)</color>\n" +
                            "<color=#E6B85C>[5]</color> <b>Muta</b>  <color=#A8C4E0>(Bomba Adesiva 2.5s +35% Dano)</color>";
                    }
                    break;
                case 6:
                    _pageTitleText.text = $"{displayStep}. SELAR OU EXPANDIR";
                    _optionsBodyText.text = BuildSealPageText(prof);
                    break;
            }
        }

        private string BuildElementPageText()
        {
            (MagicElement elem, string label, string hint)[] items =
            {
                (MagicElement.Aqua, "Aqua", "Agua - Empurra"),
                (MagicElement.Ignis, "Ignis", "Fogo - Queima"),
                (MagicElement.Terra, "Terra", "Terra - Solido"),
                (MagicElement.Ventus, "Ventus", "Vento - Veloz"),
                (MagicElement.Lux, "Lux", "Luz - Feixe Rapido"),
                (MagicElement.Umbra, "Umbra", "Trevas - Drena"),
                (MagicElement.Gravis, "Gravis", "Gravidade - Puxa")
            };

            MagicElement prevElem = _currentCircleIndex > 0 ? _draft.circles[0].element : MagicElement.None;
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < items.Length; i++)
            {
                string extra = $"<color=#A8C4E0>({items[i].hint})</color>";
                if (prevElem != MagicElement.None && prevElem != items[i].elem)
                {
                    ElementalFusion f = ElementalFusionResolver.ResolveFusion(prevElem, items[i].elem);
                    if (f != ElementalFusion.None)
                    {
                        ResolvedElementProfile fp = ElementalFusionResolver.GetFusionProfile(f);
                        extra = $"<color=#38E8FF>-> FUSAO: {fp.DialectWord.ToUpperInvariant()} ({fp.DisplayName})</color>";
                    }
                }
                sb.AppendLine($"<color=#E6B85C>[{i + 1}]</color> <b>{items[i].label}</b>  {extra}");
            }
            return sb.ToString().TrimEnd();
        }

        private string BuildSealPageText(ResolvedElementProfile prof)
        {
            StringBuilder sb = new StringBuilder();
            string tag = prof.IsFusion ? $"<color=#38E8FF>* {prof.DialectWord} ({prof.DisplayName})</color>" : $"<b>{prof.DialectWord}</b>";
            string modeTag = _draft.combineMode == CircleCombineMode.OnHitTrigger ? " <color=#FF9933>[TRIGGER NO IMPACTO]</color>" : string.Empty;
            sb.AppendLine($"Resumo: {tag}{modeTag} | {_draft.circles.Count} circulo(s) | {Mathf.CeilToInt(prof.ManaCost)} MP");
            for (int i = 0; i < _draft.circles.Count; i++)
            {
                MagicCircleData c = _draft.circles[i];
                string prefix = (i > 0 && _draft.combineMode == CircleCombineMode.OnHitTrigger) ? $"  -> ON-HIT C{i + 1}" : $"C{i + 1}";
                if (c.shape == InvocationShape.Orbis || c.shape == InvocationShape.Saltus)
                    sb.AppendLine($"<color=#A8C4E0>{prefix}: {c.element} | {c.shape} | {c.effectMode}</color>");
                else if (c.shape == InvocationShape.Quadra || c.shape == InvocationShape.Custos)
                    sb.AppendLine($"<color=#A8C4E0>{prefix}: {c.element} | {c.shape} ({(c.location == CastLocation.Surgo ? "Proximo" : "Na Mira")}) | {c.effectMode}</color>");
                else
                    sb.AppendLine($"<color=#A8C4E0>{prefix}: {c.element} | {c.shape} | {c.trajectory} | {c.location} | {c.effectMode}</color>");
            }
            sb.AppendLine();
            sb.AppendLine("<color=#42F59B>[1]</color> <b>Selar e Disparar (Clavis)</b>");
            sb.AppendLine("<color=#E6B85C>[2]</color> <b>Deixar Aberto (Porta - Armadilha)</b>");
            if (_draft.circles.Count < SpellBlueprint.MaxCircles)
            {
                sb.AppendLine("<color=#38E8FF>[3]</color> <b>+ Adicionar Circulo (Fusao / Interligar)</b>");
                sb.AppendLine("<color=#FF9933>[4]</color> <b>Encadear no Impacto (Trigger)</b>");
            }
            return sb.ToString().TrimEnd();
        }

        private static int ReadPressedDigit1To10(Keyboard kb)
        {
            if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame) return 1;
            if (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame) return 2;
            if (kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame) return 3;
            if (kb.digit4Key.wasPressedThisFrame || kb.numpad4Key.wasPressedThisFrame) return 4;
            if (kb.digit5Key.wasPressedThisFrame || kb.numpad5Key.wasPressedThisFrame) return 5;
            if (kb.digit6Key.wasPressedThisFrame || kb.numpad6Key.wasPressedThisFrame) return 6;
            if (kb.digit7Key.wasPressedThisFrame || kb.numpad7Key.wasPressedThisFrame) return 7;
            if (kb.digit8Key.wasPressedThisFrame || kb.numpad8Key.wasPressedThisFrame) return 8;
            if (kb.digit9Key.wasPressedThisFrame || kb.numpad9Key.wasPressedThisFrame) return 9;
            if (kb.digit0Key.wasPressedThisFrame || kb.numpad0Key.wasPressedThisFrame) return 10;
            return 0;
        }
    }
}
