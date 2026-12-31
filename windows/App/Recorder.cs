using NAudio.Wave;

namespace VoiceFlow;

/// <summary>Records the default microphone as 16 kHz mono, which is what Whisper wants.</summary>
sealed class Recorder
{
    WaveIn? mic;
    List<float> samples = [];
    TaskCompletionSource stopped = new();

    public void Start(Action<float> onLevel)
    {
        var heard = samples = [];
        var done = stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var m = new WaveIn { WaveFormat = new WaveFormat(Transcriber.SampleRate, 16, 1), BufferMilliseconds = 40 };
        m.DataAvailable += (_, e) =>
        {
            float peak = 0;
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

    /// <summary>Stops and returns everything that was recorded.</summary>
    public async Task<float[]> Stop()
    {
        if (mic is not { } m) return [];
        mic = null;
        try
        {
            m.StopRecording();
            await stopped.Task.WaitAsync(TimeSpan.FromSeconds(3));
            return [.. samples];
        }
        finally { m.Dispose(); }
    }
}
