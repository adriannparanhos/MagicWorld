#if UNITY_EDITOR
using System.IO;
using Fusion;
using Fusion.Editor;
using Fusion.Photon.Realtime;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Magic.Execution;
using MagicWorld.Magic.Visuals;
using MagicWorld.Networking;
using MagicWorld.WitchHatMagic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MagicWorld.EditorTools
{
    public static class FusionProjectSetup
    {
        private const string FusionAppId = "1aba6706-4778-4222-a894-c16353581da5";
        private const string PrefabDir = "Assets/_Project/Resources/Fusion";

        [MenuItem("MagicWorld/Setup Photon Fusion 2")]
        public static void RunFullSetup()
        {
            // 1. Garantir Layer dedicada SpellCollider (Layer 10)
            EnsureSpellColliderLayer();

            // 2. Configurar PhotonAppSettings com AppIdFusion
            FusionGlobalScriptableObjectUtils.EnsureAssetExists<PhotonAppSettings>();
            PhotonAppSettings appSettings = PhotonAppSettings.Global;
            if (appSettings != null)
            {
                appSettings.AppSettings.AppIdFusion = FusionAppId;
                EditorUtility.SetDirty(appSettings);
                Debug.Log($"[FusionProjectSetup] PhotonAppSettings configurado: AppIdFusion={FusionAppId}");
            }

            // 2. Garantir NetworkProjectConfigAsset
            FusionGlobalScriptableObjectUtils.EnsureAssetExists<NetworkProjectConfigAsset>();

            // 3. Garantir pasta Resources/Fusion
            if (!Directory.Exists(PrefabDir))
            {
                Directory.CreateDirectory(PrefabDir);
                AssetDatabase.Refresh();
            }

            // 4. Abrir SampleScene para copiar referências de SpellData / AudioClips / ProjectilePrefab do Player legado
            var sampleScene = EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
            GameObject legacyPlayer = GameObject.Find("Player");

            CreateSimpleNetworkPrefab<NetworkLobbyState>($"{PrefabDir}/NetworkLobbyState.prefab");
            CreateSimpleNetworkPrefab<VoxelNetworkManager>($"{PrefabDir}/VoxelNetworkManager.prefab");
            CreateSimpleNetworkPrefab<NetworkWorldSync>($"{PrefabDir}/NetworkWorldSync.prefab");
            CreateMagePlayerPrefab($"{PrefabDir}/NetworkMagePlayer.prefab", legacyPlayer);

            // 5. Garantir SampleSceneNetworkBootstrap na SampleScene
            if (Object.FindAnyObjectByType<SampleSceneNetworkBootstrap>() == null)
            {
                GameObject bootGo = new GameObject("SampleSceneNetworkBootstrap");
                bootGo.AddComponent<SampleSceneNetworkBootstrap>();
                EditorSceneManager.MarkSceneDirty(sampleScene);
            }
            EditorSceneManager.SaveScene(sampleScene);

            // 6. Configurar Build Settings: 0 = StartMenuScene, 1 = SampleScene
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene("Assets/_Project/Scenes/StartMenuScene.unity", true),
                new EditorBuildSettingsScene("Assets/Scenes/SampleScene.unity", true)
            };

            // 7. Reconstruir PrefabTable da NetworkProjectConfig do Fusion
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            NetworkProjectConfigUtilities.RebuildPrefabTable();
            AssetDatabase.SaveAssets();

            // Voltar para StartMenuScene como cena aberta
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/StartMenuScene.unity", OpenSceneMode.Single);
            Debug.Log("[FusionProjectSetup] Photon Fusion 2 configurado com sucesso! Prefabs registrados e Build Settings atualizados.");
        }

        private static void CreateSimpleNetworkPrefab<T>(string path) where T : NetworkBehaviour
        {
            GameObject temp = new GameObject(typeof(T).Name);
            temp.AddComponent<NetworkObject>();
            temp.AddComponent<T>();
            PrefabUtility.SaveAsPrefabAsset(temp, path);
            Object.DestroyImmediate(temp);
        }

        private static void CreateMagePlayerPrefab(string path, GameObject legacyPlayer)
        {
            GameObject temp = new GameObject("NetworkMagePlayer");
            temp.AddComponent<NetworkObject>();
            CharacterController cc = temp.AddComponent<CharacterController>();
            cc.height = 1.85f;
            cc.radius = 0.38f;
            cc.center = new Vector3(0f, 0.92f, 0f);
            cc.stepOffset = 1.05f;
            cc.slopeLimit = 50f;

            temp.AddComponent<CombatantIdentity>();
            temp.AddComponent<HealthComponent>();
            temp.AddComponent<ManaComponent>();
            temp.AddComponent<PhysicsImpulseReceiver>();

            AtelierGraphExecutor graphExec = temp.AddComponent<AtelierGraphExecutor>();
            LocalSpellAuthority localAuth = temp.AddComponent<LocalSpellAuthority>();

            // Copia referências de SpellData, ProjectilePrefab e AudioClips do Player legado se existirem
            if (legacyPlayer != null)
            {
                LocalSpellAuthority oldAuth = legacyPlayer.GetComponent<LocalSpellAuthority>();
                if (oldAuth != null) CopySerializedFields(oldAuth, localAuth, new[] { "projectilePrefab", "primarySpell", "secondarySpell" });

                AtelierGraphExecutor oldExec = legacyPlayer.GetComponent<AtelierGraphExecutor>();
                if (oldExec != null) CopySerializedFields(oldExec, graphExec, new[] { "baseUrpMaterial", "castClip", "impactClip", "explosionClip", "whooshClip", "magicClip", "waterClip", "healClip" });
            }

            temp.AddComponent<NetworkCombatant>();
            temp.AddComponent<ModularSpellExecutor>();
            temp.AddComponent<NetworkSpellCaster>();
            temp.AddComponent<LiveSpellSculptor>();
            temp.AddComponent<NetworkMagePlayer>();

            PrefabUtility.SaveAsPrefabAsset(temp, path);
            Object.DestroyImmediate(temp);
        }

        private static void EnsureSpellColliderLayer()
        {
            SerializedObject tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            SerializedProperty layers = tagManager.FindProperty("layers");
            if (layers == null || !layers.isArray) return;

            bool exists = false;
            for (int i = 8; i < layers.arraySize; i++)
            {
                if (layers.GetArrayElementAtIndex(i).stringValue == SpellCollisionVolume.SpellLayerName)
                {
                    exists = true;
                    break;
                }
            }

            if (!exists && layers.arraySize > 10)
            {
                SerializedProperty slot = layers.GetArrayElementAtIndex(10);
                if (string.IsNullOrEmpty(slot.stringValue))
                {
                    slot.stringValue = SpellCollisionVolume.SpellLayerName;
                    tagManager.ApplyModifiedProperties();
                }
            }

            int spellLayer = LayerMask.NameToLayer(SpellCollisionVolume.SpellLayerName);
            if (spellLayer >= 0)
            {
                Physics.IgnoreLayerCollision(spellLayer, spellLayer, false);
                Physics.IgnoreLayerCollision(spellLayer, 0, false);
            }
        }

        private static void CopySerializedFields(Object src, Object dst, string[] fieldNames)
        {
            SerializedObject sSrc = new SerializedObject(src);
            SerializedObject sDst = new SerializedObject(dst);
            for (int i = 0; i < fieldNames.Length; i++)
            {
                SerializedProperty pSrc = sSrc.FindProperty(fieldNames[i]);
                SerializedProperty pDst = sDst.FindProperty(fieldNames[i]);
                if (pSrc != null && pDst != null && pSrc.propertyType == SerializedPropertyType.ObjectReference)
                {
                    pDst.objectReferenceValue = pSrc.objectReferenceValue;
                }
            }
            sDst.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
#endif
