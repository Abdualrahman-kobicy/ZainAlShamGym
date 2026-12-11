using System.IO;
using System.Media;
using Microsoft.Extensions.Logging;
using ZainAlShamGym.Application.Interfaces;

namespace ZainAlShamGym.Infrastructure.Services;

public sealed class AudioAlertService : IAudioAlertService
{
    private const int SampleRate = 44100;

    private readonly ILogger<AudioAlertService> _logger;
    private readonly object _playLock = new();
    private readonly byte[] _successWavBytes;
    private readonly byte[] _errorWavBytes;
    private readonly byte[] _tapWavBytes;

    private SoundPlayer? _activePlayer;
    private int _disposed;

    public AudioAlertService(ILogger<AudioAlertService> logger)
    {
        _logger = logger;
        _successWavBytes = BuildSuccessChimeWav();
        _errorWavBytes = BuildErrorAlertWav();
        _tapWavBytes = BuildTapPipWav();
    }

    public bool IsMuted { get; set; }

    public Task PlaySuccessAsync(CancellationToken ct = default) =>
        PlayWaveBytesAsync(_successWavBytes, ct);

    public Task PlayErrorAsync(CancellationToken ct = default) =>
        PlayWaveBytesAsync(_errorWavBytes, ct);

    public Task PlayTapAsync(CancellationToken ct = default) =>
        PlayWaveBytesAsync(_tapWavBytes, ct);

    private Task PlayWaveBytesAsync(byte[] wavBytes, CancellationToken ct)
    {
        if (IsMuted || Volatile.Read(ref _disposed) == 1 || ct.IsCancellationRequested)
        {
            return Task.CompletedTask;
        }

        return Task.Run(() =>
        {
            if (IsMuted || Volatile.Read(ref _disposed) == 1 || ct.IsCancellationRequested)
            {
                return;
            }

            lock (_playLock)
            {
                if (IsMuted || Volatile.Read(ref _disposed) == 1)
                {
                    return;
                }

                try
                {
                    _activePlayer?.Stop();
                    _activePlayer?.Dispose();

                    using var stream = new MemoryStream(wavBytes, writable: false);
                    var player = new SoundPlayer(stream);
                    player.Load();
                    player.Play();
                    _activePlayer = player;
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "Unable to play audio alert on current Windows audio device.");
                }
            }
        }, ct);
    }

    private static byte[] BuildSuccessChimeWav()
    {
        // Pleasant ascending major chord arpeggio (C5 -> E5 -> G5)
        var notes = new (double FrequencyHz, int DurationMs, double Gain)[]
        {
            (523.25, 110, 0.32),
            (659.25, 110, 0.34),
            (783.99, 220, 0.38)
        };

        return SynthesizeSequenceWav(notes, gapMs: 15);
    }

    private static byte[] BuildErrorAlertWav()
    {
        // Distinct warning double-buzz descending tone
        var notes = new (double FrequencyHz, int DurationMs, double Gain)[]
        {
            (310.0, 170, 0.42),
            (220.0, 260, 0.44)
        };

        return SynthesizeSequenceWav(notes, gapMs: 55);
    }

    private static byte[] BuildTapPipWav()
    {
        var notes = new (double FrequencyHz, int DurationMs, double Gain)[]
        {
            (880.0, 70, 0.25)
        };

        return SynthesizeSequenceWav(notes, gapMs: 0);
    }

    private static byte[] SynthesizeSequenceWav(
        IReadOnlyList<(double FrequencyHz, int DurationMs, double Gain)> notes,
        int gapMs)
    {
        var gapSamples = (int)(SampleRate * (gapMs / 1000.0));
        var totalSamples = 0;

        for (var i = 0; i < notes.Count; i++)
        {
            totalSamples += (int)(SampleRate * (notes[i].DurationMs / 1000.0));
            if (i < notes.Count - 1)
            {
                totalSamples += gapSamples;
            }
        }

        var pcm = new short[totalSamples];
        var cursor = 0;

        for (var i = 0; i < notes.Count; i++)
        {
            var (freq, durationMs, gain) = notes[i];
            var noteSamples = (int)(SampleRate * (durationMs / 1000.0));
            var attackSamples = Math.Max(1, (int)(SampleRate * 0.012));
            var releaseSamples = Math.Max(1, (int)(SampleRate * 0.045));

            for (var s = 0; s < noteSamples; s++)
            {
                var t = s / (double)SampleRate;
                var fundamental = Math.Sin(2.0 * Math.PI * freq * t);
                var harmonic = 0.22 * Math.Sin(2.0 * Math.PI * (freq * 2.0) * t);
                var rawWave = fundamental + harmonic;

                double envelope = 1.0;
                if (s < attackSamples)
                {
                    envelope = s / (double)attackSamples;
                }
                else if (s > noteSamples - releaseSamples)
                {
                    envelope = Math.Max(0.0, (noteSamples - s) / (double)releaseSamples);
                }

                var sampleVal = rawWave * gain * envelope;
                pcm[cursor + s] = (short)Math.Clamp(sampleVal * short.MaxValue, short.MinValue, short.MaxValue);
            }

            cursor += noteSamples;
            if (i < notes.Count - 1)
            {
                cursor += gapSamples;
            }
        }

        return EncodePcm16MonoWav(pcm, SampleRate);
    }

    private static byte[] EncodePcm16MonoWav(short[] samples, int sampleRate)
    {
        const short channels = 1;
        const short bitsPerSample = 16;
        var byteRate = sampleRate * channels * (bitsPerSample / 8);
        var blockAlign = (short)(channels * (bitsPerSample / 8));
        var dataByteLength = samples.Length * sizeof(short);

        using var ms = new MemoryStream(44 + dataByteLength);
        using var writer = new BinaryWriter(ms);

        writer.Write("RIFF"u8);
        writer.Write(36 + dataByteLength);
        writer.Write("WAVE"u8);

        writer.Write("fmt "u8);
        writer.Write(16); // PCM chunk size
        writer.Write((short)1); // AudioFormat = PCM
        writer.Write(channels);
        writer.Write(sampleRate);
        writer.Write(byteRate);
        writer.Write(blockAlign);
        writer.Write(bitsPerSample);

        writer.Write("data"u8);
        writer.Write(dataByteLength);

        foreach (var sample in samples)
        {
            writer.Write(sample);
        }

        writer.Flush();
        return ms.ToArray();
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        lock (_playLock)
        {
            try
            {
                _activePlayer?.Stop();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Unable to stop the active audio alert during shutdown.");
            }

            try
            {
                _activePlayer?.Dispose();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Unable to dispose the active audio alert during shutdown.");
            }
            finally
            {
                _activePlayer = null;
            }
        }

        GC.SuppressFinalize(this);
    }
}
