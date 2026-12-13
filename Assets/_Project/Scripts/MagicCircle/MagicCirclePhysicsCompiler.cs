using System;
using System.Collections.Generic;
using MagicWorld.ArcaneLanguage;
using UnityEngine;

namespace MagicWorld.MagicCircle
{
    public enum CircleStabilityStatus
    {
        Stable = 0,
        DirectedLeak = 1,
        CollapseBackfire = 2,
        KineticConflict = 3
    }

    [Serializable]
    public struct CircleAnalysisReport
    {
        public CircleStabilityStatus status;
        public string statusLabel;
        public string summary;
        public ElementalReactionResult reaction;
        public float concentration01;
        public Color primaryColor;

        public Color GetStatusColor()
        {
            switch (status)
            {
                case CircleStabilityStatus.Stable: return new Color(0.35f, 0.96f, 0.50f, 1f);
                case CircleStabilityStatus.DirectedLeak: return new Color(0.35f, 0.85f, 1.0f, 1f);
                case CircleStabilityStatus.KineticConflict: return new Color(1.0f, 0.56f, 0.16f, 1f);
                default: return new Color(1.0f, 0.28f, 0.25f, 1f);
            }
        }
    }

    public sealed class CompiledCircleSpell
    {
        public MagicCircleBlueprint source;
        public CircleAnalysisReport analysis;

        public float manaCost;
        public float cooldown;
        public float damage;
        public float speed;
        public float radius;
        public float duration;
        public float coreScale;

        public Vector2 netArrowVector;
        public bool isJetLeak;
        public bool isFixedTrap;
        public bool hasVortexPull;
        public bool hasOrbitalPush;
        public bool collapsesOnCaster;
        public bool triggersOverloadRecoil;
        public bool isPureHeal;
    }

    /// <summary>
    /// Compila a geometria 2D de um MagicCircleBlueprint em parâmetros físicos determinísticos (0ms).
    /// </summary>
    public static class MagicCirclePhysicsCompiler
    {
        public static CompiledCircleSpell Compile(MagicCircleBlueprint bp)
        {
            CompiledCircleSpell c = new CompiledCircleSpell { source = bp ?? new MagicCircleBlueprint() };
            if (bp == null || bp.IsEmpty)
            {
                c.analysis = new CircleAnalysisReport
                {
                    status = CircleStabilityStatus.CollapseBackfire,
                    statusLabel = "[VAZIO]",
                    summary = "Desenhe um anel, símbolos elementais e vetores na mesa.",
                    primaryColor = Color.gray
                };
                return c;
            }

            // 1. Concentração vs Dispersão baseada na distância dos glifos ao centro
            float avgDist = 0.35f;
            if (bp.glyphs != null && bp.glyphs.Count > 0)
            {
                float sum = 0f;
                for (int i = 0; i < bp.glyphs.Count; i++) sum += bp.glyphs[i].normalizedPos.magnitude;
                avgDist = sum / bp.glyphs.Count;
            }
            float concentration = Mathf.Clamp01(1f - avgDist); // perto do centro (<0.35) => >0.65 alta concentração
            c.analysis.concentration01 = concentration;

            // 2. Conexões Elementais -> ElementalReactionResolver
            List<ArcaneElement> reactionElements = CollectConnectedOrPrimaryElements(bp);
            c.analysis.reaction = ElementalReactionResolver.Resolve(reactionElements);
            c.analysis.primaryColor = ResolveReactionColor(c.analysis.reaction, reactionElements);

            // 3. Setas de Vetor (soma vetorial & conflito cinético)
            Vector2 netArrow = Vector2.zero;
            float totalArrowLen = 0f;
            if (bp.arrows != null)
            {
                for (int i = 0; i < bp.arrows.Count; i++)
                {
                    Vector2 delta = bp.arrows[i].endPos - bp.arrows[i].startPos;
                    netArrow += delta;
                    totalArrowLen += delta.magnitude;
                }
            }
            c.netArrowVector = netArrow;
            bool kineticConflict = bp.arrows != null && bp.arrows.Count >= 2 && totalArrowLen > 0.25f &&
                                   netArrow.magnitude < totalArrowLen * 0.25f;

            // 4. Espirais
            if (bp.spirals != null)
            {
                for (int i = 0; i < bp.spirals.Count; i++)
                {
                    if (bp.spirals[i].clockwise) c.hasVortexPull = true;
                    else c.hasOrbitalPush = true;
                }
            }

            // 5. Lei do Anel de Contenção & Status Final
            if (!bp.ring.exists)
            {
                c.analysis.status = CircleStabilityStatus.CollapseBackfire;
                c.analysis.statusLabel = "[COLAPSO / BACKFIRE]";
                c.analysis.summary = "Sem Anel de Contenção: energia explode no próprio conjurador!";
                c.collapsesOnCaster = true;
                c.triggersOverloadRecoil = true;
            }
            else if (kineticConflict)
            {
                c.analysis.status = CircleStabilityStatus.KineticConflict;
                c.analysis.statusLabel = "[CONFLITO CINÉTICO]";
                c.analysis.summary = "Setas em direções opostas se anulam — implosão na conjuração!";
                c.collapsesOnCaster = true;
                c.triggersOverloadRecoil = true;
            }
            else if (bp.ring.HasOpening)
            {
                c.analysis.status = CircleStabilityStatus.DirectedLeak;
                c.analysis.statusLabel = "[VAZAMENTO DIRECIONADO]";
                c.analysis.summary = "Anel aberto: energia escapa como jato/cone contínuo pela abertura!";
                c.isJetLeak = true;
            }
            else
            {
                c.analysis.status = CircleStabilityStatus.Stable;
                c.analysis.statusLabel = "[ESTÁVEL]";
                bool hasArrow = totalArrowLen > 0.1f;
                c.isFixedTrap = !hasArrow;
                c.analysis.summary = hasArrow
                    ? (concentration >= 0.65f
                        ? "Anel fechado + Alta Concentração: projétil denso e preciso."
                        : "Anel fechado + Dispersão: projétil amplo de alto impacto.")
                    : "Anel fechado sem setas: manifestação fixa / barreira no ponto mirado.";
            }

            if (c.analysis.reaction.isPrimordialChaos)
            {
                c.triggersOverloadRecoil = true;
                c.analysis.summary += " (CAOS PRIMORDIAL: recuo!)";
            }

            // Cura pura se apenas Lux em anel fechado sem setas
            c.isPureHeal = !c.collapsesOnCaster && !c.isJetLeak && c.isFixedTrap &&
                           reactionElements.Count == 1 && reactionElements[0] == ArcaneElement.Lux;

            // 6. Cálculo de atributos físicos & custo de Mana/Cooldown
            int glyphCount = bp.glyphs != null ? bp.glyphs.Count : 0;
            int arrowCount = bp.arrows != null ? bp.arrows.Count : 0;
            int spiralCount = bp.spirals != null ? bp.spirals.Count : 0;
            float ringRadius = bp.ring.exists ? Mathf.Clamp(bp.ring.radius, 0.2f, 0.95f) : 0.4f;

            float dmg = 14f + glyphCount * 4.5f + concentration * 14f;
            float rad = 1.6f + (1f - concentration) * 4.2f + ringRadius * 1.8f;
            float spd = 16f + netArrow.magnitude * 26f + concentration * 10f;
            float dur = 3.0f + ringRadius * 2.5f + spiralCount * 1.2f;
            float scale = Mathf.Lerp(1.35f, 0.45f, concentration);

            float mana = 12f + glyphCount * 6f + ringRadius * 10f + totalArrowLen * 8f + spiralCount * 8f;
            float cd = 1.0f + glyphCount * 0.45f + spiralCount * 0.8f + (c.isJetLeak ? 1.2f : 0f);

            if (c.analysis.reaction.isPrimordialChaos)
            {
                dmg *= 1.55f;
                mana *= 1.7f;
                cd += 2.5f;
            }
            else if (c.analysis.reaction.isFusion)
            {
                dmg *= 1.25f;
                mana += 8f;
                if (c.analysis.reaction.kind == ElementalReactionKind.Plasma) spd *= 1.4f;
            }

            c.damage = Mathf.Clamp(dmg, 6f, 65f);
            c.radius = Mathf.Clamp(rad, 1.2f, 10f);
            c.speed = Mathf.Clamp(spd, 10f, 55f);
            c.duration = Mathf.Clamp(dur, 1.8f, 9f);
            c.coreScale = Mathf.Clamp(scale, 0.35f, 2.4f);
            c.manaCost = Mathf.Clamp(mana, 8f, 92f);
            c.cooldown = Mathf.Clamp(cd, 0.6f, 12f);

            return c;
        }

        private static List<ArcaneElement> CollectConnectedOrPrimaryElements(MagicCircleBlueprint bp)
        {
            List<ArcaneElement> result = new List<ArcaneElement>();
            if (bp.glyphs == null || bp.glyphs.Count == 0) return result;

            if (bp.connections != null && bp.connections.Count > 0)
            {
                HashSet<int> connectedIndices = new HashSet<int>();
                for (int i = 0; i < bp.connections.Count; i++)
                {
                    ConnectionLineStroke conn = bp.connections[i];
                    if (conn.fromGlyphIndex >= 0 && conn.fromGlyphIndex < bp.glyphs.Count &&
                        conn.toGlyphIndex >= 0 && conn.toGlyphIndex < bp.glyphs.Count &&
                        conn.fromGlyphIndex != conn.toGlyphIndex)
                    {
                        connectedIndices.Add(conn.fromGlyphIndex);
                        connectedIndices.Add(conn.toGlyphIndex);
                    }
                }

                foreach (int idx in connectedIndices)
                {
                    ArcaneElement el = bp.glyphs[idx].element;
                    if (!result.Contains(el)) result.Add(el);
                }
            }

            if (result.Count == 0)
            {
                result.Add(bp.glyphs[0].element);
            }

            return result;
        }

        private static Color ResolveReactionColor(ElementalReactionResult reaction, List<ArcaneElement> elements)
        {
            switch (reaction.kind)
            {
                case ElementalReactionKind.Magma: return new Color(1.0f, 0.24f, 0.02f, 1f);
                case ElementalReactionKind.Vapor: return new Color(0.86f, 0.93f, 0.98f, 0.85f);
                case ElementalReactionKind.Cristal: return new Color(0.45f, 0.96f, 0.92f, 1f);
                case ElementalReactionKind.Supercondutor: return new Color(0.25f, 0.78f, 1.0f, 1f);
                case ElementalReactionKind.Estrela: return new Color(1.0f, 0.62f, 0.12f, 1f);
                case ElementalReactionKind.Lente: return new Color(0.95f, 0.90f, 1.0f, 0.9f);
                case ElementalReactionKind.Magnetismo: return new Color(0.52f, 0.60f, 0.96f, 1f);
                case ElementalReactionKind.Plasma: return new Color(1.0f, 0.95f, 0.45f, 1f);
                case ElementalReactionKind.CaosPrimordial: return new Color(1.0f, 0.18f, 0.85f, 1f);
                default:
                    return elements != null && elements.Count > 0
                        ? ArcaneVisuals.GetColor(elements[0])
                        : ArcaneVisuals.GetColor(ArcaneElement.None);
            }
        }
    }
}
