using System;
using System.Collections.Generic;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Visuals;
using UnityEditor;
using UnityEngine;

namespace MagicWorld.EditorTools
{
    public static class FusionElementVisualProfileGenerator
    {
        private const string ProfilesFolder = "Assets/_Project/ScriptableObjects/VFX/Elements";
        private const string DatabaseAssetPath = ProfilesFolder + "/ElementVisualDatabase.asset";
        private const string TriasElementsFolder = "Assets/_Project/Prefabs/VFX/TriasElements";
        private const string SpellVfxLibraryPath = "Assets/_Project/Resources/SpellVfxLibrary.asset";

        private struct FusionPreset
        {
            public MagicElement fallbackBase;
            public string prefabName;
            public string shellHex;
            public float shellIntensity;
            public string coreHex;
            public float coreIntensity;
            public string lightHex;
            public float scrollSpeed;
            public float noiseScale;
            public float fastSpinSpeed;
            public float counterSpinSpeed;
            public Vector3 spawnPunchScale;
            public float spawnPunchDuration;
        }

        [MenuItem("MagicWorld/VFX/Generate Fusion Element Visual Profiles")]
        public static void GenerateAllFusionProfiles()
        {
            EnsureFolder(ProfilesFolder);

            Dictionary<string, GameObject> prefabCache = LoadTriasElementPrefabs();
            int createdCount = 0;
            int keptExistingCount = 0;

            // 1. Garante que todos os elementos base (ignorando None) existam sem sobrescrever customizações existentes
            foreach (MagicElement baseElem in Enum.GetValues(typeof(MagicElement)))
            {
                if (baseElem == MagicElement.None) continue;
                string basePath = $"{ProfilesFolder}/EVP_{baseElem}.asset";
                if (AssetDatabase.LoadAssetAtPath<ElementVisualProfile>(basePath) == null)
                {
                    ElementVisualProfileGenerator.GenerateAll();
                    break;
                }
            }

            // 2. Percorre dinamicamente todos os valores de ElementalFusion (ignorando None)
            foreach (ElementalFusion fusion in Enum.GetValues(typeof(ElementalFusion)))
            {
                if (fusion == ElementalFusion.None) continue;

                string assetPath = $"{ProfilesFolder}/EVP_{fusion}.asset";
                ElementVisualProfile existing = AssetDatabase.LoadAssetAtPath<ElementVisualProfile>(assetPath);
                if (existing != null)
                {
                    keptExistingCount++;
                    continue;
                }

                FusionPreset preset = GetFusionPreset(fusion);
                ElementVisualProfile profile = ScriptableObject.CreateInstance<ElementVisualProfile>();
                profile.elementType = preset.fallbackBase;
                profile.fusionType = fusion;
                profile.shellHdrColor = MakeHdrColor(preset.shellHex, preset.shellIntensity);
                profile.coreHdrColor = MakeHdrColor(preset.coreHex, preset.coreIntensity);
                profile.lightColor = ParseColor(preset.lightHex);
                profile.scrollSpeed = preset.scrollSpeed;
                profile.noiseScale = preset.noiseScale;
                profile.fastSpinSpeed = preset.fastSpinSpeed;
                profile.counterSpinSpeed = preset.counterSpinSpeed;
                profile.spawnPunchScale = preset.spawnPunchScale;
                profile.spawnPunchDuration = preset.spawnPunchDuration;

                if (prefabCache.TryGetValue(preset.prefabName, out GameObject visualPrefab) && visualPrefab != null)
                    profile.triasVisualPrefab = visualPrefab;

                AssetDatabase.CreateAsset(profile, assetPath);
                EditorUtility.SetDirty(profile);
                createdCount++;
            }

            // 3. Atualiza ElementVisualDatabase com todos os perfis (base + fusões) sem duplicatas
            ElementVisualDatabase db = AssetDatabase.LoadAssetAtPath<ElementVisualDatabase>(DatabaseAssetPath);
            if (db == null)
            {
                db = ScriptableObject.CreateInstance<ElementVisualDatabase>();
                AssetDatabase.CreateAsset(db, DatabaseAssetPath);
            }

            string[] guids = AssetDatabase.FindAssets("t:ElementVisualProfile", new[] { ProfilesFolder });
            HashSet<ElementVisualProfile> seen = new HashSet<ElementVisualProfile>();
            List<ElementVisualProfile> allProfiles = new List<ElementVisualProfile>(guids.Length);

            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                ElementVisualProfile p = AssetDatabase.LoadAssetAtPath<ElementVisualProfile>(path);
                if (p != null && seen.Add(p))
                    allProfiles.Add(p);
            }

            allProfiles.Sort((a, b) =>
            {
                int fusionCmp = a.IsFusionProfile.CompareTo(b.IsFusionProfile);
                if (fusionCmp != 0) return fusionCmp;
                return a.IsFusionProfile
                    ? a.fusionType.CompareTo(b.fusionType)
                    : a.elementType.CompareTo(b.elementType);
            });

            db.profiles = allProfiles;
            db.RebuildLookup();
            EditorUtility.SetDirty(db);

            SpellVfxLibrary lib = AssetDatabase.LoadAssetAtPath<SpellVfxLibrary>(SpellVfxLibraryPath);
            if (lib != null && lib.elementVisualDatabase != db)
            {
                lib.elementVisualDatabase = db;
                EditorUtility.SetDirty(lib);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            ElementVisualDatabase.ClearCache();

            Debug.Log($"[FusionElementVisualProfileGenerator] Criados {createdCount} perfis de fusão (preservados {keptExistingCount} existentes). Total no ElementVisualDatabase: {allProfiles.Count} perfis.");
        }

        private static FusionPreset GetFusionPreset(ElementalFusion fusion)
        {
            switch (fusion)
            {
                // Gelo (Aqua + Ventus): estaca/cristal afiado
                case ElementalFusion.Glacies:
                    return MakePreset(MagicElement.Aqua, "VFX_Trias_Lux", "#66F0FF", 5.5f, "#E8FCFF", 2.3f, "#66F0FF", -2.6f, 9f, 720f, 240f, new Vector3(0.28f, 0.28f, 1.9f), 0.08f);

                // Magma (Ignis + Terra): rocha vulcânica incandescente
                case ElementalFusion.Vulcan:
                    return MakePreset(MagicElement.Ignis, "VFX_Trias_Terra", "#FF3B00", 6.5f, "#FFCC33", 2.5f, "#FF4D00", -1.8f, 13f, 260f, 280f, new Vector3(0.50f, 0.50f, 1.5f), 0.09f);

                // Vapor / Névoa (Aqua + Ignis): fluxo translúcido veloz
                case ElementalFusion.Nebula:
                    return MakePreset(MagicElement.Aqua, "VFX_Trias_Ventus", "#C8E8FF", 4.0f, "#FFFFFF", 1.8f, "#C8E8FF", -4.0f, 7f, 760f, 260f, new Vector3(0.35f, 0.35f, 1.75f), 0.08f);

                // Relâmpago (Ventus + Lux): feixe fino elétrico ultrarrápido
                case ElementalFusion.Fulgur:
                    return MakePreset(MagicElement.Lux, "VFX_Trias_Lux", "#4D94FF", 7.0f, "#FFFFFF", 2.8f, "#5EA2FF", -4.5f, 11f, 1200f, 360f, new Vector3(0.22f, 0.22f, 2.1f), 0.06f);

                // Lama (Aqua + Terra): esfera viscosa pesada
                case ElementalFusion.Lutum:
                    return MakePreset(MagicElement.Terra, "VFX_Trias_Aqua", "#7A5230", 3.8f, "#B88B5A", 1.7f, "#8C6239", -1.5f, 12f, 320f, 200f, new Vector3(0.45f, 0.45f, 1.45f), 0.09f);

                // Prisma (Aqua + Lux): feixe cristalino iridescente
                case ElementalFusion.Prisma:
                    return MakePreset(MagicElement.Lux, "VFX_Trias_Lux", "#FF7AF5", 6.0f, "#E0FFFF", 2.4f, "#FF8CF7", -3.4f, 8.5f, 880f, 300f, new Vector3(0.26f, 0.26f, 1.95f), 0.07f);

                // Veneno / Ácido (Aqua + Umbra): gota tóxica neon
                case ElementalFusion.Venenum:
                    return MakePreset(MagicElement.Aqua, "VFX_Trias_Aqua", "#4CFF1A", 5.8f, "#D4FF8A", 2.2f, "#55FF22", -2.8f, 11f, 480f, 220f, new Vector3(0.38f, 0.38f, 1.65f), 0.08f);

                // Maremoto / Abismo (Aqua + Gravis): núcleo abissal com anel oceânico
                case ElementalFusion.Abyssus:
                    return MakePreset(MagicElement.Gravis, "VFX_Trias_Gravis", "#0055CC", 6.0f, "#66B2FF", 2.1f, "#0066EE", -2.4f, 10f, 420f, 500f, new Vector3(0.42f, 0.42f, 1.6f), 0.09f);

                // Tempestade Ígnea (Ignis + Ventus): labareda hiperativa
                case ElementalFusion.Inferna:
                    return MakePreset(MagicElement.Ignis, "VFX_Trias_Ignis", "#FF6B00", 6.8f, "#FFF080", 2.6f, "#FF7711", -4.2f, 9.5f, 960f, 320f, new Vector3(0.32f, 0.32f, 1.85f), 0.07f);

                // Plasma / Solar (Ignis + Lux): lança solar intensa
                case ElementalFusion.Solis:
                    return MakePreset(MagicElement.Lux, "VFX_Trias_Lux", "#FFE64D", 7.0f, "#FFFFFF", 2.8f, "#FFEE66", -4.0f, 8.5f, 1150f, 340f, new Vector3(0.24f, 0.24f, 2.05f), 0.07f);

                // Chama Negra (Ignis + Umbra): núcleo sombrio com aura carmesim
                case ElementalFusion.Cineris:
                    return MakePreset(MagicElement.Umbra, "VFX_Trias_Umbra", "#FF2244", 6.2f, "#FF99AA", 2.1f, "#E61E4D", -3.0f, 12f, 680f, 260f, new Vector3(0.36f, 0.36f, 1.75f), 0.08f);

                // Estrela / Meteoro (Ignis + Gravis): núcleo gravitacional dourado-solar
                case ElementalFusion.Stella:
                    return MakePreset(MagicElement.Gravis, "VFX_Trias_Gravis", "#FFAA22", 6.8f, "#FFF7CC", 2.5f, "#FFBB33", -2.8f, 10f, 460f, 560f, new Vector3(0.44f, 0.44f, 1.65f), 0.09f);

                // Tempestade de Areia (Terra + Ventus): fragmentos arenosos rápidos
                case ElementalFusion.Arena:
                    return MakePreset(MagicElement.Terra, "VFX_Trias_Terra", "#E6B86A", 4.6f, "#FFF0CC", 1.9f, "#E6BE73", -3.6f, 15f, 320f, 440f, new Vector3(0.45f, 0.45f, 1.55f), 0.08f);

                // Cristal (Terra + Lux): lança cristalina turquesa
                case ElementalFusion.Crysta:
                    return MakePreset(MagicElement.Terra, "VFX_Trias_Lux", "#70FFF0", 6.0f, "#FFFFFF", 2.4f, "#80FFF2", -2.2f, 9f, 640f, 240f, new Vector3(0.30f, 0.30f, 1.9f), 0.08f);

                // Obsidiana (Terra + Umbra): núcleo escuro cristalino violeta-profundo
                case ElementalFusion.Obside:
                    return MakePreset(MagicElement.Umbra, "VFX_Trias_Umbra", "#5B1F99", 5.5f, "#C499FF", 2.0f, "#6A28B0", -1.6f, 14f, 380f, 260f, new Vector3(0.44f, 0.44f, 1.55f), 0.09f);

                // Sismo / Terremoto (Terra + Gravis): bloco sísmico pesado
                case ElementalFusion.Seismos:
                    return MakePreset(MagicElement.Terra, "VFX_Trias_Terra", "#995522", 5.2f, "#FFCC88", 2.0f, "#B3662B", -2.0f, 14f, 260f, 380f, new Vector3(0.55f, 0.55f, 1.45f), 0.09f);

                // Vácuo (Ventus + Umbra): esfera de vácuo sombrio veloz
                case ElementalFusion.Vacuus:
                    return MakePreset(MagicElement.Umbra, "VFX_Trias_Umbra", "#5C4BFF", 5.8f, "#D0CCFF", 2.0f, "#6858FF", -4.2f, 10f, 860f, 320f, new Vector3(0.32f, 0.32f, 1.8f), 0.08f);

                // Tornado (Ventus + Gravis): vórtice cortante ciano-esmeralda
                case ElementalFusion.Vortex:
                    return MakePreset(MagicElement.Ventus, "VFX_Trias_Ventus", "#4CE6CC", 5.6f, "#E6FFF9", 2.3f, "#5CEBD2", -4.6f, 8f, 1100f, 360f, new Vector3(0.28f, 0.28f, 1.9f), 0.07f);

                // Eclipse (Lux + Umbra): núcleo negro com corona solar alaranjada
                case ElementalFusion.Eclipsa:
                    return MakePreset(MagicElement.Umbra, "VFX_Trias_Umbra", "#FF8811", 6.4f, "#FFE6B3", 2.3f, "#FF9922", -2.5f, 11f, 620f, 300f, new Vector3(0.38f, 0.38f, 1.7f), 0.08f);

                // Pulsar (Lux + Gravis): singularidade ciano-elétrica de alta energia
                case ElementalFusion.Quasar:
                    return MakePreset(MagicElement.Gravis, "VFX_Trias_Gravis", "#00E5FF", 7.0f, "#FFFFFF", 2.6f, "#33ECFF", -3.8f, 9f, 520f, 760f, new Vector3(0.35f, 0.35f, 1.85f), 0.07f);

                // Buraco Negro (Umbra + Gravis): singularidade roxa profunda com disco de acreção
                case ElementalFusion.Nihil:
                    return MakePreset(MagicElement.Gravis, "VFX_Trias_Gravis", "#9D00FF", 6.8f, "#E6B8FF", 2.2f, "#A61AFF", -3.0f, 12f, 480f, 680f, new Vector3(0.40f, 0.40f, 1.65f), 0.09f);

                default:
                    return MakePreset(MagicElement.Ignis, "VFX_Trias_Ignis", "#FF66AA", 5.5f, "#FFFFFF", 2.2f, "#FF66AA", -2.5f, 10f, 540f, 240f, new Vector3(0.35f, 0.35f, 1.75f), 0.08f);
            }
        }

        private static FusionPreset MakePreset(
            MagicElement fallbackBase, string prefabName,
            string shellHex, float shellIntensity,
            string coreHex, float coreIntensity,
            string lightHex, float scrollSpeed, float noiseScale,
            float fastSpinSpeed, float counterSpinSpeed,
            Vector3 punchScale, float punchDur)
        {
            return new FusionPreset
            {
                fallbackBase = fallbackBase,
                prefabName = prefabName,
                shellHex = shellHex,
                shellIntensity = shellIntensity,
                coreHex = coreHex,
                coreIntensity = coreIntensity,
                lightHex = lightHex,
                scrollSpeed = scrollSpeed,
                noiseScale = noiseScale,
                fastSpinSpeed = fastSpinSpeed,
                counterSpinSpeed = counterSpinSpeed,
                spawnPunchScale = punchScale,
                spawnPunchDuration = punchDur
            };
        }

        private static Dictionary<string, GameObject> LoadTriasElementPrefabs()
        {
            Dictionary<string, GameObject> map = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);
            if (!AssetDatabase.IsValidFolder(TriasElementsFolder)) return map;

            string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { TriasElementsFolder });
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (go != null)
                    map[go.name] = go;
            }
            return map;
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
