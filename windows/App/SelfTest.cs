using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace VoiceFlow;

/// <summary>Uses the real keyboard hook, clipboard, speech model and pasting on this PC, with a recording in place of the microphone.</summary>
static class SelfTest
{
    sealed class Recording(float[] sound) : IMicrophone
    {
        public void Start(string device, Action<float> onLevel) => onLevel(.5f);
        public float[] SoFar() => sound;
        public Task<float[]> Stop() => Task.FromResult(sound);
    }

    public static int Run(string log, string? wav)
    {
        int failed = 0;
        var lines = new List<string>();
        void Note(string s) { lines.Add(s); File.WriteAllLines(log, lines); }
        void Check(bool ok, string what) { if (!ok) failed++; Note((ok ? "ok    " : "FAIL  ") + what); }
        var app = Program.NewApp();
        app.Startup += async (_, _) =>
        {
            try { await Go(Check, Note, wav); } catch (Exception e) { failed++; Note("FAIL  " + e); }
            Note(failed == 0 ? "All self-tests passed" : $"{failed} failed");
            app.Shutdown();
        };
        app.Run();
        return failed == 0 ? 0 : 1;
    }

    static async Task<bool> Wait(Func<bool> done, double seconds)
    {
        for (int i = 0; i < seconds * 20; i++) { if (done()) return true; await Task.Delay(50); }
        return done();
    }

    static async Task Go(Action<bool, string> check, Action<string> note, string? wav)
    {
        var folder = Path.Combine(Path.GetTempPath(), $"vf-test-{Guid.NewGuid()}");
        var store = new Store(folder);
        store.Update(store.Settings with { Language = "en", LivePreview = false, Welcomed = true, SpeakAnswers = false });
        var c = new Controller(store, new Recording(wav == null ? new float[16000] : Wave.Read(File.ReadAllBytes(wav)).Samples));
        Theme.Apply(c.Settings);
        c.GroqKey.Save("secret");
        check(new ApiKey(folder, "groq").Value == "secret" && !File.ReadAllText(Path.Combine(folder, "groq.key")).Contains("secret"), "keys are saved encrypted");
        c.GroqKey.Remove();

        var box = new TextBox { AcceptsReturn = true, FontSize = 20 };
        var w = new Window { Content = box, Width = 500, Height = 300, Topmost = true, Title = "Typing test" };
        w.Show();
        w.Activate();
        box.Focus();
        await Task.Delay(800);
        note($"front app: {FrontApp.Now()}, typing window active: {w.IsActive}");

        Clipboard.SetText("precious");
        await Inserter.Insert("Hello from Voice Flow");
        check(box.Text == "Hello from Voice Flow", $"pastes into the text box: \"{box.Text}\"");
        check(Clipboard.GetText() == "precious", "puts the clipboard back");
        box.SelectAll();
        check(await Inserter.SelectedText() == "Hello from Voice Flow", "reads the selection by copying");
        check(Clipboard.GetText() == "precious", "puts the clipboard back after reading");
        note($"selection without copying: {await FrontApp.VisibleSelection() ?? "none"}");
        box.Clear();

        c.Launch();
        check(c.HotkeyProblem == null, "watches the keyboard");
        if (wav == null) return;
        check(await Wait(() => c.EngineState is Controller.Engine.Ready or Controller.Engine.Failed, 400), "speech model finishes loading");
        note($"engine: {c.EngineState} {c.EngineNote}");
        w.Activate();
        box.Focus();
        Keyboard.Pretend(0xA3, false);
        check(await Wait(() => c.Now == Controller.Phase.Listening, 3), "holding Right Ctrl starts listening");
        await Task.Delay(600);
        Keyboard.Pretend(0xA3, true);
        check(await Wait(() => c.Now is Controller.Phase.Done or Controller.Phase.Message, 120), "letting go finishes");
        note($"after: {c.Now} {c.Message}");
        check(box.Text.Contains("Friday", StringComparison.OrdinalIgnoreCase), $"speech is typed into the text box: \"{box.Text}\"");
        check(store.History.Count == 1, "and saved in the history");
        await Task.Delay(1500);
        c.StartHandsFree();
        check(c is { Now: Controller.Phase.Listening, Locked: true }, "clicking the bar goes hands-free");
        await Task.Delay(300);
        Keyboard.Pretend(0x1B, false);
        Keyboard.Pretend(0x1B, true);
        check(await Wait(() => c.Now == Controller.Phase.Idle, 3), "Esc cancels");

        await c.Natural.Prepare();
        check(c.Natural.Current == NaturalVoice.State.Ready, $"natural voice gets ready {c.Natural.Problem}");
        if (c.Natural.Current == NaturalVoice.State.Ready)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var (sound, rate) = await Task.Run(() => c.Natural.Say("Hi, this is how I'll sound when you ask me something.", "Alba"));
            check(sound.Length > rate, $"natural voice made {sound.Length / (double)rate:0.0}s of speech in {clock.Elapsed.TotalSeconds:0.0}s");
        }
        c.Quit();
        w.Close();
        Directory.Delete(folder, true);
    }
}
