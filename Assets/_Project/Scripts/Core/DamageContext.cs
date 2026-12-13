using UnityEngine;

namespace MagicWorld.Core
{
    public readonly struct DamageContext
    {
        public string AttackerId { get; }
        public TeamId AttackerTeam { get; }
        public float Amount { get; }
        public Vector3 HitPoint { get; }
        public string SpellId { get; }

        public DamageContext(string attackerId, TeamId attackerTeam, float amount, Vector3 hitPoint, string spellId)
        {
            AttackerId = attackerId;
            AttackerTeam = attackerTeam;
            Amount = amount;
            HitPoint = hitPoint;
            SpellId = spellId;
        }
    }
}
