using System.Globalization;
using System.IO;
using System.Windows.Threading;
using Whisper.net.LibraryLoader;

namespace VoiceFlow;

/// <summary>Runs a dictation from key press to pasted text. Use it from the window's thread.</summary>
sealed class Controller
{
    public enum Phase { Idle, Listening, Thinking, Message, Done }
    public enum Engine { Downloading, Loading, Ready, Failed }

    public static string LocalFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VoiceFlow");
    public static string DataFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VoiceFlow");

    readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
    readonly IMicrophone mic;
    readonly Mute mute = new();
    Transcriber? transcriber;
    CancellationTokenSource? preview;
    int generation;                 // lets late callbacks from an old dictation be ignored
    string? lastPasted, trouble;

    public Store Store { get; }
    public Assistant Assistant { get; }
    public NaturalVoice Natural { get; }
    public HotkeyListener Hotkeys { get; }
    public Updater Updates { get; }
    public bool ReadingFile { get; private set; }
    public ApiKey GroqKey { get; }
    public ApiKey ClaudeKey { get; }

    public Phase Now { get; private set; }
    public Mode Mode { get; private set; }
    public bool Locked { get; private set; }
    public string Message { get; private set; } = "";
    public string Live { get; private set; } = "";
    public Engine EngineState { get; private set; } = Engine.Loading;
    public double EngineProgress { get; private set; }
    public string EngineNote { get; private set; } = "";
    /// <summary>The keyboard couldn't be watched, so only clicking works.</summary>
    public string? HotkeyProblem { get; private set; }

    public event Action? Changed;
    public event Action<float>? Level;
    public event Action? EngineChanged;
    public event Action? AnswerWanted;

    public Controller(Store store, IMicrophone? microphone = null)
    {
        Store = store;
        Updates = new(this);
        mic = microphone ?? new Recorder();
        GroqKey = new(store.Folder, "groq");
        ClaudeKey = new(store.Folder, "claude");
        Natural = new(Path.Combine(LocalFolder, "voice"));
        Natural.Changed += () => ui.BeginInvoke(() => EngineChanged?.Invoke());
        Assistant = new(() => AI, new Speaker(Natural, () => Store.Settings, () => Language));
        Hotkeys = new((action, mode) => ui.BeginInvoke(() => Perform(action, mode))) { Hotkey = store.Settings.Hotkey };
        Hotkeys.OnEscape = () => ui.BeginInvoke(() => { if (Assistant.Aloud || Assistant.Speaker.Speaking) Assistant.Stop(); });
    }

    public Settings Settings => Store.Settings;
    public string Keys => Keyboard.Describe(Settings.Hotkey);
    /// <summary>Two letters, or "auto".</summary>
    public string Language => Settings.Language != "" ? Settings.Language : CultureInfo.CurrentUICulture.TwoLetterISOLanguageName is var c && Languages.All.ContainsKey(c) ? c : "en";

    /// <summary>The online AI in use, or null when none is set up.</summary>
    public CloudAI? AI => Settings.Provider switch
    {
        AIProvider.Groq when GroqKey.Value is { } k => new GroqAI(k),
        AIProvider.Claude when ClaudeKey.Value is { } k => new ClaudeAI(k, Settings.ClaudeModel),
        _ => null,
    };

    public void Launch()
    {
        try { Hotkeys.Start(); } catch (Exception e) { HotkeyProblem = $"Windows won't let Voice Flow see your shortcut: {e.Message}"; }
        PrepareEngine();
        PrepareVoice();
        var tidy = new DispatcherTimer { Interval = TimeSpan.FromMinutes(10) };
        tidy.Tick += (_, _) => Store.Prune(DateTime.Now);
        tidy.Start();
    }

    public async void PrepareEngine()
    {
        if (transcriber != null) { transcriber.Language = Language; return; }
        void Set(Engine e, string note = "", double progress = 0) { (EngineState, EngineNote, EngineProgress) = (e, note, progress); EngineChanged?.Invoke(); }
        Set(Engine.Loading);
        try
        {
            var path = await Task.Run(() => SpeechModel.Ensure(Path.Combine(LocalFolder, "models"), p => ui.BeginInvoke(() => { if (EngineState != Engine.Ready) Set(Engine.Downloading, "", p); })));
            Set(Engine.Loading);
            var language = Language;
            transcriber = await Task.Run(async () =>
            {
                var t = new Transcriber(path) { Language = language };
                await t.WarmUp();
                return t;
            });
            transcriber.Language = Language;
            Set(Engine.Ready, $"Running on {(RuntimeOptions.LoadedLibrary is RuntimeLibrary.Vulkan ? "your graphics card" : "your processor")}");
        }
        catch (Exception e) { Set(Engine.Failed, e is System.Net.Http.HttpRequestException ? "Couldn't download the speech model. Check your internet and try again." : e.Message); }
    }

    public void PrepareVoice() { if (Assistant.Speaker.WantsNatural) _ = Natural.Prepare(); }

    // Dictation

    void Set(Phase p) { Now = p; Changed?.Invoke(); }

    void Perform(HotkeyAction action, Mode mode)
    {
        switch (action)
        {
            case HotkeyAction.Start: Begin(mode); break;
            case HotkeyAction.SetMode: if (Now == Phase.Listening) { Mode = mode; Changed?.Invoke(); } break;
            case HotkeyAction.Lock: if (Now == Phase.Listening) { Locked = true; Changed?.Invoke(); } break;
            case HotkeyAction.Finish: Finish(); break;
            case HotkeyAction.Cancel: Cancel(); break;
        }
    }

    /// <summary>Started by clicking instead of holding the key.</summary>
    public void StartHandsFree(Mode mode = Mode.Dictate)
    {
        if (Now is Phase.Listening or Phase.Thinking) return;
        Hotkeys.ForceLock();
        Begin(mode);
        if (Now == Phase.Listening) { Locked = true; Changed?.Invoke(); }
    }
    public void CancelByClick() { Hotkeys.Reset(); Cancel(); }
    public void FinishByClick() { Hotkeys.Reset(); Finish(); }

    async void Begin(Mode mode)
    {
        if (Now == Phase.Listening) return;
        if (Now == Phase.Thinking) { Hotkeys.Reset(); return; }
        if (transcriber == null)
        {
            Fail(EngineState switch { Engine.Failed => EngineNote, Engine.Downloading => $"Still downloading the speech model, {EngineProgress:P0}", _ => "Still loading the speech model, one moment" });
            return;
        }
        Assistant.StopSpeaking();           // talking over an answer interrupts it
        int mine = ++generation;
        try { mic.Start(Settings.Microphone, level => ui.BeginInvoke(() => { if (generation == mine && Now == Phase.Listening) Level?.Invoke(level); })); }
        catch (Exception) { Fail("Couldn't use the microphone. Check that it's plugged in and allowed in Windows' privacy settings"); return; }
        (Mode, Locked, Live) = (mode, false, "");
        Set(Phase.Listening);
        preview = new CancellationTokenSource();
        if (Settings.LivePreview) _ = Preview(mine, preview.Token);
        await Task.Delay(200);              // a quick brush of the key stays silent
        if (generation != mine || Now != Phase.Listening) return;
        if (Settings.Sounds) Sounds.Start();
        if (Settings.MuteWhileDictating) { await Task.Delay(260); if (generation == mine && Now == Phase.Listening) mute.On(); }
        await Task.Delay(TimeSpan.FromMinutes(20));
        if (generation == mine && Now == Phase.Listening) FinishByClick();
    }

    /// <summary>Shows words while they're being said. Gives up on computers too slow to keep up.</summary>
    async Task Preview(int mine, CancellationToken stop)
    {
        try
        {
            await Task.Delay(900, stop);
            while (generation == mine && Now == Phase.Listening)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var heard = mic.SoFar();
                if (heard.Length > Transcriber.SampleRate * 12) heard = heard[^(Transcriber.SampleRate * 12)..];
                var (text, _) = await Task.Run(() => transcriber!.Transcribe(heard, null, stop), stop);
                if (generation != mine || Now != Phase.Listening) return;
                if (text != "" && text != Live) { Live = text; Changed?.Invoke(); }
                if (clock.Elapsed.TotalSeconds > 1.5) return;
                await Task.Delay(500, stop);
            }
        }
        catch (Exception) { }               // it's only a preview
    }

    async void Cancel()
    {
        if (Now != Phase.Listening) return;
        generation++;
        preview?.Cancel();
        Set(Phase.Thinking);                // nothing new starts until the microphone is closed
        try { await mic.Stop(); } catch (Exception) { }     // it's being thrown away
        mute.Off();
        Set(Phase.Idle);
    }

    async void Finish()
    {
        if (Now != Phase.Listening) return;
        var mode = Mode;
        generation++;
        Set(Phase.Thinking);
        try
        {
            await Task.Delay(120);          // catch the tail of the last word
            preview?.Cancel();
            var samples = await mic.Stop();
            mute.Off();
            if (Settings.Sounds) Sounds.Stop();
            var words = Store.Dictionary.Select(d => d.Term).ToList();
            var (raw, heardIn) = await Task.Run(() => transcriber!.Transcribe(samples, words));
            if (raw == "") { Fail("Didn't catch that"); return; }
            double seconds = samples.Length / (double)Transcriber.SampleRate;
            switch (mode)
            {
                case Mode.Dictate: await Deliver(raw, heardIn, seconds); break;
                case Mode.Edit: await Edit(raw, seconds); break;
                case Mode.Ask:
                    Assistant.Stop();
                    var context = await FrontApp.VisibleSelection();
                    Assistant.Ask(TextRules.Apply(Store.Dictionary, raw), context, Settings.SpeakAnswers);
                    if (!Settings.SpeakAnswers || AI == null) AnswerWanted?.Invoke();
                    Set(Phase.Idle);
                    break;
            }
        }
        catch (Exception e) { mute.Off(); Fail(e is FlowException ? e.Message : "That didn't work. Try again"); }
    }

    async Task Deliver(string raw, string heardIn, double seconds)
    {
        if (Settings.SpokenCommands && TextRules.IsScratchThat(raw))
        {
            if (lastPasted == null) { Fail("Nothing to undo"); return; }
            lastPasted = null;
            await Keyboard.ModifiersUp();
            Keyboard.PressCtrl('Z');
            Done();
            return;
        }
        trouble = null;
        var app = FrontApp.Now();
        var (text, enter) = Settings.SpokenCommands ? TextRules.EnterCommand(raw) : (raw, false);
        text = await Process(text, heardIn, app.Category);
        if (text == "" && !enter) { Fail("Didn't catch that"); return; }
        if (text != "")
        {
            // Saved before pasting, so nothing is lost if there was no text field.
            Store.Record(new(DateTime.Now, raw, text, app.Name, seconds));
            await Inserter.Insert(text);
            lastPasted = text;
        }
        if (enter) Keyboard.PressEnter();
        if (trouble != null) Fail(trouble); else Done();
    }

    /// <summary>Everything between what was heard and what gets typed.</summary>
    public async Task<string> Process(string raw, string heardIn, AppCategory category)
    {
        string Fill(string s) => TextRules.FillIn(s, DateTime.Now, Inserter.ClipboardText);
        if (TextRules.WholeSnippet(Store.Snippets, raw) is { } whole) return Fill(whole);
        var text = TextRules.Tidy(raw, heardIn == "en");
        if (text == "") return "";
        var ai = AI;
        bool reshaped = false, wanted = Store.ActiveMode != null || Settings is { Pro: true, TranslateTo: not "" };
        if (wanted && ai == null) trouble = "Typed it as you said it. Modes and translation need an AI: add one in Settings";
        else if (wanted)
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var order = Store.ActiveMode?.Prompt ?? "Keep the wording and style the same.";
            if (Settings.TranslateTo != "") order += $" Write the result in {Settings.TranslateTo}.";
            // Words are never lost: if the AI can't do it, they're typed the normal way.
            try { text = await ai!.Transform(order, text, limit.Token); reshaped = true; }
            catch (FlowException e) { trouble = $"Typed it as you said it. {e.Message}"; }
            catch (OperationCanceledException) { trouble = "Typed it as you said it. The AI took too long"; }
        }
        if (!reshaped)
        {
            if (Settings.SmartCleanup && ai != null && !wanted) text = await ai.Tidy(text, Store.Dictionary.Select(d => d.Term).Concat(Store.Snippets.Select(s => s.Trigger)));
            text = TextRules.Apply(Settings.ToneFor(category), text);
        }
        return Fill(TextRules.Apply(Store.Snippets, TextRules.Apply(Store.Dictionary, text)));
    }

    async Task Edit(string instruction, double seconds)
    {
        if (AI is not { } ai) { Fail("Editing by voice needs an AI. Add a free one in Settings"); return; }
        var app = FrontApp.Now();
        var selection = await FrontApp.VisibleSelection() ?? (app.IsTerminal ? null : await Inserter.SelectedText());
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        string result;
        try { result = await Task.Run(() => ai.Command(instruction, selection, limit.Token)); }
        catch (OperationCanceledException) { throw new FlowException("The AI took too long. Try again"); }
        if (result == "") { Fail("That command didn't work"); return; }
        Store.Record(new(DateTime.Now, instruction, result, app.Name, seconds, IsCommand: true));
        await Inserter.Insert(result);
        lastPasted = result;
        Done();
    }

    /// <summary>Turns a sound file into text.</summary>
    public async Task<string> TranscribeFile(string path, Action<double> progress, CancellationToken stop)
    {
        if (transcriber is not { } t) throw new FlowException("The speech model is still loading. Try again in a moment.");
        ReadingFile = true;
        try { return await Task.Run(async () =>
        {
            float[] all;
            try { all = SoundFile.Read(path); } catch (Exception e) when (e is not FlowException) { throw new FlowException("Windows can't play that file, so it can't be read."); }
            var text = new System.Text.StringBuilder();
            // In pieces, so there's progress to show and dictation can still get a turn.
            for (int at = 0; at < all.Length;)
            {
                stop.ThrowIfCancellationRequested();
                int end = QuietSpot(all, at + Transcriber.SampleRate * 28);
                var (part, _) = await t.Transcribe(all[at..end], null, stop);
                if (part != "") text.Append(text.Length > 0 ? " " : "").Append(part);
                at = end;
                progress(at / (double)all.Length);
            }
            return text.ToString();
        }, stop); }
        finally { ReadingFile = false; }
    }

    /// <summary>The quietest moment in the five seconds before "near", so words aren't cut in half.</summary>
    static int QuietSpot(float[] s, int near)
    {
        if (near >= s.Length) return s.Length;
        const int window = Transcriber.SampleRate / 10;
        int best = near;
        double least = double.MaxValue;
        for (int i = near - Transcriber.SampleRate * 5; i + window <= near; i += window / 2)
        {
            double sum = 0;
            for (int j = i; j < i + window; j++) sum += s[j] * s[j];
            if (sum < least) (least, best) = (sum, i + window / 2);
        }
        return best;
    }

    public async void PasteAgain(string text)
    {
        await Task.Delay(250);              // let the menu or card close first
        try { await Inserter.Insert(text); lastPasted = text; } catch (Exception e) { Fail(e is FlowException ? e.Message : "Couldn't paste that"); }
    }

    public void PreviewVoice() { Assistant.StopSpeaking(); Assistant.Speaker.Begin(); Assistant.Speaker.Feed("Hi, this is how I'll sound when you ask me something.", final: true); }

    async void Done()
    {
        int mine = ++generation;
        Set(Phase.Done);
        await Task.Delay(900);
        if (generation == mine && Now == Phase.Done) Set(Phase.Idle);
    }

    async void Fail(string why)
    {
        Hotkeys.Reset();
        int mine = ++generation;
        Message = why;
        Set(Phase.Message);
        await Task.Delay(4000);
        if (generation == mine && Now == Phase.Message) Set(Phase.Idle);
    }

    /// <summary>For taking pictures of the bar.</summary>
    public void Pretend(Phase p, Mode mode, bool locked, string live) { (Mode, Locked, Live, Message) = (mode, locked, live, "Didn't catch that"); Set(p); }
    public void PretendLevel(float level) => Level?.Invoke(level);

    public void Quit() { mute.Off(); Assistant.StopSpeaking(); }
}

/// <summary>Languages Whisper is good at.</summary>
static class Languages
{
    public static readonly SortedDictionary<string, string> All = new()
    {
        ["ar"] = "Arabic", ["bn"] = "Bengali", ["bg"] = "Bulgarian", ["ca"] = "Catalan", ["zh"] = "Chinese", ["hr"] = "Croatian", ["cs"] = "Czech", ["da"] = "Danish", ["nl"] = "Dutch",
        ["en"] = "English", ["et"] = "Estonian", ["fi"] = "Finnish", ["fr"] = "French", ["de"] = "German", ["el"] = "Greek", ["gu"] = "Gujarati", ["he"] = "Hebrew", ["hi"] = "Hindi", ["hu"] = "Hungarian",
        ["id"] = "Indonesian", ["it"] = "Italian", ["ja"] = "Japanese", ["kn"] = "Kannada", ["ko"] = "Korean", ["lv"] = "Latvian", ["lt"] = "Lithuanian", ["ms"] = "Malay", ["mr"] = "Marathi",
        ["no"] = "Norwegian", ["fa"] = "Persian", ["pl"] = "Polish", ["pt"] = "Portuguese", ["pa"] = "Punjabi", ["ro"] = "Romanian", ["ru"] = "Russian", ["sr"] = "Serbian", ["sk"] = "Slovak", ["sl"] = "Slovenian",
        ["es"] = "Spanish", ["sw"] = "Swahili", ["sv"] = "Swedish", ["tl"] = "Tagalog", ["ta"] = "Tamil", ["te"] = "Telugu", ["th"] = "Thai", ["tr"] = "Turkish", ["uk"] = "Ukrainian", ["ur"] = "Urdu", ["vi"] = "Vietnamese",
    };
}
