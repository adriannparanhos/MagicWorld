using MagicWorld.Audio;
using MagicWorld.Core;
using MagicWorld.Spells.Lua;
using UnityEngine;

namespace MagicWorld.ArcaneLanguage
{
    /// <summary>
    /// Campo arcano persistente (Vortex, campo gravitacional no conjurador, etc).
    /// pullStrength > 0 puxa inimigos para o centro; &lt; 0 empurra para fora.
    /// </summary>
    public sealed class ArcaneFieldZone : MonoBehaviour
    {
        private ArcaneSpellSentence _sentence;
        private CombatantIdentity _owner;
        private Transform _follow;
        private bool _hadFollowTarget;
        private Transform _ring1;
        private Transform _ring2;
        private Color _color;
        private Material _material;
        private AudioClip _explosionClip;
        private float _radius;
        private float _remaining;
        private float _tick;
        private float _dps;
        private float _ownerDps;
        private float _pullStrength;
        private bool _explodeAtEnd;

        public static ArcaneFieldZone Create(
            Vector3 position,
            Transform follow,
            ArcaneSpellSentence sentence,
            CombatantIdentity owner,
            Color color,
            Material material,
            float radius,
            float duration,
            float dps,
            float pullStrength,
            bool explodeAtEnd,
            AudioClip explosionClip,
            bool showCore,
            float ownerDps)
        {
            GameObject root = new GameObject($"ArcaneField_{sentence.displayName}");
            root.transform.position = follow != null ? follow.position + Vector3.up * 0.3f : position;

            float visualScale = Mathf.Clamp(sentence.scale, 0.7f, 1.8f);

            if (showCore)
            {
                MakeVisual("sphere", root.transform, Vector3.one * (1.3f * visualScale), Color.Lerp(color, Color.black, 0.75f), material);
            }

            Transform r1 = MakeVisual("ring", root.transform, new Vector3(2.8f, 0.35f, 2.8f) * visualScale, color, material);
            Transform r2 = MakeVisual("ring", root.transform, new Vector3(3.6f, 0.35f, 3.6f) * visualScale, Color.Lerp(color, Color.white, 0.3f), material);
            ProceduralShapeFactory.AttachProceduralVfx(root, "vortex", color);

            ArcaneFieldZone zone = root.AddComponent<ArcaneFieldZone>();
            zone._sentence = sentence;
            zone._owner = owner;
            zone._follow = follow;
            zone._hadFollowTarget = follow != null;
            zone._ring1 = r1;
            zone._ring2 = r2;
            zone._color = color;
            zone._material = material;
            zone._explosionClip = explosionClip;
            zone._radius = radius;
            zone._remaining = duration;
            zone._tick = 0.5f;
            zone._dps = dps;
            zone._ownerDps = ownerDps;
            zone._pullStrength = pullStrength;
            zone._explodeAtEnd = explodeAtEnd;
            return zone;
        }

        private static Transform MakeVisual(string shape, Transform parent, Vector3 scale, Color color, Material material)
        {
            GameObject go = ProceduralShapeFactory.CreateShape(shape, parent.position, scale, color, false, false, material);
            Destroy(go.GetComponent<Collider>());
            Destroy(go.GetComponent<Rigidbody>());
            go.transform.SetParent(parent, true);
            return go.transform;
        }

        private void Update()
        {
            float dt = Time.deltaTime;

            if (_hadFollowTarget)
            {
                if (_follow == null) { Destroy(gameObject); return; }
                transform.position = _follow.position + Vector3.up * 0.3f;
            }

            if (_ring1 != null) _ring1.Rotate(140f * dt, 260f * dt, 90f * dt, Space.Self);
            if (_ring2 != null) _ring2.Rotate(-180f * dt, 160f * dt, -110f * dt, Space.Self);

            Vector3 center = transform.position;
            CombatantIdentity[] all = FindObjectsByType<CombatantIdentity>();
            for (int i = 0; i < all.Length; i++)
            {
                CombatantIdentity c = all[i];
                if (!ArcaneCombatUtils.IsEnemy(_owner, c)) continue;

                Vector3 diff = center - c.transform.position;
                diff.y = 0f;
                float dist = diff.magnitude;
                if (dist <= _radius && dist > 0.6f)
                {
                    ArcaneCombatUtils.ApplyImpulse(c, (diff / dist) * (_pullStrength * dt));
                }
            }

            _tick -= dt;
            if (_tick <= 0f)
            {
                _tick = 0.5f;
                ArcaneCombatUtils.AreaEffect(center, _radius * 0.85f, _dps * 0.5f, _owner, _sentence, applyImpulses: false);
                if (_ownerDps > 0f) ArcaneCombatUtils.DamageSelf(_owner, _ownerDps * 0.5f, _sentence.incantation);
            }

            _remaining -= dt;
            if (_remaining <= 0f)
            {
                if (_explodeAtEnd)
                {
                    ArcaneCombatUtils.AreaEffect(center, _radius, _sentence.damage * 1.5f, _owner, _sentence, pushOverride: 12f);
                    ArcaneCombatUtils.SpawnBurst(center, _radius * 0.8f, _color, _material);
                    AudioController.PlayClip3D(_explosionClip, center, 0.95f);
                }

                Destroy(gameObject);
            }
        }
    }
}
