using UnityEngine;

namespace MagicWorld.Audio
{
    [CreateAssetMenu(fileName = "ArenaMusicCatalog", menuName = "MagicWorld/Arena Music Catalog")]
    public sealed class ArenaMusicCatalog : ScriptableObject
    {
        public AudioClip defaultArenaTrack;
        [Range(0f, 1f)] public float defaultVolume = 0.12f;
    }
}
