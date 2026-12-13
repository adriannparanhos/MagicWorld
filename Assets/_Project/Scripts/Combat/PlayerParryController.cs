using System.Collections.Generic;
using Fusion;
using MagicWorld.Core;
using MagicWorld.Magic.Audio;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Execution;
using MagicWorld.Magic.Visuals;
using MagicWorld.Networking;
using MagicWorld.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace MagicWorld.Combat
{
    /// <summary>
    /// Parry Arcano / Contra-Feitiço ("Veto" ou Tecla Q) sincronizado em GameMode.Shared:
    /// - Custo: 10 MP | Janela ativa: 0.35s | Raio à frente do mago: 3.5m.
    /// - Cooldown inteligente: 5.0s ao errar, reduzido para 1.0s ao rebater um projétil inimigo!
    /// - Rebate: inverte direção para o dono original (ou mira atual), +30% velocidade, +1 PowerLevel,
    ///   troca o Caster para o mago que deu parry e sincroniza via RPC_ReflectProjectile.
    /// </summary>
    public sealed class PlayerParryController : MonoBehaviour
    {
        public static PlayerParryController LocalInstance { get; private set; }

        public const float ParryManaCost = 10.0f;
        public const float ParryWindowSeconds = 0.35f;
        public const float MissCooldownSeconds = 5.0f;
        public const float SuccessCooldownSeconds = 1.0f;
        public const float ParryRadius = 3.5f;

        private NetworkMagePlayer _mage;
        private NetworkCombatant _combatant;
        private ManaComponent _mana;
        private CombatantIdentity _identity;
        private NetworkSpellCaster _spellCaster;
        private PlayerHudView _hud;

        private float _activeWindowRemaining;
        private float _cooldownRemaining;
        private float _beamDeflectGraceUntil;
        private bool _parriedDuringWindow;
        private readonly HashSet<int> _reflectedThisWindow = new HashSet<int>();

        // Dirty-flag de HUD para zero alocação de string no Update()
        private int _lastHudBucket = int.MinValue;

        public bool IsParryWindowActive => _activeWindowRemaining > 0f;
        public bool IsDeflectingBeams => IsParryWindowActive || Time.time < _beamDeflectGraceUntil;
        public float CooldownRemaining => Mathf.Max(0f, _cooldownRemaining);
        public bool IsReady => !IsParryWindowActive && _cooldownRemaining <= 0.01f;
        public bool LastParrySucceeded { get; private set; }

        /// <summary>
        /// Chamado por ChanneledBeamController quando um feixe atinge este jogador durante a janela de Parry (Veto/Q):
        /// concede 0.5s de imunidade ao feixe e reduz o cooldown do parry para 1.0s!
        /// </summary>
        public void NotifyBeamDeflected()
        {
            if (Time.time >= _beamDeflectGraceUntil)
                _beamDeflectGraceUntil = Time.time + 0.5f;
            _parriedDuringWindow = true;
            LastParrySucceeded = true;
        }

        private void Awake()
        {
            _mage = GetComponent<NetworkMagePlayer>();
            _combatant = GetComponent<NetworkCombatant>();
            _mana = GetComponent<ManaComponent>();
            _identity = GetComponent<CombatantIdentity>();
            _spellCaster = GetComponent<NetworkSpellCaster>();
        }

        private void OnEnable()
        {
            RefreshLocalBinding();
        }

        private void OnDestroy()
        {
            if (LocalInstance == this) LocalInstance = null;
        }

        private bool IsLocalControlled()
        {
            if (_mage == null) return true;
            if (_mage.Object == null || !_mage.Object.IsValid) return true;
            return _mage.HasStateAuthority;
        }

        private void RefreshLocalBinding()
        {
            if (IsLocalControlled())
            {
                LocalInstance = this;
                if (_hud == null) _hud = FindAnyObjectByType<PlayerHudView>();
                PushHudStateIfDirty();
            }
        }

        private void Update()
        {
            if (!IsLocalControlled()) return;
            if (LocalInstance != this) RefreshLocalBinding();

            float dt = Time.deltaTime;

            if (_cooldownRemaining > 0f)
                _cooldownRemaining = Mathf.Max(0f, _cooldownRemaining - dt);

            if (_activeWindowRemaining > 0f)
            {
                ScanAndReflectEnemyProjectiles();
                _activeWindowRemaining -= dt;
                if (_activeWindowRemaining <= 0f)
                {
                    _activeWindowRemaining = 0f;
                    LastParrySucceeded = _parriedDuringWindow;
                    _cooldownRemaining = _parriedDuringWindow ? SuccessCooldownSeconds : MissCooldownSeconds;
                    _reflectedThisWindow.Clear();
                }
            }
            else
            {
                Keyboard kb = Keyboard.current;
                bool typingUi = EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null;
                if (kb != null && !typingUi && kb.qKey.wasPressedThisFrame)
                {
                    TryActivateParry();
                }
            }

            PushHudStateIfDirty();
        }

        /// <summary>
        /// Acionado pela tecla Q ou pelo comando de voz "Veto" / "Parry" / "Rebater".
        /// </summary>
        public bool TryActivateParry()
        {
            if (!IsLocalControlled()) return false;
            if (!IsReady) return false;
            if (_combatant != null && _combatant.IsDead) return false;

            // Consome 10 MP (online ou offline)
            if (!TryConsumeParryMana(ParryManaCost))
            {
                Debug.LogWarning("[PlayerParryController] Parry bloqueado: MP insuficiente (requer 10 MP).");
                return false;
            }

            _activeWindowRemaining = ParryWindowSeconds;
            _parriedDuringWindow = false;
            LastParrySucceeded = false;
            _reflectedThisWindow.Clear();

            SpawnParryPulseVisual();
            SpellAudioLibrary.PlayCast(ElementalFusionResolver.GetBaseProfile(MagicElement.Lux), transform.position + Vector3.up * 1.3f);

            // Verificação imediata no frame 0 da ativação
            ScanAndReflectEnemyProjectiles();
            PushHudStateIfDirty();
            return true;
        }

        private bool TryConsumeParryMana(float cost)
        {
            if (_combatant != null && _combatant.Object != null && _combatant.Object.IsValid && _combatant.HasStateAuthority)
                return _combatant.TryConsumeManaOnHost(cost);
            if (_mana != null)
                return _mana.TryConsume(cost);
            return true;
        }

        private void ScanAndReflectEnemyProjectiles()
        {
            Vector3 forward = GetAimDirection();
            Vector3 frontCenter = transform.position + Vector3.up * 1.25f + forward * 1.6f;

            Collider[] hits = Physics.OverlapSphere(frontCenter, ParryRadius, ~0, QueryTriggerInteraction.Collide);
            PlayerRef myRef = GetLocalPlayerRef();

            for (int i = 0; i < hits.Length; i++)
            {
                IClashableProjectile proj = hits[i].GetComponentInParent<IClashableProjectile>();
                if (proj == null || !proj.IsClashActive) continue;

                // Apenas projéteis inimigos (caster != localPlayer)
                if (proj.OwnerIdentity != null && _identity != null && proj.OwnerIdentity == _identity) continue;
                if (myRef != PlayerRef.None && proj.CasterRef != PlayerRef.None && proj.CasterRef == myRef) continue;
                if (!_reflectedThisWindow.Add(proj.ProjectileId)) continue;

                // Devolve na direção do dono original se existir, ou na direção da mira atual
                Vector3 reflectDir = forward;
                if (proj.OwnerIdentity != null)
                {
                    Vector3 toOriginal = (proj.OwnerIdentity.transform.position + Vector3.up * 1.1f) - proj.CurrentPosition;
                    if (toOriginal.sqrMagnitude > 0.25f) reflectDir = toOriginal.normalized;
                }

                if (_spellCaster != null && _spellCaster.Object != null && _spellCaster.Object.IsValid &&
                    _spellCaster.Runner != null && _spellCaster.Runner.IsRunning)
                {
                    _spellCaster.RPC_ReflectProjectile(proj.ProjectileId, reflectDir, myRef);
                }
                else
                {
                    proj.ApplyParryReflect(reflectDir, _identity, myRef, speedMult: 1.30f, powerBonus: 1);
                    SpellClashSystem.SpawnSpellClashLocal(proj.CurrentPosition, 1.15f);
                }

                _parriedDuringWindow = true;
                LastParrySucceeded = true;
                Debug.Log($"[PlayerParryController] PARRY PERFEITO! Projetil #{proj.ProjectileId} rebatido (Power={proj.PowerLevel}, +30% vel, CD=1.0s)");
            }
        }

        private void SpawnParryPulseVisual()
        {
            Vector3 fwd = GetAimDirection();
            Vector3 pos = transform.position + Vector3.up * 1.3f + fwd * 1.35f;

            GameObject ring = new GameObject("ArcaneParryPulse");
            ring.transform.position = pos;
            ring.transform.rotation = Quaternion.LookRotation(fwd, Vector3.up);

            LineRenderer lr = ring.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            const int segs = 28;
            lr.positionCount = segs;
            lr.startWidth = 0.14f;
            lr.endWidth = 0.14f;
            lr.numCapVertices = 0;
            lr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            Color goldCyan = new Color(0.95f, 0.92f, 0.45f, 0.95f);
            Color hdr = new Color(2.2f, 2.0f, 1.1f, 1f);
            lr.startColor = goldCyan;
            lr.endColor = goldCyan;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            SpellElementFlyweight.ApplyColorWithPropertyBlock(lr, goldCyan, hdr);

            for (int i = 0; i < segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                lr.SetPosition(i, new Vector3(Mathf.Cos(a) * 1.15f, Mathf.Sin(a) * 1.15f, 0f));
            }

            ring.AddComponent<ExpandingShockwave>().Configure(0.55f, 1.55f, ParryWindowSeconds, fadeRenderer: false);
            Destroy(ring, ParryWindowSeconds + 0.08f);
        }

        private void PushHudStateIfDirty()
        {
            if (_hud == null) _hud = FindAnyObjectByType<PlayerHudView>();
            if (_hud == null) return;

            int bucket;
            if (IsParryWindowActive) bucket = -1;
            else if (_cooldownRemaining <= 0.05f) bucket = 0;
            else bucket = Mathf.CeilToInt(_cooldownRemaining * 10f); // quantizado em 0.1s

            if (bucket == _lastHudBucket) return;
            _lastHudBucket = bucket;

            if (bucket == -1)
                _hud.UpdateParryHud("[Q / Voz: Veto] PARRY!", new Color(1f, 0.92f, 0.35f));
            else if (bucket == 0)
                _hud.UpdateParryHud("[Q / Voz: Veto] READY", new Color(0.32f, 0.92f, 1f));
            else
                _hud.UpdateParryHud($"[Q / Voz: Veto] {(bucket * 0.1f):0.0}s", new Color(0.75f, 0.78f, 0.85f));
        }

        private Vector3 GetAimDirection()
        {
            if (_mage != null && _mage.PlayerCamera != null)
                return _mage.PlayerCamera.transform.forward;
            return transform.forward;
        }

        private PlayerRef GetLocalPlayerRef()
        {
            if (_mage != null && _mage.Object != null && _mage.Object.IsValid)
                return _mage.Object.StateAuthority != PlayerRef.None ? _mage.Object.StateAuthority : _mage.Object.InputAuthority;
            return PlayerRef.None;
        }
    }
}
