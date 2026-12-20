using MagicWorld.ArcaneCircuit;
using MagicWorld.Combat;
using MagicWorld.Magic.Core;
using MagicWorld.MagicCircle;
using MagicWorld.Player;
using MagicWorld.Voice;
using MagicWorld.WitchHatMagic;
using UnityEngine;
using UnityEngine.UI;

namespace MagicWorld.UI
{
    public sealed class VoiceSpellHudView : MonoBehaviour
    {
        [Header("Player & Voice References")]
        [SerializeField] private VoiceSpellRecorder voiceRecorder;
        [SerializeField] private GrimoireHudView grimoireHud;
        [SerializeField] private FirstPersonController movementController;
        [SerializeField] private FirstPersonCamera cameraController;
        [SerializeField] private SpellCaster spellCaster;

        [Header("Status & Toast UI")]
        [SerializeField] private Text micStatusText;
        [SerializeField] private Text spellToastText;
        [SerializeField] private float toastDurationSeconds = 4.2f;

        private float _toastTimer;

        public bool IsTyping => false;

        private void Awake()
        {
            if (spellToastText != null) spellToastText.text = string.Empty;
            // Desativa qualquer painel legado de input de texto (tecla T removida oficialmente)
            Transform legacyTextPanel = transform.Find("QuickTextCastPanel") ?? transform.Find("TextInputPanel");
            if (legacyTextPanel != null) legacyTextPanel.gameObject.SetActive(false);
            SetIdleMicLabel();
        }

        private void OnEnable()
        {
            if (voiceRecorder != null)
            {
                voiceRecorder.OnRecordingStarted += HandleRecordingStarted;
                voiceRecorder.OnDialectBlueprintUpdated += HandleDialectDraftUpdated;
                voiceRecorder.OnDialectSpellFinalized += HandleDialectSpellFinalized;
                voiceRecorder.OnAtelierGraphCast += HandleAtelierGraphCast;
                voiceRecorder.OnMagicCircleCast += HandleMagicCircleCast;
                voiceRecorder.OnCircuitSpellCast += HandleCircuitSpellCast;
                voiceRecorder.OnSpellFailed += HandleSpellFailed;
            }
        }

        private void OnDisable()
        {
            if (voiceRecorder != null)
            {
                voiceRecorder.OnRecordingStarted -= HandleRecordingStarted;
                voiceRecorder.OnDialectBlueprintUpdated -= HandleDialectDraftUpdated;
                voiceRecorder.OnDialectSpellFinalized -= HandleDialectSpellFinalized;
                voiceRecorder.OnAtelierGraphCast -= HandleAtelierGraphCast;
                voiceRecorder.OnMagicCircleCast -= HandleMagicCircleCast;
                voiceRecorder.OnCircuitSpellCast -= HandleCircuitSpellCast;
                voiceRecorder.OnSpellFailed -= HandleSpellFailed;
            }
        }

        private void Update()
        {
            if (_toastTimer > 0f)
            {
                _toastTimer -= Time.deltaTime;
                if (_toastTimer <= 0f && spellToastText != null) spellToastText.text = string.Empty;
            }

            // Oculta a barra inferior padrão enquanto o Grimório está aberto para evitar qualquer sobreposição de texto
            if (micStatusText != null)
            {
                bool grimoireOpen = MagicWorld.Magic.UI.GrimoirePageController.Instance != null &&
                                    MagicWorld.Magic.UI.GrimoirePageController.Instance.IsOpen;
                if (micStatusText.enabled == grimoireOpen)
                {
                    micStatusText.enabled = !grimoireOpen;
                }
            }
        }

        private void HandleDialectDraftUpdated(MagicWorld.Magic.Core.SpellBlueprint draft)
        {
            if (draft == null || draft.IsEmpty || micStatusText == null) return;
            ResolvedElementProfile prof = ElementalFusionResolver.Resolve(draft);
            MagicCircleData p = draft.PrimaryCircle;
            micStatusText.text = $"● Moldando: {prof.DialectWord} ({prof.DisplayName}) | {p.shape} | {p.trajectory} | {p.location} | {p.effectMode} | {draft.outerTrigger}";
            micStatusText.color = prof.PrimaryColor;
        }

        private void HandleDialectSpellFinalized(MagicWorld.Magic.Core.SpellBlueprint bp)
        {
            SetIdleMicLabel();
            if (bp == null || bp.IsEmpty || spellToastText == null) return;
            ResolvedElementProfile prof = ElementalFusionResolver.Resolve(bp);
            MagicCircleData p = bp.PrimaryCircle;
            string mode = bp.outerTrigger == OuterRingTrigger.Porta ? "[PORTA — ARMADILHA]" : "[CLAVIS]";
            spellToastText.text = $"✦ {prof.DialectWord} ({prof.DisplayName})  {p.shape} {p.effectMode}  {mode}  (-{Mathf.CeilToInt(prof.ManaCost)} MP)";
            spellToastText.color = prof.PrimaryColor;
            _toastTimer = toastDurationSeconds;
        }

        private void HandleRecordingStarted()
        {
            if (micStatusText != null)
            {
                micStatusText.text = "● Ouvindo circuito...";
                micStatusText.color = new Color(1f, 0.35f, 0.35f, 1f);
            }
        }

        private void HandleAtelierGraphCast(CompiledSpellGraph graph, bool wasArmed)
        {
            if (graph == null) return;

            if (wasArmed)
            {
                if (micStatusText != null)
                {
                    micStatusText.text = $"✦ [ARMADO] {graph.spellName} — Aperte [F] ou diga 'Claudo' para disparar!";
                    micStatusText.color = new Color(0.35f, 0.88f, 1f, 1f);
                }

                if (spellToastText != null)
                {
                    spellToastText.text =
                        $"✦ {graph.spellName} [ANEL ABERTO — ARMADO]\nAperte [F] ou diga 'Claudo' para disparar {graph.steps.Count} etapa(s) em 0ms!";
                    spellToastText.color = new Color(0.35f, 0.88f, 1f, 1f);
                    _toastTimer = toastDurationSeconds;
                }
                return;
            }

            SetIdleMicLabel();
            if (spellToastText != null)
            {
                spellToastText.text =
                    $"✦ {graph.spellName}  {graph.stabilityLabel}  ({graph.steps.Count} etapa(s)  -{Mathf.CeilToInt(graph.totalManaCost)} MP) [0ms]\n{graph.BuildCircuitFlowText()}";
                spellToastText.color = graph.GetStatusColor();
                _toastTimer = toastDurationSeconds;
            }
        }

        private void HandleMagicCircleCast(CompiledCircleSpell compiled)
        {
            SetIdleMicLabel();
            if (spellToastText != null && compiled != null)
            {
                string fusionTag = compiled.analysis.reaction.isFusion ? $" [{compiled.analysis.reaction.reactionName}]" : string.Empty;
                spellToastText.text =
                    $"✦ {compiled.source.spellName}  {compiled.analysis.statusLabel}{fusionTag}  (-{Mathf.CeilToInt(compiled.manaCost)} MP) [0ms]\n{compiled.analysis.summary}";
                spellToastText.color = compiled.analysis.GetStatusColor();
                _toastTimer = toastDurationSeconds;
            }
        }

        private void HandleCircuitSpellCast(ArcaneCircuitBlueprint bp)
        {
            SetIdleMicLabel();

            if (spellToastText != null && bp != null)
            {
                string fusionTag = bp.primaryStage.reaction.isFusion ? $" [{bp.primaryStage.reaction.reactionName}]" : string.Empty;
                string line1 = $"{bp.incantation}  {bp.validation.GetSeal()}{fusionTag}  (-{Mathf.CeilToInt(bp.manaCost)} MP)";
                string line2 = bp.validation.reason;

                spellToastText.text = $"{line1}\n{line2}";
                spellToastText.color = bp.validation.GetStatusColor();
                _toastTimer = toastDurationSeconds;
            }
        }

        private void HandleSpellFailed(string message)
        {
            SetIdleMicLabel();
            if (spellToastText != null)
            {
                spellToastText.text = message;
                spellToastText.color = new Color(1f, 0.42f, 0.42f, 1f);
                _toastTimer = toastDurationSeconds;
            }
        }

        private void SetIdleMicLabel()
        {
            if (micStatusText != null)
            {
                micStatusText.text = "[Segurar RMB] Voz (Dialeto / Dicionário)  |  [G] Grimório  |  [F] Fechar Anel";
                micStatusText.color = new Color(0.85f, 0.9f, 1f, 0.92f);
            }
        }
    }
}
