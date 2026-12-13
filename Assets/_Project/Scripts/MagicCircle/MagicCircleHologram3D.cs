using System.Collections.Generic;
using UnityEngine;

namespace MagicWorld.MagicCircle
{
    /// <summary>
    /// Projeta o círculo mágico desenhado em 2D como um holograma 3D brilhante (LineRenderer)
    /// na ponta do cajado por ~0.6s ao conjurar.
    /// </summary>
    public sealed class MagicCircleHologram3D : MonoBehaviour
    {
        private readonly List<LineRenderer> _lines = new List<LineRenderer>();
        private Color _baseColor;
        private float _lifetime = 0.6f;
        private float _elapsed;
        private Material _sharedMat;

        public static void Spawn(MagicCircleBlueprint bp, Vector3 position, Vector3 forward, Color color)
        {
            if (bp == null) return;

            GameObject root = new GameObject($"CircleHologram_{bp.spellName}");
            root.transform.position = position + forward * 0.35f;
            root.transform.rotation = Quaternion.LookRotation(forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward, Vector3.up);

            MagicCircleHologram3D holo = root.AddComponent<MagicCircleHologram3D>();
            holo.Build(bp, color);
        }

        private void Build(MagicCircleBlueprint bp, Color color)
        {
            _baseColor = color;
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            _sharedMat = new Material(unlit) { color = color };

            const float worldScale = 0.72f;

            // 1. Containment Ring / Open Arc
            if (bp.ring.exists)
            {
                int segs = 40;
                float r = Mathf.Clamp(bp.ring.radius, 0.2f, 0.95f) * worldScale;
                float startDeg = bp.ring.isClosed ? 0f : bp.ring.startAngleDeg;
                float arcDeg = bp.ring.isClosed ? 360f : Mathf.Clamp(bp.ring.arcAngleDeg, 30f, 360f);

                Vector3[] pts = new Vector3[segs + 1];
                for (int i = 0; i <= segs; i++)
                {
                    float a = (startDeg + (arcDeg * i / segs)) * Mathf.Deg2Rad;
                    pts[i] = new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0f);
                }
                AddLine("Ring", pts, 0.025f);
            }

            // 2. Connection Lines
            if (bp.connections != null && bp.glyphs != null)
            {
                for (int i = 0; i < bp.connections.Count; i++)
                {
                    ConnectionLineStroke c = bp.connections[i];
                    if (c.fromGlyphIndex >= 0 && c.fromGlyphIndex < bp.glyphs.Count &&
                        c.toGlyphIndex >= 0 && c.toGlyphIndex < bp.glyphs.Count)
                    {
                        Vector2 a = bp.glyphs[c.fromGlyphIndex].normalizedPos * worldScale;
                        Vector2 b = bp.glyphs[c.toGlyphIndex].normalizedPos * worldScale;
                        AddLine($"Conn_{i}", new[] { new Vector3(a.x, a.y, 0f), new Vector3(b.x, b.y, 0f) }, 0.02f);
                    }
                }
            }

            // 3. Vector Arrows
            if (bp.arrows != null)
            {
                for (int i = 0; i < bp.arrows.Count; i++)
                {
                    Vector2 s = bp.arrows[i].startPos * worldScale;
                    Vector2 e = bp.arrows[i].endPos * worldScale;
                    AddLine($"Arrow_{i}", new[] { new Vector3(s.x, s.y, 0f), new Vector3(e.x, e.y, 0f) }, 0.022f);
                }
            }

            // 4. Spirals
            if (bp.spirals != null)
            {
                for (int s = 0; s < bp.spirals.Count; s++)
                {
                    SpiralStroke sp = bp.spirals[s];
                    int steps = 28;
                    Vector3[] pts = new Vector3[steps];
                    float sign = sp.clockwise ? -1f : 1f;
                    for (int i = 0; i < steps; i++)
                    {
                        float t = i / (float)(steps - 1);
                        float ang = t * Mathf.PI * 4f * sign;
                        float rad = t * Mathf.Max(0.12f, sp.radius) * worldScale;
                        Vector2 p = sp.centerPos * worldScale + new Vector2(Mathf.Cos(ang) * rad, Mathf.Sin(ang) * rad);
                        pts[i] = new Vector3(p.x, p.y, 0f);
                    }
                    AddLine($"Spiral_{s}", pts, 0.018f);
                }
            }

            // 5. Glyph Markers (small diamonds)
            if (bp.glyphs != null)
            {
                for (int i = 0; i < bp.glyphs.Count; i++)
                {
                    Vector2 p = bp.glyphs[i].normalizedPos * worldScale;
                    float g = 0.08f;
                    AddLine($"Glyph_{i}", new[]
                    {
                        new Vector3(p.x, p.y + g, 0f),
                        new Vector3(p.x + g, p.y, 0f),
                        new Vector3(p.x, p.y - g, 0f),
                        new Vector3(p.x - g, p.y, 0f),
                        new Vector3(p.x, p.y + g, 0f)
                    }, 0.02f);
                }
            }
        }

        private void AddLine(string name, Vector3[] localPoints, float width)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(transform, false);
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.positionCount = localPoints.Length;
            lr.SetPositions(localPoints);
            lr.startWidth = width;
            lr.endWidth = width;
            lr.sharedMaterial = _sharedMat;
            lr.startColor = _baseColor;
            lr.endColor = Color.Lerp(_baseColor, Color.white, 0.4f);
            _lines.Add(lr);
        }

        private void Update()
        {
            _elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(_elapsed / _lifetime);

            transform.Rotate(0f, 0f, 70f * Time.deltaTime, Space.Self);
            transform.localScale = Vector3.one * Mathf.Lerp(0.75f, 1.15f, t);

            Color fade = _baseColor;
            fade.a = 1f - t;
            for (int i = 0; i < _lines.Count; i++)
            {
                if (_lines[i] != null)
                {
                    _lines[i].startColor = fade;
                    _lines[i].endColor = fade;
                }
            }

            if (_elapsed >= _lifetime)
            {
                Destroy(gameObject);
            }
        }
    }
}
