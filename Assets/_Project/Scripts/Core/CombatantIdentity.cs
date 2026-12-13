using UnityEngine;

namespace MagicWorld.Core
{
    public sealed class CombatantIdentity : MonoBehaviour
    {
        [Header("Identity")]
        [SerializeField] private string playerId = "Player_01";
        [SerializeField] private TeamId teamId = TeamId.None;

        public string PlayerId => playerId;
        public TeamId TeamId => teamId;

        public void Initialize(string id, TeamId team)
        {
            playerId = id;
            teamId = team;
        }
    }
}
