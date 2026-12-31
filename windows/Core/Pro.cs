using System.Text;
using System.Text.RegularExpressions;

namespace VoiceFlow;

/// <summary>A named instruction that reshapes everything you dictate while it's on.</summary>
public sealed record AiMode(string Name, string Emoji, string Prompt)
{
    public Guid Id { get; init; } = Guid.NewGuid();

    static AiMode Built(int n, string name, string emoji, string prompt) => new(name, emoji, prompt) { Id = new Guid(n, 0, 0, new byte[8]) };
    public static readonly AiMode[] BuiltIn =
    [
        Built(1, "Email", "✉️", "Turn this into a clear, friendly email body. Add a greeting and sign-off only if names were mentioned. Keep every fact."),
        Built(2, "To-do list", "✅", "Turn this into a short to-do list, one task per line starting with \"- [ ] \". Start each task with a verb. Leave out chatter."),
        Built(3, "Meeting notes", "📝", "Turn this into tidy meeting notes: a one-line summary, then key points, then action items with who does what. Leave out sections with nothing in them."),
        Built(4, "AI prompt", "🤖", "Rewrite this as a clear, well-structured prompt for an AI assistant: the goal first, then context, then requirements. Do not answer it."),
        Built(5, "Shorter", "✂️", "Say the same thing in about half the words, in the speaker's own voice."),
        Built(6, "Professional", "👔", "Rewrite this so it sounds confident, polite and professional, without stiff business phrases."),
        Built(7, "Social post", "📣", "Turn this into a short, punchy social media post in the speaker's own voice. No hashtags unless they said some."),
        Built(8, "Code comment", "💻", "Turn this into a concise code comment or commit message. Keep technical names exactly as they are."),
    ];
}

/// <summary>What someone's dictation looks like over time.</summary>
public sealed class Insights
{
    public (string App, int Words)[] Apps { get; }
    public (string Word, int Times)[] Words { get; }
    public int[] Hours { get; } = new int[24];
    public int BestStreak { get; }
    public (string Day, int Words) BestDay { get; }

    static readonly HashSet<string> Dull = [.. "the and that this with you your for are was have has had not but can will just from they them then than there their what when where which who how about would could should been were our out get got its it's i'm don't into some all one also like really want know think going let's yes yeah okay here more very because".Split(' ')];

    public Insights(Store store)
    {
        Apps = [.. store.History.GroupBy(h => h.App == "" ? "Unknown" : h.App).Select(g => (g.Key, g.Sum(h => TextRules.WordCount(h.Text)))).OrderByDescending(x => x.Item2).Take(6)];
        Words = [.. store.History.SelectMany(h => Regex.Matches(h.Text.ToLowerInvariant().Replace('’', '\''), @"[\p{L}']{3,}").Select(m => m.Value)).Where(w => !Dull.Contains(w))
            .GroupBy(w => w).Select(g => (g.Key, g.Count())).OrderByDescending(x => x.Item2).ThenBy(x => x.Key).Take(12)];
        foreach (var h in store.History) Hours[h.Date.Hour] += TextRules.WordCount(h.Text);
        int run = 0;
        DateTime? last = null;
        foreach (var day in store.Stats.Keys.Order(StringComparer.Ordinal))
        {
            if (!DateTime.TryParse(day, System.Globalization.CultureInfo.InvariantCulture, out var d)) continue;
            run = last == d.AddDays(-1) ? run + 1 : 1;
            BestStreak = Math.Max(BestStreak, run);
            last = d;
        }
        BestDay = store.Stats.Select(s => (s.Key, s.Value.Words)).OrderByDescending(s => s.Words).FirstOrDefault();
    }
}

public static class Export
{
    static string Cell(string s)
    {
        // A spreadsheet would run a cell that starts like a formula.
        if (s != "" && "=+-@\t\r".Contains(s[0])) s = "'" + s;
        return "\"" + s.Replace("\"", "\"\"") + "\"";
    }

    public static string Csv(IEnumerable<HistoryEntry> history) =>
        "Date,App,Text,What you said,Seconds\r\n" + string.Concat(history.Select(h =>
            string.Join(",", Cell(h.Date.ToString("yyyy-MM-dd HH:mm:ss")), Cell(h.App), Cell(h.Text), Cell(h.Raw), h.Seconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)) + "\r\n"));

    public static string Markdown(IEnumerable<HistoryEntry> history)
    {
        var s = new StringBuilder("# My dictations\n");
        foreach (var day in history.GroupBy(h => h.Date.Date).OrderByDescending(g => g.Key))
        {
            s.Append($"\n## {day.Key:D}\n");
            foreach (var h in day) s.Append($"\n**{h.Date:t}, {h.App}**\n\n{h.Text}\n");
        }
        return s.ToString();
    }
}
