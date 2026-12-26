using System.Collections;
using MagicWorld.Magic.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace MagicWorld.Magic.Visuals
{
    public enum SpellExplosionTier : byte
    {
        BaseFirstCircle = 0,
        DualFusionSecond = 1,
        MonumentalThirdOrFragor = 2
    }

    /// <summary>
    /// Sistema Modular de Explosão Elemental de Encerramento / Expiração / Detonação de Magias (Unity 6 URP):
    /// - Lê cores, texturas e arquétipos de ElementVisualDatabase (EVP_*.asset) + ElementalExplosionTextureBank (ParticlePack).
    /// - 7 identidades elementais distintas (Aqua, Ignis, Terra, Ventus, Lux, Umbra, Gravis) + adaptação automática para 21 Fusões e 6 Cataclismos.
    /// - Escala dinâmica por círculo (1º Base / 2º Fusão Dupla / 3º Cataclismo & Fragor + AnimeImpactFX).
    /// - 100% MaterialPropertyBlock sobre materiais compartilhados (ZERO clonagem de material), Bloom calibrado, luz dinâmica e auto-limpeza garantida.
    /// </summary>
    public sealed class ElementalEndExplosionVfx : MonoBehaviour
    {
        private static ElementalEndExplosionVfx _runner;
        private static MaterialPropertyBlock _sharedMpb;
        private static Material _sharedRockChunkMat;
        private static Material _sharedIceSpikeMat;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private static MaterialPropertyBlock SharedMpb => _sharedMpb ?? (_sharedMpb = new MaterialPropertyBlock());

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _runner = null;
            _sharedMpb = null;
            _sharedRockChunkMat = null;
            _sharedIceSpikeMat = null;
        }

        private static ElementalEndExplosionVfx EnsureRunner()
        {
            if (_runner != null) return _runner;
            GameObject go = new GameObject("ElementalEndExplosionVfx_Runner");
            if (Application.isPlaying) DontDestroyOnLoad(go);
            _runner = go.AddComponent<ElementalEndExplosionVfx>();
            return _runner;
        }

        public static SpellExplosionTier ResolveTier(ResolvedElementProfile profile, bool isFragorOrMuta)
        {
            if ((profile != null && profile.IsCataclysm) || isFragorOrMuta)
                return SpellExplosionTier.MonumentalThirdOrFragor;
            if (profile != null && profile.IsFusion)
                return SpellExplosionTier.DualFusionSecond;
            return SpellExplosionTier.BaseFirstCircle;
        }

        /// <summary>
        /// Spawna a explosão elemental de encerramento/detonação localmente (100% client-side VFX, auto-limpeza garantida).
        /// </summary>
        public static GameObject Spawn(
            ResolvedElementProfile profile,
            Vector3 position,
            float baseScale = 1.0f,
            SpellExplosionTier? tierOverride = null,
            bool isFragorOrMuta = false,
            bool triggerImpactFrameAndShake = false)
        {
            if (!Application.isPlaying) return null;

            ElementalEndExplosionVfx runner = EnsureRunner();
            if (runner == null) return null;

            ResolvedElementProfile prof = profile ?? ElementalFusionResolver.GetBaseProfile(MagicElement.Ignis);
            SpellExplosionTier tier = tierOverride ?? ResolveTier(prof, isFragorOrMuta);

            ElementVisualDatabase db = ElementVisualDatabase.Load();
            ElementVisualProfile evp = db != null ? db.GetProfile(prof) : null;
            ElementalExplosionTextureBank bank = ElementalExplosionTextureBank.Load();

            // Escala dinâmica por tier (1º Círculo / 2º Fusão Dupla / 3º Cataclismo & Fragor)
            float tierScale = tier == SpellExplosionTier.MonumentalThirdOrFragor
                ? (prof.IsCataclysm ? 1.95f : 1.48f)
                : (tier == SpellExplosionTier.DualFusionSecond ? 1.26f : 1.0f);
            float scale = Mathf.Clamp(baseScale * tierScale, 0.55f, 3.0f);
            float countMult = tier == SpellExplosionTier.MonumentalThirdOrFragor ? 1.65f : (tier == SpellExplosionTier.DualFusionSecond ? 1.30f : 1.0f);
            bool layeredSecondary = tier != SpellExplosionTier.BaseFirstCircle;

            // Cores calibradas (Bloom vibrante e legível, nunca estourando em bloco branco sólido!)
            Color primary = LuminousAoECircleBuilder.ResolveExactElementColor(prof);
            Color hdr = ClampHdrColor(evp != null ? evp.shellHdrColor * 0.65f : primary * 2.15f, 2.35f);
            Color coreHdr = ClampHdrColor(evp != null ? evp.coreHdrColor * 0.72f : Color.Lerp(primary, Color.white, 0.45f) * 2.1f, 2.45f);
            Color surfaceCol = evp != null ? evp.surfaceBaseColor : primary;
            Color lightCol = evp != null ? evp.lightColor : primary;

            GameObject root = new GameObject($"ElementalEndExplosion_{prof.DialectWord}");
            root.transform.position = position;

            // Luz dinâmica rápida colorida pelo elemento (exceto elementos puramente foscos)
            if (evp == null || !evp.suppressPointLight)
            {
                float lightInt = tier == SpellExplosionTier.MonumentalThirdOrFragor ? 16.5f : (tier == SpellExplosionTier.DualFusionSecond ? 11.5f : 7.8f);
                float lightRange = (12.0f + (int)tier * 5.5f) * Mathf.Clamp(baseScale, 0.7f, 1.8f);
                float lightDur = tier == SpellExplosionTier.MonumentalThirdOrFragor ? 0.36f : 0.24f;
                SpawnDynamicPointLight(root.transform, position + Vector3.up * 0.6f, lightCol, lightInt, lightRange, lightDur, runner);
            }

            // Despacho por assinatura de Fusão especial ou pelos 7 Elementos Base
            if (prof.IsFusion && TrySpawnSignatureFusionExplosion(root.transform, runner, prof, evp, bank, position, scale, countMult, primary, hdr, coreHdr, surfaceCol))
            {
                // Assinatura dedicada de Fusão (Glacies, Fulgur, Vulcan, Nihil, Lutum, Venenum, Nebula, Crysta, etc.)
            }
            else
            {
                switch (prof.BaseElement)
                {
                    case MagicElement.Aqua:
                        SpawnAquaExplosion(root.transform, runner, evp, bank, position, scale, countMult, layeredSecondary, primary, hdr);
                        break;
                    case MagicElement.Ignis:
                        SpawnIgnisExplosion(root.transform, runner, evp, bank, position, scale, countMult, layeredSecondary, primary, hdr, coreHdr);
                        break;
                    case MagicElement.Terra:
                        SpawnTerraExplosion(root.transform, runner, evp, bank, position, scale, countMult, layeredSecondary, surfaceCol, primary);
                        break;
                    case MagicElement.Ventus:
                        SpawnVentusExplosion(root.transform, runner, evp, bank, position, scale, countMult, layeredSecondary, primary, hdr);
                        break;
                    case MagicElement.Lux:
                        SpawnLuxExplosion(root.transform, runner, evp, bank, position, scale, countMult, layeredSecondary, primary, hdr, coreHdr);
                        break;
                    case MagicElement.Umbra:
                        SpawnUmbraExplosion(root.transform, runner, evp, bank, position, scale, countMult, layeredSecondary, primary, hdr);
                        break;
                    case MagicElement.Gravis:
                        SpawnGravisExplosion(root.transform, runner, evp, bank, position, scale, countMult, layeredSecondary, primary, hdr, coreHdr);
                        break;
                    default:
                        SpawnIgnisExplosion(root.transform, runner, evp, bank, position, scale, countMult, layeredSecondary, primary, hdr, coreHdr);
                        break;
                }
            }

            // Camada secundária extra com a textura do próprio EVP_*.asset para Fusões Duplas & 3º Círculo
            if (layeredSecondary && evp != null && evp.particleTexture != null)
            {
                Color layerCol = evp.particleAdditiveBlend ? hdr : surfaceCol;
                SpawnBurstPS(
                    root.transform, "FusionEvpSecondaryLayer", position + Vector3.up * 0.35f,
                    evp.particleTexture, evp.particleSheetTilesX, evp.particleSheetTilesY,
                    additive: evp.particleAdditiveBlend, color: layerCol,
                    count: Mathf.RoundToInt(22 * countMult),
                    speedMin: 4.5f * scale, speedMax: 10.5f * scale,
                    sizeMin: 0.48f * scale, sizeMax: 1.05f * scale,
                    lifeMin: 0.45f, lifeMax: 0.85f,
                    gravity: evp.particleAdditiveBlend ? -0.15f : 0.75f,
                    radius: 0.55f * scale, stretch: false, orbitalY: prof.PullsObjects ? 5.5f : 0f);
            }

            // Feedback de câmera + Impact Frame P&B para 3º Círculo / Cataclismos / Fragor / Muta
            ApplyCameraAndImpactFeedback(position, prof, tier, scale, triggerImpactFrameAndShake);

            // Auto-limpeza garantida (zero GameObjects órfãos na Hierarchy)
            Destroy(root, 2.65f);
            return root;
        }

        // ==================== 1. AQUA (WATER) ====================
        private static void SpawnAquaExplosion(
            Transform root, ElementalEndExplosionVfx runner, ElementVisualProfile evp, ElementalExplosionTextureBank bank,
            Vector3 pos, float scale, float countMult, bool layered, Color primary, Color hdr)
        {
            // Anel líquido expansivo de alta pressão
            SpawnShockRing(root, runner, pos + Vector3.up * 0.16f, Quaternion.Euler(90f, 0f, 0f),
                0.35f * scale, 4.8f * scale, 0.34f, hdr, 0.20f * scale);
            if (layered)
            {
                SpawnShockRing(root, runner, pos + Vector3.up * 0.42f, Quaternion.Euler(90f, 0f, 0f),
                    0.25f * scale, 3.6f * scale, 0.42f, Color.Lerp(primary, Color.white, 0.4f) * 1.6f, 0.12f * scale);
            }

            // Jato radial de respingos (SplashDropAlbedo 7x7 Alpha)
            Texture2D dropTex = bank != null && bank.waterDropSheet != null ? bank.waterDropSheet : (evp != null ? evp.particleTexture : null);
            int dX = bank != null && bank.waterDropSheet != null ? bank.waterDropTilesX : (evp != null ? evp.particleSheetTilesX : 1);
            int dY = bank != null && bank.waterDropSheet != null ? bank.waterDropTilesY : (evp != null ? evp.particleSheetTilesY : 1);
            SpawnBurstPS(root, "Aqua_RadialSplash", pos + Vector3.up * 0.25f, dropTex, dX, dY,
                additive: false, color: Color.Lerp(primary, Color.white, 0.25f),
                count: Mathf.RoundToInt(34 * countMult),
                speedMin: 5.5f * scale, speedMax: 12.0f * scale,
                sizeMin: 0.45f * scale, sizeMax: 0.95f * scale,
                lifeMin: 0.40f, lifeMax: 0.78f,
                gravity: 1.55f, radius: 0.42f * scale, stretch: false);

            // Gotículas voadoras alongadas cristalinas (SparkParticle 1x1 com alpha tintado em azul-ciano)
            Texture2D dropletTex = bank != null ? bank.sparkSingle : null;
            SpawnBurstPS(root, "Aqua_FlyingDroplets", pos + Vector3.up * 0.3f, dropletTex, 1, 1,
                additive: true, color: Color.Lerp(primary, Color.white, 0.35f) * 1.45f,
                count: Mathf.RoundToInt(26 * countMult),
                speedMin: 7.0f * scale, speedMax: 14.5f * scale,
                sizeMin: 0.18f * scale, sizeMax: 0.38f * scale,
                lifeMin: 0.35f, lifeMax: 0.68f,
                gravity: 1.85f, radius: 0.30f * scale, stretch: true);

            // Névoa aquática leve (WaterMistSoftParticle 1x1)
            Texture2D mistTex = bank != null ? bank.waterMistSingle : null;
            SpawnBurstPS(root, "Aqua_MistSpray", pos + Vector3.up * 0.45f, mistTex, 1, 1,
                additive: false, color: new Color(0.82f, 0.96f, 1.0f, 0.46f),
                count: Mathf.RoundToInt(14 * countMult),
                speedMin: 1.8f * scale, speedMax: 4.5f * scale,
                sizeMin: 0.95f * scale, sizeMax: 1.95f * scale,
                lifeMin: 0.55f, lifeMax: 1.05f,
                gravity: -0.18f, radius: 0.65f * scale, stretch: false);
        }

        // ==================== 2. IGNIS (FIRE) ====================
        private static void SpawnIgnisExplosion(
            Transform root, ElementalEndExplosionVfx runner, ElementVisualProfile evp, ElementalExplosionTextureBank bank,
            Vector3 pos, float scale, float countMult, bool layered, Color primary, Color hdr, Color coreHdr)
        {
            // Onda de choque flamejante + flash rápido calibrado (sem bloco branco estourado!)
            SpawnShockRing(root, runner, pos + Vector3.up * 0.20f, Quaternion.Euler(90f, 0f, 0f),
                0.45f * scale, 5.6f * scale, 0.32f, hdr, 0.24f * scale);
            SpawnCorePulseSphere(root, runner, pos + Vector3.up * 0.35f, 0.45f * scale, 2.35f * scale, 0.18f,
                ClampHdrColor(coreHdr, 2.25f), additive: true);

            // Explosão de chamas com flipbook (Flame02 6x6 + FireExplosion 6x6)
            Texture2D flameTex = bank != null && bank.flameFlipbook != null ? bank.flameFlipbook : (evp != null ? evp.particleTexture : null);
            int fX = bank != null && bank.flameFlipbook != null ? bank.flameTilesX : (evp != null ? evp.particleSheetTilesX : 1);
            int fY = bank != null && bank.flameFlipbook != null ? bank.flameTilesY : (evp != null ? evp.particleSheetTilesY : 1);
            SpawnBurstPS(root, "Ignis_FlameFlipbook", pos + Vector3.up * 0.35f, flameTex, fX, fY,
                additive: true, color: hdr,
                count: Mathf.RoundToInt(32 * countMult),
                speedMin: 3.5f * scale, speedMax: 9.8f * scale,
                sizeMin: 0.85f * scale, sizeMax: 1.75f * scale,
                lifeMin: 0.45f, lifeMax: 0.85f,
                gravity: -0.48f, radius: 0.55f * scale, stretch: false);

            if (layered && bank != null && bank.fireExplosionSheet != null)
            {
                SpawnBurstPS(root, "Ignis_FireballCoreSheet", pos + Vector3.up * 0.45f, bank.fireExplosionSheet, bank.fireExpTilesX, bank.fireExpTilesY,
                    additive: true, color: coreHdr,
                    count: Mathf.RoundToInt(14 * countMult),
                    speedMin: 2.2f * scale, speedMax: 6.2f * scale,
                    sizeMin: 1.15f * scale, sizeMax: 2.15f * scale,
                    lifeMin: 0.42f, lifeMax: 0.72f,
                    gravity: -0.25f, radius: 0.45f * scale, stretch: false);
            }

            // Brasas brilhantes subindo (SparkParticle 1x1)
            Texture2D sparkTex = bank != null ? bank.sparkSingle : null;
            SpawnBurstPS(root, "Ignis_RisingEmbers", pos + Vector3.up * 0.30f, sparkTex, 1, 1,
                additive: true, color: ClampHdrColor(new Color(1.0f, 0.72f, 0.22f) * 2.1f, 2.3f),
                count: Mathf.RoundToInt(28 * countMult),
                speedMin: 5.5f * scale, speedMax: 13.5f * scale,
                sizeMin: 0.14f * scale, sizeMax: 0.32f * scale,
                lifeMin: 0.55f, lifeMax: 1.15f,
                gravity: -0.55f, radius: 0.50f * scale, stretch: true);

            // Pluma densa de fumaça escura subindo (SmokeLoop01 6x6 Alpha)
            Texture2D smokeTex = bank != null ? bank.smokeLoopSheet : null;
            int sX = bank != null && smokeTex != null ? bank.smokeTilesX : 1;
            int sY = bank != null && smokeTex != null ? bank.smokeTilesY : 1;
            SpawnBurstPS(root, "Ignis_SmokePlume", pos + Vector3.up * (0.75f * scale), smokeTex, sX, sY,
                additive: false, color: new Color(0.16f, 0.14f, 0.16f, 0.74f),
                count: Mathf.RoundToInt(16 * countMult),
                speedMin: 2.0f * scale, speedMax: 5.2f * scale,
                sizeMin: 1.25f * scale, sizeMax: 2.45f * scale,
                lifeMin: 0.85f, lifeMax: 1.55f,
                gravity: -0.36f, radius: 0.75f * scale, stretch: false);
        }

        // ==================== 3. TERRA (EARTH) ====================
        private static void SpawnTerraExplosion(
            Transform root, ElementalEndExplosionVfx runner, ElementVisualProfile evp, ElementalExplosionTextureBank bank,
            Vector3 pos, float scale, float countMult, bool layered, Color surfaceCol, Color primary)
        {
            Color rockCol = Color.Lerp(surfaceCol, new Color(0.46f, 0.35f, 0.24f, 1f), 0.35f);

            // Coroa física de estilhaços de rocha rompendo do chão/centro (Material compartilhado + MPB!)
            SpawnRuptureCrown(root, runner, pos, rockCol, primary, scale, count: layered ? 7 : 5, isCrystal: false);

            // Anel sísmico terroso
            SpawnShockRing(root, runner, pos + Vector3.up * 0.16f, Quaternion.Euler(90f, 0f, 0f),
                0.45f * scale, 4.9f * scale, 0.32f, new Color(0.86f, 0.64f, 0.32f, 0.9f) * 1.4f, 0.26f * scale);

            // Estilhaços de pedra voando com gravidade forte (TinyStones 2x2 + Debris 2x2)
            Texture2D stoneTex = bank != null ? bank.tinyStonesSheet : (evp != null ? evp.particleTexture : null);
            int stX = bank != null && bank.tinyStonesSheet != null ? bank.stonesTilesX : 1;
            int stY = bank != null && bank.tinyStonesSheet != null ? bank.stonesTilesY : 1;
            SpawnBurstPS(root, "Terra_RockShards", pos + Vector3.up * 0.35f, stoneTex, stX, stY,
                additive: false, color: rockCol,
                count: Mathf.RoundToInt(32 * countMult),
                speedMin: 6.5f * scale, speedMax: 13.5f * scale,
                sizeMin: 0.32f * scale, sizeMax: 0.72f * scale,
                lifeMin: 0.50f, lifeMax: 0.95f,
                gravity: 2.15f, radius: 0.45f * scale, stretch: false);

            if (bank != null && bank.debrisSheet != null)
            {
                SpawnBurstPS(root, "Terra_HeavyDebris", pos + Vector3.up * 0.4f, bank.debrisSheet, bank.debrisTilesX, bank.debrisTilesY,
                    additive: false, color: rockCol * 0.85f,
                    count: Mathf.RoundToInt(16 * countMult),
                    speedMin: 4.5f * scale, speedMax: 10.5f * scale,
                    sizeMin: 0.42f * scale, sizeMax: 0.88f * scale,
                    lifeMin: 0.55f, lifeMax: 1.05f,
                    gravity: 2.35f, radius: 0.55f * scale, stretch: false);
            }

            // Nuvem radial de poeira baixa (DustPuffSmall 2x2 Alpha)
            Texture2D dustTex = bank != null ? bank.dustPuffSheet : null;
            int duX = bank != null && dustTex != null ? bank.dustTilesX : 1;
            int duY = bank != null && dustTex != null ? bank.dustTilesY : 1;
            SpawnBurstPS(root, "Terra_RadialDust", pos + Vector3.up * 0.25f, dustTex, duX, duY,
                additive: false, color: new Color(0.66f, 0.56f, 0.42f, 0.62f),
                count: Mathf.RoundToInt(22 * countMult),
                speedMin: 3.5f * scale, speedMax: 7.5f * scale,
                sizeMin: 1.05f * scale, sizeMax: 2.10f * scale,
                lifeMin: 0.65f, lifeMax: 1.25f,
                gravity: 0.12f, radius: 0.75f * scale, stretch: false);
        }

        // ==================== 4. VENTUS (WIND) ====================
        private static void SpawnVentusExplosion(
            Transform root, ElementalEndExplosionVfx runner, ElementVisualProfile evp, ElementalExplosionTextureBank bank,
            Vector3 pos, float scale, float countMult, bool layered, Color primary, Color hdr)
        {
            // 3–4 anéis espirais de ciclone rápidos em ângulos inclinados (ZERO fumaça pesada!)
            int rings = layered ? 4 : 3;
            for (int r = 0; r < rings; r++)
            {
                float h = (0.18f + r * 0.62f) * scale;
                Quaternion tilt = Quaternion.Euler(90f + Random.Range(-14f, 14f), r * 48f, Random.Range(-10f, 10f));
                SpawnShockRing(root, runner, pos + Vector3.up * h, tilt,
                    (0.35f + r * 0.18f) * scale, (3.8f + r * 1.35f) * scale, 0.26f + r * 0.05f,
                    Color.Lerp(hdr, Color.white * 1.7f, r * 0.12f), 0.14f * scale);
            }

            // Cortes / rastros afiados de vento em espiral (SparkParticle 1x1 alongado + orbitalY alto)
            Texture2D streakTex = bank != null ? bank.sparkSingle : null;
            SpawnBurstPS(root, "Ventus_WindSlashStreaks", pos + Vector3.up * 0.45f, streakTex, 1, 1,
                additive: true, color: Color.Lerp(primary, Color.white, 0.45f) * 1.65f,
                count: Mathf.RoundToInt(30 * countMult),
                speedMin: 7.5f * scale, speedMax: 15.5f * scale,
                sizeMin: 0.18f * scale, sizeMax: 0.42f * scale,
                lifeMin: 0.28f, lifeMax: 0.56f,
                gravity: -0.10f, radius: 0.55f * scale, stretch: true, orbitalY: 11.5f);

            // Redemoinhos leves de ar (DustPuffSmall 2x2 bem translúcido, sem fumaça pesada!)
            Texture2D airTex = bank != null ? bank.dustPuffSheet : null;
            int aX = bank != null && airTex != null ? bank.dustTilesX : 1;
            int aY = bank != null && airTex != null ? bank.dustTilesY : 1;
            SpawnBurstPS(root, "Ventus_SwirlingAir", pos + Vector3.up * 0.55f, airTex, aX, aY,
                additive: true, color: new Color(0.68f, 1.0f, 0.90f, 0.42f),
                count: Mathf.RoundToInt(18 * countMult),
                speedMin: 4.5f * scale, speedMax: 9.5f * scale,
                sizeMin: 0.65f * scale, sizeMax: 1.35f * scale,
                lifeMin: 0.35f, lifeMax: 0.68f,
                gravity: -0.18f, radius: 0.70f * scale, stretch: false, orbitalY: 9.2f);
        }

        // ==================== 5. LUX (LIGHT) ====================
        private static void SpawnLuxExplosion(
            Transform root, ElementalEndExplosionVfx runner, ElementVisualProfile evp, ElementalExplosionTextureBank bank,
            Vector3 pos, float scale, float countMult, bool layered, Color primary, Color hdr, Color coreHdr)
        {
            // Flash dourado-branco nítido e rápido (calibrado para nunca cegar a tela!)
            SpawnCorePulseSphere(root, runner, pos + Vector3.up * 0.4f, 0.35f * scale, 2.2f * scale, 0.16f,
                ClampHdrColor(new Color(2.3f, 2.15f, 1.55f, 1f), 2.35f), additive: true);

            // Anéis radiantes cruzados (horizontal + diagonal)
            SpawnShockRing(root, runner, pos + Vector3.up * 0.28f, Quaternion.Euler(90f, 0f, 0f),
                0.30f * scale, 5.2f * scale, 0.30f, hdr, 0.16f * scale);
            if (layered)
            {
                SpawnShockRing(root, runner, pos + Vector3.up * 0.45f, Quaternion.Euler(32f, 24f, 0f),
                    0.25f * scale, 4.0f * scale, 0.34f, coreHdr, 0.11f * scale);
            }

            // Raios de luz radiais (SparkParticle 1x1 ultra-alongado em 3D)
            Texture2D rayTex = bank != null ? bank.sparkSingle : null;
            SpawnBurstPS(root, "Lux_RadialLightRays", pos + Vector3.up * 0.4f, rayTex, 1, 1,
                additive: true, color: coreHdr,
                count: Mathf.RoundToInt(24 * countMult),
                speedMin: 9.0f * scale, speedMax: 18.0f * scale,
                sizeMin: 0.24f * scale, sizeMax: 0.52f * scale,
                lifeMin: 0.24f, lifeMax: 0.46f,
                gravity: 0f, radius: 0.22f * scale, stretch: true, lengthScale: 3.8f);

            // Estrelas cintilantes (Twinkle 1x1)
            Texture2D starTex = bank != null ? bank.twinkleSingle : null;
            SpawnBurstPS(root, "Lux_ShimmerStars", pos + Vector3.up * 0.5f, starTex, 1, 1,
                additive: true, color: ClampHdrColor(new Color(1.0f, 0.94f, 0.55f) * 2.1f, 2.3f),
                count: Mathf.RoundToInt(26 * countMult),
                speedMin: 2.5f * scale, speedMax: 7.5f * scale,
                sizeMin: 0.28f * scale, sizeMax: 0.68f * scale,
                lifeMin: 0.45f, lifeMax: 0.95f,
                gravity: -0.14f, radius: 0.65f * scale, stretch: false);
        }

        // ==================== 6. UMBRA (SHADOW) ====================
        private static void SpawnUmbraExplosion(
            Transform root, ElementalEndExplosionVfx runner, ElementVisualProfile evp, ElementalExplosionTextureBank bank,
            Vector3 pos, float scale, float countMult, bool layered, Color primary, Color hdr)
        {
            // Fase 1: Colapso rápido de vazio sombrio (esfera negra encolhendo + anel puxando para dentro)
            SpawnCorePulseSphere(root, runner, pos + Vector3.up * 0.55f, 1.85f * scale, 0.15f * scale, 0.16f,
                new Color(0.03f, 0.01f, 0.06f, 0.94f), additive: false);
            SpawnShockRing(root, runner, pos + Vector3.up * 0.55f, Quaternion.Euler(90f, 0f, 0f),
                3.6f * scale, 0.25f * scale, 0.16f, hdr, 0.18f * scale);

            // Fase 2 (após 0.14s): Explosão expansiva de fumaça negro-violeta + fios sombrios amaldiçoados!
            runner.StartCoroutine(UmbraOutwardBurstRoutine(root, runner, bank, pos, scale, countMult, layered, primary, hdr));
        }

        private static IEnumerator UmbraOutwardBurstRoutine(
            Transform root, ElementalEndExplosionVfx runner, ElementalExplosionTextureBank bank,
            Vector3 pos, float scale, float countMult, bool layered, Color primary, Color hdr)
        {
            yield return new WaitForSeconds(0.14f);
            if (root == null) yield break;

            SpawnShockRing(root, runner, pos + Vector3.up * 0.45f, Quaternion.Euler(90f, 0f, 0f),
                0.35f * scale, 5.2f * scale, 0.34f, hdr, 0.20f * scale);

            Texture2D smokeTex = bank != null ? bank.smokeLoopSheet : null;
            int sX = bank != null && smokeTex != null ? bank.smokeTilesX : 1;
            int sY = bank != null && smokeTex != null ? bank.smokeTilesY : 1;
            SpawnBurstPS(root, "Umbra_ShadowSmoke", pos + Vector3.up * 0.55f, smokeTex, sX, sY,
                additive: false, color: new Color(0.12f, 0.04f, 0.20f, 0.86f),
                count: Mathf.RoundToInt(28 * countMult),
                speedMin: 3.8f * scale, speedMax: 9.2f * scale,
                sizeMin: 1.05f * scale, sizeMax: 2.25f * scale,
                lifeMin: 0.65f, lifeMax: 1.25f,
                gravity: -0.22f, radius: 0.50f * scale, stretch: false, orbitalY: 2.8f);

            Texture2D wispTex = bank != null ? bank.wispySmokeSheet : null;
            int wX = bank != null && wispTex != null ? bank.wispyTilesX : 1;
            int wY = bank != null && wispTex != null ? bank.wispyTilesY : 1;
            SpawnBurstPS(root, "Umbra_CursedWisps", pos + Vector3.up * 0.55f, wispTex, wX, wY,
                additive: true, color: ClampHdrColor(new Color(0.68f, 0.20f, 1.0f) * 1.9f, 2.2f),
                count: Mathf.RoundToInt((layered ? 26 : 18) * countMult),
                speedMin: 4.5f * scale, speedMax: 10.5f * scale,
                sizeMin: 0.55f * scale, sizeMax: 1.25f * scale,
                lifeMin: 0.55f, lifeMax: 1.05f,
                gravity: -0.35f, radius: 0.45f * scale, stretch: false, orbitalY: -4.6f);
        }

        // ==================== 7. GRAVIS (GRAVITY) ====================
        private static void SpawnGravisExplosion(
            Transform root, ElementalEndExplosionVfx runner, ElementVisualProfile evp, ElementalExplosionTextureBank bank,
            Vector3 pos, float scale, float countMult, bool layered, Color primary, Color hdr, Color coreHdr)
        {
            // Fase 1: Sucção / Implosão rápida (0.18s) com núcleo escuro + partículas sendo puxadas para o centro!
            SpawnCorePulseSphere(root, runner, pos + Vector3.up * 0.65f, 2.1f * scale, 0.18f * scale, 0.18f,
                new Color(0.03f, 0.01f, 0.08f, 0.95f), additive: false);
            SpawnShockRing(root, runner, pos + Vector3.up * 0.65f, Quaternion.Euler(90f, 0f, 0f),
                4.4f * scale, 0.25f * scale, 0.18f, hdr, 0.20f * scale);
            SpawnShockRing(root, runner, pos + Vector3.up * 0.65f, Quaternion.Euler(45f, 30f, 0f),
                3.4f * scale, 0.20f * scale, 0.16f, coreHdr, 0.12f * scale);

            Texture2D sparkTex = bank != null ? bank.sparkSingle : null;
            SpawnBurstPS(root, "Gravis_InwardSuction", pos + Vector3.up * 0.65f, sparkTex, 1, 1,
                additive: true, color: hdr,
                count: Mathf.RoundToInt(22 * countMult),
                speedMin: -8.5f * scale, speedMax: -4.5f * scale,
                sizeMin: 0.18f * scale, sizeMax: 0.36f * scale,
                lifeMin: 0.18f, lifeMax: 0.28f,
                gravity: 0f, radius: 2.6f * scale, stretch: true, orbitalY: 6.5f);

            // Lente gravitacional breve para Fusões/Cataclismos gravitacionais
            if (layered)
            {
                EnvironmentalReactionHub.SpawnLensingDistortion(
                    null, pos + Vector3.up * 0.65f, scale: 2.4f * scale, ringHdrColor: hdr, strength: 0.08f, swirlSpeed: 6.5f, duration: 0.45f);
            }

            // Fase 2 (após 0.17s): Onda de choque violeta + detritos orbitais arremessados para fora!
            runner.StartCoroutine(GravisOutwardWaveRoutine(root, runner, bank, pos, scale, countMult, primary, hdr, coreHdr));
        }

        private static IEnumerator GravisOutwardWaveRoutine(
            Transform root, ElementalEndExplosionVfx runner, ElementalExplosionTextureBank bank,
            Vector3 pos, float scale, float countMult, Color primary, Color hdr, Color coreHdr)
        {
            yield return new WaitForSeconds(0.17f);
            if (root == null) yield break;

            SpawnShockRing(root, runner, pos + Vector3.up * 0.65f, Quaternion.Euler(90f, 0f, 0f),
                0.35f * scale, 6.0f * scale, 0.34f, hdr, 0.24f * scale);
            SpawnShockRing(root, runner, pos + Vector3.up * 0.65f, Quaternion.Euler(68f, -25f, 18f),
                0.30f * scale, 4.8f * scale, 0.30f, coreHdr, 0.14f * scale);

            Texture2D swTex = bank != null ? bank.shockwaveSingle : null;
            SpawnBurstPS(root, "Gravis_ShockwavePulse", pos + Vector3.up * 0.65f, swTex, 1, 1,
                additive: true, color: hdr,
                count: 6,
                speedMin: 1.5f * scale, speedMax: 4.5f * scale,
                sizeMin: 1.4f * scale, sizeMax: 2.6f * scale,
                lifeMin: 0.28f, lifeMax: 0.45f,
                gravity: 0f, radius: 0.25f * scale, stretch: false);

            Texture2D debrisTex = bank != null ? bank.debrisSheet : null;
            int dX = bank != null && debrisTex != null ? bank.debrisTilesX : 1;
            int dY = bank != null && debrisTex != null ? bank.debrisTilesY : 1;
            SpawnBurstPS(root, "Gravis_OrbitalDebris", pos + Vector3.up * 0.65f, debrisTex, dX, dY,
                additive: false, color: Color.Lerp(primary, new Color(0.28f, 0.20f, 0.42f, 1f), 0.55f),
                count: Mathf.RoundToInt(24 * countMult),
                speedMin: 6.0f * scale, speedMax: 13.5f * scale,
                sizeMin: 0.28f * scale, sizeMax: 0.65f * scale,
                lifeMin: 0.50f, lifeMax: 0.95f,
                gravity: 0.55f, radius: 0.55f * scale, stretch: false, orbitalY: 8.5f);
        }

        // ==================== 8. ASSINATURAS ESPECIAIS DAS 21 FUSÕES DUPLAS ====================
        private static bool TrySpawnSignatureFusionExplosion(
            Transform root, ElementalEndExplosionVfx runner, ResolvedElementProfile prof, ElementVisualProfile evp,
            ElementalExplosionTextureBank bank, Vector3 pos, float scale, float countMult,
            Color primary, Color hdr, Color coreHdr, Color surfaceCol)
        {
            switch (prof.Fusion)
            {
                case ElementalFusion.Glacies:
                case ElementalFusion.Crysta:
                {
                    SpawnRuptureCrown(root, runner, pos, primary, hdr, scale, count: 7, isCrystal: true);
                    SpawnShockRing(root, runner, pos + Vector3.up * 0.20f, Quaternion.Euler(90f, 0f, 0f),
                        0.35f * scale, 5.4f * scale, 0.32f, hdr, 0.20f * scale);
                    Texture2D iceTex = bank != null ? bank.iceShardSingle : null;
                    SpawnBurstPS(root, "Fusion_IceShatter", pos + Vector3.up * 0.45f, iceTex, 1, 1,
                        additive: true, color: Color.Lerp(primary, Color.white, 0.35f) * 1.85f,
                        count: Mathf.RoundToInt(32 * countMult),
                        speedMin: 5.5f * scale, speedMax: 12.5f * scale,
                        sizeMin: 0.35f * scale, sizeMax: 0.78f * scale,
                        lifeMin: 0.42f, lifeMax: 0.85f,
                        gravity: 0.65f, radius: 0.50f * scale, stretch: false);
                    Texture2D mistTex = bank != null ? bank.waterMistSingle : null;
                    SpawnBurstPS(root, "Fusion_FrostMist", pos + Vector3.up * 0.5f, mistTex, 1, 1,
                        additive: false, color: new Color(0.75f, 0.94f, 1.0f, 0.50f),
                        count: Mathf.RoundToInt(14 * countMult),
                        speedMin: 2.0f * scale, speedMax: 5.0f * scale,
                        sizeMin: 1.0f * scale, sizeMax: 2.0f * scale,
                        lifeMin: 0.6f, lifeMax: 1.1f, gravity: -0.1f, radius: 0.7f * scale, stretch: false);
                    return true;
                }

                case ElementalFusion.Fulgur:
                {
                    SpawnCorePulseSphere(root, runner, pos + Vector3.up * 0.45f, 0.35f * scale, 2.0f * scale, 0.14f, coreHdr, additive: true);
                    SpawnShockRing(root, runner, pos + Vector3.up * 0.30f, Quaternion.Euler(90f, 0f, 0f),
                        0.35f * scale, 5.8f * scale, 0.26f, hdr, 0.18f * scale);
                    SpawnShockRing(root, runner, pos + Vector3.up * 0.50f, Quaternion.Euler(35f, 40f, 15f),
                        0.25f * scale, 4.6f * scale, 0.24f, coreHdr, 0.12f * scale);
                    Texture2D boltTex = bank != null ? bank.lightningSheet : null;
                    int lX = bank != null && boltTex != null ? bank.lightningTilesX : 1;
                    int lY = bank != null && boltTex != null ? bank.lightningTilesY : 1;
                    SpawnBurstPS(root, "Fusion_FulgurArcs", pos + Vector3.up * 0.45f, boltTex, lX, lY,
                        additive: true, color: coreHdr,
                        count: Mathf.RoundToInt(26 * countMult),
                        speedMin: 7.0f * scale, speedMax: 16.0f * scale,
                        sizeMin: 0.55f * scale, sizeMax: 1.25f * scale,
                        lifeMin: 0.20f, lifeMax: 0.42f,
                        gravity: 0f, radius: 0.45f * scale, stretch: true, lengthScale: 2.8f);
                    return true;
                }

                case ElementalFusion.Vulcan:
                {
                    SpawnIgnisExplosion(root, runner, evp, bank, pos, scale, countMult, layered: true, primary, hdr, coreHdr);
                    Texture2D lavaTex = bank != null ? bank.goopSpraySheet : null;
                    int gX = bank != null && lavaTex != null ? bank.goopTilesX : 1;
                    int gY = bank != null && lavaTex != null ? bank.goopTilesY : 1;
                    SpawnBurstPS(root, "Fusion_VulcanMagmaSplatter", pos + Vector3.up * 0.35f, lavaTex, gX, gY,
                        additive: false, color: new Color(1.0f, 0.36f, 0.06f, 0.95f),
                        count: Mathf.RoundToInt(22 * countMult),
                        speedMin: 5.0f * scale, speedMax: 11.5f * scale,
                        sizeMin: 0.45f * scale, sizeMax: 0.98f * scale,
                        lifeMin: 0.50f, lifeMax: 0.95f,
                        gravity: 1.95f, radius: 0.45f * scale, stretch: false);
                    return true;
                }

                case ElementalFusion.Lutum:
                case ElementalFusion.Venenum:
                {
                    bool isAcid = prof.Fusion == ElementalFusion.Venenum;
                    Color tint = isAcid ? new Color(0.28f, 0.95f, 0.18f, 0.92f) : surfaceCol;
                    SpawnShockRing(root, runner, pos + Vector3.up * 0.16f, Quaternion.Euler(90f, 0f, 0f),
                        0.35f * scale, 4.8f * scale, 0.34f, isAcid ? hdr : tint, 0.22f * scale);
                    Texture2D goopTex = bank != null ? bank.goopSpraySheet : null;
                    int gX = bank != null && goopTex != null ? bank.goopTilesX : 1;
                    int gY = bank != null && goopTex != null ? bank.goopTilesY : 1;
                    SpawnBurstPS(root, "Fusion_ViscousSplatter", pos + Vector3.up * 0.30f, goopTex, gX, gY,
                        additive: false, color: tint,
                        count: Mathf.RoundToInt(30 * countMult),
                        speedMin: 4.5f * scale, speedMax: 10.5f * scale,
                        sizeMin: 0.48f * scale, sizeMax: 1.05f * scale,
                        lifeMin: 0.48f, lifeMax: 0.92f,
                        gravity: 1.75f, radius: 0.45f * scale, stretch: false);
                    if (isAcid && bank != null && bank.steamSheet != null)
                    {
                        SpawnBurstPS(root, "Fusion_AcidFumes", pos + Vector3.up * 0.6f, bank.steamSheet, bank.steamTilesX, bank.steamTilesY,
                            additive: false, color: new Color(0.32f, 0.85f, 0.22f, 0.52f),
                            count: Mathf.RoundToInt(14 * countMult),
                            speedMin: 1.5f * scale, speedMax: 4.2f * scale,
                            sizeMin: 1.1f * scale, sizeMax: 2.1f * scale,
                            lifeMin: 0.75f, lifeMax: 1.35f, gravity: -0.25f, radius: 0.7f * scale, stretch: false);
                    }
                    return true;
                }

                case ElementalFusion.Nebula:
                {
                    SpawnShockRing(root, runner, pos + Vector3.up * 0.24f, Quaternion.Euler(90f, 0f, 0f),
                        0.4f * scale, 5.2f * scale, 0.38f, new Color(0.86f, 0.94f, 1.0f, 0.75f), 0.22f * scale);
                    Texture2D steamTex = bank != null ? bank.steamSheet : null;
                    int stX = bank != null && steamTex != null ? bank.steamTilesX : 1;
                    int stY = bank != null && steamTex != null ? bank.steamTilesY : 1;
                    SpawnBurstPS(root, "Fusion_NebulaSteam", pos + Vector3.up * 0.5f, steamTex, stX, stY,
                        additive: false, color: new Color(0.90f, 0.95f, 1.0f, 0.68f),
                        count: Mathf.RoundToInt(28 * countMult),
                        speedMin: 2.5f * scale, speedMax: 7.0f * scale,
                        sizeMin: 1.2f * scale, sizeMax: 2.5f * scale,
                        lifeMin: 0.85f, lifeMax: 1.60f,
                        gravity: -0.28f, radius: 0.75f * scale, stretch: false);
                    return true;
                }

                case ElementalFusion.Nihil:
                case ElementalFusion.Eclipsa:
                case ElementalFusion.Quasar:
                case ElementalFusion.Stella:
                {
                    SpawnGravisExplosion(root, runner, evp, bank, pos, scale * 1.08f, countMult, layered: true, primary, hdr, coreHdr);
                    if (bank != null && bank.energySheet != null)
                    {
                        SpawnBurstPS(root, "Fusion_CosmicEnergy", pos + Vector3.up * 0.65f, bank.energySheet, bank.energyTilesX, bank.energyTilesY,
                            additive: true, color: coreHdr,
                            count: Mathf.RoundToInt(18 * countMult),
                            speedMin: 3.5f * scale, speedMax: 9.5f * scale,
                            sizeMin: 0.75f * scale, sizeMax: 1.65f * scale,
                            lifeMin: 0.40f, lifeMax: 0.80f,
                            gravity: 0f, radius: 0.55f * scale, stretch: false, orbitalY: 7.0f);
                    }
                    return true;
                }

                default:
                    return false; // Demais fusões usam o elemento base + camada secundária do seu EVP_*.asset!
            }
        }

        // ==================== PRIMITIVAS & PARTÍCULAS (100% MATERIALPROPERTYBLOCK) ====================

        private static void SpawnBurstPS(
            Transform parent, string name, Vector3 worldPos,
            Texture2D tex, int tilesX, int tilesY, bool additive, Color color,
            int count, float speedMin, float speedMax, float sizeMin, float sizeMax,
            float lifeMin, float lifeMax, float gravity, float radius,
            bool stretch, float orbitalY = 0f, float lengthScale = 2.2f)
        {
            // Inativo antes do AddComponent para nunca gerar Assert de duração!
            GameObject go = new GameObject(name);
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            go.transform.position = worldPos;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.25f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startRotation = stretch ? new ParticleSystem.MinMaxCurve(0f) : new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = Color.white;
            main.gravityModifier = gravity;
            main.maxParticles = Mathf.Clamp(count + 8, 8, 128);

            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Clamp(count, 1, 96)) });

            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = Mathf.Max(0.08f, radius);

            if (!Mathf.Approximately(orbitalY, 0f))
            {
                var vel = ps.velocityOverLifetime;
                vel.enabled = true;
                vel.orbitalY = orbitalY;
            }

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.72f),
                new Keyframe(0.22f, 1.0f),
                new Keyframe(1f, 0.0f)));

            var colMod = ps.colorOverLifetime;
            colMod.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0.85f, 0.65f), new GradientAlphaKey(0f, 1f) });
            colMod.color = new ParticleSystem.MinMaxGradient(g);

            AnimeImpactFX.ConfigureParticleSheet(ps, tilesX, tilesY);

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = stretch ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            if (stretch)
            {
                psr.lengthScale = lengthScale;
                psr.velocityScale = 0.12f;
            }
            psr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: additive);
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            AnimeImpactFX.ApplyParticleVisualBlock(psr, color, tex);

            go.SetActive(true);
            ps.Play(true);
        }

        private static void SpawnShockRing(
            Transform parent, ElementalEndExplosionVfx runner, Vector3 pos, Quaternion rot,
            float startR, float endR, float dur, Color col, float width)
        {
            GameObject go = new GameObject("EndExplosionShockRing");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = rot;

            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            const int segs = 32;
            lr.positionCount = segs;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.startColor = col;
            lr.endColor = col;

            for (int i = 0; i < segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                lr.SetPosition(i, new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f));
            }

            runner.StartCoroutine(AnimateRingRoutine(go, lr, startR, endR, width, dur, col));
        }

        private static IEnumerator AnimateRingRoutine(GameObject go, LineRenderer lr, float startR, float endR, float startW, float dur, Color col)
        {
            float t = 0f;
            while (t < dur && go != null && lr != null)
            {
                t += Time.deltaTime;
                float p = Mathf.Clamp01(t / dur);
                float eased = 1f - (1f - p) * (1f - p);
                go.transform.localScale = Vector3.one * Mathf.Lerp(startR, endR, eased);
                float fade = 1f - p;
                lr.startWidth = startW * fade;
                lr.endWidth = startW * fade;
                Color cur = new Color(col.r * fade, col.g * fade, col.b * fade, col.a * fade);
                lr.startColor = cur;
                lr.endColor = cur;
                yield return null;
            }
            if (go != null) Destroy(go);
        }

        private static void SpawnCorePulseSphere(
            Transform parent, ElementalEndExplosionVfx runner, Vector3 pos,
            float startScale, float endScale, float dur, Color col, bool additive)
        {
            // Substitui a antiga esfera sólida por anel de choque nítido + flash radial (ZERO bolinhas sólidas!)
            float r0 = Mathf.Max(0.25f, startScale * 0.45f);
            float r1 = Mathf.Max(r0 + 0.8f, endScale * 1.15f);
            SpawnShockRing(parent, runner, pos + Vector3.up * 0.16f, Quaternion.Euler(90f, 0f, 0f), r0, r1, Mathf.Max(0.18f, dur), col, Mathf.Clamp(endScale * 0.08f, 0.14f, 0.42f));
        }

        private static void SpawnRuptureCrown(
            Transform parent, ElementalEndExplosionVfx runner, Vector3 center,
            Color baseCol, Color rimCol, float scale, int count, bool isCrystal)
        {
            Material mat = GetSharedCrownMaterial(isCrystal);
            GameObject crown = new GameObject(isCrystal ? "IceShatterCrown" : "TerraRuptureCrown");
            crown.transform.SetParent(parent, false);
            crown.transform.position = center;

            for (int i = 0; i < count; i++)
            {
                float ang = (i / (float)count) * Mathf.PI * 2f + Random.Range(-0.22f, 0.22f);
                float r = (0.65f + Random.Range(0f, 0.55f)) * scale;
                GameObject spike = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(spike.GetComponent<Collider>());
                spike.transform.SetParent(crown.transform, false);
                spike.transform.localPosition = new Vector3(Mathf.Cos(ang) * r, 0.35f * scale, Mathf.Sin(ang) * r);
                spike.transform.localRotation = Quaternion.LookRotation(new Vector3(Mathf.Cos(ang), 0.35f, Mathf.Sin(ang))) * Quaternion.Euler(48f, 0f, 0f);
                spike.transform.localScale = isCrystal
                    ? new Vector3(0.24f, 1.55f, 0.24f) * scale
                    : new Vector3(0.52f, 1.15f, 0.52f) * scale;

                MeshRenderer mr = spike.GetComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                SharedMpb.Clear();
                SharedMpb.SetColor(BaseColorId, baseCol);
                SharedMpb.SetColor(RimColorId, ClampHdrColor(rimCol * 1.8f, 2.2f));
                mr.SetPropertyBlock(SharedMpb);
            }

            runner.StartCoroutine(AnimateCrownRoutine(crown, 0.68f));
        }

        private static IEnumerator AnimateCrownRoutine(GameObject crown, float dur)
        {
            float t = 0f;
            while (t < dur && crown != null)
            {
                t += Time.deltaTime;
                float p = Mathf.Clamp01(t / dur);
                float s = p < 0.22f ? Mathf.Lerp(0.15f, 1.08f, p / 0.22f) : Mathf.Lerp(1.08f, 0f, (p - 0.22f) / 0.78f);
                crown.transform.localScale = Vector3.one * s;
                yield return null;
            }
            if (crown != null) Destroy(crown);
        }

        private static Material GetSharedCrownMaterial(bool isCrystal)
        {
            if (isCrystal)
            {
                if (_sharedIceSpikeMat == null)
                {
                    Shader sh = Shader.Find("Custom/MagicWorld/StylizedCrystalSpell") ?? Shader.Find("Universal Render Pipeline/Lit");
                    _sharedIceSpikeMat = new Material(sh) { name = "MAT_EndExplosion_IceSpike", enableInstancing = true };
                }
                return _sharedIceSpikeMat;
            }

            if (_sharedRockChunkMat == null)
            {
                Shader sh = Shader.Find("Custom/MagicWorld/StylizedSolidSpell") ?? Shader.Find("Universal Render Pipeline/Lit");
                _sharedRockChunkMat = new Material(sh) { name = "MAT_EndExplosion_RockChunk", enableInstancing = true };
            }
            return _sharedRockChunkMat;
        }

        private static void SpawnDynamicPointLight(
            Transform parent, Vector3 pos, Color col, float intensity, float range, float duration, ElementalEndExplosionVfx runner)
        {
            GameObject lGo = new GameObject("EndExplosionLight");
            lGo.transform.SetParent(parent, false);
            lGo.transform.position = pos;
            Light l = lGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = col;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
            runner.StartCoroutine(FadeLightRoutine(lGo, l, intensity, duration));
        }

        private static IEnumerator FadeLightRoutine(GameObject go, Light l, float startInt, float dur)
        {
            float t = 0f;
            while (t < dur && l != null)
            {
                t += Time.deltaTime;
                float p = Mathf.Clamp01(t / dur);
                l.intensity = Mathf.Lerp(startInt, 0f, p * p);
                yield return null;
            }
            if (go != null) Destroy(go);
        }

        private static void ApplyCameraAndImpactFeedback(Vector3 pos, ResolvedElementProfile prof, SpellExplosionTier tier, float scale, bool allowImpactFrame)
        {
            Camera mainCam = Camera.main;
            if (mainCam == null) return;

            float dist = Vector3.Distance(mainCam.transform.position, pos);
            float proximity = Mathf.Clamp01(1f - dist / 60f);
            if (proximity <= 0.08f) return;

            bool isCataclysm = prof != null && prof.IsCataclysm;
            float punch = proximity * (isCataclysm ? 1.15f : (tier == SpellExplosionTier.MonumentalThirdOrFragor ? 0.72f : (tier == SpellExplosionTier.DualFusionSecond ? 0.42f : 0.22f)));

            if (SpellCameraFeedback.LocalInstance != null)
                SpellCameraFeedback.LocalInstance.TriggerKick(0.38f * punch, 4.6f * punch, 0.20f * punch);

            if (tier == SpellExplosionTier.MonumentalThirdOrFragor)
            {
                AnimeImpactFX fx = AnimeImpactFX.EnsureInstance();
                if (fx != null) fx.TriggerPostProcessPunch(punch * 0.85f);

                if ((allowImpactFrame || isCataclysm) && proximity > 0.22f)
                {
                    int frames = isCataclysm ? 4 : (scale >= 1.55f ? 3 : 2);
                    AnimeImpactFX.TriggerAnimeImpactFrame(frames, punch);
                }
            }
        }

        private static Color ClampHdrColor(Color c, float maxChannel)
        {
            float m = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
            if (m <= maxChannel) return c;
            float k = maxChannel / m;
            return new Color(c.r * k, c.g * k, c.b * k, c.a);
        }
    }
}
