#if UNITY_EDITOR
using MagicWorld.Magic.Visuals;
using UnityEditor;
using UnityEngine;

namespace MagicWorld.EditorTools
{
    public static class StormMeshBinderEditor
    {
        [MenuItem("MagicWorld/VFX/Bind Storm Blender Meshes")]
        public static void BindStormMeshes()
        {
            SpellVfxLibrary lib = AssetDatabase.LoadAssetAtPath<SpellVfxLibrary>("Assets/_Project/Resources/SpellVfxLibrary.asset");
            if (lib == null)
            {
                Debug.LogError("[StormMeshBinder] SpellVfxLibrary.asset não encontrado!");
                return;
            }

            // Mantém as 4 malhas do Astrolábio (Ideia 3) intactas + vincula as 2 malhas da Expansão de Domínio (Ideia 2)!
            lib.astrolabeOuterRingMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Astrolabe_OuterRing.fbx");
            lib.astrolabeMidRingMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Astrolabe_MidRing.fbx");
            lib.astrolabeInnerRingMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Astrolabe_InnerRing.fbx");
            lib.astrolabeCoreMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Astrolabe_Core.fbx");
            lib.domainSanctuaryPillarMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Domain_SanctuaryPillar.fbx");
            lib.domainBarrierVeilMesh = LoadMeshFromFbx("Assets/_Project/Models/VFX/SM_VFX_Domain_BarrierVeil.fbx");

            EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssets();

            Debug.Log(
                $"[StormMeshBinder] Malhas Blender de STORM vinculadas! " +
                $"DomainPillar={lib.domainSanctuaryPillarMesh != null} ({FmtBounds(lib.domainSanctuaryPillarMesh)}), " +
                $"DomainVeil={lib.domainBarrierVeilMesh != null} ({FmtBounds(lib.domainBarrierVeilMesh)}), " +
                $"Astrolabe={lib.astrolabeOuterRingMesh != null}/{lib.astrolabeMidRingMesh != null}/{lib.astrolabeInnerRingMesh != null}/{lib.astrolabeCoreMesh != null}");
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
            Debug.LogWarning($"[StormMeshBinder] Nenhuma malha encontrada em {assetPath}");
            return null;
        }
    }
}
#endif
