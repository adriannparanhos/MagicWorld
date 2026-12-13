using MagicWorld.Magic.Core;
using UnityEngine;

namespace MagicWorld.Magic.Visuals
{
    /// <summary>
    /// Manifestação física 3D cumulativa na ponta do cajado (castOrigin).
    /// Suporta até 3 camadas simultâneas (Círculo 0, 1, 2) + aura central de Fusão sem apagar os elementos anteriores,
    /// com escala compacta (0.16–0.26) para manter leitura limpa em 1ª pessoa.
    /// </summary>
    public sealed class StaffElementalManifest : MonoBehaviour
    {
        public const int MaxLayers = SpellBlueprint.MaxCircles;
        private const int SubBlockCount = 5;

        private sealed class CircleVfxSlot
        {
            public Transform Pivot;
            public GameObject Instance;
            public GameObject Prefab;
            public MagicElement Element;
            public float OrbitRadius;
            public float OrbitSpeed;
            public float PhaseOffset;
        }

        private GameObject _root;
        private readonly Transform[] _blocks = new Transform[SubBlockCount];
        private readonly Renderer[] _blockRenderers = new Renderer[SubBlockCount];
        private Material _primaryMat;
        private Material _secondaryMat;
        private LineRenderer _orbitRing;
        private Light _tipLight;
        private ParticleSystem _particles;

        private readonly CircleVfxSlot[] _circleSlots = new CircleVfxSlot[MaxLayers];
        private Transform _fusionPivot;
        private GameObject _fusionInstance;
        private GameObject _fusionPrefab;

        private MagicElement _currentElement = MagicElement.None;
        private ElementalFusion _currentFusion = ElementalFusion.None;
        private ResolvedElementProfile _profile;
        private int _activeLayerCount;
        private bool _isActive;
        private float _fadeLerp;
        private float _targetLightIntensity;

        public bool IsManifesting => _isActive;
        public int ActiveLayerCount => _activeLayerCount;
        public bool HasFusionAura => _fusionInstance != null && _fusionInstance.activeSelf;

        public static StaffElementalManifest AttachTo(Transform tipAnchor)
        {
            if (tipAnchor == null) return null;
            StaffElementalManifest existing = tipAnchor.GetComponentInChildren<StaffElementalManifest>(true);
            if (existing != null) return existing;

            GameObject go = new GameObject("StaffElementalManifest");
            go.transform.SetParent(tipAnchor, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            return go.AddComponent<StaffElementalManifest>();
        }

        private void EnsureRig()
        {
            if (_root != null) return;

            Shader meshSh = Shader.Find("MagicWorld/CharacterAnimeToon")
                ?? Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Universal Render Pipeline/Unlit");
            Shader unlitSh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            Shader particleSh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? unlitSh;

            _primaryMat = new Material(meshSh);
            _secondaryMat = new Material(meshSh);

            _root = new GameObject("ElementManifestRoot");
            _root.transform.SetParent(transform, false);

            for (int i = 0; i < SubBlockCount; i++)
            {
                GameObject c = GameObject.CreatePrimitive(PrimitiveType.Cube);
                c.name = $"ElemBlock_{i}";
                c.transform.SetParent(_root.transform, false);
                Collider col = c.GetComponent<Collider>();
                if (col != null)
                {
                    if (Application.isPlaying) Destroy(col);
                    else DestroyImmediate(col);
                }
                _blocks[i] = c.transform;
                _blockRenderers[i] = c.GetComponent<Renderer>();
                _blockRenderers[i].sharedMaterial = i == 0 ? _primaryMat : _secondaryMat;
            }

            // Pivôs para as até 3 camadas cumulativas de VFX + pivô da aura de Fusão
            for (int i = 0; i < MaxLayers; i++)
            {
                GameObject pivotGo = new GameObject($"CircleLayerPivot_{i}");
                pivotGo.transform.SetParent(_root.transform, false);
                pivotGo.transform.localPosition = new Vector3(0f, 0.02f, 0.08f);
                _circleSlots[i] = new CircleVfxSlot
                {
                    Pivot = pivotGo.transform,
                    OrbitRadius = i == 0 ? 0f : (0.045f + (i - 1) * 0.03f),
                    OrbitSpeed = (i % 2 == 0 ? 1f : -1f) * (110f + i * 45f),
                    PhaseOffset = i * (Mathf.PI * 2f / MaxLayers)
                };
            }

            GameObject fusionGo = new GameObject("FusionAuraPivot");
            fusionGo.transform.SetParent(_root.transform, false);
            fusionGo.transform.localPosition = new Vector3(0f, 0.02f, 0.08f);
            _fusionPivot = fusionGo.transform;

            // Anel orbital compacto
            GameObject ringGo = new GameObject("ElemOrbitRing");
            ringGo.transform.SetParent(_root.transform, false);
            _orbitRing = ringGo.AddComponent<LineRenderer>();
            _orbitRing.useWorldSpace = false;
            _orbitRing.loop = true;
            _orbitRing.startWidth = 0.012f;
            _orbitRing.endWidth = 0.012f;
            _orbitRing.material = new Material(unlitSh);
            const int segs = 24;
            _orbitRing.positionCount = segs;
            for (int i = 0; i < segs; i++)
            {
                float a = (360f * i / segs) * Mathf.Deg2Rad;
                _orbitRing.SetPosition(i, new Vector3(Mathf.Cos(a) * 0.13f, 0f, Mathf.Sin(a) * 0.13f));
            }

            // PointLight contida na ponta do cajado
            GameObject lightGo = new GameObject("ElemTipLight");
            lightGo.transform.SetParent(_root.transform, false);
            _tipLight = lightGo.AddComponent<Light>();
            _tipLight.type = LightType.Point;
            _tipLight.range = 3.2f;
            _tipLight.intensity = 0f;

            // Partículas URP compactas
            GameObject pGo = new GameObject("ElemParticles");
            pGo.transform.SetParent(_root.transform, false);
            _particles = pGo.AddComponent<ParticleSystem>();
            _particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = _particles.main;
            main.playOnAwake = false;
            main.loop = true;
            main.startLifetime = 0.42f;
            main.startSize = 0.032f;
            main.maxParticles = 24;
            var em = _particles.emission;
            em.rateOverTime = 16f;
            var sh = _particles.shape;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = 0.08f;
            pGo.GetComponent<ParticleSystemRenderer>().material = new Material(particleSh);

            _root.SetActive(false);
        }

        /// <summary>
        /// Exibe camadas cumulativas para todos os círculos do rascunho (1..3) + aura central de Fusão quando aplicável.
        /// </summary>
        public void ShowDraftManifest(SpellBlueprint draft, ResolvedElementProfile resolvedProfile)
        {
            EnsureRig();
            if (draft == null || draft.IsEmpty || resolvedProfile == null)
            {
                HideManifest();
                return;
            }

            ApplyBaseCoreStyling(resolvedProfile);
            UpdateCumulativeHovlLayers(draft, resolvedProfile);

            _root.SetActive(true);
            if (!_particles.isPlaying) _particles.Play();
        }

        /// <summary>
        /// Sobrecarga de compatibilidade para exibir um único perfil elemental/fusão (1 camada).
        /// </summary>
        public void ShowManifest(ResolvedElementProfile profile)
        {
            EnsureRig();
            if (profile == null)
            {
                HideManifest();
                return;
            }

            SpellBlueprint single = new SpellBlueprint();
            single.circles.Add(new MagicCircleData
            {
                element = profile.BaseElement != MagicElement.None ? profile.BaseElement : MagicElement.Ignis
            });
            ShowDraftManifest(single, profile);
        }

        private void ApplyBaseCoreStyling(ResolvedElementProfile profile)
        {
            _profile = profile;
            _currentElement = profile.BaseElement;
            _currentFusion = profile.Fusion;
            _isActive = true;

            Color primary = profile.PrimaryColor;
            Color secondary = ComputeSecondaryColor(profile);

            ApplyMaterialColor(_primaryMat, primary, profile.Fusion == ElementalFusion.Nihil ? 0.15f : 1.35f);
            ApplyMaterialColor(_secondaryMat, secondary, 1.05f);

            bool showRing = _currentElement == MagicElement.Ventus || _currentElement == MagicElement.Gravis ||
                            _currentFusion == ElementalFusion.Vortex || _currentFusion == ElementalFusion.Nihil ||
                            _currentFusion == ElementalFusion.Quasar || _currentFusion == ElementalFusion.Fulgur;
            _orbitRing.gameObject.SetActive(showRing);
            _orbitRing.startColor = profile.EmissiveColor;
            _orbitRing.endColor = secondary;

            _tipLight.color = primary;
            _targetLightIntensity = (_currentElement == MagicElement.Lux || _currentFusion == ElementalFusion.Solis) ? 1.25f : 1.05f;

            var main = _particles.main;
            main.startColor = new ParticleSystem.MinMaxGradient(primary, secondary);
            main.startSpeed = profile.PullsObjects ? -0.55f : (_currentElement == MagicElement.Umbra ? -0.25f : 0.45f);
            main.gravityModifier = _currentElement == MagicElement.Ignis ? -0.45f : (_currentElement == MagicElement.Aqua ? 0.35f : 0f);
        }

        private void UpdateCumulativeHovlLayers(SpellBlueprint draft, ResolvedElementProfile resolvedProfile)
        {
            SpellVfxLibrary lib = SpellVfxLibrary.Load();
            int circleCount = Mathf.Min(MaxLayers, draft.circles.Count);
            bool hasFusion = resolvedProfile != null && resolvedProfile.IsFusion;
            _activeLayerCount = 0;

            for (int i = 0; i < MaxLayers; i++)
            {
                CircleVfxSlot slot = _circleSlots[i];
                if (i >= circleCount)
                {
                    if (slot.Instance != null) slot.Instance.SetActive(false);
                    continue;
                }

                MagicElement elem = draft.circles[i].element != MagicElement.None
                    ? draft.circles[i].element
                    : MagicElement.Ignis;

                // Para cada círculo, usa o perfil do seu próprio elemento base (mantendo camadas distintas somadas!)
                ResolvedElementProfile layerProfile = ElementalFusionResolver.GetBaseProfile(elem);
                GameObject prefab = lib != null ? lib.GetStaffManifestPrefab(layerProfile) : null;

                // Escala compacta por camada entre 0.16 e 0.25 (menor quando há múltiplos círculos/fusão)
                float layerScale = hasFusion
                    ? Mathf.Clamp(0.16f + i * 0.025f, 0.16f, 0.22f)
                    : Mathf.Clamp(0.18f + i * 0.03f, 0.18f, 0.25f);

                if (prefab != slot.Prefab || slot.Instance == null)
                {
                    DestroyVfxSafe(slot.Instance);
                    slot.Instance = null;
                    slot.Prefab = prefab;

                    if (prefab != null)
                    {
                        slot.Instance = Instantiate(prefab, slot.Pivot, false);
                        slot.Instance.name = $"StaffLayerVfx_{i}_{elem}";
                        slot.Instance.transform.localPosition = Vector3.zero;
                        slot.Instance.transform.localRotation = Quaternion.identity;
                        VfxElementTinter.SanitizeForPvP(slot.Instance, isSurroundingPlayer: true);
                        TightenParticleBounds(slot.Instance, 0.10f);
                    }
                }

                slot.Element = elem;
                if (slot.Instance != null)
                {
                    slot.Instance.transform.localScale = Vector3.one * layerScale;
                    slot.Instance.SetActive(true);
                    VfxElementTinter.ApplyElementTint(slot.Instance, layerProfile, isSurroundingPlayer: true);
                    _activeLayerCount++;
                }
            }

            // Aura central da Fusão: soma por cima dos dois elementos base sem apagá-los
            if (hasFusion)
            {
                GameObject fusionPrefab = lib != null ? lib.GetStaffManifestPrefab(resolvedProfile) : null;
                if (fusionPrefab != _fusionPrefab || _fusionInstance == null)
                {
                    DestroyVfxSafe(_fusionInstance);
                    _fusionInstance = null;
                    _fusionPrefab = fusionPrefab;

                    if (fusionPrefab != null)
                    {
                        _fusionInstance = Instantiate(fusionPrefab, _fusionPivot, false);
                        _fusionInstance.name = $"StaffFusionAura_{resolvedProfile.Fusion}";
                        _fusionInstance.transform.localPosition = Vector3.zero;
                        _fusionInstance.transform.localRotation = Quaternion.identity;
                        VfxElementTinter.SanitizeForPvP(_fusionInstance, isSurroundingPlayer: true);
                        TightenParticleBounds(_fusionInstance, 0.12f);
                    }
                }

                if (_fusionInstance != null)
                {
                    _fusionInstance.transform.localScale = Vector3.one * 0.23f;
                    _fusionInstance.SetActive(true);
                    VfxElementTinter.ApplyElementTint(_fusionInstance, resolvedProfile, isSurroundingPlayer: true);
                }
            }
            else if (_fusionInstance != null)
            {
                _fusionInstance.SetActive(false);
            }
        }

        private static void TightenParticleBounds(GameObject vfxRoot, float maxShapeRadius)
        {
            if (vfxRoot == null) return;
            ParticleSystem[] systems = vfxRoot.GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < systems.Length; i++)
            {
                ParticleSystem ps = systems[i];
                if (ps == null) continue;
                var sh = ps.shape;
                if (sh.enabled && sh.radius > maxShapeRadius)
                    sh.radius = maxShapeRadius;
            }
        }

        public void HideManifest()
        {
            _isActive = false;
            _activeLayerCount = 0;
            if (_particles != null && _particles.isPlaying)
                _particles.Stop(true, ParticleSystemStopBehavior.StopEmitting);

            for (int i = 0; i < MaxLayers; i++)
            {
                if (_circleSlots[i] != null && _circleSlots[i].Instance != null)
                    _circleSlots[i].Instance.SetActive(false);
            }
            if (_fusionInstance != null) _fusionInstance.SetActive(false);
        }

        private void LateUpdate()
        {
            if (_root == null) return;

            float target = _isActive ? 1f : 0f;
            _fadeLerp = Mathf.MoveTowards(_fadeLerp, target, Time.deltaTime * 6.5f);

            if (_fadeLerp <= 0.001f && !_isActive)
            {
                if (_root.activeSelf) _root.SetActive(false);
                return;
            }

            _root.transform.localScale = Vector3.one * Mathf.SmoothStep(0f, 1f, _fadeLerp);
            if (_tipLight != null)
            {
                float flicker = _currentElement == MagicElement.Ignis ? (0.85f + Mathf.Sin(Time.time * 24f) * 0.15f) : 1f;
                _tipLight.intensity = _targetLightIntensity * _fadeLerp * flicker;
            }

            AnimateCumulativePivots(Time.time);
            AnimateElementBlocks(Time.time);
        }

        private void AnimateCumulativePivots(float t)
        {
            // Quando há 2+ camadas, cada elemento orbita levemente ao redor da ponta para que todos fiquem visíveis misturando-se
            bool multi = _activeLayerCount > 1;
            for (int i = 0; i < MaxLayers; i++)
            {
                CircleVfxSlot slot = _circleSlots[i];
                if (slot == null || slot.Pivot == null || slot.Instance == null || !slot.Instance.activeSelf) continue;

                float r = multi ? (0.042f + i * 0.014f) : 0f;
                float a = t * (slot.OrbitSpeed * Mathf.Deg2Rad) + slot.PhaseOffset;
                float ox = Mathf.Cos(a) * r;
                float oy = 0.02f + Mathf.Sin(a) * r * 0.7f;
                float oz = 0.08f + i * 0.015f;
                slot.Pivot.localPosition = new Vector3(ox, oy, oz);
                slot.Pivot.Rotate(Vector3.forward, slot.OrbitSpeed * 0.55f * Time.deltaTime, Space.Self);
            }

            if (_fusionPivot != null && _fusionInstance != null && _fusionInstance.activeSelf)
            {
                _fusionPivot.localPosition = new Vector3(0f, 0.02f, 0.095f);
                _fusionPivot.Rotate(Vector3.up, 95f * Time.deltaTime, Space.Self);
            }
        }

        private void AnimateElementBlocks(float t)
        {
            if (_orbitRing != null && _orbitRing.gameObject.activeSelf)
            {
                float ringSpeed = (_currentElement == MagicElement.Ventus || _currentFusion == ElementalFusion.Vortex) ? 340f : 140f;
                _orbitRing.transform.Rotate(new Vector3(32f, ringSpeed, 18f) * Time.deltaTime, Space.Self);
            }

            const float compact = 0.55f;
            switch (_currentElement)
            {
                case MagicElement.Ignis:
                    for (int i = 0; i < SubBlockCount; i++)
                    {
                        float phase = t * 9.5f + i * 1.4f;
                        float rise = (phase % 1.0f) * 0.14f;
                        float s = (i == 0 ? 0.08f : 0.05f) * (1f - rise * 2.5f);
                        float angle = i * 1.3f + t * 3f;
                        float rad = i == 0 ? 0f : 0.038f;
                        _blocks[i].localPosition = new Vector3(Mathf.Cos(angle) * rad, rise, Mathf.Sin(angle) * rad);
                        _blocks[i].localScale = Vector3.one * Mathf.Max(0.018f, s);
                        _blocks[i].localRotation = Quaternion.Euler(0f, t * 120f + i * 45f, 0f);
                    }
                    break;

                case MagicElement.Aqua:
                    _blocks[0].localPosition = Vector3.zero;
                    _blocks[0].localScale = Vector3.one * (0.08f + Mathf.Sin(t * 5f) * 0.01f);
                    for (int i = 1; i < SubBlockCount; i++)
                    {
                        float a = t * 3.4f + i * (Mathf.PI * 2f / 4f);
                        _blocks[i].localPosition = new Vector3(Mathf.Cos(a) * 0.10f, Mathf.Sin(t * 4f + i) * 0.04f, Mathf.Sin(a) * 0.10f);
                        _blocks[i].localScale = Vector3.one * 0.032f;
                    }
                    break;

                case MagicElement.Terra:
                    for (int i = 0; i < SubBlockCount; i++)
                    {
                        float a = t * 1.4f + i * (Mathf.PI * 2f / SubBlockCount);
                        _blocks[i].localPosition = new Vector3(Mathf.Cos(a) * 0.11f, Mathf.Sin(t * 2f + i) * 0.035f, Mathf.Sin(a) * 0.11f);
                        _blocks[i].localScale = new Vector3(0.05f, 0.045f, 0.05f);
                        _blocks[i].localRotation = Quaternion.Euler(t * 45f + i * 30f, t * 60f, 0f);
                    }
                    break;

                case MagicElement.Ventus:
                    for (int i = 0; i < SubBlockCount; i++)
                    {
                        float a = t * 9.0f + i * (Mathf.PI * 2f / SubBlockCount);
                        _blocks[i].localPosition = new Vector3(Mathf.Cos(a) * 0.12f, Mathf.Sin(a * 2f) * 0.035f, Mathf.Sin(a) * 0.12f);
                        _blocks[i].localScale = new Vector3(0.065f, 0.016f, 0.02f);
                        _blocks[i].localRotation = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
                    }
                    break;

                case MagicElement.Lux:
                    float p = 1f + Mathf.Sin(t * 8f) * 0.14f;
                    _blocks[0].localPosition = Vector3.zero; _blocks[0].localScale = Vector3.one * (0.08f * p);
                    _blocks[1].localPosition = Vector3.zero; _blocks[1].localScale = new Vector3(0.20f * p, 0.018f, 0.018f);
                    _blocks[2].localPosition = Vector3.zero; _blocks[2].localScale = new Vector3(0.018f, 0.20f * p, 0.018f);
                    _blocks[3].localPosition = Vector3.zero; _blocks[3].localScale = new Vector3(0.018f, 0.018f, 0.20f * p);
                    _blocks[4].localPosition = Vector3.zero; _blocks[4].localScale = Vector3.one * (0.05f * p);
                    for (int i = 0; i < SubBlockCount; i++)
                        _blocks[i].localRotation = Quaternion.Euler(t * 50f, t * 75f, 0f);
                    break;

                case MagicElement.Umbra:
                    for (int i = 0; i < SubBlockCount; i++)
                    {
                        float fall = ((t * 1.4f + i * 0.22f) % 1.0f) * 0.15f;
                        float a = t * 2.2f + i * 1.3f;
                        _blocks[i].localPosition = new Vector3(Mathf.Cos(a) * 0.07f, 0.035f - fall, Mathf.Sin(a) * 0.07f);
                        _blocks[i].localScale = Vector3.one * (0.052f * (1f - fall * 2.4f));
                        _blocks[i].localRotation = Quaternion.Euler(t * 35f, t * 55f, 0f);
                    }
                    break;

                default:
                    _blocks[0].localPosition = Vector3.zero;
                    _blocks[0].localScale = Vector3.one * (0.085f + Mathf.Sin(t * 6f) * 0.012f);
                    for (int i = 1; i < SubBlockCount; i++)
                    {
                        float pull = 1f - ((t * 1.6f + i * 0.25f) % 1.0f);
                        float a = t * 4.5f + i * (Mathf.PI * 2f / 4f);
                        _blocks[i].localPosition = new Vector3(Mathf.Cos(a) * 0.14f * pull, Mathf.Sin(a) * 0.07f * pull, Mathf.Sin(a) * 0.14f * pull);
                        _blocks[i].localScale = Vector3.one * (0.035f * pull + 0.012f) * compact;
                    }
                    break;
            }
        }

        private static void DestroyVfxSafe(GameObject go)
        {
            if (go == null) return;
            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
        }

        private static Color ComputeSecondaryColor(ResolvedElementProfile prof)
        {
            if (prof.Fusion == ElementalFusion.Nihil) return new Color(0.55f, 0.12f, 0.95f);
            if (prof.BaseElement == MagicElement.Ignis) return new Color(1.0f, 0.86f, 0.18f);
            if (prof.BaseElement == MagicElement.Aqua) return new Color(0.65f, 0.96f, 1.0f);
            if (prof.BaseElement == MagicElement.Terra) return new Color(0.45f, 0.42f, 0.38f);
            if (prof.BaseElement == MagicElement.Lux) return Color.white;
            if (prof.BaseElement == MagicElement.Umbra) return new Color(0.10f, 0.04f, 0.16f);
            return Color.Lerp(prof.PrimaryColor, Color.white, 0.35f);
        }

        private static void ApplyMaterialColor(Material m, Color col, float emissiveMult)
        {
            if (m == null) return;
            m.color = col;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
            if (m.HasProperty("_EmissionColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", col * emissiveMult);
            }
        }
    }
}
