using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Whisper.net.LibraryLoader;

namespace VoiceFlow;

/// <summary>Runs a dictation from key press to pasted text, and shows what's happening.</summary>
sealed class MainWindow : Window
{
    enum Phase { Loading, Idle, Listening, Thinking }

    readonly TextBlock status = new() { FontSize = 16, TextWrapping = TextWrapping.Wrap };
    readonly ProgressBar meter = new() { Height = 6, Margin = new(0, 10, 0, 10), Maximum = 1 };
    readonly TextBox last = new() { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MinHeight = 60, MaxHeight = 200, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    readonly TextBlock detail = new() { Opacity = .6, Margin = new(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
    readonly Button settingsButton = new() { Content = "Settings", HorizontalAlignment = HorizontalAlignment.Right, Padding = new(10, 3, 10, 3), Margin = new(0, 8, 0, 0) };
    readonly Recorder recorder = new();
    readonly HotkeyListener hotkey;
    Transcriber? transcriber;
    static readonly string SettingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VoiceFlow", "settings.json");
    Settings settings = Settings.Load(SettingsPath);
    Phase phase = Phase.Loading;
    string engine = "";
    int generation;                 // lets the time limit of an old dictation be ignored

    public MainWindow()
    {
        Title = "Voice Flow";
        Width = 380;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.CanMinimize;
        Topmost = true;             // the only sign that it's listening, until there's a pill
        Content = new StackPanel { Margin = new(16), Children = { status, meter, last, detail, settingsButton } };
        hotkey = new(action => Dispatcher.BeginInvoke(() => Perform(action))) { Hotkey = settings.Hotkey };
        settingsButton.Click += (_, _) => OpenSettings();
        Loaded += async (_, _) => await Prepare();
    }

    string Keys => Keyboard.Describe(settings.Hotkey);

    void OpenSettings()
    {
        if (phase is Phase.Listening or Phase.Thinking) return;
        var window = new SettingsWindow(settings.Hotkey) { Owner = this, Topmost = true };
        hotkey.Paused = true;
        try
        {
            if (window.ShowDialog() != true) return;
            settings = settings with { Hotkey = window.Result };
            hotkey.Hotkey = settings.Hotkey;
            if (phase == Phase.Idle) Ready();
            settings.Save(SettingsPath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { detail.Text = $"Couldn't save your settings: {e.Message}"; }
        finally { hotkey.Paused = false; }
    }

    async Task Prepare()
    {
        try
        {
            hotkey.Start();
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VoiceFlow", "models");
            status.Text = "Getting the speech model ready…";
            var progress = new Progress<double>(p =>
            {
                if (transcriber != null) return;
                meter.Value = p;
                status.Text = $"Downloading the speech model (574 MB, once)… {p:P0}";
            });
            var path = await Task.Run(() => SpeechModel.Ensure(folder, progress));
            status.Text = "Loading the speech model…";
            var language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            transcriber = await Task.Run(async () =>
            {
                var t = new Transcriber(path, language);
                await t.WarmUp();
                return t;
            });
            engine = $"Running on {RuntimeOptions.LoadedLibrary}";
            detail.Text = engine;
            Ready();
        }
        catch (Exception e) { status.Text = $"Couldn't start: {e.Message}"; }
    }

    void Ready(string? message = null)
    {
        phase = Phase.Idle;
        meter.Value = 0;
        status.Text = message ?? $"Hold {Keys} and speak";
    }

    void Perform(HotkeyAction action)
    {
        switch (action)
        {
            case HotkeyAction.Start: Begin(); break;
            case HotkeyAction.Lock: if (phase == Phase.Listening) status.Text = $"Listening hands-free. Tap {Keys} to finish"; break;
            case HotkeyAction.Finish: Finish(); break;
            case HotkeyAction.Cancel: Cancel(); break;
        }
    }

    void Begin()
    {
        if (phase != Phase.Idle) { hotkey.Reset(); return; }
        try
        {
            recorder.Start(level => Dispatcher.BeginInvoke(() => { if (phase == Phase.Listening) meter.Value = level; }));
        }
        catch (Exception e)
        {
            hotkey.Reset();
            Ready($"Couldn't use the microphone: {e.Message}");
            return;
        }
        phase = Phase.Listening;
        status.Text = "Listening…";
        int mine = ++generation;
        _ = Task.Delay(TimeSpan.FromMinutes(20)).ContinueWith(_ => Dispatcher.BeginInvoke(() =>
        {
            if (generation == mine && phase == Phase.Listening) { hotkey.Reset(); Finish(); }
        }));
    }

    async void Cancel()
    {
        if (phase != Phase.Listening) return;
        phase = Phase.Thinking;         // nothing new starts until the microphone is closed
        try { await recorder.Stop(); } catch (Exception) { }    // it's being thrown away
        Ready();
    }

    async void Finish()
    {
        if (phase != Phase.Listening) return;
        phase = Phase.Thinking;
        status.Text = "Writing…";
        meter.Value = 0;
        try
        {
            await Task.Delay(120);      // catch the tail of the last word
            var samples = await recorder.Stop();
            var clock = Stopwatch.StartNew();
            var text = await Task.Run(() => transcriber!.Transcribe(samples));
            detail.Text = $"{engine} · {samples.Length / (double)Transcriber.SampleRate:0.0}s of speech took {clock.Elapsed.TotalSeconds:0.0}s";
            if (text == "") { Ready("Didn't catch that. Is the right microphone set as default?"); return; }
            last.Text = text;           // shown before pasting, so nothing is lost if there was no text field
            await Inserter.Insert(text);
            Ready();
        }
        catch (Exception e) { Ready($"That didn't work: {e.Message}"); }
    }
}
