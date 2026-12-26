#if UNITY_EDITOR
using MagicWorld.Magic.Visuals;
using UnityEditor;
using UnityEngine;

namespace MagicWorld.EditorTools
{
    public static class CollapsingStarMeshBinderEditor
    {
        [MenuItem("MagicWorld/VFX/Bind CollapsingStar Blender Meshes")]
        public static void BindCollapsingStarMeshes()
        {
            SpellVfxLibrary lib = AssetDatabase.LoadAssetAtPath<SpellVfxLibrary>("Assets/_Project/Resources/SpellVfxLibrary.asset");
            if (lib == null)
            {
                Debug.LogError("[CollapsingStarMeshBinder] SpellVfxLibrary.asset não encontrado!");
                return;
            }

            // Ideia 4 (Estrela Fragmentada / Casca Rachada Estilo Dyson Sphere — ZERO bola sólida!)
            lib.starPlasmaCoreMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Dyson_ShellPlate.fbx");
            lib.starCoronalLoopsMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Dyson_GyroRing.fbx");
            lib.starMagneticCrownMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Dyson_CrackBeams.fbx");
            lib.dysonInnerStarMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Dyson_InnerStar.fbx");

            EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssets();

            Debug.Log(
                $"[CollapsingStarMeshBinder] Malhas Blender de DYSON SPHERE vinculadas! " +
                $"Plate={lib.starPlasmaCoreMesh != null} ({FmtBounds(lib.starPlasmaCoreMesh)}), " +
                $"GyroRing={lib.starCoronalLoopsMesh != null} ({FmtBounds(lib.starCoronalLoopsMesh)}), " +
                $"CrackBeams={lib.starMagneticCrownMesh != null} ({FmtBounds(lib.starMagneticCrownMesh)}), " +
                $"InnerStar={lib.dysonInnerStarMesh != null} ({FmtBounds(lib.dysonInnerStarMesh)})");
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
            Debug.LogWarning($"[CollapsingStarMeshBinder] Nenhuma malha encontrada em {assetPath}");
            return null;
        }
    }
}
#endif
