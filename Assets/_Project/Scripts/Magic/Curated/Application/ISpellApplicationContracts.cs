using Fusion;
using MagicWorld.Magic.Curated.Domain;
using MagicWorld.World;
using UnityEngine;

namespace MagicWorld.Magic.Curated.Application
{
    /// <summary>Contexto imutável de conjuração entregue ao ISpellBehavior (Strategy).</summary>
    public readonly struct SpellCastContext
    {
        public readonly Vector3 Origin;
        public readonly Vector3 Direction;
        public readonly Vector3 AimPoint;
        public readonly PlayerRef CasterRef;
        public readonly GameObject OwnerObject;

        public SpellCastContext(Vector3 origin, Vector3 direction, Vector3 aimPoint, PlayerRef casterRef, GameObject ownerObject)
        {
            Origin = origin;
            Direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.forward;
            AimPoint = aimPoint;
            CasterRef = casterRef;
            OwnerObject = ownerObject;
        }
    }

    /// <summary>Strategy Pattern: executa a mecânica de um arquétipo de magia.</summary>
    public interface ISpellBehavior
    {
        void Initialize(ISpellEntityContext entity, SpellCastContext castContext);
        void Tick(ISpellEntityContext entity, float deltaTime);
        void OnHitWorld(ISpellEntityContext entity, Vector3 hitPoint, Vector3 hitNormal, Collider hitCollider);
    }

    /// <summary>Contrato de entidade viva (desacoplado de MonoBehaviour/NetworkBehaviour).</summary>
    public interface ISpellEntityContext
    {
        string SpellId { get; }
        string DisplayName { get; }
        SpellArchetype Archetype { get; }
        SpellInteractionTag Tags { get; }
        Transform Transform { get; }
        GameObject GameObject { get; }
        GameObject OwnerObject { get; }
        PlayerRef CasterRef { get; }
        bool HasAuthority { get; }
        bool IsConsumed { get; }

        float Damage { get; }
        float Range { get; }
        float Speed { get; }
        float Radius { get; }
        float Duration { get; }
        float Integrity { get; }
        float ForceStrength { get; }
        Color PrimaryColor { get; }

        Vector3 Velocity { get; set; }
        void ApplyExternalAcceleration(Vector3 acceleration, float dt);
        void ReflectDirection(Vector3 surfaceNormal, GameObject newOwner, PlayerRef newCaster);
        void ApplyIntegrityDamage(float amount);
        void ConsumeAndDestroy();
    }

    /// <summary>Camada 3: contrato de reações de superfície / terreno (implementado por VoxelSurfaceStateManager).</summary>
    public interface ISurfaceReactionReceiver
    {
        SurfaceState GetSurfaceStateAt(Vector3 worldPos);
        void ApplySurfaceStateArea(Vector3 center, float radius, SurfaceState state, float durationSeconds, PlayerRef owner);
        bool TryExtinguishBurningArea(Vector3 center, float radius, out Vector3 extinguishedPos);
    }
}
