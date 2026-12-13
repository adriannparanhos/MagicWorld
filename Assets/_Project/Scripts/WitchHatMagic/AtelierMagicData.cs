using System;
using System.Collections.Generic;
using MagicWorld.Spells.Cache;
using UnityEngine;

namespace MagicWorld.WitchHatMagic
{
    public enum SigilElement
    {
        Fire = 0,
        Water = 1,
        Earth = 2,
        Wind = 3,
        Light = 4
    }

    public enum KeystoneType
    {
        Column = 0,      // Normal: Coluna/Jato   | Invertido: Sucção
        Dispersion = 1,  // Normal: Dispersão     | Invertido: Concentração
        Expansion = 2,   // Normal: Expansão      | Invertido: Redução
        Elevation = 3,   // Normal: Elevação      | Invertido: Queda
        Pulverize = 4    // Normal: Pulverizar    | Invertido: Integrate (Reparar/Cura/Escudo)
    }

    public enum AtelierSpellStatus
    {
        Stable = 0,
        Unstable = 1,
        Armed = 2
    }

    [Serializable]
    public struct CounterSignature
    {
        public bool isValid;
        public SigilElement sigil;
        public KeystoneType keystone;
        public bool isReversed;

        public bool IsCounterTo(CounterSignature other)
        {
            return isValid && other.isValid &&
                   sigil == other.sigil &&
                   keystone == other.keystone &&
                   isReversed != other.isReversed;
        }
    }

    [Serializable]
    public sealed class PlacedKeystone
    {
        public KeystoneType type;
        public bool isReversed;
        public float angleDeg;
        public float radialRatio = 0.72f;

        public PlacedKeystone() { }
        public PlacedKeystone(KeystoneType type, bool isReversed, float angleDeg, float radialRatio = 0.72f)
        {
            this.type = type;
            this.isReversed = isReversed;
            this.angleDeg = angleDeg;
            this.radialRatio = radialRatio;
        }

        public PlacedKeystone Clone() => new PlacedKeystone(type, isReversed, angleDeg, radialRatio);
    }

    [Serializable]
    public sealed class MagicGlyphNode
    {
        public int id;
        public Vector2 centerPos;
        public float ringRadius = 0.55f;
        public bool isRingClosed = true;
        public SigilElement centralSigil = SigilElement.Fire;
        public List<PlacedKeystone> keystones = new List<PlacedKeystone>();
        public int parentGlyphId = -1;

        public MagicGlyphNode Clone()
        {
            MagicGlyphNode copy = new MagicGlyphNode
            {
                id = id,
                centerPos = centerPos,
                ringRadius = ringRadius,
                isRingClosed = isRingClosed,
                centralSigil = centralSigil,
                keystones = new List<PlacedKeystone>(),
                parentGlyphId = parentGlyphId
            };
            if (keystones != null) foreach (PlacedKeystone k in keystones) if (k != null) copy.keystones.Add(k.Clone());
            return copy;
        }
    }

    [Serializable]
    public sealed class GlyphLink
    {
        public int glyphIdA;
        public int glyphIdB;

        public GlyphLink() { }
        public GlyphLink(int a, int b) { glyphIdA = a; glyphIdB = b; }
        public GlyphLink Clone() => new GlyphLink(glyphIdA, glyphIdB);
    }

    [Serializable]
    public sealed class AtelierSpellBlueprint
    {
        public string spellName = "Novo Glifo";
        public string normalizedTrigger = "novo glifo";
        public List<MagicGlyphNode> glyphs = new List<MagicGlyphNode>();
        public List<GlyphLink> links = new List<GlyphLink>();

        public bool IsEmpty => glyphs == null || glyphs.Count == 0;

        public bool HasOpenRing
        {
            get
            {
                if (glyphs == null) return false;
                for (int i = 0; i < glyphs.Count; i++)
                    if (!glyphs[i].isRingClosed) return true;
                return false;
            }
        }

        public void SyncTriggerFromName()
        {
            normalizedTrigger = SpellPhraseNormalizer.Normalize(spellName);
        }

        /// <summary>Detecta automaticamente quais glifos menores estão contidos dentro de um anel maior (Nested Glyphs).</summary>
        public void RecalculateNesting()
        {
            if (glyphs == null) return;
            for (int i = 0; i < glyphs.Count; i++)
            {
                MagicGlyphNode child = glyphs[i];
                child.parentGlyphId = -1;
                float smallestParentRadius = float.MaxValue;

                for (int j = 0; j < glyphs.Count; j++)
                {
                    if (i == j) continue;
                    MagicGlyphNode parent = glyphs[j];
                    if (parent.ringRadius <= child.ringRadius + 0.05f) continue;

                    float dist = Vector2.Distance(child.centerPos, parent.centerPos);
                    if (dist + child.ringRadius <= parent.ringRadius + 0.04f && parent.ringRadius < smallestParentRadius)
                    {
                        smallestParentRadius = parent.ringRadius;
                        child.parentGlyphId = parent.id;
                    }
                }
            }
        }

        public MagicGlyphNode FindGlyph(int id)
        {
            if (glyphs == null) return null;
            for (int i = 0; i < glyphs.Count; i++)
                if (glyphs[i].id == id) return glyphs[i];
            return null;
        }

        public AtelierSpellBlueprint Clone()
        {
            AtelierSpellBlueprint copy = new AtelierSpellBlueprint
            {
                spellName = spellName,
                normalizedTrigger = normalizedTrigger,
                glyphs = new List<MagicGlyphNode>(),
                links = new List<GlyphLink>()
            };
            if (glyphs != null) foreach (MagicGlyphNode g in glyphs) if (g != null) copy.glyphs.Add(g.Clone());
            if (links != null) foreach (GlyphLink l in links) if (l != null) copy.links.Add(l.Clone());
            return copy;
        }
    }

    public static class AtelierLabels
    {
        public static Color GetSigilColor(SigilElement sigil)
        {
            switch (sigil)
            {
                case SigilElement.Fire: return new Color(1.0f, 0.32f, 0.04f, 1f);
                case SigilElement.Water: return new Color(0.18f, 0.72f, 1.0f, 1f);
                case SigilElement.Earth: return new Color(0.62f, 0.50f, 0.34f, 1f);
                case SigilElement.Wind: return new Color(0.55f, 1.0f, 0.78f, 1f);
                default: return new Color(1.0f, 0.94f, 0.58f, 1f);
            }
        }

        public static string GetSigilNamePt(SigilElement sigil)
        {
            switch (sigil)
            {
                case SigilElement.Fire: return "Fogo";
                case SigilElement.Water: return "Água";
                case SigilElement.Earth: return "Terra";
                case SigilElement.Wind: return "Vento";
                default: return "Luz";
            }
        }

        public static string GetKeystoneLabel(KeystoneType type, bool isReversed)
        {
            switch (type)
            {
                case KeystoneType.Column: return isReversed ? "Sucção" : "Coluna";
                case KeystoneType.Dispersion: return isReversed ? "Concentração" : "Dispersão";
                case KeystoneType.Expansion: return isReversed ? "Redução" : "Expansão";
                case KeystoneType.Elevation: return isReversed ? "Queda" : "Elevação";
                default: return isReversed ? "Integrate" : "Pulverizar";
            }
        }
    }
}
