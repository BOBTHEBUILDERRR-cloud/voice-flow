using System.Text;
using System.Text.RegularExpressions;
using Whisper.net;

namespace VoiceFlow;

/// <summary>Turns recorded speech into text with Whisper. Nothing leaves the computer.</summary>
public sealed partial class Transcriber(string modelPath, string language) : IDisposable
{
    public const int SampleRate = 16000;
    readonly WhisperFactory factory = WhisperFactory.FromPath(modelPath);

    /// <summary>Expects 16 kHz mono samples between -1 and 1. Returns "" when nobody spoke.</summary>
    public async Task<string> Transcribe(float[] samples)
    {
        if (IsSilent(samples)) return "";
        // Whisper refuses audio shorter than a second.
        if (samples.Length < SampleRate * 5 / 4) Array.Resize(ref samples, SampleRate * 5 / 4);
        await using var processor = factory.CreateBuilder().WithLanguage(language).Build();
        var text = new StringBuilder();
        await foreach (var segment in processor.ProcessAsync(samples)) text.Append(segment.Text);
        return Clean(text.ToString());
    }

    /// <summary>The first run sets up the graphics card, so do it before the person is waiting.</summary>
    public async Task WarmUp()
    {
        await using var processor = factory.CreateBuilder().WithLanguage(language).Build();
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
