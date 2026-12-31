using System.Text.RegularExpressions;

namespace VoiceFlow;

/// <summary>Deterministic text handling, the same rules as TextRules in the Mac app.</summary>
public static class TextRules
{
    static string Replace(string pattern, string s, string with) => Regex.Replace(s, pattern, with, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static int WordCount(string s) => Regex.Count(s, @"[\p{L}\p{N}]+(?:['’.,][\p{L}\p{N}]+)*");

    /// <summary>Spoken line breaks, fillers and stutters. These are English words, so other languages skip this.</summary>
    public static string Tidy(string input, bool english)
    {
        var s = input.Trim();
        if (!english || s == "") return s;
        s = Replace(@"(?<![\p{L}\p{N}'’-])(?:um+|uh+|uhm+|erm+|hmm+)(?![\p{L}\p{N}'’-])[,.…]*\s*", s, "");
        s = Replace(@"\b(i|the|a|an|to|and|we|but|my|of|when|if|for|with|at|this|can|what|because|your|our)(?:,?\s+\1\b)+", s, "$1");
        const string notAfter = @"(?<!\b(?:a|an|the|this|that|our|my|your|their|his|her|each|every|one|another|whole|brand|is|with|some|any)\s)";
        const string notBefore = @"(?!\s+(?:of|for|to|item|items|in|is|was|that|with|character|characters)\b)";
        s = Replace(@"\s*" + notAfter + @"\bnew paragraph\b" + notBefore + @"[,.]?\s*", s, "\n\n");
        s = Replace(@"\s*" + notAfter + @"\bnew line\b" + notBefore + @"[,.]?\s*", s, "\n");
        s = Replace(@",(\n)", s, "$1");
        s = Replace(@"[ \t]{2,}", s, " ");
        s = Replace(@"\s+([,.?!])", s, "$1");
        return CapitalizeLines(NumberedList(s.Trim(' ', ',')));
    }

    /// <summary>"first … second … third …" becomes a numbered list. Needs at least three short items, in order.</summary>
    public static string NumberedList(string s)
    {
        string[] ordinals = ["first", "second", "third", "fourth", "fifth", "sixth"];
        var marks = new List<Match>();
        int from = 0;
        foreach (var o in ordinals)
        {
            var m = new Regex(@"(?:\band\s+)?(?:\bthe\s+)?\b" + o + @"(?:ly)?\b[,:]?\s+", RegexOptions.IgnoreCase).Match(s, from);
            if (!m.Success) break;
            marks.Add(m);
            from = m.Index + m.Length;
        }
        if (marks.Count < 3) return s;
        char[] trim = [' ', ',', '.', ';', ':'];
        var lines = new List<string>();
        for (int i = 0; i < marks.Count; i++)
        {
            int start = marks[i].Index + marks[i].Length, end = i + 1 < marks.Count ? marks[i + 1].Index : s.Length;
            var item = s[start..end].Trim(trim);
            // A long or multi-sentence item means this is ordinary prose.
            if (item == "" || WordCount(item) > 14 || item.Contains(". ")) return s;
            lines.Add($"{i + 1}. {char.ToUpper(item[0])}{item[1..]}");
        }
        var intro = s[..marks[0].Index].Trim(trim);
        if (intro != "") lines.Insert(0, intro + ":");
        return string.Join("\n", lines);
    }

    static string CapitalizeLines(string s) => string.Join("\n", s.Split('\n').Select(l => l != "" && char.IsLower(l[0]) ? char.ToUpper(l[0]) + l[1..] : l));

    public static string Apply(Tone tone, string s) => tone switch
    {
        Tone.Casual => Regex.Split(s, "[.!?]").Count(p => p.Trim() != "") <= 1 && !s.Contains('\n') ? DropFinalPeriod(s) : s,
        Tone.VeryCasual => DropFinalPeriod(s.ToLowerInvariant()),
        _ => s,
    };

    static string DropFinalPeriod(string s) => s.EndsWith('.') && !s.EndsWith("..") ? s[..^1] : s;

    /// <summary>One pass over the text, so a replacement can never trigger another one.</summary>
    static string Substitute(IEnumerable<(string From, string To)> map, string s)
    {
        var lookup = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (from, to) in map) if (from.Trim() != "") lookup.TryAdd(from, to);
        if (lookup.Count == 0) return s;
        var body = string.Join("|", lookup.Keys.OrderByDescending(k => k.Length).Select(Regex.Escape));
        return Regex.Replace(s, @"(?<![\p{L}\p{N}])(?:" + body + @")(?![\p{L}\p{N}])", m => lookup.GetValueOrDefault(m.Value, m.Value), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    public static string Apply(IEnumerable<DictionaryEntry> dictionary, string s) =>
        Substitute(dictionary.SelectMany(e => e.HeardAs.Prepend(e.Term).Select(h => (h, e.Term))), s);

    public static string Apply(IReadOnlyList<Snippet> snippets, string s) =>
        WholeSnippet(snippets, s) ?? Substitute(snippets.Select(x => (x.Trigger, x.Expansion)), s);

    /// <summary>Fills in {date}, {time}, {day} and {clipboard} in a snippet.</summary>
    public static string FillIn(string s, DateTime now, Func<string> clipboard) =>
        Regex.Replace(s, @"\{(date|time|day|clipboard)\}", m => m.Value switch { "{date}" => now.ToString("D"), "{time}" => now.ToString("t"), "{day}" => now.ToString("dddd"), _ => clipboard() });

    /// <summary>"press enter" as the last words sends the message.</summary>
    public static (string Text, bool Enter) EnterCommand(string s)
    {
        var m = Regex.Match(s, @"[\s,.!?]*\b(?:and\s+)?(?:press|hit) enter[.!]?\s*$", RegexOptions.IgnoreCase);
        if (!m.Success) return (s, false);
        // Keeps the punctuation the sentence had before the command.
        var end = Regex.Match(m.Value, @"^[.!?]").Value;
        return (s[..m.Index] + end, true);
    }

    public static bool IsScratchThat(string s) => Regex.IsMatch(s, @"^\W*(?:scratch|undo|delete) that\W*$", RegexOptions.IgnoreCase);

    /// <summary>The person said just the trigger and nothing else.</summary>
    public static string? WholeSnippet(IEnumerable<Snippet> snippets, string s)
    {
        static string Key(string t) => string.Join(" ", Regex.Matches(t.ToLowerInvariant(), @"[\p{L}\p{N}]+").Select(m => m.Value));
        var k = Key(s);
        return k == "" ? null : snippets.FirstOrDefault(x => Key(x.Trigger) == k)?.Expansion;
    }

    /// <summary>Splits off the sentences that are complete, leaving the one still being written.</summary>
    public static (string[] Sentences, int Used) FinishedSentences(string s, bool final)
    {
        var parts = new List<string>();
        int used = 0;
        foreach (Match m in Regex.Matches(s, @"(?<=[.!?…][""”’)]*)(?<!\b(?:Mr|Mrs|Ms|Dr|St|vs|etc|e\.g|i\.e)\.)(?<!^\s*\d+\.|\n\s*\d+\.)\s+|\n+")) { parts.Add(s[used..(m.Index + m.Length)]); used = m.Index + m.Length; }
        if (final && used < s.Length) { parts.Add(s[used..]); used = s.Length; }
        return ([.. parts], used);
    }

    /// <summary>Removes formatting that sounds wrong when read aloud.</summary>
    public static string Speakable(string s)
    {
        s = Regex.Replace(s, @"\[([^\]]+)\]\([^)]*\)", "$1");
        s = Regex.Replace(s, @"https?://\S+", "link");
        s = Regex.Replace(s, @"^\s*(?:[-•*]|#{1,6})\s+", "", RegexOptions.Multiline);
        return Regex.Replace(s, @"[*`_#]+", "").Trim();
    }

    /// <summary>Catches an AI answering, summarising or inventing instead of tidying.</summary>
    public static bool IsFaithful(string output, string input)
    {
        static List<string> Tokens(string s) => [.. Regex.Matches(s.ToLowerInvariant().Replace('’', '\''), @"[\p{L}\p{N}']+").Select(m => m.Value)];
        List<string> i = Tokens(input), o = Tokens(output);
        if (i.Count == 0 || o.Count == 0 || o.Count > i.Count + Math.Max(3, i.Count / 5)) return false;
        if (i.Count >= 12 && o.Count < i.Count * .35) return false;
        var known = i.ToHashSet();
        // Swapping who is speaking changes the meaning even when every other word matches.
        static IEnumerable<string> People(List<string> t) => t.Select(w => w.Split('\'')[0]).Where(w => w is "i" or "we" or "you" or "he" or "she" or "they");
        if (People(o).Except(People(i)).Any()) return false;
        string said = $" {string.Join(' ', i)} ", kept = $" {string.Join(' ', o)} ";
        if (new[] { " i think ", " thanks ", " thank you ", " please " }.Any(p => said.Contains(p) && !kept.Contains(p))) return false;
        // A question that lost its question word has been answered.
        var first = i.FirstOrDefault(w => w is not ("um" or "uh" or "so" or "and" or "okay" or "ok" or "hey"));
        if (first is "what" or "who" or "when" or "where" or "why" or "how" or "which" && !o.Any(w => w.StartsWith(first))) return false;
        // Dropping words is only right when the speaker was correcting themselves.
        if (!known.Overlaps(["actually", "wait", "scratch", "sorry", "rather", "mean", "no"]))
        {
            var meaningful = known.Except(["so", "like", "you", "know", "well", "okay", "ok", "just", "basically", "um", "uh"]).ToList();
            if (meaningful.Except(o).Count() > Math.Max(2, meaningful.Count / 4)) return false;
        }
        var words = o.Where(w => !w.Any(char.IsDigit)).ToList();
        return words.Count == 0 || words.Count(w => !known.Contains(w)) <= Math.Max(1, words.Count / 5);
    }
}
