using System.Collections.Generic;
using MagicWorld.WitchHatMagic;
using UnityEngine;
using UnityEngine.UI;

namespace MagicWorld.MagicCircle
{
    /// <summary>
    /// Renderizador vetorial customizado (MaskableGraphic) para desenhar Glifos, Anéis (fechados/abertos),
    /// Aninhamentos, Ligações, Selos Centrais e Signos (normais ou invertidos) no Atelier (G).
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ArcaneCanvasRenderer : MaskableGraphic
    {
        private AtelierSpellBlueprint _atelierBlueprint;
        private int _selectedGlyphId = -1;
        private bool _showSymmetryGuides = true;

        private bool _hasPreview;
        private Vector2 _previewStart;
        private Vector2 _previewEnd;
        private bool _previewIsCircle;

        public void SetAtelierBlueprint(AtelierSpellBlueprint bp, int selectedGlyphId, bool showSymmetryGuides)
        {
            _atelierBlueprint = bp;
            _selectedGlyphId = selectedGlyphId;
            _showSymmetryGuides = showSymmetryGuides;
            SetVerticesDirty();
        }

        public void SetDragPreview(bool active, Vector2 startNorm, Vector2 endNorm, bool isCircle = false)
        {
            _hasPreview = active;
            _previewStart = startNorm;
            _previewEnd = endNorm;
            _previewIsCircle = isCircle;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();

            Rect rect = GetPixelAdjustedRect();
            Vector2 center = rect.center;
            float halfSize = Mathf.Min(rect.width, rect.height) * 0.46f;
            if (halfSize <= 1f) return;

            // 1. Subtle symmetry axes (0/90/180/270 + 120/240)
            Color guideCol = new Color(0.45f, 0.55f, 0.78f, _showSymmetryGuides ? 0.18f : 0.08f);
            DrawArc(vh, center, halfSize * 0.95f, 0f, 360f, 1.5f, 64, guideCol);
            if (_showSymmetryGuides)
            {
                DrawSegment(vh, center + Vector2.left * halfSize * 0.95f, center + Vector2.right * halfSize * 0.95f, 1.2f, guideCol);
                DrawSegment(vh, center + Vector2.down * halfSize * 0.95f, center + Vector2.up * halfSize * 0.95f, 1.2f, guideCol);
                for (int i = 0; i < 6; i++)
                {
                    float a = (i * 60f) * Mathf.Deg2Rad;
                    DrawSegment(vh, center, center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (halfSize * 0.95f), 1.0f, new Color(0.45f, 0.55f, 0.78f, 0.09f));
                }
            }

            if (_atelierBlueprint == null) return;

            // 2. Glyph Links (Linked Spells)
            if (_atelierBlueprint.links != null)
            {
                Color linkCol = new Color(1f, 0.88f, 0.35f, 0.95f);
                for (int i = 0; i < _atelierBlueprint.links.Count; i++)
                {
                    MagicGlyphNode a = _atelierBlueprint.FindGlyph(_atelierBlueprint.links[i].glyphIdA);
                    MagicGlyphNode b = _atelierBlueprint.FindGlyph(_atelierBlueprint.links[i].glyphIdB);
                    if (a == null || b == null) continue;
                    DrawSegment(vh, center + a.centerPos * halfSize, center + b.centerPos * halfSize, 3.4f, linkCol);
                }
            }

            // 3. Each Glyph Ring + Central Sigil + Keystones
            if (_atelierBlueprint.glyphs != null)
            {
                for (int g = 0; g < _atelierBlueprint.glyphs.Count; g++)
                {
                    MagicGlyphNode node = _atelierBlueprint.glyphs[g];
                    Vector2 c = center + node.centerPos * halfSize;
                    float r = Mathf.Clamp(node.ringRadius, 0.16f, 0.95f) * halfSize;
                    Color sigilCol = AtelierLabels.GetSigilColor(node.centralSigil);

                    bool isSelected = node.id == _selectedGlyphId;
                    Color ringCol = isSelected ? Color.Lerp(sigilCol, Color.white, 0.35f) : sigilCol;
                    float thickness = isSelected ? 4.8f : 3.6f;

                    // Open ring renders a clear 44° gap at top!
                    float startDeg = node.isRingClosed ? 0f : 112f;
                    float arcDeg = node.isRingClosed ? 360f : 316f;
                    DrawArc(vh, c, r, startDeg, arcDeg, thickness, 56, ringCol);
                    DrawArc(vh, c, r * 0.90f, startDeg, arcDeg, 1.4f, 48, new Color(ringCol.r, ringCol.g, ringCol.b, 0.45f));

                    // Central Sigil symbol
                    DrawCentralSigil(vh, c, Mathf.Clamp(r * 0.24f, 12f, 24f), node.centralSigil, sigilCol);

                    // Keystones around ring
                    if (node.keystones != null)
                    {
                        for (int k = 0; k < node.keystones.Count; k++)
                        {
                            PlacedKeystone ks = node.keystones[k];
                            float rad = ks.angleDeg * Mathf.Deg2Rad;
                            Vector2 kp = c + new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * (r * ks.radialRatio);
                            Color ksCol = ks.isReversed ? new Color(1f, 0.35f, 0.95f, 1f) : Color.Lerp(sigilCol, Color.white, 0.25f);
                            DrawKeystone(vh, kp, 14f, ks.type, ks.isReversed, ksCol);
                        }
                    }
                }
            }

            // 4. Live Drag Preview
            if (_hasPreview)
            {
                Vector2 ps = center + _previewStart * halfSize;
                Vector2 pe = center + _previewEnd * halfSize;
                if (_previewIsCircle)
                {
                    float pr = Mathf.Max(20f, Vector2.Distance(ps, pe));
                    DrawArc(vh, ps, pr, 0f, 360f, 2.5f, 48, new Color(1f, 1f, 1f, 0.7f));
                }
                else
                {
                    DrawSegment(vh, ps, pe, 2.5f, new Color(1f, 1f, 1f, 0.7f));
                }
            }
        }

        private static void DrawCentralSigil(VertexHelper vh, Vector2 c, float r, SigilElement sigil, Color col)
        {
            switch (sigil)
            {
                case SigilElement.Fire: // Upward triangle
                    DrawPoly(vh, new[] { c + new Vector2(0, r), c + new Vector2(r * 0.88f, -r * 0.7f), c + new Vector2(-r * 0.88f, -r * 0.7f) }, 3.2f, col);
                    break;
                case SigilElement.Water: // Downward triangle
                    DrawPoly(vh, new[] { c + new Vector2(0, -r), c + new Vector2(r * 0.88f, r * 0.7f), c + new Vector2(-r * 0.88f, r * 0.7f) }, 3.2f, col);
                    break;
                case SigilElement.Earth: // Square + inner diamond
                    float s = r * 0.78f;
                    DrawPoly(vh, new[] { c + new Vector2(-s, -s), c + new Vector2(s, -s), c + new Vector2(s, s), c + new Vector2(-s, s) }, 3.2f, col);
                    break;
                case SigilElement.Wind: // 3 horizontal wave bars
                    DrawSegment(vh, c + new Vector2(-r, r * 0.45f), c + new Vector2(r, r * 0.45f), 2.8f, col);
                    DrawSegment(vh, c + new Vector2(-r * 0.75f, 0f), c + new Vector2(r * 0.75f, 0f), 2.8f, col);
                    DrawSegment(vh, c + new Vector2(-r, -r * 0.45f), c + new Vector2(r, -r * 0.45f), 2.8f, col);
                    break;
                case SigilElement.Light: // 8-ray star
                    DrawSegment(vh, c + new Vector2(0, -r), c + new Vector2(0, r), 3.0f, col);
                    DrawSegment(vh, c + new Vector2(-r, 0), c + new Vector2(r, 0), 3.0f, col);
                    DrawSegment(vh, c + new Vector2(-r * 0.65f, -r * 0.65f), c + new Vector2(r * 0.65f, r * 0.65f), 2.2f, col);
                    DrawSegment(vh, c + new Vector2(-r * 0.65f, r * 0.65f), c + new Vector2(r * 0.65f, -r * 0.65f), 2.2f, col);
                    break;
            }
        }

        private static void DrawKeystone(VertexHelper vh, Vector2 c, float r, KeystoneType type, bool isReversed, Color col)
        {
            float flip = isReversed ? -1f : 1f;
            DrawArc(vh, c, r * 1.15f, 0f, 360f, 1.6f, 18, new Color(col.r, col.g, col.b, 0.45f));

            switch (type)
            {
                case KeystoneType.Column: // Arrow pointing up (or down when reversed)
                    DrawSegment(vh, c + new Vector2(0, -r * flip), c + new Vector2(0, r * flip), 3.0f, col);
                    DrawSegment(vh, c + new Vector2(0, r * flip), c + new Vector2(r * 0.55f, r * 0.35f * flip), 2.8f, col);
                    DrawSegment(vh, c + new Vector2(0, r * flip), c + new Vector2(-r * 0.55f, r * 0.35f * flip), 2.8f, col);
                    break;
                case KeystoneType.Dispersion: // Radiating burst (or inward diamond when reversed)
                    if (!isReversed)
                    {
                        DrawSegment(vh, c + new Vector2(-r * 0.8f, -r * 0.8f), c + new Vector2(r * 0.8f, r * 0.8f), 2.6f, col);
                        DrawSegment(vh, c + new Vector2(-r * 0.8f, r * 0.8f), c + new Vector2(r * 0.8f, -r * 0.8f), 2.6f, col);
                    }
                    else
                    {
                        DrawArc(vh, c, r * 0.45f, 0f, 360f, 3.2f, 14, col);
                    }
                    break;
                case KeystoneType.Expansion: // Wide brackets (or small inner square when reversed)
                    float w = isReversed ? r * 0.42f : r * 0.82f;
                    DrawPoly(vh, new[] { c + new Vector2(-w, -w * 0.6f), c + new Vector2(w, -w * 0.6f), c + new Vector2(w, w * 0.6f), c + new Vector2(-w, w * 0.6f) }, 2.8f, col);
                    break;
                case KeystoneType.Elevation: // Chevron up (or chevron down when reversed)
                    DrawSegment(vh, c + new Vector2(-r * 0.75f, -r * 0.35f * flip), c + new Vector2(0, r * 0.7f * flip), 3.0f, col);
                    DrawSegment(vh, c + new Vector2(r * 0.75f, -r * 0.35f * flip), c + new Vector2(0, r * 0.7f * flip), 3.0f, col);
                    break;
                case KeystoneType.Pulverize: // Shatter triangle (or healing cross when reversed Integrate)
                    if (!isReversed)
                    {
                        DrawPoly(vh, new[] { c + new Vector2(0, r * 0.85f), c + new Vector2(r * 0.75f, -r * 0.65f), c + new Vector2(-r * 0.75f, -r * 0.65f) }, 2.8f, col);
                    }
                    else
                    {
                        DrawSegment(vh, c + new Vector2(0, -r * 0.75f), c + new Vector2(0, r * 0.75f), 3.2f, col);
                        DrawSegment(vh, c + new Vector2(-r * 0.75f, 0), c + new Vector2(r * 0.75f, 0), 3.2f, col);
                    }
                    break;
            }
        }

        private static void DrawPoly(VertexHelper vh, Vector2[] pts, float thickness, Color col)
        {
            for (int i = 0; i < pts.Length; i++) DrawSegment(vh, pts[i], pts[(i + 1) % pts.Length], thickness, col);
        }

        private static void DrawArc(VertexHelper vh, Vector2 center, float radius, float startDeg, float arcDeg, float thickness, int segments, Color col)
        {
            Vector2 prev = Vector2.zero;
            for (int i = 0; i <= segments; i++)
            {
                float a = (startDeg + arcDeg * i / segments) * Mathf.Deg2Rad;
                Vector2 curr = center + new Vector2(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius);
                if (i > 0) DrawSegment(vh, prev, curr, thickness, col);
                prev = curr;
            }
        }

        private static void DrawSegment(VertexHelper vh, Vector2 a, Vector2 b, float thickness, Color col)
        {
            Vector2 diff = b - a;
            float len = diff.magnitude;
            if (len < 0.01f) return;

            Vector2 normal = new Vector2(-diff.y, diff.x) / len * (thickness * 0.5f);
            int idx = vh.currentVertCount;

            UIVertex v = UIVertex.simpleVert;
            v.color = col;
            v.position = a - normal; vh.AddVert(v);
            v.position = a + normal; vh.AddVert(v);
            v.position = b + normal; vh.AddVert(v);
            v.position = b - normal; vh.AddVert(v);

            vh.AddTriangle(idx, idx + 1, idx + 2);
            vh.AddTriangle(idx, idx + 2, idx + 3);
        }
    }
}
