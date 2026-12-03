using System;
using System.IO;
using System.Media;
using System.Threading.Tasks;

namespace UniKeySmart.Services;

public static class SoundService
{
    private static readonly byte[] EnableWav = BuildTwoToneWav(587.33, 880.0, 55, 0.16);  // D5 -> A5 (gentle rise)
    private static readonly byte[] DisableWav = BuildTwoToneWav(783.99, 523.25, 55, 0.16); // G5 -> C5 (gentle fall)

    public static void PlayToggleSound(bool vietnameseEnabled)
    {
        byte[] wav = vietnameseEnabled ? EnableWav : DisableWav;
        Task.Run(() =>
        {
            try
            {
                using var ms = new MemoryStream(wav, writable: false);
                using var player = new SoundPlayer(ms);
                player.PlaySync();
            }
            catch
            {
                // Ignore audio device errors
            }
        });
    }

    private static byte[] BuildTwoToneWav(double freq1, double freq2, int noteDurationMs, double volume)
    {
        const int sampleRate = 44100;
        const short channels = 1;
        const short bitsPerSample = 16;

        int noteSamples = sampleRate * noteDurationMs / 1000;
        int totalSamples = noteSamples * 2;
        int dataSize = totalSamples * (bitsPerSample / 8);

        using var ms = new MemoryStream(44 + dataSize);
        using var bw = new BinaryWriter(ms);

        // RIFF header
        bw.Write("RIFF"u8);
        bw.Write(36 + dataSize);
        bw.Write("WAVE"u8);

        // fmt chunk
        bw.Write("fmt "u8);
        bw.Write(16);
        bw.Write((short)1); // PCM
        bw.Write(channels);
        bw.Write(sampleRate);
        bw.Write(sampleRate * channels * (bitsPerSample / 8));
        bw.Write((short)(channels * (bitsPerSample / 8)));
        bw.Write(bitsPerSample);

        // data chunk
        bw.Write("data"u8);
        bw.Write(dataSize);

        WriteToneSamples(bw, freq1, noteSamples, sampleRate, volume);
        WriteToneSamples(bw, freq2, noteSamples, sampleRate, volume);

        bw.Flush();
        return ms.ToArray();
    }

    private static void WriteToneSamples(BinaryWriter bw, double freq, int count, int sampleRate, double volume)
    {
        int fadeSamples = Math.Min(count / 3, sampleRate * 12 / 1000);
        for (int i = 0; i < count; i++)
        {
            double env = 1.0;
            if (i < fadeSamples)
            {
                env = (double)i / fadeSamples;
            }
            else if (i > count - fadeSamples)
            {
                env = (double)(count - i) / fadeSamples;
            }

            double sample = Math.Sin(2.0 * Math.PI * freq * i / sampleRate) * volume * env;
            short pcm = (short)(sample * short.MaxValue);
            bw.Write(pcm);
        }
    }
}
