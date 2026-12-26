#if UNITY_EDITOR
using MagicWorld.Magic.Visuals;
using UnityEditor;
using UnityEngine;

namespace MagicWorld.EditorTools
{
    public static class QuadraMeshBinderEditor
    {
        [MenuItem("MagicWorld/VFX/Bind Quadra Blender Meshes")]
        public static void BindQuadraMeshes()
        {
            SpellVfxLibrary lib = AssetDatabase.LoadAssetAtPath<SpellVfxLibrary>("Assets/_Project/Resources/SpellVfxLibrary.asset");
            if (lib == null)
            {
                Debug.LogError("[QuadraMeshBinder] SpellVfxLibrary.asset não encontrado!");
                return;
            }

            lib.quadraCarcerCageMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Quadra_CarcerCage.fbx");
            lib.quadraCarcerShardMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Quadra_CarcerShard.fbx");
            lib.quadraCatenaShackleMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Quadra_CatenaShackle.fbx");
            lib.quadraVallumWallMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Quadra_VallumWall.fbx");

            EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssets();

            Debug.Log(
                $"[QuadraMeshBinder] Malhas Blender de QUADRA vinculadas! " +
                $"Carcer={lib.quadraCarcerCageMesh != null} ({FmtBounds(lib.quadraCarcerCageMesh)}), " +
                $"Shard={lib.quadraCarcerShardMesh != null} ({FmtBounds(lib.quadraCarcerShardMesh)}), " +
                $"Catena={lib.quadraCatenaShackleMesh != null} ({FmtBounds(lib.quadraCatenaShackleMesh)}), " +
                $"Vallum={lib.quadraVallumWallMesh != null} ({FmtBounds(lib.quadraVallumWallMesh)})");
        }

        private static string FmtBounds(Mesh m) => m != null ? $"size={m.bounds.size:F2}" : "null";

        private static Mesh LoadMeshFromFbx(string assetPath)
        {
            Object[] all = AssetDatabase.LoadAllAssetsAtPath(assetPath);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] is Mesh m)
                    return m;
            }
            Debug.LogWarning($"[QuadraMeshBinder] Nenhuma malha encontrada em {assetPath}");
            return null;
        }
    }
}
#endif
