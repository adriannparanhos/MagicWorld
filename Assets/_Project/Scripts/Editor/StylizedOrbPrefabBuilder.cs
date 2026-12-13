#if UNITY_EDITOR
using System.IO;
using MagicWorld.Magic.Visuals;
using UnityEditor;
using UnityEngine;

namespace MagicWorld.EditorTools
{
    /// <summary>
    /// Monta e salva automaticamente o Prefab Hero VFX_Hero_StylizedOrb:
    /// Assets/_Project/Resources/VFX/VFX_Hero_StylizedOrb.prefab
    /// 4 camadas empilhadas: CoreGlow (Additive) + EnergyShell (Fresnel Additive) +
    /// DarkRibbons (AlphaBlend com recorte duro girando em 2 eixos) + OuterHalo (VFX_Shockwave_Ring) + OrbSparks.
    /// </summary>
    public static class StylizedOrbPrefabBuilder
    {
        private const string PrefabPath = "Assets/_Project/Resources/VFX/VFX_Hero_StylizedOrb.prefab";
        private const string MatFolder = "Assets/_Project/Materials/VFX";
        private const string RingFbx = "Assets/_Project/Models/VFX/VFX_Shockwave_Ring.fbx";

        [MenuItem("MagicWorld/VFX/Build Hero Stylized Orb Prefab")]
        public static GameObject BuildHeroPrefab()
        {
            Shader masterShader = Shader.Find("MagicWorld/AnimeVfxMaster");
            if (masterShader == null)
                throw new System.Exception("[StylizedOrbPrefabBuilder] Shader 'MagicWorld/AnimeVfxMaster' não encontrado!");

            Mesh ringMesh = LoadFirstMesh(RingFbx);
            if (ringMesh == null)
                throw new System.Exception($"[StylizedOrbPrefabBuilder] Malha '{RingFbx}' não encontrada!");

            EnsureFolder(MatFolder);
            EnsureFolder(Path.GetDirectoryName(PrefabPath));

            // 1. CoreGlow: Additive quente quase branco (queue 3000)
            Material matCore = CreateOrUpdateMat(
                masterShader, $"{MatFolder}/MAT_StylizedOrb_Core.mat",
                coreCol: new Color(1.9f, 1.75f, 2.0f, 1f),
                rimCol: new Color(1.35f, 0.72f, 2.0f, 1f),
                scrollSpeed: new Vector4(0.4f, -1.2f, -0.35f, 0.9f),
                noiseTiling: new Vector4(1.0f, 1.0f, 1.5f, 1.5f),
                noiseScale: 3.5f, erosion: 0f, sharpness: 1.0f, darkMode: 0f,
                fresnelPower: 1.8f, fresnelInt: 1.1f, centerAlpha: 0.95f, edgeFade: 0f,
                alpha: 0.94f, additive: true, renderQueue: 3000);

            // 2. EnergyShell: Additive Fresnel transparente no centro e brilhante nas bordas (queue 3001)
            Material matShell = CreateOrUpdateMat(
                masterShader, $"{MatFolder}/MAT_StylizedOrb_Shell.mat",
                coreCol: new Color(1.65f, 1.35f, 2.0f, 1f),
                rimCol: new Color(1.15f, 0.42f, 2.0f, 1f),
                scrollSpeed: new Vector4(0.85f, -1.8f, -0.65f, -2.4f),
                noiseTiling: new Vector4(1.2f, 2.2f, 2.0f, 1.4f),
                noiseScale: 4.5f, erosion: 0.12f, sharpness: 1.4f, darkMode: 0f,
                fresnelPower: 2.2f, fresnelInt: 1.75f, centerAlpha: 0.14f, edgeFade: 0f,
                alpha: 0.80f, additive: true, renderQueue: 3001);

            // 3. DarkRibbons: AlphaBlend com recorte duro (_NoiseTiling=(1.2, 5.5, 1, 1), _Erosion=0.55, DarkMode=1, queue 3002)
            Material matRibbons = CreateOrUpdateMat(
                masterShader, $"{MatFolder}/MAT_StylizedOrb_DarkRibbons.mat",
                coreCol: new Color(0.08f, 0.024f, 0.14f, 1f), // #140624 roxo quase preto
                rimCol: new Color(0.28f, 0.08f, 0.48f, 1f),
                scrollSpeed: new Vector4(1.15f, -0.45f, -0.85f, 0.35f),
                noiseTiling: new Vector4(1.2f, 5.5f, 1.0f, 1.0f),
                noiseScale: 2.2f, erosion: 0.55f, sharpness: 4.5f, darkMode: 1f,
                fresnelPower: 2.0f, fresnelInt: 0.85f, centerAlpha: 0.96f, edgeFade: 0.04f,
                alpha: 0.95f, additive: false, renderQueue: 3002);

            // 4. OuterHalo: VFX_Shockwave_Ring inclinado girando ao redor (queue 3003)
            Material matHalo = CreateOrUpdateMat(
                masterShader, $"{MatFolder}/MAT_StylizedOrb_Halo.mat",
                coreCol: new Color(1.75f, 1.45f, 2.0f, 1f),
                rimCol: new Color(1.1f, 0.35f, 1.95f, 1f),
                scrollSpeed: new Vector4(0.9f, -2.2f, -0.5f, -3.0f),
                noiseTiling: new Vector4(1.0f, 1.0f, 1.6f, 0.6f),
                noiseScale: 4.5f, erosion: 0.18f, sharpness: 2.2f, darkMode: 0f,
                fresnelPower: 1.8f, fresnelInt: 1.25f, centerAlpha: 0.82f, edgeFade: 0.04f,
                alpha: 0.82f, additive: true, renderQueue: 3003);

            // 5. OrbSparks: partículas brilhantes leves (queue 3004)
            Material matSparks = CreateOrUpdateMat(
                masterShader, $"{MatFolder}/MAT_StylizedOrb_Sparks.mat",
                coreCol: new Color(2.0f, 1.85f, 2.1f, 1f),
                rimCol: new Color(1.3f, 0.5f, 2.0f, 1f),
                scrollSpeed: new Vector4(0.2f, -1.0f, -0.2f, -1.2f),
                noiseTiling: new Vector4(1f, 1f, 1f, 1f),
                noiseScale: 3.0f, erosion: 0f, sharpness: 1.0f, darkMode: 0f,
                fresnelPower: 1.5f, fresnelInt: 1.0f, centerAlpha: 0.95f, edgeFade: 0f,
                alpha: 0.90f, additive: true, renderQueue: 3004);

            // Monta hierarquia temporária do Prefab Hero
            GameObject root = new GameObject("VFX_Hero_StylizedOrb");
            StylizedOrbController ctrl = root.AddComponent<StylizedOrbController>();

            // Camada 1: CoreGlow (scale 0.48) + PointLight controlada (<= 2.2f, range <= 7f)
            GameObject coreGo = CreateSphereLayer(root.transform, "CoreGlow", 0.48f, matCore);
            ctrl.coreGlow = coreGo.transform;
            ctrl.coreRenderer = coreGo.GetComponent<MeshRenderer>();

            GameObject lightGo = new GameObject("OrbLight");
            lightGo.transform.SetParent(root.transform, false);
            Light l = lightGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(0.58f, 0.22f, 1.0f);
            l.intensity = 2.0f;
            l.range = 6.8f;
            ctrl.orbLight = l;

            // Camada 2: EnergyShell (scale 0.82)
            GameObject shellGo = CreateSphereLayer(root.transform, "EnergyShell", 0.82f, matShell);
            ctrl.energyShell = shellGo.transform;
            ctrl.shellRenderer = shellGo.GetComponent<MeshRenderer>();

            // Camada 3: DarkRibbons (scale 1.05)
            GameObject ribbonsGo = CreateSphereLayer(root.transform, "DarkRibbons", 1.05f, matRibbons);
            ctrl.darkRibbons = ribbonsGo.transform;
            ctrl.darkRibbonsRenderer = ribbonsGo.GetComponent<MeshRenderer>();

            // Camada 4a: OuterHalo inclinado (VFX_Shockwave_Ring.fbx)
            GameObject haloPivot = new GameObject("OuterHaloPivot");
            haloPivot.transform.SetParent(root.transform, false);
            haloPivot.transform.localRotation = Quaternion.Euler(26f, 0f, -18f);

            GameObject haloGo = new GameObject("OuterHalo");
            haloGo.transform.SetParent(haloPivot.transform, false);
            float ringNorm = SpellVisualAssembler.GetNormalizedMeshScale(ringMesh, 1.55f);
            haloGo.transform.localScale = Vector3.one * ringNorm;
            haloGo.AddComponent<MeshFilter>().sharedMesh = ringMesh;
            MeshRenderer haloMr = haloGo.AddComponent<MeshRenderer>();
            haloMr.sharedMaterial = matHalo;
            haloMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            haloMr.receiveShadows = false;
            ctrl.outerHalo = haloGo.transform;
            ctrl.haloRenderer = haloMr;

            // Camada 4b: OrbSparks (ParticleSystem leve ao redor)
            GameObject sparksGo = new GameObject("OrbSparks");
            sparksGo.transform.SetParent(root.transform, false);
            ParticleSystem ps = sparksGo.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = true;
            main.loop = true;
            main.startLifetime = 0.65f;
            main.startSize = 0.065f;
            main.startSpeed = 0.95f;
            main.maxParticles = 28;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            var em = ps.emission;
            em.rateOverTime = 20f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = 0.62f;
            sh.radiusThickness = 0.25f;
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.2f),
                new Keyframe(0.25f, 1.0f),
                new Keyframe(1f, 0f)));
            ParticleSystemRenderer psr = sparksGo.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = matSparks;
            psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            psr.receiveShadows = false;
            ctrl.orbSparks = ps;

            // Salva o Prefab Hero
            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[StylizedOrbPrefabBuilder] Prefab Hero salvo com sucesso em {PrefabPath}!");
            return savedPrefab;
        }

        private static GameObject CreateSphereLayer(Transform parent, string name, float scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one * scale;
            Collider c = go.GetComponent<Collider>();
            if (c != null) Object.DestroyImmediate(c);
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        private static Material CreateOrUpdateMat(
            Shader shader, string assetPath, Color coreCol, Color rimCol,
            Vector4 scrollSpeed, Vector4 noiseTiling, float noiseScale,
            float erosion, float sharpness, float darkMode,
            float fresnelPower, float fresnelInt, float centerAlpha, float edgeFade,
            float alpha, bool additive, int renderQueue)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else
            {
                mat.shader = shader;
            }

            mat.SetColor("_CoreColor", coreCol);
            mat.SetColor("_RimColor", rimCol);
            mat.SetVector("_ScrollSpeed", scrollSpeed);
            mat.SetVector("_NoiseTiling", noiseTiling);
            mat.SetFloat("_NoiseScale", noiseScale);
            mat.SetFloat("_Erosion", erosion);
            mat.SetFloat("_ErosionSoftness", 0.065f);
            mat.SetFloat("_Sharpness", sharpness);
            mat.SetFloat("_DarkMode", darkMode);
            mat.SetFloat("_FresnelPower", fresnelPower);
            mat.SetFloat("_FresnelIntensity", fresnelInt);
            mat.SetFloat("_CenterAlpha", centerAlpha);
            mat.SetFloat("_EdgeFade", edgeFade);
            mat.SetFloat("_HdrClamp", 2.15f);
            mat.SetFloat("_Alpha", alpha);
            mat.SetFloat("_BlendMode", additive ? 0f : 1f);
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            mat.renderQueue = renderQueue;

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Mesh LoadFirstMesh(string fbxPath)
        {
            Object[] all = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            if (all == null) return null;
            for (int i = 0; i < all.Length; i++)
                if (all[i] is Mesh m) return m;
            return null;
        }

        private static void EnsureFolder(string path)
        {
            if (!string.IsNullOrEmpty(path) && !Directory.Exists(path))
                Directory.CreateDirectory(path);
        }
    }
}
#endif
