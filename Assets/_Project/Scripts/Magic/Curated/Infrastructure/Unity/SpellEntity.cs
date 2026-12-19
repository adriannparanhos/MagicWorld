using Fusion;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Infrastructure.Audio;
using MagicWorld.Magic.Curated.Application;
using MagicWorld.Magic.Curated.Domain;
using MagicWorld.Networking;
using UnityEngine;

namespace MagicWorld.Magic.Curated.Infrastructure
{
    /// <summary>
    /// Entidade viva de magia (NetworkBehaviour preparado para Photon Fusion 2 / StateAuthority).
    /// Funciona tanto instanciada via NetworkRunner.Spawn quanto localmente em testes/offline.
    /// </summary>
    public sealed class SpellEntity : NetworkBehaviour, ISpellEntityContext
    {
        private SpellData _data;
        private ISpellBehavior _behavior;
        private SpellVisualProxy _visualProxy;
        private GameObject _ownerObject;
        private PlayerRef _casterRef;
        private AudioSource _loopAudioSource;

        private float _integrity;
        private float _maxIntegrity;
        private float _age;
        private bool _consumed;
        private bool _isAuthoritativeCaster = true;

        public string SpellId => _data != null ? _data.spellId : string.Empty;
        public string DisplayName => _data != null ? _data.displayName : name;
        public SpellArchetype Archetype => _data != null ? _data.archetype : SpellArchetype.Projectile;
        public SpellInteractionTag Tags => _data != null ? _data.interactionTags : SpellInteractionTag.None;
        public Transform Transform => transform;
        public GameObject GameObject => gameObject;
        public GameObject OwnerObject => _ownerObject;
        public PlayerRef CasterRef => _casterRef;
        public bool HasAuthority => _isAuthoritativeCaster;
        public bool IsConsumed => _consumed;

        public float Damage => _data != null ? _data.damage : 0f;
        public float Range => _data != null ? _data.range : 25f;
        public float Speed => _data != null ? _data.speed : 0f;
        public float Radius => _data != null ? _data.radius : 1.5f;
        public float Duration => _data != null ? _data.duration : 2.5f;
        public float Integrity => _integrity;
        public float ForceStrength => _data != null ? _data.forceStrength : 0f;
        public Color PrimaryColor => _data != null ? _data.primaryColor : Color.white;

        public Vector3 Velocity { get; set; }
        public SpellData Data => _data;

        public void Initialize(SpellData data, SpellCastContext castContext)
        {
            _data = data;
            _ownerObject = castContext.OwnerObject;
            _casterRef = castContext.CasterRef;
            NetworkMagePlayer ownerMage = _ownerObject != null ? _ownerObject.GetComponent<NetworkMagePlayer>() : null;
            _isAuthoritativeCaster = ownerMage == null || ownerMage.Object == null || !ownerMage.Object.IsValid || ownerMage.HasStateAuthority;
            _maxIntegrity = Mathf.Max(1f, data.integrity);
            _integrity = _maxIntegrity;
            _age = 0f;
            _consumed = false;

            name = $"SpellEntity_{data.spellId}";

            _visualProxy = GetComponent<SpellVisualProxy>();
            if (_visualProxy == null) _visualProxy = gameObject.AddComponent<SpellVisualProxy>();
            _visualProxy.AttachVisual(data.visualPrefab, data.primaryColor, applyTintOverride: false);

            _behavior = SpellBehaviorFactory.Create(data);
            _behavior.Initialize(this, castContext);

            // Canal 3: Som contínuo em loop anexado à SpellEntity ativa
            if (data.audioProfile.loopEffectClip != null)
            {
                float loopVol = data.audioProfile.loopVolume > 0f ? data.audioProfile.loopVolume : 0.48f;
                float minP = data.audioProfile.minPitch > 0.1f ? data.audioProfile.minPitch : 0.94f;
                float maxP = data.audioProfile.maxPitch > 0.1f ? data.audioProfile.maxPitch : 1.06f;
                _loopAudioSource = AudioPoolService.EnsureInstance().AttachLoop3D(data.audioProfile.loopEffectClip, transform, loopVol, minP, maxP);
            }
        }

        private void Update()
        {
            if (_consumed || _behavior == null) return;
            float dt = Time.deltaTime;
            _age += dt;

            _behavior.Tick(this, dt);

            if (_age >= Duration)
            {
                ConsumeAndDestroy();
            }
        }

        public void ApplyExternalAcceleration(Vector3 acceleration, float dt)
        {
            Velocity += acceleration * dt;
        }

        public void ReflectDirection(Vector3 surfaceNormal, GameObject newOwner, PlayerRef newCaster)
        {
            Vector3 n = surfaceNormal.sqrMagnitude > 0.001f ? surfaceNormal.normalized : -transform.forward;
            if (Velocity.sqrMagnitude > 0.01f)
            {
                Velocity = Vector3.Reflect(Velocity, n) * 1.15f;
                transform.rotation = Quaternion.LookRotation(Velocity.normalized, Vector3.up);
            }
            else
            {
                transform.rotation = Quaternion.LookRotation(n, Vector3.up);
            }
            _ownerObject = newOwner;
            _casterRef = newCaster;
            _age = 0f; // Renova tempo de vida ao ser refletido
        }

        public void ApplyIntegrityDamage(float amount)
        {
            if (_consumed || amount <= 0f) return;
            _integrity -= amount;
            if (_visualProxy != null && _maxIntegrity > 0f)
                _visualProxy.SetIntegrityRatio(_integrity / _maxIntegrity);

            if (_integrity <= 0f)
            {
                Debug.Log($"[SpellEntity] {DisplayName} derreteu/quebrou (Integridade = 0)!");
                ConsumeAndDestroy();
            }
        }

        public void ConsumeAndDestroy()
        {
            if (_consumed) return;
            _consumed = true;

            // Encerra som de loop com fade-out suave
            if (_loopAudioSource != null && AudioPoolService.Instance != null)
            {
                float fade = _data != null && _data.audioProfile.loopFadeOutSeconds > 0.05f ? _data.audioProfile.loopFadeOutSeconds : 0.30f;
                AudioPoolService.Instance.StopLoopWithFade(_loopAudioSource, fade);
                _loopAudioSource = null;
            }

            // Canal 4: Som de Impacto + VFX de Impacto
            if (_data != null && (_data.archetype == SpellArchetype.Projectile || _data.archetype == SpellArchetype.Nova || _data.archetype == SpellArchetype.Singularity))
            {
                SpellVisualProxy.SpawnImpactPlaceholder(_data.impactPrefab, transform.position, PrimaryColor, Radius);
                PlayHitImpactAudio(transform.position);
            }

            if (Object != null && Object.IsValid && Runner != null && Object.HasStateAuthority)
            {
                Runner.Despawn(Object);
            }
            else
            {
                Destroy(gameObject);
            }
        }

        private void PlayHitImpactAudio(Vector3 pos)
        {
            if (_data == null || _data.audioProfile.hitImpactClip == null) return;
            float vol = _data.audioProfile.volume > 0f ? _data.audioProfile.volume : 0.85f;
            float minP = _data.audioProfile.minPitch > 0.1f ? _data.audioProfile.minPitch : 0.92f;
            float maxP = _data.audioProfile.maxPitch > 0.1f ? _data.audioProfile.maxPitch : 1.08f;
            AudioPoolService.EnsureInstance().Play3D(_data.audioProfile.hitImpactClip, pos, vol, minP, maxP);
        }

        private void OnTriggerEnter(Collider other)
        {
            HandleCollision(other, Time.fixedDeltaTime);
        }

        private void OnTriggerStay(Collider other)
        {
            if ((Tags & (SpellInteractionTag.Heat | SpellInteractionTag.Water)) != 0)
            {
                ISpellEntityContext otherSpell = other != null ? other.GetComponentInParent<ISpellEntityContext>() : null;
                if (otherSpell != null && !ReferenceEquals(otherSpell, this))
                {
                    SpellInteractionResolver.Instance?.ResolveSpellVsSpell(this, otherSpell, Time.fixedDeltaTime);
                }
            }
        }

        private void HandleCollision(Collider other, float dt)
        {
            if (_consumed || other == null) return;
            if (_ownerObject != null && other.transform.IsChildOf(_ownerObject.transform)) return;

            // 1. Spell vs Spell (Mediator: Camadas 1 e 2)
            ISpellEntityContext otherSpell = other.GetComponentInParent<ISpellEntityContext>();
            if (otherSpell != null && !ReferenceEquals(otherSpell, this))
            {
                if (SpellInteractionResolver.Instance != null &&
                    SpellInteractionResolver.Instance.ResolveSpellVsSpell(this, otherSpell, dt))
                {
                    return;
                }
            }

            // 2. Spell vs Jogador PvP (RPC_TakeDamage em GameMode.Shared!) ou Alvo Local (IDamageable)
            if (HasAuthority && Damage > 0f)
            {
                float mult = SpellInteractionResolver.Instance != null
                    ? SpellInteractionResolver.Instance.ResolveConductiveDamageMultiplier(this, other.transform.position, other.gameObject)
                    : 1f;
                float finalDmg = Damage * mult;

                NetworkCombatant netCombatant = other.GetComponentInParent<NetworkCombatant>();
                if (netCombatant != null && netCombatant.gameObject != _ownerObject)
                {
                    if (netCombatant.Object != null && netCombatant.Object.IsValid)
                        netCombatant.RPC_TakeDamage(finalDmg, _casterRef, transform.position);
                    else
                        netCombatant.ApplyAuthoritativeDamage(new DamageContext("Mage", TeamId.None, finalDmg, transform.position, SpellId), allowSelfDamage: false);
                    PlayHitImpactAudio(transform.position);
                }
                else
                {
                    IDamageable dmg = other.GetComponentInParent<IDamageable>();
                    if (dmg != null)
                    {
                        CombatantIdentity ownerId = _ownerObject != null ? _ownerObject.GetComponent<CombatantIdentity>() : null;
                        string attackerId = ownerId != null ? ownerId.PlayerId : "Mage";
                        TeamId team = ownerId != null ? ownerId.TeamId : TeamId.TeamA;
                        dmg.TakeDamage(new DamageContext(attackerId, team, finalDmg, transform.position, SpellId));
                        PlayHitImpactAudio(transform.position);
                    }
                }
            }

            // 3. Spell vs Mundo/Terreno
            if (otherSpell == null)
            {
                _behavior?.OnHitWorld(this, transform.position, Vector3.up, other);
            }
        }
    }
}
