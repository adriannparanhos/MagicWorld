using System;

namespace MagicWorld.Magic.Voice
{
    public readonly struct SpeechTranscriptResult
    {
        public readonly string Text;
        public readonly bool IsFinal;

        public SpeechTranscriptResult(string text, bool isFinal)
        {
            Text = text;
            IsFinal = isFinal;
        }
    }

    /// <summary>
    /// Interface desacoplada de reconhecimento de voz offline (ex: Vosk).
    /// </summary>
    public interface ISpeechToTextProvider : IDisposable
    {
        bool IsReady { get; }
        bool IsListening { get; }
        string StatusMessage { get; }

        void InitializeAsync(string modelPath, string grammarJson);
        void UpdateGrammar(string grammarJson);
        void StartListening();
        void StopListening();
        void PushAudioSamples(short[] pcm16Samples);
        bool TryDequeueTranscript(out SpeechTranscriptResult result);
    }
}
