using System;
using System.Collections.Generic;
using MagicWorld.Core;
using MoonSharp.Interpreter;
using UnityEngine;

namespace MagicWorld.Spells.Lua
{
    public sealed class LuaSpellRuntime : MonoBehaviour
    {
        private sealed class ActiveLuaSpell
        {
            public LuaSpellBlueprint Blueprint;
            public Script Script;
            public LuaInstructionLimitDebugger Debugger;
            public LuaSpellContext Context;
            public DynValue OnUpdateFn;
            public DynValue OnObjectHitFn;
            public DynValue OnExpireFn;
            public float Elapsed;
            public float MaxDuration;
            public bool IsTerminated;
        }

        [Header("Sandbox Material")]
        [SerializeField] private Material baseUrpMaterial;

        [Header("Sound Mapping (A.M.P. DEMO)")]
        [SerializeField] private AudioClip castClip;
        [SerializeField] private AudioClip impactClip;
        [SerializeField] private AudioClip explosionClip;
        [SerializeField] private AudioClip whooshClip;
        [SerializeField] private AudioClip magicClip;

        [Header("Security Limits")]
        [SerializeField] private int maxInstructionsPerTick = 15000;

        private readonly List<ActiveLuaSpell> _activeSpells = new List<ActiveLuaSpell>();

        public Material BaseUrpMaterial => baseUrpMaterial;

        public event Action<string> OnRuntimeError;

        public bool ExecuteSpell(
            LuaSpellBlueprint blueprint,
            CombatantIdentity casterIdentity,
            Vector3 origin,
            Vector3 direction,
            Vector3 aimPoint,
            out string errorMessage)
        {
            errorMessage = null;

            if (!SpellBudgetValidator.ValidateAndClamp(blueprint, out string validationError))
            {
                errorMessage = validationError;
                ReportError($"[LuaSpellRuntime] Validation failed for '{blueprint?.spellName}': {validationError}");
                return false;
            }

            ActiveLuaSpell instance = new ActiveLuaSpell
            {
                Blueprint = blueprint.Clone(),
                Script = new Script(CoreModules.Preset_HardSandbox),
                Debugger = new LuaInstructionLimitDebugger(maxInstructionsPerTick),
                MaxDuration = Mathf.Clamp(blueprint.duration, SpellBudgetValidator.MinDuration, SpellBudgetValidator.MaxDuration),
                Elapsed = 0f
            };

            instance.Script.AttachDebugger(instance.Debugger);
            instance.Context = new LuaSpellContext(
                instance.Script,
                instance.Blueprint,
                casterIdentity,
                origin,
                direction,
                aimPoint,
                this,
                (objId, hitPos, targetId) => DispatchObjectHit(instance, objId, hitPos, targetId));

            try
            {
                instance.Debugger.ResetCounter(maxInstructionsPerTick);
                instance.Script.DoString(instance.Blueprint.luaCode);

                DynValue onCastFn = instance.Script.Globals.Get("onCast");
                instance.OnUpdateFn = instance.Script.Globals.Get("onUpdate");
                instance.OnObjectHitFn = instance.Script.Globals.Get("onObjectHit");
                instance.OnExpireFn = instance.Script.Globals.Get("onExpire");

                if (onCastFn.Type == DataType.Function)
                {
                    instance.Debugger.ResetCounter(maxInstructionsPerTick);
                    instance.Script.Call(onCastFn);
                }

                _activeSpells.Add(instance);
                return true;
            }
            catch (Exception ex)
            {
                instance.Context.DestroyAllSpawnedObjects();
                errorMessage = $"Erro Lua em '{blueprint.spellName}': {ex.Message}";
                ReportError($"[LuaSpellRuntime] {errorMessage}");
                return false;
            }
        }

        private void Update()
        {
            if (_activeSpells.Count == 0) return;

            float dt = Time.deltaTime;
            for (int i = _activeSpells.Count - 1; i >= 0; i--)
            {
                ActiveLuaSpell spell = _activeSpells[i];
                if (spell.IsTerminated)
                {
                    _activeSpells.RemoveAt(i);
                    continue;
                }

                spell.Elapsed += dt;

                if (spell.Elapsed >= spell.MaxDuration)
                {
                    ExpireAndCleanup(spell);
                    _activeSpells.RemoveAt(i);
                    continue;
                }

                if (spell.OnUpdateFn != null && spell.OnUpdateFn.Type == DataType.Function)
                {
                    try
                    {
                        spell.Debugger.ResetCounter(maxInstructionsPerTick);
                        spell.Script.Call(spell.OnUpdateFn, dt, spell.Elapsed);
                    }
                    catch (Exception ex)
                    {
                        ReportError($"[LuaSpellRuntime] Runtime error in onUpdate ({spell.Blueprint.spellName}): {ex.Message}");
                        TerminateSpell(spell);
                        _activeSpells.RemoveAt(i);
                    }
                }
            }
        }

        private void OnDestroy()
        {
            for (int i = 0; i < _activeSpells.Count; i++)
            {
                _activeSpells[i].Context?.DestroyAllSpawnedObjects();
            }
            _activeSpells.Clear();
        }

        private void DispatchObjectHit(ActiveLuaSpell spell, int objId, Vector3 hitPos, string targetId)
        {
            if (spell == null || spell.IsTerminated) return;
            if (spell.OnObjectHitFn == null || spell.OnObjectHitFn.Type != DataType.Function) return;

            try
            {
                spell.Debugger.ResetCounter(maxInstructionsPerTick);
                DynValue targetArg = string.IsNullOrEmpty(targetId) ? DynValue.Nil : DynValue.NewString(targetId);
                spell.Script.Call(
                    spell.OnObjectHitFn,
                    DynValue.NewNumber(objId),
                    DynValue.NewNumber(hitPos.x),
                    DynValue.NewNumber(hitPos.y),
                    DynValue.NewNumber(hitPos.z),
                    targetArg);
            }
            catch (Exception ex)
            {
                ReportError($"[LuaSpellRuntime] Runtime error in onObjectHit ({spell.Blueprint.spellName}): {ex.Message}");
                TerminateSpell(spell);
            }
        }

        private void ExpireAndCleanup(ActiveLuaSpell spell)
        {
            if (spell.IsTerminated) return;

            if (spell.OnExpireFn != null && spell.OnExpireFn.Type == DataType.Function)
            {
                try
                {
                    spell.Debugger.ResetCounter(maxInstructionsPerTick);
                    spell.Script.Call(spell.OnExpireFn);
                }
                catch (Exception ex)
                {
                    ReportError($"[LuaSpellRuntime] Runtime error in onExpire ({spell.Blueprint.spellName}): {ex.Message}");
                }
            }

            TerminateSpell(spell);
        }

        private static void TerminateSpell(ActiveLuaSpell spell)
        {
            spell.IsTerminated = true;
            spell.Context?.DestroyAllSpawnedObjects();
        }

        private void ReportError(string message)
        {
            Debug.LogError(message);
            OnRuntimeError?.Invoke(message);
        }

        public AudioClip ResolveSound(string soundType)
        {
            string key = string.IsNullOrWhiteSpace(soundType) ? "cast" : soundType.Trim().ToLowerInvariant();
            switch (key)
            {
                case "impact": return impactClip != null ? impactClip : castClip;
                case "explosion": return explosionClip != null ? explosionClip : impactClip;
                case "whoosh": return whooshClip != null ? whooshClip : castClip;
                case "magic": return magicClip != null ? magicClip : castClip;
                default: return castClip;
            }
        }
    }
}
