using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Channels;
using NAudio.Wave;
using Windows.Media.SpeechSynthesis;

namespace VoiceFlow;

/// <summary>Reads answers aloud, starting while they're still being written.</summary>
sealed class Speaker(NaturalVoice natural, Func<Settings> settings, Func<string> language)
{
    Channel<string>? sentences;
    CancellationTokenSource? stop;
    int used;
    public bool Speaking { get; private set; }
    /// <summary>May be raised on any thread.</summary>
    public event Action? Changed;

    public static (string Name, string Id)[] WindowsVoices(string language)
    {
        try { return [.. SpeechSynthesizer.AllVoices.Where(v => v.Language.StartsWith(language, StringComparison.OrdinalIgnoreCase)).Select(v => (v.DisplayName, v.Id))]; }
        catch (Exception) { return []; }
    }

    /// <summary>The natural voice is the default, but only speaks English.</summary>
    public bool WantsNatural => settings().SpeakAnswers && language() == "en" && (settings().Voice is "" || settings().Voice.StartsWith(NaturalVoice.Prefix));

    public void Begin()
    {
        Stop();
        used = 0;
        var queue = sentences = Channel.CreateUnbounded<string>();
        var mine = stop = new CancellationTokenSource();
        _ = Task.Run(() => Run(queue.Reader, mine.Token));
    }

    /// <summary>Give it everything written so far.</summary>
    public void Feed(string all, bool final = false)
    {
        if (sentences is not { } queue) return;
        if (used > all.Length) used = 0;            // the answer started over after a search
        var (parts, n) = TextRules.FinishedSentences(all[used..], final);
        used += n;
        foreach (var p in parts) if (TextRules.Speakable(p) is { Length: > 0 } s && s.Any(char.IsLetterOrDigit)) queue.Writer.TryWrite(s);
        if (final) { queue.Writer.TryComplete(); sentences = null; }
    }

    public void Stop() { sentences?.Writer.TryComplete(); sentences = null; stop?.Cancel(); stop = null; Set(false); }

    void Set(bool on) { if (Speaking == on) return; Speaking = on; Changed?.Invoke(); }

    async Task Run(ChannelReader<string> queue, CancellationToken stop)
    {
        WaveOut? output = null;
        BufferedWaveProvider? buffer = null;
        try
        {
            await foreach (var s in queue.ReadAllAsync(stop))
            {
                var (samples, rate) = await Say(s);
                stop.ThrowIfCancellationRequested();
                if (samples.Length == 0) continue;
                if (buffer == null || buffer.WaveFormat.SampleRate != rate)
                {
                    if (buffer != null) await Drain(buffer, stop);
                    output?.Dispose();
                    buffer = new BufferedWaveProvider(new WaveFormat(rate, 16, 1), TimeSpan.FromMinutes(5)) { ReadFully = true };
                    output = new WaveOut();
                    output.Init(buffer);
                    output.Play();
                }
                var bytes = new byte[(samples.Length + rate / 8) * 2];      // with a short breath after each sentence
                for (int i = 0; i < samples.Length; i++) BitConverter.TryWriteBytes(bytes.AsSpan(i * 2), (short)(Math.Clamp(samples[i], -1, 1) * 32767));
                while (buffer.BufferedBytes + bytes.Length > buffer.BufferLength) await Task.Delay(200, stop);
                buffer.AddSamples(bytes, 0, bytes.Length);
                Set(true);
            }
            if (buffer != null) await Drain(buffer, stop);
        }
        catch (OperationCanceledException) { }
        catch (Exception) { }                       // no speakers: the answer is still in the chat
        finally
        {
            output?.Dispose();
            if (!stop.IsCancellationRequested) Set(false);
        }
    }

    static async Task Drain(BufferedWaveProvider b, CancellationToken stop)
    {
        while (b.BufferedBytes > 0) await Task.Delay(50, stop);
        await Task.Delay(250, stop);
    }

    async Task<(float[], int)> Say(string text)
    {
        var voice = settings().Voice;
        if (WantsNatural && natural.Current == NaturalVoice.State.Ready)
            return natural.Say(text, voice.StartsWith(NaturalVoice.Prefix) ? voice[NaturalVoice.Prefix.Length..] : "Alba");
        using var synth = new SpeechSynthesizer();
        if ((SpeechSynthesizer.AllVoices.FirstOrDefault(v => v.Id == voice) ?? SpeechSynthesizer.AllVoices.FirstOrDefault(v => v.Language.StartsWith(language()))) is { } v2) synth.Voice = v2;
        using var stream = await synth.SynthesizeTextToStreamAsync(text);
        using var bytes = new MemoryStream();
        await stream.AsStreamForRead().CopyToAsync(bytes);
        return Wave.Read(bytes.ToArray());
    }
}
