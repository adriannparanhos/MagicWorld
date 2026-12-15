using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using MagicWorld.Magic.Core;

namespace MagicWorld.Magic.Voice
{
    /// <summary>
    /// Parser em tempo real do Dialeto Mágico oficial (MAGIC_SYSTEM_REFERENCE.md).
    /// Interpreta palavra por palavra (incluindo aliases fonéticos em PT-BR), preenche automaticamente
    /// 2 elementos ao ouvir qualquer uma das 21 palavras de fusão e dispara OnBlueprintUpdated / OnSpellFinalized.
    /// </summary>
    public sealed class ArcaneVoiceParser
    {
        private static readonly Dictionary<string, MagicElement> ElementAliases = new Dictionary<string, MagicElement>
        {
            { "aqua", MagicElement.Aqua }, { "agua", MagicElement.Aqua }, { "acua", MagicElement.Aqua },
            { "ignis", MagicElement.Ignis }, { "ignes", MagicElement.Ignis }, { "iginis", MagicElement.Ignis }, { "ines", MagicElement.Ignis }, { "fogo", MagicElement.Ignis },
            { "terra", MagicElement.Terra }, { "tera", MagicElement.Terra }, { "pedra", MagicElement.Terra },
            { "ventus", MagicElement.Ventus }, { "vento", MagicElement.Ventus }, { "ventos", MagicElement.Ventus },
            { "lux", MagicElement.Lux }, { "luz", MagicElement.Lux }, { "lucs", MagicElement.Lux },
            { "umbra", MagicElement.Umbra }, { "ombra", MagicElement.Umbra }, { "trevas", MagicElement.Umbra }, { "sombra", MagicElement.Umbra },
            { "gravis", MagicElement.Gravis }, { "graves", MagicElement.Gravis }, { "gravidade", MagicElement.Gravis }
        };

        private static readonly Dictionary<string, ElementalFusion> FusionAliases = new Dictionary<string, ElementalFusion>
        {
            { "glacies", ElementalFusion.Glacies }, { "glacias", ElementalFusion.Glacies }, { "gelo", ElementalFusion.Glacies },
            { "nebula", ElementalFusion.Nebula }, { "vapor", ElementalFusion.Nebula },
            { "lutum", MagicElementFusionOr(ElementalFusion.Lutum) }, { "luto", ElementalFusion.Lutum }, { "lama", ElementalFusion.Lutum },
            { "prisma", ElementalFusion.Prisma },
            { "venenum", ElementalFusion.Venenum }, { "veneno", ElementalFusion.Venenum }, { "acido", ElementalFusion.Venenum },
            { "abyssus", ElementalFusion.Abyssus }, { "abissos", ElementalFusion.Abyssus }, { "abismo", ElementalFusion.Abyssus }, { "maremoto", ElementalFusion.Abyssus },
            { "vulcan", ElementalFusion.Vulcan }, { "vulcao", ElementalFusion.Vulcan }, { "magma", ElementalFusion.Vulcan },
            { "inferna", ElementalFusion.Inferna }, { "inferno", ElementalFusion.Inferna },
            { "solis", ElementalFusion.Solis }, { "sol", ElementalFusion.Solis }, { "plasma", ElementalFusion.Solis },
            { "cineris", ElementalFusion.Cineris }, { "cinzas", ElementalFusion.Cineris },
            { "stella", ElementalFusion.Stella }, { "estela", ElementalFusion.Stella }, { "estrela", ElementalFusion.Stella }, { "meteoro", ElementalFusion.Stella },
            { "arena", ElementalFusion.Arena }, { "areia", ElementalFusion.Arena },
            { "crysta", ElementalFusion.Crysta }, { "crista", ElementalFusion.Crysta }, { "cristal", ElementalFusion.Crysta },
            { "obside", ElementalFusion.Obside }, { "obsidiana", ElementalFusion.Obside },
            { "seismos", ElementalFusion.Seismos }, { "sismo", ElementalFusion.Seismos }, { "terremoto", ElementalFusion.Seismos },
            { "fulgur", ElementalFusion.Fulgur }, { "relampago", ElementalFusion.Fulgur }, { "raio", ElementalFusion.Fulgur },
            { "vacuus", ElementalFusion.Vacuus }, { "vacuo", ElementalFusion.Vacuus },
            { "vortex", ElementalFusion.Vortex }, { "vortice", ElementalFusion.Vortex }, { "tornado", ElementalFusion.Vortex },
            { "eclipsa", ElementalFusion.Eclipsa }, { "eclipse", ElementalFusion.Eclipsa },
            { "quasar", ElementalFusion.Quasar }, { "pulsar", ElementalFusion.Quasar },
            { "nihil", ElementalFusion.Nihil }, { "niil", ElementalFusion.Nihil }
        };

        private static readonly Dictionary<string, InvocationShape> ShapeAliases = new Dictionary<string, InvocationShape>
        {
            { "orbis", InvocationShape.Orbis }, { "orbe", InvocationShape.Orbis }, { "orbes", InvocationShape.Orbis }, { "circulo", InvocationShape.Orbis }, { "aura", InvocationShape.Orbis }, { "escudo", InvocationShape.Orbis },
            { "trias", InvocationShape.Trias }, { "triangulo", InvocationShape.Trias }, { "triade", InvocationShape.Trias },
            { "penta", InvocationShape.Penta }, { "pentagrama", InvocationShape.Penta },
            { "quadra", InvocationShape.Quadra }, { "quadrado", InvocationShape.Quadra }, { "muro", InvocationShape.Quadra }, { "muralha", InvocationShape.Quadra }, { "cerco", InvocationShape.Quadra }, { "prisao", InvocationShape.Quadra }, { "jaula", InvocationShape.Quadra },
            { "saltus", InvocationShape.Saltus }, { "salto", InvocationShape.Saltus }, { "dash", InvocationShape.Saltus }, { "teleporte", InvocationShape.Saltus },
            { "custos", InvocationShape.Custos }, { "sentinela", InvocationShape.Custos }, { "totem", InvocationShape.Custos }, { "invocar", InvocationShape.Custos }
        };

        private static readonly HashSet<string> TriggerChainAliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "trigger", "gatilho", "encadear"
        };

        private static readonly HashSet<string> HostChainAliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "host", "hospedeiro", "portador", "acoplar"
        };

        private static readonly HashSet<string> ParryAliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "veto", "parry", "rebater"
        };

        private static readonly Dictionary<string, SpellTrajectory> TrajectoryAliases = new Dictionary<string, SpellTrajectory>
        {
            { "vor", SpellTrajectory.Vor }, { "for", SpellTrajectory.Vor }, { "direto", SpellTrajectory.Vor }, { "reto", SpellTrajectory.Vor }, { "frente", SpellTrajectory.Vor },
            { "sequor", SpellTrajectory.Sequor }, { "secor", SpellTrajectory.Sequor }, { "seguir", SpellTrajectory.Sequor }, { "perseguidor", SpellTrajectory.Sequor }, { "teleguiado", SpellTrajectory.Sequor },
            { "spargo", SpellTrajectory.Spargo }, { "espargo", SpellTrajectory.Spargo }, { "leque", SpellTrajectory.Spargo }, { "espalhar", SpellTrajectory.Spargo }, { "triplo", SpellTrajectory.Spargo },
            { "reverbero", SpellTrajectory.Reverbero }, { "ricochete", SpellTrajectory.Reverbero }, { "quicar", SpellTrajectory.Reverbero }, { "rebater", SpellTrajectory.Reverbero },
            { "redeo", SpellTrajectory.Redeo }, { "bumerangue", SpellTrajectory.Redeo }, { "retorno", SpellTrajectory.Redeo }
        };

        private static readonly Dictionary<string, OuterRingTrigger> TriggerAliases = new Dictionary<string, OuterRingTrigger>
        {
            { "clavis", OuterRingTrigger.Clavis }, { "claves", OuterRingTrigger.Clavis }, { "fechado", OuterRingTrigger.Clavis },
            { "porta", OuterRingTrigger.Porta }, { "aberto", OuterRingTrigger.Porta }, { "armadilha", OuterRingTrigger.Porta }
        };

        private static readonly Dictionary<string, CastLocation> LocationAliases = new Dictionary<string, CastLocation>
        {
            { "locus", CastLocation.Locus }, { "locos", CastLocation.Locus }, { "local", CastLocation.Locus }, { "cajado", CastLocation.Locus }, { "mira", CastLocation.Locus }, { "alvo", CastLocation.Locus },
            { "surgo", CastLocation.Surgo }, { "surgir", CastLocation.Surgo }, { "subir", CastLocation.Surgo }, { "chao", CastLocation.Surgo }, { "barreira", CastLocation.Surgo },
            { "cado", CastLocation.Cado }, { "cair", CastLocation.Cado }, { "ceu", CastLocation.Cado },
            { "circum", CastLocation.Circum }, { "pinca", CastLocation.Circum }, { "lateral", CastLocation.Circum },
            { "pons", CastLocation.Pons }, { "ponte", CastLocation.Pons }, { "rampa", CastLocation.Pons }, { "escada", CastLocation.Pons },
            { "columna", CastLocation.Columna }, { "coluna", CastLocation.Columna }, { "pilar", CastLocation.Columna }, { "elevador", CastLocation.Columna }
        };

        private static readonly Dictionary<string, SpellEffectMode> EffectAliases = new Dictionary<string, SpellEffectMode>
        {
            { "flux", SpellEffectMode.Flux }, { "fluxo", SpellEffectMode.Flux }, { "continuo", SpellEffectMode.Flux }, { "feixe", SpellEffectMode.Flux }, { "manter", SpellEffectMode.Flux },
            { "pulsus", SpellEffectMode.Pulsus }, { "pulso", SpellEffectMode.Pulsus }, { "pulsos", SpellEffectMode.Pulsus }, { "rajada", SpellEffectMode.Pulsus }, { "repulsao", SpellEffectMode.Pulsus },
            { "fragor", SpellEffectMode.Fragor }, { "explosivo", SpellEffectMode.Fragor }, { "explosao", SpellEffectMode.Fragor }, { "retaliacao", SpellEffectMode.Fragor }, { "estouro", SpellEffectMode.Fragor },
            { "muta", SpellEffectMode.Muta }, { "bomba", SpellEffectMode.Muta }, { "adesiva", SpellEffectMode.Muta }
        };

        private SpellBlueprint _currentDraft;
        private int _lastProcessedTokenCount;
        private bool _hasExplicitTrigger;

        public SpellBlueprint CurrentDraft => _currentDraft;
        public bool HasRecognizedWords { get; private set; }

        public event Action<SpellBlueprint> OnBlueprintUpdated;
        public event Action<SpellBlueprint> OnSpellFinalized;

        private static ElementalFusion MagicElementFusionOr(ElementalFusion f) => f;

        public void ResetDraft()
        {
            _currentDraft = new SpellBlueprint
            {
                outerTrigger = OuterRingTrigger.Clavis,
                combineMode = CircleCombineMode.Fusion,
                circles = new List<MagicCircleData>()
            };
            _lastProcessedTokenCount = 0;
            _hasExplicitTrigger = false;
            HasRecognizedWords = false;
        }

        /// <summary>
        /// Processa uma transcrição parcial ou completa em tempo real (a cada palavra reconhecida).
        /// </summary>
        public bool ProcessTranscript(string rawTranscript, bool finalizeIfTriggered = true)
        {
            if (_currentDraft == null) ResetDraft();
            string[] tokens = Tokenize(rawTranscript);
            if (tokens.Length == 0) return false;

            // Reconstrói deterministicamente a partir do texto acumulado para tolerar correções do DictationRecognizer
            SpellBlueprint parsed = ParseTokens(tokens, out bool recognizedAny, out bool hitTrigger);
            if (!recognizedAny) return false;

            _currentDraft = parsed;
            HasRecognizedWords = true;
            _hasExplicitTrigger = hitTrigger;

            if (tokens.Length != _lastProcessedTokenCount || hitTrigger)
            {
                _lastProcessedTokenCount = tokens.Length;
                OnBlueprintUpdated?.Invoke(_currentDraft.Clone());
            }

            if (finalizeIfTriggered && hitTrigger)
            {
                FinalizeDraft();
            }

            return true;
        }

        public SpellBlueprint FinalizeDraft()
        {
            if (_currentDraft == null || !HasRecognizedWords) return null;
            _currentDraft.Sanitize();
            SpellBlueprint finalized = _currentDraft.Clone();
            OnSpellFinalized?.Invoke(finalized);
            return finalized;
        }

        /// <summary>
        /// Converte diretamente uma frase completa do dialeto em um SpellBlueprint válido.
        /// </summary>
        public SpellBlueprint ParsePhrase(string phrase)
        {
            string[] tokens = Tokenize(phrase);
            SpellBlueprint bp = ParseTokens(tokens, out bool any, out _);
            if (!any) return null;
            bp.Sanitize();
            return bp;
        }

        private static int FindCurrentFusionGroupStart(SpellBlueprint bp)
        {
            int start = bp.circles.Count - 1;
            while (start > 0 && bp.GetLinkMode(start - 1) == CircleCombineMode.Fusion)
            {
                start--;
            }
            return start < 0 ? 0 : start;
        }

        private static SpellBlueprint ParseTokens(string[] tokens, out bool recognizedAny, out bool hasTrigger)
        {
            recognizedAny = false;
            hasTrigger = false;

            SpellBlueprint bp = new SpellBlueprint
            {
                outerTrigger = OuterRingTrigger.Clavis,
                combineMode = CircleCombineMode.Fusion,
                circles = new List<MagicCircleData>()
            };

            MagicCircleData active = new MagicCircleData { element = MagicElement.None };
            bool activeHasElement = false;
            bool activeHasShape = false;

            for (int i = 0; i < tokens.Length; i++)
            {
                string tok = tokens[i];
                if (string.IsNullOrEmpty(tok)) continue;

                // 1. Palavra de Fusão direta (ex: "Glacies") -> preenche automaticamente os 2 elementos em 2 círculos ligados!
                if (FusionAliases.TryGetValue(tok, out ElementalFusion fusion) &&
                    ElementalFusionResolver.TryGetFusionComponents(fusion, out MagicElement eA, out MagicElement eB))
                {
                    recognizedAny = true;
                    active.element = eA;
                    activeHasElement = true;
                    if (bp.circles.Count == 0) bp.circles.Add(active);

                    if (bp.circles.Count < SpellBlueprint.MaxCircles)
                    {
                        MagicCircleData second = active.Clone();
                        second.element = eB;
                        bp.circles.Add(second);
                        active = second;
                        activeHasElement = true;
                    }
                    continue;
                }

                // 2. Elemento Base (se o círculo atual já tem outro elemento, abre um novo círculo até 3!)
                if (ElementAliases.TryGetValue(tok, out MagicElement elem))
                {
                    recognizedAny = true;
                    if (!activeHasElement)
                    {
                        active.element = elem;
                        activeHasElement = true;
                        if (bp.circles.Count == 0) bp.circles.Add(active);
                    }
                    else if (bp.circles.Count < SpellBlueprint.MaxCircles)
                    {
                        MagicCircleData next = active.Clone();
                        next.element = elem;
                        bp.circles.Add(next);
                        active = next;
                        activeHasElement = true;
                    }
                    continue;
                }

                // 3. Forma (Orbis, Trias, Penta, Quadra, Saltus, Custos)
                if (ShapeAliases.TryGetValue(tok, out InvocationShape shape))
                {
                    recognizedAny = true;
                    if (bp.circles.Count == 0) bp.circles.Add(active);
                    if (!activeHasShape)
                    {
                        // Aplica forma apenas ao grupo atual de círculos em Fusão
                        int groupStart = FindCurrentFusionGroupStart(bp);
                        for (int c = groupStart; c < bp.circles.Count; c++) bp.circles[c].shape = shape;
                        activeHasShape = true;
                    }
                    else if (bp.circles.Count < SpellBlueprint.MaxCircles)
                    {
                        MagicCircleData next = active.Clone();
                        next.shape = shape;
                        bp.circles.Add(next);
                        active = next;
                    }
                    else
                    {
                        active.shape = shape;
                    }
                    continue;
                }

                // 4. Trajetória Tática
                if (TrajectoryAliases.TryGetValue(tok, out SpellTrajectory traj))
                {
                    recognizedAny = true;
                    if (bp.circles.Count == 0) bp.circles.Add(active);
                    int groupStart = FindCurrentFusionGroupStart(bp);
                    for (int c = groupStart; c < bp.circles.Count; c++) bp.circles[c].trajectory = traj;
                    continue;
                }

                // 5. Localização (Pons / Columna automaticamente implicam Quadra se nenhuma forma foi dita ainda)
                if (LocationAliases.TryGetValue(tok, out CastLocation loc))
                {
                    recognizedAny = true;
                    if (bp.circles.Count == 0) bp.circles.Add(active);
                    int groupStart = FindCurrentFusionGroupStart(bp);
                    for (int c = groupStart; c < bp.circles.Count; c++)
                    {
                        bp.circles[c].location = loc;
                        if (!activeHasShape && (loc == CastLocation.Pons || loc == CastLocation.Columna))
                            bp.circles[c].shape = InvocationShape.Quadra;
                    }
                    continue;
                }

                // 6. Efeito
                if (EffectAliases.TryGetValue(tok, out SpellEffectMode eff))
                {
                    recognizedAny = true;
                    if (bp.circles.Count == 0) bp.circles.Add(active);
                    int groupStart = FindCurrentFusionGroupStart(bp);
                    for (int c = groupStart; c < bp.circles.Count; c++) bp.circles[c].effectMode = eff;
                    continue;
                }

                // 0. Encadeamento no Impacto (Trigger / Gatilho) -> conecta o círculo atual ao próximo via link01 ou link12!
                if (TriggerChainAliases.Contains(tok))
                {
                    recognizedAny = true;
                    if (bp.circles.Count == 0) bp.circles.Add(active);
                    int linkIdx = UnityEngine.Mathf.Clamp(bp.circles.Count - 1, 0, 1);
                    bp.SetLinkMode(linkIdx, CircleCombineMode.OnHitTrigger);
                    if (bp.circles.Count < SpellBlueprint.MaxCircles)
                    {
                        active = new MagicCircleData { element = MagicElement.None };
                        activeHasElement = false;
                        activeHasShape = false;
                        bp.circles.Add(active);
                    }
                    continue;
                }

                // 0b. Hospedeiro (Host / Hospedeiro) -> conecta o círculo atual ao próximo via link01 ou link12!
                if (HostChainAliases.Contains(tok))
                {
                    recognizedAny = true;
                    if (bp.circles.Count == 0) bp.circles.Add(active);
                    int linkIdx = UnityEngine.Mathf.Clamp(bp.circles.Count - 1, 0, 1);
                    bp.SetLinkMode(linkIdx, CircleCombineMode.Host);
                    if (bp.circles.Count < SpellBlueprint.MaxCircles)
                    {
                        active = new MagicCircleData { element = MagicElement.None };
                        activeHasElement = false;
                        activeHasShape = false;
                        bp.circles.Add(active);
                    }
                    continue;
                }

                // 7. Gatilho Externo (Clavis / Porta)
                if (TriggerAliases.TryGetValue(tok, out OuterRingTrigger trig))
                {
                    recognizedAny = true;
                    hasTrigger = true;
                    if (bp.circles.Count == 0) bp.circles.Add(active);
                    bp.outerTrigger = trig;
                }
            }

            if (recognizedAny)
            {
                for (int c = 0; c < bp.circles.Count; c++)
                {
                    if (bp.circles[c].element == MagicElement.None)
                        bp.circles[c].element = MagicElement.Ignis;
                }
            }

            return bp;
        }

        public static List<string> GetAllDialectKeywords()
        {
            HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string k in ElementAliases.Keys) set.Add(k);
            foreach (string k in FusionAliases.Keys) set.Add(k);
            foreach (string k in ShapeAliases.Keys) set.Add(k);
            foreach (string k in TrajectoryAliases.Keys) set.Add(k);
            foreach (string k in LocationAliases.Keys) set.Add(k);
            foreach (string k in EffectAliases.Keys) set.Add(k);
            foreach (string k in TriggerAliases.Keys) set.Add(k);
            foreach (string k in TriggerChainAliases) set.Add(k);
            foreach (string k in HostChainAliases) set.Add(k);
            foreach (string k in ParryAliases) set.Add(k);
            return new List<string>(set);
        }

        public static string[] Tokenize(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return Array.Empty<string>();
            string formD = input.Normalize(NormalizationForm.FormD);
            StringBuilder sb = new StringBuilder(formD.Length);
            for (int i = 0; i < formD.Length; i++)
            {
                char ch = formD[i];
                UnicodeCategory cat = CharUnicodeInfo.GetUnicodeCategory(ch);
                if (cat == UnicodeCategory.NonSpacingMark) continue;
                if (char.IsLetterOrDigit(ch)) sb.Append(char.ToLowerInvariant(ch));
                else sb.Append(' ');
            }
            return sb.ToString().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        }
    }
}
