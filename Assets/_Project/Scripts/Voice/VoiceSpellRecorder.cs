using System;
using System.Diagnostics;
using System.Threading.Tasks;
using MagicWorld.ArcaneCircuit;
using MagicWorld.Core;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Voice;
using MagicWorld.MagicCircle;
using MagicWorld.Spells.Cache;
using MagicWorld.WitchHatMagic;
using UnityEngine;
using UnityEngine.InputSystem;
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
using UnityEngine.Windows.Speech;
#endif

namespace MagicWorld.Voice
{
    public sealed class VoiceSpellRecorder : MonoBehaviour
    {
        [Header("Authority & Aiming")]
        [SerializeField] private MonoBehaviour spellAuthoritySource;
        [SerializeField] private Camera aimCamera;
        [SerializeField] private Transform spellSpawnPoint;
        [SerializeField] private float maxAimDistance = 40f;

        private ISpellCastAuthority _authority;
        private AtelierGlyphRepository _atelierRepository;
        private readonly ArcaneVoiceParser _dialectParser = new ArcaneVoiceParser();
        private bool _isRecording;
        private bool _finalizedDuringRecording;

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        private DictationRecognizer _dictationRecognizer;
        private bool _dictationUnavailable;
        private string _dictationFinalText;
        private string _dictationHypothesisText;
#endif

        public bool IsRecording => _isRecording;
        public bool IsVoiceInputBlocked { get; set; }
        public bool HasArmedSpell => _authority != null && _authority.HasArmedAtelierSpell;

        public void RebindToPlayer(ISpellCastAuthority authority, Camera cam, Transform spawnPoint)
        {
            _authority = authority;
            aimCamera = cam;
            spellSpawnPoint = spawnPoint;
        }

        public event Action OnRecordingStarted;
        public event Action<MagicWorld.Magic.Core.SpellBlueprint> OnDialectBlueprintUpdated;
        public event Action<MagicWorld.Magic.Core.SpellBlueprint> OnDialectSpellFinalized;
        public event Action<CompiledSpellGraph, bool> OnAtelierGraphCast;
        public event Action<CompiledCircleSpell> OnMagicCircleCast;
        public event Action<ArcaneCircuitBlueprint> OnCircuitSpellCast;
        public event Action<string> OnSpellFailed;

        public ArcaneVoiceParser DialectParser => _dialectParser;

        private void Awake()
        {
            _authority = spellAuthoritySource as ISpellCastAuthority ?? GetComponent<ISpellCastAuthority>();
            if (aimCamera == null) aimCamera = GetComponentInChildren<Camera>();
            _atelierRepository = new AtelierGlyphRepository();
            _dialectParser.OnBlueprintUpdated += bp => OnDialectBlueprintUpdated?.Invoke(bp);
            _dialectParser.OnSpellFinalized += bp =>
            {
                _finalizedDuringRecording = true;
                OnDialectSpellFinalized?.Invoke(bp);
            };
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            // Tecla V removida — Push-to-Talk agora é exclusivo no RMB via VoiceSpellController
            if (!IsVoiceInputBlocked && kb.fKey.wasPressedThisFrame)
            {
                TryReleaseArmedSpell();
            }
        }

        private void OnDisable()
        {
            StopDictationQuietly();
        }

        private void OnDestroy()
        {
            DisposeDictation();
        }

        public void SetSpellSpawnPoint(Transform newSpawn) => spellSpawnPoint = newSpawn;

        public void ReloadRepository()
        {
            _atelierRepository = new AtelierGlyphRepository();
        }

        public bool CastAtelierBlueprint(AtelierSpellBlueprint blueprint)
        {
            if (_authority == null || blueprint == null)
            {
                OnSpellFailed?.Invoke("Autoridade ou glifo invalido.");
                return false;
            }

            Stopwatch sw = Stopwatch.StartNew();
            Vector3 origin = spellSpawnPoint != null ? spellSpawnPoint.position : transform.position + Vector3.up * 1.4f;
            Vector3 aimPoint = ResolveAimPoint();
            Vector3 direction = (aimPoint - origin).normalized;

            bool ok = _authority.ExecuteAtelierGraph(
                blueprint,
                spellSpawnPoint,
                origin,
                direction,
                aimPoint,
                out CompiledSpellGraph graph,
                out bool wasArmed,
                out string errorMessage);
            sw.Stop();

            if (!ok)
            {
                OnSpellFailed?.Invoke(string.IsNullOrEmpty(errorMessage) ? "Falha ao conjurar circuito." : errorMessage);
                return false;
            }

            string modeTag = wasArmed ? "[ARMADO]" : graph.stabilityLabel;
            UnityEngine.Debug.Log(
                $"[AtelierGraph 0ms] \"{blueprint.spellName}\" {modeTag} ({graph.steps.Count} etapa(s), {sw.Elapsed.TotalMilliseconds:0.0}ms)");
            OnAtelierGraphCast?.Invoke(graph, wasArmed);
            return true;
        }

        public bool TryReleaseArmedSpell()
        {
            if (_authority == null || !_authority.HasArmedAtelierSpell)
            {
                return false;
            }

            Stopwatch sw = Stopwatch.StartNew();
            Vector3 origin = spellSpawnPoint != null ? spellSpawnPoint.position : transform.position + Vector3.up * 1.4f;
            Vector3 aimPoint = ResolveAimPoint();
            Vector3 direction = (aimPoint - origin).normalized;

            bool ok = _authority.ReleaseArmedAtelierGraph(origin, direction, aimPoint, out CompiledSpellGraph graph, out string errorMessage);
            sw.Stop();

            if (!ok)
            {
                OnSpellFailed?.Invoke(string.IsNullOrEmpty(errorMessage) ? "Falha ao fechar anel." : errorMessage);
                return false;
            }

            UnityEngine.Debug.Log(
                $"[AtelierGraph Claudo 0ms] \"{graph.spellName}\" FECHADO e disparado! ({sw.Elapsed.TotalMilliseconds:0.0}ms)");
            OnAtelierGraphCast?.Invoke(graph, false);
            return true;
        }

        public bool CastCircleBlueprint(MagicCircleBlueprint blueprint)
        {
            if (_authority == null || blueprint == null)
            {
                OnSpellFailed?.Invoke("Autoridade ou circulo invalido.");
                return false;
            }

            Stopwatch sw = Stopwatch.StartNew();
            Vector3 origin = spellSpawnPoint != null ? spellSpawnPoint.position : transform.position + Vector3.up * 1.4f;
            Vector3 aimPoint = ResolveAimPoint();
            Vector3 direction = (aimPoint - origin).normalized;

            bool ok = _authority.ExecuteMagicCircle(blueprint, origin, direction, aimPoint, out CompiledCircleSpell compiled, out string errorMessage);
            sw.Stop();

            if (!ok)
            {
                OnSpellFailed?.Invoke(string.IsNullOrEmpty(errorMessage) ? "Falha ao conjurar circulo." : errorMessage);
                return false;
            }

            UnityEngine.Debug.Log(
                $"[MagicCircle 0ms] \"{blueprint.spellName}\" {compiled.analysis.statusLabel} ({sw.Elapsed.TotalMilliseconds:0.0}ms) — {compiled.analysis.summary}");
            OnMagicCircleCast?.Invoke(compiled);
            return true;
        }

        public bool SubmitTextPhrase(string phrase)
        {
            if (string.IsNullOrWhiteSpace(phrase))
            {
                OnSpellFailed?.Invoke("Frase vazia.");
                return false;
            }

            string normalized = SpellPhraseNormalizer.Normalize(phrase);

            // 0. Palavra de fechamento de anel armado ("Claudo" / "fechar") -> 0ms!
            if (normalized == "claudo" || normalized == "claud" || normalized == "claudio" || normalized == "fechar" || normalized == "fechar anel")
            {
                if (TryReleaseArmedSpell()) return true;
                OnSpellFailed?.Invoke("Nenhum circulo aberto armado no cajado.");
                return false;
            }

            // 1. Prioridade absoluta (0ms): buscar blueprint salvo no Grimório pelo nome/trigger!
            if (_atelierRepository != null && _atelierRepository.TryGetEntryByTrigger(phrase, out AtelierGrimoireEntry savedEntry))
            {
                return CastAtelierBlueprint(savedEntry.blueprint);
            }

            // 2. Fallback: interpretar como circuito falado diretamente
            ArcaneCircuitBlueprint bp = CircuitGrammarParser.Parse(phrase);
            if (bp.IsEmpty)
            {
                OnSpellFailed?.Invoke($"Circulo \"{phrase}\" nao encontrado no Grimorio [G].");
                return false;
            }

            if (_authority == null)
            {
                OnSpellFailed?.Invoke("Autoridade de magias nao encontrada.");
                return false;
            }

            Vector3 origin = spellSpawnPoint != null ? spellSpawnPoint.position : transform.position + Vector3.up * 1.4f;
            Vector3 aimPoint = ResolveAimPoint();
            Vector3 direction = (aimPoint - origin).normalized;

            if (!_authority.ExecuteCircuitSpell(bp, origin, direction, aimPoint, out string err))
            {
                OnSpellFailed?.Invoke(string.IsNullOrEmpty(err) ? "Falha ao conjurar." : err);
                return false;
            }

            OnCircuitSpellCast?.Invoke(bp);
            return true;
        }

        private void StartPushToTalk()
        {
            if (IsVoiceInputBlocked || _isRecording) return;

            _dialectParser.ResetDraft();
            _finalizedDuringRecording = false;

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            if (!_dictationUnavailable && TryStartWindowsDictation())
            {
                _isRecording = true;
                OnRecordingStarted?.Invoke();
                return;
            }
#endif

            OnSpellFailed?.Invoke("DictationRecognizer indisponivel. Use o Grimório [G].");
        }

        private async void StopPushToTalk()
        {
            if (!_isRecording) return;
            _isRecording = false;

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            string transcript = await StopWindowsDictationAndCollectTextAsync();
            if (_finalizedDuringRecording) return;

            if (string.IsNullOrWhiteSpace(transcript))
            {
                OnSpellFailed?.Invoke("Nenhuma fala detectada.");
                return;
            }

            if (_dialectParser.ProcessTranscript(transcript, finalizeIfTriggered: false) && _dialectParser.HasRecognizedWords)
            {
                _dialectParser.FinalizeDraft();
                return;
            }

            SubmitTextPhrase(transcript);
#else
            await Task.CompletedTask;
#endif
        }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        private bool TryStartWindowsDictation()
        {
            try
            {
                if (_dictationRecognizer == null)
                {
                    _dictationRecognizer = new DictationRecognizer(ConfidenceLevel.Low);
                    _dictationRecognizer.AutoSilenceTimeoutSeconds = 5f;
                    _dictationRecognizer.InitialSilenceTimeoutSeconds = 5f;
                    _dictationRecognizer.DictationResult += HandleDictationResult;
                    _dictationRecognizer.DictationHypothesis += HandleDictationHypothesis;
                    _dictationRecognizer.DictationError += HandleDictationError;
                }

                _dictationFinalText = string.Empty;
                _dictationHypothesisText = string.Empty;

                if (_dictationRecognizer.Status != SpeechSystemStatus.Running) _dictationRecognizer.Start();
                return _dictationRecognizer.Status == SpeechSystemStatus.Running;
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning($"[VoiceSpellRecorder] DictationRecognizer error: {ex.Message}");
                _dictationUnavailable = true;
                DisposeDictation();
                return false;
            }
        }

        private async Task<string> StopWindowsDictationAndCollectTextAsync()
        {
            if (_dictationRecognizer == null) return string.Empty;

            float waited = 0f;
            while (string.IsNullOrWhiteSpace(_dictationFinalText) && waited < 0.30f)
            {
                await Task.Delay(30);
                waited += 0.03f;
            }

            if (_dictationRecognizer.Status == SpeechSystemStatus.Running) _dictationRecognizer.Stop();

            return !string.IsNullOrWhiteSpace(_dictationFinalText)
                ? _dictationFinalText.Trim()
                : (_dictationHypothesisText ?? string.Empty).Trim();
        }

        private void HandleDictationResult(string text, ConfidenceLevel confidence)
        {
            if (!string.IsNullOrWhiteSpace(text))
            {
                _dictationFinalText = string.IsNullOrEmpty(_dictationFinalText) ? text : $"{_dictationFinalText} {text}";
                _dialectParser.ProcessTranscript(_dictationFinalText, finalizeIfTriggered: true);
            }
        }

        private void HandleDictationHypothesis(string text)
        {
            if (!string.IsNullOrWhiteSpace(text))
            {
                _dictationHypothesisText = text;
                string combined = string.IsNullOrEmpty(_dictationFinalText) ? text : $"{_dictationFinalText} {text}";
                _dialectParser.ProcessTranscript(combined, finalizeIfTriggered: false);
            }
        }

        private void HandleDictationError(string error, int hresult)
        {
            UnityEngine.Debug.LogWarning($"[VoiceSpellRecorder] Dictation error ({hresult}): {error}");
            _dictationUnavailable = true;
        }
#endif

        private void StopDictationQuietly()
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            if (_dictationRecognizer != null && _dictationRecognizer.Status == SpeechSystemStatus.Running)
                _dictationRecognizer.Stop();
#endif
            _isRecording = false;
        }

        private void DisposeDictation()
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            if (_dictationRecognizer != null)
            {
                _dictationRecognizer.DictationResult -= HandleDictationResult;
                _dictationRecognizer.DictationHypothesis -= HandleDictationHypothesis;
                _dictationRecognizer.DictationError -= HandleDictationError;
                if (_dictationRecognizer.Status == SpeechSystemStatus.Running) _dictationRecognizer.Stop();
                _dictationRecognizer.Dispose();
                _dictationRecognizer = null;
            }
#endif
        }

        private Vector3 ResolveAimPoint()
        {
            if (aimCamera == null) return transform.position + transform.forward * 12f;

            Ray centerRay = aimCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            RaycastHit[] hits = Physics.RaycastAll(centerRay, maxAimDistance, ~0, QueryTriggerInteraction.Ignore);

            float closestDist = maxAimDistance;
            Vector3 bestPoint = centerRay.GetPoint(maxAimDistance);

            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].collider == null || hits[i].collider.transform.IsChildOf(transform)) continue;
                if (hits[i].distance < closestDist)
                {
                    closestDist = hits[i].distance;
                    bestPoint = hits[i].point;
                }
            }

            return bestPoint;
        }
    }
}
