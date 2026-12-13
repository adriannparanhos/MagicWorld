using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace MagicWorld.WitchHatMagic
{
    public enum GraphManifestationType
    {
        SelfFlight,
        StoneCage,
        ElementalCeiling,
        GroundEruption,
        ContinuousStream,
        FreezeBlock,
        SolidWall,
        VortexField,
        BoomerangUnstable,
        Projectile,
        AreaBurst,
        SelfShield,
        SelfHeal,
        PureDischarge
    }

    [Serializable]
    public sealed class NestedGlyphEffect
    {
        public SigilElement sigil;
        public string labelPt;
        public Color color;
        public bool dealsFireDoT;
        public bool slowsOrFreezes;
        public bool pullsEnemies;
        public bool pushesEnemies;
        public bool healsCaster;
    }

    [Serializable]
    public sealed class CompiledGlyphStep
    {
        public int stepIndex;
        public int sourceGlyphId;
        public SigilElement sigil;
        public GraphManifestationType manifestation;
        public int amplificationCount = 1;
        public float symmetryScore = 1f;
        public float ringRadius = 0.5f;
        public float damage;
        public float areaRadius;
        public float duration;
        public float speed;
        public float scale;
        public float impulseForce;
        public float healOrShieldAmount;
        public float manaCost;
        public Color primaryColor;
        public Color secondaryColor;
        public CounterSignature counterSignature;
        public string keystonesSummaryPt;
        public bool triggersOnPreviousHit;
        public List<NestedGlyphEffect> attachedNestedEffects = new List<NestedGlyphEffect>();

        public bool IsBodyEffect =>
            manifestation == GraphManifestationType.SelfFlight ||
            manifestation == GraphManifestationType.SelfShield ||
            manifestation == GraphManifestationType.SelfHeal;

        public bool IsTravellingProjectile =>
            manifestation == GraphManifestationType.Projectile;

        public string GetManifestationLabelPt()
        {
            switch (manifestation)
            {
                case GraphManifestationType.SelfFlight: return $"Voo ({duration:0}s)";
                case GraphManifestationType.StoneCage: return "Prisão Sólida";
                case GraphManifestationType.ElementalCeiling: return "Teto Elemental";
                case GraphManifestationType.GroundEruption: return "Erupção Terrestre";
                case GraphManifestationType.ContinuousStream: return "Jato Contínuo";
                case GraphManifestationType.FreezeBlock: return "Bloco de Congelamento";
                case GraphManifestationType.SolidWall: return "Muralha Sólida";
                case GraphManifestationType.VortexField: return "Campo Vórtice";
                case GraphManifestationType.BoomerangUnstable: return "Bumerangue Instável";
                case GraphManifestationType.Projectile: return "Projétil Condensado";
                case GraphManifestationType.AreaBurst: return "Explosão em Área";
                case GraphManifestationType.SelfShield: return "Escudo Elemental";
                case GraphManifestationType.SelfHeal: return "Restauração";
                case GraphManifestationType.PureDischarge: return "Descarga Elemental";
                default: return manifestation.ToString();
            }
        }
    }

    [Serializable]
    public sealed class CompiledSpellGraph
    {
        public string spellName;
        public List<CompiledGlyphStep> steps = new List<CompiledGlyphStep>();
        public float totalManaCost;
        public float totalCooldown;
        public float overallSymmetry = 1f;
        public bool startsArmed;
        public string stabilityLabel = "[ESTÁVEL]";
        public Color primaryColor = new Color(1f, 0.5f, 0.2f, 1f);

        [NonSerialized] public AtelierSpellBlueprint source;

        public bool IsEmpty => steps == null || steps.Count == 0;

        public Color GetStatusColor()
        {
            if (startsArmed) return new Color(0.35f, 0.88f, 1f, 1f);
            if (stabilityLabel.Contains("COLAPSO")) return new Color(1f, 0.28f, 0.30f, 1f);
            if (stabilityLabel.Contains("INSTÁVEL")) return new Color(1f, 0.78f, 0.22f, 1f);
            return new Color(0.35f, 0.96f, 0.50f, 1f);
        }

        public string BuildCircuitFlowText()
        {
            if (IsEmpty) return "Desenhe um Anel, escolha um Selo e posicione Signos.";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < steps.Count; i++)
            {
                CompiledGlyphStep st = steps[i];
                string amp = st.amplificationCount > 1 ? $" x{st.amplificationCount} AMPLIFICADO" : string.Empty;
                string ks = string.IsNullOrEmpty(st.keystonesSummaryPt) ? "Puro" : st.keystonesSummaryPt;
                string trigger = i > 0 ? (st.triggersOnPreviousHit ? " (ao impactar)" : " (em cadeia)") : string.Empty;
                string nested = st.attachedNestedEffects.Count > 0 ? $" + {st.attachedNestedEffects[0].labelPt}" : string.Empty;

                sb.Append($"{i + 1}. [{GetSigilPt(st.sigil)}{amp} | {ks}] → {st.GetManifestationLabelPt()}{nested}{trigger}");
                if (i + 1 < steps.Count) sb.AppendLine();
            }
            return sb.ToString();
        }

        public static string GetSigilPt(SigilElement s)
        {
            switch (s)
            {
                case SigilElement.Fire: return "Fogo";
                case SigilElement.Water: return "Água";
                case SigilElement.Earth: return "Terra";
                case SigilElement.Wind: return "Vento";
                case SigilElement.Light: return "Luz";
                default: return s.ToString();
            }
        }
    }

    /// <summary>
    /// Compilador de Grafo Físico 100% determinístico em C# (0ms).
    /// Percorre TODOS os glifos desenhados, funde glifos iguais ligados (Amplificação),
    /// acopla glifos aninhados como efeitos simultâneos e ordena a cadeia de execução via GlyphLink.
    /// </summary>
    public static class AtelierGraphCompiler
    {
        public static CompiledSpellGraph Compile(AtelierSpellBlueprint bp)
        {
            CompiledSpellGraph graph = new CompiledSpellGraph
            {
                source = bp ?? new AtelierSpellBlueprint(),
                spellName = bp != null && !string.IsNullOrWhiteSpace(bp.spellName) ? bp.spellName : "Círculo Arcano"
            };

            if (bp == null || bp.IsEmpty)
            {
                graph.stabilityLabel = "[VAZIO]";
                return graph;
            }

            bp.RecalculateNesting();

            // 1. Separar glifos de topo (top-level) e filhos aninhados (parentGlyphId != -1)
            List<MagicGlyphNode> topLevel = new List<MagicGlyphNode>();
            Dictionary<int, List<MagicGlyphNode>> nestedByParent = new Dictionary<int, List<MagicGlyphNode>>();
            Dictionary<int, MagicGlyphNode> byId = new Dictionary<int, MagicGlyphNode>();

            for (int i = 0; i < bp.glyphs.Count; i++)
            {
                MagicGlyphNode g = bp.glyphs[i];
                byId[g.id] = g;
                if (g.parentGlyphId != -1 && bp.FindGlyph(g.parentGlyphId) != null)
                {
                    if (!nestedByParent.TryGetValue(g.parentGlyphId, out List<MagicGlyphNode> list))
                    {
                        list = new List<MagicGlyphNode>();
                        nestedByParent[g.parentGlyphId] = list;
                    }
                    list.Add(g);
                }
                else
                {
                    topLevel.Add(g);
                }
            }

            if (topLevel.Count == 0) topLevel.Add(bp.glyphs[0]);

            // 2. Construir adjacência de GlyphLink (mapeando glifos filhos ao seu pai de topo se necessário)
            Dictionary<int, List<int>> adj = new Dictionary<int, List<int>>();
            for (int i = 0; i < topLevel.Count; i++) adj[topLevel[i].id] = new List<int>();

            for (int i = 0; i < bp.links.Count; i++)
            {
                int a = ResolveTopParentId(bp.links[i].glyphIdA, byId);
                int b = ResolveTopParentId(bp.links[i].glyphIdB, byId);
                if (a == b || !adj.ContainsKey(a) || !adj.ContainsKey(b)) continue;
                if (!adj[a].Contains(b)) adj[a].Add(b);
                if (!adj[b].Contains(a)) adj[b].Add(a);
            }

            // 3. Escolher glifo raiz (mais próximo do centro; desempate pelo maior raio)
            MagicGlyphNode root = topLevel[0];
            for (int i = 1; i < topLevel.Count; i++)
            {
                MagicGlyphNode cand = topLevel[i];
                float dCand = cand.centerPos.sqrMagnitude;
                float dRoot = root.centerPos.sqrMagnitude;
                if (dCand < dRoot - 0.01f || (Mathf.Abs(dCand - dRoot) <= 0.01f && cand.ringRadius > root.ringRadius))
                    root = cand;
            }

            graph.startsArmed = !root.isRingClosed || bp.HasOpenRing;

            // 4. Travessia BFS por GlyphLink (depois inclui eventuais glifos soltos para NENHUM glifo ser ignorado!)
            List<MagicGlyphNode> orderedTop = new List<MagicGlyphNode>();
            HashSet<int> visited = new HashSet<int>();
            Queue<MagicGlyphNode> queue = new Queue<MagicGlyphNode>();

            queue.Enqueue(root);
            visited.Add(root.id);
            while (queue.Count > 0)
            {
                MagicGlyphNode cur = queue.Dequeue();
                orderedTop.Add(cur);
                if (adj.TryGetValue(cur.id, out List<int> neighbors))
                {
                    for (int i = 0; i < neighbors.Count; i++)
                    {
                        int nid = neighbors[i];
                        if (!visited.Contains(nid) && byId.TryGetValue(nid, out MagicGlyphNode nextNode))
                        {
                            visited.Add(nid);
                            queue.Enqueue(nextNode);
                        }
                    }
                }
            }

            for (int i = 0; i < topLevel.Count; i++)
            {
                if (!visited.Contains(topLevel[i].id))
                {
                    visited.Add(topLevel[i].id);
                    orderedTop.Add(topLevel[i]);
                }
            }

            // 5. Fundir glifos ligados diretamente com o mesmo SigilElement (Amplificação!)
            HashSet<int> mergedIds = new HashSet<int>();
            float symSum = 0f;
            int symCount = 0;
            bool anyUnstableBoomerang = false;

            for (int i = 0; i < orderedTop.Count; i++)
            {
                MagicGlyphNode node = orderedTop[i];
                if (mergedIds.Contains(node.id)) continue;

                List<MagicGlyphNode> cluster = new List<MagicGlyphNode> { node };
                mergedIds.Add(node.id);

                // Busca componente conectado diretamente com o MESMO SigilElement
                Queue<MagicGlyphNode> sameQ = new Queue<MagicGlyphNode>();
                sameQ.Enqueue(node);
                while (sameQ.Count > 0)
                {
                    MagicGlyphNode cur = sameQ.Dequeue();
                    if (!adj.TryGetValue(cur.id, out List<int> nbs)) continue;
                    for (int j = 0; j < nbs.Count; j++)
                    {
                        int nid = nbs[j];
                        if (mergedIds.Contains(nid)) continue;
                        if (byId.TryGetValue(nid, out MagicGlyphNode nb) && nb.centralSigil == node.centralSigil)
                        {
                            mergedIds.Add(nid);
                            cluster.Add(nb);
                            sameQ.Enqueue(nb);
                        }
                    }
                }

                // Coleta filhos aninhados de todos os nós do cluster
                List<MagicGlyphNode> nestedChildren = new List<MagicGlyphNode>();
                for (int c = 0; c < cluster.Count; c++)
                {
                    if (nestedByParent.TryGetValue(cluster[c].id, out List<MagicGlyphNode> kids))
                        nestedChildren.AddRange(kids);
                }

                CompiledGlyphStep step = CompileClusterStep(cluster, nestedChildren, graph.steps.Count);
                if (graph.steps.Count > 0)
                {
                    CompiledGlyphStep prev = graph.steps[graph.steps.Count - 1];
                    step.triggersOnPreviousHit = prev.IsTravellingProjectile || prev.manifestation == GraphManifestationType.GroundEruption;
                }

                // Se um glifo sem signos está ligado a um próximo glifo, anexa o elemento dele como modificador também
                graph.steps.Add(step);
                symSum += step.symmetryScore;
                symCount++;
                if (step.manifestation == GraphManifestationType.BoomerangUnstable) anyUnstableBoomerang = true;
            }

            // 6. Totais do Grafo
            graph.overallSymmetry = symCount > 0 ? Mathf.Clamp01(symSum / symCount) : 1f;
            float mana = 0f;
            for (int i = 0; i < graph.steps.Count; i++) mana += graph.steps[i].manaCost;
            graph.totalManaCost = Mathf.Clamp(mana, 10f, 95f);
            graph.totalCooldown = Mathf.Clamp(1.0f + graph.totalManaCost / 26f, 0.9f, 12f);
            graph.primaryColor = graph.steps.Count > 0 ? graph.steps[0].primaryColor : Color.white;

            if (graph.startsArmed) graph.stabilityLabel = "[ARMADO]";
            else if (anyUnstableBoomerang) graph.stabilityLabel = "[COLAPSO]";
            else if (graph.overallSymmetry < 0.75f) graph.stabilityLabel = "[INSTÁVEL]";
            else graph.stabilityLabel = "[ESTÁVEL]";

            return graph;
        }

        private static CompiledGlyphStep CompileClusterStep(
            List<MagicGlyphNode> cluster,
            List<MagicGlyphNode> nestedChildren,
            int stepIndex)
        {
            // Se houver glifo aninhado, o anel INTERNO (ex: Earth + Expansion) define a estrutura principal
            // e o anel EXTERNO (ex: Fire + Dispersion) vira efeito simultâneo acoplado!
            MagicGlyphNode primaryNode = cluster[0];
            List<MagicGlyphNode> simultaneousAuraNodes = new List<MagicGlyphNode>();

            if (nestedChildren.Count > 0)
            {
                primaryNode = nestedChildren[0];
                simultaneousAuraNodes.Add(cluster[0]);
                for (int i = 1; i < nestedChildren.Count; i++) simultaneousAuraNodes.Add(nestedChildren[i]);
            }

            // Combina todos os keystones do cluster
            List<PlacedKeystone> combinedKeystones = new List<PlacedKeystone>(primaryNode.keystones);
            float maxRadius = primaryNode.ringRadius;
            float symTotal = AtelierSpellCompiler.EvaluateGlyphSymmetry(primaryNode);
            for (int i = 1; i < cluster.Count; i++)
            {
                if (cluster[i].ringRadius > maxRadius) maxRadius = cluster[i].ringRadius;
                symTotal += AtelierSpellCompiler.EvaluateGlyphSymmetry(cluster[i]);
                for (int k = 0; k < cluster[i].keystones.Count; k++)
                    combinedKeystones.Add(cluster[i].keystones[k]);
            }

            float avgSym = Mathf.Clamp01(symTotal / cluster.Count);
            int ampCount = cluster.Count;
            float ampMult = 1f + (ampCount - 1) * 0.65f;
            float sizeMult = Mathf.Lerp(0.65f, 1.85f, Mathf.InverseLerp(0.22f, 0.88f, maxRadius));
            float symMult = Mathf.Lerp(0.65f, 1.15f, avgSym);

            CompiledGlyphStep step = new CompiledGlyphStep
            {
                stepIndex = stepIndex,
                sourceGlyphId = primaryNode.id,
                sigil = primaryNode.centralSigil,
                amplificationCount = ampCount,
                symmetryScore = avgSym,
                ringRadius = maxRadius,
                primaryColor = AtelierLabels.GetSigilColor(primaryNode.centralSigil),
                secondaryColor = simultaneousAuraNodes.Count > 0
                    ? AtelierLabels.GetSigilColor(simultaneousAuraNodes[0].centralSigil)
                    : Color.Lerp(AtelierLabels.GetSigilColor(primaryNode.centralSigil), Color.white, 0.4f)
            };

            if (combinedKeystones.Count > 0)
            {
                step.counterSignature = new CounterSignature
                {
                    isValid = true,
                    sigil = primaryNode.centralSigil,
                    keystone = combinedKeystones[0].type,
                    isReversed = combinedKeystones[0].isReversed
                };
                step.keystonesSummaryPt = BuildKeystonesSummary(combinedKeystones);
            }

            // Determinar Manifestação Física Individual (100% determinístico!)
            step.manifestation = DetermineManifestation(primaryNode.centralSigil, combinedKeystones, avgSym);

            // Anexar efeitos simultâneos de aninhamento
            for (int i = 0; i < simultaneousAuraNodes.Count; i++)
            {
                step.attachedNestedEffects.Add(CreateNestedEffect(simultaneousAuraNodes[i]));
            }

            // Atributos balanceados por tamanho, amplificação e simetria
            step.damage = Mathf.Clamp(15f * sizeMult * ampMult * symMult, 5f, 58f);
            step.areaRadius = Mathf.Clamp(2.3f * sizeMult * (1f + (ampCount - 1) * 0.35f), 1.2f, 8.5f);
            step.duration = Mathf.Clamp(3.5f * sizeMult * (1f + (ampCount - 1) * 0.25f) * symMult, 1.5f, 9.0f);
            step.scale = Mathf.Clamp(0.95f * sizeMult * (1f + (ampCount - 1) * 0.25f), 0.5f, 3.5f);
            step.speed = step.manifestation == GraphManifestationType.Projectile || step.manifestation == GraphManifestationType.BoomerangUnstable
                ? Mathf.Clamp(24f * symMult, 14f, 34f)
                : 0f;
            step.impulseForce = step.manifestation == GraphManifestationType.VortexField ? -15f : 14f * ampMult;
            step.healOrShieldAmount = Mathf.Clamp(20f * sizeMult * ampMult, 10f, 40f);
            step.manaCost = Mathf.Clamp(12f + maxRadius * 20f + (ampCount - 1) * 8f + combinedKeystones.Count * 2.5f + simultaneousAuraNodes.Count * 7f, 10f, 55f);

            if (step.manifestation == GraphManifestationType.SelfFlight)
            {
                step.damage = 0f;
                step.duration = Mathf.Clamp(4.5f * sizeMult * ampMult, 3f, 9f);
            }

            return step;
        }

        private static GraphManifestationType DetermineManifestation(
            SigilElement sigil,
            List<PlacedKeystone> keystones,
            float symmetryScore)
        {
            // 1. Conflito de signos opostos no mesmo anel ou simetria crítica (< 0.45) -> BoomerangUnstable
            if (symmetryScore < 0.45f || HasOpposingKeystones(keystones))
                return GraphManifestationType.BoomerangUnstable;

            // 2. Sem signos -> Descarga Elemental Pura
            if (keystones == null || keystones.Count == 0)
                return GraphManifestationType.PureDischarge;

            bool colNorm = HasKs(keystones, KeystoneType.Column, false);
            bool colRev = HasKs(keystones, KeystoneType.Column, true);
            bool dispNorm = HasKs(keystones, KeystoneType.Dispersion, false);
            bool dispRev = HasKs(keystones, KeystoneType.Dispersion, true);
            bool expNorm = HasKs(keystones, KeystoneType.Expansion, false);
            bool elevNorm = HasKs(keystones, KeystoneType.Elevation, false);
            bool elevRev = HasKs(keystones, KeystoneType.Elevation, true);
            bool pulvNorm = HasKs(keystones, KeystoneType.Pulverize, false);
            bool pulvRev = HasKs(keystones, KeystoneType.Pulverize, true);

            bool hasOffensiveOther = colNorm || dispNorm || dispRev || pulvNorm;

            // 3. Regras individuais exatas:
            if ((sigil == SigilElement.Wind || sigil == SigilElement.Light) && elevNorm && !hasOffensiveOther)
                return GraphManifestationType.SelfFlight;

            if (dispNorm && elevNorm)
                return GraphManifestationType.ElementalCeiling;

            if (expNorm && elevNorm)
                return GraphManifestationType.ElementalCeiling;

            if (expNorm && sigil == SigilElement.Earth)
                return dispRev ? GraphManifestationType.StoneCage : GraphManifestationType.SolidWall;

            if (dispRev && sigil == SigilElement.Earth && !colNorm)
                return GraphManifestationType.StoneCage;

            if (pulvRev)
            {
                if (sigil == SigilElement.Water) return GraphManifestationType.FreezeBlock;
                if (sigil == SigilElement.Earth) return GraphManifestationType.SelfShield;
                if (sigil == SigilElement.Light) return GraphManifestationType.SelfHeal;
                if (sigil == SigilElement.Fire) return GraphManifestationType.BoomerangUnstable;
                return GraphManifestationType.SelfShield;
            }

            if (colNorm)
                return GraphManifestationType.ContinuousStream;

            if (colRev)
                return GraphManifestationType.VortexField;

            if (dispNorm)
                return GraphManifestationType.AreaBurst;

            if (dispRev)
                return GraphManifestationType.Projectile;

            if (elevNorm && (sigil == SigilElement.Earth || sigil == SigilElement.Fire))
                return GraphManifestationType.GroundEruption;

            if (elevRev)
                return GraphManifestationType.ElementalCeiling;

            if (expNorm)
                return GraphManifestationType.SolidWall;

            if (pulvNorm)
                return GraphManifestationType.AreaBurst;

            return GraphManifestationType.PureDischarge;
        }

        private static NestedGlyphEffect CreateNestedEffect(MagicGlyphNode node)
        {
            string sigPt = CompiledSpellGraph.GetSigilPt(node.centralSigil);
            return new NestedGlyphEffect
            {
                sigil = node.centralSigil,
                labelPt = $"Aura de {sigPt}",
                color = AtelierLabels.GetSigilColor(node.centralSigil),
                dealsFireDoT = node.centralSigil == SigilElement.Fire,
                slowsOrFreezes = node.centralSigil == SigilElement.Water,
                pullsEnemies = node.centralSigil == SigilElement.Earth,
                pushesEnemies = node.centralSigil == SigilElement.Wind,
                healsCaster = node.centralSigil == SigilElement.Light
            };
        }

        private static int ResolveTopParentId(int glyphId, Dictionary<int, MagicGlyphNode> byId)
        {
            int cur = glyphId;
            int safety = 0;
            while (safety++ < 10 && byId.TryGetValue(cur, out MagicGlyphNode node) && node.parentGlyphId != -1 && byId.ContainsKey(node.parentGlyphId))
                cur = node.parentGlyphId;
            return cur;
        }

        private static bool HasOpposingKeystones(List<PlacedKeystone> list)
        {
            for (int i = 0; i < list.Count; i++)
                for (int j = i + 1; j < list.Count; j++)
                    if (list[i].type == list[j].type && list[i].isReversed != list[j].isReversed)
                        return true;
            return false;
        }

        private static bool HasKs(List<PlacedKeystone> list, KeystoneType type, bool reversed)
        {
            for (int i = 0; i < list.Count; i++)
                if (list[i].type == type && list[i].isReversed == reversed) return true;
            return false;
        }

        private static string BuildKeystonesSummary(List<PlacedKeystone> list)
        {
            List<string> names = new List<string>();
            for (int i = 0; i < list.Count; i++)
            {
                string n = AtelierLabels.GetKeystoneLabel(list[i].type, list[i].isReversed);
                if (!names.Contains(n)) names.Add(n);
            }
            return string.Join("+", names);
        }
    }
}
