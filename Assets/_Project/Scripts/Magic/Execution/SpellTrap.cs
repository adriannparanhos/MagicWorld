using System.Collections.Generic;
using Fusion;
using MagicWorld.ArcaneLanguage;
using MagicWorld.Core;
using MagicWorld.Magic.Audio;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Visuals;
using MagicWorld.Networking;
using UnityEngine;

namespace MagicWorld.Magic.Execution
{
    /// <summary>
    /// Armadilha Mágica (Modo Porta — Página 6 [2] Deixar Aberto) sincronizada em GameMode.Shared:
    /// - Duração de 45 segundos no chão (alinhada ao terreno) com círculo mágico aberto via MaterialPropertyBlock (Flyweight).
    /// - Delay inicial de 0.8s (armDelay) para o conjurador nunca detonar no frame de plantio.
    /// - Gatilho 1 (Proximidade): ativa apenas quando OUTRO jogador (StateAuthority != caster) entra no raio (2.35m).
    /// - Gatilho 2 (Magia / LMB Fireball): TriggerTrap(...) detona imediatamente ao ser atingida por qualquer magia ou LMB,
    ///   permitindo detonação remota tática e reações em cadeia.
    /// - Sincronização: dispara RPC_TriggerSpellTrap ([Rpc(RpcSources.All, RpcTargets.All)]) para executar o SpellBlueprint
    ///   armazenado exatamente na posição da armadilha sem duplicação na rede.
    /// </summary>
    public sealed class SpellTrap : MonoBehaviour
    {
        public const float DefaultLifeTime = 45.0f;
        public const float DefaultArmDelay = 0.8f;
        public const float DefaultTriggerRadius = 2.35f;

        public static readonly List<SpellTrap> ActiveTraps = new List<SpellTrap>();

        private SpellBlueprint _blueprint;
        private ResolvedElementProfile _profile;
        private CombatantIdentity _owner;
        private ModularSpellExecutor _executor;
        private NetworkSpellCaster _casterNetwork;
        private PlayerRef _casterRef;
        private Vector3 _storedForward;
        private int _trapId;
        private int _castSeed;

        private float _armedAtTime;
        private float _expireAtTime;
        private bool _isTriggered;
        private bool _rpcSent;

        private Transform _ringVisualRoot;
        private SphereCollider _triggerCollider;

        public int TrapId => _trapId;
        public PlayerRef CasterRef => _casterRef;
        public CombatantIdentity Owner => _owner;
        public bool IsTriggered => _isTriggered;
        public bool IsArmed => !_isTriggered && Time.time >= _armedAtTime;
        public float LifeTime => DefaultLifeTime;
        public float ArmDelay => DefaultArmDelay;
        public float RemainingLifeTime => Mathf.Max(0f, _expireAtTime - Time.time);
        public SpellBlueprint StoredBlueprint => _blueprint;

        public static SpellTrap FindById(int trapId)
        {
            for (int i = 0; i < ActiveTraps.Count; i++)
            {
                if (ActiveTraps[i] != null && ActiveTraps[i]._trapId == trapId)
                    return ActiveTraps[i];
            }
            return null;
        }

        public static int DetonateAllForOwner(CombatantIdentity owner)
        {
            if (owner == null) return 0;
            int count = 0;
            for (int i = ActiveTraps.Count - 1; i >= 0; i--)
            {
                SpellTrap trap = ActiveTraps[i];
                if (trap != null && !trap._isTriggered && trap._owner == owner)
                {
                    trap.TriggerTrap(trap.transform.position + Vector3.up * 0.5f, bypassArmDelay: true);
                    count++;
                }
            }
            return count;
        }

        public void Initialize(
            SpellBlueprint blueprint,
            ResolvedElementProfile profile,
            CombatantIdentity owner,
            ModularSpellExecutor executor,
            NetworkSpellCaster casterNetwork,
            PlayerRef casterRef,
            Vector3 groundPos,
            Vector3 forwardDir,
            int trapId,
            int castSeed)
        {
            _blueprint = blueprint.Clone();
            _blueprint.outerTrigger = OuterRingTrigger.Clavis; // Ao detonar, executa a magia imediatamente
            _profile = profile;
            _owner = owner;
            _executor = executor;
            _casterNetwork = casterNetwork;
            _casterRef = casterRef;
            _trapId = trapId != 0 ? trapId : GetHashCode();
            _castSeed = castSeed;

            Vector3 flatFwd = new Vector3(forwardDir.x, 0f, forwardDir.z);
            _storedForward = flatFwd.sqrMagnitude > 0.001f ? flatFwd.normalized : Vector3.forward;

            transform.position = SnapToGround(groundPos);
            _armedAtTime = Time.time + DefaultArmDelay;
            _expireAtTime = Time.time + DefaultLifeTime;
            _isTriggered = false;
            _rpcSent = false;

            if (!ActiveTraps.Contains(this)) ActiveTraps.Add(this);

            _triggerCollider = gameObject.AddComponent<SphereCollider>();
            _triggerCollider.isTrigger = true;
            _triggerCollider.radius = DefaultTriggerRadius;
            _triggerCollider.center = new Vector3(0f, 0.55f, 0f);

            // Integração com colisão Magia x Magia
            SpellCollisionVolume vol = gameObject.AddComponent<SpellCollisionVolume>();
            vol.Initialize(_blueprint, _profile, _owner, isTrap: true);
            vol.OnSpellCollided += otherVol =>
            {
                if (IsArmed)
                    TriggerTrap(otherVol != null ? otherVol.transform.position : transform.position);
            };

            BuildOpenCircleVisual();
            SpellAudioLibrary.PlayPortaArm(transform.position);
        }

        private void OnDestroy()
        {
            ActiveTraps.Remove(this);
        }

        private void Update()
        {
            if (_isTriggered) return;

            if (Time.time >= _expireAtTime)
            {
                ExpireGracefully();
                return;
            }

            if (_ringVisualRoot != null)
            {
                float speed = IsArmed ? 42f : 120f;
                _ringVisualRoot.Rotate(0f, speed * Time.deltaTime, 0f, Space.Self);
                float pulse = IsArmed
                    ? 1.0f + Mathf.Sin(Time.time * 4.5f) * 0.07f
                    : Mathf.Lerp(0.35f, 1.0f, 1f - Mathf.Clamp01((_armedAtTime - Time.time) / DefaultArmDelay));
                _ringVisualRoot.localScale = Vector3.one * pulse;
            }
        }

        private void FixedUpdate()
        {
            if (!IsArmed || _rpcSent) return;

            // Backup de proximidade via OverlapSphere (garante detecção mesmo se o jogador já estava perto após o armDelay)
            Collider[] hits = Physics.OverlapSphere(transform.position + Vector3.up * 0.55f, DefaultTriggerRadius);
            for (int i = 0; i < hits.Length; i++)
            {
                if (TryCheckProximityTrigger(hits[i]))
                    return;
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!IsArmed || _rpcSent || other == null) return;
            TryCheckProximityTrigger(other);
        }

        private bool TryCheckProximityTrigger(Collider other)
        {
            if (other == null) return false;

            // Gatilho 1: Jogador passando por cima — apenas OUTROS jogadores (StateAuthority != caster) ativam!
            NetworkMagePlayer mage = other.GetComponentInParent<NetworkMagePlayer>();
            if (mage != null)
            {
                if (mage.Object != null && mage.Object.IsValid && _casterRef != PlayerRef.None)
                {
                    PlayerRef enteringRef = mage.Object.StateAuthority != PlayerRef.None ? mage.Object.StateAuthority : mage.Object.InputAuthority;
                    if (enteringRef == _casterRef)
                        return false; // Dono pode caminhar sobre a própria armadilha sem se explodir
                }
                else
                {
                    CombatantIdentity mageId = mage.GetComponent<CombatantIdentity>();
                    if (mageId != null && mageId == _owner)
                        return false;
                }

                NetworkCombatant nc = mage.GetComponent<NetworkCombatant>();
                if (nc != null && nc.IsDead) return false;

                Vector3 targetCenter = mage.transform.position + Vector3.up * 1.0f;
                Vector3 aimDir = (targetCenter - (transform.position + Vector3.up * 0.9f)).normalized;
                TriggerTrap(targetCenter, aimDir);
                return true;
            }

            // Fallback para alvos/combatentes sem NetworkMagePlayer (ex: testes offline)
            CombatantIdentity cid = other.GetComponentInParent<CombatantIdentity>();
            if (cid != null && cid != _owner)
            {
                Vector3 targetCenter = cid.transform.position + Vector3.up * 1.0f;
                Vector3 aimDir = (targetCenter - (transform.position + Vector3.up * 0.9f)).normalized;
                TriggerTrap(targetCenter, aimDir);
                return true;
            }

            return false;
        }

        /// <summary>
        /// Gatilho 2 (público): chamado por LMB (Fireball), Trias, Penta, Quadra, Orbis ou proximidade de inimigo.
        /// Sincroniza a detonação na rede via RPC_TriggerSpellTrap ([Rpc(RpcSources.All, RpcTargets.All)]).
        /// </summary>
        public void TriggerTrap(Vector3 triggerOrigin, Vector3? overrideAimDir = null, bool bypassArmDelay = false)
        {
            if (_isTriggered || _rpcSent) return;
            if (!bypassArmDelay && Time.time < _armedAtTime) return;

            Vector3 aimDir = overrideAimDir.HasValue && overrideAimDir.Value.sqrMagnitude > 0.001f
                ? overrideAimDir.Value.normalized
                : _storedForward;

            if (_casterNetwork != null && _casterNetwork.Object != null && _casterNetwork.Object.IsValid && _casterNetwork.Runner != null && _casterNetwork.Runner.IsRunning)
            {
                _rpcSent = true;
                _casterNetwork.RPC_TriggerSpellTrap(_trapId, triggerOrigin, aimDir);
            }
            else
            {
                ExecuteDetonationLocal(triggerOrigin, aimDir);
            }
        }

        /// <summary>
        /// Executa a detonação sincronizada em todos os clientes e destrói o círculo da armadilha.
        /// </summary>
        public void ExecuteDetonationLocal(Vector3 triggerOrigin, Vector3 aimDir)
        {
            if (_isTriggered) return;
            _isTriggered = true;
            _rpcSent = true;
            ActiveTraps.Remove(this);

            if (_triggerCollider != null) _triggerCollider.enabled = false;
            if (_ringVisualRoot != null) _ringVisualRoot.gameObject.SetActive(false);

            Vector3 trapPos = transform.position;
            SpellAudioLibrary.PlayPortaDetonate(_profile, trapPos);
            ArcaneCombatUtils.SpawnBurst(trapPos + Vector3.up * 0.5f, 2.8f, _profile != null ? _profile.PrimaryColor : Color.cyan, null);

            if (_executor != null && _blueprint != null && !_blueprint.IsEmpty)
            {
                MagicCircleData primary = _blueprint.PrimaryCircle;
                Vector3 launchOrigin = trapPos + Vector3.up * 0.9f;
                Vector3 resolvedDir = aimDir.sqrMagnitude > 0.001f ? aimDir.normalized : _storedForward;
                Vector3 resolvedAimPoint = trapPos;

                switch (primary.shape)
                {
                    case InvocationShape.Penta:
                        // Penta (Surgo ou Cado) executa centrada exatamente na posição da armadilha
                        resolvedAimPoint = trapPos;
                        _executor.ExecuteResolvedSpell(_blueprint, _owner, trapPos, resolvedDir, trapPos, _castSeed);
                        break;

                    case InvocationShape.Trias:
                        // Trias dispara da armadilha na direção do jogador que ativou (ou para frente/cima se ativada por LMB)
                        Vector3 toTrigger = triggerOrigin - launchOrigin;
                        if (toTrigger.sqrMagnitude > 0.25f)
                            resolvedDir = toTrigger.normalized;
                        else
                            resolvedDir = (_storedForward + Vector3.up * 0.35f).normalized;
                        resolvedAimPoint = launchOrigin + resolvedDir * 16f;
                        // Garante que o projétil/feixe nasça na armadilha (Locus)
                        for (int i = 0; i < _blueprint.circles.Count; i++)
                            _blueprint.circles[i].location = CastLocation.Locus;
                        _executor.ExecuteResolvedSpell(_blueprint, _owner, launchOrigin, resolvedDir, resolvedAimPoint, _castSeed);
                        break;

                    case InvocationShape.Quadra:
                        // Quadra cria a prisão/jaula imediatamente ao redor da armadilha
                        for (int i = 0; i < _blueprint.circles.Count; i++)
                            _blueprint.circles[i].location = CastLocation.Locus;
                        _executor.ExecuteResolvedSpell(_blueprint, _owner, trapPos, resolvedDir, trapPos, _castSeed);
                        break;

                    case InvocationShape.Orbis:
                        // Orbis gera pulso/estouro diretamente no ponto da armadilha (sem prender no conjurador distante)
                        ExecuteOrbisTrapDetonation(trapPos, primary);
                        break;

                    case InvocationShape.Gladius:
                    case InvocationShape.Custos:
                    case InvocationShape.Saltus:
                        // Gladius, Custos e Saltus executam centrados/orientados a partir da armadilha
                        _executor.ExecuteResolvedSpell(_blueprint, _owner, launchOrigin, resolvedDir, trapPos, _castSeed);
                        break;
                }
            }

            Destroy(gameObject, 0.15f);
        }

        private void ExecuteOrbisTrapDetonation(Vector3 trapPos, MagicCircleData primary)
        {
            float radius = primary.effectMode == SpellEffectMode.Fragor ? 5.6f : 4.4f;
            SpellVisualAssembler.BuildOrbisVisual(primary, _profile, ownerTransform: null, center: trapPos + Vector3.up * 0.8f, duration: 1.4f);
            SpellVisualAssembler.SpawnImpactExplosion(_profile, trapPos + Vector3.up * 0.6f, scale: 1.15f, withShockwaveDome: true);
            if (_executor != null && _profile != null)
            {
                float dmgMult = primary.effectMode == SpellEffectMode.Fragor ? 1.15f : 0.75f;
                _executor.ApplyAreaEffectAuthoritative(trapPos, radius, _profile, _owner, _profile.BaseDamage * dmgMult);
            }
        }

        private void ExpireGracefully()
        {
            if (_isTriggered) return;
            _isTriggered = true;
            ActiveTraps.Remove(this);
            ArcaneCombatUtils.SpawnBurst(transform.position + Vector3.up * 0.2f, 1.4f, _profile != null ? _profile.PrimaryColor : Color.cyan, null);
            Destroy(gameObject);
        }

        private void BuildOpenCircleVisual()
        {
            SpellElementFlyweight fw = SpellElementFlyweight.Get(_profile);
            Material sharedMat = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);

            GameObject root = new GameObject("OpenTrapCircleVisual");
            root.transform.SetParent(transform, false);
            root.transform.localPosition = new Vector3(0f, 0.14f, 0f);
            _ringVisualRoot = root.transform;

            // Anel externo ABERTO (285° com fenda rúnica visível de "Porta")
            CreateArcLine(root.transform, "OuterBrokenRing", DefaultTriggerRadius * 0.88f, 0.14f, 285f, sharedMat, fw.PrimaryColor, fw.HdrCoreColor);
            // Anel interno pulsante
            CreateArcLine(root.transform, "InnerBrokenRing", DefaultTriggerRadius * 0.52f, 0.10f, 300f, sharedMat, fw.SecondaryColor, fw.HdrOuterColor);
        }

        private static void CreateArcLine(Transform parent, string name, float radius, float width, float arcDegrees, Material sharedMat, Color col, Color hdr)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = false;
            const int segs = 32;
            lr.positionCount = segs;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.sharedMaterial = sharedMat;
            lr.startColor = col;
            lr.endColor = col;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            SpellElementFlyweight.ApplyColorWithPropertyBlock(lr, col, hdr);

            float arcRad = arcDegrees * Mathf.Deg2Rad;
            for (int i = 0; i < segs; i++)
            {
                float a = (i / (float)(segs - 1)) * arcRad;
                lr.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
            }
        }

        public static Vector3 SnapToGround(Vector3 pos)
        {
            Vector3 probe = new Vector3(pos.x, pos.y + 12f, pos.z);
            if (Physics.Raycast(probe, Vector3.down, out RaycastHit hit, 40f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<CombatantIdentity>() == null)
                    return hit.point;
            }
            return pos;
        }
    }
}
