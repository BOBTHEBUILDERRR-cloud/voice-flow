using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace VoiceFlow;

/// <summary>Chooses the shortcut: a modifier from the list, then any key you press.</summary>
sealed class HotkeyPicker : StackPanel
{
    readonly Controller c;
    readonly Button action;
    readonly TextBlock note = Ui.Text("", 12.5, "Muted");
    Modifier modifier;
    int key;
    bool choosing;

    public HotkeyPicker(Controller c)
    {
        this.c = c;
        (modifier, key) = (c.Settings.Hotkey.Modifier, c.Settings.Hotkey.Key);
        action = Ui.Button("", () => { choosing = true; c.Hotkeys.Paused = true; Show(); action!.Focus(); });
        action.MinWidth = 126;
        var clear = Ui.IconButton(Icons.Close, "No action key", () => { Done(); key = 0; Apply(); });
        var menu = Ui.Menu("Modifier key", Enum.GetValues<Modifier>().Select(m => (Hotkey.Label(m), m)), modifier, m => { modifier = m; Apply(); });
        Children.Add(Ui.Row("Shortcut", "One modifier key, plus any action key you like", menu, Ui.Text("+", 15, "Muted"), action, clear));
        Children.Add(note.With(n => n.Margin = new(0, 8, 0, 0)));
        action.PreviewKeyDown += Choose;
        action.LostKeyboardFocus += (_, _) => { if (choosing) { Done(); Show(); } };
        Unloaded += (_, _) => Done();
        Show();
    }

    void Done() { if (choosing) c.Hotkeys.Paused = false; choosing = false; }

    void Choose(object sender, KeyEventArgs e)
    {
        if (!choosing) return;
        e.Handled = true;
        // Alt combinations and input methods hide the real key behind these.
        var pressed = e.Key switch { Key.System => e.SystemKey, Key.ImeProcessed => e.ImeProcessedKey, Key.DeadCharProcessed => e.DeadCharProcessedKey, _ => e.Key };
        int code = KeyInterop.VirtualKeyFromKey(pressed);
        if (code == 0 || Hotkey.IsModifierKey(code)) return;        // waiting for the action key itself
        Done();
        if (code != Hotkey.Esc) key = code;
        Apply();
    }

    void Apply()
    {
        var h = new Hotkey(modifier, key);
        if (h.Problem == null && h != c.Settings.Hotkey)
        {
            c.Hotkeys.Hotkey = h;
            c.Store.Update(c.Settings with { Hotkey = h });
        }
        Show();
    }

    void Show()
    {
        var h = new Hotkey(modifier, key);
        action.Content = choosing ? "Press a key…" : key == 0 ? "Choose a key" : Keyboard.Name(key);
        note.Text = choosing ? "Press the action key you want, or Esc to keep the old one."
            : h.Problem is { } p ? $"{p} Still using {c.Keys}."
            : $"Hold {c.Keys} to talk. Add {h.EditLabel} to edit, or {h.AskLabel} to ask.";
        note.Res(TextBlock.ForegroundProperty, !choosing && h.Problem != null ? "Warn" : "Muted");
    }
}

/// <summary>Picks an AI, takes its key, proves it works and saves it.</summary>
sealed class AiSetup : StackPanel
{
    readonly Controller c;
    readonly Action changed;

    public AiSetup(Controller c, Action changed) { (this.c, this.changed) = (c, changed); Show(c.Settings.Provider); }

    void Show(AIProvider p)
    {
        Children.Clear();
        Children.Add(Ui.Row("AI", "Answers questions, edits by voice and tidies up", Ui.Choices("AI", [("Groq (free)", AIProvider.Groq), ("Claude", AIProvider.Claude), ("Off", AIProvider.None)], p, v =>
        {
            c.Store.Update(c.Settings with { Provider = v });
            Show(v);
            changed();
        })));
        if (p == AIProvider.None) return;
        bool groq = p == AIProvider.Groq;
        var key = groq ? c.GroqKey : c.ClaudeKey;
        var part = new StackPanel { Margin = new(0, 16, 0, 0) };
        Children.Add(part);
        if (key.Value != null)
        {
            part.Children.Add(Ui.Row("API key", "Saved and encrypted on this PC", Ui.Button("Remove", () => { key.Remove(); Show(p); changed(); })));
            if (!groq) part.Children.Add(Ui.Row("Model", "Smarter models cost more per question", Ui.Menu("Model", [("Opus 5.6 (smartest)", "claude-opus-5-6"), ("Sonnet 5.6 (half the price)", "claude-sonnet-5-6"), ("Haiku 5.5 (cheapest)", "claude-haiku-5-5")], c.Settings.ClaudeModel, m => c.Store.Update(c.Settings with { ClaudeModel = m }))).With(r => r.Margin = new(0, 16, 0, 0)));
            return;
        }
        var problem = Ui.Text("", 12.5, "Warn").With(t => t.Visibility = Visibility.Collapsed);
        var box = new PasswordBox();
        System.Windows.Automation.AutomationProperties.SetName(box, "API key");
        Button save = null!;
        async void Save()
        {
            var k = box.Password.Trim();
            if (k == "" || !save.IsEnabled) return;
            save.IsEnabled = false;
            save.Content = "Checking…";
            problem.Visibility = Visibility.Collapsed;
            try
            {
                CloudAI ai = groq ? new GroqAI(k) : new ClaudeAI(k, c.Settings.ClaudeModel);
                await Task.Run(ai.Verify);
                key.Save(k);
                Show(p);
                changed();
            }
            catch (Exception e)
            {
                problem.Text = e is FlowException ? e.Message : "That key didn't work. Copy it again and check nothing is missing.";
                problem.Visibility = Visibility.Visible;
                save.IsEnabled = true;
                save.Content = "Save";
            }
        }
        save = Ui.Button("Save", Save, "Filled");
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Save(); };
        part.Children.Add(Ui.Down(10,
            Ui.Text(groq ? "Make a free Groq account, create a key and paste it here. Your questions, instructions and selected text are sent to Groq. The free plan has a daily limit. Speech recognition stays on this PC."
                : "Anthropic charges your API account for what you use. Your questions, instructions and selected text are sent to Anthropic, and answers can search the web. Speech recognition stays free and on this PC.", 12.5, "Muted"),
            Ui.Split(box, save), problem,
            groq ? Ui.LinkTo("Get a free key at console.groq.com", "https://console.groq.com/keys") : Ui.LinkTo("Get a key at platform.claude.com", "https://platform.claude.com/settings/keys")));
    }
}

/// <summary>The version, whether there's a newer one, and the button that gets it.</summary>
sealed class UpdateRow : ContentControl
{
    readonly Controller c;
    readonly TextBlock note = Ui.Text("", 12.5, "Muted");
    readonly Button button;
    bool asked;

    public UpdateRow(Controller c)
    {
        this.c = c;
        Focusable = false;
        button = Ui.Button("", Press);
        Content = Ui.Split(Ui.Down(1, Ui.Text($"Version {Updater.Mine.ToString(3)}", 13.5, bold: true), note), button);
        Loaded += (_, _) => { c.Updates.Changed -= Show; c.Updates.Changed += Show; Show(); };
        Unloaded += (_, _) => c.Updates.Changed -= Show;
        Show();
    }

    void Press()
    {
        if (c.Updates.Current == Updater.State.Ready) { c.Updates.Install(); return; }
        asked = true;
        _ = c.Updates.Look(asked: true);
    }

    void Show()
    {
        var u = c.Updates;
        note.Text = u.Current switch
        {
            Updater.State.Checking => "Looking for a new version",
            Updater.State.Downloading => $"Downloading version {u.NewVersion}, {u.Progress:P0}",
            Updater.State.Ready => $"Version {u.NewVersion} is ready. Voice Flow closes and reopens",
            Updater.State.Installing => "Updating",
            Updater.State.Failed => u.Problem,
            _ => asked ? "You have the latest version" : "Checks for new versions by itself",
        };
        button.Content = u.Current switch { Updater.State.Ready => "Update and restart", Updater.State.Failed => "Try again", _ => "Check now" };
        button.IsEnabled = u.Current is Updater.State.UpToDate or Updater.State.Ready or Updater.State.Failed;
    }
}

sealed class SettingsPage : Page
{
    readonly Controller c;

    void Update(Settings s) => c.Store.Update(s);

    void Group(string title, params UIElement?[] rows)
    {
        Heading(title);
        var p = new StackPanel();
        foreach (var r in rows)
        {
            if (r == null) continue;
            if (p.Children.Count > 0) p.Children.Add(Ui.Line().With(l => l.Margin = new(0, 14, 0, 14)));
            p.Children.Add(r);
        }
        Add(Ui.Card(p), 10);
    }

    public SettingsPage(Controller c, MainWindow window) : base("Settings", "Make it yours. Speech recognition always runs on this PC.")
    {
        this.c = c;
        var s = c.Settings;

        void Look(Settings n) { Update(n); Theme.Apply(n); window.Build(Place.Settings); }
        var swatches = Ui.Across(9);
        foreach (var a in Enum.GetValues<Accent>())
        {
            var dot = new RadioButton { GroupName = "accent", IsChecked = a == s.Accent, ToolTip = a.ToString(), Cursor = Cursors.Hand, Margin = new(swatches.Children.Count == 0 ? 0 : 9, 0, 0, 0), Template = Swatch, Background = new SolidColorBrush(Theme.Tint(a, Theme.Dark)) };
            System.Windows.Automation.AutomationProperties.SetName(dot, $"Colour: {a}");
            dot.Click += (_, _) => Look(c.Settings with { Accent = a });
            swatches.Children.Add(dot);
        }
        var name = Ui.Field("Your name", s.Name).With(b => { b.Width = 200; b.MaxLength = 40; });
        name.LostKeyboardFocus += (_, _) => { if (name.Text.Trim() != c.Settings.Name) Update(c.Settings with { Name = name.Text.Trim() }); };
        Group("Look",
            Ui.Row("Your name", "For the greeting. It stays on this PC", name),
            Ui.Row("Appearance", null, Ui.Choices("Appearance", [("Same as Windows", Appearance.System), ("Light", Appearance.Light), ("Dark", Appearance.Dark)], s.Appearance, v => Look(c.Settings with { Appearance = v }))),
            Ui.Row("Colour", null, swatches),
            Ui.Row("Bar position", null, Ui.Choices("Bar position", [("Bottom", BarPlace.Bottom), ("Top", BarPlace.Top)], s.BarPlace, v => Update(c.Settings with { BarPlace = v }))),
            s.Pro ? Ui.Row("Bar look", "How the bar looks while you talk", Ui.Choices("Bar look", Enum.GetValues<BarLook>().Select(l => (l.ToString(), l)), s.BarLook, v => Update(c.Settings with { BarLook = v }))) : null,
            Ui.Row("Show the bar when idle", "Click it to start talking", Ui.Toggle("Show the bar when idle", s.ShowIdlePill, v => Update(c.Settings with { ShowIdlePill = v }))));

        Group("Dictation",
            new HotkeyPicker(c),
            Ui.Row("Language", "The one you speak", Ui.Menu("Language", Languages.All.OrderBy(l => l.Value).Select(l => (l.Value, l.Key)).Prepend(("Work it out each time", "auto")).Prepend(("Same as Windows", "")), s.Language, v => { Update(c.Settings with { Language = v }); c.PrepareEngine(); c.PrepareVoice(); })),
            Ui.Row("Microphone", null, Ui.Menu("Microphone", Recorder.Devices().Select(d => (d, d)).Prepend(("Windows default", "")), s.Microphone, v => Update(c.Settings with { Microphone = v }))),
            Ui.Row("Live preview", "Show words as you say them. Needs a fast PC", Ui.Toggle("Live preview", s.LivePreview, v => Update(c.Settings with { LivePreview = v }))),
            Ui.Row("Spoken commands", "End with “press enter” to send. Say “scratch that” to undo", Ui.Toggle("Spoken commands", s.SpokenCommands, v => Update(c.Settings with { SpokenCommands = v }))),
            Ui.Row("Sounds", null, Ui.Toggle("Sounds", s.Sounds, v => Update(c.Settings with { Sounds = v }))),
            Ui.Row("Mute other audio", "Silences your speakers until you're done talking", Ui.Toggle("Mute other audio", s.MuteWhileDictating, v => Update(c.Settings with { MuteWhileDictating = v }))));

        var smart = Ui.Toggle("AI clean-up", s.SmartCleanup, v => Update(c.Settings with { SmartCleanup = v }));
        void CanTidy() => smart.IsEnabled = c.AI != null;
        CanTidy();
        Group("AI",
            new AiSetup(c, CanTidy),
            Ui.Row("AI clean-up", "Fixes grammar, false starts and self-corrections. Sends what you dictate to the AI above", smart));

        var voiceNote = Ui.Text("", 12.5, "Muted");
        void VoiceState() => voiceNote.Text = !c.Assistant.Speaker.WantsNatural ? "Natural voices sound like a person, but only speak English" : c.Natural.Current switch
        {
            NaturalVoice.State.Downloading => $"Downloading the natural voice, {c.Natural.Progress:P0}. Using a Windows voice until then",
            NaturalVoice.State.Ready => "Runs on this PC. Nothing is sent anywhere",
            NaturalVoice.State.Failed => $"Couldn't get the natural voice, so a Windows one is used. {c.Natural.Problem}",
            _ => "Getting the natural voice ready",
        };
        VoiceState();
        Loaded += (_, _) => c.EngineChanged += VoiceState;
        Unloaded += (_, _) => c.EngineChanged -= VoiceState;
        var voices = (c.Language == "en" ? NaturalVoice.Voices.Select(v => ($"{v} (natural)", NaturalVoice.Prefix + v)) : []).Concat(Speaker.WindowsVoices(c.Language)).Prepend(("Best available", ""));
        Group("Spoken answers",
            Ui.Row("Answer out loud", "When you ask by voice, it talks back", Ui.Toggle("Answer out loud", s.SpeakAnswers, v => { Update(c.Settings with { SpeakAnswers = v }); c.PrepareVoice(); VoiceState(); })),
            Ui.Split(Ui.Down(1, Ui.Text("Voice", 13.5, bold: true), voiceNote), Ui.Button("Play", c.PreviewVoice), Ui.Menu("Voice", voices, s.Voice, v => { Update(c.Settings with { Voice = v }); c.PrepareVoice(); VoiceState(); c.PreviewVoice(); })));

        Group("App",
            Ui.Row("Open when Windows starts", null, Ui.Toggle("Open when Windows starts", StartWithWindows.On, v => StartWithWindows.On = v)),
            Ui.Row("Keep history", "Older dictations are deleted. Your stats stay", Ui.Menu("Keep history", Enum.GetValues<Retention>().Select(r => (r.Label(), r)), s.Retention, v => Update(c.Settings with { Retention = v }))),
            Ui.Row("Clear history", $"{c.Store.History.Count:N0} saved", Ui.Button("Clear…", () => { if (MessageBox.Show("Delete all saved dictations? This can't be undone.", "Voice Flow", MessageBoxButton.OKCancel, MessageBoxImage.Warning) == MessageBoxResult.OK) c.Store.ClearHistory(); })),
            Ui.Row("Your data", "Plain files you can back up", Ui.Button("Show folder", () => Process.Start(new ProcessStartInfo("explorer.exe", $"\"{c.Store.Folder}\"")))),
            Ui.Row("Voice Flow Pro", s.Pro ? "On" : "Free during early access", Ui.Button(s.Pro ? "Manage" : "See what's in it", () => window.Go(Place.Pro))),
            new UpdateRow(c),
            Ui.Row("Update automatically", "Installs new versions while you're away from your PC", Ui.Toggle("Update automatically", s.AutoUpdate, v => Update(c.Settings with { AutoUpdate = v }))));
    }

    static readonly ControlTemplate Swatch = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
        <ControlTemplate TargetType="RadioButton" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
          <Border x:Name="ring" Width="32" Height="32" CornerRadius="16" BorderThickness="2" BorderBrush="Transparent" Background="Transparent">
            <Border Margin="3" CornerRadius="11" Background="{TemplateBinding Background}" />
          </Border>
          <ControlTemplate.Triggers><Trigger Property="IsChecked" Value="True"><Setter TargetName="ring" Property="BorderBrush" Value="{DynamicResource Ink}" /></Trigger></ControlTemplate.Triggers>
        </ControlTemplate>
        """);
}
