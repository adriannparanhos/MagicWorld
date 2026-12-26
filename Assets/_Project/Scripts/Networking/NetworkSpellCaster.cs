using Fusion;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Execution;
using MagicWorld.WitchHatMagic;
using UnityEngine;

namespace MagicWorld.Networking
{
    /// <summary>
    /// Conjurador de Magias Determinísticas em Rede (Photon Fusion 2 Host Mode):
    /// - Cliente serializa o AtelierSpellBlueprint em JSON e envia via RPC ao Host.
    /// - Host valida vida, cooldown e MP ([Networked] CurrentMP), desconta mana e transmite RPC_ExecuteSpellGraph para todos.
    /// - Todos os clientes compilam (0ms) e executam o AtelierGraphExecutor com parâmetros idênticos;
    ///   dano, cura, voo, congelamento e destruição de blocos são aplicados exclusivamente no Host.
    /// </summary>
    [RequireComponent(typeof(NetworkCombatant))]
    [RequireComponent(typeof(AtelierGraphExecutor))]
    public sealed class NetworkSpellCaster : NetworkBehaviour
    {
        [Networked] private TickTimer AtelierCooldownTimer { get; set; }
        [Networked] private TickTimer PrimaryCooldownTimer { get; set; }
        [Networked] private TickTimer SecondaryCooldownTimer { get; set; }
        [Networked] private TickTimer DoomCooldownTimer { get; set; }

        public const float DoomForbiddenCooldownSeconds = 25.0f;

        private NetworkCombatant _combatant;
        private NetworkMagePlayer _magePlayer;
        private AtelierGraphExecutor _graphExecutor;
        private ModularSpellExecutor _modularExecutor;
        private ElementalPrimaryAttackController _primaryController;
        private LocalSpellAuthority _localAuthority;
        private CombatantIdentity _identity;

        private string _hostArmedBlueprintJson;
        private int _castSequence;
        private float _localCooldownUntil;
        private float _localDoomCooldownUntil;
        private float _lastPrimaryChannelRpcTime;
        private bool _lastPrimaryChannelRpcActive;

        public ElementalPrimaryAttackController PrimaryController => _primaryController;

        /// <summary>
        /// Cooldown escalado pela complexidade da magia (1 círculo = 0.60s, 2 círculos = 1.10s, 3 círculos = 1.75s).
        /// Magias rápidas de 1 círculo fluem em duelos, enquanto combos pesados de 3 círculos exigem comprometimento tático.
        /// </summary>
        public static float ComputeCastCooldown(MagicWorld.Magic.Core.SpellBlueprint bp)
        {
            int count = bp != null && bp.circles != null ? Mathf.Clamp(bp.circles.Count, 1, MagicWorld.Magic.Core.SpellBlueprint.MaxCircles) : 1;
            switch (count)
            {
                case 1:  return 0.60f;
                case 2:  return 1.10f;
                default: return 1.75f;
            }
        }

        private void Awake()
        {
            _combatant = GetComponent<NetworkCombatant>();
            _magePlayer = GetComponent<NetworkMagePlayer>();
            _graphExecutor = GetComponent<AtelierGraphExecutor>();
            _modularExecutor = GetComponent<ModularSpellExecutor>();
            if (_modularExecutor == null) _modularExecutor = gameObject.AddComponent<ModularSpellExecutor>();
            _primaryController = GetComponent<ElementalPrimaryAttackController>();
            if (_primaryController == null) _primaryController = gameObject.AddComponent<ElementalPrimaryAttackController>();
            _localAuthority = GetComponent<LocalSpellAuthority>();
            _identity = GetComponent<CombatantIdentity>();
        }

        /// <summary>
        /// Conjuração oficial do Novo Sistema Modular (Grimório G ou Dialeto de Voz V).
        /// </summary>
        public bool RequestCastModularSpell(MagicWorld.Magic.Core.SpellBlueprint blueprint, Vector3 origin, Vector3 aimDir, Vector3 aimPoint)
        {
            if (blueprint == null || blueprint.IsEmpty)
            {
                Debug.LogWarning("[NetworkSpellCaster] Pedido ignorado: blueprint nulo ou vazio.");
                return false;
            }

            if (_combatant != null && _combatant.IsDead)
            {
                Debug.LogWarning("[NetworkSpellCaster] Pedido bloqueado: jogador morto.");
                return false;
            }

            if (_magePlayer != null && _magePlayer.IsSilenced)
            {
                Debug.LogWarning("[NetworkSpellCaster] Pedido bloqueado: jogador silenciado por Vácuo/Maldição.");
                return false;
            }

            NetworkSpellBlueprint netBp = blueprint.ToNetworkStruct(++_castSequence);
            Vector3 dir = aimDir.sqrMagnitude > 0.001f ? aimDir.normalized : transform.forward;
            Debug.Log($"[NetworkSpellCaster] Recebido pedido de conjuracao: {blueprint.PrimaryCircle.element}/{blueprint.PrimaryCircle.shape}/{blueprint.PrimaryCircle.trajectory} ({blueprint.outerTrigger}) | Online={NetworkAuthorityContext.IsOnline} | HasStateAuth={HasStateAuthority}");

            bool isDoom = blueprint.IsDoomForbidden();
            bool isValidNetworked = Object != null && Object.IsValid && Runner != null && Runner.IsRunning;
            if (!isValidNetworked)
            {
                // Fallback offline / teste direto sem Runner (respeita cooldown escalado localmente)
                if (isDoom && Time.time < _localDoomCooldownUntil)
                {
                    float rem = Mathf.Ceil(_localDoomCooldownUntil - Time.time);
                    MagicWorld.Magic.UI.CombatEventBannerHUD.ShowStatusToast($"DOOM EM RECARGA ({rem:0}s)", new Color(0.95f, 0.22f, 0.28f), 1.6f);
                    return false;
                }
                if (Time.time < _localCooldownUntil)
                {
                    Debug.LogWarning("[NetworkSpellCaster] Bloqueado offline: magia em cooldown.");
                    return false;
                }
                _localCooldownUntil = Time.time + ComputeCastCooldown(blueprint);
                if (isDoom) _localDoomCooldownUntil = Time.time + DoomForbiddenCooldownSeconds;
                ExecuteModularLocally(netBp, origin, aimPoint, dir);
                return true;
            }

            PlayerRef attackerRef = (Object != null && Object.IsValid) ? Object.InputAuthority : PlayerRef.None;

            if (HasStateAuthority)
            {
                // Host ou GameMode.Single: valida diretamente sem depender de self-RPC de entrada
                ProcessModularCastOnHost(netBp, origin, aimPoint, dir, attackerRef);
            }
            else
            {
                RPC_RequestCastModularSpell(netBp, origin, aimPoint, dir, attackerRef);
            }
            return true;
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        private void RPC_RequestCastModularSpell(NetworkSpellBlueprint netBp, Vector3 castOrigin, Vector3 aimPoint, Vector3 aimDir, PlayerRef attackerRef)
        {
            ProcessModularCastOnHost(netBp, castOrigin, aimPoint, aimDir, attackerRef);
        }

        private void ProcessModularCastOnHost(NetworkSpellBlueprint netBp, Vector3 castOrigin, Vector3 aimPoint, Vector3 aimDir, PlayerRef attackerRef)
        {
            if (!HasStateAuthority) return;
            if (_combatant == null || _combatant.IsDead)
            {
                Debug.LogWarning("[NetworkSpellCaster] Bloqueado no Host: combatente nulo ou morto.");
                return;
            }

            if (Runner != null && !AtelierCooldownTimer.ExpiredOrNotRunning(Runner))
            {
                Debug.LogWarning("[NetworkSpellCaster] Bloqueado no Host: magia em cooldown.");
                return;
            }

            MagicWorld.Magic.Core.SpellBlueprint bp = netBp.ToBlueprint();
            if (bp == null || bp.IsEmpty)
            {
                Debug.LogWarning("[NetworkSpellCaster] Bloqueado no Host: NetworkSpellBlueprint invalido.");
                return;
            }

            ResolvedElementProfile profile = ElementalFusionResolver.Resolve(bp);
            bool isDoomCast = profile.Cataclysm == TripleCataclysm.Doom;
            if (isDoomCast && Runner != null && !DoomCooldownTimer.ExpiredOrNotRunning(Runner))
            {
                float rem = DoomCooldownTimer.RemainingTime(Runner) ?? 0f;
                if (HasInputAuthority)
                    MagicWorld.Magic.UI.CombatEventBannerHUD.ShowStatusToast($"DOOM EM RECARGA ({Mathf.Ceil(rem):0}s)", new Color(0.95f, 0.22f, 0.28f), 1.6f);
                Debug.LogWarning($"[NetworkSpellCaster] Bloqueado no Host: DOOM em recarga ({rem:0.0}s).");
                return;
            }

            if (!_combatant.TryConsumeManaOnHost(profile.ManaCost))
            {
                if (isDoomCast && HasInputAuthority)
                    MagicWorld.Magic.UI.CombatEventBannerHUD.ShowStatusToast("DOOM EXIGE 100% DE MANA!", new Color(1f, 0.25f, 0.30f), 1.6f);
                Debug.LogWarning($"[NetworkSpellCaster] Bloqueado no Host: MP insuficiente ({_combatant.CurrentMP:0.0} / {profile.ManaCost:0.0}).");
                return;
            }

            // Garante que a origem no Host nunca esteja dessincronizada/enterrada no terreno
            Vector3 safeDir = aimDir.sqrMagnitude > 0.001f ? aimDir.normalized : transform.forward;
            Vector3 authOrigin = transform.position + Vector3.up * 1.45f + safeDir * 0.65f;
            Vector3 safeOrigin = Vector3.Distance(castOrigin, authOrigin) <= 3.5f ? castOrigin : authOrigin;

            PlayerRef resolvedAttacker = attackerRef != PlayerRef.None ? attackerRef : Object.InputAuthority;
            if (_identity != null && string.IsNullOrEmpty(_identity.PlayerId))
                _identity.Initialize($"Player_{resolvedAttacker.PlayerId}", _combatant.Team);

            // Semente determinística gerada no Host para trajetórias idênticas em todos os clientes
            netBp.CastSeed = ++_castSequence + (Runner != null ? Runner.Tick.Raw : 0);

            if (Runner != null)
            {
                AtelierCooldownTimer = TickTimer.CreateFromSeconds(Runner, ComputeCastCooldown(bp));
                if (isDoomCast)
                    DoomCooldownTimer = TickTimer.CreateFromSeconds(Runner, DoomForbiddenCooldownSeconds);
                if (Runner.GameMode == GameMode.Single)
                {
                    ExecuteModularLocally(netBp, safeOrigin, aimPoint, safeDir);
                    return;
                }
            }

            if (bp.outerTrigger == OuterRingTrigger.Porta)
            {
                Vector3 trapPos = ResolveTrapGroundPoint(safeOrigin, safeDir, aimPoint);
                RPC_SpawnSpellTrap(netBp, trapPos, safeDir, resolvedAttacker, netBp.CastSeed);
                return;
            }

            if (bp.PrimaryCircle != null && bp.PrimaryCircle.shape == InvocationShape.Penta && bp.outerTrigger == OuterRingTrigger.Clavis)
            {
                RPC_ExecutePentaArea(netBp, aimPoint, safeDir, resolvedAttacker, netBp.CastSeed);
                return;
            }

            RPC_ExecuteModularSpell(netBp, safeOrigin, aimPoint, safeDir);
        }

        private Vector3 ResolveTrapGroundPoint(Vector3 origin, Vector3 dir, Vector3 aimPoint)
        {
            if (Physics.Raycast(origin, dir, out RaycastHit hit, 36f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<CombatantIdentity>() == null)
                    return hit.point;
            }
            if (aimPoint.sqrMagnitude > 0.001f)
                return SpellTrap.SnapToGround(aimPoint);
            return SpellTrap.SnapToGround(transform.position + dir * 6f);
        }

        [Rpc(RpcSources.All, RpcTargets.All)]
        public void RPC_SpawnSpellTrap(NetworkSpellBlueprint netBp, Vector3 trapPos, Vector3 forward, PlayerRef caster, int trapId)
        {
            if (_modularExecutor == null) _modularExecutor = GetComponent<ModularSpellExecutor>() ?? gameObject.AddComponent<ModularSpellExecutor>();
            MagicWorld.Magic.Core.SpellBlueprint bp = netBp.ToBlueprint();
            if (bp == null || bp.IsEmpty) return;

            _magePlayer?.TriggerCastAnimation();
            _modularExecutor.SpawnSyncedSpellTrap(bp, _identity, this, caster, trapPos, forward, trapId, netBp.CastSeed);
        }

        [Rpc(RpcSources.All, RpcTargets.All)]
        public void RPC_TriggerSpellTrap(int trapId, Vector3 triggerOrigin, Vector3 aimDir)
        {
            SpellTrap trap = SpellTrap.FindById(trapId);
            if (trap != null)
            {
                trap.ExecuteDetonationLocal(triggerOrigin, aimDir);
            }
        }

        [Rpc(RpcSources.All, RpcTargets.All)]
        public void RPC_SpawnSpellClash(Vector3 point, float intensity)
        {
            SpellClashSystem.SpawnSpellClashLocal(point, intensity);
        }

        [Rpc(RpcSources.All, RpcTargets.All)]
        public void RPC_ReflectProjectile(int projectileId, Vector3 newDirection, PlayerRef newCaster)
        {
            IClashableProjectile proj = SpellClashSystem.FindProjectile(projectileId);
            if (proj == null) return;

            CombatantIdentity newOwner = _identity;
            if (newCaster != PlayerRef.None)
            {
                for (int i = 0; i < NetworkMagePlayer.AllPlayers.Count; i++)
                {
                    NetworkMagePlayer p = NetworkMagePlayer.AllPlayers[i];
                    if (p != null && p.Object != null && p.Object.IsValid &&
                        (p.Object.StateAuthority == newCaster || p.Object.InputAuthority == newCaster))
                    {
                        newOwner = p.GetComponent<CombatantIdentity>();
                        break;
                    }
                }
            }

            proj.ApplyParryReflect(newDirection, newOwner, newCaster, speedMult: 1.30f, powerBonus: 1);
            SpellClashSystem.SpawnSpellClashLocal(proj.CurrentPosition, 1.15f);
        }

        [Rpc(RpcSources.All, RpcTargets.All)]
        public void RPC_ExecutePentaArea(NetworkSpellBlueprint netBp, Vector3 targetPos, Vector3 forward, PlayerRef caster, int randomSeed)
        {
            netBp.CastSeed = randomSeed;
            ExecuteModularLocally(netBp, targetPos, targetPos, forward);
        }

        [Rpc(RpcSources.All, RpcTargets.All)]
        private void RPC_ExecuteModularSpell(NetworkSpellBlueprint netBp, Vector3 castOrigin, Vector3 aimPoint, Vector3 aimDir)
        {
            ExecuteModularLocally(netBp, castOrigin, aimPoint, aimDir);
        }

        private void ExecuteModularLocally(NetworkSpellBlueprint netBp, Vector3 castOrigin, Vector3 aimPoint, Vector3 aimDir)
        {
            if (_modularExecutor == null)
            {
                _modularExecutor = GetComponent<ModularSpellExecutor>();
                if (_modularExecutor == null) _modularExecutor = gameObject.AddComponent<ModularSpellExecutor>();
            }
            MagicWorld.Magic.Core.SpellBlueprint bp = netBp.ToBlueprint();
            if (bp == null || bp.IsEmpty) return;

            _magePlayer?.TriggerCastAnimation();
            _modularExecutor.ExecuteSpell(bp, _identity, castOrigin, aimDir, aimPoint, netBp.CastSeed);
        }

        /// <summary>
        /// Disparo autoritativo de payload OnHitTrigger em GameMode.Shared:
        /// Apenas o conjurador autoritativo (HasStateAuthority) resolve o ponto exato de impacto e transmite via RPC
        /// para que todos os clientes instanciem a magia secundária (ex: Buraco Negro) na mesma coordenada mundial!
        /// </summary>
        public void DispatchTriggeredPayloadAuthoritative(MagicWorld.Magic.Core.SpellBlueprint payload, Vector3 hitPos, Vector3 hitDir, int seed, float powerScale = 0.85f)
        {
            if (payload == null || payload.IsEmpty) return;

            bool isValidNetworked = Object != null && Object.IsValid && Runner != null && Runner.IsRunning;
            if (isValidNetworked && Runner.GameMode != GameMode.Single)
            {
                // Em multiplayer Shared, clientes remotos NÃO disparam localmente (aguardam o RPC autoritativo do dono!)
                if (!HasStateAuthority) return;
                NetworkSpellBlueprint netPayload = payload.ToNetworkStruct(seed);
                RPC_ExecuteTriggeredPayload(netPayload, hitPos, hitDir, powerScale);
                return;
            }

            if (_modularExecutor == null)
            {
                _modularExecutor = GetComponent<ModularSpellExecutor>();
                if (_modularExecutor == null) _modularExecutor = gameObject.AddComponent<ModularSpellExecutor>();
            }
            _modularExecutor.ExecuteResolvedSpell(payload, _identity, hitPos, hitDir, hitPos, seed, powerScale);
        }

        [Rpc(RpcSources.All, RpcTargets.All)]
        public void RPC_ExecuteTriggeredPayload(NetworkSpellBlueprint netPayload, Vector3 hitPos, Vector3 hitDir, float powerScale)
        {
            if (_modularExecutor == null)
            {
                _modularExecutor = GetComponent<ModularSpellExecutor>();
                if (_modularExecutor == null) _modularExecutor = gameObject.AddComponent<ModularSpellExecutor>();
            }
            MagicWorld.Magic.Core.SpellBlueprint payload = netPayload.ToBlueprint();
            if (payload == null || payload.IsEmpty) return;

            _modularExecutor.ExecuteResolvedSpell(payload, _identity, hitPos, hitDir, hitPos, netPayload.CastSeed, powerScale);
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        public void RPC_RequestDetonatePortaTraps()
        {
            if (!HasStateAuthority) return;
            RPC_DetonateOwnerTraps();
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_DetonateOwnerTraps()
        {
            SpellTrap.DetonateAllForOwner(_identity);
            ArmedSpellTrap.DetonateAllForOwner(_identity);
        }

        /// <summary>
        /// Chamado pelo cliente local (via Grimório G, Voz V ou Texto T) para conjurar um círculo do Atelier.
        /// </summary>
        public bool RequestCastAtelierSpell(AtelierSpellBlueprint blueprint, Vector3 origin, Vector3 direction, Vector3 aimPoint, out CompiledSpellGraph previewGraph, out bool wasArmed, out string errorMessage)
        {
            previewGraph = AtelierGraphCompiler.Compile(blueprint);
            wasArmed = false;
            errorMessage = null;

            if (blueprint == null || blueprint.IsEmpty || previewGraph.IsEmpty)
            {
                errorMessage = "Círculo do Atelier vazio.";
                return false;
            }

            if (_combatant != null && _combatant.IsDead)
            {
                errorMessage = "Você está derrotado (aguarde respawn).";
                return false;
            }

            string json = JsonUtility.ToJson(blueprint);
            Vector3 dir = direction.sqrMagnitude > 0.001f ? direction.normalized : transform.forward;

            if (previewGraph.startsArmed)
            {
                wasArmed = true;
                RPC_RequestArmSpell(json);
                return true;
            }

            RPC_RequestCastSpell(json, origin, aimPoint, dir);
            return true;
        }

        public bool RequestCloseArmedRing(Vector3 origin, Vector3 direction, Vector3 aimPoint, out string errorMessage)
        {
            errorMessage = null;
            if (_combatant != null && _combatant.IsDead)
            {
                errorMessage = "Você está derrotado.";
                return false;
            }

            Vector3 dir = direction.sqrMagnitude > 0.001f ? direction.normalized : transform.forward;
            RPC_RequestCloseArmedRing(origin, aimPoint, dir);
            return true;
        }

        public void TriggerQuickSpellFromFUN(int slotIndex, Vector3 origin, Vector3 dir)
        {
            if (!HasStateAuthority || _combatant == null || _combatant.IsDead) return;
            if (_localAuthority == null) return;

            if (slotIndex == 0 && !PrimaryCooldownTimer.ExpiredOrNotRunning(Runner)) return;
            if (slotIndex == 1 && !SecondaryCooldownTimer.ExpiredOrNotRunning(Runner)) return;

            SpellData spell = _localAuthority.GetSpellData(slotIndex);
            if (spell == null) return;
            if (!_combatant.TryConsumeManaOnHost(spell.ManaCost)) return;

            if (slotIndex == 0) PrimaryCooldownTimer = TickTimer.CreateFromSeconds(Runner, spell.Cooldown);
            else SecondaryCooldownTimer = TickTimer.CreateFromSeconds(Runner, spell.Cooldown);

            RPC_ExecuteQuickSpell(slotIndex, origin, dir.normalized);
        }

        public void TriggerCloseArmedFromFUN(Vector3 origin, Vector3 dir, Vector3 aimPoint)
        {
            if (!HasStateAuthority || _combatant == null || _combatant.IsDead) return;
            if (SpellTrap.DetonateAllForOwner(_identity) > 0 || ArmedSpellTrap.DetonateAllForOwner(_identity) > 0)
            {
                RPC_DetonateOwnerTraps();
                return;
            }
            if (string.IsNullOrEmpty(_hostArmedBlueprintJson)) return;
            ExecuteArmedOnHost(origin, aimPoint, dir);
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        private void RPC_RequestArmSpell(string blueprintJson)
        {
            if (!HasStateAuthority || _combatant == null || _combatant.IsDead) return;
            _hostArmedBlueprintJson = blueprintJson;
            RPC_ShowArmedHologram(blueprintJson);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_ShowArmedHologram(string blueprintJson)
        {
            if (_graphExecutor == null || string.IsNullOrEmpty(blueprintJson)) return;
            AtelierSpellBlueprint bp = JsonUtility.FromJson<AtelierSpellBlueprint>(blueprintJson);
            if (bp == null || bp.IsEmpty) return;

            CompiledSpellGraph graph = AtelierGraphCompiler.Compile(bp);
            Transform anchor = _magePlayer != null && _magePlayer.SpellSpawnPoint != null
                ? _magePlayer.SpellSpawnPoint
                : transform;
            _graphExecutor.ArmSpell(bp, graph, anchor);
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        private void RPC_RequestCastSpell(string blueprintJson, Vector3 castOrigin, Vector3 aimPoint, Vector3 aimDir)
        {
            if (!HasStateAuthority || _combatant == null || _combatant.IsDead) return;
            if (!AtelierCooldownTimer.ExpiredOrNotRunning(Runner)) return;

            AtelierSpellBlueprint bp = JsonUtility.FromJson<AtelierSpellBlueprint>(blueprintJson);
            if (bp == null || bp.IsEmpty) return;

            CompiledSpellGraph graph = AtelierGraphCompiler.Compile(bp);
            if (graph.IsEmpty) return;
            if (!_combatant.TryConsumeManaOnHost(graph.totalManaCost)) return;

            AtelierCooldownTimer = TickTimer.CreateFromSeconds(Runner, graph.totalCooldown);
            RPC_ExecuteSpellGraph(blueprintJson, castOrigin, aimPoint, aimDir);
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        private void RPC_RequestCloseArmedRing(Vector3 castOrigin, Vector3 aimPoint, Vector3 aimDir)
        {
            if (!HasStateAuthority || _combatant == null || _combatant.IsDead) return;
            if (string.IsNullOrEmpty(_hostArmedBlueprintJson)) return;
            ExecuteArmedOnHost(castOrigin, aimPoint, aimDir);
        }

        private void ExecuteArmedOnHost(Vector3 castOrigin, Vector3 aimPoint, Vector3 aimDir)
        {
            if (!AtelierCooldownTimer.ExpiredOrNotRunning(Runner)) return;
            AtelierSpellBlueprint bp = JsonUtility.FromJson<AtelierSpellBlueprint>(_hostArmedBlueprintJson);
            if (bp == null || bp.IsEmpty) return;

            for (int i = 0; i < bp.glyphs.Count; i++) bp.glyphs[i].isRingClosed = true;
            CompiledSpellGraph graph = AtelierGraphCompiler.Compile(bp);
            if (graph.IsEmpty) return;
            if (!_combatant.TryConsumeManaOnHost(graph.totalManaCost)) return;

            _hostArmedBlueprintJson = null;
            AtelierCooldownTimer = TickTimer.CreateFromSeconds(Runner, graph.totalCooldown);
            string closedJson = JsonUtility.ToJson(bp);
            RPC_ClearAndExecuteSpellGraph(closedJson, castOrigin, aimPoint, aimDir);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_ClearAndExecuteSpellGraph(string blueprintJson, Vector3 castOrigin, Vector3 aimPoint, Vector3 aimDir)
        {
            if (_graphExecutor != null) _graphExecutor.ClearArmedSpell();
            ExecuteGraphLocally(blueprintJson, castOrigin, aimPoint, aimDir);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_ExecuteSpellGraph(string blueprintJson, Vector3 castOrigin, Vector3 aimPoint, Vector3 aimDir)
        {
            ExecuteGraphLocally(blueprintJson, castOrigin, aimPoint, aimDir);
        }

        private void ExecuteGraphLocally(string blueprintJson, Vector3 castOrigin, Vector3 aimPoint, Vector3 aimDir)
        {
            if (_graphExecutor == null || string.IsNullOrEmpty(blueprintJson)) return;
            AtelierSpellBlueprint bp = JsonUtility.FromJson<AtelierSpellBlueprint>(blueprintJson);
            if (bp == null || bp.IsEmpty) return;

            CompiledSpellGraph graph = AtelierGraphCompiler.Compile(bp);
            if (graph.IsEmpty) return;
            _magePlayer?.TriggerCastAnimation();
            _graphExecutor.ExecuteGraph(graph, _identity, castOrigin, aimDir, aimPoint);
        }

        public MagicElement CyclePrimaryElement()
        {
            if (_primaryController == null)
                _primaryController = GetComponent<ElementalPrimaryAttackController>() ?? gameObject.AddComponent<ElementalPrimaryAttackController>();
            MagicElement next = _primaryController.CycleElement(1);
            if (Object != null && Object.IsValid && Runner != null && Runner.IsRunning && HasStateAuthority && Runner.GameMode != GameMode.Single)
                RPC_SyncPrimaryElementIndex(_primaryController.SelectedIndex);
            return next;
        }

        public void HandlePrimaryFireFromFUN(bool isHeld, bool wasPressed, bool wasReleased, Vector3 origin, Vector3 dir, Vector3 aimPt, float dt)
        {
            if (!HasStateAuthority || _combatant == null || _combatant.IsDead) return;
            if (_primaryController == null)
                _primaryController = GetComponent<ElementalPrimaryAttackController>() ?? gameObject.AddComponent<ElementalPrimaryAttackController>();
            _primaryController.HandlePrimaryInput(isHeld, wasPressed, wasReleased, origin, dir, aimPt, dt);
        }

        public void NotifyPrimaryChannelState(bool active, MagicElement elem, Vector3 endPos)
        {
            if (Object == null || !Object.IsValid || Runner == null || !Runner.IsRunning || !HasStateAuthority || Runner.GameMode == GameMode.Single)
                return;
            if (active && _lastPrimaryChannelRpcActive && Time.time - _lastPrimaryChannelRpcTime < 0.12f)
                return;
            _lastPrimaryChannelRpcActive = active;
            _lastPrimaryChannelRpcTime = Time.time;
            RPC_PrimaryChannelState(active, (byte)elem, endPos);
        }

        public void BroadcastPrimaryTerraSpike(Vector3 pos, Vector3 euler, float width, float height)
        {
            if (Object != null && Object.IsValid && Runner != null && Runner.IsRunning && HasStateAuthority && Runner.GameMode != GameMode.Single)
                RPC_PrimaryTerraSpike(pos, euler, width, height);
            else
                _primaryController?.SpawnTerraGiantSpikeLocal(pos, euler, width, height);
        }

        public void BroadcastPrimaryUmbraOrb(Vector3 origin, Vector3 dir)
        {
            if (Object != null && Object.IsValid && Runner != null && Runner.IsRunning && HasStateAuthority && Runner.GameMode != GameMode.Single)
                RPC_PrimaryUmbraOrb(origin, dir);
            else
                _primaryController?.SpawnUmbraBlackoutOrbLocal(origin, dir);
        }

        public void BroadcastPrimaryGravisBoulderThrow(Vector3 startPos, Vector3 dir)
        {
            if (Object != null && Object.IsValid && Runner != null && Runner.IsRunning && HasStateAuthority && Runner.GameMode != GameMode.Single)
                RPC_PrimaryGravisBoulderThrow(startPos, dir);
            else
                _primaryController?.SpawnThrownGravisBoulderLocal(startPos, dir);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_SyncPrimaryElementIndex(int index)
        {
            if (_primaryController == null)
                _primaryController = GetComponent<ElementalPrimaryAttackController>() ?? gameObject.AddComponent<ElementalPrimaryAttackController>();
            _primaryController.SetSelectedIndexLocal(index);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_PrimaryChannelState(NetworkBool active, byte elemByte, Vector3 endPos)
        {
            if (HasStateAuthority) return;
            if (_primaryController == null)
                _primaryController = GetComponent<ElementalPrimaryAttackController>() ?? gameObject.AddComponent<ElementalPrimaryAttackController>();
            _primaryController.ApplyRemoteChannelVisual((bool)active, (MagicElement)elemByte, endPos);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_PrimaryTerraSpike(Vector3 pos, Vector3 euler, float width, float height)
        {
            if (_primaryController == null)
                _primaryController = GetComponent<ElementalPrimaryAttackController>() ?? gameObject.AddComponent<ElementalPrimaryAttackController>();
            _magePlayer?.TriggerCastAnimation();
            _primaryController.SpawnTerraGiantSpikeLocal(pos, euler, width, height);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_PrimaryUmbraOrb(Vector3 origin, Vector3 dir)
        {
            if (_primaryController == null)
                _primaryController = GetComponent<ElementalPrimaryAttackController>() ?? gameObject.AddComponent<ElementalPrimaryAttackController>();
            _magePlayer?.TriggerCastAnimation();
            _primaryController.SpawnUmbraBlackoutOrbLocal(origin, dir);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_PrimaryGravisBoulderThrow(Vector3 startPos, Vector3 dir)
        {
            if (_primaryController == null)
                _primaryController = GetComponent<ElementalPrimaryAttackController>() ?? gameObject.AddComponent<ElementalPrimaryAttackController>();
            _magePlayer?.TriggerCastAnimation();
            _primaryController.SpawnThrownGravisBoulderLocal(startPos, dir);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_ExecuteQuickSpell(int slotIndex, Vector3 origin, Vector3 dir)
        {
            _magePlayer?.TriggerCastAnimation();
            MagicWorld.Magic.Audio.SpellAudioLibrary.PlayCast(
                ElementalFusionResolver.GetBaseProfile(slotIndex == 0 ? MagicElement.Ignis : MagicElement.Lux),
                origin);
            if (_localAuthority != null)
            {
                _localAuthority.SpawnQuickProjectileVisualOnly(slotIndex, origin, dir);
            }
        }
    }
}
