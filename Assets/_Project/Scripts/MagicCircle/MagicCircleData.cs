using System;
using System.Collections.Generic;
using MagicWorld.ArcaneLanguage;
using MagicWorld.Spells.Cache;
using UnityEngine;

namespace MagicWorld.MagicCircle
{
    [Serializable]
    public sealed class PlacedElementGlyph
    {
        public ArcaneElement element = ArcaneElement.Ignis;
        public Vector2 normalizedPos;

        public PlacedElementGlyph() { }
        public PlacedElementGlyph(ArcaneElement element, Vector2 normalizedPos)
        {
            this.element = element;
            this.normalizedPos = normalizedPos;
        }

        public PlacedElementGlyph Clone() => new PlacedElementGlyph(element, normalizedPos);
    }

    [Serializable]
    public struct ContainmentRingData
    {
        public bool exists;
        public float radius;
        public bool isClosed;
        public float startAngleDeg;
        public float arcAngleDeg;

        public bool HasOpening => exists && (!isClosed || arcAngleDeg < 340f);
    }

    [Serializable]
    public sealed class VectorArrowStroke
    {
        public Vector2 startPos;
        public Vector2 endPos;

        public VectorArrowStroke() { }
        public VectorArrowStroke(Vector2 startPos, Vector2 endPos)
        {
            this.startPos = startPos;
            this.endPos = endPos;
        }

        public VectorArrowStroke Clone() => new VectorArrowStroke(startPos, endPos);
    }

    [Serializable]
    public sealed class ConnectionLineStroke
    {
        public int fromGlyphIndex;
        public int toGlyphIndex;

        public ConnectionLineStroke() { }
        public ConnectionLineStroke(int fromIdx, int toIdx)
        {
            fromGlyphIndex = fromIdx;
            toGlyphIndex = toIdx;
        }

        public ConnectionLineStroke Clone() => new ConnectionLineStroke(fromGlyphIndex, toGlyphIndex);
    }

    [Serializable]
    public sealed class SpiralStroke
    {
        public Vector2 centerPos;
        public float radius;
        public bool clockwise;

        public SpiralStroke() { }
        public SpiralStroke(Vector2 centerPos, float radius, bool clockwise)
        {
            this.centerPos = centerPos;
            this.radius = radius;
            this.clockwise = clockwise;
        }

        public SpiralStroke Clone() => new SpiralStroke(centerPos, radius, clockwise);
    }

    /// <summary>
    /// Receita geométrica completa de um Círculo Mágico desenhado no Grimório,
    /// pronta para persistência em JSON e sincronização autoritativa 3v3.
    /// </summary>
    [Serializable]
    public sealed class MagicCircleBlueprint
    {
        public string spellName = "Novo Círculo";
        public string normalizedTrigger = "novo circulo";
        public ContainmentRingData ring;
        public List<PlacedElementGlyph> glyphs = new List<PlacedElementGlyph>();
        public List<VectorArrowStroke> arrows = new List<VectorArrowStroke>();
        public List<ConnectionLineStroke> connections = new List<ConnectionLineStroke>();
        public List<SpiralStroke> spirals = new List<SpiralStroke>();

        public bool IsEmpty =>
            !ring.exists &&
            (glyphs == null || glyphs.Count == 0) &&
            (arrows == null || arrows.Count == 0) &&
            (spirals == null || spirals.Count == 0);

        public void SyncTriggerFromName()
        {
            normalizedTrigger = SpellPhraseNormalizer.Normalize(spellName);
        }

        public MagicCircleBlueprint Clone()
        {
            MagicCircleBlueprint copy = new MagicCircleBlueprint
            {
                spellName = spellName,
                normalizedTrigger = normalizedTrigger,
                ring = ring,
                glyphs = new List<PlacedElementGlyph>(),
                arrows = new List<VectorArrowStroke>(),
                connections = new List<ConnectionLineStroke>(),
                spirals = new List<SpiralStroke>()
            };

            if (glyphs != null) foreach (PlacedElementGlyph g in glyphs) if (g != null) copy.glyphs.Add(g.Clone());
            if (arrows != null) foreach (VectorArrowStroke a in arrows) if (a != null) copy.arrows.Add(a.Clone());
            if (connections != null) foreach (ConnectionLineStroke c in connections) if (c != null) copy.connections.Add(c.Clone());
            if (spirals != null) foreach (SpiralStroke s in spirals) if (s != null) copy.spirals.Add(s.Clone());
            return copy;
        }
    }
}
