using System.Collections.Generic;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Debugging;

namespace MagicWorld.Spells.Lua
{
    /// <summary>
    /// Attaches to a MoonSharp Script to enforce an instruction-count ceiling per tick,
    /// cleanly aborting infinite loops without freezing Unity.
    /// </summary>
    public sealed class LuaInstructionLimitDebugger : IDebugger
    {
        private int _instructionCount;
        private int _maxInstructions;

        public LuaInstructionLimitDebugger(int maxInstructionsPerCall = 15000)
        {
            _maxInstructions = maxInstructionsPerCall;
        }

        public void ResetCounter(int maxInstructionsPerCall = 15000)
        {
            _instructionCount = 0;
            _maxInstructions = maxInstructionsPerCall;
        }

        public DebuggerCaps GetDebuggerCaps() => DebuggerCaps.CanDebugSourceCode;
        public void SetDebugService(DebugService debugService) { }
        public void SetSourceCode(SourceCode sourceCode) { }
        public void SetByteCode(string[] byteCode) { }

        public bool IsPauseRequested()
        {
            _instructionCount++;
            if (_instructionCount > _maxInstructions)
            {
                throw new ScriptRuntimeException($"Lua instruction limit exceeded ({_maxInstructions} ops). Possible infinite loop aborted.");
            }
            return false;
        }

        public bool SignalRuntimeException(ScriptRuntimeException ex) => false;
        public DebuggerAction GetAction(int ip, SourceRef sourceref) => new DebuggerAction { Action = DebuggerAction.ActionType.Run };
        public void SignalExecutionEnded() { }
        public void Update(WatchType watchType, IEnumerable<WatchItem> items) { }
        public List<DynamicExpression> GetWatchItems() => new List<DynamicExpression>();
        public void RefreshBreakpoints(IEnumerable<SourceRef> refs) { }
    }
}
