using System.Collections.Generic;
using UnityEngine;

public class ModularVFXApplier : MonoBehaviour
{
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int MainTexId = Shader.PropertyToID("_BaseMap");

    [Header("Camadas do Círculo")]
    [SerializeField] private Renderer[] circleRenderers;

    [Header("Partículas Elementais")]
    [SerializeField] private ParticleSystem elementParticles;
    [SerializeField] private ParticleSystemRenderer elementParticleRenderer;

    [Header("Luz Dinâmica")]
    [SerializeField] private Light circlePointLight;

    [Header("Efeitos Ambientais Secundários")]
    [SerializeField] private ParticleSystem heatDistortionParticles;
    [SerializeField] private ParticleSystem waterMistParticles;
    [SerializeField] private ParticleSystem earthDustParticles;
    [SerializeField] private ParticleSystem windStreaksParticles;
    [SerializeField] private ParticleSystem lightSparklesParticles;
    [SerializeField] private ParticleSystem darkDrainParticles;
    [SerializeField] private ParticleSystem gravityPullParticles;

    private MaterialPropertyBlock circlePropertyBlock;
    private MaterialPropertyBlock particlePropertyBlock;
    private ElementVFXProfile currentProfile;
    private float baseLightIntensity;

    private void Awake()
    {
        circlePropertyBlock = new MaterialPropertyBlock();
        particlePropertyBlock = new MaterialPropertyBlock();

        if (circleRenderers == null || circleRenderers.Length == 0 || elementParticleRenderer == null)
        {
            RefreshTargets();
        }

        if (currentProfile == null)
        {
            StopAllAmbientEffects();
        }
    }

    private void Update()
    {
        UpdateLightFlicker();
    }

    public void RefreshTargets()
    {
        Renderer[] allRenderers = GetComponentsInChildren<Renderer>(true);
        List<Renderer> nonParticleRenderers = new List<Renderer>(allRenderers.Length);

        for (int i = 0; i < allRenderers.Length; i++)
        {
            Renderer currentRenderer = allRenderers[i];
            if (currentRenderer is ParticleSystemRenderer)
            {
                continue;
            }

            nonParticleRenderers.Add(currentRenderer);
        }

        circleRenderers = nonParticleRenderers.ToArray();

        ParticleSystem[] allParticles = GetComponentsInChildren<ParticleSystem>(true);
        BindAmbientParticlesByName(allParticles);

        if (elementParticles == null || IsAmbientParticleSystem(elementParticles))
        {
            elementParticles = null;
            for (int i = 0; i < allParticles.Length; i++)
            {
                if (IsAmbientParticleSystem(allParticles[i]))
                {
                    continue;
                }

                elementParticles = allParticles[i];
                break;
            }
        }

        if (elementParticles != null)
        {
            elementParticleRenderer = elementParticles.GetComponent<ParticleSystemRenderer>();
        }

        if (circlePointLight == null)
        {
            circlePointLight = GetComponentInChildren<Light>(true);
        }
    }

    private void BindAmbientParticlesByName(ParticleSystem[] allParticles)
    {
        for (int i = 0; i < allParticles.Length; i++)
        {
            ParticleSystem ps = allParticles[i];
            if (ps == null) continue;

            switch (ps.gameObject.name)
            {
                case "HeatDistortion":
                    if (heatDistortionParticles == null) heatDistortionParticles = ps;
                    break;
                case "WaterMist":
                    if (waterMistParticles == null) waterMistParticles = ps;
                    break;
                case "EarthDust":
                    if (earthDustParticles == null) earthDustParticles = ps;
                    break;
                case "WindStreaks":
                    if (windStreaksParticles == null) windStreaksParticles = ps;
                    break;
                case "LightSparkles":
                    if (lightSparklesParticles == null) lightSparklesParticles = ps;
                    break;
                case "DarkDrain":
                    if (darkDrainParticles == null) darkDrainParticles = ps;
                    break;
                case "GravityPull":
                    if (gravityPullParticles == null) gravityPullParticles = ps;
                    break;
            }
        }
    }

    private bool IsAmbientParticleSystem(ParticleSystem ps)
    {
        if (ps == null) return false;
        return ps == heatDistortionParticles
            || ps == waterMistParticles
            || ps == earthDustParticles
            || ps == windStreaksParticles
            || ps == lightSparklesParticles
            || ps == darkDrainParticles
            || ps == gravityPullParticles;
    }

    public ParticleSystem GetAmbientParticleSystem(ElementalAmbientEffect effect)
    {
        switch (effect)
        {
            case ElementalAmbientEffect.HeatDistortion: return heatDistortionParticles;
            case ElementalAmbientEffect.WaterMist:      return waterMistParticles;
            case ElementalAmbientEffect.EarthDust:      return earthDustParticles;
            case ElementalAmbientEffect.WindStreaks:    return windStreaksParticles;
            case ElementalAmbientEffect.LightSparkles:  return lightSparklesParticles;
            case ElementalAmbientEffect.DarkDrain:      return darkDrainParticles;
            case ElementalAmbientEffect.GravityPull:    return gravityPullParticles;
            default:                                    return null;
        }
    }

    public void StopAllAmbientEffects()
    {
        StopAndClear(heatDistortionParticles);
        StopAndClear(waterMistParticles);
        StopAndClear(earthDustParticles);
        StopAndClear(windStreaksParticles);
        StopAndClear(lightSparklesParticles);
        StopAndClear(darkDrainParticles);
        StopAndClear(gravityPullParticles);
    }

    private static void StopAndClear(ParticleSystem ps)
    {
        if (ps != null)
        {
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }

    public void SetEffectsActive(bool active)
    {
        if (active)
        {
            if (elementParticles != null && !elementParticles.isPlaying)
            {
                elementParticles.Play(true);
            }

            StopAllAmbientEffects();
            if (currentProfile != null)
            {
                ParticleSystem activeAmbient = GetAmbientParticleSystem(currentProfile.ambientEffect);
                if (activeAmbient != null)
                {
                    activeAmbient.Play(true);
                }
            }
        }
        else
        {
            StopAndClear(elementParticles);
            StopAllAmbientEffects();
        }
    }

    public void ApplyProfile(ElementVFXProfile profile)
    {
        if (profile == null)
        {
            return;
        }

        if (circlePropertyBlock == null)
        {
            circlePropertyBlock = new MaterialPropertyBlock();
        }

        if (particlePropertyBlock == null)
        {
            particlePropertyBlock = new MaterialPropertyBlock();
        }

        if (circleRenderers == null || circleRenderers.Length == 0 || elementParticleRenderer == null)
        {
            RefreshTargets();
        }

        currentProfile = profile;
        ApplyToCircleRenderers(profile);
        ApplyToParticles(profile);
        ApplyLightSettings(profile);
        ApplyAmbientEffect(profile);
    }

    private void ApplyToCircleRenderers(ElementVFXProfile profile)
    {
        if (circleRenderers == null)
        {
            return;
        }

        for (int i = 0; i < circleRenderers.Length; i++)
        {
            Renderer targetRenderer = circleRenderers[i];
            if (targetRenderer == null)
            {
                continue;
            }

            targetRenderer.GetPropertyBlock(circlePropertyBlock);
            circlePropertyBlock.SetColor(BaseColorId, profile.primaryColor);
            targetRenderer.SetPropertyBlock(circlePropertyBlock);
        }
    }

    private void ApplyToParticles(ElementVFXProfile profile)
    {
        if (elementParticleRenderer == null)
        {
            return;
        }

        elementParticleRenderer.renderMode = profile.renderMode;

        if (profile.renderMode == ParticleSystemRenderMode.Mesh && profile.particleMesh != null)
        {
            elementParticleRenderer.mesh = profile.particleMesh;
        }

        if (profile.particleMaterial != null)
        {
            elementParticleRenderer.sharedMaterial = profile.particleMaterial;
        }

        particlePropertyBlock.Clear();
        particlePropertyBlock.SetColor(BaseColorId, profile.secondaryColor);

        if (profile.particleTexture != null)
        {
            particlePropertyBlock.SetTexture(MainTexId, profile.particleTexture);
        }

        elementParticleRenderer.SetPropertyBlock(particlePropertyBlock);
    }

    private void ApplyLightSettings(ElementVFXProfile profile)
    {
        if (circlePointLight == null)
        {
            return;
        }

        circlePointLight.enabled = profile.emitLight;

        if (!profile.emitLight)
        {
            return;
        }

        circlePointLight.color = profile.lightColor;
        circlePointLight.intensity = profile.lightIntensity;
        circlePointLight.range = profile.lightRange;
        baseLightIntensity = profile.lightIntensity;
    }

    private void ApplyAmbientEffect(ElementVFXProfile profile)
    {
        StopAllAmbientEffects();

        ParticleSystem targetEffect = GetAmbientParticleSystem(profile.ambientEffect);
        if (targetEffect != null)
        {
            targetEffect.Play(true);
        }
    }

    private void UpdateLightFlicker()
    {
        if (currentProfile == null || !currentProfile.emitLight || !currentProfile.flickerLight || circlePointLight == null)
        {
            return;
        }

        float noise = Mathf.PerlinNoise(Time.time * 12f, 0f);
        circlePointLight.intensity = baseLightIntensity * Mathf.Lerp(0.85f, 1.15f, noise);
    }
}
