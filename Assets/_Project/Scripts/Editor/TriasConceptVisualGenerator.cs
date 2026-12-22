using System.Collections.Generic;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Visuals;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace MagicWorld.EditorTools
{
    /// <summary>
    /// Gera todos os 28 prefabs conceituais de TRIAS (7 base + 21 fusões) seguindo TRIAS_CONCEPT_DESIGN_RULES.md:
    /// - 4 malhas procedurais salvas (Rocha facetada, Massa viscosa/Lama, Estaca de Gelo/Cristal, Anel de Acreção)
    /// - 5 famílias de shader (Solid, Viscous, Crystal, Energy, Void) com materiais compartilhados (zero clonagem)
    /// - Partículas em World Space (aditivas para energia e opacas/alpha para lama/poeira/areia/cinzas)
    /// - Conexão automática em todos os 28 ElementVisualProfile + ElementVisualDatabase.
    /// </summary>
    public static class TriasConceptVisualGenerator
    {
        private const string PrefabFolder = "Assets/_Project/Prefabs/VFX/TriasElements";
        private const string ProfilesFolder = "Assets/_Project/ScriptableObjects/VFX/Elements";
        private const string DatabasePath = ProfilesFolder + "/ElementVisualDatabase.asset";
        private const string MaterialsFolder = "Assets/_Project/Materials/VFX";
        private const string MeshesFolder = "Assets/_Project/Art/Meshes/VFX";
        private const string ChassisFbxPath = "Assets/_Project/Models/Meshs/SM_Trias_Chassis.fbx";

        private enum SilhouetteKind
        {
            RockBoulder,
            MudBlob,
            FluidDrop,
            IceCrystalSpike,
            CrystalCluster,
            FlameComet,
            WindBlade,
            LightLance,
            LightningDart,
            VaporCloud,
            SandCluster,
            VoidOrb,
            VoidFlame,
            SingularityRing
        }

        private struct ConceptSpec
        {
            public string key;
            public MagicElement baseElem;
            public ElementalFusion fusion;
            public TriasShaderFamily shaderFamily;
            public SilhouetteKind silhouette;
            public bool useOpaqueParticles;
            public bool suppressLight;
            public string surfaceHex;
            public string shadowHex;
            public string accentHdrHex;
            public float accentIntensity;
            public float crackOrWobble;
            public string shellHdrHex;
            public float shellIntensity;
            public string coreHdrHex;
            public float coreIntensity;
            public string lightHex;
            public string particleHex;
            public float particleSize;
            public float particleSpeed;
            public float particleGravity;
            public float scrollSpeed;
            public float noiseScale;
            public float fastSpin;
            public float counterSpin;
            public Vector3 punchScale;
            public float punchDur;
        }

        [MenuItem("MagicWorld/VFX/Generate All 28 Concept Trias Visuals")]
        public static void GenerateAll28()
        {
            EnsureFolder(PrefabFolder);
            EnsureFolder(ProfilesFolder);
            EnsureFolder(MaterialsFolder);
            EnsureFolder(MeshesFolder);

            Material matSolid = EnsureShaderMaterial("MAT_Trias_Solid", "Custom/MagicWorld/StylizedSolidSpell");
            Material matViscous = EnsureShaderMaterial("MAT_Trias_Viscous", "Custom/MagicWorld/StylizedViscousSpell");
            Material matCrystal = EnsureShaderMaterial("MAT_Trias_Crystal", "Custom/MagicWorld/StylizedCrystalSpell");
            Material matShell = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/MAT_Trias_Shell.mat");
            Material matCore = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/MAT_Trias_Core.mat");
            Material matVoidCore = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/MAT_Trias_VoidCore.mat");
            Material matAddParticle = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/MAT_Trias_Particle.mat");
            Material matAlphaParticle = EnsureAlphaParticleMaterial();

            Mesh rockMesh = EnsureRockMesh();
            Mesh mudMesh = EnsureMudBlobMesh();
            Mesh spikeMesh = EnsureCrystalSpikeMesh();
            Mesh ringMesh = EnsureAccretionRingMesh();
            GameObject chassisFbx = AssetDatabase.LoadAssetAtPath<GameObject>(ChassisFbxPath);

            ConceptSpec[] specs = BuildAll28Specs();
            List<ElementVisualProfile> allProfiles = new List<ElementVisualProfile>(specs.Length);

            for (int i = 0; i < specs.Length; i++)
            {
                ConceptSpec s = specs[i];
                Material bodyMat = ResolveBodyMaterial(s.shaderFamily, matSolid, matViscous, matCrystal, matShell);
                Material pMat = s.useOpaqueParticles ? matAlphaParticle : matAddParticle;

                GameObject prefab = BuildConceptPrefab(s, bodyMat, matShell, matCore, matVoidCore, pMat, rockMesh, mudMesh, spikeMesh, ringMesh, chassisFbx);

                string profilePath = $"{ProfilesFolder}/EVP_{s.key}.asset";
                ElementVisualProfile prof = AssetDatabase.LoadAssetAtPath<ElementVisualProfile>(profilePath);
                if (prof == null)
                {
                    prof = ScriptableObject.CreateInstance<ElementVisualProfile>();
                    AssetDatabase.CreateAsset(prof, profilePath);
                }

                prof.elementType = s.baseElem;
                prof.fusionType = s.fusion;
                prof.shaderFamily = s.shaderFamily;
                prof.surfaceBaseColor = ParseColor(s.surfaceHex);
                prof.surfaceShadowColor = ParseColor(s.shadowHex);
                prof.surfaceAccentHdrColor = MakeHdrColor(s.accentHdrHex, s.accentIntensity);
                prof.crackOrWobbleIntensity = s.crackOrWobble;
                prof.suppressPointLight = s.suppressLight;
                prof.shellHdrColor = MakeHdrColor(s.shellHdrHex, s.shellIntensity);
                prof.coreHdrColor = MakeHdrColor(s.coreHdrHex, s.coreIntensity);
                prof.lightColor = ParseColor(s.lightHex);
                prof.scrollSpeed = s.scrollSpeed;
                prof.noiseScale = s.noiseScale;
                prof.triasVisualPrefab = prefab;
                prof.fastSpinSpeed = s.fastSpin;
                prof.counterSpinSpeed = s.counterSpin;
                prof.spawnPunchScale = s.punchScale;
                prof.spawnPunchDuration = s.punchDur;

                EditorUtility.SetDirty(prof);
                allProfiles.Add(prof);
            }

            ElementVisualDatabase db = AssetDatabase.LoadAssetAtPath<ElementVisualDatabase>(DatabasePath);
            if (db == null)
            {
                db = ScriptableObject.CreateInstance<ElementVisualDatabase>();
                AssetDatabase.CreateAsset(db, DatabasePath);
            }
            db.profiles = allProfiles;
            db.RebuildLookup();
            EditorUtility.SetDirty(db);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            ElementVisualDatabase.ClearCache();

            Debug.Log($"[TriasConceptVisualGenerator] Gerados e atualizados {allProfiles.Count} prefabs e perfis conceituais TRIAS (7 base + 21 fusões) com shaders estilizados!");
        }

        private static Material ResolveBodyMaterial(TriasShaderFamily fam, Material solid, Material viscous, Material crystal, Material energyShell)
        {
            switch (fam)
            {
                case TriasShaderFamily.Solid: return solid;
                case TriasShaderFamily.Viscous: return viscous;
                case TriasShaderFamily.Crystal: return crystal;
                default: return energyShell;
            }
        }

        private static GameObject BuildConceptPrefab(
            ConceptSpec s, Material bodyMat, Material shellMat, Material coreMat, Material voidCoreMat, Material particleMat,
            Mesh rockMesh, Mesh mudMesh, Mesh spikeMesh, Mesh ringMesh, GameObject chassisFbx)
        {
            GameObject root = new GameObject($"VFX_Trias_{s.key}");
            SpellElementVisualBinding binding = root.AddComponent<SpellElementVisualBinding>();

            List<MeshRenderer> shells = new List<MeshRenderer>();
            List<MeshRenderer> cores = new List<MeshRenderer>();
            List<Transform> fastSpins = new List<Transform>();
            List<Transform> counterSpins = new List<Transform>();
            binding.overrideCoreWithDarkVoid = false;
            binding.counterSpinAxis = new Vector3(0f, 0f, -1f);

            switch (s.silhouette)
            {
                case SilhouetteKind.RockBoulder:
                {
                    GameObject pivot = new GameObject("RockPivot");
                    pivot.transform.SetParent(root.transform, false);
                    MeshRenderer mainRock = CreateCustomMesh(pivot.transform, "MainBoulder", rockMesh, bodyMat, Vector3.zero, Quaternion.identity, Vector3.one * 0.52f);
                    MeshRenderer subRock = CreateCustomMesh(pivot.transform, "SubBoulder", rockMesh, bodyMat, new Vector3(0.16f, -0.08f, -0.14f), Quaternion.Euler(42f, 65f, 25f), Vector3.one * 0.30f);
                    shells.Add(mainRock);
                    shells.Add(subRock);
                    counterSpins.Add(pivot.transform);
                    binding.counterSpinAxis = new Vector3(1f, 0.65f, 0.35f);
                    break;
                }
                case SilhouetteKind.MudBlob:
                {
                    // Massa viscosa orgânica de lama / veneno com gotas satélites atrás
                    MeshRenderer mainBlob = CreateCustomMesh(root.transform, "ViscousBlob", mudMesh, bodyMat, Vector3.zero, Quaternion.identity, new Vector3(0.56f, 0.48f, 0.78f));
                    MeshRenderer dropA = CreateCustomMesh(root.transform, "TrailingDropA", mudMesh, bodyMat, new Vector3(0.22f, 0.12f, -0.45f), Quaternion.Euler(10f, -15f, 20f), Vector3.one * 0.22f);
                    MeshRenderer dropB = CreateCustomMesh(root.transform, "TrailingDropB", mudMesh, bodyMat, new Vector3(-0.20f, -0.10f, -0.58f), Quaternion.Euler(-12f, 18f, -25f), Vector3.one * 0.18f);
                    shells.Add(mainBlob);
                    shells.Add(dropA);
                    shells.Add(dropB);
                    fastSpins.Add(mainBlob.transform);
                    break;
                }
                case SilhouetteKind.FluidDrop:
                {
                    MeshRenderer drop = CreateCustomMesh(root.transform, "FluidDrop", mudMesh, bodyMat, Vector3.zero, Quaternion.identity, new Vector3(0.46f, 0.46f, 0.88f));
                    shells.Add(drop);
                    fastSpins.Add(drop.transform);
                    break;
                }
                case SilhouetteKind.IceCrystalSpike:
                {
                    MeshRenderer spike = CreateCustomMesh(root.transform, "IceSpike", spikeMesh, bodyMat, Vector3.zero, Quaternion.identity, new Vector3(0.42f, 0.42f, 1.35f));
                    MeshRenderer innerCore = CreateCustomMesh(root.transform, "IceCore", spikeMesh, coreMat, new Vector3(0f, 0f, 0.08f), Quaternion.identity, new Vector3(0.18f, 0.18f, 0.85f));
                    shells.Add(spike);
                    cores.Add(innerCore);
                    fastSpins.Add(spike.transform);
                    break;
                }
                case SilhouetteKind.CrystalCluster:
                {
                    MeshRenderer mainCrystal = CreateCustomMesh(root.transform, "CrystalMain", spikeMesh, bodyMat, Vector3.zero, Quaternion.identity, new Vector3(0.46f, 0.46f, 1.15f));
                    MeshRenderer sideA = CreateCustomMesh(root.transform, "CrystalSideA", spikeMesh, bodyMat, new Vector3(0.16f, 0.08f, -0.15f), Quaternion.Euler(8f, 14f, 0f), new Vector3(0.24f, 0.24f, 0.72f));
                    MeshRenderer sideB = CreateCustomMesh(root.transform, "CrystalSideB", spikeMesh, bodyMat, new Vector3(-0.15f, -0.09f, -0.18f), Quaternion.Euler(-10f, -12f, 0f), new Vector3(0.22f, 0.22f, 0.68f));
                    shells.Add(mainCrystal);
                    shells.Add(sideA);
                    shells.Add(sideB);
                    fastSpins.Add(root.transform.GetChild(0));
                    break;
                }
                case SilhouetteKind.FlameComet:
                {
                    MeshRenderer flameShell = CreateCustomMesh(root.transform, "FlameCometShell", mudMesh, shellMat, Vector3.zero, Quaternion.identity, new Vector3(0.48f, 0.48f, 1.05f));
                    MeshRenderer flameCore = CreatePrimitive(root.transform, "FlameCore", PrimitiveType.Sphere, new Vector3(0f, 0f, 0.12f), Quaternion.identity, new Vector3(0.26f, 0.26f, 0.62f), coreMat);
                    shells.Add(flameShell);
                    cores.Add(flameCore);
                    fastSpins.Add(flameShell.transform);
                    break;
                }
                case SilhouetteKind.WindBlade:
                {
                    Transform m = AttachChassis(root.transform, chassisFbx, new Vector3(0.78f, 0.78f, 1.25f), shellMat, coreMat, shells, cores);
                    if (m != null) fastSpins.Add(m);
                    break;
                }
                case SilhouetteKind.LightLance:
                {
                    Transform m = AttachChassis(root.transform, chassisFbx, new Vector3(0.55f, 0.55f, 1.85f), shellMat, coreMat, shells, cores);
                    if (m != null) fastSpins.Add(m);
                    break;
                }
                case SilhouetteKind.LightningDart:
                {
                    Transform m = AttachChassis(root.transform, chassisFbx, new Vector3(0.38f, 0.38f, 2.15f), shellMat, coreMat, shells, cores);
                    if (m != null) fastSpins.Add(m);
                    break;
                }
                case SilhouetteKind.VaporCloud:
                {
                    GameObject cloudPivot = new GameObject("CloudPivot");
                    cloudPivot.transform.SetParent(root.transform, false);
                    MeshRenderer c1 = CreatePrimitive(cloudPivot.transform, "VaporPuffMain", PrimitiveType.Sphere, Vector3.zero, Quaternion.identity, new Vector3(0.72f, 0.62f, 0.88f), shellMat);
                    MeshRenderer c2 = CreatePrimitive(cloudPivot.transform, "VaporPuffL", PrimitiveType.Sphere, new Vector3(0.28f, 0.12f, -0.22f), Quaternion.identity, Vector3.one * 0.46f, shellMat);
                    MeshRenderer c3 = CreatePrimitive(cloudPivot.transform, "VaporPuffR", PrimitiveType.Sphere, new Vector3(-0.26f, -0.10f, -0.28f), Quaternion.identity, Vector3.one * 0.42f, shellMat);
                    shells.Add(c1);
                    shells.Add(c2);
                    shells.Add(c3);
                    counterSpins.Add(cloudPivot.transform);
                    binding.counterSpinAxis = new Vector3(0.2f, 0.4f, 1f);
                    break;
                }
                case SilhouetteKind.SandCluster:
                {
                    GameObject sandPivot = new GameObject("SandPivot");
                    sandPivot.transform.SetParent(root.transform, false);
                    MeshRenderer s1 = CreateCustomMesh(sandPivot.transform, "SandShardA", rockMesh, bodyMat, Vector3.zero, Quaternion.identity, new Vector3(0.36f, 0.32f, 0.48f));
                    MeshRenderer s2 = CreateCustomMesh(sandPivot.transform, "SandShardB", rockMesh, bodyMat, new Vector3(0.26f, 0.14f, -0.24f), Quaternion.Euler(25f, 40f, 15f), Vector3.one * 0.22f);
                    MeshRenderer s3 = CreateCustomMesh(sandPivot.transform, "SandShardC", rockMesh, bodyMat, new Vector3(-0.24f, -0.12f, -0.30f), Quaternion.Euler(-30f, 15f, 45f), Vector3.one * 0.20f);
                    shells.Add(s1);
                    shells.Add(s2);
                    shells.Add(s3);
                    counterSpins.Add(sandPivot.transform);
                    binding.counterSpinAxis = new Vector3(0.4f, 0.8f, 1f);
                    break;
                }
                case SilhouetteKind.VoidOrb:
                {
                    MeshRenderer vCore = CreatePrimitive(root.transform, "VoidCore", PrimitiveType.Sphere, Vector3.zero, Quaternion.identity, new Vector3(0.36f, 0.36f, 0.48f), voidCoreMat);
                    MeshRenderer vShell = CreatePrimitive(root.transform, "VoidAuraShell", PrimitiveType.Sphere, Vector3.zero, Quaternion.identity, new Vector3(0.54f, 0.54f, 0.72f), shellMat);
                    cores.Add(vCore);
                    shells.Add(vShell);
                    binding.overrideCoreWithDarkVoid = true;
                    fastSpins.Add(vShell.transform);
                    break;
                }
                case SilhouetteKind.VoidFlame:
                {
                    MeshRenderer vCore = CreateCustomMesh(root.transform, "DarkFlameCore", mudMesh, voidCoreMat, new Vector3(0f, 0f, 0.06f), Quaternion.identity, new Vector3(0.32f, 0.32f, 0.76f));
                    MeshRenderer vShell = CreateCustomMesh(root.transform, "DarkFlameShell", mudMesh, shellMat, Vector3.zero, Quaternion.identity, new Vector3(0.48f, 0.48f, 1.05f));
                    cores.Add(vCore);
                    shells.Add(vShell);
                    binding.overrideCoreWithDarkVoid = true;
                    fastSpins.Add(vShell.transform);
                    break;
                }
                case SilhouetteKind.SingularityRing:
                {
                    MeshRenderer vCore = CreatePrimitive(root.transform, "SingularityCore", PrimitiveType.Sphere, Vector3.zero, Quaternion.identity, Vector3.one * 0.38f, voidCoreMat);
                    GameObject tilt = new GameObject("RingTilt");
                    tilt.transform.SetParent(root.transform, false);
                    tilt.transform.localRotation = Quaternion.Euler(24f, 0f, 16f);
                    MeshRenderer ring = CreateCustomMesh(tilt.transform, "AccretionRing", ringMesh, bodyMat, Vector3.zero, Quaternion.identity, Vector3.one * 0.72f);
                    cores.Add(vCore);
                    shells.Add(ring);
                    binding.overrideCoreWithDarkVoid = true;
                    counterSpins.Add(ring.transform);
                    binding.counterSpinAxis = new Vector3(0.25f, 1f, 0.2f);
                    break;
                }
            }

            binding.shellRenderers = shells.ToArray();
            binding.coreRenderers = cores.ToArray();
            binding.fastSpinTargets = fastSpins.ToArray();
            binding.counterSpinTargets = counterSpins.ToArray();

            ParticleSystem ps = AddWorldParticles(root.transform, $"{s.key}_Particles", particleMat,
                ParseColor(s.particleHex), s.particleSize, s.particleSpeed, s.particleGravity,
                rateTime: 26f, rateDist: 6f, radius: 0.24f);
            binding.localParticles = new[] { ps };

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabFolder}/VFX_Trias_{s.key}.prefab");
            Object.DestroyImmediate(root);
            return saved;
        }

        private static ConceptSpec[] BuildAll28Specs()
        {
            return new[]
            {
                // ==================== 7 ELEMENTOS BASE ====================
                Spec("Aqua", MagicElement.Aqua, ElementalFusion.None, TriasShaderFamily.Viscous, SilhouetteKind.FluidDrop, false, false,
                    "#0E88D4", "#063C6E", "#44E8FF", 2.2f, 0.08f, "#00D4FF", 4.5f, "#D6FAFF", 1.8f, "#00D4FF", "#4CE8FF", 0.13f, 1.0f, 0.25f, -2.4f, 6f, 420f, 200f, new Vector3(0.42f, 0.42f, 1.55f), 0.08f),

                Spec("Ignis", MagicElement.Ignis, ElementalFusion.None, TriasShaderFamily.Energy, SilhouetteKind.FlameComet, false, false,
                    "#FF4500", "#801800", "#FF9922", 4.0f, 0f, "#FF4500", 6.0f, "#FFF3B0", 2.2f, "#FF6A1A", "#FF6611", 0.14f, 1.2f, -0.20f, -2.8f, 10f, 540f, 240f, new Vector3(0.35f, 0.35f, 1.75f), 0.08f),

                Spec("Terra", MagicElement.Terra, ElementalFusion.None, TriasShaderFamily.Solid, SilhouetteKind.RockBoulder, true, true,
                    "#7A5838", "#3A2818", "#997044", 0.0f, 0.0f, "#A67B4B", 1.2f, "#C49A6C", 1.0f, "#8C663E", "#8A6842", 0.15f, 1.1f, 0.45f, -1.2f, 5.5f, 180f, 320f, new Vector3(0.65f, 0.65f, 1.35f), 0.09f),

                Spec("Ventus", MagicElement.Ventus, ElementalFusion.None, TriasShaderFamily.Energy, SilhouetteKind.WindBlade, false, false,
                    "#8CFFE8", "#3AA695", "#B8FFF0", 3.5f, 0f, "#8CFFE8", 5.0f, "#FFFFFF", 2.2f, "#8CFFE8", "#A8FFF0", 0.11f, 1.5f, 0.0f, -3.8f, 7.5f, 900f, 300f, new Vector3(0.30f, 0.30f, 1.85f), 0.07f),

                Spec("Lux", MagicElement.Lux, ElementalFusion.None, TriasShaderFamily.Energy, SilhouetteKind.LightLance, false, false,
                    "#FFD700", "#A67C00", "#FFF4A3", 5.0f, 0f, "#FFD700", 6.0f, "#FFFFE0", 2.5f, "#FFE44D", "#FFF066", 0.09f, 0.9f, 0.0f, -3.4f, 9f, 760f, 240f, new Vector3(0.24f, 0.24f, 2.0f), 0.07f),

                Spec("Umbra", MagicElement.Umbra, ElementalFusion.None, TriasShaderFamily.Void, SilhouetteKind.VoidOrb, true, false,
                    "#14051F", "#05010A", "#8A2BE2", 4.5f, 0f, "#8A2BE2", 5.8f, "#E0B0FF", 1.8f, "#9B3FFF", "#4A147A", 0.16f, 0.7f, -0.05f, -2.4f, 12f, 520f, 240f, new Vector3(0.40f, 0.40f, 1.65f), 0.08f),

                Spec("Gravis", MagicElement.Gravis, ElementalFusion.None, TriasShaderFamily.Void, SilhouetteKind.SingularityRing, false, false,
                    "#1B1040", "#08041A", "#4B36FF", 5.0f, 0f, "#4B36FF", 6.0f, "#B8B0FF", 2.0f, "#5A45FF", "#5A45FF", 0.12f, 0.7f, 0.0f, -2.2f, 11f, 420f, 520f, new Vector3(0.42f, 0.42f, 1.60f), 0.09f),

                // ==================== 21 FUSÕES ELEMENTAIS ====================
                // 1. Glacies (Gelo)
                Spec("Glacies", MagicElement.Aqua, ElementalFusion.Glacies, TriasShaderFamily.Crystal, SilhouetteKind.IceCrystalSpike, false, false,
                    "#7AF2FF", "#2884B8", "#C8FCFF", 4.5f, 0f, "#66F0FF", 4.8f, "#E8FCFF", 2.2f, "#66F0FF", "#B8F8FF", 0.11f, 0.9f, 0.05f, -2.6f, 9f, 680f, 240f, new Vector3(0.28f, 0.28f, 1.9f), 0.08f),

                // 2. Nebula (Vapor)
                Spec("Nebula", MagicElement.Aqua, ElementalFusion.Nebula, TriasShaderFamily.Energy, SilhouetteKind.VaporCloud, true, true,
                    "#D6ECFF", "#88A8C2", "#E8F6FF", 2.0f, 0f, "#C8E8FF", 2.8f, "#FFFFFF", 1.6f, "#C8E8FF", "#DCEEFF", 0.22f, 0.8f, -0.15f, -4.0f, 6.5f, 480f, 260f, new Vector3(0.55f, 0.55f, 1.45f), 0.09f),

                // 3. Lutum (Lama) -> Massa viscosa opaca marrom escura com wobble + respingos pesados!
                Spec("Lutum", MagicElement.Terra, ElementalFusion.Lutum, TriasShaderFamily.Viscous, SilhouetteKind.MudBlob, true, true,
                    "#4A2E16", "#211207", "#6B4728", 0.9f, 0.11f, "#5C3A1E", 0.9f, "#8C6848", 0.9f, "#5C3A1E", "#4A2E14", 0.16f, 1.1f, 0.55f, -1.8f, 5.0f, 260f, 180f, new Vector3(0.55f, 0.55f, 1.35f), 0.09f),

                // 4. Prisma (Cristal Prismático)
                Spec("Prisma", MagicElement.Lux, ElementalFusion.Prisma, TriasShaderFamily.Crystal, SilhouetteKind.CrystalCluster, false, false,
                    "#F288FF", "#48A8FF", "#FFFFFF", 5.0f, 0f, "#FF7AF5", 5.4f, "#E0FFFF", 2.4f, "#FF8CF7", "#FF99F7", 0.10f, 1.0f, 0.0f, -3.4f, 8.5f, 840f, 300f, new Vector3(0.26f, 0.26f, 1.95f), 0.07f),

                // 5. Venenum (Veneno / Ácido) -> Gota viscosa verde-tóxica borbulhante!
                Spec("Venenum", MagicElement.Aqua, ElementalFusion.Venenum, TriasShaderFamily.Viscous, SilhouetteKind.MudBlob, false, false,
                    "#2B8A14", "#103B06", "#66FF22", 3.5f, 0.10f, "#4CFF1A", 4.6f, "#CCFF66", 2.0f, "#55FF22", "#55FF22", 0.15f, 1.0f, 0.20f, -2.8f, 6.5f, 360f, 220f, new Vector3(0.45f, 0.45f, 1.50f), 0.08f),

                // 6. Abyssus (Maremoto) -> Núcleo abissal + anel oceânico viscoso
                Spec("Abyssus", MagicElement.Aqua, ElementalFusion.Abyssus, TriasShaderFamily.Viscous, SilhouetteKind.SingularityRing, false, false,
                    "#083C8A", "#031638", "#2299FF", 3.2f, 0.06f, "#0066EE", 4.8f, "#88CCFF", 2.0f, "#0066EE", "#1E88FF", 0.14f, 1.0f, 0.12f, -2.4f, 7f, 420f, 500f, new Vector3(0.42f, 0.42f, 1.60f), 0.09f),

                // 7. Vulcan (Magma) -> Rocha vulcânica escura com rachaduras incandescentes HDR!
                Spec("Vulcan", MagicElement.Ignis, ElementalFusion.Vulcan, TriasShaderFamily.Solid, SilhouetteKind.RockBoulder, false, false,
                    "#2E1C18", "#120907", "#FF4400", 6.5f, 1.35f, "#FF3B00", 5.5f, "#FFCC33", 2.5f, "#FF4D00", "#FF5511", 0.16f, 1.1f, -0.10f, -1.8f, 6.5f, 220f, 280f, new Vector3(0.55f, 0.55f, 1.45f), 0.09f),

                // 8. Inferna (Tempestade Ígnea)
                Spec("Inferna", MagicElement.Ignis, ElementalFusion.Inferna, TriasShaderFamily.Energy, SilhouetteKind.FlameComet, false, false,
                    "#FF6B00", "#8A2200", "#FFCC33", 5.5f, 0f, "#FF6B00", 6.8f, "#FFF080", 2.6f, "#FF7711", "#FF8822", 0.15f, 1.5f, -0.25f, -4.2f, 9.5f, 960f, 320f, new Vector3(0.32f, 0.32f, 1.85f), 0.07f),

                // 9. Solis (Plasma Solar)
                Spec("Solis", MagicElement.Lux, ElementalFusion.Solis, TriasShaderFamily.Energy, SilhouetteKind.LightLance, false, false,
                    "#FFE64D", "#C48A00", "#FFFFFF", 6.0f, 0f, "#FFE64D", 7.0f, "#FFFFFF", 2.8f, "#FFEE66", "#FFF288", 0.11f, 1.1f, 0.0f, -4.0f, 8.5f, 1150f, 340f, new Vector3(0.24f, 0.24f, 2.05f), 0.07f),

                // 10. Cineris (Chama Negra)
                Spec("Cineris", MagicElement.Umbra, ElementalFusion.Cineris, TriasShaderFamily.Void, SilhouetteKind.VoidFlame, true, false,
                    "#120408", "#050102", "#FF2244", 5.5f, 0f, "#FF2244", 6.0f, "#FF99AA", 2.0f, "#E61E4D", "#2E0A14", 0.15f, 1.1f, -0.18f, -3.0f, 12f, 680f, 260f, new Vector3(0.36f, 0.36f, 1.75f), 0.08f),

                // 11. Stella (Estrela / Meteoro)
                Spec("Stella", MagicElement.Gravis, ElementalFusion.Stella, TriasShaderFamily.Void, SilhouetteKind.SingularityRing, false, false,
                    "#FFAA22", "#8A4400", "#FFE066", 6.0f, 0f, "#FFAA22", 6.5f, "#FFF7CC", 2.5f, "#FFBB33", "#FFCC44", 0.16f, 1.2f, -0.05f, -2.8f, 10f, 460f, 560f, new Vector3(0.46f, 0.46f, 1.60f), 0.09f),

                // 12. Arena (Tempestade de Areia) -> Fragmentos arenosos opacos + poeira de areia
                Spec("Arena", MagicElement.Terra, ElementalFusion.Arena, TriasShaderFamily.Solid, SilhouetteKind.SandCluster, true, true,
                    "#C9A060", "#735428", "#E6C280", 0.0f, 0.0f, "#D4AE6E", 1.1f, "#E8CCA0", 1.0f, "#C9A060", "#D6B274", 0.14f, 1.6f, 0.15f, -3.6f, 9f, 360f, 480f, new Vector3(0.45f, 0.45f, 1.55f), 0.08f),

                // 13. Crysta (Cristal)
                Spec("Crysta", MagicElement.Terra, ElementalFusion.Crysta, TriasShaderFamily.Crystal, SilhouetteKind.CrystalCluster, false, false,
                    "#54E8DC", "#1E787A", "#B8FFF9", 4.8f, 0f, "#70FFF0", 5.4f, "#FFFFFF", 2.4f, "#80FFF2", "#99FFF6", 0.11f, 0.9f, 0.05f, -2.2f, 9f, 620f, 240f, new Vector3(0.30f, 0.30f, 1.9f), 0.08f),

                // 14. Obside (Obsidiana) -> Rocha negra afiada com veios roxos brilhantes!
                Spec("Obside", MagicElement.Umbra, ElementalFusion.Obside, TriasShaderFamily.Solid, SilhouetteKind.RockBoulder, true, false,
                    "#1A1026", "#08040E", "#9933FF", 4.8f, 0.85f, "#6622AA", 3.5f, "#C499FF", 1.8f, "#7722CC", "#2A1240", 0.13f, 1.0f, 0.40f, -1.6f, 7.5f, 220f, 300f, new Vector3(0.50f, 0.50f, 1.50f), 0.09f),

                // 15. Seismos (Sismo / Terremoto) -> Rocha maciça com fissuras âmbar vibrantes
                Spec("Seismos", MagicElement.Terra, ElementalFusion.Seismos, TriasShaderFamily.Solid, SilhouetteKind.RockBoulder, true, false,
                    "#5E422C", "#2A1B10", "#FF9922", 4.5f, 0.95f, "#CC7722", 3.2f, "#FFCC88", 1.9f, "#CC7722", "#7A5838", 0.17f, 1.2f, 0.50f, -2.0f, 6.5f, 200f, 380f, new Vector3(0.60f, 0.60f, 1.40f), 0.09f),

                // 16. Fulgur (Relâmpago) -> Dardo elétrico ultrarrápido
                Spec("Fulgur", MagicElement.Lux, ElementalFusion.Fulgur, TriasShaderFamily.Energy, SilhouetteKind.LightningDart, false, false,
                    "#4D94FF", "#1840A6", "#CCEEFF", 6.5f, 0f, "#4D94FF", 7.0f, "#FFFFFF", 2.8f, "#5EA2FF", "#88CCFF", 0.09f, 1.8f, 0.0f, -4.5f, 11f, 1200f, 360f, new Vector3(0.20f, 0.20f, 2.2f), 0.06f),

                // 17. Vacuus (Vácuo)
                Spec("Vacuus", MagicElement.Umbra, ElementalFusion.Vacuus, TriasShaderFamily.Void, SilhouetteKind.VoidOrb, false, false,
                    "#141038", "#060416", "#5C4BFF", 5.2f, 0f, "#5C4BFF", 5.8f, "#D0CCFF", 2.0f, "#6858FF", "#6858FF", 0.12f, 1.2f, 0.0f, -4.2f, 10f, 860f, 320f, new Vector3(0.32f, 0.32f, 1.80f), 0.08f),

                // 18. Vortex (Tornado)
                Spec("Vortex", MagicElement.Ventus, ElementalFusion.Vortex, TriasShaderFamily.Energy, SilhouetteKind.WindBlade, false, false,
                    "#4CE6CC", "#187A6A", "#B8FFF2", 4.8f, 0f, "#4CE6CC", 5.6f, "#E6FFF9", 2.3f, "#5CEBD2", "#78F5E0", 0.13f, 1.6f, 0.0f, -4.6f, 8f, 1100f, 360f, new Vector3(0.28f, 0.28f, 1.90f), 0.07f),

                // 19. Eclipsa (Eclipse)
                Spec("Eclipsa", MagicElement.Umbra, ElementalFusion.Eclipsa, TriasShaderFamily.Void, SilhouetteKind.VoidOrb, false, false,
                    "#120A04", "#050201", "#FF8811", 5.8f, 0f, "#FF8811", 6.4f, "#FFE6B3", 2.3f, "#FF9922", "#FFAA33", 0.13f, 0.9f, 0.0f, -2.5f, 11f, 620f, 300f, new Vector3(0.38f, 0.38f, 1.70f), 0.08f),

                // 20. Quasar (Pulsar)
                Spec("Quasar", MagicElement.Gravis, ElementalFusion.Quasar, TriasShaderFamily.Void, SilhouetteKind.SingularityRing, false, false,
                    "#041826", "#010810", "#00E5FF", 6.5f, 0f, "#00E5FF", 7.0f, "#FFFFFF", 2.6f, "#33ECFF", "#66F2FF", 0.12f, 1.3f, 0.0f, -3.8f, 9f, 520f, 760f, new Vector3(0.34f, 0.34f, 1.85f), 0.07f),

                // 21. Nihil (Buraco Negro)
                Spec("Nihil", MagicElement.Gravis, ElementalFusion.Nihil, TriasShaderFamily.Void, SilhouetteKind.SingularityRing, true, false,
                    "#0A0214", "#020006", "#9D00FF", 6.5f, 0f, "#9D00FF", 6.8f, "#E6B8FF", 2.2f, "#A61AFF", "#5A0099", 0.14f, 0.6f, 0.0f, -3.0f, 12f, 480f, 680f, new Vector3(0.40f, 0.40f, 1.65f), 0.09f)
            };
        }

        private static ConceptSpec Spec(
            string key, MagicElement baseElem, ElementalFusion fusion, TriasShaderFamily fam, SilhouetteKind sil,
            bool opaqueParticles, bool suppressLight,
            string surfHex, string shadHex, string accHex, float accInt, float crackOrWobble,
            string shellHex, float shellInt, string coreHex, float coreInt, string lightHex, string partHex,
            float partSize, float partSpeed, float partGrav, float scroll, float noise,
            float fastSpin, float counterSpin, Vector3 punch, float punchDur)
        {
            return new ConceptSpec
            {
                key = key, baseElem = baseElem, fusion = fusion, shaderFamily = fam, silhouette = sil,
                useOpaqueParticles = opaqueParticles, suppressLight = suppressLight,
                surfaceHex = surfHex, shadowHex = shadHex, accentHdrHex = accHex, accentIntensity = accInt, crackOrWobble = crackOrWobble,
                shellHdrHex = shellHex, shellIntensity = shellInt, coreHdrHex = coreHex, coreIntensity = coreInt,
                lightHex = lightHex, particleHex = partHex,
                particleSize = partSize, particleSpeed = partSpeed, particleGravity = partGrav,
                scrollSpeed = scroll, noiseScale = noise, fastSpin = fastSpin, counterSpin = counterSpin,
                punchScale = punch, punchDur = punchDur
            };
        }

        // ==================== MALHAS PROCEDURAIS CONCEITUAIS (SALVAS EM ASSETS) ====================

        private static Mesh EnsureRockMesh()
        {
            string path = $"{MeshesFolder}/Mesh_Trias_Rock.asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) return existing;

            // Icosaedro facetado com perturbação determinística para silhueta de pedra low-poly real
            float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
            Vector3[] baseVerts =
            {
                new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
                new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
                new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1)
            };

            for (int i = 0; i < baseVerts.Length; i++)
            {
                Vector3 v = baseVerts[i].normalized;
                float bump = 0.78f + 0.34f * Mathf.Abs(Mathf.Sin(i * 2.31f + 0.7f));
                baseVerts[i] = new Vector3(v.x * bump, v.y * bump * 0.92f, v.z * bump * 1.12f) * 0.55f;
            }

            int[] faces =
            {
                0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11,
                1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9,
                4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1
            };

            // Flat-shaded (vértices duplicados por triângulo para facetas nítidas estilo anime!)
            Vector3[] verts = new Vector3[faces.Length];
            int[] tris = new int[faces.Length];
            for (int i = 0; i < faces.Length; i++)
            {
                verts[i] = baseVerts[faces[i]];
                tris[i] = i;
            }

            Mesh m = new Mesh { name = "Mesh_Trias_Rock" };
            m.vertices = verts;
            m.triangles = tris;
            m.RecalculateNormals();
            m.RecalculateBounds();
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        private static Mesh EnsureMudBlobMesh()
        {
            string path = $"{MeshesFolder}/Mesh_Trias_MudBlob.asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) return existing;

            // Gota orgânica / massa viscosa apontando +Z (frente arredondada cheia, cauda afinada)
            const int rings = 12;
            const int segs = 16;
            List<Vector3> verts = new List<Vector3>();
            List<int> tris = new List<int>();

            for (int r = 0; r <= rings; r++)
            {
                float v = (float)r / rings; // 0 = cauda (-Z), 1 = frente (+Z)
                float z = Mathf.Lerp(-0.75f, 0.55f, v);
                float profile = Mathf.Sin(v * Mathf.PI) * Mathf.Pow(v, 0.45f) * 0.52f;
                for (int s = 0; s <= segs; s++)
                {
                    float u = (float)s / segs;
                    float ang = u * Mathf.PI * 2f;
                    float lump = 1f + 0.08f * Mathf.Sin(ang * 3f + v * 4f);
                    verts.Add(new Vector3(Mathf.Cos(ang) * profile * lump, Mathf.Sin(ang) * profile * lump, z));
                }
            }

            int stride = segs + 1;
            for (int r = 0; r < rings; r++)
            {
                for (int s = 0; s < segs; s++)
                {
                    int a = r * stride + s;
                    int b = a + 1;
                    int c = (r + 1) * stride + s;
                    int d = c + 1;
                    tris.Add(a); tris.Add(c); tris.Add(b);
                    tris.Add(b); tris.Add(c); tris.Add(d);
                }
            }

            Mesh m = new Mesh { name = "Mesh_Trias_MudBlob" };
            m.vertices = verts.ToArray();
            m.triangles = tris.ToArray();
            m.RecalculateNormals();
            m.RecalculateBounds();
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        private static Mesh EnsureCrystalSpikeMesh()
        {
            string path = $"{MeshesFolder}/Mesh_Trias_IceSpike.asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) return existing;

            // Prisma hexagonal pontiagudo apontando +Z (estaca de gelo / lança de cristal)
            const int sides = 6;
            Vector3 tipFront = new Vector3(0f, 0f, 0.85f);
            Vector3 tipBack = new Vector3(0f, 0f, -0.55f);
            Vector3[] ring = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float a = (i / (float)sides) * Mathf.PI * 2f;
                float r = (i % 2 == 0) ? 0.34f : 0.28f;
                ring[i] = new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0.05f);
            }

            List<Vector3> verts = new List<Vector3>();
            List<int> tris = new List<int>();
            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                // Face frontal
                int idx = verts.Count;
                verts.Add(tipFront); verts.Add(ring[next]); verts.Add(ring[i]);
                tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
                // Face traseira
                idx = verts.Count;
                verts.Add(tipBack); verts.Add(ring[i]); verts.Add(ring[next]);
                tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
            }

            Mesh m = new Mesh { name = "Mesh_Trias_IceSpike" };
            m.vertices = verts.ToArray();
            m.triangles = tris.ToArray();
            m.RecalculateNormals();
            m.RecalculateBounds();
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        private static Mesh EnsureAccretionRingMesh()
        {
            string path = $"{MeshesFolder}/Mesh_Trias_Ring.asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) return existing;

            // Toro achatado (disco de acreção real com furo no centro!)
            const int majorSegs = 28;
            const int minorSegs = 8;
            const float majorR = 0.72f;
            const float minorRX = 0.16f;
            const float minorRY = 0.045f;

            List<Vector3> verts = new List<Vector3>();
            List<int> tris = new List<int>();
            for (int i = 0; i <= majorSegs; i++)
            {
                float u = (float)i / majorSegs * Mathf.PI * 2f;
                float cu = Mathf.Cos(u), su = Mathf.Sin(u);
                for (int j = 0; j <= minorSegs; j++)
                {
                    float v = (float)j / minorSegs * Mathf.PI * 2f;
                    float r = majorR + Mathf.Cos(v) * minorRX;
                    float y = Mathf.Sin(v) * minorRY;
                    verts.Add(new Vector3(cu * r, y, su * r));
                }
            }

            int stride = minorSegs + 1;
            for (int i = 0; i < majorSegs; i++)
            {
                for (int j = 0; j < minorSegs; j++)
                {
                    int a = i * stride + j;
                    int b = a + 1;
                    int c = (i + 1) * stride + j;
                    int d = c + 1;
                    tris.Add(a); tris.Add(b); tris.Add(c);
                    tris.Add(b); tris.Add(d); tris.Add(c);
                }
            }

            Mesh m = new Mesh { name = "Mesh_Trias_Ring" };
            m.vertices = verts.ToArray();
            m.triangles = tris.ToArray();
            m.RecalculateNormals();
            m.RecalculateBounds();
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        // ==================== HELPERS ====================

        private static MeshRenderer CreateCustomMesh(Transform parent, string name, Mesh mesh, Material mat, Vector3 pos, Quaternion rot, Vector3 scale)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return mr;
        }

        private static MeshRenderer CreatePrimitive(Transform parent, string name, PrimitiveType type, Vector3 pos, Quaternion rot, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;

            Collider col = go.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);

            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return mr;
        }

        private static Transform AttachChassis(Transform parent, GameObject fbx, Vector3 scale, Material shellMat, Material coreMat, List<MeshRenderer> shells, List<MeshRenderer> cores)
        {
            if (fbx == null) return null;
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(fbx, parent);
            inst.name = "SM_Trias_Chassis";
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            inst.transform.localScale = scale;

            MeshRenderer[] mrs = inst.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < mrs.Length; i++)
            {
                mrs[i].shadowCastingMode = ShadowCastingMode.Off;
                mrs[i].receiveShadows = false;
                if (mrs[i].gameObject.name.IndexOf("Core", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    mrs[i].sharedMaterial = coreMat;
                    cores.Add(mrs[i]);
                }
                else
                {
                    mrs[i].sharedMaterial = shellMat;
                    shells.Add(mrs[i]);
                }
            }
            return inst.transform;
        }

        private static ParticleSystem AddWorldParticles(
            Transform parent, string name, Material mat, Color col,
            float size, float speed, float grav, float rateTime, float rateDist, float radius)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();

            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 0.35f;
            main.startSize = size;
            main.startSpeed = speed;
            main.startColor = col;
            main.gravityModifier = grav;
            main.maxParticles = 48;
            main.playOnAwake = true;

            var em = ps.emission;
            em.enabled = true;
            em.rateOverTime = rateTime;
            em.rateOverDistance = rateDist;

            var sh = ps.shape;
            sh.enabled = true;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = radius;

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f)));

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = mat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            return ps;
        }

        private static Material EnsureShaderMaterial(string matName, string shaderName)
        {
            string path = $"{MaterialsFolder}/{matName}.mat";
            Shader sh = Shader.Find(shaderName);
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(sh) { name = matName };
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (sh != null && mat.shader != sh)
            {
                mat.shader = sh;
                EditorUtility.SetDirty(mat);
            }
            return mat;
        }

        private static Material EnsureAlphaParticleMaterial()
        {
            string path = $"{MaterialsFolder}/MAT_Trias_OpaqueParticle.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;

            Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Universal Render Pipeline/Unlit");
            mat = new Material(sh) { name = "MAT_Trias_OpaqueParticle" };
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f); // Alpha Blend (não aditivo — ideal para lama, terra, areia e cinzas!)
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.SetColor("_BaseColor", Color.white);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;

            Texture2D softDot = AssetDatabase.GetBuiltinExtraResource<Texture2D>("Default-Particle.psd");
            if (softDot != null && mat.HasProperty("_BaseMap"))
                mat.SetTexture("_BaseMap", softDot);

            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        private static Color ParseColor(string hex) => ColorUtility.TryParseHtmlString(hex, out Color c) ? c : Color.white;

        private static Color MakeHdrColor(string hex, float intensity)
        {
            Color c = ParseColor(hex).linear;
            return new Color(c.r * intensity, c.g * intensity, c.b * intensity, 1f);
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
