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
    readonly Recorder recorder = new();
    readonly HotkeyListener hotkey;
    Transcriber? transcriber;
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
        Content = new StackPanel { Margin = new(16), Children = { status, meter, last, detail } };
        hotkey = new(action => Dispatcher.BeginInvoke(() => Perform(action)));
        Loaded += async (_, _) => await Prepare();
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
        status.Text = message ?? "Hold Right Ctrl and speak";
    }

    void Perform(HotkeyAction action)
    {
        switch (action)
        {
            case HotkeyAction.Start: Begin(); break;
            case HotkeyAction.Lock: if (phase == Phase.Listening) status.Text = "Listening hands-free. Tap Right Ctrl to finish"; break;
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
