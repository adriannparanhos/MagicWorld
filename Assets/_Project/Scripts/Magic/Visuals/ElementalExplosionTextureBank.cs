using UnityEngine;

namespace MagicWorld.Magic.Visuals
{
    /// <summary>
    /// Banco centralizado de texturas/flipbooks URP (UnityTechnologies/ParticlePack & Textures/VFX/Particles)
    /// referenciado por ElementalEndExplosionVfx sem duplicação em Resources e sem clonagem de materiais.
    /// </summary>
    [CreateAssetMenu(fileName = "ElementalExplosionTextureBank", menuName = "MagicWorld/VFX/Elemental Explosion Texture Bank")]
    public sealed class ElementalExplosionTextureBank : ScriptableObject
    {
        private static ElementalExplosionTextureBank _cached;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCache() => _cached = null;

        public static ElementalExplosionTextureBank Load()
        {
            if (_cached == null)
                _cached = Resources.Load<ElementalExplosionTextureBank>("VFX/ElementalExplosionTextureBank");
            return _cached;
        }

        [Header("Fire & Smoke Flipbooks (ParticlePack)")]
        public Texture2D flameFlipbook;       // Flame02.tif (6x6)
        public int flameTilesX = 6;
        public int flameTilesY = 6;

        public Texture2D fireExplosionSheet;  // FireExplosion.tif (6x6)
        public int fireExpTilesX = 6;
        public int fireExpTilesY = 6;

        public Texture2D smokeLoopSheet;      // SmokeLoop01.tif (6x6)
        public int smokeTilesX = 6;
        public int smokeTilesY = 6;

        public Texture2D wispySmokeSheet;     // wispySmoke.tif (8x8)
        public int wispyTilesX = 8;
        public int wispyTilesY = 8;

        public Texture2D steamSheet;          // smokeysteam.tif (8x8)
        public int steamTilesX = 8;
        public int steamTilesY = 8;

        [Header("Water, Mud & Viscous Splash (ParticlePack)")]
        public Texture2D waterDropSheet;      // SplashDropAlbedo.tif (7x7)
        public int waterDropTilesX = 7;
        public int waterDropTilesY = 7;

        public Texture2D splatSingle;         // SplatAlbedo.tif (1x1)
        public Texture2D waterMistSingle;     // WaterMistSoftParticle.tif (1x1)

        public Texture2D goopSpraySheet;      // GoopSprayAlbedo.tif (2x2)
        public int goopTilesX = 2;
        public int goopTilesY = 2;

        [Header("Earth, Dust & Ice (ParticlePack)")]
        public Texture2D tinyStonesSheet;     // TinyStones.png (2x2)
        public int stonesTilesX = 2;
        public int stonesTilesY = 2;

        public Texture2D debrisSheet;         // Debris.png (2x2)
        public int debrisTilesX = 2;
        public int debrisTilesY = 2;

        public Texture2D dustPuffSheet;       // DustPuffSmall.png (2x2)
        public int dustTilesX = 2;
        public int dustTilesY = 2;

        public Texture2D iceShardSingle;      // IceGrey.png (1x1)

        [Header("Light, Lightning & Gravity (ParticlePack)")]
        public Texture2D sparkSingle;         // SparkParticle.tif (1x1)
        public Texture2D twinkleSingle;       // Twinkle.png (1x1)
        public Texture2D shockwaveSingle;     // shockwave.tif (1x1)

        public Texture2D lightningSheet;      // Lightning.tif (2x2)
        public int lightningTilesX = 2;
        public int lightningTilesY = 2;

        public Texture2D energySheet;         // EnergyEffect.tif (6x6)
        public int energyTilesX = 6;
        public int energyTilesY = 6;
    }
}
