using System;
using UnityEngine;

namespace MagicWorld.Magic.Curated.Infrastructure
{
    /// <summary>
    /// Perfil de áudio dedicado por magia (4 canais obrigatórios):
    /// 1. castClip (conjuração/preparo)
    /// 2. launchClip (disparo/instanciação)
    /// 3. loopEffectClip (efeito contínuo em loop com fade-out suave)
    /// 4. hitImpactClip (colisão/impacto/clash)
    /// </summary>
    [Serializable]
    public struct SpellAudioProfile
    {
        [Header("4 Canais de SFX da Magia")]
        public AudioClip castClip;
        public AudioClip launchClip;
        public AudioClip loopEffectClip;
        public AudioClip hitImpactClip;

        [Header("Mixagem e Variação de Pitch")]
        [Range(0f, 1f)] public float volume;
        [Range(0f, 1f)] public float loopVolume;
        [Range(0.5f, 1.5f)] public float minPitch;
        [Range(0.5f, 1.5f)] public float maxPitch;
        public float loopFadeOutSeconds;

        public static SpellAudioProfile Default => new SpellAudioProfile
        {
            volume = 0.82f,
            loopVolume = 0.48f,
            minPitch = 0.92f,
            maxPitch = 1.08f,
            loopFadeOutSeconds = 0.30f
        };
    }
}
