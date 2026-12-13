using System;
using MagicWorld.ArcaneCircuit;
using MagicWorld.Core;
using MagicWorld.MagicCircle;
using MagicWorld.Networking;
using MagicWorld.WitchHatMagic;
using UnityEngine;

namespace MagicWorld.Combat
{
    public sealed class LocalSpellAuthority : MonoBehaviour, ISpellCastAuthority, ISpellCooldownProvider
    {
        [Header("Authoritative Dependencies")]
        [SerializeField] private CombatantIdentity ownerIdentity;
        [SerializeField] private ManaComponent manaComponent;
        [SerializeField] private SpellProjectile projectilePrefab;
        [SerializeField] private ArcaneCircuitExecutor circuitExecutor;
        [SerializeField] private MagicCircleExecutor circleExecutor;
        [SerializeField] private AtelierGraphExecutor graphExecutor;

        [Header("Equipped Quick Spells")]
        [SerializeField] private SpellData primarySpell;
        [SerializeField] private SpellData secondarySpell;

        private readonly float[] _cooldownRemaining = new float[2];
        private float _arcaneCooldownRemaining;

        public bool HasArmedAtelierSpell => graphExecutor != null && graphExecutor.HasArmedSpell;

        public event Action<int, Vector3, Vector3> OnSpellCastApproved;
        public event Action<int, float, float> OnSpellCooldownChanged;

        private void Awake()
        {
            if (ownerIdentity == null) ownerIdentity = GetComponent<CombatantIdentity>();
            if (manaComponent == null) manaComponent = GetComponent<ManaComponent>();
            if (circuitExecutor == null) circuitExecutor = GetComponent<ArcaneCircuitExecutor>();
            if (circleExecutor == null) circleExecutor = GetComponent<MagicCircleExecutor>();
            if (graphExecutor == null) graphExecutor = GetComponent<AtelierGraphExecutor>();
        }

        private void Start()
        {
            NotifyCooldown(0);
            NotifyCooldown(1);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            for (int i = 0; i < _cooldownRemaining.Length; i++)
            {
                if (_cooldownRemaining[i] > 0f)
                {
                    _cooldownRemaining[i] = Mathf.Max(0f, _cooldownRemaining[i] - dt);
                    NotifyCooldown(i);
                }
            }

            if (_arcaneCooldownRemaining > 0f)
            {
                _arcaneCooldownRemaining = Mathf.Max(0f, _arcaneCooldownRemaining - dt);
            }
        }

        public bool RequestCast(SpellCastRequest request)
        {
            int slotIndex = request.SpellIndex;
            if (!IsValidSlot(slotIndex)) return false;

            SpellData spell = GetSpellData(slotIndex);
            if (spell == null || projectilePrefab == null) return false;
            if (_cooldownRemaining[slotIndex] > 0f) return false;
            if (manaComponent != null && !manaComponent.TryConsume(spell.ManaCost)) return false;

            Vector3 direction = request.Direction.sqrMagnitude > 0.0001f
                ? request.Direction.normalized
                : transform.forward;

            SpellProjectile projectile = Instantiate(
                projectilePrefab,
                request.Origin,
                Quaternion.LookRotation(direction));

            projectile.Initialize(spell, direction, ownerIdentity);

            _cooldownRemaining[slotIndex] = spell.Cooldown;
            NotifyCooldown(slotIndex);
            OnSpellCastApproved?.Invoke(slotIndex, request.Origin, direction);
            return true;
        }

        public void SpawnQuickProjectileVisualOnly(int slotIndex, Vector3 origin, Vector3 direction)
        {
            if (!IsValidSlot(slotIndex)) return;
            SpellData spell = GetSpellData(slotIndex);
            if (spell == null || projectilePrefab == null) return;

            Vector3 dir = direction.sqrMagnitude > 0.0001f ? direction.normalized : transform.forward;
            SpellProjectile projectile = MagicWorld.Magic.Visuals.SpellObjectPool.SpawnPooledProjectile(projectilePrefab, origin, Quaternion.LookRotation(dir));
            if (projectile != null) projectile.Initialize(spell, dir, ownerIdentity);
            OnSpellCastApproved?.Invoke(slotIndex, origin, dir);
        }

        public bool ExecuteMagicCircle(
            MagicCircleBlueprint blueprint,
            Vector3 origin,
            Vector3 direction,
            Vector3 aimPoint,
            out CompiledCircleSpell compiled,
            out string errorMessage)
        {
            compiled = MagicCirclePhysicsCompiler.Compile(blueprint);
            errorMessage = null;

            if (circleExecutor == null)
            {
                errorMessage = "MagicCircleExecutor nao configurado.";
                return false;
            }

            if (blueprint == null || blueprint.IsEmpty)
            {
                errorMessage = "Circulo magico vazio.";
                return false;
            }

            if (_arcaneCooldownRemaining > 0f)
            {
                errorMessage = $"Em cooldown ({_arcaneCooldownRemaining:0.0}s).";
                return false;
            }

            if (manaComponent != null && !manaComponent.TryConsume(compiled.manaCost))
            {
                errorMessage = $"Mana insuficiente ({Mathf.CeilToInt(compiled.manaCost)} MP).";
                return false;
            }

            Vector3 dir = direction.sqrMagnitude > 0.0001f ? direction.normalized : transform.forward;
            circleExecutor.Execute(compiled, ownerIdentity, origin, dir, aimPoint);

            _arcaneCooldownRemaining = compiled.cooldown;
            OnSpellCastApproved?.Invoke(-1, origin, dir);
            return true;
        }

        public bool ExecuteAtelierGraph(
            AtelierSpellBlueprint blueprint,
            Transform staffSpawnPoint,
            Vector3 origin,
            Vector3 direction,
            Vector3 aimPoint,
            out CompiledSpellGraph graph,
            out bool wasArmed,
            out string errorMessage)
        {
            graph = AtelierGraphCompiler.Compile(blueprint);
            wasArmed = false;
            errorMessage = null;

            if (graphExecutor == null)
            {
                errorMessage = "AtelierGraphExecutor nao configurado.";
                return false;
            }

            if (blueprint == null || blueprint.IsEmpty || graph.IsEmpty)
            {
                errorMessage = "Circulo do Atelier vazio.";
                return false;
            }

            // Se estiver em modo Online (Photon Fusion 2), delega ao NetworkSpellCaster (Host-Authoritative)
            NetworkSpellCaster netCaster = GetComponent<NetworkSpellCaster>();
            if (netCaster != null && netCaster.Object != null && netCaster.Object.IsValid)
            {
                return netCaster.RequestCastAtelierSpell(blueprint, origin, direction, aimPoint, out graph, out wasArmed, out errorMessage);
            }

            // Anel Aberto: ARMA o circuito na ponta do cajado sem consumir mana/cooldown ainda
            if (graph.startsArmed)
            {
                Transform anchor = staffSpawnPoint != null ? staffSpawnPoint : transform;
                graphExecutor.ArmSpell(blueprint, graph, anchor);
                wasArmed = true;
                return true;
            }

            if (_arcaneCooldownRemaining > 0f)
            {
                errorMessage = $"Em cooldown ({_arcaneCooldownRemaining:0.0}s).";
                return false;
            }

            if (manaComponent != null && !manaComponent.TryConsume(graph.totalManaCost))
            {
                errorMessage = $"Mana insuficiente ({Mathf.CeilToInt(graph.totalManaCost)} MP).";
                return false;
            }

            Vector3 dir = direction.sqrMagnitude > 0.0001f ? direction.normalized : transform.forward;
            graphExecutor.ExecuteGraph(graph, ownerIdentity, origin, dir, aimPoint);

            _arcaneCooldownRemaining = graph.totalCooldown;
            OnSpellCastApproved?.Invoke(-1, origin, dir);
            return true;
        }

        public bool ReleaseArmedAtelierGraph(
            Vector3 origin,
            Vector3 direction,
            Vector3 aimPoint,
            out CompiledSpellGraph graph,
            out string errorMessage)
        {
            graph = null;
            errorMessage = null;

            if (graphExecutor == null || !graphExecutor.HasArmedSpell)
            {
                errorMessage = "Nenhum circulo aberto armado no cajado.";
                return false;
            }

            NetworkSpellCaster netCaster = GetComponent<NetworkSpellCaster>();
            if (netCaster != null && netCaster.Object != null && netCaster.Object.IsValid)
            {
                graph = graphExecutor.ArmedGraph;
                return netCaster.RequestCloseArmedRing(origin, direction, aimPoint, out errorMessage);
            }

            CompiledSpellGraph preview = graphExecutor.ArmedGraph;
            if (_arcaneCooldownRemaining > 0f)
            {
                errorMessage = $"Em cooldown ({_arcaneCooldownRemaining:0.0}s).";
                return false;
            }

            if (manaComponent != null && !manaComponent.TryConsume(preview.totalManaCost))
            {
                errorMessage = $"Mana insuficiente ({Mathf.CeilToInt(preview.totalManaCost)} MP).";
                return false;
            }

            graph = graphExecutor.ConsumeArmedSpell();

            Vector3 dir = direction.sqrMagnitude > 0.0001f ? direction.normalized : transform.forward;
            graphExecutor.ExecuteGraph(graph, ownerIdentity, origin, dir, aimPoint);

            _arcaneCooldownRemaining = graph.totalCooldown;
            OnSpellCastApproved?.Invoke(-1, origin, dir);
            return true;
        }

        public bool ExecuteCircuitSpell(
            ArcaneCircuitBlueprint blueprint,
            Vector3 origin,
            Vector3 direction,
            Vector3 aimPoint,
            out string errorMessage)
        {
            errorMessage = null;
            if (circuitExecutor == null)
            {
                errorMessage = "ArcaneCircuitExecutor nao configurado.";
                return false;
            }

            ArcaneCircuitBlueprint validated = CircuitGrammarParser.Evaluate(blueprint);
            if (validated.IsEmpty)
            {
                errorMessage = "Circulo nao encontrado no Grimorio [G].";
                return false;
            }

            if (_arcaneCooldownRemaining > 0f)
            {
                errorMessage = $"Em cooldown ({_arcaneCooldownRemaining:0.0}s).";
                return false;
            }

            if (manaComponent != null && !manaComponent.TryConsume(validated.manaCost))
            {
                errorMessage = $"Mana insuficiente ({Mathf.CeilToInt(validated.manaCost)} MP).";
                return false;
            }

            Vector3 dir = direction.sqrMagnitude > 0.0001f ? direction.normalized : transform.forward;
            circuitExecutor.Execute(validated, ownerIdentity, origin, dir, aimPoint);

            _arcaneCooldownRemaining = validated.cooldown;
            OnSpellCastApproved?.Invoke(-1, origin, dir);
            return true;
        }

        public SpellData GetSpellData(int slotIndex)
        {
            return slotIndex == 0 ? primarySpell : slotIndex == 1 ? secondarySpell : null;
        }

        public string GetSpellName(int slotIndex)
        {
            SpellData spell = GetSpellData(slotIndex);
            return spell != null ? spell.SpellName : "Empty";
        }

        public float GetCooldownRemaining(int slotIndex)
        {
            return IsValidSlot(slotIndex) ? _cooldownRemaining[slotIndex] : 0f;
        }

        public float GetCooldownDuration(int slotIndex)
        {
            SpellData spell = GetSpellData(slotIndex);
            return spell != null ? spell.Cooldown : 0f;
        }

        private bool IsValidSlot(int slotIndex) => slotIndex >= 0 && slotIndex < _cooldownRemaining.Length;

        private void NotifyCooldown(int slotIndex)
        {
            OnSpellCooldownChanged?.Invoke(slotIndex, _cooldownRemaining[slotIndex], GetCooldownDuration(slotIndex));
        }
    }
}
