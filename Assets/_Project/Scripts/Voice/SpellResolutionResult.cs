using MagicWorld.Spells.Sculpture;

namespace MagicWorld.Voice
{
    public readonly struct SpellResolutionResult
    {
        public bool Success { get; }
        public SculptedSpellBlueprint Blueprint { get; }
        public bool FromCache { get; }
        public float LatencyMs { get; }
        public string ErrorMessage { get; }

        public SpellResolutionResult(
            bool success,
            SculptedSpellBlueprint blueprint,
            bool fromCache,
            float latencyMs,
            string errorMessage = null)
        {
            Success = success;
            Blueprint = blueprint;
            FromCache = fromCache;
            LatencyMs = latencyMs;
            ErrorMessage = errorMessage;
        }

        public static SpellResolutionResult Failed(string error, float latencyMs = 0f)
        {
            return new SpellResolutionResult(false, null, false, latencyMs, error);
        }
    }
}
