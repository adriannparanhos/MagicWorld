using System.Collections;
using MagicWorld.Magic.Core;
using UnityEngine;

namespace MagicWorld.Magic.Visuals
{
    /// <summary>
    /// Controlador visual do chassi modular (VFX_Chassis_Trias e similares).
    /// Aplica perfis ElementVisualProfile com zero alocação de material (MaterialPropertyBlock),
    /// controla partículas assinatura no ElementalSlot e faz dissipação suave do Trail no impacto.
    /// </summary>
    public sealed class ModularSpellVfxController : MonoBehaviour
    {
        // Reference Names exatos verificados em SG_ModularSpell_Shell.shadergraph e MAT_Trias_Core (URP/Unlit)
        private static readonly int MainColorId = Shader.PropertyToID("_MainColor");
        private static readonly int ScrollSpeedId = Shader.PropertyToID("_ScrollSpeed");
        private static readonly int NoiseScaleId = Shader.PropertyToID("_NoiseScale");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [Header("Chassis References (Auto-Bound if Null)")]
        [SerializeField] private MeshRenderer coreRenderer;
        [SerializeField] private MeshRenderer shellRenderer;
        [SerializeField] private TrailRenderer trailRenderer;
        [SerializeField] private Light pointLight;
        [SerializeField] private Transform elementalSlot;

        [Header("Impact Fade Settings")]
        [SerializeField] private float trailFadeDelay = 0.3f;

        [Header("Optional Local Z Spin (Never Overrides Parent Forward)")]
        [SerializeField] private float axialSpinSpeed = 0f;

        /// <summary>
        /// Calcula Quaternion.LookRotation seguro para qualquer direção 3D (incluindo vertical pura para cima/baixo).
        /// </summary>
        public static Quaternion ComputeSafeLookRotation(Vector3 direction)
        {
            if (direction.sqrMagnitude <= 0.0001f)
                return Quaternion.identity;

            Vector3 fwd = direction.normalized;
            Vector3 up = Mathf.Abs(Vector3.Dot(fwd, Vector3.up)) > 0.995f ? Vector3.forward : Vector3.up;
            return Quaternion.LookRotation(fwd, up);
        }

        private MaterialPropertyBlock _shellMpb;
        private MaterialPropertyBlock _coreMpb;
        private MaterialPropertyBlock _trailMpb;
        private ElementVisualProfile _activeProfile;
        private bool _isFadingOut;

        public MeshRenderer CoreRenderer => coreRenderer;
        public MeshRenderer ShellRenderer => shellRenderer;
        public TrailRenderer TrailRenderer => trailRenderer;
        public Light PointLight => pointLight;
        public Transform ElementalSlot => elementalSlot;
        public ElementVisualProfile ActiveProfile => _activeProfile;

        private void Awake()
        {
            AutoBindReferences();
        }

        private void Update()
        {
            if (_isFadingOut || Mathf.Approximately(axialSpinSpeed, 0f)) return;
            float deltaZ = axialSpinSpeed * Time.deltaTime;
            if (coreRenderer != null) coreRenderer.transform.Rotate(0f, 0f, deltaZ, Space.Self);
            if (shellRenderer != null) shellRenderer.transform.Rotate(0f, 0f, deltaZ, Space.Self);
        }

        public void AutoBindReferences()
        {
            if (coreRenderer == null || shellRenderer == null)
            {
                MeshRenderer[] meshes = GetComponentsInChildren<MeshRenderer>(true);
                for (int i = 0; i < meshes.Length; i++)
                {
                    MeshRenderer mr = meshes[i];
                    if (mr == null) continue;
                    string n = mr.gameObject.name;
                    if (coreRenderer == null && (n.Equals("SM_Trias_Core", System.StringComparison.OrdinalIgnoreCase) || n.IndexOf("Core", System.StringComparison.OrdinalIgnoreCase) >= 0))
                        coreRenderer = mr;
                    else if (shellRenderer == null && (n.Equals("SM_Trias_Shell", System.StringComparison.OrdinalIgnoreCase) || n.IndexOf("Shell", System.StringComparison.OrdinalIgnoreCase) >= 0))
                        shellRenderer = mr;
                }
            }

            if (trailRenderer == null)
            {
                Transform trailTr = transform.Find("Trail");
                if (trailTr != null) trailRenderer = trailTr.GetComponent<TrailRenderer>();
                if (trailRenderer == null) trailRenderer = GetComponentInChildren<TrailRenderer>(true);
            }

            if (pointLight == null)
            {
                Transform lightTr = transform.Find("Light/Point Light");
                if (lightTr != null) pointLight = lightTr.GetComponent<Light>();
                if (pointLight == null) pointLight = GetComponentInChildren<Light>(true);
            }

            if (elementalSlot == null)
            {
                elementalSlot = transform.Find("ElementalSlot");
                if (elementalSlot == null)
                {
                    Transform[] all = GetComponentsInChildren<Transform>(true);
                    for (int i = 0; i < all.Length; i++)
                    {
                        if (all[i] != null && all[i].name.Equals("ElementalSlot", System.StringComparison.OrdinalIgnoreCase))
                        {
                            elementalSlot = all[i];
                            break;
                        }
                    }
                }
            }
        }

        public void ApplyElement(MagicElement element)
        {
            ElementVisualDatabase db = ElementVisualDatabase.Load();
            if (db == null) return;
            ElementVisualProfile profile = db.GetProfile(element);
            if (profile != null)
                ApplyElement(profile);
        }

        public void ApplyElement(ElementVisualProfile profile)
        {
            if (profile == null) return;

            AutoBindReferences();
            _activeProfile = profile;
            _isFadingOut = false;

            if (_shellMpb == null) _shellMpb = new MaterialPropertyBlock();
            if (_coreMpb == null) _coreMpb = new MaterialPropertyBlock();
            if (_trailMpb == null) _trailMpb = new MaterialPropertyBlock();

            // 1. Shell (SG_ModularSpell_Shell): _MainColor, _ScrollSpeed, _NoiseScale via MaterialPropertyBlock
            if (shellRenderer != null)
            {
                shellRenderer.enabled = true;
                shellRenderer.GetPropertyBlock(_shellMpb);
                _shellMpb.SetColor(MainColorId, profile.shellHdrColor);
                _shellMpb.SetFloat(ScrollSpeedId, profile.scrollSpeed);
                _shellMpb.SetFloat(NoiseScaleId, profile.noiseScale);
                shellRenderer.SetPropertyBlock(_shellMpb);
            }

            // 2. Core (URP/Unlit): _BaseColor via MaterialPropertyBlock
            if (coreRenderer != null)
            {
                coreRenderer.enabled = true;
                coreRenderer.GetPropertyBlock(_coreMpb);
                _coreMpb.SetColor(BaseColorId, profile.coreHdrColor);
                coreRenderer.SetPropertyBlock(_coreMpb);
            }

            // 3. Trail: _MainColor + parâmetros via MaterialPropertyBlock + gradiente suave startColor -> endColor
            if (trailRenderer != null)
            {
                trailRenderer.enabled = true;
                trailRenderer.emitting = true;
                trailRenderer.Clear();

                trailRenderer.GetPropertyBlock(_trailMpb);
                _trailMpb.SetColor(MainColorId, profile.shellHdrColor);
                _trailMpb.SetColor(BaseColorId, profile.shellHdrColor);
                _trailMpb.SetFloat(ScrollSpeedId, profile.scrollSpeed);
                _trailMpb.SetFloat(NoiseScaleId, profile.noiseScale);
                trailRenderer.SetPropertyBlock(_trailMpb);

                Color startCol = new Color(profile.lightColor.r, profile.lightColor.g, profile.lightColor.b, 1f);
                Color endCol = new Color(profile.lightColor.r, profile.lightColor.g, profile.lightColor.b, 0f);
                trailRenderer.startColor = startCol;
                trailRenderer.endColor = endCol;
            }

            // 4. Point Light
            if (pointLight != null)
            {
                pointLight.enabled = true;
                pointLight.color = profile.lightColor;
            }

            // 5. ElementalSlot: limpa filhos antigos (pooling-safe) e instancia partícula assinatura se existir
            if (elementalSlot != null)
            {
                for (int i = elementalSlot.childCount - 1; i >= 0; i--)
                {
                    Transform child = elementalSlot.GetChild(i);
                    if (child == null) continue;
                    if (Application.isPlaying) Destroy(child.gameObject);
                    else DestroyImmediate(child.gameObject);
                }

                if (profile.elementalParticlePrefab != null)
                {
                    GameObject particleInst = Instantiate(profile.elementalParticlePrefab, elementalSlot, false);
                    particleInst.name = profile.elementalParticlePrefab.name;
                    particleInst.transform.localPosition = Vector3.zero;
                    particleInst.transform.localRotation = Quaternion.identity;
                }
            }
        }

        public void PlayImpactAndFade()
        {
            PlayImpactAndFade(transform.position);
        }

        public void PlayImpactAndFade(Vector3 impactPosition)
        {
            if (_isFadingOut) return;
            _isFadingOut = true;

            // Desacopla do projétil pai para permitir que o Trail suma suavemente mesmo após o projétil ser destruído
            if (transform.parent != null)
                transform.SetParent(null, worldPositionStays: true);
            transform.position = impactPosition;

            if (coreRenderer != null) coreRenderer.enabled = false;
            if (shellRenderer != null) shellRenderer.enabled = false;
            if (pointLight != null) pointLight.enabled = false;
            if (trailRenderer != null) trailRenderer.emitting = false;

            ParticleSystem[] particles = GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < particles.Length; i++)
            {
                if (particles[i] != null)
                    particles[i].Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }

            if (_activeProfile != null && _activeProfile.impactVfxPrefab != null)
            {
                GameObject impact = Instantiate(_activeProfile.impactVfxPrefab, impactPosition, Quaternion.identity);
                if (Application.isPlaying) Destroy(impact, 3.0f);
            }

            if (Application.isPlaying && gameObject.activeInHierarchy)
            {
                StartCoroutine(FadeAndDestroyRoutine());
            }
            else
            {
                Destroy(gameObject);
            }
        }

        private IEnumerator FadeAndDestroyRoutine()
        {
            yield return new WaitForSeconds(Mathf.Max(0.05f, trailFadeDelay));
            Destroy(gameObject);
        }
    }
}
