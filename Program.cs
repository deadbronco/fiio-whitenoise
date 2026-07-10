using System;
using System.Threading;
using NAudio.CoreAudioApi;
using NAudio.Wave;

class NoiseProvider : ISampleProvider
{
    private readonly Random _rng = new Random();
    public WaveFormat WaveFormat { get; }
    public float Amplitude { get; set; } = 0.0001f;

    public NoiseProvider(int sampleRate, int channels)
    {
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, channels);
    }

    public int Read(float[] buffer, int offset, int count)
    {
        for (int i = 0; i < count; i++)
            buffer[offset + i] = (float)((_rng.NextDouble() * 2.0 - 1.0) * Amplitude);
        return count;
    }
}

class Program
{
    const string DeviceNameMatch = "Speakers (FiiO Q series)";
    const int RefreshSeconds = 8;

    const int RetryMilliseconds = 300;

    static void Main()
    {
        Console.WriteLine("DAC keep-alive noise service starting...");
        while (true)
        {
            try
            {
                RunOnce();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[error] {ex.GetType().Name}: {ex.Message}");
            }
            Thread.Sleep(RetryMilliseconds);
        }
    }

    static MMDevice FindDevice()
    {
        var enumerator = new MMDeviceEnumerator();
        foreach (var dev in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
        {
            if (dev.FriendlyName.IndexOf(DeviceNameMatch, StringComparison.OrdinalIgnoreCase) >= 0)
                return dev;
        }
        return enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
    }

    static void RunOnce()
    {
        using var device = FindDevice();
        var mix = device.AudioClient.MixFormat;
        var noise = new NoiseProvider(mix.SampleRate, mix.Channels);

        using var wasapi = new WasapiOut(device, AudioClientShareMode.Shared, true, 50);

        var stopSignal = new ManualResetEventSlim(false);
        Exception failure = null;

        wasapi.PlaybackStopped += (s, e) =>
        {
            failure = e.Exception;
            stopSignal.Set();
        };

        wasapi.Init(noise);
        wasapi.Play();
        Console.WriteLine($"[ok] streaming to '{device.FriendlyName}'");
        bool signaled = stopSignal.Wait(TimeSpan.FromSeconds(RefreshSeconds));

        if (signaled)
        {
            Console.WriteLine(failure != null
                ? $"[stopped] {failure.Message} -- rebuilding"
                : "[stopped] playback ended -- rebuilding");
        }
        else
        {
            Console.WriteLine("[refresh] periodic rebuild");
            wasapi.Stop();
        }
    }
}
