using System.Collections.Generic;
using MagicWorld.ArcaneLanguage;
using MagicWorld.Audio;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.VoxelWorld;
using UnityEngine;

namespace MagicWorld.WitchHatMagic
{
    /// <summary>
    /// Entidade ativa de um feitiço compilado (CompiledAtelierSpell).
    /// Executa whileActiveBehaviors (DamageOverTime, PullEnemies, PushEnemies, LiftEnemies, CrushDown, ShrinkTarget, GrowOverTime, OrbitCaster),
    /// onHitBehaviors (ExplodeArea, SpawnBarrier, PullCenter, LaunchUpward, CrushDown, ChainLightning, NullifyMagic),
    /// erraticSpread e colisão de Counter-Spell no ar (signos invertidos se anulando).
    /// </summary>
    public sealed class AtelierSpellEntity : MonoBehaviour
    {
        private CombatantIdentity _owner;
        private CompiledAtelierSpell _compiled;
        private Material _material;
        private AudioClip _impactClip;
        private AudioClip _cancelClip;
        private Rigidbody _rb;
        private bool _isProjectile;
        private bool _terminated;
        private float _tickTimer;
        private float _orbitAngle;
        private Vector3 _initialScale;
        private System.Action<Vector3> _onImpactCallback;
        private bool _impactCallbackInvoked;

        public TeamId OwnerTeam => _owner != null ? _owner.TeamId : TeamId.None;
        public CounterSignature Signature => _compiled != null ? _compiled.counterSignature : default;

        public void SetOnImpactCallback(System.Action<Vector3> callback)
        {
            _onImpactCallback = callback;
        }

        public void Initialize(
            CombatantIdentity owner,
            CompiledAtelierSpell compiled,
            Material material,
            AudioClip impactClip,
            AudioClip cancelClip,
            Vector3 velocity,
            bool isProjectile)
        {
            _owner = owner;
            _compiled = compiled;
            _material = material;
            _impactClip = impactClip;
            _cancelClip = cancelClip;
            _isProjectile = isProjectile;
            _initialScale = transform.localScale;

            _rb = GetComponent<Rigidbody>();
            if (_rb != null && isProjectile)
            {
                _rb.isKinematic = false;
                _rb.useGravity = compiled != null && compiled.hasGravity;
                _rb.linearVelocity = velocity;
            }

            float lifetime = compiled != null ? Mathf.Clamp(compiled.duration, 0.5f, 10f) : 3f;
            Destroy(gameObject, lifetime);
        }

        private void FixedUpdate()
        {
            if (_terminated || _compiled == null) return;

            float dt = Time.fixedDeltaTime;

            // 1. Trajetória errática proporcional a erraticSpread
            if (_isProjectile && _rb != null && _compiled.erraticSpread > 0.02f)
            {
                float wobbleAmp = _compiled.erraticSpread * 16f;
                Vector3 wobble = new Vector3(
                    Mathf.Sin(Time.time * 18f) * wobbleAmp,
                    Mathf.Cos(Time.time * 15f) * wobbleAmp * 0.5f,
                    0f);
                _rb.linearVelocity += wobble * dt;
            }

            // 2. WhileActive behaviors contínuos
            if (_compiled.HasWhileActive("GrowOverTime"))
            {
                float maxScale = Mathf.Min(_initialScale.x * 2.2f, 4.5f);
                if (transform.localScale.x < maxScale)
                    transform.localScale += Vector3.one * (0.55f * dt);
            }

            if (_compiled.HasWhileActive("OrbitCaster") && _owner != null)
            {
                _orbitAngle += 180f * dt;
                float rad = _orbitAngle * Mathf.Deg2Rad;
                Vector3 offset = new Vector3(Mathf.Cos(rad), 0.3f, Mathf.Sin(rad)) * Mathf.Clamp(_compiled.areaRadius * 0.6f, 1.5f, 3.5f);
                transform.position = _owner.transform.position + Vector3.up * 1.1f + offset;
            }

            // 3. WhileActive behaviors em área (tick a cada 0.2s)
            if (_compiled.whileActiveBehaviors != null && _compiled.whileActiveBehaviors.Count > 0)
            {
                _tickTimer += dt;
                if (_tickTimer >= 0.2f)
                {
                    _tickTimer = 0f;
                    RunWhileActiveAreaTick();
                }
            }
        }

        private void RunWhileActiveAreaTick()
        {
            float r = Mathf.Max(1.2f, _compiled.areaRadius);
            float sqrR = r * r;
            CombatantIdentity[] all = FindObjectsByType<CombatantIdentity>();

            for (int i = 0; i < all.Length; i++)
            {
                CombatantIdentity target = all[i];
                if (!ArcaneCombatUtils.IsEnemy(_owner, target)) continue;
                Vector3 toCenter = transform.position - target.transform.position;
                if (toCenter.sqrMagnitude > sqrR) continue;

                PhysicsImpulseReceiver imp = target.GetComponent<PhysicsImpulseReceiver>();
                float forceMag = Mathf.Max(8f, Mathf.Abs(_compiled.impulseForce));

                if (_compiled.HasWhileActive("DamageOverTime"))
                    ArcaneCombatUtils.Damage(target, Mathf.Max(2f, _compiled.damage * 0.22f), target.transform.position + Vector3.up, _owner, "AtelierDoT");

                if (imp != null)
                {
                    if (_compiled.HasWhileActive("PullEnemies"))
                        imp.AddImpulse(toCenter.normalized * (forceMag * 0.45f));
                    if (_compiled.HasWhileActive("PushEnemies"))
                        imp.AddImpulse((-toCenter.normalized + Vector3.up * 0.25f).normalized * (forceMag * 0.45f));
                    if (_compiled.HasWhileActive("LiftEnemies"))
                        imp.AddImpulse(Vector3.up * (forceMag * 0.45f));
                    if (_compiled.HasWhileActive("CrushDown"))
                        imp.AddImpulse(Vector3.down * (forceMag * 0.55f));
                    if (_compiled.HasWhileActive("ShrinkTarget"))
                        imp.ApplyTemporaryScale(0.5f, 3.5f);
                }
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (_terminated || other == null || _compiled == null) return;

            // 1. Counter-Spell no ar (ou NullifyMagic)
            AtelierSpellEntity otherSpell = other.GetComponentInParent<AtelierSpellEntity>();
            if (otherSpell != null && otherSpell != this && !otherSpell._terminated)
            {
                bool opposingTeam = OwnerTeam == TeamId.None || otherSpell.OwnerTeam == TeamId.None || OwnerTeam != otherSpell.OwnerTeam;
                if (opposingTeam && (Signature.IsCounterTo(otherSpell.Signature) || _compiled.HasOnHit("NullifyMagic")))
                {
                    Vector3 mid = (transform.position + otherSpell.transform.position) * 0.5f;
                    ArcaneCombatUtils.SpawnBurst(mid, 3.2f, Color.white, _material);
                    AudioController.PlayClip3D(_cancelClip != null ? _cancelClip : _impactClip, mid, 1f);
                    Debug.Log($"[Counter-Spell] Magia anulada no ar!");

                    otherSpell._terminated = true;
                    _terminated = true;
                    Destroy(otherSpell.gameObject);
                    Destroy(gameObject);
                    return;
                }
                return;
            }

            if (other.isTrigger || !_isProjectile) return;
            if (_owner != null && (other.gameObject == _owner.gameObject || other.transform.IsChildOf(_owner.transform))) return;

            Vector3 hitPoint = (other is MeshCollider mc && !mc.convex) ? other.bounds.ClosestPoint(transform.position) : other.ClosestPoint(transform.position);
            CombatantIdentity target = other.GetComponentInParent<CombatantIdentity>();

            if (target != null && ArcaneCombatUtils.IsEnemy(_owner, target))
            {
                ArcaneCombatUtils.Damage(target, _compiled.damage, hitPoint, _owner, _compiled.source != null ? _compiled.source.spellName : "Atelier");
                ApplyDirectImpactImpulse(target);
            }

            ExecuteOnHitBehaviors(hitPoint, target);

            if (VoxelWorldManager.Instance != null)
            {
                float craterR = Mathf.Clamp(_compiled.areaRadius * 0.9f, 1.8f, 5.5f);
                VoxelWorldManager.Instance.ExplodeRadius(hitPoint, craterR, 0.35f);
            }

            AudioController.PlayClip3D(_impactClip, hitPoint, 0.85f);
            InvokeImpactCallbackOnce(hitPoint);
            _terminated = true;
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (_isProjectile && !_impactCallbackInvoked)
                InvokeImpactCallbackOnce(transform.position);
        }

        private void InvokeImpactCallbackOnce(Vector3 pos)
        {
            if (_impactCallbackInvoked) return;
            _impactCallbackInvoked = true;
            _onImpactCallback?.Invoke(pos);
        }

        private void ApplyDirectImpactImpulse(CombatantIdentity target)
        {
            PhysicsImpulseReceiver imp = target.GetComponent<PhysicsImpulseReceiver>();
            if (imp == null) return;

            if (Mathf.Abs(_compiled.impulseForce) > 0.5f && _rb != null && _rb.linearVelocity.sqrMagnitude > 0.1f)
            {
                Vector3 pushDir = _compiled.impulseForce >= 0f ? _rb.linearVelocity.normalized : -_rb.linearVelocity.normalized;
                imp.AddImpulse(pushDir * Mathf.Abs(_compiled.impulseForce) + Vector3.up * 2.5f);
            }

            if (_compiled.HasWhileActive("ShrinkTarget"))
                imp.ApplyTemporaryScale(0.5f, 4f);
        }

        private void ExecuteOnHitBehaviors(Vector3 hitPoint, CombatantIdentity directTarget)
        {
            float r = Mathf.Max(1.5f, _compiled.areaRadius);
            Color burstCol = _compiled.PrimaryColor;

            if (_compiled.HasOnHit("ExplodeArea"))
            {
                ArcaneCombatUtils.SpawnBurst(hitPoint, r, burstCol, _material);
                ApplyAreaEffect(hitPoint, r, _compiled.damage * 0.7f, Vector3.zero, pullToCenter: false, liftUp: false, crushDown: false);
            }

            if (_compiled.HasOnHit("PullCenter"))
            {
                ArcaneCombatUtils.SpawnBurst(hitPoint, r, _compiled.SecondaryColor, _material);
                ApplyAreaEffect(hitPoint, r, _compiled.damage * 0.35f, Vector3.zero, pullToCenter: true, liftUp: false, crushDown: false);
            }

            if (_compiled.HasOnHit("LaunchUpward"))
            {
                ApplyAreaEffect(hitPoint, r, _compiled.damage * 0.35f, Vector3.zero, pullToCenter: false, liftUp: true, crushDown: false);
            }

            if (_compiled.HasOnHit("CrushDown"))
            {
                ApplyAreaEffect(hitPoint, r, _compiled.damage * 0.45f, Vector3.zero, pullToCenter: false, liftUp: false, crushDown: true);
            }

            if (_compiled.HasOnHit("SpawnBarrier"))
            {
                GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.name = "AtelierHitBarrier";
                wall.transform.position = hitPoint + Vector3.up * 1.3f;
                wall.transform.localScale = new Vector3(Mathf.Clamp(r, 2f, 5f), 2.6f, 0.55f);
                MeshRenderer mr = wall.GetComponent<MeshRenderer>();
                if (mr != null && _material != null)
                {
                    Material m = new Material(_material);
                    m.color = burstCol;
                    if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", burstCol);
                    mr.sharedMaterial = m;
                }
                Destroy(wall, Mathf.Clamp(_compiled.duration, 2f, 7f));
            }

            if (_compiled.HasOnHit("ChainLightning"))
            {
                CombatantIdentity[] all = FindObjectsByType<CombatantIdentity>();
                int jumps = 0;
                for (int i = 0; i < all.Length && jumps < 3; i++)
                {
                    if (all[i] == directTarget || !ArcaneCombatUtils.IsEnemy(_owner, all[i])) continue;
                    if ((all[i].transform.position - hitPoint).sqrMagnitude <= r * r * 2.25f)
                    {
                        ArcaneCombatUtils.Damage(all[i], _compiled.damage * 0.55f, all[i].transform.position + Vector3.up, _owner, "ChainLightning");
                        ArcaneCombatUtils.SpawnBurst(all[i].transform.position + Vector3.up, 1.2f, _compiled.SecondaryColor, _material);
                        jumps++;
                    }
                }
            }
        }

        private void ApplyAreaEffect(Vector3 center, float radius, float dmg, Vector3 extraImpulse, bool pullToCenter, bool liftUp, bool crushDown)
        {
            CombatantIdentity[] all = FindObjectsByType<CombatantIdentity>();
            float sqrR = radius * radius;
            float force = Mathf.Max(10f, Mathf.Abs(_compiled.impulseForce));

            for (int i = 0; i < all.Length; i++)
            {
                CombatantIdentity t = all[i];
                if (!ArcaneCombatUtils.IsEnemy(_owner, t)) continue;
                Vector3 toCenter = center - t.transform.position;
                if (toCenter.sqrMagnitude > sqrR) continue;

                if (dmg > 0.1f)
                    ArcaneCombatUtils.Damage(t, dmg, t.transform.position + Vector3.up, _owner, "AtelierArea");

                PhysicsImpulseReceiver imp = t.GetComponent<PhysicsImpulseReceiver>();
                if (imp != null)
                {
                    if (pullToCenter) imp.AddImpulse(toCenter.normalized * force);
                    if (liftUp) imp.AddImpulse(Vector3.up * force);
                    if (crushDown) imp.AddImpulse(Vector3.down * force);
                    if (extraImpulse.sqrMagnitude > 0.01f) imp.AddImpulse(extraImpulse);
                }
            }
        }
    }
}
