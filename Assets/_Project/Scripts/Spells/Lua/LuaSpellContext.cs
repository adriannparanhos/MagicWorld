using System;
using System.Collections.Generic;
using MagicWorld.Audio;
using MagicWorld.Combat;
using MagicWorld.Core;
using MoonSharp.Interpreter;
using UnityEngine;

namespace MagicWorld.Spells.Lua
{
    /// <summary>
    /// Exposes the safe MagicSandboxAPI (caster, world, combat) to a single Lua spell instance.
    /// Enforces all PvP budgets, team rules (no Friendly Fire), object caps, and auto-cleanup.
    /// </summary>
    public sealed class LuaSpellContext
    {
        private readonly Script _script;
        private readonly LuaSpellBlueprint _blueprint;
        private readonly CombatantIdentity _casterIdentity;
        private readonly LuaSpellRuntime _runtime;
        private readonly Action<int, Vector3, string> _onObjectHit;

        private readonly Dictionary<int, GameObject> _spawnedObjects = new Dictionary<int, GameObject>();
        private int _nextObjectId = 1;
        private float _damageSpent;
        private float _healSpent;

        public LuaSpellContext(
            Script script,
            LuaSpellBlueprint blueprint,
            CombatantIdentity casterIdentity,
            Vector3 origin,
            Vector3 direction,
            Vector3 aimPoint,
            LuaSpellRuntime runtime,
            Action<int, Vector3, string> onObjectHit)
        {
            _script = script;
            _blueprint = blueprint;
            _casterIdentity = casterIdentity;
            _runtime = runtime;
            _onObjectHit = onObjectHit;

            BindGlobals(origin, direction, aimPoint);
        }

        private void BindGlobals(Vector3 origin, Vector3 dir, Vector3 aimPoint)
        {
            // 1. caster table
            Table casterTable = new Table(_script);
            casterTable["x"] = origin.x;
            casterTable["y"] = origin.y;
            casterTable["z"] = origin.z;
            casterTable["dirX"] = dir.x;
            casterTable["dirY"] = dir.y;
            casterTable["dirZ"] = dir.z;
            casterTable["aimX"] = aimPoint.x;
            casterTable["aimY"] = aimPoint.y;
            casterTable["aimZ"] = aimPoint.z;
            _script.Globals["caster"] = casterTable;

            // 2. world table
            Table worldTable = new Table(_script);
            worldTable["spawn"] = (Func<string, double, double, double, double, double, double, string, bool, bool, int>)WorldSpawn;
            worldTable["setVelocity"] = (Action<int, double, double, double>)WorldSetVelocity;
            worldTable["addForce"] = (Action<int, double, double, double>)WorldAddForce;
            worldTable["setPosition"] = (Action<int, double, double, double>)WorldSetPosition;
            worldTable["getPosition"] = (Func<int, DynValue>)WorldGetPosition;
            worldTable["setScale"] = (Action<int, double, double, double>)WorldSetScale;
            worldTable["rotate"] = (Action<int, double, double, double>)WorldRotate;
            worldTable["destroy"] = (Action<int>)WorldDestroy;
            worldTable["attachVfx"] = (Action<int, string, string>)WorldAttachVfx;
            worldTable["playSound"] = (Action<string, double, double, double>)WorldPlaySound;
            _script.Globals["world"] = worldTable;

            // 3. combat table
            Table combatTable = new Table(_script);
            combatTable["getEnemiesInRadius"] = (Func<double, double, double, double, Table>)CombatGetEnemiesInRadius;
            combatTable["damage"] = (Action<string, double, double, double, double>)CombatDamage;
            combatTable["damageArea"] = (Action<double, double, double, double, double>)CombatDamageArea;
            combatTable["pullOrPush"] = (Action<string, double, double, double>)CombatPullOrPush;
            combatTable["scaleTarget"] = (Action<string, double, double>)CombatScaleTarget;
            combatTable["teleportCaster"] = (Action<double, double, double>)CombatTeleportCaster;
            combatTable["swapWithTarget"] = (Action<string>)CombatSwapWithTarget;
            combatTable["healCaster"] = (Action<double>)CombatHealCaster;
            _script.Globals["combat"] = combatTable;
        }

        // --- WORLD API ---

        private int WorldSpawn(
            string shape,
            double x, double y, double z,
            double sx, double sy, double sz,
            string hexColor,
            bool useGravity,
            bool isSolid)
        {
            CleanupDestroyedReferences();
            if (_spawnedObjects.Count >= SpellBudgetValidator.MaxObjectsPerSpell)
            {
                return -1;
            }

            Vector3 pos = ClampWorldPosition(new Vector3((float)x, (float)y, (float)z));
            Vector3 scale = new Vector3(
                Mathf.Clamp((float)sx, SpellBudgetValidator.MinScale, SpellBudgetValidator.MaxScale),
                Mathf.Clamp((float)sy, SpellBudgetValidator.MinScale, SpellBudgetValidator.MaxScale),
                Mathf.Clamp((float)sz, SpellBudgetValidator.MinScale, SpellBudgetValidator.MaxScale));

            Color color = ParseColor(hexColor);
            GameObject go = ProceduralShapeFactory.CreateShape(
                shape, pos, scale, color, useGravity, isSolid, _runtime.BaseUrpMaterial);

            int id = _nextObjectId++;
            go.name = $"LuaObj_{_blueprint.spellName}_{id}";

            LuaSpawnedObjectRelay relay = go.AddComponent<LuaSpawnedObjectRelay>();
            relay.Initialize(id, _casterIdentity, _onObjectHit);

            _spawnedObjects[id] = go;
            return id;
        }

        private void WorldSetVelocity(int objId, double vx, double vy, double vz)
        {
            if (!TryGetObject(objId, out GameObject go)) return;
            Rigidbody rb = go.GetComponent<Rigidbody>();
            if (rb == null) return;

            rb.isKinematic = false;
            rb.linearVelocity = Vector3.ClampMagnitude(new Vector3((float)vx, (float)vy, (float)vz), SpellBudgetValidator.MaxVelocity);
        }

        private void WorldAddForce(int objId, double fx, double fy, double fz)
        {
            if (!TryGetObject(objId, out GameObject go)) return;
            Rigidbody rb = go.GetComponent<Rigidbody>();
            if (rb == null) return;

            rb.isKinematic = false;
            rb.AddForce(Vector3.ClampMagnitude(new Vector3((float)fx, (float)fy, (float)fz), SpellBudgetValidator.MaxVelocity), ForceMode.Impulse);
        }

        private void WorldSetPosition(int objId, double x, double y, double z)
        {
            if (!TryGetObject(objId, out GameObject go)) return;
            go.transform.position = ClampWorldPosition(new Vector3((float)x, (float)y, (float)z));
        }

        private DynValue WorldGetPosition(int objId)
        {
            if (!TryGetObject(objId, out GameObject go))
            {
                return DynValue.NewTuple(DynValue.NewNumber(0), DynValue.NewNumber(0), DynValue.NewNumber(0));
            }

            Vector3 p = go.transform.position;
            return DynValue.NewTuple(DynValue.NewNumber(p.x), DynValue.NewNumber(p.y), DynValue.NewNumber(p.z));
        }

        private void WorldSetScale(int objId, double sx, double sy, double sz)
        {
            if (!TryGetObject(objId, out GameObject go)) return;
            go.transform.localScale = new Vector3(
                Mathf.Clamp((float)sx, SpellBudgetValidator.MinScale, SpellBudgetValidator.MaxScale),
                Mathf.Clamp((float)sy, SpellBudgetValidator.MinScale, SpellBudgetValidator.MaxScale),
                Mathf.Clamp((float)sz, SpellBudgetValidator.MinScale, SpellBudgetValidator.MaxScale));
        }

        private void WorldRotate(int objId, double rx, double ry, double rz)
        {
            if (!TryGetObject(objId, out GameObject go)) return;
            go.transform.Rotate((float)rx, (float)ry, (float)rz, Space.Self);
        }

        private void WorldDestroy(int objId)
        {
            if (_spawnedObjects.TryGetValue(objId, out GameObject go))
            {
                if (go != null) UnityEngine.Object.Destroy(go);
                _spawnedObjects.Remove(objId);
            }
        }

        private void WorldAttachVfx(int objId, string vfxType, string hexColor)
        {
            if (!TryGetObject(objId, out GameObject go)) return;
            ProceduralShapeFactory.AttachProceduralVfx(go, vfxType, ParseColor(hexColor));
        }

        private void WorldPlaySound(string soundType, double x, double y, double z)
        {
            AudioClip clip = _runtime.ResolveSound(soundType);
            if (clip != null)
            {
                AudioController.PlayClip3D(clip, new Vector3((float)x, (float)y, (float)z), 0.85f);
            }
        }

        // --- COMBAT API ---

        private Table CombatGetEnemiesInRadius(double x, double y, double z, double radius)
        {
            Table result = new Table(_script);
            Vector3 center = new Vector3((float)x, (float)y, (float)z);
            float clampedRadius = Mathf.Clamp((float)radius, 0.5f, SpellBudgetValidator.MaxAreaRadius);
            float sqrRadius = clampedRadius * clampedRadius;

            TeamId myTeam = _casterIdentity != null ? _casterIdentity.TeamId : TeamId.None;
            CombatantIdentity[] combatants = UnityEngine.Object.FindObjectsByType<CombatantIdentity>();

            int luaIndex = 1;
            for (int i = 0; i < combatants.Length; i++)
            {
                CombatantIdentity c = combatants[i];
                if (c == null || c == _casterIdentity) continue;
                if (myTeam != TeamId.None && c.TeamId == myTeam) continue;

                IHealthProvider hp = c.GetComponent<IHealthProvider>();
                if (hp != null && hp.IsDead) continue;

                Vector3 pos = c.transform.position;
                float sqrDist = (pos - center).sqrMagnitude;
                if (sqrDist <= sqrRadius)
                {
                    Table entry = new Table(_script);
                    entry["id"] = c.PlayerId;
                    entry["x"] = pos.x;
                    entry["y"] = pos.y;
                    entry["z"] = pos.z;
                    entry["dist"] = Mathf.Sqrt(sqrDist);
                    result[luaIndex++] = entry;
                }
            }

            return result;
        }

        private void CombatDamage(string targetId, double amount, double hitX, double hitY, double hitZ)
        {
            if (string.IsNullOrEmpty(targetId) || amount <= 0) return;

            float allowed = ConsumeDamageBudget((float)amount);
            if (allowed <= 0f) return;

            CombatantIdentity target = FindEnemyById(targetId);
            if (target == null) return;

            IDamageable damageable = target.GetComponent<IDamageable>();
            if (damageable == null) return;

            string attackerId = _casterIdentity != null ? _casterIdentity.PlayerId : string.Empty;
            TeamId attackerTeam = _casterIdentity != null ? _casterIdentity.TeamId : TeamId.None;
            Vector3 hitPoint = new Vector3((float)hitX, (float)hitY, (float)hitZ);

            damageable.TakeDamage(new DamageContext(attackerId, attackerTeam, allowed, hitPoint, _blueprint.normalizedPhrase));
        }

        private void CombatDamageArea(double x, double y, double z, double radius, double amount)
        {
            if (amount <= 0) return;

            Vector3 center = new Vector3((float)x, (float)y, (float)z);
            float clampedRadius = Mathf.Clamp((float)radius, 0.5f, SpellBudgetValidator.MaxAreaRadius);
            float sqrRadius = clampedRadius * clampedRadius;

            TeamId myTeam = _casterIdentity != null ? _casterIdentity.TeamId : TeamId.None;
            string attackerId = _casterIdentity != null ? _casterIdentity.PlayerId : string.Empty;
            CombatantIdentity[] combatants = UnityEngine.Object.FindObjectsByType<CombatantIdentity>();

            for (int i = 0; i < combatants.Length; i++)
            {
                CombatantIdentity c = combatants[i];
                if (c == null || c == _casterIdentity) continue;
                if (myTeam != TeamId.None && c.TeamId == myTeam) continue;

                if ((c.transform.position - center).sqrMagnitude <= sqrRadius)
                {
                    float allowed = ConsumeDamageBudget((float)amount);
                    if (allowed <= 0f) break;

                    IDamageable dmg = c.GetComponent<IDamageable>();
                    if (dmg != null)
                    {
                        dmg.TakeDamage(new DamageContext(attackerId, myTeam, allowed, c.transform.position + Vector3.up, _blueprint.normalizedPhrase));
                    }
                }
            }
        }

        private void CombatPullOrPush(string targetId, double fx, double fy, double fz)
        {
            CombatantIdentity target = FindEnemyById(targetId);
            if (target == null) return;

            PhysicsImpulseReceiver receiver = target.GetComponent<PhysicsImpulseReceiver>();
            if (receiver != null)
            {
                Vector3 impulse = Vector3.ClampMagnitude(new Vector3((float)fx, (float)fy, (float)fz), SpellBudgetValidator.MaxImpulse);
                receiver.AddImpulse(impulse);
            }
        }

        private void CombatScaleTarget(string targetId, double multiplier, double duration)
        {
            CombatantIdentity target = FindEnemyById(targetId);
            if (target == null) return;

            PhysicsImpulseReceiver receiver = target.GetComponent<PhysicsImpulseReceiver>();
            if (receiver != null)
            {
                receiver.ApplyTemporaryScale((float)multiplier, (float)duration);
            }
        }

        private void CombatTeleportCaster(double x, double y, double z)
        {
            if (_casterIdentity == null) return;
            Vector3 targetPos = ClampWorldPosition(new Vector3((float)x, Mathf.Max(0.05f, (float)y), (float)z));

            // Basic obstruction check at head height
            if (Physics.CheckSphere(targetPos + Vector3.up * 1.1f, 0.35f, ~0, QueryTriggerInteraction.Ignore))
            {
                targetPos.y += 1.0f;
            }

            SafeTeleport(_casterIdentity.gameObject, targetPos);
        }

        private void CombatSwapWithTarget(string targetId)
        {
            if (_casterIdentity == null) return;
            CombatantIdentity target = FindEnemyById(targetId);
            if (target == null) return;

            Vector3 casterPos = _casterIdentity.transform.position;
            Vector3 targetPos = target.transform.position;

            SafeTeleport(_casterIdentity.gameObject, new Vector3(targetPos.x, Mathf.Max(0.05f, targetPos.y - 0.5f), targetPos.z));
            SafeTeleport(target.gameObject, new Vector3(casterPos.x, Mathf.Max(1.0f, casterPos.y + 0.5f), casterPos.z));
        }

        private void CombatHealCaster(double amount)
        {
            if (_casterIdentity == null || amount <= 0) return;

            float remaining = Mathf.Max(0f, SpellBudgetValidator.MaxTotalHealBudget - _healSpent);
            float allowed = Mathf.Min((float)amount, remaining);
            if (allowed <= 0f) return;

            _healSpent += allowed;
            HealthComponent hp = _casterIdentity.GetComponent<HealthComponent>();
            if (hp != null)
            {
                hp.Heal(allowed);
            }
        }

        // --- CLEANUP & HELPERS ---

        public void DestroyAllSpawnedObjects()
        {
            foreach (KeyValuePair<int, GameObject> kvp in _spawnedObjects)
            {
                if (kvp.Value != null)
                {
                    UnityEngine.Object.Destroy(kvp.Value);
                }
            }
            _spawnedObjects.Clear();
        }

        private float ConsumeDamageBudget(float requested)
        {
            float singleClamped = Mathf.Clamp(requested, 0f, SpellBudgetValidator.MaxSingleDamage);
            float remaining = Mathf.Max(0f, SpellBudgetValidator.MaxTotalDamageBudget - _damageSpent);
            float allowed = Mathf.Min(singleClamped, remaining);
            _damageSpent += allowed;
            return allowed;
        }

        private CombatantIdentity FindEnemyById(string targetId)
        {
            if (string.IsNullOrEmpty(targetId)) return null;
            TeamId myTeam = _casterIdentity != null ? _casterIdentity.TeamId : TeamId.None;
            CombatantIdentity[] combatants = UnityEngine.Object.FindObjectsByType<CombatantIdentity>();

            for (int i = 0; i < combatants.Length; i++)
            {
                CombatantIdentity c = combatants[i];
                if (c == null || c == _casterIdentity) continue;
                if (myTeam != TeamId.None && c.TeamId == myTeam) continue;
                if (string.Equals(c.PlayerId, targetId, StringComparison.Ordinal))
                {
                    return c;
                }
            }

            return null;
        }

        private static void SafeTeleport(GameObject go, Vector3 pos)
        {
            CharacterController cc = go.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            go.transform.position = pos;
            if (cc != null) cc.enabled = true;
        }

        private bool TryGetObject(int objId, out GameObject go)
        {
            if (_spawnedObjects.TryGetValue(objId, out go) && go != null)
            {
                return true;
            }
            go = null;
            return false;
        }

        private void CleanupDestroyedReferences()
        {
            var deadIds = new List<int>();
            foreach (KeyValuePair<int, GameObject> kvp in _spawnedObjects)
            {
                if (kvp.Value == null) deadIds.Add(kvp.Key);
            }
            for (int i = 0; i < deadIds.Count; i++)
            {
                _spawnedObjects.Remove(deadIds[i]);
            }
        }

        private static Vector3 ClampWorldPosition(Vector3 pos)
        {
            return new Vector3(
                Mathf.Clamp(pos.x, -19.5f, 19.5f),
                Mathf.Clamp(pos.y, 0.05f, 30f),
                Mathf.Clamp(pos.z, -19.5f, 19.5f));
        }

        private static Color ParseColor(string hexColor)
        {
            if (!string.IsNullOrWhiteSpace(hexColor) && ColorUtility.TryParseHtmlString(hexColor.Trim(), out Color parsed))
            {
                return parsed;
            }
            return new Color(0.45f, 0.75f, 1f, 1f);
        }
    }
}
