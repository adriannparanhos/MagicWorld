using MagicWorld.Magic.Curated.Domain;
using UnityEngine;

namespace MagicWorld.Magic.Curated.Infrastructure
{
    /// <summary>
    /// Dados puros (ScriptableObject) de uma Magia Curada.
    /// 100% desacoplado do visual: troque visualPrefab e impactPrefab no Inspector sem alterar C#.
    /// </summary>
    [CreateAssetMenu(fileName = "SpellData_New", menuName = "MagicWorld/Curated Magic/Spell Data")]
    public sealed class SpellData : ScriptableObject
    {
        [Header("Identidade e Comando de Voz")]
        public string spellId = "spell_id";
        public string displayName = "Nova Magia";
        public string[] voiceAliases = new string[0];

        [Header("Fusão Elemental (1 a 3 elementos únicos)")]
        public ElementType[] elements = new[] { ElementType.Ignis };

        [Header("Arquétipo e Tags Sistêmicas")]
        public SpellArchetype archetype = SpellArchetype.Projectile;
        public SpellInteractionTag interactionTags = SpellInteractionTag.None;

        [Header("Atributos de Combate e Física")]
        public float manaCost = 15f;
        public float damage = 20f;
        public float cooldown = 1.0f;
        public float duration = 4.0f;
        public float range = 28f;
        public float speed = 24f;
        public float radius = 2.5f;
        public float integrity = 100f;
        public float forceStrength = 14f;

        [Header("Visual (Prefab Variant de VFX ou Placeholder)")]
        public Color primaryColor = new Color(1f, 0.35f, 0.1f, 1f);
        public GameObject visualPrefab;
        public GameObject impactPrefab;

        [Header("Áudio da Habilidade (4 Canais SFX)")]
        public SpellAudioProfile audioProfile = SpellAudioProfile.Default;

        public ElementCombinationKey GetCombinationKey()
        {
            return ElementCombinationKey.From(elements);
        }

        public bool MatchesVoiceAlias(string spokenPhrase)
        {
            if (string.IsNullOrWhiteSpace(spokenPhrase)) return false;
            string clean = spokenPhrase.Trim();
            if (string.Equals(displayName, clean, System.StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(spellId, clean, System.StringComparison.OrdinalIgnoreCase)) return true;
            if (voiceAliases == null) return false;
            for (int i = 0; i < voiceAliases.Length; i++)
            {
                if (!string.IsNullOrWhiteSpace(voiceAliases[i]) &&
                    string.Equals(voiceAliases[i].Trim(), clean, System.StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
    }
}
