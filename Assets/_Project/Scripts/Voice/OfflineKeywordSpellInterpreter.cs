using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using MagicWorld.Spells.Cache;
using MagicWorld.Spells.Sculpture;

namespace MagicWorld.Voice
{
    public sealed class OfflineKeywordSpellInterpreter : ISpellInterpreterService
    {
        private readonly ISpellCacheRepository _cache;

        public OfflineKeywordSpellInterpreter(ISpellCacheRepository cache)
        {
            _cache = cache;
        }

        public Task<SpellResolutionResult> ResolveFromAudioAsync(byte[] wavData)
        {
            return ResolveFromTextAsync("elefante com metralhadora");
        }

        public Task<SpellResolutionResult> ResolveFromTextAsync(string phrase)
        {
            Stopwatch sw = Stopwatch.StartNew();
            string normalized = SpellPhraseNormalizer.Normalize(phrase);
            if (string.IsNullOrEmpty(normalized))
            {
                return Task.FromResult(SpellResolutionResult.Failed("Frase vazia.", 0f));
            }

            if (_cache != null && _cache.TryGet(normalized, out SculptedSpellBlueprint cached))
            {
                sw.Stop();
                return Task.FromResult(new SpellResolutionResult(true, cached, fromCache: true, latencyMs: 0f));
            }

            SculptedSpellBlueprint bp = BuildOfflineSculpture(normalized);
            SculptureBudgetValidator.ValidateAndClamp(bp, out _);
            sw.Stop();

            return Task.FromResult(new SpellResolutionResult(true, bp, fromCache: false, latencyMs: (float)sw.Elapsed.TotalMilliseconds));
        }

        private static SculptedSpellBlueprint BuildOfflineSculpture(string normalized)
        {
            string color = normalized.Contains("fogo") ? "#FF4D00"
                : normalized.Contains("gelo") ? "#4CE8FF"
                : normalized.Contains("ouro") || normalized.Contains("luz") ? "#FFD700"
                : "#8844FF";

            var behaviors = new List<string>();
            if (normalized.Contains("laser") || normalized.Contains("raio")) behaviors.Add("LaserBeamAttack");
            if (normalized.Contains("metralhadora") || normalized.Contains("torreta")) behaviors.Add("RapidFireTurret");
            if (normalized.Contains("voa") || normalized.Contains("dragao")) behaviors.Add("FlyTowardsEnemy");
            if (normalized.Contains("cura")) behaviors.Add("HealCaster");
            if (normalized.Contains("parede") || normalized.Contains("barreira")) behaviors.Add("SolidBarrier");
            if (behaviors.Count == 0)
            {
                behaviors.Add("WalkTowardsEnemy");
                behaviors.Add("ExplodeOnContact");
            }

            return new SculptedSpellBlueprint
            {
                spellName = normalized,
                normalizedPhrase = normalized,
                spawnMode = "InFrontOfCaster",
                duration = 8f,
                manaCost = 38f,
                cooldown = 5f,
                moveSpeed = 5f,
                fireRate = 3f,
                damage = 16f,
                radius = 4.5f,
                effectColor = color,
                behaviors = behaviors,
                parts = new List<SculpturePart>
                {
                    new SculpturePart { shape = "cube", px = 0f, py = 1.0f, pz = 0f, sx = 1.0f, sy = 1.1f, sz = 1.0f, hexColor = color },
                    new SculpturePart { shape = "sphere", px = 0f, py = 1.85f, pz = 0.1f, sx = 0.7f, sy = 0.7f, sz = 0.7f, hexColor = "#FFFFFF", emissive = true },
                    new SculpturePart { shape = "cylinder", px = -0.35f, py = 0.35f, pz = 0f, sx = 0.25f, sy = 0.4f, sz = 0.25f, hexColor = "#333840" },
                    new SculpturePart { shape = "cylinder", px =  0.35f, py = 0.35f, pz = 0f, sx = 0.25f, sy = 0.4f, sz = 0.25f, hexColor = "#333840" }
                }
            };
        }
    }
}
