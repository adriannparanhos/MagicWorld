using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Visuals;
using MagicWorld.Menu;
using MagicWorld.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
using UnityEngine.Windows.Speech;
#endif

namespace MagicWorld.Magic.Voice
{
    public enum VoiceNamingState
    {
        None = 0,
        WaitingKeyN = 1, // 5s exibindo "Pressione [N] para nomear esta magia... (5s)"
        TypingName = 2   // Mini-painel aberto com TMP_InputField focado (Enter salva, Esc cancela)
    }

    /// <summary>
    /// Motor de Voz Leve e Sem Travamentos (apenas KeywordRecognizer + Push-to-Talk exclusivo no RMB):
    /// - Zero DictationRecognizer e zero PhraseRecognitionSystem.Shutdown() durante o combate (0ms freeze).
    /// - Modo Combate (RMB): Prioridade 1 = Dicionário Pessoal; Prioridade 2 = Dialeto Modular em tempo real.
    /// - Nomeação Rápida ([N] em 5s): após conjurar magia modular (Voz ou Grimório), pressionar [N] abre
    ///   um mini-painel com TMP_InputField focado (sem pausar Time.timeScale), salva no SpellDictionary (JSON)
    ///   com Enter e recarrega apenas o KeywordRecognizer com o novo nome.
    /// </summary>
    public sealed class VoiceSpellController : MonoBehaviour
    {
        public static VoiceSpellController Instance { get; private set; }

        public static VoiceSpellController EnsureInstance()
        {
            if (Instance != null) return Instance;
            Instance = FindAnyObjectByType<VoiceSpellController>();
            if (Instance != null) return Instance;
            GameObject go = new GameObject("VoiceSpellController");
            Instance = go.AddComponent<VoiceSpellController>();
            return Instance;
        }

        public const float NamingWindowSeconds = 10.0f;
        public const float RmbGraceWindowSeconds = 0.8f;
        public const float WatchdogRestartCooldownSeconds = 1.0f;

        private enum VoiceCueType { MicOpen, SpellRecognized, NotRecognized }

        private ISpeechToTextProvider _voskProvider;
        private AudioClip _micClip;
        private string _micDeviceName;
        private int _lastMicSamplePos;
        private float _micPollTimer;
        private float[] _micFloatBuf;
        private string _liveVoskTranscript = string.Empty;

        // Áudio procedural de feedback (Mic aberto / Magia reconhecida / Não reconhecido)
        private AudioSource _cueAudioSource;
        private static AudioClip _micOpenCueClip;
        private static AudioClip _spellRecognizedCueClip;
        private static AudioClip _notRecognizedCueClip;

        private readonly ArcaneVoiceParser _dialectParser = new ArcaneVoiceParser();
        private readonly List<string> _recognizedWordsThisHold = new List<string>();

        private bool _isHoldingRmb;
        private float _lastRmbHeldTime = -99f;
        private bool _pendingPostGraceReset;
        private bool _castCompletedDuringHold;
        private VoiceNamingState _namingState = VoiceNamingState.None;
        private float _namingTimer;
        private SpellBlueprint _pendingSpellToName;

        private float _toastTimer;
        private string _toastMessage = string.Empty;
        private Color _toastColor = Color.white;

        // Watchdog de auto-recuperação
        private bool _watchdogNeedsRestart;
        private float _nextWatchdogRestartTime;
        private bool _subscribedToSpeechSystem;

        // Diagnóstico em tempo real + dirty flags para 0 alocações de string por frame
        private string _detectedMicName = "NENHUM MICROFONE DETECTADO";
        private string _lastHeardText = "(aguardando fala...)";
        private string _lastHeardConfidence = "-";
        private string _lastDecisionReason = "Aguardando comando (Segure RMB)";
        private int _lastDebugHash;
        private int _lastMicHash;
        private int _lastNamingSecs = -1;

        // UI Overlay leve (ScreenSpaceOverlay)
        private GameObject _voiceStatusBarRoot;
        private TMP_Text _micStatusText;
        private TMP_Text _toastText;
        private TMP_Text _debugPanelText;
        private GameObject _namingBanner;
        private TMP_Text _namingBannerText;
        private Image _namingProgressFill;
        private GameObject _crosshairMicRoot;
        private Image _crosshairMicDot;
        private TMP_Text _crosshairMicText;
        private GameObject _namingModalPanel;
        private TMP_InputField _namingInputField;

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        private KeywordRecognizer _keywordRecognizer;
        private bool _speechUnavailable;
#endif

        public bool IsHoldingRmb => _isHoldingRmb;
        public bool IsKeywordRecognizerRunning
        {
            get
            {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
                return _keywordRecognizer != null && _keywordRecognizer.IsRunning;
#else
                return false;
#endif
            }
        }
        public string SpeechSystemStatusName
        {
            get
            {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
                return PhraseRecognitionSystem.Status.ToString();
#else
                return "Unsupported";
#endif
            }
        }
        public string DetectedMicrophone => _detectedMicName;
        public string LastHeardText => _lastHeardText;
        public string LastDecisionReason => _lastDecisionReason;
        public VoiceNamingState NamingState => _namingState;
        public float NamingTimeRemaining => _namingTimer;
        public string NamingPromptText => _namingBannerText != null ? _namingBannerText.text : string.Empty;
        public bool IsNamingPromptVisible => _namingBanner != null && _namingBanner.activeSelf;
        public bool IsNamingModalOpen => _namingModalPanel != null && _namingModalPanel.activeSelf;
        public string MicStatusText => _micStatusText != null ? _micStatusText.text : string.Empty;
        public int LoadedKeywordCount { get; private set; }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            _ = SpellDictionary.Shared;
            SpellDictionary.OnDictionaryChanged += HandleDictionaryChanged;

            InitializeVoskProvider();
            SubscribeSpeechWatchdog();
            RefreshDetectedMicrophones();
            BuildHudOverlay();
            ReloadKeywordRecognizer();
        }

        private void InitializeVoskProvider()
        {
            _voskProvider = new VoskSpeechProvider();
            string modelPath = System.IO.Path.Combine(Application.streamingAssetsPath, VoskSpeechProvider.DefaultModelRelativePath);
            _voskProvider.InitializeAsync(modelPath, SpellDictionary.Shared.BuildVoskGrammarJson());
        }

        private void StartMicrophoneCaptureIfNeeded()
        {
            if (_micClip != null && Microphone.IsRecording(_micDeviceName)) return;
            if (Microphone.devices == null || Microphone.devices.Length == 0) return;
            _micDeviceName = null;
            _micClip = Microphone.Start(_micDeviceName, true, 10, VoskSpeechProvider.SampleRate);
            _lastMicSamplePos = 0;
        }

        private void StopMicrophoneCapture()
        {
            if (_micClip != null)
            {
                if (Microphone.IsRecording(_micDeviceName)) Microphone.End(_micDeviceName);
                _micClip = null;
            }
        }

        private void PumpVoskMicrophoneAndTranscripts()
        {
            if (_voskProvider == null || !_voskProvider.IsReady) return;

            // 1. Captura de microfone em blocos curtos (~0.06s) -> PCM 16-bit -> fila thread-safe do Vosk
            if (_isHoldingRmb && _voskProvider.IsListening)
            {
                StartMicrophoneCaptureIfNeeded();
                _micPollTimer += Time.unscaledDeltaTime;
                if (_micClip != null && _micPollTimer >= 0.06f)
                {
                    _micPollTimer = 0f;
                    int currentPos = Microphone.GetPosition(_micDeviceName);
                    if (currentPos >= 0 && currentPos != _lastMicSamplePos)
                    {
                        int totalSamples = _micClip.samples;
                        int sampleCount = currentPos > _lastMicSamplePos
                            ? (currentPos - _lastMicSamplePos)
                            : (totalSamples - _lastMicSamplePos + currentPos);

                        if (sampleCount > 0 && sampleCount <= totalSamples)
                        {
                            if (_micFloatBuf == null || _micFloatBuf.Length < sampleCount)
                                _micFloatBuf = new float[sampleCount];

                            int firstChunk = Mathf.Min(sampleCount, totalSamples - _lastMicSamplePos);
                            _micClip.GetData(_micFloatBuf, _lastMicSamplePos);
                            short[] pcm = new short[sampleCount];
                            for (int i = 0; i < firstChunk; i++)
                                pcm[i] = (short)Mathf.Clamp(_micFloatBuf[i] * 32767f, short.MinValue, short.MaxValue);

                            if (firstChunk < sampleCount)
                            {
                                int remain = sampleCount - firstChunk;
                                float[] wrapBuf = new float[remain];
                                _micClip.GetData(wrapBuf, 0);
                                for (int i = 0; i < remain; i++)
                                    pcm[firstChunk + i] = (short)Mathf.Clamp(wrapBuf[i] * 32767f, short.MinValue, short.MaxValue);
                            }

                            _lastMicSamplePos = currentPos;
                            _voskProvider.PushAudioSamples(pcm);
                        }
                    }
                }
            }

            // 2. Consome transcrições (PartialResult instantâneo + FinalResult com Levenshtein) na Main Thread
            while (_voskProvider.TryDequeueTranscript(out SpeechTranscriptResult tr))
            {
                string norm = SpellDictionary.NormalizeKey(tr.Text);
                if (!string.IsNullOrEmpty(norm))
                {
                    _liveVoskTranscript = norm;
                    _lastHeardText = norm;
                }

                if (_castCompletedDuringHold) continue;

                // Disparo instantâneo via PartialResult (match exato, sem esperar silêncio!)
                if (!tr.IsFinal)
                {
                    if (SpellDictionary.Shared.TryFindSpellFuzzy(norm, out string matchedName, out SpellBlueprint bp, allowFuzzy: false))
                    {
                        ExecuteVoskMatchedSpell(matchedName, bp);
                    }
                }
                else
                {
                    // FinalResult: aceita match exato OU fuzzy por Distância de Levenshtein (>= 75% ou dist <= 2)
                    if (SpellDictionary.Shared.TryFindSpellFuzzy(norm, out string matchedName, out SpellBlueprint bp, allowFuzzy: true))
                    {
                        ExecuteVoskMatchedSpell(matchedName, bp);
                    }
                    else if (!string.IsNullOrEmpty(norm))
                    {
                        PlayVoiceCue(VoiceCueType.NotRecognized);
                        ShowToast($"Não reconhecido: \"{norm}\"", new Color(1f, 0.45f, 0.45f), 1.6f);
                    }
                }
            }
        }

        private void ExecuteVoskMatchedSpell(string matchedName, SpellBlueprint bp)
        {
            _castCompletedDuringHold = true;
            _voskProvider?.StopListening();
            bool isDoom = bp != null && bp.IsDoomForbidden();
            if (!isDoom)
            {
                PlayVoiceCue(VoiceCueType.SpellRecognized);
                ShowToast($"Voz: {matchedName.ToUpperInvariant()}!", new Color(0.28f, 0.96f, 0.68f), 1.8f);
            }
            CastBlueprintThroughNetwork(bp, out _);
        }

        private void PlayVoiceCue(VoiceCueType cue)
        {
            if (_cueAudioSource == null)
            {
                _cueAudioSource = gameObject.AddComponent<AudioSource>();
                _cueAudioSource.spatialBlend = 0f;
                _cueAudioSource.playOnAwake = false;
            }
            AudioClip clip = GetVoiceCueClip(cue);
            if (clip != null) _cueAudioSource.PlayOneShot(clip, 0.72f);
        }

        private static AudioClip GetVoiceCueClip(VoiceCueType cue)
        {
            if (cue == VoiceCueType.MicOpen && _micOpenCueClip != null) return _micOpenCueClip;
            if (cue == VoiceCueType.SpellRecognized && _spellRecognizedCueClip != null) return _spellRecognizedCueClip;
            if (cue == VoiceCueType.NotRecognized && _notRecognizedCueClip != null) return _notRecognizedCueClip;

            const int sr = 44100;
            float dur = cue == VoiceCueType.SpellRecognized ? 0.16f : (cue == VoiceCueType.NotRecognized ? 0.14f : 0.07f);
            int len = Mathf.RoundToInt(sr * dur);
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)sr;
                float u = t / dur;
                float env = Mathf.Sin(u * Mathf.PI) * Mathf.Exp(-u * 2.2f);
                if (cue == VoiceCueType.MicOpen)
                {
                    float f = Mathf.Lerp(820f, 1180f, u);
                    data[i] = Mathf.Sin(2f * Mathf.PI * f * t) * 0.45f * env;
                }
                else if (cue == VoiceCueType.SpellRecognized)
                {
                    float s1 = Mathf.Sin(2f * Mathf.PI * 880f * t) * 0.42f;
                    float s2 = Mathf.Sin(2f * Mathf.PI * 1320f * t) * 0.35f;
                    float s3 = Mathf.Sin(2f * Mathf.PI * 1760f * t) * 0.23f;
                    data[i] = (s1 + s2 + s3) * env;
                }
                else
                {
                    float f = Mathf.Lerp(210f, 125f, u);
                    data[i] = Mathf.Sin(2f * Mathf.PI * f * t) * 0.55f * env;
                }
            }

            AudioClip clip = AudioClip.Create($"VoiceCue_{cue}", len, 1, sr, false);
            clip.SetData(data, 0);
            if (cue == VoiceCueType.MicOpen) _micOpenCueClip = clip;
            else if (cue == VoiceCueType.SpellRecognized) _spellRecognizedCueClip = clip;
            else _notRecognizedCueClip = clip;
            return clip;
        }

        private void RefreshDetectedMicrophones()
        {
            string[] devices = Microphone.devices;
            if (devices != null && devices.Length > 0)
            {
                _detectedMicName = devices[0];
                Debug.Log($"[VoiceDebug] Microfones detectados ({devices.Length}): {string.Join(" | ", devices)}");
            }
            else
            {
                _detectedMicName = "NENHUM MICROFONE DETECTADO";
                Debug.LogWarning("[VoiceDebug] NENHUM MICROFONE DETECTADO em Microphone.devices!");
            }
        }

        private void OnDestroy()
        {
            SpellDictionary.OnDictionaryChanged -= HandleDictionaryChanged;
            UnsubscribeSpeechWatchdog();
            StopAndDisposeKeywordRecognizer();
            if (Instance == this) Instance = null;
        }

        private void OnDisable()
        {
            UnsubscribeSpeechWatchdog();
            StopAndDisposeKeywordRecognizer();
            StopMicrophoneCapture();
            _voskProvider?.Dispose();
        }

        private void OnEnable()
        {
            SubscribeSpeechWatchdog();
        }

        private void SubscribeSpeechWatchdog()
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            if (_subscribedToSpeechSystem) return;
            _subscribedToSpeechSystem = true;
            PhraseRecognitionSystem.OnStatusChanged += HandleSpeechSystemStatusChanged;
            PhraseRecognitionSystem.OnError += HandleSpeechSystemError;
#endif
        }

        private void UnsubscribeSpeechWatchdog()
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            if (!_subscribedToSpeechSystem) return;
            _subscribedToSpeechSystem = false;
            PhraseRecognitionSystem.OnStatusChanged -= HandleSpeechSystemStatusChanged;
            PhraseRecognitionSystem.OnError -= HandleSpeechSystemError;
#endif
        }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        private void HandleSpeechSystemStatusChanged(SpeechSystemStatus status)
        {
            Debug.Log($"[VoiceWatchdog] PhraseRecognitionSystem.Status alterado para: {status}");
            if (status == SpeechSystemStatus.Stopped || status == SpeechSystemStatus.Failed)
            {
                _lastDecisionReason = $"Watchdog: Status={status} (reiniciando...)";
                _watchdogNeedsRestart = true;
                _nextWatchdogRestartTime = Mathf.Max(_nextWatchdogRestartTime, Time.unscaledTime + WatchdogRestartCooldownSeconds);
            }
        }

        private void HandleSpeechSystemError(SpeechError errorCode)
        {
            Debug.LogWarning($"[VoiceWatchdog] PhraseRecognitionSystem.OnError: {errorCode}. Agendando reinício automático...");
            _lastDecisionReason = $"Watchdog Erro: {errorCode} (reiniciando...)";
            _watchdogNeedsRestart = true;
            _nextWatchdogRestartTime = Mathf.Max(_nextWatchdogRestartTime, Time.unscaledTime + WatchdogRestartCooldownSeconds);
        }
#endif

        private void HandleDictionaryChanged()
        {
            ReloadKeywordRecognizer();
            _voskProvider?.UpdateGrammar(SpellDictionary.Shared.BuildVoskGrammarJson());
        }

        private void Update()
        {
            UpdateSpeechWatchdog();
            UpdatePostGraceBufferReset();
            UpdateToastTimer();
            UpdateNamingFlow();
            UpdateRmbPushToTalk();
            PumpVoskMicrophoneAndTranscripts();
            RefreshHudDisplay();
        }

        private void UpdateSpeechWatchdog()
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            if (_speechUnavailable) return;

            bool systemDown = PhraseRecognitionSystem.Status != SpeechSystemStatus.Running;
            if ((_watchdogNeedsRestart || systemDown) && Time.unscaledTime >= _nextWatchdogRestartTime)
            {
                _watchdogNeedsRestart = false;
                _nextWatchdogRestartTime = Time.unscaledTime + WatchdogRestartCooldownSeconds;
                try
                {
                    Debug.Log($"[VoiceWatchdog] Reiniciando PhraseRecognitionSystem (Status atual={PhraseRecognitionSystem.Status})...");
                    PhraseRecognitionSystem.Restart();
                    EnsureKeywordRecognizerRunning();
                    if (PhraseRecognitionSystem.Status == SpeechSystemStatus.Running)
                        _lastDecisionReason = "Watchdog: Motor recuperado (Running)";
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[VoiceWatchdog] Falha ao reiniciar PhraseRecognitionSystem: {ex.Message}");
                }
            }
#endif
        }

        private void UpdatePostGraceBufferReset()
        {
            if (!_pendingPostGraceReset || _isHoldingRmb) return;
            if (Time.time - _lastRmbHeldTime > RmbGraceWindowSeconds)
            {
                _pendingPostGraceReset = false;
                _recognizedWordsThisHold.Clear();
                _dialectParser.ResetDraft();
                ClearLiveSculpt();
            }
        }

        // ==================== JANELA DE NOMEAÇÃO 5s (VOZ MODULAR OU GRIMÓRIO) ====================
        public void NotifyGrimoireSpellCast(SpellBlueprint castBlueprint)
        {
            StartNamingPromptWindow(castBlueprint);
        }

        public void StartNamingPromptWindow(SpellBlueprint castBlueprint)
        {
            if (castBlueprint == null || castBlueprint.IsEmpty) return;
            if (_namingState == VoiceNamingState.TypingName) return;

            _pendingSpellToName = castBlueprint.Clone();
            _pendingSpellToName.Sanitize();
            _namingState = VoiceNamingState.WaitingKeyN;
            _namingTimer = NamingWindowSeconds;
            RefreshHudDisplay();
        }

        public void OpenNamingModal()
        {
            if (_pendingSpellToName == null) return;
            if (_isHoldingRmb) ReleaseRmb();

            _namingState = VoiceNamingState.TypingName;
            _namingTimer = 0f;

            if (_namingBanner != null) _namingBanner.SetActive(false);
            if (_namingModalPanel != null) _namingModalPanel.SetActive(true);

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (_namingInputField != null)
            {
                _namingInputField.text = string.Empty;
                if (EventSystem.current != null)
                    EventSystem.current.SetSelectedGameObject(_namingInputField.gameObject);
                _namingInputField.ActivateInputField();
                _namingInputField.Select();
                StartCoroutine(FocusNamingInputNextFrame());
            }

            RefreshHudDisplay();
        }

        private System.Collections.IEnumerator FocusNamingInputNextFrame()
        {
            yield return null;
            if (_namingState == VoiceNamingState.TypingName && _namingInputField != null)
            {
                if (EventSystem.current != null)
                    EventSystem.current.SetSelectedGameObject(_namingInputField.gameObject);
                _namingInputField.ActivateInputField();
                _namingInputField.Select();
            }
        }

        public bool SubmitNamingInput(string typedName = null)
        {
            if (_namingState != VoiceNamingState.TypingName) return false;
            string raw = typedName ?? (_namingInputField != null ? _namingInputField.text : string.Empty);
            string clean = SpellDictionary.CleanDisplayName(raw);

            bool saved = false;
            if (!string.IsNullOrEmpty(clean) && _pendingSpellToName != null)
            {
                saved = SpellDictionary.Shared.SaveSpell(clean, _pendingSpellToName);
                if (saved)
                {
                    ShowToast($"✦ Magia salva como: \"{clean}\"", new Color(0.35f, 0.98f, 0.62f), 3.4f);
                }
            }

            CloseNamingModalAndRestoreControl();
            return saved;
        }

        public void CancelNamingModal()
        {
            CloseNamingModalAndRestoreControl();
        }

        private void CloseNamingModalAndRestoreControl()
        {
            _namingState = VoiceNamingState.None;
            _namingTimer = 0f;
            _pendingSpellToName = null;

            if (_namingModalPanel != null) _namingModalPanel.SetActive(false);
            if (_namingBanner != null) _namingBanner.SetActive(false);

            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(null);

            if (NetworkMatchManager.Instance == null || !NetworkMatchManager.Instance.IsMatchEnded)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                NetworkMagePlayer.LocalPlayer?.RestoreControlFromUI(0.15f);
            }

            RefreshHudDisplay();
        }

        private void UpdateNamingFlow()
        {
            if (_namingState == VoiceNamingState.None) return;

            Keyboard kb = Keyboard.current;

            if (_namingState == VoiceNamingState.WaitingKeyN)
            {
                if (kb != null && kb.nKey.wasPressedThisFrame)
                {
                    OpenNamingModal();
                    return;
                }

                _namingTimer -= Time.deltaTime;
                if (_namingTimer <= 0f)
                {
                    _namingState = VoiceNamingState.None;
                    _pendingSpellToName = null;
                }
                return;
            }

            if (_namingState == VoiceNamingState.TypingName && kb != null)
            {
                if (kb.escapeKey.wasPressedThisFrame)
                {
                    CancelNamingModal();
                }
                else if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)
                {
                    SubmitNamingInput();
                }
            }
        }

        private void UpdateRmbPushToTalk()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return;

            bool grimOpen = MagicWorld.Magic.UI.GrimoirePageController.Instance != null &&
                            MagicWorld.Magic.UI.GrimoirePageController.Instance.IsOpen;
            bool uiBlocking = _namingState == VoiceNamingState.TypingName ||
                              grimOpen ||
                              Cursor.lockState != CursorLockMode.Locked ||
                              (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null);
            bool matchEnded = NetworkMatchManager.Instance != null && NetworkMatchManager.Instance.IsMatchEnded;
            if (uiBlocking || matchEnded)
            {
                if (_isHoldingRmb) ReleaseRmb();
                return;
            }

            if (mouse.rightButton.wasPressedThisFrame)
            {
                BeginRmbHold();
            }
            else if (mouse.rightButton.isPressed)
            {
                _lastRmbHeldTime = Time.time;
                if (!_isHoldingRmb) BeginRmbHold();
            }
            else if (_isHoldingRmb && mouse.rightButton.wasReleasedThisFrame)
            {
                _lastRmbHeldTime = Time.time;
                ReleaseRmb();
            }
        }

        public void BeginRmbHold()
        {
            if (_isHoldingRmb || _namingState == VoiceNamingState.TypingName) return;
            _isHoldingRmb = true;
            _pendingPostGraceReset = false;
            _lastRmbHeldTime = Time.time;
            _castCompletedDuringHold = false;
            _recognizedWordsThisHold.Clear();
            _liveVoskTranscript = string.Empty;
            _dialectParser.ResetDraft();
            _lastDecisionReason = "Escutando RMB...";
            PlayVoiceCue(VoiceCueType.MicOpen);
            if (_voskProvider != null && _voskProvider.IsReady)
            {
                _voskProvider.StartListening();
            }
            EnsureKeywordRecognizerRunning();
        }

        public void ReleaseRmb()
        {
            if (!_isHoldingRmb) return;
            _isHoldingRmb = false;
            _lastRmbHeldTime = Time.time;

            if (_voskProvider != null && _voskProvider.IsReady)
            {
                _voskProvider.StopListening();
            }

            if (!_castCompletedDuringHold && _dialectParser.HasRecognizedWords)
            {
                SpellBlueprint finalized = _dialectParser.FinalizeDraft();
                if (finalized != null && !finalized.IsEmpty)
                {
                    CastVoiceModularSpell(finalized);
                }
            }

            // Mantém limpeza garantida após a janela de tolerância de 0.8s para nunca travar em etapa parcial
            _pendingPostGraceReset = true;
            ClearLiveSculpt();
        }

        private void UpdateToastTimer()
        {
            if (_toastTimer > 0f)
            {
                _toastTimer -= Time.deltaTime;
                if (_toastTimer <= 0f) _toastMessage = string.Empty;
            }
        }

        private void ShowToast(string msg, Color color, float duration = 3.2f)
        {
            _toastMessage = msg;
            _toastColor = color;
            _toastTimer = duration;
        }

        // ==================== KEYWORD RECOGNIZER (SEM DICTATION / SEM SHUTDOWN) ====================
        public void ReloadKeywordRecognizer()
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            if (_speechUnavailable) return;

            try
            {
                StopAndDisposeKeywordRecognizer();

                string[] keywords = BuildSanitizedKeywordArray();
                LoadedKeywordCount = keywords.Length;
                if (keywords.Length == 0)
                {
                    Debug.LogWarning("[VoiceDebug] Nenhuma keyword válida após sanitização — abortando criação do KeywordRecognizer.");
                    return;
                }

                _keywordRecognizer = new KeywordRecognizer(keywords, ConfidenceLevel.Low);
                _keywordRecognizer.OnPhraseRecognized += OnKeywordRecognized;
                _keywordRecognizer.Start();

                if (PhraseRecognitionSystem.Status != SpeechSystemStatus.Running)
                {
                    PhraseRecognitionSystem.Restart();
                }

                List<string> savedNames = SpellDictionary.Shared.GetAllSpellNames();
                string dictList = savedNames.Count > 0 ? string.Join(", ", savedNames) : "(vazio)";
                Debug.Log($"[VoiceDebug] KeywordRecognizer recarregado | Sys={PhraseRecognitionSystem.Status} | IsRunning={_keywordRecognizer.IsRunning} | Keywords={LoadedKeywordCount} | Mic='{_detectedMicName}' | Dicionario({savedNames.Count})=[{dictList}]");
            }
            catch (Exception ex)
            {
                _speechUnavailable = true;
                _lastDecisionReason = $"Erro Speech: {ex.Message}";
                Debug.LogWarning($"[VoiceSpellController] KeywordRecognizer indisponível neste dispositivo: {ex.Message}");
            }
#endif
        }

        private void EnsureKeywordRecognizerRunning()
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            if (_speechUnavailable) return;
            if (_keywordRecognizer == null)
            {
                ReloadKeywordRecognizer();
                return;
            }
            try
            {
                if (!_keywordRecognizer.IsRunning)
                    _keywordRecognizer.Start();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[VoiceSpellController] Falha ao iniciar KeywordRecognizer: {ex.Message}");
            }
#endif
        }

        private void StopAndDisposeKeywordRecognizer()
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            if (_keywordRecognizer != null)
            {
                try
                {
                    _keywordRecognizer.OnPhraseRecognized -= OnKeywordRecognized;
                    if (_keywordRecognizer.IsRunning) _keywordRecognizer.Stop();
                    _keywordRecognizer.Dispose();
                }
                catch { }
                _keywordRecognizer = null;
            }
#endif
        }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        private void OnKeywordRecognized(PhraseRecognizedEventArgs args)
        {
            string heard = string.IsNullOrWhiteSpace(args.text) ? string.Empty : args.text.Trim();
            _lastHeardText = heard;
            _lastHeardConfidence = args.confidence.ToString();
            Debug.Log($"[VoiceDebug] [VOZ OUVIU]: \"{heard}\" ({args.confidence}) | HoldingRMB={_isHoldingRmb} | DeltaRMB={(Time.time - _lastRmbHeldTime):0.00}s");

            if (string.IsNullOrEmpty(heard)) return;

            if (_namingState == VoiceNamingState.TypingName)
            {
                _lastDecisionReason = "Ignorado: painel de nomeacao aberto";
                Debug.Log($"[VoiceDebug] Ignorado: painel de nomeação aberto para \"{heard}\".");
                return;
            }

            // Grace Window de 0.8s ao soltar o RMB para compensar latência do Windows Speech
            bool withinRmbGrace = _isHoldingRmb || (Time.time - _lastRmbHeldTime <= RmbGraceWindowSeconds);
            if (!withinRmbGrace)
            {
                _lastDecisionReason = "Ignorado: RMB nao estava ativo";
                Debug.Log($"[VoiceDebug] Ignorado: RMB não estava ativo (delta={(Time.time - _lastRmbHeldTime):0.2}s > {RmbGraceWindowSeconds:0.1}s) para \"{heard}\".");
                return;
            }

            ProcessCombatVoicePhrase(heard);
        }
#endif

        /// <summary>
        /// Processa uma frase reconhecida pelo KeywordRecognizer (Prioridade 1: Dicionário -> Prioridade 2: Dialeto Modular).
        /// </summary>
        public void ProcessCombatVoicePhrase(string phrase)
        {
            if (string.IsNullOrWhiteSpace(phrase)) return;
            string trimmed = phrase.Trim();

            // PRIORIDADE 0 — Parry Arcano / Contra-Feitiço ("Veto" / "Parry" / "Rebater")
            string quickNorm = SpellDictionary.NormalizeKey(trimmed);
            if (quickNorm == "veto" || quickNorm == "parry" || quickNorm == "rebater")
            {
                bool ok = MagicWorld.Combat.PlayerParryController.LocalInstance != null &&
                          MagicWorld.Combat.PlayerParryController.LocalInstance.TryActivateParry();
                _lastDecisionReason = ok ? "Parry Arcano (Veto) ATIVADO!" : "Parry (Veto) em cooldown ou sem MP";
                if (ok) ShowToast("✦ [VOZ] VETO — PARRY ARCANO!", new Color(1f, 0.92f, 0.35f), 1.5f);
                return;
            }

            // PRIORIDADE 0b — Magia Proibida Secreta ("Doom" / "Perdição")
            if (quickNorm == "doom" || quickNorm == "perdicao")
            {
                _castCompletedDuringHold = true;
                _isHoldingRmb = false;
                _pendingPostGraceReset = false;
                _recognizedWordsThisHold.Clear();
                _dialectParser.ResetDraft();
                ClearLiveSculpt();

                SpellBlueprint doomBp = SpellBlueprint.CreateDoomBlueprint();
                if (CastBlueprintThroughNetwork(doomBp, out string doomBlock))
                {
                    _lastDecisionReason = "MAGIA PROIBIDA: DOOM";
                }
                else
                {
                    _lastDecisionReason = doomBlock;
                    ShowToast($"✕ {doomBlock}", new Color(1f, 0.35f, 0.35f), 2.0f);
                }
                return;
            }

            // PRIORIDADE 1 — Dicionário Pessoal (limpa qualquer conjuração parcial e dispara na hora!)
            if (TryFindInDictionaryFlexible(trimmed, out string matchedName, out SpellBlueprint savedBp))
            {
                _castCompletedDuringHold = true;
                _isHoldingRmb = false;
                _pendingPostGraceReset = false;
                _recognizedWordsThisHold.Clear();
                _dialectParser.ResetDraft();
                ClearLiveSculpt();

                if (CastBlueprintThroughNetwork(savedBp, out string blockReason))
                {
                    _lastDecisionReason = $"Disparando Dicionario: \"{matchedName}\"";
                    Debug.Log($"[VoiceDebug] Disparando Blueprint do Dicionário: \"{matchedName}\" ({savedBp.PrimaryCircle.element}/{savedBp.PrimaryCircle.shape}/{savedBp.PrimaryCircle.trajectory})");
                    ShowToast($"✦ [VOZ] Conjurando: {matchedName}", new Color(0.28f, 0.92f, 1f), 3.0f);
                }
                else
                {
                    _lastDecisionReason = blockReason;
                    Debug.LogWarning($"[VoiceDebug] Bloqueado ao disparar \"{matchedName}\": {blockReason}");
                    ShowToast($"✕ {blockReason}", new Color(1f, 0.45f, 0.45f), 2.5f);
                }
                return;
            }

            // PRIORIDADE 2 — Conjuração Modular (palavras do dialeto)
            _recognizedWordsThisHold.Add(trimmed);
            string combined = string.Join(" ", _recognizedWordsThisHold);
            if (_dialectParser.ProcessTranscript(combined, finalizeIfTriggered: false))
            {
                SpellBlueprint draft = _dialectParser.CurrentDraft;
                PushLiveSculpt(draft);
                _lastDecisionReason = $"Dialeto: {combined}";

                string norm = SpellDictionary.NormalizeKey(trimmed);
                if (norm == "clavis" || norm == "claves" || norm == "fechado" || norm == "porta" || norm == "aberto" || norm == "armadilha")
                {
                    SpellBlueprint finalized = _dialectParser.FinalizeDraft();
                    _castCompletedDuringHold = true;
                    _isHoldingRmb = false;
                    ClearLiveSculpt();
                    if (finalized != null && !finalized.IsEmpty)
                    {
                        CastVoiceModularSpell(finalized);
                    }
                }
            }
            else
            {
                _lastDecisionReason = $"Nao encontrado no Dicionario: \"{trimmed}\"";
                Debug.LogWarning($"[VoiceDebug] Não encontrado no Dicionário nem no Dialeto: \"{trimmed}\"");
            }
        }

        private static bool TryFindInDictionaryFlexible(string rawPhrase, out string matchedName, out SpellBlueprint blueprint)
        {
            matchedName = rawPhrase;
            string clean = rawPhrase.Trim();
            IReadOnlyList<SpellDictionaryEntry> entries = SpellDictionary.Shared.GetAllEntries();
            for (int i = 0; i < entries.Count; i++)
            {
                if (string.Equals(entries[i].customName?.Trim(), clean, StringComparison.OrdinalIgnoreCase))
                {
                    matchedName = entries[i].customName;
                    blueprint = entries[i].blueprint.Clone();
                    blueprint.Sanitize();
                    return true;
                }
            }

            if (SpellDictionary.Shared.TryGetSpell(clean, out blueprint))
            {
                matchedName = SpellDictionary.CleanDisplayName(clean);
                return true;
            }

            blueprint = null;
            return false;
        }

        private void CastVoiceModularSpell(SpellBlueprint bp)
        {
            if (CastBlueprintThroughNetwork(bp, out string blockReason))
            {
                ResolvedElementProfile prof = ElementalFusionResolver.Resolve(bp);
                _lastDecisionReason = $"Disparando Dialeto: {prof.DialectWord}";
                Debug.Log($"[VoiceDebug] Disparando Blueprint Modular: {prof.DialectWord} ({bp.PrimaryCircle.shape}/{bp.PrimaryCircle.trajectory}/{bp.PrimaryCircle.effectMode})");
                ShowToast($"✦ [VOZ] {prof.DialectWord} ({bp.PrimaryCircle.shape}/{bp.PrimaryCircle.trajectory})", prof.PrimaryColor, 2.5f);
                StartNamingPromptWindow(bp);
            }
            else
            {
                _lastDecisionReason = blockReason;
                Debug.LogWarning($"[VoiceDebug] Bloqueado ao disparar dialeto modular: {blockReason}");
                ShowToast($"✕ {blockReason}", new Color(1f, 0.45f, 0.45f), 2.5f);
            }
        }

        private bool CastBlueprintThroughNetwork(SpellBlueprint bp, out string blockReason)
        {
            blockReason = string.Empty;
            NetworkMagePlayer local = NetworkMagePlayer.LocalPlayer ?? FindAnyObjectByType<NetworkMagePlayer>();
            if (local == null)
            {
                blockReason = "Jogador local nao encontrado";
                return false;
            }

            NetworkCombatant combatant = local.GetComponent<NetworkCombatant>();
            if (combatant != null)
            {
                if (combatant.IsDead)
                {
                    blockReason = "Jogador morto (aguarde respawn)";
                    return false;
                }
                ResolvedElementProfile prof = ElementalFusionResolver.Resolve(bp);
                if (combatant.CurrentMP < prof.ManaCost)
                {
                    blockReason = $"Sem MP suficiente ({combatant.CurrentMP:0}/{prof.ManaCost:0} MP)";
                    return false;
                }
            }

            NetworkSpellCaster caster = local.GetComponent<NetworkSpellCaster>();
            if (caster == null)
            {
                blockReason = "NetworkSpellCaster ausente";
                return false;
            }

            local.GetCrosshairAim(out Vector3 origin, out Vector3 dir, out Vector3 aimPoint, 50f);

            bool ok = caster.RequestCastModularSpell(bp, origin, dir, aimPoint);
            if (!ok) blockReason = "Bloqueado pelo NetworkSpellCaster";
            return ok;
        }

        private static void PushLiveSculpt(SpellBlueprint draft)
        {
            if (NetworkMagePlayer.LocalPlayer == null) return;
            LiveSpellSculptor sculptor = NetworkMagePlayer.LocalPlayer.GetComponent<LiveSpellSculptor>();
            if (sculptor != null) sculptor.SetDraftLocal(draft);
        }

        private static void ClearLiveSculpt()
        {
            if (NetworkMagePlayer.LocalPlayer == null) return;
            LiveSpellSculptor sculptor = NetworkMagePlayer.LocalPlayer.GetComponent<LiveSpellSculptor>();
            if (sculptor != null) sculptor.ClearSculptLocal();
        }

        private static string[] BuildSanitizedKeywordArray()
        {
            List<string> rawList = new List<string>();
            rawList.Add("doom");
            rawList.Add("perdicao");
            List<string> dialect = ArcaneVoiceParser.GetAllDialectKeywords();
            for (int i = 0; i < dialect.Count; i++)
                rawList.Add(dialect[i]);

            List<string> saved = SpellDictionary.Shared.GetAllSpellNames();
            for (int i = 0; i < saved.Count; i++)
            {
                rawList.Add(saved[i]);
                rawList.Add(SpellDictionary.NormalizeKey(saved[i]));
            }

            return rawList
                .Select(SanitizeKeywordForSpeech)
                .Where(k => !string.IsNullOrWhiteSpace(k))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        private static string SanitizeKeywordForSpeech(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return string.Empty;
            StringBuilder sb = new StringBuilder(input.Length);
            bool lastSpace = false;
            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                if (char.IsLetterOrDigit(c))
                {
                    sb.Append(c);
                    lastSpace = false;
                }
                else if (char.IsWhiteSpace(c) && !lastSpace && sb.Length > 0)
                {
                    sb.Append(' ');
                    lastSpace = true;
                }
            }
            return sb.ToString().Trim();
        }

        // ==================== UI OVERLAY ====================
        private void BuildHudOverlay()
        {
            // Oculta apenas a pílula de voz legada (NUNCA o GameObject raiz do HUD que contém LIFE/MANA!)
            MagicWorld.UI.VoiceSpellHudView legacyVoiceHud = FindAnyObjectByType<MagicWorld.UI.VoiceSpellHudView>(FindObjectsInactive.Include);
            if (legacyVoiceHud != null)
            {
                legacyVoiceHud.enabled = false;
                Transform legacyPill = legacyVoiceHud.transform.Find("VoiceStatusPill");
                if (legacyPill != null) legacyPill.gameObject.SetActive(false);
            }

            GameObject canvasGo = new GameObject("VoiceSpellHudCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            Canvas canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 68;

            CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            // Toast acima da barra inferior
            _toastText = MenuUIHelpers.CreateLabel(canvas.transform, "", 22f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold, 36f);
            RectTransform tRt = _toastText.GetComponent<RectTransform>();
            tRt.anchorMin = new Vector2(0.20f, 0.11f);
            tRt.anchorMax = new Vector2(0.80f, 0.16f);
            tRt.offsetMin = Vector2.zero;
            tRt.offsetMax = Vector2.zero;
            _toastText.raycastTarget = false;

            // Barra inferior central discreta em Vidro Arcano chanfrado
            GameObject bar = new GameObject("VoiceStatusBar", typeof(RectTransform), typeof(Image));
            bar.transform.SetParent(canvas.transform, false);
            RectTransform barRt = bar.GetComponent<RectTransform>();
            barRt.anchorMin = new Vector2(0.24f, 0.015f);
            barRt.anchorMax = new Vector2(0.76f, 0.052f);
            barRt.offsetMin = Vector2.zero;
            barRt.offsetMax = Vector2.zero;
            _voiceStatusBarRoot = bar;
            Image barImg = bar.GetComponent<Image>();
            barImg.sprite = MagicWorld.Magic.UI.ArcaneUiSpriteLibrary.PillBodySprite;
            barImg.type = Image.Type.Sliced;
            barImg.color = new Color(0.05f, 0.08f, 0.14f, 0.78f);
            barImg.raycastTarget = false;

            GameObject barFrameGo = new GameObject("BarFrame", typeof(RectTransform), typeof(Image));
            barFrameGo.transform.SetParent(bar.transform, false);
            RectTransform bfrt = barFrameGo.GetComponent<RectTransform>();
            bfrt.anchorMin = Vector2.zero;
            bfrt.anchorMax = Vector2.one;
            bfrt.offsetMin = Vector2.zero;
            bfrt.offsetMax = Vector2.zero;
            Image bfImg = barFrameGo.GetComponent<Image>();
            bfImg.sprite = MagicWorld.Magic.UI.ArcaneUiSpriteLibrary.PillFrameSprite;
            bfImg.type = Image.Type.Sliced;
            bfImg.color = new Color(0.45f, 0.62f, 0.80f, 0.45f);
            bfImg.raycastTarget = false;

            _micStatusText = MenuUIHelpers.CreateLabel(bar.transform,
                "[G] Grimório 1-7  |  [R] Recast  |  [TAB] LMB  |  [RMB] Voz  |  [Q] Parry  |  [2x Espaço+E] Voo  |  [P] Placar",
                14f, new Color(0.92f, 0.94f, 0.98f, 0.94f), TextAlignmentOptions.Center, FontStyles.Bold, 30f);
            RectTransform mRt = _micStatusText.GetComponent<RectTransform>();
            mRt.anchorMin = Vector2.zero;
            mRt.anchorMax = Vector2.one;
            mRt.offsetMin = new Vector2(14f, 2f);
            mRt.offsetMax = new Vector2(-14f, -2f);
            _micStatusText.enableAutoSizing = true;
            _micStatusText.fontSizeMin = 11f;
            _micStatusText.fontSizeMax = 14f;
            _micStatusText.raycastTarget = false;
            Shadow mSh = _micStatusText.gameObject.AddComponent<Shadow>();
            mSh.effectColor = new Color(0f, 0f, 0f, 0.9f);
            mSh.effectDistance = new Vector2(1.2f, -1.2f);

            // Toast discreto de nomeação no CANTO SUPERIOR DIREITO (fora da maga e da mira!)
            _namingBanner = new GameObject("VoiceNamingBanner", typeof(RectTransform), typeof(Image));
            _namingBanner.transform.SetParent(canvas.transform, false);
            RectTransform nbPanelRt = _namingBanner.GetComponent<RectTransform>();
            nbPanelRt.anchorMin = new Vector2(0.735f, 0.885f);
            nbPanelRt.anchorMax = new Vector2(0.982f, 0.946f);
            nbPanelRt.offsetMin = Vector2.zero;
            nbPanelRt.offsetMax = Vector2.zero;
            Image nbImg = _namingBanner.GetComponent<Image>();
            nbImg.sprite = MagicWorld.Magic.UI.ArcaneUiSpriteLibrary.PillBodySprite;
            nbImg.type = Image.Type.Sliced;
            nbImg.color = new Color(0.05f, 0.09f, 0.17f, 0.90f);
            nbImg.raycastTarget = false;

            GameObject nbFrameGo = new GameObject("NamingFrame", typeof(RectTransform), typeof(Image));
            nbFrameGo.transform.SetParent(_namingBanner.transform, false);
            RectTransform nbFrt = nbFrameGo.GetComponent<RectTransform>();
            nbFrt.anchorMin = Vector2.zero;
            nbFrt.anchorMax = Vector2.one;
            nbFrt.offsetMin = Vector2.zero;
            nbFrt.offsetMax = Vector2.zero;
            Image nbFrameImg = nbFrameGo.GetComponent<Image>();
            nbFrameImg.sprite = MagicWorld.Magic.UI.ArcaneUiSpriteLibrary.PillFrameSprite;
            nbFrameImg.type = Image.Type.Sliced;
            nbFrameImg.color = MenuUIHelpers.GoldAccent;
            nbFrameImg.raycastTarget = false;

            _namingBannerText = MenuUIHelpers.CreateLabel(_namingBanner.transform, "", 15.5f, MenuUIHelpers.GoldAccent,
                TextAlignmentOptions.Center, FontStyles.Bold, 30f);
            RectTransform nbRt = _namingBannerText.GetComponent<RectTransform>();
            nbRt.anchorMin = new Vector2(0f, 0.24f);
            nbRt.anchorMax = Vector2.one;
            nbRt.offsetMin = new Vector2(12f, 0f);
            nbRt.offsetMax = new Vector2(-12f, -3f);
            _namingBannerText.enableAutoSizing = true;
            _namingBannerText.fontSizeMin = 11.5f;
            _namingBannerText.fontSizeMax = 15.5f;
            _namingBannerText.raycastTarget = false;

            GameObject barBg = new GameObject("NamingProgressBg", typeof(RectTransform), typeof(Image));
            barBg.transform.SetParent(_namingBanner.transform, false);
            RectTransform bbgRt = barBg.GetComponent<RectTransform>();
            bbgRt.anchorMin = new Vector2(0.05f, 0.10f);
            bbgRt.anchorMax = new Vector2(0.95f, 0.20f);
            bbgRt.offsetMin = Vector2.zero;
            bbgRt.offsetMax = Vector2.zero;
            Image bbgImg = barBg.GetComponent<Image>();
            bbgImg.color = new Color(0.14f, 0.20f, 0.30f, 0.85f);
            bbgImg.raycastTarget = false;

            GameObject barFill = new GameObject("NamingProgressFill", typeof(RectTransform), typeof(Image));
            barFill.transform.SetParent(barBg.transform, false);
            RectTransform bfRt = barFill.GetComponent<RectTransform>();
            bfRt.anchorMin = Vector2.zero;
            bfRt.anchorMax = Vector2.one;
            bfRt.offsetMin = Vector2.zero;
            bfRt.offsetMax = Vector2.zero;
            _namingProgressFill = barFill.GetComponent<Image>();
            _namingProgressFill.color = MenuUIHelpers.GoldAccent;
            _namingProgressFill.type = Image.Type.Filled;
            _namingProgressFill.fillMethod = Image.FillMethod.Horizontal;
            _namingProgressFill.fillOrigin = 0;
            _namingProgressFill.fillAmount = 1f;
            _namingProgressFill.raycastTarget = false;

            // Indicador visual discreto perto da mira ao segurar RMB (ícone pulsante + texto ao vivo)
            _crosshairMicRoot = new GameObject("CrosshairMicIndicator", typeof(RectTransform));
            _crosshairMicRoot.transform.SetParent(canvas.transform, false);
            RectTransform cmRt = _crosshairMicRoot.GetComponent<RectTransform>();
            cmRt.anchorMin = new Vector2(0.40f, 0.425f);
            cmRt.anchorMax = new Vector2(0.60f, 0.468f);
            cmRt.offsetMin = Vector2.zero;
            cmRt.offsetMax = Vector2.zero;

            GameObject dotGo = new GameObject("MicPulseDot", typeof(RectTransform), typeof(Image));
            dotGo.transform.SetParent(_crosshairMicRoot.transform, false);
            RectTransform dotRt = dotGo.GetComponent<RectTransform>();
            dotRt.anchorMin = new Vector2(0.5f, 0.72f);
            dotRt.anchorMax = new Vector2(0.5f, 0.72f);
            dotRt.sizeDelta = new Vector2(12f, 12f);
            _crosshairMicDot = dotGo.GetComponent<Image>();
            _crosshairMicDot.color = new Color(1f, 0.32f, 0.36f, 0.95f);
            _crosshairMicDot.raycastTarget = false;

            _crosshairMicText = MenuUIHelpers.CreateLabel(_crosshairMicRoot.transform, "OUVINDO...", 15f, MenuUIHelpers.CyanBorder,
                TextAlignmentOptions.Center, FontStyles.Bold, 24f);
            RectTransform cmtRt = _crosshairMicText.GetComponent<RectTransform>();
            cmtRt.anchorMin = new Vector2(0f, 0f);
            cmtRt.anchorMax = new Vector2(1f, 0.65f);
            cmtRt.offsetMin = Vector2.zero;
            cmtRt.offsetMax = Vector2.zero;
            _crosshairMicText.raycastTarget = false;
            _crosshairMicRoot.SetActive(false);
            _namingBanner.SetActive(false);

            // Mini-painel de nomeação rápida (aberto ao pressionar [N])
            _namingModalPanel = MenuUIHelpers.CreateBorderedPanel(canvas.transform, "QuickNamingModal",
                new Vector2(0.31f, 0.24f), new Vector2(0.69f, 0.43f),
                new Color(0.043f, 0.063f, 0.125f, 0.95f), MenuUIHelpers.GoldAccent, cornerOrnaments: true);
            MenuUIHelpers.AddVBox(_namingModalPanel, spacing: 10f, padding: 20);

            MenuUIHelpers.CreateLabel(_namingModalPanel.transform, "NOMEAR MAGIA NO DICIONÁRIO", 22f,
                MenuUIHelpers.GoldAccent, TextAlignmentOptions.Center, FontStyles.Bold, 30f);

            _namingInputField = MenuUIHelpers.CreateInputField(_namingModalPanel.transform,
                "Ex: Zoltraak, Bola de Fogo, Chuva Arcana...", 46f, 20f);
            _namingInputField.onSubmit.AddListener(val => SubmitNamingInput(val));

            MenuUIHelpers.CreateLabel(_namingModalPanel.transform, "[Enter] Salvar  |  [Esc] Cancelar", 15f,
                MenuUIHelpers.CyanBorder, TextAlignmentOptions.Center, FontStyles.Bold, 22f);

            _namingModalPanel.SetActive(false);

            // Painel de Diagnóstico de Voz em Tempo Real (canto superior esquerdo)
            GameObject dbgPanel = MenuUIHelpers.CreateBorderedPanel(canvas.transform, "VoiceDebugPanel",
                new Vector2(0.012f, 0.805f), new Vector2(0.295f, 0.925f),
                new Color(0.03f, 0.05f, 0.10f, 0.80f), MenuUIHelpers.CyanBorder, cornerOrnaments: false);
            Image dbgImg = dbgPanel.GetComponent<Image>();
            if (dbgImg != null) dbgImg.raycastTarget = false;
            // Oculta o painel de debug do microfone para manter a HUD limpa durante o jogo
            dbgPanel.SetActive(false);

            _debugPanelText = MenuUIHelpers.CreateLabel(dbgPanel.transform, "", 13.5f, new Color(0.86f, 0.94f, 1f),
                TextAlignmentOptions.TopLeft, FontStyles.Normal, 110f);
            RectTransform dRt = _debugPanelText.GetComponent<RectTransform>();
            dRt.anchorMin = Vector2.zero;
            dRt.anchorMax = Vector2.one;
            dRt.offsetMin = new Vector2(10f, 6f);
            dRt.offsetMax = new Vector2(-10f, -6f);
            _debugPanelText.raycastTarget = false;
            _debugPanelText.lineSpacing = 4f;
        }

        private void RefreshHudDisplay()
        {
            if (_debugPanelText != null)
            {
                bool running = IsKeywordRecognizerRunning;
                string sysStatus = SpeechSystemStatusName;
                int rmbState = _isHoldingRmb ? 2 : ((Time.time - _lastRmbHeldTime <= RmbGraceWindowSeconds) ? 1 : 0);
                int dbgHash = HashCode.Combine(running, sysStatus, LoadedKeywordCount, rmbState, _detectedMicName, _lastHeardText, _lastHeardConfidence, _lastDecisionReason);

                if (dbgHash != _lastDebugHash)
                {
                    _lastDebugHash = dbgHash;
                    string sysCol = sysStatus == "Running" ? "#42F59B" : "#FF5555";
                    string runTag = running ? "<color=#42F59B>TRUE</color>" : "<color=#FF5555>FALSE</color>";
                    string micTag = _detectedMicName.StartsWith("NENHUM")
                        ? $"<color=#FF5555>{_detectedMicName}</color>"
                        : $"<color=#A8D8FF>{_detectedMicName}</color>";
                    string rmbTag = rmbState == 2
                        ? "<color=#42F59B>RMB ON</color>"
                        : (rmbState == 1 ? "<color=#E6B85C>GRACE</color>" : "OFF");

                    _debugPanelText.text =
                        $"<b>VOZ DEBUG</b> | Sys: <color={sysCol}>{sysStatus}</color> | Run: {runTag} | Kw: <b>{LoadedKeywordCount}</b> | {rmbTag}\n" +
                        $"Mic: {micTag}\n" +
                        $"<color=#38E8FF>[VOZ OUVIU]:</color> \"{_lastHeardText}\" ({_lastHeardConfidence})\n" +
                        $"<color=#E6B85C>Status:</color> {_lastDecisionReason}";
                }
            }
            if (_toastText != null && _toastText.text != _toastMessage)
            {
                _toastText.text = _toastMessage;
                _toastText.color = _toastColor;
            }

            if (_namingBanner != null)
            {
                bool showBanner = _namingState == VoiceNamingState.WaitingKeyN;
                if (_namingBanner.activeSelf != showBanner) _namingBanner.SetActive(showBanner);

                if (showBanner && _namingBannerText != null)
                {
                    float clampedT = Mathf.Max(0f, _namingTimer);
                    int tenthSecs = Mathf.RoundToInt(clampedT * 10f);
                    if (tenthSecs != _lastNamingSecs)
                    {
                        _lastNamingSecs = tenthSecs;
                        _namingBannerText.text = $"[N] Nomear ultima magia ({clampedT:0.0}s)";
                        _namingBannerText.color = MenuUIHelpers.GoldAccent;
                    }
                    if (_namingProgressFill != null)
                    {
                        _namingProgressFill.fillAmount = Mathf.Clamp01(clampedT / NamingWindowSeconds);
                    }
                }
                else if (!showBanner)
                {
                    _lastNamingSecs = -1;
                }
            }

            if (_crosshairMicRoot != null)
            {
                bool showMic = _isHoldingRmb && _namingState != VoiceNamingState.TypingName;
                if (_crosshairMicRoot.activeSelf != showMic) _crosshairMicRoot.SetActive(showMic);
                if (showMic)
                {
                    if (_crosshairMicDot != null)
                    {
                        float pulse = 0.85f + 0.35f * Mathf.Sin(Time.unscaledTime * 11f);
                        _crosshairMicDot.rectTransform.localScale = Vector3.one * pulse;
                    }
                    if (_crosshairMicText != null)
                    {
                        string live = !string.IsNullOrEmpty(_liveVoskTranscript)
                            ? $"\"{_liveVoskTranscript}\""
                            : (_recognizedWordsThisHold.Count > 0 ? string.Join(" ", _recognizedWordsThisHold) : "OUVINDO...");
                        _crosshairMicText.text = live;
                    }
                }
            }

            if (_voiceStatusBarRoot != null)
            {
                bool grimOpen = MagicWorld.Magic.UI.GrimoirePageController.Instance != null &&
                                MagicWorld.Magic.UI.GrimoirePageController.Instance.IsOpen;
                bool showStatusBar = !grimOpen;
                if (_voiceStatusBarRoot.activeSelf != showStatusBar)
                    _voiceStatusBarRoot.SetActive(showStatusBar);
            }

            if (_micStatusText != null)
            {
                int micHash = HashCode.Combine(_namingState, _isHoldingRmb, _recognizedWordsThisHold.Count);
                if (micHash != _lastMicHash)
                {
                    _lastMicHash = micHash;
                    if (_namingState == VoiceNamingState.TypingName)
                    {
                        _micStatusText.text = "[Enter] Salvar no Dicionário  |  [Esc] Cancelar";
                        _micStatusText.color = MenuUIHelpers.GoldAccent;
                    }
                    else if (_isHoldingRmb)
                    {
                        if (_recognizedWordsThisHold.Count > 0)
                        {
                            _micStatusText.text = $"● [VOZ - RMB] {string.Join(" ", _recognizedWordsThisHold)}";
                            _micStatusText.color = MenuUIHelpers.CyanBorder;
                        }
                        else
                        {
                            _micStatusText.text = "● [MIC ATIVO - RMB] Fale o nome da magia ou palavras do dialeto...";
                            _micStatusText.color = new Color(1f, 0.42f, 0.42f);
                        }
                    }
                    else
                    {
                        _micStatusText.text = "[G] Grimório 1-7  |  [R] Recast  |  [TAB] LMB  |  [RMB] Voz  |  [Q] Parry  |  [2x Espaço+E] Voo  |  [P] Placar";
                        _micStatusText.color = new Color(0.95f, 0.93f, 0.86f, 0.94f);
                    }
                }
            }
        }
    }
}
