using System.Collections;
using MagicWorld.Magic.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace MagicWorld.Magic.Visuals
{
    /// <summary>
    /// Controlador visual do chassi modular (VFX_Chassis_Trias e similares).
    /// Instancia localmente o visual específico do elemento (via SpellElementVisualBinding) em VisualRoot,
    /// aplica cores HDR com MaterialPropertyBlock (zero clonagem), executa Scale Punch + Secondary Motion
    /// e realiza dissipação suave no impacto preservando Trail e partículas em World Space.
    /// </summary>
    public sealed class ModularSpellVfxController : MonoBehaviour
    {
        // Reference Names exatos verificados em SG_ModularSpell_Shell.shadergraph, MAT_Trias_Core e shaders estilizados
        private static readonly int MainColorId = Shader.PropertyToID("_MainColor");
        private static readonly int ScrollSpeedId = Shader.PropertyToID("_ScrollSpeed");
        private static readonly int NoiseScaleId = Shader.PropertyToID("_NoiseScale");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ShadowColorId = Shader.PropertyToID("_ShadowColor");
        private static readonly int CrackColorId = Shader.PropertyToID("_CrackColor");
        private static readonly int CrackIntensityId = Shader.PropertyToID("_CrackIntensity");
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        private static readonly int HighlightColorId = Shader.PropertyToID("_HighlightColor");
        private static readonly int WobbleAmpId = Shader.PropertyToID("_WobbleAmp");
        private static readonly int AlphaId = Shader.PropertyToID("_Alpha");

        [Header("Modular Visual Root & Fallback")]
        [SerializeField] private Transform visualRoot;
        [SerializeField] private GameObject defaultFallbackVisual;

        [Header("Fallback Chassis References (Auto-Bound if Null)")]
        [SerializeField] private MeshRenderer coreRenderer;
        [SerializeField] private MeshRenderer shellRenderer;
        [SerializeField] private TrailRenderer trailRenderer;
        [SerializeField] private Light pointLight;
        [SerializeField] private Transform elementalSlot;

        [Header("Impact Fade Settings")]
        [SerializeField] private float trailFadeDelay = 0.38f;

        [Header("Anime Power Presence (Scale & Flight Mach Rings)")]
        [SerializeField] private float visualScaleMultiplier = 1.55f;
        [SerializeField] private float machRingInterval = 0.11f;

        [Header("Fallback Local Z Spin (Never Overrides Parent Forward)")]
        [SerializeField] private float axialSpinSpeed = 0f;

        private MaterialPropertyBlock _shellMpb;
        private MaterialPropertyBlock _coreMpb;
        private MaterialPropertyBlock _trailMpb;
        private ElementVisualProfile _activeProfile;
        private GameObject _activeVisualInstance;
        private GameObject _activeLensingHalo;
        private SpellElementVisualBinding _activeBinding;
        private Coroutine _punchCoroutine;
        private bool _isFadingOut;
        private float _machRingTimer;

        public Transform VisualRoot => visualRoot;
        public GameObject DefaultFallbackVisual => defaultFallbackVisual;
        public MeshRenderer CoreRenderer => coreRenderer;
        public MeshRenderer ShellRenderer => shellRenderer;
        public TrailRenderer TrailRenderer => trailRenderer;
        public Light PointLight => pointLight;
        public Transform ElementalSlot => elementalSlot;
        public ElementVisualProfile ActiveProfile => _activeProfile;
        public SpellElementVisualBinding ActiveBinding => _activeBinding;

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

        private void Awake()
        {
            AutoBindReferences();
        }

        private void Update()
        {
            if (_isFadingOut || _activeProfile == null) return;

            float dt = Time.deltaTime;

            // Anéis supersônicos (Mach Rings) rasgando o ar durante o voo
            if (Application.isPlaying && machRingInterval > 0.02f)
            {
                _machRingTimer -= dt;
                if (_machRingTimer <= 0f)
                {
                    _machRingTimer = machRingInterval;
                    Color ringCol = _activeProfile.suppressPointLight ? _activeProfile.surfaceBaseColor * 1.4f : _activeProfile.shellHdrColor * 0.85f;
                    AnimeImpactFX.SpawnFlightMachRing(transform.position, transform.forward, ringCol, visualScaleMultiplier * 0.72f);
                }
            }
            if (_activeBinding != null)
            {
                if (_activeBinding.fastSpinTargets != null && !Mathf.Approximately(_activeProfile.fastSpinSpeed, 0f))
                {
                    float fastDelta = _activeProfile.fastSpinSpeed * dt;
                    for (int i = 0; i < _activeBinding.fastSpinTargets.Length; i++)
                    {
                        Transform t = _activeBinding.fastSpinTargets[i];
                        if (t != null) t.Rotate(Vector3.forward, fastDelta, Space.Self);
                    }
                }

                if (_activeBinding.counterSpinTargets != null && !Mathf.Approximately(_activeProfile.counterSpinSpeed, 0f))
                {
                    Vector3 axis = _activeBinding.counterSpinAxis.sqrMagnitude > 0.0001f
                        ? _activeBinding.counterSpinAxis.normalized
                        : Vector3.back;
                    float counterDelta = _activeProfile.counterSpinSpeed * dt;
                    for (int i = 0; i < _activeBinding.counterSpinTargets.Length; i++)
                    {
                        Transform t = _activeBinding.counterSpinTargets[i];
                        if (t != null) t.Rotate(axis, counterDelta, Space.Self);
                    }
                }
                return;
            }

            if (!Mathf.Approximately(axialSpinSpeed, 0f))
            {
                float deltaZ = axialSpinSpeed * dt;
                if (coreRenderer != null) coreRenderer.transform.Rotate(0f, 0f, deltaZ, Space.Self);
                if (shellRenderer != null) shellRenderer.transform.Rotate(0f, 0f, deltaZ, Space.Self);
            }
        }

        public void AutoBindReferences()
        {
            if (visualRoot == null)
            {
                visualRoot = transform.Find("VisualRoot");
            }

            if (defaultFallbackVisual == null)
            {
                Transform chassisTr = transform.Find("SM_Trias_Chassis");
                if (chassisTr != null) defaultFallbackVisual = chassisTr.gameObject;
            }

            if (coreRenderer == null || shellRenderer == null)
            {
                Transform searchRoot = defaultFallbackVisual != null ? defaultFallbackVisual.transform : transform;
                MeshRenderer[] meshes = searchRoot.GetComponentsInChildren<MeshRenderer>(true);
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

        private Transform EnsureVisualRoot()
        {
            if (visualRoot == null)
            {
                visualRoot = transform.Find("VisualRoot");
                if (visualRoot == null)
                {
                    GameObject vr = new GameObject("VisualRoot");
                    vr.transform.SetParent(transform, false);
                    vr.transform.localPosition = Vector3.zero;
                    vr.transform.localRotation = Quaternion.identity;
                    vr.transform.localScale = Vector3.one;
                    visualRoot = vr.transform;
                }
            }
            return visualRoot;
        }

        public void ApplyElement(MagicElement element)
        {
            ElementVisualDatabase db = ElementVisualDatabase.Load();
            if (db == null) return;
            ElementVisualProfile profile = db.GetProfile(element);
            if (profile != null)
                ApplyElement(profile);
        }

        public void ApplyElement(ElementalFusion fusion, MagicElement fallbackElement = MagicElement.Ignis)
        {
            ElementVisualDatabase db = ElementVisualDatabase.Load();
            if (db == null) return;
            ElementVisualProfile profile = db.GetProfile(fusion, fallbackElement);
            if (profile != null)
                ApplyElement(profile);
        }

        public void ApplyElement(ResolvedElementProfile resolvedProfile)
        {
            ElementVisualDatabase db = ElementVisualDatabase.Load();
            if (db == null) return;
            ElementVisualProfile profile = db.GetProfile(resolvedProfile);
            if (profile != null)
                ApplyElement(profile);
        }

        public void ApplyElement(ElementVisualProfile profile)
        {
            if (profile == null) return;

            AutoBindReferences();
            Transform vRoot = EnsureVisualRoot();

            _activeProfile = profile;
            _isFadingOut = false;

            if (_punchCoroutine != null)
            {
                StopCoroutine(_punchCoroutine);
                _punchCoroutine = null;
            }

            if (_shellMpb == null) _shellMpb = new MaterialPropertyBlock();
            if (_coreMpb == null) _coreMpb = new MaterialPropertyBlock();
            if (_trailMpb == null) _trailMpb = new MaterialPropertyBlock();

            // Limpa qualquer visual anterior dentro de VisualRoot (suporta pooling/reuso)
            if (_activeLensingHalo != null)
            {
                EnvironmentalReactionHub.ReturnLensing(_activeLensingHalo);
                _activeLensingHalo = null;
            }
            ClearChildren(vRoot);
            _activeVisualInstance = null;
            _activeBinding = null;
            _machRingTimer = 0.04f;
            vRoot.localScale = Vector3.one * visualScaleMultiplier;

            // 1. Visual específico do elemento OU fallback padrão (SM_Trias_Chassis)
            if (profile.triasVisualPrefab != null)
            {
                if (defaultFallbackVisual != null)
                    defaultFallbackVisual.SetActive(false);

                _activeVisualInstance = Instantiate(profile.triasVisualPrefab, vRoot, false);
                _activeVisualInstance.name = profile.triasVisualPrefab.name;
                _activeVisualInstance.transform.localPosition = Vector3.zero;
                _activeVisualInstance.transform.localRotation = Quaternion.identity;

                DisableShadowsInHierarchy(_activeVisualInstance);

                _activeBinding = _activeVisualInstance.GetComponent<SpellElementVisualBinding>();
                if (_activeBinding != null)
                {
                    ApplyProfileToBinding(_activeBinding, profile);
                }
            }
            else
            {
                if (defaultFallbackVisual != null)
                    defaultFallbackVisual.SetActive(true);

                ApplyShellBlock(shellRenderer, profile);
                ApplyCoreBlock(coreRenderer, profile);
            }

            // 2. TrailRenderer (MaterialPropertyBlock + gradiente suave startColor -> endColor + cauda grossa anime)
            if (trailRenderer != null)
            {
                trailRenderer.enabled = true;
                trailRenderer.shadowCastingMode = ShadowCastingMode.Off;
                trailRenderer.receiveShadows = false;
                trailRenderer.widthMultiplier = Mathf.Max(trailRenderer.widthMultiplier, 0.65f);
                trailRenderer.time = Mathf.Max(trailRenderer.time, 0.34f);
                trailRenderer.emitting = true;
                trailRenderer.Clear();

                bool isMattePhysical = profile.suppressPointLight &&
                    (profile.shaderFamily == TriasShaderFamily.Solid || profile.shaderFamily == TriasShaderFamily.Viscous);
                Color trailHdr = isMattePhysical ? profile.surfaceBaseColor * 0.85f : profile.shellHdrColor;

                trailRenderer.GetPropertyBlock(_trailMpb);
                _trailMpb.SetColor(MainColorId, trailHdr);
                _trailMpb.SetColor(BaseColorId, trailHdr);
                _trailMpb.SetFloat(ScrollSpeedId, profile.scrollSpeed);
                _trailMpb.SetFloat(NoiseScaleId, profile.noiseScale);
                trailRenderer.SetPropertyBlock(_trailMpb);

                Color tint = isMattePhysical ? profile.surfaceBaseColor : profile.lightColor;
                Color startCol = new Color(tint.r, tint.g, tint.b, isMattePhysical ? 0.55f : 1f);
                Color endCol = new Color(tint.r, tint.g, tint.b, 0f);
                trailRenderer.startColor = startCol;
                trailRenderer.endColor = endCol;
            }

            // 3. Point Light (desativa em materiais foscos como Lama/Rocha pura para não parecer lâmpada)
            if (pointLight != null)
            {
                pointLight.enabled = !profile.suppressPointLight;
                pointLight.color = profile.lightColor;
            }

            // 4. ElementalSlot (partícula assinatura extra opcional)
            if (elementalSlot != null)
            {
                ClearChildren(elementalSlot);

                if (profile.elementalParticlePrefab != null)
                {
                    GameObject particleInst = Instantiate(profile.elementalParticlePrefab, elementalSlot, false);
                    particleInst.name = profile.elementalParticlePrefab.name;
                    particleInst.transform.localPosition = Vector3.zero;
                    particleInst.transform.localRotation = Quaternion.identity;
                    DisableShadowsInHierarchy(particleInst);
                }
            }

            // 5. Distorção Gravitacional ao vivo em voo para Gravis, Nihil, Quasar, Stella e Vacuus
            bool needsFlightLensing = profile.elementType == MagicElement.Gravis
                || profile.fusionType == ElementalFusion.Nihil
                || profile.fusionType == ElementalFusion.Quasar
                || profile.fusionType == ElementalFusion.Stella
                || profile.fusionType == ElementalFusion.Vacuus;
            if (needsFlightLensing)
            {
                _activeLensingHalo = EnvironmentalReactionHub.SpawnLensingDistortion(
                    vRoot, vRoot.position, scale: 1.85f, ringHdrColor: profile.shellHdrColor, strength: 0.085f, swirlSpeed: 5.0f, duration: 0f);
            }

            // 6. Scale Punch no Spawn (VisualRoot)
            if (Application.isPlaying && gameObject.activeInHierarchy && profile.spawnPunchDuration > 0.001f)
            {
                _punchCoroutine = StartCoroutine(SpawnPunchRoutine(vRoot, profile.spawnPunchScale, profile.spawnPunchDuration));
            }
        }

        private void ApplyProfileToBinding(SpellElementVisualBinding binding, ElementVisualProfile profile)
        {
            if (binding.shellRenderers != null)
            {
                for (int i = 0; i < binding.shellRenderers.Length; i++)
                    ApplyShellBlock(binding.shellRenderers[i], profile);
            }

            if (binding.coreRenderers != null)
            {
                for (int i = 0; i < binding.coreRenderers.Length; i++)
                {
                    MeshRenderer cr = binding.coreRenderers[i];
                    if (cr == null) continue;
                    cr.enabled = true;
                    cr.shadowCastingMode = ShadowCastingMode.Off;
                    cr.receiveShadows = false;

                    if (!binding.overrideCoreWithDarkVoid)
                        ApplyCoreBlock(cr, profile);
                }
            }

            if (binding.localParticles != null)
            {
                for (int i = 0; i < binding.localParticles.Length; i++)
                {
                    ParticleSystem ps = binding.localParticles[i];
                    if (ps == null) continue;
                    ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
                    if (psr != null)
                    {
                        psr.shadowCastingMode = ShadowCastingMode.Off;
                        psr.receiveShadows = false;
                        if (profile.particleTexture != null)
                        {
                            AnimeImpactFX.ConfigureParticleSheet(ps, profile.particleSheetTilesX, profile.particleSheetTilesY);
                            Color pCol = profile.particleAdditiveBlend ? profile.shellHdrColor * 0.7f : profile.surfaceBaseColor;
                            AnimeImpactFX.ApplyParticleVisualBlock(psr, pCol, profile.particleTexture);
                        }
                    }
                    ps.Clear(true);
                    ps.Play(true);
                }
            }
        }

        private void ApplyShellBlock(MeshRenderer mr, ElementVisualProfile profile)
        {
            if (mr == null) return;
            mr.enabled = true;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;

            mr.GetPropertyBlock(_shellMpb);
            _shellMpb.SetColor(MainColorId, profile.shellHdrColor);
            _shellMpb.SetFloat(ScrollSpeedId, profile.scrollSpeed);
            _shellMpb.SetFloat(NoiseScaleId, profile.noiseScale);

            switch (profile.shaderFamily)
            {
                case TriasShaderFamily.Solid:
                    _shellMpb.SetColor(BaseColorId, profile.surfaceBaseColor);
                    _shellMpb.SetColor(ShadowColorId, profile.surfaceShadowColor);
                    _shellMpb.SetColor(CrackColorId, profile.surfaceAccentHdrColor);
                    _shellMpb.SetFloat(CrackIntensityId, profile.crackOrWobbleIntensity);
                    _shellMpb.SetColor(RimColorId, profile.shellHdrColor * 0.35f);
                    break;

                case TriasShaderFamily.Viscous:
                    _shellMpb.SetColor(BaseColorId, profile.surfaceBaseColor);
                    _shellMpb.SetColor(ShadowColorId, profile.surfaceShadowColor);
                    _shellMpb.SetColor(HighlightColorId, profile.coreHdrColor);
                    _shellMpb.SetColor(RimColorId, profile.surfaceAccentHdrColor);
                    _shellMpb.SetFloat(WobbleAmpId, profile.crackOrWobbleIntensity);
                    break;

                case TriasShaderFamily.Crystal:
                    _shellMpb.SetColor(BaseColorId, profile.surfaceBaseColor);
                    _shellMpb.SetColor(RimColorId, profile.shellHdrColor);
                    _shellMpb.SetFloat(AlphaId, 0.78f);
                    break;
            }

            mr.SetPropertyBlock(_shellMpb);
        }

        private void ApplyCoreBlock(MeshRenderer mr, ElementVisualProfile profile)
        {
            if (mr == null) return;
            mr.enabled = true;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;

            mr.GetPropertyBlock(_coreMpb);
            _coreMpb.SetColor(BaseColorId, profile.coreHdrColor);
            mr.SetPropertyBlock(_coreMpb);
        }

        private static void DisableShadowsInHierarchy(GameObject root)
        {
            if (root == null) return;
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
        }

        private static void ClearChildren(Transform parent)
        {
            if (parent == null) return;
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                Transform child = parent.GetChild(i);
                if (child == null) continue;
                if (Application.isPlaying) Destroy(child.gameObject);
                else DestroyImmediate(child.gameObject);
            }
        }

        private IEnumerator SpawnPunchRoutine(Transform target, Vector3 startScale, float duration)
        {
            if (target == null) yield break;
            Vector3 targetScale = Vector3.one * visualScaleMultiplier;
            Vector3 punchStart = startScale * visualScaleMultiplier;
            target.localScale = punchStart;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float eased = 1f - (1f - t) * (1f - t);
                target.localScale = Vector3.LerpUnclamped(punchStart, targetScale, eased);
                yield return null;
            }
            target.localScale = targetScale;
            _punchCoroutine = null;
        }

        public void PlayImpactAndFade()
        {
            PlayImpactAndFade(transform.position);
        }

        public void PlayImpactAndFade(Vector3 impactPosition)
        {
            if (_isFadingOut) return;
            _isFadingOut = true;

            if (_punchCoroutine != null)
            {
                StopCoroutine(_punchCoroutine);
                _punchCoroutine = null;
            }

            // Desacopla do projétil pai para permitir que Trail e partículas em World Space terminem o fade suavemente
            if (transform.parent != null)
                transform.SetParent(null, worldPositionStays: true);
            transform.position = impactPosition;

            if (_activeBinding != null)
            {
                if (_activeBinding.shellRenderers != null)
                {
                    for (int i = 0; i < _activeBinding.shellRenderers.Length; i++)
                        if (_activeBinding.shellRenderers[i] != null) _activeBinding.shellRenderers[i].enabled = false;
                }
                if (_activeBinding.coreRenderers != null)
                {
                    for (int i = 0; i < _activeBinding.coreRenderers.Length; i++)
                        if (_activeBinding.coreRenderers[i] != null) _activeBinding.coreRenderers[i].enabled = false;
                }
                if (_activeBinding.localParticles != null)
                {
                    for (int i = 0; i < _activeBinding.localParticles.Length; i++)
                        if (_activeBinding.localParticles[i] != null)
                            _activeBinding.localParticles[i].Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
            }

            if (coreRenderer != null) coreRenderer.enabled = false;
            if (shellRenderer != null) shellRenderer.enabled = false;
            if (pointLight != null) pointLight.enabled = false;
            if (trailRenderer != null) trailRenderer.emitting = false;
            if (_activeLensingHalo != null)
            {
                EnvironmentalReactionHub.ReturnLensing(_activeLensingHalo);
                _activeLensingHalo = null;
            }

            // Garante parada limpa de todas as partículas (incluindo ElementalSlot) mantendo partículas vivas em World Space
            ParticleSystem[] allParticles = GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < allParticles.Length; i++)
            {
                if (allParticles[i] != null)
                    allParticles[i].Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }

            if (_activeProfile != null && _activeProfile.impactVfxPrefab != null)
            {
                GameObject impact = Instantiate(_activeProfile.impactVfxPrefab, impactPosition, Quaternion.identity);
                DisableShadowsInHierarchy(impact);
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
            yield return new WaitForSeconds(Mathf.Max(0.3f, trailFadeDelay));
            Destroy(gameObject);
        }
    }
}
