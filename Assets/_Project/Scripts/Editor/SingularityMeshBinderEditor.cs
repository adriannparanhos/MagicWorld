#if UNITY_EDITOR
using MagicWorld.Magic.Visuals;
using UnityEditor;
using UnityEngine;

namespace MagicWorld.EditorTools
{
    public static class SingularityMeshBinderEditor
    {
        [MenuItem("MagicWorld/VFX/Bind Singularity Blender Meshes")]
        public static void BindSingularityMeshes()
        {
            SpellVfxLibrary lib = AssetDatabase.LoadAssetAtPath<SpellVfxLibrary>("Assets/_Project/Resources/SpellVfxLibrary.asset");
            if (lib == null)
            {
                Debug.LogError("[SingularityMeshBinder] SpellVfxLibrary.asset não encontrado em Assets/_Project/Resources/SpellVfxLibrary.asset!");
                return;
            }

            lib.singularityCoreMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Singularity_Core.fbx");
            lib.singularityAccretionDiskMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Singularity_AccretionDisk.fbx");
            lib.singularityLensedHaloMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Singularity_LensedHalo.fbx");
            lib.singularityPolarJetsMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Singularity_PolarJets.fbx");
            lib.singularityPhotonCageMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Singularity_PhotonCage.fbx");

            EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssets();

            Debug.Log($"[SingularityMeshBinder] Malhas Blender do Buraco Negro vinculadas! Core={lib.singularityCoreMesh != null} ({FmtBounds(lib.singularityCoreMesh)}), Disk={lib.singularityAccretionDiskMesh != null} ({FmtBounds(lib.singularityAccretionDiskMesh)}), Halo={lib.singularityLensedHaloMesh != null} ({FmtBounds(lib.singularityLensedHaloMesh)}), Jets={lib.singularityPolarJetsMesh != null} ({FmtBounds(lib.singularityPolarJetsMesh)}), Cage={lib.singularityPhotonCageMesh != null} ({FmtBounds(lib.singularityPhotonCageMesh)})");
        }

        private static string FmtBounds(Mesh m) => m != null ? m.bounds.size.ToString("F2") : "null";

        private static Mesh LoadMeshFromFbx(string assetPath)
        {
            Object[] all = AssetDatabase.LoadAllAssetsAtPath(assetPath);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] is Mesh m)
                    return m;
            }
            Debug.LogWarning($"[SingularityMeshBinder] Nenhuma malha encontrada em {assetPath}");
            return null;
        }
    }
}
#endif
