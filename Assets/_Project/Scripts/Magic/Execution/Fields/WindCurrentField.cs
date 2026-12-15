using System.Collections.Generic;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Magic.Core;
using MagicWorld.Networking;
using UnityEngine;

namespace MagicWorld.Magic.Execution.Fields
{
    /// <summary>
    /// Campo físico de corrente de vento (Ventus e fusões de vento):
    /// - Aplica empuxo contínuo na direção da magia (ou corrente ascendente vertical em Quadra/Orbis,
    ///   permitindo que o jogador pule/voe ao entrar na própria barreira de vento).
    /// - Desvia suavemente projéteis leves que atravessem o campo.
    /// - Zero alocação GC em FixedUpdate (Physics.OverlapSphereNonAlloc).
    /// </summary>
    public sealed class WindCurrentField : MonoBehaviour, ISpellField
    {
        private const int BufferSize = 48;

        private readonly Collider[] _overlapBuffer = new Collider[BufferSize];
        private readonly HashSet<int> _processedFrameIds = new HashSet<int>();

        private ResolvedElementProfile _profile;
        private CombatantIdentity _owner;
        private float _radius = 4.2f;
        private float _strength = 13.5f;
        private Vector3 _flowDirection = Vector3.up;
        private bool _affectOwner = true;
        private bool _updraftMode;
        private bool _isActive = true;

        public float FieldRadius => _radius;
        public bool IsFieldActive => _isActive;
        public bool UpdraftMode => _updraftMode;
        public Vector3 FlowDirection => _flowDirection;
        public int EntitiesPushedCount { get; private set; }
        public int ProjectilesDeflectedCount { get; private set; }

        public void ConfigureField(
            ResolvedElementProfile profile,
            CombatantIdentity owner,
            float radius,
            float strength,
            Vector3 flowDirection,
            bool affectOwner = true)
        {
            _profile = profile;
            _owner = owner;
            _radius = Mathf.Clamp(radius, 2.0f, 16f);
            _strength = Mathf.Max(2f, strength);
            _flowDirection = flowDirection.sqrMagnitude > 0.001f ? flowDirection.normalized : Vector3.up;
            _affectOwner = affectOwner;
            _updraftMode = Vector3.Dot(_flowDirection, Vector3.up) > 0.7f;
            _isActive = true;
        }

        public void SetFieldActive(bool active)
        {
            _isActive = active;
        }

        private void FixedUpdate()
        {
            if (!_isActive) return;

            float dt = Time.fixedDeltaTime;
            Vector3 center = transform.position + Vector3.up * 1.25f;
            int hitCount = Physics.OverlapSphereNonAlloc(center, _radius, _overlapBuffer, ~0, QueryTriggerInteraction.Collide);
            if (hitCount <= 0) return;

            _processedFrameIds.Clear();

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _overlapBuffer[i];
                if (col == null) continue;

                // 1) Desvia suavemente projéteis leves inimigos
                ModularProjectileDriver modProj = col.GetComponentInParent<ModularProjectileDriver>();
                if (modProj != null && modProj.IsClashActive && modProj.Owner != _owner)
                {
                    int projKey = modProj.gameObject.GetHashCode();
                    if (_processedFrameIds.Add(projKey))
                    {
                        Rigidbody rb = modProj.GetComponent<Rigidbody>();
                        if (rb != null && !rb.isKinematic && rb.linearVelocity.sqrMagnitude > 0.1f)
                        {
                            float speed = rb.linearVelocity.magnitude;
                            float deflectFactor = modProj.PowerLevel <= 2 ? 1.8f : 0.75f;
                            Vector3 nextVel = (rb.linearVelocity + _flowDirection * (_strength * deflectFactor * dt)).normalized * speed;
                            rb.linearVelocity = nextVel;
                            modProj.transform.rotation = Quaternion.LookRotation(nextVel.normalized, Vector3.up);
                            ProjectilesDeflectedCount++;
                        }
                    }
                    continue;
                }

                // 2) Jogadores / entidades (em UpdraftMode, impulsiona o próprio dono para cima também!)
                CombatantIdentity combatant = col.GetComponentInParent<CombatantIdentity>();
                if (combatant != null)
                {
                    if (!_affectOwner && combatant == _owner) continue;
                    int entityKey = combatant.gameObject.GetHashCode();
                    if (_processedFrameIds.Add(entityKey))
                    {
                        Vector3 thrust = _updraftMode
                            ? (Vector3.up * _strength + Vector3.Cross(Vector3.up, (combatant.transform.position - center).normalized) * (_strength * 0.15f))
                            : (_flowDirection * _strength + Vector3.up * 2.0f);

                        NetworkMagePlayer mage = combatant.GetComponent<NetworkMagePlayer>();
                        if (mage != null)
                        {
                            mage.RequestApplyExternalPull(thrust * dt * 8.0f);
                            EntitiesPushedCount++;
                        }

                        PhysicsImpulseReceiver imp = combatant.GetComponent<PhysicsImpulseReceiver>();
                        if (imp != null)
                        {
                            imp.AddImpulse(thrust * dt * 2.8f);
                            EntitiesPushedCount++;
                        }
                    }
                    continue;
                }

                // 3) Objetos físicos livres
                Rigidbody freeRb = col.attachedRigidbody;
                if (freeRb != null && !freeRb.isKinematic)
                {
                    int rbKey = freeRb.gameObject.GetHashCode();
                    if (_processedFrameIds.Add(rbKey))
                    {
                        freeRb.AddForce(_flowDirection * (_strength * 2.0f), ForceMode.Acceleration);
                        EntitiesPushedCount++;
                    }
                }
            }
        }
    }
}
