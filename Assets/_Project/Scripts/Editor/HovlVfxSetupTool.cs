#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Visuals;
using UnityEditor;
using UnityEngine;

namespace MagicWorld.EditorTools
{
    public static class HovlVfxSetupTool
    {
        private const string HovlRoot = "Assets/Hovl Studio/Magic effects pack";
        private const string HovlPrefabs = HovlRoot + "/Prefabs";
        private const string HovlMaterials = HovlRoot + "/Materials";
        private const string LibraryAssetPath = "Assets/_Project/Resources/SpellVfxLibrary.asset";

        [MenuItem("MagicWorld/Setup Hovl Studio VFX Library (URP)")]
        public static void RunSetup()
        {
            int upgradedMats = UpgradeHovlMaterialsToUrp();
            SpellVfxLibrary lib = BuildAndSaveVfxLibrary();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[HovlVfxSetupTool] Concluido! Materiais URP atualizados={upgradedMats} | BaseSets={lib.baseElementSets.Count} | FusionSets={lib.fusionSets.Count} | Asset={LibraryAssetPath}");
        }

        private static int UpgradeHovlMaterialsToUrp()
        {
            string[] guids = AssetDatabase.FindAssets("t:Material", new[] { HovlMaterials });
            Shader urpParticlesUnlit = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpParticlesUnlit == null) return 0;

            int upgraded = 0;
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null) continue;

                string shName = mat.shader != null ? mat.shader.name : string.Empty;
                bool isUrp = shName.StartsWith("Universal Render Pipeline/") || shName.StartsWith("Shader Graphs/") || shName.StartsWith("Hovl/");
                bool isBroken = mat.shader == null || shName == "Hidden/InternalErrorShader" || !mat.shader.isSupported;

                if (isUrp && !isBroken) continue;

                Texture mainTex = mat.HasProperty("_MainTex") ? mat.GetTexture("_MainTex") : null;
                Color col = Color.white;
                if (mat.HasProperty("_TintColor")) col = mat.GetColor("_TintColor");
                else if (mat.HasProperty("_Color")) col = mat.GetColor("_Color");
                else if (mat.HasProperty("_BaseColor")) col = mat.GetColor("_BaseColor");

                bool isMeshOpaque = shName.Contains("Standard") && !shName.Contains("Particles");
                Shader targetShader = (isMeshOpaque && urpLit != null) ? urpLit : urpParticlesUnlit;

                mat.shader = targetShader;
                if (mainTex != null && mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", mainTex);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
                if (!isMeshOpaque)
                {
                    if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f); // Transparent
                    if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", shName.ToLowerInvariant().Contains("add") ? 2f : 0f);
                }

                EditorUtility.SetDirty(mat);
                upgraded++;
            }

            return upgraded;
        }

        private static SpellVfxLibrary BuildAndSaveVfxLibrary()
        {
            string dir = Path.GetDirectoryName(LibraryAssetPath);
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

            SpellVfxLibrary lib = AssetDatabase.LoadAssetAtPath<SpellVfxLibrary>(LibraryAssetPath);
            if (lib == null)
            {
                lib = ScriptableObject.CreateInstance<SpellVfxLibrary>();
                AssetDatabase.CreateAsset(lib, LibraryAssetPath);
            }

            // Carrega as 6 malhas customizadas do Blender em Assets/_Project/Models/VFX/
            lib.zoltraakHelixMesh = LoadFirstMeshFromFbx("Assets/_Project/Models/VFX/VFX_Zoltraak_Helix.fbx");
            lib.shockwaveRingMesh = LoadFirstMeshFromFbx("Assets/_Project/Models/VFX/VFX_Shockwave_Ring.fbx");
            lib.windCrescentMesh = LoadFirstMeshFromFbx("Assets/_Project/Models/VFX/VFX_Wind_Crescent.fbx");
            lib.impactConeMesh = LoadFirstMeshFromFbx("Assets/_Project/Models/VFX/VFX_Impact_Cone.fbx");
            lib.crystalSpikeMesh = LoadFirstMeshFromFbx("Assets/_Project/Models/VFX/VFX_Crystal_Spike.fbx");
            lib.arcaneDomeMesh = LoadFirstMeshFromFbx("Assets/_Project/Models/VFX/VFX_Arcane_Dome.fbx");

            // Carrega prefabs do pacote Hovl Studio
            GameObject pSlashBlue = LoadPrefab("Slash effects/Charge slash blue.prefab");
            GameObject pSlashRed = LoadPrefab("Slash effects/Charge slash red.prefab");
            GameObject pSlashPurple = LoadPrefab("Slash effects/Charge slash purple.prefab");
            GameObject pSlashElectro = LoadPrefab("Slash effects/Electro slash.prefab");
            GameObject pSlashSnow = LoadPrefab("Slash effects/Snow slash.prefab");
            GameObject pSlashStone = LoadPrefab("Slash effects/Stone slash.prefab");

            GameObject pAoeMeteors = LoadPrefab("AoE effects/Meteors AOE.prefab");
            GameObject pAoeGround = LoadPrefab("AoE effects/Ground AOE explosion.prefab");
            GameObject pAoeLaser = LoadPrefab("AoE effects/Laser AOE.prefab");
            GameObject pAoeSnow = LoadPrefab("AoE effects/Snow AOE.prefab");
            GameObject pAoeRedEnergy = LoadPrefab("AoE effects/Red energy explosion.prefab");
            GameObject pAoeSmoke = LoadPrefab("AoE effects/Smoke AOE explosion.prefab");
            GameObject pAoePlexus = LoadPrefab("AoE effects/Plexus AoE.prefab");
            GameObject pAoeCrystalsFront = LoadPrefab("AoE effects/Crystals front attack.prefab");
            GameObject pAoeCrystalsCross = LoadPrefab("AoE effects/Crystals crossfade.prefab");
            GameObject pAoeCrystalsCross2 = LoadPrefab("AoE effects/Crystals crossfade 2.prefab");
            GameObject pAoeSlashGreen = LoadPrefab("AoE effects/AoE slash green.prefab");

            GameObject pShieldBlue = LoadPrefab("Magic shields/Magic shield blue.prefab");
            GameObject pShieldPink = LoadPrefab("Magic shields/Magic shield pink.prefab");
            GameObject pShieldYellow = LoadPrefab("Magic shields/Magic shield yellow.prefab");

            GameObject pAuraBuff = LoadPrefab("Character auras/Buff.prefab");
            GameObject pAuraDebuff = LoadPrefab("Character auras/Debuff.prefab");
            GameObject pAuraLightning = LoadPrefab("Character auras/Lightning aura.prefab");
            GameObject pAuraStar = LoadPrefab("Character auras/Star aura.prefab");
            GameObject pAuraPlexus = LoadPrefab("Character auras/Plexus.prefab");

            GameObject pHitExplosion = LoadPrefab("Hits and explosions/Explosion.prefab");
            GameObject pHitElectro = LoadPrefab("Hits and explosions/Electro hit.prefab");
            GameObject pHitGreen = LoadPrefab("Hits and explosions/Green hit.prefab");
            GameObject pHitHoly = LoadPrefab("Hits and explosions/Holy hit.prefab");
            GameObject pHitSnow = LoadPrefab("Hits and explosions/Snow hit.prefab");
            GameObject pHitStar = LoadPrefab("Hits and explosions/Star hit.prefab");
            GameObject pHitStones = LoadPrefab("Hits and explosions/Stones hit.prefab");

            GameObject pCircleFreeze = LoadPrefab("Magic circles/Freeze circle.prefab");
            GameObject pCircleHeal = LoadPrefab("Magic circles/Healing circle.prefab");
            GameObject pCircle1 = LoadPrefab("Magic circles/Magic circle.prefab");
            GameObject pCircle2 = LoadPrefab("Magic circles/Magic circle 2.prefab");

            GameObject pSparkBlue = LoadPrefab("Sparks/Sparks blue.prefab");
            GameObject pSparkRed = LoadPrefab("Sparks/Sparks red.prefab");
            GameObject pSparkGreen = LoadPrefab("Sparks/Sparks green.prefab");
            GameObject pSparkYellow = LoadPrefab("Sparks/Sparks yellow.prefab");
            GameObject pSparkPink = LoadPrefab("Sparks/Sparks pink.prefab");
            GameObject pSparkWhite = LoadPrefab("Sparks/Sparks white.prefab");
            GameObject pDustLoop = LoadPrefab("Smoke effects/Dust loop.prefab");
            GameObject pSmokeVortex = LoadPrefab("Smoke effects/Smoke vortex.prefab");
            GameObject pCrystalBlue = LoadPrefab("Environment/Crystal effect blue.prefab");

            lib.defaultSet = MakeSet("Default", MagicElement.Ignis, ElementalFusion.None,
                pSlashRed, pAoeLaser, pAoeGround, pShieldBlue, pAoeCrystalsCross, pHitExplosion, pSmokeVortex, pCircle1);

            // Todos os 7 elementos usam VFX estilizados ricos (redemoinhos, auras, poeira) na ponta do cajado!
            lib.baseElementSets = new List<ElementVfxSet>
            {
                MakeSet("Aqua", MagicElement.Aqua, ElementalFusion.None,
                    pSlashBlue, pAoeLaser, pAoeSnow, pShieldBlue, pAoeCrystalsFront, pHitSnow, pSmokeVortex, pCircleFreeze),
                MakeSet("Ignis", MagicElement.Ignis, ElementalFusion.None,
                    pSlashRed, pAoeRedEnergy, pAoeMeteors, pAuraBuff, pAoeGround, pHitExplosion, pSmokeVortex, pCircle2),
                MakeSet("Terra", MagicElement.Terra, ElementalFusion.None,
                    pSlashStone, pAoeCrystalsFront, pAoeGround, pShieldYellow, pAoeCrystalsCross, pHitStones, pDustLoop, pCircle1),
                MakeSet("Ventus", MagicElement.Ventus, ElementalFusion.None,
                    pAoeSlashGreen, pSmokeVortex, pAoeSlashGreen, pAuraBuff, pSmokeVortex, pHitGreen, pSmokeVortex, pCircleHeal),
                MakeSet("Lux", MagicElement.Lux, ElementalFusion.None,
                    pSlashElectro, pAoeLaser, pAuraStar, pShieldYellow, pAoeCrystalsCross2, pHitHoly, pAuraStar, pCircleHeal),
                MakeSet("Umbra", MagicElement.Umbra, ElementalFusion.None,
                    pSlashPurple, pAoePlexus, pAoeSmoke, pAuraDebuff, pAoeCrystalsCross, pHitStar, pAuraDebuff, pCircle2),
                MakeSet("Gravis", MagicElement.Gravis, ElementalFusion.None,
                    pSlashPurple, pAoePlexus, pAoePlexus, pShieldPink, pAoeCrystalsCross2, pHitStar, pAuraPlexus, pCircle2)
            };

            lib.fusionSets = new List<ElementVfxSet>
            {
                MakeSet("Glacies", MagicElement.Aqua, ElementalFusion.Glacies, pSlashSnow, pAoeSnow, pAoeSnow, pShieldBlue, pAoeCrystalsFront, pHitSnow, pCrystalBlue, pCircleFreeze),
                MakeSet("Nebula", MagicElement.Aqua, ElementalFusion.Nebula, pSlashBlue, pAoeSmoke, pAoeSmoke, pShieldBlue, pAoeSmoke, pHitExplosion, pSmokeVortex, pCircle1),
                MakeSet("Lutum", MagicElement.Aqua, ElementalFusion.Lutum, pSlashStone, pAoeGround, pAoeGround, pShieldYellow, pAoeCrystalsCross, pHitStones, pDustLoop, pCircle1),
                MakeSet("Prisma", MagicElement.Aqua, ElementalFusion.Prisma, pSlashBlue, pAoeLaser, pAuraStar, pShieldBlue, pAoeCrystalsCross2, pHitHoly, pAuraStar, pCircleHeal),
                MakeSet("Venenum", MagicElement.Aqua, ElementalFusion.Venenum, pAoeSlashGreen, pAoeSmoke, pAoeSmoke, pAuraDebuff, pAoeCrystalsCross, pHitGreen, pAuraDebuff, pCircle2),
                MakeSet("Abyssus", MagicElement.Aqua, ElementalFusion.Abyssus, pSlashBlue, pAoePlexus, pAoeSnow, pShieldBlue, pAoeCrystalsFront, pHitSnow, pSmokeVortex, pCircleFreeze),
                MakeSet("Vulcan", MagicElement.Ignis, ElementalFusion.Vulcan, pSlashRed, pAoeRedEnergy, pAoeMeteors, pAuraBuff, pAoeGround, pHitExplosion, pSmokeVortex, pCircle2),
                MakeSet("Inferna", MagicElement.Ignis, ElementalFusion.Inferna, pSlashRed, pAoeRedEnergy, pAoeMeteors, pAuraBuff, pAoeRedEnergy, pHitExplosion, pSmokeVortex, pCircle2),
                MakeSet("Solis", MagicElement.Ignis, ElementalFusion.Solis, pSlashElectro, pAoeLaser, pAoeRedEnergy, pShieldYellow, pAoeLaser, pHitHoly, pAuraStar, pCircleHeal),
                MakeSet("Cineris", MagicElement.Ignis, ElementalFusion.Cineris, pSlashPurple, pAoeSmoke, pAoeRedEnergy, pAuraDebuff, pAoeSmoke, pHitExplosion, pAuraDebuff, pCircle2),
                MakeSet("Stella", MagicElement.Ignis, ElementalFusion.Stella, pSlashRed, pAoeLaser, pAoeMeteors, pAuraStar, pAoeMeteors, pHitExplosion, pAuraStar, pCircle2),
                MakeSet("Arena", MagicElement.Terra, ElementalFusion.Arena, pSlashStone, pSmokeVortex, pAoeGround, pShieldYellow, pSmokeVortex, pHitStones, pDustLoop, pCircle1),
                MakeSet("Crysta", MagicElement.Terra, ElementalFusion.Crysta, pSlashSnow, pAoeCrystalsFront, pAoeCrystalsCross2, pShieldBlue, pAoeCrystalsCross2, pHitHoly, pCrystalBlue, pCircleFreeze),
                MakeSet("Obside", MagicElement.Terra, ElementalFusion.Obside, pSlashStone, pAoeCrystalsCross, pAoeGround, pShieldPink, pAoeCrystalsCross, pHitStones, pAuraDebuff, pCircle2),
                MakeSet("Seismos", MagicElement.Terra, ElementalFusion.Seismos, pSlashStone, pAoeGround, pAoeGround, pShieldYellow, pAoeGround, pHitStones, pDustLoop, pCircle1),
                MakeSet("Fulgur", MagicElement.Ventus, ElementalFusion.Fulgur, pSlashElectro, pAoeLaser, pAuraLightning, pAuraLightning, pAuraLightning, pHitElectro, pAuraLightning, pCircle1),
                MakeSet("Vacuus", MagicElement.Ventus, ElementalFusion.Vacuus, pSlashPurple, pSmokeVortex, pAoeSmoke, pAuraDebuff, pSmokeVortex, pHitStar, pSmokeVortex, pCircle2),
                MakeSet("Vortex", MagicElement.Ventus, ElementalFusion.Vortex, pAoeSlashGreen, pSmokeVortex, pSmokeVortex, pAuraBuff, pSmokeVortex, pHitGreen, pSmokeVortex, pCircleHeal),
                MakeSet("Eclipsa", MagicElement.Lux, ElementalFusion.Eclipsa, pSlashPurple, pAoeLaser, pAuraStar, pShieldYellow, pAoePlexus, pHitHoly, pAuraDebuff, pCircle2),
                MakeSet("Quasar", MagicElement.Lux, ElementalFusion.Quasar, pSlashElectro, pAoeLaser, pAuraStar, pShieldYellow, pAoePlexus, pHitStar, pAuraStar, pCircleHeal),
                MakeSet("Nihil", MagicElement.Umbra, ElementalFusion.Nihil, pSlashPurple, pAoePlexus, pAoePlexus, pShieldPink, pAoePlexus, pHitStar, pAuraPlexus, pCircle2)
            };

            EditorUtility.SetDirty(lib);
            return lib;
        }

        private static GameObject LoadPrefab(string relPath)
        {
            return AssetDatabase.LoadAssetAtPath<GameObject>($"{HovlPrefabs}/{relPath}");
        }

        private static Mesh LoadFirstMeshFromFbx(string fbxAssetPath)
        {
            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(fbxAssetPath);
            if (assets == null) return null;
            for (int i = 0; i < assets.Length; i++)
            {
                if (assets[i] is Mesh m) return m;
            }
            return null;
        }

        private static ElementVfxSet MakeSet(
            string key, MagicElement elem, ElementalFusion fusion,
            GameObject proj, GameObject beam, GameObject aoe, GameObject shield,
            GameObject barrier, GameObject hit, GameObject staff, GameObject trap)
        {
            return new ElementVfxSet
            {
                keyName = key,
                baseElement = elem,
                fusion = fusion,
                projectilePrefab = proj,
                beamPrefab = beam,
                aoePrefab = aoe,
                shieldAuraPrefab = shield,
                barrierPrefab = barrier,
                hitExplosionPrefab = hit,
                staffManifestPrefab = staff,
                trapLoopPrefab = trap
            };
        }
    }
}
#endif
