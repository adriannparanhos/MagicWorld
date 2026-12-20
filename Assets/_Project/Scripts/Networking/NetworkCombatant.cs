using Fusion;
using MagicWorld.Combat;
using MagicWorld.Core;
using UnityEngine;

namespace MagicWorld.Networking
{
    /// <summary>
    /// Combate autoritativo em rede (Photon Fusion 2 Host Mode):
    /// sincroniza HP, MP, TeamId, IsDead, Friendly Fire, regeneração de mana e respawn em 5s.
    /// </summary>
    public sealed class NetworkCombatant : NetworkBehaviour
    {
        public const float DefaultRespawnDelaySeconds = 20.0f;

        [SerializeField] private float defaultMaxHealth = 100f;
        [SerializeField] private float defaultMaxMana = 100f;
        [SerializeField] private float manaRegenPerSecond = 12f;
        [SerializeField] private float respawnDelaySeconds = DefaultRespawnDelaySeconds;

        [Networked] public float CurrentHP { get; set; }
        [Networked] public float MaxHP { get; set; }
        [Networked] public float CurrentMP { get; set; }
        [Networked] public float MaxMP { get; set; }
        [Networked] public int TeamIdValue { get; set; }
        [Networked] public NetworkBool IsDead { get; set; }
        [Networked] public TickTimer RespawnTimer { get; set; }

        // Buffs / Debuffs de Orbis e Quadra sincronizados em GameMode.Shared
        [Networked] public float ShieldHP { get; set; }
        [Networked] private TickTimer ShieldTimer { get; set; }
        [Networked] public float DamageReduction { get; set; }
        [Networked] private TickTimer DamageReductionTimer { get; set; }
        [Networked] private TickTimer BurnTimer { get; set; }
        [Networked] private float BurnDps { get; set; }
        [Networked] private TickTimer WetTimer { get; set; }
        [Networked] private TickTimer MpRegenDampTimer { get; set; }

        // Fallback local para testes diretos sem NetworkRunner ativo
        private float _localShieldHP;
        private float _localShieldUntil;
        private float _localDamageReduction;
        private float _localDrUntil;
        private float _localBurnUntil;
        private float _localBurnDps;
        private float _localWetUntil;
        private float _burnTickAccum;
        private string _burnAttackerId;
        private float _localMpDampUntil;

        public event System.Action OnShieldBroken;

        private bool IsNetworkedActive => Object != null && Object.IsValid && Runner != null && Runner.IsRunning;

        public float ActiveShieldHP
        {
            get
            {
                if (IsNetworkedActive)
                    return !ShieldTimer.ExpiredOrNotRunning(Runner) ? Mathf.Max(0f, ShieldHP) : 0f;
                return Time.time < _localShieldUntil ? Mathf.Max(0f, _localShieldHP) : 0f;
            }
        }

        public float ActiveDamageReduction
        {
            get
            {
                if (IsNetworkedActive)
                    return !DamageReductionTimer.ExpiredOrNotRunning(Runner) ? Mathf.Clamp(DamageReduction, 0f, 0.75f) : 0f;
                return Time.time < _localDrUntil ? Mathf.Clamp(_localDamageReduction, 0f, 0.75f) : 0f;
            }
        }

        public bool IsBurning => IsNetworkedActive
            ? !BurnTimer.ExpiredOrNotRunning(Runner)
            : Time.time < _localBurnUntil;

        public bool IsWet => IsNetworkedActive
            ? !WetTimer.ExpiredOrNotRunning(Runner)
            : Time.time < _localWetUntil;

        private string _lastAttackerId;

        public float RespawnDelaySeconds => respawnDelaySeconds;
        public float RemainingRespawnSeconds
        {
            get
            {
                if (!IsDead || Runner == null || !Runner.IsRunning) return 0f;
                return Mathf.Max(0f, RespawnTimer.RemainingTime(Runner) ?? 0f);
            }
        }

        private HealthComponent _health;
        private ManaComponent _mana;
        private CombatantIdentity _identity;
        private NetworkMagePlayer _magePlayer;
        private Vector3 _initialSpawnPos;
        private Quaternion _initialSpawnRot;
        private bool _lastDeadVisual;

        public TeamId Team => (TeamId)TeamIdValue;
        public HealthComponent Health => _health;
        public ManaComponent Mana => _mana;
        public CombatantIdentity Identity => _identity;

        private void Awake()
        {
            _health = GetComponent<HealthComponent>();
            _mana = GetComponent<ManaComponent>();
            _identity = GetComponent<CombatantIdentity>();
            _magePlayer = GetComponent<NetworkMagePlayer>();
        }

        public override void Spawned()
        {
            if (_health != null) _health.IsNetworkControlled = true;
            if (_mana != null) _mana.IsNetworkControlled = true;

            if (HasStateAuthority && MaxHP <= 0f)
            {
                MaxHP = defaultMaxHealth;
                CurrentHP = defaultMaxHealth;
                MaxMP = defaultMaxMana;
                CurrentMP = defaultMaxMana;
                IsDead = false;
            }

            if (_identity != null && Object != null && Object.IsValid)
            {
                PlayerRef ownerRef = Object.StateAuthority != PlayerRef.None ? Object.StateAuthority : Object.InputAuthority;
                _identity.Initialize($"Player_{ownerRef.PlayerId}", Team);
            }

            SyncComponentsFromNetwork();
        }

        public void InitializeOnHost(TeamId team, Vector3 spawnPos, Quaternion spawnRot)
        {
            if (!HasStateAuthority) return;
            TeamIdValue = (int)team;
            MaxHP = defaultMaxHealth;
            CurrentHP = defaultMaxHealth;
            MaxMP = defaultMaxMana;
            CurrentMP = defaultMaxMana;
            IsDead = false;
            _initialSpawnPos = spawnPos;
            _initialSpawnRot = spawnRot;

            if (_identity != null)
            {
                PlayerRef ownerRef = Object.StateAuthority != PlayerRef.None ? Object.StateAuthority : Object.InputAuthority;
                string pid = $"Player_{ownerRef.PlayerId}";
                _identity.Initialize(pid, team);
                string displayName = _magePlayer != null && !string.IsNullOrWhiteSpace(_magePlayer.NetMageName.ToString())
                    ? _magePlayer.NetMageName.ToString()
                    : pid;
                NetworkMatchManager.Instance?.RequestRegisterCombatant(pid, displayName, isBot: false);
            }
        }

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority) return;

            if (IsDead)
            {
                if (RespawnTimer.Expired(Runner))
                {
                    RespawnOnHost();
                }
                return;
            }

            // Expiração de escudo e redução de dano
            if (ShieldHP > 0f && ShieldTimer.ExpiredOrNotRunning(Runner))
            {
                ShieldHP = 0f;
            }
            if (DamageReduction > 0f && DamageReductionTimer.ExpiredOrNotRunning(Runner))
            {
                DamageReduction = 0f;
            }

            // DoT de queimadura (Ignis + Orbis / Ignis + Quadra)
            if (!BurnTimer.ExpiredOrNotRunning(Runner) && BurnDps > 0f)
            {
                _burnTickAccum += Runner.DeltaTime;
                if (_burnTickAccum >= 0.5f)
                {
                    _burnTickAccum -= 0.5f;
                    float tickDmg = BurnDps * 0.5f;
                    DamageContext burnCtx = new DamageContext(
                        string.IsNullOrEmpty(_burnAttackerId) ? "IgnisBurn" : _burnAttackerId,
                        TeamId.None,
                        tickDmg,
                        transform.position + Vector3.up,
                        "IgnisBurn");
                    ApplyAuthoritativeDamage(burnCtx, allowSelfDamage: true);
                }
            }

            // Regeneração passiva autoritativa de Mana (reduzida sob Lux + Quadra)
            if (CurrentMP < MaxMP && manaRegenPerSecond > 0f)
            {
                float regenMult = !MpRegenDampTimer.ExpiredOrNotRunning(Runner) ? 0.25f : 1f;
                CurrentMP = Mathf.Min(MaxMP, CurrentMP + manaRegenPerSecond * regenMult * Runner.DeltaTime);
            }
        }

        private void Update()
        {
            if (IsNetworkedActive) return;

            if (_localShieldHP > 0f && Time.time >= _localShieldUntil)
                _localShieldHP = 0f;
            if (_localDamageReduction > 0f && Time.time >= _localDrUntil)
                _localDamageReduction = 0f;

            if (Time.time < _localBurnUntil && _localBurnDps > 0f && _health != null && !_health.IsDead)
            {
                _burnTickAccum += Time.deltaTime;
                if (_burnTickAccum >= 0.5f)
                {
                    _burnTickAccum -= 0.5f;
                    _health.TakeDamage(new DamageContext(
                        string.IsNullOrEmpty(_burnAttackerId) ? "IgnisBurn" : _burnAttackerId,
                        TeamId.None,
                        _localBurnDps * 0.5f,
                        transform.position + Vector3.up,
                        "IgnisBurn"));
                }
            }
        }

        public override void Render()
        {
            SyncComponentsFromNetwork();

            if (_lastDeadVisual != (bool)IsDead)
            {
                _lastDeadVisual = IsDead;
                if (_magePlayer != null) _magePlayer.SetAliveVisualState(!IsDead);
            }
        }

        private void SyncComponentsFromNetwork()
        {
            if (_identity != null && Object != null && Object.IsValid && string.IsNullOrEmpty(_identity.PlayerId))
            {
                PlayerRef ownerRef = Object.StateAuthority != PlayerRef.None ? Object.StateAuthority : Object.InputAuthority;
                _identity.Initialize($"Player_{ownerRef.PlayerId}", Team);
            }

            if (_health != null) _health.SyncFromNetwork(CurrentHP, MaxHP > 0f ? MaxHP : defaultMaxHealth);
            if (_mana != null) _mana.SyncFromNetwork(CurrentMP, MaxMP > 0f ? MaxMP : defaultMaxMana);
        }

        public bool TryConsumeManaOnHost(float amount)
        {
            if (!HasStateAuthority || IsDead) return false;
            if (amount <= 0f) return true;
            if (CurrentMP < amount) return false;
            CurrentMP = Mathf.Max(0f, CurrentMP - amount);
            return true;
        }

        public void RestoreManaOnHost(float amount)
        {
            if (!HasStateAuthority || amount <= 0f) return;
            CurrentMP = Mathf.Min(MaxMP, CurrentMP + amount);
        }

        public void HealOnHost(float amount)
        {
            if (amount <= 0f) return;
            if (IsNetworkedActive)
            {
                if (!HasStateAuthority || IsDead) return;
                CurrentHP = Mathf.Min(MaxMP > 0f ? MaxHP : defaultMaxHealth, CurrentHP + amount);
            }
            else if (_health != null && !_health.IsDead)
            {
                _health.Heal(amount);
            }
        }

        public void GrantShield(float shieldAmount, float duration)
        {
            if (shieldAmount <= 0f || duration <= 0f) return;
            if (IsNetworkedActive)
            {
                if (!HasStateAuthority || IsDead) return;
                ShieldHP = Mathf.Max(ShieldHP, shieldAmount);
                ShieldTimer = TickTimer.CreateFromSeconds(Runner, duration);
            }
            else
            {
                _localShieldHP = Mathf.Max(_localShieldHP, shieldAmount);
                _localShieldUntil = Time.time + duration;
            }
        }

        public void GrantDamageReduction(float reductionFraction, float duration)
        {
            float clamped = Mathf.Clamp(reductionFraction, 0f, 0.75f);
            if (IsNetworkedActive)
            {
                if (!HasStateAuthority || IsDead) return;
                DamageReduction = Mathf.Max(DamageReduction, clamped);
                DamageReductionTimer = TickTimer.CreateFromSeconds(Runner, duration);
            }
            else
            {
                _localDamageReduction = Mathf.Max(_localDamageReduction, clamped);
                _localDrUntil = Time.time + duration;
            }
        }

        public void CleanseBurn()
        {
            _burnTickAccum = 0f;
            _localBurnUntil = 0f;
            _localBurnDps = 0f;
            if (IsNetworkedActive)
            {
                if (HasStateAuthority)
                {
                    BurnTimer = default;
                    BurnDps = 0f;
                }
                else
                {
                    RPC_CleanseBurn();
                }
            }
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_CleanseBurn()
        {
            if (!HasStateAuthority) return;
            _burnTickAccum = 0f;
            BurnTimer = default;
            BurnDps = 0f;
        }

        public void RequestApplyWet(float duration)
        {
            if (duration <= 0f) return;
            if (IsNetworkedActive)
            {
                if (HasStateAuthority)
                    ApplyWetLocal(duration);
                else
                    RPC_ApplyWet(duration);
            }
            else
            {
                ApplyWetLocal(duration);
            }
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_ApplyWet(float duration)
        {
            if (!HasStateAuthority || IsDead) return;
            ApplyWetLocal(Mathf.Clamp(duration, 0.5f, 10f));
        }

        private void ApplyWetLocal(float duration)
        {
            // Água apaga queimaduras ativas imediatamente!
            _burnTickAccum = 0f;
            _localBurnUntil = 0f;
            _localBurnDps = 0f;
            if (IsNetworkedActive && HasStateAuthority)
            {
                BurnTimer = default;
                BurnDps = 0f;
                WetTimer = TickTimer.CreateFromSeconds(Runner, duration);
            }
            else
            {
                _localWetUntil = Time.time + duration;
            }
        }

        public void CleanseWet()
        {
            _localWetUntil = 0f;
            if (IsNetworkedActive)
            {
                if (HasStateAuthority)
                    WetTimer = default;
                else
                    RPC_CleanseWet();
            }
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_CleanseWet()
        {
            if (!HasStateAuthority) return;
            WetTimer = default;
        }

        public void RequestApplyBurn(float dps, float duration, PlayerRef attacker, string attackerId = null)
        {
            if (dps <= 0f || duration <= 0f) return;
            if (IsNetworkedActive)
            {
                if (HasStateAuthority)
                    ApplyBurnLocal(dps, duration, attacker != PlayerRef.None ? $"Player_{attacker.PlayerId}" : attackerId);
                else
                    RPC_ApplyBurn(dps, duration, attacker);
            }
            else
            {
                ApplyBurnLocal(dps, duration, attackerId);
            }
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_ApplyBurn(float dps, float duration, PlayerRef attacker)
        {
            if (!HasStateAuthority || IsDead) return;
            ApplyBurnLocal(dps, duration, attacker != PlayerRef.None ? $"Player_{attacker.PlayerId}" : "IgnisBurn");
        }

        private void ApplyBurnLocal(float dps, float duration, string attackerId)
        {
            _burnAttackerId = attackerId;
            _localWetUntil = 0f; // Fogo evapora o estado Molhado!
            if (IsNetworkedActive && HasStateAuthority)
            {
                WetTimer = default;
                BurnDps = Mathf.Max(BurnDps, dps);
                BurnTimer = TickTimer.CreateFromSeconds(Runner, duration);
            }
            else
            {
                _localBurnDps = Mathf.Max(_localBurnDps, dps);
                _localBurnUntil = Time.time + duration;
            }
        }

        public void RequestApplyMpRegenDamp(float duration)
        {
            if (duration <= 0f) return;
            if (IsNetworkedActive)
            {
                if (HasStateAuthority)
                    MpRegenDampTimer = TickTimer.CreateFromSeconds(Runner, duration);
                else
                    RPC_ApplyMpRegenDamp(duration);
            }
            else
            {
                _localMpDampUntil = Time.time + duration;
            }
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_ApplyMpRegenDamp(float duration)
        {
            if (!HasStateAuthority || IsDead) return;
            MpRegenDampTimer = TickTimer.CreateFromSeconds(Runner, Mathf.Clamp(duration, 0.5f, 8f));
        }

        /// <summary>
        /// Absorve dano via DamageReduction e ShieldHP (usado tanto no modo online quanto offline).
        /// Retorna o dano restante que deve ser aplicado ao HP real.
        /// </summary>
        public float AbsorbIncomingDamage(float rawDamage)
        {
            if (rawDamage <= 0f) return 0f;
            float dmg = rawDamage * (1f - ActiveDamageReduction);
            float curShield = ActiveShieldHP;
            if (curShield > 0f)
            {
                float absorbed = Mathf.Min(curShield, dmg);
                dmg -= absorbed;
                float remainingShield = curShield - absorbed;
                if (IsNetworkedActive && HasStateAuthority)
                    ShieldHP = remainingShield;
                else
                    _localShieldHP = remainingShield;

                if (remainingShield <= 0.01f)
                {
                    if (IsNetworkedActive && HasStateAuthority)
                    {
                        ShieldHP = 0f;
                        ShieldTimer = default;
                    }
                    else
                    {
                        _localShieldHP = 0f;
                        _localShieldUntil = 0f;
                    }
                    OnShieldBroken?.Invoke();
                }
            }
            return Mathf.Max(0f, dmg);
        }

        /// <summary>
        /// RPC oficial de dano em GameMode.Shared: qualquer jogador envia dano para a StateAuthority do mago atingido.
        /// </summary>
        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_TakeDamage(float damage, PlayerRef attacker, Vector3 hitPoint)
        {
            if (!HasStateAuthority || IsDead || damage <= 0f) return;
            string attackerId = attacker != PlayerRef.None ? $"Player_{attacker.PlayerId}" : "World";
            DamageContext ctx = new DamageContext(attackerId, TeamId.None, damage, hitPoint, "SharedSpell");
            ApplyAuthoritativeDamage(ctx, allowSelfDamage: false);
        }

        public void ApplyAuthoritativeDamage(DamageContext context, bool allowSelfDamage)
        {
            if (!HasStateAuthority || IsDead || context.Amount <= 0f) return;
            if (NetworkMatchManager.Instance != null && NetworkMatchManager.Instance.IsMatchEnded) return;

            bool isSelf = _identity != null && context.AttackerId == _identity.PlayerId;
            if (isSelf && !allowSelfDamage)
            {
                return;
            }

            if (!isSelf && !string.IsNullOrWhiteSpace(context.AttackerId))
            {
                _lastAttackerId = context.AttackerId;
            }

            float finalDamage = AbsorbIncomingDamage(context.Amount);
            if (finalDamage <= 0.01f)
            {
                Debug.Log($"[NetworkCombatant:{_identity?.PlayerId}] Escudo absorveu {context.Amount:0.0} de dano! ShieldRestante={ActiveShieldHP:0.0}");
                return;
            }

            CurrentHP = Mathf.Max(0f, CurrentHP - finalDamage);
            bool killedTarget = CurrentHP <= 0f;
            Debug.Log($"[NetworkCombatant:{_identity?.PlayerId}] Recebeu {finalDamage:0.0} de dano (bruto={context.Amount:0.0}) de '{context.AttackerId}' | HP={CurrentHP:0.0}/{MaxHP:0.0}");
            RPC_NotifyDamaged(finalDamage, context.HitPoint, (int)context.AttackerTeam, context.AttackerId ?? string.Empty, killedTarget, context.SpellId ?? "Spell");

            if (killedTarget)
            {
                float delay = Mathf.Max(DefaultRespawnDelaySeconds, respawnDelaySeconds);
                IsDead = true;
                RespawnTimer = TickTimer.CreateFromSeconds(Runner, delay);
                Debug.Log($"[NetworkCombatant:{_identity?.PlayerId}] MORREU! Ultimo atacante='{_lastAttackerId}' | Respawn em {delay:0}s");
                NetworkMatchManager.Instance?.RequestRecordKill(_lastAttackerId, _identity != null ? _identity.PlayerId : string.Empty);
            }
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_NotifyDamaged(float amount, Vector3 hitPoint, int attackerTeam, string attackerId, NetworkBool wasKill, string sourceName = "Spell")
        {
            MagicWorld.UI.FloatingDamageView.Spawn(amount, hitPoint, sourceName);

            if (_health != null)
            {
                DamageContext ctx = new DamageContext(attackerId, (TeamId)attackerTeam, amount, hitPoint, sourceName);
                _health.NotifyDamagedVisual(ctx);
            }

            // Flash visual de dano no modelo (0.1s branco/vermelho via MaterialPropertyBlock) + Micro Camera Shake se for o jogador local
            if (_magePlayer != null)
            {
                _magePlayer.TriggerDamageFlash(0.10f);
                if (_magePlayer == NetworkMagePlayer.LocalPlayer)
                {
                    _magePlayer.TriggerCameraMicroShake(Mathf.Clamp(amount / 45f, 0.08f, 0.30f), 0.16f);
                }
            }

            // Confirmação de acerto (Hitmarker) para o atacante local quando o Host confirmar o dano!
            if (!string.IsNullOrEmpty(attackerId) && NetworkMagePlayer.LocalPlayer != null)
            {
                CombatantIdentity localId = NetworkMagePlayer.LocalPlayer.GetComponent<CombatantIdentity>();
                if (localId != null && localId.PlayerId == attackerId)
                {
                    MagicWorld.UI.ScoreboardHUD.Instance?.TriggerHitmarker(wasKill, amount);
                }
            }
        }

        private void RespawnOnHost()
        {
            if (!HasStateAuthority) return;
            var occupied = FusionLobbyService.CollectActivePlayerPositions(_magePlayer);
            Vector3 spawnPos = FusionLobbyService.FindSafeRandomSpawnPosition(occupied, 26f);
            ForceRespawnAtOnHost(spawnPos);
        }

        public void ForceRespawnAtOnHost(Vector3 spawnPos)
        {
            if (!HasStateAuthority) return;

            _lastAttackerId = null;
            CurrentHP = MaxHP > 0f ? MaxHP : defaultMaxHealth;
            CurrentMP = MaxMP > 0f ? MaxMP : defaultMaxMana;
            IsDead = false;
            RespawnTimer = default;

            if (_magePlayer != null)
            {
                _magePlayer.TeleportAuthoritative(spawnPos);
            }

            Debug.Log($"[NetworkCombatant:{_identity?.PlayerId}] RESPAWN realizado em {spawnPos} | HP={CurrentHP:0}/{MaxHP:0}");
        }
    }
}
