using UnityEngine;

namespace MagicWorld.Match
{
    [CreateAssetMenu(fileName = "MatchConfig", menuName = "MagicWorld/Match/Match Config")]
    public sealed class MatchConfig : ScriptableObject
    {
        [Header("Room Capacity (3v3)")]
        [SerializeField] private int maxPlayersPerTeam = 3;
        [SerializeField] private int maxTotalPlayers = 6;

        [Header("Rules")]
        [SerializeField] private float matchDurationSeconds = 300f;
        [SerializeField] private float respawnDelaySeconds = 3f;
        [SerializeField] private int scoreToWin = 15;

        public int MaxPlayersPerTeam => maxPlayersPerTeam;
        public int MaxTotalPlayers => maxTotalPlayers;
        public float MatchDurationSeconds => matchDurationSeconds;
        public float RespawnDelaySeconds => respawnDelaySeconds;
        public int ScoreToWin => scoreToWin;
    }
}
