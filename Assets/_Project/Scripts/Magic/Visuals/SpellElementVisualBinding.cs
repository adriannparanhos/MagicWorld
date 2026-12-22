using UnityEngine;

namespace MagicWorld.Magic.Visuals
{
    /// <summary>
    /// Componente de binding desacoplado para prefabs visuais elementais de magias (ex: VFX_Trias_Ignis, VFX_Trias_Gravis).
    /// Elimina buscas frágeis por nome quando cada elemento possui geometria e movimento secundário próprios.
    /// </summary>
    public sealed class SpellElementVisualBinding : MonoBehaviour
    {
        [Header("Renderers (MaterialPropertyBlock Targets)")]
        public MeshRenderer[] shellRenderers;
        public MeshRenderer[] coreRenderers;

        [Tooltip("Se ativo, preserva o material escuro/vazio nos coreRenderers (ex: Umbra, Gravis) sem sobrescrever _BaseColor.")]
        public bool overrideCoreWithDarkVoid;

        [Header("Secondary Motion Targets")]
        public Transform[] fastSpinTargets;
        public Transform[] counterSpinTargets;
        public Vector3 counterSpinAxis = new Vector3(0f, 0f, -1f);

        [Header("World-Space Local Particles")]
        public ParticleSystem[] localParticles;
    }
}
