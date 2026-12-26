using System;
using System.Collections.Generic;
using MagicWorld.Magic.Core;
using UnityEngine;

namespace MagicWorld.Magic.Visuals
{
    [Serializable]
    public sealed class ElementVfxProfileEntry
    {
        public MagicElement element;
        public ElementVFXProfile profile;
    }

    [Serializable]
    public sealed class ElementVfxSet
    {
        public string keyName;
        public MagicElement baseElement;
        public ElementalFusion fusion;

        public GameObject projectilePrefab;     // Trias + Pulsus / Fragor
        public GameObject beamPrefab;           // Trias + Flux
        public GameObject aoePrefab;            // Penta + Flux / Pulsus / Fragor
        public GameObject shieldAuraPrefab;     // Orbis
        public GameObject barrierPrefab;        // Quadra
        public GameObject hitExplosionPrefab;   // Hit / Fragor impact
        public GameObject staffManifestPrefab;  // StaffElementalManifest (escala 0.25-0.35)
        public GameObject trapLoopPrefab;       // ArmedSpellTrap (Porta)
    }

    /// <summary>
    /// Biblioteca central de prefabs VFX do pacote Hovl Studio/Magic effects pack,
    /// carregada automaticamente de Assets/_Project/Resources/SpellVfxLibrary.asset.
    /// </summary>
    [CreateAssetMenu(fileName = "SpellVfxLibrary", menuName = "MagicWorld/Spell VFX Library")]
    public sealed class SpellVfxLibrary : ScriptableObject
    {
        private static SpellVfxLibrary _cached;

        [Header("Custom Blender VFX Meshes")]
        public Mesh zoltraakHelixMesh;
        public Mesh shockwaveRingMesh;
        public Mesh windCrescentMesh;
        public Mesh impactConeMesh;
        public Mesh crystalSpikeMesh;
        public Mesh arcaneDomeMesh;
        public Mesh blenderAccretionDiskMesh;
        public Mesh blenderMachConeMesh;
        public Mesh blenderArcaneCoreMesh;
        public Mesh tornadoCoreMesh;
        public Mesh tornadoOuterSwirlMesh;
        public Mesh tornadoRibbonsMesh;
        public Mesh tornadoBaseCloudMesh;
        public Mesh tornadoUpperCloudMesh;
        public Mesh singularityCoreMesh;
        public Mesh singularityAccretionDiskMesh;
        public Mesh singularityLensedHaloMesh;
        public Mesh singularityPolarJetsMesh;
        public Mesh singularityPhotonCageMesh;
        public Mesh beamCoreMesh;
        public Mesh beamOuterSheathMesh;
        public Mesh beamHelixRibbonsMesh;
        public Mesh beamImpactCrownMesh;
        public Mesh beamAccelRingMesh;
        public Mesh cadoCelestialSwordMesh;
        public Mesh cadoFloatingMountainMesh;
        public Mesh cadoMagmaMeteorMesh;
        public Mesh cadoGiantIcebergMesh;
        public Mesh cadoCrystalCathedralMesh;
        public Mesh cadoCrystalCastleMesh;
        public Mesh cadoTitanicLightningMesh;
        public Mesh cadoCrescentEclipseMoonMesh;
        public Mesh doomSkyRiftMesh;
        public Mesh astrolabeOuterRingMesh;
        public Mesh astrolabeMidRingMesh;
        public Mesh astrolabeInnerRingMesh;
        public Mesh astrolabeCoreMesh;
        public Mesh domainSanctuaryPillarMesh;
        public Mesh domainBarrierVeilMesh;
        public Mesh starPlasmaCoreMesh;
        public Mesh starCoronalLoopsMesh;
        public Mesh starMagneticCrownMesh;
        public Mesh dysonInnerStarMesh;
        public Mesh quadraCarcerCageMesh;
        public Mesh quadraCarcerShardMesh;
        public Mesh quadraCatenaShackleMesh;
        public Mesh quadraVallumWallMesh;

        [Header("Free Quick Effects Vol. 1 (URP)")]
        public GameObject quickExplosionPrefab;
        public GameObject quickImpactPrefab;
        public GameObject quickImplosionPrefab;
        public GameObject quickMuzzleFlashPrefab;
        public GameObject quickSparksPrefab;
        public GameObject quickShockwavePrefab;
        public GameObject quickProjectileTrailPrefab;

        [Header("Modular Spell VFX System (SG_ModularSpellVFX)")]
        public Material modularSpellVfxMaterial;
        public GameObject modularProjectileVfxPrefab;
        public GameObject modularMagicCirclePrefab;
        public List<ElementVfxProfileEntry> modularElementProfiles = new List<ElementVfxProfileEntry>();

        [Header("Modular Spell Chassis (Camada 2 - VFX_Chassis_Trias)")]
        public GameObject triasChassisPrefab;
        public ElementVisualDatabase elementVisualDatabase;

        public ElementVfxSet defaultSet = new ElementVfxSet();
        public List<ElementVfxSet> baseElementSets = new List<ElementVfxSet>();
        public List<ElementVfxSet> fusionSets = new List<ElementVfxSet>();

        public static SpellVfxLibrary Load()
        {
            if (_cached == null)
                _cached = Resources.Load<SpellVfxLibrary>("SpellVfxLibrary");
            return _cached;
        }

        public static void ClearCache() => _cached = null;

        public ElementVfxSet ResolveSet(ResolvedElementProfile profile)
        {
            if (profile == null) return defaultSet;

            if (profile.IsFusion)
            {
                for (int i = 0; i < fusionSets.Count; i++)
                    if (fusionSets[i].fusion == profile.Fusion) return fusionSets[i];
            }

            for (int i = 0; i < baseElementSets.Count; i++)
                if (baseElementSets[i].baseElement == profile.BaseElement) return baseElementSets[i];

            return defaultSet;
        }

        public GameObject GetProjectilePrefab(ResolvedElementProfile p) => ResolveSet(p)?.projectilePrefab ?? defaultSet?.projectilePrefab;
        public GameObject GetBeamPrefab(ResolvedElementProfile p) => ResolveSet(p)?.beamPrefab ?? defaultSet?.beamPrefab;
        public GameObject GetAoEPrefab(ResolvedElementProfile p) => ResolveSet(p)?.aoePrefab ?? defaultSet?.aoePrefab;
        public GameObject GetShieldPrefab(ResolvedElementProfile p) => ResolveSet(p)?.shieldAuraPrefab ?? defaultSet?.shieldAuraPrefab;
        public GameObject GetBarrierPrefab(ResolvedElementProfile p) => ResolveSet(p)?.barrierPrefab ?? defaultSet?.barrierPrefab;
        public GameObject GetHitPrefab(ResolvedElementProfile p) => ResolveSet(p)?.hitExplosionPrefab ?? defaultSet?.hitExplosionPrefab;
        public GameObject GetStaffManifestPrefab(ResolvedElementProfile p) => ResolveSet(p)?.staffManifestPrefab ?? defaultSet?.staffManifestPrefab;
        public GameObject GetTrapLoopPrefab(ResolvedElementProfile p) => ResolveSet(p)?.trapLoopPrefab ?? defaultSet?.trapLoopPrefab;

        public ElementVFXProfile GetModularElementProfile(MagicElement element)
        {
            ElementVFXProfile fallback = null;
            for (int i = 0; i < modularElementProfiles.Count; i++)
            {
                ElementVfxProfileEntry entry = modularElementProfiles[i];
                if (entry == null || entry.profile == null) continue;
                if (entry.element == element) return entry.profile;
                if (fallback == null && entry.element == MagicElement.Ignis) fallback = entry.profile;
            }
            return fallback ?? (modularElementProfiles.Count > 0 ? modularElementProfiles[0]?.profile : null);
        }

        public ElementVFXProfile GetModularElementProfile(ResolvedElementProfile profile)
        {
            MagicElement elem = profile != null && profile.BaseElement != MagicElement.None
                ? profile.BaseElement
                : MagicElement.Ignis;
            return GetModularElementProfile(elem);
        }
    }
}
