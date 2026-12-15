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
    /// Controlador real dos 7 efeitos elementais de QUADRA (Cerco / Prisão / Controle de Terreno):
    /// - Ignis: Jaula/anel de fogo com dano forte de queimadura ao tocar/atravessar a borda
    /// - Gravis: Poço gravitacional que puxa inimigos ao centro e reduz drasticamente a força de pulo
    /// - Terra: Muralha/prisão sólida com BoxColliders reais bloqueando movimento e projéteis
    /// - Aqua: Prisão aquática aplicando 50% de lentidão de movimento
    /// - Ventus: Ciclone de contenção lançando inimigos para cima e para o centro na borda
    /// - Lux: Selo de luz reduzindo regeneração de MP e pulsando dano sagrado
    /// - Umbra: Prisão de sombras enraizando inimigos (~2s) e escurecendo a zona
    /// </summary>
    public sealed class QuadraZoneBehaviour : MonoBehaviour, ISpellHost
    {
        public const float TerraStructureDuration = 600f; // 10 minutos
        public const int MaxActiveEarthStructuresPerPlayer = 6;

        private static readonly Dictionary<string, Queue<QuadraZoneBehaviour>> EarthStructuresByOwner =
            new Dictionary<string, Queue<QuadraZoneBehaviour>>();

        private MagicCircleData _circle;
        private ResolvedElementProfile _profile;
        private CombatantIdentity _owner;
        private ModularSpellExecutor _executor;

        private float _radius = 3.2f;
        private float _duration = 6.0f;
        private float _tickTimer;
        private float _pulseTimer;
        private float _hostPulseTimer = 0.45f;
        private int _hostEmissionIndex;
        private bool _expiredNotified;
        private bool _isCrumbling;
        private float _crumbleElapsed;
        private Vector3 _crumbleStartPos;
        private readonly HashSet<int> _umbraRootedTargets = new HashSet<int>();

        public Transform HostTransform => transform;
        public MagicElement Element => _circle != null ? _circle.element : MagicElement.None;
        public float ZoneRadius => _radius;
        public float ConfiguredDuration => _duration;
        public bool IsCrumbling => _isCrumbling;
        public WindCurrentField WindField { get; private set; }
        public GravityWellField GravityField { get; private set; }

        public static int GetActiveEarthStructureCount(string ownerId)
        {
            string key = string.IsNullOrEmpty(ownerId) ? "World" : ownerId;
            if (!EarthStructuresByOwner.TryGetValue(key, out Queue<QuadraZoneBehaviour> q)) return 0;
            int alive = 0;
            foreach (QuadraZoneBehaviour z in q)
            {
                if (z != null && !z._isCrumbling) alive++;
            }
            return alive;
        }

        public static void ClearEarthStructureRegistry()
        {
            EarthStructuresByOwner.Clear();
        }

        public event Action<Vector3, Vector3> OnHostPulse;
        public event Action<Vector3> OnHostExpired;

        public Vector3 GetEmissionPoint(int index)
        {
            if (_circle != null && _circle.location == CastLocation.Surgo)
            {
                float offset = ((index % 3) - 1) * 1.4f;
                return transform.position + transform.right * offset + Vector3.up * 2.4f;
            }
            float angle = (index * 60f) * Mathf.Deg2Rad;
            return transform.position + new Vector3(Mathf.Cos(angle) * (_radius * 0.7f), 2.2f, Mathf.Sin(angle) * (_radius * 0.7f));
        }

        public Vector3 GetEmissionDirection(int index, Vector3 fallbackAim)
        {
            if (fallbackAim.sqrMagnitude > 0.001f) return fallbackAim.normalized;
            return Vector3.up;
        }

        public bool IsPonsBridge { get; private set; }
        public bool IsColumnaElevator { get; private set; }

        public void Initialize(
            MagicCircleData circle,
            ResolvedElementProfile profile,
            CombatantIdentity owner,
            ModularSpellExecutor executor,
            float radius,
            float duration,
            Vector3 aimDir = default)
        {
            _circle = circle;
            _profile = profile;
            _owner = owner;
            _executor = executor;
            _radius = Mathf.Clamp(radius, 2.2f, 6.5f);
            _duration = Mathf.Max(2.0f, duration);

            if (_circle.location == CastLocation.Pons)
            {
                BuildPonsBridgeOrRamp(aimDir);
                if (_circle.element == MagicElement.Terra || (_profile != null && _profile.HighStructureDurability))
                    RegisterEarthStructureFifo();
            }
            else if (_circle.location == CastLocation.Columna)
            {
                BuildColumnaElevatorPillar();
                if (_circle.element == MagicElement.Terra || (_profile != null && _profile.HighStructureDurability))
                    RegisterEarthStructureFifo();
            }
            else if (_circle.element == MagicElement.Terra || (_profile != null && _profile.HighStructureDurability))
            {
                BuildTerraSolidPerimeterColliders();
                RegisterEarthStructureFifo();
            }
            else if (_circle.element == MagicElement.Umbra)
            {
                BuildUmbraDarkDomeVisual();
            }

            // Campos físicos reais (Fase 2)
            if ((_profile != null && _profile.PullsObjects) || _circle.element == MagicElement.Gravis)
            {
                GravityField = gameObject.AddComponent<GravityWellField>();
                GravityField.ConfigureField(_profile, _owner, _radius + 1.5f, 14f, Vector3.zero, affectOwner: false);
            }
            else if (_circle.element == MagicElement.Ventus || (_profile != null && _profile.Fusion == ElementalFusion.Vortex))
            {
                WindField = gameObject.AddComponent<WindCurrentField>();
                // Corrente ascendente vertical em Quadra permite que o próprio jogador pule/voe ao entrar na barreira!
                WindField.ConfigureField(_profile, _owner, _radius + 0.6f, 14.5f, Vector3.up, affectOwner: true);
            }
        }

        private void RegisterEarthStructureFifo()
        {
            string key = _owner != null && !string.IsNullOrEmpty(_owner.PlayerId) ? _owner.PlayerId : "World";
            if (!EarthStructuresByOwner.TryGetValue(key, out Queue<QuadraZoneBehaviour> queue))
            {
                queue = new Queue<QuadraZoneBehaviour>();
                EarthStructuresByOwner[key] = queue;
            }

            // Limpa entradas nulas ou já desmoronando da frente da fila
            while (queue.Count > 0 && (queue.Peek() == null || queue.Peek()._isCrumbling))
                queue.Dequeue();

            queue.Enqueue(this);

            // Limite seguro de 6 estruturas de Terra por jogador: ao criar a 7ª, a mais antiga desmorona automaticamente!
            while (queue.Count > MaxActiveEarthStructuresPerPlayer)
            {
                QuadraZoneBehaviour oldest = queue.Dequeue();
                if (oldest != null && oldest != this && !oldest._isCrumbling)
                {
                    oldest.BeginCrumbleAndDestroy();
                }
            }
        }

        public void BeginCrumbleAndDestroy()
        {
            if (_isCrumbling) return;
            _isCrumbling = true;
            _crumbleElapsed = 0f;
            _crumbleStartPos = transform.position;
            Destroy(gameObject, 0.45f);
        }

        private void OnDestroy()
        {
            if (!_expiredNotified)
            {
                _expiredNotified = true;
                OnHostExpired?.Invoke(transform.position + Vector3.up * 1.2f);
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_isCrumbling)
            {
                _crumbleElapsed += dt;
                float t = Mathf.Clamp01(_crumbleElapsed / 0.45f);
                transform.position = _crumbleStartPos + Vector3.down * (t * 2.8f) +
                    new Vector3(Mathf.Sin(_crumbleElapsed * 48f) * 0.08f, 0f, Mathf.Cos(_crumbleElapsed * 42f) * 0.08f);
                return;
            }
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
                    EmitHostPulse();
                }
            }
            else if (OnHostPulse != null)
            {
                _hostPulseTimer -= dt;
                if (_hostPulseTimer <= 0f)
                {
                    _hostPulseTimer = 1.05f;
                    EmitHostPulse();
                }
            }
        }

        private void EmitHostPulse()
        {
            if (OnHostPulse == null) return;
            Vector3 pt = GetEmissionPoint(_hostEmissionIndex);
            Vector3 dir = GetEmissionDirection(_hostEmissionIndex, transform.forward);
            _hostEmissionIndex++;
            OnHostPulse.Invoke(pt, dir);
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

        private void BuildPonsBridgeOrRamp(Vector3 aimDir)
        {
            IsPonsBridge = true;
            // Inclinação acompanha o pitch da mira (-24° descendo até +28° subindo montanha!)
            float pitchDeg = 0f;
            if (aimDir.sqrMagnitude > 0.001f)
            {
                float sinY = Mathf.Clamp(aimDir.normalized.y, -0.42f, 0.48f);
                pitchDeg = -Mathf.Asin(sinY) * Mathf.Rad2Deg;
            }

            const float length = 9.5f;
            const float width = 3.2f;
            const float thickness = 0.45f;

            GameObject ramp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ramp.name = _profile != null && _profile.Fusion == ElementalFusion.Glacies ? "FrozenPonsRamp" : "QuadraPonsRamp";
            ramp.transform.SetParent(transform, false);
            Quaternion slopeRot = Quaternion.Euler(pitchDeg, 0f, 0f);
            ramp.transform.localRotation = slopeRot;
            ramp.transform.localPosition = slopeRot * new Vector3(0f, -0.15f, length * 0.5f);
            ramp.transform.localScale = new Vector3(width, thickness, length);

            Renderer r = ramp.GetComponent<Renderer>();
            if (r != null)
            {
                r.sharedMaterial = SpellElementFlyweight.GetSharedUnlitMaterial();
                Color col = _profile != null ? Color.Lerp(_profile.PrimaryColor, new Color(0.45f, 0.38f, 0.30f), 0.35f) : new Color(0.48f, 0.38f, 0.28f);
                SpellElementFlyweight.ApplyColorWithPropertyBlock(r, col);
            }

            // Se Glacies (Gelo), marca células ao longo da rampa como Frozen para virar escorregador turbo!
            if (_profile != null && (_profile.FreezesTarget || _profile.Fusion == ElementalFusion.Glacies))
            {
                var sm = MagicWorld.World.VoxelSurfaceStateManager.EnsureInstance();
                for (int s = 1; s <= 8; s++)
                {
                    Vector3 sampleWorld = transform.TransformPoint(slopeRot * new Vector3(0f, 0.15f, s * 1.1f));
                    sm.SetCellState(sampleWorld, MagicWorld.World.SurfaceState.Frozen, _duration, GetOwnerPlayerRef());
                }
            }
        }

        private void BuildColumnaElevatorPillar()
        {
            IsColumnaElevator = true;
            const float pillarHeight = 4.6f;

            GameObject pillar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pillar.name = "QuadraColumnaPillar";
            pillar.transform.SetParent(transform, false);
            pillar.transform.localPosition = new Vector3(0f, pillarHeight * 0.5f, 0f);
            pillar.transform.localScale = new Vector3(2.4f, pillarHeight, 2.4f);

            Renderer r = pillar.GetComponent<Renderer>();
            if (r != null)
            {
                r.sharedMaterial = SpellElementFlyweight.GetSharedUnlitMaterial();
                Color col = _profile != null ? Color.Lerp(_profile.PrimaryColor, new Color(0.46f, 0.36f, 0.25f), 0.4f) : new Color(0.46f, 0.36f, 0.25f);
                SpellElementFlyweight.ApplyColorWithPropertyBlock(r, col);
            }

            // Eleva fisicamente o conjurador ou qualquer combatente sobre o pilar para o topo (+ impulso vertical!)
            Collider[] hits = Physics.OverlapSphere(transform.position + Vector3.up * 1.0f, 2.2f);
            for (int i = 0; i < hits.Length; i++)
            {
                CombatantIdentity cid = hits[i].GetComponentInParent<CombatantIdentity>();
                if (cid == null) continue;

                NetworkMagePlayer mage = cid.GetComponent<NetworkMagePlayer>();
                if (mage != null)
                {
                    if (cid == _owner)
                    {
                        mage.TeleportAuthoritative(transform.position + Vector3.up * (pillarHeight + 0.25f));
                        mage.ApplyExternalVerticalLaunch(7.5f);
                    }
                    else
                    {
                        mage.RequestApplyExternalPull(Vector3.up * 14.0f);
                    }
                }
                else
                {
                    cid.transform.position = transform.position + Vector3.up * (pillarHeight + 0.25f);
                }

                PhysicsImpulseReceiver imp = cid.GetComponent<PhysicsImpulseReceiver>();
                if (imp != null) imp.AddImpulse(Vector3.up * 12.0f);
            }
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
