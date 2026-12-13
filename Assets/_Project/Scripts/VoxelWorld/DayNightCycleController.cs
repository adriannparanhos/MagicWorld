using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace MagicWorld.VoxelWorld
{
    /// <summary>
    /// Controla o Céu Procedural Anime e o Ciclo Dia (Penumbra Crepuscular Suave) / Noite Mágica (~4 min por ciclo).
    /// Tecla N ou F8 alterna instantaneamente entre Dia (Penumbra) e Noite Mágica para testes.
    /// Atualiza _NightGlowFactor global, Bloom do Global Volume, Directional Light, Névoa e Ambient Trilight.
    /// </summary>
    public sealed class DayNightCycleController : MonoBehaviour
    {
        public static DayNightCycleController Instance { get; private set; }

        [Header("Cycle Settings")]
        [SerializeField] private float cycleDurationSeconds = 240f;
        [Range(0f, 1f)]
        [SerializeField] private float timeOfDay = 0.22f; // 0.22 = Dia em Penumbra suave; 0.75 = Noite Mágica
        [SerializeField] private Material animeSkyMaterial;

        [Header("Twilight Penumbra Day Palette")]
        [SerializeField] private Color dayZenith = new Color(0.20f, 0.27f, 0.46f);
        [SerializeField] private Color dayHorizon = new Color(0.86f, 0.62f, 0.48f);
        [SerializeField] private Color dayFog = new Color(0.56f, 0.52f, 0.60f);
        [SerializeField] private Color daySunColor = new Color(1.0f, 0.80f, 0.60f);
        [SerializeField] private float daySunIntensity = 0.92f;

        [Header("Magical Night Palette")]
        [SerializeField] private Color nightZenith = new Color(0.03f, 0.05f, 0.14f);
        [SerializeField] private Color nightHorizon = new Color(0.08f, 0.12f, 0.28f);
        [SerializeField] private Color nightFog = new Color(0.06f, 0.09f, 0.20f);
        [SerializeField] private Color nightMoonColor = new Color(0.56f, 0.72f, 1.0f);
        [SerializeField] private float nightMoonIntensity = 0.42f;

        private static readonly int NightGlowFactorId = Shader.PropertyToID("_NightGlowFactor");
        private static readonly int ZenithColorId = Shader.PropertyToID("_ZenithColor");
        private static readonly int HorizonColorId = Shader.PropertyToID("_HorizonColor");
        private static readonly int GroundColorId = Shader.PropertyToID("_GroundColor");
        private static readonly int SunDirId = Shader.PropertyToID("_SunDirection");
        private static readonly int MoonDirId = Shader.PropertyToID("_MoonDirection");
        private static readonly int NightFactorId = Shader.PropertyToID("_NightFactor");

        private Light _mainDirectionalLight;
        private Bloom _bloomOverride;
        private float _nightFactor;

        public float TimeOfDay => timeOfDay;
        public float NightFactor => _nightFactor;
        public bool IsNight => _nightFactor >= 0.5f;
        public bool IsExternallySynced { get; set; }

        public void SetNetworkedTimeOfDay(float normalizedTime)
        {
            timeOfDay = Mathf.Repeat(normalizedTime, 1f);
            ApplyCycleState();
        }

        public event Action<float> OnNightFactorChanged;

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
            FindSceneReferences();
            ApplyCycleState();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Shader.SetGlobalFloat(NightGlowFactorId, 0f);
                Instance = null;
            }
        }

        private void Update()
        {
            if (IsExternallySynced) return;

            if (cycleDurationSeconds > 5f)
            {
                timeOfDay = (timeOfDay + Time.deltaTime / cycleDurationSeconds) % 1f;
            }

            Keyboard kb = Keyboard.current;
            if (kb != null && !IsTypingInUI())
            {
                if (kb.nKey.wasPressedThisFrame || kb.f8Key.wasPressedThisFrame)
                {
                    ToggleDayNightInstant();
                }
            }

            ApplyCycleState();
        }

        public void ToggleDayNightInstant()
        {
            timeOfDay = IsNight ? 0.22f : 0.75f;
            ApplyCycleState();
            Debug.Log($"[DayNightCycle] Alternado para: {(IsNight ? "NOITE MÁGICA" : "DIA EM PENUMBRA")}");
        }

        private void FindSceneReferences()
        {
            if (animeSkyMaterial == null)
            {
                Shader sh = Shader.Find("MagicWorld/AnimeProceduralSky");
                if (sh != null) animeSkyMaterial = new Material(sh);
            }

            if (animeSkyMaterial != null)
                RenderSettings.skybox = animeSkyMaterial;

            Light[] lights = FindObjectsByType<Light>();
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i].type == LightType.Directional)
                {
                    _mainDirectionalLight = lights[i];
                    break;
                }
            }

            Volume[] vols = FindObjectsByType<Volume>();
            for (int i = 0; i < vols.Length; i++)
            {
                if (vols[i].isGlobal && vols[i].sharedProfile != null && vols[i].sharedProfile.TryGet(out Bloom b))
                {
                    _bloomOverride = b;
                    break;
                }
            }
        }

        public void ApplyCycleState()
        {
            // Curva suave: 0.0..0.5 = Dia (Penumbra); 0.5..1.0 = Noite Mágica
            float sunAngleRad = timeOfDay * Mathf.PI * 2f;
            float sunElev = Mathf.Sin(sunAngleRad); // > 0 dia, < 0 noite
            _nightFactor = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.18f, -0.18f, sunElev));

            Shader.SetGlobalFloat(NightGlowFactorId, _nightFactor);
            OnNightFactorChanged?.Invoke(_nightFactor);

            // Direções estilizadas (sol baixo em penumbra para sombras alongadas; lua alta à noite)
            Vector3 sunDir = new Vector3(Mathf.Cos(sunAngleRad) * 0.75f, Mathf.Lerp(0.24f, -0.35f, _nightFactor), 0.62f).normalized;
            Vector3 moonDir = new Vector3(-Mathf.Cos(sunAngleRad) * 0.55f, Mathf.Lerp(-0.25f, 0.56f, _nightFactor), -0.68f).normalized;

            Color zenith = Color.Lerp(dayZenith, nightZenith, _nightFactor);
            Color horizon = Color.Lerp(dayHorizon, nightHorizon, _nightFactor);
            Color fog = Color.Lerp(dayFog, nightFog, _nightFactor);

            if (animeSkyMaterial != null)
            {
                animeSkyMaterial.SetColor(ZenithColorId, zenith);
                animeSkyMaterial.SetColor(HorizonColorId, horizon);
                animeSkyMaterial.SetColor(GroundColorId, Color.Lerp(new Color(0.16f, 0.16f, 0.24f), new Color(0.03f, 0.04f, 0.09f), _nightFactor));
                animeSkyMaterial.SetVector(SunDirId, new Vector4(sunDir.x, sunDir.y, sunDir.z, 0f));
                animeSkyMaterial.SetVector(MoonDirId, new Vector4(moonDir.x, moonDir.y, moonDir.z, 0f));
                animeSkyMaterial.SetFloat(NightFactorId, _nightFactor);
            }

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = fog;
            RenderSettings.fogStartDistance = Mathf.Lerp(48f, 34f, _nightFactor);
            RenderSettings.fogEndDistance = Mathf.Lerp(148f, 122f, _nightFactor);

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Color.Lerp(new Color(0.36f, 0.44f, 0.62f), new Color(0.12f, 0.18f, 0.36f), _nightFactor);
            RenderSettings.ambientEquatorColor = Color.Lerp(new Color(0.48f, 0.42f, 0.46f), new Color(0.10f, 0.14f, 0.26f), _nightFactor);
            RenderSettings.ambientGroundColor = Color.Lerp(new Color(0.16f, 0.15f, 0.20f), new Color(0.05f, 0.06f, 0.12f), _nightFactor);

            if (_mainDirectionalLight != null)
            {
                Vector3 activeLightDir = _nightFactor < 0.5f ? sunDir : moonDir;
                _mainDirectionalLight.transform.rotation = Quaternion.LookRotation(-activeLightDir, Vector3.up);
                _mainDirectionalLight.color = Color.Lerp(daySunColor, nightMoonColor, _nightFactor);
                _mainDirectionalLight.intensity = Mathf.Lerp(daySunIntensity, nightMoonIntensity, _nightFactor);
            }

            if (_bloomOverride != null)
            {
                _bloomOverride.intensity.value = Mathf.Lerp(0.42f, 0.80f, _nightFactor);
            }
        }

        private static bool IsTypingInUI()
        {
            if (EventSystem.current == null || EventSystem.current.currentSelectedGameObject == null) return false;
            return EventSystem.current.currentSelectedGameObject.GetComponent<InputField>() != null;
        }
    }
}
