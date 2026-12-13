using UnityEngine;

namespace MagicWorld.Combat
{
    [CreateAssetMenu(fileName = "NewSpell", menuName = "MagicWorld/Combat/Spell Data")]
    public sealed class SpellData : ScriptableObject
    {
        [Header("Identity")]
        [SerializeField] private string spellId = "spell_default";
        [SerializeField] private string spellName = "New Spell";
        [SerializeField] private Color spellColor = Color.white;

        [Header("Combat Stats")]
        [SerializeField] private float manaCost = 10f;
        [SerializeField] private float cooldown = 0.5f;
        [SerializeField] private float damage = 15f;

        [Header("Projectile")]
        [SerializeField] private float projectileSpeed = 25f;
        [SerializeField] private float lifetime = 4f;

        [Header("Audio")]
        [SerializeField] private AudioClip castClip;
        [SerializeField] private AudioClip impactClip;
        [SerializeField, Range(0f, 1f)] private float volume = 0.85f;

        public string SpellId => string.IsNullOrEmpty(spellId) ? spellName : spellId;
        public string SpellName => spellName;
        public Color SpellColor => spellColor;
        public float ManaCost => manaCost;
        public float Cooldown => cooldown;
        public float Damage => damage;
        public float ProjectileSpeed => projectileSpeed;
        public float Lifetime => lifetime;
        public AudioClip CastClip => castClip;
        public AudioClip ImpactClip => impactClip;
        public float Volume => volume;
    }
}
