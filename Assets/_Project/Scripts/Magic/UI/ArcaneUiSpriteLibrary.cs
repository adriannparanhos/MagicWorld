using UnityEngine;

namespace MagicWorld.Magic.UI
{
    /// <summary>
    /// Biblioteca procedural de sprites 9-sliced em estilo "Vidro Arcano" (cantos chanfrados,
    /// gradiente translúcido, filetes ornamentados, medalhões circulares de orbe e feixes conectores).
    /// Gerados 1 única vez em memória e cacheados estaticamente (0 alocações por frame).
    /// </summary>
    public static class ArcaneUiSpriteLibrary
    {
        private static Sprite _cardBodySprite;
        private static Sprite _cardFrameSprite;
        private static Sprite _pillBodySprite;
        private static Sprite _pillFrameSprite;
        private static Sprite _orbSocketSprite;
        private static Sprite _orbRingSprite;
        private static Sprite _softRadialGlowSprite;
        private static Sprite _beamConnectorSprite;
        private static Sprite _keyBadgeSprite;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _cardBodySprite = null;
            _cardFrameSprite = null;
            _pillBodySprite = null;
            _pillFrameSprite = null;
            _orbSocketSprite = null;
            _orbRingSprite = null;
            _softRadialGlowSprite = null;
            _beamConnectorSprite = null;
            _keyBadgeSprite = null;
        }

        public static Sprite CardBodySprite => _cardBodySprite != null ? _cardBodySprite : (_cardBodySprite = BuildChamferedRect(64, 10f, 0f, isFrame: false, borderSlice: 16));
        public static Sprite CardFrameSprite => _cardFrameSprite != null ? _cardFrameSprite : (_cardFrameSprite = BuildChamferedRect(64, 10f, 2.2f, isFrame: true, borderSlice: 16));
        public static Sprite PillBodySprite => _pillBodySprite != null ? _pillBodySprite : (_pillBodySprite = BuildChamferedRect(48, 8f, 0f, isFrame: false, borderSlice: 12));
        public static Sprite PillFrameSprite => _pillFrameSprite != null ? _pillFrameSprite : (_pillFrameSprite = BuildChamferedRect(48, 8f, 1.85f, isFrame: true, borderSlice: 12));
        public static Sprite OrbSocketSprite => _orbSocketSprite != null ? _orbSocketSprite : (_orbSocketSprite = BuildOrbSocket(72));
        public static Sprite OrbRingSprite => _orbRingSprite != null ? _orbRingSprite : (_orbRingSprite = BuildOrbRing(72));
        public static Sprite SoftRadialGlowSprite => _softRadialGlowSprite != null ? _softRadialGlowSprite : (_softRadialGlowSprite = BuildRadialGlow(64));
        public static Sprite BeamConnectorSprite => _beamConnectorSprite != null ? _beamConnectorSprite : (_beamConnectorSprite = BuildBeamConnector(48, 16));
        public static Sprite KeyBadgeSprite => _keyBadgeSprite != null ? _keyBadgeSprite : (_keyBadgeSprite = BuildKeyBadge(36));

        /// <summary>
        /// SDF de retângulo octogonal (chanfrado nos 4 cantos) com preenchimento vidro + sheen superior OU moldura luminosa.
        /// </summary>
        private static Sprite BuildChamferedRect(int size, float chamferPx, float strokePx, bool isFrame, float borderSlice)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float half = size * 0.5f;
            float maxExtent = half - 1.5f;
            Color[] pixels = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                float py = y + 0.5f - half;
                float ay = Mathf.Abs(py);
                float vNorm = y / (float)(size - 1); // 0 = bottom, 1 = top

                for (int x = 0; x < size; x++)
                {
                    float px = x + 0.5f - half;
                    float ax = Mathf.Abs(px);

                    // Distância assinada para retângulo com cantos chanfrados a 45 graus
                    float dBox = Mathf.Max(ax, ay) - maxExtent;
                    float dDiag = ((ax + ay) - (2f * maxExtent - chamferPx)) * 0.70710678f;
                    float sd = Mathf.Max(dBox, dDiag); // < 0 dentro, > 0 fora

                    if (!isFrame)
                    {
                        float inside = Mathf.Clamp01(0.5f - sd);
                        if (inside <= 0.001f)
                        {
                            pixels[y * size + x] = Color.clear;
                            continue;
                        }

                        // Gradiente translúcido de vidro arcano (topo iluminado, base profunda) + leve brilho de borda interna
                        float vertGrad = Mathf.Lerp(0.76f, 1.0f, vNorm);
                        float topSheen = Mathf.Clamp01(1f - Mathf.Abs(sd + 3.2f) * 0.35f) * Mathf.Clamp01((vNorm - 0.65f) * 3.0f) * 0.22f;
                        float lum = Mathf.Clamp01(vertGrad + topSheen);
                        pixels[y * size + x] = new Color(lum, lum, lum, inside);
                    }
                    else
                    {
                        // Moldura chanfrada com realce delicado nos cantos chanfrados e topo
                        float outerMask = Mathf.Clamp01(0.5f - sd);
                        float innerMask = Mathf.Clamp01(0.5f - (sd + strokePx));
                        float ring = Mathf.Clamp01(outerMask - innerMask);

                        // Filete interno ultra-fino apenas perto da borda para sensação de profundidade arcana
                        float innerHairline = Mathf.Clamp01(1f - Mathf.Abs(sd + strokePx + 2.4f) * 1.15f) * 0.22f * Mathf.Clamp01(0.5f - sd);

                        // Reforço sutil nos 4 cantos chanfrados (ornamento de vértice)
                        float nearCorner = Mathf.Clamp01(1f - Mathf.Abs(dDiag - dBox) * 0.32f) * ring;
                        float alpha = Mathf.Clamp01(ring * (0.86f + 0.14f * vNorm) + nearCorner * 0.20f + innerHairline);
                        float lum = Mathf.Clamp01(0.88f + nearCorner * 0.12f + vNorm * 0.10f);
                        pixels[y * size + x] = new Color(lum, lum, lum, alpha);
                    }
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);

            return Sprite.Create(
                tex,
                new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect,
                new Vector4(borderSlice, borderSlice, borderSlice, borderSlice));
        }

        /// <summary>
        /// Medalhão circular escuro translúcido com duplo anel rúnico interno para os 3 engastes de orbes.
        /// </summary>
        private static Sprite BuildOrbSocket(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float half = size * 0.5f;
            float invR = 1f / (half - 2f);
            Color[] pixels = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f - half) * invR;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f - half) * invR;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float disk = Mathf.Clamp01((0.92f - r) * 18f);
                    if (disk <= 0.001f)
                    {
                        pixels[y * size + x] = Color.clear;
                        continue;
                    }

                    // Centro profundo com brilho sutil na metade superior (vidro côncavo)
                    float radialDepth = Mathf.Lerp(0.75f, 0.96f, Mathf.Clamp01(r));
                    float topGlass = Mathf.Clamp01((ny - 0.15f) * 1.4f) * (1f - r * 0.5f) * 0.24f;
                    float innerRuneRing = Mathf.Clamp01(1f - Mathf.Abs(r - 0.74f) * 28f) * 0.30f;

                    float lum = Mathf.Clamp01(radialDepth + topGlass + innerRuneRing);
                    pixels[y * size + x] = new Color(lum, lum, lum, disk);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        /// <summary>
        /// Anel externo luminoso + 4 marcas cardeais (N/S/E/O) para o medalhão do orbe elemental.
        /// </summary>
        private static Sprite BuildOrbRing(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float half = size * 0.5f;
            float invR = 1f / (half - 1.5f);
            Color[] pixels = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f - half) * invR;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f - half) * invR;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);

                    float mainRing = Mathf.Clamp01((0.058f - Mathf.Abs(r - 0.89f)) * 28f);
                    float softHalo = Mathf.Clamp01((0.15f - Mathf.Abs(r - 0.89f)) * 6.5f) * 0.32f;

                    // 4 pequenos losangos/marcas cardeais no anel (N, S, L, O)
                    float cardinalAxis = Mathf.Min(Mathf.Abs(nx), Mathf.Abs(ny));
                    float cardinalTick = Mathf.Clamp01((0.055f - cardinalAxis) * 26f) *
                                         Mathf.Clamp01((0.10f - Mathf.Abs(r - 0.90f)) * 18f);

                    float alpha = Mathf.Clamp01(Mathf.Max(mainRing, cardinalTick) + softHalo);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        /// <summary>
        /// Halo radial suave para profundidade/glow atrás de orbes e ícones.
        /// </summary>
        private static Sprite BuildRadialGlow(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float half = size * 0.5f;
            float invR = 1f / half;
            Color[] pixels = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f - half) * invR;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f - half) * invR;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float t = Mathf.Clamp01(1f - r);
                    float a = t * t * t;
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        /// <summary>
        /// Feixe horizontal luminoso para conectar Orbe 1 ━━ Orbe 2 ━━ Orbe 3.
        /// </summary>
        private static Sprite BuildBeamConnector(int width, int height)
        {
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            Color[] pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
            {
                float ny = Mathf.Abs(((y + 0.5f) / height) * 2f - 1f); // 0 no centro, 1 nas bordas
                float core = Mathf.Clamp01((0.28f - ny) * 6.5f);
                float halo = Mathf.Pow(Mathf.Clamp01(1f - ny), 2.4f) * 0.55f;
                float vertA = Mathf.Clamp01(core + halo);

                for (int x = 0; x < width; x++)
                {
                    float u = (x + 0.5f) / width;
                    float edgeFade = Mathf.Clamp01(Mathf.Min(u, 1f - u) * 7f);
                    pixels[y * width + x] = new Color(1f, 1f, 1f, vertA * edgeFade);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return Sprite.Create(
                tex,
                new Rect(0, 0, width, height),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect,
                new Vector4(8f, 4f, 8f, 4f));
        }

        /// <summary>
        /// Pequeno losango/octógono preenchido para o badge de tecla [1..7] no canto do card.
        /// </summary>
        private static Sprite BuildKeyBadge(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float half = size * 0.5f;
            float maxE = half - 1.5f;
            Color[] pixels = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                float ay = Mathf.Abs(y + 0.5f - half);
                for (int x = 0; x < size; x++)
                {
                    float ax = Mathf.Abs(x + 0.5f - half);
                    float dBox = Mathf.Max(ax, ay) - maxE;
                    float dDiag = ((ax + ay) - (2f * maxE - 5.5f)) * 0.70710678f;
                    float sd = Mathf.Max(dBox, dDiag);
                    float a = Mathf.Clamp01(0.5f - sd);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }
    }
}
