using System;
using System.Text;
using System.Threading.Tasks;
using MagicWorld.Voice;
using UnityEngine;
using UnityEngine.Networking;

namespace MagicWorld.WitchHatMagic
{
    public sealed class AtelierAICompileResult
    {
        public CompiledAtelierSpell compiled;
        public bool usedAI;
        public string statusNote;
    }

    /// <summary>
    /// Compilador de Engenharia Mágica via Gemini (gemini-3.5-flash-lite).
    /// Envia MagicEngineeringRulebook.txt + AtelierSpellBlueprint + métricas pré-calculadas (simetria/aninhamento/ligações)
    /// e retorna um CompiledAtelierSpell validado/clamped, com fallback automático para o compilador local determinístico.
    /// </summary>
    public sealed class AtelierAISpellCompiler
    {
        [Serializable]
        private sealed class PromptPayload
        {
            public float precalculatedSymmetryScore;
            public float sizePowerMultiplier;
            public float linkBonusMultiplier;
            public int nestedLayerCount;
            public int chainedLinkCount;
            public bool hasOpenRing;
            public string suggestedManifestationByRulebook;
            public AtelierSpellBlueprint blueprint;
        }

        [Serializable]
        private sealed class GeminiResponse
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

        private readonly AIConfig _aiConfig;
        private readonly string _rulebookText;

        public AtelierAISpellCompiler(AIConfig aiConfig)
        {
            _aiConfig = aiConfig;
            TextAsset asset = Resources.Load<TextAsset>("MagicEngineeringRulebook");
            _rulebookText = asset != null && !string.IsNullOrWhiteSpace(asset.text)
                ? asset.text
                : "Analise o AtelierSpellBlueprint e retorne um JSON CompiledAtelierSpell valido em portugues.";
        }

        public async Task<AtelierAICompileResult> CompileAsync(AtelierSpellBlueprint blueprint)
        {
            // Pré-cálculo determinístico em C# (simetria, aninhamento, ligações, counter-signature e fallback)
            CompiledAtelierSpell localCompiled = AtelierSpellCompiler.Compile(blueprint);
            if (blueprint == null || blueprint.IsEmpty)
            {
                return new AtelierAICompileResult
                {
                    compiled = localCompiled,
                    usedAI = false,
                    statusNote = "Diagrama vazio (local)."
                };
            }

            if (_aiConfig == null || !_aiConfig.HasApiKey)
            {
                string reason = "Sem API Key configurada no AIConfig";
                Debug.LogWarning($"[AtelierAI] FALLBACK LOCAL ATIVADO — Motivo: {reason}");
                return new AtelierAICompileResult
                {
                    compiled = localCompiled,
                    usedAI = false,
                    statusNote = "Sem API Key no AIConfig — compilado localmente."
                };
            }

            string modelName = _aiConfig.ModelName.Trim();
            string apiKey = _aiConfig.GeminiApiKey.Trim();
            string safeUrl = $"https://generativelanguage.googleapis.com/v1beta/models/{modelName}:generateContent";
            string fullUrl = $"{safeUrl}?key={apiKey}";

            PromptPayload payload = new PromptPayload
            {
                precalculatedSymmetryScore = localCompiled.symmetryScore,
                sizePowerMultiplier = localCompiled.sizePowerMultiplier,
                linkBonusMultiplier = localCompiled.linkBonusMultiplier,
                nestedLayerCount = localCompiled.nestedLayerCount,
                chainedLinkCount = localCompiled.chainedLinkCount,
                hasOpenRing = blueprint.HasOpenRing,
                suggestedManifestationByRulebook = localCompiled.manifestationType,
                blueprint = blueprint
            };

            string userJson = JsonUtility.ToJson(payload, false);
            Debug.Log($"[AtelierAI -> INPUT] ({modelName})\n{JsonUtility.ToJson(payload, true)}");
            string requestBody = BuildGeminiRequestJson(_rulebookText, userJson);

            try
            {
                using (UnityWebRequest req = new UnityWebRequest(fullUrl, "POST"))
                {
                    byte[] bodyBytes = Encoding.UTF8.GetBytes(requestBody);
                    req.uploadHandler = new UploadHandlerRaw(bodyBytes);
                    req.downloadHandler = new DownloadHandlerBuffer();
                    req.SetRequestHeader("Content-Type", "application/json");
                    req.timeout = _aiConfig.RequestTimeoutSeconds;

                    UnityWebRequestAsyncOperation op = req.SendWebRequest();
                    while (!op.isDone) await Task.Yield();

                    if (req.result != UnityWebRequest.Result.Success)
                    {
                        string reason = $"HTTP {req.responseCode} em {safeUrl} — {req.downloadHandler?.text}";
                        Debug.LogError($"[AtelierAISpellCompiler] Erro HTTP ({req.responseCode}) em {safeUrl}\nResposta: {req.downloadHandler?.text}");
                        Debug.LogWarning($"[AtelierAI] FALLBACK LOCAL ATIVADO — Motivo: {reason}");
                        return new AtelierAICompileResult
                        {
                            compiled = localCompiled,
                            usedAI = false,
                            statusNote = $"Fallback local (HTTP {req.responseCode})."
                        };
                    }

                    string rawResponse = req.downloadHandler.text;
                    string modelJson = ExtractModelText(rawResponse);
                    if (string.IsNullOrWhiteSpace(modelJson))
                    {
                        Debug.LogWarning($"[AtelierAI] FALLBACK LOCAL ATIVADO — Motivo: Resposta vazia da IA (raw: {rawResponse})");
                        return new AtelierAICompileResult
                        {
                            compiled = localCompiled,
                            usedAI = false,
                            statusNote = "Fallback local (resposta vazia)."
                        };
                    }

                    Debug.Log($"[AtelierAI <- RAW OUTPUT]\n{modelJson}");

                    CompiledAtelierSpell aiSpell = JsonUtility.FromJson<CompiledAtelierSpell>(StripCodeFences(modelJson));
                    if (aiSpell == null)
                    {
                        Debug.LogWarning($"[AtelierAI] FALLBACK LOCAL ATIVADO — Motivo: Falha ao parsear JSON retornado pela IA.");
                        return new AtelierAICompileResult
                        {
                            compiled = localCompiled,
                            usedAI = false,
                            statusNote = "Fallback local (JSON invalido)."
                        };
                    }

                    // Se simetria < 0.45 ou colapso local, garantir BoomerangUnstable conforme a lei física!
                    if (localCompiled.symmetryScore < 0.45f || localCompiled.manifestationType == "BoomerangUnstable")
                    {
                        aiSpell.manifestationType = "BoomerangUnstable";
                    }

                    // Preservar métricas geométricas autoritativas calculadas em C# e validar orçamento PvP
                    aiSpell.symmetryScore = localCompiled.symmetryScore;
                    aiSpell.sizePowerMultiplier = localCompiled.sizePowerMultiplier;
                    aiSpell.linkBonusMultiplier = localCompiled.linkBonusMultiplier;
                    aiSpell.nestedLayerCount = localCompiled.nestedLayerCount;
                    aiSpell.chainedLinkCount = localCompiled.chainedLinkCount;
                    aiSpell.counterSignature = localCompiled.counterSignature;
                    aiSpell.startsArmed = blueprint.HasOpenRing;
                    aiSpell.compiledByAI = true;
                    aiSpell.source = blueprint;
                    aiSpell.ValidateAndClamp();

                    Debug.Log(
                        $"[AtelierAI <- INTERPRETAÇÃO]\n" +
                        $"• Manifestação: {aiSpell.manifestationType} ({aiSpell.GetManifestationLabelPt()}) | Secundário: {(string.IsNullOrEmpty(aiSpell.secondaryEffect) ? "Nenhum" : aiSpell.secondaryEffect)}\n" +
                        $"• Estabilidade: {aiSpell.stabilityStatus} | Mana: {Mathf.CeilToInt(aiSpell.manaCost)} MP | Dano: {Mathf.RoundToInt(aiSpell.damage)} | Duração: {aiSpell.duration:0.0}s\n" +
                        $"• Parecer do Grimório: {aiSpell.grimoireAnalysisPt}\n" +
                        $"• Intenção Livre da IA (aiRawDesignIntent):\n{(string.IsNullOrWhiteSpace(aiSpell.aiRawDesignIntent) ? "(não preenchido)" : aiSpell.aiRawDesignIntent)}");

                    return new AtelierAICompileResult
                    {
                        compiled = aiSpell,
                        usedAI = true,
                        statusNote = $"Compilado via IA ({modelName})."
                    };
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[AtelierAISpellCompiler] Excecao: {ex.Message}");
                Debug.LogWarning($"[AtelierAI] FALLBACK LOCAL ATIVADO — Motivo: Excecao de rede ({ex.Message})");
                return new AtelierAICompileResult
                {
                    compiled = localCompiled,
                    usedAI = false,
                    statusNote = "Fallback local (excecao de rede)."
                };
            }
        }

        private static string BuildGeminiRequestJson(string systemInstruction, string userPrompt)
        {
            string sysEsc = EscapeJson(systemInstruction);
            string usrEsc = EscapeJson("DIAGRAMA DO JOGADOR PARA COMPILAR:\n" + userPrompt);
            return "{" +
                   "\"systemInstruction\":{\"parts\":[{\"text\":\"" + sysEsc + "\"}]}," +
                   "\"contents\":[{\"role\":\"user\",\"parts\":[{\"text\":\"" + usrEsc + "\"}]}]," +
                   "\"generationConfig\":{\"temperature\":0.35,\"maxOutputTokens\":1000,\"responseMimeType\":\"application/json\"}" +
                   "}";
        }

        private static string ExtractModelText(string responseJson)
        {
            if (string.IsNullOrWhiteSpace(responseJson)) return null;
            GeminiResponse parsed = JsonUtility.FromJson<GeminiResponse>(responseJson);
            if (parsed?.candidates == null || parsed.candidates.Length == 0) return null;
            GeminiPart[] parts = parsed.candidates[0]?.content?.parts;
            if (parts == null || parts.Length == 0) return null;
            return parts[0]?.text;
        }

        private static string StripCodeFences(string text)
        {
            string s = text.Trim();
            if (s.StartsWith("```"))
            {
                int firstNl = s.IndexOf('\n');
                if (firstNl >= 0) s = s.Substring(firstNl + 1);
                if (s.EndsWith("```")) s = s.Substring(0, s.Length - 3);
            }
            return s.Trim();
        }

        private static string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            StringBuilder sb = new StringBuilder(s.Length + 32);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 32) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }
    }
}
