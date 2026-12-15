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

        public const int TotalPages = 4;

        private SpellBlueprint _draft;
        private int _currentCircleIndex; // 0..2
        private int _currentPage = 1;    // 1..4 (1=Elementum, 2=Forma, 3=Modus, 4=Sigillum)
        private bool _isFluxFormSelected; // Diferencia Forma [2] Flux (canalização elemental) de [1] Trias (projétil)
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
                _isFluxFormSelected = false;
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
                case 1: // 1. ELEMENTUM (1..7)
                    if (num < 1 || num > 7) return;
                    cur.element = (MagicElement)num; // Aqua=1 .. Gravis=7
                    // Atalho UX de Fusão/Empilhamento: herda Forma/Modo do círculo anterior e pula direto para Sigillum (Página 4)!
                    if (IsCurrentCircleFusionLinked())
                    {
                        MagicCircleData prev = _draft.circles[_currentCircleIndex - 1];
                        cur.shape = prev.shape;
                        cur.trajectory = prev.trajectory;
                        cur.location = prev.location;
                        cur.effectMode = prev.effectMode;
                        _isFluxFormSelected = prev.shape == InvocationShape.Trias && prev.effectMode == SpellEffectMode.Flux;
                        AdvancePage(TotalPages);
                    }
                    else
                    {
                        AdvancePage(2);
                    }
                    break;

                case 2: // 2. FORMA (1..7: Trias, Flux, Penta, Quadra, Orbis, Saltus, Custos)
                    if (num < 1 || num > 7) return;
                    _isFluxFormSelected = false;
                    switch (num)
                    {
                        case 1: // Trias (Projétil)
                            cur.shape = InvocationShape.Trias;
                            cur.location = CastLocation.Locus;
                            cur.trajectory = SpellTrajectory.Vor;
                            cur.effectMode = SpellEffectMode.Pulsus;
                            break;
                        case 2: // Flux (Jorro / Canalização Elemental — física própria por elemento!)
                            cur.shape = InvocationShape.Trias;
                            cur.location = CastLocation.Locus;
                            cur.trajectory = SpellTrajectory.Vor;
                            cur.effectMode = SpellEffectMode.Flux;
                            _isFluxFormSelected = true;
                            break;
                        case 3: // Penta (Domínio / Área)
                            cur.shape = InvocationShape.Penta;
                            cur.location = CastLocation.Surgo;
                            cur.trajectory = SpellTrajectory.Vor;
                            cur.effectMode = SpellEffectMode.Flux;
                            break;
                        case 4: // Quadra (Moldar Terreno / Estrutura)
                            cur.shape = InvocationShape.Quadra;
                            cur.location = CastLocation.Surgo;
                            cur.trajectory = SpellTrajectory.Vor;
                            cur.effectMode = SpellEffectMode.Flux;
                            break;
                        case 5: // Orbis (Aura / Escudo)
                            cur.shape = InvocationShape.Orbis;
                            cur.location = CastLocation.Locus;
                            cur.trajectory = SpellTrajectory.Vor;
                            cur.effectMode = SpellEffectMode.Flux;
                            break;
                        case 6: // Saltus (Mobilidade)
                            cur.shape = InvocationShape.Saltus;
                            cur.location = CastLocation.Locus;
                            cur.trajectory = SpellTrajectory.Vor;
                            cur.effectMode = SpellEffectMode.Flux;
                            break;
                        case 7: // Custos (Sentinela)
                            cur.shape = InvocationShape.Custos;
                            cur.location = CastLocation.Locus;
                            cur.trajectory = SpellTrajectory.Vor;
                            cur.effectMode = SpellEffectMode.Pulsus;
                            break;
                    }
                    AdvancePage(3);
                    break;

                case 3: // 3. MODUS (Modificador 100% Contextual — ZERO opções mortas!)
                    if (!ApplyContextualModus(cur, num)) return;
                    AdvancePage(4);
                    break;

                case 4: // 4. SIGILLUM: Selar (1), Armadilha (2), Fusão Rápida (3), Gatilho (4) ou Hospedeiro (5)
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
                        int linkIdx = _draft.circles.Count - 1;
                        _draft.SetLinkMode(linkIdx, CircleCombineMode.Fusion);
                        MagicCircleData next = cur.Clone();
                        _draft.circles.Add(next);
                        _currentCircleIndex = _draft.circles.Count - 1;
                        AdvancePage(1);
                    }
                    else if (num == 4 && _draft.circles.Count < SpellBlueprint.MaxCircles)
                    {
                        int linkIdx = _draft.circles.Count - 1;
                        _draft.SetLinkMode(linkIdx, CircleCombineMode.OnHitTrigger);
                        MagicCircleData next = new MagicCircleData();
                        _draft.circles.Add(next);
                        _currentCircleIndex = _draft.circles.Count - 1;
                        _isFluxFormSelected = false;
                        AdvancePage(1);
                    }
                    else if (num == 5 && _draft.circles.Count < SpellBlueprint.MaxCircles)
                    {
                        int linkIdx = _draft.circles.Count - 1;
                        _draft.SetLinkMode(linkIdx, CircleCombineMode.Host);
                        MagicCircleData next = new MagicCircleData();
                        _draft.circles.Add(next);
                        _currentCircleIndex = _draft.circles.Count - 1;
                        _isFluxFormSelected = false;
                        AdvancePage(1);
                    }
                    break;
            }
        }

        private bool ApplyContextualModus(MagicCircleData cur, int num)
        {
            if (_isFluxFormSelected)
            {
                // FLUX (Canalização Elemental): 1=Locus, 2=Spargo (Amplo), 3=Circum (2 Portais), 4=Reverbero (Refletivo)
                switch (num)
                {
                    case 1: cur.location = CastLocation.Locus;  cur.trajectory = SpellTrajectory.Vor;       cur.effectMode = SpellEffectMode.Flux; return true;
                    case 2: cur.location = CastLocation.Locus;  cur.trajectory = SpellTrajectory.Spargo;    cur.effectMode = SpellEffectMode.Flux; return true;
                    case 3: cur.location = CastLocation.Circum; cur.trajectory = SpellTrajectory.Vor;       cur.effectMode = SpellEffectMode.Flux; return true;
                    case 4: cur.location = CastLocation.Locus;  cur.trajectory = SpellTrajectory.Reverbero; cur.effectMode = SpellEffectMode.Flux; return true;
                    default: return false;
                }
            }

            switch (cur.shape)
            {
                case InvocationShape.Trias:
                    // TRIAS (Projétil): 1=Vor, 2=Fragor, 3=Spargo, 4=Sequor, 5=Reverbero, 6=Redeo, 7=Muta
                    cur.location = CastLocation.Locus;
                    switch (num)
                    {
                        case 1: cur.trajectory = SpellTrajectory.Vor;       cur.effectMode = SpellEffectMode.Pulsus; return true;
                        case 2: cur.trajectory = SpellTrajectory.Vor;       cur.effectMode = SpellEffectMode.Fragor; return true;
                        case 3: cur.trajectory = SpellTrajectory.Spargo;    cur.effectMode = SpellEffectMode.Pulsus; return true;
                        case 4: cur.trajectory = SpellTrajectory.Sequor;    cur.effectMode = SpellEffectMode.Pulsus; return true;
                        case 5: cur.trajectory = SpellTrajectory.Reverbero; cur.effectMode = SpellEffectMode.Fragor; return true;
                        case 6: cur.trajectory = SpellTrajectory.Redeo;     cur.effectMode = SpellEffectMode.Pulsus; return true;
                        case 7: cur.trajectory = SpellTrajectory.Vor;       cur.effectMode = SpellEffectMode.Muta;   return true;
                        default: return false;
                    }

                case InvocationShape.Quadra:
                    // QUADRA (Moldar Terreno): 1=Surgo (Muralha), 2=Pons (Ponte/Rampa), 3=Columna (Pilar Elevador), 4=Locus (Prisão)
                    cur.trajectory = SpellTrajectory.Vor;
                    cur.effectMode = SpellEffectMode.Flux;
                    switch (num)
                    {
                        case 1: cur.location = CastLocation.Surgo;   return true;
                        case 2: cur.location = CastLocation.Pons;    return true;
                        case 3: cur.location = CastLocation.Columna; return true;
                        case 4: cur.location = CastLocation.Locus;   return true;
                        default: return false;
                    }

                case InvocationShape.Penta:
                    // PENTA (Domínio/Área): 1=Surgo (Campo/Erupção), 2=Cado (Meteoro +40%), 3=Pulsus (Chuva/Ondas), 4=Sequor (Tempestade Perseguidor)
                    switch (num)
                    {
                        case 1: cur.location = CastLocation.Surgo; cur.trajectory = SpellTrajectory.Vor;    cur.effectMode = SpellEffectMode.Flux;   return true;
                        case 2: cur.location = CastLocation.Cado;  cur.trajectory = SpellTrajectory.Vor;    cur.effectMode = SpellEffectMode.Fragor; return true;
                        case 3: cur.location = CastLocation.Cado;  cur.trajectory = SpellTrajectory.Spargo; cur.effectMode = SpellEffectMode.Pulsus; return true;
                        case 4: cur.location = CastLocation.Surgo; cur.trajectory = SpellTrajectory.Sequor; cur.effectMode = SpellEffectMode.Flux;   return true;
                        default: return false;
                    }

                case InvocationShape.Orbis:
                    if (num < 1 || num > 4) return false;
                    cur.location = CastLocation.Locus;
                    cur.trajectory = SpellTrajectory.Vor;
                    cur.effectMode = (SpellEffectMode)(num - 1);
                    return true;

                case InvocationShape.Saltus:
                    cur.location = CastLocation.Locus;
                    cur.trajectory = SpellTrajectory.Vor;
                    switch (num)
                    {
                        case 1: cur.effectMode = SpellEffectMode.Flux;   return true;
                        case 2: cur.effectMode = SpellEffectMode.Pulsus; return true;
                        case 3: cur.effectMode = SpellEffectMode.Fragor; return true;
                        default: return false;
                    }

                case InvocationShape.Custos:
                    cur.trajectory = SpellTrajectory.Vor;
                    switch (num)
                    {
                        case 1: cur.location = CastLocation.Locus; cur.effectMode = SpellEffectMode.Pulsus; return true;
                        case 2: cur.location = CastLocation.Surgo; cur.effectMode = SpellEffectMode.Flux;   return true;
                        case 3: cur.location = CastLocation.Locus; cur.effectMode = SpellEffectMode.Fragor; return true;
                        default: return false;
                    }
            }
            return false;
        }

        public void GoPreviousPage()
        {
            if (!_isOpen) return;

            if (_currentPage > 1)
            {
                if (_currentPage == TotalPages && IsCurrentCircleFusionLinked())
                    _currentPage = 1; // Atalho de Fusão: volta direto da Página 4 para a escolha do Elemento (Página 1)!
                else
                    _currentPage--;
            }
            else if (_currentCircleIndex > 0)
            {
                // Volta para a Página 4 (Sigillum) do círculo anterior removendo o círculo inacabado
                if (_draft.circles.Count > _currentCircleIndex)
                    _draft.circles.RemoveAt(_currentCircleIndex);
                _currentCircleIndex--;
                MagicCircleData prev = GetActiveCircle();
                _isFluxFormSelected = prev.shape == InvocationShape.Trias && prev.effectMode == SpellEffectMode.Flux;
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

        private bool IsCurrentCircleFusionLinked()
        {
            return _draft != null && _currentCircleIndex > 0 && _draft.GetLinkMode(_currentCircleIndex - 1) == CircleCombineMode.Fusion;
        }

        private static (int step, int total) GetContextualPageProgress(InvocationShape shape, int rawPage, bool isFusionShortcut = false)
        {
            if (isFusionShortcut)
                return (rawPage <= 1 ? 1 : 2, 2);

            return (Mathf.Clamp(rawPage, 1, TotalPages), TotalPages);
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
                    local.GetCrosshairAim(out Vector3 origin, out Vector3 dir, out Vector3 aimPt, 50f);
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

            // Painel limpo ancorado acima das barras de HP/MP no canto inferior esquerdo (sem sobrepor HP/MP nem mira)
            _overlayPanel = MenuUIHelpers.CreateBorderedPanel(canvas.transform, "GrimoireDiegeticOverlay",
                new Vector2(0.015f, 0.145f), new Vector2(0.375f, 0.655f),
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
            bool fusionShortcut = IsCurrentCircleFusionLinked();
            (int displayStep, int displayTotal) = GetContextualPageProgress(activeCircle.shape, _currentPage, fusionShortcut);
            float cd = NetworkSpellCaster.ComputeCastCooldown(_draft);
            _headerStepText.text = $"CIRCULO {_currentCircleIndex + 1}/{SpellBlueprint.MaxCircles}  |  PAGINA {displayStep}/{displayTotal}";

            if (_currentCircleIndex > 0)
            {
                string fusionInfo = prof.IsFusion ? $"* FUSAO: {prof.DialectWord} ({prof.DisplayName})" : $"Base: {prof.DialectWord}";
                _summaryLineText.text = $"{fusionInfo}  |  Custo: {Mathf.CeilToInt(prof.ManaCost)} MP  |  CD: {cd:0.00}s";
                _summaryLineText.color = prof.PrimaryColor;
            }
            else
            {
                _summaryLineText.text = $"Moldando em tempo real  |  Custo: {Mathf.CeilToInt(prof.ManaCost)} MP  |  CD: {cd:0.00}s";
                _summaryLineText.color = MenuUIHelpers.SoftText;
            }

            switch (_currentPage)
            {
                case 1:
                    _pageTitleText.text = "1. ELEMENTUM (A MATERIA)";
                    _optionsBodyText.text = BuildElementPageText();
                    break;
                case 2:
                    _pageTitleText.text = $"2. FORMA ({activeCircle.element})";
                    _optionsBodyText.text = BuildFormaPageText(activeCircle.element);
                    break;
                case 3:
                    _pageTitleText.text = BuildModusTitleText(activeCircle);
                    _optionsBodyText.text = BuildModusBodyText(activeCircle);
                    break;
                case 4:
                    _pageTitleText.text = $"{displayStep}. SIGILLUM (SELAR OU CONECTAR)";
                    _optionsBodyText.text = BuildSealPageText(prof);
                    break;
            }
        }

        private static string BuildFormaPageText(MagicElement elem)
        {
            string fluxHint;
            switch (elem)
            {
                case MagicElement.Ignis:  fluxHint = "Lanca-Chamas em Cone + Incendeia"; break;
                case MagicElement.Aqua:   fluxHint = "Jato d'Agua Parabolico + Encharca"; break;
                case MagicElement.Terra:  fluxHint = "Trilha Sismica + Espinhos no Chao"; break;
                case MagicElement.Ventus: fluxHint = "Vendaval / Propulsor de Voo"; break;
                case MagicElement.Lux:    fluxHint = "Laser Concentrado + Reflete em Gelo"; break;
                case MagicElement.Umbra:  fluxHint = "Vinculo Sombrio (Drena HP/MP + Cega)"; break;
                case MagicElement.Gravis: fluxHint = "Telecinese / Levita Blocos do Mapa"; break;
                default:                  fluxHint = "Canalizacao Elemental Continua"; break;
            }

            return
                "<color=#E6B85C>[1]</color> <b>Trias</b>   <color=#A8C4E0>(Projetil / Arremesso)</color>\n" +
                $"<color=#E6B85C>[2]</color> <b>Flux</b>    <color=#38E8FF>({fluxHint})</color>\n" +
                "<color=#E6B85C>[3]</color> <b>Penta</b>   <color=#A8C4E0>(Dominio / Area / Meteoro)</color>\n" +
                "<color=#E6B85C>[4]</color> <b>Quadra</b>  <color=#A8C4E0>(Moldar Terreno - Muro/Ponte/Pilar)</color>\n" +
                "<color=#E6B85C>[5]</color> <b>Orbis</b>   <color=#A8C4E0>(Aura / Escudo Pessoal)</color>\n" +
                "<color=#E6B85C>[6]</color> <b>Saltus</b>  <color=#A8C4E0>(Mobilidade - Blink/Dash/Salto)</color>\n" +
                "<color=#E6B85C>[7]</color> <b>Custos</b>  <color=#A8C4E0>(Sentinela / Invocacao Autonoma)</color>";
        }

        private string BuildModusTitleText(MagicCircleData c)
        {
            if (_isFluxFormSelected) return $"3. MODUS — FLUX ({c.element})";
            switch (c.shape)
            {
                case InvocationShape.Trias:  return $"3. MODUS — TRIAS ({c.element})";
                case InvocationShape.Quadra: return $"3. MOLDAR TERRENO — QUADRA ({c.element})";
                case InvocationShape.Penta:  return $"3. MODUS — PENTA ({c.element})";
                case InvocationShape.Orbis:  return $"3. MODUS — ORBIS ({c.element})";
                case InvocationShape.Saltus: return $"3. MODUS — SALTUS ({c.element})";
                case InvocationShape.Custos: return $"3. MODUS — CUSTOS ({c.element})";
                default:                     return "3. MODUS";
            }
        }

        private string BuildModusBodyText(MagicCircleData c)
        {
            if (_isFluxFormSelected)
            {
                return
                    "<color=#E6B85C>[1]</color> <b>Locus</b>     <color=#A8C4E0>(Da Varinha — Controle livre na mira)</color>\n" +
                    "<color=#E6B85C>[2]</color> <b>Spargo</b>    <color=#A8C4E0>(Amplo — Cone / Tridente largo)</color>\n" +
                    "<color=#E6B85C>[3]</color> <b>Circum</b>    <color=#A8C4E0>(Pinca Lateral — 2 Portais cruzando)</color>\n" +
                    "<color=#E6B85C>[4]</color> <b>Reverbero</b> <color=#A8C4E0>(Refletivo — Rebate em paredes/gelo)</color>";
            }

            switch (c.shape)
            {
                case InvocationShape.Trias:
                    return
                        "<color=#E6B85C>[1]</color> <b>Vor</b>       <color=#A8C4E0>(Rapido / Rajada)</color>     <color=#E6B85C>[5]</color> <b>Reverbero</b> <color=#A8C4E0>(Ricochete 3x)</color>\n" +
                        "<color=#E6B85C>[2]</color> <b>Fragor</b>    <color=#A8C4E0>(Pesado / Cratera)</color>   <color=#E6B85C>[6]</color> <b>Redeo</b>     <color=#A8C4E0>(Bumerangue)</color>\n" +
                        "<color=#E6B85C>[3]</color> <b>Spargo</b>    <color=#A8C4E0>(Leque 3x)</color>           <color=#E6B85C>[7]</color> <b>Muta</b>      <color=#A8C4E0>(Bomba Adesiva)</color>\n" +
                        "<color=#E6B85C>[4]</color> <b>Sequor</b>    <color=#A8C4E0>(Teleguiado)</color>";

                case InvocationShape.Quadra:
                    return
                        "<color=#E6B85C>[1]</color> <b>Surgo</b>   <color=#A8C4E0>(Muralha defensiva a frente)</color>\n" +
                        "<color=#E6B85C>[2]</color> <b>Pons</b>    <color=#38E8FF>(Ponte / Rampa inclinada na mira)</color>\n" +
                        "<color=#E6B85C>[3]</color> <b>Columna</b> <color=#38E8FF>(Pilar Elevador sob os pes / alvo)</color>\n" +
                        "<color=#E6B85C>[4]</color> <b>Locus</b>   <color=#A8C4E0>(Prisao / Cerco ao redor do alvo)</color>";

                case InvocationShape.Penta:
                    return
                        "<color=#E6B85C>[1]</color> <b>Surgo</b>  <color=#A8C4E0>(Do Chao — Campo / Erupcao / Vortex)</color>\n" +
                        "<color=#E6B85C>[2]</color> <b>Cado</b>   <color=#A8C4E0>(Do Ceu — Meteoro / Impacto +40% Dano)</color>\n" +
                        "<color=#E6B85C>[3]</color> <b>Pulsus</b> <color=#A8C4E0>(Chuva / Ondas Ritmadas)</color>\n" +
                        "<color=#E6B85C>[4]</color> <b>Sequor</b> <color=#A8C4E0>(Tempestade que persegue o inimigo)</color>";

                case InvocationShape.Orbis:
                    return
                        "<color=#E6B85C>[1]</color> <b>Flux</b>   <color=#A8C4E0>(Campo Continuo — 5 a 6s)</color>\n" +
                        "<color=#E6B85C>[2]</color> <b>Pulsus</b> <color=#A8C4E0>(3 Ondas Ritmadas + Deflexao)</color>\n" +
                        "<color=#E6B85C>[3]</color> <b>Fragor</b> <color=#A8C4E0>(Detona ao Expirar / Quebrar)</color>\n" +
                        "<color=#E6B85C>[4]</color> <b>Muta</b>   <color=#A8C4E0>(Absorve 3s -> Mana + Retaliacao)</color>";

                case InvocationShape.Saltus:
                    return
                        "<color=#E6B85C>[1]</color> <b>Flux</b>   <color=#A8C4E0>(Deslocamento Longo / Padrao)</color>\n" +
                        "<color=#E6B85C>[2]</color> <b>Pulsus</b> <color=#A8C4E0>(Recuo / Pulso Tatico)</color>\n" +
                        "<color=#E6B85C>[3]</color> <b>Fragor</b> <color=#A8C4E0>(Chegada Explosiva + Cratera)</color>";

                case InvocationShape.Custos:
                    return
                        "<color=#E6B85C>[1]</color> <b>Locus</b>  <color=#A8C4E0>(Na Mira — Sentinela Ofensiva)</color>\n" +
                        "<color=#E6B85C>[2]</color> <b>Surgo</b>  <color=#A8C4E0>(Ao Meu Lado — Guarda-Costas)</color>\n" +
                        "<color=#E6B85C>[3]</color> <b>Fragor</b> <color=#A8C4E0>(Sentinela Explosiva ao Expirar)</color>";

                default:
                    return string.Empty;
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

            MagicElement prevElem = IsCurrentCircleFusionLinked() ? _draft.circles[_currentCircleIndex - 1].element : MagicElement.None;
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < items.Length; i++)
            {
                string extra = $"<color=#A8C4E0>({items[i].hint})</color>";
                if (prevElem != MagicElement.None)
                {
                    if (prevElem == items[i].elem)
                    {
                        extra = "<color=#42F59B>-> EMPILHAR MASSA (+Escala/+Dano)</color>";
                    }
                    else
                    {
                        ElementalFusion f = ElementalFusionResolver.ResolveFusion(prevElem, items[i].elem);
                        if (f != ElementalFusion.None)
                        {
                            ResolvedElementProfile fp = ElementalFusionResolver.GetFusionProfile(f);
                            extra = $"<color=#38E8FF>-> FUSAO RAPIDA: {fp.DialectWord.ToUpperInvariant()} ({fp.DisplayName})</color>";
                        }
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
            bool hasTrigger = (_draft.circles.Count >= 2 && _draft.GetLinkMode(0) == CircleCombineMode.OnHitTrigger) ||
                              (_draft.circles.Count >= 3 && _draft.GetLinkMode(1) == CircleCombineMode.OnHitTrigger);
            bool hasHost = (_draft.circles.Count >= 2 && _draft.GetLinkMode(0) == CircleCombineMode.Host) ||
                           (_draft.circles.Count >= 3 && _draft.GetLinkMode(1) == CircleCombineMode.Host);
            string modeTag = (hasHost ? " <color=#B57BFF>[HOSPEDEIRO]</color>" : string.Empty) +
                             (hasTrigger ? " <color=#FF9933>[GATILHO]</color>" : string.Empty);
            float cd = NetworkSpellCaster.ComputeCastCooldown(_draft);
            sb.AppendLine($"Resumo: {tag}{modeTag} | {_draft.circles.Count}C | {Mathf.CeilToInt(prof.ManaCost)} MP | {cd:0.00}s CD");
            for (int i = 0; i < _draft.circles.Count; i++)
            {
                MagicCircleData c = _draft.circles[i];
                CircleCombineMode link = i > 0 ? _draft.GetLinkMode(i - 1) : CircleCombineMode.Fusion;
                string prefix = i > 0
                    ? (link == CircleCombineMode.OnHitTrigger ? $"  -> GATILHO C{i + 1}" : (link == CircleCombineMode.Host ? $"  -> HOST C{i + 1}" : $"  + FUSAO C{i + 1}"))
                    : "C1";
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
                sb.AppendLine("<color=#38E8FF>[3]</color> <b>+ Circulo: Fusao Rapida / Empilhar</b>");
                sb.AppendLine("<color=#FF9933>[4]</color> <b>+ Circulo: Gatilho (No Impacto)</b>");
                sb.AppendLine("<color=#B57BFF>[5]</color> <b>+ Circulo: Hospedeiro (Molda/Dispara proximo)</b>");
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
