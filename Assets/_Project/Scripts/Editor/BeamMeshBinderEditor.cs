#if UNITY_EDITOR
using MagicWorld.Magic.Visuals;
using UnityEditor;
using UnityEngine;

namespace MagicWorld.EditorTools
{
    public static class BeamMeshBinderEditor
    {
        [MenuItem("MagicWorld/VFX/Bind Beam Blender Meshes")]
        public static void BindBeamMeshes()
        {
            SpellVfxLibrary lib = AssetDatabase.LoadAssetAtPath<SpellVfxLibrary>("Assets/_Project/Resources/SpellVfxLibrary.asset");
            if (lib == null)
            {
                Debug.LogError("[BeamMeshBinder] SpellVfxLibrary.asset não encontrado em Assets/_Project/Resources/SpellVfxLibrary.asset!");
                return;
            }

            lib.beamCoreMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Beam_Core.fbx");
            lib.beamOuterSheathMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Beam_OuterSheath.fbx");
            lib.beamHelixRibbonsMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Beam_HelixRibbons.fbx");
            lib.beamImpactCrownMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Beam_ImpactCrown.fbx");
            lib.beamAccelRingMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Beam_AccelRing.fbx");

            EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssets();

            Debug.Log($"[BeamMeshBinder] Malhas Blender do Beam vinculadas! Core={lib.beamCoreMesh != null} ({FmtBounds(lib.beamCoreMesh)}), Sheath={lib.beamOuterSheathMesh != null} ({FmtBounds(lib.beamOuterSheathMesh)}), Ribbons={lib.beamHelixRibbonsMesh != null} ({FmtBounds(lib.beamHelixRibbonsMesh)}), Crown={lib.beamImpactCrownMesh != null} ({FmtBounds(lib.beamImpactCrownMesh)}), Ring={lib.beamAccelRingMesh != null} ({FmtBounds(lib.beamAccelRingMesh)})");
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
            Debug.LogWarning($"[BeamMeshBinder] Nenhuma malha encontrada em {assetPath}");
            return null;
        }
    }
}
#endif
