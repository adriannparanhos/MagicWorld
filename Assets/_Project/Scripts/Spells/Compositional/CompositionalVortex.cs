using MagicWorld.Audio;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Spells.Lua;
using UnityEngine;

namespace MagicWorld.Spells.Compositional
{
    public sealed class CompositionalVortex : MonoBehaviour
    {
        private CompositionalSpellRecipe _recipe;
        private CombatantIdentity _owner;
        private Material _baseMaterial;
        private AudioClip _explosionClip;
        private Transform _ring1;
        private Transform _ring2;
        private float _timeRemaining;
        private float _tickTimer;

        public static CompositionalVortex Spawn(
            Vector3 center,
            CompositionalSpellRecipe recipe,
            CombatantIdentity owner,
            Material baseMaterial,
            AudioClip explosionClip)
        {
            float scaleMult = recipe.HasModifier(CompositionalModifier.Giant) ? 1.8f : 1.0f;
            Color elemColor = recipe.GetElementColor();
            Color coreColor = recipe.element == SpellElement.Gravity
                ? new Color(0.06f, 0.01f, 0.12f, 1f)
                : elemColor * 0.45f;

            GameObject root = ProceduralShapeFactory.CreateShape(
                "sphere", center, Vector3.one * (1.35f * scaleMult), coreColor, false, false, baseMaterial);
            root.name = $"Vortex_{recipe.displayName}";
            Destroy(root.GetComponent<Collider>());
            Destroy(root.GetComponent<Rigidbody>());

            ProceduralShapeFactory.AttachProceduralVfx(root, "vortex", elemColor);

            GameObject r1 = ProceduralShapeFactory.CreateShape(
                "ring", center, new Vector3(2.8f, 0.35f, 2.8f) * scaleMult, elemColor, false, false, baseMaterial);
            Destroy(r1.GetComponent<Collider>());
            Destroy(r1.GetComponent<Rigidbody>());
            r1.transform.SetParent(root.transform, true);

            GameObject r2 = ProceduralShapeFactory.CreateShape(
                "ring", center, new Vector3(3.7f, 0.35f, 3.7f) * scaleMult, Color.Lerp(elemColor, Color.white, 0.3f), false, false, baseMaterial);
            Destroy(r2.GetComponent<Collider>());
            Destroy(r2.GetComponent<Rigidbody>());
            r2.transform.SetParent(root.transform, true);

            CompositionalVortex vortex = root.AddComponent<CompositionalVortex>();
            vortex._recipe = recipe;
            vortex._owner = owner;
            vortex._baseMaterial = baseMaterial;
            vortex._explosionClip = explosionClip;
            vortex._ring1 = r1.transform;
            vortex._ring2 = r2.transform;
            vortex._timeRemaining = recipe.duration;
            vortex._tickTimer = 0.3f;
            return vortex;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _timeRemaining -= dt;

            if (_ring1 != null) _ring1.Rotate(140f * dt, 260f * dt, 90f * dt, Space.Self);
            if (_ring2 != null) _ring2.Rotate(-180f * dt, 160f * dt, -110f * dt, Space.Self);

            if (_recipe.HasModifier(CompositionalModifier.Growing))
            {
                transform.localScale += Vector3.one * (dt * 0.25f);
            }

            // Continuous pull on enemies in radius
            float pullRadius = _recipe.radius;
            TeamId ownerTeam = _owner != null ? _owner.TeamId : TeamId.None;
            CombatantIdentity[] combatants = FindObjectsByType<CombatantIdentity>();

            for (int i = 0; i < combatants.Length; i++)
            {
                CombatantIdentity c = combatants[i];
                if (c == null || c == _owner) continue;
                if (ownerTeam != TeamId.None && c.TeamId == ownerTeam) continue;

                Vector3 diff = transform.position - c.transform.position;
                diff.y = 0f;
                float dist = diff.magnitude;
                if (dist <= pullRadius && dist > 0.6f)
                {
                    PhysicsImpulseReceiver imp = c.GetComponent<PhysicsImpulseReceiver>();
                    if (imp != null)
                    {
                        float sign = _recipe.HasModifier(CompositionalModifier.Push) ? -1f : 1f;
                        imp.AddImpulse((diff / dist) * (18f * dt * sign));
                    }
                }
            }

            _tickTimer -= dt;
            if (_tickTimer <= 0f)
            {
                _tickTimer = 0.55f;
                CompositionalSpellExecutor.ApplyAreaDamageAndImpulse(
                    transform.position,
                    pullRadius * 0.85f,
                    _recipe.damage * 0.6f,
                    _recipe,
                    _owner,
                    applyImpulse: false);
            }

            if (_timeRemaining <= 0f)
            {
                if (_recipe.HasModifier(CompositionalModifier.Explosive))
                {
                    CompositionalSpellExecutor.ApplyAreaDamageAndImpulse(
                        transform.position,
                        pullRadius,
                        _recipe.damage * 1.8f,
                        _recipe,
                        _owner);
                    CompositionalSpellExecutor.SpawnBurstVisual(transform.position, pullRadius * 0.8f, _recipe.GetElementColor(), _baseMaterial);
                    AudioController.PlayClip3D(_explosionClip, transform.position, 0.95f);
                }

                Destroy(gameObject);
            }
        }
    }
}
