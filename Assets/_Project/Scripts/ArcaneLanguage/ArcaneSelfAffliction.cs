using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Player;
using MagicWorld.Spells.Lua;
using MagicWorld.Spells.Modular;
using UnityEngine;

namespace MagicWorld.ArcaneLanguage
{
    public sealed class ArcaneSelfAffliction : MonoBehaviour
    {
        private const float ContactRadius = 2.2f;

        private ArcaneSpellSentence _sentence;
        private CombatantIdentity _owner;
        private Color _color;
        private GameObject _vfx;
        private FirstPersonController _frozenController;
        private float _remaining;
        private float _freezeRemaining;
        private float _tick;
        private float _selfDps;
        private float _contactDps;
        private bool _ended;

        public static ArcaneSelfAffliction Apply(CombatantIdentity owner, ArcaneSpellSentence sentence, Color color, bool isProtectiveStasis = false)
        {
            if (owner == null) return null;

            ArcaneSelfAffliction existing = owner.GetComponent<ArcaneSelfAffliction>();
            if (existing != null) existing.EndNow();

            ArcaneSelfAffliction affliction = owner.gameObject.AddComponent<ArcaneSelfAffliction>();
            affliction.Initialize(owner, sentence, color, isProtectiveStasis);
            return affliction;
        }

        private void Initialize(CombatantIdentity owner, ArcaneSpellSentence sentence, Color color, bool isProtectiveStasis)
        {
            _owner = owner;
            _sentence = sentence;
            _color = color;
            _remaining = sentence.durationSeconds;
            _tick = 0.25f;
            _selfDps = isProtectiveStasis ? 0f : Mathf.Clamp(sentence.damage * 0.25f, 2f, 8f);
            _contactDps = isProtectiveStasis ? 0f : Mathf.Clamp(sentence.damage * 0.6f, 4f, 20f);

            _vfx = new GameObject($"ArcaneAffliction_{sentence.PrimaryElement}");
            _vfx.transform.SetParent(owner.transform, false);
            _vfx.transform.localPosition = Vector3.up * 1.0f;
            ProceduralShapeFactory.AttachProceduralVfx(_vfx, ArcaneVisuals.GetVfx(sentence), color);

            if (isProtectiveStasis || sentence.HasElementType(ArcaneElement.Glacies))
            {
                FirstPersonController fpc = owner.GetComponent<FirstPersonController>();
                if (fpc != null && fpc.enabled)
                {
                    fpc.enabled = false;
                    _frozenController = fpc;
                    _freezeRemaining = Mathf.Min(2.2f, _remaining);
                }
            }
        }

        private void Update()
        {
            if (_ended || _owner == null) return;
            float dt = Time.deltaTime;

            if (_frozenController != null)
            {
                _freezeRemaining -= dt;
                if (_freezeRemaining <= 0f) ReleaseFreeze();
            }

            _tick -= dt;
            if (_tick <= 0f)
            {
                _tick = 0.5f;
                Vector3 center = _owner.transform.position;

                if (_selfDps > 0f) ArcaneCombatUtils.DamageSelf(_owner, _selfDps * 0.5f, _sentence.incantation);
                if (_contactDps > 0f) ArcaneCombatUtils.AreaEffect(center, ContactRadius, _contactDps * 0.5f, _owner, _sentence, applyImpulses: false);

                if (_contactDps > 0f && _sentence.HasElementType(ArcaneElement.Fulmen))
                {
                    CombatantIdentity arcTarget = ArcaneCombatUtils.FindNearestEnemy(center, 7f, _owner);
                    if (arcTarget != null)
                    {
                        Vector3 end = arcTarget.transform.position + Vector3.up * 0.9f;
                        HitscanBeamBehaviour.Spawn(center + Vector3.up * 1.2f, end, _color);
                        ArcaneCombatUtils.Damage(arcTarget, _contactDps * 0.5f, end, _owner, _sentence.incantation);
                    }
                }
            }

            _remaining -= dt;
            if (_remaining <= 0f) EndNow();
        }

        private void ReleaseFreeze()
        {
            if (_frozenController == null) return;
            HealthComponent hp = _owner != null ? _owner.GetComponent<HealthComponent>() : null;
            if (hp == null || !hp.IsDead) _frozenController.enabled = true;
            _frozenController = null;
        }

        public void EndNow()
        {
            if (_ended) return;
            _ended = true;
            ReleaseFreeze();
            if (_vfx != null) Destroy(_vfx);
            Destroy(this);
        }

        private void OnDestroy()
        {
            ReleaseFreeze();
            if (_vfx != null) Destroy(_vfx);
        }
    }
}
