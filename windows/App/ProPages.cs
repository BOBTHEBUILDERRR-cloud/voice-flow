using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;

namespace VoiceFlow;

sealed class ProPage : Page
{
    public ProPage(Controller c, MainWindow window) : base("Voice Flow Pro", "Extra power for people who talk a lot. Everything in the free version stays free, with no limits.")
    {
        (string, string, string)[] things =
        [
            ("🪄", "Modes", "Ramble, and get a finished email, to-do list, meeting notes or AI prompt. Make your own too."),
            ("🌍", "Live translation", "Speak your language and it types another one."),
            ("🎧", "Files", "Drop in a recording or video and get the words, plus a summary."),
            ("📊", "Insights", "A year of talking at a glance: best days, top apps, favourite words."),
            ("🌈", "Bar looks", "Aurora, Neon and Mono looks for the floating bar."),
            ("📤", "Export", "Save everything you've ever said as a spreadsheet or document."),
        ];
        for (int i = 0; i < things.Length; i += 2)
            Add(Ui.Columns(14, things.Skip(i).Take(2).Select(t => (UIElement)Ui.Card(Ui.Down(7, new TextBlock { Text = t.Item1, FontSize = 28 }, Ui.Title(t.Item2, 18), Ui.Text(t.Item3, 13, "Muted")))).ToArray()), 14);
        Add(Ui.Card(Ui.Split(Ui.Down(3, Ui.Title(c.Settings.Pro ? "Pro is on" : "Free while it's new", 20), Ui.Text(c.Settings.Pro ? "Thanks for trying it early." : "Pro costs nothing during early access. No account and no card.", 13, "Muted")),
            c.Settings.Pro ? Ui.Button("Turn off", () => { c.Store.Update(c.Settings with { Pro = false }); window.Build(Place.Pro); })
                : Ui.Button("Turn on Pro", () => { c.Store.Update(c.Settings with { Pro = true }); window.Build(Place.Modes); }, "Glow")), 24), 18);
    }
}

sealed class ModesPage : Page
{
    readonly Controller c;
    readonly WrapPanel grid = new();
    readonly TextBox name = Ui.Field("Name, like “Text to my mum”"), emoji = Ui.Field("🎯").With(b => b.Width = 64), order = Ui.Field("What should it do with your words?");
    Guid? editing;

    public ModesPage(Controller c, MainWindow window) : base("Modes", "Pick one, then just talk. It turns what you say into something finished.")
    {
        this.c = c;
        if (c.AI == null) Add(Ui.Card(Ui.Row("Modes need an AI", "Groq is free and takes about a minute to set up.", Ui.Button("Set up", () => window.Go(Place.Settings), "Filled"))));
        string[] languages = ["Spanish", "French", "German", "Italian", "Portuguese", "Dutch", "Polish", "Turkish", "Hindi", "Arabic", "Chinese", "Japanese", "Korean", "English"];
        Add(Ui.Card(Ui.Row("Live translation", "Speak any language and it types this one. Works with or without a mode.",
            Ui.Menu("Live translation", languages.Select(l => (l, l)).Prepend(("Off", "")), c.Settings.TranslateTo, l => c.Store.Update(c.Settings with { TranslateTo = l })))));
        Add(grid);
        Heading("Make your own");
        order.AcceptsReturn = true;
        order.TextWrapping = TextWrapping.Wrap;
        order.MinHeight = 84;
        Add(Ui.Card(Ui.Down(10, new DockPanel { Children = { emoji, name.With(n => n.Margin = new(10, 0, 0, 0)) } }, order, Ui.Split(Ui.Text("Example: “Make it sound warm and short, and always end with love, Sam.”", 12, "Muted").With(t => t.VerticalAlignment = VerticalAlignment.Center), Ui.Button("Save mode", Save, "Filled")))), 10);
        Watch(c.Store, Show);
    }

    void Save()
    {
        if (name.Text.Trim() is not { Length: > 0 } n || order.Text.Trim() is not { Length: > 0 } o) return;
        var e = emoji.Text.Trim() is { Length: > 0 and <= 8 } x ? x : "🎯";
        c.Store.Put(editing is { } id ? new AiMode(n, e, o) { Id = id } : new AiMode(n, e, o));
        editing = null;
        name.Text = emoji.Text = order.Text = "";
    }

    void Show()
    {
        grid.Children.Clear();
        void Tile(AiMode? m, string icon, string title, string text)
        {
            bool on = c.Settings.ActiveMode == m?.Id;
            var words = Ui.Down(5, Ui.Split(new TextBlock { Text = icon, FontSize = 25 }, on ? new Border { CornerRadius = new(10), Padding = new(9, 2, 9, 3), Child = Ui.Text("On", 11.5, "OnAccent", true) }.Res(Border.BackgroundProperty, "Accent") : null,
                m != null && c.Store.Modes.Contains(m) ? Ui.IconButton(Icons.Edit, "Edit", () => { editing = m.Id; name.Text = m.Name; emoji.Text = m.Emoji; order.Text = m.Prompt; name.Focus(); }) : null,
                m != null && c.Store.Modes.Contains(m) ? Ui.IconButton(Icons.Delete, "Delete", () => { if (editing == m.Id) editing = null; c.Store.Delete(m); }) : null),
                Ui.Text(title, 14, bold: true), Ui.Text(text, 12, "Muted").With(t => { t.MaxHeight = 52; t.TextTrimming = TextTrimming.CharacterEllipsis; }));
            var b = new Button { Content = words, Width = 218, Height = 146, Margin = new(0, 0, 12, 12), VerticalContentAlignment = VerticalAlignment.Top }.Res(StyleProperty, "CardButton");
            System.Windows.Automation.AutomationProperties.SetName(b, title + (on ? ", on" : ""));
            b.Click += (_, _) => c.Store.Update(c.Settings with { ActiveMode = m?.Id });
            grid.Children.Add(b);
        }
        Tile(null, "🎙️", "Plain dictation", "Types what you say, in the style you picked for each app.");
        foreach (var m in c.Store.AllModes) Tile(m, m.Emoji, m.Name, m.Prompt);
    }
}

sealed class FilesPage : Page
{
    readonly Controller c;
    readonly StackPanel result = new();
    CancellationTokenSource? stop;

    public FilesPage(Controller c) : base("Files", "Drop in a recording, voice memo or video and get the words. It's read on this PC.")
    {
        this.c = c;
        var zone = new Border { CornerRadius = new(24), Padding = new(30, 46, 30, 46), AllowDrop = true, BorderThickness = new(2), Cursor = Cursors.Hand,
            Child = Ui.Down(8, new Bars(30, idle: true) { Width = 190, Height = 44, Look = BarLook.Aurora, Blend = Theme.Glow(c.Settings.Accent), HorizontalAlignment = HorizontalAlignment.Center },
                Ui.Title("Drop a file here", 22).With(t => t.HorizontalAlignment = HorizontalAlignment.Center), Ui.Text("or click to choose one: MP3, WAV, M4A, WMA, MP4 and more", 13, "Muted").With(t => t.HorizontalAlignment = HorizontalAlignment.Center)) }
            .Res(Border.BackgroundProperty, "Card").Res(Border.BorderBrushProperty, "Line");
        zone.DragEnter += (_, _) => zone.Res(Border.BorderBrushProperty, "Accent");
        zone.DragLeave += (_, _) => zone.Res(Border.BorderBrushProperty, "Line");
        zone.Drop += (_, e) => { zone.Res(Border.BorderBrushProperty, "Line"); if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } f) Read(f[0]); };
        zone.MouseLeftButtonUp += (_, _) =>
        {
            var d = new OpenFileDialog { Filter = "Sound and video|*.mp3;*.wav;*.m4a;*.aac;*.wma;*.flac;*.mp4;*.mov;*.wmv;*.avi;*.m4v|All files|*.*" };
            if (d.ShowDialog() == true) Read(d.FileName);
        };
        Add(zone);
        Add(result);
        Unloaded += (_, _) => stop?.Cancel();
    }

    async void Read(string path)
    {
        stop?.Cancel();
        var mine = stop = new CancellationTokenSource();
        var bar = new ProgressBar { Height = 6, Maximum = 1, BorderThickness = new(0), Margin = new(0, 12, 0, 0) }.Res(ForegroundProperty, "Accent").Res(BackgroundProperty, "Track");
        result.Children.Clear();
        result.Children.Add(Ui.Card(Ui.Down(0, Ui.Split(Ui.Text($"Reading {Path.GetFileName(path)}", 13.5, bold: true), Ui.Button("Stop", () => { mine.Cancel(); result.Children.Clear(); })), bar)));
        string text;
        try { text = await c.TranscribeFile(path, p => Dispatcher.BeginInvoke(() => bar.Value = p), mine.Token); }
        catch (OperationCanceledException) { return; }
        catch (Exception e) { if (!mine.IsCancellationRequested) Say(e is FlowException ? e.Message : "Couldn't read that file."); return; }
        if (mine.IsCancellationRequested) return;
        if (text == "") { Say("Nobody seems to be talking in that file."); return; }
        var words = Ui.Selectable(text, 14);
        var extra = new StackPanel();
        async void Reshape(string title, string order)
        {
            if (c.AI is not { } ai) { extra.Children.Clear(); extra.Children.Add(Ui.Text("That needs an AI. Groq is free: set it up in Settings.", 13, "Muted")); return; }
            extra.Children.Clear();
            extra.Children.Add(Ui.Text("Working on it…", 13, "Muted"));
            string made;
            try { made = await Task.Run(() => ai.Transform(order, text, mine.Token)); }
            catch (Exception e) { made = e is FlowException ? e.Message : "That didn't work. Try again."; }
            if (mine.IsCancellationRequested) return;
            extra.Children.Clear();
            extra.Children.Add(Ui.Card(Ui.Down(8, Ui.Split(Ui.Text(title, 14, bold: true), Ui.CopyButton(() => made)), Ui.Selectable(made, 14))).With(b => Ui.Appear(b)));
        }
        result.Children.Clear();
        var card = Ui.Card(Ui.Down(10, Ui.Split(Ui.Text($"{Path.GetFileName(path)}  ·  {TextRules.WordCount(text):N0} words", 13, "Muted"), Ui.CopyButton(() => text)), words));
        result.Children.Add(Ui.Down(12, Ui.Across(8, Ui.Button("Summarise", () => Reshape("Summary", "Summarise this recording: one sentence, then the key points as a short list."), "Filled"), Ui.Button("Action items", () => Reshape("Action items", "List every task or decision in this recording, one per line, with who it's for if they said.")), Ui.Button("Tidy up", () => Reshape("Tidied up", "Tidy this into clean paragraphs. Keep all the content and the speaker's words."))), extra, card));
        Ui.Appear(card);
    }

    void Say(string s) { result.Children.Clear(); result.Children.Add(Ui.Card(Ui.Text(s))); }
}

sealed class InsightsPage : Page
{
    public InsightsPage(Controller c) : base("Insights", "Your year of talking. Worked out on this PC, and never sent anywhere.")
    {
        var s = c.Store;
        if (s.TotalWords == 0) { Add(Ui.Empty("📊", "Nothing to show yet", "Dictate a few things and come back.")); return; }
        var i = new Insights(s);

        // A square for each day of the last 26 weeks.
        var today = DateTime.Today;
        var first = today.AddDays(-(int)today.DayOfWeek - 25 * 7);
        var map = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
        for (int w = 0; w < 26; w++) map.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        for (int d = 0; d < 7; d++) map.RowDefinitions.Add(new() { Height = GridLength.Auto });
        double most = Math.Max(1, s.Stats.Values.Max(x => x.Words));
        for (var day = first; day <= today; day = day.AddDays(1))
        {
            int n = s.Stats.GetValueOrDefault(Store.DayKey(day))?.Words ?? 0, at = (day - first).Days;
            var box = new Border { Width = 19, Height = 19, CornerRadius = new(6), Margin = new(2.5), ToolTip = $"{day:d MMMM}: {n:N0} words", Opacity = n == 0 ? 1 : .3 + .7 * Math.Sqrt(n / most) }.Res(Border.BackgroundProperty, n == 0 ? "Fill" : "Accent");
            Grid.SetColumn(box, at / 7);
            Grid.SetRow(box, at % 7);
            map.Children.Add(box);
        }
        Add(Ui.Card(Ui.Down(13, Ui.Text("The last six months", 13.5, bold: true), map)));
        Add(Ui.Columns(12, Tile($"{i.BestStreak} days", "longest streak"), Tile($"{i.BestDay.Words:N0} words", i.BestDay.Day == null ? "best day" : $"best day, {DateTime.Parse(i.BestDay.Day, System.Globalization.CultureInfo.InvariantCulture):d MMMM}"), Tile($"{s.TotalWords / 250.0:N0} pages", "of a book, in total")));

        var apps = new StackPanel();
        double top = Math.Max(1, i.Apps.Select(a => a.Words).DefaultIfEmpty().Max());
        foreach (var (app, n) in i.Apps)
        {
            var fill = new Border { CornerRadius = new(5), Height = 8, Width = 0, HorizontalAlignment = HorizontalAlignment.Left }.Res(Border.BackgroundProperty, "Accent");
            fill.Animate(WidthProperty, Math.Max(8, 270 * n / top), .8, .2);
            apps.Children.Add(Ui.Down(5, Ui.Split(Ui.Text(app, 13), Ui.Text($"{n:N0}", 12.5, "Muted")), fill).With(p => p.Margin = new(0, 0, 0, 12)));
        }
        var cloud = new WrapPanel();
        foreach (var (word, n) in i.Words) cloud.Children.Add(Ui.Text(word, 13 + 12.0 * n / i.Words[0].Times, n == i.Words[0].Times ? "Accent" : "Ink", true).With(t => { t.Margin = new(0, 0, 13, 5); t.ToolTip = $"{n} times"; t.VerticalAlignment = VerticalAlignment.Center; }));
        if (i.Apps.Length > 0) Add(Ui.Columns(14, Ui.Card(Ui.Down(14, Ui.Text("Where you talk most (words)", 13.5, bold: true), apps)), Ui.Card(Ui.Down(12, Ui.Text("Your favourite words", 13.5, bold: true), cloud))));

        var hours = new Grid { Height = 70 };
        double busiest = Math.Max(1, i.Hours.Max());
        for (int h = 0; h < 24; h++)
        {
            hours.ColumnDefinitions.Add(new());
            var b = new Border { CornerRadius = new(4), Margin = new(2.5, 0, 2.5, 0), VerticalAlignment = VerticalAlignment.Bottom, Height = 4, ToolTip = $"{h}:00, {i.Hours[h]:N0} words" }.Res(Border.BackgroundProperty, i.Hours[h] == 0 ? "Fill" : "Accent");
            b.Animate(HeightProperty, Math.Max(4, 70 * i.Hours[h] / busiest), .7, .2 + h * .015, Ui.Spring);
            Grid.SetColumn(b, h);
            hours.Children.Add(b);
        }
        Add(Ui.Card(Ui.Down(9, Ui.Text("When you talk", 13.5, bold: true), hours, Ui.Columns(0, Ui.Text("Midnight", 11.5, "Muted"), Ui.Text("6 am", 11.5, "Muted"), Ui.Text("Noon", 11.5, "Muted"), Ui.Text("6 pm", 11.5, "Muted")))));
        void Save(string kind, string ext, Func<string> make)
        {
            var d = new SaveFileDialog { FileName = "My dictations" + ext, Filter = $"{kind}|*{ext}" };
            if (d.ShowDialog() != true) return;
            try { File.WriteAllText(d.FileName, make(), new System.Text.UTF8Encoding(true)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { MessageBox.Show(e.Message, "Voice Flow"); }
        }
        Add(Ui.Card(Ui.Row("Export", $"{s.History.Count:N0} saved dictations", Ui.Button("Spreadsheet", () => Save("Spreadsheet", ".csv", () => Export.Csv(s.History))), Ui.Button("Document", () => Save("Markdown", ".md", () => Export.Markdown(s.History))))));
    }

    static Border Tile(string value, string label) => Ui.Card(Ui.Down(3, Ui.Title(value, 22), Ui.Text(label, 12.5, "Muted")), 17);
}
