using System.Collections.Generic;
using Fusion;
using MagicWorld.ArcaneLanguage;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Magic.Audio;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Visuals;
using MagicWorld.Networking;
using UnityEngine;

namespace MagicWorld.Magic.Execution
{
    /// <summary>
    /// Controlador real dos 7 efeitos elementais de ORBIS (Aura / Defesa / Mobilidade) no conjurador:
    /// - Terra: Escudo +60 HP absorvível + placas orbitais (Flyweight MaterialPropertyBlock)
    /// - Ventus: Levitação / voo curto + 1.4x velocidade
    /// - Ignis: Manto de chamas com DoT em inimigos próximos
    /// - Aqua: Bolha protetora (35% redução de dano, limpa queimadura e empurra inimigos)
    /// - Lux: Escudo refletor que devolve projéteis inimigos invertendo direção e dono
    /// - Umbra: Manto de sombras (stealth semitransparente + dreno de vida de proximidade)
    /// - Gravis: Campo repulsor que desvia projéteis para fora e anula knockback
    /// Suporta os 3 modos: Flux (contínuo 5-6s), Pulsus (ondas periódicas) e Fragor (retaliação/estouro ao expirar ou quebrar escudo).
    /// </summary>
    public sealed class OrbisAuraBehaviour : MonoBehaviour
    {
        private MagicCircleData _circle;
        private ResolvedElementProfile _profile;
        private CombatantIdentity _owner;
        private ModularSpellExecutor _executor;
        private NetworkCombatant _ownerCombatant;
        private NetworkMagePlayer _ownerMage;

        private float _duration;
        private float _elapsed;
        private float _tickTimer;
        private float _pulseTimer;
        private bool _retaliated;
        private Transform _orbitPlatesRoot;
        private readonly HashSet<int> _reflectedIds = new HashSet<int>();

        public MagicElement Element => _circle != null ? _circle.element : MagicElement.None;
        public SpellEffectMode EffectMode => _circle != null ? _circle.effectMode : SpellEffectMode.Flux;

        public void Initialize(
            MagicCircleData circle,
            ResolvedElementProfile profile,
            CombatantIdentity owner,
            ModularSpellExecutor executor,
            float duration)
        {
            _circle = circle;
            _profile = profile;
            _owner = owner;
            _executor = executor;
            _duration = Mathf.Max(1.2f, duration);

            if (_owner != null)
            {
                _ownerCombatant = _owner.GetComponent<NetworkCombatant>();
                _ownerMage = _owner.GetComponent<NetworkMagePlayer>();
            }

            ApplyInitialElementalEffect();

            if (_circle.effectMode == SpellEffectMode.Fragor && _ownerCombatant != null)
            {
                // Fragor sempre concede um pequeno escudo de retaliação (ou usa o escudo da Terra)
                if (_circle.element != MagicElement.Terra)
                    _ownerCombatant.GrantShield(30f, _duration);
                _ownerCombatant.OnShieldBroken += HandleShieldBrokenRetaliation;
            }
        }

        private void OnDestroy()
        {
            if (_ownerCombatant != null)
                _ownerCombatant.OnShieldBroken -= HandleShieldBrokenRetaliation;
        }

        private void ApplyInitialElementalEffect()
        {
            if (_owner == null) return;
            bool canApplySelf = IsOwnerLocalOrOffline();

            switch (_circle.element)
            {
                case MagicElement.Terra:
                    if (canApplySelf && _ownerCombatant != null)
                        _ownerCombatant.GrantShield(60f, _duration);
                    SpawnOrbitingRockPlates();
                    break;

                case MagicElement.Ventus:
                    if (canApplySelf && _ownerMage != null)
                        _ownerMage.ActivateVentusFlight(_duration, speedMult: 1.4f, initialLift: 5.2f);
                    break;

                case MagicElement.Aqua:
                    if (canApplySelf && _ownerCombatant != null)
                    {
                        _ownerCombatant.GrantDamageReduction(0.35f, _duration);
                        _ownerCombatant.CleanseBurn();
                    }
                    PushNearbyEnemies(radius: 4.2f, force: 11f);
                    break;

                case MagicElement.Umbra:
                    if (canApplySelf && _ownerMage != null)
                        _ownerMage.ActivateStealth(_duration);
                    break;

                case MagicElement.Gravis:
                    if (canApplySelf && _ownerMage != null)
                        _ownerMage.ActivateKnockbackImmunity(_duration);
                    break;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _elapsed += dt;

            if (_owner != null)
                transform.position = _owner.transform.position + Vector3.up * 0.95f;

            if (_orbitPlatesRoot != null)
                _orbitPlatesRoot.Rotate(0f, 110f * dt, 0f, Space.Self);

            // Lux: reflete projéteis inimigos | Gravis: desvia projéteis inimigos para fora
            if (_circle.element == MagicElement.Lux || _circle.element == MagicElement.Gravis)
            {
                ProcessIncomingProjectiles(reflectToSender: _circle.element == MagicElement.Lux);
            }

            // Ticks periódicos elementais (Ignis DoT, Umbra lifesteal, Aqua push)
            _tickTimer -= dt;
            if (_tickTimer <= 0f)
            {
                _tickTimer = 0.55f;
                TickElementalAura();
            }

            // Modo Pulsus: ondas periódicas de repulsão/dano
            if (_circle.effectMode == SpellEffectMode.Pulsus)
            {
                _pulseTimer -= dt;
                if (_pulseTimer <= 0f)
                {
                    _pulseTimer = 1.15f;
                    TriggerPulsusWave();
                }
            }

            // Modo Fragor: estoura ao expirar se ainda não retaliou
            if (_circle.effectMode == SpellEffectMode.Fragor && !_retaliated && _elapsed >= _duration - 0.12f)
            {
                TriggerFragorRetaliation();
            }
        }

        private void TickElementalAura()
        {
            if (_owner == null || !IsOwnerLocalOrOffline()) return;
            Vector3 center = transform.position;

            if (_circle.element == MagicElement.Ignis)
            {
                Collider[] hits = Physics.OverlapSphere(center, 4.3f);
                PlayerRef attackerRef = GetOwnerPlayerRef();
                for (int i = 0; i < hits.Length; i++)
                {
                    CombatantIdentity target = hits[i].GetComponentInParent<CombatantIdentity>();
                    if (target == null || target == _owner) continue;

                    DealDamageToTarget(target, 6f, target.transform.position + Vector3.up);
                    NetworkCombatant nc = target.GetComponent<NetworkCombatant>();
                    if (nc != null) nc.RequestApplyBurn(dps: 7f, duration: 2.5f, attacker: attackerRef, attackerId: _owner.PlayerId);
                }
            }
            else if (_circle.element == MagicElement.Umbra)
            {
                Collider[] hits = Physics.OverlapSphere(center, 3.8f);
                float totalDrained = 0f;
                for (int i = 0; i < hits.Length; i++)
                {
                    CombatantIdentity target = hits[i].GetComponentInParent<CombatantIdentity>();
                    if (target == null || target == _owner) continue;

                    DealDamageToTarget(target, 5.5f, target.transform.position + Vector3.up);
                    totalDrained += 4.5f;
                }
                if (totalDrained > 0f && _ownerCombatant != null)
                    _ownerCombatant.HealOnHost(totalDrained);
            }
            else if (_circle.element == MagicElement.Aqua)
            {
                PushNearbyEnemies(radius: 3.6f, force: 7.5f);
            }
        }

        private void TriggerPulsusWave()
        {
            Vector3 center = transform.position;
            ArcaneCombatUtils.SpawnBurst(center, 4.4f, _profile != null ? _profile.PrimaryColor : Color.cyan, null);
            if (!IsOwnerLocalOrOffline()) return;

            if (_executor != null && _profile != null)
                _executor.ApplyAreaEffectAuthoritative(center, 4.6f, _profile, _owner, _profile.BaseDamage * 0.40f);
            PushNearbyEnemies(radius: 4.8f, force: 11f);
        }

        private void HandleShieldBrokenRetaliation()
        {
            if (_retaliated) return;
            TriggerFragorRetaliation();
        }

        private void TriggerFragorRetaliation()
        {
            if (_retaliated) return;
            _retaliated = true;

            Vector3 center = transform.position;
            SpellVisualAssembler.SpawnImpactExplosion(_profile, center, scale: 1.15f, withShockwaveDome: true);
            SpellAudioLibrary.PlayImpact(_profile, center);

            if (IsOwnerLocalOrOffline() && _executor != null && _profile != null)
            {
                _executor.ApplyAreaEffectAuthoritative(center, 5.8f, _profile, _owner, _profile.BaseDamage * 1.15f);
                PushNearbyEnemies(radius: 5.8f, force: 14f);
            }
        }

        private void ProcessIncomingProjectiles(bool reflectToSender)
        {
            Vector3 center = transform.position;
            Collider[] hits = Physics.OverlapSphere(center, 3.6f, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i];
                if (col == null) continue;

                // 1) Projéteis LMB (SpellProjectile)
                SpellProjectile sp = col.GetComponentInParent<SpellProjectile>();
                if (sp != null && sp.OwnerObject != (_owner != null ? _owner.gameObject : null))
                {
                    int key = sp.gameObject.GetHashCode();
                    if (_reflectedIds.Add(key))
                    {
                        Vector3 outward = (sp.transform.position - center);
                        outward = outward.sqrMagnitude > 0.01f ? outward.normalized : -sp.CurrentVelocity.normalized;
                        if (reflectToSender)
                            sp.Reflect(-sp.CurrentVelocity.normalized, _owner);
                        else
                            sp.DeflectOutward(outward);
                        SpellAudioLibrary.PlayImpact(_profile, sp.transform.position);
                    }
                    continue;
                }

                // 2) Projéteis Modulares (Trias)
                ModularProjectileDriver mp = col.GetComponentInParent<ModularProjectileDriver>();
                if (mp != null && mp.Owner != _owner)
                {
                    int key = mp.gameObject.GetHashCode();
                    if (_reflectedIds.Add(key))
                    {
                        Vector3 outward = (mp.transform.position - center);
                        outward = outward.sqrMagnitude > 0.01f ? outward.normalized : -mp.CurrentVelocity.normalized;
                        if (reflectToSender)
                            mp.Reflect(-mp.CurrentVelocity.normalized, _owner);
                        else
                            mp.DeflectOutward(outward);
                        SpellAudioLibrary.PlayImpact(_profile, mp.transform.position);
                    }
                }
            }
        }

        private void SpawnOrbitingRockPlates()
        {
            GameObject platesRoot = new GameObject("TerraShieldPlates");
            platesRoot.transform.SetParent(transform, false);
            _orbitPlatesRoot = platesRoot.transform;

            Material sharedMat = SpellElementFlyweight.GetSharedUnlitMaterial();
            Color rockCol = new Color(0.55f, 0.42f, 0.28f, 1f);
            const float radius = 2.85f;

            for (int i = 0; i < 4; i++)
            {
                float angle = i * 90f * Mathf.Deg2Rad;
                GameObject plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
                plate.name = $"RockPlate_{i}";
                plate.transform.SetParent(_orbitPlatesRoot, false);
                plate.transform.localPosition = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                plate.transform.localRotation = Quaternion.LookRotation(new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)), Vector3.up);
                plate.transform.localScale = new Vector3(0.95f, 1.15f, 0.22f);
                Collider c = plate.GetComponent<Collider>();
                if (c != null) Destroy(c);

                Renderer r = plate.GetComponent<Renderer>();
                if (r != null)
                {
                    r.sharedMaterial = sharedMat;
                    SpellElementFlyweight.ApplyColorWithPropertyBlock(r, rockCol);
                }
            }
        }

        private void PushNearbyEnemies(float radius, float force)
        {
            if (!IsOwnerLocalOrOffline()) return;
            Vector3 center = transform.position;
            Collider[] hits = Physics.OverlapSphere(center, radius);
            for (int i = 0; i < hits.Length; i++)
            {
                CombatantIdentity target = hits[i].GetComponentInParent<CombatantIdentity>();
                if (target == null || target == _owner) continue;

                Vector3 delta = target.transform.position - center;
                Vector3 dir = delta.sqrMagnitude > 0.01f ? delta.normalized : Vector3.forward;

                NetworkMagePlayer targetMage = target.GetComponent<NetworkMagePlayer>();
                if (targetMage != null)
                    targetMage.RequestApplyExternalPull(dir * force + Vector3.up * 2.5f);

                PhysicsImpulseReceiver imp = target.GetComponent<PhysicsImpulseReceiver>();
                if (imp != null)
                    imp.AddImpulse(dir * force + Vector3.up * 2.5f);
            }
        }

        private void DealDamageToTarget(CombatantIdentity target, float damage, Vector3 hitPoint)
        {
            if (target == null || damage <= 0f) return;
            NetworkCombatant targetNet = target.GetComponent<NetworkCombatant>();
            if (targetNet != null && targetNet.Object != null && targetNet.Object.IsValid && !targetNet.HasStateAuthority)
            {
                targetNet.RPC_TakeDamage(damage, GetOwnerPlayerRef(), hitPoint);
            }
            else
            {
                HealthComponent hp = target.GetComponent<HealthComponent>();
                if (hp != null)
                {
                    hp.TakeDamage(new DamageContext(
                        _owner != null ? _owner.PlayerId : "Orbis",
                        _owner != null ? _owner.TeamId : TeamId.None,
                        damage, hitPoint, _profile != null ? _profile.DialectWord : "Orbis"));
                }
            }
        }

        private bool IsOwnerLocalOrOffline()
        {
            if (!NetworkAuthorityContext.IsOnline) return true;
            if (_owner == null) return NetworkAuthorityContext.IsAuthoritative;
            NetworkObject no = _owner.GetComponent<NetworkObject>();
            if (no == null || !no.IsValid) return NetworkAuthorityContext.IsAuthoritative;
            return no.HasStateAuthority;
        }

        private PlayerRef GetOwnerPlayerRef()
        {
            if (_owner == null) return PlayerRef.None;
            NetworkObject no = _owner.GetComponent<NetworkObject>();
            if (no == null || !no.IsValid) return PlayerRef.None;
            return no.StateAuthority != PlayerRef.None ? no.StateAuthority : no.InputAuthority;
        }
    }
}
