using MagicWorld.Audio;
using MagicWorld.Core;
using UnityEngine;

namespace MagicWorld.ArcaneLanguage
{
    public sealed class ArcaneRainSpawner : MonoBehaviour
    {
        private ArcaneSpellExecutor _executor;
        private ArcaneSpellSentence _sentence;
        private CombatantIdentity _owner;
        private Color _color;
        private Material _material;
        private float _remaining;
        private float _timer;
        private float _spread;

        public static void Begin(
            ArcaneSpellExecutor executor,
            Vector3 center,
            ArcaneSpellSentence sentence,
            CombatantIdentity owner,
            Color color,
            Material material)
        {
            GameObject go = new GameObject($"ArcaneRain_{sentence.displayName}");
            go.transform.position = center;

            ArcaneRainSpawner rain = go.AddComponent<ArcaneRainSpawner>();
            rain._executor = executor;
            rain._sentence = sentence;
            rain._owner = owner;
            rain._color = color;
            rain._material = material;
            rain._remaining = Mathf.Clamp(sentence.durationSeconds, 2.5f, 6f);
            rain._spread = 4f * Mathf.Clamp(sentence.scale, 0.7f, 1.8f);
        }

        private void Update()
        {
            if (_executor == null) { Destroy(gameObject); return; }

            float dt = Time.deltaTime;
            _remaining -= dt;
            if (_remaining <= 0f) { Destroy(gameObject); return; }

            _timer -= dt;
            if (_timer > 0f) return;
            _timer = 0.3f;

            Vector2 offset = Random.insideUnitCircle * _spread;
            Vector3 spawnPos = new Vector3(transform.position.x + offset.x, 14f, transform.position.z + offset.y);

            ArcaneSpellSentence drop = _sentence;
            drop.scale = _sentence.scale * 0.8f;

            _executor.SpawnProjectile(
                drop, _owner, spawnPos, Vector3.down * 12f, true, _color, _material,
                elongated: false,
                damage: _sentence.damage * 0.55f,
                areaRadius: Mathf.Max(1.8f, _sentence.radius * 0.5f));
        }
    }

    public sealed class ArcaneDelayedBurst : MonoBehaviour
    {
        private ArcaneSpellSentence _sentence;
        private CombatantIdentity _owner;
        private Color _color;
        private Material _material;
        private AudioClip _clip;
        private float _delay;
        private float _radius;
        private float _damage;

        public static void Schedule(
            Vector3 center,
            float delay,
            float radius,
            float damage,
            ArcaneSpellSentence sentence,
            CombatantIdentity owner,
            Color color,
            Material material,
            AudioClip clip)
        {
            GameObject go = new GameObject("ArcaneDelayedBurst");
            go.transform.position = center;

            ArcaneDelayedBurst burst = go.AddComponent<ArcaneDelayedBurst>();
            burst._sentence = sentence;
            burst._owner = owner;
            burst._color = color;
            burst._material = material;
            burst._clip = clip;
            burst._delay = delay;
            burst._radius = radius;
            burst._damage = damage;
        }

        private void Update()
        {
            _delay -= Time.deltaTime;
            if (_delay > 0f) return;

            Vector3 center = transform.position;
            ArcaneCombatUtils.AreaEffect(center, _radius, _damage, _owner, _sentence, pushOverride: 12f);
            ArcaneCombatUtils.SpawnBurst(center, _radius * 0.8f, _color, _material);
            AudioController.PlayClip3D(_clip, center, 0.9f);
            Destroy(gameObject);
        }
    }
}
