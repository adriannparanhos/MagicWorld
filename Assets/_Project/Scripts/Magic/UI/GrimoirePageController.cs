using System;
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
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace MagicWorld.Magic.UI
{
    /// <summary>
    /// Controlador do Grimório Arcano — Fluxo "Orbes Primeiro" (Estilo Magicka) + Estética Vidro Arcano:
    /// - NUNCA destrava o cursor nem bloqueia WASD, pulo/voo (Espaço/E), dash (Shift) ou câmera com o mouse.
    /// - Etapa 1 (Orbes): Aperte 1–7 em sequência para empilhar 1 a 3 elementos com preview ao vivo das fusões!
    ///   Ao encaixar o 3º orbe, avança automaticamente para Forma (ou confirmação instantânea em 6-6-6 DOOM).
    ///   Com 1 ou 2 orbes, clique LMB ou aperte [F]/[Enter] para ir direto para Forma.
    /// - Etapa 2 (Forma): 1–7 escolhe Trias/Flux/Penta/Quadra/Orbis/Saltus/Custos (já mostrando nomes de fusões!).
    ///   Clique LMB/[F] dispara rápido como Trias.
    /// - Etapa 3 (Modus): 1–4 (ou 1–7) escolhe o modificador contextual e DISPARA IMEDIATAMENTE (zero página 4!).
    /// - [R] no Grimório alterna Clavis (Disparar) / Porta (Armadilha).
    /// - [R] com Grimório fechado faz Recast instantâneo da última magia montada!
    /// - [T] na Etapa 2/3 alterna encadeamento avançado (+Gatilho / +Host) quando houver espaço de círculo.
    /// </summary>
    public sealed class GrimoirePageController : MonoBehaviour
    {
        public static GrimoirePageController Instance { get; private set; }

        public event Action<SpellBlueprint> OnSpellCastRequested;

        public const int TotalPages = 3;

        private enum CraftStage
        {
            Elements = 1,
            Shape = 2,
            Modus = 3,
            DoomConfirm = 4
        }

        // Root & animações
        private GameObject _overlayPanel;
        private RectTransform _barRootRt;
        private CanvasGroup _barCanvasGroup;
        private CanvasGroup _cardsCanvasGroup;

        // Linha 1: Banner Vivo da Magia / Fusão
        private Image _bannerBodyImg;
        private Image _bannerFrameImg;
        private Image _bannerGlowImg;
        private TMP_Text _bannerText;

        // Linha 2: 3 Orbes Conectados + Pílulas de Etapa / Modo / MP
        private OrbSocketView[] _orbSockets;
        private Image[] _orbBeams;
        private Image _stagePillFrame;
        private Image _stagePillBody;
        private TMP_Text _stagePillText;
        private Image _modePillFrame;
        private Image _modePillBody;
        private TMP_Text _modePillText;
        private RectTransform _manaPillRt;
        private Image _manaPillFrame;
        private TMP_Text _manaCdText;

        // Linha 3 & 4: 7 Cards Vidro Arcano + Rodapé Contextual
        private OptionCardView[] _optionCards;
        private TMP_Text _footerHintText;

        private AudioSource _uiAudioSource;
        private static AudioClip _runicClickClip;
        private static AudioClip _orbSlotClip;

        private float _openAnim;
        private float _manaShakeTimer;
        private Vector2 _manaPillBasePos;
        private float _stageCascadeTimer;

        // Controle Magicka no Mouse (LMB curto = TRIAS, segurar LMB 0.24s = FLUX, MMB = PENTA Surgo)
        private const float LmbHoldToFluxSeconds = 0.24f;
        private bool _isTrackingLmbHold;
        private float _lmbHoldElapsed;

        // Estado do Draft (Orbes Primeiro)
        private SpellBlueprint _draft;
        private int _currentGroupStartIdx;
        private int _activeOrbCount; // 0..3 no grupo atual
        private CraftStage _stage = CraftStage.Elements;
        private bool _isFluxFormSelected;
        private bool _trapModePorta;
        private CircleCombineMode _pendingChainMode = CircleCombineMode.Fusion;
        private bool _isOpen;
        private bool _isDictionaryTab;
        private bool _dictionaryDeleteMode;

        // Recast Rápido ([R] com Grimório fechado)
        private SpellBlueprint _lastCastBlueprint;
        private string _lastCastSummary = string.Empty;
        private Color _lastCastColor = MenuUIHelpers.GoldAccent;
        private MagicElement _lastCastElement = MagicElement.None;
        private float _lastRecastTime = -10f;

        public bool IsOpen => _isOpen;
        public bool IsDictionaryTab => _isDictionaryTab;
        public int CurrentPage => (int)_stage;
        public int CurrentCircleIndex => Mathf.Max(0, _draft != null ? _draft.circles.Count - 1 : 0);
        public SpellBlueprint CurrentDraft => _draft;

        public bool HasLastCastSpell => _lastCastBlueprint != null && !_lastCastBlueprint.IsEmpty;
        public string LastCastSummary => _lastCastSummary;
        public Color LastCastColor => _lastCastColor;
        public MagicElement LastCastElement => _lastCastElement;

        private struct CardDescriptor
        {
            public int KeyNum;
            public string Title;
            public string Tag;
            public Color AccentColor;
            public Color TagColor;
            public GrimoireIconId IconId;
            public bool HighlightPulse;
        }

        private sealed class OptionCardView
        {
            public GameObject Root;
            public RectTransform Rect;
            public CanvasGroup Group;
            public Image BodyImage;
            public Image FrameImage;
            public Image IconGlowImage;
            public Image KeyBadgeImage;
            public Image IconImage;
            public TMP_Text KeyText;
            public TMP_Text TitleText;
            public TMP_Text TagText;
            public Color BaseAccent;
            public float PulseTimer;
            public bool HighlightPulse;
        }

        private sealed class OrbSocketView
        {
            public RectTransform Rect;
            public Image GlowImage;
            public Image SocketBgImage;
            public Image RingImage;
            public Image IconImage;
            public TMP_Text RomanText;
            public float PopTimer;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            GrimoireHudView legacy1 = FindAnyObjectByType<GrimoireHudView>(FindObjectsInactive.Include);
            if (legacy1 != null) { legacy1.SetOpen(false); legacy1.enabled = false; }

            GrimoireModularUI legacy2 = FindAnyObjectByType<GrimoireModularUI>(FindObjectsInactive.Include);
            if (legacy2 != null) { legacy2.SetOpen(false); legacy2.enabled = false; }

            _draft = SpellBlueprint.CreateDefault();
            BuildArcaneOverlay();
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
            Mouse mouse = Mouse.current;
            if (kb == null) return;

            bool namingModalOpen = VoiceSpellController.Instance != null && VoiceSpellController.Instance.IsNamingModalOpen;
            bool uiTyping = namingModalOpen || (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null);

            if (!uiTyping && kb.gKey.wasPressedThisFrame)
            {
                SetOpen(!_isOpen);
                return;
            }

            // Recast instantâneo da última magia montada ([R] com Grimório fechado!)
            if (!_isOpen)
            {
                if (!uiTyping && kb.rKey.wasPressedThisFrame && HasLastCastSpell)
                {
                    TryRecastLastSpell();
                }
                return;
            }

            if (kb.escapeKey.wasPressedThisFrame)
            {
                SetOpen(false);
                return;
            }

            if (kb.tabKey.wasPressedThisFrame)
            {
                _isDictionaryTab = !_isDictionaryTab;
                _dictionaryDeleteMode = false;
                _stageCascadeTimer = 0.28f;
                TriggerPageFlip(forward: _isDictionaryTab);
                RefreshOverlayText();
                return;
            }

            if (_isDictionaryTab)
            {
                if (kb.xKey.wasPressedThisFrame)
                {
                    _dictionaryDeleteMode = !_dictionaryDeleteMode;
                    RefreshOverlayText();
                    return;
                }
                if (kb.backspaceKey.wasPressedThisFrame || (mouse != null && mouse.backButton.wasPressedThisFrame))
                {
                    _isDictionaryTab = false;
                    _dictionaryDeleteMode = false;
                    _stageCascadeTimer = 0.28f;
                    TriggerPageFlip(forward: false);
                    RefreshOverlayText();
                    return;
                }
                int dicDigit = ReadPressedDigit1To10(kb);
                if (dicDigit >= 1 && dicDigit <= 7) SelectDictionarySlot(dicDigit);
                return;
            }

            // Alterna CLAVIS (Disparar) <-> PORTA (Armadilha) a qualquer momento no Grimório com [R]
            if (kb.rKey.wasPressedThisFrame && _stage != CraftStage.DoomConfirm)
            {
                _trapModePorta = !_trapModePorta;
                _draft.outerTrigger = _trapModePorta ? OuterRingTrigger.Porta : OuterRingTrigger.Clavis;
                PlayRunicClick(pitchOverride: _trapModePorta ? 1.24f : 0.96f);
                PushLiveSculpt();
                RefreshOverlayText();
                return;
            }

            // Alterna encadeamento avançado (+Gatilho) na Etapa 2/3 se houver espaço de círculo com [T]
            if (kb.tKey.wasPressedThisFrame && (_stage == CraftStage.Shape || _stage == CraftStage.Modus) && _draft.circles.Count < SpellBlueprint.MaxCircles)
            {
                _pendingChainMode = _pendingChainMode == CircleCombineMode.Fusion
                    ? CircleCombineMode.OnHitTrigger
                    : CircleCombineMode.Fusion;
                PlayRunicClick(pitchOverride: 1.18f);
                RefreshOverlayText();
                return;
            }

            // Desfazer / Voltar 1 passo
            bool backPressed = kb.backspaceKey.wasPressedThisFrame ||
                               (mouse != null && mouse.backButton.wasPressedThisFrame);
            if (backPressed)
            {
                GoPreviousPage();
                return;
            }

            // Botão do Meio (Scroll Click / MMB) -> Solta PENTA (Surgo) imediatamente (ou libera DOOM)!
            if (mouse != null && mouse.middleButton.wasPressedThisFrame)
            {
                _isTrackingLmbHold = false;
                _lmbHoldElapsed = 0f;
                HandleMagickaMiddleClick();
                return;
            }

            // Estilo Magicka no LMB: Clique curto (<0.24s) = TRIAS | Segurar (>=0.24s) = FLUX!
            if (mouse != null)
            {
                if (mouse.leftButton.wasPressedThisFrame)
                {
                    if (_stage == CraftStage.DoomConfirm)
                    {
                        TryFinalizeCurrentSpell(suppressLmbAfterClose: true);
                        return;
                    }
                    if (_stage == CraftStage.Modus)
                    {
                        ApplyModusToCurrentGroup(1);
                        CompleteModusStep(suppressLmbAfterClose: true);
                        return;
                    }
                    if ((_stage == CraftStage.Elements && _activeOrbCount > 0) || _stage == CraftStage.Shape)
                    {
                        _isTrackingLmbHold = true;
                        _lmbHoldElapsed = 0f;
                    }
                    else
                    {
                        PlayRunicClick(pitchOverride: 0.72f);
                    }
                }
                else if (_isTrackingLmbHold && mouse.leftButton.isPressed)
                {
                    _lmbHoldElapsed += Time.unscaledDeltaTime;
                    if (_lmbHoldElapsed >= LmbHoldToFluxSeconds)
                    {
                        _isTrackingLmbHold = false;
                        _lmbHoldElapsed = 0f;
                        FireMagickaQuickShape(shapeNum: 2, suppressLmbAfterClose: true); // FLUX!
                        return;
                    }
                }
                else if (_isTrackingLmbHold && mouse.leftButton.wasReleasedThisFrame)
                {
                    _isTrackingLmbHold = false;
                    _lmbHoldElapsed = 0f;
                    FireMagickaQuickShape(shapeNum: 1, suppressLmbAfterClose: true); // TRIAS!
                    return;
                }
            }

            // [F] / [Enter] avança manualmente de Orbes (1-2) para Forma (ou dispara rápido na Etapa 2/3)
            bool confirmKeyPressed = kb.fKey.wasPressedThisFrame ||
                                     kb.enterKey.wasPressedThisFrame ||
                                     kb.numpadEnterKey.wasPressedThisFrame;
            if (confirmKeyPressed)
            {
                _isTrackingLmbHold = false;
                _lmbHoldElapsed = 0f;
                HandleQuickConfirmOrCast(fromMouseClick: false);
                return;
            }

            int digit = ReadPressedDigit1To10(kb);
            if (digit > 0)
            {
                _isTrackingLmbHold = false;
                _lmbHoldElapsed = 0f;
                SelectOption(digit);
            }
        }

        public void SetOpen(bool open, bool notifyNetwork = true)
        {
            _isOpen = open;
            if (_overlayPanel != null && open) _overlayPanel.SetActive(true);

            VoiceSpellRecorder voice = FindAnyObjectByType<VoiceSpellRecorder>();
            if (voice != null) voice.IsVoiceInputBlocked = open;

            if (open)
            {
                _draft = SpellBlueprint.CreateDefault();
                _currentGroupStartIdx = 0;
                _activeOrbCount = 0;
                _stage = CraftStage.Elements;
                _isFluxFormSelected = false;
                _trapModePorta = false;
                _pendingChainMode = CircleCombineMode.Fusion;
                _isDictionaryTab = false;
                _dictionaryDeleteMode = false;
                _isTrackingLmbHold = false;
                _lmbHoldElapsed = 0f;
                _stageCascadeTimer = 0.28f;
                RefreshOverlayText();
                ClearLiveSculpt(); // Só esculpe ao encaixar o 1º orbe!
                PlayRunicClick(pitchOverride: 1.08f);
            }
            else
            {
                _isTrackingLmbHold = false;
                _lmbHoldElapsed = 0f;
                ClearLiveSculpt();
            }

            if (notifyNetwork && NetworkMagePlayer.LocalPlayer != null)
            {
                NetworkMagePlayer.LocalPlayer.SetGrimoireOpenLocal(open);
            }
        }

        public bool TryRecastLastSpell()
        {
            if (!HasLastCastSpell) return false;
            if (Time.unscaledTime - _lastRecastTime < 0.22f) return false;
            _lastRecastTime = Time.unscaledTime;

            SpellBlueprint bp = _lastCastBlueprint.Clone();
            bp.Sanitize();
            ResolvedElementProfile prof = ElementalFusionResolver.Resolve(bp);
            if (GetLocalPlayerCurrentMana() < prof.ManaCost)
            {
                PlayRunicClick(pitchOverride: 0.68f);
                CombatEventBannerHUD.ShowStatusToast($"Sem MP para Recast ({Mathf.CeilToInt(prof.ManaCost)} MP)", new Color(1f, 0.35f, 0.35f), 1.3f);
                return false;
            }

            PlayRunicClick(pitchOverride: 1.26f);
            DispatchCast(bp, notifyNamingFlow: false);
            return true;
        }

        private void HandleMagickaMiddleClick()
        {
            if (_stage == CraftStage.DoomConfirm)
            {
                TryFinalizeCurrentSpell(suppressLmbAfterClose: true);
                return;
            }
            if ((_stage == CraftStage.Elements && _activeOrbCount > 0) || _stage == CraftStage.Shape || _stage == CraftStage.Modus)
            {
                FireMagickaQuickShape(shapeNum: 3, suppressLmbAfterClose: true); // PENTA (Surgo)!
            }
            else
            {
                PlayRunicClick(pitchOverride: 0.72f);
            }
        }

        private void FireMagickaQuickShape(int shapeNum, bool suppressLmbAfterClose)
        {
            if (_activeOrbCount <= 0 && _currentGroupStartIdx == 0)
            {
                PlayRunicClick(pitchOverride: 0.72f);
                return;
            }
            if (IsCurrentDraftDoom())
            {
                TryFinalizeCurrentSpell(suppressLmbAfterClose);
                return;
            }
            ApplyShapeToCurrentGroup(shapeNum);
            ApplyModusToCurrentGroup(1); // Trias=Vor, Flux=Locus, Penta=Surgo
            CompleteModusStep(suppressLmbAfterClose);
        }

        private void HandleQuickConfirmOrCast(bool fromMouseClick)
        {
            switch (_stage)
            {
                case CraftStage.Elements:
                    if (_activeOrbCount <= 0)
                    {
                        PlayRunicClick(pitchOverride: 0.72f);
                        return;
                    }
                    if (IsCurrentDraftDoom())
                    {
                        TryFinalizeCurrentSpell(suppressLmbAfterClose: fromMouseClick);
                        return;
                    }
                    AdvanceToStage(CraftStage.Shape, forward: true);
                    break;

                case CraftStage.Shape:
                    // Disparo ultra-rápido: aplica Trias (Vor) no grupo atual e já dispara!
                    ApplyShapeToCurrentGroup(1);
                    TryFinalizeCurrentSpell(suppressLmbAfterClose: fromMouseClick);
                    break;

                case CraftStage.Modus:
                    // Disparo ultra-rápido: aplica o Modus padrão (opção 1) e já dispara!
                    ApplyModusToCurrentGroup(1);
                    CompleteModusStep(suppressLmbAfterClose: fromMouseClick);
                    break;

                case CraftStage.DoomConfirm:
                    TryFinalizeCurrentSpell(suppressLmbAfterClose: fromMouseClick);
                    break;
            }
        }

        public void SelectOption(int num)
        {
            if (!_isOpen) return;

            switch (_stage)
            {
                case CraftStage.Elements:
                {
                    if (num < 1 || num > 7) return;
                    int maxOrbsInGroup = SpellBlueprint.MaxCircles - _currentGroupStartIdx;
                    if (_activeOrbCount >= maxOrbsInGroup) return;

                    MagicElement chosen = (MagicElement)num;
                    int targetCircleIdx = _currentGroupStartIdx + _activeOrbCount;

                    if (_activeOrbCount == 0)
                    {
                        while (_draft.circles.Count <= targetCircleIdx)
                            _draft.circles.Add(new MagicCircleData());
                        MagicCircleData c = _draft.circles[targetCircleIdx];
                        c.element = chosen;
                        c.shape = InvocationShape.Trias;
                        c.location = CastLocation.Locus;
                        c.trajectory = SpellTrajectory.Vor;
                        c.effectMode = SpellEffectMode.Pulsus;
                    }
                    else
                    {
                        _draft.SetLinkMode(targetCircleIdx - 1, CircleCombineMode.Fusion);
                        MagicCircleData cloned = _draft.circles[targetCircleIdx - 1].Clone();
                        cloned.element = chosen;
                        if (targetCircleIdx < _draft.circles.Count)
                            _draft.circles[targetCircleIdx] = cloned;
                        else
                            _draft.circles.Add(cloned);
                    }

                    _activeOrbCount++;
                    TriggerCardClickJuice(num - 1, orbSocketToPop: targetCircleIdx);
                    PlayOrbSlotChime(targetCircleIdx);

                    // 6-6-6 DOOM -> Confirmação imediata em 1 toque!
                    if (IsCurrentDraftDoom())
                    {
                        AdvanceToStage(CraftStage.DoomConfirm, forward: true);
                    }
                    // Preencheu o último orbe disponível (3º orbe) -> avança automaticamente para FORMA!
                    else if (_activeOrbCount >= maxOrbsInGroup)
                    {
                        AdvanceToStage(CraftStage.Shape, forward: true);
                    }
                    else
                    {
                        PushLiveSculpt();
                        RefreshOverlayText();
                    }
                    break;
                }

                case CraftStage.Shape:
                {
                    if (num < 1 || num > 5) return;
                    TriggerCardClickJuice(num - 1, orbSocketToPop: -1);
                    ApplyShapeToCurrentGroup(num);
                    AdvanceToStage(CraftStage.Modus, forward: true);
                    break;
                }

                case CraftStage.Modus:
                {
                    if (!ApplyModusToCurrentGroup(num)) return;
                    TriggerCardClickJuice(num - 1, orbSocketToPop: -1);
                    CompleteModusStep(suppressLmbAfterClose: false);
                    break;
                }

                case CraftStage.DoomConfirm:
                {
                    if (num == 1)
                    {
                        TriggerCardClickJuice(0, orbSocketToPop: -1);
                        TryFinalizeCurrentSpell(suppressLmbAfterClose: false);
                    }
                    break;
                }
            }
        }

        private void ApplyShapeToCurrentGroup(int shapeNum)
        {
            _isFluxFormSelected = false;
            InvocationShape shape = InvocationShape.Trias;
            CastLocation loc = CastLocation.Locus;
            SpellTrajectory traj = SpellTrajectory.Vor;
            SpellEffectMode eff = SpellEffectMode.Pulsus;

            switch (shapeNum)
            {
                case 1: shape = InvocationShape.Trias;  loc = CastLocation.Locus; traj = SpellTrajectory.Vor; eff = SpellEffectMode.Pulsus; break;
                case 2: shape = InvocationShape.Trias;  loc = CastLocation.Locus; traj = SpellTrajectory.Vor; eff = SpellEffectMode.Flux; _isFluxFormSelected = true; break;
                case 3: shape = InvocationShape.Penta;  loc = CastLocation.Surgo; traj = SpellTrajectory.Vor; eff = SpellEffectMode.Flux; break;
                case 4: shape = InvocationShape.Quadra; loc = CastLocation.Locus; traj = SpellTrajectory.Vor; eff = SpellEffectMode.Flux; break;
                case 5: shape = InvocationShape.Custos; loc = CastLocation.Locus; traj = SpellTrajectory.Vor; eff = SpellEffectMode.Pulsus; break;
            }

            int lastIdx = Mathf.Min(_draft.circles.Count - 1, _currentGroupStartIdx + Mathf.Max(1, _activeOrbCount) - 1);
            for (int i = _currentGroupStartIdx; i <= lastIdx; i++)
            {
                _draft.circles[i].shape = shape;
                _draft.circles[i].location = loc;
                _draft.circles[i].trajectory = traj;
                _draft.circles[i].effectMode = eff;
            }
        }

        private bool ApplyModusToCurrentGroup(int num)
        {
            MagicCircleData head = GetActiveGroupHead();
            if (!ApplyContextualModus(head, num)) return false;

            int lastIdx = Mathf.Min(_draft.circles.Count - 1, _currentGroupStartIdx + Mathf.Max(1, _activeOrbCount) - 1);
            for (int i = _currentGroupStartIdx + 1; i <= lastIdx; i++)
            {
                _draft.circles[i].shape = head.shape;
                _draft.circles[i].location = head.location;
                _draft.circles[i].trajectory = head.trajectory;
                _draft.circles[i].effectMode = head.effectMode;
            }
            return true;
        }

        private void CompleteModusStep(bool suppressLmbAfterClose)
        {
            // Se o jogador ativou [T] (+Gatilho ou +Host) e ainda cabe círculo, encadeia um novo grupo!
            if (_pendingChainMode != CircleCombineMode.Fusion && _draft.circles.Count < SpellBlueprint.MaxCircles)
            {
                int linkIdx = _draft.circles.Count - 1;
                _draft.SetLinkMode(linkIdx, _pendingChainMode);
                _pendingChainMode = CircleCombineMode.Fusion;
                _currentGroupStartIdx = _draft.circles.Count;
                _activeOrbCount = 0;
                _isFluxFormSelected = false;
                AdvanceToStage(CraftStage.Elements, forward: true);
                return;
            }

            TryFinalizeCurrentSpell(suppressLmbAfterClose);
        }

        private void TryFinalizeCurrentSpell(bool suppressLmbAfterClose)
        {
            if (!HasEnoughManaForCurrentDraft())
            {
                _manaShakeTimer = 0.30f;
                PlayRunicClick(pitchOverride: 0.68f);
                return;
            }

            _draft.outerTrigger = _trapModePorta ? OuterRingTrigger.Porta : OuterRingTrigger.Clavis;
            FinalizeAndCast(suppressLmbAfterClose);
        }

        public void GoPreviousPage()
        {
            if (!_isOpen) return;

            switch (_stage)
            {
                case CraftStage.DoomConfirm:
                    PopLastOrbInGroup();
                    AdvanceToStage(CraftStage.Elements, forward: false);
                    return;

                case CraftStage.Modus:
                    AdvanceToStage(CraftStage.Shape, forward: false);
                    return;

                case CraftStage.Shape:
                    // Se avançou automaticamente ao preencher o 3º orbe, desencaixa o último orbe para corrigir rápido!
                    if (_activeOrbCount >= SpellBlueprint.MaxCircles - _currentGroupStartIdx)
                        PopLastOrbInGroup();
                    AdvanceToStage(CraftStage.Elements, forward: false);
                    return;

                case CraftStage.Elements:
                    if (_activeOrbCount > 0)
                    {
                        PopLastOrbInGroup();
                        PlayRunicClick(pitchOverride: 0.86f);
                        if (_activeOrbCount == 0 && _currentGroupStartIdx == 0)
                            ClearLiveSculpt();
                        else
                            PushLiveSculpt();
                        RefreshOverlayText();
                    }
                    else if (_currentGroupStartIdx > 0)
                    {
                        // Volta ao grupo anterior removendo o link inacabado
                        int prevEnd = _draft.circles.Count - 1;
                        _currentGroupStartIdx = FindGroupStartForIndex(prevEnd);
                        _activeOrbCount = prevEnd - _currentGroupStartIdx + 1;
                        MagicCircleData head = GetActiveGroupHead();
                        _isFluxFormSelected = head.shape == InvocationShape.Trias && head.effectMode == SpellEffectMode.Flux;
                        AdvanceToStage(CraftStage.Modus, forward: false);
                    }
                    return;
            }
        }

        private void PopLastOrbInGroup()
        {
            if (_activeOrbCount <= 0) return;
            int idxToRemove = _currentGroupStartIdx + _activeOrbCount - 1;
            _activeOrbCount--;
            if (idxToRemove > 0 && idxToRemove < _draft.circles.Count)
            {
                _draft.circles.RemoveAt(idxToRemove);
            }
        }

        private int FindGroupStartForIndex(int circleIdx)
        {
            int idx = Mathf.Clamp(circleIdx, 0, Mathf.Max(0, _draft.circles.Count - 1));
            while (idx > 0 && _draft.GetLinkMode(idx - 1) == CircleCombineMode.Fusion)
                idx--;
            return idx;
        }

        private void AdvanceToStage(CraftStage nextStage, bool forward)
        {
            _stage = nextStage;
            _stageCascadeTimer = 0.28f;
            TriggerPageFlip(forward);
            if (_activeOrbCount > 0 || _currentGroupStartIdx > 0)
                PushLiveSculpt();
            RefreshOverlayText();
        }

        private bool ApplyContextualModus(MagicCircleData cur, int num)
        {
            if (_isFluxFormSelected)
            {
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
                    // QUADRA (Prisão, Controle & Defesa): 1=Carcer (Prisão 10s), 2=Catena (Correntes Anti-Voo), 3=Vallum (Muralha/Escudo)
                    cur.trajectory = SpellTrajectory.Vor;
                    cur.effectMode = SpellEffectMode.Flux;
                    switch (num)
                    {
                        case 1: cur.location = CastLocation.Locus;  return true; // CARCER
                        case 2: cur.location = CastLocation.Circum; return true; // CATENA
                        case 3: cur.location = CastLocation.Surgo;  return true; // VALLUM
                        default: return false;
                    }

                case InvocationShape.Penta:
                    switch (num)
                    {
                        case 1: cur.location = CastLocation.Surgo; cur.trajectory = SpellTrajectory.Vor;    cur.effectMode = SpellEffectMode.Flux;   return true;
                        case 2: cur.location = CastLocation.Cado;  cur.trajectory = SpellTrajectory.Vor;    cur.effectMode = SpellEffectMode.Fragor; return true;
                        case 3: cur.location = CastLocation.Cado;  cur.trajectory = SpellTrajectory.Spargo; cur.effectMode = SpellEffectMode.Pulsus; return true;
                        case 4: cur.location = CastLocation.Surgo; cur.trajectory = SpellTrajectory.Sequor; cur.effectMode = SpellEffectMode.Flux;   return true;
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

            SpellBlueprint toCast = chosen.blueprint.Clone();
            toCast.Sanitize();
            RecordLastCastSpell(toCast, chosen.customName.ToUpperInvariant());
            SetOpen(false);
            DispatchCast(toCast, notifyNamingFlow: false);
        }

        private void FinalizeAndCast(bool suppressLmbAfterClose)
        {
            SpellBlueprint toCast = _draft.Clone();
            toCast.Sanitize();
            ResolvedElementProfile prof = ElementalFusionResolver.Resolve(toCast);
            Debug.Log($"[Grimoire] Finalizando magia: {prof.DialectWord} | Forma={toCast.PrimaryCircle.shape} | Efeito={toCast.PrimaryCircle.effectMode} | Gatilho={toCast.outerTrigger} | Circulos={toCast.circles.Count}");

            RecordLastCastSpell(toCast, null);
            SetOpen(false);
            if (suppressLmbAfterClose && NetworkMagePlayer.LocalPlayer != null)
                NetworkMagePlayer.LocalPlayer.RestoreControlFromUI(0.32f);

            DispatchCast(toCast, notifyNamingFlow: true);
        }

        private void RecordLastCastSpell(SpellBlueprint bp, string customLabel)
        {
            if (bp == null || bp.IsEmpty) return;
            _lastCastBlueprint = bp.Clone();
            ResolvedElementProfile prof = ElementalFusionResolver.Resolve(_lastCastBlueprint);
            bool isDoom = prof != null && prof.Cataclysm == TripleCataclysm.Doom;
            _lastCastElement = _lastCastBlueprint.PrimaryCircle.element;
            _lastCastColor = isDoom
                ? new Color(0.95f, 0.14f, 0.22f)
                : (prof != null && (prof.IsFusion || prof.IsCataclysm) ? prof.PrimaryColor : GetElementHudColor(_lastCastElement));

            if (!string.IsNullOrEmpty(customLabel))
            {
                _lastCastSummary = customLabel;
            }
            else if (isDoom)
            {
                _lastCastSummary = "D O O M";
            }
            else
            {
                string name = prof != null && !string.IsNullOrEmpty(prof.DialectWord)
                    ? prof.DialectWord.ToUpperInvariant()
                    : _lastCastElement.ToString().ToUpperInvariant();
                bool isFlux = _lastCastBlueprint.PrimaryCircle.shape == InvocationShape.Trias &&
                              _lastCastBlueprint.PrimaryCircle.effectMode == SpellEffectMode.Flux;
                string form = isFlux ? "FLUX" : _lastCastBlueprint.PrimaryCircle.shape.ToString().ToUpperInvariant();
                _lastCastSummary = $"{name} · {form}";
            }
        }

        private void DispatchCast(SpellBlueprint toCast, bool notifyNamingFlow)
        {
            if (notifyNamingFlow)
                VoiceSpellController.EnsureInstance().NotifyGrimoireSpellCast(toCast);

            if (OnSpellCastRequested != null)
            {
                OnSpellCastRequested.Invoke(toCast);
                return;
            }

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
                NetworkMagePlayer.LocalPlayer.TriggerGrimoirePageFlipLocal(forward);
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

        private MagicCircleData GetActiveGroupHead()
        {
            _draft.Sanitize();
            int idx = Mathf.Clamp(_currentGroupStartIdx, 0, _draft.circles.Count - 1);
            return _draft.circles[idx];
        }

        private bool IsCurrentDraftDoom()
        {
            if (_draft == null || _activeOrbCount < 3 || _currentGroupStartIdx != 0) return false;
            return _draft.IsDoomForbidden();
        }

        // ==================== CONSTRUÇÃO DA UI VIDRO ARCANO (ZERO CLIPPING) ====================

        private void BuildArcaneOverlay()
        {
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

            _overlayPanel = new GameObject("GrimoireArcaneBar", typeof(RectTransform), typeof(CanvasGroup));
            _overlayPanel.transform.SetParent(canvas.transform, false);
            _barRootRt = _overlayPanel.GetComponent<RectTransform>();
            _barRootRt.anchorMin = new Vector2(0.11f, 0.048f);
            _barRootRt.anchorMax = new Vector2(0.89f, 0.345f);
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

            // 1. LINHA 1: BANNER VIVO DA FUSÃO / MAGIA RESULTANTE
            GameObject bannerWrap = new GameObject("FusionBannerRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            bannerWrap.transform.SetParent(_overlayPanel.transform, false);
            bannerWrap.GetComponent<LayoutElement>().preferredHeight = 36f;
            HorizontalLayoutGroup bH = bannerWrap.GetComponent<HorizontalLayoutGroup>();
            bH.childAlignment = TextAnchor.MiddleCenter;
            bH.childControlWidth = false;
            bH.childControlHeight = true;
            bH.childForceExpandWidth = false;
            bH.childForceExpandHeight = false;

            CreateArcaneGlassPill(bannerWrap.transform, "FusionResultBanner", 590f, 34f,
                new Color(0.05f, 0.08f, 0.15f, 0.86f), MenuUIHelpers.GoldAccent, 16f,
                out _bannerBodyImg, out _bannerFrameImg, out _bannerText, out _, addCenterGlow: true, out _bannerGlowImg);

            // 2. LINHA 2: 3 ORBES RÚNICOS CONECTADOS + ETAPA + MODO + MP/CD
            GameObject topRow = new GameObject("OrbsAndStatusRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            topRow.transform.SetParent(_overlayPanel.transform, false);
            topRow.GetComponent<LayoutElement>().preferredHeight = 52f;
            HorizontalLayoutGroup topH = topRow.GetComponent<HorizontalLayoutGroup>();
            topH.spacing = 12f;
            topH.childAlignment = TextAnchor.MiddleCenter;
            topH.childControlWidth = false;
            topH.childControlHeight = false;
            topH.childForceExpandWidth = false;
            topH.childForceExpandHeight = false;

            // Grupo de 3 Orbes conectados por 2 feixes luminosos (sizeDelta explícito = 204x50 para ZERO sobreposição!)
            GameObject orbsCluster = new GameObject("OrbsCluster", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            orbsCluster.transform.SetParent(topRow.transform, false);
            RectTransform ocRt = orbsCluster.GetComponent<RectTransform>();
            ocRt.sizeDelta = new Vector2(204f, 50f);
            LayoutElement ocLe = orbsCluster.GetComponent<LayoutElement>();
            ocLe.preferredWidth = 204f;
            ocLe.preferredHeight = 50f;
            HorizontalLayoutGroup ocH = orbsCluster.GetComponent<HorizontalLayoutGroup>();
            ocH.spacing = 0f;
            ocH.childAlignment = TextAnchor.MiddleCenter;
            ocH.childControlWidth = false;
            ocH.childControlHeight = false;

            _orbSockets = new OrbSocketView[3];
            _orbBeams = new Image[2];
            string[] romans = { "I", "II", "III" };
            for (int i = 0; i < 3; i++)
            {
                if (i > 0)
                    _orbBeams[i - 1] = CreateOrbBeamConnector(orbsCluster.transform, $"OrbBeam_{i}");
                _orbSockets[i] = CreateOrbSocket(orbsCluster.transform, i, romans[i]);
            }

            // Pílula de Etapa / Forma Selecionada (espaçosa e centralizada -> zero clipping!)
            CreateArcaneGlassPill(topRow.transform, "StagePill", 214f, 40f,
                new Color(0.05f, 0.08f, 0.16f, 0.88f), MenuUIHelpers.CyanBorder, 14f,
                out _stagePillBody, out _stagePillFrame, out _stagePillText, out _, addCenterGlow: false, out _);

            // Pílula de Modo (CLAVIS vs PORTA / +GATILHO / +HOST)
            CreateArcaneGlassPill(topRow.transform, "ModePill", 132f, 40f,
                new Color(0.05f, 0.08f, 0.15f, 0.88f), new Color(0.45f, 0.60f, 0.78f, 0.85f), 13f,
                out _modePillBody, out _modePillFrame, out _modePillText, out _, addCenterGlow: false, out _);

            // Pílula de MP & Cooldown
            CreateArcaneGlassPill(topRow.transform, "ManaCdPill", 148f, 40f,
                new Color(0.05f, 0.08f, 0.15f, 0.88f), MenuUIHelpers.GoldAccent, 14.5f,
                out _, out _manaPillFrame, out _manaCdText, out _manaPillRt, addCenterGlow: false, out _);
            _manaPillBasePos = _manaPillRt != null ? _manaPillRt.anchoredPosition : Vector2.zero;

            // 3. LINHA 3: 7 CARDS CHANFRADOS VIDRO ARCANO
            GameObject cardsRow = new GameObject("OptionCardsRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement), typeof(CanvasGroup));
            cardsRow.transform.SetParent(_overlayPanel.transform, false);
            cardsRow.GetComponent<LayoutElement>().preferredHeight = 104f;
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
                _optionCards[i] = CreateArcaneOptionCard(cardsRow.transform, i + 1);

            // 4. LINHA 4: RODAPÉ CONTEXTUAL LIMPO
            _footerHintText = MenuUIHelpers.CreateLabel(_overlayPanel.transform, "", 13.5f,
                new Color(0.84f, 0.91f, 0.98f, 0.88f), TextAlignmentOptions.Center, FontStyles.Bold, 22f);
            _footerHintText.raycastTarget = false;
        }

        private static void CreateArcaneGlassPill(
            Transform parent, string name, float width, float height,
            Color bgCol, Color frameCol, float fontSize,
            out Image bodyImg, out Image frameImg, out TMP_Text labelTxt, out RectTransform rootRt,
            bool addCenterGlow, out Image glowImg)
        {
            GameObject root = new GameObject(name, typeof(RectTransform), typeof(LayoutElement));
            root.transform.SetParent(parent, false);
            rootRt = root.GetComponent<RectTransform>();
            rootRt.sizeDelta = new Vector2(width, height);
            LayoutElement le = root.GetComponent<LayoutElement>();
            le.preferredWidth = width;
            le.preferredHeight = height;

            glowImg = null;
            if (addCenterGlow)
            {
                GameObject gGo = new GameObject("Glow", typeof(RectTransform), typeof(Image));
                gGo.transform.SetParent(root.transform, false);
                RectTransform grt = gGo.GetComponent<RectTransform>();
                grt.anchorMin = new Vector2(0.08f, -0.35f);
                grt.anchorMax = new Vector2(0.92f, 1.35f);
                grt.offsetMin = Vector2.zero;
                grt.offsetMax = Vector2.zero;
                glowImg = gGo.GetComponent<Image>();
                glowImg.sprite = ArcaneUiSpriteLibrary.SoftRadialGlowSprite;
                glowImg.color = new Color(frameCol.r, frameCol.g, frameCol.b, 0.22f);
                glowImg.raycastTarget = false;
            }

            GameObject bodyGo = new GameObject("Body", typeof(RectTransform), typeof(Image));
            bodyGo.transform.SetParent(root.transform, false);
            RectTransform brt = bodyGo.GetComponent<RectTransform>();
            brt.anchorMin = Vector2.zero;
            brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;
            bodyImg = bodyGo.GetComponent<Image>();
            bodyImg.sprite = ArcaneUiSpriteLibrary.PillBodySprite;
            bodyImg.type = Image.Type.Sliced;
            bodyImg.color = bgCol;
            bodyImg.raycastTarget = false;

            GameObject frameGo = new GameObject("Frame", typeof(RectTransform), typeof(Image));
            frameGo.transform.SetParent(root.transform, false);
            RectTransform frt = frameGo.GetComponent<RectTransform>();
            frt.anchorMin = Vector2.zero;
            frt.anchorMax = Vector2.one;
            frt.offsetMin = Vector2.zero;
            frt.offsetMax = Vector2.zero;
            frameImg = frameGo.GetComponent<Image>();
            frameImg.sprite = ArcaneUiSpriteLibrary.PillFrameSprite;
            frameImg.type = Image.Type.Sliced;
            frameImg.color = frameCol;
            frameImg.raycastTarget = false;

            labelTxt = MenuUIHelpers.CreateLabel(root.transform, "", fontSize, Color.white, TextAlignmentOptions.Center, FontStyles.Bold, height - 6f);
            RectTransform trt = labelTxt.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(14f, 3f);
            trt.offsetMax = new Vector2(-14f, -3f);
            labelTxt.enableAutoSizing = true;
            labelTxt.fontSizeMin = Mathf.Max(10f, fontSize - 4f);
            labelTxt.fontSizeMax = fontSize;
            labelTxt.raycastTarget = false;
        }

        private static OrbSocketView CreateOrbSocket(Transform parent, int index, string romanLabel)
        {
            GameObject root = new GameObject($"OrbSocket_{index + 1}", typeof(RectTransform), typeof(LayoutElement));
            root.transform.SetParent(parent, false);
            RectTransform rt = root.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(48f, 48f);
            LayoutElement le = root.GetComponent<LayoutElement>();
            le.preferredWidth = 48f;
            le.preferredHeight = 48f;

            // Halo radial suave atrás do orbe
            GameObject glowGo = new GameObject("Glow", typeof(RectTransform), typeof(Image));
            glowGo.transform.SetParent(root.transform, false);
            RectTransform grt = glowGo.GetComponent<RectTransform>();
            grt.anchorMin = new Vector2(0.5f, 0.5f);
            grt.anchorMax = new Vector2(0.5f, 0.5f);
            grt.sizeDelta = new Vector2(68f, 68f);
            Image glowImg = glowGo.GetComponent<Image>();
            glowImg.sprite = ArcaneUiSpriteLibrary.SoftRadialGlowSprite;
            glowImg.color = Color.clear;
            glowImg.raycastTarget = false;

            // Disco vidro escuro do engaste
            GameObject bgGo = new GameObject("SocketBg", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(root.transform, false);
            RectTransform brt = bgGo.GetComponent<RectTransform>();
            brt.anchorMin = Vector2.zero;
            brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;
            Image bgImg = bgGo.GetComponent<Image>();
            bgImg.sprite = ArcaneUiSpriteLibrary.OrbSocketSprite;
            bgImg.color = new Color(0.05f, 0.08f, 0.14f, 0.90f);
            bgImg.raycastTarget = false;

            // Anel luminoso + marcas cardeais
            GameObject ringGo = new GameObject("Ring", typeof(RectTransform), typeof(Image));
            ringGo.transform.SetParent(root.transform, false);
            RectTransform rrt = ringGo.GetComponent<RectTransform>();
            rrt.anchorMin = Vector2.zero;
            rrt.anchorMax = Vector2.one;
            rrt.offsetMin = Vector2.zero;
            rrt.offsetMax = Vector2.zero;
            Image ringImg = ringGo.GetComponent<Image>();
            ringImg.sprite = ArcaneUiSpriteLibrary.OrbRingSprite;
            ringImg.color = new Color(0.35f, 0.48f, 0.65f, 0.65f);
            ringImg.raycastTarget = false;

            // Ícone do elemento encaixado
            GameObject iconGo = new GameObject("ElementIcon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(root.transform, false);
            RectTransform irt = iconGo.GetComponent<RectTransform>();
            irt.anchorMin = new Vector2(0.5f, 0.5f);
            irt.anchorMax = new Vector2(0.5f, 0.5f);
            irt.sizeDelta = new Vector2(24f, 24f);
            Image iconImg = iconGo.GetComponent<Image>();
            iconImg.raycastTarget = false;
            iconImg.enabled = false;

            // Numeral romano sutil quando vazio (I / II / III)
            TMP_Text rom = MenuUIHelpers.CreateLabel(root.transform, romanLabel, 13f, new Color(0.55f, 0.68f, 0.85f, 0.52f),
                TextAlignmentOptions.Center, FontStyles.Bold, 24f);
            RectTransform romRt = rom.GetComponent<RectTransform>();
            romRt.anchorMin = Vector2.zero;
            romRt.anchorMax = Vector2.one;
            romRt.offsetMin = Vector2.zero;
            romRt.offsetMax = Vector2.zero;
            rom.raycastTarget = false;

            return new OrbSocketView
            {
                Rect = rt,
                GlowImage = glowImg,
                SocketBgImage = bgImg,
                RingImage = ringImg,
                IconImage = iconImg,
                RomanText = rom
            };
        }

        private static Image CreateOrbBeamConnector(Transform parent, string name)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(30f, 12f);
            LayoutElement le = go.GetComponent<LayoutElement>();
            le.preferredWidth = 30f;
            le.preferredHeight = 12f;

            Image img = go.GetComponent<Image>();
            img.sprite = ArcaneUiSpriteLibrary.BeamConnectorSprite;
            img.type = Image.Type.Sliced;
            img.color = new Color(0.32f, 0.44f, 0.60f, 0.30f);
            img.raycastTarget = false;
            return img;
        }

        private static OptionCardView CreateArcaneOptionCard(Transform parent, int keyIndex)
        {
            GameObject root = new GameObject($"ArcaneCard_{keyIndex}", typeof(RectTransform), typeof(CanvasGroup), typeof(LayoutElement));
            root.transform.SetParent(parent, false);
            RectTransform rt = root.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(114f, 100f);
            LayoutElement le = root.GetComponent<LayoutElement>();
            le.preferredWidth = 114f;
            le.preferredHeight = 100f;
            CanvasGroup cg = root.GetComponent<CanvasGroup>();

            // Corpo chanfrado em Vidro Arcano
            GameObject bodyGo = new GameObject("Body", typeof(RectTransform), typeof(Image));
            bodyGo.transform.SetParent(root.transform, false);
            RectTransform brt = bodyGo.GetComponent<RectTransform>();
            brt.anchorMin = Vector2.zero;
            brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;
            Image bodyImg = bodyGo.GetComponent<Image>();
            bodyImg.sprite = ArcaneUiSpriteLibrary.CardBodySprite;
            bodyImg.type = Image.Type.Sliced;
            bodyImg.color = new Color(0.05f, 0.08f, 0.14f, 0.88f);
            bodyImg.raycastTarget = false;

            // Halo radial suave atrás do ícone
            GameObject glowGo = new GameObject("IconGlow", typeof(RectTransform), typeof(Image));
            glowGo.transform.SetParent(root.transform, false);
            RectTransform grt = glowGo.GetComponent<RectTransform>();
            grt.anchorMin = new Vector2(0.5f, 0.64f);
            grt.anchorMax = new Vector2(0.5f, 0.64f);
            grt.sizeDelta = new Vector2(58f, 58f);
            Image glowImg = glowGo.GetComponent<Image>();
            glowImg.sprite = ArcaneUiSpriteLibrary.SoftRadialGlowSprite;
            glowImg.color = new Color(1f, 1f, 1f, 0.22f);
            glowImg.raycastTarget = false;

            // Moldura chanfrada luminosa
            GameObject frameGo = new GameObject("Frame", typeof(RectTransform), typeof(Image));
            frameGo.transform.SetParent(root.transform, false);
            RectTransform frt = frameGo.GetComponent<RectTransform>();
            frt.anchorMin = Vector2.zero;
            frt.anchorMax = Vector2.one;
            frt.offsetMin = Vector2.zero;
            frt.offsetMax = Vector2.zero;
            Image frameImg = frameGo.GetComponent<Image>();
            frameImg.sprite = ArcaneUiSpriteLibrary.CardFrameSprite;
            frameImg.type = Image.Type.Sliced;
            frameImg.color = MenuUIHelpers.GoldAccent;
            frameImg.raycastTarget = false;

            // Badge chanfrado no canto superior esquerdo para a tecla [1..7]
            GameObject keyBg = new GameObject("KeyBadge", typeof(RectTransform), typeof(Image));
            keyBg.transform.SetParent(root.transform, false);
            RectTransform kbrt = keyBg.GetComponent<RectTransform>();
            kbrt.anchorMin = new Vector2(0f, 1f);
            kbrt.anchorMax = new Vector2(0f, 1f);
            kbrt.pivot = new Vector2(0f, 1f);
            kbrt.anchoredPosition = new Vector2(6f, -6f);
            kbrt.sizeDelta = new Vector2(22f, 22f);
            Image keyBadgeImg = keyBg.GetComponent<Image>();
            keyBadgeImg.sprite = ArcaneUiSpriteLibrary.KeyBadgeSprite;
            keyBadgeImg.color = new Color(0.10f, 0.15f, 0.24f, 0.92f);
            keyBadgeImg.raycastTarget = false;

            TMP_Text keyTxt = MenuUIHelpers.CreateLabel(keyBg.transform, keyIndex.ToString(), 13f, Color.white,
                TextAlignmentOptions.Center, FontStyles.Bold, 20f);
            RectTransform krt = keyTxt.GetComponent<RectTransform>();
            krt.anchorMin = Vector2.zero;
            krt.anchorMax = Vector2.one;
            krt.offsetMin = Vector2.zero;
            krt.offsetMax = Vector2.zero;
            keyTxt.raycastTarget = false;

            // Ícone geométrico central (32x32)
            GameObject iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(root.transform, false);
            RectTransform icrt = iconGo.GetComponent<RectTransform>();
            icrt.anchorMin = new Vector2(0.5f, 0.65f);
            icrt.anchorMax = new Vector2(0.5f, 0.65f);
            icrt.sizeDelta = new Vector2(32f, 32f);
            Image iconImg = iconGo.GetComponent<Image>();
            iconImg.sprite = GrimoireIconGenerator.GetIcon(GrimoireIconId.Ignis);
            iconImg.color = Color.white;
            iconImg.raycastTarget = false;

            // Nome curto em negrito (com auto-size para nunca cortar)
            TMP_Text titleTxt = MenuUIHelpers.CreateLabel(root.transform, "IGNIS", 14.5f, Color.white,
                TextAlignmentOptions.Center, FontStyles.Bold, 20f);
            RectTransform trt = titleTxt.GetComponent<RectTransform>();
            trt.anchorMin = new Vector2(0f, 0.25f);
            trt.anchorMax = new Vector2(1f, 0.47f);
            trt.offsetMin = new Vector2(6f, 0f);
            trt.offsetMax = new Vector2(-6f, 0f);
            titleTxt.enableAutoSizing = true;
            titleTxt.fontSizeMin = 10.5f;
            titleTxt.fontSizeMax = 14.5f;
            titleTxt.raycastTarget = false;

            // Tag / Preview de Fusão abaixo (com auto-size para nomes latinos longos)
            TMP_Text tagTxt = MenuUIHelpers.CreateLabel(root.transform, "Queima", 11.5f, new Color(0.80f, 0.90f, 1f, 0.92f),
                TextAlignmentOptions.Center, FontStyles.Bold, 16f);
            RectTransform tgrt = tagTxt.GetComponent<RectTransform>();
            tgrt.anchorMin = new Vector2(0f, 0.05f);
            tgrt.anchorMax = new Vector2(1f, 0.25f);
            tgrt.offsetMin = new Vector2(5f, 0f);
            tgrt.offsetMax = new Vector2(-5f, 0f);
            tagTxt.enableAutoSizing = true;
            tagTxt.fontSizeMin = 8.5f;
            tagTxt.fontSizeMax = 11.5f;
            tagTxt.raycastTarget = false;

            return new OptionCardView
            {
                Root = root,
                Rect = rt,
                Group = cg,
                BodyImage = bodyImg,
                FrameImage = frameImg,
                IconGlowImage = glowImg,
                KeyBadgeImage = keyBadgeImg,
                IconImage = iconImg,
                KeyText = keyTxt,
                TitleText = titleTxt,
                TagText = tagTxt,
                BaseAccent = MenuUIHelpers.GoldAccent
            };
        }

        // ==================== ANIMAÇÕES FLUIDAS (CASCADE + POP + PULSE) ====================

        private void UpdateBarAnimations()
        {
            float dt = Time.unscaledDeltaTime;

            // Slide + Fade suave da barra inteira
            if (_barCanvasGroup != null && _barRootRt != null)
            {
                float target = _isOpen ? 1f : 0f;
                _openAnim = Mathf.MoveTowards(_openAnim, target, dt * 9.5f);
                float eased = _openAnim * (2f - _openAnim);
                _barCanvasGroup.alpha = eased;
                _barRootRt.anchoredPosition = new Vector2(0f, Mathf.Lerp(-28f, 0f, eased));
                if (!_isOpen && _openAnim <= 0.01f && _overlayPanel != null && _overlayPanel.activeSelf)
                    _overlayPanel.SetActive(false);
            }

            if (_stageCascadeTimer > 0f)
                _stageCascadeTimer = Mathf.Max(0f, _stageCascadeTimer - dt);

            // Cards: entrada em cascata suave + pulse de clique + pulso proibido de DOOM
            if (_optionCards != null && _isOpen)
            {
                float cascadeAge = 0.28f - _stageCascadeTimer;
                float tNow = Time.unscaledTime;
                for (int i = 0; i < _optionCards.Length; i++)
                {
                    OptionCardView c = _optionCards[i];
                    if (c == null || !c.Root.activeSelf) continue;

                    float entryT = Mathf.Clamp01((cascadeAge - i * 0.018f) / 0.11f);
                    float entryEase = entryT * (2f - entryT);
                    if (c.Group != null) c.Group.alpha = entryEase;

                    float scale = Mathf.Lerp(0.88f, 1.0f, entryEase);
                    Color frameCol = c.BaseAccent;

                    if (c.HighlightPulse)
                    {
                        float p = 0.5f + 0.5f * Mathf.Sin(tNow * 8.5f);
                        scale *= 1f + p * 0.045f;
                        frameCol = Color.Lerp(c.BaseAccent, Color.white, p * 0.45f);
                    }

                    // Feedback visual enquanto segura LMB para canalizar FLUX (card 2 cresce e brilha!)
                    if (_isTrackingLmbHold && _stage == CraftStage.Shape && i == 1)
                    {
                        float chargeT = Mathf.Clamp01(_lmbHoldElapsed / LmbHoldToFluxSeconds);
                        scale *= 1f + chargeT * 0.14f;
                        frameCol = Color.Lerp(c.BaseAccent, Color.white, chargeT * 0.90f);
                    }

                    if (c.PulseTimer > 0f)
                    {
                        c.PulseTimer = Mathf.Max(0f, c.PulseTimer - dt);
                        float norm = c.PulseTimer / 0.12f;
                        scale *= 1f + Mathf.Sin(norm * Mathf.PI) * 0.16f;
                        frameCol = Color.Lerp(frameCol, Color.white, norm * 0.90f);
                    }

                    c.Rect.localScale = Vector3.one * scale;
                    c.FrameImage.color = frameCol;
                }
            }

            // Pop dos 3 engastes de orbes ao encaixar elementos
            if (_orbSockets != null && _isOpen)
            {
                float tNow = Time.unscaledTime;
                for (int i = 0; i < _orbSockets.Length; i++)
                {
                    OrbSocketView s = _orbSockets[i];
                    if (s == null) continue;
                    float sc = 1f;
                    if (s.PopTimer > 0f)
                    {
                        s.PopTimer = Mathf.Max(0f, s.PopTimer - dt);
                        float norm = s.PopTimer / 0.18f;
                        sc = 1f + Mathf.Sin(norm * Mathf.PI) * 0.24f;
                    }
                    else if (s.IconImage.enabled)
                    {
                        // Respiração rúnica muito suave nos orbes preenchidos
                        sc = 1f + Mathf.Sin(tNow * 3.8f + i * 1.1f) * 0.03f;
                    }
                    s.Rect.localScale = Vector3.one * sc;
                }
            }

            // Tremor na pílula de MP quando tentar conjurar sem mana
            if (_manaShakeTimer > 0f && _manaPillRt != null)
            {
                _manaShakeTimer = Mathf.Max(0f, _manaShakeTimer - dt);
                float offsetX = _manaShakeTimer > 0f ? Mathf.Sin(Time.unscaledTime * 78f) * 7f : 0f;
                _manaPillRt.anchoredPosition = _manaPillBasePos + new Vector2(offsetX, 0f);
            }

            if (_isOpen && !_isDictionaryTab)
                UpdateManaAndCooldownDisplay();
        }

        private void TriggerCardClickJuice(int cardIndex, int orbSocketToPop)
        {
            if (_optionCards != null && cardIndex >= 0 && cardIndex < _optionCards.Length && _optionCards[cardIndex] != null)
                _optionCards[cardIndex].PulseTimer = 0.12f;

            if (_orbSockets != null && orbSocketToPop >= 0 && orbSocketToPop < _orbSockets.Length && _orbSockets[orbSocketToPop] != null)
                _orbSockets[orbSocketToPop].PopTimer = 0.18f;

            if (orbSocketToPop < 0)
                PlayRunicClick();
        }

        private void PlayOrbSlotChime(int orbIdx)
        {
            EnsureAudioSource();
            AudioClip clip = GetOrbSlotClip();
            if (clip == null) return;
            // Acorde ascendente satisfatório ao empilhar Orbe 1 -> Orbe 2 -> Orbe 3!
            float pitch = orbIdx == 0 ? 0.94f : (orbIdx == 1 ? 1.12f : 1.33f);
            _uiAudioSource.pitch = pitch;
            _uiAudioSource.PlayOneShot(clip, 0.78f);
        }

        private void PlayRunicClick(float pitchOverride = -1f)
        {
            EnsureAudioSource();
            AudioClip clip = GetRunicClickClip();
            if (clip == null) return;
            _uiAudioSource.pitch = pitchOverride > 0f ? pitchOverride : UnityEngine.Random.Range(0.96f, 1.07f);
            _uiAudioSource.PlayOneShot(clip, 0.70f);
        }

        private void EnsureAudioSource()
        {
            if (_uiAudioSource != null) return;
            _uiAudioSource = gameObject.AddComponent<AudioSource>();
            _uiAudioSource.spatialBlend = 0f;
            _uiAudioSource.playOnAwake = false;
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

        private static AudioClip GetOrbSlotClip()
        {
            if (_orbSlotClip != null) return _orbSlotClip;
            const int sr = 44100;
            const float dur = 0.11f;
            int len = Mathf.RoundToInt(sr * dur);
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Exp(-t * 32f) * Mathf.Clamp01(t * 240f);
                float tone = Mathf.Sin(2f * Mathf.PI * 660f * t) * 0.45f
                           + Mathf.Sin(2f * Mathf.PI * 990f * t) * 0.32f
                           + Mathf.Sin(2f * Mathf.PI * 1320f * t) * 0.20f;
                data[i] = Mathf.Clamp(tone * env, -1f, 1f);
            }
            _orbSlotClip = AudioClip.Create("GrimoireOrbChime", len, 1, sr, false);
            _orbSlotClip.SetData(data, 0);
            return _orbSlotClip;
        }

        // ==================== ATUALIZAÇÃO DO ESTADO VISUAL ====================

        public static Color GetElementHudColor(MagicElement elem)
        {
            switch (elem)
            {
                case MagicElement.Aqua:   return new Color(0.00f, 0.831f, 1.00f, 1f);
                case MagicElement.Ignis:  return new Color(1.00f, 0.353f, 0.122f, 1f);
                case MagicElement.Terra:  return new Color(0.820f, 0.576f, 0.240f, 1f);
                case MagicElement.Ventus: return new Color(0.540f, 1.00f, 0.900f, 1f);
                case MagicElement.Lux:    return new Color(1.00f, 0.860f, 0.120f, 1f);
                case MagicElement.Umbra:  return new Color(0.650f, 0.250f, 0.980f, 1f);
                case MagicElement.Gravis: return new Color(0.420f, 0.340f, 1.00f, 1f);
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
            if (_activeOrbCount == 0 && _currentGroupStartIdx == 0)
            {
                _manaCdText.text = "<color=#7C98B8>-- MP  |  --s</color>";
                if (_manaPillFrame != null) _manaPillFrame.color = new Color(0.42f, 0.54f, 0.68f, 0.72f);
                if (_cardsCanvasGroup != null) _cardsCanvasGroup.alpha = 1.0f;
                return;
            }

            ResolvedElementProfile prof = ElementalFusionResolver.Resolve(_draft);
            float cd = NetworkSpellCaster.ComputeCastCooldown(_draft);
            int mpCost = Mathf.CeilToInt(prof.ManaCost);
            bool enoughMana = GetLocalPlayerCurrentMana() >= prof.ManaCost;

            string mpHex = enoughMana ? "#48E5FF" : "#FF3B3B";
            _manaCdText.text = $"<color={mpHex}>{mpCost} MP</color>  <color=#9EB4CC>| {cd:0.0}s</color>";
            if (_manaPillFrame != null)
                _manaPillFrame.color = enoughMana ? MenuUIHelpers.GoldAccent : new Color(1f, 0.25f, 0.25f, 1f);
            if (_cardsCanvasGroup != null)
                _cardsCanvasGroup.alpha = enoughMana ? 1.0f : 0.72f;
        }

        private void RefreshOverlayText()
        {
            if (_optionCards == null || _orbSockets == null) return;

            if (_isDictionaryTab)
            {
                RefreshDictionaryView();
                return;
            }

            bool hasAnyOrb = _activeOrbCount > 0 || _currentGroupStartIdx > 0;
            ResolvedElementProfile prof = hasAnyOrb ? ElementalFusionResolver.Resolve(_draft) : null;
            MagicCircleData head = GetActiveGroupHead();
            bool isDoomDraft = IsCurrentDraftDoom() || (prof != null && prof.Cataclysm == TripleCataclysm.Doom);

            Color accent = isDoomDraft
                ? new Color(0.95f, 0.10f, 0.20f)
                : (hasAnyOrb ? GetElementHudColor(head.element) : MenuUIHelpers.GoldAccent);

            // 1. Atualiza os 3 Orbes Rúnicos Conectados
            int filledTotal = _currentGroupStartIdx + _activeOrbCount;
            for (int i = 0; i < 3; i++)
            {
                OrbSocketView s = _orbSockets[i];
                bool filled = i < filledTotal && i < _draft.circles.Count;
                bool isNextSlot = (_stage == CraftStage.Elements && i == filledTotal);

                if (filled)
                {
                    MagicElement el = _draft.circles[i].element;
                    Color elCol = isDoomDraft ? new Color(0.95f, 0.10f, 0.20f) : GetElementHudColor(el);
                    s.IconImage.enabled = true;
                    s.IconImage.sprite = GrimoireIconGenerator.GetIcon(GrimoireIconGenerator.FromElement(el));
                    s.IconImage.color = Color.Lerp(elCol, Color.white, 0.22f);
                    s.RomanText.enabled = false;
                    s.RingImage.color = elCol;
                    s.SocketBgImage.color = new Color(0.05f + elCol.r * 0.22f, 0.06f + elCol.g * 0.22f, 0.10f + elCol.b * 0.22f, 0.94f);
                    s.GlowImage.color = new Color(elCol.r, elCol.g, elCol.b, 0.42f);
                }
                else
                {
                    s.IconImage.enabled = false;
                    s.RomanText.enabled = true;
                    s.RingImage.color = isNextSlot ? MenuUIHelpers.GoldAccent : new Color(0.32f, 0.42f, 0.56f, 0.52f);
                    s.SocketBgImage.color = new Color(0.04f, 0.06f, 0.12f, isNextSlot ? 0.90f : 0.72f);
                    s.GlowImage.color = isNextSlot ? new Color(MenuUIHelpers.GoldAccent.r, MenuUIHelpers.GoldAccent.g, MenuUIHelpers.GoldAccent.b, 0.16f) : Color.clear;
                }
            }

            // Atualiza os 2 feixes luminosos conectando Orbe 1 -> 2 -> 3
            for (int b = 0; b < 2; b++)
            {
                bool activeLink = (b + 1) < filledTotal;
                CircleCombineMode linkMode = _draft.GetLinkMode(b);
                Color linkCol;
                if (!activeLink)
                {
                    linkCol = new Color(0.30f, 0.40f, 0.54f, 0.22f);
                }
                else if (isDoomDraft)
                {
                    linkCol = new Color(1.0f, 0.12f, 0.22f, 0.96f);
                }
                else if (linkMode == CircleCombineMode.OnHitTrigger)
                {
                    linkCol = new Color(1.0f, 0.58f, 0.16f, 0.95f);
                }
                else
                {
                    Color cA = GetElementHudColor(_draft.circles[b].element);
                    Color cB = GetElementHudColor(_draft.circles[b + 1].element);
                    linkCol = Color.Lerp(cA, cB, 0.5f);
                    linkCol.a = 0.92f;
                }
                _orbBeams[b].color = linkCol;
            }

            // 2. Banner Vivo da Magia Resultante (apenas glifos 100% suportados pela fonte LiberationSans!)
            if (!hasAnyOrb)
            {
                _bannerText.text = "<color=#FFD766>»</color>  ESCOLHA 1 A 3 ELEMENTOS PARA FUNDIR  <color=#FFD766>«</color>";
                _bannerFrameImg.color = new Color(0.75f, 0.64f, 0.36f, 0.85f);
                _bannerBodyImg.color = new Color(0.05f, 0.08f, 0.15f, 0.84f);
                if (_bannerGlowImg != null) _bannerGlowImg.color = new Color(1f, 0.84f, 0.35f, 0.14f);
            }
            else if (isDoomDraft)
            {
                _bannerText.text = "<color=#FF2840>»  <b>D O O M</b>  ·  MAGIA PROIBIDA DO ABISMO  (100 MP)  «</color>";
                _bannerFrameImg.color = new Color(1f, 0.14f, 0.24f, 1f);
                _bannerBodyImg.color = new Color(0.18f, 0.02f, 0.05f, 0.94f);
                if (_bannerGlowImg != null) _bannerGlowImg.color = new Color(1f, 0.08f, 0.18f, 0.42f);
            }
            else
            {
                string sig = GetFusionSignatureMicroTag(prof);
                if (!string.IsNullOrEmpty(sig))
                {
                    string hex = ColorUtility.ToHtmlStringRGB(Color.Lerp(accent, Color.white, 0.25f));
                    _bannerText.text = $"<color=#{hex}>»  <b>{sig}</b>  «</color>";
                }
                else
                {
                    string elName = head.element.ToString().ToUpperInvariant();
                    string hex = ColorUtility.ToHtmlStringRGB(Color.Lerp(accent, Color.white, 0.25f));
                    _bannerText.text = $"<color=#{hex}>»  <b>{elName}</b>  ·  1º CÍRCULO  «</color>  <color=#9EB4CC>(+1-7 Fundir)</color>";
                }
                _bannerFrameImg.color = accent;
                _bannerBodyImg.color = new Color(0.04f + accent.r * 0.10f, 0.06f + accent.g * 0.10f, 0.11f + accent.b * 0.10f, 0.90f);
                if (_bannerGlowImg != null) _bannerGlowImg.color = new Color(accent.r, accent.g, accent.b, 0.26f);
            }

            // 3. Pílula de Etapa / Forma Selecionada
            switch (_stage)
            {
                case CraftStage.Elements:
                    _stagePillText.text = _activeOrbCount == 0
                        ? "<color=#8CC4FF>ETAPA 1/3</color> · <b>ORBES</b>"
                        : $"<color=#FFD766>ORBES ({_activeOrbCount}/3)</color> · <b>FUNDIR</b>";
                    _stagePillFrame.color = MenuUIHelpers.CyanBorder;
                    break;
                case CraftStage.Shape:
                    _stagePillText.text = "<color=#FFD766>ETAPA 2/3</color> · <b>FORMA</b>";
                    _stagePillFrame.color = accent;
                    break;
                case CraftStage.Modus:
                    string formLbl = _isFluxFormSelected ? "FLUX" : head.shape.ToString().ToUpperInvariant();
                    _stagePillText.text = $"<color=#5CE6FF>{formLbl}</color> · <b>MODUS</b>";
                    _stagePillFrame.color = accent;
                    break;
                case CraftStage.DoomConfirm:
                    _stagePillText.text = "<color=#FF3048><b>SELAMENTO PROIBIDO</b></color>";
                    _stagePillFrame.color = new Color(1f, 0.16f, 0.24f, 1f);
                    break;
            }

            // 4. Pílula de Modo (Clavis / Porta / +Gatilho)
            if (_pendingChainMode == CircleCombineMode.OnHitTrigger)
            {
                _modePillText.text = "<color=#FF9A3C><b>[T] +GATILHO</b></color>";
                _modePillFrame.color = new Color(1f, 0.56f, 0.18f, 1f);
                _modePillBody.color = new Color(0.18f, 0.10f, 0.04f, 0.92f);
            }
            else if (_trapModePorta)
            {
                _modePillText.text = "<color=#FFD740><b>[R] PORTA</b></color>";
                _modePillFrame.color = new Color(1f, 0.84f, 0.24f, 1f);
                _modePillBody.color = new Color(0.18f, 0.14f, 0.04f, 0.92f);
            }
            else
            {
                _modePillText.text = "<color=#8CC8E8>[R] CLAVIS</color>";
                _modePillFrame.color = new Color(0.36f, 0.52f, 0.70f, 0.78f);
                _modePillBody.color = new Color(0.05f, 0.08f, 0.15f, 0.86f);
            }

            UpdateManaAndCooldownDisplay();

            // 5. Cards da Etapa Atual
            List<CardDescriptor> cards = BuildCardsForCurrentStage(head, accent);
            ApplyCardsToBar(cards);

            // 6. Rodapé Contextual Limpo (Estilo Magicka direto no Mouse + Controle total 1-7)
            switch (_stage)
            {
                case CraftStage.Elements:
                    _footerHintText.text = _activeOrbCount == 0
                        ? "<color=#FFD766>[1-7]</color> Escolher Elemento   ·   <color=#5CE6FF>[Tab]</color> Dicionário   ·   <color=#B4C6DA>[G / Esc]</color> Fechar"
                        : "<color=#FFD766>[1-7]</color> Fundir   ·   <color=#42F59B>[LMB]</color> Trias   ·   <color=#5CE6FF>[Segurar LMB]</color> Flux   ·   <color=#FFD740>[MMB]</color> Penta   ·   <color=#E0C8FF>[F]</color> Mais Formas";
                    break;
                case CraftStage.Shape:
                    _footerHintText.text = "<color=#FFD766>[1-5]</color> Escolher Forma   ·   <color=#42F59B>[LMB]</color> Trias   ·   <color=#5CE6FF>[Segurar LMB]</color> Flux   ·   <color=#FFD740>[MMB]</color> Penta   ·   <color=#B4C6DA>[Backspace]</color> Voltar";
                    break;
                case CraftStage.Modus:
                    string chainHint = _draft.circles.Count < SpellBlueprint.MaxCircles ? "   ·   <color=#FF9A3C>[T]</color> Encadear" : "";
                    _footerHintText.text = $"<color=#42F59B>[1-{cards.Count}]</color> Disparar Magia   ·   <color=#42F59B>[LMB]</color> Padrão   ·   <color=#FFD740>[R]</color> Armadilha{chainHint}   ·   <color=#B4C6DA>[Backspace]</color> Voltar";
                    break;
                case CraftStage.DoomConfirm:
                    _footerHintText.text = "<color=#FF2840><b>[LMB / MMB / F / 1] LIBERAR D O O M</b></color>   ·   <color=#B4C6DA>[Backspace]</color> Cancelar Selo";
                    break;
            }
        }

        private void RefreshDictionaryView()
        {
            IReadOnlyList<SpellDictionaryEntry> entries = SpellDictionary.Shared.GetAllEntries();
            Color col = _dictionaryDeleteMode ? new Color(1f, 0.25f, 0.25f) : MenuUIHelpers.CyanBorder;

            _bannerText.text = _dictionaryDeleteMode
                ? "<color=#FF4545>[X]  MODO APAGAR MAGIA SALVA  —  ESCOLHA O SLOT [1-7]</color>"
                : $"<color=#5CE6FF>»  DICIONÁRIO DO GRIMÓRIO  ({entries.Count} SALVAS)  «</color>";
            _bannerFrameImg.color = col;
            _bannerBodyImg.color = new Color(0.05f, 0.08f, 0.16f, 0.90f);
            if (_bannerGlowImg != null) _bannerGlowImg.color = new Color(col.r, col.g, col.b, 0.22f);

            _stagePillText.text = $"<color=#5CE6FF>DICIONÁRIO</color> · <b>{entries.Count}</b>";
            _stagePillFrame.color = col;
            _modePillText.text = _dictionaryDeleteMode ? "<color=#FF4545><b>[X] APAGAR</b></color>" : "<color=#FFD766>[X] GERIR</color>";
            _modePillFrame.color = _dictionaryDeleteMode ? new Color(1f, 0.25f, 0.25f) : MenuUIHelpers.GoldAccent;

            for (int i = 0; i < 3; i++)
            {
                _orbSockets[i].IconImage.enabled = false;
                _orbSockets[i].RomanText.enabled = true;
                _orbSockets[i].RingImage.color = new Color(0.32f, 0.44f, 0.58f, 0.40f);
                _orbSockets[i].GlowImage.color = Color.clear;
            }
            for (int b = 0; b < 2; b++) _orbBeams[b].color = new Color(0.30f, 0.40f, 0.54f, 0.20f);

            List<CardDescriptor> cards = new List<CardDescriptor>();
            int limit = Mathf.Min(7, entries.Count);
            for (int i = 0; i < limit; i++)
            {
                SpellDictionaryEntry e = entries[i];
                ResolvedElementProfile ep = ElementalFusionResolver.Resolve(e.blueprint);
                Color cCol = _dictionaryDeleteMode ? new Color(1f, 0.25f, 0.25f) : GetElementHudColor(e.blueprint.PrimaryCircle.element);
                cards.Add(new CardDescriptor
                {
                    KeyNum = i + 1,
                    Title = e.customName.ToUpperInvariant(),
                    Tag = ep != null ? ep.DialectWord : "Magia",
                    AccentColor = cCol,
                    TagColor = Color.Lerp(cCol, Color.white, 0.45f),
                    IconId = GrimoireIconGenerator.FromElement(e.blueprint.PrimaryCircle.element)
                });
            }
            ApplyCardsToBar(cards);

            _footerHintText.text = _dictionaryDeleteMode
                ? "<color=#FF4545>[1-7]</color> Remover   ·   <color=#FFD766>[X]</color> Cancelar   ·   <color=#5CE6FF>[Tab]</color> Voltar"
                : "<color=#42F59B>[1-7]</color> Conjurar Salva   ·   <color=#FF7070>[X]</color> Apagar   ·   <color=#5CE6FF>[Tab]</color> Voltar aos Orbes";
        }

        private List<CardDescriptor> BuildCardsForCurrentStage(MagicCircleData head, Color accentColor)
        {
            List<CardDescriptor> list = new List<CardDescriptor>(7);

            switch (_stage)
            {
                case CraftStage.Elements:
                {
                    (MagicElement elem, string title, string baseTag)[] elems =
                    {
                        (MagicElement.Aqua,   "AQUA",   "Empurra"),
                        (MagicElement.Ignis,  "IGNIS",  "Queima"),
                        (MagicElement.Terra,  "TERRA",  "Sólido"),
                        (MagicElement.Ventus, "VENTUS", "Veloz"),
                        (MagicElement.Lux,    "LUX",    "Corta"),
                        (MagicElement.Umbra,  "UMBRA",  "Drena"),
                        (MagicElement.Gravis, "GRAVIS", "Puxa")
                    };

                    MagicElement e0 = _activeOrbCount >= 1 ? _draft.circles[_currentGroupStartIdx].element : MagicElement.None;
                    MagicElement e1 = _activeOrbCount >= 2 ? _draft.circles[_currentGroupStartIdx + 1].element : MagicElement.None;
                    bool isDoom666Ready = _currentGroupStartIdx == 0 && _activeOrbCount == 2 && e0 == MagicElement.Umbra && e1 == MagicElement.Umbra;
                    bool canTripleDistinct = _activeOrbCount == 2 && e0 != MagicElement.None && e1 != MagicElement.None && e0 != e1;

                    for (int i = 0; i < elems.Length; i++)
                    {
                        MagicElement cand = elems[i].elem;
                        string title = elems[i].title;
                        string tag = elems[i].baseTag;
                        Color cardCol = GetElementHudColor(cand);
                        Color tagCol = new Color(0.80f, 0.90f, 1.0f, 0.90f);
                        bool pulse = false;

                        if (isDoom666Ready && cand == MagicElement.Umbra)
                        {
                            title = "D O O M";
                            tag = "PROIBIDA!";
                            cardCol = new Color(0.96f, 0.10f, 0.20f);
                            tagCol = new Color(1.0f, 0.45f, 0.50f);
                            pulse = true;
                        }
                        else if (canTripleDistinct)
                        {
                            if (cand == e0 || cand == e1)
                            {
                                tag = "+Escala 3º";
                                tagCol = MenuUIHelpers.GoldAccent;
                            }
                            else
                            {
                                TripleCataclysm cat = ElementalFusionResolver.ResolveTripleCataclysm(e0, e1, cand);
                                if (cat != TripleCataclysm.None)
                                {
                                    // Mostra o nome de Penta/Trias mais evocativo da fusão tripla!
                                    string previewName = PentaTripleRegistry.TryGetSpec(cat, out PentaSpec pSpec) && !string.IsNullOrEmpty(pSpec.PentaName)
                                        ? pSpec.PentaName
                                        : cat.ToString();
                                    tag = $"→ {previewName}";
                                    tagCol = MenuUIHelpers.GoldAccent;
                                }
                            }
                        }
                        else if (_activeOrbCount == 1 && e0 != MagicElement.None)
                        {
                            if (cand == e0)
                            {
                                tag = "+Massa 2º";
                                tagCol = new Color(0.55f, 0.92f, 1f);
                            }
                            else
                            {
                                ElementalFusion f = ElementalFusionResolver.ResolveFusion(e0, cand);
                                if (f != ElementalFusion.None)
                                {
                                    tag = $"→ {ElementalFusionResolver.GetFusionProfile(f).DialectWord}";
                                    tagCol = MenuUIHelpers.GoldAccent;
                                }
                            }
                        }

                        list.Add(new CardDescriptor
                        {
                            KeyNum = i + 1,
                            Title = title,
                            Tag = tag,
                            AccentColor = cardCol,
                            TagColor = tagCol,
                            IconId = GrimoireIconGenerator.FromElement(cand),
                            HighlightPulse = pulse
                        });
                    }
                    break;
                }

                case CraftStage.Shape:
                {
                    // Se o jogador montou uma fusão tripla, mostra nos cards Trias/Flux/Penta o NOME REAL da magia em cada forma!
                    TripleCataclysm cat = ResolveActiveGroupTripleCataclysm();
                    // Mostra tags de atalho de mouse nos 3 primeiros cards caso não seja fusão tripla, ou o nome da fusão!
                    string triasTag = cat != TripleCataclysm.None ? $"{cat} · LMB" : "LMB (Clique)";
                    string fluxTag = cat != TripleCataclysm.None && FluxTripleRegistry.TryGetSpec(cat, out FluxTripleSpec fSpec)
                        ? $"{fSpec.FluxName} · Seg."
                        : "LMB (Segurar)";
                    string pentaTag = cat != TripleCataclysm.None && PentaTripleRegistry.TryGetSpec(cat, out PentaSpec pSpec)
                        ? $"{pSpec.PentaName} · MMB"
                        : "MMB (Meio)";

                    Color specialTagCol = cat != TripleCataclysm.None ? MenuUIHelpers.GoldAccent : new Color(0.80f, 0.90f, 1f, 0.92f);

                    (string title, string tag, GrimoireIconId icon, Color tCol)[] forms =
                    {
                        ("TRIAS",  triasTag,  GrimoireIconId.Trias,  specialTagCol),
                        ("FLUX",   fluxTag,   GrimoireIconId.Flux,   specialTagCol),
                        ("PENTA",  pentaTag,  GrimoireIconId.Penta,  specialTagCol),
                        ("QUADRA", "Prisão/Def", GrimoireIconId.Quadra, new Color(0.80f, 0.90f, 1f, 0.90f)),
                        ("CUSTOS", "Torre",   GrimoireIconId.Custos, new Color(0.80f, 0.90f, 1f, 0.90f))
                    };

                    for (int i = 0; i < forms.Length; i++)
                    {
                        list.Add(new CardDescriptor
                        {
                            KeyNum = i + 1,
                            Title = forms[i].title,
                            Tag = forms[i].tag,
                            AccentColor = accentColor,
                            TagColor = forms[i].tCol,
                            IconId = forms[i].icon
                        });
                    }
                    break;
                }

                case CraftStage.Modus:
                {
                    BuildModusCards(head, accentColor, list);
                    break;
                }

                case CraftStage.DoomConfirm:
                {
                    list.Add(new CardDescriptor
                    {
                        KeyNum = 1,
                        Title = "D O O M",
                        Tag = "LIBERAR!",
                        AccentColor = new Color(0.98f, 0.12f, 0.22f),
                        TagColor = new Color(1f, 0.65f, 0.65f),
                        IconId = GrimoireIconGenerator.FromElement(MagicElement.Umbra),
                        HighlightPulse = true
                    });
                    break;
                }
            }

            return list;
        }

        private TripleCataclysm ResolveActiveGroupTripleCataclysm()
        {
            if (_activeOrbCount < 3 || _currentGroupStartIdx + 2 >= _draft.circles.Count) return TripleCataclysm.None;
            MagicElement a = _draft.circles[_currentGroupStartIdx].element;
            MagicElement b = _draft.circles[_currentGroupStartIdx + 1].element;
            MagicElement c = _draft.circles[_currentGroupStartIdx + 2].element;
            if (a == b || b == c || a == c) return TripleCataclysm.None;
            return ElementalFusionResolver.ResolveTripleCataclysm(a, b, c);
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
                    ("CIRCUM", "Pinça",   GrimoireIconId.Circum),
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
                            ("VOR",    "Rápido",    GrimoireIconId.Trias),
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
                            ("CARCER", "Prisão 10s", GrimoireIconId.Quadra),
                            ("CATENA", "Correntes",  GrimoireIconId.Circum),
                            ("VALLUM", "Muralha",    GrimoireIconId.Orbis)
                        };
                        break;
                    case InvocationShape.Penta:
                        items = new[]
                        {
                            ("SURGO",  "Domínio",  GrimoireIconId.Quadra),
                            ("CADO",   "Do Céu",   GrimoireIconId.Clavis),
                            ("PULSUS", "Chuva",    GrimoireIconId.Spargo),
                            ("SEQUOR", "Persegue", GrimoireIconId.Locus)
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

            Color fireHintCol = _trapModePorta ? new Color(1f, 0.85f, 0.30f) : new Color(0.55f, 0.98f, 0.78f);
            for (int i = 0; i < items.Length; i++)
            {
                list.Add(new CardDescriptor
                {
                    KeyNum = i + 1,
                    Title = items[i].title,
                    Tag = items[i].tag,
                    AccentColor = elemColor,
                    TagColor = i == 0 ? fireHintCol : new Color(0.80f, 0.90f, 1f, 0.90f),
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
                    view.BaseAccent = d.AccentColor;
                    view.HighlightPulse = d.HighlightPulse;
                    if (view.PulseTimer <= 0f) view.FrameImage.color = d.AccentColor;

                    view.BodyImage.color = new Color(
                        0.04f + d.AccentColor.r * 0.14f,
                        0.05f + d.AccentColor.g * 0.14f,
                        0.10f + d.AccentColor.b * 0.14f,
                        0.90f);
                    view.IconGlowImage.color = new Color(d.AccentColor.r, d.AccentColor.g, d.AccentColor.b, d.HighlightPulse ? 0.48f : 0.28f);
                    view.KeyBadgeImage.color = new Color(
                        0.06f + d.AccentColor.r * 0.25f,
                        0.08f + d.AccentColor.g * 0.25f,
                        0.14f + d.AccentColor.b * 0.25f,
                        0.95f);

                    view.IconImage.sprite = GrimoireIconGenerator.GetIcon(d.IconId);
                    view.IconImage.color = Color.Lerp(d.AccentColor, Color.white, 0.20f);
                    view.KeyText.text = d.KeyNum.ToString();
                    view.KeyText.color = Color.white;
                    view.TitleText.text = d.Title;
                    view.TagText.text = d.Tag;
                    view.TagText.color = d.TagColor;
                }
                else
                {
                    view.Root.SetActive(false);
                }
            }
        }

        private static string GetFusionSignatureMicroTag(ResolvedElementProfile prof)
        {
            if (prof == null) return string.Empty;

            if (prof.IsCataclysm)
            {
                string catName = !string.IsNullOrEmpty(prof.DialectWord)
                    ? prof.DialectWord.ToUpperInvariant()
                    : prof.Cataclysm.ToString().ToUpperInvariant();
                string sub = prof.DisplayName;
                if (!string.IsNullOrEmpty(sub))
                {
                    int open = sub.IndexOf('(');
                    int close = sub.LastIndexOf(')');
                    if (open >= 0 && close > open)
                        sub = sub.Substring(open + 1, close - open - 1).Trim();
                }
                string prefix = prof.IsFluxTriple ? "FLUX 3º · " : (prof.IsPentaTriple ? "PENTA 3º · " : "3º CÍRCULO · ");
                return $"{prefix}{catName} · {sub}";
            }

            if (!prof.IsFusion) return string.Empty;

            string baseTag;
            switch (prof.Fusion)
            {
                case ElementalFusion.Glacies: baseTag = "GLACIES · Congela e Desliza"; break;
                case ElementalFusion.Nebula:  baseTag = "NEBULA · Nuvem de Vapor"; break;
                case ElementalFusion.Lutum:   baseTag = "LUTUM · Lama + Derruba Voo"; break;
                case ElementalFusion.Prisma:  baseTag = "PRISMA · Refrata 3 Raios"; break;
                case ElementalFusion.Venenum: baseTag = "VENENUM · Corrói + Quebra Escudos"; break;
                case ElementalFusion.Abyssus: baseTag = "ABYSSUS · Derruba Voo + Puxa"; break;
                case ElementalFusion.Vulcan:  baseTag = "VULCAN · Magma + Poça de Lava"; break;
                case ElementalFusion.Inferna: baseTag = "INFERNA · Explosão Ígnea"; break;
                case ElementalFusion.Solis:   baseTag = "SOLIS · Perfura + Pós-Explosão"; break;
                case ElementalFusion.Cineris: baseTag = "CINERIS · Queima HP e Mana"; break;
                case ElementalFusion.Stella:  baseTag = "STELLA · Pré-Puxão + Cratera"; break;
                case ElementalFusion.Arena:   baseTag = "ARENA · Interrompe + Cega"; break;
                case ElementalFusion.Crysta:  baseTag = "CRYSTA · Cristal Refletor"; break;
                case ElementalFusion.Obside:  baseTag = "OBSIDE · Quebra Escudos + Estilhaços"; break;
                case ElementalFusion.Seismos: baseTag = "SEISMOS · Stun + Derruba Voo"; break;
                case ElementalFusion.Fulgur:  baseTag = "FULGUR · Raio Instantâneo"; break;
                case ElementalFusion.Vacuus:  baseTag = "VACUUS · Silencia 1.5s + Puxa"; break;
                case ElementalFusion.Vortex:  baseTag = "VORTEX · Tornado Espiral"; break;
                case ElementalFusion.Eclipsa: baseTag = "ECLIPSA · Anula Magias"; break;
                case ElementalFusion.Quasar:  baseTag = "QUASAR · Pulsos Rítmicos + Cega"; break;
                case ElementalFusion.Nihil:   baseTag = "NIHIL · Buraco Negro Implosivo"; break;
                default: baseTag = prof.DialectWord.ToUpperInvariant(); break;
            }

            if (prof.HasCatalyst)
                return $"{baseTag} + [{prof.Catalyst}]";
            return baseTag;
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
