using System;
using System.IO;
using UnityEngine;

namespace MagicWorld.Profile
{
    public static class MageProfileRepository
    {
        public static string FilePath => Path.Combine(Application.persistentDataPath, "mage_profile.json");

        public static MageProfileData Load()
        {
            if (File.Exists(FilePath))
            {
                try
                {
                    MageProfileData loaded = JsonUtility.FromJson<MageProfileData>(File.ReadAllText(FilePath));
                    if (loaded != null)
                    {
                        loaded.Sanitize();
                        return loaded;
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[MageProfileRepository] Falha ao ler perfil, usando padrão: {ex.Message}");
                }
            }

            MageProfileData def = new MageProfileData();
            def.Sanitize();
            return def;
        }

        public static void Save(MageProfileData profile)
        {
            if (profile == null) return;
            profile.Sanitize();
            try
            {
                string dir = Path.GetDirectoryName(FilePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(FilePath, JsonUtility.ToJson(profile, prettyPrint: true));
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[MageProfileRepository] Falha ao salvar perfil: {ex.Message}");
            }
        }
    }
}
