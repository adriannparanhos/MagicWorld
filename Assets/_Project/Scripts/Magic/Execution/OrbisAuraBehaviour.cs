using System;
using System.Collections.Generic;
using Fusion;
using MagicWorld.ArcaneLanguage;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Magic.Audio;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Execution.Fields;
using MagicWorld.Magic.Visuals;
using MagicWorld.Networking;
using UnityEngine;

namespace MagicWorld.Magic.Execution
{
    /// <summary>
    /// Campo Físico Local ORBIS (Fase 3 + ISpellHost):
    /// - Elemento define a física real ao redor do conjurador:
    ///   Gravis/Nihil (GravityWellField orbital), Ventus (WindCurrentField + mobilidade),
    ///   Terra/Crysta/Obside (placas físicas orbitais quebráveis), Ignis (campo térmico que vaporiza Aqua/Glacies),
    ///   Aqua (absorve knockback), Lux/Umbra (parry reflect / dreno de mana).
    /// - Modo define o ritmo: Flux (contínuo 5.5s), Pulsus (3 ondas com DeflectOutward),
    ///   Fragor (explosão/implosão ao expirar ou quebrar), Muta (absorve dano 3s -> mana + retaliação).
    /// - Implementa ISpellHost para disparar Círculos N+1 a partir de pontos giratórios na borda da esfera.
    /// </summary>
    public sealed class OrbisAuraBehaviour : MonoBehaviour, ISpellHost
    {
        private const int OverlapBufferSize = 32;
        private readonly Collider[] _overlapBuffer = new Collider[OverlapBufferSize];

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
        private float _hostPulseTimer;
        private int _pulsusWavesRemaining;
        private int _hostEmissionIndex;
        private bool _retaliated;
        private bool _expiredNotified;
        private float _mutaAbsorbedDamage;
        private float _lastObservedHealth = -1f;

        private Transform _orbitPlatesRoot;
        private readonly HashSet<int> _reflectedIds = new HashSet<int>();

        public Transform HostTransform => transform;
        public MagicElement Element => _circle != null ? _circle.element : MagicElement.None;
        public SpellEffectMode EffectMode => _circle != null ? _circle.effectMode : SpellEffectMode.Flux;
        public float MutaAbsorbedDamage => _mutaAbsorbedDamage;

        public event Action<Vector3, Vector3> OnHostPulse;
        public event Action<Vector3> OnHostExpired;

        public Vector3 GetEmissionPoint(int index)
        {
            float angle = Time.time * 2.4f + index * (Mathf.PI * 0.5f);
            const float radius = 2.65f;
            return transform.position + new Vector3(Mathf.Cos(angle) * radius, 0.15f, Mathf.Sin(angle) * radius);
        }

        public Vector3 GetEmissionDirection(int index, Vector3 fallbackAim)
        {
            Vector3 pt = GetEmissionPoint(index);
            Vector3 outward = pt - transform.position;
            outward.y = 0f;
            if (fallbackAim.sqrMagnitude > 0.001f)
            {
                return Vector3.Lerp(outward.normalized, fallbackAim.normalized, 0.65f).normalized;
            }
            return outward.sqrMagnitude > 0.001f ? outward.normalized : transform.forward;
        }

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
            _duration = circle.effectMode == SpellEffectMode.Muta ? 3.0f : Mathf.Max(1.5f, duration);
            _pulsusWavesRemaining = circle.effectMode == SpellEffectMode.Pulsus ? 3 : 0;
            _pulseTimer = 0.25f;
            _hostPulseTimer = 0.35f;

            if (_owner != null)
            {
                _ownerCombatant = _owner.GetComponent<NetworkCombatant>();
                _ownerMage = _owner.GetComponent<NetworkMagePlayer>();
                HealthComponent hp = _owner.GetComponent<HealthComponent>();
                if (hp != null) _lastObservedHealth = hp.CurrentHealth;
            }

            BuildFresnelFieldSphere();
            ApplyInitialElementalPhysics();

            if ((_circle.effectMode == SpellEffectMode.Fragor || _circle.effectMode == SpellEffectMode.Muta) && _ownerCombatant != null)
            {
                if (_circle.element != MagicElement.Terra)
                    _ownerCombatant.GrantShield(_circle.effectMode == SpellEffectMode.Muta ? 45f : 30f, _duration);
                _ownerCombatant.OnShieldBroken += HandleShieldBrokenRetaliation;
            }
        }

        private void OnDestroy()
        {
            if (_ownerCombatant != null)
                _ownerCombatant.OnShieldBroken -= HandleShieldBrokenRetaliation;

            if (!_expiredNotified)
            {
                _expiredNotified = true;
                OnHostExpired?.Invoke(transform.position);
            }
        }

        private void BuildFresnelFieldSphere()
        {
            GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = "OrbisFresnelField";
            Collider col = sphere.GetComponent<Collider>();
            if (col != null) Destroy(col);
            sphere.transform.SetParent(transform, false);
            sphere.transform.localScale = Vector3.one * 5.2f;

            Renderer r = sphere.GetComponent<Renderer>();
            if (r != null)
            {
                Shader fresnelShader = Shader.Find("MagicWorld/VFX/ParticleWater");
                if (fresnelShader != null)
                {
                    Material mat = new Material(fresnelShader);
                    Color baseCol = _profile != null ? _profile.PrimaryColor : Color.cyan;
                    mat.SetColor("_BaseColor", baseCol * 1.45f);
                    mat.SetFloat("_FresnelPower", 3.2f);
                    mat.SetFloat("_CenterAlpha", 0.04f);
                    mat.SetFloat("_EdgeAlpha", 0.42f);
                    r.sharedMaterial = mat;
                }
                else
                {
                    r.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
                    Color c = _profile != null ? _profile.PrimaryColor : Color.cyan;
                    SpellElementFlyweight.ApplyColorWithPropertyBlock(r, new Color(c.r, c.g, c.b, 0.16f));
                }
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
        }

        private void ApplyInitialElementalPhysics()
        {
            bool canApplySelf = IsOwnerLocalOrOffline();
            bool isGravisOrNihil = (_profile != null && _profile.PullsObjects) || _circle.element == MagicElement.Gravis;
            bool isTerraLike = _circle.element == MagicElement.Terra
                || (_profile != null && (_profile.Fusion == ElementalFusion.Crysta || _profile.Fusion == ElementalFusion.Obside));

            if (isGravisOrNihil)
            {
                GravityWellField grav = gameObject.AddComponent<GravityWellField>();
                grav.ConfigureField(_profile, _owner, radius: 5.4f, strength: 16f, flowDirection: Vector3.zero, affectOwner: false);
                grav.SetOrbitalDeflectMode(true);
                if (canApplySelf && _ownerMage != null)
                    _ownerMage.ActivateKnockbackImmunity(_duration);
                return;
            }

            if (_circle.element == MagicElement.Ventus)
            {
                WindCurrentField wind = gameObject.AddComponent<WindCurrentField>();
                wind.ConfigureField(_profile, _owner, radius: 4.5f, strength: 10.5f, flowDirection: Vector3.up, affectOwner: false);
                if (canApplySelf && _ownerMage != null)
                    _ownerMage.ActivateVentusFlight(_duration, speedMult: 1.4f, initialLift: 5.2f);
                return;
            }

            if (isTerraLike)
            {
                if (canApplySelf && _ownerCombatant != null)
                    _ownerCombatant.GrantShield(65f, _duration);
                SpawnPhysicalOrbitingRockPlates();
                return;
            }

            switch (_circle.element)
            {
                case MagicElement.Aqua:
                    if (canApplySelf && _ownerCombatant != null)
                    {
                        _ownerCombatant.GrantDamageReduction(0.35f, _duration);
                        _ownerCombatant.CleanseBurn();
                    }
                    if (canApplySelf && _ownerMage != null)
                        _ownerMage.ActivateKnockbackImmunity(_duration);
                    PushNearbyEnemies(radius: 4.2f, force: 11f);
                    break;

                case MagicElement.Ignis:
                    if (canApplySelf && _ownerMage != null)
                        _ownerMage.RequestApplyExternalPull(Vector3.up * 3.8f);
                    break;

                case MagicElement.Umbra:
                    if (canApplySelf && _ownerMage != null)
                        _ownerMage.ActivateStealth(_duration);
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
                _orbitPlatesRoot.Rotate(0f, 115f * dt, 0f, Space.Self);

            // Rastreamento de dano absorvido no modo Muta
            if (_circle.effectMode == SpellEffectMode.Muta && _owner != null)
            {
                HealthComponent hp = _owner.GetComponent<HealthComponent>();
                if (hp != null && _lastObservedHealth >= 0f && hp.CurrentHealth < _lastObservedHealth)
                {
                    _mutaAbsorbedDamage += (_lastObservedHealth - hp.CurrentHealth);
                }
                if (hp != null) _lastObservedHealth = hp.CurrentHealth;
            }

            // Lux: parry reflect na janela inicial (1.2s) e reflexão contínua | Ignis: derrete Aqua/Glacies em vapor
            if (_circle.element == MagicElement.Lux || _circle.element == MagicElement.Ignis)
            {
                ProcessIncomingProjectiles();
            }

            // Ticks periódicos elementais (Ignis DoT, Umbra dreno de mana/HP)
            _tickTimer -= dt;
            if (_tickTimer <= 0f)
            {
                _tickTimer = 0.55f;
                TickElementalAura();
            }

            // Pulsos de ISpellHost em Flux / Muta
            if (_circle.effectMode == SpellEffectMode.Flux || _circle.effectMode == SpellEffectMode.Muta)
            {
                _hostPulseTimer -= dt;
                if (_hostPulseTimer <= 0f)
                {
                    _hostPulseTimer = 0.85f;
                    EmitHostPulse();
                }
            }

            // Modo Pulsus: 3 ondas ritmadas com DeflectOutward + emissão de Host
            if (_circle.effectMode == SpellEffectMode.Pulsus && _pulsusWavesRemaining > 0)
            {
                _pulseTimer -= dt;
                if (_pulseTimer <= 0f)
                {
                    _pulsusWavesRemaining--;
                    _pulseTimer = 1.15f;
                    TriggerPulsusWave();
                    EmitHostPulse();
                }
            }

            // Expiração (Fragor detona / Muta converte em mana + retaliação)
            if (!_retaliated && _elapsed >= _duration - 0.12f)
            {
                if (_circle.effectMode == SpellEffectMode.Fragor)
                {
                    TriggerFragorRetaliation();
                }
                else if (_circle.effectMode == SpellEffectMode.Muta)
                {
                    TriggerMutaRelease();
                }

                if (!_expiredNotified)
                {
                    _expiredNotified = true;
                    OnHostExpired?.Invoke(transform.position);
                }
            }
        }

        private void EmitHostPulse()
        {
            if (OnHostPulse == null) return;
            Vector3 fallbackAim = _ownerMage != null && _ownerMage.PlayerCamera != null
                ? _ownerMage.PlayerCamera.transform.forward
                : (_owner != null ? _owner.transform.forward : transform.forward);

            Vector3 emitPos = GetEmissionPoint(_hostEmissionIndex);
            Vector3 emitDir = GetEmissionDirection(_hostEmissionIndex, fallbackAim);
            _hostEmissionIndex++;
            OnHostPulse.Invoke(emitPos, emitDir);
        }

        private void TickElementalAura()
        {
            if (_owner == null || !IsOwnerLocalOrOffline()) return;
            Vector3 center = transform.position;
            int hitCount = Physics.OverlapSphereNonAlloc(center, 4.2f, _overlapBuffer, ~0, QueryTriggerInteraction.Collide);

            if (_circle.element == MagicElement.Ignis)
            {
                PlayerRef attackerRef = GetOwnerPlayerRef();
                for (int i = 0; i < hitCount; i++)
                {
                    CombatantIdentity target = _overlapBuffer[i].GetComponentInParent<CombatantIdentity>();
                    if (target == null || target == _owner) continue;

                    DealDamageToTarget(target, 6f, target.transform.position + Vector3.up);
                    NetworkCombatant nc = target.GetComponent<NetworkCombatant>();
                    if (nc != null) nc.RequestApplyBurn(dps: 7f, duration: 2.5f, attacker: attackerRef, attackerId: _owner.PlayerId);
                }
            }
            else if (_circle.element == MagicElement.Umbra)
            {
                float totalDrained = 0f;
                for (int i = 0; i < hitCount; i++)
                {
                    CombatantIdentity target = _overlapBuffer[i].GetComponentInParent<CombatantIdentity>();
                    if (target == null || target == _owner) continue;

                    DealDamageToTarget(target, 5.5f, target.transform.position + Vector3.up);
                    NetworkCombatant targetNc = target.GetComponent<NetworkCombatant>();
                    if (targetNc != null) targetNc.TryConsumeManaOnHost(10f);
                    totalDrained += 5f;
                }
                if (totalDrained > 0f && _ownerCombatant != null)
                {
                    _ownerCombatant.HealOnHost(totalDrained * 0.7f);
                    _ownerCombatant.RestoreManaOnHost(totalDrained);
                }
            }
        }

        private void TriggerPulsusWave()
        {
            Vector3 center = transform.position;
            ArcaneCombatUtils.SpawnBurst(center, 4.4f, _profile != null ? _profile.PrimaryColor : Color.cyan, null);
            DeflectAllProjectilesOutward(center, 4.8f);

            if (!IsOwnerLocalOrOffline()) return;
            if (_executor != null && _profile != null)
                _executor.ApplyAreaEffectAuthoritative(center, 4.6f, _profile, _owner, _profile.BaseDamage * 0.40f);
            PushNearbyEnemies(radius: 4.8f, force: 11f);
        }

        private void HandleShieldBrokenRetaliation()
        {
            if (_retaliated) return;
            if (_circle.effectMode == SpellEffectMode.Muta)
                TriggerMutaRelease();
            else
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
                if (_profile.PullsObjects)
                    GravityWellField.ApplyImplosionImpulse(center, 6.4f, 15f, _owner);
                else
                    PushNearbyEnemies(radius: 5.8f, force: 14f);
            }
        }

        private void TriggerMutaRelease()
        {
            if (_retaliated) return;
            _retaliated = true;

            Vector3 center = transform.position;
            float absorbedBonus = Mathf.Clamp(_mutaAbsorbedDamage, 0f, 80f);
            if (IsOwnerLocalOrOffline() && _ownerCombatant != null && absorbedBonus > 1f)
            {
                _ownerCombatant.RestoreManaOnHost(absorbedBonus * 0.65f);
            }

            SpellVisualAssembler.SpawnImpactExplosion(_profile, center, scale: 1.0f + absorbedBonus * 0.01f, withShockwaveDome: true);
            SpellAudioLibrary.PlayImpact(_profile, center);

            if (IsOwnerLocalOrOffline() && _executor != null && _profile != null)
            {
                float dmg = _profile.BaseDamage * 0.75f + absorbedBonus * 0.85f;
                _executor.ApplyAreaEffectAuthoritative(center, 5.5f, _profile, _owner, dmg);
                PushNearbyEnemies(radius: 5.5f, force: 12f);
            }
        }

        private void ProcessIncomingProjectiles()
        {
            Vector3 center = transform.position;
            int hitCount = Physics.OverlapSphereNonAlloc(center, 3.6f, _overlapBuffer, ~0, QueryTriggerInteraction.Collide);
            bool inParryWindow = _elapsed <= 1.25f;

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _overlapBuffer[i];
                if (col == null) continue;

                ModularProjectileDriver mp = col.GetComponentInParent<ModularProjectileDriver>();
                if (mp != null && mp.Owner != _owner && mp.IsClashActive)
                {
                    int key = mp.gameObject.GetHashCode();
                    if (!_reflectedIds.Add(key)) continue;

                    if (_circle.element == MagicElement.Ignis)
                    {
                        // Campo térmico derrete projéteis de Aqua/Glacies em vapor!
                        SpellCollisionVolume vol = mp.GetComponent<SpellCollisionVolume>();
                        if (vol != null && vol.Profile != null &&
                            (vol.Profile.BaseElement == MagicElement.Aqua || vol.Profile.FreezesTarget))
                        {
                            SpellCollisionVolume.SpawnSteamCloudVisual(mp.transform.position, 3.4f, 3.5f);
                            mp.ShatterFromClash(mp.transform.position);
                        }
                    }
                    else if (_circle.element == MagicElement.Lux)
                    {
                        Vector3 revDir = -mp.CurrentVelocity.normalized;
                        if (inParryWindow)
                            mp.ApplyParryReflect(revDir, _owner, GetOwnerPlayerRef(), speedMult: 1.35f, powerBonus: 1);
                        else
                            mp.Reflect(revDir, _owner);
                        SpellAudioLibrary.PlayImpact(_profile, mp.transform.position);
                    }
                }
            }
        }

        private void DeflectAllProjectilesOutward(Vector3 center, float radius)
        {
            int hitCount = Physics.OverlapSphereNonAlloc(center, radius, _overlapBuffer, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _overlapBuffer[i];
                if (col == null) continue;

                ModularProjectileDriver mp = col.GetComponentInParent<ModularProjectileDriver>();
                if (mp != null && mp.Owner != _owner && mp.IsClashActive)
                {
                    Vector3 outward = mp.transform.position - center;
                    mp.DeflectOutward(outward.sqrMagnitude > 0.01f ? outward.normalized : -mp.CurrentVelocity.normalized);
                    continue;
                }

                SpellProjectile sp = col.GetComponentInParent<SpellProjectile>();
                if (sp != null && sp.OwnerObject != (_owner != null ? _owner.gameObject : null))
                {
                    Vector3 outward = sp.transform.position - center;
                    sp.DeflectOutward(outward.sqrMagnitude > 0.01f ? outward.normalized : -sp.CurrentVelocity.normalized);
                }
            }
        }

        private void SpawnPhysicalOrbitingRockPlates()
        {
            GameObject platesRoot = new GameObject("TerraShieldPlates");
            platesRoot.transform.SetParent(transform, false);
            _orbitPlatesRoot = platesRoot.transform;

            Material sharedMat = SpellElementFlyweight.GetSharedUnlitMaterial();
            Color rockCol = _profile != null ? _profile.PrimaryColor : new Color(0.55f, 0.42f, 0.28f, 1f);
            const float radius = 2.65f;

            for (int i = 0; i < 4; i++)
            {
                float angle = i * 90f * Mathf.Deg2Rad;
                GameObject plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
                plate.name = $"RockPlate_{i}";
                plate.transform.SetParent(_orbitPlatesRoot, false);
                plate.transform.localPosition = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                plate.transform.localRotation = Quaternion.LookRotation(new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)), Vector3.up);
                plate.transform.localScale = new Vector3(1.05f, 1.25f, 0.24f);

                // Mantém o BoxCollider como trigger físico para interceptar e quebrar com projéteis individualmente
                BoxCollider bc = plate.GetComponent<BoxCollider>();
                if (bc != null) bc.isTrigger = true;
                OrbisRockPlate rockPlate = plate.AddComponent<OrbisRockPlate>();
                rockPlate.Initialize(_owner, _profile, hitsToBreak: 2);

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
            int hitCount = Physics.OverlapSphereNonAlloc(center, radius, _overlapBuffer, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < hitCount; i++)
            {
                CombatantIdentity target = _overlapBuffer[i].GetComponentInParent<CombatantIdentity>();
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

    /// <summary>
    /// Placa orbital física de Terra/Crysta/Obside em Orbis: bloqueia projéteis inimigos individualmente antes de quebrar.
    /// </summary>
    public sealed class OrbisRockPlate : MonoBehaviour
    {
        private CombatantIdentity _owner;
        private ResolvedElementProfile _profile;
        private int _remainingHits = 2;

        public void Initialize(CombatantIdentity owner, ResolvedElementProfile profile, int hitsToBreak = 2)
        {
            _owner = owner;
            _profile = profile;
            _remainingHits = Mathf.Max(1, hitsToBreak);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (other == null || _remainingHits <= 0) return;

            ModularProjectileDriver mp = other.GetComponentInParent<ModularProjectileDriver>();
            if (mp != null && mp.Owner != _owner && mp.IsClashActive)
            {
                bool incomingBreaksShield = mp.Profile != null && mp.Profile.BreaksShields;

                // Muralha/Placa de Obsidiana absorve Mana ao bloquear projéteis inimigos!
                if (_profile != null && _profile.AbsorbsManaOnBlock && _owner != null)
                {
                    NetworkCombatant ownerNc = _owner.GetComponent<NetworkCombatant>();
                    if (ownerNc != null) ownerNc.RestoreManaOnHost(12f);
                }

                if (_profile != null && _profile.ReflectsProjectiles)
                    mp.Reflect(-mp.CurrentVelocity.normalized, _owner);
                else
                    mp.ShatterFromClash(transform.position);

                ConsumeHit();
                if (incomingBreaksShield && _remainingHits > 0)
                    ConsumeHit(); // Obside / Seismos / Venenum causam dano dobrado em escudos!
                if (incomingBreaksShield)
                    MagicWorld.Magic.UI.CombatEventBannerHUD.ShowStatusToast("ESCUDO QUEBRADO!", new Color(1.0f, 0.34f, 0.46f));
                return;
            }

            SpellProjectile sp = other.GetComponentInParent<SpellProjectile>();
            if (sp != null && sp.OwnerObject != (_owner != null ? _owner.gameObject : null))
            {
                sp.DeflectOutward(-sp.CurrentVelocity.normalized);
                ConsumeHit();
            }
        }

        private void ConsumeHit()
        {
            _remainingHits--;
            SpellAudioLibrary.PlayImpact(_profile, transform.position);
            ArcaneCombatUtils.SpawnBurst(transform.position, 1.2f, _profile != null ? _profile.PrimaryColor : Color.gray, null);
            if (_remainingHits <= 0)
            {
                Destroy(gameObject);
            }
        }
    }
}
