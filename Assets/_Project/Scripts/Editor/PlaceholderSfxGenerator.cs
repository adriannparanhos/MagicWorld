#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace MagicWorld.EditorTools
{
    /// <summary>
    /// Editor Tool: sintetiza arquivos .wav limpos em Assets/_Project/Audio/SFX/Placeholders/
    /// (e cópias de movimentação em Resources/Audio/ para auto-carregamento no Player)
    /// para qualquer categoria de SFX que não exista nos pacotes importados.
    /// </summary>
    public static class PlaceholderSfxGenerator
    {
        public const string PlaceholderDir = "Assets/_Project/Audio/SFX/Placeholders";
        public const string ResourcesAudioDir = "Assets/_Project/Resources/Audio";
        public const string ResourcesFootstepsDir = "Assets/_Project/Resources/Audio/Footsteps";
        private const int SampleRate = 44100;

        [MenuItem("MagicWorld/Setup/Generate Placeholder SFX")]
        public static void GenerateAllPlaceholderSfx()
        {
            EnsureDir(PlaceholderDir);
            EnsureDir(ResourcesAudioDir);
            EnsureDir(ResourcesFootstepsDir);

            // 1. 4 Variações de Passos (ruído filtrado grave + transiente seco)
            for (int i = 1; i <= 4; i++)
            {
                float[] samples = SynthesizeFootstep(seed: 100 + i * 37, pitchOffset: 0.90f + i * 0.05f);
                WriteWav($"{PlaceholderDir}/Footstep_0{i}.wav", samples);
                WriteWav($"{ResourcesFootstepsDir}/Footstep_0{i}.wav", samples);
            }

            // 2. Dash (sweep rápido de ar + impacto sutil)
            float[] dash = SynthesizeDash();
            WriteWav($"{PlaceholderDir}/Player_Dash.wav", dash);
            WriteWav($"{ResourcesAudioDir}/Player_Dash.wav", dash);

            // 3. Loop de Voo / Levitação (brisa etérea + hum suave seamless)
            float[] flightLoop = SynthesizeLoop(2.0f, baseFreq: 110f, overtoneFreq: 220f, noiseAmount: 0.28f, lfoHz: 1.5f, lpCutoff: 0.14f, seed: 555);
            WriteWav($"{PlaceholderDir}/Player_Flight_Loop.wav", flightLoop);
            WriteWav($"{ResourcesAudioDir}/Player_Flight_Loop.wav", flightLoop);

            // 4. 7 Loops Elementais contínuos para SpellAudioProfile.loopEffectClip
            WriteWav($"{PlaceholderDir}/Spell_Loop_Ignis.wav",  SynthesizeLoop(2.0f, 82f, 165f, 0.55f, 3.0f, 0.22f, 701));
            WriteWav($"{PlaceholderDir}/Spell_Loop_Aqua.wav",   SynthesizeLoop(2.0f, 140f, 290f, 0.45f, 2.0f, 0.28f, 702));
            WriteWav($"{PlaceholderDir}/Spell_Loop_Terra.wav",  SynthesizeLoop(2.0f, 52f, 96f, 0.35f, 1.0f, 0.09f, 703));
            WriteWav($"{PlaceholderDir}/Spell_Loop_Ventus.wav", SynthesizeLoop(2.0f, 180f, 360f, 0.60f, 2.5f, 0.32f, 704));
            WriteWav($"{PlaceholderDir}/Spell_Loop_Gravis.wav", SynthesizeLoop(2.0f, 44f, 66f, 0.18f, 1.5f, 0.07f, 705));
            WriteWav($"{PlaceholderDir}/Spell_Loop_Lux.wav",    SynthesizeLoop(2.0f, 330f, 660f, 0.10f, 2.0f, 0.45f, 706));
            WriteWav($"{PlaceholderDir}/Spell_Loop_Umbra.wav",  SynthesizeLoop(2.0f, 62f, 93f, 0.26f, 1.0f, 0.12f, 707));

            AssetDatabase.Refresh();
            Debug.Log($"[PlaceholderSfxGenerator] Gerados 13 arquivos .wav sintetizados em '{PlaceholderDir}' + Resources/Audio/!");
        }

        private static float[] SynthesizeFootstep(int seed, float pitchOffset)
        {
            int count = (int)(SampleRate * 0.14f);
            float[] data = new float[count];
            System.Random rng = new System.Random(seed);
            float lp = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)SampleRate;
                float env = Mathf.Exp(-t * 32f);
                float thud = Mathf.Sin(2f * Mathf.PI * (95f * pitchOffset * Mathf.Exp(-t * 14f)) * t);
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (noise - lp) * 0.18f;
                data[i] = Mathf.Clamp((thud * 0.55f + lp * 0.45f) * env * 0.85f, -1f, 1f);
            }
            return data;
        }

        private static float[] SynthesizeDash()
        {
            int count = (int)(SampleRate * 0.28f);
            float[] data = new float[count];
            System.Random rng = new System.Random(2026);
            float lp = 0f;
            float phase = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)SampleRate;
                float norm = i / (float)count;
                float env = Mathf.Sin(norm * Mathf.PI) * Mathf.Exp(-t * 4.5f);
                float freq = Mathf.Lerp(520f, 140f, norm);
                phase += 2f * Mathf.PI * freq / SampleRate;
                float sweep = Mathf.Sin(phase) * 0.35f;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (noise - lp) * Mathf.Lerp(0.45f, 0.12f, norm);
                data[i] = Mathf.Clamp((sweep + lp * 0.85f) * env * 0.9f, -1f, 1f);
            }
            return data;
        }

        private static float[] SynthesizeLoop(float seconds, float baseFreq, float overtoneFreq, float noiseAmount, float lfoHz, float lpCutoff, int seed)
        {
            int count = (int)(SampleRate * seconds);
            float[] data = new float[count];
            System.Random rng = new System.Random(seed);
            float lp = 0f;

            // Ajusta frequências para múltiplos inteiros do ciclo total -> loop 100% sem clique!
            float bFreq = Mathf.Round(baseFreq * seconds) / seconds;
            float oFreq = Mathf.Round(overtoneFreq * seconds) / seconds;
            float lFreq = Mathf.Max(1f, Mathf.Round(lfoHz * seconds)) / seconds;

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)SampleRate;
                float lfo = 0.78f + 0.22f * Mathf.Sin(2f * Mathf.PI * lFreq * t);
                float tone = Mathf.Sin(2f * Mathf.PI * bFreq * t) * 0.45f +
                             Mathf.Sin(2f * Mathf.PI * oFreq * t) * 0.22f;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (noise - lp) * lpCutoff;
                data[i] = Mathf.Clamp((tone * (1f - noiseAmount * 0.5f) + lp * noiseAmount) * lfo * 0.65f, -1f, 1f);
            }

            // Crossfade nas bordas para garantir loop perfeitamente suave
            int fadeSamples = Mathf.Min(1024, count / 10);
            for (int i = 0; i < fadeSamples; i++)
            {
                float alpha = i / (float)fadeSamples;
                data[i] = Mathf.Lerp(data[count - fadeSamples + i], data[i], alpha);
            }
            return data;
        }

        private static void WriteWav(string assetPath, float[] samples)
        {
            using (FileStream fs = new FileStream(assetPath, FileMode.Create, FileAccess.Write))
            using (BinaryWriter bw = new BinaryWriter(fs))
            {
                int byteRate = SampleRate * 2;
                int dataSize = samples.Length * 2;
                bw.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
                bw.Write(36 + dataSize);
                bw.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
                bw.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
                bw.Write(16);
                bw.Write((short)1); // PCM
                bw.Write((short)1); // Mono
                bw.Write(SampleRate);
                bw.Write(byteRate);
                bw.Write((short)2);
                bw.Write((short)16);
                bw.Write(System.Text.Encoding.ASCII.GetBytes("data"));
                bw.Write(dataSize);

                for (int i = 0; i < samples.Length; i++)
                {
                    short val = (short)Mathf.Clamp(Mathf.RoundToInt(samples[i] * 32767f), short.MinValue, short.MaxValue);
                    bw.Write(val);
                }
            }
        }

        private static void EnsureDir(string dir)
        {
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
        }
    }
}
#endif
