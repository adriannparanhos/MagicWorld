using System;
using System.Collections;
using System.Collections.Generic;
using MagicWorld.Combat;
using MagicWorld.Core;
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
        private RectTransform _barRootRt;
        private CanvasGroup _barCanvasGroup;
        private CanvasGroup _cardsCanvasGroup;

        // Linha de Montagem (Slots de Conjuração Ativa) + Destaque de MP / CD
        private TMP_Text _circleStepBadge;
        private AssemblySlotView[] _assemblySlots;
        private RectTransform _manaPillRt;
        private TMP_Text _manaCdText;
        private TMP_Text _footerHintText;

        // Barra Horizontal de Cards Compactos (Estilo Magicka: até 7 cards quadrados lado a lado)
        private OptionCardView[] _optionCards;
        private AudioSource _uiAudioSource;
        private static AudioClip _runicClickClip;
        private static Sprite _diamondIconSprite;
        private static Sprite _circleIconSprite;
        private static Sprite _ringIconSprite;

        private float _openAnim;
        private float _manaShakeTimer;
        private Vector2 _manaPillBasePos;

        private struct CardDescriptor
        {
            public int KeyNum;
            public string Title;
            public string Tag;
            public Color AccentColor;
            public GrimoireIconId IconId;
        }

        private sealed class OptionCardView
        {
            public GameObject Root;
            public RectTransform Rect;
            public Image BorderImage;
            public Image BgImage;
            public Image IconImage;
            public TMP_Text KeyText;
            public TMP_Text TitleText;
            public TMP_Text TagText;
            public Color BaseBorderColor;
            public float PulseTimer;
        }

        private sealed class AssemblySlotView
        {
            public RectTransform Rect;
            public Image BorderImage;
            public Image BgImage;
            public Image IconImage;
            public TMP_Text LabelText;
            public TMP_Text ValueText;
            public float PopTimer;
        }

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
            UpdateBarAnimations();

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
            if (_overlayPanel != null && open) _overlayPanel.SetActive(true);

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
                PlayRunicClick(pitchOverride: 1.06f);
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
                    TriggerCardClickJuice(num - 1, assemblySlotToPop: 0);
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
                    TriggerCardClickJuice(num - 1, assemblySlotToPop: 1);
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
                    TriggerCardClickJuice(num - 1, assemblySlotToPop: 2);
                    AdvancePage(4);
                    break;

                case 4: // 4. SIGILLUM: Selar (1), Armadilha (2), Fusão Rápida (3), Gatilho (4) ou Hospedeiro (5)
                    if (num == 1)
                    {
                        if (!HasEnoughManaForCurrentDraft())
                        {
                            _manaShakeTimer = 0.28f;
                            PlayRunicClick(pitchOverride: 0.72f);
                            return;
                        }
                        TriggerCardClickJuice(0, assemblySlotToPop: -1);
                        _draft.outerTrigger = OuterRingTrigger.Clavis;
                        FinalizeAndCast();
                    }
                    else if (num == 2)
                    {
                        if (!HasEnoughManaForCurrentDraft())
                        {
                            _manaShakeTimer = 0.28f;
                            PlayRunicClick(pitchOverride: 0.72f);
                            return;
                        }
                        TriggerCardClickJuice(1, assemblySlotToPop: -1);
                        _draft.outerTrigger = OuterRingTrigger.Porta;
                        FinalizeAndCast();
                    }
                    else if (num == 3 && _draft.circles.Count < SpellBlueprint.MaxCircles)
                    {
                        TriggerCardClickJuice(2, assemblySlotToPop: -1);
                        int linkIdx = _draft.circles.Count - 1;
                        _draft.SetLinkMode(linkIdx, CircleCombineMode.Fusion);
                        MagicCircleData next = cur.Clone();
                        _draft.circles.Add(next);
                        _currentCircleIndex = _draft.circles.Count - 1;
                        AdvancePage(1);
                    }
                    else if (num == 4 && _draft.circles.Count < SpellBlueprint.MaxCircles)
                    {
                        TriggerCardClickJuice(3, assemblySlotToPop: -1);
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
                        TriggerCardClickJuice(4, assemblySlotToPop: -1);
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
                // Inicia janela de 10s ("[N] Nomear ultima magia (10.0s)") garantindo instancia ativa
                VoiceSpellController.EnsureInstance().NotifyGrimoireSpellCast(toCast);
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
            EnsureProceduralIconSprites();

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

            // Container horizontal compacto estilo Magicka na base da tela (acima da barra de atalhos padrão, >95% livre!)
            _overlayPanel = new GameObject("GrimoireMagickaBar", typeof(RectTransform), typeof(CanvasGroup));
            _overlayPanel.transform.SetParent(canvas.transform, false);
            _barRootRt = _overlayPanel.GetComponent<RectTransform>();
            _barRootRt.anchorMin = new Vector2(0.16f, 0.088f);
            _barRootRt.anchorMax = new Vector2(0.84f, 0.275f);
            _barRootRt.offsetMin = Vector2.zero;
            _barRootRt.offsetMax = Vector2.zero;
            _barCanvasGroup = _overlayPanel.GetComponent<CanvasGroup>();
            _barCanvasGroup.alpha = 0f;
            _barCanvasGroup.blocksRaycasts = false;
            _barCanvasGroup.interactable = false;

            VerticalLayoutGroup rootVBox = _overlayPanel.AddComponent<VerticalLayoutGroup>();
            rootVBox.spacing = 6f;
            rootVBox.padding = new RectOffset(8, 8, 4, 4);
            rootVBox.childAlignment = TextAnchor.LowerCenter;
            rootVBox.childControlWidth = true;
            rootVBox.childControlHeight = false;
            rootVBox.childForceExpandWidth = false;
            rootVBox.childForceExpandHeight = false;

            // 1. LINHA DE MONTAGEM (Slots de Conjuração Ativa + MP/CD compacto)
            GameObject topRow = new GameObject("AssemblySlotsRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            topRow.transform.SetParent(_overlayPanel.transform, false);
            topRow.GetComponent<LayoutElement>().preferredHeight = 42f;
            HorizontalLayoutGroup topH = topRow.GetComponent<HorizontalLayoutGroup>();
            topH.spacing = 8f;
            topH.childAlignment = TextAnchor.MiddleCenter;
            topH.childControlWidth = false;
            topH.childControlHeight = true;
            topH.childForceExpandWidth = false;
            topH.childForceExpandHeight = false;

            _circleStepBadge = CreateCompactPill(topRow.transform, "CircleBadge", "C1/3", 68f,
                new Color(0.06f, 0.09f, 0.16f, 0.90f), MenuUIHelpers.CyanBorder, 15f, out _);

            _assemblySlots = new AssemblySlotView[3];
            string[] slotLabels = { "ELEMENTO", "FORMA", "MODUS" };
            for (int i = 0; i < 3; i++)
            {
                if (i > 0)
                {
                    TMP_Text arrow = MenuUIHelpers.CreateLabel(topRow.transform, ">", 18f, new Color(0.75f, 0.85f, 0.95f, 0.75f),
                        TextAlignmentOptions.Center, FontStyles.Bold, 34f);
                    LayoutElement ale = arrow.gameObject.GetComponent<LayoutElement>();
                    ale.preferredWidth = 18f;
                }
                _assemblySlots[i] = CreateAssemblySlot(topRow.transform, slotLabels[i]);
            }

            _manaCdText = CreateCompactPill(topRow.transform, "ManaCdPill", "18 MP | 0.6s", 148f,
                new Color(0.06f, 0.09f, 0.16f, 0.90f), MenuUIHelpers.GoldAccent, 15f, out _manaPillRt);
            _manaPillBasePos = _manaPillRt != null ? _manaPillRt.anchoredPosition : Vector2.zero;

            // 2. BARRA HORIZONTAL DE CARDS QUADRADOS COMPACTOS (1..7)
            GameObject cardsRow = new GameObject("OptionCardsRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement), typeof(CanvasGroup));
            cardsRow.transform.SetParent(_overlayPanel.transform, false);
            cardsRow.GetComponent<LayoutElement>().preferredHeight = 96f;
            _cardsCanvasGroup = cardsRow.GetComponent<CanvasGroup>();
            _cardsCanvasGroup.blocksRaycasts = false;
            _cardsCanvasGroup.interactable = false;

            HorizontalLayoutGroup cardsH = cardsRow.GetComponent<HorizontalLayoutGroup>();
            cardsH.spacing = 10f;
            cardsH.childAlignment = TextAnchor.MiddleCenter;
            cardsH.childControlWidth = false;
            cardsH.childControlHeight = false;
            cardsH.childForceExpandWidth = false;
            cardsH.childForceExpandHeight = false;

            _optionCards = new OptionCardView[7];
            for (int i = 0; i < 7; i++)
            {
                _optionCards[i] = CreateOptionCard(cardsRow.transform, i + 1);
            }

            // 3. RODAPÉ DISCRETO DE ATALHOS
            _footerHintText = MenuUIHelpers.CreateLabel(_overlayPanel.transform,
                "[1-7] Escolher  |  [Tab] Dicionario  |  [Backspace] Voltar  |  [G] Fechar",
                13f, new Color(0.75f, 0.88f, 1f, 0.80f), TextAlignmentOptions.Center, FontStyles.Bold, 20f);
            _footerHintText.raycastTarget = false;
        }

        private static TMP_Text CreateCompactPill(Transform parent, string name, string initialText, float width, Color bgCol, Color borderCol, float fontSize, out RectTransform pillRt)
        {
            GameObject borderGo = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            borderGo.transform.SetParent(parent, false);
            pillRt = borderGo.GetComponent<RectTransform>();
            pillRt.sizeDelta = new Vector2(width, 38f);
            LayoutElement le = borderGo.GetComponent<LayoutElement>();
            le.preferredWidth = width;
            le.preferredHeight = 38f;

            Image borderImg = borderGo.GetComponent<Image>();
            borderImg.color = borderCol;
            borderImg.raycastTarget = false;

            GameObject innerGo = new GameObject("Inner", typeof(RectTransform), typeof(Image));
            innerGo.transform.SetParent(borderGo.transform, false);
            RectTransform irt = innerGo.GetComponent<RectTransform>();
            irt.anchorMin = Vector2.zero;
            irt.anchorMax = Vector2.one;
            irt.offsetMin = new Vector2(2f, 2f);
            irt.offsetMax = new Vector2(-2f, -2f);
            Image bgImg = innerGo.GetComponent<Image>();
            bgImg.color = bgCol;
            bgImg.raycastTarget = false;

            TMP_Text txt = MenuUIHelpers.CreateLabel(innerGo.transform, initialText, fontSize, Color.white, TextAlignmentOptions.Center, FontStyles.Bold, 32f);
            RectTransform trt = txt.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(4f, 0f);
            trt.offsetMax = new Vector2(-4f, 0f);
            txt.raycastTarget = false;
            return txt;
        }

        private static AssemblySlotView CreateAssemblySlot(Transform parent, string slotLabel)
        {
            GameObject borderGo = new GameObject($"Slot_{slotLabel}", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            borderGo.transform.SetParent(parent, false);
            RectTransform rt = borderGo.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(142f, 38f);
            LayoutElement le = borderGo.GetComponent<LayoutElement>();
            le.preferredWidth = 142f;
            le.preferredHeight = 38f;

            Image borderImg = borderGo.GetComponent<Image>();
            borderImg.color = new Color(0.35f, 0.45f, 0.60f, 0.85f);
            borderImg.raycastTarget = false;

            GameObject innerGo = new GameObject("Bg", typeof(RectTransform), typeof(Image));
            innerGo.transform.SetParent(borderGo.transform, false);
            RectTransform irt = innerGo.GetComponent<RectTransform>();
            irt.anchorMin = Vector2.zero;
            irt.anchorMax = Vector2.one;
            irt.offsetMin = new Vector2(2f, 2f);
            irt.offsetMax = new Vector2(-2f, -2f);
            Image bgImg = innerGo.GetComponent<Image>();
            bgImg.color = new Color(0.05f, 0.08f, 0.14f, 0.90f);
            bgImg.raycastTarget = false;

            GameObject iconGo = new GameObject("SlotIcon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(innerGo.transform, false);
            RectTransform icrt = iconGo.GetComponent<RectTransform>();
            icrt.anchorMin = new Vector2(0f, 0.5f);
            icrt.anchorMax = new Vector2(0f, 0.5f);
            icrt.anchoredPosition = new Vector2(16f, 0f);
            icrt.sizeDelta = new Vector2(20f, 20f);
            Image slotIcon = iconGo.GetComponent<Image>();
            slotIcon.raycastTarget = false;
            slotIcon.enabled = false;

            TMP_Text lbl = MenuUIHelpers.CreateLabel(innerGo.transform, slotLabel, 9.5f, new Color(0.65f, 0.78f, 0.92f, 0.85f),
                TextAlignmentOptions.Top, FontStyles.Bold, 14f);
            RectTransform lrt = lbl.GetComponent<RectTransform>();
            lrt.anchorMin = new Vector2(0.20f, 0.56f);
            lrt.anchorMax = new Vector2(1f, 1f);
            lrt.offsetMin = Vector2.zero;
            lrt.offsetMax = Vector2.zero;
            lbl.raycastTarget = false;

            TMP_Text val = MenuUIHelpers.CreateLabel(innerGo.transform, "---", 14f, Color.white,
                TextAlignmentOptions.Bottom, FontStyles.Bold, 20f);
            RectTransform vrt = val.GetComponent<RectTransform>();
            vrt.anchorMin = new Vector2(0.20f, 0.04f);
            vrt.anchorMax = new Vector2(1f, 0.64f);
            vrt.offsetMin = new Vector2(2f, 0f);
            vrt.offsetMax = new Vector2(-4f, 0f);
            val.raycastTarget = false;

            return new AssemblySlotView
            {
                Rect = rt,
                BorderImage = borderImg,
                BgImage = bgImg,
                IconImage = slotIcon,
                LabelText = lbl,
                ValueText = val
            };
        }

        private static OptionCardView CreateOptionCard(Transform parent, int keyIndex)
        {
            GameObject borderGo = new GameObject($"Card_{keyIndex}", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            borderGo.transform.SetParent(parent, false);
            RectTransform rt = borderGo.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(106f, 92f);
            LayoutElement le = borderGo.GetComponent<LayoutElement>();
            le.preferredWidth = 106f;
            le.preferredHeight = 92f;

            Image borderImg = borderGo.GetComponent<Image>();
            borderImg.color = MenuUIHelpers.GoldAccent;
            borderImg.raycastTarget = false;

            GameObject bgGo = new GameObject("Bg", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(borderGo.transform, false);
            RectTransform brt = bgGo.GetComponent<RectTransform>();
            brt.anchorMin = Vector2.zero;
            brt.anchorMax = Vector2.one;
            brt.offsetMin = new Vector2(2.5f, 2.5f);
            brt.offsetMax = new Vector2(-2.5f, -2.5f);
            Image bgImg = bgGo.GetComponent<Image>();
            bgImg.color = new Color(0.05f, 0.07f, 0.13f, 0.92f);
            bgImg.raycastTarget = false;

            // Número da tecla em destaque no canto superior esquerdo
            TMP_Text keyTxt = MenuUIHelpers.CreateLabel(bgGo.transform, keyIndex.ToString(), 15f, Color.white,
                TextAlignmentOptions.TopLeft, FontStyles.Bold, 20f);
            RectTransform krt = keyTxt.GetComponent<RectTransform>();
            krt.anchorMin = new Vector2(0f, 0.72f);
            krt.anchorMax = new Vector2(0.36f, 1f);
            krt.offsetMin = new Vector2(6f, 0f);
            krt.offsetMax = new Vector2(0f, -3f);
            keyTxt.raycastTarget = false;

            // Ícone geométrico procedural limpo (64x64)
            GameObject iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(bgGo.transform, false);
            RectTransform icrt = iconGo.GetComponent<RectTransform>();
            icrt.anchorMin = new Vector2(0.5f, 0.67f);
            icrt.anchorMax = new Vector2(0.5f, 0.67f);
            icrt.sizeDelta = new Vector2(30f, 30f);
            Image iconImg = iconGo.GetComponent<Image>();
            iconImg.sprite = GrimoireIconGenerator.GetIcon(GrimoireIconId.Ignis);
            iconImg.color = Color.white;
            iconImg.raycastTarget = false;

            // Nome curto em destaque (ex: IGNIS)
            TMP_Text titleTxt = MenuUIHelpers.CreateLabel(bgGo.transform, "IGNIS", 14.5f, Color.white,
                TextAlignmentOptions.Center, FontStyles.Bold, 20f);
            RectTransform trt = titleTxt.GetComponent<RectTransform>();
            trt.anchorMin = new Vector2(0f, 0.24f);
            trt.anchorMax = new Vector2(1f, 0.50f);
            trt.offsetMin = new Vector2(4f, 0f);
            trt.offsetMax = new Vector2(-4f, 0f);
            titleTxt.raycastTarget = false;

            // Tag de 1 palavra embaixo (ex: Queima)
            TMP_Text tagTxt = MenuUIHelpers.CreateLabel(bgGo.transform, "Queima", 11.5f, new Color(0.75f, 0.85f, 0.95f, 0.90f),
                TextAlignmentOptions.Center, FontStyles.Normal, 16f);
            RectTransform tgrt = tagTxt.GetComponent<RectTransform>();
            tgrt.anchorMin = new Vector2(0f, 0.04f);
            tgrt.anchorMax = new Vector2(1f, 0.26f);
            tgrt.offsetMin = new Vector2(4f, 0f);
            tgrt.offsetMax = new Vector2(-4f, 0f);
            tagTxt.raycastTarget = false;

            return new OptionCardView
            {
                Root = borderGo,
                Rect = rt,
                BorderImage = borderImg,
                BgImage = bgImg,
                IconImage = iconImg,
                KeyText = keyTxt,
                TitleText = titleTxt,
                TagText = tagTxt,
                BaseBorderColor = MenuUIHelpers.GoldAccent
            };
        }

        private void UpdateBarAnimations()
        {
            float dt = Time.unscaledDeltaTime;

            // Slide + Fade suave da barra inferior
            if (_barCanvasGroup != null && _barRootRt != null)
            {
                float target = _isOpen ? 1f : 0f;
                _openAnim = Mathf.MoveTowards(_openAnim, target, dt * 8.5f);
                _barCanvasGroup.alpha = _openAnim;
                float slideY = Mathf.Lerp(-36f, 0f, _openAnim);
                _barRootRt.anchoredPosition = new Vector2(0f, slideY);
                if (!_isOpen && _openAnim <= 0.01f && _overlayPanel != null && _overlayPanel.activeSelf)
                {
                    _overlayPanel.SetActive(false);
                }
            }

            // Animação de pulse (1.0 -> 1.15 -> 1.0 em ~0.12s) + flash na borda dos cards
            if (_optionCards != null)
            {
                for (int i = 0; i < _optionCards.Length; i++)
                {
                    OptionCardView c = _optionCards[i];
                    if (c == null || c.PulseTimer <= 0f) continue;
                    c.PulseTimer = Mathf.Max(0f, c.PulseTimer - dt);
                    float norm = c.PulseTimer / 0.12f;
                    float scale = 1f + Mathf.Sin(norm * Mathf.PI) * 0.15f;
                    c.Rect.localScale = Vector3.one * scale;
                    c.BorderImage.color = Color.Lerp(c.BaseBorderColor, Color.white, norm * 0.85f);
                    if (c.PulseTimer <= 0f)
                    {
                        c.Rect.localScale = Vector3.one;
                        c.BorderImage.color = c.BaseBorderColor;
                    }
                }
            }

            // Pop dos slots de montagem ativa
            if (_assemblySlots != null)
            {
                for (int i = 0; i < _assemblySlots.Length; i++)
                {
                    AssemblySlotView s = _assemblySlots[i];
                    if (s == null || s.PopTimer <= 0f) continue;
                    s.PopTimer = Mathf.Max(0f, s.PopTimer - dt);
                    float norm = s.PopTimer / 0.16f;
                    s.Rect.localScale = Vector3.one * (1f + Mathf.Sin(norm * Mathf.PI) * 0.16f);
                    if (s.PopTimer <= 0f) s.Rect.localScale = Vector3.one;
                }
            }

            // Tremor do indicador de MP quando tentar conjurar sem mana
            if (_manaShakeTimer > 0f && _manaPillRt != null)
            {
                _manaShakeTimer = Mathf.Max(0f, _manaShakeTimer - dt);
                float offsetX = _manaShakeTimer > 0f ? Mathf.Sin(Time.unscaledTime * 75f) * 7f : 0f;
                _manaPillRt.anchoredPosition = _manaPillBasePos + new Vector2(offsetX, 0f);
            }

            // Atualiza cor de MP em tempo real enquanto aberto (caso a mana regenere!)
            if (_isOpen && !_isDictionaryTab)
            {
                UpdateManaAndCooldownDisplay();
            }
        }

        private void TriggerCardClickJuice(int cardIndex, int assemblySlotToPop)
        {
            if (_optionCards != null && cardIndex >= 0 && cardIndex < _optionCards.Length && _optionCards[cardIndex] != null)
            {
                _optionCards[cardIndex].PulseTimer = 0.12f;
            }
            if (_assemblySlots != null && assemblySlotToPop >= 0 && assemblySlotToPop < _assemblySlots.Length && _assemblySlots[assemblySlotToPop] != null)
            {
                _assemblySlots[assemblySlotToPop].PopTimer = 0.16f;
            }
            PlayRunicClick();
        }

        private void PlayRunicClick(float pitchOverride = -1f)
        {
            if (_uiAudioSource == null)
            {
                _uiAudioSource = gameObject.AddComponent<AudioSource>();
                _uiAudioSource.spatialBlend = 0f;
                _uiAudioSource.playOnAwake = false;
            }
            AudioClip clip = GetRunicClickClip();
            if (clip == null) return;
            _uiAudioSource.pitch = pitchOverride > 0f ? pitchOverride : UnityEngine.Random.Range(0.95f, 1.08f);
            _uiAudioSource.PlayOneShot(clip, 0.72f);
        }

        private static AudioClip GetRunicClickClip()
        {
            if (_runicClickClip != null) return _runicClickClip;
            const int sr = 44100;
            const float dur = 0.055f;
            int len = Mathf.RoundToInt(sr * dur);
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Exp(-t * 68f);
                float tone = Mathf.Sin(2f * Mathf.PI * 1180f * t) * 0.50f + Mathf.Sin(2f * Mathf.PI * 1760f * t) * 0.35f;
                data[i] = Mathf.Clamp(tone * env, -1f, 1f);
            }
            _runicClickClip = AudioClip.Create("GrimoireRunicClick", len, 1, sr, false);
            _runicClickClip.SetData(data, 0);
            return _runicClickClip;
        }

        private static void EnsureProceduralIconSprites()
        {
            if (_diamondIconSprite != null) return;
            _diamondIconSprite = CreateShapeSprite(0);
            _circleIconSprite = CreateShapeSprite(1);
            _ringIconSprite = CreateShapeSprite(2);
        }

        private static Sprite CreateShapeSprite(int kind)
        {
            const int size = 48;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half + 0.5f) / (half - 3f);
                    float ny = (y - half + 0.5f) / (half - 3f);
                    float a = 0f;
                    if (kind == 0) // Losango rúnico
                    {
                        float d = Mathf.Abs(nx) + Mathf.Abs(ny);
                        a = Mathf.Clamp01((1.0f - d) * 6f);
                    }
                    else if (kind == 1) // Orbe preenchido
                    {
                        float d = Mathf.Sqrt(nx * nx + ny * ny);
                        a = Mathf.Clamp01((0.92f - d) * 7f);
                    }
                    else // Anel arcano
                    {
                        float d = Mathf.Sqrt(nx * nx + ny * ny);
                        float ring = Mathf.Abs(d - 0.72f);
                        a = Mathf.Clamp01((0.20f - ring) * 8f);
                    }
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        }

        public static Color GetElementHudColor(MagicElement elem)
        {
            switch (elem)
            {
                case MagicElement.Aqua:   return new Color(0.00f, 0.831f, 1.00f, 1f); // #00D4FF
                case MagicElement.Ignis:  return new Color(1.00f, 0.353f, 0.122f, 1f); // #FF5A1F
                case MagicElement.Terra:  return new Color(0.761f, 0.522f, 0.220f, 1f); // #C28538
                case MagicElement.Ventus: return new Color(0.659f, 1.00f, 0.941f, 1f); // #A8FFF0
                case MagicElement.Lux:    return new Color(1.00f, 0.843f, 0.00f, 1f); // #FFD700
                case MagicElement.Umbra:  return new Color(0.541f, 0.169f, 0.886f, 1f); // #8A2BE2
                case MagicElement.Gravis: return new Color(0.294f, 0.212f, 1.00f, 1f); // #4B36FF
                default:                  return MenuUIHelpers.GoldAccent;
            }
        }

        private float GetLocalPlayerCurrentMana()
        {
            NetworkMagePlayer local = NetworkMagePlayer.LocalPlayer;
            if (local == null) return 999f;
            NetworkCombatant nc = local.GetComponent<NetworkCombatant>();
            if (nc != null && nc.Object != null && nc.Object.IsValid) return nc.CurrentMP;
            ManaComponent mc = local.GetComponent<ManaComponent>();
            if (mc != null) return mc.CurrentMana;
            return 999f;
        }

        private bool HasEnoughManaForCurrentDraft()
        {
            ResolvedElementProfile prof = ElementalFusionResolver.Resolve(_draft);
            return GetLocalPlayerCurrentMana() >= prof.ManaCost;
        }

        private void UpdateManaAndCooldownDisplay()
        {
            if (_manaCdText == null) return;
            ResolvedElementProfile prof = ElementalFusionResolver.Resolve(_draft);
            float cd = NetworkSpellCaster.ComputeCastCooldown(_draft);
            int mpCost = Mathf.CeilToInt(prof.ManaCost);
            bool enoughMana = GetLocalPlayerCurrentMana() >= prof.ManaCost;

            string mpHex = enoughMana ? "#48E5FF" : "#FF3B3B";
            _manaCdText.text = $"<color={mpHex}>{mpCost} MP</color>  <color=#B0C4DE>| {cd:0.0}s</color>";
            if (_cardsCanvasGroup != null)
            {
                _cardsCanvasGroup.alpha = enoughMana ? 1.0f : 0.68f;
            }
        }

        private void RefreshOverlayText()
        {
            if (_optionCards == null || _assemblySlots == null) return;

            if (_isDictionaryTab)
            {
                RefreshDictionaryCards();
                return;
            }

            ResolvedElementProfile prof = ElementalFusionResolver.Resolve(_draft);
            MagicCircleData activeCircle = GetActiveCircle();
            Color elemColor = GetElementHudColor(activeCircle.element);

            _circleStepBadge.text = $"C{_currentCircleIndex + 1}/{SpellBlueprint.MaxCircles}";

            // Atualiza os 3 Slots de Conjuração Ativa (Elemento -> Forma -> Modus)
            bool hasElem = _currentPage > 1 || _currentCircleIndex > 0;
            bool hasForm = _currentPage > 2 || IsCurrentCircleFusionLinked();
            bool hasModus = _currentPage > 3 || IsCurrentCircleFusionLinked();

            string elemDisplay = hasElem
                ? (prof.IsFusion ? prof.DialectWord.ToUpperInvariant() : activeCircle.element.ToString().ToUpperInvariant())
                : "...";
            string formDisplay = hasForm
                ? (_isFluxFormSelected ? "FLUX" : activeCircle.shape.ToString().ToUpperInvariant())
                : "...";
            string modusDisplay = hasModus
                ? GetShortModusLabel(activeCircle)
                : "...";

            SetAssemblySlotState(_assemblySlots[0], elemDisplay, hasElem, _currentPage == 1, elemColor,
                hasElem ? GrimoireIconGenerator.FromElement(activeCircle.element) : GrimoireIconId.None);
            SetAssemblySlotState(_assemblySlots[1], formDisplay, hasForm, _currentPage == 2, elemColor,
                hasForm ? GetFormIconId(activeCircle) : GrimoireIconId.None);
            SetAssemblySlotState(_assemblySlots[2], modusDisplay, hasModus, _currentPage == 3, elemColor,
                hasModus ? GetModusIconId(activeCircle) : GrimoireIconId.None);

            UpdateManaAndCooldownDisplay();

            List<CardDescriptor> cards = BuildCardsForCurrentPage(activeCircle, elemColor);
            ApplyCardsToBar(cards);

            string sigTag = GetFusionSignatureMicroTag(prof);
            _footerHintText.text = string.IsNullOrEmpty(sigTag)
                ? "[1-7] Escolher  |  [Tab] Dicionario  |  [Backspace] Voltar  |  [G] Fechar"
                : $"<color=#FFD766>{sigTag}</color>   |   [1-7] Escolher  |  [Backspace] Voltar";
        }

        private static string GetFusionSignatureMicroTag(ResolvedElementProfile prof)
        {
            if (prof == null) return string.Empty;

            if (prof.IsCataclysm)
            {
                switch (prof.Cataclysm)
                {
                    case TripleCataclysm.Cataclysmus: return "CATACLISMUS · Chuva de Meteoros de Magma";
                    case TripleCataclysm.Aurora:      return "AURORA · Tempestade Glacial + 6 Raios";
                    case TripleCataclysm.Supernova:   return "SUPERNOVA · Sol Colossal + 3 Ondas";
                    case TripleCataclysm.Singularis:  return "SINGULARIS · Buraco Negro + Dispel";
                    case TripleCataclysm.Miasma:      return "MIASMA · Pantano Acido + Derruba Voo";
                    case TripleCataclysm.Monolith:    return "MONOLITH · Tornado de 8 Rochas + Stun";
                }
            }

            if (!prof.IsFusion) return string.Empty;

            string baseTag;
            switch (prof.Fusion)
            {
                case ElementalFusion.Glacies: baseTag = "GLACIES · Congela e Desliza"; break;
                case ElementalFusion.Nebula:  baseTag = "NEBULA · Nuvem de Vapor"; break;
                case ElementalFusion.Lutum:   baseTag = "LUTUM · Lama + Derruba Voo"; break;
                case ElementalFusion.Prisma:  baseTag = "PRISMA · Refrata 3 Raios"; break;
                case ElementalFusion.Venenum: baseTag = "VENENUM · Corroi + Quebra Escudos"; break;
                case ElementalFusion.Abyssus: baseTag = "ABYSSUS · Derruba Voo + Puxa"; break;
                case ElementalFusion.Vulcan:  baseTag = "VULCAN · Magma + Poca de Lava"; break;
                case ElementalFusion.Inferna: baseTag = "INFERNA · Explosao Ignea"; break;
                case ElementalFusion.Solis:   baseTag = "SOLIS · Perfura + Pos-Explosao"; break;
                case ElementalFusion.Cineris: baseTag = "CINERIS · Queima HP e Mana"; break;
                case ElementalFusion.Stella:  baseTag = "STELLA · Pre-Puxao + Cratera"; break;
                case ElementalFusion.Arena:   baseTag = "ARENA · Interrompe + Cega"; break;
                case ElementalFusion.Crysta:  baseTag = "CRYSTA · Cristal Refletor"; break;
                case ElementalFusion.Obside:  baseTag = "OBSIDE · Quebra Escudos + Estilhacos"; break;
                case ElementalFusion.Seismos: baseTag = "SEISMOS · Stun + Derruba Voo"; break;
                case ElementalFusion.Fulgur:  baseTag = "FULGUR · Raio Instantaneo"; break;
                case ElementalFusion.Vacuus:  baseTag = "VACUUS · Silencia 1.5s + Puxa"; break;
                case ElementalFusion.Vortex:  baseTag = "VORTEX · Tornado Espiral"; break;
                case ElementalFusion.Eclipsa: baseTag = "ECLIPSA · Anula Magias"; break;
                case ElementalFusion.Quasar:  baseTag = "QUASAR · Pulsos Ritmicos + Cega"; break;
                case ElementalFusion.Nihil:   baseTag = "NIHIL · Buraco Negro Implosivo"; break;
                default: baseTag = prof.DialectWord.ToUpperInvariant(); break;
            }

            if (prof.HasCatalyst)
                return $"{baseTag} + [{prof.Catalyst}]";
            return baseTag;
        }

        private static void SetAssemblySlotState(AssemblySlotView slot, string valueText, bool filled, bool isCurrentStep, Color accent, GrimoireIconId iconId = GrimoireIconId.None)
        {
            if (slot == null) return;
            slot.ValueText.text = valueText;
            if (slot.IconImage != null)
            {
                Sprite sp = iconId != GrimoireIconId.None ? GrimoireIconGenerator.GetIcon(iconId) : null;
                slot.IconImage.enabled = sp != null;
                slot.IconImage.sprite = sp;
                slot.IconImage.color = isCurrentStep ? Color.white : accent;
            }
            if (isCurrentStep)
            {
                slot.BorderImage.color = Color.white;
                slot.BgImage.color = new Color(accent.r * 0.22f, accent.g * 0.22f, accent.b * 0.22f, 0.94f);
                slot.ValueText.color = Color.white;
            }
            else if (filled)
            {
                slot.BorderImage.color = accent;
                slot.BgImage.color = new Color(accent.r * 0.14f, accent.g * 0.14f, accent.b * 0.14f, 0.92f);
                slot.ValueText.color = Color.Lerp(Color.white, accent, 0.35f);
            }
            else
            {
                slot.BorderImage.color = new Color(0.28f, 0.34f, 0.46f, 0.70f);
                slot.BgImage.color = new Color(0.04f, 0.06f, 0.11f, 0.85f);
                slot.ValueText.color = new Color(0.50f, 0.58f, 0.68f, 0.70f);
            }
        }

        private string GetShortModusLabel(MagicCircleData c)
        {
            if (_isFluxFormSelected) return c.trajectory == SpellTrajectory.Spargo ? "SPARGO" : (c.trajectory == SpellTrajectory.Reverbero ? "REVERBERO" : c.location.ToString().ToUpperInvariant());
            switch (c.shape)
            {
                case InvocationShape.Trias:
                    if (c.effectMode == SpellEffectMode.Fragor) return "FRAGOR";
                    if (c.effectMode == SpellEffectMode.Muta) return "MUTA";
                    return c.trajectory.ToString().ToUpperInvariant();
                case InvocationShape.Quadra:
                    return c.location.ToString().ToUpperInvariant();
                case InvocationShape.Penta:
                    if (c.location == CastLocation.Cado) return "CADO";
                    if (c.effectMode == SpellEffectMode.Pulsus) return "PULSUS";
                    if (c.trajectory == SpellTrajectory.Sequor) return "SEQUOR";
                    return "SURGO";
                default:
                    return c.effectMode.ToString().ToUpperInvariant();
            }
        }

        private void RefreshDictionaryCards()
        {
            IReadOnlyList<SpellDictionaryEntry> entries = SpellDictionary.Shared.GetAllEntries();
            _circleStepBadge.text = $"DIC ({entries.Count})";
            SetAssemblySlotState(_assemblySlots[0], _dictionaryDeleteMode ? "APAGAR" : "SALVAS", true, false, _dictionaryDeleteMode ? new Color(1f, 0.25f, 0.25f) : MenuUIHelpers.CyanBorder);
            SetAssemblySlotState(_assemblySlots[1], "[1-7]", true, false, MenuUIHelpers.GoldAccent);
            SetAssemblySlotState(_assemblySlots[2], "[X] DEL", true, false, MenuUIHelpers.SoftText);

            List<CardDescriptor> cards = new List<CardDescriptor>();
            int limit = Mathf.Min(7, entries.Count);
            for (int i = 0; i < limit; i++)
            {
                SpellDictionaryEntry e = entries[i];
                ResolvedElementProfile ep = ElementalFusionResolver.Resolve(e.blueprint);
                Color col = _dictionaryDeleteMode ? new Color(1f, 0.25f, 0.25f) : GetElementHudColor(e.blueprint.PrimaryCircle.element);
                cards.Add(new CardDescriptor
                {
                    KeyNum = i + 1,
                    Title = e.customName.ToUpperInvariant(),
                    Tag = ep.DialectWord,
                    AccentColor = col,
                    IconId = GrimoireIconGenerator.FromElement(e.blueprint.PrimaryCircle.element)
                });
            }
            ApplyCardsToBar(cards);
            _footerHintText.text = _dictionaryDeleteMode
                ? "MODO APAGAR: [1-7] Remover  |  [X] Cancelar  |  [Tab] Voltar"
                : "[1-7] Conjurar Salva  |  [X] Apagar  |  [Tab] Voltar ao Grimorio";
        }

        private List<CardDescriptor> BuildCardsForCurrentPage(MagicCircleData activeCircle, Color elemColor)
        {
            List<CardDescriptor> list = new List<CardDescriptor>(7);

            switch (_currentPage)
            {
                case 1:
                {
                    (MagicElement elem, string title, string tag)[] elems =
                    {
                        (MagicElement.Aqua,   "AQUA",   "Empurra"),
                        (MagicElement.Ignis,  "IGNIS",  "Queima"),
                        (MagicElement.Terra,  "TERRA",  "Solido"),
                        (MagicElement.Ventus, "VENTUS", "Veloz"),
                        (MagicElement.Lux,    "LUX",    "Corta"),
                        (MagicElement.Umbra,  "UMBRA",  "Drena"),
                        (MagicElement.Gravis, "GRAVIS", "Puxa")
                    };
                    MagicElement prevElem = IsCurrentCircleFusionLinked() ? _draft.circles[_currentCircleIndex - 1].element : MagicElement.None;
                    for (int i = 0; i < elems.Length; i++)
                    {
                        string tag = elems[i].tag;
                        if (prevElem != MagicElement.None)
                        {
                            if (prevElem == elems[i].elem) tag = "+Massa";
                            else
                            {
                                ElementalFusion f = ElementalFusionResolver.ResolveFusion(prevElem, elems[i].elem);
                                if (f != ElementalFusion.None) tag = ElementalFusionResolver.GetFusionProfile(f).DialectWord;
                            }
                        }
                        list.Add(new CardDescriptor
                        {
                            KeyNum = i + 1,
                            Title = elems[i].title,
                            Tag = tag,
                            AccentColor = GetElementHudColor(elems[i].elem),
                            IconId = GrimoireIconGenerator.FromElement(elems[i].elem)
                        });
                    }
                    break;
                }

                case 2:
                {
                    (string title, string tag, GrimoireIconId icon)[] forms =
                    {
                        ("TRIAS",  "Projetil", GrimoireIconId.Trias),
                        ("FLUX",   "Jorro",    GrimoireIconId.Flux),
                        ("PENTA",  "Area",     GrimoireIconId.Penta),
                        ("QUADRA", "Terreno",  GrimoireIconId.Quadra),
                        ("ORBIS",  "Escudo",   GrimoireIconId.Orbis),
                        ("SALTUS", "Dash",     GrimoireIconId.Saltus),
                        ("CUSTOS", "Torre",    GrimoireIconId.Custos)
                    };
                    for (int i = 0; i < forms.Length; i++)
                    {
                        list.Add(new CardDescriptor
                        {
                            KeyNum = i + 1,
                            Title = forms[i].title,
                            Tag = forms[i].tag,
                            AccentColor = elemColor,
                            IconId = forms[i].icon
                        });
                    }
                    break;
                }

                case 3:
                {
                    BuildModusCards(activeCircle, elemColor, list);
                    break;
                }

                case 4:
                {
                    list.Add(new CardDescriptor { KeyNum = 1, Title = "CLAVIS", Tag = "Disparar",  AccentColor = new Color(0.26f, 0.96f, 0.61f), IconId = GrimoireIconId.Clavis });
                    list.Add(new CardDescriptor { KeyNum = 2, Title = "PORTA",  Tag = "Armadilha", AccentColor = new Color(1.00f, 0.84f, 0.24f), IconId = GrimoireIconId.Porta });
                    if (_draft.circles.Count < SpellBlueprint.MaxCircles)
                    {
                        list.Add(new CardDescriptor { KeyNum = 3, Title = "FUSAO",   Tag = "Fundir",  AccentColor = new Color(0.00f, 0.83f, 1.00f), IconId = GrimoireIconId.Fusao });
                        list.Add(new CardDescriptor { KeyNum = 4, Title = "GATILHO", Tag = "Impacto", AccentColor = new Color(1.00f, 0.55f, 0.18f), IconId = GrimoireIconId.Gatilho });
                        list.Add(new CardDescriptor { KeyNum = 5, Title = "HOST",    Tag = "Moldar",  AccentColor = new Color(0.71f, 0.48f, 1.00f), IconId = GrimoireIconId.Host });
                    }
                    break;
                }
            }

            return list;
        }

        private GrimoireIconId GetFormIconId(MagicCircleData c)
        {
            if (_isFluxFormSelected) return GrimoireIconId.Flux;
            switch (c.shape)
            {
                case InvocationShape.Trias:  return GrimoireIconId.Trias;
                case InvocationShape.Penta:  return GrimoireIconId.Penta;
                case InvocationShape.Quadra: return GrimoireIconId.Quadra;
                case InvocationShape.Orbis:  return GrimoireIconId.Orbis;
                case InvocationShape.Saltus: return GrimoireIconId.Saltus;
                case InvocationShape.Custos: return GrimoireIconId.Custos;
                default:                     return GrimoireIconId.Trias;
            }
        }

        private GrimoireIconId GetModusIconId(MagicCircleData c)
        {
            if (_isFluxFormSelected)
            {
                if (c.trajectory == SpellTrajectory.Spargo) return GrimoireIconId.Spargo;
                if (c.location == CastLocation.Circum) return GrimoireIconId.Circum;
                if (c.trajectory == SpellTrajectory.Reverbero) return GrimoireIconId.Revers;
                return GrimoireIconId.Locus;
            }
            if (c.trajectory == SpellTrajectory.Spargo) return GrimoireIconId.Spargo;
            if (c.trajectory == SpellTrajectory.Reverbero || c.trajectory == SpellTrajectory.Redeo) return GrimoireIconId.Revers;
            if (c.location == CastLocation.Circum) return GrimoireIconId.Circum;
            if (c.effectMode == SpellEffectMode.Fragor) return GrimoireIconId.Clavis;
            if (c.effectMode == SpellEffectMode.Muta) return GrimoireIconId.Porta;
            return GrimoireIconId.Locus;
        }

        private void BuildModusCards(MagicCircleData c, Color elemColor, List<CardDescriptor> list)
        {
            (string title, string tag, GrimoireIconId icon)[] items;
            if (_isFluxFormSelected)
            {
                items = new[]
                {
                    ("LOCUS",  "Direto",  GrimoireIconId.Locus),
                    ("SPARGO", "Cone",    GrimoireIconId.Spargo),
                    ("CIRCUM", "Pinca",   GrimoireIconId.Circum),
                    ("REVERS", "Reflexo", GrimoireIconId.Revers)
                };
            }
            else
            {
                switch (c.shape)
                {
                    case InvocationShape.Trias:
                        items = new[]
                        {
                            ("VOR",    "Rapido",    GrimoireIconId.Trias),
                            ("FRAGOR", "Pesado",    GrimoireIconId.Clavis),
                            ("SPARGO", "Cone",      GrimoireIconId.Spargo),
                            ("SEQUOR", "Homing",    GrimoireIconId.Locus),
                            ("REVERS", "Ricochete", GrimoireIconId.Revers),
                            ("REDEO",  "Retorno",   GrimoireIconId.Revers),
                            ("MUTA",   "Adesivo",   GrimoireIconId.Porta)
                        };
                        break;
                    case InvocationShape.Quadra:
                        items = new[]
                        {
                            ("SURGO",   "Muralha", GrimoireIconId.Quadra),
                            ("PONS",    "Ponte",   GrimoireIconId.Flux),
                            ("COLUMNA", "Pilar",   GrimoireIconId.Custos),
                            ("LOCUS",   "Prisao",  GrimoireIconId.Circum)
                        };
                        break;
                    case InvocationShape.Penta:
                        items = new[]
                        {
                            ("SURGO",  "Chao",     GrimoireIconId.Quadra),
                            ("CADO",   "Meteoro",  GrimoireIconId.Clavis),
                            ("PULSUS", "Chuva",    GrimoireIconId.Spargo),
                            ("SEQUOR", "Persegue", GrimoireIconId.Locus)
                        };
                        break;
                    case InvocationShape.Orbis:
                        items = new[]
                        {
                            ("FLUX",   "Continuo", GrimoireIconId.Orbis),
                            ("PULSUS", "Ondas",    GrimoireIconId.Penta),
                            ("FRAGOR", "Detona",   GrimoireIconId.Clavis),
                            ("MUTA",   "Absorve",  GrimoireIconId.Circum)
                        };
                        break;
                    case InvocationShape.Saltus:
                        items = new[]
                        {
                            ("FLUX",   "Longo",    GrimoireIconId.Saltus),
                            ("PULSUS", "Recuo",    GrimoireIconId.Revers),
                            ("FRAGOR", "Explosao", GrimoireIconId.Clavis)
                        };
                        break;
                    case InvocationShape.Custos:
                        items = new[]
                        {
                            ("LOCUS",  "Ofensiva", GrimoireIconId.Locus),
                            ("SURGO",  "Guarda",   GrimoireIconId.Orbis),
                            ("FRAGOR", "Explode",  GrimoireIconId.Clavis)
                        };
                        break;
                    default:
                        items = Array.Empty<(string, string, GrimoireIconId)>();
                        break;
                }
            }

            for (int i = 0; i < items.Length; i++)
            {
                list.Add(new CardDescriptor
                {
                    KeyNum = i + 1,
                    Title = items[i].title,
                    Tag = items[i].tag,
                    AccentColor = elemColor,
                    IconId = items[i].icon
                });
            }
        }

        private void ApplyCardsToBar(List<CardDescriptor> cards)
        {
            for (int i = 0; i < _optionCards.Length; i++)
            {
                OptionCardView view = _optionCards[i];
                if (i < cards.Count)
                {
                    CardDescriptor d = cards[i];
                    view.Root.SetActive(true);
                    view.BaseBorderColor = d.AccentColor;
                    if (view.PulseTimer <= 0f) view.BorderImage.color = d.AccentColor;
                    view.BgImage.color = new Color(
                        0.04f + d.AccentColor.r * 0.14f,
                        0.05f + d.AccentColor.g * 0.14f,
                        0.09f + d.AccentColor.b * 0.14f,
                        0.92f);
                    view.IconImage.sprite = GrimoireIconGenerator.GetIcon(d.IconId);
                    view.IconImage.color = d.AccentColor;
                    view.KeyText.text = d.KeyNum.ToString();
                    view.KeyText.color = Color.Lerp(Color.white, d.AccentColor, 0.35f);
                    view.TitleText.text = d.Title;
                    view.TagText.text = d.Tag;
                }
                else
                {
                    view.Root.SetActive(false);
                }
            }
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
