using System.IO;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace VoiceFlow;

interface IMicrophone
{
    /// <summary>onLevel gets the loudness, 0 to 1, on a background thread.</summary>
    void Start(string device, Action<float> onLevel);
    /// <summary>Everything heard so far.</summary>
    float[] SoFar();
    Task<float[]> Stop();
}

/// <summary>Records a microphone as 16 kHz mono, which is what Whisper wants.</summary>
sealed class Recorder : IMicrophone
{
    WaveIn? mic;
    List<float> samples = [];
    TaskCompletionSource stopped = new();

    /// <summary>Windows cuts these names off at 31 letters.</summary>
    public static string[] Devices()
    {
        try { return [.. Enumerable.Range(0, WaveIn.DeviceCount).Select(i => WaveIn.GetCapabilities(i).ProductName).Distinct()]; }
        catch (Exception) { return []; }
    }

    public void Start(string device, Action<float> onLevel)
    {
        var heard = samples = [];
        var done = stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var m = new WaveIn { WaveFormat = new WaveFormat(Transcriber.SampleRate, 16, 1), BufferMilliseconds = 40, DeviceNumber = device == "" ? -1 : Array.IndexOf(Devices(), device) };
        m.DataAvailable += (_, e) =>
        {
            float peak = 0;
            lock (heard)
                for (int i = 0; i + 1 < e.BytesRecorded; i += 2)
                {
                    float v = BitConverter.ToInt16(e.Buffer, i) / 32768f;
                    heard.Add(v);
                    peak = Math.Max(peak, Math.Abs(v));
                }
            onLevel(peak);
        };
        m.RecordingStopped += (_, e) => { if (e.Exception is { } x) done.TrySetException(x); else done.TrySetResult(); };
        try { m.StartRecording(); } catch { m.Dispose(); throw; }
        mic = m;
    }

    public float[] SoFar() { var s = samples; lock (s) return [.. s]; }

    public async Task<float[]> Stop()
    {
        if (mic is not { } m) return [];
        mic = null;
        try
        {
            m.StopRecording();
            await stopped.Task.WaitAsync(TimeSpan.FromSeconds(3));
            return SoFar();
        }
        finally { m.Dispose(); }
    }
}

static class Sounds
{
    static readonly byte[] start = Chime(660, 990), stop = Chime(880, 587);

    public static void Start() => Play(start);
    public static void Stop() => Play(stop);

    static void Play(byte[] wav) => Task.Run(() =>
    {
        try { using var p = new System.Media.SoundPlayer(new MemoryStream(wav)); p.PlaySync(); } catch (Exception) { }      // no speakers
    });

    /// <summary>Two soft notes.</summary>
    static byte[] Chime(double a, double b)
    {
        const int rate = 44100;
        var s = new float[rate * 22 / 100];
        for (int i = 0; i < s.Length; i++)
        {
            double t = i / (double)rate;
            double Note(double f, double from) => t < from ? 0 : Math.Sin(2 * Math.PI * f * (t - from)) * Math.Exp(-(t - from) * 26) * Math.Min(1, (t - from) * 400);
            s[i] = (float)(.11 * (Note(a, 0) + Note(b, .07)) * Math.Min(1, (s.Length - i) / 900.0));
        }
        return Wave.Write(s, rate);
    }
}

/// <summary>Silences the speakers while someone is dictating.</summary>
sealed class Mute
{
    MMDevice? muted;
    public void On()
    {
        if (muted != null) return;
        try
        {
            var d = new MMDeviceEnumerator().GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            if (d.AudioEndpointVolume.Mute) return;         // already silent, so leave it that way afterwards
            d.AudioEndpointVolume.Mute = true;
            muted = d;
        }
        catch (Exception) { }
    }
    public void Off()
    {
        try { if (muted != null) muted.AudioEndpointVolume.Mute = false; } catch (Exception) { }
        muted = null;
    }
}

static class SoundFile
{
    /// <summary>Reads any sound or video file Windows can play, as 16 kHz mono.</summary>
    public static float[] Read(string path)
    {
        using var reader = new MediaFoundationReader(path);
        ISampleProvider s = reader.ToSampleProvider();
        if (s.WaveFormat.Channels == 2) s = new StereoToMonoSampleProvider(s);
        else if (s.WaveFormat.Channels > 2) throw new FlowException("Surround sound isn't supported. Try a stereo file.");
        s = new WdlResamplingSampleProvider(s, Transcriber.SampleRate);
        var all = new List<float>();
        var buffer = new float[Transcriber.SampleRate];
        for (int n; (n = s.Read(buffer.AsSpan())) > 0;) all.AddRange(buffer.AsSpan(0, n));
        return [.. all];
    }
}
