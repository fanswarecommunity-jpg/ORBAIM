using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ORBAIM.Audio;

/// <summary>
/// Non-blocking native Win32 PCM audio synthesizer. Pre-builds and pins in-memory WAV buffers once,
/// and dispatches PlaySoundW calls on a dedicated background audio thread so shooting or continuous
/// tracking never stalls the OpenGL render / raw-input thread.
/// </summary>
public sealed class NativeSoundEngine : IDisposable
{
    private const uint SND_ASYNC = 0x0001;
    private const uint SND_NODEFAULT = 0x0002;
    private const uint SND_MEMORY = 0x0004;

    private const int CueNone = 0;
    private const int CueHit = 1;
    private const int CueDestroy = 2;
    private const int CueMiss = 3;
    private const int CueComplete = 4;
    private const int CueSlide = 5;
    private const int CueDamage = 6;

    [DllImport("winmm.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool PlaySound(IntPtr pszSound, IntPtr hmod, uint fdwSound);

    private sealed class PinnedWav : IDisposable
    {
        public byte[] Bytes { get; }
        public IntPtr Ptr { get; }
        private GCHandle _handle;
        private bool _pinned;

        public PinnedWav(byte[] bytes)
        {
            Bytes = bytes;
            _handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            _pinned = true;
            Ptr = _handle.AddrOfPinnedObject();
        }

        public void Dispose()
        {
            if (_pinned)
            {
                _handle.Free();
                _pinned = false;
            }
        }
    }

    private float _masterVolume = 0.65f;
    private volatile PinnedWav? _hitWav;
    private volatile PinnedWav? _destroyWav;
    private volatile PinnedWav? _missWav;
    private volatile PinnedWav? _completeWav;
    private volatile PinnedWav? _slideWav;
    private volatile PinnedWav? _damageWav;

    private readonly AutoResetEvent _signal = new(false);
    private readonly Thread _worker;
    private readonly object _swapLock = new();
    private volatile bool _disposed;
    private int _pendingCue;
    private long _lastHitTickMs;

    public NativeSoundEngine()
    {
        RebuildBuffers();
        _worker = new Thread(AudioLoop)
        {
            IsBackground = true,
            Name = "ORBAIM.AudioWorker",
            Priority = ThreadPriority.BelowNormal
        };
        _worker.Start();
    }

    public void SetVolume(float volume)
    {
        float clamped = Math.Clamp(volume, 0f, 1f);
        if (MathF.Abs(clamped - _masterVolume) > 0.01f)
        {
            _masterVolume = clamped;
            RebuildBuffers();
        }
    }

    public void PlayHit(bool destroyed)
    {
        if (_disposed || _masterVolume <= 0.01f) return;

        long nowMs = Stopwatch.GetTimestamp() * 1000L / Stopwatch.Frequency;
        if (!destroyed && (nowMs - Volatile.Read(ref _lastHitTickMs)) < 90)
            return;

        Volatile.Write(ref _lastHitTickMs, nowMs);
        EnqueueCue(destroyed ? CueDestroy : CueHit);
    }

    public void PlayMiss()
    {
        if (_disposed || _masterVolume <= 0.01f) return;
        EnqueueCue(CueMiss);
    }

    public void PlayComplete()
    {
        if (_disposed || _masterVolume <= 0.01f) return;
        EnqueueCue(CueComplete);
    }

    public void PlaySlide()
    {
        if (_disposed || _masterVolume <= 0.01f) return;
        EnqueueCue(CueSlide);
    }

    public void PlayDamage()
    {
        if (_disposed || _masterVolume <= 0.01f) return;
        EnqueueCue(CueDamage);
    }

    private void EnqueueCue(int cue)
    {
        Interlocked.Exchange(ref _pendingCue, cue);
        try { _signal.Set(); } catch (ObjectDisposedException) { }
    }

    private void AudioLoop()
    {
        while (!_disposed)
        {
            try
            {
                _signal.WaitOne();
                if (_disposed) break;

                int cue = Interlocked.Exchange(ref _pendingCue, CueNone);
                if (cue == CueNone) continue;

                PinnedWav? wav = cue switch
                {
                    CueHit => _hitWav,
                    CueDestroy => _destroyWav,
                    CueMiss => _missWav,
                    CueComplete => _completeWav,
                    CueSlide => _slideWav,
                    CueDamage => _damageWav,
                    _ => null
                };

                if (wav is null || !OperatingSystem.IsWindows()) continue;

                PlaySound(wav.Ptr, IntPtr.Zero, SND_MEMORY | SND_ASYNC | SND_NODEFAULT);
            }
            catch
            {
                // Ignore audio device errors safely
            }
        }
    }

    private void RebuildBuffers()
    {
        float vol = _masterVolume;
        var nextHit = new PinnedWav(BuildToneWav(560.0, 390.0, 0.065, 0.24 * vol, triangle: false));
        var nextDestroy = new PinnedWav(BuildToneWav(780.0, 1220.0, 0.080, 0.30 * vol, triangle: true));
        var nextMiss = new PinnedWav(BuildToneWav(165.0, 88.0, 0.055, 0.16 * vol, triangle: false));
        var nextComplete = new PinnedWav(BuildTriadWav([523.25, 659.25, 783.99], 0.085, 0.24 * vol));
        var nextSlide = new PinnedWav(BuildToneWav(260.0, 105.0, 0.140, 0.22 * vol, triangle: true));
        var nextDamage = new PinnedWav(BuildToneWav(140.0, 62.0, 0.110, 0.32 * vol, triangle: false));

        lock (_swapLock)
        {
            if (OperatingSystem.IsWindows())
            {
                try { PlaySound(IntPtr.Zero, IntPtr.Zero, 0); } catch { }
            }

            var oldHit = _hitWav;
            var oldDestroy = _destroyWav;
            var oldMiss = _missWav;
            var oldComplete = _completeWav;
            var oldSlide = _slideWav;
            var oldDamage = _damageWav;

            _hitWav = nextHit;
            _destroyWav = nextDestroy;
            _missWav = nextMiss;
            _completeWav = nextComplete;
            _slideWav = nextSlide;
            _damageWav = nextDamage;

            oldHit?.Dispose();
            oldDestroy?.Dispose();
            oldMiss?.Dispose();
            oldComplete?.Dispose();
            oldSlide?.Dispose();
            oldDamage?.Dispose();
        }
    }

    private static byte[] BuildToneWav(double startFreq, double endFreq, double durationSec, double amplitude, bool triangle)
    {
        const int sampleRate = 44100;
        int sampleCount = Math.Max(1, (int)(sampleRate * durationSec));
        var samples = new short[sampleCount];
        double phase = 0.0;

        for (int i = 0; i < sampleCount; i++)
        {
            double t = (double)i / sampleCount;
            double freq = startFreq + (endFreq - startFreq) * t;
            phase += 2.0 * Math.PI * freq / sampleRate;
            double env = Math.Pow(1.0 - t, 1.6);
            double wave = triangle
                ? 2.0 * Math.Abs(2.0 * ((phase / (2.0 * Math.PI)) % 1.0) - 1.0) - 1.0
                : Math.Sin(phase);
            samples[i] = (short)Math.Clamp(wave * env * amplitude * 32767.0, short.MinValue, short.MaxValue);
        }

        return EncodePcm16Wav(samples, sampleRate);
    }

    private static byte[] BuildTriadWav(double[] freqs, double noteStepSec, double amplitude)
    {
        const int sampleRate = 44100;
        double totalSec = freqs.Length * noteStepSec + 0.16;
        int totalSamples = (int)(sampleRate * totalSec);
        var mix = new double[totalSamples];

        for (int n = 0; n < freqs.Length; n++)
        {
            int startIdx = (int)(n * noteStepSec * sampleRate);
            int noteLen = (int)(0.18 * sampleRate);
            double phase = 0;
            for (int i = 0; i < noteLen && startIdx + i < totalSamples; i++)
            {
                double t = (double)i / noteLen;
                phase += 2.0 * Math.PI * freqs[n] / sampleRate;
                double env = Math.Pow(1.0 - t, 1.8);
                double wave = 2.0 * Math.Abs(2.0 * ((phase / (2.0 * Math.PI)) % 1.0) - 1.0) - 1.0;
                mix[startIdx + i] += wave * env * amplitude;
            }
        }

        var samples = new short[totalSamples];
        for (int i = 0; i < totalSamples; i++)
        {
            samples[i] = (short)Math.Clamp(mix[i] * 32767.0, short.MinValue, short.MaxValue);
        }

        return EncodePcm16Wav(samples, sampleRate);
    }

    private static byte[] EncodePcm16Wav(short[] samples, int sampleRate)
    {
        int dataBytes = samples.Length * 2;
        using var ms = new MemoryStream(44 + dataBytes);
        using var bw = new BinaryWriter(ms);

        bw.Write("RIFF"u8.ToArray());
        bw.Write(36 + dataBytes);
        bw.Write("WAVE"u8.ToArray());
        bw.Write("fmt "u8.ToArray());
        bw.Write(16);
        bw.Write((short)1); // PCM
        bw.Write((short)1); // Mono
        bw.Write(sampleRate);
        bw.Write(sampleRate * 2);
        bw.Write((short)2);
        bw.Write((short)16);
        bw.Write("data"u8.ToArray());
        bw.Write(dataBytes);
        foreach (short s in samples) bw.Write(s);

        return ms.ToArray();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _signal.Set(); } catch { }
        try { _worker.Join(150); } catch { }

        lock (_swapLock)
        {
            if (OperatingSystem.IsWindows())
            {
                try { PlaySound(IntPtr.Zero, IntPtr.Zero, 0); } catch { }
            }
            _hitWav?.Dispose();
            _destroyWav?.Dispose();
            _missWav?.Dispose();
            _completeWav?.Dispose();
            _slideWav?.Dispose();
            _damageWav?.Dispose();
            _hitWav = null;
            _destroyWav = null;
            _missWav = null;
            _completeWav = null;
            _slideWav = null;
            _damageWav = null;
        }
        _signal.Dispose();
    }
}
