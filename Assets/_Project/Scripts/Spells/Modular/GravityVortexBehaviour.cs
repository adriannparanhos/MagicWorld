using System.Collections.Generic;
using MagicWorld.Core;
using UnityEngine;

namespace MagicWorld.Spells.Modular
{
    public sealed class GravityVortexBehaviour : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private SpellBlueprint _blueprint;
        private SpellStats _stats;
        private CombatantIdentity _ownerIdentity;
        private float _timeRemaining;
        private float _damageTickTimer;

        public static GravityVortexBehaviour Spawn(
            Vector3 position,
            SpellBlueprint blueprint,
            SpellStats stats,
            CombatantIdentity ownerIdentity,
            Material vfxMaterial)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = $"Vortex_{blueprint.spellName}";
            Destroy(go.GetComponent<Collider>());

            go.transform.position = position;
            go.transform.localScale = Vector3.one * Mathf.Clamp(stats.Radius * 0.65f, 1.2f, 4.5f);

            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (vfxMaterial != null) mr.sharedMaterial = vfxMaterial;

            Color col = blueprint.ResolveColor();
            MaterialPropertyBlock mpb = new MaterialPropertyBlock();
            mpb.SetColor(BaseColorId, col);
            mpb.SetColor(EmissionColorId, col * 1.8f);
            mr.SetPropertyBlock(mpb);

            GravityVortexBehaviour vortex = go.AddComponent<GravityVortexBehaviour>();
            vortex.Initialize(blueprint, stats, ownerIdentity);
            return vortex;
        }

        private void Initialize(SpellBlueprint blueprint, SpellStats stats, CombatantIdentity ownerIdentity)
        {
            _blueprint = blueprint;
            _stats = stats;
            _ownerIdentity = ownerIdentity;
            _timeRemaining = stats.Duration;
            _damageTickTimer = 0.25f;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _timeRemaining -= dt;
            if (_timeRemaining <= 0f)
            {
                Destroy(gameObject);
                return;
            }

            // Subtle swirling pulse animation
            transform.Rotate(Vector3.up, 180f * dt);
            float pulse = 1f + Mathf.Sin(Time.time * 8f) * 0.08f;
            float baseScale = Mathf.Clamp(_stats.Radius * 0.65f, 1.2f, 4.5f);
            transform.localScale = Vector3.one * (baseScale * pulse);

            bool applyDamageTick = false;
            _damageTickTimer -= dt;
            if (_damageTickTimer <= 0f)
            {
                _damageTickTimer = 0.5f;
                applyDamageTick = true;
            }

            Collider[] hits = Physics.OverlapSphere(transform.position, _stats.Radius, ~0, QueryTriggerInteraction.Ignore);
            var processedTargets = new HashSet<Transform>();

            string attackerId = _ownerIdentity != null ? _ownerIdentity.PlayerId : string.Empty;
            TeamId attackerTeam = _ownerIdentity != null ? _ownerIdentity.TeamId : TeamId.None;

            for (int i = 0; i < hits.Length; i++)
            {
                CombatantIdentity targetId = hits[i].GetComponentInParent<CombatantIdentity>();
                if (targetId == null) continue;
                if (_ownerIdentity != null && targetId == _ownerIdentity) continue;
                if (attackerTeam != TeamId.None && targetId.TeamId == attackerTeam) continue;

                Transform targetRoot = targetId.transform;
                if (!processedTargets.Add(targetRoot)) continue;

                // Continuous gravity pull toward vortex center
                if (_blueprint.payload == SpellPayload.GravityPull)
                {
                    Vector3 toCenter = transform.position - targetRoot.position;
                    toCenter.y = 0f;
                    if (toCenter.magnitude > 0.65f)
                    {
                        Vector3 pullStep = toCenter.normalized * (6.5f * dt);
                        CharacterController cc = targetRoot.GetComponent<CharacterController>();
                        if (cc != null && cc.enabled)
                        {
                            cc.Move(pullStep);
                        }
                        else
                        {
                            targetRoot.position += pullStep;
                        }
                    }
                }

                // Periodic AoE damage (0.5s tick = half of per-second damage)
                if (applyDamageTick)
                {
                    IDamageable damageable = targetRoot.GetComponent<IDamageable>();
                    if (damageable != null)
                    {
                        damageable.TakeDamage(new DamageContext(
                            attackerId,
                            attackerTeam,
                            _stats.Damage * 0.5f,
                            targetRoot.position + Vector3.up,
                            _blueprint.normalizedPhrase));
                    }
                }
            }
        }
    }
}
