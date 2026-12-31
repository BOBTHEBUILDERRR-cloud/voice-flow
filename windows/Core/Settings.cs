using System.Text.Json;
using System.Text.Json.Serialization;

namespace VoiceFlow;

/// <summary>What the person chose, saved as a JSON file on this PC only.</summary>
public sealed record Settings
{
    public Hotkey Hotkey { get; init; } = new();

    static readonly JsonSerializerOptions Options = new() { WriteIndented = true, IgnoreReadOnlyProperties = true, Converters = { new JsonStringEnumConverter() } };

    /// <summary>Falls back to the defaults when the file is missing, damaged or has a hotkey that can't work.</summary>
    public static Settings Load(string path)
    {
        try
        {
            var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(path), Options);
            return s?.Hotkey is { Problem: null } ? s : new();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // Written next to the old file first, so a crash can't leave half a file.
        File.WriteAllText(path + ".new", JsonSerializer.Serialize(this, Options));
        File.Move(path + ".new", path, overwrite: true);
    }
}
