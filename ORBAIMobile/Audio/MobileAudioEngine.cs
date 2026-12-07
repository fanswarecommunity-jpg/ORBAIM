using Android.Media;

namespace ORBAIMobile.Audio;

public sealed class MobileAudioEngine
{
    private const int SampleRate = 22050;
    private float _volume = 0.65f;

    public void SetVolume(float volume) => _volume = Math.Clamp(volume, 0f, 1f);

    public void PlayHit(bool destroyed) => PlayToneAsync(destroyed ? 920f : 690f, destroyed ? 1180f : 740f, destroyed ? 85 : 55, 0.35f);
    public void PlayHeadshot() => PlayToneAsync(1240f, 1560f, 95, 0.42f);
    public void PlayMiss() => PlayToneAsync(210f, 155f, 45, 0.22f);
    public void PlaySlide() => PlayNoiseSweepAsync(180);
    public void PlayDamage() => PlayToneAsync(145f, 82f, 110, 0.40f);
    public void PlayComplete() => PlayToneAsync(523f, 784f, 220, 0.38f);

    private void PlayToneAsync(float startHz, float endHz, int durationMs, float gain)
    {
        float vol = _volume * gain;
        if (vol <= 0.01f) return;

        Task.Run(() =>
        {
            try
            {
                int count = Math.Max(200, SampleRate * durationMs / 1000);
                short[] pcm = new short[count];
                double phase = 0;
                for (int i = 0; i < count; i++)
                {
                    float t = (float)i / count;
                    float env = (1f - t) * MathF.Min(1f, i / 40f);
                    float hz = startHz + (endHz - startHz) * t;
                    phase += 2.0 * Math.PI * hz / SampleRate;
                    pcm[i] = (short)(Math.Sin(phase) * env * vol * 32767f);
                }
                PlayPcm(pcm);
            }
            catch { }
        });
    }

    private void PlayNoiseSweepAsync(int durationMs)
    {
        float vol = _volume * 0.22f;
        if (vol <= 0.01f) return;

        Task.Run(() =>
        {
            try
            {
                var rng = new Random();
                int count = Math.Max(400, SampleRate * durationMs / 1000);
                short[] pcm = new short[count];
                float lowpass = 0f;
                for (int i = 0; i < count; i++)
                {
                    float t = (float)i / count;
                    float env = MathF.Sin(t * MathF.PI);
                    float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                    lowpass += (white - lowpass) * (0.28f - 0.16f * t);
                    pcm[i] = (short)(lowpass * env * vol * 32767f);
                }
                PlayPcm(pcm);
            }
            catch { }
        });
    }

    private static void PlayPcm(short[] samples)
    {
        var attrs = new AudioAttributes.Builder()!
            .SetUsage(AudioUsageKind.Game)!
            .SetContentType(AudioContentType.Sonification)!
            .Build()!;
        var format = new AudioFormat.Builder()!
            .SetEncoding(Encoding.Pcm16bit)!
            .SetSampleRate(SampleRate)!
            .SetChannelMask(ChannelOut.Mono)!
            .Build()!;

        using var track = new AudioTrack(attrs, format, samples.Length * 2, AudioTrackMode.Static, 0);
        track.Write(samples, 0, samples.Length);
        track.Play();
        Thread.Sleep(Math.Max(60, samples.Length * 1000 / SampleRate + 15));
        track.Stop();
    }
}
