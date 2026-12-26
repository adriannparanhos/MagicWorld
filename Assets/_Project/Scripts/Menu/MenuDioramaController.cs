using System.Collections.Generic;
using MagicWorld.Presentation;
using MagicWorld.Profile;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace MagicWorld.Menu
{
    /// <summary>
    /// Diorama 3D Estilizado de Santuário Arcano para a StartMenuScene:
    /// - ZERO blocos ou árvores estilo Minecraft!
    /// - Usa os prefabs modelados no Blender (árvores místicas, arcos/pilares rúnicos com Poly Haven PBR, cristais suaves)
    /// - Iluminação 3-pontos cinematográfica na maga (Key quente + Fill azul-céu + Rim dourado suave)
    /// - Global Volume calibrado (Bloom Threshold >= 1.15, Intensity <= 0.35, ACES Tonemapping) sem estourar brilho!
    /// </summary>
    public sealed class MenuDioramaController : MonoBehaviour
    {
        [SerializeField] private Material animeSkyMaterial;

        private Transform _mageTurnTable;
        private Transform _mageVisualRoot;
        private readonly List<Transform> _fireflies = new List<Transform>();
        private readonly List<Vector3> _fireflyHomes = new List<Vector3>();
        private Transform _floorCircleTransform;

        public Transform MageTurnTable => _mageTurnTable;

        private void Awake()
        {
            SetupSanctuaryAtmosphere();
            CalibrateMenuVolumeAndLights();
            BuildStylizedSanctuaryDiorama();
        }

        private void Update()
        {
            float t = Time.time;

            if (_floorCircleTransform != null)
                _floorCircleTransform.Rotate(0f, 12f * Time.deltaTime, 0f, Space.Self);

            for (int i = 0; i < _fireflies.Count; i++)
            {
                if (_fireflies[i] == null) continue;
                float phase = i * 1.17f;
                _fireflies[i].position = _fireflyHomes[i] + new Vector3(
                    Mathf.Sin(t * 0.9f + phase) * 0.65f,
                    Mathf.Sin(t * 1.4f + phase * 1.5f) * 0.28f,
                    Mathf.Cos(t * 0.85f + phase) * 0.65f);
            }
        }

        public void RefreshMagePreview(MageProfileData profile)
        {
            if (_mageVisualRoot == null) return;

            BlockyHumanoidBuilder.BuildFromProfile(
                _mageVisualRoot,
                "MenuHeroMage",
                profile ?? new MageProfileData(),
                robeColor: new Color(0.16f, 0.24f, 0.58f),
                accentColor: new Color(0.95f, 0.78f, 0.28f),
                hideHeadForFirstPerson: false,
                includeStaffInHand: true,
                rootOffsetY: 0f);
        }

        private void SetupSanctuaryAtmosphere()
        {
            // Mantém emissão de runas bem controlada para nunca estourar a maga no menu
            Shader.SetGlobalFloat("_NightGlowFactor", 0.10f);

            Shader skySh = Shader.Find("Custom/Environment/StylizedSky") ?? Shader.Find("MagicWorld/AnimeProceduralSky");
            if (animeSkyMaterial == null && skySh != null)
                animeSkyMaterial = new Material(skySh) { name = "MAT_MenuSanctuarySky" };

            if (animeSkyMaterial != null)
            {
                if (animeSkyMaterial.HasProperty("_ZenithColor"))
                    animeSkyMaterial.SetColor("_ZenithColor", new Color(0.18f, 0.34f, 0.62f));
                if (animeSkyMaterial.HasProperty("_HorizonColor"))
                    animeSkyMaterial.SetColor("_HorizonColor", new Color(0.68f, 0.78f, 0.90f));
                if (animeSkyMaterial.HasProperty("_GroundColor"))
                    animeSkyMaterial.SetColor("_GroundColor", new Color(0.18f, 0.24f, 0.28f));
                if (animeSkyMaterial.HasProperty("_NightFactor"))
                    animeSkyMaterial.SetFloat("_NightFactor", 0.18f);
                RenderSettings.skybox = animeSkyMaterial;
            }

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.56f, 0.70f, 0.84f);
            RenderSettings.fogStartDistance = 16f;
            RenderSettings.fogEndDistance = 68f;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.46f, 0.62f, 0.86f);
            RenderSettings.ambientEquatorColor = new Color(0.54f, 0.60f, 0.68f);
            RenderSettings.ambientGroundColor = new Color(0.24f, 0.28f, 0.34f);
        }

        private void CalibrateMenuVolumeAndLights()
        {
            // Desativa quaisquer luzes antigas estouradas da cena antes de criar a iluminação 3-pontos limpa
            Light[] existingLights = FindObjectsByType<Light>();
            for (int i = 0; i < existingLights.Length; i++)
            {
                if (existingLights[i] == null) continue;
                if (existingLights[i].type == LightType.Directional)
                {
                    existingLights[i].color = new Color(1.0f, 0.94f, 0.84f);
                    existingLights[i].intensity = 1.15f;
                    existingLights[i].transform.rotation = Quaternion.Euler(36f, -32f, 0f);
                    existingLights[i].shadows = LightShadows.Soft;
                    RenderSettings.sun = existingLights[i];
                }
            }

            // Calibra o Global Volume (Threshold >= 1.25, Intensity <= 0.35 -> ZERO Bloom estourado!)
            Volume globalVol = null;
            Volume[] vols = FindObjectsByType<Volume>();
            for (int i = 0; i < vols.Length; i++)
            {
                if (vols[i] != null && vols[i].isGlobal)
                {
                    globalVol = vols[i];
                    break;
                }
            }
            if (globalVol == null)
            {
                GameObject vGo = new GameObject("MenuSanctuaryVolume");
                vGo.transform.SetParent(transform, false);
                globalVol = vGo.AddComponent<Volume>();
                globalVol.isGlobal = true;
                globalVol.priority = 20f;
            }
            if (globalVol.sharedProfile == null)
                globalVol.profile = ScriptableObject.CreateInstance<VolumeProfile>();

            VolumeProfile prof = globalVol.profile;
            if (!prof.TryGet(out Tonemapping tm)) tm = prof.Add<Tonemapping>(true);
            tm.active = true;
            tm.mode.Override(TonemappingMode.ACES);

            if (!prof.TryGet(out Bloom bl)) bl = prof.Add<Bloom>(true);
            bl.active = true;
            bl.threshold.Override(1.25f);
            bl.intensity.Override(0.32f);
            bl.scatter.Override(0.55f);

            if (!prof.TryGet(out ColorAdjustments ca)) ca = prof.Add<ColorAdjustments>(true);
            ca.active = true;
            ca.postExposure.Override(0.04f);
            ca.contrast.Override(6f);
            ca.saturation.Override(10f);
        }

        private void BuildStylizedSanctuaryDiorama()
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            Material stoneMat = LoadOrCreateEnvMat("Assets/_Project/Materials/Environment/MAT_ArcaneRuin_Stone.mat", urpLit, new Color(0.52f, 0.56f, 0.60f), 0.22f);
            Material meadowMat = LoadOrCreateEnvMat("Assets/_Project/Materials/Environment/MAT_FloatingIsland_Grass.mat", urpLit, new Color(0.28f, 0.56f, 0.24f), 0.14f);
            Material darkTrimMat = CreateSimpleLitMat(urpLit, new Color(0.22f, 0.25f, 0.34f), 0.32f);
            Material goldTrimMat = CreateSimpleLitMat(urpLit, new Color(0.76f, 0.62f, 0.28f), 0.58f);

            // 1. Terreno suave circular de prado estilizado (ZERO blocos de Minecraft!)
            CreateCylinder("SanctuaryMeadowBase", transform, new Vector3(0.5f, -0.45f, 4.0f), new Vector3(34f, 0.45f, 34f), meadowMat);
            CreateCylinder("SanctuaryStonePlaza", transform, new Vector3(1.65f, -0.04f, 0.5f), new Vector3(9.5f, 0.08f, 9.5f), stoneMat);

            // 2. Pedestal circular esculpido em degraus suaves (sem superfície branca estourando bloom!)
            Vector3 pedestalPos = new Vector3(1.65f, 0f, 0f);
            CreateCylinder("PedestalTier1", transform, pedestalPos + new Vector3(0f, 0.08f, 0f), new Vector3(2.85f, 0.08f, 2.85f), darkTrimMat);
            CreateCylinder("PedestalTier2", transform, pedestalPos + new Vector3(0f, 0.20f, 0f), new Vector3(2.30f, 0.07f, 2.30f), stoneMat);
            CreateCylinder("PedestalGoldRing", transform, pedestalPos + new Vector3(0f, 0.275f, 0f), new Vector3(2.12f, 0.015f, 2.12f), goldTrimMat);

            // Sutil círculo rúnico de chão com baixa intensidade (NUNCA estoura bloom!)
            GameObject floorCircle = MagicWorld.Magic.Visuals.LuminousAoECircleBuilder.CreateGroundMagicCircle(
                transform, "MenuPedestalSubtleCircle", radius: 1.38f,
                elementColor: new Color(0.32f, 0.72f, 0.95f, 1f), out _, intensity: 0.72f);
            floorCircle.transform.position = pedestalPos + new Vector3(0f, 0.27f, 0f);
            _floorCircleTransform = floorCircle.transform;

            GameObject turnTable = new GameObject("MageTurnTable");
            turnTable.transform.SetParent(transform, false);
            turnTable.transform.position = pedestalPos + new Vector3(0f, 0.29f, 0f);
            turnTable.transform.localRotation = Quaternion.Euler(0f, 165f, 0f);
            _mageTurnTable = turnTable.transform;

            GameObject visualRoot = new GameObject("MageVisualRoot");
            visualRoot.transform.SetParent(_mageTurnTable, false);
            _mageVisualRoot = visualRoot.transform;

            // 3. Iluminação 3-Pontos limpa na Maga (Key quente + Fill azul-céu + Rim dourado suave)
            SpawnPointLight("MageKeyLight", pedestalPos + new Vector3(-1.8f, 2.3f, -2.4f), new Color(1.0f, 0.95f, 0.88f), 2.1f, 8.5f);
            SpawnPointLight("MageFillLight", pedestalPos + new Vector3(2.6f, 1.8f, -1.6f), new Color(0.72f, 0.86f, 1.0f), 1.15f, 8.5f);
            SpawnPointLight("MageRimLight", pedestalPos + new Vector3(0.4f, 2.5f, 2.2f), new Color(1.0f, 0.88f, 0.66f), 1.45f, 7.5f);

            // 4. Cenário de Santuário Natural (Polytope Nature Free + Ruínas Arcanas — zero árvores/blocos amadores!)
            SpawnEnvPrefab("Environment/PF_ArcaneRuin_Arch", new Vector3(1.8f, -0.05f, 8.2f), Quaternion.Euler(0f, 14f, 0f), 0.78f);
            SpawnEnvPrefab("Environment/NatureFree/PT_Menhir_Rock_02", new Vector3(-2.6f, -0.05f, 5.4f), Quaternion.Euler(0f, 25f, 0f), 0.92f);
            SpawnEnvPrefab("Environment/NatureFree/PT_Generic_Rock_01", new Vector3(5.6f, -0.05f, 4.4f), Quaternion.Euler(0f, -35f, 0f), 1.05f);
            SpawnEnvPrefab("Environment/NatureFree/PT_Fruit_Tree_01_green", new Vector3(-5.8f, -0.05f, 6.2f), Quaternion.Euler(0f, 42f, 0f), 0.92f);
            SpawnEnvPrefab("Environment/NatureFree/PT_Pine_Tree_03_green", new Vector3(6.8f, -0.05f, 7.6f), Quaternion.Euler(0f, -60f, 0f), 0.96f);
            SpawnEnvPrefab("Environment/NatureFree/PT_Fruit_Tree_01_plums", new Vector3(0.4f, -0.05f, 14.5f), Quaternion.Euler(0f, 110f, 0f), 1.08f);
            SpawnEnvPrefab("Environment/NatureFree/PT_Pine_Tree_03_green", new Vector3(-8.8f, -0.05f, 13.0f), Quaternion.Euler(0f, 15f, 0f), 1.12f);
            SpawnEnvPrefab("Environment/NatureFree/PT_Generic_Shrub_01_green", new Vector3(-1.8f, -0.04f, 3.6f), Quaternion.Euler(0f, 30f, 0f), 0.85f);
            SpawnEnvPrefab("Environment/NatureFree/PT_Generic_Shrub_01_green", new Vector3(4.9f, -0.04f, 3.2f), Quaternion.Euler(0f, -45f, 0f), 0.90f);
            SpawnEnvPrefab("Environment/NatureFree/PT_Poppy_02", new Vector3(-0.6f, -0.02f, 2.8f), Quaternion.Euler(0f, 20f, 0f), 1.25f);
            SpawnEnvPrefab("Environment/NatureFree/PT_Poppy_02", new Vector3(3.8f, -0.02f, 2.4f), Quaternion.Euler(0f, 120f, 0f), 1.35f);
            SpawnEnvPrefab("Environment/NatureFree/PT_Caesars_Mushroom_01", new Vector3(-2.1f, -0.02f, 4.4f), Quaternion.Euler(0f, 65f, 0f), 1.0f);
            SpawnEnvPrefab("Environment/PF_FloatingIsland", new Vector3(-8.5f, 8.5f, 22.0f), Quaternion.Euler(0f, 18f, 0f), 0.55f);
            SpawnEnvPrefab("Environment/PF_FloatingIsland", new Vector3(12.5f, 10.2f, 26.0f), Quaternion.Euler(0f, -28f, 0f), 0.62f);

            // 5. Partículas sutis de pólen/vagalumes dourados (LDR controlado, sem quadrados gigantes)
            Material moteMat = CreateSimpleLitMat(urpLit, new Color(1.0f, 0.90f, 0.56f), 0.2f);
            moteMat.EnableKeyword("_EMISSION");
            moteMat.SetColor("_EmissionColor", new Color(0.95f, 0.80f, 0.42f));
            for (int i = 0; i < 12; i++)
            {
                Vector3 pos = new Vector3(Random.Range(-3.5f, 5.5f), Random.Range(0.7f, 3.2f), Random.Range(-1.2f, 5.5f));
                GameObject mote = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                mote.name = $"SanctuaryMote_{i}";
                Destroy(mote.GetComponent<Collider>());
                mote.transform.SetParent(transform, false);
                mote.transform.position = pos;
                mote.transform.localScale = Vector3.one * 0.045f;
                MeshRenderer mr = mote.GetComponent<MeshRenderer>();
                mr.sharedMaterial = moteMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                _fireflies.Add(mote.transform);
                _fireflyHomes.Add(pos);
            }
        }

        private void SpawnEnvPrefab(string resPath, Vector3 pos, Quaternion rot, float scale)
        {
            GameObject prefab = Resources.Load<GameObject>(resPath);
            if (prefab == null) return;
            GameObject inst = Instantiate(prefab, transform, false);
            inst.transform.position = pos;
            inst.transform.rotation = rot;
            inst.transform.localScale = Vector3.one * scale;
            // Remove Destructible / Colliders desnecessários no diorama de menu
            foreach (Collider c in inst.GetComponentsInChildren<Collider>(true)) Destroy(c);
            foreach (MonoBehaviour mb in inst.GetComponentsInChildren<MonoBehaviour>(true)) Destroy(mb);
        }

        private void SpawnPointLight(string name, Vector3 pos, Color col, float intensity, float range)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.position = pos;
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = col;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
        }

        private static GameObject CreateCylinder(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = scale;
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr != null && mat != null) mr.sharedMaterial = mat;
            return go;
        }

        private static Material LoadOrCreateEnvMat(string assetPath, Shader fallbackSh, Color fallbackCol, float smoothness)
        {
            // Carrega do prefab em Resources caso exista para usar o material PBR Poly Haven real em runtime
            if (assetPath.Contains("ArcaneRuin_Stone"))
            {
                GameObject pf = Resources.Load<GameObject>("Environment/PF_ArcaneRuin_Pillar");
                if (pf != null)
                {
                    Renderer r = pf.GetComponentInChildren<Renderer>();
                    if (r != null && r.sharedMaterial != null) return r.sharedMaterial;
                }
            }
            if (assetPath.Contains("FloatingIsland_Grass"))
            {
                GameObject pf = Resources.Load<GameObject>("Environment/PF_FloatingIsland");
                if (pf != null)
                {
                    foreach (Renderer r in pf.GetComponentsInChildren<Renderer>())
                    {
                        foreach (Material m in r.sharedMaterials)
                            if (m != null && m.name.Contains("Grass")) return m;
                    }
                }
            }
            return CreateSimpleLitMat(fallbackSh, fallbackCol, smoothness);
        }

        private static Material CreateSimpleLitMat(Shader sh, Color baseCol, float smoothness)
        {
            Material m = new Material(sh);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseCol);
            else m.color = baseCol;
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            return m;
        }
    }
}
