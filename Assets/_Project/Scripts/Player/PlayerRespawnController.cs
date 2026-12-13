using System.Collections;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Match;
using UnityEngine;

namespace MagicWorld.Player
{
    [RequireComponent(typeof(HealthComponent))]
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerRespawnController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private HealthComponent healthComponent;
        [SerializeField] private ManaComponent manaComponent;
        [SerializeField] private CombatantIdentity identity;
        [SerializeField] private CharacterController characterController;
        [SerializeField] private FirstPersonController movementController;
        [SerializeField] private SpellCaster spellCaster;
        [SerializeField] private MatchManager matchManager;

        [Header("Fallback Settings")]
        [SerializeField] private float fallbackRespawnDelay = 3f;

        private Coroutine _respawnCoroutine;

        private void Awake()
        {
            if (healthComponent == null) healthComponent = GetComponent<HealthComponent>();
            if (manaComponent == null) manaComponent = GetComponent<ManaComponent>();
            if (identity == null) identity = GetComponent<CombatantIdentity>();
            if (characterController == null) characterController = GetComponent<CharacterController>();
            if (movementController == null) movementController = GetComponent<FirstPersonController>();
            if (spellCaster == null) spellCaster = GetComponent<SpellCaster>();
            if (matchManager == null) matchManager = FindAnyObjectByType<MatchManager>();
        }

        private void OnEnable()
        {
            if (healthComponent != null)
            {
                healthComponent.OnDeath += HandleDeath;
            }
        }

        private void OnDisable()
        {
            if (healthComponent != null)
            {
                healthComponent.OnDeath -= HandleDeath;
            }
        }

        private void HandleDeath()
        {
            if (_respawnCoroutine != null)
            {
                StopCoroutine(_respawnCoroutine);
            }

            _respawnCoroutine = StartCoroutine(RespawnRoutine());
        }

        private IEnumerator RespawnRoutine()
        {
            SetGameplayControlEnabled(false);

            float delay = matchManager != null && matchManager.Config != null
                ? matchManager.Config.RespawnDelaySeconds
                : fallbackRespawnDelay;

            yield return new WaitForSeconds(delay);

            TeleportToTeamSpawn();

            if (healthComponent != null) healthComponent.ResetHealth();
            if (manaComponent != null) manaComponent.ResetMana();

            SetGameplayControlEnabled(true);
            _respawnCoroutine = null;
        }

        private void TeleportToTeamSpawn()
        {
            if (matchManager == null)
            {
                matchManager = FindAnyObjectByType<MatchManager>();
            }

            TeamId team = identity != null ? identity.TeamId : TeamId.TeamA;
            TeamSpawnPoint spawn = matchManager != null
                ? matchManager.GetSpawnPoint(team, Random.Range(0, 3))
                : null;

            if (spawn == null)
            {
                return;
            }

            if (characterController != null) characterController.enabled = false;
            transform.SetPositionAndRotation(spawn.transform.position, spawn.transform.rotation);
            if (characterController != null) characterController.enabled = true;
        }

        private void SetGameplayControlEnabled(bool isEnabled)
        {
            if (movementController != null) movementController.enabled = isEnabled;
            if (spellCaster != null) spellCaster.enabled = isEnabled;
        }
    }
}
