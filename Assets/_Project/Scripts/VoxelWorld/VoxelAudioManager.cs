using UnityEngine;

namespace MagicWorld.VoxelWorld
{
    /// <summary>
    /// Gera AudioClips procedurais leves em tempo de execução (sem depender de arquivos externos)
    /// para passos por superfície (Grass/Stone/Ice/Mud), explosões/desmoronamento de blocos,
    /// cristal de mana quebrado e detonação em cadeia de magma volátil.
    /// </summary>
    public sealed class VoxelAudioManager : MonoBehaviour
    {
        public static VoxelAudioManager Instance { get; private set; }

        private const int SampleRate = 22050;

        private AudioClip _stepSoftClip;
        private AudioClip _stepStoneClip;
        private AudioClip _stepIceClip;
        private AudioClip _stepMudClip;
        private AudioClip _explosionCrumbleClip;
        private AudioClip _manaCrystalClip;
        private AudioClip _magmaDetonateClip;
        private AudioClip _splashClip;
        private AudioClip _swimStrokeClip;
        private AudioClip _mantleGrabClip;
        private AudioClip _monolithHumClip;
        private AudioClip _windLaunchClip;
        private AudioClip _portalWarpClip;
        private AudioClip _mushroomBounceClip;
        private AudioClip _sporeBurstClip;
        private AudioClip _resonanceChimeClip;
        private AudioClip _altarBuffClip;
        private AudioClip _pageFlipClip;
        private AudioLowPassFilter _underwaterFilter;

        private VoxelWorldManager _subscribedWorld;

        public AudioClip MonolithHumClip => _monolithHumClip;

        public bool ClipsReady =>
            _stepSoftClip != null && _stepStoneClip != null && _stepIceClip != null &&
            _stepMudClip != null && _explosionCrumbleClip != null &&
            _manaCrystalClip != null && _magmaDetonateClip != null;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            GenerateProceduralClips();
        }

        private void Start()
        {
            TrySubscribeToWorld();
        }

        private void OnDisable()
        {
            if (_subscribedWorld != null)
            {
                _subscribedWorld.OnBlocksExploded -= HandleBlocksExploded;
                _subscribedWorld.OnManaCrystalBroken -= HandleManaCrystalBroken;
                _subscribedWorld.OnMagmaVolatileDetonated -= HandleMagmaDetonated;
                _subscribedWorld = null;
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void TrySubscribeToWorld()
        {
            VoxelWorldManager world = VoxelWorldManager.Instance ?? GetComponent<VoxelWorldManager>();
            if (world == null || _subscribedWorld == world) return;
            _subscribedWorld = world;
            _subscribedWorld.OnBlocksExploded += HandleBlocksExploded;
            _subscribedWorld.OnManaCrystalBroken += HandleManaCrystalBroken;
            _subscribedWorld.OnMagmaVolatileDetonated += HandleMagmaDetonated;
        }

        public void PlayFootstep(BlockType surface, Vector3 pos)
        {
            AudioClip clip;
            float vol;
            switch (surface)
            {
                case BlockType.Stone:
                case BlockType.DarkStone:
                case BlockType.Bedrock:
                    clip = _stepStoneClip;
                    vol = 0.48f;
                    break;
                case BlockType.Ice:
                    clip = _stepIceClip;
                    vol = 0.45f;
                    break;
                case BlockType.Mud:
                    clip = _stepMudClip;
                    vol = 0.52f;
                    break;
                default:
                    clip = _stepSoftClip;
                    vol = 0.36f;
                    break;
            }

            PlayOneShot3D(clip, pos, vol, Random.Range(0.90f, 1.10f), 14f);
        }

        public void PlaySplash(Vector3 pos) => PlayOneShot3D(_splashClip, pos, 0.75f, Random.Range(0.90f, 1.12f), 16f);
        public void PlaySwimStroke(Vector3 pos) => PlayOneShot3D(_swimStrokeClip, pos, 0.42f, Random.Range(0.90f, 1.12f), 12f);
        public void PlayMantleGrab(Vector3 pos) => PlayOneShot3D(_mantleGrabClip, pos, 0.55f, Random.Range(0.92f, 1.08f), 12f);
        public void PlayMonolithHumPulse(Vector3 pos, bool isMana) => PlayOneShot3D(_monolithHumClip, pos, 0.30f, isMana ? Random.Range(1.06f, 1.14f) : Random.Range(0.84f, 0.92f), 12f);
        public void PlayWindLaunch(Vector3 pos) => PlayOneShot3D(_windLaunchClip, pos, 0.85f, Random.Range(0.95f, 1.10f), 14f);
        public void PlayPortalWarp(Vector3 pos) => PlayOneShot3D(_portalWarpClip, pos, 0.90f, Random.Range(0.94f, 1.06f), 14f);
        public void PlayMushroomBounce(Vector3 pos) => PlayOneShot3D(_mushroomBounceClip, pos, 0.82f, Random.Range(0.92f, 1.12f), 14f);
        public void PlaySporeBurst(Vector3 pos) => PlayOneShot3D(_sporeBurstClip, pos, 0.78f, Random.Range(0.90f, 1.10f), 14f);
        public void PlayResonanceChime(Vector3 pos) => PlayOneShot3D(_resonanceChimeClip, pos, 1.0f, Random.Range(0.97f, 1.03f), 68f);
        public void PlayAltarBuff(Vector3 pos) => PlayOneShot3D(_altarBuffClip, pos, 0.88f, Random.Range(0.98f, 1.04f), 14f);
        public void PlayPageFlip(Vector3 pos) => PlayOneShot3D(_pageFlipClip, pos, 0.48f, Random.Range(0.94f, 1.08f), 12f);

        public void SetUnderwaterMuffle(bool submerged)
        {
            if (_underwaterFilter == null && Camera.main != null)
            {
                _underwaterFilter = Camera.main.GetComponent<AudioLowPassFilter>()
                    ?? Camera.main.gameObject.AddComponent<AudioLowPassFilter>();
            }
            if (_underwaterFilter != null)
            {
                _underwaterFilter.enabled = submerged;
                _underwaterFilter.cutoffFrequency = submerged ? 520f : 22000f;
            }
        }

        private void HandleBlocksExploded(Vector3 center, int count)
        {
            float vol = Mathf.Clamp(0.45f + count * 0.012f, 0.45f, 1.0f);
            float pitch = Mathf.Clamp(1.06f - count * 0.004f, 0.85f, 1.10f) * Random.Range(0.95f, 1.05f);
            PlayOneShot3D(_explosionCrumbleClip, center, vol, pitch, 48f);
        }

        private void HandleManaCrystalBroken(Vector3 pos)
        {
            PlayOneShot3D(_manaCrystalClip, pos, 0.80f, Random.Range(0.94f, 1.08f), 32f);
        }

        private void HandleMagmaDetonated(Vector3 pos)
        {
            PlayOneShot3D(_magmaDetonateClip, pos, 0.90f, Random.Range(0.90f, 1.10f), 50f);
        }

        private void PlayOneShot3D(AudioClip clip, Vector3 pos, float volume, float pitch, float maxDist)
        {
            if (clip == null) return;
            GameObject go = new GameObject("VoxelSfx");
            go.transform.position = pos;
            AudioSource src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.volume = volume;
            src.pitch = pitch;
            src.spatialBlend = 1f;
            src.minDistance = 2.5f;
            src.maxDistance = maxDist;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.Play();
            Destroy(go, clip.length / Mathf.Max(0.25f, pitch) + 0.08f);
        }

        private void GenerateProceduralClips()
        {
            _stepSoftClip = BuildFilteredNoiseClip("Step_Soft", 0.11f, lowPassAlpha: 0.14f, baseFreq: 110f, toneMix: 0.25f);
            _stepStoneClip = BuildFilteredNoiseClip("Step_Stone", 0.09f, lowPassAlpha: 0.65f, baseFreq: 520f, toneMix: 0.35f);
            _stepIceClip = BuildCrystalClip("Step_Ice", 0.12f, 1680f, 2420f, noiseMix: 0.32f);
            _stepMudClip = BuildFilteredNoiseClip("Step_Mud", 0.16f, lowPassAlpha: 0.08f, baseFreq: 72f, toneMix: 0.45f);
            _explosionCrumbleClip = BuildExplosionClip("Voxel_Crumble", 0.55f, punchFreq: 68f, rumbleMix: 0.65f);
            _manaCrystalClip = BuildCrystalClip("Voxel_ManaCrystal", 0.42f, 880f, 1320f, noiseMix: 0.08f);
            _magmaDetonateClip = BuildExplosionClip("Voxel_MagmaBlast", 0.36f, punchFreq: 115f, rumbleMix: 0.45f);
            _pageFlipClip = BuildFilteredNoiseClip("Grimoire_PageFlip", 0.14f, lowPassAlpha: 0.52f, baseFreq: 420f, toneMix: 0.12f);
            _splashClip = BuildFilteredNoiseClip("Voxel_Splash", 0.38f, lowPassAlpha: 0.38f, baseFreq: 180f, toneMix: 0.15f);
            _swimStrokeClip = BuildFilteredNoiseClip("Voxel_Swim", 0.22f, lowPassAlpha: 0.22f, baseFreq: 130f, toneMix: 0.20f);
            _mantleGrabClip = BuildFilteredNoiseClip("Voxel_Mantle", 0.14f, lowPassAlpha: 0.32f, baseFreq: 210f, toneMix: 0.30f);
            _monolithHumClip = BuildCrystalClip("Voxel_MonolithHum", 0.55f, 440f, 660f, noiseMix: 0.02f);
            _windLaunchClip = BuildSweepClip("Voxel_WindLaunch", 0.45f, 180f, 760f, noiseMix: 0.55f);
            _portalWarpClip = BuildSweepClip("Voxel_PortalWarp", 0.52f, 320f, 1280f, noiseMix: 0.12f);
            _mushroomBounceClip = BuildSweepClip("Voxel_Bounce", 0.30f, 140f, 460f, noiseMix: 0.06f);
            _sporeBurstClip = BuildFilteredNoiseClip("Voxel_SporeBurst", 0.48f, lowPassAlpha: 0.26f, baseFreq: 95f, toneMix: 0.15f);
            _resonanceChimeClip = BuildCrystalClip("Voxel_ResonanceChime", 1.35f, 1046.5f, 1568f, noiseMix: 0.01f);
            _altarBuffClip = BuildSweepClip("Voxel_AltarBuff", 0.60f, 440f, 1320f, noiseMix: 0.04f);
        }

        private static AudioClip BuildSweepClip(string name, float duration, float startFreq, float endFreq, float noiseMix)
        {
            int len = Mathf.Max(64, Mathf.RoundToInt(SampleRate * duration));
            float[] data = new float[len];
            System.Random rng = new System.Random(name.GetHashCode());
            float phase = 0f;
            float lp = 0f;

            for (int i = 0; i < len; i++)
            {
                float t = (float)i / len;
                float env = Mathf.Sin(Mathf.Min(1f, t * 6f) * Mathf.PI * 0.5f) * Mathf.Pow(1f - t, 1.5f);
                float freq = Mathf.Lerp(startFreq, endFreq, t * t);
                phase += 2f * Mathf.PI * freq / SampleRate;
                float tone = Mathf.Sin(phase) * 0.7f + Mathf.Sin(phase * 1.5f) * 0.3f;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += 0.25f * (white - lp);
                data[i] = Mathf.Clamp((tone * (1f - noiseMix) + lp * noiseMix) * env * 1.25f, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create(name, len, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildFilteredNoiseClip(string name, float duration, float lowPassAlpha, float baseFreq, float toneMix)
        {
            int len = Mathf.Max(64, Mathf.RoundToInt(SampleRate * duration));
            float[] data = new float[len];
            System.Random rng = new System.Random(name.GetHashCode());
            float lp = 0f;

            for (int i = 0; i < len; i++)
            {
                float t = (float)i / len;
                float env = Mathf.Sin(Mathf.Min(1f, t * 8f) * Mathf.PI * 0.5f) * Mathf.Pow(1f - t, 2.2f);
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += lowPassAlpha * (white - lp);
                float tone = Mathf.Sin(2f * Mathf.PI * baseFreq * (1f - t * 0.35f) * (i / (float)SampleRate));
                data[i] = Mathf.Clamp((lp * (1f - toneMix) + tone * toneMix) * env * 1.4f, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create(name, len, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildCrystalClip(string name, float duration, float freqA, float freqB, float noiseMix)
        {
            int len = Mathf.Max(64, Mathf.RoundToInt(SampleRate * duration));
            float[] data = new float[len];
            System.Random rng = new System.Random(name.GetHashCode());

            for (int i = 0; i < len; i++)
            {
                float t = (float)i / len;
                float sec = i / (float)SampleRate;
                float env = Mathf.Pow(1f - t, 2.0f);
                float s1 = Mathf.Sin(2f * Mathf.PI * freqA * sec);
                float s2 = Mathf.Sin(2f * Mathf.PI * freqB * sec) * 0.65f;
                float s3 = Mathf.Sin(2f * Mathf.PI * (freqB * 1.5f) * sec) * 0.35f;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0) * noiseMix;
                data[i] = Mathf.Clamp(((s1 + s2 + s3) * 0.45f + noise) * env, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create(name, len, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildExplosionClip(string name, float duration, float punchFreq, float rumbleMix)
        {
            int len = Mathf.Max(64, Mathf.RoundToInt(SampleRate * duration));
            float[] data = new float[len];
            System.Random rng = new System.Random(name.GetHashCode());
            float lp = 0f;

            for (int i = 0; i < len; i++)
            {
                float t = (float)i / len;
                float sec = i / (float)SampleRate;
                float env = Mathf.Pow(1f - t, 1.8f);
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += 0.18f * (white - lp);
                float bass = Mathf.Sin(2f * Mathf.PI * punchFreq * Mathf.Pow(1f - t * 0.7f, 1.5f) * sec);
                float crackle = t > 0.12f ? white * 0.35f * Mathf.Pow(1f - t, 1.2f) : 0f;
                data[i] = Mathf.Clamp((bass * (1f - rumbleMix) + lp * rumbleMix + crackle) * env * 1.5f, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create(name, len, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
