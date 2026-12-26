using MagicWorld.Audio;
using MagicWorld.Core;
using MagicWorld.VoxelWorld;
using UnityEngine;

namespace MagicWorld.Combat
{
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(SphereCollider))]
    [RequireComponent(typeof(MeshRenderer))]
    public sealed class SpellProjectile : MonoBehaviour, MagicWorld.Magic.Execution.IClashableProjectile
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private Rigidbody _rigidbody;
        private MeshRenderer _meshRenderer;
        private MaterialPropertyBlock _propertyBlock;

        private GameObject _ownerObject;
        private CombatantIdentity _ownerIdentity;
        private Fusion.PlayerRef _casterRef;
        private int _projectileId;
        private int _powerLevel = 1;
        private string _attackerId;
        private TeamId _attackerTeam;
        private string _spellId;
        private float _damage;
        private AudioClip _impactClip;
        private float _volume;
        private bool _hasImpacted;
        private bool _telekinesisHeld;

        public GameObject OwnerObject => _ownerObject;
        public bool IsTelekinesisHeld => _telekinesisHeld;
        public Vector3 CurrentVelocity => _rigidbody != null ? _rigidbody.linearVelocity : transform.forward;
        public int ProjectileId => _projectileId;
        public int PowerLevel => _powerLevel;
        public CombatantIdentity OwnerIdentity => _ownerIdentity;
        public Fusion.PlayerRef CasterRef => _casterRef;
        public Vector3 CurrentPosition => transform.position;
        public bool IsClashActive => !_hasImpacted && !_telekinesisHeld && gameObject.activeInHierarchy;

        public void SetTelekinesisHeld(bool held)
        {
            _telekinesisHeld = held;
            if (held)
            {
                _lifeRemaining = Mathf.Max(_lifeRemaining, 6.0f);
                if (_rigidbody != null) _rigidbody.linearVelocity = Vector3.zero;
            }
        }

        public void ReleaseTelekinesisThrow(Vector3 direction, float throwSpeed, CombatantIdentity newOwner, Fusion.PlayerRef newCasterRef)
        {
            _telekinesisHeld = false;
            if (_hasImpacted || _rigidbody == null) return;
            Vector3 dir = direction.sqrMagnitude > 0.001f ? direction.normalized : transform.forward;
            float speed = Mathf.Max(throwSpeed, 34f);
            _rigidbody.linearVelocity = dir * speed;
            transform.rotation = Quaternion.LookRotation(dir);
            _lifeRemaining = 4.5f;
            _powerLevel = Mathf.Max(_powerLevel + 1, 2);
            _damage = Mathf.Max(_damage * 1.25f, 22f);
            _casterRef = newCasterRef;
            if (newOwner != null)
            {
                _ownerIdentity = newOwner;
                _ownerObject = newOwner.gameObject;
                _attackerId = newOwner.PlayerId;
                _attackerTeam = newOwner.TeamId;
            }
        }

        public void ReducePowerFromClash(int newPowerLevel, float damageRatio)
        {
            _powerLevel = Mathf.Max(1, newPowerLevel);
            _damage = Mathf.Max(4f, _damage * Mathf.Clamp01(damageRatio));
        }

        public void ShatterFromClash(Vector3 clashPoint)
        {
            if (_hasImpacted) return;
            ReleaseOrDestroy();
        }

        public void ApplyParryReflect(Vector3 newDirection, CombatantIdentity newOwner, Fusion.PlayerRef newCasterRef, float speedMult = 1.30f, int powerBonus = 1)
        {
            if (_hasImpacted || _rigidbody == null) return;
            float speed = Mathf.Max(14f, _rigidbody.linearVelocity.magnitude) * speedMult;
            Vector3 dir = newDirection.sqrMagnitude > 0.001f ? newDirection.normalized : -transform.forward;
            _rigidbody.linearVelocity = dir * speed;
            transform.rotation = Quaternion.LookRotation(dir);
            _lifeRemaining = Mathf.Max(_lifeRemaining, 3.0f);
            _powerLevel += Mathf.Max(1, powerBonus);
            _casterRef = newCasterRef;
            if (newOwner != null)
            {
                _ownerIdentity = newOwner;
                _ownerObject = newOwner.gameObject;
                _attackerId = newOwner.PlayerId;
                _attackerTeam = newOwner.TeamId;
            }
        }

        public static Vector3 SafeClosestPoint(Collider col, Vector3 point)
        {
            if (col == null) return point;
            if (col is MeshCollider mc && !mc.convex)
                return col.bounds.ClosestPoint(point);
            return col.ClosestPoint(point);
        }

        public void Reflect(Vector3 newDirection, CombatantIdentity newOwner)
        {
            if (_hasImpacted || _rigidbody == null) return;
            float speed = Mathf.Max(12f, _rigidbody.linearVelocity.magnitude);
            Vector3 dir = newDirection.sqrMagnitude > 0.001f ? newDirection.normalized : -transform.forward;
            _rigidbody.linearVelocity = dir * speed;
            transform.rotation = Quaternion.LookRotation(dir);
            _lifeRemaining = Mathf.Max(_lifeRemaining, 2.5f);
            if (newOwner != null)
            {
                _ownerObject = newOwner.gameObject;
                _attackerId = newOwner.PlayerId;
                _attackerTeam = newOwner.TeamId;
            }
        }

        public void DeflectOutward(Vector3 outwardDir)
        {
            if (_hasImpacted || _rigidbody == null) return;
            float speed = Mathf.Max(12f, _rigidbody.linearVelocity.magnitude);
            Vector3 dir = outwardDir.sqrMagnitude > 0.001f ? outwardDir.normalized : -transform.forward;
            _rigidbody.linearVelocity = dir * speed;
            transform.rotation = Quaternion.LookRotation(dir);
        }

        private void Awake()
        {
            _rigidbody = GetComponent<Rigidbody>();
            _rigidbody.useGravity = false;
            _rigidbody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            SphereCollider sphereCollider = GetComponent<SphereCollider>();
            sphereCollider.isTrigger = true;

            _meshRenderer = GetComponent<MeshRenderer>();
            _propertyBlock = new MaterialPropertyBlock();
        }

        public void Initialize(SpellData spellData, Vector3 direction, CombatantIdentity ownerIdentity)
        {
            if (spellData == null)
            {
                Destroy(gameObject);
                return;
            }

            _ownerIdentity = ownerIdentity;
            _ownerObject = ownerIdentity != null ? ownerIdentity.gameObject : null;
            _attackerId = ownerIdentity != null ? ownerIdentity.PlayerId : string.Empty;
            _attackerTeam = ownerIdentity != null ? ownerIdentity.TeamId : TeamId.None;
            _spellId = spellData.SpellId;
            _damage = spellData.Damage;
            _impactClip = spellData.ImpactClip;
            _volume = spellData.Volume;
            _hasImpacted = false;
            _powerLevel = 1; // LMB Fireball = PowerLevel 1

            Fusion.NetworkObject ownerNet = _ownerObject != null ? _ownerObject.GetComponent<Fusion.NetworkObject>() : null;
            _casterRef = (ownerNet != null && ownerNet.IsValid)
                ? (ownerNet.StateAuthority != Fusion.PlayerRef.None ? ownerNet.StateAuthority : ownerNet.InputAuthority)
                : Fusion.PlayerRef.None;
            _projectileId = MagicWorld.Magic.Execution.SpellClashSystem.AllocateProjectileId();
            MagicWorld.Magic.Execution.SpellClashSystem.RegisterProjectile(this);

            Vector3 normalizedDir = direction.sqrMagnitude > 0.0001f ? direction.normalized : transform.forward;
            transform.rotation = Quaternion.LookRotation(normalizedDir);
            _rigidbody.linearVelocity = normalizedDir * spellData.ProjectileSpeed;
            _lifeRemaining = Mathf.Max(0.1f, spellData.Lifetime);

            ApplyVisualColor(spellData.SpellColor);
        }

        private float _lifeRemaining;

        private void Update()
        {
            if (_hasImpacted || _telekinesisHeld) return;
            _lifeRemaining -= Time.deltaTime;
            if (_lifeRemaining <= 0f)
            {
                _hasImpacted = true;
                var fireProf = MagicWorld.Magic.Core.ElementalFusionResolver.GetBaseProfile(MagicWorld.Magic.Core.MagicElement.Ignis);
                MagicWorld.Magic.Visuals.ElementalEndExplosionVfx.Spawn(fireProf, transform.position, baseScale: 0.78f);
                if (_impactClip != null) AudioController.PlayClip3D(_impactClip, transform.position, _volume * 0.7f);
                ReleaseOrDestroy();
            }
        }

        private void ReleaseOrDestroy()
        {
            _hasImpacted = true;
            MagicWorld.Magic.Execution.SpellClashSystem.UnregisterProjectile(this);
            if (_rigidbody != null) _rigidbody.linearVelocity = Vector3.zero;
            if (!MagicWorld.Magic.Visuals.SpellObjectPool.Release(gameObject))
            {
                Destroy(gameObject);
            }
        }

        private void OnDestroy()
        {
            MagicWorld.Magic.Execution.SpellClashSystem.UnregisterProjectile(this);
        }

        private void ApplyVisualColor(Color color)
        {
            if (_meshRenderer == null)
            {
                return;
            }

            _meshRenderer.GetPropertyBlock(_propertyBlock);
            _propertyBlock.SetColor(BaseColorId, color);
            _propertyBlock.SetColor(EmissionColorId, color * 2.2f);
            _meshRenderer.SetPropertyBlock(_propertyBlock);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (_hasImpacted || _telekinesisHeld || other == null)
            {
                return;
            }

            // Spell Clash: colisão Projétil x Projétil inimigo no ar!
            MagicWorld.Magic.Execution.IClashableProjectile otherProj = other.GetComponentInParent<MagicWorld.Magic.Execution.IClashableProjectile>();
            if (otherProj != null && !ReferenceEquals(otherProj, this))
            {
                if (MagicWorld.Magic.Execution.SpellClashSystem.TryResolveProjectileClash(this, otherProj))
                    return;
            }

            // Gatilho 2 de Armadilha: LMB (Fireball) de qualquer jogador (inclusive o dono) detona SpellTrap armada!
            MagicWorld.Magic.Execution.SpellTrap hitTrap = other.GetComponentInParent<MagicWorld.Magic.Execution.SpellTrap>();
            if (hitTrap != null)
            {
                if (!hitTrap.IsArmed) return;
                _hasImpacted = true;
                hitTrap.TriggerTrap(transform.position);
                if (_impactClip != null) AudioController.PlayClip3D(_impactClip, transform.position, _volume);
                ReleaseOrDestroy();
                return;
            }

            if (other.isTrigger)
            {
                return;
            }

            if (_ownerObject != null && (other.gameObject == _ownerObject || other.transform.IsChildOf(_ownerObject.transform)))
            {
                return;
            }

            _hasImpacted = true;

            Vector3 hitPoint = SafeClosestPoint(other, transform.position);

            // LMB Fireball (Ignis) interage com VALLUM inimigo e CARCER (quebra CARCER de Ventus!)
            MagicWorld.Magic.Execution.QuadraVallumBehaviour hitVallum = other.GetComponentInParent<MagicWorld.Magic.Execution.QuadraVallumBehaviour>();
            if (hitVallum != null && !hitVallum.IsBroken && hitVallum.Owner != _ownerIdentity)
                hitVallum.AbsorbHit(_damage, hitPoint);
            MagicWorld.Magic.Execution.QuadraCarcerBehaviour.NotifyHitNearPosition(
                hitPoint, 1.8f, _ownerIdentity, MagicWorld.Magic.Core.MagicElement.Ignis, null, _damage, null);
            Fusion.NetworkObject ownerNetObj = _ownerObject != null ? _ownerObject.GetComponent<Fusion.NetworkObject>() : null;
            bool isOwnerAuthority = !MagicWorld.Networking.NetworkAuthorityContext.IsOnline ||
                                    (ownerNetObj != null && ownerNetObj.IsValid && ownerNetObj.HasStateAuthority) ||
                                    (ownerNetObj == null && MagicWorld.Networking.NetworkAuthorityContext.IsAuthoritative);

            if (isOwnerAuthority)
            {
                MagicWorld.Networking.NetworkCombatant targetNet = other.GetComponentInParent<MagicWorld.Networking.NetworkCombatant>();
                if (targetNet != null && targetNet.Object != null && targetNet.Object.IsValid && !targetNet.HasStateAuthority)
                {
                    Fusion.PlayerRef attackerRef = (ownerNetObj != null && ownerNetObj.IsValid)
                        ? (ownerNetObj.StateAuthority != Fusion.PlayerRef.None ? ownerNetObj.StateAuthority : ownerNetObj.InputAuthority)
                        : Fusion.PlayerRef.None;
                    targetNet.RPC_TakeDamage(_damage, attackerRef, hitPoint);
                }
                else
                {
                    IDamageable damageable = other.GetComponentInParent<IDamageable>();
                    if (damageable != null)
                    {
                        DamageContext context = new DamageContext(
                            _attackerId,
                            _attackerTeam,
                            _damage,
                            hitPoint,
                            _spellId);
                        damageable.TakeDamage(context);
                    }
                }

                float craterR = _damage >= 20f ? 2.5f : 1.35f;
                if (MagicWorld.Networking.VoxelNetworkManager.Instance != null &&
                    MagicWorld.Networking.VoxelNetworkManager.Instance.Object != null &&
                    MagicWorld.Networking.VoxelNetworkManager.Instance.Object.IsValid)
                {
                    MagicWorld.Networking.VoxelNetworkManager.Instance.RequestExplodeRadius(hitPoint, craterR, 0.35f);
                }
                else if (VoxelWorldManager.Instance != null)
                {
                    VoxelWorldManager.Instance.ExplodeRadius(hitPoint, craterR, 0.35f);
                }
            }

            if (_impactClip != null)
            {
                AudioController.PlayClip3D(_impactClip, hitPoint, _volume);
            }

            ReleaseOrDestroy();
        }
    }
}
