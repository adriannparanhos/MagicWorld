using MagicWorld.Combat;
using MagicWorld.Core;
using UnityEngine;

namespace MagicWorld.Audio
{
    public sealed class AudioController : MonoBehaviour
    {
        [Header("Spell Audio Source")]
        [SerializeField] private LocalSpellAuthority spellAuthority;
        [SerializeField] private float defaultMinDistance = 2f;
        [SerializeField] private float defaultMaxDistance = 35f;

        private ISpellCastAuthority _authority;

        private void Awake()
        {
            _authority = spellAuthority != null ? spellAuthority : GetComponent<ISpellCastAuthority>();
            if (spellAuthority == null)
            {
                spellAuthority = GetComponent<LocalSpellAuthority>();
            }
        }

        private void OnEnable()
        {
            if (_authority != null)
            {
                _authority.OnSpellCastApproved += HandleSpellCastApproved;
            }
        }

        private void OnDisable()
        {
            if (_authority != null)
            {
                _authority.OnSpellCastApproved -= HandleSpellCastApproved;
            }
        }

        private void HandleSpellCastApproved(int slotIndex, Vector3 origin, Vector3 direction)
        {
            if (spellAuthority == null)
            {
                return;
            }

            SpellData spell = spellAuthority.GetSpellData(slotIndex);
            if (spell == null || spell.CastClip == null)
            {
                return;
            }

            PlayClip3D(spell.CastClip, origin, spell.Volume, defaultMinDistance, defaultMaxDistance);
        }

        public static void PlayClip3D(
            AudioClip clip,
            Vector3 position,
            float volume = 1f,
            float minDistance = 2f,
            float maxDistance = 35f)
        {
            if (clip == null)
            {
                return;
            }

            GameObject tempAudio = new GameObject($"SFX_{clip.name}");
            tempAudio.transform.position = position;

            AudioSource source = tempAudio.AddComponent<AudioSource>();
            source.clip = clip;
            source.volume = Mathf.Clamp01(volume);
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = Mathf.Max(2.5f, minDistance);
            source.maxDistance = maxDistance;
            source.playOnAwake = false;
            source.Play();

            Destroy(tempAudio, clip.length + 0.1f);
        }
    }
}
