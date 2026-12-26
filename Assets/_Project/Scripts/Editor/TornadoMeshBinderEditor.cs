#if UNITY_EDITOR
using MagicWorld.Magic.Visuals;
using UnityEditor;
using UnityEngine;

namespace MagicWorld.EditorTools
{
    public static class TornadoMeshBinderEditor
    {
        [MenuItem("MagicWorld/VFX/Bind Tornado Blender Meshes")]
        public static void BindTornadoMeshes()
        {
            SpellVfxLibrary lib = AssetDatabase.LoadAssetAtPath<SpellVfxLibrary>("Assets/_Project/Resources/SpellVfxLibrary.asset");
            if (lib == null)
            {
                Debug.LogError("[TornadoMeshBinder] SpellVfxLibrary.asset não encontrado em Assets/_Project/Resources/SpellVfxLibrary.asset!");
                return;
            }

            lib.tornadoCoreMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Tornado_Core.fbx");
            lib.tornadoOuterSwirlMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Tornado_OuterSwirl.fbx");
            lib.tornadoRibbonsMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Tornado_Ribbons.fbx");
            lib.tornadoBaseCloudMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Tornado_BaseCloud.fbx");
            lib.tornadoUpperCloudMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Tornado_UpperCloud.fbx");

            EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssets();

            Debug.Log($"[TornadoMeshBinder] Malhas Blender do Tornado vinculadas com sucesso! Core={lib.tornadoCoreMesh != null}, Outer={lib.tornadoOuterSwirlMesh != null}, Ribbons={lib.tornadoRibbonsMesh != null}, Base={lib.tornadoBaseCloudMesh != null}, Upper={lib.tornadoUpperCloudMesh != null}");
        }

        private static Mesh LoadMeshFromFbx(string assetPath)
        {
            Object[] all = AssetDatabase.LoadAllAssetsAtPath(assetPath);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] is Mesh m)
                    return m;
            }
            Debug.LogWarning($"[TornadoMeshBinder] Nenhuma malha encontrada em {assetPath}");
            return null;
        }
    }
}
#endif
