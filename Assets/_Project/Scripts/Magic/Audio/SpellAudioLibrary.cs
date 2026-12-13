using System.Collections;
using MagicWorld.Magic.Core;
using UnityEngine;

namespace MagicWorld.Magic.Audio
{
    /// <summary>
    /// Biblioteca oficial de áudio 3D das magias mapeada a partir do pacote Demo Ancient Magic Pack FREE (A.M.P. DEMO).
    /// Carregada via Resources.Load("SpellAudioLibrary") e reproduzida localmente em todos os clientes (custo 0 de rede no Fusion 2).
    /// Todo som no mundo usa AudioSource 100% 3D (spatialBlend = 1.0f, Linear rolloff, minDistance = 3m).
    /// </summary>
    [CreateAssetMenu(fileName = "SpellAudioLibrary", menuName = "MagicWorld/Spell Audio Library")]
    public sealed class SpellAudioLibrary : ScriptableObject
    {
        public const string ResourcePath = "SpellAudioLibrary";

        [Header("1. Conjuração / Acúmulo de Círculos (Cajado)")]
        public AudioClip elementSelectClip;
        public AudioClip circleAddedClip;
        public AudioClip fusionFormedClip;

        [Header("2. Disparo (Clavis) — 7 Elementos Base")]
        public AudioClip aquaCast;
        public AudioClip ignisCast;
        public AudioClip terraCast;
        public AudioClip ventusCast;
        public AudioClip luxCast;
        public AudioClip umbraCast;
        public AudioClip gravisCast;

        [Header("2b. Disparo (Clavis) — Fusões Especiais")]
        public AudioClip iceCast;
        public AudioClip lightningCast;
        public AudioClip fusionCastFallback;

        [Header("3. Canalização em Loop (Flux)")]
        public AudioClip fluxLoopGeneral;
        public AudioClip fluxLoopFire;
        public AudioClip fluxLoopWater;
        public AudioClip fluxLoopWind;
        public AudioClip fluxLoopDark;
        public AudioClip fluxLoopLight;

        [Header("4. Impacto / Explosão (Fragor / Hit)")]
        public AudioClip aquaImpact;
        public AudioClip ignisImpact;
        public AudioClip terraImpact;
        public AudioClip ventusImpact;
        public AudioClip luxImpact;
        public AudioClip umbraImpact;
        public AudioClip gravisImpact;
        public AudioClip iceImpact;
        public AudioClip lightningImpact;

        [Header("5. Armadilha (Porta)")]
        public AudioClip portaArmClip;
        public AudioClip portaDetonateClip;

        private static SpellAudioLibrary _cached;

        public static SpellAudioLibrary Load()
        {
            if (_cached == null)
                _cached = Resources.Load<SpellAudioLibrary>(ResourcePath);
            return _cached;
        }

        public static void ClearCache() => _cached = null;

        public AudioClip GetCastClip(ResolvedElementProfile profile)
        {
            if (profile == null) return ignisCast != null ? ignisCast : fusionCastFallback;

            if (profile.IsFusion)
            {
                switch (profile.Fusion)
                {
                    case ElementalFusion.Glacies:
                    case ElementalFusion.Crysta:
                        return iceCast != null ? iceCast : aquaCast;
                    case ElementalFusion.Fulgur:
                    case ElementalFusion.Quasar:
                    case ElementalFusion.Solis:
                        return lightningCast != null ? lightningCast : luxCast;
                    case ElementalFusion.Nihil:
                    case ElementalFusion.Eclipsa:
                    case ElementalFusion.Cineris:
                    case ElementalFusion.Obside:
                    case ElementalFusion.Vacuus:
                        return umbraCast != null ? umbraCast : gravisCast;
                    case ElementalFusion.Vulcan:
                    case ElementalFusion.Inferna:
                    case ElementalFusion.Stella:
                        return ignisCast != null ? ignisCast : fusionCastFallback;
                    case ElementalFusion.Seismos:
                    case ElementalFusion.Lutum:
                    case ElementalFusion.Arena:
                        return terraCast != null ? terraCast : fusionCastFallback;
                    case ElementalFusion.Abyssus:
                    case ElementalFusion.Nebula:
                    case ElementalFusion.Venenum:
                    case ElementalFusion.Prisma:
                        return aquaCast != null ? aquaCast : fusionCastFallback;
                    case ElementalFusion.Vortex:
                        return ventusCast != null ? ventusCast : fusionCastFallback;
                }
            }

            switch (profile.BaseElement)
            {
                case MagicElement.Aqua: return aquaCast;
                case MagicElement.Ignis: return ignisCast;
                case MagicElement.Terra: return terraCast;
                case MagicElement.Ventus: return ventusCast;
                case MagicElement.Lux: return luxCast;
                case MagicElement.Umbra: return umbraCast;
                case MagicElement.Gravis: return gravisCast;
                default: return fusionCastFallback != null ? fusionCastFallback : ignisCast;
            }
        }

        public AudioClip GetImpactClip(ResolvedElementProfile profile)
        {
            if (profile == null) return ignisImpact;

            if (profile.IsFusion)
            {
                switch (profile.Fusion)
                {
                    case ElementalFusion.Glacies:
                    case ElementalFusion.Crysta:
                        return iceImpact != null ? iceImpact : aquaImpact;
                    case ElementalFusion.Fulgur:
                    case ElementalFusion.Quasar:
                    case ElementalFusion.Solis:
                    case ElementalFusion.Prisma:
                        return lightningImpact != null ? lightningImpact : luxImpact;
                    case ElementalFusion.Nihil:
                    case ElementalFusion.Eclipsa:
                    case ElementalFusion.Cineris:
                    case ElementalFusion.Vacuus:
                        return umbraImpact != null ? umbraImpact : gravisImpact;
                    case ElementalFusion.Vulcan:
                    case ElementalFusion.Inferna:
                    case ElementalFusion.Stella:
                        return ignisImpact;
                    case ElementalFusion.Seismos:
                    case ElementalFusion.Lutum:
                    case ElementalFusion.Obside:
                    case ElementalFusion.Arena:
                        return terraImpact;
                    case ElementalFusion.Abyssus:
                    case ElementalFusion.Nebula:
                    case ElementalFusion.Venenum:
                        return aquaImpact;
                    case ElementalFusion.Vortex:
                        return ventusImpact;
                }
            }

            switch (profile.BaseElement)
            {
                case MagicElement.Aqua: return aquaImpact;
                case MagicElement.Ignis: return ignisImpact;
                case MagicElement.Terra: return terraImpact;
                case MagicElement.Ventus: return ventusImpact;
                case MagicElement.Lux: return luxImpact;
                case MagicElement.Umbra: return umbraImpact;
                case MagicElement.Gravis: return gravisImpact;
                default: return ignisImpact;
            }
        }

        public AudioClip GetFluxLoopClip(ResolvedElementProfile profile)
        {
            if (profile == null) return fluxLoopGeneral;
            switch (profile.BaseElement)
            {
                case MagicElement.Ignis: return fluxLoopFire != null ? fluxLoopFire : fluxLoopGeneral;
                case MagicElement.Aqua: return fluxLoopWater != null ? fluxLoopWater : fluxLoopGeneral;
                case MagicElement.Ventus: return fluxLoopWind != null ? fluxLoopWind : fluxLoopGeneral;
                case MagicElement.Umbra:
                case MagicElement.Gravis:
                    return fluxLoopDark != null ? fluxLoopDark : fluxLoopGeneral;
                case MagicElement.Lux: return fluxLoopLight != null ? fluxLoopLight : fluxLoopGeneral;
                default: return fluxLoopGeneral;
            }
        }

        // ==================== API ESTÁTICA DE REPRODUÇÃO 3D ====================

        public static void PlayElementOrCircleAdded(Vector3 pos, int circleCount, bool isFusion)
        {
            SpellAudioLibrary lib = Load();
            if (lib == null) return;

            AudioClip clip = isFusion && lib.fusionFormedClip != null
                ? lib.fusionFormedClip
                : (circleCount > 1 && lib.circleAddedClip != null ? lib.circleAddedClip : lib.elementSelectClip);

            // Pitch sobe progressivamente do Círculo 1 -> 2 -> 3
            float pitchBase = 1.0f + Mathf.Clamp(circleCount - 1, 0, 2) * 0.10f;
            PlayOneShot3D(clip, pos, volume: isFusion ? 0.72f : 0.58f, maxDistance: 12f, pitchBase: pitchBase, pitchJitter: 0.04f);
        }

        public static void PlayCast(ResolvedElementProfile profile, Vector3 pos)
        {
            SpellAudioLibrary lib = Load();
            if (lib == null) return;
            AudioClip clip = lib.GetCastClip(profile);
            float vol = profile != null && profile.IsFusion ? 0.92f : 0.80f;
            float pitch = profile != null && profile.IsFusion ? 0.95f : 1.0f;
            PlayOneShot3D(clip, pos, volume: vol, maxDistance: 28f, pitchBase: pitch, pitchJitter: 0.06f);
        }

        public static void PlayImpact(ResolvedElementProfile profile, Vector3 pos)
        {
            SpellAudioLibrary lib = Load();
            if (lib == null) return;
            AudioClip clip = lib.GetImpactClip(profile);
            float vol = profile != null && profile.IsFusion ? 0.95f : 0.84f;
            PlayOneShot3D(clip, pos, volume: vol, maxDistance: 28f, pitchBase: 1.0f, pitchJitter: 0.06f);
        }

        public static void PlayPortaArm(Vector3 pos)
        {
            SpellAudioLibrary lib = Load();
            if (lib == null) return;
            PlayOneShot3D(lib.portaArmClip, pos, volume: 0.68f, maxDistance: 12f, pitchBase: 1.04f, pitchJitter: 0.05f);
        }

        public static void PlayPortaDetonate(ResolvedElementProfile profile, Vector3 pos)
        {
            SpellAudioLibrary lib = Load();
            if (lib == null) return;
            AudioClip clip = lib.portaDetonateClip != null ? lib.portaDetonateClip : lib.GetImpactClip(profile);
            PlayOneShot3D(clip, pos, volume: 0.96f, maxDistance: 28f, pitchBase: 0.96f, pitchJitter: 0.06f);
        }

        public static SpellLoopAudioHandle AttachFluxLoop(GameObject host, ResolvedElementProfile profile, float volume = 0.62f)
        {
            if (host == null) return null;
            SpellAudioLibrary lib = Load();
            if (lib == null) return null;
            AudioClip clip = lib.GetFluxLoopClip(profile);
            if (clip == null) return null;

            SpellLoopAudioHandle handle = host.GetComponent<SpellLoopAudioHandle>();
            if (handle == null) handle = host.AddComponent<SpellLoopAudioHandle>();
            handle.StartLoop(clip, volume, maxDistance: 28f);
            return handle;
        }

        public static AudioSource PlayOneShot3D(
            AudioClip clip,
            Vector3 position,
            float volume = 0.82f,
            float maxDistance = 28f,
            float pitchBase = 1.0f,
            float pitchJitter = 0.06f)
        {
            if (clip == null) return null;

            GameObject go = new GameObject($"SpellSFX_{clip.name}");
            go.transform.position = position;

            AudioSource src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.volume = Mathf.Clamp01(volume);
            src.pitch = Mathf.Clamp(pitchBase + Random.Range(-pitchJitter, pitchJitter), 0.5f, 1.8f);
            src.spatialBlend = 1.0f;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.minDistance = 3.0f;
            src.maxDistance = Mathf.Max(4.0f, maxDistance);
            src.dopplerLevel = 0f;
            src.playOnAwake = false;
            src.loop = false;

            if (Application.isPlaying)
            {
                src.Play();
                float life = (clip.length / Mathf.Max(0.25f, src.pitch)) + 0.12f;
                Object.Destroy(go, life);
            }
            return src;
        }
    }

    /// <summary>
    /// Gerencia áudio 3D em loop para magias canalizadas (Flux), garantindo Stop() imediato ao desativar/destruir.
    /// </summary>
    public sealed class SpellLoopAudioHandle : MonoBehaviour
    {
        private AudioSource _source;
        private bool _stopping;

        public AudioSource Source => _source;

        public void StartLoop(AudioClip clip, float volume, float maxDistance = 28f)
        {
            if (clip == null) return;
            if (_source == null) _source = gameObject.AddComponent<AudioSource>();

            _source.clip = clip;
            _source.volume = Mathf.Clamp01(volume);
            _source.pitch = Mathf.Clamp(1.0f + Random.Range(-0.05f, 0.05f), 0.85f, 1.15f);
            _source.spatialBlend = 1.0f;
            _source.rolloffMode = AudioRolloffMode.Linear;
            _source.minDistance = 3.0f;
            _source.maxDistance = Mathf.Max(4.0f, maxDistance);
            _source.dopplerLevel = 0f;
            _source.playOnAwake = false;
            _source.loop = true;

            if (Application.isPlaying)
                _source.Play();
        }

        public void FadeOutAndStop(float duration = 0.2f)
        {
            if (_stopping || _source == null || !_source.isPlaying) return;
            if (!gameObject.activeInHierarchy)
            {
                _source.Stop();
                return;
            }
            _stopping = true;
            StartCoroutine(FadeRoutine(Mathf.Max(0.04f, duration)));
        }

        private IEnumerator FadeRoutine(float duration)
        {
            float startVol = _source != null ? _source.volume : 0f;
            float elapsed = 0f;
            while (elapsed < duration && _source != null)
            {
                elapsed += Time.deltaTime;
                _source.volume = Mathf.Lerp(startVol, 0f, elapsed / duration);
                yield return null;
            }
            if (_source != null) _source.Stop();
        }

        private void OnDisable()
        {
            if (_source != null && _source.isPlaying) _source.Stop();
        }

        private void OnDestroy()
        {
            if (_source != null && _source.isPlaying) _source.Stop();
        }
    }
}
