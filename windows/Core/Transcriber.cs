using System.Text;
using System.Text.RegularExpressions;
using Whisper.net;

namespace VoiceFlow;

/// <summary>Turns recorded speech into text with Whisper. Nothing leaves the computer.</summary>
public sealed partial class Transcriber(string modelPath) : IDisposable
{
    public const int SampleRate = 16000;
    readonly WhisperFactory factory = WhisperFactory.FromPath(modelPath);
    readonly SemaphoreSlim one = new(1);        // a preview and the real thing never run at the same time

    /// <summary>A Whisper language code, or "auto".</summary>
    public string Language { get; set; } = "auto";

    WhisperProcessor Processor(string words)
    {
        var b = factory.CreateBuilder().WithLanguage(Language);
        // Hearing the names first makes Whisper much more likely to spell them right.
        if (words != "") b = b.WithPrompt(words);
        return b.Build();
    }

    /// <summary>Expects 16 kHz mono samples between -1 and 1. Returns "" when nobody spoke, and the language that was heard.</summary>
    public async Task<(string Text, string Language)> Transcribe(float[] samples, IEnumerable<string>? vocabulary = null, CancellationToken stop = default)
    {
        if (IsSilent(samples)) return ("", Language);
        // Whisper refuses audio shorter than a second.
        if (samples.Length < SampleRate * 5 / 4) Array.Resize(ref samples, SampleRate * 5 / 4);
        var words = string.Join(", ", (vocabulary ?? []).Take(40));
        await one.WaitAsync(stop);
        try
        {
            await using var processor = Processor(words);
            var text = new StringBuilder();
            var heard = Language;
            await foreach (var segment in processor.ProcessAsync(samples, stop)) { text.Append(segment.Text); heard = segment.Language; }
            return (Clean(text.ToString()), heard);
        }
        finally { one.Release(); }
    }

    /// <summary>The first run sets up the graphics card, so do it before the person is waiting.</summary>
    public async Task WarmUp()
    {
        await using var processor = Processor("");
        await foreach (var _ in processor.ProcessAsync(new float[SampleRate * 5 / 4])) { }
    }

    /// <summary>Whisper invents words like "Thank you." when given silence, so it never gets any.</summary>
    public static bool IsSilent(float[] samples)
    {
        const int window = SampleRate / 20;
        for (int i = 0; i + window <= samples.Length; i += window)
        {
            double sum = 0;
            for (int j = i; j < i + window; j++) sum += samples[j] * samples[j];
            if (Math.Sqrt(sum / window) > 0.004) return false;
        }
        return true;
    }

    /// <summary>Removes notes about sounds, such as [BLANK_AUDIO] or (music).</summary>
    public static string Clean(string s) => Spaces().Replace(SoundNotes().Replace(s, ""), " ").Trim();

    [GeneratedRegex(@"\[[A-Z_ ]+\]|\((?:music|silence|laughs|laughter|applause|coughs|sighs)[^)]*\)", RegexOptions.IgnoreCase)]
    private static partial Regex SoundNotes();
    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    public void Dispose() => factory.Dispose();
}
