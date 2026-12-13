using System;
using System.Collections.Generic;
using MagicWorld.Core;
using UnityEngine;

namespace MagicWorld.Match
{
    public sealed class MatchManager : MonoBehaviour
    {
        [Header("Configuration")]
        [SerializeField] private MatchConfig matchConfig;
        [SerializeField] private TeamSpawnPoint[] spawnPoints;
        [SerializeField] private bool autoStartLocalMatch = true;

        private MatchState _currentState = MatchState.WaitingForPlayers;
        private int _teamAScore;
        private int _teamBScore;
        private float _remainingTimeSeconds;

        public MatchConfig Config => matchConfig;
        public MatchState CurrentState => _currentState;
        public int TeamAScore => _teamAScore;
        public int TeamBScore => _teamBScore;
        public float RemainingTimeSeconds => _remainingTimeSeconds;

        public event Action<MatchState> OnMatchStateChanged;
        public event Action<int, int> OnScoreChanged;
        public event Action<float> OnMatchTimerUpdated;
        public event Action<TeamId> OnMatchWinnerDetermined;

        private void Start()
        {
            if (autoStartLocalMatch)
            {
                StartMatch();
            }
        }

        private void Update()
        {
            if (_currentState != MatchState.InProgress)
            {
                return;
            }

            _remainingTimeSeconds = Mathf.Max(0f, _remainingTimeSeconds - Time.deltaTime);
            OnMatchTimerUpdated?.Invoke(_remainingTimeSeconds);

            if (_remainingTimeSeconds <= 0f)
            {
                FinishMatch();
            }
        }

        public void BeginCountdown()
        {
            SetState(MatchState.Countdown);
        }

        public void StartMatch()
        {
            _teamAScore = 0;
            _teamBScore = 0;
            _remainingTimeSeconds = matchConfig != null ? matchConfig.MatchDurationSeconds : 300f;

            OnScoreChanged?.Invoke(_teamAScore, _teamBScore);
            OnMatchTimerUpdated?.Invoke(_remainingTimeSeconds);
            SetState(MatchState.InProgress);
        }

        public void AddScore(TeamId team, int points = 1)
        {
            if (_currentState != MatchState.InProgress || points <= 0)
            {
                return;
            }

            if (team == TeamId.TeamA)
            {
                _teamAScore += points;
            }
            else if (team == TeamId.TeamB)
            {
                _teamBScore += points;
            }
            else
            {
                return;
            }

            OnScoreChanged?.Invoke(_teamAScore, _teamBScore);

            if (matchConfig != null && (_teamAScore >= matchConfig.ScoreToWin || _teamBScore >= matchConfig.ScoreToWin))
            {
                FinishMatch();
            }
        }

        public TeamSpawnPoint GetSpawnPoint(TeamId team, int slotIndex)
        {
            if (spawnPoints == null || spawnPoints.Length == 0)
            {
                return null;
            }

            List<TeamSpawnPoint> teamSpawns = new List<TeamSpawnPoint>();
            for (int i = 0; i < spawnPoints.Length; i++)
            {
                if (spawnPoints[i] != null && spawnPoints[i].TeamId == team)
                {
                    teamSpawns.Add(spawnPoints[i]);
                }
            }

            if (teamSpawns.Count == 0)
            {
                return null;
            }

            int safeIndex = Mathf.Abs(slotIndex) % teamSpawns.Count;
            return teamSpawns[safeIndex];
        }

        public void FinishMatch()
        {
            if (_currentState == MatchState.Finished)
            {
                return;
            }

            SetState(MatchState.Finished);

            TeamId winner = TeamId.None;
            if (_teamAScore > _teamBScore)
            {
                winner = TeamId.TeamA;
            }
            else if (_teamBScore > _teamAScore)
            {
                winner = TeamId.TeamB;
            }

            OnMatchWinnerDetermined?.Invoke(winner);
        }

        private void SetState(MatchState nextState)
        {
            if (_currentState == nextState)
            {
                return;
            }

            _currentState = nextState;
            OnMatchStateChanged?.Invoke(_currentState);
        }
    }
}
