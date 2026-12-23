using System.Collections.Generic;
using System.IO;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Visuals;
using UnityEditor;
using UnityEngine;

namespace MagicWorld.EditorTools
{
    /// <summary>
    /// Gera 8 texturas PNG limpas (256x256, branco sobre fundo transparente) em Assets/_Project/Textures/VFX/Particles/
    /// e vincula automaticamente particleTexture, particleAdditiveBlend, impactArchetype e hasPersistentAftermath
    /// em todos os 28 ElementVisualProfile (7 base + 21 fusões).
    /// O usuário pode substituir qualquer PNG dessa pasta ou arrastar sua própria imagem no Inspector de cada EVP_*.
    /// </summary>
    public static class ParticleTextureAndImpactConfigurator
    {
        private const string TexturesFolder = "Assets/_Project/Textures/VFX/Particles";
        private const string ProfilesFolder = "Assets/_Project/ScriptableObjects/VFX/Elements";
        private const int TexSize = 256;

        [MenuItem("MagicWorld/VFX/Generate Particle Textures & Bind All 28 Impacts")]
        public static void GenerateAndBindAll()
        {
            EnsureFolder(TexturesFolder);

            Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>
            {
                ["Flame"] = GenerateOrLoadPng("T_Particle_Flame.png", DrawFlame),
                ["Snowflake"] = GenerateOrLoadPng("T_Particle_Snowflake.png", DrawSnowflake),
                ["WindSwirl"] = GenerateOrLoadPng("T_Particle_WindSwirl.png", DrawWindSwirl),
                ["RockShard"] = GenerateOrLoadPng("T_Particle_RockShard.png", DrawRockShard),
                ["Droplet"] = GenerateOrLoadPng("T_Particle_Droplet.png", DrawDroplet),
                ["SparkStar"] = GenerateOrLoadPng("T_Particle_SparkStar.png", DrawSparkStar),
                ["SmokePuff"] = GenerateOrLoadPng("T_Particle_SmokePuff.png", DrawSmokePuff),
                ["VoidWisp"] = GenerateOrLoadPng("T_Particle_VoidWisp.png", DrawVoidWisp)
            };

            string[] guids = AssetDatabase.FindAssets("t:ElementVisualProfile", new[] { ProfilesFolder });
            int updated = 0;

            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                ElementVisualProfile prof = AssetDatabase.LoadAssetAtPath<ElementVisualProfile>(path);
                if (prof == null) continue;

                ResolveDefaults(prof, out ImpactArchetype arch, out string texKey, out bool additive, out bool aftermath);
                prof.impactArchetype = arch;
                prof.particleAdditiveBlend = additive;
                prof.hasPersistentAftermath = aftermath;

                if (textures.TryGetValue(texKey, out Texture2D tex) && tex != null)
                    prof.particleTexture = tex;

                EditorUtility.SetDirty(prof);
                updated++;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            ElementVisualDatabase.ClearCache();

            Debug.Log($"[ParticleTextureAndImpactConfigurator] Geradas 8 texturas PNG em {TexturesFolder} e configurados {updated} perfis (ImpactArchetype + ParticleTexture + Aftermath).");
        }

        private static void ResolveDefaults(
            ElementVisualProfile prof,
            out ImpactArchetype arch,
            out string texKey,
            out bool additive,
            out bool aftermath)
        {
            if (prof.IsFusionProfile)
            {
                switch (prof.fusionType)
                {
                    case ElementalFusion.Glacies:  arch = ImpactArchetype.IceShatter;       texKey = "Snowflake"; additive = true;  aftermath = true;  return;
                    case ElementalFusion.Crysta:   arch = ImpactArchetype.IceShatter;       texKey = "RockShard"; additive = true;  aftermath = false; return;
                    case ElementalFusion.Prisma:   arch = ImpactArchetype.SkyPillar;        texKey = "SparkStar"; additive = true;  aftermath = false; return;
                    case ElementalFusion.Fulgur:   arch = ImpactArchetype.SkyPillar;        texKey = "SparkStar"; additive = true;  aftermath = false; return;
                    case ElementalFusion.Solis:    arch = ImpactArchetype.SkyPillar;        texKey = "Flame";     additive = true;  aftermath = true;  return;
                    case ElementalFusion.Quasar:   arch = ImpactArchetype.SkyPillar;        texKey = "SparkStar"; additive = true;  aftermath = false; return;
                    case ElementalFusion.Vulcan:   arch = ImpactArchetype.FireballBurst;    texKey = "Flame";     additive = true;  aftermath = true;  return;
                    case ElementalFusion.Inferna:  arch = ImpactArchetype.FireballBurst;    texKey = "Flame";     additive = true;  aftermath = true;  return;
                    case ElementalFusion.Cineris:  arch = ImpactArchetype.FireballBurst;    texKey = "Flame";     additive = false; aftermath = true;  return;
                    case ElementalFusion.Stella:   arch = ImpactArchetype.FireballBurst;    texKey = "SparkStar"; additive = true;  aftermath = true;  return;
                    case ElementalFusion.Vortex:   arch = ImpactArchetype.WindCyclone;      texKey = "WindSwirl"; additive = true;  aftermath = false; return;
                    case ElementalFusion.Arena:    arch = ImpactArchetype.WindCyclone;      texKey = "RockShard"; additive = false; aftermath = false; return;
                    case ElementalFusion.Nebula:   arch = ImpactArchetype.WindCyclone;      texKey = "SmokePuff"; additive = false; aftermath = true;  return;
                    case ElementalFusion.Lutum:    arch = ImpactArchetype.LiquidSplash;     texKey = "Droplet";   additive = false; aftermath = true;  return;
                    case ElementalFusion.Venenum:  arch = ImpactArchetype.LiquidSplash;     texKey = "Droplet";   additive = true;  aftermath = true;  return;
                    case ElementalFusion.Abyssus:  arch = ImpactArchetype.LiquidSplash;     texKey = "Droplet";   additive = true;  aftermath = false; return;
                    case ElementalFusion.Obside:   arch = ImpactArchetype.EarthRupture;     texKey = "RockShard"; additive = false; aftermath = true;  return;
                    case ElementalFusion.Seismos:  arch = ImpactArchetype.EarthRupture;     texKey = "RockShard"; additive = false; aftermath = false; return;
                    case ElementalFusion.Nihil:    arch = ImpactArchetype.GravityImplosion; texKey = "VoidWisp";  additive = true;  aftermath = false; return;
                    case ElementalFusion.Vacuus:   arch = ImpactArchetype.GravityImplosion; texKey = "WindSwirl"; additive = true;  aftermath = false; return;
                    case ElementalFusion.Eclipsa:  arch = ImpactArchetype.GravityImplosion; texKey = "VoidWisp";  additive = true;  aftermath = false; return;
                }
            }

            switch (prof.elementType)
            {
                case MagicElement.Ignis:  arch = ImpactArchetype.FireballBurst;    texKey = "Flame";     additive = true;  aftermath = true;  return;
                case MagicElement.Aqua:   arch = ImpactArchetype.LiquidSplash;     texKey = "Droplet";   additive = true;  aftermath = false; return;
                case MagicElement.Terra:  arch = ImpactArchetype.EarthRupture;     texKey = "RockShard"; additive = false; aftermath = false; return;
                case MagicElement.Ventus: arch = ImpactArchetype.WindCyclone;      texKey = "WindSwirl"; additive = true;  aftermath = false; return;
                case MagicElement.Lux:    arch = ImpactArchetype.SkyPillar;        texKey = "SparkStar"; additive = true;  aftermath = false; return;
                case MagicElement.Umbra:  arch = ImpactArchetype.GravityImplosion; texKey = "SmokePuff"; additive = false; aftermath = false; return;
                case MagicElement.Gravis: arch = ImpactArchetype.GravityImplosion; texKey = "VoidWisp";  additive = true;  aftermath = false; return;
                default:                  arch = ImpactArchetype.FireballBurst;    texKey = "SparkStar"; additive = true;  aftermath = false; return;
            }
        }

        private delegate float PixelAlphaFn(float nx, float ny); // nx, ny em [-1, 1]

        private static Texture2D GenerateOrLoadPng(string fileName, PixelAlphaFn fn)
        {
            string assetPath = $"{TexturesFolder}/{fileName}";
            string fullPath = Path.Combine(Directory.GetCurrentDirectory(), assetPath);

            // Se o usuário já substituiu/criou a imagem, preserva o arquivo dele!
            if (!File.Exists(fullPath))
            {
                Texture2D tex = new Texture2D(TexSize, TexSize, TextureFormat.RGBA32, false);
                Color[] pixels = new Color[TexSize * TexSize];
                for (int y = 0; y < TexSize; y++)
                {
                    float ny = (y / (float)(TexSize - 1)) * 2f - 1f;
                    for (int x = 0; x < TexSize; x++)
                    {
                        float nx = (x / (float)(TexSize - 1)) * 2f - 1f;
                        float a = Mathf.Clamp01(fn(nx, ny));
                        pixels[y * TexSize + x] = new Color(1f, 1f, 1f, a);
                    }
                }
                tex.SetPixels(pixels);
                tex.Apply();
                File.WriteAllBytes(fullPath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);

                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
                TextureImporter imp = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                if (imp != null)
                {
                    imp.textureType = TextureImporterType.Default;
                    imp.alphaSource = TextureImporterAlphaSource.FromInput;
                    imp.alphaIsTransparency = true;
                    imp.wrapMode = TextureWrapMode.Clamp;
                    imp.mipmapEnabled = true;
                    imp.SaveAndReimport();
                }
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        // 1. Chama estilizada (silhueta de fogo pontiaguda com leve curva S)
        private static float DrawFlame(float x, float y)
        {
            float t = (y + 1f) * 0.5f; // 0 = base, 1 = ponta
            if (t < 0.05f || t > 0.96f) return 0f;
            float sway = Mathf.Sin(t * Mathf.PI * 1.6f) * 0.14f * t;
            float width = Mathf.Sin(Mathf.Pow(t, 0.72f) * Mathf.PI) * (1f - t * 0.35f) * 0.68f;
            float dx = Mathf.Abs(x - sway);
            if (width <= 0.001f) return 0f;
            float body = Mathf.Clamp01(1f - dx / width);
            float core = Mathf.Pow(body, 0.65f);
            // Recorte interno suave nas bordas laterais
            float flicker = 0.85f + 0.15f * Mathf.Sin(y * 10f + x * 6f);
            return Mathf.SmoothStep(0f, 1f, core) * flicker;
        }

        // 2. Floco de neve de 6 pontas com ramificações
        private static float DrawSnowflake(float x, float y)
        {
            float r = Mathf.Sqrt(x * x + y * y);
            if (r > 0.94f) return 0f;
            float ang = Mathf.Atan2(y, x);
            float sector = Mathf.Abs(Mathf.Repeat(ang + Mathf.PI / 6f, Mathf.PI / 3f) - Mathf.PI / 6f);
            float px = r * Mathf.Cos(sector);
            float py = r * Mathf.Sin(sector);

            // Haste principal
            float stem = Mathf.Clamp01(1f - py / 0.055f) * Mathf.Clamp01((0.90f - px) * 8f);
            // 2 ramos diagonais em V
            float b1 = Mathf.Abs((px - 0.38f) * 0.65f - py);
            float branch1 = Mathf.Clamp01(1f - b1 / 0.042f) * (px > 0.34f && px < 0.68f ? 1f : 0f);
            float b2 = Mathf.Abs((px - 0.60f) * 0.65f - py);
            float branch2 = Mathf.Clamp01(1f - b2 / 0.038f) * (px > 0.56f && px < 0.82f ? 1f : 0f);
            // Núcleo hexagonal central
            float center = Mathf.Clamp01(1f - r / 0.22f);

            return Mathf.Clamp01(Mathf.Max(Mathf.Max(stem, center), Mathf.Max(branch1, branch2)));
        }

        // 3. Traço curvo/espiral de vento (meia-lua fina estilizada)
        private static float DrawWindSwirl(float x, float y)
        {
            float r = Mathf.Sqrt(x * x + y * y);
            float ang = Mathf.Atan2(y, x);
            float arcMask = Mathf.SmoothStep(-2.2f, -0.5f, ang) * Mathf.SmoothStep(2.2f, 0.5f, ang);
            float ringDist = Mathf.Abs(r - (0.58f + ang * 0.08f));
            float thickness = Mathf.Lerp(0.14f, 0.02f, Mathf.Abs(ang) / 2.2f);
            float stroke = Mathf.Clamp01(1f - ringDist / Mathf.Max(0.01f, thickness));
            return Mathf.SmoothStep(0f, 1f, stroke) * arcMask;
        }

        // 4. Lasca angular facetada de pedra/cristal (polígono irregular de 5 lados)
        private static float DrawRockShard(float x, float y)
        {
            float ang = Mathf.Atan2(y, x);
            float r = Mathf.Sqrt(x * x + y * y);
            float polyR = 0.62f + 0.18f * Mathf.Cos(ang * 5f + 0.4f) + 0.08f * Mathf.Sin(ang * 3f);
            return Mathf.SmoothStep(polyR, polyR - 0.08f, r);
        }

        // 5. Gota / respingo líquido (base cheia, ponta afinada em cima)
        private static float DrawDroplet(float x, float y)
        {
            float t = (y + 0.85f) / 1.7f;
            if (t < 0f || t > 1f) return 0f;
            float w = Mathf.Sin(Mathf.Pow(t, 0.55f) * Mathf.PI) * (1f - t * 0.45f) * 0.72f;
            float d = Mathf.Abs(x) / Mathf.Max(0.001f, w);
            return Mathf.SmoothStep(1f, 0.72f, d);
        }

        // 6. Estrela/faísca de 4 pontas brilhante
        private static float DrawSparkStar(float x, float y)
        {
            float r = Mathf.Sqrt(x * x + y * y);
            if (r > 0.96f) return 0f;
            float ax = Mathf.Abs(x);
            float ay = Mathf.Abs(y);
            float cross = Mathf.Pow(Mathf.Clamp01(1f - (ax * ay) * 18f), 2.5f) * Mathf.Clamp01(1f - r);
            float glow = Mathf.Pow(Mathf.Clamp01(1f - r * 1.4f), 2.2f);
            return Mathf.Clamp01(cross * 1.35f + glow);
        }

        // 7. Nuvem macia orgânica de fumaça/vapor
        private static float DrawSmokePuff(float x, float y)
        {
            float d1 = Vector2.Distance(new Vector2(x, y), new Vector2(0f, 0f));
            float d2 = Vector2.Distance(new Vector2(x, y), new Vector2(0.28f, 0.14f));
            float d3 = Vector2.Distance(new Vector2(x, y), new Vector2(-0.26f, -0.10f));
            float d4 = Vector2.Distance(new Vector2(x, y), new Vector2(0.05f, -0.26f));
            float p1 = Mathf.SmoothStep(0.75f, 0.15f, d1);
            float p2 = Mathf.SmoothStep(0.55f, 0.10f, d2) * 0.85f;
            float p3 = Mathf.SmoothStep(0.52f, 0.10f, d3) * 0.85f;
            float p4 = Mathf.SmoothStep(0.48f, 0.10f, d4) * 0.75f;
            return Mathf.Clamp01(Mathf.Max(Mathf.Max(p1, p2), Mathf.Max(p3, p4)));
        }

        // 8. Anel/wisp sombrio para Umbra/Gravis
        private static float DrawVoidWisp(float x, float y)
        {
            float r = Mathf.Sqrt(x * x + y * y);
            float ring = Mathf.SmoothStep(0.22f, 0.0f, Mathf.Abs(r - 0.56f));
            float core = Mathf.SmoothStep(0.32f, 0.0f, r) * 0.6f;
            return Mathf.Clamp01(ring + core);
        }

        private static void EnsureFolder(string folderPath)
        {
            string[] parts = folderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = $"{current}/{parts[i]}";
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }
    }
}
