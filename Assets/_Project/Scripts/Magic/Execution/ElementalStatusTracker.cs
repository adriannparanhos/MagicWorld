using UnityEngine;

namespace MagicWorld.Magic.Execution
{
    /// <summary>
    /// Rastreador leve de estados elementais (Wet, Burning, ChillStacks/Frozen, Blind, Stun)
    /// acoplado automaticamente a combatentes/dummies para suportar reações químicas encadeadas
    /// tanto em multiplayer quanto em cenários offline/standalone.
    /// </summary>
    public sealed class ElementalStatusTracker : MonoBehaviour
    {
        public const int FreezeStackThreshold = 3;

        private float _wetUntil;
        private float _burnUntil;
        private float _burnDps;
        private float _chillDecayAt;
        private int _chillStacks;
        private float _frozenUntil;
        private float _blindUntil;
        private float _stunUntil;

        public bool IsWet => Time.time < _wetUntil;
        public bool IsBurning => Time.time < _burnUntil;
        public float ActiveBurnDps => IsBurning ? _burnDps : 0f;
        public int ChillStacks => Time.time < _chillDecayAt ? _chillStacks : 0;
        public bool IsFrozen => Time.time < _frozenUntil;
        public bool IsBlinded => Time.time < _blindUntil;
        public bool IsStunned => Time.time < _stunUntil;
        public int ReactionsTriggeredCount { get; private set; }
        public string LastReactionName { get; private set; }

        public void ApplyWet(float duration)
        {
            if (duration <= 0f) return;
            _wetUntil = Mathf.Max(_wetUntil, Time.time + duration);
            CleanseBurn();
        }

        public void CleanseWet()
        {
            _wetUntil = 0f;
        }

        public void ApplyBurn(float dps, float duration)
        {
            if (duration <= 0f) return;
            _burnDps = Mathf.Max(_burnDps, dps);
            _burnUntil = Mathf.Max(_burnUntil, Time.time + duration);
            CleanseWet();
            BreakFreeze();
        }

        public void CleanseBurn()
        {
            _burnUntil = 0f;
            _burnDps = 0f;
        }

        /// <summary>
        /// Acumula carga de frio (Glacies): 3 acúmulos congelam por 2.5s (ou 1 único hit se targetIsWet == true).
        /// Retorna true se este hit disparou o estado Congelado.
        /// </summary>
        public bool ApplyChillStack(bool targetIsWet, float freezeDuration = 2.5f)
        {
            if (targetIsWet || IsWet)
            {
                CleanseWet();
                _chillStacks = 0;
                _frozenUntil = Mathf.Max(_frozenUntil, Time.time + freezeDuration);
                RecordReaction("InstantFreezeWet");
                return true;
            }

            if (Time.time >= _chillDecayAt) _chillStacks = 0;
            _chillStacks++;
            _chillDecayAt = Time.time + 5.0f;

            if (_chillStacks >= FreezeStackThreshold)
            {
                _chillStacks = 0;
                _frozenUntil = Mathf.Max(_frozenUntil, Time.time + freezeDuration);
                RecordReaction("ChillStackFreeze");
                return true;
            }
            return false;
        }

        public void BreakFreeze()
        {
            _frozenUntil = 0f;
            _chillStacks = 0;
        }

        public void ApplyBlind(float duration = 3.0f)
        {
            if (duration <= 0f) return;
            _blindUntil = Mathf.Max(_blindUntil, Time.time + duration);
        }

        public void ClearBlind()
        {
            _blindUntil = 0f;
        }

        public void ApplyStun(float duration)
        {
            if (duration <= 0f) return;
            _stunUntil = Mathf.Max(_stunUntil, Time.time + duration);
        }

        public void RecordReaction(string reactionName)
        {
            ReactionsTriggeredCount++;
            LastReactionName = reactionName;
        }
    }
}
