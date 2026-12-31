using System.Text.Json;
using System.Text.Json.Serialization;

namespace VoiceFlow;

/// <summary>Everything the app remembers, saved as JSON files on this PC only. Use it from one thread.</summary>
public sealed class Store
{
    static readonly JsonSerializerOptions Options = new() { WriteIndented = true, IgnoreReadOnlyProperties = true, Converters = { new JsonStringEnumConverter() } };

    readonly string folder;
    public Settings Settings { get; private set; }
    public List<HistoryEntry> History { get; }
    public List<DictionaryEntry> Dictionary { get; }
    public List<Snippet> Snippets { get; }
    public List<Note> Notes { get; }
    public List<AiMode> Modes { get; }
    public IEnumerable<AiMode> AllModes => AiMode.BuiltIn.Concat(Modes);
    /// <summary>The mode in use, or null.</summary>
    public AiMode? ActiveMode => Settings.Pro && Settings.ActiveMode is { } id ? AllModes.FirstOrDefault(m => m.Id == id) : null;
    public Dictionary<string, DayStat> Stats { get; }
    public string Folder => folder;

    public event Action? Changed;
    /// <summary>Why the last save failed, or null.</summary>
    public string? SaveError { get; private set; }

    public Store(string folder)
    {
        this.folder = folder;
        Settings = Load<Settings>("settings") ?? new();
        if (Settings.Hotkey is not { Problem: null }) Settings = Settings with { Hotkey = new() };
        if (Settings.Tones is null) Settings = Settings with { Tones = new Settings().Tones };
        History = Load<List<HistoryEntry>>("history") ?? [];
        Dictionary = Load<List<DictionaryEntry>>("dictionary") ?? [];
        Snippets = Load<List<Snippet>>("snippets") ?? [];
        Notes = Load<List<Note>>("notes") ?? [];
        Modes = Load<List<AiMode>>("modes") ?? [];
        Stats = Load<Dictionary<string, DayStat>>("stats") ?? [];
        Prune(DateTime.Now);
    }

    string PathOf(string name) => Path.Combine(folder, name + ".json");

    T? Load<T>(string name) where T : class
    {
        var path = PathOf(name);
        try { return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options) : null; }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // Never overwrite a file that couldn't be read: keep it next to the new one.
            try { File.Move(path, Path.Combine(folder, $"{name}-unreadable-{DateTime.Now:yyyyMMddHHmmss}.json"), true); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
            return null;
        }
    }

    void Save<T>(string name, T value)
    {
        try
        {
            Directory.CreateDirectory(folder);
            // Written next to the old file first, so a crash can't leave half a file.
            File.WriteAllText(PathOf(name) + ".new", JsonSerializer.Serialize(value, Options));
            File.Move(PathOf(name) + ".new", PathOf(name), true);
            SaveError = null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { SaveError = $"Couldn't save your {name}: {e.Message}"; }
        Changed?.Invoke();
    }

    public void Update(Settings s)
    {
        Settings = s;
        Prune(DateTime.Now);
        Save("settings", s);
    }

    public void Record(HistoryEntry e)
    {
        var old = Stats.GetValueOrDefault(DayKey(e.Date)) ?? new(0, 0);
        Stats[DayKey(e.Date)] = new(old.Words + TextRules.WordCount(e.Text), old.Seconds + e.Seconds);
        Save("stats", Stats);
        if (Settings.Retention == Retention.Never) return;
        History.Insert(0, e);
        Prune(DateTime.Now);
        Save("history", History);
    }

    public void Delete(HistoryEntry e) { History.Remove(e); Save("history", History); }
    public void ClearHistory() { History.Clear(); Save("history", History); }

    public void Add(DictionaryEntry e)
    {
        Dictionary.RemoveAll(x => x.Term.Equals(e.Term, StringComparison.OrdinalIgnoreCase));
        Dictionary.Insert(0, e);
        Save("dictionary", Dictionary);
    }
    public void Delete(DictionaryEntry e) { Dictionary.Remove(e); Save("dictionary", Dictionary); }

    public void Add(Snippet s)
    {
        Snippets.RemoveAll(x => x.Trigger.Equals(s.Trigger, StringComparison.OrdinalIgnoreCase));
        Snippets.Insert(0, s);
        Save("snippets", Snippets);
    }
    public void Delete(Snippet s) { Snippets.Remove(s); Save("snippets", Snippets); }

    /// <summary>Adds the note, or replaces the older version of it.</summary>
    public void Put(Note n)
    {
        int i = Notes.FindIndex(x => x.Id == n.Id);
        if (i < 0) Notes.Insert(0, n); else Notes[i] = n;
        Save("notes", Notes);
    }
    public void Delete(Note n) { Notes.RemoveAll(x => x.Id == n.Id); Save("notes", Notes); }

    public void Put(AiMode m)
    {
        int i = Modes.FindIndex(x => x.Id == m.Id);
        if (i < 0) Modes.Insert(0, m); else Modes[i] = m;
        Save("modes", Modes);
    }
    public void Delete(AiMode m) { Modes.RemoveAll(x => x.Id == m.Id); Save("modes", Modes); }

    public void Prune(DateTime now)
    {
        TimeSpan? keep = Settings.Retention switch { Retention.Month => TimeSpan.FromDays(30), Retention.Day => TimeSpan.FromDays(1), Retention.Never => TimeSpan.Zero, _ => null };
        if (keep is { } k && History.RemoveAll(e => now - e.Date >= k) > 0) Save("history", History);
    }

    // Stats

    public static string DayKey(DateTime d) => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
    public int TotalWords => Stats.Values.Sum(s => s.Words);
    public int WordsPerMinute => Stats.Values.Sum(s => s.Seconds) is var t && t >= 1 ? (int)(TotalWords / (t / 60)) : 0;
    /// <summary>Compared with typing the same words at 40 words a minute.</summary>
    public int MinutesSaved => Math.Max(0, (int)(TotalWords / 40.0 - Stats.Values.Sum(s => s.Seconds) / 60));

    public int Streak(DateTime now)
    {
        var day = Stats.ContainsKey(DayKey(now)) ? now : now.AddDays(-1);
        int n = 0;
        for (; Stats.ContainsKey(DayKey(day)); day = day.AddDays(-1)) n++;
        return n;
    }

    /// <summary>Words per day, oldest first, ending today.</summary>
    public int[] LastDays(int count, DateTime now) => [.. Enumerable.Range(0, count).Select(i => Stats.GetValueOrDefault(DayKey(now.AddDays(i - count + 1)))?.Words ?? 0)];
}
