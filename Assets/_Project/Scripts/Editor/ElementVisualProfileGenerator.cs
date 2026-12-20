using System.Collections.Generic;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Visuals;
using UnityEditor;
using UnityEngine;

namespace MagicWorld.EditorTools
{
    public static class ElementVisualProfileGenerator
    {
        private const string OutputFolder = "Assets/_Project/ScriptableObjects/VFX/Elements";
        private const string DatabaseAssetPath = OutputFolder + "/ElementVisualDatabase.asset";
        private const string TriasChassisPrefabPath = "Assets/_Project/Prefabs/VFX/Chassis/VFX_Chassis_Trias.prefab";
        private const string SpellVfxLibraryPath = "Assets/_Project/Resources/SpellVfxLibrary.asset";

        private struct ElementPreset
        {
            public MagicElement element;
            public string fileName;
            public string shellHex;
            public float shellIntensity;
            public string coreHex;
            public float coreIntensity;
            public string lightHex;
            public float scrollSpeed;
            public float noiseScale;
        }

        [MenuItem("MagicWorld/VFX/Generate Element Visual Profiles")]
        public static void GenerateAll()
        {
            EnsureFolder(OutputFolder);

            ElementPreset[] presets =
            {
                new ElementPreset
                {
                    element = MagicElement.Ignis,
                    fileName = "EVP_Ignis.asset",
                    shellHex = "#FF4500",
                    shellIntensity = 6.0f,
                    coreHex = "#FFF3B0",
                    coreIntensity = 2.2f,
                    lightHex = "#FF6A1A",
                    scrollSpeed = -2.8f,
                    noiseScale = 10f
                },
                new ElementPreset
                {
                    element = MagicElement.Aqua,
                    fileName = "EVP_Aqua.asset",
                    shellHex = "#00D4FF",
                    shellIntensity = 5.0f,
                    coreHex = "#D6FAFF",
                    coreIntensity = 2.0f,
                    lightHex = "#00D4FF",
                    scrollSpeed = -2.2f,
                    noiseScale = 8.5f
                },
                new ElementPreset
                {
                    element = MagicElement.Terra,
                    fileName = "EVP_Terra.asset",
                    shellHex = "#C28538",
                    shellIntensity = 4.5f,
                    coreHex = "#FFE6B8",
                    coreIntensity = 1.9f,
                    lightHex = "#D9953B",
                    scrollSpeed = -1.6f,
                    noiseScale = 14f
                },
                new ElementPreset
                {
                    element = MagicElement.Ventus,
                    fileName = "EVP_Ventus.asset",
                    shellHex = "#8CFFE8",
                    shellIntensity = 5.0f,
                    coreHex = "#FFFFFF",
                    coreIntensity = 2.2f,
                    lightHex = "#8CFFE8",
                    scrollSpeed = -3.8f,
                    noiseScale = 7.5f
                },
                new ElementPreset
                {
                    element = MagicElement.Lux,
                    fileName = "EVP_Lux.asset",
                    shellHex = "#FFD700",
                    shellIntensity = 6.0f,
                    coreHex = "#FFFFE0",
                    coreIntensity = 2.5f,
                    lightHex = "#FFE44D",
                    scrollSpeed = -3.2f,
                    noiseScale = 9.0f
                },
                new ElementPreset
                {
                    element = MagicElement.Umbra,
                    fileName = "EVP_Umbra.asset",
                    shellHex = "#8A2BE2",
                    shellIntensity = 6.0f,
                    coreHex = "#E0B0FF",
                    coreIntensity = 2.0f,
                    lightHex = "#9B3FFF",
                    scrollSpeed = -2.4f,
                    noiseScale = 12f
                },
                new ElementPreset
                {
                    element = MagicElement.Gravis,
                    fileName = "EVP_Gravis.asset",
                    shellHex = "#4B36FF",
                    shellIntensity = 6.0f,
                    coreHex = "#B8B0FF",
                    coreIntensity = 2.1f,
                    lightHex = "#5A45FF",
                    scrollSpeed = -2.0f,
                    noiseScale = 11f
                }
            };

            List<ElementVisualProfile> generatedProfiles = new List<ElementVisualProfile>(presets.Length);

            for (int i = 0; i < presets.Length; i++)
            {
                ElementPreset p = presets[i];
                string assetPath = $"{OutputFolder}/{p.fileName}";
                ElementVisualProfile profile = AssetDatabase.LoadAssetAtPath<ElementVisualProfile>(assetPath);
                if (profile == null)
                {
                    profile = ScriptableObject.CreateInstance<ElementVisualProfile>();
                    AssetDatabase.CreateAsset(profile, assetPath);
                }

                profile.elementType = p.element;
                profile.shellHdrColor = MakeHdrColor(p.shellHex, p.shellIntensity);
                profile.coreHdrColor = MakeHdrColor(p.coreHex, p.coreIntensity);
                profile.lightColor = ParseColor(p.lightHex);
                profile.scrollSpeed = p.scrollSpeed;
                profile.noiseScale = p.noiseScale;

                EditorUtility.SetDirty(profile);
                generatedProfiles.Add(profile);
            }

            ElementVisualDatabase db = AssetDatabase.LoadAssetAtPath<ElementVisualDatabase>(DatabaseAssetPath);
            if (db == null)
            {
                db = ScriptableObject.CreateInstance<ElementVisualDatabase>();
                AssetDatabase.CreateAsset(db, DatabaseAssetPath);
            }
            db.profiles = generatedProfiles;
            db.RebuildLookup();
            EditorUtility.SetDirty(db);

            // Conecta o controller no prefab VFX_Chassis_Trias e preenche referências automaticamente
            ConfigureTriasChassisPrefab();

            // Conecta Database e VFX_Chassis_Trias na SpellVfxLibrary para acesso imediato em runtime/builds
            SpellVfxLibrary lib = AssetDatabase.LoadAssetAtPath<SpellVfxLibrary>(SpellVfxLibraryPath);
            GameObject chassisPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TriasChassisPrefabPath);
            if (lib != null)
            {
                lib.elementVisualDatabase = db;
                if (chassisPrefab != null)
                    lib.triasChassisPrefab = chassisPrefab;
                EditorUtility.SetDirty(lib);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            ElementVisualDatabase.ClearCache();
            SpellVfxLibrary.ClearCache();

            Debug.Log($"[ElementVisualProfileGenerator] Gerados {generatedProfiles.Count} perfis + ElementVisualDatabase em {OutputFolder}. Prefab={chassisPrefab != null}, Library={lib != null}");
        }

        public static void ConfigureTriasChassisPrefab()
        {
            GameObject prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(TriasChassisPrefabPath);
            if (prefabAsset == null)
            {
                Debug.LogWarning($"[ElementVisualProfileGenerator] Prefab não encontrado em {TriasChassisPrefabPath}");
                return;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(TriasChassisPrefabPath);
            try
            {
                ModularSpellVfxController ctrl = root.GetComponent<ModularSpellVfxController>();
                if (ctrl == null)
                    ctrl = root.AddComponent<ModularSpellVfxController>();

                ctrl.AutoBindReferences();
                EditorUtility.SetDirty(ctrl);
                PrefabUtility.SaveAsPrefabAsset(root, TriasChassisPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static Color ParseColor(string hex)
        {
            return ColorUtility.TryParseHtmlString(hex, out Color c) ? c : Color.white;
        }

        private static Color MakeHdrColor(string hex, float intensity)
        {
            Color c = ParseColor(hex).linear;
            return new Color(c.r * intensity, c.g * intensity, c.b * intensity, 1f);
        }

        private static void EnsureFolder(string folderPath)
        {
            string[] parts = folderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = $"{current}/{parts[i]}";
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }
    }
}
