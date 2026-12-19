using System.Collections.Generic;
using System.Text;
using MagicWorld.Magic.Curated.Application;
using MagicWorld.Magic.Curated.Domain;
using MagicWorld.Magic.UI;
using MagicWorld.Menu;
using MagicWorld.Networking;
using MagicWorld.UI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace MagicWorld.Magic.Curated.Infrastructure
{
    /// <summary>
    /// Grimório Compacto no padrão oficial do lado esquerdo da tela (tecla G):
    /// - NUNCA destrava o cursor nem bloqueia WASD/câmera.
    /// - Desativa quaisquer painéis legados (GrimoireHudView / GrimoireModularUI / GrimoirePageController) para não abrir nada por trás.
    /// - Página 1: Escolha de 1 até 3 elementos ([1-7], [Enter] confirma para Página 2).
    /// - Página 2: Escolha de uma das 3 magias curadas ([1-3]):
    ///     * Se for magia de área/posicionamento: exibe círculo de área de efeito no chão seguindo a mira e dispara no LMB (RMB/ESC cancela).
    ///     * Se não for de área: dispara imediatamente.
    /// </summary>
    public sealed class CuratedGrimoireUI : MonoBehaviour
    {
        public static CuratedGrimoireUI Instance { get; private set; }

        [SerializeField] private SpellCatalog catalog;

        private readonly List<ElementType> _selectedElements = new List<ElementType>(3);
        private IReadOnlyList<SpellData> _currentSpells = System.Array.Empty<SpellData>();

        private GameObject _overlayPanel;
        private TMP_Text _headerStepText;
        private TMP_Text _pageTitleText;
        private TMP_Text _summaryLineText;
        private TMP_Text _optionsBodyText;
        private TMP_Text _footerHintText;

        // Pré-visualização de área no chão (LMB para conjurar, RMB/ESC para cancelar)
        private SpellData _pendingAreaSpell;
        private GameObject _areaPreviewRoot;
        private LineRenderer _areaOuterRing;
        private LineRenderer _areaInnerRing;
        private GameObject _areaHintBanner;
        private TMP_Text _areaHintText;
        private Vector3 _currentTargetPoint;

        private bool _isOpen;
        private int _currentPage = 1; // 1 = Elementos, 2 = Magias da combinação

        public bool IsOpen => _isOpen;
        public bool IsTargetingArea => _pendingAreaSpell != null;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            DisableLegacyGrimoires();

            if (catalog == null) catalog = Resources.Load<SpellCatalog>("Magic/CuratedSpellCatalog");
            BuildLeftSideOverlay();
            BuildAreaTargetingVisuals();
            SetOpen(false);
            CancelAreaTargeting();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_areaPreviewRoot != null) Destroy(_areaPreviewRoot);
        }

        private static void DisableLegacyGrimoires()
        {
            GrimoireHudView legacy1 = FindAnyObjectByType<GrimoireHudView>(FindObjectsInactive.Include);
            if (legacy1 != null)
            {
                legacy1.SetOpen(false);
                legacy1.enabled = false;
            }

            GrimoireModularUI legacy2 = FindAnyObjectByType<GrimoireModularUI>(FindObjectsInactive.Include);
            if (legacy2 != null)
            {
                legacy2.SetOpen(false);
                legacy2.enabled = false;
            }

            GrimoirePageController legacy3 = FindAnyObjectByType<GrimoirePageController>(FindObjectsInactive.Include);
            if (legacy3 != null)
            {
                legacy3.SetOpen(false, notifyNetwork: false);
                legacy3.enabled = false;
            }
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;

            // 1. Modo de mira de Área de Efeito ativo (LMB dispara, RMB/ESC cancela)
            if (_pendingAreaSpell != null)
            {
                UpdateAreaPreviewPosition();

                if ((kb != null && kb.escapeKey.wasPressedThisFrame) ||
                    (mouse != null && mouse.rightButton.wasPressedThisFrame))
                {
                    CancelAreaTargeting();
                    return;
                }

                if (mouse != null && mouse.leftButton.wasPressedThisFrame)
                {
                    ConfirmAndCastPendingAreaSpell();
                    return;
                }
            }

            if (kb == null) return;

            if (kb.gKey.wasPressedThisFrame)
            {
                if (_pendingAreaSpell != null) CancelAreaTargeting();
                SetOpen(!_isOpen);
                return;
            }

            if (!_isOpen) return;

            if (kb.escapeKey.wasPressedThisFrame)
            {
                SetOpen(false);
                return;
            }

            bool backPressed = kb.backspaceKey.wasPressedThisFrame ||
                               (mouse != null && mouse.backButton.wasPressedThisFrame);

            if (_currentPage == 1)
            {
                if (kb.digit1Key.wasPressedThisFrame) ToggleElement(ElementType.Ignis);
                else if (kb.digit2Key.wasPressedThisFrame) ToggleElement(ElementType.Aqua);
                else if (kb.digit3Key.wasPressedThisFrame) ToggleElement(ElementType.Terra);
                else if (kb.digit4Key.wasPressedThisFrame) ToggleElement(ElementType.Ventus);
                else if (kb.digit5Key.wasPressedThisFrame) ToggleElement(ElementType.Gravis);
                else if (kb.digit6Key.wasPressedThisFrame) ToggleElement(ElementType.Lux);
                else if (kb.digit7Key.wasPressedThisFrame) ToggleElement(ElementType.Umbra);
                else if (backPressed && _selectedElements.Count > 0)
                {
                    _selectedElements.RemoveAt(_selectedElements.Count - 1);
                    RefreshOverlayText();
                }
                else if (kb.fKey.wasPressedThisFrame)
                {
                    ConfirmElements();
                }
            }
            else if (_currentPage == 2)
            {
                if (kb.digit1Key.wasPressedThisFrame) SelectSpellAtIndex(0);
                else if (kb.digit2Key.wasPressedThisFrame) SelectSpellAtIndex(1);
                else if (kb.digit3Key.wasPressedThisFrame) SelectSpellAtIndex(2);
                else if (backPressed)
                {
                    _currentPage = 1;
                    RefreshOverlayText();
                }
            }
        }

        public void SetOpen(bool open)
        {
            _isOpen = open;
            if (_overlayPanel != null) _overlayPanel.SetActive(open);

            if (open)
            {
                DisableLegacyGrimoires();
                _currentPage = 1;
                _selectedElements.Clear();
                RefreshOverlayText();
            }

            if (NetworkMagePlayer.LocalPlayer != null)
            {
                NetworkMagePlayer.LocalPlayer.SetGrimoireOpenLocal(open);
            }
        }

        private void ToggleElement(ElementType elem)
        {
            if (_selectedElements.Contains(elem))
                _selectedElements.Remove(elem);
            else if (_selectedElements.Count < 3)
                _selectedElements.Add(elem);

            RefreshOverlayText();
        }

        private void ConfirmElements()
        {
            if (_selectedElements.Count == 0) return;
            if (catalog == null) catalog = Resources.Load<SpellCatalog>("Magic/CuratedSpellCatalog");

            ElementCombinationKey key = ElementCombinationKey.From(_selectedElements);
            _currentSpells = catalog != null ? catalog.GetSpellsForCombination(key) : System.Array.Empty<SpellData>();
            _currentPage = 2;
            RefreshOverlayText();
        }

        private void SelectSpellAtIndex(int idx)
        {
            if (_currentSpells == null || idx < 0 || idx >= _currentSpells.Count) return;
            SpellData chosen = _currentSpells[idx];
            if (chosen == null) return;

            SetOpen(false);

            if (RequiresGroundAreaTargeting(chosen))
            {
                BeginAreaTargeting(chosen);
            }
            else
            {
                CuratedSpellCaster caster = CuratedSpellCaster.Instance ?? FindAnyObjectByType<CuratedSpellCaster>();
                caster?.CastSpell(chosen);
            }
        }

        public static bool RequiresGroundAreaTargeting(SpellData data)
        {
            if (data == null) return false;
            if (data.archetype == SpellArchetype.AreaGround ||
                data.archetype == SpellArchetype.Barrier ||
                data.archetype == SpellArchetype.Singularity ||
                data.archetype == SpellArchetype.Summon)
                return true;

            // Magias que caem do céu (ex: Meteoro) também permitem escolher o ponto de queda no chão
            if (data.spellId == "meteoro" || data.spellId == "chuva_de_meteoros" ||
                data.spellId == "meteoro_sombrio" || data.spellId == "meteoro_de_obsidiana" ||
                data.spellId == "monolito")
                return true;

            return false;
        }

        // ==================== PRÉ-VISUALIZAÇÃO DE ÁREA NO CHÃO + LMB ====================

        private void BeginAreaTargeting(SpellData spell)
        {
            _pendingAreaSpell = spell;
            if (_areaPreviewRoot != null) _areaPreviewRoot.SetActive(true);
            if (_areaHintBanner != null) _areaHintBanner.SetActive(true);
            if (_areaHintText != null)
                _areaHintText.text = $"[LMB] Conjurar <b>{spell.displayName}</b> na area marcada   |   [RMB / ESC] Cancelar";

            UpdateRingGeometry(Mathf.Max(1.5f, spell.radius), spell.primaryColor);
            UpdateAreaPreviewPosition();
        }

        private void CancelAreaTargeting()
        {
            _pendingAreaSpell = null;
            if (_areaPreviewRoot != null) _areaPreviewRoot.SetActive(false);
            if (_areaHintBanner != null) _areaHintBanner.SetActive(false);
        }

        private void ConfirmAndCastPendingAreaSpell()
        {
            SpellData spell = _pendingAreaSpell;
            Vector3 chosenPoint = _currentTargetPoint;
            CancelAreaTargeting();

            if (spell == null) return;

            CuratedSpellCaster caster = CuratedSpellCaster.Instance ?? FindAnyObjectByType<CuratedSpellCaster>();
            if (caster == null) return;

            Vector3 origin = chosenPoint + Vector3.up * 1.5f;
            Vector3 dir = Vector3.forward;
            GameObject ownerObj = null;
            Fusion.PlayerRef casterRef = Fusion.PlayerRef.None;

            NetworkMagePlayer localMage = NetworkMagePlayer.LocalPlayer;
            if (localMage != null)
            {
                ownerObj = localMage.gameObject;
                if (localMage.Object != null && localMage.Object.IsValid)
                    casterRef = localMage.Object.InputAuthority;

                localMage.GetCrosshairAim(out origin, out dir, out _, Mathf.Max(55f, spell.range * 1.6f));
                origin += Vector3.up * 0.55f + dir * 1.15f;
                Vector3 toTarget = chosenPoint - origin;
                if (toTarget.sqrMagnitude > 0.01f) dir = toTarget.normalized;
                localMage.TriggerCastAnimation();
                localMage.RestoreControlFromUI(0.22f);
            }
            else if (Camera.main != null)
            {
                origin = Camera.main.transform.position + Camera.main.transform.forward * 1.5f;
                dir = (chosenPoint - origin).sqrMagnitude > 0.01f ? (chosenPoint - origin).normalized : Camera.main.transform.forward;
            }

            caster.CastSpellExplicit(spell, new SpellCastContext(origin, dir, chosenPoint, casterRef, ownerObj));
        }

        private void UpdateAreaPreviewPosition()
        {
            if (_areaPreviewRoot == null || _pendingAreaSpell == null) return;

            float maxRange = Mathf.Clamp(_pendingAreaSpell.range * 1.6f, 22f, 75f);
            Camera cam = NetworkMagePlayer.LocalPlayer != null && NetworkMagePlayer.LocalPlayer.PlayerCamera != null
                ? NetworkMagePlayer.LocalPlayer.PlayerCamera
                : Camera.main;

            Vector3 point = Vector3.zero;
            if (cam != null)
            {
                Vector3 rayOrigin = cam.transform.position;
                Vector3 rayDir = cam.transform.forward;
                point = rayOrigin + rayDir * Mathf.Min(30f, maxRange);

                RaycastHit[] hits = Physics.RaycastAll(rayOrigin, rayDir, maxRange, ~0, QueryTriggerInteraction.Ignore);
                float bestDist = float.MaxValue;
                Transform playerRoot = NetworkMagePlayer.LocalPlayer != null ? NetworkMagePlayer.LocalPlayer.transform : null;

                for (int i = 0; i < hits.Length; i++)
                {
                    Collider col = hits[i].collider;
                    if (col == null) continue;
                    if (playerRoot != null && col.transform.IsChildOf(playerRoot)) continue;
                    if (hits[i].distance < 0.5f) continue;

                    if (hits[i].distance < bestDist)
                    {
                        bestDist = hits[i].distance;
                        point = hits[i].point;
                    }
                }

                // Garante snap no solo caso o raio tenha apontado para o horizonte
                if (bestDist == float.MaxValue && Physics.Raycast(point + Vector3.up * 20f, Vector3.down, out RaycastHit downHit, 60f, ~0, QueryTriggerInteraction.Ignore))
                {
                    point = downHit.point;
                }
            }

            _currentTargetPoint = point;
            _areaPreviewRoot.transform.position = point + Vector3.up * 0.08f;
            _areaPreviewRoot.transform.Rotate(Vector3.up * (35f * Time.deltaTime), Space.World);
        }

        private void BuildAreaTargetingVisuals()
        {
            _areaPreviewRoot = new GameObject("CuratedAreaPreviewRing");
            _areaOuterRing = CreateRingLine(_areaPreviewRoot.transform, "OuterRing", 0.14f);
            _areaInnerRing = CreateRingLine(_areaPreviewRoot.transform, "InnerRing", 0.07f);
            _areaPreviewRoot.SetActive(false);
        }

        private static LineRenderer CreateRingLine(Transform parent, string name, float width)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            lr.positionCount = 48;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            if (sh != null) lr.sharedMaterial = new Material(sh);
            return lr;
        }

        private void UpdateRingGeometry(float radius, Color col)
        {
            ApplyCirclePositions(_areaOuterRing, radius, col);
            ApplyCirclePositions(_areaInnerRing, radius * 0.65f, new Color(col.r, col.g, col.b, 0.7f));
        }

        private static void ApplyCirclePositions(LineRenderer lr, float radius, Color col)
        {
            if (lr == null) return;
            int count = lr.positionCount;
            for (int i = 0; i < count; i++)
            {
                float angle = (i / (float)count) * Mathf.PI * 2f;
                lr.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius));
            }
            lr.startColor = col;
            lr.endColor = col;
            if (lr.sharedMaterial != null)
            {
                lr.sharedMaterial.SetColor("_BaseColor", col);
                lr.sharedMaterial.color = col;
            }
        }

        // ==================== UI COMPACTA NO LADO ESQUERDO (PADRÃO OFICIAL) ====================

        private void BuildLeftSideOverlay()
        {
            GameObject canvasGo = new GameObject("CuratedGrimoireCanvas", typeof(Canvas), typeof(CanvasScaler));
            canvasGo.transform.SetParent(transform, false);
            Canvas canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 65;

            CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            // Mesmo quadrado compacto do lado esquerdo acima das barras de HP/MP (sem tampar a mira nem o mago!)
            _overlayPanel = MenuUIHelpers.CreateBorderedPanel(canvas.transform, "CuratedGrimoireOverlay",
                new Vector2(0.015f, 0.145f), new Vector2(0.365f, 0.655f),
                new Color(0.043f, 0.063f, 0.125f, 0.90f), MenuUIHelpers.GoldAccent, cornerOrnaments: true);

            Image bgImg = _overlayPanel.GetComponent<Image>();
            if (bgImg != null) bgImg.raycastTarget = false;

            MenuUIHelpers.AddVBox(_overlayPanel, spacing: 6f, padding: 18);

            _headerStepText = MenuUIHelpers.CreateLabel(_overlayPanel.transform, "GRIMORIO  |  PAGINA 1/2", 16f, MenuUIHelpers.CyanBorder, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, 24f);
            _pageTitleText = MenuUIHelpers.CreateLabel(_overlayPanel.transform, "1. ELEMENTOS", 24f, MenuUIHelpers.GoldAccent, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, 32f);
            MenuUIHelpers.CreateArcaneDivider(_overlayPanel.transform, MenuUIHelpers.GoldAccent, 10f);

            _summaryLineText = MenuUIHelpers.CreateLabel(_overlayPanel.transform, "", 16f, MenuUIHelpers.SoftText, TextAlignmentOptions.MidlineLeft, FontStyles.Italic, 24f);

            _optionsBodyText = MenuUIHelpers.CreateLabel(_overlayPanel.transform, "", 20f, Color.white, TextAlignmentOptions.TopLeft, FontStyles.Normal, 250f);
            LayoutElement bodyLe = _optionsBodyText.GetComponent<LayoutElement>();
            bodyLe.flexibleHeight = 1f;
            _optionsBodyText.lineSpacing = 10f;

            MenuUIHelpers.CreateArcaneDivider(_overlayPanel.transform, MenuUIHelpers.CyanBorder, 8f);
            _footerHintText = MenuUIHelpers.CreateLabel(_overlayPanel.transform, "[1-7] Escolher  |  [F] Confirmar  |  [Backspace] Voltar  |  [G] Fechar", 14f, MenuUIHelpers.CyanBorder, TextAlignmentOptions.Center, FontStyles.Bold, 22f);

            // Faixa discreta inferior quando estiver posicionando magia de área
            _areaHintBanner = MenuUIHelpers.CreateBorderedPanel(canvas.transform, "AreaTargetHintBanner",
                new Vector2(0.30f, 0.10f), new Vector2(0.70f, 0.145f),
                new Color(0.04f, 0.07f, 0.14f, 0.88f), MenuUIHelpers.GoldAccent, cornerOrnaments: false);
            Image hintBg = _areaHintBanner.GetComponent<Image>();
            if (hintBg != null) hintBg.raycastTarget = false;
            MenuUIHelpers.AddVBox(_areaHintBanner, spacing: 2f, padding: 8);
            _areaHintText = MenuUIHelpers.CreateLabel(_areaHintBanner.transform, "", 17f, MenuUIHelpers.GoldAccent, TextAlignmentOptions.Center, FontStyles.Bold, 26f);
            _areaHintBanner.SetActive(false);
        }

        private void RefreshOverlayText()
        {
            if (_headerStepText == null) return;

            ElementCombinationKey key = ElementCombinationKey.From(_selectedElements);

            if (_currentPage == 1)
            {
                _headerStepText.text = $"GRIMORIO ELEMENTAL  |  PAGINA 1/2";
                _pageTitleText.text = "1. ESCOLHA O ELEMENTO (1 a 3)";
                _summaryLineText.text = _selectedElements.Count == 0
                    ? "Selecione 1 a 3 elementos e pressione [F]"
                    : $"Selecionados ({_selectedElements.Count}/3): {key}  —  [F] avancar";
                _summaryLineText.color = _selectedElements.Count > 0 ? MenuUIHelpers.GoldAccent : MenuUIHelpers.SoftText;

                StringBuilder sb = new StringBuilder();
                AppendElemLine(sb, 1, ElementType.Ignis, "Ignis", "Fogo");
                AppendElemLine(sb, 2, ElementType.Aqua, "Aqua", "Agua");
                AppendElemLine(sb, 3, ElementType.Terra, "Terra", "Terra");
                AppendElemLine(sb, 4, ElementType.Ventus, "Ventus", "Vento");
                AppendElemLine(sb, 5, ElementType.Gravis, "Gravis", "Gravidade");
                AppendElemLine(sb, 6, ElementType.Lux, "Lux", "Luz");
                AppendElemLine(sb, 7, ElementType.Umbra, "Umbra", "Sombra");
                _optionsBodyText.text = sb.ToString().TrimEnd();

                _footerHintText.text = "[1-7] Selecionar  |  [F] Ver Magias  |  [Backspace] Limpar  |  [G] Fechar";
            }
            else
            {
                _headerStepText.text = $"GRIMORIO ELEMENTAL  |  PAGINA 2/2";
                _pageTitleText.text = $"2. MAGIAS ({key})";
                _summaryLineText.text = "Area: mostra circulo no chao + LMB  |  Direta: dispara na hora";
                _summaryLineText.color = MenuUIHelpers.CyanBorder;

                StringBuilder sb = new StringBuilder();
                if (_currentSpells == null || _currentSpells.Count == 0)
                {
                    sb.AppendLine("<color=#A8C4E0>Nenhuma magia registrada para essa combinacao.</color>");
                }
                else
                {
                    for (int i = 0; i < _currentSpells.Count; i++)
                    {
                        SpellData s = _currentSpells[i];
                        if (s == null) continue;
                        string modeHint = RequiresGroundAreaTargeting(s) ? "Area -> LMB" : "Disparo Imediato";
                        sb.AppendLine($"<color=#E6B85C>[{i + 1}]</color> <b>{s.displayName}</b>");
                        sb.AppendLine($"     <color=#A8C4E0><size=15>{s.archetype} | {modeHint}</size></color>");
                    }
                }
                _optionsBodyText.text = sb.ToString().TrimEnd();
                _footerHintText.text = "[1-3] Conjurar  |  [Backspace] Voltar  |  [G] Fechar";
            }
        }

        private void AppendElemLine(StringBuilder sb, int num, ElementType elem, string latin, string pt)
        {
            bool selected = _selectedElements.Contains(elem);
            if (selected)
                sb.AppendLine($"<color=#FFD24A><b>[{num}] {latin} ({pt})  [SELECIONADO]</b></color>");
            else
                sb.AppendLine($"<color=#E6B85C>[{num}]</color> <b>{latin}</b> <color=#A8C4E0>({pt})</color>");
        }
    }
}
