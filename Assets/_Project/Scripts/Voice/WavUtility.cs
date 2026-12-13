using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace MagicWorld.Voice
{
    public static class WavUtility
    {
        private const int HeaderSize = 44;

        public static byte[] EncodeToWav16kMono(AudioClip clip, int recordedSamples, float silenceThreshold = 0.01f)
        {
            if (clip == null || recordedSamples <= 0)
            {
                return Array.Empty<byte>();
            }

            int channels = clip.channels;
            int sampleCount = Mathf.Min(recordedSamples, clip.samples);
            float[] rawData = new float[sampleCount * channels];
            clip.GetData(rawData, 0);

            // Downmix to mono
            float[] monoSamples = new float[sampleCount];
            if (channels == 1)
            {
                Array.Copy(rawData, monoSamples, sampleCount);
            }
            else
            {
                for (int i = 0; i < sampleCount; i++)
                {
                    float sum = 0f;
                    for (int ch = 0; ch < channels; ch++)
                    {
                        sum += rawData[i * channels + ch];
                    }
                    monoSamples[i] = sum / channels;
                }
            }

            // Trim leading & trailing silence (keep 10ms padding so phonemes aren't clipped)
            int startIdx = 0;
            while (startIdx < sampleCount && Mathf.Abs(monoSamples[startIdx]) < silenceThreshold)
            {
                startIdx++;
            }

            int endIdx = sampleCount - 1;
            while (endIdx > startIdx && Mathf.Abs(monoSamples[endIdx]) < silenceThreshold)
            {
                endIdx--;
            }

            int padSamples = Mathf.Max(160, clip.frequency / 100);
            int trimmedStart = startIdx < endIdx ? Mathf.Max(0, startIdx - padSamples) : 0;
            int trimmedEnd = startIdx < endIdx ? Mathf.Min(sampleCount - 1, endIdx + padSamples) : sampleCount - 1;
            int trimmedLength = Mathf.Max(1, trimmedEnd - trimmedStart + 1);

            int sampleRate = clip.frequency;
            int byteLength = trimmedLength * 2;

            using MemoryStream ms = new MemoryStream(HeaderSize + byteLength);
            using BinaryWriter writer = new BinaryWriter(ms, Encoding.ASCII);

            // RIFF header
            writer.Write(Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(HeaderSize + byteLength - 8);
            writer.Write(Encoding.ASCII.GetBytes("WAVE"));

            // fmt chunk
            writer.Write(Encoding.ASCII.GetBytes("fmt "));
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(sampleRate);
            writer.Write(sampleRate * 2);
            writer.Write((short)2);
            writer.Write((short)16);

            // data chunk
            writer.Write(Encoding.ASCII.GetBytes("data"));
            writer.Write(byteLength);

            for (int i = trimmedStart; i <= trimmedEnd; i++)
            {
                float clamped = Mathf.Clamp(monoSamples[i], -1f, 1f);
                short pcm = (short)Mathf.RoundToInt(clamped * short.MaxValue);
                writer.Write(pcm);
            }

            writer.Flush();
            return ms.ToArray();
        }
    }
}
