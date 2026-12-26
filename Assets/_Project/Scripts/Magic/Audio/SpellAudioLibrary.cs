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
            AudioClip clip = lib != null ? lib.GetCastClip(profile) : null;
            if (clip == null) clip = GetFallbackSynthClip(isImpact: false);
            float vol = profile != null && profile.IsFusion ? 1.0f : 0.92f;
            float pitch = profile != null && profile.IsFusion ? 0.95f : 1.0f;
            PlayOneShot3D(clip, pos, volume: vol, maxDistance: 65f, pitchBase: pitch, pitchJitter: 0.06f);
        }

        public static void PlayImpact(ResolvedElementProfile profile, Vector3 pos)
        {
            SpellAudioLibrary lib = Load();
            AudioClip clip = lib != null ? lib.GetImpactClip(profile) : null;
            if (clip == null) clip = GetFallbackSynthClip(isImpact: true);
            float vol = profile != null && profile.IsFusion ? 1.0f : 0.94f;
            PlayOneShot3D(clip, pos, volume: vol, maxDistance: 70f, pitchBase: 1.0f, pitchJitter: 0.06f);
        }

        public static void PlayDash(Vector3 pos)
        {
            SpellAudioLibrary lib = Load();
            AudioClip clip = lib != null && lib.ventusCast != null ? lib.ventusCast : GetFallbackSynthClip(isImpact: false);
            PlayOneShot3D(clip, pos, volume: 0.85f, maxDistance: 45f, pitchBase: 1.28f, pitchJitter: 0.08f);
        }

        private static AudioClip _fallbackCastClip;
        private static AudioClip _fallbackImpactClip;

        private static AudioClip GetFallbackSynthClip(bool isImpact)
        {
            if (isImpact)
            {
                if (_fallbackImpactClip != null) return _fallbackImpactClip;
                const int sr = 22050;
                int len = (int)(sr * 0.28f);
                float[] data = new float[len];
                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)sr;
                    float env = Mathf.Exp(-t * 14f);
                    float freq = Mathf.Lerp(180f, 55f, t / 0.28f);
                    data[i] = (Mathf.Sin(2f * Mathf.PI * freq * t) * 0.65f + (Random.value * 2f - 1f) * 0.35f) * env;
                }
                _fallbackImpactClip = AudioClip.Create("FallbackSpellImpact", len, 1, sr, false);
                _fallbackImpactClip.SetData(data, 0);
                return _fallbackImpactClip;
            }
            else
            {
                if (_fallbackCastClip != null) return _fallbackCastClip;
                const int sr = 22050;
                int len = (int)(sr * 0.22f);
                float[] data = new float[len];
                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)sr;
                    float env = Mathf.Sin(Mathf.PI * (t / 0.22f));
                    float freq = Mathf.Lerp(320f, 780f, t / 0.22f);
                    data[i] = (Mathf.Sin(2f * Mathf.PI * freq * t) * 0.55f + (Random.value * 2f - 1f) * 0.25f) * env;
                }
                _fallbackCastClip = AudioClip.Create("FallbackSpellCast", len, 1, sr, false);
                _fallbackCastClip.SetData(data, 0);
                return _fallbackCastClip;
            }
        }

        private static AudioClip _cataclysmBoomClip;

        public static void PlayCataclysmCastBoom(Vector3 pos)
        {
            if (_cataclysmBoomClip == null)
            {
                const int sr = 22050;
                const float dur = 1.65f;
                int len = (int)(sr * dur);
                float[] data = new float[len];
                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)sr;
                    float attack = Mathf.Clamp01(t / 0.06f);
                    float decay = Mathf.Exp(-t * 1.85f);
                    float bassFreq = Mathf.Lerp(92f, 38f, Mathf.Clamp01(t / 0.8f));
                    float chimeFreq = Mathf.Lerp(220f, 440f, t / dur);
                    float sub = Mathf.Sin(2f * Mathf.PI * bassFreq * t) * 0.72f;
                    float harm = Mathf.Sin(2f * Mathf.PI * chimeFreq * t) * 0.20f * Mathf.Clamp01(t / 0.4f);
                    data[i] = Mathf.Clamp((sub + harm) * attack * decay, -1f, 1f);
                }
                _cataclysmBoomClip = AudioClip.Create("CataclysmCastBoom", len, 1, sr, false);
                _cataclysmBoomClip.SetData(data, 0);
            }

            PlayOneShot3D(_cataclysmBoomClip, pos, volume: 0.92f, maxDistance: 120f, pitchBase: 1.0f, pitchJitter: 0.03f);
        }

        // ==================== ÁUDIO PROIBIDO: D O O M (6-6-6) ====================
        private static AudioClip _doomBellClip;
        private static AudioClip _doomSubBassClip;
        private static AudioClip _doomSlamClip;

        /// <summary>
        /// Badalada grave de sino de catedral (2D global — TODOS na arena ouvem!) com parciais inarmônicas de bronze e terça menor sinistra.
        /// </summary>
        public static void PlayDoomCathedralBell(Vector3 pos, int tollIndex = 0)
        {
            if (_doomBellClip == null)
            {
                const int sr = 22050;
                const float dur = 3.4f;
                int len = (int)(sr * dur);
                float[] data = new float[len];
                // Sino fúnebre em Lá grave (110 Hz) com hum sub-oitava (55 Hz) e terça menor sinistra (261.6 Hz)
                const float fHum = 55.0f;
                const float fPrime = 110.0f;
                const float fOct = 220.0f;
                const float fTierce = 261.63f; // Terça menor = som fúnebre clássico de catedral!
                const float fQuint = 330.0f;
                const float fNom = 440.0f;
                const float fClash = 659.25f;

                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)sr;
                    float attack = Mathf.Clamp01(t / 0.012f);
                    float strikeMetal = Mathf.Exp(-t * 28f) * Mathf.Sin(2f * Mathf.PI * 1380f * t) * 0.25f;
                    float beat = 0.86f + 0.14f * Mathf.Sin(2f * Mathf.PI * 1.85f * t);

                    float s =
                        Mathf.Sin(2f * Mathf.PI * fHum * t) * 0.42f * Mathf.Exp(-t * 0.65f) +
                        Mathf.Sin(2f * Mathf.PI * fPrime * t) * 0.40f * Mathf.Exp(-t * 0.95f) * beat +
                        Mathf.Sin(2f * Mathf.PI * fOct * t) * 0.24f * Mathf.Exp(-t * 1.45f) +
                        Mathf.Sin(2f * Mathf.PI * fTierce * t) * 0.22f * Mathf.Exp(-t * 1.30f) +
                        Mathf.Sin(2f * Mathf.PI * fQuint * t) * 0.14f * Mathf.Exp(-t * 1.95f) +
                        Mathf.Sin(2f * Mathf.PI * fNom * t) * 0.11f * Mathf.Exp(-t * 2.40f) +
                        Mathf.Sin(2f * Mathf.PI * fClash * t) * 0.07f * Mathf.Exp(-t * 4.20f) +
                        strikeMetal;

                    // Soft saturation para peso cinematográfico
                    data[i] = Mathf.Clamp((float)System.Math.Tanh(s * attack * 1.35f), -0.98f, 0.98f);
                }
                _doomBellClip = AudioClip.Create("DoomCathedralBell", len, 1, sr, false);
                _doomBellClip.SetData(data, 0);
            }

            // Cada badalada (0, 1, 2) desce levemente o tom para aumentar o pavor psicológico
            float pitch = tollIndex <= 0 ? 1.0f : (tollIndex == 1 ? 0.94f : 0.86f);
            PlayOneShotGlobal2D(_doomBellClip, pos, volume: 0.96f, pitch: pitch);
        }

        /// <summary>
        /// Sub-bass drop cinematográfico + rasgo dimensional do céu abrindo durante o ritual DOOM (2D global).
        /// </summary>
        public static void PlayDoomSubBassDrop(Vector3 pos)
        {
            if (_doomSubBassClip == null)
            {
                const int sr = 22050;
                const float dur = 3.2f;
                int len = (int)(sr * dur);
                float[] data = new float[len];
                float phase = 0f;
                float prevNoise = 0f;
                System.Random rng = new System.Random(666);

                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)sr;
                    float u = t / dur;
                    float freq = Mathf.Lerp(86f, 31f, Mathf.Pow(u, 0.55f));
                    phase += (2f * Mathf.PI * freq) / sr;

                    float subEnv = Mathf.Clamp01(t / 0.18f) * (1f - Mathf.SmoothStep(0.72f, 1.0f, u));
                    float sub = Mathf.Sin(phase) * 0.62f + Mathf.Sin(phase * 2.0f) * 0.18f;

                    // Vento abissal filtrado + estalo de realidade rachando
                    float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                    prevNoise = Mathf.Lerp(prevNoise, white, 0.08f);
                    float riftCrack = Mathf.Sin(2f * Mathf.PI * (340f + 180f * u) * t) * Mathf.Abs(white) * 0.12f * Mathf.SmoothStep(0.15f, 0.85f, u);

                    float sample = (sub + prevNoise * 0.42f * Mathf.Sin(u * Mathf.PI) + riftCrack) * subEnv;
                    data[i] = Mathf.Clamp((float)System.Math.Tanh(sample * 1.25f), -0.98f, 0.98f);
                }
                _doomSubBassClip = AudioClip.Create("DoomSubBassDrop", len, 1, sr, false);
                _doomSubBassClip.SetData(data, 0);
            }

            PlayOneShotGlobal2D(_doomSubBassClip, pos, volume: 0.90f, pitch: 1.0f);
        }

        /// <summary>
        /// Estrondo apocalíptico de esmagamento gravitacional + pilares de chamas negras do clímax de DOOM (2D global).
        /// </summary>
        public static void PlayDoomJudgmentSlam(Vector3 pos)
        {
            if (_doomSlamClip == null)
            {
                const int sr = 22050;
                const float dur = 2.65f;
                int len = (int)(sr * dur);
                float[] data = new float[len];
                float phase = 0f;
                float lpNoise = 0f;
                System.Random rng = new System.Random(999);

                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)sr;
                    float u = t / dur;
                    float impactFreq = Mathf.Lerp(145f, 24f, Mathf.Pow(Mathf.Clamp01(t / 0.55f), 0.45f));
                    phase += (2f * Mathf.PI * impactFreq) / sr;

                    float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                    lpNoise = Mathf.Lerp(lpNoise, white, 0.14f);

                    float shockPunch = Mathf.Sin(phase) * Mathf.Exp(-t * 2.1f) * 0.95f;
                    float skyShatter = white * Mathf.Exp(-t * 9.5f) * 0.72f;
                    float flameRoar = lpNoise * Mathf.Clamp01(t / 0.08f) * Mathf.Exp(-t * 1.15f) * 0.68f;
                    float lowRumble = Mathf.Sin(2f * Mathf.PI * 34f * t) * Mathf.Exp(-t * 0.95f) * 0.45f;

                    data[i] = Mathf.Clamp((float)System.Math.Tanh((shockPunch + skyShatter + flameRoar + lowRumble) * 1.45f), -0.99f, 0.99f);
                }
                _doomSlamClip = AudioClip.Create("DoomJudgmentSlam", len, 1, sr, false);
                _doomSlamClip.SetData(data, 0);
            }

            PlayOneShotGlobal2D(_doomSlamClip, pos, volume: 1.0f, pitch: 1.0f);
        }

        private static AudioSource PlayOneShotGlobal2D(AudioClip clip, Vector3 position, float volume = 0.95f, float pitch = 1.0f)
        {
            if (clip == null) return null;
            GameObject go = new GameObject($"SpellSFX_Global_{clip.name}");
            go.transform.position = position;

            AudioSource src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.volume = Mathf.Clamp01(volume);
            src.pitch = Mathf.Clamp(pitch, 0.5f, 1.8f);
            src.spatialBlend = 0f; // 100% 2D — ouvido por todos os magos na arena!
            src.dopplerLevel = 0f;
            src.playOnAwake = false;
            src.loop = false;

            if (Application.isPlaying)
            {
                src.Play();
                float life = (clip.length / Mathf.Max(0.25f, src.pitch)) + 0.15f;
                Object.Destroy(go, life);
            }
            return src;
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
            float volume = 0.90f,
            float maxDistance = 65f,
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
            src.spatialBlend = 0.65f;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.minDistance = 8.0f;
            src.maxDistance = Mathf.Max(24.0f, maxDistance);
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
            _source.spatialBlend = 0.65f;
            _source.rolloffMode = AudioRolloffMode.Linear;
            _source.minDistance = 8.0f;
            _source.maxDistance = Mathf.Max(30.0f, maxDistance);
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
