using System.Globalization;
using System.Text;

namespace MagicWorld.Spells.Cache
{
    public static class SpellPhraseNormalizer
    {
        public static string Normalize(string rawPhrase)
        {
            if (string.IsNullOrWhiteSpace(rawPhrase))
            {
                return string.Empty;
            }

            string decomposed = rawPhrase.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
            StringBuilder sb = new StringBuilder(decomposed.Length);
            bool lastWasSpace = true;

            for (int i = 0; i < decomposed.Length; i++)
            {
                char c = decomposed[i];
                UnicodeCategory cat = CharUnicodeInfo.GetUnicodeCategory(c);
                if (cat == UnicodeCategory.NonSpacingMark)
                {
                    continue;
                }

                if (char.IsLetterOrDigit(c))
                {
                    sb.Append(c);
                    lastWasSpace = false;
                }
                else if (char.IsWhiteSpace(c) && !lastWasSpace)
                {
                    sb.Append(' ');
                    lastWasSpace = true;
                }
            }

            return sb.ToString().Trim();
        }
    }
}
