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
    /// Controlador real dos 7 efeitos elementais de QUADRA (Cerco / Prisão / Controle de Terreno):
    /// - Ignis: Jaula/anel de fogo com dano forte de queimadura ao tocar/atravessar a borda
    /// - Gravis: Poço gravitacional que puxa inimigos ao centro e reduz drasticamente a força de pulo
    /// - Terra: Muralha/prisão sólida com BoxColliders reais bloqueando movimento e projéteis
    /// - Aqua: Prisão aquática aplicando 50% de lentidão de movimento
    /// - Ventus: Ciclone de contenção lançando inimigos para cima e para o centro na borda
    /// - Lux: Selo de luz reduzindo regeneração de MP e pulsando dano sagrado
    /// - Umbra: Prisão de sombras enraizando inimigos (~2s) e escurecendo a zona
    /// </summary>
    public sealed class QuadraZoneBehaviour : MonoBehaviour
    {
        private MagicCircleData _circle;
        private ResolvedElementProfile _profile;
        private CombatantIdentity _owner;
        private ModularSpellExecutor _executor;

        private float _radius = 3.2f;
        private float _duration = 6.0f;
        private float _tickTimer;
        private float _pulseTimer;
        private readonly HashSet<int> _umbraRootedTargets = new HashSet<int>();

        public MagicElement Element => _circle != null ? _circle.element : MagicElement.None;
        public float ZoneRadius => _radius;

        public void Initialize(
            MagicCircleData circle,
            ResolvedElementProfile profile,
            CombatantIdentity owner,
            ModularSpellExecutor executor,
            float radius,
            float duration)
        {
            _circle = circle;
            _profile = profile;
            _owner = owner;
            _executor = executor;
            _radius = Mathf.Clamp(radius, 2.2f, 5.5f);
            _duration = Mathf.Max(2.0f, duration);

            if (_circle.element == MagicElement.Terra)
                BuildTerraSolidPerimeterColliders();
            else if (_circle.element == MagicElement.Umbra)
                BuildUmbraDarkDomeVisual();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _tickTimer -= dt;
            if (_tickTimer <= 0f)
            {
                _tickTimer = 0.35f;
                TickZoneElementalControl();
            }

            if (_circle != null && _circle.effectMode == SpellEffectMode.Pulsus)
            {
                _pulseTimer -= dt;
                if (_pulseTimer <= 0f)
                {
                    _pulseTimer = 0.95f;
                    TriggerControlPulse();
                }
            }
        }

        private void TickZoneElementalControl()
        {
            if (_circle == null || !IsOwnerLocalOrOffline()) return;

            Vector3 center = transform.position;
            float detectRadius = _circle.element == MagicElement.Gravis ? _radius + 1.3f : _radius + 0.5f;
            Collider[] hits = Physics.OverlapSphere(center + Vector3.up * 1.2f, detectRadius);
            PlayerRef attackerRef = GetOwnerPlayerRef();

            for (int i = 0; i < hits.Length; i++)
            {
                CombatantIdentity target = hits[i].GetComponentInParent<CombatantIdentity>();
                if (target == null || target == _owner) continue;

                Vector3 flatDelta = new Vector3(target.transform.position.x - center.x, 0f, target.transform.position.z - center.z);
                float horizDist = flatDelta.magnitude;
                NetworkMagePlayer targetMage = target.GetComponent<NetworkMagePlayer>();
                NetworkCombatant targetCombatant = target.GetComponent<NetworkCombatant>();

                switch (_circle.element)
                {
                    case MagicElement.Ignis:
                        // Dano forte de queimadura ao tocar/atravessar a borda (ou dentro da parede de fogo)
                        bool onPerimeter = _circle.location == CastLocation.Surgo || horizDist >= _radius * 0.45f;
                        if (onPerimeter)
                        {
                            DealDamage(target, 9.5f, target.transform.position + Vector3.up);
                            if (targetCombatant != null)
                                targetCombatant.RequestApplyBurn(dps: 8f, duration: 2.6f, attacker: attackerRef, attackerId: _owner != null ? _owner.PlayerId : "IgnisQuadra");
                        }
                        break;

                    case MagicElement.Gravis:
                        // Poço gravitacional: puxa continuamente ao centro + reduz muito o pulo
                        Vector3 pullDir = horizDist > 0.25f ? (-flatDelta / horizDist) : Vector3.zero;
                        Vector3 pullVel = pullDir * 8.5f + Vector3.down * 2.5f;
                        if (targetMage != null)
                        {
                            targetMage.RequestApplyExternalPull(pullVel);
                            targetMage.RequestApplyControlDebuff(slowMoveMult: 0.80f, slowJumpMult: 0.30f, slowDuration: 0.65f);
                        }
                        PhysicsImpulseReceiver gravImp = target.GetComponent<PhysicsImpulseReceiver>();
                        if (gravImp != null && horizDist > 0.3f)
                            gravImp.AddImpulse(pullDir * 6.5f);
                        break;

                    case MagicElement.Aqua:
                        // Prisão aquática: 50% de lentidão de movimento
                        if (targetMage != null)
                            targetMage.RequestApplyControlDebuff(slowMoveMult: 0.50f, slowJumpMult: 0.80f, slowDuration: 0.70f);
                        break;

                    case MagicElement.Ventus:
                        // Ciclone de contenção: borda lança para cima e de volta ao centro
                        if (horizDist >= _radius * 0.55f)
                        {
                            Vector3 inward = horizDist > 0.1f ? (-flatDelta / horizDist) : Vector3.zero;
                            Vector3 swirl = Vector3.Cross(Vector3.up, inward) * 4.5f;
                            Vector3 cycloneForce = inward * 7.5f + swirl + Vector3.up * 5.2f;
                            if (targetMage != null)
                                targetMage.RequestApplyExternalPull(cycloneForce);
                            PhysicsImpulseReceiver windImp = target.GetComponent<PhysicsImpulseReceiver>();
                            if (windImp != null)
                                windImp.AddImpulse(cycloneForce);
                        }
                        break;

                    case MagicElement.Lux:
                        // Selo de luz: reduz regeneração de MP e causa pulsos de luz
                        if (targetCombatant != null)
                            targetCombatant.RequestApplyMpRegenDamp(2.5f);
                        DealDamage(target, 4.5f, target.transform.position + Vector3.up);
                        break;

                    case MagicElement.Umbra:
                        // Prisão de sombras: enraiza por ~2s na primeira entrada + lentidão contínua
                        int targetKey = target.gameObject.GetHashCode();
                        float rootDur = _umbraRootedTargets.Add(targetKey) ? 2.0f : 0f;
                        if (targetMage != null)
                            targetMage.RequestApplyControlDebuff(slowMoveMult: 0.65f, slowJumpMult: 0.65f, slowDuration: 0.75f, rootDuration: rootDur);
                        break;
                }
            }
        }

        private void TriggerControlPulse()
        {
            Vector3 center = transform.position + Vector3.up * 0.6f;
            ArcaneCombatUtils.SpawnBurst(center, _radius * 0.9f, _profile != null ? _profile.PrimaryColor : Color.cyan, null);
            if (IsOwnerLocalOrOffline() && _executor != null && _profile != null)
                _executor.ApplyAreaEffectAuthoritative(transform.position, _radius, _profile, _owner, _profile.BaseDamage * 0.25f);
        }

        private void BuildTerraSolidPerimeterColliders()
        {
            Material sharedMat = SpellElementFlyweight.GetSharedUnlitMaterial();
            Color stoneCol = new Color(0.46f, 0.36f, 0.25f, 1f);

            if (_circle.location == CastLocation.Surgo)
            {
                // Muralha defensiva sólida à frente do mago com BoxCollider real
                GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.name = "TerraSolidWallCollider";
                wall.transform.SetParent(transform, false);
                wall.transform.localPosition = new Vector3(0f, 1.55f, 0f);
                wall.transform.localScale = new Vector3(4.6f, 3.1f, 0.75f);
                Renderer r = wall.GetComponent<Renderer>();
                if (r != null)
                {
                    r.sharedMaterial = sharedMat;
                    SpellElementFlyweight.ApplyColorWithPropertyBlock(r, stoneCol);
                }
            }
            else
            {
                // Jaula octogonal de pedra sólida com BoxColliders bloqueando movimento e projéteis
                const int segments = 6;
                for (int i = 0; i < segments; i++)
                {
                    float angle = (360f / segments) * i * Mathf.Deg2Rad;
                    GameObject seg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    seg.name = $"TerraPrisonWall_{i}";
                    seg.transform.SetParent(transform, false);
                    seg.transform.localPosition = new Vector3(Mathf.Cos(angle) * _radius, 1.5f, Mathf.Sin(angle) * _radius);
                    seg.transform.localRotation = Quaternion.LookRotation(new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)), Vector3.up);
                    seg.transform.localScale = new Vector3(2.4f, 3.0f, 0.55f);
                    Renderer r = seg.GetComponent<Renderer>();
                    if (r != null)
                    {
                        r.sharedMaterial = sharedMat;
                        SpellElementFlyweight.ApplyColorWithPropertyBlock(r, stoneCol);
                    }
                }
            }
        }

        private void BuildUmbraDarkDomeVisual()
        {
            GameObject dome = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dome.name = "UmbraShadowZoneVisual";
            dome.transform.SetParent(transform, false);
            dome.transform.localPosition = new Vector3(0f, 1.4f, 0f);
            dome.transform.localScale = Vector3.one * (_radius * 1.9f);
            Collider c = dome.GetComponent<Collider>();
            if (c != null) Destroy(c);

            Renderer r = dome.GetComponent<Renderer>();
            if (r != null)
            {
                r.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: false);
                SpellElementFlyweight.ApplyColorWithPropertyBlock(r, new Color(0.06f, 0.02f, 0.12f, 0.32f));
            }
        }

        private void DealDamage(CombatantIdentity target, float damage, Vector3 hitPoint)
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
                        _owner != null ? _owner.PlayerId : "Quadra",
                        _owner != null ? _owner.TeamId : TeamId.None,
                        damage, hitPoint, _profile != null ? _profile.DialectWord : "Quadra"));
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
