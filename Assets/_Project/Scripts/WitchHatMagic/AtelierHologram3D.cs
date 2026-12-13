using System.Collections.Generic;
using UnityEngine;

namespace MagicWorld.WitchHatMagic
{
    /// <summary>
    /// Projeta o AtelierSpellBlueprint como holograma 3D (LineRenderer).
    /// Quando persistent == true, flutua armado na ponta do cajado com a abertura visível até ser fechado com [F] ou "Claudo".
    /// </summary>
    public sealed class AtelierHologram3D : MonoBehaviour
    {
        private readonly List<LineRenderer> _lines = new List<LineRenderer>();
        private Color _baseColor;
        private Material _sharedMat;
        private bool _persistent;
        private float _lifetime = 0.65f;
        private float _elapsed;

        public static AtelierHologram3D Spawn(
            AtelierSpellBlueprint bp,
            Transform parentForArmed,
            Vector3 worldPos,
            Vector3 forward,
            Color color,
            bool persistent)
        {
            if (bp == null || bp.IsEmpty) return null;

            GameObject root = new GameObject(persistent ? $"ArmedGlyph_{bp.spellName}" : $"CastGlyph_{bp.spellName}");
            if (persistent && parentForArmed != null)
            {
                root.transform.SetParent(parentForArmed, false);
                root.transform.localPosition = new Vector3(0f, 0f, 0.32f);
                root.transform.localRotation = Quaternion.identity;
            }
            else
            {
                root.transform.position = worldPos + forward * 0.35f;
                root.transform.rotation = Quaternion.LookRotation(forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward, Vector3.up);
            }

            AtelierHologram3D holo = root.AddComponent<AtelierHologram3D>();
            holo.Build(bp, color, persistent);
            return holo;
        }

        private void Build(AtelierSpellBlueprint bp, Color color, bool persistent)
        {
            _baseColor = color;
            _persistent = persistent;
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            _sharedMat = new Material(unlit) { color = color };

            float worldScale = persistent ? 0.38f : 0.72f;

            // 1. Links between glyphs
            if (bp.links != null)
            {
                for (int i = 0; i < bp.links.Count; i++)
                {
                    MagicGlyphNode a = bp.FindGlyph(bp.links[i].glyphIdA);
                    MagicGlyphNode b = bp.FindGlyph(bp.links[i].glyphIdB);
                    if (a == null || b == null) continue;
                    Vector2 pa = a.centerPos * worldScale;
                    Vector2 pb = b.centerPos * worldScale;
                    AddLine($"Link_{i}", new[] { new Vector3(pa.x, pa.y, 0f), new Vector3(pb.x, pb.y, 0f) }, 0.018f, color);
                }
            }

            // 2. Each Glyph Ring + Keystones
            for (int g = 0; g < bp.glyphs.Count; g++)
            {
                MagicGlyphNode node = bp.glyphs[g];
                Color gCol = AtelierLabels.GetSigilColor(node.centralSigil);
                Vector3 c = new Vector3(node.centerPos.x * worldScale, node.centerPos.y * worldScale, 0f);
                float r = Mathf.Clamp(node.ringRadius, 0.18f, 0.95f) * worldScale;

                // Open ring shows a clear 45° gap at top!
                float startDeg = node.isRingClosed ? 0f : 112f;
                float arcDeg = node.isRingClosed ? 360f : 316f;
                int segs = 36;
                Vector3[] pts = new Vector3[segs + 1];
                for (int i = 0; i <= segs; i++)
                {
                    float a = (startDeg + arcDeg * i / segs) * Mathf.Deg2Rad;
                    pts[i] = c + new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0f);
                }
                AddLine($"Ring_{g}", pts, persistent ? 0.015f : 0.025f, gCol);

                // Keystone markers
                for (int k = 0; k < node.keystones.Count; k++)
                {
                    PlacedKeystone ks = node.keystones[k];
                    float rad = ks.angleDeg * Mathf.Deg2Rad;
                    Vector3 kp = c + new Vector3(Mathf.Cos(rad) * (r * ks.radialRatio), Mathf.Sin(rad) * (r * ks.radialRatio), 0f);
                    float s = worldScale * 0.09f;
                    AddLine($"KS_{g}_{k}", new[]
                    {
                        kp + new Vector3(0f, ks.isReversed ? -s : s, 0f),
                        kp + new Vector3(s, ks.isReversed ? s * 0.6f : -s * 0.6f, 0f),
                        kp + new Vector3(-s, ks.isReversed ? s * 0.6f : -s * 0.6f, 0f),
                        kp + new Vector3(0f, ks.isReversed ? -s : s, 0f)
                    }, 0.014f, ks.isReversed ? Color.magenta : gCol);
                }
            }
        }

        private void AddLine(string name, Vector3[] pts, float width, Color col)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(transform, false);
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.positionCount = pts.Length;
            lr.SetPositions(pts);
            lr.startWidth = width;
            lr.endWidth = width;
            lr.sharedMaterial = _sharedMat;
            lr.startColor = col;
            lr.endColor = Color.Lerp(col, Color.white, 0.35f);
            _lines.Add(lr);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            transform.Rotate(0f, 0f, (_persistent ? 42f : 90f) * dt, Space.Self);

            if (_persistent)
            {
                float pulse = 1f + Mathf.Sin(Time.time * 5f) * 0.06f;
                transform.localScale = Vector3.one * pulse;
                return;
            }

            _elapsed += dt;
            float t = Mathf.Clamp01(_elapsed / _lifetime);
            transform.localScale = Vector3.one * Mathf.Lerp(0.8f, 1.25f, t);

            Color fade = _baseColor;
            fade.a = 1f - t;
            for (int i = 0; i < _lines.Count; i++)
            {
                if (_lines[i] != null) { _lines[i].startColor = fade; _lines[i].endColor = fade; }
            }

            if (_elapsed >= _lifetime) Destroy(gameObject);
        }
    }
}
