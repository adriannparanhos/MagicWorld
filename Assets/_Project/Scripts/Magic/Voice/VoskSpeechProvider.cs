using System;
using System.Collections.Concurrent;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace MagicWorld.Magic.Voice
{
    /// <summary>
    /// Provedor de reconhecimento de voz 100% offline usando Vosk com:
    /// - Carregamento assíncrono do Vosk.Model (Task.Run, zero travamento ao dar Play).
    /// - Gramática dinâmica restrita ao SpellVoiceDictionary + "[unk]" (latência ~100-200ms).
    /// - Processamento de PCM 16-bit em thread dedicada via ConcurrentQueue (zero queda de FPS).
    /// - Binding via reflexão limpa: compila sem erros mesmo se Vosk.dll / modelo ainda não tiverem sido importados,
    ///   e exibe aviso claro com o caminho esperado (Assets/StreamingAssets/VoskModels/vosk-model-small-pt-0.3).
    /// </summary>
    public sealed class VoskSpeechProvider : ISpeechToTextProvider
    {
        public const int SampleRate = 16000;
        public const string DefaultModelRelativePath = "VoskModels/vosk-model-small-pt-0.3";

        private static readonly Regex PartialJsonRegex = new Regex("\"partial\"\\s*:\\s*\"([^\"]*)\"", RegexOptions.Compiled);
        private static readonly Regex TextJsonRegex = new Regex("\"text\"\\s*:\\s*\"([^\"]*)\"", RegexOptions.Compiled);

        private readonly ConcurrentQueue<short[]> _audioQueue = new ConcurrentQueue<short[]>();
        private readonly ConcurrentQueue<SpeechTranscriptResult> _transcriptQueue = new ConcurrentQueue<SpeechTranscriptResult>();
        private readonly object _recognizerLock = new object();

        private Type _modelType;
        private Type _recognizerType;
        private object _voskModel;
        private object _voskRecognizer;

        private MethodInfo _acceptWaveformMethod;
        private MethodInfo _partialResultMethod;
        private MethodInfo _resultMethod;
        private MethodInfo _finalResultMethod;
        private MethodInfo _resetMethod;

        private Thread _workerThread;
        private volatile bool _workerRunning;
        private volatile bool _isReady;
        private volatile bool _isListening;
        private volatile bool _pendingReset;
        private volatile bool _pendingFinalize;
        private string _currentGrammarJson = "[\"[unk]\"]";
        private string _statusMessage = "Inicializando Vosk...";

        public bool IsReady => _isReady;
        public bool IsListening => _isListening;
        public string StatusMessage => _statusMessage;

        public void InitializeAsync(string modelPath, string grammarJson)
        {
            _currentGrammarJson = string.IsNullOrWhiteSpace(grammarJson) ? "[\"[unk]\"]" : grammarJson;

            if (!Directory.Exists(modelPath))
            {
                _statusMessage = "Modelo Vosk ausente";
                Debug.LogWarning(
                    $"[VoskSpeechProvider] Pasta do modelo Vosk não encontrada em: '{modelPath}'. " +
                    $"Baixe 'vosk-model-small-pt-0.3' e coloque em 'Assets/StreamingAssets/{DefaultModelRelativePath}'. " +
                    "O jogo continuará funcionando normalmente com fallback.");
                return;
            }

            if (!TryResolveVoskTypes())
            {
                _statusMessage = "DLL do Vosk ausente";
                Debug.LogWarning(
                    "[VoskSpeechProvider] Assembly/DLL do Vosk (Vosk.Model / Vosk.VoskRecognizer) não encontrada em Assets/Plugins/. " +
                    $"Coloque o Vosk .NET + libvosk em Assets/Plugins e o modelo em 'Assets/StreamingAssets/{DefaultModelRelativePath}'.");
                return;
            }

            _statusMessage = "Carregando modelo Vosk em background...";
            Task.Run(() =>
            {
                try
                {
                    object model = Activator.CreateInstance(_modelType, new object[] { modelPath });
                    lock (_recognizerLock)
                    {
                        _voskModel = model;
                        RebuildRecognizerLocked(_currentGrammarJson);
                    }
                    _isReady = _voskRecognizer != null;
                    _statusMessage = _isReady ? "Vosk Pronto (16kHz)" : "Falha ao criar VoskRecognizer";
                    if (_isReady) StartWorkerThread();
                }
                catch (Exception ex)
                {
                    _isReady = false;
                    _statusMessage = "Erro ao carregar Vosk";
                    Debug.LogWarning($"[VoskSpeechProvider] Erro ao inicializar Vosk.Model em '{modelPath}': {ex.Message}");
                }
            });
        }

        public void UpdateGrammar(string grammarJson)
        {
            _currentGrammarJson = string.IsNullOrWhiteSpace(grammarJson) ? "[\"[unk]\"]" : grammarJson;
            if (!_isReady) return;

            Task.Run(() =>
            {
                lock (_recognizerLock)
                {
                    RebuildRecognizerLocked(_currentGrammarJson);
                }
            });
        }

        public void StartListening()
        {
            if (!_isReady) return;
            while (_audioQueue.TryDequeue(out _)) { }
            while (_transcriptQueue.TryDequeue(out _)) { }
            _pendingReset = true;
            _pendingFinalize = false;
            _isListening = true;
        }

        public void StopListening()
        {
            if (!_isListening) return;
            _isListening = false;
            _pendingFinalize = true;
        }

        public void PushAudioSamples(short[] pcm16Samples)
        {
            if (!_isReady || !_isListening || pcm16Samples == null || pcm16Samples.Length == 0) return;
            if (_audioQueue.Count > 24)
            {
                _audioQueue.TryDequeue(out _);
            }
            _audioQueue.Enqueue(pcm16Samples);
        }

        public bool TryDequeueTranscript(out SpeechTranscriptResult result)
        {
            return _transcriptQueue.TryDequeue(out result);
        }

        public void Dispose()
        {
            _isListening = false;
            _workerRunning = false;
            try
            {
                if (_workerThread != null && _workerThread.IsAlive)
                    _workerThread.Join(250);
            }
            catch { }

            lock (_recognizerLock)
            {
                (_voskRecognizer as IDisposable)?.Dispose();
                (_voskModel as IDisposable)?.Dispose();
                _voskRecognizer = null;
                _voskModel = null;
            }
            _isReady = false;
        }

        private bool TryResolveVoskTypes()
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                if (_modelType == null) _modelType = assemblies[i].GetType("Vosk.Model", false);
                if (_recognizerType == null) _recognizerType = assemblies[i].GetType("Vosk.VoskRecognizer", false);
                if (_modelType != null && _recognizerType != null) break;
            }

            if (_modelType == null || _recognizerType == null) return false;

            _acceptWaveformMethod = _recognizerType.GetMethod("AcceptWaveform", new[] { typeof(short[]), typeof(int) });
            _partialResultMethod = _recognizerType.GetMethod("PartialResult", Type.EmptyTypes);
            _resultMethod = _recognizerType.GetMethod("Result", Type.EmptyTypes);
            _finalResultMethod = _recognizerType.GetMethod("FinalResult", Type.EmptyTypes);
            _resetMethod = _recognizerType.GetMethod("Reset", Type.EmptyTypes);

            return _acceptWaveformMethod != null && _partialResultMethod != null && _resultMethod != null;
        }

        private void RebuildRecognizerLocked(string grammarJson)
        {
            if (_voskModel == null || _recognizerType == null) return;
            (_voskRecognizer as IDisposable)?.Dispose();
            _voskRecognizer = null;

            try
            {
                // Usa construtor com gramática restrita: VoskRecognizer(Model, float, string)
                _voskRecognizer = Activator.CreateInstance(_recognizerType, new object[] { _voskModel, (float)SampleRate, grammarJson });
            }
            catch
            {
                // Fallback para construtor sem gramática caso versão da DLL difira
                _voskRecognizer = Activator.CreateInstance(_recognizerType, new object[] { _voskModel, (float)SampleRate });
            }
        }

        private void StartWorkerThread()
        {
            if (_workerRunning) return;
            _workerRunning = true;
            _workerThread = new Thread(WorkerLoop)
            {
                IsBackground = true,
                Name = "VoskSpeechWorker"
            };
            _workerThread.Start();
        }

        private void WorkerLoop()
        {
            string lastPartial = string.Empty;
            while (_workerRunning)
            {
                bool didWork = false;
                lock (_recognizerLock)
                {
                    if (_voskRecognizer == null)
                    {
                        Thread.Sleep(25);
                        continue;
                    }

                    if (_pendingReset)
                    {
                        _pendingReset = false;
                        lastPartial = string.Empty;
                        _resetMethod?.Invoke(_voskRecognizer, null);
                    }

                    while (_audioQueue.TryDequeue(out short[] pcm))
                    {
                        didWork = true;
                        object acceptedObj = _acceptWaveformMethod.Invoke(_voskRecognizer, new object[] { pcm, pcm.Length });
                        bool isResultReady = acceptedObj is bool b && b;

                        if (isResultReady)
                        {
                            string json = _resultMethod.Invoke(_voskRecognizer, null) as string;
                            string text = ExtractField(TextJsonRegex, json);
                            if (!string.IsNullOrWhiteSpace(text))
                                _transcriptQueue.Enqueue(new SpeechTranscriptResult(text, isFinal: true));
                            lastPartial = string.Empty;
                        }
                        else
                        {
                            string pJson = _partialResultMethod.Invoke(_voskRecognizer, null) as string;
                            string partial = ExtractField(PartialJsonRegex, pJson);
                            if (!string.IsNullOrWhiteSpace(partial) && partial != lastPartial)
                            {
                                lastPartial = partial;
                                _transcriptQueue.Enqueue(new SpeechTranscriptResult(partial, isFinal: false));
                            }
                        }
                    }

                    if (_pendingFinalize)
                    {
                        _pendingFinalize = false;
                        didWork = true;
                        if (_finalResultMethod != null)
                        {
                            string fJson = _finalResultMethod.Invoke(_voskRecognizer, null) as string;
                            string finalText = ExtractField(TextJsonRegex, fJson);
                            _transcriptQueue.Enqueue(new SpeechTranscriptResult(finalText ?? string.Empty, isFinal: true));
                        }
                        lastPartial = string.Empty;
                    }
                }

                if (!didWork) Thread.Sleep(15);
            }
        }

        private static string ExtractField(Regex regex, string json)
        {
            if (string.IsNullOrEmpty(json)) return string.Empty;
            System.Text.RegularExpressions.Match m = regex.Match(json);
            return m.Success ? m.Groups[1].Value.Trim() : string.Empty;
        }
    }
}
