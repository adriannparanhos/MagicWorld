using System.Collections.Generic;
using Fusion;
using MagicWorld.Magic.Core;
using UnityEngine;

namespace MagicWorld.World
{
    public enum SurfaceState : byte
    {
        Normal = 0,
        Wet = 1,
        Frozen = 2,
        Burning = 3,
        Muddy = 4,
        Molten = 5,
        Obsidian = 6
    }

    public sealed class SurfaceCellData
    {
        public Vector3Int CellCoord;
        public SurfaceState State;
        public float ExpireTime;
        public PlayerRef Owner;
    }

    /// <summary>
    /// Marca nuvens ambientais (Nebula / Venenum / Vapor) para dissipação por Ventus.
    /// </summary>
    public sealed class EnvironmentalCloudTag : MonoBehaviour
    {
        public float DissipateRate = 1f;

        public void PushAndDissipate(Vector3 windDir, float strength = 8f)
        {
            if (windDir.sqrMagnitude > 0.001f)
                transform.position += windDir.normalized * (strength * Time.deltaTime);
            transform.localScale = Vector3.MoveTowards(transform.localScale, Vector3.zero, Time.deltaTime * 2.5f * DissipateRate);
            if (transform.localScale.sqrMagnitude < 0.04f)
                Destroy(gameObject);
        }
    }

    /// <summary>
    /// Grade lógica de estados elementais de superfície desacoplada da malha 3D de voxels.
    /// </summary>
    public sealed class VoxelSurfaceStateManager : MonoBehaviour
    {
        public const float BurningDps = 6f;
        public const float MoltenDps = 14f;

        public static VoxelSurfaceStateManager Instance { get; private set; }

        private readonly Dictionary<Vector3Int, SurfaceCellData> _cells = new Dictionary<Vector3Int, SurfaceCellData>();

        public int LastVentusSpreadCount { get; private set; }

        public static VoxelSurfaceStateManager EnsureInstance()
        {
            if (Instance != null) return Instance;
            Instance = FindAnyObjectByType<VoxelSurfaceStateManager>();
            if (Instance != null) return Instance;
            GameObject go = new GameObject("VoxelSurfaceStateManager");
            Instance = go.AddComponent<VoxelSurfaceStateManager>();
            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public static Vector3Int WorldToCell(Vector3 worldPos)
        {
            return new Vector3Int(
                Mathf.FloorToInt(worldPos.x),
                Mathf.FloorToInt(worldPos.y),
                Mathf.FloorToInt(worldPos.z));
        }

        public SurfaceState GetSurfaceStateAt(Vector3 worldPos)
        {
            Vector3Int cell = WorldToCell(worldPos);
            if (_cells.TryGetValue(cell, out SurfaceCellData data))
            {
                if (Time.time < data.ExpireTime) return data.State;
                _cells.Remove(cell);
            }
            return SurfaceState.Normal;
        }

        public static bool IsReflectiveSurfaceAt(Vector3 worldPos, Collider hitCollider = null)
        {
            if (Instance != null && Instance.GetSurfaceStateAt(worldPos) == SurfaceState.Frozen)
                return true;

            if (hitCollider != null)
            {
                string n = hitCollider.gameObject.name;
                if (n.IndexOf("Crysta", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Frozen", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("IcePlatform", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        public void SetCellState(Vector3 worldPos, SurfaceState state, float durationSeconds, PlayerRef owner = default)
        {
            Vector3Int cell = WorldToCell(worldPos);
            if (state == SurfaceState.Normal || durationSeconds <= 0f)
            {
                _cells.Remove(cell);
                return;
            }

            _cells[cell] = new SurfaceCellData
            {
                CellCoord = cell,
                State = state,
                ExpireTime = Time.time + durationSeconds,
                Owner = owner
            };
        }

        public void ApplyElementToSurface(
            Vector3 worldPos,
            float radius,
            MagicElement element,
            PlayerRef caster,
            ElementalFusion fusion = ElementalFusion.None,
            Vector3 windDir = default)
        {
            ApplyElementToSurfaceLocal(worldPos, radius, element, fusion, windDir, caster);
        }

        public void ApplyElementToSurfaceLocal(
            Vector3 worldPos,
            float radius,
            MagicElement element,
            ElementalFusion fusion,
            Vector3 windDir,
            PlayerRef caster)
        {
            float clampedR = Mathf.Clamp(radius, 0.8f, 8.0f);
            int cellRad = Mathf.Clamp(Mathf.CeilToInt(clampedR), 1, 5);
            LastVentusSpreadCount = 0;

            if (element == MagicElement.Ventus)
            {
                Vector3 dir = windDir.sqrMagnitude > 0.01f ? windDir.normalized : Vector3.forward;
                Vector3Int step = new Vector3Int(Mathf.RoundToInt(dir.x), 0, Mathf.RoundToInt(dir.z));
                if (step == Vector3Int.zero) step = Vector3Int.forward;

                List<Vector3Int> toIgnite = new List<Vector3Int>();
                foreach (var kvp in _cells)
                {
                    if (kvp.Value.State != SurfaceState.Burning || Time.time >= kvp.Value.ExpireTime) continue;
                    Vector3 cellWorld = new Vector3(kvp.Key.x + 0.5f, kvp.Key.y + 0.5f, kvp.Key.z + 0.5f);
                    if ((cellWorld - worldPos).sqrMagnitude <= clampedR * clampedR)
                    {
                        toIgnite.Add(kvp.Key + step);
                    }
                }
                for (int i = 0; i < toIgnite.Count; i++)
                {
                    Vector3Int target = toIgnite[i];
                    _cells[target] = new SurfaceCellData
                    {
                        CellCoord = target,
                        State = SurfaceState.Burning,
                        ExpireTime = Time.time + 7f,
                        Owner = caster
                    };
                    LastVentusSpreadCount++;
                }
                return;
            }

            SurfaceState targetState = SurfaceState.Normal;
            float duration = 8f;
            if (fusion == ElementalFusion.Glacies) { targetState = SurfaceState.Frozen; duration = 14f; }
            else if (fusion == ElementalFusion.Vulcan) { targetState = SurfaceState.Molten; duration = 6f; }
            else if (element == MagicElement.Ignis) { targetState = SurfaceState.Burning; duration = 7f; }
            else if (element == MagicElement.Aqua) { targetState = SurfaceState.Wet; duration = 10f; }

            if (targetState == SurfaceState.Normal) return;

            for (int dx = -cellRad; dx <= cellRad; dx++)
            {
                for (int dz = -cellRad; dz <= cellRad; dz++)
                {
                    if (dx * dx + dz * dz > cellRad * cellRad) continue;
                    Vector3 sample = worldPos + new Vector3(dx, 0f, dz);
                    SurfaceState cur = GetSurfaceStateAt(sample);
                    SurfaceState resolved = targetState;
                    if (targetState == SurfaceState.Burning && cur == SurfaceState.Frozen) resolved = SurfaceState.Wet;
                    else if (targetState == SurfaceState.Wet && cur == SurfaceState.Molten) resolved = SurfaceState.Obsidian;
                    SetCellState(sample, resolved, duration, caster);
                }
            }
        }
    }
}
