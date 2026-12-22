using System.Collections.Generic;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Visuals;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace MagicWorld.EditorTools
{
    public static class TriasElementalVisualGenerator
    {
        private const string PrefabFolder = "Assets/_Project/Prefabs/VFX/TriasElements";
        private const string ProfilesFolder = "Assets/_Project/ScriptableObjects/VFX/Elements";
        private const string MaterialsFolder = "Assets/_Project/Materials/VFX";
        private const string ShellMatPath = MaterialsFolder + "/MAT_Trias_Shell.mat";
        private const string CoreMatPath = MaterialsFolder + "/MAT_Trias_Core.mat";
        private const string VoidCoreMatPath = MaterialsFolder + "/MAT_Trias_VoidCore.mat";
        private const string ParticleMatPath = MaterialsFolder + "/MAT_Trias_Particle.mat";
        private const string ChassisFbxPath = "Assets/_Project/Models/Meshs/SM_Trias_Chassis.fbx";
        private const string ChassisPrefabPath = "Assets/_Project/Prefabs/VFX/Chassis/VFX_Chassis_Trias.prefab";

        [MenuItem("MagicWorld/VFX/Generate Trias Elemental Visuals")]
        public static void GenerateAll()
        {
            EnsureFolder(PrefabFolder);
            EnsureFolder(MaterialsFolder);

            Material shellMat = AssetDatabase.LoadAssetAtPath<Material>(ShellMatPath);
            Material coreMat = AssetDatabase.LoadAssetAtPath<Material>(CoreMatPath);
            Material voidCoreMat = EnsureVoidCoreMaterial();
            Material particleMat = EnsureParticleMaterial();
            GameObject chassisFbx = AssetDatabase.LoadAssetAtPath<GameObject>(ChassisFbxPath);

            if (shellMat == null || coreMat == null)
            {
                Debug.LogError($"[TriasElementalVisualGenerator] Materiais base não encontrados: shell={shellMat != null}, core={coreMat != null}");
                return;
            }

            // Garante que o prefab pai VFX_Chassis_Trias tenha VisualRoot e referências atualizadas
            EnsureVisualRootOnChassisPrefab();

            Dictionary<MagicElement, GameObject> generatedPrefabs = new Dictionary<MagicElement, GameObject>
            {
                [MagicElement.Lux] = BuildLuxPrefab(chassisFbx, shellMat, coreMat, particleMat),
                [MagicElement.Ignis] = BuildIgnisPrefab(shellMat, coreMat, particleMat),
                [MagicElement.Aqua] = BuildAquaPrefab(shellMat, coreMat, particleMat),
                [MagicElement.Terra] = BuildTerraPrefab(shellMat, coreMat, particleMat),
                [MagicElement.Ventus] = BuildVentusPrefab(chassisFbx, shellMat, coreMat, particleMat),
                [MagicElement.Umbra] = BuildUmbraPrefab(shellMat, voidCoreMat, particleMat),
                [MagicElement.Gravis] = BuildGravisPrefab(shellMat, voidCoreMat, particleMat)
            };

            // Conecta automaticamente nos 7 ElementVisualProfile em Assets/_Project/ScriptableObjects/VFX/Elements/
            string[] guids = AssetDatabase.FindAssets("t:ElementVisualProfile", new[] { ProfilesFolder });
            int linkedCount = 0;
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                ElementVisualProfile profile = AssetDatabase.LoadAssetAtPath<ElementVisualProfile>(path);
                if (profile == null) continue;

                if (generatedPrefabs.TryGetValue(profile.elementType, out GameObject prefab) && prefab != null)
                {
                    profile.triasVisualPrefab = prefab;
                    ConfigureSecondaryMotionPreset(profile);
                    EditorUtility.SetDirty(profile);
                    linkedCount++;
                }
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            ElementVisualDatabase.ClearCache();

            Debug.Log($"[TriasElementalVisualGenerator] Gerados {generatedPrefabs.Count} prefabs em {PrefabFolder} e conectados em {linkedCount} perfis de {ProfilesFolder}.");
        }

        private static void ConfigureSecondaryMotionPreset(ElementVisualProfile profile)
        {
            switch (profile.elementType)
            {
                case MagicElement.Ventus:
                    profile.fastSpinSpeed = 900f;
                    profile.counterSpinSpeed = 300f;
                    profile.spawnPunchScale = new Vector3(0.30f, 0.30f, 1.85f);
                    profile.spawnPunchDuration = 0.08f;
                    break;
                case MagicElement.Lux:
                    profile.fastSpinSpeed = 720f;
                    profile.counterSpinSpeed = 240f;
                    profile.spawnPunchScale = new Vector3(0.25f, 0.25f, 2.0f);
                    profile.spawnPunchDuration = 0.07f;
                    break;
                case MagicElement.Terra:
                    profile.fastSpinSpeed = 240f;
                    profile.counterSpinSpeed = 320f;
                    profile.spawnPunchScale = new Vector3(0.55f, 0.55f, 1.45f);
                    profile.spawnPunchDuration = 0.09f;
                    break;
                case MagicElement.Gravis:
                    profile.fastSpinSpeed = 420f;
                    profile.counterSpinSpeed = 520f;
                    profile.spawnPunchScale = new Vector3(0.40f, 0.40f, 1.65f);
                    profile.spawnPunchDuration = 0.09f;
                    break;
                default:
                    profile.fastSpinSpeed = 540f;
                    profile.counterSpinSpeed = 240f;
                    profile.spawnPunchScale = new Vector3(0.35f, 0.35f, 1.75f);
                    profile.spawnPunchDuration = 0.08f;
                    break;
            }
        }

        private static void EnsureVisualRootOnChassisPrefab()
        {
            GameObject prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(ChassisPrefabPath);
            if (prefabAsset == null) return;

            GameObject root = PrefabUtility.LoadPrefabContents(ChassisPrefabPath);
            try
            {
                Transform visualRoot = root.transform.Find("VisualRoot");
                if (visualRoot == null)
                {
                    GameObject vr = new GameObject("VisualRoot");
                    vr.transform.SetParent(root.transform, false);
                    vr.transform.localPosition = Vector3.zero;
                    vr.transform.localRotation = Quaternion.identity;
                    vr.transform.localScale = Vector3.one;
                    vr.transform.SetSiblingIndex(0);
                }
                else
                {
                    visualRoot.localPosition = Vector3.zero;
                    visualRoot.localRotation = Quaternion.identity;
                    visualRoot.localScale = Vector3.one;
                }

                // Garante sombras desligadas no chassi base
                Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (renderers[i] == null) continue;
                    renderers[i].shadowCastingMode = ShadowCastingMode.Off;
                    renderers[i].receiveShadows = false;
                }

                ModularSpellVfxController ctrl = root.GetComponent<ModularSpellVfxController>();
                if (ctrl == null) ctrl = root.AddComponent<ModularSpellVfxController>();
                ctrl.AutoBindReferences();
                EditorUtility.SetDirty(ctrl);

                PrefabUtility.SaveAsPrefabAsset(root, ChassisPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // 1. VFX_Trias_Lux: SM_Trias_Chassis alongado (0.65, 0.65, 1.7) + faíscas douradas finas
        private static GameObject BuildLuxPrefab(GameObject chassisFbx, Material shellMat, Material coreMat, Material particleMat)
        {
            GameObject root = new GameObject("VFX_Trias_Lux");
            SpellElementVisualBinding binding = root.AddComponent<SpellElementVisualBinding>();

            MeshRenderer shellMr;
            MeshRenderer coreMr;
            Transform modelRoot = AttachChassisMesh(root.transform, chassisFbx, new Vector3(0.65f, 0.65f, 1.7f), shellMat, coreMat, out shellMr, out coreMr);

            binding.shellRenderers = shellMr != null ? new[] { shellMr } : new MeshRenderer[0];
            binding.coreRenderers = coreMr != null ? new[] { coreMr } : new MeshRenderer[0];
            binding.overrideCoreWithDarkVoid = false;
            binding.fastSpinTargets = modelRoot != null ? new[] { modelRoot } : new Transform[0];
            binding.counterSpinTargets = new Transform[0];

            ParticleSystem ps = AddWorldParticles(root.transform, "LuxSparks", particleMat,
                color: new Color(1.0f, 0.90f, 0.35f, 1f),
                startSize: 0.09f, startSpeed: 0.9f, gravity: 0f,
                rateOverTime: 24f, rateOverDistance: 5f, shapeRadius: 0.16f);
            binding.localParticles = new[] { ps };

            return SaveAndDestroyTemp(root, $"{PrefabFolder}/VFX_Trias_Lux.prefab");
        }

        // 2. VFX_Trias_Ignis: Esfera esticada (0.45, 0.45, 1.1) + núcleo interno + brasas subindo (gravity -0.2)
        private static GameObject BuildIgnisPrefab(Material shellMat, Material coreMat, Material particleMat)
        {
            GameObject root = new GameObject("VFX_Trias_Ignis");
            SpellElementVisualBinding binding = root.AddComponent<SpellElementVisualBinding>();

            MeshRenderer shellMr = CreateNoColliderPrimitive(root.transform, "FlameShell", PrimitiveType.Sphere,
                Vector3.zero, Quaternion.identity, new Vector3(0.45f, 0.45f, 1.1f), shellMat);
            MeshRenderer coreMr = CreateNoColliderPrimitive(root.transform, "FlameCore", PrimitiveType.Sphere,
                new Vector3(0f, 0f, 0.12f), Quaternion.identity, new Vector3(0.26f, 0.26f, 0.68f), coreMat);

            binding.shellRenderers = new[] { shellMr };
            binding.coreRenderers = new[] { coreMr };
            binding.overrideCoreWithDarkVoid = false;
            binding.fastSpinTargets = new[] { shellMr.transform };
            binding.counterSpinTargets = new Transform[0];

            ParticleSystem ps = AddWorldParticles(root.transform, "IgnisEmbers", particleMat,
                color: new Color(1.0f, 0.42f, 0.08f, 1f),
                startSize: 0.14f, startSpeed: 1.2f, gravity: -0.2f,
                rateOverTime: 28f, rateOverDistance: 6f, shapeRadius: 0.22f);
            binding.localParticles = new[] { ps };

            return SaveAndDestroyTemp(root, $"{PrefabFolder}/VFX_Trias_Ignis.prefab");
        }

        // 3. VFX_Trias_Aqua: Esfera fluida alongada (0.42, 0.42, 1.05) + núcleo gelo + gotículas (gravity 0.25)
        private static GameObject BuildAquaPrefab(Material shellMat, Material coreMat, Material particleMat)
        {
            GameObject root = new GameObject("VFX_Trias_Aqua");
            SpellElementVisualBinding binding = root.AddComponent<SpellElementVisualBinding>();

            MeshRenderer shellMr = CreateNoColliderPrimitive(root.transform, "WaterShell", PrimitiveType.Sphere,
                Vector3.zero, Quaternion.identity, new Vector3(0.42f, 0.42f, 1.05f), shellMat);
            MeshRenderer coreMr = CreateNoColliderPrimitive(root.transform, "WaterCore", PrimitiveType.Sphere,
                new Vector3(0f, 0f, 0.10f), Quaternion.identity, new Vector3(0.24f, 0.24f, 0.64f), coreMat);

            binding.shellRenderers = new[] { shellMr };
            binding.coreRenderers = new[] { coreMr };
            binding.overrideCoreWithDarkVoid = false;
            binding.fastSpinTargets = new[] { shellMr.transform };
            binding.counterSpinTargets = new Transform[0];

            ParticleSystem ps = AddWorldParticles(root.transform, "AquaDroplets", particleMat,
                color: new Color(0.18f, 0.88f, 1.0f, 1f),
                startSize: 0.13f, startSpeed: 1.0f, gravity: 0.25f,
                rateOverTime: 26f, rateOverDistance: 5.5f, shapeRadius: 0.20f);
            binding.localParticles = new[] { ps };

            return SaveAndDestroyTemp(root, $"{PrefabFolder}/VFX_Trias_Aqua.prefab");
        }

        // 4. VFX_Trias_Terra: 2 cubos sobrepostos rotacionados (rocha low-poly) + counterSpinAxis (1, 0.6, 0.3) + poeira
        private static GameObject BuildTerraPrefab(Material shellMat, Material coreMat, Material particleMat)
        {
            GameObject root = new GameObject("VFX_Trias_Terra");
            SpellElementVisualBinding binding = root.AddComponent<SpellElementVisualBinding>();

            GameObject rockPivot = new GameObject("RockSpinPivot");
            rockPivot.transform.SetParent(root.transform, false);

            MeshRenderer rockCore = CreateNoColliderPrimitive(rockPivot.transform, "RockCoreFacetA", PrimitiveType.Cube,
                Vector3.zero, Quaternion.Euler(18f, 35f, 12f), new Vector3(0.44f, 0.42f, 0.56f), coreMat);
            MeshRenderer rockShell = CreateNoColliderPrimitive(rockPivot.transform, "RockShellFacetB", PrimitiveType.Cube,
                Vector3.zero, Quaternion.Euler(-28f, 52f, 40f), new Vector3(0.50f, 0.48f, 0.62f), shellMat);

            binding.shellRenderers = new[] { rockShell };
            binding.coreRenderers = new[] { rockCore };
            binding.overrideCoreWithDarkVoid = false;
            binding.fastSpinTargets = new Transform[0];
            binding.counterSpinTargets = new[] { rockPivot.transform };
            binding.counterSpinAxis = new Vector3(1f, 0.6f, 0.3f);

            ParticleSystem ps = AddWorldParticles(root.transform, "TerraDebrisDust", particleMat,
                color: new Color(0.78f, 0.56f, 0.28f, 1f),
                startSize: 0.15f, startSpeed: 1.1f, gravity: 0.35f,
                rateOverTime: 20f, rateOverDistance: 5f, shapeRadius: 0.28f);
            binding.localParticles = new[] { ps };

            return SaveAndDestroyTemp(root, $"{PrefabFolder}/VFX_Trias_Terra.prefab");
        }

        // 5. VFX_Trias_Ventus: SM_Trias_Chassis afinado (0.8, 0.8, 1.2) + fastSpin 900 + rastro de vento
        private static GameObject BuildVentusPrefab(GameObject chassisFbx, Material shellMat, Material coreMat, Material particleMat)
        {
            GameObject root = new GameObject("VFX_Trias_Ventus");
            SpellElementVisualBinding binding = root.AddComponent<SpellElementVisualBinding>();

            MeshRenderer shellMr;
            MeshRenderer coreMr;
            Transform modelRoot = AttachChassisMesh(root.transform, chassisFbx, new Vector3(0.8f, 0.8f, 1.2f), shellMat, coreMat, out shellMr, out coreMr);

            binding.shellRenderers = shellMr != null ? new[] { shellMr } : new MeshRenderer[0];
            binding.coreRenderers = coreMr != null ? new[] { coreMr } : new MeshRenderer[0];
            binding.overrideCoreWithDarkVoid = false;
            binding.fastSpinTargets = modelRoot != null ? new[] { modelRoot } : new Transform[0];
            binding.counterSpinTargets = new Transform[0];

            ParticleSystem ps = AddWorldParticles(root.transform, "VentusWindStreaks", particleMat,
                color: new Color(0.65f, 1.0f, 0.92f, 0.9f),
                startSize: 0.11f, startSpeed: 1.4f, gravity: 0f,
                rateOverTime: 26f, rateOverDistance: 6f, shapeRadius: 0.26f);
            binding.localParticles = new[] { ps };

            return SaveAndDestroyTemp(root, $"{PrefabFolder}/VFX_Trias_Ventus.prefab");
        }

        // 6. VFX_Trias_Umbra: Núcleo preto MAT_Trias_VoidCore + esfera externa MAT_Trias_Shell + partículas sombrias
        private static GameObject BuildUmbraPrefab(Material shellMat, Material voidCoreMat, Material particleMat)
        {
            GameObject root = new GameObject("VFX_Trias_Umbra");
            SpellElementVisualBinding binding = root.AddComponent<SpellElementVisualBinding>();

            MeshRenderer coreMr = CreateNoColliderPrimitive(root.transform, "UmbraVoidCore", PrimitiveType.Sphere,
                Vector3.zero, Quaternion.identity, new Vector3(0.36f, 0.36f, 0.50f), voidCoreMat);
            MeshRenderer shellMr = CreateNoColliderPrimitive(root.transform, "UmbraAuraShell", PrimitiveType.Sphere,
                Vector3.zero, Quaternion.identity, new Vector3(0.52f, 0.52f, 0.72f), shellMat);

            binding.shellRenderers = new[] { shellMr };
            binding.coreRenderers = new[] { coreMr };
            binding.overrideCoreWithDarkVoid = true;
            binding.fastSpinTargets = new[] { shellMr.transform };
            binding.counterSpinTargets = new Transform[0];

            ParticleSystem ps = AddWorldParticles(root.transform, "UmbraShadowWisps", particleMat,
                color: new Color(0.58f, 0.18f, 0.92f, 1f),
                startSize: 0.16f, startSpeed: 0.8f, gravity: -0.05f,
                rateOverTime: 24f, rateOverDistance: 5f, shapeRadius: 0.26f);
            binding.localParticles = new[] { ps };

            return SaveAndDestroyTemp(root, $"{PrefabFolder}/VFX_Trias_Umbra.prefab");
        }

        // 7. VFX_Trias_Gravis: Núcleo preto MAT_Trias_VoidCore + anel/disco inclinado girando rápido + partículas orbitais
        private static GameObject BuildGravisPrefab(Material shellMat, Material voidCoreMat, Material particleMat)
        {
            GameObject root = new GameObject("VFX_Trias_Gravis");
            SpellElementVisualBinding binding = root.AddComponent<SpellElementVisualBinding>();

            MeshRenderer coreMr = CreateNoColliderPrimitive(root.transform, "GravisVoidCore", PrimitiveType.Sphere,
                Vector3.zero, Quaternion.identity, new Vector3(0.38f, 0.38f, 0.38f), voidCoreMat);

            GameObject ringTiltHolder = new GameObject("GravisRingTilt");
            ringTiltHolder.transform.SetParent(root.transform, false);
            ringTiltHolder.transform.localRotation = Quaternion.Euler(24f, 0f, 16f);

            MeshRenderer ringMr = CreateNoColliderPrimitive(ringTiltHolder.transform, "GravisAccretionDisc", PrimitiveType.Cylinder,
                Vector3.zero, Quaternion.identity, new Vector3(1.05f, 0.025f, 1.05f), shellMat);

            binding.shellRenderers = new[] { ringMr };
            binding.coreRenderers = new[] { coreMr };
            binding.overrideCoreWithDarkVoid = true;
            binding.fastSpinTargets = new Transform[0];
            binding.counterSpinTargets = new[] { ringMr.transform };
            binding.counterSpinAxis = new Vector3(0.3f, 1f, 0.2f);

            ParticleSystem ps = AddWorldParticles(root.transform, "GravisOrbitalMotes", particleMat,
                color: new Color(0.38f, 0.28f, 1.0f, 1f),
                startSize: 0.12f, startSpeed: 0.7f, gravity: 0f,
                rateOverTime: 24f, rateOverDistance: 4.5f, shapeRadius: 0.42f);
            binding.localParticles = new[] { ps };

            return SaveAndDestroyTemp(root, $"{PrefabFolder}/VFX_Trias_Gravis.prefab");
        }

        private static Transform AttachChassisMesh(Transform parent, GameObject chassisFbx, Vector3 scale, Material shellMat, Material coreMat, out MeshRenderer shellMr, out MeshRenderer coreMr)
        {
            shellMr = null;
            coreMr = null;
            if (chassisFbx == null) return null;

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(chassisFbx, parent);
            inst.name = "SM_Trias_Chassis";
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            inst.transform.localScale = scale;

            MeshRenderer[] renderers = inst.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                MeshRenderer mr = renderers[i];
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                if (mr.gameObject.name.IndexOf("Core", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    mr.sharedMaterial = coreMat;
                    coreMr = mr;
                }
                else
                {
                    mr.sharedMaterial = shellMat;
                    shellMr = mr;
                }
            }
            return inst.transform;
        }

        private static MeshRenderer CreateNoColliderPrimitive(Transform parent, string name, PrimitiveType type, Vector3 localPos, Quaternion localRot, Vector3 localScale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;

            Collider col = go.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);

            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return mr;
        }

        private static ParticleSystem AddWorldParticles(
            Transform parent, string name, Material particleMat, Color color,
            float startSize, float startSpeed, float gravity,
            float rateOverTime, float rateOverDistance, float shapeRadius)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 0.35f;
            main.startSize = startSize;
            main.startSpeed = startSpeed;
            main.startColor = color;
            main.gravityModifier = gravity;
            main.maxParticles = 48;
            main.playOnAwake = true;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = rateOverTime;
            emission.rateOverDistance = rateOverDistance;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = shapeRadius;

            var sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            AnimationCurve curve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f));
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, curve);

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = particleMat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;

            return ps;
        }

        private static Material EnsureVoidCoreMaterial()
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(VoidCoreMatPath);
            if (mat != null) return mat;

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            mat = new Material(unlit) { name = "MAT_Trias_VoidCore" };
            mat.SetColor("_BaseColor", Color.black);
            AssetDatabase.CreateAsset(mat, VoidCoreMatPath);
            return mat;
        }

        private static Material EnsureParticleMaterial()
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(ParticleMatPath);
            if (mat != null) return mat;

            Shader particleUnlit = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Universal Render Pipeline/Unlit");
            mat = new Material(particleUnlit) { name = "MAT_Trias_Particle" };
            // Additive transparent particle
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 2f); // Additive
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)BlendMode.One);
            mat.SetInt("_ZWrite", 0);
            mat.SetColor("_BaseColor", Color.white);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;

            Texture2D softDot = AssetDatabase.GetBuiltinExtraResource<Texture2D>("Default-Particle.psd");
            if (softDot != null && mat.HasProperty("_BaseMap"))
                mat.SetTexture("_BaseMap", softDot);

            AssetDatabase.CreateAsset(mat, ParticleMatPath);
            return mat;
        }

        private static GameObject SaveAndDestroyTemp(GameObject tempRoot, string prefabPath)
        {
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(tempRoot, prefabPath);
            Object.DestroyImmediate(tempRoot);
            return saved;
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
