using System.Collections;
using MagicWorld.Player;
using UnityEngine;

namespace MagicWorld.VoxelWorld.Interactive
{
    /// <summary>
    /// Cogumelo Trampolim gigante em blocos: quica o Player para o alto com animação squash &amp; stretch
    /// e som elástico ao pousar no topo do chapéu.
    /// </summary>
    public sealed class BouncyMushroom : MonoBehaviour
    {
        [SerializeField] private float capRadius = 1.55f;
        [SerializeField] private float bounceVelocity = 19.0f;
        [SerializeField] private float cooldownSeconds = 0.65f;

        private Transform _capTransform;
        private Vector3 _capBaseScale;
        private FirstPersonController _playerFpc;
        private float _nextBounceTime;
        private Coroutine _squashRoutine;

        public void Initialize(Transform capTransform)
        {
            _capTransform = capTransform;
            if (_capTransform != null) _capBaseScale = _capTransform.localScale;
        }

        private void Update()
        {
            if (Time.time < _nextBounceTime) return;

            if (_playerFpc == null)
            {
                GameObject p = GameObject.Find("Player");
                if (p != null) _playerFpc = p.GetComponent<FirstPersonController>();
                if (_playerFpc == null) return;
            }

            if (_playerFpc.ExternalMovementOverride) return;

            Vector3 capTop = transform.position + Vector3.up * 1.65f;
            Vector3 diff = _playerFpc.transform.position - capTop;
            Vector2 flat = new Vector2(diff.x, diff.z);

            if (flat.magnitude <= capRadius && diff.y >= -0.4f && diff.y <= 1.35f)
            {
                _nextBounceTime = Time.time + cooldownSeconds;
                _playerFpc.ApplyExternalVerticalLaunch(bounceVelocity);
                VoxelAudioManager.Instance?.PlayMushroomBounce(capTop);

                if (_capTransform != null)
                {
                    if (_squashRoutine != null) StopCoroutine(_squashRoutine);
                    _squashRoutine = StartCoroutine(SquashAndStretchRoutine());
                }
            }
        }

        private IEnumerator SquashAndStretchRoutine()
        {
            float elapsed = 0f;
            const float dur = 0.32f;
            while (elapsed < dur)
            {
                elapsed += Time.deltaTime;
                float t = elapsed / dur;
                float s = Mathf.Sin(t * Mathf.PI * 2f) * (1f - t);
                _capTransform.localScale = new Vector3(
                    _capBaseScale.x * (1f + s * 0.25f),
                    _capBaseScale.y * (1f - s * 0.35f),
                    _capBaseScale.z * (1f + s * 0.25f));
                yield return null;
            }
            _capTransform.localScale = _capBaseScale;
            _squashRoutine = null;
        }
    }

    /// <summary>
    /// Planta de Esporos: ao passar por cima ou sofrer explosão próxima, estoura liberando uma nuvem densa
    /// de fumaça/esporos (6s) bloqueando linha de visão e recarregando após 20s.
    /// </summary>
    public sealed class SporePlant : MonoBehaviour
    {
        [SerializeField] private float triggerRadius = 2.0f;
        [SerializeField] private float smokeDuration = 6.0f;
        [SerializeField] private float regrowSeconds = 20.0f;

        private GameObject _bulbVisual;
        private Transform _playerTransform;
        private bool _ready = true;
        private float _regrowTimer;

        public void Initialize(GameObject bulbVisual)
        {
            _bulbVisual = bulbVisual;
        }

        private void OnEnable()
        {
            if (VoxelWorldManager.Instance != null)
                VoxelWorldManager.Instance.OnBlocksExploded += HandleNearbyExplosion;
        }

        private void OnDisable()
        {
            if (VoxelWorldManager.Instance != null)
                VoxelWorldManager.Instance.OnBlocksExploded -= HandleNearbyExplosion;
        }

        private void Update()
        {
            if (!_ready)
            {
                _regrowTimer -= Time.deltaTime;
                if (_regrowTimer <= 0f)
                {
                    _ready = true;
                    if (_bulbVisual != null) _bulbVisual.SetActive(true);
                }
                return;
            }

            if (_playerTransform == null)
            {
                GameObject p = GameObject.Find("Player");
                if (p != null) _playerTransform = p.transform;
                if (_playerTransform == null) return;
            }

            Vector3 diff = _playerTransform.position - transform.position;
            if (diff.sqrMagnitude <= triggerRadius * triggerRadius)
            {
                TriggerSporeCloud();
            }
        }

        private void HandleNearbyExplosion(Vector3 pos, int count)
        {
            if (!_ready) return;
            if ((pos - transform.position).sqrMagnitude <= 6.5f * 6.5f)
                TriggerSporeCloud();
        }

        public void TriggerSporeCloud()
        {
            if (!_ready) return;
            _ready = false;
            _regrowTimer = regrowSeconds;
            if (_bulbVisual != null) _bulbVisual.SetActive(false);

            VoxelAudioManager.Instance?.PlaySporeBurst(transform.position);
            SpawnAnimeSmokeCloud(transform.position + Vector3.up * 0.6f, smokeDuration);
        }

        private static void SpawnAnimeSmokeCloud(Vector3 pos, float duration)
        {
            GameObject cloudGo = new GameObject("SporeSmokeCloud");
            cloudGo.transform.position = pos;

            ParticleSystem ps = cloudGo.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.duration = duration;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.8f, 4.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 3.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(2.2f, 3.8f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.58f, 0.88f, 0.56f, 0.92f),
                new Color(0.76f, 0.64f, 0.92f, 0.92f));
            main.maxParticles = 70;
            main.gravityModifier = -0.08f;

            var emission = ps.emission;
            emission.rateOverTime = 14f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 24) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 1.6f;

            var rend = ps.GetComponent<ParticleSystemRenderer>();
            if (rend != null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
                Material m = new Material(sh);
                m.color = new Color(0.70f, 0.85f, 0.72f, 0.92f);
                rend.sharedMaterial = m;
            }

            ps.Play();
            Destroy(cloudGo, duration + 4.5f);
        }
    }
}
