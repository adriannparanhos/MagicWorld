using System;

namespace MagicWorld.ArcaneLanguage
{
    [Serializable]
    public sealed class ArcaneWordDefinition
    {
        public string arcaneWord;
        public string meaningPt;
        public ArcaneWordCategory category;
        public int enumValue;
        public string[] phoneticAliases;

        public ArcaneWordDefinition(string arcaneWord, string meaningPt, ArcaneWordCategory category, int enumValue, string[] phoneticAliases)
        {
            this.arcaneWord = arcaneWord;
            this.meaningPt = meaningPt;
            this.category = category;
            this.enumValue = enumValue;
            this.phoneticAliases = phoneticAliases ?? Array.Empty<string>();
        }
    }
}
