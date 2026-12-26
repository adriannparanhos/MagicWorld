#if UNITY_EDITOR
using MagicWorld.Magic.Visuals;
using UnityEditor;
using UnityEngine;

namespace MagicWorld.EditorTools
{
    public static class CadoMeshBinderEditor
    {
        [MenuItem("MagicWorld/VFX/Bind Cado Blender Meshes")]
        public static void BindCadoMeshes()
        {
            SpellVfxLibrary lib = AssetDatabase.LoadAssetAtPath<SpellVfxLibrary>("Assets/_Project/Resources/SpellVfxLibrary.asset");
            if (lib == null)
            {
                Debug.LogError("[CadoMeshBinder] SpellVfxLibrary.asset não encontrado em Assets/_Project/Resources/SpellVfxLibrary.asset!");
                return;
            }

            lib.cadoCelestialSwordMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Cado_CelestialSword.fbx");
            lib.cadoFloatingMountainMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Cado_FloatingMountain.fbx");
            lib.cadoMagmaMeteorMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Cado_MagmaMeteor.fbx");
            lib.cadoGiantIcebergMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Cado_GiantIceberg.fbx");
            lib.cadoCrystalCathedralMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Cado_CrystalCathedral.fbx");
            lib.cadoCrystalCastleMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Cado_CrystalCastle.fbx");
            lib.cadoTitanicLightningMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Cado_TitanicLightning.fbx");
            lib.cadoCrescentEclipseMoonMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Cado_CrescentEclipseMoon.fbx");
            lib.doomSkyRiftMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Doom_SkyRiftEye.fbx");

            EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssets();

            Debug.Log(
                $"[CadoMeshBinder] Malhas Blender de CADO/Eruption vinculadas! " +
                $"Sword={lib.cadoCelestialSwordMesh != null} ({FmtBounds(lib.cadoCelestialSwordMesh)}), " +
                $"Mountain={lib.cadoFloatingMountainMesh != null} ({FmtBounds(lib.cadoFloatingMountainMesh)}), " +
                $"Meteor={lib.cadoMagmaMeteorMesh != null} ({FmtBounds(lib.cadoMagmaMeteorMesh)}), " +
                $"Iceberg={lib.cadoGiantIcebergMesh != null} ({FmtBounds(lib.cadoGiantIcebergMesh)}), " +
                $"Cathedral={lib.cadoCrystalCathedralMesh != null} ({FmtBounds(lib.cadoCrystalCathedralMesh)}), " +
                $"Castle={lib.cadoCrystalCastleMesh != null} ({FmtBounds(lib.cadoCrystalCastleMesh)}), " +
                $"Lightning={lib.cadoTitanicLightningMesh != null} ({FmtBounds(lib.cadoTitanicLightningMesh)}), " +
                $"CrescentMoon={lib.cadoCrescentEclipseMoonMesh != null} ({FmtBounds(lib.cadoCrescentEclipseMoonMesh)}), " +
                $"DoomSkyRift={lib.doomSkyRiftMesh != null} ({FmtBounds(lib.doomSkyRiftMesh)})");
        }

        private static string FmtBounds(Mesh m) => m != null ? $"size={m.bounds.size:F2}, min={m.bounds.min:F2}, max={m.bounds.max:F2}" : "null";

        private static Mesh LoadMeshFromFbx(string assetPath)
        {
            Object[] all = AssetDatabase.LoadAllAssetsAtPath(assetPath);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] is Mesh m)
                    return m;
            }
            Debug.LogWarning($"[CadoMeshBinder] Nenhuma malha encontrada em {assetPath}");
            return null;
        }
    }
}
#endif
