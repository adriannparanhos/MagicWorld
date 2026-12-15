using Fusion;
using MagicWorld.Magic.Core;
using MagicWorld.VoxelWorld;
using MagicWorld.World;
using UnityEngine;

namespace MagicWorld.Networking
{
    /// <summary>
    /// Sincroniza a destruição de terreno Voxel em GameMode.Shared (qualquer jogador pode destruir):
    /// - Terreno usa FIXED_WORLD_SEED (42069) determinístico em todos os clientes.
    /// - RPC_ApplyExplosion usa [Rpc(RpcSources.All, RpcTargets.All)] para crateras simultâneas em todas as telas.
    /// </summary>
    public sealed class VoxelNetworkManager : NetworkBehaviour
    {
        public static VoxelNetworkManager Instance { get; private set; }

        [Networked] public int WorldSeed { get; set; }

        public override void Spawned()
        {
            Instance = this;
            if (HasStateAuthority)
            {
                WorldSeed = VoxelWorldManager.FIXED_WORLD_SEED;
            }

            if (VoxelWorldManager.Instance != null && !VoxelWorldManager.Instance.IsWorldReady)
            {
                VoxelWorldManager.Instance.GenerateWorldWithSeed(VoxelWorldManager.FIXED_WORLD_SEED);
            }
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (Instance == this) Instance = null;
        }

        public void InitializeSeedOnHost(int seed)
        {
            if (HasStateAuthority)
                WorldSeed = VoxelWorldManager.FIXED_WORLD_SEED;
        }

        /// <summary>
        /// Qualquer jogador (Shared Mode) pode solicitar explosão/cratera no terreno sincronizada em todos os clientes.
        /// </summary>
        public int RequestExplodeRadius(Vector3 center, float radius, float debrisChance = 0.35f)
        {
            if (Object != null && Object.IsValid && Runner != null && Runner.IsRunning)
            {
                RPC_ApplyExplosion(center, radius, debrisChance);
                return 1;
            }

            VoxelWorldManager.Instance?.ExplodeRadiusLocal(center, radius, debrisChance);
            return 1;
        }

        public bool RequestDestroyBlockAt(Vector3 worldPos)
        {
            if (Object != null && Object.IsValid && Runner != null && Runner.IsRunning)
            {
                RPC_ApplyDestroyBlock(worldPos);
                return true;
            }

            return VoxelWorldManager.Instance != null && VoxelWorldManager.Instance.DestroyBlockAtLocal(worldPos);
        }

        [Rpc(RpcSources.All, RpcTargets.All)]
        public void RPC_ApplyExplosion(Vector3 position, float radius, float debrisChance = 0.35f)
        {
            if (VoxelWorldManager.Instance != null)
            {
                VoxelWorldManager.Instance.ExplodeRadiusLocal(position, radius, debrisChance);
            }
        }

        [Rpc(RpcSources.All, RpcTargets.All)]
        public void RPC_ApplyDestroyBlock(Vector3 worldPos)
        {
            if (VoxelWorldManager.Instance != null)
            {
                VoxelWorldManager.Instance.DestroyBlockAtLocal(worldPos);
            }
        }

        /// <summary>
        /// Sincroniza reações químicas de superfície (VoxelSurfaceStateManager) entre todos os clientes no GameMode.Shared.
        /// </summary>
        public void RequestApplyElementToSurface(Vector3 worldPos, float radius, byte elementByte, byte fusionByte, Vector3 windDir, PlayerRef caster)
        {
            if (Object != null && Object.IsValid && Runner != null && Runner.IsRunning)
            {
                RPC_ApplyElementToSurface(worldPos, radius, elementByte, fusionByte, windDir, caster);
                return;
            }

            VoxelSurfaceStateManager.EnsureInstance().ApplyElementToSurfaceLocal(
                worldPos, radius, (MagicElement)elementByte, (ElementalFusion)fusionByte, windDir, caster);
        }

        [Rpc(RpcSources.All, RpcTargets.All)]
        public void RPC_ApplyElementToSurface(Vector3 worldPos, float radius, byte elementByte, byte fusionByte, Vector3 windDir, PlayerRef caster)
        {
            VoxelSurfaceStateManager.EnsureInstance().ApplyElementToSurfaceLocal(
                worldPos, radius, (MagicElement)elementByte, (ElementalFusion)fusionByte, windDir, caster);
        }
    }
}
