// Runs anywhere, including the Mac:  dotnet run --project windows/Checks
// Add a model and a 16 kHz mono WAV to hear real speech:  ... -- model.bin speech.wav
using VoiceFlow;
using static VoiceFlow.KeyEvent;

int failed = 0;
void Expect<T>(T got, T want, string what)
{
    if (EqualityComparer<T>.Default.Equals(got, want)) return;
    failed++;
    Console.WriteLine($"FAIL {what}: got \"{got}\", wanted \"{want}\"");
}
string Play(params (KeyEvent, double)[] steps)
{
    var m = new HotkeyMachine();
    return string.Join(" ", steps.Select(s => m.Handle(s.Item1, s.Item2).Action).Where(a => a != HotkeyAction.None));
}

Expect(Play((Down, 0), (Up, 2)), "Start Finish", "hold");
Expect(Play((Down, 0), (Up, .1), (Down, .3), (Up, .4), (Down, 5), (Up, 5.1)), "Start WaitForSecondTap Lock Finish", "double tap");
Expect(Play((Down, 0), (Up, .1), (TapTimeout, .45)), "Start WaitForSecondTap Cancel", "single tap");
Expect(Play((Down, 0), (Space, .5), (Up, 1), (Down, 5), (Up, 5.1)), "Start Lock Finish", "space locks");
Expect(Play((Down, 0), (OtherKey, .1), (Up, .2)), "Start Cancel", "normal shortcut");
Expect(Play((Down, 0), (Escape, 1), (Up, 2), (Down, 3)), "Start Cancel Start", "escape while holding");
Expect(Play((Down, 0), (Up, 2), (TapTimeout, 2.1), (OtherKey, 3)), "Start Finish", "late timeout ignored");
Expect(new HotkeyMachine().Handle(Escape, 0).Swallow, false, "escape passes through when idle");

// Raw keys: +key is a press, -key a release. Swallowed ones are marked with *.
string Type(Hotkey h, params int[] keys)
{
    var down = new HashSet<int>();
    var input = new HotkeyInput(down.Contains) { Hotkey = h };
    var log = new List<string>();
    double at = 0;
    foreach (int k in keys)
    {
        at += .3;
        var (action, swallow) = input.Handle(Math.Abs(k), k > 0, at);
        if (k > 0) down.Add(k); else down.Remove(-k);
        if (action != HotkeyAction.None || swallow) log.Add((action == HotkeyAction.None ? "" : action.ToString()) + (swallow ? "*" : ""));
    }
    return string.Join(" ", log);
}
const int LCtrl = 0xA2, RCtrl = 0xA3, LShift = 0xA0, LAlt = 0xA4, RAlt = 0xA5, Spc = 0x20, F8 = 0x77, C = 'C';
Hotkey ctrlSpace = new(Modifier.Ctrl, Spc), rightCtrl = new();
Expect(Type(rightCtrl, RCtrl, RCtrl, -RCtrl), "Start Finish", "modifier alone, with repeats");
Expect(Type(rightCtrl, RCtrl, C, -C, -RCtrl), "Start Cancel", "modifier alone, normal shortcut");
Expect(Type(rightCtrl, LCtrl, -LCtrl), "", "the other Ctrl does nothing");
Expect(Type(ctrlSpace, LCtrl, Spc, Spc, -Spc, -LCtrl), "Start* * Finish*", "combo, action key let go first");
Expect(Type(ctrlSpace, RCtrl, Spc, -RCtrl, Spc, -Spc), "Start* Finish * *", "combo, modifier let go first");
Expect(Type(ctrlSpace, Spc, -Spc, LCtrl, C, -C, -LCtrl), "", "combo leaves normal keys alone");
Expect(Type(ctrlSpace, LCtrl, 0x5B, Spc, -Spc), "", "an extra modifier is another shortcut");
Mode ModeOf(Hotkey h, params int[] keys)
{
    var down = new HashSet<int>();
    var input = new HotkeyInput(down.Contains) { Hotkey = h };
    foreach (int k in keys) { input.Handle(k, true, 0); down.Add(k); }
    return input.Mode;
}
Expect(ModeOf(rightCtrl, RCtrl), Mode.Dictate, "hotkey alone dictates");
Expect(ModeOf(rightCtrl, RCtrl, LShift), Mode.Ask, "shift pressed late asks");
Expect(ModeOf(ctrlSpace, LCtrl, LShift, Spc), Mode.Ask, "shift with a combo asks");
Expect(ModeOf(ctrlSpace, LCtrl, LAlt, Spc), Mode.Edit, "alt with a combo edits");
Expect(ModeOf(new(Modifier.RightAlt, F8), LCtrl, RAlt, F8), Mode.Dictate, "AltGr doesn't edit by accident");
Expect(ModeOf(new(Modifier.Shift, F8), LShift, LCtrl, F8), Mode.Ask, "ctrl asks when the hotkey uses shift");
Expect(Type(ctrlSpace, LCtrl, Spc, Hotkey.Esc, -Hotkey.Esc, -Spc, -LCtrl), "Start* Cancel* *", "escape cancels a combo");
Expect(Type(new(Modifier.RightAlt, F8), LCtrl, RAlt, F8, -F8), "Start* Finish*", "AltGr keyboards");
{
    var down = new HashSet<int> { LCtrl };
    var input = new HotkeyInput(down.Contains) { Hotkey = ctrlSpace };
    var taps = new[] { (true, 0), (false, .1), (true, .3), (false, .4), (true, 5), (false, 5.1) };
    var got = taps.Select(p => input.Handle(Spc, p.Item1, p.Item2).Action).Where(a => a != HotkeyAction.None);
    Expect(string.Join(" ", got), "Start WaitForSecondTap Lock Finish", "combo double tap");
}

Expect(rightCtrl.Problem, null, "default hotkey is allowed");
Expect(ctrlSpace.Problem, null, "Ctrl+Space is allowed");
Expect(new Hotkey(Modifier.Shift, F8).Problem, null, "Shift+F8 is allowed");
foreach (var bad in new Hotkey[] { new(Modifier.Ctrl), new(Modifier.Shift, 'A'), new(Modifier.Ctrl, Hotkey.Esc), new(Modifier.Win, 'L'), new(Modifier.Ctrl, 'V'), new(Modifier.Alt, LCtrl) })
    Expect(bad.Problem != null, true, $"{bad} is refused");

// Text rules
string T(string x) => TextRules.Tidy(x, true);
Expect(T("Um, so I think, uh, we should go."), "So I think, we should go.", "fillers");
Expect(T("The umbrella is in the album."), "The umbrella is in the album.", "filler inside a word");
Expect(TextRules.Tidy("Um die Ecke.", false), "Um die Ecke.", "German um is kept");
Expect(T("I I think the the plan works."), "I think the plan works.", "stutter");
Expect(T("Hi Sam. New paragraph. Thanks for coming."), "Hi Sam.\n\nThanks for coming.", "new paragraph");
Expect(T("We launched a new line of shoes."), "We launched a new line of shoes.", "new line as words");
Expect(T("I need first a jacket, second my charger, and third snacks."), "I need:\n1. A jacket\n2. My charger\n3. Snacks", "numbered list");
Expect(T("um uh"), "", "only filler");
Expect(TextRules.Apply(Tone.Casual, "See you there."), "See you there", "casual short");
Expect(TextRules.Apply(Tone.Casual, "Hi. See you."), "Hi. See you.", "casual long");
Expect(TextRules.Apply(Tone.VeryCasual, "Are you OK? Yes."), "are you ok? yes", "very casual");
DictionaryEntry[] words = [new("Aoife", ["Eva", "Ifa"]), new("$HOME", ["home var"])];
Expect(TextRules.Apply(words, "Ask eva about Evaluation."), "Ask Aoife about Evaluation.", "dictionary");
Expect(TextRules.Apply(words, "Use home var."), "Use $HOME.", "dictionary with symbols");
Snippet[] snippets = [new("my email", "a@example.com"), new("a", "LOOP")];
Expect(TextRules.Apply(snippets, "Send it to my email."), "Send it to a@example.com.", "snippet, no chain");
Expect(TextRules.Apply(snippets, "My email."), "a@example.com", "whole snippet");
Expect(TextRules.IsFaithful("Let's meet at 3 on Friday.", "um let's meet at 2 actually 3 on friday"), true, "correction is fine");
Expect(TextRules.IsFaithful("The capital of France is Paris.", "what is the capital of france"), false, "an answer is refused");
Expect(TextRules.IsFaithful("We need to call the bank.", "i need to call the bank"), false, "changed speaker is refused");
Expect(AppCategories.Detect("chrome", "Inbox - Gmail - Google Chrome"), AppCategory.Email, "Gmail in a browser");
Expect(AppCategories.Detect("Discord", ""), AppCategory.Personal, "Discord");

// Spoken commands and smart snippets
Expect(TextRules.EnterCommand("On my way! Press enter."), ("On my way!", true), "press enter");
Expect(TextRules.EnterCommand("See you soon, and hit enter"), ("See you soon", true), "hit enter");
Expect(TextRules.EnterCommand("Press enter to continue."), ("Press enter to continue.", false), "enter in a sentence");
Expect(TextRules.IsScratchThat("Scratch that."), true, "scratch that");
Expect(TextRules.IsScratchThat("Scratch that itch."), false, "scratch in a sentence");
Expect(TextRules.FillIn("{clipboard} {other}", DateTime.Now, () => "x{day}"), "x{day} {other}", "snippet blanks");
Expect(Export.Csv([new(new(2026, 1, 2), "a", "=1+\"x\"", "N", 1)]).Split("\r\n")[1], "\"2026-01-02 00:00:00\",\"N\",\"'=1+\"\"x\"\"\",\"a\",1.0", "csv is safe");
Expect(Wave.Read(Wave.Write([0, .5f, -.5f], 16000)) is { Rate: 16000, Samples: [0, > .49f, < -.49f] }, true, "sound files");

// Reading aloud
string Split(string x, bool final) => string.Join("|", TextRules.FinishedSentences(x, final).Sentences.Select(p => p.Trim()));
Expect(Split("Hi there. How are", false), "Hi there.", "only whole sentences are read early");
Expect(Split("Hi there. Dr. Lee is 3.5 miles away! Ok", true), "Hi there.|Dr. Lee is 3.5 miles away!|Ok", "sentences");
Expect(TextRules.Speakable("## Plan\n- **Eat** [here](http://x.y)"), "Plan\nEat here", "speakable");

// Storage
var folder = Path.Combine(Path.GetTempPath(), $"vf-{Guid.NewGuid()}");
var store = new Store(folder);
Expect(store.Settings.Hotkey, new Hotkey(), "no settings yet");
store.Update(store.Settings with { Hotkey = ctrlSpace, Tones = new() { [AppCategory.Email] = Tone.Casual } });
store.Record(new(DateTime.Now, "hi there", "Hi there", "Notes", 2));
store.Record(new(DateTime.Now.AddDays(-1), "one two three", "One two three", "Notes", 3));
store.Add(words[0]); store.Add(snippets[0]);
var note = new Note("\n Ideas \nfirst", DateTime.Now);
store.Put(note); store.Put(note with { Text = "Better ideas" });
store.Put(new AiMode("Pirate", "P", "Arr"));
store.Update(store.Settings with { Pro = true, ActiveMode = AiMode.BuiltIn[0].Id });
store = new Store(folder);
Expect(store.ActiveMode?.Name + store.Modes[0].Name, "EmailPirate", "modes are remembered");
var insights = new Insights(store);
Expect((insights.Apps[0].Words, insights.BestStreak, insights.BestDay.Words), (5, 2, 3), "insights");
Expect(store.Settings.Hotkey, ctrlSpace, "settings are remembered");
Expect(store.Settings.ToneFor(AppCategory.Email), Tone.Casual, "styles are remembered");
Expect(store.History.Count, 2, "history is remembered");
Expect(store.Dictionary[0].HeardAs[1] + store.Snippets[0].Expansion, "Ifaa@example.com", "words are remembered");
Expect(store.Notes.Count + store.Notes[0].Title, "1Better ideas", "notes are remembered");
Expect((store.TotalWords, store.WordsPerMinute, store.Streak(DateTime.Now)), (5, 60, 2), "stats");
Expect(string.Join(",", store.LastDays(3, DateTime.Now)), "0,3,2", "daily chart");
store.Update(store.Settings with { Retention = Retention.Day });
Expect(store.History.Count, 1, "old history is deleted");
Expect(store.TotalWords, 5, "and the stats stay");
File.WriteAllText(Path.Combine(folder, "settings.json"), "{ broken");
Expect(new Store(folder).Settings.Hotkey, new Hotkey(), "damaged settings");
Expect(Directory.GetFiles(folder, "settings-unreadable*").Length, 1, "damaged file is kept");
File.WriteAllText(Path.Combine(folder, "settings.json"), """{"Hotkey":{"Modifier":"Ctrl","Key":0}}""");
Expect(new Store(folder).Settings.Hotkey, new Hotkey(), "unusable hotkey");
Directory.Delete(folder, true);

// Groq, with a pretend server
async Task<string> Groq(Func<CloudAI, Task<string>> use, params (int, string)[] replies)
{
    var fake = new FakeServer(replies);
    try { return await use(new GroqAI("key", fake)) + " after " + fake.Seen.Count; } catch (FlowException e) { return e.Message; }
}
static async Task<string> Ask(CloudAI g) => (await g.Answer([], "hi", null, false, _ => { }, default)).Text;
string Says(string text, string end = "stop") => $$"""{"choices":[{"message":{"content":"{{text}}"},"finish_reason":"{{end}}"}]}""";
Expect(await Groq(g => Ask(g), (200, Says("Hello"))), "Hello after 1", "groq answers");
Expect(await Groq(g => Ask(g), (429, ""), (200, Says("Hello"))), "Hello after 2", "groq second model");
Expect(await Groq(g => Ask(g), (401, "")), "Groq didn't accept your API key. Check it in Settings.", "groq bad key");
Expect(await Groq(g => g.Command("shorten", "long text", default), (200, Says("lo", "length"))), "That was too long to finish, so nothing was changed.", "groq never pastes half an edit");
Expect(await Groq(g => g.Tidy("what is the capital of france please", []), (200, Says("Paris is the capital."))), "what is the capital of france please after 1", "a wrong clean-up is thrown away");
Expect(await Groq(g => g.Tidy("what is the capital of france please", []), (500, ""), (500, "")), "what is the capital of france please after 2", "clean-up survives an outage");

// Updates
string Listed(string version, string url = Release.Home + "windows-v9/a.exe") => $$"""{"mac":{"version":"1"},"windows":{"version":"{{version}}","url":"{{url}}","sha256":"00","size":5 } }""";
string ReadList(string json) { try { return Release.Read(json).Version; } catch (FlowException e) { return e.Message; } }
Expect(ReadList(Listed("0.4.1")), "0.4.1", "reads the list of versions");
Expect(ReadList(Listed("0.4.1", "https://example.com/a.exe")), "The new version is in an unexpected place.", "updates only come from the project's releases");
Expect(ReadList(Listed("new")), "The list of versions couldn't be read. Try again later.", "a bad version number");
Expect(Release.Read(Listed("0.10.0")).NewerThan(new Version(0, 9, 9, 0)), true, "newer version");
Expect(Release.Read(Listed("0.4.0")).NewerThan(new Version(0, 4, 0, 0)), false, "same version");
Expect(Release.Read(Listed("0.3.9")).NewerThan(new Version(0, 4, 0, 0)), false, "older version");
var setup = Path.GetTempFileName();
File.WriteAllText(setup, "hello");
var hello = new Release("1", "", "2CF24DBA5FB0A30E26E83B2AC5B9E29E1B161E5C1FA7425E73043362938B9824", 5);
Expect(await hello.IsWhole(setup), true, "a whole download");
File.WriteAllText(setup, "hellO");
Expect(await hello.IsWhole(setup), false, "a changed download");
File.Delete(setup);

Expect(Transcriber.Clean(" Hello   there. [BLANK_AUDIO] (music playing)"), "Hello there.", "sound notes removed");
Expect(Transcriber.Clean("Call me (after five)."), "Call me (after five).", "real brackets kept");
Expect(Transcriber.IsSilent(new float[16000]), true, "silence");
Expect(Transcriber.IsSilent(Enumerable.Range(0, 16000).Select(i => MathF.Sin(i * .1f) * .05f).ToArray()), false, "quiet voice");

if (args is ["voice", var voiceFolder])
{
    var clock = System.Diagnostics.Stopwatch.StartNew();
    var voice = new NaturalVoice(voiceFolder);
    await voice.Prepare();
    Console.WriteLine($"Voice {voice.Current} {voice.Problem} in {clock.Elapsed.TotalSeconds:0.0}s");
    foreach (var name in NaturalVoice.Voices)
    {
        clock.Restart();
        var (sound, rate) = voice.Say("Hi, this is how I'll sound when you ask me something.", name);
        Console.WriteLine($"{name}: {sound.Length / (double)rate:0.0}s of speech took {clock.Elapsed.TotalSeconds:0.00}s");
        File.WriteAllBytes(Path.Combine(voiceFolder, "said-" + name + ".wav"), Wave.Write(sound, rate));
    }
}
else if (args.Length == 2)
{
    var (samples, _) = Wave.Read(File.ReadAllBytes(args[1]));
    using var t = new Transcriber(args[0]) { Language = "en" };
    await t.WarmUp();
    var clock = System.Diagnostics.Stopwatch.StartNew();
    Console.WriteLine($"Heard: {(await t.Transcribe(samples, ["Aoife"])).Text}");
    Console.WriteLine($"{samples.Length / 16000.0:0.0}s of speech took {clock.Elapsed.TotalSeconds:0.0}s");
    var tiny = (await t.Transcribe(samples[8000..16000])).Text;
    Console.WriteLine($"Half a second: \"{tiny}\"");
}

Console.WriteLine(failed == 0 ? "All checks passed" : $"{failed} failed");
return failed == 0 ? 0 : 1;

sealed class FakeServer((int Status, string Body)[] replies) : HttpMessageHandler
{
    public List<string> Seen { get; } = [];
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken stop)
    {
        Seen.Add(await r.Content!.ReadAsStringAsync(stop));
        var (status, body) = replies[Seen.Count - 1];
        return new((System.Net.HttpStatusCode)status) { Content = new StringContent(body) };
    }
}
