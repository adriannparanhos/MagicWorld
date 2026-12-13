using UnityEngine;

public enum ElementalAmbientEffect
{
    None = 0,
    HeatDistortion = 1,
    WaterMist = 2,
    EarthDust = 3,
    WindStreaks = 4,
    LightSparkles = 5,
    DarkDrain = 6,
    GravityPull = 7
}

[CreateAssetMenu(fileName = "NewElementVFXProfile", menuName = "MagicWorld/VFX/Element VFX Profile")]
public class ElementVFXProfile : ScriptableObject
{
    [Header("Identidade")]
    public string profileId;

    [Header("Cores do Círculo")]
    [ColorUsage(true, true)]
    public Color primaryColor = Color.white;

    [ColorUsage(true, true)]
    public Color secondaryColor = Color.white;

    [Header("Shape e Textura das Partículas")]
    public ParticleSystemRenderMode renderMode = ParticleSystemRenderMode.Mesh;
    public Mesh particleMesh;
    public Material particleMaterial;
    public Texture2D particleTexture;

    [Header("Luz Dinâmica (Ex: Fogo / Luz / Magma)")]
    public bool emitLight;
    public Color lightColor = new Color(1f, 0.5f, 0.1f);
    public float lightIntensity = 3f;
    public float lightRange = 6f;
    public bool flickerLight;

    [Header("Efeito Ambiental Secundário")]
    public ElementalAmbientEffect ambientEffect = ElementalAmbientEffect.None;
}