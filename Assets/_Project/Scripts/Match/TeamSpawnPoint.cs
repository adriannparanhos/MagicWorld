using MagicWorld.Core;
using UnityEngine;

namespace MagicWorld.Match
{
    public sealed class TeamSpawnPoint : MonoBehaviour
    {
        [SerializeField] private TeamId teamId = TeamId.TeamA;
        [SerializeField] private int slotIndex;

        public TeamId TeamId => teamId;
        public int SlotIndex => slotIndex;

        private void OnDrawGizmos()
        {
            Gizmos.color = teamId == TeamId.TeamA
                ? new Color(0.2f, 0.55f, 1f, 0.85f)
                : teamId == TeamId.TeamB
                    ? new Color(1f, 0.25f, 0.25f, 0.85f)
                    : Color.white;

            Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.9f, 0.45f);
            Gizmos.DrawRay(transform.position + Vector3.up * 0.9f, transform.forward * 1.4f);
        }
    }
}
