using MagicWorld.Magic.Curated.Application;
using MagicWorld.Magic.Curated.Domain;
using UnityEngine;

namespace MagicWorld.Magic.Curated.Infrastructure
{
    /// <summary>
    /// Camada 1: Receita de Clash Icônico entre dois SpellData específicos
    /// (ex: Buraco Negro vs Buraco Branco -> AnnihilateWithShockwave).
    /// </summary>
    [CreateAssetMenu(fileName = "SpellClashRecipe_New", menuName = "MagicWorld/Curated Magic/Spell Clash Recipe")]
    public sealed class SpellClashRecipe : ScriptableObject
    {
        [Header("Par de Magias (ordem independente)")]
        public SpellData spellA;
        public SpellData spellB;
        [Tooltip("Fallback por ID caso prefira vincular por string")]
        public string spellIdA;
        public string spellIdB;

        [Header("Resultado do Clash")]
        public ClashOutcome outcome = ClashOutcome.AnnihilateWithShockwave;
        public float shockwaveRadius = 15f;
        public float shockwaveForce = 24f;
        public float shockwaveDamage = 25f;
        public Color clashColor = new Color(0.85f, 0.72f, 1f, 1f);
        public GameObject clashVfxPrefab;

        public string ResolvedIdA => spellA != null ? spellA.spellId : spellIdA;
        public string ResolvedIdB => spellB != null ? spellB.spellId : spellIdB;

        public bool Matches(string idA, string idB)
        {
            string a = ResolvedIdA;
            string b = ResolvedIdB;
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b) || string.IsNullOrEmpty(idA) || string.IsNullOrEmpty(idB))
                return false;

            return (string.Equals(a, idA, System.StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(b, idB, System.StringComparison.OrdinalIgnoreCase)) ||
                   (string.Equals(a, idB, System.StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(b, idA, System.StringComparison.OrdinalIgnoreCase));
        }

        public ClashRecipeInfo ToInfo()
        {
            return new ClashRecipeInfo(outcome, shockwaveRadius, shockwaveForce, shockwaveDamage, clashColor, clashVfxPrefab);
        }
    }
}
