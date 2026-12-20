using System.Collections.Generic;
using MagicWorld.Magic.Core;
using UnityEngine;

namespace MagicWorld.Magic.UI
{
    public enum GrimoireIconId
    {
        None = 0,

        // Etapa 1: Elementos
        Aqua,
        Ignis,
        Terra,
        Ventus,
        Lux,
        Umbra,
        Gravis,

        // Etapa 2: Formas
        Trias,
        Flux,
        Penta,
        Quadra,
        Orbis,
        Saltus,
        Custos,

        // Etapa 3: Modificadores / Vetores
        Locus,
        Spargo,
        Circum,
        Revers,

        // Etapa 4: Gatilhos / Finalização
        Clavis,
        Porta,
        Fusao,
        Gatilho,
        Host
    }

    /// <summary>
    /// Gerador procedural de ícones 64x64 em branco puro (FilterMode.Bilinear) com silhuetas nítidas
    /// e imediatamente reconhecíveis para cada etapa do Grimório estilo Magicka.
    /// </summary>
    public static class GrimoireIconGenerator
    {
        private const int Size = 64;
        private static readonly Dictionary<GrimoireIconId, Sprite> Cache = new Dictionary<GrimoireIconId, Sprite>();

        public static Sprite GetIcon(GrimoireIconId id)
        {
            if (id == GrimoireIconId.None) return null;
            if (Cache.TryGetValue(id, out Sprite cached) && cached != null) return cached;

            Texture2D tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;

            Color[] pixels = new Color[Size * Size];
            for (int y = 0; y < Size; y++)
            {
                float ny = ((y + 0.5f) / Size) * 2f - 1f; // -1..1
                for (int x = 0; x < Size; x++)
                {
                    float nx = ((x + 0.5f) / Size) * 2f - 1f; // -1..1
                    float a = SampleIconAlpha(id, nx, ny);
                    pixels[y * Size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(a));
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);

            Sprite sp = Sprite.Create(tex, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), 64f);
            Cache[id] = sp;
            return sp;
        }

        public static GrimoireIconId FromElement(MagicElement elem)
        {
            switch (elem)
            {
                case MagicElement.Aqua:   return GrimoireIconId.Aqua;
                case MagicElement.Ignis:  return GrimoireIconId.Ignis;
                case MagicElement.Terra:  return GrimoireIconId.Terra;
                case MagicElement.Ventus: return GrimoireIconId.Ventus;
                case MagicElement.Lux:    return GrimoireIconId.Lux;
                case MagicElement.Umbra:  return GrimoireIconId.Umbra;
                case MagicElement.Gravis: return GrimoireIconId.Gravis;
                default:                  return GrimoireIconId.Locus;
            }
        }

        private static float SampleIconAlpha(GrimoireIconId id, float x, float y)
        {
            switch (id)
            {
                // ==================== ETAPA 1: ELEMENTOS ====================
                case GrimoireIconId.Aqua:
                {
                    // Gota d'água: base redonda embaixo + ponta afilada em cima
                    float cy = -0.22f;
                    float dx = x;
                    float dy = y - cy;
                    float baseCircle = FillCircle(dx, dy, 0.52f);
                    float tip = 0f;
                    if (y > cy && y < 0.85f)
                    {
                        float t = (y - cy) / (0.85f - cy);
                        float halfW = 0.52f * Mathf.Pow(1f - t, 1.15f);
                        tip = SmoothStep(halfW + 0.04f, halfW - 0.04f, Mathf.Abs(x));
                    }
                    // Brilho interno sutil (recorte de gota)
                    float shine = FillCircle(x + 0.16f, y + 0.28f, 0.11f);
                    return Mathf.Clamp01(Mathf.Max(baseCircle, tip) - shine * 0.55f);
                }

                case GrimoireIconId.Ignis:
                {
                    // Chama estilizada com língua curva e núcleo recortado
                    float sway = Mathf.Sin((y + 0.6f) * 2.8f) * 0.14f * Mathf.Clamp01((y + 0.5f) * 0.9f);
                    float fx = x - sway;
                    float outer = 0f;
                    if (y > -0.78f && y < 0.86f)
                    {
                        float t = (y + 0.78f) / 1.64f;
                        float w = Mathf.Sin(Mathf.Pow(t, 0.68f) * Mathf.PI) * 0.68f;
                        outer = SmoothStep(w + 0.05f, w - 0.05f, Mathf.Abs(fx));
                    }
                    float sideFlame = FillCircle(x - 0.34f, y + 0.18f, 0.24f);
                    float innerCut = 0f;
                    if (y > -0.62f && y < 0.20f)
                    {
                        float t2 = (y + 0.62f) / 0.82f;
                        float w2 = Mathf.Sin(Mathf.Pow(t2, 0.75f) * Mathf.PI) * 0.26f;
                        innerCut = SmoothStep(w2 + 0.04f, w2 - 0.04f, Mathf.Abs(x + 0.04f));
                    }
                    return Mathf.Clamp01(Mathf.Max(outer, sideFlame) - innerCut * 0.75f);
                }

                case GrimoireIconId.Terra:
                {
                    // Montanha / cristal hexagonal robusto
                    float peak1 = FillTriangle(x, y, new Vector2(-0.82f, -0.68f), new Vector2(0.45f, -0.68f), new Vector2(-0.18f, 0.76f));
                    float peak2 = FillTriangle(x, y, new Vector2(-0.05f, -0.68f), new Vector2(0.84f, -0.68f), new Vector2(0.42f, 0.42f));
                    // Faceta interna sutil
                    float ridge = StrokeSegment(x, y, new Vector2(-0.18f, 0.72f), new Vector2(0.05f, -0.65f), 0.045f);
                    return Mathf.Clamp01(Mathf.Max(peak1, peak2) - ridge * 0.45f);
                }

                case GrimoireIconId.Ventus:
                {
                    // 3 linhas onduladas horizontais (vento)
                    float a = 0f;
                    float[] ys = { 0.44f, 0.0f, -0.44f };
                    float[] xMaxs = { 0.62f, 0.82f, 0.56f };
                    for (int i = 0; i < 3; i++)
                    {
                        float waveY = ys[i] + Mathf.Sin(x * 4.2f + i * 1.1f) * 0.11f;
                        if (x >= -0.82f && x <= xMaxs[i])
                            a = Mathf.Max(a, SmoothStep(0.095f, 0.045f, Mathf.Abs(y - waveY)));
                        // Espiral pequena na ponta direita
                        a = Mathf.Max(a, StrokeRing(x - (xMaxs[i] - 0.02f), y - (ys[i] + 0.12f), 0.12f, 0.055f));
                    }
                    return a;
                }

                case GrimoireIconId.Lux:
                {
                    // Estrela de 4 pontas brilhante + núcleo solar
                    float starX = Mathf.Pow(Mathf.Abs(x), 0.55f) + Mathf.Pow(Mathf.Abs(y), 0.55f);
                    float mainStar = SmoothStep(0.95f, 0.86f, starX);
                    float diagX = (x + y) * 0.7071f;
                    float diagY = (x - y) * 0.7071f;
                    float subStar = SmoothStep(0.68f, 0.58f, Mathf.Pow(Mathf.Abs(diagX), 0.6f) + Mathf.Pow(Mathf.Abs(diagY), 0.6f));
                    return Mathf.Max(mainStar, subStar * 0.85f);
                }

                case GrimoireIconId.Umbra:
                {
                    // Lua crescente nítida
                    float full = FillCircle(x + 0.08f, y, 0.72f);
                    float cut = FillCircle(x - 0.24f, y - 0.10f, 0.60f);
                    return Mathf.Clamp01(full - cut);
                }

                case GrimoireIconId.Gravis:
                {
                    // Espiral concêntrica / vórtice gravitacional
                    float r = Mathf.Sqrt(x * x + y * y);
                    float ang = Mathf.Atan2(y, x);
                    float core = FillCircle(x, y, 0.22f);
                    float spiralVal = Mathf.Sin(r * 13.5f - ang * 2.0f);
                    float spiral = SmoothStep(0.35f, 0.75f, spiralVal) * SmoothStep(0.88f, 0.72f, r) * SmoothStep(0.18f, 0.30f, r);
                    return Mathf.Max(core, spiral);
                }

                // ==================== ETAPA 2: FORMAS ====================
                case GrimoireIconId.Trias:
                {
                    // Ponta de lança / seta afiada apontando na diagonal superior direita (↗)
                    float shaft = StrokeSegment(x, y, new Vector2(-0.70f, -0.70f), new Vector2(0.45f, 0.45f), 0.11f);
                    float head = FillTriangle(x, y, new Vector2(0.78f, 0.78f), new Vector2(0.05f, 0.56f), new Vector2(0.56f, 0.05f));
                    return Mathf.Max(shaft, head);
                }

                case GrimoireIconId.Flux:
                {
                    // Raio contínuo horizontal grosso com brilho nas pontas (═══>)
                    float beam = StrokeSegment(x, y, new Vector2(-0.82f, 0f), new Vector2(0.55f, 0f), 0.14f);
                    float upper = StrokeSegment(x, y, new Vector2(-0.75f, 0.28f), new Vector2(0.35f, 0.28f), 0.055f);
                    float lower = StrokeSegment(x, y, new Vector2(-0.75f, -0.28f), new Vector2(0.35f, -0.28f), 0.055f);
                    float tip = FillTriangle(x, y, new Vector2(0.88f, 0f), new Vector2(0.35f, 0.36f), new Vector2(0.35f, -0.36f));
                    return Mathf.Max(Mathf.Max(beam, tip), Mathf.Max(upper, lower) * 0.85f);
                }

                case GrimoireIconId.Penta:
                {
                    // Círculo tracejado com alvo/ponto no centro (área de impacto)
                    float ang = Mathf.Atan2(y, x);
                    float dash = Mathf.Sin(ang * 8f) > -0.15f ? 1f : 0f;
                    float outerRing = StrokeRing(x, y, 0.72f, 0.085f) * dash;
                    float innerRing = StrokeRing(x, y, 0.40f, 0.06f);
                    float centerDot = FillCircle(x, y, 0.16f);
                    return Mathf.Max(outerRing, Mathf.Max(innerRing, centerDot));
                }

                case GrimoireIconId.Quadra:
                {
                    // Superfície horizontal com 3 linhas/pilares subindo dela (terreno)
                    float ground = StrokeSegment(x, y, new Vector2(-0.82f, -0.58f), new Vector2(0.82f, -0.58f), 0.10f);
                    float p1 = StrokeSegment(x, y, new Vector2(-0.48f, -0.55f), new Vector2(-0.48f, 0.32f), 0.09f);
                    float p2 = StrokeSegment(x, y, new Vector2(0.0f, -0.55f), new Vector2(0.0f, 0.72f), 0.10f);
                    float p3 = StrokeSegment(x, y, new Vector2(0.48f, -0.55f), new Vector2(0.48f, 0.45f), 0.09f);
                    return Mathf.Max(Mathf.Max(ground, p1), Mathf.Max(p2, p3));
                }

                case GrimoireIconId.Orbis:
                {
                    // Silhueta clássica de escudo (brasão)
                    float topBox = (y >= -0.05f && y <= 0.72f && Mathf.Abs(x) <= 0.64f) ? 1f : 0f;
                    float botV = 0f;
                    if (y < -0.05f && y >= -0.82f)
                    {
                        float t = (-0.05f - y) / 0.77f;
                        float halfW = 0.64f * (1f - t * t);
                        botV = SmoothStep(halfW + 0.05f, halfW - 0.05f, Mathf.Abs(x));
                    }
                    float shield = Mathf.Max(topBox, botV);
                    // Recorte interno para parecer escudo com borda grossa
                    float innerTop = (y >= 0.02f && y <= 0.54f && Mathf.Abs(x) <= 0.44f) ? 1f : 0f;
                    float innerBot = 0f;
                    if (y < 0.02f && y >= -0.58f)
                    {
                        float t = (0.02f - y) / 0.60f;
                        float halfW = 0.44f * (1f - t * t);
                        innerBot = SmoothStep(halfW + 0.04f, halfW - 0.04f, Mathf.Abs(x));
                    }
                    float inner = Mathf.Max(innerTop, innerBot);
                    return Mathf.Clamp01(shield - inner * 0.65f);
                }

                case GrimoireIconId.Saltus:
                {
                    // Seta dupla rápida (>>) com linhas de velocidade
                    float c1 = Mathf.Max(
                        StrokeSegment(x, y, new Vector2(-0.10f, 0.56f), new Vector2(0.48f, 0f), 0.10f),
                        StrokeSegment(x, y, new Vector2(-0.10f, -0.56f), new Vector2(0.48f, 0f), 0.10f));
                    float c2 = Mathf.Max(
                        StrokeSegment(x, y, new Vector2(0.24f, 0.56f), new Vector2(0.82f, 0f), 0.10f),
                        StrokeSegment(x, y, new Vector2(0.24f, -0.56f), new Vector2(0.82f, 0f), 0.10f));
                    float spd1 = StrokeSegment(x, y, new Vector2(-0.82f, 0.26f), new Vector2(-0.30f, 0.26f), 0.065f);
                    float spd2 = StrokeSegment(x, y, new Vector2(-0.74f, 0.0f), new Vector2(-0.18f, 0.0f), 0.065f);
                    float spd3 = StrokeSegment(x, y, new Vector2(-0.82f, -0.26f), new Vector2(-0.30f, -0.26f), 0.065f);
                    return Mathf.Max(Mathf.Max(c1, c2), Mathf.Max(spd1, Mathf.Max(spd2, spd3)));
                }

                case GrimoireIconId.Custos:
                {
                    // Torre / obelisco vertical com topo brilhante
                    float baseBar = StrokeSegment(x, y, new Vector2(-0.52f, -0.72f), new Vector2(0.52f, -0.72f), 0.10f);
                    float tower = (y >= -0.72f && y <= 0.32f && Mathf.Abs(x) <= Mathf.Lerp(0.32f, 0.18f, (y + 0.72f) / 1.04f)) ? 1f : 0f;
                    float crown = FillCircle(x, y - 0.62f, 0.20f);
                    float halo = StrokeRing(x, y - 0.62f, 0.32f, 0.045f);
                    return Mathf.Max(Mathf.Max(baseBar, tower), Mathf.Max(crown, halo));
                }

                // ==================== ETAPA 3: MODIFICADORES / VETORES ====================
                case GrimoireIconId.Locus:
                {
                    // Mira / alvo com cruz central (⊕)
                    float ring = StrokeRing(x, y, 0.64f, 0.085f);
                    float h = StrokeSegment(x, y, new Vector2(-0.85f, 0f), new Vector2(0.85f, 0f), 0.075f);
                    float v = StrokeSegment(x, y, new Vector2(0f, -0.85f), new Vector2(0f, 0.85f), 0.075f);
                    float dot = FillCircle(x, y, 0.14f);
                    return Mathf.Max(Mathf.Max(ring, dot), Mathf.Max(h, v));
                }

                case GrimoireIconId.Spargo:
                {
                    // Leque / cone se abrindo com 3 setas divergentes
                    float s1 = StrokeSegment(x, y, new Vector2(-0.72f, 0f), new Vector2(0.68f, 0f), 0.085f);
                    float s2 = StrokeSegment(x, y, new Vector2(-0.72f, 0f), new Vector2(0.58f, 0.62f), 0.085f);
                    float s3 = StrokeSegment(x, y, new Vector2(-0.72f, 0f), new Vector2(0.58f, -0.62f), 0.085f);
                    float t1 = FillCircle(x - 0.72f, y, 0.14f);
                    float t2 = FillCircle(x - 0.62f, y - 0.62f, 0.14f);
                    float t3 = FillCircle(x - 0.62f, y + 0.62f, 0.14f);
                    return Mathf.Max(Mathf.Max(s1, Mathf.Max(s2, s3)), Mathf.Max(t1, Mathf.Max(t2, t3)));
                }

                case GrimoireIconId.Circum:
                {
                    // 4 setas apontando para dentro de um ponto central
                    float center = FillCircle(x, y, 0.16f);
                    float a1 = StrokeSegment(x, y, new Vector2(-0.82f, 0f), new Vector2(-0.28f, 0f), 0.085f);
                    float a2 = StrokeSegment(x, y, new Vector2(0.82f, 0f), new Vector2(0.28f, 0f), 0.085f);
                    float a3 = StrokeSegment(x, y, new Vector2(0f, 0.82f), new Vector2(0f, 0.28f), 0.085f);
                    float a4 = StrokeSegment(x, y, new Vector2(0f, -0.82f), new Vector2(0f, -0.28f), 0.085f);
                    float ring = StrokeRing(x, y, 0.46f, 0.055f);
                    return Mathf.Max(Mathf.Max(center, ring), Mathf.Max(Mathf.Max(a1, a2), Mathf.Max(a3, a4)));
                }

                case GrimoireIconId.Revers:
                {
                    // Seta curva em formato de "U" voltando (↩)
                    float topLine = StrokeSegment(x, y, new Vector2(-0.55f, 0.42f), new Vector2(0.25f, 0.42f), 0.095f);
                    float botLine = StrokeSegment(x, y, new Vector2(-0.55f, -0.42f), new Vector2(0.25f, -0.42f), 0.095f);
                    float curve = (x >= 0.22f) ? StrokeRing(x - 0.25f, y, 0.42f, 0.095f) : 0f;
                    float arrowHead = FillTriangle(x, y, new Vector2(-0.84f, -0.42f), new Vector2(-0.36f, -0.14f), new Vector2(-0.36f, -0.70f));
                    return Mathf.Max(Mathf.Max(topLine, botLine), Mathf.Max(curve, arrowHead));
                }

                // ==================== ETAPA 4: GATILHOS / FINALIZAÇÃO ====================
                case GrimoireIconId.Clavis:
                {
                    // Estrela de explosão / faísca de disparo imediato (8 pontas)
                    float r = Mathf.Sqrt(x * x + y * y);
                    float ang = Mathf.Atan2(y, x);
                    float burstR = 0.56f + 0.30f * Mathf.Cos(ang * 8f);
                    return SmoothStep(burstR + 0.04f, burstR - 0.04f, r);
                }

                case GrimoireIconId.Porta:
                {
                    // Círculo no chão com dentes/marcações de runa armada
                    float ring = StrokeRing(x, y, 0.62f, 0.09f);
                    float ang = Mathf.Atan2(y, x);
                    float r = Mathf.Sqrt(x * x + y * y);
                    float teeth = (r >= 0.34f && r <= 0.60f && Mathf.Cos(ang * 6f) > 0.62f) ? 1f : 0f;
                    float core = FillCircle(x, y, 0.16f);
                    return Mathf.Max(ring, Mathf.Max(teeth, core));
                }

                case GrimoireIconId.Fusao:
                {
                    // Dois anéis se fundindo no centro (interseção)
                    float left = StrokeRing(x + 0.28f, y, 0.48f, 0.095f);
                    float right = StrokeRing(x - 0.28f, y, 0.48f, 0.095f);
                    float centerSpark = FillCircle(x, y, 0.16f);
                    return Mathf.Max(centerSpark, Mathf.Max(left, right));
                }

                case GrimoireIconId.Gatilho:
                {
                    // Seta batendo em uma parede com ondas de impacto
                    float wall = StrokeSegment(x, y, new Vector2(0.56f, -0.74f), new Vector2(0.56f, 0.74f), 0.10f);
                    float arrow = StrokeSegment(x, y, new Vector2(-0.82f, 0f), new Vector2(0.32f, 0f), 0.095f);
                    float tip = FillTriangle(x, y, new Vector2(0.48f, 0f), new Vector2(0.08f, 0.26f), new Vector2(0.08f, -0.26f));
                    float spark1 = StrokeSegment(x, y, new Vector2(0.48f, 0.12f), new Vector2(0.18f, 0.56f), 0.06f);
                    float spark2 = StrokeSegment(x, y, new Vector2(0.48f, -0.12f), new Vector2(0.18f, -0.56f), 0.06f);
                    return Mathf.Max(Mathf.Max(wall, Mathf.Max(arrow, tip)), Mathf.Max(spark1, spark2));
                }

                case GrimoireIconId.Host:
                {
                    // Silhueta de mago/pessoa com aura ao redor
                    float head = FillCircle(x, y - 0.30f, 0.20f);
                    float body = FillTriangle(x, y, new Vector2(0f, 0.14f), new Vector2(-0.40f, -0.68f), new Vector2(0.40f, -0.68f));
                    float aura = StrokeRing(x, y, 0.78f, 0.075f);
                    return Mathf.Max(aura, Mathf.Max(head, body));
                }

                default:
                    return FillCircle(x, y, 0.5f);
            }
        }

        private static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static float FillCircle(float x, float y, float radius)
        {
            float d = Mathf.Sqrt(x * x + y * y);
            return SmoothStep(radius + 0.045f, radius - 0.045f, d);
        }

        private static float StrokeRing(float x, float y, float radius, float halfThickness)
        {
            float d = Mathf.Abs(Mathf.Sqrt(x * x + y * y) - radius);
            return SmoothStep(halfThickness + 0.04f, halfThickness - 0.04f, d);
        }

        private static float StrokeSegment(float x, float y, Vector2 a, Vector2 b, float halfThickness)
        {
            Vector2 p = new Vector2(x, y);
            Vector2 pa = p - a;
            Vector2 ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Mathf.Max(0.0001f, Vector2.Dot(ba, ba)));
            float d = (pa - ba * h).magnitude;
            return SmoothStep(halfThickness + 0.04f, halfThickness - 0.04f, d);
        }

        private static float FillTriangle(float x, float y, Vector2 a, Vector2 b, Vector2 c)
        {
            Vector2 p = new Vector2(x, y);
            float d1 = Sign(p, a, b);
            float d2 = Sign(p, b, c);
            float d3 = Sign(p, c, a);
            bool hasNeg = (d1 < 0f) || (d2 < 0f) || (d3 < 0f);
            bool hasPos = (d1 > 0f) || (d2 > 0f) || (d3 > 0f);
            return !(hasNeg && hasPos) ? 1f : 0f;
        }

        private static float Sign(Vector2 p1, Vector2 p2, Vector2 p3)
        {
            return (p1.x - p3.x) * (p2.y - p3.y) - (p2.x - p3.x) * (p1.y - p3.y);
        }
    }
}
