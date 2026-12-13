using UnityEngine;
using UnityEngine.Rendering;

namespace MagicWorld.VoxelWorld
{
    /// <summary>
    /// Configura a atmosfera URP do cenário voxel: névoa de distância harmonizada com o céu,
    /// luz ambiente Trilight para contraste nítido das faces e Directional Light solar quente.
    /// </summary>
    public sealed class VoxelAtmosphereController : MonoBehaviour
    {
        [Header("Distance Fog")]
        [SerializeField] private bool enableFog = true;
        [SerializeField] private Color fogColor = new Color(0.66f, 0.78f, 0.90f, 1f);
        [SerializeField] private float fogStartDistance = 28f;
        [SerializeField] private float fogEndDistance = 88f;

        [Header("Trilight Ambient Lighting")]
        [SerializeField] private Color skyColor = new Color(0.54f, 0.72f, 0.95f, 1f);
        [SerializeField] private Color equatorColor = new Color(0.58f, 0.62f, 0.66f, 1f);
        [SerializeField] private Color groundColor = new Color(0.20f, 0.19f, 0.22f, 1f);

        [Header("Sun Directional Light")]
        [SerializeField] private Vector3 sunEulerAngles = new Vector3(48f, -35f, 0f);
        [SerializeField] private Color sunColor = new Color(1.0f, 0.95f, 0.84f, 1f);
        [SerializeField] private float sunIntensity = 1.25f;

        private void Awake() => ApplyAtmosphere();

        public void ApplyAtmosphere()
        {
            RenderSettings.fog = enableFog;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = fogColor;
            RenderSettings.fogStartDistance = fogStartDistance;
            RenderSettings.fogEndDistance = fogEndDistance;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = skyColor;
            RenderSettings.ambientEquatorColor = equatorColor;
            RenderSettings.ambientGroundColor = groundColor;

            Light[] lights = FindObjectsByType<Light>();
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i].type != LightType.Directional) continue;
                lights[i].transform.rotation = Quaternion.Euler(sunEulerAngles);
                lights[i].color = sunColor;
                lights[i].intensity = sunIntensity;
                lights[i].shadows = LightShadows.Soft;
                lights[i].shadowStrength = 0.78f;
                break;
            }

            if (Camera.main != null)
            {
                Camera.main.backgroundColor = fogColor;
            }
        }
    }
}
