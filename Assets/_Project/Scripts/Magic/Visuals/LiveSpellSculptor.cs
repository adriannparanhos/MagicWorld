using System.Collections.Generic;
using Fusion;
using MagicWorld.Magic.Audio;
using MagicWorld.Magic.Core;
using MagicWorld.Networking;
using UnityEngine;

namespace MagicWorld.Magic.Visuals
{
    /// <summary>
    /// Moldagem Física 3D em Tempo Real ancorada ao NetworkMagePlayer e sincronizada via Photon Fusion 2.
    /// Desenha proceduralmente Orbis / Trias / Penta / Quadra, até 3 círculos concêntricos/interligados,
    /// setas direcionais (Vor/Retro/Sinis/Dex), anel contínuo (Clavis) vs quebrado (Porta),
    /// círculo fantasma de localização (Surgo/Cado/Procul/Post) e partículas elementais com HDR Bloom.
    /// </summary>
    public sealed class LiveSpellSculptor : NetworkBehaviour
    {
        private const int MaxRings = 3;

        private NetworkMagePlayer _magePlayer;
        private GameObject _sculptRoot;
        private GameObject _ghostRoot;
        private readonly List<LineRenderer> _ringRenderers = new List<LineRenderer>();
        private readonly List<LineRenderer> _linkRenderers = new List<LineRenderer>();
        private readonly List<LineRenderer> _outerArcRenderers = new List<LineRenderer>();
        private LineRenderer _directionArrowRenderer;
        private GameObject _ghostLuminousCircle;
        private ParticleSystem _elementParticles;
        private StaffElementalManifest _staffManifest;
        private Material _lineMaterial;
        private GameObject _magicCircleInstance;
        private ModularVFXApplier _magicCircleApplier;

        private SpellBlueprint _activeDraft;
        private ResolvedElementProfile _activeProfile;
        private bool _isVisible;
        private int _lastCircleCount;
        private int _lastElementSignature;

        public bool IsSculpting => _isVisible && _activeDraft != null;
        public SpellBlueprint ActiveDraft => _activeDraft;
        public StaffElementalManifest StaffManifest => _staffManifest;
        public GameObject MagicCircleInstance => _magicCircleInstance;
        public ModularVFXApplier MagicCircleApplier => _magicCircleApplier;

        private void Awake()
        {
            _magePlayer = GetComponent<NetworkMagePlayer>();
            EnsureVisualRig();
            SetVisible(false);
        }

        public void SetDraftLocal(SpellBlueprint draft)
        {
            if (draft == null || draft.IsEmpty)
            {
                ClearSculptLocal();
                return;
            }

            NetworkSpellBlueprint netBp = draft.ToNetworkStruct();
            if (Object != null && Object.IsValid && NetworkAuthorityContext.IsOnline)
            {
                if (HasStateAuthority)
                    RPC_BroadcastDraft(netBp);
                else if (Object.HasInputAuthority)
                    RPC_SubmitDraftToHost(netBp);
            }
            else
            {
                ApplyDraftLocally(draft);
            }
        }

        public void ClearSculptLocal()
        {
            NetworkSpellBlueprint empty = default;
            if (Object != null && Object.IsValid && NetworkAuthorityContext.IsOnline)
            {
                if (HasStateAuthority)
                    RPC_BroadcastDraft(empty);
                else if (Object.HasInputAuthority)
                    RPC_SubmitDraftToHost(empty);
            }
            else
            {
                ApplyDraftLocally(null);
            }
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        private void RPC_SubmitDraftToHost(NetworkSpellBlueprint netBp)
        {
            if (!HasStateAuthority) return;
            RPC_BroadcastDraft(netBp);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_BroadcastDraft(NetworkSpellBlueprint netBp)
        {
            if (!netBp.IsValid)
                ApplyDraftLocally(null);
            else
                ApplyDraftLocally(netBp.ToBlueprint());
        }

        public void ApplyDraftLocally(SpellBlueprint draft)
        {
            EnsureVisualRig();
            if (draft == null || draft.IsEmpty)
            {
                _activeDraft = null;
                _activeProfile = null;
                _lastCircleCount = 0;
                _lastElementSignature = 0;
                SetVisible(false);
                if (_staffManifest != null) _staffManifest.HideManifest();
                return;
            }

            _activeDraft = draft.Clone();
            _activeDraft.Sanitize();
            _activeProfile = ElementalFusionResolver.Resolve(_activeDraft);

            int newCircleCount = _activeDraft.circles.Count;
            int newElemSig = ComputeElementSignature(_activeDraft);
            bool shouldPlayAudio = (newCircleCount > _lastCircleCount) || (newElemSig != _lastElementSignature);
            _lastCircleCount = newCircleCount;
            _lastElementSignature = newElemSig;

            RebuildGeometry();
            UpdateModularMagicCircle(_activeDraft, _activeProfile);
            UpdateParticles(_activeProfile);
            UpdateStaffManifest(_activeDraft, _activeProfile);
            SetVisible(true);

            if (shouldPlayAudio)
            {
                Vector3 soundPos = _magePlayer != null && _magePlayer.ActiveStaffTip != null
                    ? _magePlayer.ActiveStaffTip.position
                    : transform.position + Vector3.up * 1.4f;
                SpellAudioLibrary.PlayElementOrCircleAdded(soundPos, newCircleCount, _activeProfile.IsFusion);
            }
        }

        private static int ComputeElementSignature(SpellBlueprint draft)
        {
            int hash = 17;
            for (int i = 0; i < draft.circles.Count; i++)
                hash = hash * 31 + (int)draft.circles[i].element;
            return hash;
        }

        private void UpdateStaffManifest(SpellBlueprint draft, ResolvedElementProfile profile)
        {
            Transform desiredAnchor = _magePlayer != null && _magePlayer.ActiveStaffTip != null
                ? _magePlayer.ActiveStaffTip
                : transform;
            if (_staffManifest == null)
            {
                _staffManifest = StaffElementalManifest.AttachTo(desiredAnchor);
            }
            else if (_staffManifest.transform.parent != desiredAnchor)
            {
                _staffManifest.transform.SetParent(desiredAnchor, false);
                _staffManifest.transform.localPosition = Vector3.zero;
                _staffManifest.transform.localRotation = Quaternion.identity;
            }
            if (_staffManifest != null) _staffManifest.ShowDraftManifest(draft, profile);
        }

        private void UpdateModularMagicCircle(SpellBlueprint draft, ResolvedElementProfile profile)
        {
            if (_magicCircleInstance == null || _magicCircleApplier == null || draft == null || profile == null) return;

            bool verticalPlane = draft.PrimaryCircle != null && draft.PrimaryCircle.shape == InvocationShape.Trias;
            int circleCount = Mathf.Max(1, draft.circles.Count);

            _magicCircleInstance.transform.localPosition = Vector3.zero;
            _magicCircleInstance.transform.localRotation = verticalPlane
                ? Quaternion.identity
                : Quaternion.Euler(90f, 0f, 0f);
            float targetScale = verticalPlane
                ? 0.95f + (circleCount - 1) * 0.25f
                : 1.85f + (circleCount - 1) * 0.35f;
            _magicCircleInstance.transform.localScale = Vector3.one * targetScale;

            ElementVFXProfile vfxProfile = SpellVfxLibrary.Load()?.GetModularElementProfile(profile);
            if (vfxProfile != null)
            {
                _magicCircleApplier.ApplyProfile(vfxProfile);
            }
        }

        private void SetVisible(bool visible)
        {
            _isVisible = visible;
            if (_sculptRoot != null) _sculptRoot.SetActive(visible);
            if (_ghostRoot != null) _ghostRoot.SetActive(visible && NeedsGhostProjection());
            if (_elementParticles != null)
            {
                bool useLegacyParticles = _magicCircleInstance == null;
                if (visible && useLegacyParticles && !_elementParticles.isPlaying) _elementParticles.Play();
                else if ((!visible || !useLegacyParticles) && _elementParticles.isPlaying) _elementParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            if (_magicCircleApplier != null)
            {
                _magicCircleApplier.SetEffectsActive(visible);
            }
        }

        private bool NeedsGhostProjection()
        {
            if (_activeDraft == null || _activeDraft.PrimaryCircle == null) return false;
            return _activeDraft.PrimaryCircle.location != CastLocation.Locus;
        }

        private void LateUpdate()
        {
            if (!_isVisible || _activeDraft == null || _sculptRoot == null) return;

            MagicCircleData primary = _activeDraft.PrimaryCircle;
            Transform anchor = transform;
            Vector3 forward = _magePlayer != null && _magePlayer.PlayerCamera != null
                ? _magePlayer.PlayerCamera.transform.forward
                : transform.forward;
            Vector3 flatFwd = new Vector3(forward.x, 0f, forward.z);
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = transform.forward;
            flatFwd.Normalize();

            // Posiciona a raiz de moldagem conforme a Forma principal (ancorado na ponta da varinha em 1ª e 3ª pessoa!)
            if (primary.shape == InvocationShape.Trias)
            {
                bool isTp = _magePlayer != null && _magePlayer.IsThirdPersonCamera;
                Transform activeTip = _magePlayer != null ? _magePlayer.ActiveStaffTip : null;
                if (isTp)
                {
                    Vector3 tip = activeTip != null
                        ? activeTip.position
                        : anchor.position + Vector3.up * 1.25f + anchor.right * 0.42f + flatFwd * 0.95f;
                    _sculptRoot.transform.position = tip + forward * 0.32f;
                    _sculptRoot.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
                }
                else
                {
                    Transform camTr = _magePlayer != null && _magePlayer.PlayerCamera != null
                        ? _magePlayer.PlayerCamera.transform
                        : transform;
                    Vector3 tip = activeTip != null
                        ? activeTip.position
                        : anchor.position + Vector3.up * 1.40f + forward * 0.9f;
                    _sculptRoot.transform.position = tip + forward * 0.34f + camTr.right * 0.08f - camTr.up * 0.04f;
                    _sculptRoot.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
                }

                // Mantém o StaffElementalManifest acompanhando a ponta ativa ao alternar 1ª <-> 3ª pessoa
                if (_staffManifest != null && activeTip != null && _staffManifest.transform.parent != activeTip)
                {
                    _staffManifest.transform.SetParent(activeTip, false);
                    _staffManifest.transform.localPosition = Vector3.zero;
                    _staffManifest.transform.localRotation = Quaternion.identity;
                }
            }
            else if (primary.shape == InvocationShape.Penta)
            {
                _sculptRoot.transform.position = anchor.position + Vector3.up * 0.10f;
                _sculptRoot.transform.rotation = Quaternion.LookRotation(flatFwd, Vector3.up);
            }
            else
            {
                // Orbis & Quadra ao redor do mago (abaixo da linha dos olhos)
                _sculptRoot.transform.position = anchor.position + Vector3.up * 0.85f;
                _sculptRoot.transform.rotation = Quaternion.LookRotation(flatFwd, Vector3.up);
            }

            // Rotação suave dos círculos em sentidos opostos
            for (int i = 0; i < _ringRenderers.Count; i++)
            {
                if (!_ringRenderers[i].gameObject.activeSelf) continue;
                float spinDir = (i % 2 == 0) ? 1f : -1f;
                float speed = 38f + i * 24f;
                Vector3 axis = primary.shape == InvocationShape.Trias ? Vector3.forward : Vector3.up;
                _ringRenderers[i].transform.Rotate(axis, spinDir * speed * Time.deltaTime, Space.Self);
            }

            // Pulso nos arcos externos quando Porta (aberto/armadilha)
            float pulse = _activeDraft.outerTrigger == OuterRingTrigger.Porta
                ? 1.0f + Mathf.Sin(Time.time * 7.5f) * 0.08f
                : 1.0f;
            for (int i = 0; i < _outerArcRenderers.Count; i++)
            {
                if (!_outerArcRenderers[i].gameObject.activeSelf) continue;
                _outerArcRenderers[i].transform.localScale = Vector3.one * pulse;
            }

            // Atualiza projeção do círculo fantasma no ponto de destino (Surgo/Cado/Procul/Post)
            UpdateGhostProjection(primary, anchor.position, forward, flatFwd);
        }

        private void UpdateGhostProjection(MagicCircleData primary, Vector3 casterPos, Vector3 aimDir, Vector3 flatFwd)
        {
            if (_ghostRoot == null) return;
            bool show = primary.location != CastLocation.Locus;
            if (_ghostRoot.activeSelf != show) _ghostRoot.SetActive(show);
            if (!show) return;

            Vector3 ghostPos = casterPos;
            switch (primary.location)
            {
                case CastLocation.Surgo:
                    ghostPos = casterPos + flatFwd * 5.0f;
                    break;
                case CastLocation.Cado:
                    ghostPos = casterPos + flatFwd * 7.5f;
                    break;
                default:
                    ghostPos = casterPos + flatFwd * 5.0f;
                    break;
            }

            // Ajusta exatamente sobre a superfície do chão/terreno abaixo da prévia
            if (Physics.Raycast(ghostPos + Vector3.up * 8f, Vector3.down, out RaycastHit gHit, 28f, ~0, QueryTriggerInteraction.Ignore))
            {
                ghostPos = gHit.point + Vector3.up * 0.06f;
            }
            else
            {
                ghostPos += Vector3.up * 0.12f;
            }

            _ghostRoot.transform.position = ghostPos;
        }

        private void EnsureVisualRig()
        {
            if (_sculptRoot != null) return;

            Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            _lineMaterial = new Material(sh);

            _sculptRoot = new GameObject("LiveSpellSculptor_Root");
            _sculptRoot.transform.SetParent(transform, false);

            for (int i = 0; i < MaxRings; i++)
                _ringRenderers.Add(CreateLine($"CircleShape_{i}", _sculptRoot.transform, 0.022f));

            for (int i = 0; i < 2; i++)
                _linkRenderers.Add(CreateLine($"CircleLink_{i}", _sculptRoot.transform, 0.014f));

            // 4 segmentos externos para suportar Clavis (contínuo) vs Porta (quebrado em arcos)
            for (int i = 0; i < 4; i++)
                _outerArcRenderers.Add(CreateLine($"OuterArc_{i}", _sculptRoot.transform, 0.028f));

            _directionArrowRenderer = CreateLine("DirectionArrow", _sculptRoot.transform, 0.028f);

            // Partículas elementais procedurais compactas
            GameObject pGo = new GameObject("SculptParticles");
            pGo.transform.SetParent(_sculptRoot.transform, false);
            _elementParticles = pGo.AddComponent<ParticleSystem>();
            _elementParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = _elementParticles.main;
            main.playOnAwake = false;
            main.loop = true;
            main.startLifetime = 0.55f;
            main.startSpeed = 0.75f;
            main.startSize = 0.055f;
            main.maxParticles = 32;
            var emission = _elementParticles.emission;
            emission.rateOverTime = 16f;
            var shape = _elementParticles.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.45f;
            var rend = pGo.GetComponent<ParticleSystemRenderer>();
            Shader pSh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Universal Render Pipeline/Unlit") ?? sh;
            rend.material = new Material(pSh);

            // Círculo de Invocação Modular em camadas (VFX_MagicCircle)
            GameObject magicCirclePrefab = SpellVfxLibrary.Load()?.modularMagicCirclePrefab;
            if (magicCirclePrefab != null)
            {
                _magicCircleInstance = Instantiate(magicCirclePrefab, _sculptRoot.transform, false);
                _magicCircleInstance.name = "VFX_MagicCircle";
                _magicCircleApplier = _magicCircleInstance.GetComponent<ModularVFXApplier>() ?? _magicCircleInstance.AddComponent<ModularVFXApplier>();
                _magicCircleApplier.RefreshTargets();
            }

            // Prévia luminosa de área no chão (texturas T_Circle_OuterRunes + T_Circle_InnerStar na cor do elemento)
            _ghostRoot = new GameObject("LiveSpellSculptor_Ghost");
            _ghostLuminousCircle = LuminousAoECircleBuilder.CreateGroundMagicCircle(
                _ghostRoot.transform,
                "GhostLuminousAoECircle",
                radius: 2.2f,
                elementColor: Color.white,
                out _);
            _ghostRoot.SetActive(false);
        }

        private LineRenderer CreateLine(string name, Transform parent, float width)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = false;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.material = _lineMaterial;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            return lr;
        }

        private void RebuildGeometry()
        {
            Color hdrCol = ClampHdrColor(_activeProfile.PrimaryColor, 1.35f);
            Color softCol = _activeProfile.PrimaryColor;
            bool verticalPlane = _activeDraft.PrimaryCircle.shape == InvocationShape.Trias;

            float baseRadius = verticalPlane ? 0.32f : 0.58f;
            float ringStep = verticalPlane ? 0.14f : 0.16f;

            // 1. Formas dos 1..3 círculos concêntricos cumulativos — ocultados quando VFX_MagicCircle modular está ativo
            bool showLegacyRings = _magicCircleInstance == null;
            for (int i = 0; i < MaxRings; i++)
            {
                LineRenderer lr = _ringRenderers[i];
                bool active = showLegacyRings && i < _activeDraft.circles.Count;
                bool wasActive = lr.gameObject.activeSelf;
                lr.gameObject.SetActive(active);
                if (!active) continue;

                if (!wasActive) lr.transform.localRotation = Quaternion.identity;
                MagicCircleData cData = _activeDraft.circles[i];
                ResolvedElementProfile ringProfile = cData.element != MagicElement.None
                    ? ElementalFusionResolver.GetBaseProfile(cData.element)
                    : _activeProfile;
                Color ringCol = ClampHdrColor(ringProfile.PrimaryColor, 1.35f);

                float radius = baseRadius + i * ringStep;
                Vector3[] pts = BuildShapePoints(cData.shape, radius, verticalPlane);
                lr.positionCount = pts.Length;
                lr.SetPositions(pts);
                lr.startColor = ringCol;
                lr.endColor = ringCol;
            }

            // 2. Linhas de interligação entre círculos concêntricos
            for (int i = 0; i < _linkRenderers.Count; i++)
            {
                bool showLink = _activeDraft.HasMultipleCircles && (i + 1) < _activeDraft.circles.Count;
                _linkRenderers[i].gameObject.SetActive(showLink);
                if (!showLink) continue;

                float rA = baseRadius + i * ringStep;
                float rB = rA + ringStep;
                Vector3 a = new Vector3(rA, 0f, 0f);
                Vector3 b = new Vector3(rB, 0f, 0f);
                _linkRenderers[i].positionCount = 2;
                _linkRenderers[i].SetPositions(new[] { a, b });
                _linkRenderers[i].startColor = softCol;
                _linkRenderers[i].endColor = hdrCol;
            }

            // 3. Anel Externo compacto: Clavis (contínuo) vs Porta (4 arcos quebrados)
            float outerRadius = (verticalPlane ? 0.42f : 0.74f) + (_activeDraft.circles.Count - 1) * ringStep;
            bool isPorta = _activeDraft.outerTrigger == OuterRingTrigger.Porta;
            Color portaCol = ClampHdrColor(new Color(1f, 0.78f, 0.25f), 1.35f);
            for (int q = 0; q < 4; q++)
            {
                LineRenderer arc = _outerArcRenderers[q];
                arc.gameObject.SetActive(showLegacyRings || isPorta);
                if (!arc.gameObject.activeSelf) continue;
                float startDeg = q * 90f + (isPorta ? 14f : 0f);
                float spanDeg = isPorta ? 62f : 90f;
                Vector3[] pts = BuildArcPoints(outerRadius, startDeg, spanDeg, 12, verticalPlane);
                arc.positionCount = pts.Length;
                arc.SetPositions(pts);
                arc.startColor = isPorta ? portaCol : hdrCol;
                arc.endColor = isPorta ? portaCol : hdrCol;
            }

            // 4. Indicador de Trajetória 3D compacto (Vor, Sequor, Spargo, Reverbero, Redeo)
            BuildTrajectoryIndicator(_activeDraft.PrimaryCircle.trajectory, outerRadius + 0.12f, verticalPlane, hdrCol);

            // 5. Prévia luminosa de área no chão (cor exata do elemento conjurado)
            Color exactElemCol = LuminousAoECircleBuilder.ResolveExactElementColor(_activeProfile, _activeDraft.PrimaryCircle.element);
            float previewRadius = _activeDraft.PrimaryCircle.shape == InvocationShape.Penta ? 3.2f : 2.1f;
            if (_draftHasMultipleCirclesForPreview()) previewRadius *= 1.25f;
            LuminousAoECircleBuilder.UpdateGroundMagicCircle(_ghostLuminousCircle, previewRadius, exactElemCol, intensity: 2.6f);
        }

        private bool _draftHasMultipleCirclesForPreview()
        {
            return _activeDraft != null && _activeDraft.circles != null && _activeDraft.circles.Count >= 2;
        }

        private static Color ClampHdrColor(Color c, float intensity)
        {
            return new Color(
                Mathf.Clamp(c.r * intensity, 0f, 1.4f),
                Mathf.Clamp(c.g * intensity, 0f, 1.4f),
                Mathf.Clamp(c.b * intensity, 0f, 1.4f),
                0.85f);
        }

        private void BuildTrajectoryIndicator(SpellTrajectory traj, float dist, bool verticalPlane, Color col)
        {
            Vector3 fwd = verticalPlane ? Vector3.up : Vector3.forward;
            Vector3 perp = verticalPlane ? Vector3.right : Vector3.right;
            Vector3[] pts;

            switch (traj)
            {
                case SpellTrajectory.Sequor:
                    // Losango de trava/homing
                    pts = new[]
                    {
                        fwd * (dist + 0.18f),
                        fwd * (dist + 0.08f) + perp * 0.11f,
                        fwd * (dist - 0.02f),
                        fwd * (dist + 0.08f) - perp * 0.11f,
                        fwd * (dist + 0.18f)
                    };
                    break;
                case SpellTrajectory.Spargo:
                    // Leque de 3 pontas
                    pts = new[]
                    {
                        fwd * (dist + 0.15f) - perp * 0.15f,
                        fwd * dist,
                        fwd * (dist + 0.18f),
                        fwd * dist,
                        fwd * (dist + 0.15f) + perp * 0.15f
                    };
                    break;
                case SpellTrajectory.Reverbero:
                    // Zigue-zague de ricochete
                    pts = new[]
                    {
                        fwd * (dist - 0.02f) - perp * 0.12f,
                        fwd * (dist + 0.06f) + perp * 0.10f,
                        fwd * (dist + 0.12f) - perp * 0.10f,
                        fwd * (dist + 0.18f) + perp * 0.12f
                    };
                    break;
                case SpellTrajectory.Redeo:
                    // Loop de bumerangue (ida e volta)
                    pts = new[]
                    {
                        fwd * dist - perp * 0.08f,
                        fwd * (dist + 0.16f) - perp * 0.12f,
                        fwd * (dist + 0.20f),
                        fwd * (dist + 0.16f) + perp * 0.12f,
                        fwd * dist + perp * 0.08f
                    };
                    break;
                default: // Vor (Direto)
                    pts = new[]
                    {
                        fwd * dist + perp * 0.11f,
                        fwd * (dist + 0.18f),
                        fwd * dist - perp * 0.11f
                    };
                    break;
            }

            _directionArrowRenderer.positionCount = pts.Length;
            _directionArrowRenderer.SetPositions(pts);
            _directionArrowRenderer.startColor = col;
            _directionArrowRenderer.endColor = col;
        }

        private void UpdateParticles(ResolvedElementProfile profile)
        {
            if (_elementParticles == null || profile == null) return;
            var main = _elementParticles.main;
            main.startColor = profile.PrimaryColor;
            main.startSpeed = profile.PullsObjects ? -1.8f : 1.6f;
        }

        private static Vector3[] BuildShapePoints(InvocationShape shape, float r, bool xyPlane)
        {
            switch (shape)
            {
                case InvocationShape.Trias:
                    return BuildPolygon(3, r, 90f, xyPlane);
                case InvocationShape.Quadra:
                    return BuildPolygon(4, r, 45f, xyPlane);
                case InvocationShape.Penta:
                {
                    // Estrela de 5 pontas (ordem 0 -> 2 -> 4 -> 1 -> 3 -> 0)
                    Vector3[] pts = new Vector3[6];
                    int[] order = { 0, 2, 4, 1, 3, 0 };
                    for (int i = 0; i < 6; i++)
                    {
                        float rad = (90f + order[i] * 72f) * Mathf.Deg2Rad;
                        pts[i] = MakePoint(Mathf.Cos(rad) * r, Mathf.Sin(rad) * r, xyPlane);
                    }
                    return pts;
                }
                default: // Orbis
                    return BuildPolygon(32, r, 0f, xyPlane);
            }
        }

        private static Vector3[] BuildPolygon(int sides, float r, float angleOffsetDeg, bool xyPlane)
        {
            Vector3[] pts = new Vector3[sides + 1];
            for (int i = 0; i <= sides; i++)
            {
                float rad = (angleOffsetDeg + (360f / sides) * i) * Mathf.Deg2Rad;
                pts[i] = MakePoint(Mathf.Cos(rad) * r, Mathf.Sin(rad) * r, xyPlane);
            }
            return pts;
        }

        private static Vector3[] BuildArcPoints(float r, float startDeg, float spanDeg, int steps, bool xyPlane)
        {
            Vector3[] pts = new Vector3[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                float rad = (startDeg + spanDeg * ((float)i / steps)) * Mathf.Deg2Rad;
                pts[i] = MakePoint(Mathf.Cos(rad) * r, Mathf.Sin(rad) * r, xyPlane);
            }
            return pts;
        }

        private static Vector3 MakePoint(float a, float b, bool xyPlane)
        {
            return xyPlane ? new Vector3(a, b, 0f) : new Vector3(a, 0f, b);
        }
    }
}
