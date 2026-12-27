using System;
using System.IO;
using System.Media;
using System.Threading.Tasks;

namespace KarMasaustu.Engine;

/// <summary>
/// Generates gentle, warm procedural winter sound effects in memory (zero external audio files needed).
/// </summary>
public sealed class SoundFx : IDisposable
{
    private readonly byte[] _snowPoofWav;
    private readonly byte[] _snowmanBuildWav;
    private readonly byte[] _hatPopWav;
    private readonly byte[] _chimeWav;
    private readonly byte[] _plowHornWav;
    private DateTime _lastPlayUtc = DateTime.MinValue;

    public SoundFx()
    {
        _snowPoofWav = GenerateNoiseBurstWav(0.11f, 0.14f, lowPass: 0.22f);
        _snowmanBuildWav = GenerateToneChordWav(new[] { 523.25f, 659.25f, 783.99f }, 0.22f, 0.11f);
        _hatPopWav = GeneratePitchSweepWav(340f, 690f, 0.10f, 0.10f);
        _chimeWav = GenerateToneChordWav(new[] { 880f, 1318.5f, 1760f }, 0.28f, 0.08f);
        _plowHornWav = GeneratePitchSweepWav(165f, 152f, 0.26f, 0.10f);
    }

    public void PlaySnowPoof(bool enabled) => PlayAsync(enabled, _snowPoofWav, 55);
    public void PlaySnowmanBuilt(bool enabled) => PlayAsync(enabled, _snowmanBuildWav, 100);
    public void PlayHatPop(bool enabled) => PlayAsync(enabled, _hatPopWav, 80);
    public void PlayChime(bool enabled) => PlayAsync(enabled, _chimeWav, 120);
    public void PlayPlowHorn(bool enabled) => PlayAsync(enabled, _plowHornWav, 300);

    private void PlayAsync(bool enabled, byte[] wavData, int minGapMs)
    {
        if (!enabled) return;
        var now = DateTime.UtcNow;
        if ((now - _lastPlayUtc).TotalMilliseconds < minGapMs) return;
        _lastPlayUtc = now;

        Task.Run(() =>
        {
            try
            {
                using var ms = new MemoryStream(wavData, writable: false);
                using var player = new SoundPlayer(ms);
                player.PlaySync();
            }
            catch
            {
                // Ignore audio device errors silently
            }
        });
    }

    private static byte[] GenerateNoiseBurstWav(float durationSec, float volume, float lowPass)
    {
        const int sampleRate = 22050;
        int samples = (int)(sampleRate * durationSec);
        short[] pcm = new short[samples];
        var rng = new Random(42);
        float filtered = 0f;

        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / samples;
            float env = MathF.Sin(t * MathF.PI) * (1f - t * 0.45f);
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            filtered += lowPass * (white - filtered);
            pcm[i] = (short)Math.Clamp(filtered * env * volume * short.MaxValue, short.MinValue, short.MaxValue);
        }
        return WrapPcm16Mono(pcm, sampleRate);
    }

    private static byte[] GeneratePitchSweepWav(float startHz, float endHz, float durationSec, float volume)
    {
        const int sampleRate = 22050;
        int samples = (int)(sampleRate * durationSec);
        short[] pcm = new short[samples];
        float phase = 0f;

        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / samples;
            float freq = startHz + (endHz - startHz) * t;
            phase += 2f * MathF.PI * freq / sampleRate;
            float env = MathF.Min(1f, t * 14f) * MathF.Pow(1f - t, 1.6f);
            float s = MathF.Sin(phase) * 0.8f + MathF.Sin(phase * 2f) * 0.2f;
            pcm[i] = (short)Math.Clamp(s * env * volume * short.MaxValue, short.MinValue, short.MaxValue);
        }
        return WrapPcm16Mono(pcm, sampleRate);
    }

    private static byte[] GenerateToneChordWav(float[] freqs, float durationSec, float volume)
    {
        const int sampleRate = 22050;
        int samples = (int)(sampleRate * durationSec);
        short[] pcm = new short[samples];

        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / samples;
            float env = MathF.Min(1f, t * 25f) * MathF.Exp(-t * 5.2f);
            float sum = 0f;
            for (int f = 0; f < freqs.Length; f++)
            {
                float delay = f * 0.04f;
                if (t < delay) continue;
                float lt = (t - delay) / (1f - delay);
                sum += MathF.Sin(2f * MathF.PI * freqs[f] * (i / (float)sampleRate)) * MathF.Exp(-lt * 3.5f);
            }
            sum /= freqs.Length;
            pcm[i] = (short)Math.Clamp(sum * env * volume * short.MaxValue, short.MinValue, short.MaxValue);
        }
        return WrapPcm16Mono(pcm, sampleRate);
    }

    private static byte[] WrapPcm16Mono(short[] pcm, int sampleRate)
    {
        int dataBytes = pcm.Length * 2;
        using var ms = new MemoryStream(44 + dataBytes);
        using var bw = new BinaryWriter(ms);
        bw.Write("RIFF"u8);
        bw.Write(36 + dataBytes);
        bw.Write("WAVE"u8);
        bw.Write("fmt "u8);
        bw.Write(16);
        bw.Write((short)1); // PCM
        bw.Write((short)1); // Mono
        bw.Write(sampleRate);
        bw.Write(sampleRate * 2);
        bw.Write((short)2);
        bw.Write((short)16);
        bw.Write("data"u8);
        bw.Write(dataBytes);
        for (int i = 0; i < pcm.Length; i++)
            bw.Write(pcm[i]);
        return ms.ToArray();
    }

    public void Dispose() { }
}
