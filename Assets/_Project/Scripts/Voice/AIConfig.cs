using UnityEngine;

namespace MagicWorld.Voice
{
    [CreateAssetMenu(fileName = "AIConfig", menuName = "MagicWorld/Voice/AI Config")]
    public sealed class AIConfig : ScriptableObject
    {
        [Header("Gemini API (DO NOT COMMIT YOUR REAL API KEY TO GIT!)")]
        [Tooltip("Leave empty to use OfflineKeywordSpellInterpreter automatically. Never commit a real API key to version control.")]
        [SerializeField] private string geminiApiKey = string.Empty;

        [SerializeField] private string modelName = "gemini-3.5-flash-lite";
        [SerializeField] private int requestTimeoutSeconds = 15;

        public string GeminiApiKey => geminiApiKey;
        public string ModelName => string.IsNullOrWhiteSpace(modelName) ? "gemini-3.5-flash-lite" : modelName;
        public int RequestTimeoutSeconds => Mathf.Clamp(requestTimeoutSeconds, 3, 30);
        public bool HasApiKey => !string.IsNullOrWhiteSpace(geminiApiKey);
    }
}
