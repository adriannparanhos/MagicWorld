using System;
using Fusion;
using MagicWorld.Infrastructure.Audio;
using MagicWorld.Magic.Curated.Application;
using MagicWorld.Magic.Curated.Domain;
using MagicWorld.Networking;
using UnityEngine;

namespace MagicWorld.Magic.Curated.Infrastructure
{
    /// <summary>
    /// Ponto de entrada unificado para conjuração de Magias Curadas — suporta UI/Teclado e Comando de Voz.
    /// </summary>
    public sealed class CuratedSpellCaster : MonoBehaviour
    {
        public static CuratedSpellCaster Instance { get; private set; }

        [SerializeField] private SpellCatalog catalog;
        private readonly System.Collections.Generic.Dictionary<string, float> _cooldownUntil =
            new System.Collections.Generic.Dictionary<string, float>(System.StringComparer.OrdinalIgnoreCase);

        public event Action<SpellData, SpellEntity> OnSpellCast;

        public SpellCatalog Catalog
        {
            get
            {
                if (catalog == null) catalog = Resources.Load<SpellCatalog>("Magic/CuratedSpellCatalog");
                return catalog;
            }
        }

        public void SetCatalog(SpellCatalog newCatalog) => catalog = newCatalog;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            SpellInteractionResolver resolver = FindAnyObjectByType<SpellInteractionResolver>();
            if (resolver == null)
                resolver = gameObject.AddComponent<SpellInteractionResolver>();
            if (Catalog != null) resolver.SetRecipeProvider(Catalog);
            SpellVisualProxy.BindGlobalFeedback(resolver);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>Conjura uma magia por comando de voz (spellId, displayName ou qualquer voiceAlias).</summary>
        public SpellEntity CastByVoiceCommand(string spokenPhrase)
        {
            if (Catalog == null) return null;
            SpellData data = Catalog.FindByVoiceAlias(spokenPhrase);
            if (data == null)
            {
                Debug.LogWarning($"[CuratedSpellCaster] Nenhuma magia encontrada para o comando de voz: '{spokenPhrase}'");
                return null;
            }
            return CastSpell(data);
        }

        /// <summary>Conjura uma magia curada a partir do jogador local (sincronizada via Photon Fusion RPC para todos os clientes).</summary>
        public SpellEntity CastSpell(SpellData data)
        {
            if (data == null) return null;

            Vector3 origin;
            Vector3 direction;
            Vector3 aimPoint;
            GameObject ownerObj = null;
            PlayerRef casterRef = PlayerRef.None;

            NetworkMagePlayer localMage = NetworkMagePlayer.LocalPlayer;
            if (localMage != null)
            {
                // Validações de combate PvP: morto, cooldown e mana
                NetworkCombatant combatant = localMage.GetComponent<NetworkCombatant>();
                if (combatant != null && combatant.IsDead)
                {
                    Debug.Log("[CuratedSpellCaster] Não é possível conjurar enquanto estiver morto.");
                    return null;
                }

                float now = Time.time;
                if (!string.IsNullOrEmpty(data.spellId) && _cooldownUntil.TryGetValue(data.spellId, out float readyAt) && now < readyAt)
                {
                    return null;
                }

                if (combatant != null && combatant.Object != null && combatant.Object.IsValid && combatant.HasStateAuthority)
                {
                    if (data.manaCost > 0f && !combatant.TryConsumeManaOnHost(data.manaCost))
                    {
                        Debug.Log($"[CuratedSpellCaster] Mana insuficiente para '{data.displayName}' (custo {data.manaCost:0}).");
                        return null;
                    }
                }

                if (!string.IsNullOrEmpty(data.spellId) && data.cooldown > 0.05f)
                    _cooldownUntil[data.spellId] = now + data.cooldown;

                ownerObj = localMage.gameObject;
                if (localMage.Object != null && localMage.Object.IsValid)
                    casterRef = localMage.Object.InputAuthority;
                localMage.GetCrosshairAim(out origin, out direction, out aimPoint, Mathf.Max(55f, data.range * 1.6f));
                origin += Vector3.up * 0.55f + direction * 1.15f;

                // Em sessão Photon Fusion ativa: envia RPC para TODOS os clientes (inclusive o local)
                if (localMage.Object != null && localMage.Object.IsValid && localMage.HasStateAuthority)
                {
                    localMage.RPC_CastCuratedSpell(data.spellId, origin, direction, aimPoint);
                    return _lastSpawnedFromRpc;
                }

                localMage.TriggerCastAnimation();
            }
            else if (Camera.main != null)
            {
                Transform cam = Camera.main.transform;
                origin = cam.position + Vector3.up * 0.45f + cam.forward * 2.4f;
                direction = cam.forward;
                aimPoint = origin + direction * 30f;
                if (Physics.Raycast(cam.position, direction, out RaycastHit hit, 75f, ~0, QueryTriggerInteraction.Ignore))
                    aimPoint = hit.point;
            }
            else
            {
                origin = Vector3.up * 1.5f;
                direction = Vector3.forward;
                aimPoint = origin + direction * 12f;
            }

            return CastSpellExplicit(data, new SpellCastContext(origin, direction, aimPoint, casterRef, ownerObj));
        }

        private SpellEntity _lastSpawnedFromRpc;

        /// <summary>Chamado pelo RPC_CastCuratedSpell em TODOS os clientes para instanciar visual 3D, física e áudio 3D sincronizados.</summary>
        public SpellEntity SpawnSyncedSpellFromNetwork(string spellId, Vector3 origin, Vector3 direction, Vector3 aimPoint, NetworkMagePlayer casterMage)
        {
            if (Catalog == null || string.IsNullOrWhiteSpace(spellId)) return null;
            SpellData data = Catalog.FindById(spellId);
            if (data == null)
            {
                Debug.LogWarning($"[CuratedSpellCaster] RPC recebeu spellId desconhecido: '{spellId}'");
                return null;
            }

            GameObject ownerObj = casterMage != null ? casterMage.gameObject : null;
            PlayerRef casterRef = (casterMage != null && casterMage.Object != null && casterMage.Object.IsValid)
                ? casterMage.Object.InputAuthority
                : PlayerRef.None;

            _lastSpawnedFromRpc = CastSpellExplicit(data, new SpellCastContext(origin, direction, aimPoint, casterRef, ownerObj));
            return _lastSpawnedFromRpc;
        }

        public SpellEntity CastSpellExplicit(SpellData data, SpellCastContext ctx)
        {
            if (data == null) return null;

            // Áudio de Conjuração e Disparo via AudioPoolService (zero GC)
            AudioPoolService audioPool = AudioPoolService.EnsureInstance();
            float vol = data.audioProfile.volume > 0f ? data.audioProfile.volume : 0.82f;
            float minP = data.audioProfile.minPitch > 0.1f ? data.audioProfile.minPitch : 0.92f;
            float maxP = data.audioProfile.maxPitch > 0.1f ? data.audioProfile.maxPitch : 1.08f;

            if (data.audioProfile.castClip != null)
                audioPool.Play3D(data.audioProfile.castClip, ctx.Origin, vol * 0.85f, minP, maxP);
            if (data.audioProfile.launchClip != null)
                audioPool.Play3D(data.audioProfile.launchClip, ctx.Origin, vol, minP, maxP);

            if (data.archetype == SpellArchetype.DashMovement && ctx.OwnerObject != null)
            {
                PlayerMovementAudioController moveAudio = ctx.OwnerObject.GetComponent<PlayerMovementAudioController>();
                moveAudio?.PlayDashSound();
            }

            GameObject go = new GameObject($"SpellEntity_{data.spellId}");
            SpellEntity entity = go.AddComponent<SpellEntity>();
            entity.Initialize(data, ctx);
            OnSpellCast?.Invoke(data, entity);
            Debug.Log($"[CuratedSpellCaster] Conjurou '{data.displayName}' ({data.GetCombinationKey()} | {data.archetype})");
            return entity;
        }
    }
}
