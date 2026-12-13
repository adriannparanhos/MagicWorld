using System.Collections.Generic;
using System.IO;
using MagicWorld.Magic.Audio;
using UnityEditor;
using UnityEngine;

namespace MagicWorld.Editor
{
    public static class SpellAudioSetupTool
    {
        private const string AmpFolder = "Assets/A.M.P. DEMO";
        private const string AssetPath = "Assets/_Project/Resources/SpellAudioLibrary.asset";

        [MenuItem("MagicWorld/Setup/Build Spell Audio Library (A.M.P. DEMO)")]
        public static void BuildLibrary()
        {
            string dir = Path.GetDirectoryName(AssetPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            Dictionary<string, AudioClip> clips = LoadAllAmpClips();

            SpellAudioLibrary lib = AssetDatabase.LoadAssetAtPath<SpellAudioLibrary>(AssetPath);
            if (lib == null)
            {
                lib = ScriptableObject.CreateInstance<SpellAudioLibrary>();
                AssetDatabase.CreateAsset(lib, AssetPath);
            }

            // 1. Conjuração / Acúmulo de Círculos
            lib.elementSelectClip = Pick(clips, "AMP_Buff_01", "AMP_Cast_General_01");
            lib.circleAddedClip = Pick(clips, "AMP_Buff_04", "AMP_Buff_01");
            lib.fusionFormedClip = Pick(clips, "AMP_Buff_08", "AMP_Cast_General_04");

            // 2. Disparo (Clavis) — 7 Elementos Base + Fusões
            lib.aquaCast = Pick(clips, "AMP_Water_Cast_06", "AMP_Cast_General_01");
            lib.ignisCast = Pick(clips, "AMP_Fire_Cast_04", "AMP_Cast_General_01");
            lib.terraCast = Pick(clips, "AMP_Earth_Cast_02", "AMP_Cast_General_01");
            lib.ventusCast = Pick(clips, "AMP_Wind_Cast_02", "AMP_Cast_General_01");
            lib.luxCast = Pick(clips, "AMP_Cast_General_01", "AMP_Buff_08");
            lib.umbraCast = Pick(clips, "Dark_magic_03", "AMP_DeBuff_06");
            lib.gravisCast = Pick(clips, "AMP_DeBuff_06", "Dark_magic_03");
            lib.iceCast = Pick(clips, "AMP_Ice_Cast_06", "AMP_Water_Cast_06");
            lib.lightningCast = Pick(clips, "AMP_Lightning_Cast_05", "AMP_Cast_General_04");
            lib.fusionCastFallback = Pick(clips, "AMP_Cast_General_04", "AMP_Cast_General_01");

            // 3. Canalização em Loop (Flux)
            lib.fluxLoopGeneral = Pick(clips, "AMP_Cast_General_04", "AMP_Cast_General_01");
            lib.fluxLoopFire = Pick(clips, "AMP_Fire_Cast_04", "AMP_Cast_General_04");
            lib.fluxLoopWater = Pick(clips, "AMP_Water_Cast_06", "AMP_Cast_General_04");
            lib.fluxLoopWind = Pick(clips, "AMP_Wind_Cast_02", "AMP_Cast_General_04");
            lib.fluxLoopDark = Pick(clips, "Dark_magic_03", "AMP_DeBuff_06");
            lib.fluxLoopLight = Pick(clips, "AMP_Buff_08", "AMP_Cast_General_01");

            // 4. Impacto / Explosão (Fragor / Hit)
            lib.aquaImpact = Pick(clips, "AMP_Water_Impact_02", "AMP_Earth_Impact_01");
            lib.ignisImpact = Pick(clips, "AMP_Fire_Impact_01", "AMP_Earth_Impact_01");
            lib.terraImpact = Pick(clips, "AMP_Earth_Impact_01", "AMP_Fire_Impact_01");
            lib.ventusImpact = Pick(clips, "AMP_Wind_Impact_01", "AMP_Water_Impact_02");
            lib.luxImpact = Pick(clips, "AMP_Lightning_Impact_06", "AMP_Fire_Impact_01");
            lib.umbraImpact = Pick(clips, "AMP_DeBuff_09", "Dark_magic_03");
            lib.gravisImpact = Pick(clips, "AMP_DeBuff_02", "AMP_Earth_Impact_01");
            lib.iceImpact = Pick(clips, "AMP_Ice_Impact_01", "AMP_Water_Impact_02");
            lib.lightningImpact = Pick(clips, "AMP_Lightning_Impact_06", "AMP_Fire_Impact_01");

            // 5. Armadilha (Porta)
            lib.portaArmClip = Pick(clips, "AMP_DeBuff_02", "AMP_Buff_04");
            lib.portaDetonateClip = Pick(clips, "AMP_Fire_Impact_01", "AMP_Lightning_Impact_06");

            EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            SpellAudioLibrary.ClearCache();

            Debug.Log($"[SpellAudioSetupTool] SpellAudioLibrary salvo em {AssetPath} | Clips encontrados em '{AmpFolder}': {clips.Count}");
        }

        private static Dictionary<string, AudioClip> LoadAllAmpClips()
        {
            Dictionary<string, AudioClip> dict = new Dictionary<string, AudioClip>(System.StringComparer.OrdinalIgnoreCase);
            string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { AmpFolder });
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip != null)
                    dict[clip.name] = clip;
            }
            return dict;
        }

        private static AudioClip Pick(Dictionary<string, AudioClip> dict, string primary, string fallback)
        {
            if (dict.TryGetValue(primary, out AudioClip c) && c != null) return c;
            if (dict.TryGetValue(fallback, out AudioClip fb) && fb != null) return fb;
            foreach (AudioClip any in dict.Values) return any;
            return null;
        }
    }
}
