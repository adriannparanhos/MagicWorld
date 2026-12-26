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
using MagicWorld.VoxelWorld;
using UnityEngine;

namespace MagicWorld.Magic.Execution
{
    /// <summary>
    /// 6ª Forma — CUSTOS (Sentinela / Invocação Autônoma) sincronizada em GameMode.Shared:
    /// - Duração: 12s a 15s (Flux = 15s, Pulsus/Fragor = 12.5s), limite máximo de 2 sentinelas ativas por jogador.
    /// - Apenas o dono (IsOwnerAuthority) aplica dano/explosões via RPC_TakeDamage / RPC_ApplyExplosion.
    /// - 7 Efeitos Elementais:
    ///   1. Lux: Orbe Sentinela flutuante disparando feixes de luz a cada 1.2s
    ///   2. Terra: Monólito Guardião sólido (BoxCollider) que bloqueia projéteis e emite pulsos sísmicos
    ///   3. Aqua: Fonte Arcana regenerando HP e MP do conjurador (e aliados) num raio de 5m
    ///   4. Umbra: Clone Sombrio que corre até o inimigo mais próximo e explode em névoa sombria
    ///   5. Ignis: Orbe Kamikaze / Fênix que persegue o inimigo e explode em área ao alcançar
    ///   6. Ventus: Totem de Vendaval emitindo rajadas que repelem inimigos e desviam projéteis
    ///   7. Gravis: Âncora Gravitacional puxando inimigos levemente e reduzindo a força de pulo
    /// </summary>
    public sealed class SpellSentinel : MonoBehaviour, ISpellHost
    {
        public const int MaxActivePerPlayer = 2;

        public static readonly List<SpellSentinel> ActiveSentinels = new List<SpellSentinel>();

        private MagicCircleData _circle;
        private ResolvedElementProfile _profile;
        private CombatantIdentity _owner;
        private ModularSpellExecutor _executor;
        private bool _isOwnerAuthority;

        private float _lifeTime;
        private float _elapsed;
        private float _actionTimer;
        private int _hostEmissionIndex;
        private bool _exploded;
        private bool _expiredNotified;
        private Transform _visualRoot;

        public Transform HostTransform => transform;
        public CombatantIdentity Owner => _owner;
        public MagicElement Element => _circle != null ? _circle.element : MagicElement.None;
        public float LifeTime => _lifeTime;
        public float RemainingLifeTime => Mathf.Max(0f, _lifeTime - _elapsed);

        public event Action<Vector3, Vector3> OnHostPulse;
        public event Action<Vector3> OnHostExpired;

        public Vector3 GetEmissionPoint(int index)
        {
            return transform.position + Vector3.up * 0.65f;
        }

        public Vector3 GetEmissionDirection(int index, Vector3 fallbackAim)
        {
            CombatantIdentity nearest = FindNearestEnemy(transform.position, _owner, 26f);
            if (nearest != null)
            {
                Vector3 toEnemy = (nearest.transform.position + Vector3.up * 1.1f) - GetEmissionPoint(index);
                if (toEnemy.sqrMagnitude > 0.01f) return toEnemy.normalized;
            }
            return fallbackAim.sqrMagnitude > 0.001f ? fallbackAim.normalized : transform.forward;
        }

        public static int CountActiveForOwner(CombatantIdentity owner)
        {
            int c = 0;
            for (int i = 0; i < ActiveSentinels.Count; i++)
            {
                if (ActiveSentinels[i] != null && ActiveSentinels[i]._owner == owner)
                    c++;
            }
            return c;
        }

        public void Initialize(
            MagicCircleData circle,
            ResolvedElementProfile profile,
            CombatantIdentity owner,
            ModularSpellExecutor executor,
            Vector3 spawnPos)
        {
            _circle = circle;
            _profile = profile;
            _owner = owner;
            _executor = executor;
            _isOwnerAuthority = CheckIsOwnerAuthority(owner);
            _lifeTime = circle.effectMode == SpellEffectMode.Flux ? 15.0f : 12.5f;

            // Limite rígido de 2 sentinelas ativas por jogador: remove a mais antiga se exceder
            EnforcePerPlayerLimit(owner);
            ActiveSentinels.Add(this);

            Vector3 ground = SpellTrap.SnapToGround(spawnPos);
            bool isFloating = circle.element == MagicElement.Lux || circle.element == MagicElement.Ignis;
            transform.position = ground + (isFloating ? Vector3.up * 2.1f : Vector3.zero);

            BuildSentinelVisual();
            if ((_profile != null && _profile.PullsObjects) || _circle.element == MagicElement.Gravis)
            {
                GravityWellField grav = gameObject.AddComponent<GravityWellField>();
                grav.ConfigureField(_profile, _owner, 6.2f, 12f, Vector3.zero, affectOwner: false);
            }
            else if (_circle.element == MagicElement.Ventus)
            {
                WindCurrentField wind = gameObject.AddComponent<WindCurrentField>();
                wind.ConfigureField(_profile, _owner, 5.2f, 11f, Vector3.up, affectOwner: true);
            }
            SpellAudioLibrary.PlayCast(_profile, transform.position);
        }

        private static void EnforcePerPlayerLimit(CombatantIdentity owner)
        {
            if (owner == null) return;
            List<SpellSentinel> mine = new List<SpellSentinel>();
            for (int i = 0; i < ActiveSentinels.Count; i++)
            {
                if (ActiveSentinels[i] != null && ActiveSentinels[i]._owner == owner)
                    mine.Add(ActiveSentinels[i]);
            }
            while (mine.Count >= MaxActivePerPlayer)
            {
                SpellSentinel oldest = mine[0];
                mine.RemoveAt(0);
                ActiveSentinels.Remove(oldest);
                if (oldest != null) Destroy(oldest.gameObject);
            }
        }

        private void OnDestroy()
        {
            ActiveSentinels.Remove(this);
            if (!_expiredNotified)
            {
                _expiredNotified = true;
                OnHostExpired?.Invoke(transform.position);
            }
        }

        private void Update()
        {
            if (_exploded) return;
            float dt = Time.deltaTime;
            _elapsed += dt;

            if (_elapsed >= _lifeTime)
            {
                if (_circle.effectMode == SpellEffectMode.Fragor)
                {
                    DetonateSentinel(4.5f, 0.95f);
                }
                else
                {
                    _exploded = true;
                    ElementalEndExplosionVfx.Spawn(_profile, transform.position + Vector3.up * 0.6f, baseScale: 0.92f);
                    SpellAudioLibrary.PlayImpact(_profile, transform.position);
                    Destroy(gameObject);
                }
                return;
            }

            if (_visualRoot != null)
            {
                _visualRoot.Rotate(0f, 65f * dt, 0f, Space.Self);
                if (_circle.element == MagicElement.Lux || _circle.element == MagicElement.Ignis)
                {
                    Vector3 lp = _visualRoot.localPosition;
                    lp.y = Mathf.Sin(Time.time * 3.5f) * 0.22f;
                    _visualRoot.localPosition = lp;
                }
            }

            // Sentinelas móveis (Umbra Clone Sombrio / Ignis Orbe Kamikaze)
            if (_circle.element == MagicElement.Umbra || _circle.element == MagicElement.Ignis)
            {
                StepChasingSentinel(dt);
                return;
            }

            // Ventus desvia projéteis continuamente
            if (_circle.element == MagicElement.Ventus)
                DeflectNearbyProjectiles();

            _actionTimer -= dt;
            if (_actionTimer <= 0f)
            {
                float interval = _circle.effectMode == SpellEffectMode.Pulsus ? 0.85f : 1.2f;
                _actionTimer = interval;
                TickStationarySentinel();
            }
        }

        private void StepChasingSentinel(float dt)
        {
            CombatantIdentity target = FindNearestEnemy(transform.position, _owner, 30f);
            if (target == null) return;

            bool isIgnis = _circle.element == MagicElement.Ignis;
            float speed = isIgnis ? 6.4f : 7.0f;
            Vector3 desired = target.transform.position + (isIgnis ? Vector3.up * 1.3f : Vector3.zero);
            Vector3 next = Vector3.MoveTowards(transform.position, desired, speed * dt);
            if (!isIgnis) next = SpellTrap.SnapToGround(next);
            transform.position = next;

            if (Vector3.Distance(transform.position, desired) <= 1.65f)
            {
                DetonateSentinel(isIgnis ? 4.4f : 3.8f, isIgnis ? 1.15f : 0.90f);
            }
        }

        private void TickStationarySentinel()
        {
            // Se está em modo ISpellHost, dispara o Círculo N+1 acoplado a partir da sentinela!
            if (OnHostPulse != null)
            {
                Vector3 emitPt = GetEmissionPoint(_hostEmissionIndex);
                Vector3 emitDir = GetEmissionDirection(_hostEmissionIndex, transform.forward);
                _hostEmissionIndex++;
                OnHostPulse.Invoke(emitPt, emitDir);
                return;
            }

            switch (_circle.element)
            {
                case MagicElement.Lux:
                    // Orbe Sentinela: dispara feixe de luz no inimigo mais próximo a cada 1.2s
                    CombatantIdentity luxTarget = FindNearestEnemy(transform.position, _owner, 22f);
                    if (luxTarget != null)
                    {
                        Vector3 hitPt = luxTarget.transform.position + Vector3.up * 1.0f;
                        SpawnQuickBeam(transform.position, hitPt);
                        SpellAudioLibrary.PlayImpact(_profile, hitPt);
                        if (_isOwnerAuthority)
                            DealDamageTo(luxTarget, 11f, hitPt);
                    }
                    break;

                case MagicElement.Terra:
                    // Monólito Guardião: pulso sísmico se inimigo se aproximar (< 4.8m)
                    CombatantIdentity closeEnemy = FindNearestEnemy(transform.position, _owner, 4.8f);
                    if (closeEnemy != null)
                    {
                        ArcaneCombatUtils.SpawnBurst(transform.position + Vector3.up * 0.5f, 4.8f, _profile.PrimaryColor, null);
                        if (_isOwnerAuthority && _executor != null)
                            _executor.ApplyAreaEffectAuthoritative(transform.position, 5.0f, _profile, _owner, 12f);
                    }
                    break;

                case MagicElement.Aqua:
                    // Fonte Arcana: regenera HP e MP do conjurador e aliados num raio de 5m
                    ArcaneCombatUtils.SpawnBurst(transform.position + Vector3.up * 0.4f, 4.8f, _profile.PrimaryColor, null);
                    if (_isOwnerAuthority && _owner != null && Vector3.Distance(transform.position, _owner.transform.position) <= 5.2f)
                    {
                        NetworkCombatant nc = _owner.GetComponent<NetworkCombatant>();
                        if (nc != null)
                        {
                            nc.HealOnHost(7f);
                            nc.RestoreManaOnHost(10f);
                        }
                    }
                    break;

                case MagicElement.Ventus:
                    // Totem de Vendaval: rajadas periódicas repelindo inimigos
                    ArcaneCombatUtils.SpawnBurst(transform.position + Vector3.up * 0.8f, 5.2f, _profile.PrimaryColor, null);
                    if (_isOwnerAuthority)
                    {
                        Collider[] hits = Physics.OverlapSphere(transform.position + Vector3.up * 0.8f, 5.5f);
                        for (int i = 0; i < hits.Length; i++)
                        {
                            CombatantIdentity target = hits[i].GetComponentInParent<CombatantIdentity>();
                            if (target == null || target == _owner) continue;
                            Vector3 push = (target.transform.position - transform.position).normalized * 10f + Vector3.up * 3f;
                            NetworkMagePlayer tm = target.GetComponent<NetworkMagePlayer>();
                            if (tm != null) tm.RequestApplyExternalPull(push);
                            PhysicsImpulseReceiver imp = target.GetComponent<PhysicsImpulseReceiver>();
                            if (imp != null) imp.AddImpulse(push);
                        }
                    }
                    break;

                case MagicElement.Gravis:
                    // Âncora Gravitacional: puxa inimigos levemente e reduz força de pulo
                    if (_isOwnerAuthority)
                    {
                        Collider[] hits = Physics.OverlapSphere(transform.position + Vector3.up * 1.0f, 6.2f);
                        for (int i = 0; i < hits.Length; i++)
                        {
                            CombatantIdentity target = hits[i].GetComponentInParent<CombatantIdentity>();
                            if (target == null || target == _owner) continue;
                            Vector3 pull = (transform.position - target.transform.position);
                            pull.y = 0f;
                            Vector3 pullVel = pull.sqrMagnitude > 0.2f ? pull.normalized * 5.2f : Vector3.zero;
                            NetworkMagePlayer tm = target.GetComponent<NetworkMagePlayer>();
                            if (tm != null)
                            {
                                tm.RequestApplyExternalPull(pullVel);
                                tm.RequestApplyControlDebuff(slowMoveMult: 0.82f, slowJumpMult: 0.35f, slowDuration: 1.4f);
                            }
                        }
                    }
                    break;
            }
        }

        private void DeflectNearbyProjectiles()
        {
            Collider[] hits = Physics.OverlapSphere(transform.position + Vector3.up * 1.0f, 4.2f, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < hits.Length; i++)
            {
                SpellProjectile sp = hits[i].GetComponentInParent<SpellProjectile>();
                if (sp != null && sp.OwnerObject != (_owner != null ? _owner.gameObject : null))
                {
                    sp.DeflectOutward((sp.transform.position - transform.position).normalized);
                    continue;
                }
                ModularProjectileDriver mp = hits[i].GetComponentInParent<ModularProjectileDriver>();
                if (mp != null && mp.Owner != _owner)
                {
                    mp.DeflectOutward((mp.transform.position - transform.position).normalized);
                }
            }
        }

        private void DetonateSentinel(float radius, float dmgMult)
        {
            if (_exploded) return;
            _exploded = true;

            Vector3 pos = transform.position;
            SpellVisualAssembler.SpawnImpactExplosion(_profile, pos, scale: 1.25f, withShockwaveDome: true);
            SpellAudioLibrary.PlayImpact(_profile, pos);

            if (_isOwnerAuthority && _executor != null && _profile != null)
            {
                _executor.ApplyAreaEffectAuthoritative(pos, radius, _profile, _owner, _profile.BaseDamage * dmgMult);
                if (VoxelNetworkManager.Instance != null && VoxelNetworkManager.Instance.Object != null && VoxelNetworkManager.Instance.Object.IsValid)
                    VoxelNetworkManager.Instance.RequestExplodeRadius(pos, 2.2f, 0.3f);
                else
                    VoxelWorldManager.Instance?.ExplodeRadius(pos, 2.2f, 0.3f);
            }

            Destroy(gameObject);
        }

        private void BuildSentinelVisual()
        {
            SpellElementFlyweight fw = SpellElementFlyweight.Get(_profile);
            Material sharedMat = _circle.element == MagicElement.Terra
                ? SpellElementFlyweight.GetSharedUnlitMaterial()
                : SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);

            GameObject root = new GameObject("SentinelVisual");
            root.transform.SetParent(transform, false);
            _visualRoot = root.transform;

            if (_circle.element == MagicElement.Terra)
            {
                // Monólito sólido com BoxCollider real bloqueando projéteis inimigos
                GameObject col = GameObject.CreatePrimitive(PrimitiveType.Cube);
                col.name = "TerraGuardianMonolith";
                col.transform.SetParent(transform, false);
                col.transform.localPosition = new Vector3(0f, 1.5f, 0f);
                col.transform.localScale = new Vector3(1.15f, 3.0f, 1.15f);
                Renderer r = col.GetComponent<Renderer>();
                r.sharedMaterial = sharedMat;
                SpellElementFlyweight.ApplyColorWithPropertyBlock(r, new Color(0.50f, 0.38f, 0.25f, 1f));
            }
            else if (_circle.element == MagicElement.Umbra)
            {
                // Clone sombrio
                GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                body.name = "UmbraShadowClone";
                body.transform.SetParent(_visualRoot, false);
                body.transform.localPosition = new Vector3(0f, 0.95f, 0f);
                body.transform.localScale = new Vector3(0.75f, 0.95f, 0.75f);
                Collider c = body.GetComponent<Collider>();
                if (c != null) c.isTrigger = true;
                Renderer r = body.GetComponent<Renderer>();
                r.sharedMaterial = sharedMat;
                SpellElementFlyweight.ApplyColorWithPropertyBlock(r, new Color(0.14f, 0.04f, 0.24f, 0.85f), fw.HdrCoreColor);
            }
            else
            {
                // Orbe/Totem flutuante com núcleo HDR + anel orbital
                GameObject orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                orb.name = "SentinelCore";
                Collider c = orb.GetComponent<Collider>();
                if (c != null) Destroy(c);
                orb.transform.SetParent(_visualRoot, false);
                orb.transform.localPosition = _circle.element == MagicElement.Lux || _circle.element == MagicElement.Ignis
                    ? Vector3.zero
                    : new Vector3(0f, 1.3f, 0f);
                orb.transform.localScale = Vector3.one * 0.85f;
                Renderer r = orb.GetComponent<Renderer>();
                r.sharedMaterial = sharedMat;
                SpellElementFlyweight.ApplyColorWithPropertyBlock(r, fw.PrimaryColor, fw.HdrCoreColor);
            }
        }

        private void SpawnQuickBeam(Vector3 from, Vector3 to)
        {
            GameObject go = new GameObject("LuxSentinelBeam");
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.numCapVertices = 0;
            lr.startWidth = 0.16f;
            lr.endWidth = 0.08f;
            SpellElementFlyweight fw = SpellElementFlyweight.Get(_profile);
            lr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            lr.startColor = fw.HdrCoreColor;
            lr.endColor = fw.PrimaryColor;
            SpellElementFlyweight.ApplyColorWithPropertyBlock(lr, fw.PrimaryColor, fw.HdrCoreColor);
            lr.SetPosition(0, from);
            lr.SetPosition(1, to);
            Destroy(go, 0.16f);
        }

        private void DealDamageTo(CombatantIdentity target, float damage, Vector3 hitPoint)
        {
            if (target == null || damage <= 0f) return;
            NetworkCombatant nc = target.GetComponent<NetworkCombatant>();
            if (nc != null && nc.Object != null && nc.Object.IsValid && !nc.HasStateAuthority)
            {
                PlayerRef ownerRef = PlayerRef.None;
                NetworkObject ownerNet = _owner != null ? _owner.GetComponent<NetworkObject>() : null;
                if (ownerNet != null && ownerNet.IsValid)
                    ownerRef = ownerNet.StateAuthority != PlayerRef.None ? ownerNet.StateAuthority : ownerNet.InputAuthority;
                nc.RPC_TakeDamage(damage, ownerRef, hitPoint);
            }
            else
            {
                HealthComponent hp = target.GetComponent<HealthComponent>();
                if (hp != null)
                {
                    hp.TakeDamage(new DamageContext(
                        _owner != null ? _owner.PlayerId : "Custos",
                        _owner != null ? _owner.TeamId : TeamId.None,
                        damage, hitPoint, _profile != null ? _profile.DialectWord : "Custos"));
                }
            }
        }

        private static CombatantIdentity FindNearestEnemy(Vector3 origin, CombatantIdentity owner, float maxDist)
        {
            CombatantIdentity best = null;
            float bestDistSq = maxDist * maxDist;

            CombatantIdentity[] all = UnityEngine.Object.FindObjectsByType<CombatantIdentity>();
            for (int i = 0; i < all.Length; i++)
            {
                CombatantIdentity c = all[i];
                if (c == null || c == owner || !c.gameObject.activeInHierarchy) continue;
                HealthComponent hp = c.GetComponent<HealthComponent>();
                if (hp != null && hp.IsDead) continue;

                float dSq = (c.transform.position - origin).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = c;
                }
            }
            return best;
        }

        private static bool CheckIsOwnerAuthority(CombatantIdentity owner)
        {
            if (!NetworkAuthorityContext.IsOnline) return true;
            if (owner == null) return NetworkAuthorityContext.IsAuthoritative;
            NetworkObject no = owner.GetComponent<NetworkObject>();
            if (no == null || !no.IsValid) return NetworkAuthorityContext.IsAuthoritative;
            return no.HasStateAuthority;
        }
    }
}
