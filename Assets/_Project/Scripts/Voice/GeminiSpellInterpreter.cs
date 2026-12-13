using System;
using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;
using MagicWorld.Spells.Cache;
using MagicWorld.Spells.Sculpture;
using UnityEngine;
using UnityEngine.Networking;

namespace MagicWorld.Voice
{
    public sealed class GeminiSpellInterpreter : ISpellInterpreterService
    {
        private const string SystemInstruction =
            "You are a 3D voxel/block sculptor and PvP spell designer for a Unity arena game. " +
            "Return ONLY valid JSON (no markdown, no explanation) matching this exact schema: " +
            "{\"spellName\":\"creative name\",\"normalizedPhrase\":\"lowercase ascii no accents\"," +
            "\"spawnMode\":\"InFrontOfCaster|AtAimPoint|AboveAimPoint|AtCaster\"," +
            "\"duration\":2-12,\"manaCost\":15-85,\"cooldown\":1-12," +
            "\"moveSpeed\":0-18,\"fireRate\":0.5-8,\"damage\":5-40,\"radius\":1.5-10,\"effectColor\":\"#RRGGBB\"," +
            "\"behaviors\":[\"1 to 3 from: WalkTowardsEnemy, FlyTowardsEnemy, RapidFireTurret, LaserBeamAttack, ExplodeOnContact, GravityPull, SolidBarrier, BounceProjectile, OrbitCaster, GrowOverTime, HealCaster\"]," +
            "\"parts\":[{\"shape\":\"cube|sphere|cylinder|capsule\",\"px\":0,\"py\":0,\"pz\":0,\"rx\":0,\"ry\":0,\"rz\":0,\"sx\":1,\"sy\":1,\"sz\":1,\"hexColor\":\"#RRGGBB\",\"emissive\":false}]}. " +
            "SCULPTING RULES: Build a visually recognizable 3D silhouette of what the player asked using 6 to 14 well-proportioned parts (+Z is forward, +Y is up). " +
            "For animals/creatures/turrets include body, head, legs/wings, and recognizable accessories (like guns, horns, beaks, crystals). " +
            "Use emissive=true for glowing eyes, cores, or weapon muzzles. Pick the 1-3 behaviors that best match the request.";

        private const string GenerationConfigJson =
            "\"generationConfig\":{\"responseMimeType\":\"application/json\",\"temperature\":0.6,\"maxOutputTokens\":1200}";

        [Serializable]
        private sealed class GeminiResponseRoot
        {
            public GeminiCandidate[] candidates;
        }

        [Serializable]
        private sealed class GeminiCandidate
        {
            public GeminiContent content;
        }

        [Serializable]
        private sealed class GeminiContent
        {
            public GeminiPart[] parts;
        }

        [Serializable]
        private sealed class GeminiPart
        {
            public string text;
        }

        private readonly AIConfig _config;
        private readonly ISpellCacheRepository _cache;
        private readonly OfflineKeywordSpellInterpreter _offlineFallback;

        public GeminiSpellInterpreter(AIConfig config, ISpellCacheRepository cache)
        {
            _config = config;
            _cache = cache;
            _offlineFallback = new OfflineKeywordSpellInterpreter(cache);
        }

        public async Task<SpellResolutionResult> ResolveFromTextAsync(string phrase)
        {
            string normalized = SpellPhraseNormalizer.Normalize(phrase);
            if (string.IsNullOrWhiteSpace(phrase) || string.IsNullOrEmpty(normalized))
            {
                UnityEngine.Debug.LogWarning("[GeminiSpellInterpreter] Texto vazio; chamada a API abortada.");
                return SpellResolutionResult.Failed("Frase vazia.");
            }

            // 1. Mandatory Cache-First (0ms)
            if (_cache != null && _cache.TryGet(normalized, out SculptedSpellBlueprint cached))
            {
                return new SpellResolutionResult(true, cached, fromCache: true, latencyMs: 0f);
            }

            // 2. Offline fallback if API Key is empty
            if (_config == null || !_config.HasApiKey)
            {
                return await _offlineFallback.ResolveFromTextAsync(phrase);
            }

            Stopwatch sw = Stopwatch.StartNew();
            string escapedPrompt = EscapeJsonString($"Sculpt and configure behaviors for: {phrase}");
            string payloadJson =
                $"{{\"system_instruction\":{{\"parts\":[{{\"text\":\"{EscapeJsonString(SystemInstruction)}\"}}]}}," +
                $"\"contents\":[{{\"parts\":[{{\"text\":\"{escapedPrompt}\"}}]}}]," +
                $"{GenerationConfigJson}}}";

            return await SendGeminiRequestAsync(payloadJson, normalized, sw);
        }

        public async Task<SpellResolutionResult> ResolveFromAudioAsync(byte[] wavData)
        {
            if (wavData == null || wavData.Length <= 44)
            {
                UnityEngine.Debug.LogWarning($"[GeminiSpellInterpreter] Audio WAV vazio ({(wavData != null ? wavData.Length : 0)} bytes); chamada a API abortada.");
                return SpellResolutionResult.Failed("Audio vazio.");
            }

            if (_config == null || !_config.HasApiKey)
            {
                return await _offlineFallback.ResolveFromAudioAsync(wavData);
            }

            Stopwatch sw = Stopwatch.StartNew();
            string base64Wav = Convert.ToBase64String(wavData);
            string prompt = EscapeJsonString("Transcribe spoken request into normalizedPhrase, sculpt it in 6-14 parts, and pick 1-3 behaviors.");
            string payloadJson =
                $"{{\"system_instruction\":{{\"parts\":[{{\"text\":\"{EscapeJsonString(SystemInstruction)}\"}}]}}," +
                $"\"contents\":[{{\"parts\":[{{\"text\":\"{prompt}\"}},{{\"inlineData\":{{\"mimeType\":\"audio/wav\",\"data\":\"{base64Wav}\"}}}}]}}]," +
                $"{GenerationConfigJson}}}";

            return await SendGeminiRequestAsync(payloadJson, null, sw);
        }

        private async Task<SpellResolutionResult> SendGeminiRequestAsync(string requestJson, string preNormalizedPhrase, Stopwatch sw)
        {
            string modelName = _config.ModelName.Trim();
            string apiKey = _config.GeminiApiKey.Trim();
            string endpointWithoutKey = $"https://generativelanguage.googleapis.com/v1beta/models/{modelName}:generateContent";
            string url = $"{endpointWithoutKey}?key={apiKey}";
            byte[] bodyRaw = Encoding.UTF8.GetBytes(requestJson);

            using UnityWebRequest request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST);
            request.uploadHandler = new UploadHandlerRaw(bodyRaw);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.timeout = _config.RequestTimeoutSeconds;

            UnityWebRequestAsyncOperation op = request.SendWebRequest();
            while (!op.isDone)
            {
                await Task.Yield();
            }

            sw.Stop();
            float latencyMs = (float)sw.Elapsed.TotalMilliseconds;

            if (request.result != UnityWebRequest.Result.Success)
            {
                string responseBody = request.downloadHandler != null ? request.downloadHandler.text : string.Empty;
                string sanitizedPayload = TruncateBase64ForLog(requestJson);
                UnityEngine.Debug.LogError($"[GeminiSpellInterpreter] Request failed ({request.responseCode} - {request.error})\nURL: {endpointWithoutKey}\nPayload: {sanitizedPayload}\nResponse: {responseBody}");
                return SpellResolutionResult.Failed($"Erro Gemini API ({request.responseCode}): {request.error}", latencyMs);
            }

            try
            {
                GeminiResponseRoot root = JsonUtility.FromJson<GeminiResponseRoot>(request.downloadHandler.text);
                string rawJson = root?.candidates?[0]?.content?.parts?[0]?.text;
                if (string.IsNullOrWhiteSpace(rawJson))
                {
                    return SpellResolutionResult.Failed("Resposta vazia da IA.", latencyMs);
                }

                SculptedSpellBlueprint blueprint = JsonUtility.FromJson<SculptedSpellBlueprint>(CleanJsonFence(rawJson));
                if (blueprint == null)
                {
                    return SpellResolutionResult.Failed("JSON invalido retornado pela IA.", latencyMs);
                }

                string key = SpellPhraseNormalizer.Normalize(
                    string.IsNullOrWhiteSpace(preNormalizedPhrase) ? blueprint.normalizedPhrase : preNormalizedPhrase);
                blueprint.normalizedPhrase = string.IsNullOrEmpty(key) ? "criacao arcana" : key;

                if (!string.IsNullOrEmpty(key) && _cache != null && _cache.TryGet(key, out SculptedSpellBlueprint existing))
                {
                    return new SpellResolutionResult(true, existing, fromCache: true, latencyMs: latencyMs);
                }

                if (!SculptureBudgetValidator.ValidateAndClamp(blueprint, out string validationError))
                {
                    UnityEngine.Debug.LogError($"[GeminiSpellInterpreter] Invalid Sculpture from AI: {validationError}");
                    return SpellResolutionResult.Failed(validationError, latencyMs);
                }

                _cache?.Save(blueprint.normalizedPhrase, blueprint);
                return new SpellResolutionResult(true, blueprint, fromCache: false, latencyMs: latencyMs);
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogError($"[GeminiSpellInterpreter] Parse failure: {ex.Message}");
                return SpellResolutionResult.Failed($"Falha ao interpretar JSON da IA: {ex.Message}", latencyMs);
            }
        }

        private static string CleanJsonFence(string raw)
        {
            string trimmed = raw.Trim();
            if (trimmed.StartsWith("```"))
            {
                int firstNewLine = trimmed.IndexOf('\n');
                if (firstNewLine >= 0) trimmed = trimmed.Substring(firstNewLine + 1);
                if (trimmed.EndsWith("```")) trimmed = trimmed.Substring(0, trimmed.Length - 3);
            }
            return trimmed.Trim();
        }

        private static string EscapeJsonString(string s)
        {
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", string.Empty);
        }

        private static string TruncateBase64ForLog(string json)
        {
            if (string.IsNullOrEmpty(json)) return string.Empty;
            const string marker = "\"data\":\"";
            int start = json.IndexOf(marker, StringComparison.Ordinal);
            if (start < 0) return json;

            int valueStart = start + marker.Length;
            int valueEnd = json.IndexOf('"', valueStart);
            if (valueEnd < 0) return json;

            int base64Len = valueEnd - valueStart;
            if (base64Len <= 64) return json;

            return json.Substring(0, valueStart) + $"<base64:{base64Len} chars>" + json.Substring(valueEnd);
        }
    }
}
