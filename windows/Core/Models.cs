namespace VoiceFlow;

/// <summary>What to do with the words once they're recognised.</summary>
public enum Mode { Dictate, Edit, Ask }
public enum Tone { Formal, Casual, VeryCasual }
public enum AppCategory { Personal, Work, Email, Other }
public enum Retention { Forever, Month, Day, Never }
public enum AIProvider { None, Groq, Claude }
public enum Appearance { System, Light, Dark }
public enum Accent { Teal, Blue, Purple, Pink, Orange, Green }
public enum BarLook { Classic, Aurora, Neon, Mono }
public enum BarPlace { Bottom, Top }

public sealed record HistoryEntry(DateTime Date, string Raw, string Text, string App, double Seconds, bool IsCommand = false)
{
    public Guid Id { get; init; } = Guid.NewGuid();
}
public sealed record DictionaryEntry(string Term, string[] HeardAs);
public sealed record Snippet(string Trigger, string Expansion);
public sealed record Note(string Text, DateTime Modified)
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Title => Text.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l != "") ?? "New note";
}
public sealed record Source(string Title, string Url);
public sealed record DayStat(int Words, double Seconds);

/// <summary>A problem to show the person as it is.</summary>
public sealed class FlowException(string message) : Exception(message);

public static class AppCategories
{
    public static string Label(this AppCategory c) => c switch
    {
        AppCategory.Personal => "Personal messages",
        AppCategory.Work => "Work messages",
        AppCategory.Email => "Email",
        _ => "Everything else",
    };

    public static string Examples(this AppCategory c) => c switch
    {
        AppCategory.Personal => "WhatsApp, Discord, Telegram, Messenger",
        AppCategory.Work => "Slack, Teams, Zoom",
        AppCategory.Email => "Outlook, Thunderbird, Gmail",
        _ => "Notes, docs, code editors, browsers",
    };

    public static string Label(this Tone t) => t switch { Tone.Formal => "Formal", Tone.Casual => "Casual", _ => "Very casual" };

    public static string Detail(this Tone t) => t switch
    {
        Tone.Formal => "Full caps and punctuation",
        Tone.Casual => "Drops the last period on short messages",
        _ => "All lowercase, relaxed punctuation",
    };

    public static string Label(this Retention r) => r switch { Retention.Forever => "Forever", Retention.Month => "30 days", Retention.Day => "24 hours", _ => "Don't save" };

    public static AppCategory Detect(string process, string title)
    {
        string p = process.ToLowerInvariant(), t = title.ToLowerInvariant();
        bool Has(string s, params string[] keys) => keys.Any(s.Contains);
        if (Has(p, "whatsapp", "telegram", "discord", "signal", "messenger", "phoneexperiencehost")) return AppCategory.Personal;
        if (Has(p, "slack", "teams", "zoom")) return AppCategory.Work;
        if (Has(p, "outlook", "olk", "thunderbird", "hxoutlook", "mailspring")) return AppCategory.Email;
        if (Has(p, "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "arc"))
        {
            if (Has(t, "gmail", "outlook", "proton mail")) return AppCategory.Email;
            if (Has(t, "whatsapp", "messenger", "discord", "telegram")) return AppCategory.Personal;
            if (Has(t, "slack", "microsoft teams")) return AppCategory.Work;
        }
        return AppCategory.Other;
    }
}
