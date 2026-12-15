using System.Collections.Generic;
using MagicWorld.Core;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Execution;
using MagicWorld.Networking;
using MagicWorld.Presentation;
using MagicWorld.Profile;
using MagicWorld.UI;
using MagicWorld.VoxelWorld;
using TMPro;
using UnityEngine;

namespace MagicWorld.Combat
{
    /// <summary>
    /// Bot Mago autônomo para testes de combate PvP e preenchimento de sala:
    /// - Move-se pela arena respeitando o terreno Marching Cubes, persegue/cerca o inimigo mais próximo
    ///   e dispara magias modulares reais (Trias + Fragor/Pulsus) que causam dano autoritativo no Player/outros Bots.
    /// - Registra abates no NetworkMatchManager e faz respawn automático após 20s.
    /// </summary>
    [RequireComponent(typeof(CombatantIdentity))]
    [RequireComponent(typeof(HealthComponent))]
    [RequireComponent(typeof(ModularSpellExecutor))]
    public sealed class BotMageController : MonoBehaviour
    {
        public static readonly List<BotMageController> AllBots = new List<BotMageController>();

        [Header("Bot Settings")]
        [SerializeField] private string botDisplayName = "Bot_1";
        [SerializeField] private float moveSpeed = 4.8f;
        [SerializeField] private float castIntervalMin = 2.0f;
        [SerializeField] private float castIntervalMax = 3.2f;
        [SerializeField] private float respawnDelaySeconds = 20.0f;

        private CombatantIdentity _identity;
        private HealthComponent _health;
        private ModularSpellExecutor _executor;
        private CapsuleCollider _collider;
        private GameObject _visualRoot;
        private BlockyCharacterAnimator _animator;

        private string _lastAttackerId;
        private bool _isDead;
        private float _respawnTimer;
        private float _castCooldown;
        private float _strafeSign = 1f;
        private float _strafeChangeTimer;
        private int _castCount;

        public string BotId => _identity != null ? _identity.PlayerId : name;
        public string DisplayName => botDisplayName;
        public bool IsDead => _isDead;
        public HealthComponent Health => _health;

        public static BotMageController SpawnBot(string botName, TeamId team, Vector3 spawnPos, int seed = 0)
        {
            GameObject go = new GameObject($"BotMage_{botName}");
            go.transform.position = spawnPos;

            CapsuleCollider col = go.AddComponent<CapsuleCollider>();
            col.height = 1.85f;
            col.radius = 0.45f;
            col.center = new Vector3(0f, 0.92f, 0f);

            go.AddComponent<CombatantIdentity>();
            go.AddComponent<HealthComponent>();
            go.AddComponent<ModularSpellExecutor>();
            go.AddComponent<PhysicsImpulseReceiver>();

            BotMageController bot = go.AddComponent<BotMageController>();
            bot.Initialize(botName, team, seed);
            return bot;
        }

        public void Initialize(string displayName, TeamId team, int seed)
        {
            botDisplayName = string.IsNullOrWhiteSpace(displayName) ? "Bot_1" : displayName.Trim();
            _identity = GetComponent<CombatantIdentity>();
            _health = GetComponent<HealthComponent>();
            _executor = GetComponent<ModularSpellExecutor>();
            _collider = GetComponent<CapsuleCollider>();

            string botId = $"Bot_{botDisplayName.Replace(" ", "_")}";
            _identity.Initialize(botId, team);

            _health.OnDamaged += HandleDamaged;
            _health.OnDeath += HandleDeath;

            _castCooldown = Random.Range(1.2f, 2.2f);
            _strafeSign = (seed % 2 == 0) ? 1f : -1f;
            _strafeChangeTimer = Random.Range(2f, 4f);

            BuildVisual(seed);

            if (NetworkMatchManager.Instance != null && NetworkMatchManager.Instance.HasStateAuthority)
            {
                NetworkMatchManager.Instance.RegisterCombatantOnHost(botId, botDisplayName, isBot: true);
            }
        }

        private void OnEnable()
        {
            if (!AllBots.Contains(this)) AllBots.Add(this);
        }

        private void OnDisable()
        {
            AllBots.Remove(this);
        }

        private void OnDestroy()
        {
            AllBots.Remove(this);
            if (_health != null)
            {
                _health.OnDamaged -= HandleDamaged;
                _health.OnDeath -= HandleDeath;
            }
        }

        private void BuildVisual(int seed)
        {
            if (_visualRoot != null) Destroy(_visualRoot);

            MageProfileData botProfile = new MageProfileData
            {
                mageName = botDisplayName,
                gender = (MageGender)(Mathf.Abs(seed) % 2),
                skinColorIndex = Mathf.Abs(seed) % 8,
                eyeColorIndex = Mathf.Abs(seed + 2) % 8,
                hairStyleIndex = Mathf.Abs(seed + 1) % 5,
                hairColorHex = MageProfileData.HairColorHexPalette[Mathf.Abs(seed) % MageProfileData.HairColorHexPalette.Length],
                hatIndex = Mathf.Abs(seed) % MageProfileData.HatNames.Length,
                staffIndex = Mathf.Abs(seed) % MageProfileData.StaffNames.Length
            };
            botProfile.Sanitize();

            Color robeCol = _identity.TeamId == TeamId.TeamA
                ? new Color(0.22f, 0.56f, 0.96f)
                : new Color(0.92f, 0.25f, 0.30f);

            _animator = BlockyHumanoidBuilder.BuildFromProfile(
                transform, "BotMageBody", botProfile, robeCol, new Color(0.9f, 0.72f, 0.28f),
                hideHeadForFirstPerson: false, includeStaffInHand: true, rootOffsetY: 0f);
            _visualRoot = _animator != null ? _animator.gameObject : null;

            // Placa de nome sobre a cabeça do Bot
            GameObject np = new GameObject("BotNameplate");
            np.transform.SetParent(_visualRoot.transform, false);
            np.transform.localPosition = new Vector3(0f, 2.38f, 0f);
            np.AddComponent<Billboard>();
            TextMeshPro tmp = np.AddComponent<TextMeshPro>();
            tmp.text = $"{botDisplayName} [BOT]";
            tmp.fontSize = 3.2f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = new Color(1f, 0.65f, 0.45f);
            tmp.fontStyle = FontStyles.Bold;
        }

        private void Update()
        {
            if (!NetworkAuthorityContext.IsAuthoritative && NetworkAuthorityContext.IsOnline)
                return;

            if (NetworkMatchManager.Instance != null && NetworkMatchManager.Instance.IsMatchEnded)
            {
                return;
            }

            if (_isDead)
            {
                _respawnTimer -= Time.deltaTime;
                if (_respawnTimer <= 0f)
                {
                    var occupied = FusionLobbyService.CollectActivePlayerPositions();
                    Vector3 pos = FusionLobbyService.FindSafeRandomSpawnPosition(occupied, 18f);
                    ForceRespawnAt(pos);
                }
                return;
            }

            Transform target = FindNearestTarget();
            if (target == null)
            {
                return;
            }

            Vector3 toTarget = target.position - transform.position;
            Vector3 flatToTarget = new Vector3(toTarget.x, 0f, toTarget.z);
            float dist = flatToTarget.magnitude;

            if (dist > 0.01f)
            {
                Quaternion lookRot = Quaternion.LookRotation(flatToTarget.normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, lookRot, Time.deltaTime * 8f);
            }

            _strafeChangeTimer -= Time.deltaTime;
            if (_strafeChangeTimer <= 0f)
            {
                _strafeSign = -_strafeSign;
                _strafeChangeTimer = Random.Range(2.0f, 4.0f);
            }

            // Movimentação tática: aproxima se longe (>16m), recua se colado (<7m), faz strafe no meio
            Vector3 moveDir = Vector3.zero;
            if (dist > 16f) moveDir += flatToTarget.normalized;
            else if (dist < 7f) moveDir -= flatToTarget.normalized;
            moveDir += Vector3.Cross(Vector3.up, flatToTarget.normalized) * (_strafeSign * 0.65f);

            bool moving = moveDir.sqrMagnitude > 0.05f;
            if (moving)
            {
                Vector3 nextPos = transform.position + moveDir.normalized * (moveSpeed * Time.deltaTime);
                if (VoxelWorldManager.Instance != null && VoxelWorldManager.Instance.IsWorldReady)
                {
                    float groundY = VoxelWorldManager.Instance.GetSurfaceHeight(nextPos.x, nextPos.z);
                    nextPos.y = Mathf.Lerp(transform.position.y, groundY + 0.05f, Time.deltaTime * 12f);
                }
                transform.position = nextPos;
            }

            // Disparo periódico de magias contra o alvo
            _castCooldown -= Time.deltaTime;
            if (_castCooldown <= 0f && dist <= 34f)
            {
                CastSpellAt(target);
                _castCooldown = Random.Range(castIntervalMin, castIntervalMax);
            }
        }

        public void CastSpellAt(Transform target)
        {
            if (_isDead || target == null || _executor == null) return;

            Vector3 origin = transform.position + Vector3.up * 1.45f + transform.forward * 0.65f;
            Vector3 aimPoint = target.position + Vector3.up * 1.05f;
            Vector3 aimDir = (aimPoint - origin).normalized;

            MagicElement[] elems = { MagicElement.Ignis, MagicElement.Aqua, MagicElement.Ventus, MagicElement.Lux, MagicElement.Umbra };
            SpellTrajectory[] trajs = { SpellTrajectory.Vor, SpellTrajectory.Sequor, SpellTrajectory.Reverbero };

            SpellBlueprint bp = SpellBlueprint.CreateDefault();
            bp.PrimaryCircle.element = elems[_castCount % elems.Length];
            bp.PrimaryCircle.shape = InvocationShape.Trias;
            bp.PrimaryCircle.trajectory = trajs[_castCount % trajs.Length];
            bp.PrimaryCircle.location = CastLocation.Locus;
            bp.PrimaryCircle.effectMode = (_castCount % 2 == 0) ? SpellEffectMode.Fragor : SpellEffectMode.Pulsus;
            bp.outerTrigger = OuterRingTrigger.Clavis;
            _castCount++;

            _animator?.TriggerCastAnimation();
            _executor.ExecuteSpell(bp, _identity, origin, aimDir, aimPoint, _castCount * 13);
        }

        private Transform FindNearestTarget()
        {
            Transform best = null;
            float bestDistSq = float.MaxValue;

            // Prioriza jogadores humanos vivos
            for (int i = 0; i < NetworkMagePlayer.AllPlayers.Count; i++)
            {
                NetworkMagePlayer p = NetworkMagePlayer.AllPlayers[i];
                if (p == null) continue;
                NetworkCombatant nc = p.GetComponent<NetworkCombatant>();
                if (nc != null && nc.IsDead) continue;

                float dSq = (p.transform.position - transform.position).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = p.transform;
                }
            }

            if (best != null) return best;

            // Fallback: outros bots vivos
            for (int i = 0; i < AllBots.Count; i++)
            {
                BotMageController other = AllBots[i];
                if (other == null || other == this || other._isDead) continue;
                float dSq = (other.transform.position - transform.position).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = other.transform;
                }
            }

            return best;
        }

        private void HandleDamaged(DamageContext ctx)
        {
            if (!string.IsNullOrWhiteSpace(ctx.AttackerId) && ctx.AttackerId != _identity.PlayerId)
            {
                _lastAttackerId = ctx.AttackerId;
            }
            Debug.Log($"[BotMage:{botDisplayName}] Recebeu {ctx.Amount:0.0} de dano de '{ctx.AttackerId}' | HP={_health.CurrentHealth:0.0}/{_health.MaxHealth:0.0}");
        }

        private void HandleDeath()
        {
            if (_isDead) return;
            _isDead = true;
            _respawnTimer = respawnDelaySeconds;

            if (_collider != null) _collider.enabled = false;
            if (_visualRoot != null) _visualRoot.SetActive(false);

            Debug.Log($"[BotMage:{botDisplayName}] ELIMINADO por '{_lastAttackerId}'! Respawn em {respawnDelaySeconds:0}s.");

            if (NetworkMatchManager.Instance != null && NetworkMatchManager.Instance.HasStateAuthority)
            {
                NetworkMatchManager.Instance.RecordKillOnHost(_lastAttackerId, _identity.PlayerId);
            }
        }

        public void ForceRespawnAt(Vector3 pos)
        {
            _isDead = false;
            _lastAttackerId = null;
            _respawnTimer = 0f;
            transform.position = pos;
            if (_health != null) _health.ResetHealth();
            if (_collider != null) _collider.enabled = true;
            if (_visualRoot != null) _visualRoot.SetActive(true);
        }
    }
}
