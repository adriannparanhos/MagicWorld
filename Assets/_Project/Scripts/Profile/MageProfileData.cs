using System;
using UnityEngine;

namespace MagicWorld.Profile
{
    public enum MageGender
    {
        Male = 0,
        Female = 1
    }

    [Serializable]
    public sealed class MageProfileData
    {
        public string mageName = "Aprendiz";
        public MageGender gender = MageGender.Male;
        public int skinColorIndex = 1;
        public int eyeColorIndex = 0;
        public int hairStyleIndex = 0;
        public string hairColorHex = "#231E2A";
        public int hatIndex = 0; // -1 = Sem Chapéu, 0..4 = 5 estilos de chapéu
        public int staffIndex = 0;

        public static readonly Color[] SkinPalette =
        {
            new Color(0.98f, 0.88f, 0.78f), // Porcelana
            new Color(0.92f, 0.76f, 0.62f), // Claro quente
            new Color(0.84f, 0.64f, 0.48f), // Dourado
            new Color(0.72f, 0.52f, 0.36f), // Bronze
            new Color(0.56f, 0.37f, 0.24f), // Castanho
            new Color(0.38f, 0.24f, 0.16f), // Ébano
            new Color(0.76f, 0.84f, 0.94f)  // Elfo / Lunar
        };

        public static readonly Color[] EyePalette =
        {
            new Color(0.13f, 0.90f, 1.00f), // Ciano Arcano
            new Color(1.00f, 0.76f, 0.18f), // Âmbar Dourado
            new Color(0.72f, 0.32f, 1.00f), // Violeta Mágico
            new Color(0.20f, 0.92f, 0.48f), // Esmeralda
            new Color(0.98f, 0.22f, 0.28f), // Rubi Carmesim
            new Color(0.16f, 0.44f, 0.96f), // Safira
            new Color(0.12f, 0.12f, 0.16f), // Ônix
            new Color(0.96f, 0.96f, 1.00f)  // Prata Estelar
        };

        public static readonly string[] HairColorHexPalette =
        {
            "#1E1B24", // Preto Anime
            "#5C3A21", // Castanho
            "#E8C252", // Loiro
            "#C84226", // Ruivo
            "#DCE6F5", // Branco Prateado
            "#2B7AE4", // Azul
            "#F068A8", // Rosa
            "#7D42D6"  // Roxo
        };

        public static readonly string[] MaleHairNames =
        {
            "Espetado Shonen",
            "Franja Lateral",
            "Topete / Undercut",
            "Médio Bagunçado",
            "Rabo Baixo"
        };

        public static readonly string[] FemaleHairNames =
        {
            "Longo Liso",
            "Maria-Chiquinha",
            "Rabo de Cavalo Alto",
            "Corte Chanel / Bob",
            "Trança Lateral"
        };

        public static readonly string[] HatNames =
        {
            "Pontudo Clássico",
            "Capuz Arcano",
            "Coroa Rúnica",
            "Chapéu de Aba Larga",
            "Tiara de Cristais"
        };

        public static readonly string[] StaffNames =
        {
            "Cristal Arcano",
            "Cajado de Brasa",
            "Galho Antigo",
            "Cetro Lunar",
            "Bastão de Obsidiana"
        };

        public Color GetSkinColor() => SkinPalette[Mathf.Clamp(skinColorIndex, 0, SkinPalette.Length - 1)];
        public Color GetEyeColor() => EyePalette[Mathf.Clamp(eyeColorIndex, 0, EyePalette.Length - 1)];

        public Color GetHairColor()
        {
            if (!string.IsNullOrWhiteSpace(hairColorHex) && ColorUtility.TryParseHtmlString(hairColorHex, out Color parsed))
                return parsed;
            return new Color(0.14f, 0.12f, 0.16f);
        }

        public string[] GetHairNamesForGender() => gender == MageGender.Female ? FemaleHairNames : MaleHairNames;

        public void Sanitize()
        {
            if (string.IsNullOrWhiteSpace(mageName)) mageName = "Aprendiz";
            mageName = mageName.Trim();
            if (mageName.Length > 18) mageName = mageName.Substring(0, 18);
            skinColorIndex = Mathf.Clamp(skinColorIndex, 0, SkinPalette.Length - 1);
            eyeColorIndex = Mathf.Clamp(eyeColorIndex, 0, EyePalette.Length - 1);
            hairStyleIndex = Mathf.Clamp(hairStyleIndex, 0, 4);
            if (string.IsNullOrWhiteSpace(hairColorHex) || !ColorUtility.TryParseHtmlString(hairColorHex, out _))
                hairColorHex = HairColorHexPalette[0];
            hatIndex = Mathf.Clamp(hatIndex, -1, HatNames.Length - 1);
            staffIndex = Mathf.Clamp(staffIndex, 0, StaffNames.Length - 1);
        }

        public MageProfileData Clone()
        {
            return new MageProfileData
            {
                mageName = mageName,
                gender = gender,
                skinColorIndex = skinColorIndex,
                eyeColorIndex = eyeColorIndex,
                hairStyleIndex = hairStyleIndex,
                hairColorHex = hairColorHex,
                hatIndex = hatIndex,
                staffIndex = staffIndex
            };
        }
    }

    public static class GameSettingsService
    {
        private const string KeyMasterVolume = "MW_MasterVolume";
        private const string KeyMouseSensitivity = "MW_MouseSensitivity";
        private const string KeyFullscreen = "MW_Fullscreen";

        public static float MasterVolume
        {
            get => PlayerPrefs.GetFloat(KeyMasterVolume, 0.85f);
            set { PlayerPrefs.SetFloat(KeyMasterVolume, Mathf.Clamp01(value)); AudioListener.volume = Mathf.Clamp01(value); }
        }

        public static float MouseSensitivity
        {
            get => PlayerPrefs.GetFloat(KeyMouseSensitivity, 0.15f);
            set => PlayerPrefs.SetFloat(KeyMouseSensitivity, Mathf.Clamp(value, 0.04f, 0.50f));
        }

        public static bool IsFullscreen
        {
            get => PlayerPrefs.GetInt(KeyFullscreen, Screen.fullScreen ? 1 : 0) == 1;
            set { PlayerPrefs.SetInt(KeyFullscreen, value ? 1 : 0); Screen.fullScreen = value; }
        }

        public static void ApplyAll()
        {
            AudioListener.volume = MasterVolume;
            Screen.fullScreen = IsFullscreen;
        }

        public static void Save() => PlayerPrefs.Save();
    }
}
