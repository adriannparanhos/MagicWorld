using System.Collections.Generic;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Visuals;
using UnityEngine;
using UnityEngine.Rendering;

namespace MagicWorld.World
{
    /// <summary>
    /// Hook de combustao e reacao quimica para Arvores Misticas Estilizadas:
    /// - Queima (Burning) ao contato com Ignis/Vulcan (chamas estilizadas subindo + fumaca escura densa estilo anime)
    /// - Propaga incendio para arvores vizinhas ao receber Ventus!
    /// - Apaga instantaneamente ao contato com Aqua, liberando nuvem espessa de vapor (Nebula)!
    /// - 100% MaterialPropertyBlock sobre materiais compartilhados (ZERO clonagem de material).
    /// </summary>
    public sealed class FlammableTreeVisual : MonoBehaviour
    {
        public static readonly List<FlammableTreeVisual> AllTrees = new List<FlammableTreeVisual>();

        private static readonly int BurnAmountId = Shader.PropertyToID("_BurnAmount");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static MaterialPropertyBlock _sharedMpb;
        private static MaterialPropertyBlock SharedMpb => _sharedMpb ?? (_sharedMpb = new MaterialPropertyBlock());

        private Renderer[] _foliageRenderers;
        private Color[] _originalBaseColors;
        private bool[] _hasBurnProp;
        private ParticleSystem _fireParticles;
        private ParticleSystem _smokeParticles;
        private Vector3 _canopyCenterLocal = new Vector3(0f, 4.8f, 0f);
        private float _currentBurnAmount;
        private float _directBurnUntil;
        private float _checkTimer;
        private bool _targetBurning;

        public float CurrentBurnAmount => _currentBurnAmount;
        public bool IsBurningVisual => _currentBurnAmount > 0.15f;

        private void OnEnable()
        {
            if (!AllTrees.Contains(this)) AllTrees.Add(this);
        }

        private void OnDisable()
        {
            AllTrees.Remove(this);
        }

        public void Initialize(Renderer[] foliageRenderers, Vector3 canopyCenterLocal)
        {
            _foliageRenderers = foliageRenderers;
            _canopyCenterLocal = canopyCenterLocal;
            if (foliageRenderers != null && foliageRenderers.Length > 0)
            {
                _originalBaseColors = new Color[foliageRenderers.Length];
                _hasBurnProp = new bool[foliageRenderers.Length];
                for (int i = 0; i < foliageRenderers.Length; i++)
                {
                    Renderer r = foliageRenderers[i];
                    Material m = r != null ? r.sharedMaterial : null;
                    _hasBurnProp[i] = m != null && m.HasProperty(BurnAmountId);
                    _originalBaseColors[i] = (m != null && m.HasProperty(BaseColorId)) ? m.GetColor(BaseColorId) : Color.white;
                }
            }
            BuildCanopyFireAndSmokeParticles(canopyCenterLocal);
        }

        /// <summary>
        /// Reacao direta a impacto elemental (chamada pelo EnvironmentalReactionHub / ModularSpellExecutor).
        /// </summary>
        public void ApplyElementReaction(ResolvedElementProfile prof, Vector3 windDir = default)
        {
            if (prof == null) return;

            bool isFire = prof.BaseElement == MagicElement.Ignis
                || prof.CreatesMagma
                || prof.Fusion == ElementalFusion.Vulcan
                || prof.Fusion == ElementalFusion.Inferna
                || prof.Fusion == ElementalFusion.Solis
                || prof.Cataclysm == TripleCataclysm.Supernova
                || prof.Cataclysm == TripleCataclysm.Cataclysmus;

            bool isWater = prof.BaseElement == MagicElement.Aqua
                || prof.Fusion == ElementalFusion.Abyssus
                || prof.Fusion == ElementalFusion.Glacies;

            bool isWind = prof.BaseElement == MagicElement.Ventus
                || prof.Fusion == ElementalFusion.Vortex;

            if (isFire)
            {
                Ignite(10.0f);
            }
            else if (isWater && (IsBurningVisual || Time.time < _directBurnUntil))
            {
                ExtinguishWithSteam();
            }
            else if (isWind && (IsBurningVisual || Time.time < _directBurnUntil))
            {
                SpreadFireWithVentus(windDir);
            }
        }

        public void Ignite(float duration = 10.0f)
        {
            _directBurnUntil = Mathf.Max(_directBurnUntil, Time.time + duration);
            _targetBurning = true;
            VoxelSurfaceStateManager.EnsureInstance().SetCellState(transform.position, SurfaceState.Burning, duration);
        }

        public void ExtinguishWithSteam()
        {
            _directBurnUntil = 0f;
            _targetBurning = false;
            VoxelSurfaceStateManager.EnsureInstance().SetCellState(transform.position, SurfaceState.Wet, 8f);
            SpawnNebulaSteamCloud(transform.TransformPoint(_canopyCenterLocal));
        }

        private void SpreadFireWithVentus(Vector3 windDir)
        {
            _directBurnUntil = Mathf.Max(_directBurnUntil, Time.time + 9.0f);
            Vector3 flatWind = new Vector3(windDir.x, 0f, windDir.z);
            if (flatWind.sqrMagnitude < 0.01f) flatWind = Vector3.forward;
            flatWind.Normalize();

            for (int i = 0; i < AllTrees.Count; i++)
            {
                FlammableTreeVisual other = AllTrees[i];
                if (other == null || other == this || other.IsBurningVisual) continue;
                Vector3 delta = other.transform.position - transform.position;
                float dist = delta.magnitude;
                if (dist <= 13.5f && (dist <= 6.5f || Vector3.Dot(delta.normalized, flatWind) > 0.15f))
                {
                    other.Ignite(9.0f);
                }
            }
        }

        public static void SpawnNebulaSteamCloud(Vector3 worldPos)
        {
            GameObject go = new GameObject("SteamCloud_Nebula");
            go.transform.position = worldPos;
            go.AddComponent<EnvironmentalCloudTag>();

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 2.6f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 3.0f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.8f, 3.6f);
            main.startColor = new Color(0.92f, 0.96f, 1.0f, 0.62f);
            main.gravityModifier = -0.22f;
            main.maxParticles = 40;

            var em = ps.emission;
            em.rateOverTime = 16f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 14) });

            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = 2.0f;

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: false);
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            ps.Play(true);

            Destroy(go, 5.2f);
        }

        private void BuildCanopyFireAndSmokeParticles(Vector3 localPos)
        {
            // 1. Camada de Chamas Estilizadas Laranja/Douradas (matching reference screenshot!)
            GameObject fireGo = new GameObject("TreeCanopyFireParticles");
            fireGo.transform.SetParent(transform, false);
            fireGo.transform.localPosition = localPos;

            _fireParticles = fireGo.AddComponent<ParticleSystem>();
            _fireParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var fMain = _fireParticles.main;
            fMain.playOnAwake = false;
            fMain.loop = true;
            fMain.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 1.35f);
            fMain.startSpeed = new ParticleSystem.MinMaxCurve(1.8f, 3.8f);
            fMain.startSize = new ParticleSystem.MinMaxCurve(0.85f, 1.85f);
            fMain.startColor = new ParticleSystem.MinMaxGradient(new Color(1.0f, 0.72f, 0.12f, 0.95f), new Color(1.0f, 0.28f, 0.04f, 0.90f));
            fMain.gravityModifier = -0.45f;
            fMain.maxParticles = 44;

            var fEm = _fireParticles.emission;
            fEm.rateOverTime = 26f;
            var fSh = _fireParticles.shape;
            fSh.shapeType = ParticleSystemShapeType.Sphere;
            fSh.radius = 2.1f;

            var fSol = _fireParticles.sizeOverLifetime;
            fSol.enabled = true;
            fSol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(0.35f, 1.0f), new Keyframe(1f, 0.1f)));

            ParticleSystemRenderer fPsr = fireGo.GetComponent<ParticleSystemRenderer>();
            if (fPsr != null)
            {
                fPsr.sharedMaterial = SpellElementFlyweight.GetSharedFireMaterial();
                fPsr.shadowCastingMode = ShadowCastingMode.Off;
                fPsr.receiveShadows = false;
            }

            // 2. Camada de Fumaca Escura Densa subindo ao ceu (matching Explosion reference screenshot!)
            GameObject smokeGo = new GameObject("TreeCanopySmokeParticles");
            smokeGo.transform.SetParent(transform, false);
            smokeGo.transform.localPosition = localPos + Vector3.up * 1.1f;

            _smokeParticles = smokeGo.AddComponent<ParticleSystem>();
            _smokeParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var sMain = _smokeParticles.main;
            sMain.playOnAwake = false;
            sMain.loop = true;
            sMain.startLifetime = new ParticleSystem.MinMaxCurve(1.8f, 3.4f);
            sMain.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 3.2f);
            sMain.startSize = new ParticleSystem.MinMaxCurve(1.5f, 3.2f);
            sMain.startColor = new Color(0.14f, 0.12f, 0.13f, 0.68f);
            sMain.gravityModifier = -0.25f;
            sMain.maxParticles = 32;

            var sEm = _smokeParticles.emission;
            sEm.rateOverTime = 11f;
            var sSh = _smokeParticles.shape;
            sSh.shapeType = ParticleSystemShapeType.Sphere;
            sSh.radius = 1.9f;

            ParticleSystemRenderer sPsr = smokeGo.GetComponent<ParticleSystemRenderer>();
            if (sPsr != null)
            {
                sPsr.sharedMaterial = SpellElementFlyweight.GetSharedSmokeMaterial();
                sPsr.shadowCastingMode = ShadowCastingMode.Off;
                sPsr.receiveShadows = false;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _checkTimer -= dt;

            if (_checkTimer <= 0f)
            {
                _checkTimer = 0.22f;
                bool surfaceBurning = false;
                VoxelSurfaceStateManager mgr = VoxelSurfaceStateManager.Instance;
                if (mgr != null)
                {
                    SurfaceState stBase = mgr.GetSurfaceStateAt(transform.position);
                    SurfaceState stMid = mgr.GetSurfaceStateAt(transform.position + Vector3.up * 2.0f);
                    surfaceBurning = stBase == SurfaceState.Burning || stBase == SurfaceState.Molten ||
                                     stMid == SurfaceState.Burning || stMid == SurfaceState.Molten;
                }
                _targetBurning = surfaceBurning || Time.time < _directBurnUntil;
            }

            float target = _targetBurning ? 1f : 0f;
            if (!Mathf.Approximately(_currentBurnAmount, target))
            {
                _currentBurnAmount = Mathf.MoveTowards(_currentBurnAmount, target, dt * (_targetBurning ? 2.0f : 0.75f));
                ApplyBurnToRenderers(_currentBurnAmount);
            }

            bool shouldPlay = _currentBurnAmount > 0.15f;
            if (_fireParticles != null)
            {
                if (shouldPlay && !_fireParticles.isPlaying) _fireParticles.Play();
                else if (!shouldPlay && _fireParticles.isPlaying) _fireParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
            if (_smokeParticles != null)
            {
                if (shouldPlay && !_smokeParticles.isPlaying) _smokeParticles.Play();
                else if (!shouldPlay && _smokeParticles.isPlaying) _smokeParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        private void ApplyBurnToRenderers(float burn)
        {
            if (_foliageRenderers == null) return;
            for (int i = 0; i < _foliageRenderers.Length; i++)
            {
                Renderer r = _foliageRenderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(SharedMpb);
                if (_hasBurnProp != null && i < _hasBurnProp.Length && _hasBurnProp[i])
                {
                    SharedMpb.SetFloat(BurnAmountId, burn);
                }
                else
                {
                    Color orig = (_originalBaseColors != null && i < _originalBaseColors.Length) ? _originalBaseColors[i] : Color.white;
                    Color charred = Color.Lerp(orig, new Color(0.16f, 0.11f, 0.09f, orig.a), burn * 0.82f);
                    SharedMpb.SetColor(BaseColorId, charred);
                    SharedMpb.SetColor(EmissionColorId, new Color(0.85f, 0.24f, 0.04f, 1f) * (burn * 0.42f));
                }
                r.SetPropertyBlock(SharedMpb);
            }
        }
    }
}
