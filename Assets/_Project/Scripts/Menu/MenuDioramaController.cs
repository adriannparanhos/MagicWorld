using System.Collections.Generic;
using MagicWorld.Presentation;
using MagicWorld.Profile;
using MagicWorld.Spells.Lua;
using UnityEngine;
using UnityEngine.Rendering;

namespace MagicWorld.Menu
{
    /// <summary>
    /// Diorama 3D Voxel Anime vivo para a StartMenuScene:
    /// ilha/clareira em blocos, árvores, tochas tremeluzindo, cristais de mana ciano com luz real,
    /// monólito brilhante ao fundo, vagalumes mágicos flutuando e o Mago 3D do jogador em idle no pedestal.
    /// </summary>
    public sealed class MenuDioramaController : MonoBehaviour
    {
        [SerializeField] private Material animeSkyMaterial;

        private Shader _toonShader;
        private Transform _mageTurnTable;
        private Transform _mageVisualRoot;
        private readonly List<Transform> _fireflies = new List<Transform>();
        private readonly List<Vector3> _fireflyHomes = new List<Vector3>();
        private readonly List<Light> _flickerLights = new List<Light>();

        public Transform MageTurnTable => _mageTurnTable;

        private void Awake()
        {
            _toonShader = Shader.Find("MagicWorld/CharacterAnimeToon") ?? Shader.Find("Universal Render Pipeline/Lit");
            SetupMagicalTwilightAtmosphere();
            BuildDiorama();
        }

        private void Update()
        {
            float t = Time.time;

            // Respiração suave no mago 3D
            if (_mageVisualRoot != null)
            {
                float breath = Mathf.Sin(t * 2.2f) * 0.025f;
                _mageVisualRoot.localPosition = new Vector3(0f, breath, 0f);
            }

            // Vagalumes flutuando pela clareira
            for (int i = 0; i < _fireflies.Count; i++)
            {
                if (_fireflies[i] == null) continue;
                float phase = i * 1.13f;
                _fireflies[i].position = _fireflyHomes[i] + new Vector3(
                    Mathf.Sin(t * 1.2f + phase) * 0.8f,
                    Mathf.Sin(t * 1.9f + phase * 1.7f) * 0.4f,
                    Mathf.Cos(t * 1.1f + phase) * 0.8f);
            }

            // Cintilação quente nas tochas
            for (int i = 0; i < _flickerLights.Count; i++)
            {
                if (_flickerLights[i] == null) continue;
                _flickerLights[i].intensity = 6.2f + Mathf.PerlinNoise(t * 7f, i * 2.1f) * 1.8f;
            }
        }

        public void RefreshMagePreview(MageProfileData profile)
        {
            if (_mageVisualRoot == null) return;

            BlockyHumanoidBuilder.BuildFromProfile(
                _mageVisualRoot,
                "MenuHeroMage",
                profile ?? new MageProfileData(),
                robeColor: new Color(0.18f, 0.36f, 0.78f),
                accentColor: new Color(0.95f, 0.78f, 0.22f),
                hideHeadForFirstPerson: false,
                includeStaffInHand: true,
                rootOffsetY: 0f);
        }

        private void SetupMagicalTwilightAtmosphere()
        {
            Shader.SetGlobalFloat("_NightGlowFactor", 0.85f);

            if (animeSkyMaterial == null)
            {
                Shader skySh = Shader.Find("MagicWorld/AnimeProceduralSky");
                if (skySh != null) animeSkyMaterial = new Material(skySh);
            }

            if (animeSkyMaterial != null)
            {
                animeSkyMaterial.SetColor("_ZenithColor", new Color(0.04f, 0.07f, 0.19f));
                animeSkyMaterial.SetColor("_HorizonColor", new Color(0.24f, 0.20f, 0.38f));
                animeSkyMaterial.SetColor("_GroundColor", new Color(0.05f, 0.06f, 0.12f));
                animeSkyMaterial.SetVector("_MoonDirection", new Vector4(-0.35f, 0.48f, 0.80f, 0f));
                animeSkyMaterial.SetFloat("_NightFactor", 0.82f);
                RenderSettings.skybox = animeSkyMaterial;
            }

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.11f, 0.13f, 0.26f);
            RenderSettings.fogStartDistance = 12f;
            RenderSettings.fogEndDistance = 42f;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.24f, 0.30f, 0.52f);
            RenderSettings.ambientEquatorColor = new Color(0.22f, 0.22f, 0.34f);
            RenderSettings.ambientGroundColor = new Color(0.09f, 0.10f, 0.16f);
        }

        private void BuildDiorama()
        {
            Material grassMat = CreateMat(new Color(0.22f, 0.72f, 0.34f), Color.black);
            Material dirtMat = CreateMat(new Color(0.48f, 0.32f, 0.20f), Color.black);
            Material stoneMat = CreateMat(new Color(0.46f, 0.52f, 0.64f), Color.black);
            Material darkStoneMat = CreateMat(new Color(0.22f, 0.25f, 0.35f), Color.black);
            Material woodMat = CreateMat(new Color(0.42f, 0.26f, 0.14f), Color.black);
            Material leafMat = CreateMat(new Color(0.15f, 0.62f, 0.30f), Color.black);
            Material cyanCrystalMat = CreateMat(new Color(0.133f, 0.898f, 1.0f), new Color(0.24f, 1.35f, 1.55f));
            Material flameMat = CreateMat(new Color(1.0f, 0.58f, 0.14f), new Color(1.5f, 0.65f, 0.12f));
            Material fireflyMat = CreateMat(new Color(0.85f, 1.0f, 0.35f), new Color(1.2f, 1.5f, 0.4f));

            // 1. Ilha/clareira voxel em blocos
            for (int x = -6; x <= 6; x++)
            {
                for (int z = -5; z <= 6; z++)
                {
                    if (x * x + z * z > 42) continue;
                    CreateBlock($"Ground_{x}_{z}", transform, new Vector3(x, -0.5f, z), Vector3.one, grassMat);
                    CreateBlock($"Sub_{x}_{z}", transform, new Vector3(x, -1.5f, z), Vector3.one, dirtMat);
                }
            }

            // Pedras decorativas ao fundo
            CreateBlock("Rock1", transform, new Vector3(-3.8f, 0.6f, 3.5f), new Vector3(1.6f, 1.2f, 1.4f), stoneMat);
            CreateBlock("Rock2", transform, new Vector3(4.6f, 0.8f, 2.8f), new Vector3(1.8f, 1.6f, 1.6f), stoneMat);

            // 2. Palco / Pedestal do Mago (em destaque à direita)
            Vector3 pedestalPos = new Vector3(1.65f, 0f, 0f);
            CreateBlock("HeroPedestalBase", transform, pedestalPos + new Vector3(0f, 0.15f, 0f), new Vector3(2.2f, 0.30f, 2.2f), darkStoneMat);
            CreateBlock("HeroPedestalTop", transform, pedestalPos + new Vector3(0f, 0.36f, 0f), new Vector3(1.75f, 0.14f, 1.75f), stoneMat);
            CreateBlock("HeroPedestalRune", transform, pedestalPos + new Vector3(0f, 0.44f, 0f), new Vector3(1.45f, 0.03f, 1.45f), cyanCrystalMat);

            GameObject turnTable = new GameObject("MageTurnTable");
            turnTable.transform.SetParent(transform, false);
            turnTable.transform.position = pedestalPos + new Vector3(0f, 0.46f, 0f);
            turnTable.transform.localRotation = Quaternion.Euler(0f, 162f, 0f);
            _mageTurnTable = turnTable.transform;

            GameObject visualRoot = new GameObject("MageVisualRoot");
            visualRoot.transform.SetParent(_mageTurnTable, false);
            _mageVisualRoot = visualRoot.transform;

            // Luz suave de destaque no Mago
            SpawnLight("HeroKeyLight", pedestalPos + new Vector3(-1.2f, 2.4f, -1.8f), new Color(0.85f, 0.92f, 1.0f), 4.5f, 9f, false);

            // 3. Árvores em blocos enquadrando a clareira
            SpawnTree(new Vector3(-4.2f, 0f, 1.2f), woodMat, leafMat);
            SpawnTree(new Vector3(4.8f, 0f, 4.2f), woodMat, leafMat);
            SpawnTree(new Vector3(-2.5f, 0f, 5.4f), woodMat, leafMat);

            // 4. Tochas tremeluzindo com PointLight quente
            SpawnTorch(new Vector3(-1.6f, 0f, 1.4f), woodMat, flameMat);
            SpawnTorch(new Vector3(3.6f, 0f, -0.8f), woodMat, flameMat);

            // 5. Aglomerado de Cristais de Mana ciano com luz real
            CreateBlock("CrystalA", transform, new Vector3(3.4f, 0.55f, 1.6f), new Vector3(0.55f, 1.1f, 0.55f), cyanCrystalMat);
            CreateBlock("CrystalB", transform, new Vector3(3.9f, 0.35f, 1.3f), new Vector3(0.42f, 0.7f, 0.42f), cyanCrystalMat);
            SpawnLight("CrystalLight", new Vector3(3.6f, 1.2f, 1.4f), new Color(0.133f, 0.898f, 1.0f), 7.0f, 12f, false);

            // 6. Monólito brilhante ao fundo
            Vector3 monoPos = new Vector3(0.2f, 0f, 4.8f);
            CreateBlock("BgMonolithBase", transform, monoPos + new Vector3(0f, 0.3f, 0f), new Vector3(1.8f, 0.6f, 1.8f), darkStoneMat);
            CreateBlock("BgMonolithBody", transform, monoPos + new Vector3(0f, 2.5f, 0f), new Vector3(1.1f, 4.0f, 1.1f), darkStoneMat);
            CreateBlock("BgMonolithRune", transform, monoPos + new Vector3(0f, 2.8f, 0f), new Vector3(1.18f, 0.25f, 1.18f), cyanCrystalMat);
            SpawnLight("MonolithLight", monoPos + new Vector3(0f, 2.8f, -0.6f), new Color(0.133f, 0.898f, 1.0f), 8.0f, 15f, false);

            // 7. Vagalumes mágicos flutuando
            for (int i = 0; i < 16; i++)
            {
                Vector3 pos = new Vector3(Random.Range(-4.5f, 4.8f), Random.Range(0.9f, 3.6f), Random.Range(-2.5f, 4.5f));
                GameObject ff = CreateBlock($"MenuFirefly_{i}", transform, pos, Vector3.one * 0.11f, fireflyMat);
                _fireflies.Add(ff.transform);
                _fireflyHomes.Add(pos);
            }
        }

        private void SpawnTree(Vector3 pos, Material woodMat, Material leafMat)
        {
            CreateBlock("Trunk", transform, pos + new Vector3(0f, 1.6f, 0f), new Vector3(0.7f, 3.2f, 0.7f), woodMat);
            CreateBlock("Canopy1", transform, pos + new Vector3(0f, 3.6f, 0f), new Vector3(2.8f, 1.2f, 2.8f), leafMat);
            CreateBlock("Canopy2", transform, pos + new Vector3(0f, 4.5f, 0f), new Vector3(1.8f, 0.9f, 1.8f), leafMat);
        }

        private void SpawnTorch(Vector3 pos, Material woodMat, Material flameMat)
        {
            CreateBlock("TorchPost", transform, pos + new Vector3(0f, 0.75f, 0f), new Vector3(0.22f, 1.5f, 0.22f), woodMat);
            GameObject flame = CreateBlock("TorchFlame", transform, pos + new Vector3(0f, 1.68f, 0f), new Vector3(0.26f, 0.34f, 0.26f), flameMat);
            ProceduralShapeFactory.AttachProceduralVfx(flame, "fire", new Color(1f, 0.55f, 0.12f));
            SpawnLight("TorchLight", pos + new Vector3(0f, 1.9f, 0f), new Color(1.0f, 0.62f, 0.22f), 6.5f, 11f, flicker: true);
        }

        private void SpawnLight(string name, Vector3 pos, Color col, float intensity, float range, bool flicker)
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
            if (flicker) _flickerLights.Add(l);
        }

        private static GameObject CreateBlock(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = scale;
            Collider c = go.GetComponent<Collider>();
            if (c != null) Destroy(c);
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr != null && mat != null) mr.sharedMaterial = mat;
            return go;
        }

        private Material CreateMat(Color baseCol, Color emissCol)
        {
            Material m = new Material(_toonShader);
            m.color = baseCol;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseCol);
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", emissCol);
            return m;
        }
    }
}
