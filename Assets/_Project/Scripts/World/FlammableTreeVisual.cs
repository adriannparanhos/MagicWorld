using MagicWorld.Magic.Visuals;
using UnityEngine;

namespace MagicWorld.World
{
    /// <summary>
    /// Hook de combustão para Árvores Estilizadas:
    /// monitora VoxelSurfaceStateManager na posição da árvore e anima _BurnAmount (0..1) via MaterialPropertyBlock
    /// nas copas + ativa partículas leves de chamas/fumaça quando a árvore pega fogo!
    /// </summary>
    public sealed class FlammableTreeVisual : MonoBehaviour
    {
        private static readonly int BurnAmountId = Shader.PropertyToID("_BurnAmount");
        private static MaterialPropertyBlock _sharedMpb;
        private static MaterialPropertyBlock SharedMpb => _sharedMpb ?? (_sharedMpb = new MaterialPropertyBlock());

        private Renderer[] _foliageRenderers;
        private ParticleSystem _fireParticles;
        private float _currentBurnAmount;
        private float _checkTimer;

        public float CurrentBurnAmount => _currentBurnAmount;
        public bool IsBurningVisual => _currentBurnAmount > 0.15f;

        public void Initialize(Renderer[] foliageRenderers, Vector3 canopyCenterLocal)
        {
            _foliageRenderers = foliageRenderers;
            BuildCanopyFireParticles(canopyCenterLocal);
        }

        private void BuildCanopyFireParticles(Vector3 localPos)
        {
            GameObject psGo = new GameObject("TreeCanopyFireParticles");
            psGo.transform.SetParent(transform, false);
            psGo.transform.localPosition = localPos;

            _fireParticles = psGo.AddComponent<ParticleSystem>();
            var main = _fireParticles.main;
            main.playOnAwake = false;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 2.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.45f, 1.05f);
            main.startColor = new Color(1.0f, 0.42f, 0.08f, 0.88f);
            main.gravityModifier = -0.35f;
            main.maxParticles = 28;

            var em = _fireParticles.emission;
            em.rateOverTime = 16f;

            var sh = _fireParticles.shape;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = 1.65f;

            ParticleSystemRenderer psr = psGo.GetComponent<ParticleSystemRenderer>();
            if (psr != null) psr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);

            _fireParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _checkTimer -= dt;
            bool isBurning = false;

            if (_checkTimer <= 0f)
            {
                _checkTimer = 0.20f;
                VoxelSurfaceStateManager mgr = VoxelSurfaceStateManager.Instance;
                if (mgr != null)
                {
                    SurfaceState stBase = mgr.GetSurfaceStateAt(transform.position);
                    SurfaceState stMid = mgr.GetSurfaceStateAt(transform.position + Vector3.up * 2.0f);
                    isBurning = stBase == SurfaceState.Burning || stBase == SurfaceState.Molten ||
                                stMid == SurfaceState.Burning || stMid == SurfaceState.Molten;
                }
                _targetBurning = isBurning;
            }

            float target = _targetBurning ? 1f : 0f;
            if (!Mathf.Approximately(_currentBurnAmount, target))
            {
                _currentBurnAmount = Mathf.MoveTowards(_currentBurnAmount, target, dt * (_targetBurning ? 1.8f : 0.85f));
                ApplyBurnToRenderers(_currentBurnAmount);
            }

            if (_fireParticles != null)
            {
                bool shouldPlay = _currentBurnAmount > 0.15f;
                if (shouldPlay && !_fireParticles.isPlaying) _fireParticles.Play();
                else if (!shouldPlay && _fireParticles.isPlaying) _fireParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        private bool _targetBurning;

        private void ApplyBurnToRenderers(float burn)
        {
            if (_foliageRenderers == null) return;
            for (int i = 0; i < _foliageRenderers.Length; i++)
            {
                Renderer r = _foliageRenderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(SharedMpb);
                SharedMpb.SetFloat(BurnAmountId, burn);
                r.SetPropertyBlock(SharedMpb);
            }
        }
    }
}
