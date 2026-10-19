using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using NAudio.CoreAudioApi;
using NAudio.Wave;

class NoiseProvider : ISampleProvider
{
    private readonly Random _rng = new Random();
    public WaveFormat WaveFormat { get; }
    public float Amplitude { get; set; } = 0.00001f;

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

class KeepAliveService
{
    const int RefreshSeconds = 8;
    const int RetryMilliseconds = 300;

    private volatile bool _running = true;
    private volatile bool _paused;
    private readonly AutoResetEvent _stateChanged = new AutoResetEvent(false);
    private volatile string _status = "starting...";
    public string Status => _status;

    public event Action<string>? StatusChanged;

    public void Stop()
    {
        _running = false;
        _stateChanged.Set();
    }

    public void SetPaused(bool paused)
    {
        _paused = paused;
        _stateChanged.Set();
    }

    public void Run()
    {
        while (_running)
        {
            if (_paused)
            {
                SetStatus("paused");
                _stateChanged.WaitOne();
                continue;
            }

            try
            {
                RunOnce();
            }
            catch (Exception ex)
            {
                SetStatus(DescribeException(ex));
            }
            if (_running && !_paused)
                _stateChanged.WaitOne(RetryMilliseconds);
        }
    }

    private void SetStatus(string s)
    {
        _status = s;
        StatusChanged?.Invoke(s);
    }

    private static string DescribeException(Exception ex)
    {
        if (ex is COMException)
            return "device busy";
        return ex.GetType().Name;
    }

    private MMDevice FindDevice()
    {
        var enumerator = new MMDeviceEnumerator();
        return enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
    }

    private void RunOnce()
    {
        using var device = FindDevice();
        var mix = device.AudioClient.MixFormat;
        var noise = new NoiseProvider(mix.SampleRate, mix.Channels);

        using var wasapi = new WasapiOut(device, AudioClientShareMode.Shared, true, 50);

        using var stopSignal = new ManualResetEventSlim(false);
        Exception? failure = null;

        wasapi.PlaybackStopped += (s, e) =>
        {
            failure = e.Exception;
            stopSignal.Set();
        };

        wasapi.Init(noise);
        if (!_running || _paused)
            return;

        wasapi.Play();
        SetStatus($"streaming: {device.FriendlyName}");

        int signaled = WaitHandle.WaitAny(
            new WaitHandle[] { stopSignal.WaitHandle, _stateChanged },
            TimeSpan.FromSeconds(RefreshSeconds));

        if (!_running || _paused)
        {
            wasapi.Stop();
            return;
        }

        if (signaled == 0)
        {
            SetStatus(failure != null ? $"rebuilding ({DescribeException(failure)})" : "rebuilding");
        }
        else
        {
            SetStatus("periodic refresh");
            wasapi.Stop();
        }
    }
}

static class TrayApp
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();

        var service = new KeepAliveService();

        using var trayIcon = new NotifyIcon
        {
            Icon = System.Drawing.SystemIcons.Application,
            Visible = true,
            Text = "DAC keep-alive: starting..."
        };

        var statusItem = new ToolStripMenuItem("starting...") { Enabled = false };
        var pauseItem = new ToolStripMenuItem("Pause streaming");
        var exitItem = new ToolStripMenuItem("Exit");

        var menu = new ContextMenuStrip();
        menu.Items.Add(statusItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(pauseItem);
        menu.Items.Add(exitItem);
        trayIcon.ContextMenuStrip = menu;

        service.StatusChanged += status =>
        {
            if (trayIcon.ContextMenuStrip?.InvokeRequired == true)
            {
                trayIcon.ContextMenuStrip.Invoke(() =>
                {
                    statusItem.Text = status;
                    trayIcon.Text = Truncate($"DAC keep-alive: {status}", 63);
                });
            }
            else
            {
                statusItem.Text = status;
                trayIcon.Text = Truncate($"DAC keep-alive: {status}", 63);
            }
        };

        pauseItem.Click += (s, e) =>
        {
            bool paused = !pauseItem.Checked;
            pauseItem.Checked = paused;
            pauseItem.Text = paused ? "Resume streaming" : "Pause streaming";
            service.SetPaused(paused);
        };

        exitItem.Click += (s, e) =>
        {
            service.Stop();
            trayIcon.Visible = false;
            Application.Exit();
        };

        var workerThread = new Thread(service.Run) { IsBackground = true };
        workerThread.Start();

        Application.Run();
    }

    static string Truncate(string s, int max) => s.Length <= max ? s : s.Substring(0, max);
}
