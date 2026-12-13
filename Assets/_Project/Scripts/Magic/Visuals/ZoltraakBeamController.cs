using System;
using MagicWorld.Core;
using MagicWorld.Magic.Audio;
using MagicWorld.Magic.Core;
using UnityEngine;

namespace MagicWorld.Magic.Visuals
{
    /// <summary>
    /// Controlador do Prefab Hero VFX_Hero_ZoltraakBeam (Regra dos 4 Tempos):
    /// 1) Antecipação (0.00s - 0.12s): núcleo na ponta encolhe 1.4 -> 0.2 puxando faíscas para dentro.
    /// 2) Estouro / Snap (0.12s - 0.18s): MuzzleShockwave (VFX_Shockwave_Ring) 0.15 -> 2.2 + FOV Kick + Shake.
    /// 3) Sustentação Viva (~2.8s - 3.5s): CoreBeam + OuterAuraBeam + HelixMesh esticada/girando + TravelingRings + ImpactCone/Hovl/Light.
    /// 4) Dissipação / Aftermath (últimos 0.35s): _Erosion 0 -> 1 em recortes afiados de anime + onda final de Shockwave Ring.
    /// </summary>
    public sealed class ZoltraakBeamController : MonoBehaviour
    {
        public const string ResourcePath = "VFX/VFX_Hero_ZoltraakBeam";

        [Header("Regra dos 4 Tempos (Ajuste Fino no Inspector)")]
        [SerializeField] private float anticipationDuration = 0.12f;
        [SerializeField] private float snapDuration = 0.06f;
        [SerializeField] private float sustainDuration = 2.85f;
        [SerializeField] private float dissolveDuration = 0.35f;

        [Header("Dimensões e Dinâmica")]
        [SerializeField] private float beamRadius = 0.20f;
        [SerializeField] private float scrollSpeed = 3.6f;
        [SerializeField] private float shakeIntensity = 0.15f;

        [Header("Referências do Prefab Hero (Preenchidas pelo ZoltraakPrefabBuilder)")]
        public Transform anticipationCore;
        public ParticleSystem anticipationSparks;
        public ParticleSystem muzzleShockwave;
        public LineRenderer coreBeam;
        public LineRenderer outerAuraBeam;
        public Transform helixMeshTransform;
        public MeshRenderer helixRenderer;
        public ParticleSystem travelingRings;
        public Transform impactGroup;
        public Transform impactConeTransform;
        public MeshRenderer impactConeRenderer;
        public Light impactLight;
        public Transform impactHovlAnchor;
        public ParticleSystem aftermathShockwave;

        private static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        private static readonly int ScrollSpeedId = Shader.PropertyToID("_ScrollSpeed");
        private static readonly int ErosionId = Shader.PropertyToID("_Erosion");
        private static readonly int SrcBlendId = Shader.PropertyToID("_SrcBlend");
        private static readonly int DstBlendId = Shader.PropertyToID("_DstBlend");

        private Transform _originTransform;
        private Func<Vector3> _getAimDirection;
        private ResolvedElementProfile _profile;
        private CombatantIdentity _owner;
        private SpellLoopAudioHandle _loopAudio;

        private Material _coreMatInst;
        private Material _auraMatInst;
        private Material _helixMatInst;
        private Material _coneMatInst;
        private Material _anticipationMatInst;
        private Material _muzzleMatInst;
        private Material _ringsMatInst;
        private Material _aftermathMatInst;

        private float _helixBaseLength = 1f;
        private float _helixRadialBase = 0.45f;
        private bool _helixAlongY;
        private float _coneNormScale = 1f;

        private float _elapsed;
        private bool _configured;
        private bool _externallyDriven;
        private bool _snapTriggered;
        private bool _aftermathTriggered;
        private Vector3 _lastStart;
        private Vector3 _lastEnd;
        private Vector3 _lastNormal = Vector3.up;

        public float TotalDuration => anticipationDuration + snapDuration + sustainDuration + dissolveDuration;
        public bool IsFinished => _elapsed >= TotalDuration;

        public static ZoltraakBeamController LoadPrefab()
        {
            return Resources.Load<ZoltraakBeamController>(ResourcePath);
        }

        public void Configure(
            Color coreColor,
            Color rimColor,
            float totalDuration,
            Transform originTransform,
            Func<Vector3> getAimDirection,
            ResolvedElementProfile profile = null,
            CombatantIdentity owner = null,
            bool externallyDriven = false)
        {
            _originTransform = originTransform;
            _getAimDirection = getAimDirection;
            _profile = profile;
            _owner = owner;
            _externallyDriven = externallyDriven;
            _elapsed = 0f;
            _snapTriggered = false;
            _aftermathTriggered = false;
            _configured = true;

            float minFixed = anticipationDuration + snapDuration + dissolveDuration;
            sustainDuration = Mathf.Max(0.8f, totalDuration - minFixed);

            bool isDarkCore = SpellVisualAssembler.IsDarkCoreStyle(profile, null);
            Color hdrCore = isDarkCore ? new Color(0.01f, 0.005f, 0.02f, 1f) : new Color(coreColor.r * 2.1f, coreColor.g * 2.1f, coreColor.b * 2.1f, 1f);
            Color hdrRim = new Color(rimColor.r * 1.95f, rimColor.g * 1.95f, rimColor.b * 1.95f, 1f);
            Vector4 scrollVec = new Vector4(0.35f, -scrollSpeed, -0.55f, -scrollSpeed * 1.45f);

            // Clona materiais por instância para animar _Erosion e cores sem afetar o asset base
            _coreMatInst = CloneAndTint(coreBeam, hdrCore, hdrRim, scrollVec, additive: !isDarkCore);
            _auraMatInst = CloneAndTint(outerAuraBeam, hdrRim, hdrRim, scrollVec, additive: true);
            _helixMatInst = CloneAndTint(helixRenderer, hdrRim, isDarkCore ? hdrRim : hdrCore, scrollVec, additive: true);
            _coneMatInst = CloneAndTint(impactConeRenderer, hdrRim, isDarkCore ? hdrRim : hdrCore, new Vector4(0.45f, -scrollSpeed * 1.15f, -0.4f, -scrollSpeed * 1.6f), additive: true);

            if (anticipationCore != null)
            {
                Renderer r = anticipationCore.GetComponent<Renderer>();
                _anticipationMatInst = CloneAndTint(r, hdrCore, hdrRim, scrollVec, additive: true);
            }
            if (muzzleShockwave != null)
            {
                _muzzleMatInst = CloneAndTint(muzzleShockwave.GetComponent<ParticleSystemRenderer>(), hdrRim, isDarkCore ? hdrRim : hdrCore, scrollVec, additive: true);
            }
            if (travelingRings != null)
            {
                _ringsMatInst = CloneAndTint(travelingRings.GetComponent<ParticleSystemRenderer>(), hdrRim, isDarkCore ? hdrRim : hdrCore, scrollVec, additive: true);
            }
            if (aftermathShockwave != null)
            {
                _aftermathMatInst = CloneAndTint(aftermathShockwave.GetComponent<ParticleSystemRenderer>(), hdrRim, isDarkCore ? hdrRim : hdrCore, scrollVec, additive: true);
            }

            if (anticipationSparks != null)
            {
                var main = anticipationSparks.main;
                main.startColor = new ParticleSystem.MinMaxGradient(rimColor, coreColor);
            }

            // Calcula normalização de escala das malhas do Blender
            if (helixMeshTransform != null)
            {
                MeshFilter mf = helixMeshTransform.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    Vector3 sz = mf.sharedMesh.bounds.size;
                    _helixAlongY = sz.y >= sz.z && sz.y >= sz.x;
                    _helixBaseLength = Mathf.Max(0.1f, _helixAlongY ? sz.y : Mathf.Max(sz.z, sz.x));
                    float cross = Mathf.Max(0.1f, _helixAlongY ? Mathf.Max(sz.x, sz.z) : Mathf.Max(sz.x, sz.y));
                    _helixRadialBase = (beamRadius * 3.8f) / cross;
                }
            }
            if (impactConeTransform != null)
            {
                MeshFilter mf = impactConeTransform.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                    _coneNormScale = SpellVisualAssembler.GetNormalizedMeshScale(mf.sharedMesh, 1.45f);
            }

            // Impact Light controlada (<= 2.5f)
            if (impactLight != null)
            {
                impactLight.color = rimColor;
                impactLight.intensity = 2.2f;
                impactLight.range = 7.5f;
            }

            // Instancia VFX de impacto da Hovl Studio no ImpactGroup (sanitizado sem colliders)
            if (impactHovlAnchor != null && profile != null)
            {
                SpellVfxLibrary lib = SpellVfxLibrary.Load();
                GameObject hitPrefab = lib != null ? lib.GetHitPrefab(profile) : null;
                if (hitPrefab != null)
                {
                    GameObject vfx = Instantiate(hitPrefab, impactHovlAnchor, false);
                    vfx.transform.localScale = Vector3.one * 0.68f;
                    VfxElementTinter.SanitizeForPvP(vfx);
                    VfxElementTinter.ApplyElementTint(vfx, profile);
                }
            }

            // Estado inicial: Fase 1 (Antecipação ativa, feixe ainda oculto)
            SetBeamActive(false);
            if (anticipationCore != null)
            {
                anticipationCore.gameObject.SetActive(true);
                anticipationCore.localScale = Vector3.one * 1.4f;
            }
            if (anticipationSparks != null && Application.isPlaying)
                anticipationSparks.Play();
        }

        public void BindLoopAudio(SpellLoopAudioHandle loopAudio)
        {
            _loopAudio = loopAudio;
        }

        public void UpdateBeamState(Vector3 start, Vector3 end, Vector3 hitNormal, float elapsed)
        {
            _elapsed = elapsed;
            _lastStart = start;
            _lastEnd = end;
            if (hitNormal.sqrMagnitude > 0.001f) _lastNormal = hitNormal.normalized;

            Vector3 delta = end - start;
            float dist = Mathf.Max(0.3f, delta.magnitude);
            Vector3 fwd = delta / dist;
            Quaternion beamRot = Quaternion.LookRotation(fwd, Vector3.up);

            transform.position = start;
            transform.rotation = beamRot;

            float snapStart = anticipationDuration;
            float sustainStart = anticipationDuration + snapDuration;
            float dissolveStart = anticipationDuration + snapDuration + sustainDuration;

            // ==================== FASE 1: ANTECIPAÇÃO (0.00s - 0.12s) ====================
            if (_elapsed < snapStart)
            {
                float t = Mathf.Clamp01(_elapsed / Mathf.Max(0.01f, anticipationDuration));
                if (anticipationCore != null)
                {
                    anticipationCore.gameObject.SetActive(true);
                    anticipationCore.localScale = Vector3.one * Mathf.Lerp(1.4f, 0.2f, t * t);
                    anticipationCore.Rotate(Vector3.forward, 540f * Time.deltaTime, Space.Self);
                }
                return;
            }

            // ==================== FASE 2: ESTOURO / SNAP (0.12s - 0.18s) ====================
            if (!_snapTriggered)
            {
                _snapTriggered = true;
                if (anticipationCore != null) anticipationCore.gameObject.SetActive(false);
                if (anticipationSparks != null && anticipationSparks.isPlaying)
                    anticipationSparks.Stop(true, ParticleSystemStopBehavior.StopEmitting);

                SetBeamActive(true);
                if (muzzleShockwave != null && Application.isPlaying) muzzleShockwave.Play();
                if (travelingRings != null && Application.isPlaying) travelingRings.Play();

                // Dispara FOV Kick (+5°..+6°), Camera Shake e recuo do cajado no momento exato do Snap
                if (_owner != null)
                    SpellCameraFeedback.NotifyFluxChannel(_owner, sustainDuration + dissolveDuration, _profile != null && _profile.IsFusion);
                else if (SpellCameraFeedback.LocalInstance != null)
                    SpellCameraFeedback.LocalInstance.TriggerKick(shakeIntensity, 5.2f, 0.12f);

                if (_profile != null)
                    SpellAudioLibrary.PlayImpact(_profile, start + fwd * 0.4f);
            }

            // Calcula curva de largura (Snap 0.25 -> 1.35 -> 1.0, Sustain 1.0 pulsante, Dissolve -> 0) e _Erosion (0 -> 1)
            float widthEnv = 1.0f;
            float erosion = 0.0f;

            if (_elapsed < sustainStart)
            {
                float t = Mathf.Clamp01((_elapsed - snapStart) / Mathf.Max(0.01f, snapDuration));
                widthEnv = t < 0.5f ? Mathf.Lerp(0.25f, 1.35f, t / 0.5f) : Mathf.Lerp(1.35f, 1.0f, (t - 0.5f) / 0.5f);
            }
            else if (_elapsed >= dissolveStart)
            {
                // ==================== FASE 4: DISSIPAÇÃO / AFTERMATH (últimos 0.35s) ====================
                float t = Mathf.Clamp01((_elapsed - dissolveStart) / Mathf.Max(0.01f, dissolveDuration));
                erosion = Mathf.SmoothStep(0f, 1f, t);
                widthEnv = t < 0.25f ? Mathf.Lerp(1.0f, 1.18f, t / 0.25f) : Mathf.Lerp(1.18f, 0.05f, (t - 0.25f) / 0.75f);

                if (!_aftermathTriggered)
                {
                    _aftermathTriggered = true;
                    if (travelingRings != null && travelingRings.isPlaying)
                        travelingRings.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                    if (aftermathShockwave != null)
                    {
                        aftermathShockwave.transform.position = end;
                        aftermathShockwave.transform.rotation = Quaternion.FromToRotation(Vector3.up, _lastNormal);
                        if (Application.isPlaying) aftermathShockwave.Play();
                    }
                    if (_loopAudio != null) _loopAudio.FadeOutAndStop(dissolveDuration * 0.85f);
                    if (_owner != null) SpellCameraFeedback.NotifyFluxClimax(_owner, _profile != null && _profile.IsFusion);
                }
            }

            // Aplica _Erosion nas malhas para recorte afiado de anime na Fase 4
            SetMaterialErosion(_auraMatInst, erosion);
            SetMaterialErosion(_helixMatInst, erosion);
            SetMaterialErosion(_coneMatInst, erosion);

            // ==================== FASE 3: SUSTENTAÇÃO VIVA ====================
            float pulse = 1.0f + Mathf.Sin(Time.time * 38f) * 0.14f;
            float coreW = Mathf.Max(0.005f, beamRadius * widthEnv * pulse);
            float auraW = Mathf.Max(0.01f, beamRadius * 2.65f * widthEnv * (0.94f + Mathf.Sin(Time.time * 28f + 1.1f) * 0.12f));

            UpdateLine(coreBeam, start, end, coreW);
            UpdateLine(outerAuraBeam, start, end, auraW);

            // HelixMesh esticada pelo comprimento real do raycast e girando em alta velocidade
            if (helixMeshTransform != null)
            {
                helixMeshTransform.position = Vector3.Lerp(start + fwd * 0.3f, end, 0.5f);
                Quaternion spinRot = _helixAlongY
                    ? beamRot * Quaternion.Euler(90f, 0f, 0f) * Quaternion.Euler(0f, Time.time * 740f, 0f)
                    : beamRot * Quaternion.Euler(0f, 0f, Time.time * 740f);
                helixMeshTransform.rotation = spinRot;

                float lenScale = Mathf.Max(0.25f, dist - 0.3f) / _helixBaseLength;
                float radScale = _helixRadialBase * Mathf.Clamp(widthEnv, 0.12f, 1.35f);
                helixMeshTransform.localScale = _helixAlongY
                    ? new Vector3(radScale, lenScale, radScale)
                    : new Vector3(radScale, radScale, lenScale);
            }

            // ImpactGroup posicionado no ponto exato do raycast e alinhado à normal da superfície
            if (impactGroup != null)
            {
                impactGroup.position = end;
                Quaternion surfRot = Quaternion.FromToRotation(Vector3.up, _lastNormal);
                if (impactConeTransform != null)
                {
                    impactConeTransform.rotation = surfRot * Quaternion.Euler(0f, Time.time * 580f, 0f);
                    float conePulse = (1.0f + Mathf.Sin(Time.time * 32f) * 0.18f) * Mathf.Clamp(widthEnv, 0.1f, 1.35f);
                    impactConeTransform.localScale = Vector3.one * (_coneNormScale * conePulse);
                }
                if (impactLight != null)
                {
                    impactLight.intensity = Mathf.Min(2.4f, 2.2f * (1f - erosion));
                }
            }
        }

        private void Update()
        {
            if (!_configured || _externallyDriven) return;

            _elapsed += Time.deltaTime;
            Vector3 start = _originTransform != null ? _originTransform.position : transform.position;
            Vector3 dir = _getAimDirection != null ? _getAimDirection() : transform.forward;
            if (dir.sqrMagnitude < 0.001f) dir = Vector3.forward;
            dir.Normalize();

            Vector3 end = start + dir * 32f;
            Vector3 normal = -dir;
            if (Physics.Raycast(start, dir, out RaycastHit hit, 32f, ~0, QueryTriggerInteraction.Ignore))
            {
                end = hit.point;
                normal = hit.normal;
            }

            UpdateBeamState(start, end, normal, _elapsed);

            if (IsFinished && Application.isPlaying)
                Destroy(gameObject, 0.15f);
        }

        private void SetBeamActive(bool active)
        {
            if (coreBeam != null) coreBeam.enabled = active;
            if (outerAuraBeam != null) outerAuraBeam.enabled = active;
            if (helixMeshTransform != null) helixMeshTransform.gameObject.SetActive(active);
            if (impactGroup != null) impactGroup.gameObject.SetActive(active);
        }

        private static void UpdateLine(LineRenderer lr, Vector3 start, Vector3 end, float width)
        {
            if (lr == null) return;
            const int pts = 10;
            lr.useWorldSpace = true;
            lr.positionCount = pts;
            lr.widthMultiplier = width;
            for (int i = 0; i < pts; i++)
                lr.SetPosition(i, Vector3.Lerp(start, end, (float)i / (pts - 1)));
        }

        private static Material CloneAndTint(Renderer r, Color coreHdr, Color rimHdr, Vector4 scroll, bool additive)
        {
            if (r == null || r.sharedMaterial == null) return null;
            Material inst = new Material(r.sharedMaterial);
            if (inst.HasProperty(CoreColorId)) inst.SetColor(CoreColorId, coreHdr);
            if (inst.HasProperty(RimColorId)) inst.SetColor(RimColorId, rimHdr);
            if (inst.HasProperty(ScrollSpeedId)) inst.SetVector(ScrollSpeedId, scroll);
            if (inst.HasProperty(ErosionId)) inst.SetFloat(ErosionId, 0f);
            if (inst.HasProperty(SrcBlendId)) inst.SetFloat(SrcBlendId, (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (inst.HasProperty(DstBlendId)) inst.SetFloat(DstBlendId, (float)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            r.sharedMaterial = inst;
            return inst;
        }

        private static void SetMaterialErosion(Material m, float value)
        {
            if (m != null && m.HasProperty(ErosionId))
                m.SetFloat(ErosionId, Mathf.Clamp01(value));
        }

        private void OnDestroy()
        {
            DestroyMatSafe(_coreMatInst);
            DestroyMatSafe(_auraMatInst);
            DestroyMatSafe(_helixMatInst);
            DestroyMatSafe(_coneMatInst);
            DestroyMatSafe(_anticipationMatInst);
            DestroyMatSafe(_muzzleMatInst);
            DestroyMatSafe(_ringsMatInst);
            DestroyMatSafe(_aftermathMatInst);
        }

        private static void DestroyMatSafe(Material m)
        {
            if (m == null) return;
            if (Application.isPlaying) Destroy(m);
            else DestroyImmediate(m);
        }
    }
}
