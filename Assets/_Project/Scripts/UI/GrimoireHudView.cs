using System;
using System.Collections.Generic;
using MagicWorld.Combat;
using MagicWorld.MagicCircle;
using MagicWorld.Networking;
using MagicWorld.Player;
using MagicWorld.Voice;
using MagicWorld.WitchHatMagic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace MagicWorld.UI
{
    public enum WitchHatTool
    {
        SigilFire,
        SigilWater,
        SigilEarth,
        SigilWind,
        SigilLight,
        KeystoneColumn,
        KeystoneDispersion,
        KeystoneExpansion,
        KeystoneElevation,
        KeystonePulverize,
        NewRing,
        LinkGlyphs
    }

    /// <summary>
    /// Grimório Atelier of Witch Hat (Tecla G):
    /// - 5 Selos Centrais + 5 Signos (Tecla R inverte o signo!)
    /// - Novo Anel (suporta Aninhamento), Alternar Anel Fechado/Aberto, Ligar Glifos e Snap de Simetria.
    /// </summary>
    public sealed class GrimoireHudView : MonoBehaviour
    {
        [Header("Player & HUD References")]
        [SerializeField] private VoiceSpellRecorder voiceRecorder;
        [SerializeField] private VoiceSpellHudView voiceHud;
        [SerializeField] private FirstPersonController movementController;
        [SerializeField] private FirstPersonCamera cameraController;
        [SerializeField] private SpellCaster spellCaster;

        [Header("Atelier UI References")]
        [SerializeField] private GameObject grimoirePanel;
        [SerializeField] private Transform paletteContainer;
        [SerializeField] private ArcaneCanvasRenderer drawingCanvas;
        [SerializeField] private Text analysisText;
        [SerializeField] private Text statsText;
        [SerializeField] private InputField spellNameInput;
        [SerializeField] private Button testSpellButton;
        [SerializeField] private Button saveSpellButton;
        [SerializeField] private Transform savedListContainer;
        [SerializeField] private Font uiFont;

        private AtelierGlyphRepository _repository;
        private AtelierSpellBlueprint _currentSpell = new AtelierSpellBlueprint();
        private readonly Stack<AtelierSpellBlueprint> _undoStack = new Stack<AtelierSpellBlueprint>();
        private readonly Dictionary<WitchHatTool, Image> _toolBgs = new Dictionary<WitchHatTool, Image>();
        private readonly Dictionary<WitchHatTool, Text> _keystoneLabels = new Dictionary<WitchHatTool, Text>();

        private Image _invertBtnBg;
        private Text _invertBtnText;
        private Image _snapBtnBg;
        private Text _ringToggleText;

        private WitchHatTool _activeTool = WitchHatTool.KeystoneColumn;
        private bool _reverseKeystone;
        private bool _snapSymmetry = true;
        private int _selectedGlyphId = 1;
        private int _nextGlyphId = 10;

        private bool _isOpen;
        private bool _paletteBuilt;

        private bool _isDragging;
        private Vector2 _dragStartNorm;
        private int _linkStartGlyphId = -1;

        public bool IsOpen => _isOpen;

        private static readonly Color NormalCol = new Color(0.14f, 0.16f, 0.23f, 0.95f);
        private static readonly Color ActiveCol = new Color(0.28f, 0.56f, 0.88f, 1f);
        private static readonly Color ReversedCol = new Color(0.68f, 0.24f, 0.68f, 1f);

        private void Awake()
        {
            if (uiFont == null) uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _repository = new AtelierGlyphRepository();

            if (_repository.Entries.Count > 0)
            {
                AtelierGrimoireEntry first = _repository.Entries[0].Clone();
                _currentSpell = first.blueprint;
                _selectedGlyphId = _currentSpell.glyphs.Count > 0 ? _currentSpell.glyphs[0].id : -1;
            }

            if (testSpellButton != null) testSpellButton.onClick.AddListener(HandleTestClicked);
            if (saveSpellButton != null) saveSpellButton.onClick.AddListener(HandleSaveClicked);

            AttachCanvasPointerEvents();
            if (grimoirePanel != null) grimoirePanel.SetActive(false);
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (kb.gKey.wasPressedThisFrame)
            {
                if (voiceHud != null && voiceHud.IsTyping) return;
                if (_isOpen && spellNameInput != null && spellNameInput.isFocused) return;
                SetOpen(!_isOpen);
                return;
            }

            if (_isOpen && kb.escapeKey.wasPressedThisFrame)
            {
                SetOpen(false);
                return;
            }

            if (_isOpen && kb.rKey.wasPressedThisFrame)
            {
                if (spellNameInput != null && spellNameInput.isFocused) return;
                ToggleReverseMode();
            }
        }

        private void OnDestroy()
        {
            if (testSpellButton != null) testSpellButton.onClick.RemoveListener(HandleTestClicked);
            if (saveSpellButton != null) saveSpellButton.onClick.RemoveListener(HandleSaveClicked);
        }

        public void SetOpen(bool open)
        {
            if (_isOpen == open) return;
            _isOpen = open;

            if (_isOpen && !_paletteBuilt)
            {
                BuildPalette();
                _paletteBuilt = true;
            }

            if (grimoirePanel != null) grimoirePanel.SetActive(_isOpen);
            if (!_isOpen)
            {
                if (spellNameInput != null) spellNameInput.DeactivateInputField();
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                if (NetworkMagePlayer.LocalPlayer != null)
                    NetworkMagePlayer.LocalPlayer.RestoreControlFromUI(0.20f);
            }
            else
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            SetPlayerControlEnabled(!_isOpen);

            if (_isOpen)
            {
                if (spellNameInput != null) spellNameInput.text = _currentSpell.spellName;
                RefreshAll();
                RebuildSavedList();
            }
        }

        private void SetPlayerControlEnabled(bool enabledState)
        {
            if (movementController != null) movementController.enabled = enabledState;
            if (cameraController != null) cameraController.enabled = enabledState;
            if (spellCaster != null) spellCaster.enabled = enabledState;
            if (voiceRecorder != null) voiceRecorder.IsVoiceInputBlocked = !enabledState;
        }

        private void AttachCanvasPointerEvents()
        {
            if (drawingCanvas == null) return;
            EventTrigger trigger = drawingCanvas.GetComponent<EventTrigger>();
            if (trigger == null) trigger = drawingCanvas.gameObject.AddComponent<EventTrigger>();
            trigger.triggers.Clear();

            AddTrigger(trigger, EventTriggerType.PointerDown, d => OnCanvasDown((PointerEventData)d));
            AddTrigger(trigger, EventTriggerType.Drag, d => OnCanvasDrag((PointerEventData)d));
            AddTrigger(trigger, EventTriggerType.PointerUp, d => OnCanvasUp((PointerEventData)d));
        }

        private static void AddTrigger(EventTrigger trigger, EventTriggerType type, Action<BaseEventData> cb)
        {
            EventTrigger.Entry entry = new EventTrigger.Entry { eventID = type };
            entry.callback.AddListener(d => cb(d));
            trigger.triggers.Add(entry);
        }

        private Vector2 PointerToNormalized(PointerEventData data)
        {
            RectTransform rt = drawingCanvas.rectTransform;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, data.position, data.pressEventCamera, out Vector2 local);
            float half = Mathf.Min(rt.rect.width, rt.rect.height) * 0.46f;
            return Vector2.ClampMagnitude(half > 1f ? local / half : Vector2.zero, 0.96f);
        }

        private void OnCanvasDown(PointerEventData data)
        {
            Vector2 norm = PointerToNormalized(data);
            _dragStartNorm = norm;

            // 1. Central Sigil tool -> assign to clicked glyph (or create root glyph if empty)
            if (TryGetSigilTool(_activeTool, out SigilElement sigil))
            {
                PushUndo();
                MagicGlyphNode target = FindGlyphContaining(norm) ?? GetOrCreateSelectedGlyph(norm);
                target.centralSigil = sigil;
                _selectedGlyphId = target.id;
                MarkDrawingDirty();
                RefreshAll();
                return;
            }

            // 2. Keystone tool -> place around selected/clicked glyph (with optional symmetry snap!)
            if (TryGetKeystoneTool(_activeTool, out KeystoneType ksType))
            {
                PushUndo();
                MagicGlyphNode target = FindGlyphContaining(norm) ?? GetOrCreateSelectedGlyph(Vector2.zero);
                _selectedGlyphId = target.id;

                Vector2 rel = norm - target.centerPos;
                float angleDeg = Mathf.Atan2(rel.y, rel.x) * Mathf.Rad2Deg;
                if (angleDeg < 0f) angleDeg += 360f;
                if (_snapSymmetry) angleDeg = SnapAngle(angleDeg);

                target.keystones.Add(new PlacedKeystone(ksType, _reverseKeystone, angleDeg, 0.72f));
                MarkDrawingDirty();
                RefreshAll();
                return;
            }

            // 3. New Ring (drag center -> radius)
            if (_activeTool == WitchHatTool.NewRing)
            {
                _isDragging = true;
                drawingCanvas.SetDragPreview(true, norm, norm, isCircle: true);
                return;
            }

            // 4. Link Glyphs (drag from glyph A -> glyph B)
            if (_activeTool == WitchHatTool.LinkGlyphs)
            {
                MagicGlyphNode startNode = FindGlyphContaining(norm);
                if (startNode != null)
                {
                    _linkStartGlyphId = startNode.id;
                    _isDragging = true;
                    drawingCanvas.SetDragPreview(true, startNode.centerPos, norm, isCircle: false);
                }
            }
        }

        private void OnCanvasDrag(PointerEventData data)
        {
            if (!_isDragging) return;
            Vector2 norm = PointerToNormalized(data);
            drawingCanvas.SetDragPreview(true, _dragStartNorm, norm, isCircle: _activeTool == WitchHatTool.NewRing);
        }

        private void OnCanvasUp(PointerEventData data)
        {
            if (!_isDragging) return;
            _isDragging = false;
            drawingCanvas.SetDragPreview(false, Vector2.zero, Vector2.zero);

            Vector2 endNorm = PointerToNormalized(data);

            if (_activeTool == WitchHatTool.NewRing)
            {
                float radius = Mathf.Clamp(Vector2.Distance(_dragStartNorm, endNorm), 0.20f, 0.90f);
                PushUndo();
                MagicGlyphNode node = new MagicGlyphNode
                {
                    id = _nextGlyphId++,
                    centerPos = _dragStartNorm,
                    ringRadius = radius,
                    isRingClosed = true,
                    centralSigil = SigilElement.Fire
                };
                _currentSpell.glyphs.Add(node);
                _currentSpell.RecalculateNesting();
                _selectedGlyphId = node.id;
                MarkDrawingDirty();
                RefreshAll();
            }
            else if (_activeTool == WitchHatTool.LinkGlyphs && _linkStartGlyphId >= 0)
            {
                MagicGlyphNode endNode = FindGlyphContaining(endNorm);
                if (endNode != null && endNode.id != _linkStartGlyphId)
                {
                    PushUndo();
                    _currentSpell.links.Add(new GlyphLink(_linkStartGlyphId, endNode.id));
                    MarkDrawingDirty();
                    RefreshAll();
                }
                _linkStartGlyphId = -1;
            }
        }

        private static float SnapAngle(float deg)
        {
            // Snaps to nearest 30° increment (covers 0/90/180/270 AND 0/120/240 AND 60° symmetry!)
            return Mathf.Round(deg / 30f) * 30f % 360f;
        }

        private MagicGlyphNode FindGlyphContaining(Vector2 norm)
        {
            MagicGlyphNode smallest = null;
            float smallestRadius = float.MaxValue;
            for (int i = 0; i < _currentSpell.glyphs.Count; i++)
            {
                MagicGlyphNode g = _currentSpell.glyphs[i];
                if (Vector2.Distance(norm, g.centerPos) <= g.ringRadius && g.ringRadius < smallestRadius)
                {
                    smallest = g;
                    smallestRadius = g.ringRadius;
                }
            }
            return smallest;
        }

        private MagicGlyphNode GetOrCreateSelectedGlyph(Vector2 fallbackCenter)
        {
            MagicGlyphNode existing = _currentSpell.FindGlyph(_selectedGlyphId);
            if (existing != null) return existing;
            if (_currentSpell.glyphs.Count > 0) return _currentSpell.glyphs[0];

            MagicGlyphNode created = new MagicGlyphNode
            {
                id = _nextGlyphId++,
                centerPos = fallbackCenter,
                ringRadius = 0.58f,
                isRingClosed = true,
                centralSigil = SigilElement.Fire
            };
            _currentSpell.glyphs.Add(created);
            _selectedGlyphId = created.id;
            return created;
        }

        private void ToggleReverseMode()
        {
            _reverseKeystone = !_reverseKeystone;
            RefreshAll();
        }

        private void ToggleSelectedRingClosed()
        {
            MagicGlyphNode target = _currentSpell.FindGlyph(_selectedGlyphId);
            if (target == null && _currentSpell.glyphs.Count > 0) target = _currentSpell.glyphs[0];
            if (target == null) return;

            PushUndo();
            target.isRingClosed = !target.isRingClosed;
            MarkDrawingDirty();
            RefreshAll();
        }

        private void MarkDrawingDirty() { }

        private void PushUndo() => _undoStack.Push(_currentSpell.Clone());

        private void HandleUndo()
        {
            if (_undoStack.Count == 0) return;
            _currentSpell = _undoStack.Pop();
            RefreshAll();
        }

        private void HandleClear()
        {
            PushUndo();
            string keep = spellNameInput != null && !string.IsNullOrWhiteSpace(spellNameInput.text) ? spellNameInput.text : "Novo Glifo";
            _currentSpell = new AtelierSpellBlueprint { spellName = keep };
            _currentSpell.SyncTriggerFromName();
            _selectedGlyphId = -1;
            RefreshAll();
        }

        private void HandleSaveClicked()
        {
            if (spellNameInput != null && !string.IsNullOrWhiteSpace(spellNameInput.text))
                _currentSpell.spellName = spellNameInput.text.Trim();
            _currentSpell.SyncTriggerFromName();
            _repository.Save(_currentSpell);
            voiceRecorder?.ReloadRepository();
            RebuildSavedList();
            RefreshAll();
        }

        private void HandleTestClicked()
        {
            if (_currentSpell.IsEmpty) return;
            if (spellNameInput != null && !string.IsNullOrWhiteSpace(spellNameInput.text))
                _currentSpell.spellName = spellNameInput.text.Trim();
            _currentSpell.SyncTriggerFromName();
            AtelierSpellBlueprint toCast = _currentSpell.Clone();
            SetOpen(false);
            voiceRecorder?.CastAtelierBlueprint(toCast);
        }

        private void BuildPalette()
        {
            if (paletteContainer == null) return;
            for (int i = paletteContainer.childCount - 1; i >= 0; i--)
                Destroy(paletteContainer.GetChild(i).gameObject);
            _toolBgs.Clear();
            _keystoneLabels.Clear();

            CreateHeader(paletteContainer, "SELOS CENTRAIS");
            AddToolBtn(WitchHatTool.SigilFire, "▲ Fogo (Fire)");
            AddToolBtn(WitchHatTool.SigilWater, "▼ Água (Water)");
            AddToolBtn(WitchHatTool.SigilEarth, "■ Terra (Earth)");
            AddToolBtn(WitchHatTool.SigilWind, "≡ Vento (Wind)");
            AddToolBtn(WitchHatTool.SigilLight, "✦ Luz (Light)");

            CreateHeader(paletteContainer, "SIGNOS (KEYSTONES)");
            AddKeystoneBtn(WitchHatTool.KeystoneColumn, KeystoneType.Column);
            AddKeystoneBtn(WitchHatTool.KeystoneDispersion, KeystoneType.Dispersion);
            AddKeystoneBtn(WitchHatTool.KeystoneExpansion, KeystoneType.Expansion);
            AddKeystoneBtn(WitchHatTool.KeystoneElevation, KeystoneType.Elevation);
            AddKeystoneBtn(WitchHatTool.KeystonePulverize, KeystoneType.Pulverize);

            _invertBtnBg = CreateActionBtn(paletteContainer, "[R] Modo: NORMAL", NormalCol, ToggleReverseMode, out _invertBtnText);

            CreateHeader(paletteContainer, "CIRCUITO & ANEL");
            AddToolBtn(WitchHatTool.NewRing, "○ Novo Anel / Aninhar");
            CreateActionBtn(paletteContainer, "Anel: FECHADO", new Color(0.20f, 0.42f, 0.56f, 1f), ToggleSelectedRingClosed, out _ringToggleText);
            AddToolBtn(WitchHatTool.LinkGlyphs, "━ Ligar Glifos");
            _snapBtnBg = CreateActionBtn(paletteContainer, "Snap Simetria: ON", ActiveCol, () => { _snapSymmetry = !_snapSymmetry; RefreshAll(); }, out _);
            CreateActionBtn(paletteContainer, "Desfazer  |  Limpar", new Color(0.50f, 0.22f, 0.24f, 1f), HandleUndo, out _);
        }

        private void AddToolBtn(WitchHatTool tool, string label)
        {
            Image bg = CreateActionBtn(paletteContainer, label, NormalCol, () => { _activeTool = tool; RefreshAll(); }, out _);
            _toolBgs[tool] = bg;
        }

        private void AddKeystoneBtn(WitchHatTool tool, KeystoneType type)
        {
            Image bg = CreateActionBtn(paletteContainer, AtelierLabels.GetKeystoneLabel(type, false), NormalCol, () => { _activeTool = tool; RefreshAll(); }, out Text lbl);
            _toolBgs[tool] = bg;
            _keystoneLabels[tool] = lbl;
        }

        private void RebuildSavedList()
        {
            if (savedListContainer == null) return;
            for (int i = savedListContainer.childCount - 1; i >= 0; i--)
                Destroy(savedListContainer.GetChild(i).gameObject);

            IReadOnlyList<AtelierGrimoireEntry> saved = _repository.Entries;
            for (int i = 0; i < saved.Count; i++)
            {
                AtelierGrimoireEntry entry = saved[i];
                AtelierSpellBlueprint bp = entry.blueprint;
                GameObject row = new GameObject($"Saved_{bp.normalizedTrigger}", typeof(RectTransform));
                row.transform.SetParent(savedListContainer, false);
                row.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 32f);

                HorizontalLayoutGroup hlg = row.AddComponent<HorizontalLayoutGroup>();
                hlg.spacing = 4f;
                hlg.childControlWidth = true;
                hlg.childControlHeight = true;
                hlg.childForceExpandWidth = false;

                Image loadBg = CreateActionBtn(row.transform, bp.spellName, new Color(0.16f, 0.20f, 0.28f, 1f), () =>
                {
                    PushUndo();
                    AtelierGrimoireEntry cloned = entry.Clone();
                    _currentSpell = cloned.blueprint;
                    _selectedGlyphId = _currentSpell.glyphs.Count > 0 ? _currentSpell.glyphs[0].id : -1;
                    if (spellNameInput != null) spellNameInput.text = _currentSpell.spellName;
                    RefreshAll();
                }, out _);
                loadBg.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

                Image delBg = CreateActionBtn(row.transform, "X", new Color(0.6f, 0.2f, 0.2f, 1f), () =>
                {
                    _repository.Delete(bp.normalizedTrigger);
                    voiceRecorder?.ReloadRepository();
                    RebuildSavedList();
                }, out _);
                delBg.gameObject.AddComponent<LayoutElement>().preferredWidth = 32f;
            }
        }

        private void RefreshAll()
        {
            foreach (KeyValuePair<WitchHatTool, Image> kvp in _toolBgs)
                if (kvp.Value != null) kvp.Value.color = kvp.Key == _activeTool ? (_reverseKeystone && TryGetKeystoneTool(kvp.Key, out _) ? ReversedCol : ActiveCol) : NormalCol;

            foreach (KeyValuePair<WitchHatTool, Text> kvp in _keystoneLabels)
                if (kvp.Value != null && TryGetKeystoneTool(kvp.Key, out KeystoneType kt))
                    kvp.Value.text = (_reverseKeystone ? "↺ " : "↑ ") + AtelierLabels.GetKeystoneLabel(kt, _reverseKeystone);

            if (_invertBtnBg != null) _invertBtnBg.color = _reverseKeystone ? ReversedCol : NormalCol;
            if (_invertBtnText != null) _invertBtnText.text = _reverseKeystone ? "[R] Modo: INVERTIDO" : "[R] Modo: NORMAL";
            if (_snapBtnBg != null)
            {
                _snapBtnBg.color = _snapSymmetry ? ActiveCol : NormalCol;
                Text snapTxt = _snapBtnBg.GetComponentInChildren<Text>();
                if (snapTxt != null) snapTxt.text = _snapSymmetry ? "Snap Simetria: ON" : "Snap Simetria: OFF";
            }

            MagicGlyphNode sel = _currentSpell.FindGlyph(_selectedGlyphId);
            if (_ringToggleText != null)
                _ringToggleText.text = sel != null && !sel.isRingClosed ? "Anel: ABERTO (Armado)" : "Anel: FECHADO (Imediato)";

            if (drawingCanvas != null) drawingCanvas.SetAtelierBlueprint(_currentSpell, _selectedGlyphId, _snapSymmetry);

            CompiledSpellGraph graph = AtelierGraphCompiler.Compile(_currentSpell);
            bool hasSpell = !graph.IsEmpty;
            if (testSpellButton != null) testSpellButton.interactable = hasSpell;
            if (saveSpellButton != null) saveSpellButton.interactable = hasSpell;

            if (analysisText != null)
            {
                analysisText.text = $"FLUXO DO CIRCUITO {graph.stabilityLabel} (0ms)\n{graph.BuildCircuitFlowText()}";
                analysisText.color = graph.GetStatusColor();
            }

            if (statsText != null)
            {
                int symPct = Mathf.RoundToInt(graph.overallSymmetry * 100f);
                statsText.text =
                    $"Etapas: {graph.steps.Count}  |  Simetria: {symPct}%\n" +
                    $"Mana Total: {Mathf.CeilToInt(graph.totalManaCost)} MP  |  Cooldown: {graph.totalCooldown:0.0}s";
            }
        }

        private void CreateHeader(Transform parent, string title)
        {
            GameObject go = new GameObject("Header", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 22f);
            Text t = go.AddComponent<Text>();
            t.font = uiFont; t.fontSize = 15; t.fontStyle = FontStyle.Bold;
            t.color = new Color(0.75f, 0.85f, 1f, 1f);
            t.alignment = TextAnchor.MiddleCenter;
            t.text = title;
            t.raycastTarget = false;
        }

        private Image CreateActionBtn(Transform parent, string label, Color bgCol, Action onClick, out Text labelText)
        {
            GameObject go = new GameObject("Btn", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 32f);

            Image bg = go.AddComponent<Image>();
            bg.color = bgCol;

            Button btn = go.AddComponent<Button>();
            btn.targetGraphic = bg;
            btn.onClick.AddListener(() => onClick?.Invoke());

            GameObject lbl = new GameObject("Label", typeof(RectTransform));
            lbl.transform.SetParent(go.transform, false);
            RectTransform lr = lbl.GetComponent<RectTransform>();
            lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one;
            lr.offsetMin = new Vector2(4f, 0f); lr.offsetMax = new Vector2(-4f, 0f);

            labelText = lbl.AddComponent<Text>();
            labelText.font = uiFont; labelText.fontSize = 14; labelText.fontStyle = FontStyle.Bold;
            labelText.alignment = TextAnchor.MiddleCenter;
            labelText.color = Color.white;
            labelText.text = label;
            labelText.raycastTarget = false;
            return bg;
        }

        private static bool TryGetSigilTool(WitchHatTool tool, out SigilElement sigil)
        {
            switch (tool)
            {
                case WitchHatTool.SigilFire: sigil = SigilElement.Fire; return true;
                case WitchHatTool.SigilWater: sigil = SigilElement.Water; return true;
                case WitchHatTool.SigilEarth: sigil = SigilElement.Earth; return true;
                case WitchHatTool.SigilWind: sigil = SigilElement.Wind; return true;
                case WitchHatTool.SigilLight: sigil = SigilElement.Light; return true;
                default: sigil = SigilElement.Fire; return false;
            }
        }

        private static bool TryGetKeystoneTool(WitchHatTool tool, out KeystoneType ks)
        {
            switch (tool)
            {
                case WitchHatTool.KeystoneColumn: ks = KeystoneType.Column; return true;
                case WitchHatTool.KeystoneDispersion: ks = KeystoneType.Dispersion; return true;
                case WitchHatTool.KeystoneExpansion: ks = KeystoneType.Expansion; return true;
                case WitchHatTool.KeystoneElevation: ks = KeystoneType.Elevation; return true;
                case WitchHatTool.KeystonePulverize: ks = KeystoneType.Pulverize; return true;
                default: ks = KeystoneType.Column; return false;
            }
        }
    }
}
