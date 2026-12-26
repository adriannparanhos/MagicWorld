using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace MagicWorld.VoxelWorld
{
    /// <summary>
    /// Bootstrap de Atmosfera Estilizada (Estilo BotW / Ghibli) para Unity 6 URP:
    /// - Skybox procedural (Custom/Environment/StylizedSky)
    /// - Luz Direcional quente (#FFF4DC, intensidade 1.35, Soft Shadows)
    /// - Iluminação Ambiente Trilight com sombras azuladas
    /// - Fog atmosférico azul-claro (#B9DCFA)
    /// - Global Volume URP (ACES Tonemapping, Bloom sutil, Color Adjustments e Vignette leve)
    /// </summary>
    public sealed class StylizedAtmosphereSetup : MonoBehaviour
    {
        public static StylizedAtmosphereSetup Instance { get; private set; }

        [Header("Directional Light")]
        [SerializeField] private Color sunLightColor = new Color(1.0f, 0.957f, 0.863f, 1f); // #FFF4DC
        [SerializeField] private float sunLightIntensity = 1.42f;

        [Header("Trilight Ambient (Cool Blue Shadows)")]
        [SerializeField] private Color ambientSkyColor = new Color(0.557f, 0.773f, 1.0f, 1f);     // #8EC5FF
        [SerializeField] private Color ambientEquatorColor = new Color(0.722f, 0.847f, 0.910f, 1f); // #B8D8E8
        [SerializeField] private Color ambientGroundColor = new Color(0.322f, 0.416f, 0.510f, 1f);  // #526A82

        [Header("Atmospheric Fog")]
        [SerializeField] private Color fogColor = new Color(0.725f, 0.863f, 0.980f, 1f); // #B9DCFA
        [SerializeField] private float fogStartDistance = 58f;
        [SerializeField] private float fogEndDistance = 280f;

        public Material ActiveSkyboxMaterial { get; private set; }
        public Volume ActiveGlobalVolume { get; private set; }
        public Light ActiveDirectionalLight { get; private set; }

        public static StylizedAtmosphereSetup EnsureApplied()
        {
            if (Instance != null)
            {
                Instance.ApplyAtmosphere();
                return Instance;
            }

            Instance = FindAnyObjectByType<StylizedAtmosphereSetup>();
            if (Instance == null)
            {
                GameObject go = new GameObject("StylizedAtmosphereSetup");
                Instance = go.AddComponent<StylizedAtmosphereSetup>();
            }
            Instance.ApplyAtmosphere();
            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void Start()
        {
            ApplyAtmosphere();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void ApplyAtmosphere()
        {
            ApplySkybox();
            ApplyDirectionalLight();
            ApplyAmbientAndFog();
            ApplyGlobalPostProcessingVolume();
        }

        private void ApplySkybox()
        {
            Shader skyShader = Shader.Find("Custom/Environment/StylizedSky");
            if (skyShader == null) return;

            if (ActiveSkyboxMaterial == null || ActiveSkyboxMaterial.shader != skyShader)
            {
                ActiveSkyboxMaterial = new Material(skyShader) { name = "MAT_StylizedSky" };
            }
            RenderSettings.skybox = ActiveSkyboxMaterial;
        }

        private void ApplyDirectionalLight()
        {
            Light dirLight = RenderSettings.sun;
            if (dirLight == null)
            {
                Light[] lights = FindObjectsByType<Light>();
                for (int i = 0; i < lights.Length; i++)
                {
                    if (lights[i] != null && lights[i].type == LightType.Directional)
                    {
                        dirLight = lights[i];
                        break;
                    }
                }
            }

            if (dirLight == null)
            {
                GameObject lightGo = new GameObject("StylizedDirectionalSun");
                dirLight = lightGo.AddComponent<Light>();
                dirLight.type = LightType.Directional;
                lightGo.transform.rotation = Quaternion.Euler(44f, -36f, 0f);
            }

            dirLight.color = sunLightColor;
            dirLight.intensity = sunLightIntensity;
            dirLight.shadows = LightShadows.Soft;
            RenderSettings.sun = dirLight;
            ActiveDirectionalLight = dirLight;
        }

        private void ApplyAmbientAndFog()
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = ambientSkyColor;
            RenderSettings.ambientEquatorColor = ambientEquatorColor;
            RenderSettings.ambientGroundColor = ambientGroundColor;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = fogColor;
            RenderSettings.fogStartDistance = fogStartDistance;
            RenderSettings.fogEndDistance = fogEndDistance;
        }

        private void ApplyGlobalPostProcessingVolume()
        {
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
                GameObject volGo = new GameObject("StylizedGlobalVolume");
                volGo.transform.SetParent(transform, false);
                globalVol = volGo.AddComponent<Volume>();
                globalVol.isGlobal = true;
                globalVol.priority = 10f;
            }

            if (globalVol.sharedProfile != null && globalVol.sharedProfile.name.IndexOf("AnimeVolume", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                ActiveGlobalVolume = globalVol;
                return;
            }

            if (globalVol.sharedProfile == null)
            {
                globalVol.profile = ScriptableObject.CreateInstance<VolumeProfile>();
            }
            VolumeProfile profile = globalVol.profile;

            if (!profile.TryGet(out Tonemapping tonemap))
                tonemap = profile.Add<Tonemapping>(true);
            tonemap.active = true;
            tonemap.mode.Override(TonemappingMode.ACES);

            if (!profile.TryGet(out Bloom bloom))
                bloom = profile.Add<Bloom>(true);
            bloom.active = true;
            bloom.threshold.Override(1.05f);
            bloom.intensity.Override(0.35f);
            bloom.scatter.Override(0.65f);

            if (!profile.TryGet(out ColorAdjustments colorAdj))
                colorAdj = profile.Add<ColorAdjustments>(true);
            colorAdj.active = true;
            colorAdj.postExposure.Override(0.10f);
            colorAdj.contrast.Override(8f);
            colorAdj.saturation.Override(14f);

            if (!profile.TryGet(out Vignette vignette))
                vignette = profile.Add<Vignette>(true);
            vignette.active = true;
            vignette.intensity.Override(0.12f);
            vignette.smoothness.Override(0.45f);

            ActiveGlobalVolume = globalVol;
        }
    }
}
