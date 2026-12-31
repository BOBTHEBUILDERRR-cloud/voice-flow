using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace VoiceFlow;

sealed class HomePage : Page
{
    readonly Controller c;
    readonly MainWindow window;
    readonly StackPanel setup = new(), history = new();
    readonly TextBox search = Ui.Field("Search your dictations");
    int limit = 60;

    static string Greeting(string name)
    {
        var part = Shots.Active ? "Good afternoon" : DateTime.Now.Hour switch { < 5 => "Up late", < 12 => "Good morning", < 18 => "Good afternoon", _ => "Good evening" };
        return name == "" ? part : $"{part}, {name}";
    }

    public HomePage(Controller c, MainWindow window) : base(Greeting(c.Settings.Name), $"Hold {c.Keys} in any app, speak, and let go.")
    {
        (this.c, this.window) = (c, window);
        Add(new AskBox(c.Assistant, "Ask anything", () => window.Go(Place.Ask), () => c.StartHandsFree(Mode.Ask)), 14);
        Add(setup);
        void Setup() { if (IsVisible || setup.Children.Count == 0) ShowSetup(); }
        Loaded += (_, _) => { c.EngineChanged += Setup; c.Updates.Changed += Setup; };
        Unloaded += (_, _) => { c.EngineChanged -= Setup; c.Updates.Changed -= Setup; };
        ShowSetup();

        var s = c.Store;
        Add(Ui.Columns(12,
            Stat(s.TotalWords, n => $"{n:N0}", "words dictated"), Stat(s.WordsPerMinute, n => $"{n:0}", "words a minute"),
            Stat(s.Streak(DateTime.Now), n => $"{n:0}", "day streak"), Stat(s.MinutesSaved, n => s.MinutesSaved >= 60 ? $"{n / 60:0.0} h" : $"{n:0} min", "saved vs. typing")));
        Add(Ui.Card(Chart(s.LastDays(14, DateTime.Now))));
        Add(Ui.Card(Ui.Down(11,
            Shortcut("Hold to talk, let go to paste", c.Keys),
            Shortcut("Double-tap to go hands-free, tap once to finish", c.Keys, c.Keys),
            Shortcut("Also hold it to change selected text by voice", c.Keys, c.Settings.Hotkey.EditLabel),
            Shortcut("Also hold it to ask the AI a question", c.Keys, c.Settings.Hotkey.AskLabel),
            Shortcut("Cancel, or stop an answer", "Esc"))));
        Add(search, 26);
        Add(history, 10);
        // Waits for a pause in typing before searching.
        var pause = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        pause.Tick += (_, _) => { pause.Stop(); limit = 60; ShowHistory(); };
        search.TextChanged += (_, _) => { pause.Stop(); pause.Start(); };
        Watch(c.Store, ShowHistory);
    }

    static Border Stat(double value, Func<double, string> show, string label)
    {
        var n = Ui.Title("", 26);
        Ui.CountUp(n, value, show);
        return Ui.Card(Ui.Down(3, n, Ui.Text(label, 12.5, "Muted")), 17);
    }

    static StackPanel Chart(int[] days)
    {
        var bars = new Grid { Height = 74 };
        int most = Math.Max(1, days.Max());
        for (int i = 0; i < days.Length; i++)
        {
            bars.ColumnDefinitions.Add(new());
            var date = DateTime.Now.AddDays(i - days.Length + 1);
            var b = new Border { CornerRadius = new(6), Margin = new(4, 0, 4, 0), VerticalAlignment = VerticalAlignment.Bottom, Height = 6, ToolTip = $"{date:dddd d MMM}: {days[i]:N0} words" }.Res(Border.BackgroundProperty, days[i] == 0 ? "Fill" : "Accent");
            b.Animate(HeightProperty, Math.Max(6, 74.0 * days[i] / most), .7, .15 + i * .025, Ui.Spring);
            Grid.SetColumn(b, i);
            bars.Children.Add(b);
        }
        return Ui.Down(12, Ui.Split(Ui.Text("Last two weeks", 13, bold: true), Ui.Text($"{days.Sum():N0} words", 12.5, "Muted")), bars);
    }

    static Grid Shortcut(string what, params string[] keys) => Ui.Split(Ui.Text(what, 13, "Muted").With(t => t.VerticalAlignment = VerticalAlignment.Center), Ui.Across(5, keys.Select(Ui.KeyCap)));

    void ShowSetup()
    {
        setup.Children.Clear();
        void Step(string emoji, string title, string text, string? button = null, Action? act = null, double? progress = null)
        {
            var words = Ui.Down(2, Ui.Text(title, 14, bold: true), Ui.Text(text, 12.5, "Muted"));
            if (progress is { } p) words.Children.Add(new ProgressBar { Height = 6, Maximum = 1, Value = p, BorderThickness = new(0), Margin = new(0, 9, 0, 2) }.Res(ForegroundProperty, "Accent").Res(BackgroundProperty, "Track"));
            var row = new DockPanel();
            var icon = Ui.Badge(emoji).With(b => b.Margin = new(0, 0, 15, 0));
            row.Children.Add(icon);
            row.Children.Add(Ui.Split(words, button == null ? null : Ui.Button(button, act!, "Filled")));
            setup.Children.Add(Ui.Card(row, 16).With(b => b.Margin = new(0, setup.Children.Count == 0 ? 0 : 10, 0, 0)));
        }
        if (c.Updates.Current == Updater.State.Ready) Step("🎁", $"Version {c.Updates.NewVersion} is ready", "Voice Flow closes and reopens. It takes a few seconds.", "Update", () => c.Updates.Install());
        if (c.HotkeyProblem is { } h) Step("⌨️", "Shortcut not working", h);
        if (c.EngineState == Controller.Engine.Downloading) Step("📥", "Getting the speech model", "A 574 MB download, once. After that, dictation works without internet.", progress: c.EngineProgress);
        if (c.EngineState == Controller.Engine.Failed) Step("⚠️", "Speech model problem", c.EngineNote, "Try again", c.PrepareEngine);
        if (c.AI == null) Step("✨", "Turn on the AI", "Unlocks asking questions, editing by voice and smarter clean-up. Groq is free and takes about a minute.", "Set up", () => window.Go(Place.Settings));
    }

    void ShowHistory()
    {
        history.Children.Clear();
        var s = c.Store;
        search.Visibility = s.History.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (s.History.Count == 0) { history.Children.Add(Ui.Empty("🎙️", "Your dictations will show up here", $"Click into any text box, hold {c.Keys} and say something.")); return; }
        var q = search.Text.Trim();
        var hits = s.History.Where(h => q == "" || h.Text.Contains(q, StringComparison.CurrentCultureIgnoreCase) || h.App.Contains(q, StringComparison.CurrentCultureIgnoreCase)).ToList();
        if (hits.Count == 0) history.Children.Add(Ui.Text($"Nothing matches “{q}”.", 13, "Muted"));
        foreach (var day in hits.Take(limit).GroupBy(h => h.Date.Date))
        {
            var name = day.Key == DateTime.Today ? "Today" : day.Key == DateTime.Today.AddDays(-1) ? "Yesterday" : day.Key.ToString("dddd d MMMM");
            history.Children.Add(Ui.Text(name, 12.5, "Muted", true).With(t => t.Margin = new(4, 16, 0, 8)));
            var list = new StackPanel();
            foreach (var h in day) { if (list.Children.Count > 0) list.Children.Add(Ui.Line()); list.Children.Add(Entry(h)); }
            history.Children.Add(Ui.Card(list, 0));
        }
        if (hits.Count > limit) history.Children.Add(Ui.Button($"Show more ({hits.Count - limit})", () => { limit += 100; ShowHistory(); }).With(b => { b.Margin = new(0, 14, 0, 0); b.HorizontalAlignment = HorizontalAlignment.Center; }));
    }

    Border Entry(HistoryEntry h)
    {
        var said = Ui.Selectable((h.IsCommand ? "You asked: " : "You said: ") + h.Raw, 12.5, "Muted").With(t => t.Visibility = Visibility.Collapsed);
        var words = Ui.Down(5, Ui.Selectable(h.Text), said, Ui.Text($"{h.Date:t}  ·  {h.App}{(h.IsCommand ? "  ·  voice edit" : "")}", 11.5, "Muted"));
        var buttons = Ui.Across(0, Ui.CopyButton(() => h.Text), Ui.IconButton(Icons.Quote, "Show what you said", () => said.Visibility = said.IsVisible ? Visibility.Collapsed : Visibility.Visible), Ui.IconButton(Icons.Delete, "Delete", () => c.Store.Delete(h)));
        buttons.Opacity = .35;
        var row = new Border { Padding = new(18, 13, 12, 13), Background = Brushes.Transparent, Child = Ui.Split(words, buttons) };
        row.MouseEnter += (_, _) => buttons.Animate(OpacityProperty, 1, .15);
        row.MouseLeave += (_, _) => buttons.Animate(OpacityProperty, .35, .25);
        return row;
    }
}

sealed class AskPage : Grid
{
    public AskPage(Controller c, MainWindow window)
    {
        var a = c.Assistant;
        Margin = new(44, 58, 44, 26);
        MaxWidth = 780;
        RowDefinitions.Add(new() { Height = GridLength.Auto });
        RowDefinitions.Add(new());
        RowDefinitions.Add(new() { Height = GridLength.Auto });
        var speak = Ui.IconButton(Icons.Sound, "Read the answer aloud", a.ToggleSpeaking);
        var fresh = Ui.IconButton(Icons.Add, "New conversation", a.Clear);
        Children.Add(Ui.Down(8, Ui.Split(Ui.Title("Ask"), speak, fresh), Ui.Text($"In any app, hold {c.Keys} and {c.Settings.Hotkey.AskLabel}, then ask out loud. Select text first to ask about it.", 14, "Muted")));
        var talk = new Conversation(a) { Margin = new(0, 20, 0, 16) };
        var ideas = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        foreach (var (emoji, idea) in new[] { ("🧠", "Explain compound interest simply"), ("💡", "Give me 5 names for a study group"), ("💬", "What's a polite way to say no to a meeting?"), ("🍝", "What can I cook with eggs, rice and spinach?") })
        {
            var b = new Button { Content = Ui.Across(13, Ui.Emoji(emoji, 18), Ui.Text(idea, 14)), Margin = new(0, 0, 0, 10) }.Res(StyleProperty, "CardButton");
            b.Click += (_, _) => a.Ask(idea);
            ideas.Children.Add(b);
            Ui.Appear(b, ideas.Children.Count * .06);
        }
        SetRow(talk, 1);
        SetRow(ideas, 1);
        Children.Add(talk);
        Children.Add(ideas);
        var box = new AskBox(a, "Ask anything", null, () => c.StartHandsFree(Mode.Ask));
        var note = Ui.Text(c.AI switch
        {
            GroqAI => "Answers come from Groq's free plan. Your questions and any selected text are sent to Groq. It can't look things up, and it can be wrong.",
            ClaudeAI => "Answers come from Claude, which can search the web. Your questions and any selected text are sent to Anthropic. It can still be wrong.",
            _ => "Asking needs an AI. Groq is free: set it up in Settings.",
        }, 11.5, "Muted");
        var foot = Ui.Down(9, box, c.AI == null ? Ui.Split(note, Ui.Button("Set up the AI", () => window.Go(Place.Settings), "Filled")) : note.With(t => t.TextAlignment = TextAlignment.Center));
        SetRow(foot, 2);
        Children.Add(foot);
        void State()
        {
            bool empty = a.Turns.Count == 0;
            ideas.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            speak.Visibility = fresh.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
            speak.Content = a.Speaker.Speaking ? Icons.Stop : Icons.Sound;
        }
        Loaded += (_, _) => { a.Changed += State; State(); box.TakeFocus(); };
        Unloaded += (_, _) => a.Changed -= State;
        State();
    }
}

sealed class DictionaryPage : Page
{
    public DictionaryPage(Controller c) : base("Dictionary", "Names, jargon and brands it should always spell your way.")
    {
        var term = Ui.Field("Word or name, like Aoife");
        var heard = Ui.Field("Often misheard as (optional): Eva, Ifa");
        void Save()
        {
            if (term.Text.Trim() is not { Length: > 0 } t) return;
            c.Store.Add(new DictionaryEntry(t, heard.Text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)));
            term.Text = heard.Text = "";
            term.Focus();
        }
        foreach (var b in new[] { term, heard }) b.KeyDown += (_, e) => { if (e.Key == Key.Enter) Save(); };
        Add(Ui.Card(Ui.Split(Ui.Columns(10, term, heard), Ui.Button("Add", Save, "Filled"))));
        var list = Add(new StackPanel());
        Watch(c.Store, () =>
        {
            list.Children.Clear();
            if (c.Store.Dictionary.Count == 0) { list.Children.Add(Ui.Empty("📖", "No words yet", "Add the ones it keeps getting wrong. List what it hears instead and it'll swap in the right spelling.")); return; }
            var rows = new StackPanel();
            foreach (var d in c.Store.Dictionary)
            {
                if (rows.Children.Count > 0) rows.Children.Add(Ui.Line());
                rows.Children.Add(Ui.Row(d.Term, d.HeardAs.Length > 0 ? "instead of " + string.Join(", ", d.HeardAs) : null,
                    Ui.IconButton(Icons.Edit, "Edit", () => { term.Text = d.Term; heard.Text = string.Join(", ", d.HeardAs); term.Focus(); }), Ui.IconButton(Icons.Delete, "Delete", () => c.Store.Delete(d))).With(g => g.Margin = new(18, 11, 12, 11)));
            }
            list.Children.Add(Ui.Card(rows, 0));
        });
    }
}

sealed class SnippetsPage : Page
{
    public SnippetsPage(Controller c) : base("Snippets", "Say a short phrase and it types the long version.")
    {
        var trigger = Ui.Field("When I say, like “my scheduling link”");
        var expansion = Ui.Field("Type this instead").With(b => { b.AcceptsReturn = true; b.TextWrapping = TextWrapping.Wrap; b.MinHeight = 92; b.MaxHeight = 220; b.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; });
        void Save()
        {
            if (trigger.Text.Trim() is not { Length: > 0 } t || expansion.Text.Trim() == "") return;
            c.Store.Add(new Snippet(t, expansion.Text));
            trigger.Text = expansion.Text = "";
        }
        var blanks = new WrapPanel();
        foreach (var b in new[] { "{date}", "{time}", "{day}", "{clipboard}" })
            blanks.Children.Add(Ui.Button(b, () => { expansion.SelectedText = b; expansion.CaretIndex += b.Length; expansion.Focus(); }).With(x => { x.Padding = new(11, 5, 11, 5); x.FontSize = 12; x.Margin = new(0, 0, 6, 0); }));
        Add(Ui.Card(Ui.Down(10, trigger, expansion, Ui.Split(Ui.Down(5, Ui.Text("Blanks it fills in for you", 12, "Muted"), blanks), Ui.Button("Save snippet", Save, "Filled")))));
        var list = Add(new StackPanel());
        Watch(c.Store, () =>
        {
            list.Children.Clear();
            if (c.Store.Snippets.Count == 0) { list.Children.Add(Ui.Empty("⚡", "No snippets yet", "Good ones to start with: your email address, a meeting link, or a reply you send all the time.")); return; }
            var rows = new StackPanel();
            foreach (var s in c.Store.Snippets)
            {
                if (rows.Children.Count > 0) rows.Children.Add(Ui.Line());
                rows.Children.Add(Ui.Row($"“{s.Trigger}”", s.Expansion.Length > 220 ? s.Expansion[..220] + "…" : s.Expansion,
                    Ui.IconButton(Icons.Edit, "Edit", () => { trigger.Text = s.Trigger; expansion.Text = s.Expansion; }), Ui.IconButton(Icons.Delete, "Delete", () => c.Store.Delete(s))).With(g => g.Margin = new(18, 11, 12, 11)));
            }
            list.Children.Add(Ui.Card(rows, 0));
        });
    }
}

sealed class StylePage : Page
{
    public StylePage(Controller c) : base("Style", "It notices which app you're in and matches how you write there.")
    {
        const string sample = "Hey, are you free for lunch tomorrow? Let's try the new place.", quick = "Sounds good, see you there.";
        foreach (var (cat, emoji) in new[] { (AppCategory.Personal, "💬"), (AppCategory.Work, "💼"), (AppCategory.Email, "✉️"), (AppCategory.Other, "🗂️") })
        {
            var example = Ui.Text("", 14);
            var detail = Ui.Text("", 12, "Muted");
            void Show() { var t = c.Settings.ToneFor(cat); example.Text = TextRules.Apply(t, sample) + "\n" + TextRules.Apply(t, quick); detail.Text = t.Detail(); }
            Show();
            var pick = Ui.Choices(cat.Label(), Enum.GetValues<Tone>().Select(t => (t.Label(), t)), c.Settings.ToneFor(cat), t =>
            {
                c.Store.Update(c.Settings with { Tones = new(c.Settings.Tones) { [cat] = t } });
                Show();
                Ui.Appear(example, 0, 6);
            });
            var top = Ui.Split(Ui.Across(13, Ui.Badge(emoji), Ui.Down(0, Ui.Text(cat.Label(), 14.5, bold: true), Ui.Text(cat.Examples(), 12, "Muted"))), pick);
            Add(Ui.Card(Ui.Down(13, top, new Border { CornerRadius = new(14), Padding = new(15, 11, 15, 12), Child = example }.Res(Border.BackgroundProperty, "Fill"), detail)));
        }
    }
}

sealed class NotesPage : Grid
{
    readonly Controller c;
    readonly StackPanel list = new();
    readonly TextBox editor;
    readonly FrameworkElement empty;
    readonly Border paper;
    readonly DispatcherTimer save = new() { Interval = TimeSpan.FromMilliseconds(600) };
    Note? open;

    public NotesPage(Controller c)
    {
        this.c = c;
        Margin = new(30, 58, 40, 30);
        ColumnDefinitions.Add(new() { Width = new(210) });
        ColumnDefinitions.Add(new());
        Children.Add(new DockPanel { Children = { Ui.Split(Ui.Title("Notes", 28), Ui.IconButton(Icons.Add, "New note", New)).With(g => { g.Margin = new(12, 0, 0, 14); DockPanel.SetDock(g, Dock.Top); }), new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } } });
        editor = new TextBox { AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.Wrap, FontSize = 15.5, SpellCheck = { IsEnabled = true } }.Res(StyleProperty, "Plain");
        editor.IsReadOnly = false;
        editor.Res(TextBox.CaretBrushProperty, "Accent");
        editor.TextChanged += (_, _) => { if (open != null && editor.Text != open.Text) { save.Stop(); save.Start(); } };
        save.Tick += (_, _) => Keep();
        var tools = Ui.Split(new Border(), Ui.CopyButton(() => editor.Text), Ui.IconButton(Icons.Delete, "Delete note", () => { if (open is { } n) { save.Stop(); open = null; c.Store.Delete(n); Open(c.Store.Notes.OrderByDescending(x => x.Modified).FirstOrDefault()); } }));
        DockPanel.SetDock(tools, Dock.Top);
        paper = Ui.Card(new DockPanel { Children = { tools, new ScrollViewer { Content = editor, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new(14, 4, 14, 14) } } }, 12);
        empty = Ui.Down(16, Ui.Empty("🗒️", "Think out loud", $"Open a note, hold {c.Keys} and talk. Notes stay on this PC."), Ui.Button("New note", New, "Filled").With(b => b.HorizontalAlignment = HorizontalAlignment.Center)).With(p => p.VerticalAlignment = VerticalAlignment.Center);
        foreach (var e in new FrameworkElement[] { paper, empty }) { e.Margin = new(18, 0, 0, 0); SetColumn(e, 1); Children.Add(e); }
        Unloaded += (_, _) => Keep();
        Open(c.Store.Notes.OrderByDescending(x => x.Modified).FirstOrDefault());
    }

    void New() { Keep(); var n = new Note("", DateTime.Now); c.Store.Put(n); Open(n); editor.Focus(); }

    void Keep()
    {
        save.Stop();
        if (open == null || editor.Text == open.Text) return;
        open = open with { Text = editor.Text, Modified = DateTime.Now };
        c.Store.Put(open);
        ShowList();
    }

    void Open(Note? n)
    {
        Keep();
        open = n;
        editor.Text = n?.Text ?? "";
        paper.Visibility = n == null ? Visibility.Collapsed : Visibility.Visible;
        empty.Visibility = n == null ? Visibility.Visible : Visibility.Collapsed;
        ShowList();
    }

    void ShowList()
    {
        list.Children.Clear();
        foreach (var n in c.Store.Notes.OrderByDescending(x => x.Modified))
        {
            var b = new RadioButton { GroupName = "notes", IsChecked = n.Id == open?.Id, Content = Ui.Down(1, Ui.Text(n.Title, 13, bold: true).With(t => { t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; t.MaxWidth = 170; t.HorizontalAlignment = HorizontalAlignment.Left; }), Ui.Text($"{n.Modified:d MMM}, {n.Modified:t}", 11, "Muted")), Height = 52 }.Res(StyleProperty, "Choice");
            b.Style = null;
            b.Template = NoteTemplate;
            b.Cursor = Cursors.Hand;
            b.Click += (_, _) => { if (n.Id != open?.Id) Open(c.Store.Notes.FirstOrDefault(x => x.Id == n.Id)); };
            list.Children.Add(b);
        }
    }

    static readonly ControlTemplate NoteTemplate = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
        <ControlTemplate TargetType="RadioButton" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
          <Border x:Name="b" Background="Transparent" CornerRadius="13" Padding="12,6"><ContentPresenter VerticalAlignment="Center" /></Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="b" Property="Background" Value="{DynamicResource Fill}" /></Trigger>
            <Trigger Property="IsChecked" Value="True"><Setter TargetName="b" Property="Background" Value="{DynamicResource Card}" /></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);
}
